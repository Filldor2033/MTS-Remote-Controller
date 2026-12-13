using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle(MtsRemoteMapper.AppName)]
[assembly: AssemblyProduct(MtsRemoteMapper.AppName)]

internal sealed partial class MtsRemoteMapper : Form
{
    internal const string AppName = "MTS Remote Controller";
    private const byte RemoteOk = 0x41;
    private const byte RemoteUp = 0x42;
    private const int ReportSize = 6;
    private const uint InputKeyboard = 1;
    private const uint KeyExtended = 0x0001;
    private const uint KeyRelease = 0x0002;
    private readonly string okKeySettingsPath;
    private Keys keyboardOkKey;

    [DllImport("user32.dll")]
    private static extern int GetMessageTime();
    private bool pairing;
    private string candidatePath;
    private string remotePath;
    private IntPtr remoteHandle;
    private int lastUsage;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse; // Keeps the Win32 INPUT union at its native size.
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int inputSize);

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool firstInstance;
        using (var instance = new Mutex(false, @"Local\MtsRemoteMapper", out firstInstance))
        {
            if (!firstInstance)
            {
                MessageBox.Show("Утилита уже запущена. Ищи значок пульта рядом с часами Windows.", AppName);
                return;
            }

            Application.Run(new MtsRemoteMapper());
        }
    }

    private MtsRemoteMapper() : this(ThemePath()) { }

    private MtsRemoteMapper(string settingsPath)
    {
        themeSettingsPath = settingsPath;
        okKeySettingsPath = Path.Combine(Path.GetDirectoryName(settingsPath), "ok-key.txt");
        keyboardOkKey = ReadPreference(okKeySettingsPath) == "Space" ? Keys.Space : Keys.Enter;
        BuildView();
        ConfigureBackgroundControls();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        bool registered = MtsRemoteInput.RegisterForMapping(Handle);
        if (!registered)
        {
            SetStatus("Ошибка подключения", "Windows не включила Raw Input. Код «" + Marshal.GetLastWin32Error() + "».", StatusTone.Error);
        }
        toggle.Enabled = registered;
        if (registered)
        {
            bluetoothStatusTimer.Start();
            RefreshBluetoothStatus();
        }
    }

    private void ShowIdle()
    {
        toggle.Text = "Привязать пульт";
        ShowBluetoothStatus();
    }

    private void ShowReady()
    {
        UpdateModeBadges();
        SetStatus(mouseMode ? "Режим мыши" : "Режим клавиатуры",
            "«Домой» открывает «Пуск». Два нажатия меняют режим.", StatusTone.Ready);
    }

    private void ToggleMapping()
    {
        if (pairing || remotePath != null)
        {
            pairing = false;
            candidatePath = null;
            remotePath = null;
            remoteHandle = IntPtr.Zero;
            lastUsage = 0;
            browserHomeFilter.Stop();
            ResetPointerMode();
            ShowIdle();
            RefreshBluetoothStatus();
            return;
        }

        pairing = true;
        toggle.Text = "Отменить";
        SetStatus("Привязка пульта", "Нажми OK, затем стрелку вверх на кольце.", StatusTone.Waiting);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WmSysCommand && (message.WParam.ToInt64() & 0xFFF0) == ScMaximize)
        {
            message.Result = IntPtr.Zero;
            return;
        }

        if (browserHomeFilter != null && browserHomeFilter.HandlesWindowMessage(message))
        {
            message.Result = new IntPtr(1);
            return;
        }

        if (message.Msg == MtsRemoteInput.InputMessage && (remotePath != null || (pairing && ContainsFocus)))
        {
            ReadReports(message.LParam);
        }
        else if (message.Msg == MtsRemoteInput.DeviceChangeMessage &&
            message.WParam.ToInt64() == MtsRemoteInput.DeviceRemoval && message.LParam == remoteHandle)
        {
            remoteHandle = IntPtr.Zero;
            lastUsage = 0;
            CancelHomePress();
            StopPointerMotion();
        }

        base.WndProc(ref message);
    }

    private void ReadReports(IntPtr input)
    {
        long reportTime = inputClock.ElapsedMilliseconds - Math.Max(0, unchecked(Environment.TickCount - GetMessageTime()));
        byte[] packet = MtsRemoteInput.Read(input);
        int headerSize = MtsRemoteInput.HeaderSize;
        int count = CountReports(packet, headerSize);
        if (count == 0)
        {
            return;
        }

        IntPtr device = IntPtr.Size == 8
            ? new IntPtr(BitConverter.ToInt64(packet, 8))
            : new IntPtr(BitConverter.ToInt32(packet, 8));
        if (device == IntPtr.Zero)
        {
            return;
        }

        int offset = headerSize + 8;
        for (int i = 0; i < count; i++, offset += ReportSize)
        {
            int usage = ReadUsage(packet, offset);
            if (usage >= 0)
            {
                ProcessReport(device, usage, reportTime);
            }
        }
    }

    private static int CountReports(byte[] packet, int headerSize)
    {
        if (packet == null || packet.Length < headerSize + 8 || BitConverter.ToUInt32(packet, 0) != 2 ||
            BitConverter.ToUInt32(packet, headerSize) != ReportSize)
        {
            return 0;
        }

        uint count = BitConverter.ToUInt32(packet, headerSize + 4);
        return count <= (packet.Length - headerSize - 8) / ReportSize ? (int)count : 0;
    }

    private static int ReadUsage(byte[] packet, int offset)
    {
        if (packet[offset] != 0x02 || packet[offset + 3] != 0 || BitConverter.ToUInt16(packet, offset + 4) != 0)
        {
            return -1;
        }

        return BitConverter.ToUInt16(packet, offset + 1);
    }

    private void ProcessReport(IntPtr device, int usage, long reportTime)
    {
        if (pairing)
        {
            if (usage == RemoteOk)
            {
                candidatePath = MtsRemoteInput.ReadDevicePath(device);
                if (candidatePath == null)
                {
                    SetStatus("Пульт не определился", "Нажми OK ещё раз.", StatusTone.Error);
                }
                else
                {
                    SetStatus("Кнопка OK найдена", "Теперь нажми стрелку вверх на кольце.", StatusTone.Waiting);
                }
            }
            else if (usage == RemoteUp && candidatePath != null &&
                string.Equals(candidatePath, MtsRemoteInput.ReadDevicePath(device), StringComparison.OrdinalIgnoreCase))
            {
                ConnectRemote(candidatePath, device, usage);
            }

            return;
        }

        if (device != remoteHandle)
        {
            if (!string.Equals(remotePath, MtsRemoteInput.ReadDevicePath(device), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            remoteHandle = device;
            lastUsage = 0;
            CancelHomePress();
            StopPointerMotion();
        }

        bool home = IsHomeUsage(usage);
        if (home) usage = RemoteHome;
        if (usage == lastUsage)
        {
            return;
        }

        lastUsage = usage;
        if (home)
        {
            StopPointerMotion();
            HandleHomePress(reportTime);
            return;
        }

        Keys key = MapKey(usage);
        Point direction = GetPointerDirection(key);
        if (mouseMode && !direction.IsEmpty)
        {
            StartPointerMotion(direction);
            return;
        }

        StopPointerMotion();
        if (mouseMode && key == Keys.Enter)
        {
            SendInputPair(MakeLeftClick());
            return;
        }

        if (key == Keys.Enter) key = keyboardOkKey;

        if (key != Keys.None && !ContainsFocus)
        {
            if (PressKey(key))
            {
                ShowReady();
            }
            else
            {
                SetStatus("Клавиша не отправлена", "Проверь, срабатывает ли она в Блокноте.", StatusTone.Error);
            }
        }
    }

    private void ConnectRemote(string path, IntPtr device, int usage)
    {
        rememberedRemotePath = path;
        remotePath = path;
        candidatePath = null;
        remoteHandle = device;
        lastUsage = usage;
        pairing = false;
        browserHomeFilter.Start(Handle);
        ShowReady();
        toggle.Text = "Выключить переназначение";
    }

    private static Keys MapKey(int usage)
    {
        switch (usage)
        {
            case RemoteOk: return Keys.Enter;
            case RemoteUp: return Keys.Up;
            case 0x43: return Keys.Down;
            case 0x44: return Keys.Left;
            case 0x45: return Keys.Right;
            case 0x9C: return Keys.PageUp;
            case 0x9D: return Keys.PageDown;
            default: return Keys.None;
        }
    }

    private static bool PressKey(Keys key)
    {
        return SendInputPair(MakeKeystroke(key));
    }

    private static bool SendInputPair(Input[] events)
    {
        int inputSize = Marshal.SizeOf(typeof(Input));
        uint sent = SendInput((uint)events.Length, events, inputSize);
        if (sent == 1)
        {
            SendInput(1, new[] { events[1] }, inputSize);
        }

        return sent == events.Length;
    }

    private static Input[] MakeKeystroke(Keys key)
    {
        uint flags = key == Keys.Enter || key == Keys.Space ? 0 : KeyExtended;
        var down = new Input { Type = InputKeyboard };
        down.Data.Keyboard.VirtualKey = (ushort)key;
        down.Data.Keyboard.Flags = flags;
        var up = down;
        up.Data.Keyboard.Flags |= KeyRelease;
        return new[] { down, up };
    }
}

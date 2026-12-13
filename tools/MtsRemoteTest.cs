using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class MtsRemoteTest : Form
{
    private const int WmAppCommand = 0x0319;

    private readonly TextBox log = new TextBox();
    private string buttonUnderTest;

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MtsRemoteTest());
    }

    private MtsRemoteTest()
    {
        Text = "Проверка пульта МТС";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(820, 440);
        MinimumSize = new Size(640, 350);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            Text = "Выберите кнопку ниже, затем нажмите и отпустите её на пульте. Начните с OK и стрелки вверх.\n" +
                "Пока окно активно, в журнал попадают и нажатия клавиатуры. Не вводите личные данные.",
            AutoSize = true,
            Margin = new Padding(3, 0, 3, 8)
        });

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        layout.Controls.Add(buttons);
        foreach (string name in new[] { "OK", "Вверх", "Вниз", "Влево", "Вправо", "Канал +", "Канал −", "Домой", "1", "Громкость +" })
        {
            var button = new Button
            {
                Text = name, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(64, 30)
            };
            button.Click += delegate
            {
                buttonUnderTest = button.Text;
                AppendLog("Проверка «" + buttonUnderTest + "»");
                log.Focus();
            };
            buttons.Controls.Add(button);
        }

        log.Dock = DockStyle.Fill;
        log.Multiline = true;
        log.ReadOnly = true;
        log.ScrollBars = ScrollBars.Vertical;
        log.Font = new Font(FontFamily.GenericMonospace, 10);
        layout.Controls.Add(log);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!MtsRemoteInput.RegisterForTest(Handle))
        {
            AppendLog("Windows не включила Raw Input, код ошибки " + Marshal.GetLastWin32Error());
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (buttonUnderTest != null && message.Msg == MtsRemoteInput.InputMessage && message.WParam == IntPtr.Zero)
        {
            ReadRawInput(message.LParam);
        }
        else if (buttonUnderTest != null && message.Msg == WmAppCommand && ContainsFocus)
        {
            long command = (message.LParam.ToInt64() >> 16) & 0x0FFF;
            AppendLog("  Команда Windows " + command);
        }

        base.WndProc(ref message);
    }

    private void ReadRawInput(IntPtr input)
    {
        byte[] data = MtsRemoteInput.Read(input);
        if (data == null)
        {
            return;
        }

        string report = DescribeInput(data, MtsRemoteInput.HeaderSize);
        if (report != null)
        {
            AppendLog("  " + report);
        }
    }

    private static string DescribeInput(byte[] data, int offset)
    {
        uint type = BitConverter.ToUInt32(data, 0);
        if (type == 1 && data.Length - offset >= 16)
        {
            ushort scan = BitConverter.ToUInt16(data, offset);
            ushort flags = BitConverter.ToUInt16(data, offset + 2);
            ushort key = BitConverter.ToUInt16(data, offset + 6);
            return string.Format("Клавиша VK=0x{0:X2}  SC=0x{1:X2}  флаги=0x{2:X2}", key, scan, flags);
        }

        if (type == 2 && data.Length - offset >= 8)
        {
            uint reportSize = BitConverter.ToUInt32(data, offset);
            uint reportCount = BitConverter.ToUInt32(data, offset + 4);
            ulong byteCount = (ulong)reportSize * reportCount;
            if (byteCount > 0 && byteCount <= (ulong)(data.Length - offset - 8))
            {
                return "HID " + BitConverter.ToString(data, offset + 8, (int)byteCount);
            }
        }

        return null;
    }

    private void AppendLog(string line)
    {
        log.AppendText(line + Environment.NewLine);
    }
}

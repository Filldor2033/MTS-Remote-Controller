using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class MtsRemoteMapper
{
    private const int DoublePressInterval = 750;
    private const int RemoteHome = 0x0223;
    private const int PointerStep = 12;
    private const int PointerRepeatDelay = 160;
    private const int PointerRepeatInterval = 25;
    private const uint MouseMoveFlag = 0x0001;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;

    private readonly Stopwatch inputClock = Stopwatch.StartNew();
    private readonly Timer pointerTimer = new Timer();
    private readonly Timer homeTimer = new Timer();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly TrayMenu trayMenu = new TrayMenu();
    private ToolStripMenuItem trayMode;
    private ToolStripMenuItem trayConnection;
    private string rememberedRemotePath;
    private ModeToast toast;
    private bool exitRequested;
    private bool mouseMode;
    private long? firstHomePress;
    private Point pointerDirection;

    private enum HomePressAction { Wait, ToggleMode, SendPreviousSingle }

    private void ConfigureBackgroundControls()
    {
        bluetoothStatusTimer.Tick += delegate { RefreshBluetoothStatus(); };
        homeTimer.Tick += delegate { CompleteHomePress(); };
        pointerTimer.Tick += delegate
        {
            pointerTimer.Interval = PointerRepeatInterval;
            MovePointer(pointerDirection);
        };

        trayMenu.AddAction("Открыть", TrayGlyph.Open, delegate { RestoreFromTray(); });
        trayMode = trayMenu.AddAction("Включить режим мыши", TrayGlyph.Mode, delegate { ToggleInputMode(); });
        trayConnection = trayMenu.AddAction("Привязать пульт", TrayGlyph.Connection, delegate { ToggleTrayConnection(); });
        trayMenu.AddAction("Выход", TrayGlyph.Exit, delegate
        {
            exitRequested = true;
            Close();
        });
        trayMenu.Opening += delegate
        {
            trayMenu.SetDarkTheme(palette.IsDark);
            trayMode.Text = mouseMode ? "Включить режим клавиатуры" : "Включить режим мыши";
            trayMode.Enabled = remotePath != null;
            trayConnection.Text = pairing ? "Отменить привязку" : remotePath != null ? "Отключить пульт" :
                rememberedRemotePath == null ? "Привязать пульт" : "Подключить пульт";
            trayConnection.Enabled = toggle.Enabled;
        };

        tray.Icon = Icon;
        tray.ContextMenuStrip = trayMenu;
        tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                RestoreFromTray();
            }
        };
        UpdateTrayText();
        tray.Visible = true;
    }

    private void ToggleTrayConnection()
    {
        if (!toggle.Enabled) return;

        if (pairing || remotePath != null)
        {
            ToggleMapping();
        }
        else if (rememberedRemotePath != null)
        {
            ConnectRemote(rememberedRemotePath, IntPtr.Zero, 0);
        }
        else
        {
            RestoreFromTray();
            ToggleMapping();
        }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        RefreshBluetoothStatus();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && !exitRequested)
        {
            Hide();
            e.Cancel = true;
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            bluetoothStatusTimer.Dispose();
            browserHomeFilter.Dispose();
            pointerTimer.Dispose();
            homeTimer.Dispose();
            tray.Dispose();
            trayMenu.Dispose();
            if (toast != null)
            {
                toast.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private static bool IsHomeUsage(int usage)
    {
        return usage == RemoteHome || usage == 0x0196;
    }

    private static HomePressAction ClassifyHomePress(long now, ref long? previous)
    {
        long? first = previous;
        if (first.HasValue && now >= first.Value && now - first.Value <= DoublePressInterval)
        {
            previous = null;
            return HomePressAction.ToggleMode;
        }

        previous = now;
        return first.HasValue ? HomePressAction.SendPreviousSingle : HomePressAction.Wait;
    }

    private static bool TakeSingleHomePress(long now, ref long? previous)
    {
        if (!previous.HasValue || now - previous.Value <= DoublePressInterval)
        {
            return false;
        }

        previous = null;
        return true;
    }

    private void CompleteHomePress()
    {
        homeTimer.Stop();
        if (TakeSingleHomePress(inputClock.ElapsedMilliseconds, ref firstHomePress))
        {
            PressKey(Keys.LWin);
        }
        else if (firstHomePress.HasValue)
        {
            ScheduleHomePress();
        }
    }

    private void ScheduleHomePress()
    {
        long remaining = firstHomePress.Value + DoublePressInterval + 1 - inputClock.ElapsedMilliseconds;
        homeTimer.Interval = (int)Math.Max(15, remaining);
        homeTimer.Start();
    }

    private void CancelHomePress()
    {
        firstHomePress = null;
        homeTimer.Stop();
    }

    private void HandleHomePress(long reportTime)
    {
        HomePressAction action = ClassifyHomePress(reportTime, ref firstHomePress);
        homeTimer.Stop();
        if (action != HomePressAction.ToggleMode)
        {
            ScheduleHomePress();
            if (action == HomePressAction.SendPreviousSingle)
            {
                PressKey(Keys.LWin);
            }

            return;
        }

        ToggleInputMode();
    }

    private void ToggleInputMode()
    {
        if (remotePath == null) return;

        CancelHomePress();
        StopPointerMotion();
        mouseMode = !mouseMode;
        ShowReady();
        UpdateTrayText();
        if (toast == null)
        {
            toast = new ModeToast();
        }

        if (!toast.ShowMode(mouseMode, palette, DeviceDpi))
        {
            tray.ShowBalloonTip(2400, mouseMode ? "Режим мыши" : "Режим клавиатуры",
                mouseMode ? "Кольцо двигает курсор" : "Кольцо работает как стрелки", ToolTipIcon.Info);
        }
    }

    private void ResetPointerMode()
    {
        mouseMode = false;
        CancelHomePress();
        StopPointerMotion();
        UpdateModeBadges();
        UpdateTrayText();
    }

    private void UpdateTrayText()
    {
        tray.Text = mouseMode ? AppName + " · режим мыши" : AppName;
    }

    private static Point GetPointerDirection(Keys key)
    {
        switch (key)
        {
            case Keys.Left: return new Point(-1, 0);
            case Keys.Right: return new Point(1, 0);
            case Keys.Up: return new Point(0, -1);
            case Keys.Down: return new Point(0, 1);
            default: return Point.Empty;
        }
    }

    private void StartPointerMotion(Point direction)
    {
        pointerTimer.Stop();
        pointerDirection = direction;
        MovePointer(direction);
        pointerTimer.Interval = PointerRepeatDelay;
        pointerTimer.Start();
    }

    private void StopPointerMotion()
    {
        pointerTimer.Stop();
        pointerDirection = Point.Empty;
    }

    private static Input MakePointerInput(Point direction)
    {
        var input = new Input(); // INPUT_MOUSE is 0.
        input.Data.Mouse.X = direction.X * PointerStep;
        input.Data.Mouse.Y = direction.Y * PointerStep;
        input.Data.Mouse.Flags = MouseMoveFlag;
        return input;
    }

    private static Input[] MakeLeftClick()
    {
        var down = new Input();
        down.Data.Mouse.Flags = MouseLeftDown;
        var up = down;
        up.Data.Mouse.Flags = MouseLeftUp;
        return new[] { down, up };
    }

    private static void MovePointer(Point direction)
    {
        SendInput(1, new[] { MakePointerInput(direction) }, Marshal.SizeOf(typeof(Input)));
    }

}

using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class MtsRemoteMapper
{
    private readonly BrowserHomeFilter browserHomeFilter = new BrowserHomeFilter();

    private sealed class BrowserHomeFilter : IDisposable
    {
        private const int LowLevelKeyboardHook = 13;
        private const int WmAppCommand = 0x0319;
        private const int WmHotkey = 0x0312;
        private const int BrowserHome = 0xAC;
        private const int BrowserHomeCommand = 7;
        private const int BrowserHomeHotkey = 0x4D54;
        private const uint NoRepeat = 0x4000;

        private readonly KeyboardHook callback;
        private IntPtr hook;
        private IntPtr target;
        private bool hotkeyRegistered;

        private delegate IntPtr KeyboardHook(int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int type, KeyboardHook callback, IntPtr module, uint threadId);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);

        public BrowserHomeFilter()
        {
            callback = FilterKey;
        }

        public void Start(IntPtr window)
        {
            if (target == window) return;

            Stop();
            target = window;
            hotkeyRegistered = RegisterHotKey(target, BrowserHomeHotkey, NoRepeat, BrowserHome);
            hook = SetWindowsHookEx(LowLevelKeyboardHook, callback, GetModuleHandle(null), 0);
        }

        public void Stop()
        {
            if (hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }

            if (hotkeyRegistered)
            {
                UnregisterHotKey(target, BrowserHomeHotkey);
                hotkeyRegistered = false;
            }

            target = IntPtr.Zero;
        }

        public bool HandlesWindowMessage(Message message)
        {
            if (target == IntPtr.Zero) return false;

            return (message.Msg == WmHotkey && hotkeyRegistered && message.WParam.ToInt64() == BrowserHomeHotkey)
                || (message.Msg == WmAppCommand && ((message.LParam.ToInt64() >> 16) & 0x0FFF) == BrowserHomeCommand);
        }

        private IntPtr FilterKey(int code, IntPtr message, IntPtr data)
        {
            // The raw HID report still drives the remote gesture. Suppress the translated
            // Browser Home key in both directions, including events marked as injected.
            if (code == 0 && data != IntPtr.Zero && Marshal.ReadInt32(data) == BrowserHome)
            {
                return new IntPtr(1);
            }

            return CallNextHookEx(hook, code, message, data);
        }

        public void Dispose()
        {
            Stop();
        }
    }
}

using System;
using System.Runtime.InteropServices;
using System.Text;

internal static class MtsRemoteInput
{
    public const int InputMessage = 0x00FF;
    public const int DeviceChangeMessage = 0x00FE;
    public const int DeviceRemoval = 2;
    public static readonly int HeaderSize = 8 + 2 * IntPtr.Size;

    private const uint RidInput = 0x10000003;
    private const uint RidiDeviceName = 0x20000007;
    private const uint RidevPageOnly = 0x20;
    private const uint RidevInputSink = 0x100;
    private const uint RidevDevNotify = 0x2000;

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint count, uint structSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(
        IntPtr input, uint command, [Out] byte[] data, ref uint size, uint headerSize);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(
        IntPtr device, uint command, [Out] StringBuilder data, ref uint size);

    public static bool RegisterForTest(IntPtr target)
    {
        return Register(new[]
        {
            new RawInputDevice { UsagePage = 0x01, Usage = 0x06, Target = target }, // Keyboard
            new RawInputDevice { UsagePage = 0x01, Usage = 0x80, Target = target }, // System control
            new RawInputDevice { UsagePage = 0x0C, Flags = RidevPageOnly, Target = target }
        });
    }

    public static bool RegisterForMapping(IntPtr target)
    {
        return Register(new[]
        {
            new RawInputDevice { UsagePage = 0x0C, Flags = RidevPageOnly | RidevInputSink | RidevDevNotify, Target = target }
        });
    }

    public static byte[] Read(IntPtr input)
    {
        uint headerSize = (uint)HeaderSize;
        uint size = 0;
        if (GetRawInputData(input, RidInput, null, ref size, headerSize) != 0 || size < headerSize)
        {
            return null;
        }

        var data = new byte[size];
        return GetRawInputData(input, RidInput, data, ref size, headerSize) == data.Length ? data : null;
    }

    public static string ReadDevicePath(IntPtr device)
    {
        uint size = 0;
        if (GetRawInputDeviceInfo(device, RidiDeviceName, null, ref size) == uint.MaxValue || size == 0)
        {
            return null;
        }

        var path = new StringBuilder((int)size);
        return GetRawInputDeviceInfo(device, RidiDeviceName, path, ref size) != uint.MaxValue && path.Length > 0
            ? path.ToString() : null;
    }

    private static bool Register(RawInputDevice[] devices)
    {
        return RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf(typeof(RawInputDevice)));
    }
}

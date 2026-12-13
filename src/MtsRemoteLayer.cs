using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class MtsRemoteLayer
{
    private const uint BlendWithAlpha = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, ImageSize;
        public int PixelsPerMeterX, PixelsPerMeterY;
        public uint UsedColors, ImportantColors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte Operation, Flags, Alpha, AlphaFormat;
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr device);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr device, ref BitmapHeader info, uint colorUse,
        out IntPtr pixels, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr device, IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr device);

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point destination,
        ref Size size, IntPtr source, ref Point sourceOrigin, int colorKey, ref BlendFunction blend, uint flags);

    public static bool Paint(IntPtr window, Size size, Point destination, Action<Graphics> draw, byte opacity = 255)
    {
        if (size.Width <= 0 || size.Height <= 0) return false;

        IntPtr device = CreateCompatibleDC(IntPtr.Zero);
        if (device == IntPtr.Zero) return false;
        try
        {
            var header = new BitmapHeader
            {
                Size = (uint)Marshal.SizeOf(typeof(BitmapHeader)), Width = size.Width, Height = -size.Height,
                Planes = 1, BitCount = 32
            };
            IntPtr pixels;
            IntPtr dib = CreateDIBSection(device, ref header, 0, out pixels, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) return false;
            IntPtr previous = SelectObject(device, dib);
            try
            {
                if (previous == IntPtr.Zero) return false;
                using (var bitmap = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, pixels))
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Transparent);
                    draw(graphics);
                }

                var source = Point.Empty;
                var blend = new BlendFunction { Alpha = opacity, AlphaFormat = 1 }; // AC_SRC_ALPHA
                return UpdateLayeredWindow(window, IntPtr.Zero, ref destination, ref size, device, ref source, 0, ref blend, BlendWithAlpha);
            }
            finally
            {
                if (previous != IntPtr.Zero) SelectObject(device, previous);
                DeleteObject(dib);
            }
        }
        finally { DeleteDC(device); }
    }
}

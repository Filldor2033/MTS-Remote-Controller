using System.Drawing;
using System.Drawing.Drawing2D;
#if BUILD_ICON
using System.Drawing.Imaging;
using System.IO;
#endif

internal static class MtsRemoteArtwork
{
    public static readonly Color Red = Color.FromArgb(224, 0, 37);
    private static readonly Color DeepRed = Color.FromArgb(190, 0, 37);
    private static readonly Color BrightRed = Color.FromArgb(250, 22, 57);

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float diameter = radius * 2;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void DrawIcon(Graphics graphics, int size)
    {
        GraphicsState saved = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.ScaleTransform(size / 128f, size / 128f);
        var tile = new RectangleF(4, 4, 120, 120);
        using (GraphicsPath mask = Rounded(tile, 30))
        using (var gradient = new LinearGradientBrush(tile, BrightRed, DeepRed, 52f))
        {
            graphics.FillPath(gradient, mask);
            graphics.SetClip(mask);
            DrawRings(graphics, new PointF(80, 66), 47, 19, 2);
            DrawRemote(graphics, new PointF(62, 64), 1.12f);
        }

        graphics.Restore(saved);
    }

    public static void DrawHeader(Graphics graphics, Rectangle bounds, bool dark)
    {
        Color from = dark ? Color.FromArgb(61, 13, 30) : DeepRed;
        Color to = dark ? Color.FromArgb(135, 23, 54) : BrightRed;
        using (var gradient = new LinearGradientBrush(bounds, from, to, 8f))
        {
            graphics.FillRectangle(gradient, bounds);
        }

        float unit = bounds.Height / 135f;
        GraphicsState saved = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TranslateTransform(bounds.Right - 79 * unit, bounds.Top + 69 * unit);
        graphics.ScaleTransform(unit, unit);
        DrawRings(graphics, new PointF(0, 0), 46, 16, 3);
        DrawRemote(graphics, new PointF(-2, 0), 1.08f);
        graphics.Restore(saved);
    }

    private static void DrawRings(Graphics graphics, PointF center, float firstRadius, float spacing, int count)
    {
        using (var fill = new SolidBrush(Color.FromArgb(22, Color.White)))
        using (var pen = new Pen(Color.FromArgb(60, Color.White), 1.25f))
        {
            graphics.FillEllipse(fill, center.X - firstRadius, center.Y - firstRadius, firstRadius * 2, firstRadius * 2);
            for (int i = 0; i < count; i++)
            {
                float radius = firstRadius + i * spacing;
                graphics.DrawEllipse(pen, center.X - radius, center.Y - radius, radius * 2, radius * 2);
            }
        }
    }

    private static void DrawRemote(Graphics graphics, PointF center, float scale)
    {
        GraphicsState saved = graphics.Save();
        graphics.TranslateTransform(center.X, center.Y);
        graphics.RotateTransform(20f);
        graphics.ScaleTransform(scale, scale);

        using (GraphicsPath shadow = Rounded(new RectangleF(-16, -35, 38, 76), 13))
        using (GraphicsPath body = Rounded(new RectangleF(-19, -38, 38, 76), 13))
        using (var shadowBrush = new SolidBrush(Color.FromArgb(80, 113, 0, 25)))
        using (var redBrush = new SolidBrush(Red))
        using (var redPen = new Pen(Red, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            graphics.FillPath(shadowBrush, shadow);
            graphics.FillPath(Brushes.White, body);
            graphics.FillEllipse(redBrush, -3.2f, -27, 6.4f, 6.4f);
            graphics.DrawEllipse(redPen, -10.5f, -14, 21, 21);
            graphics.FillEllipse(redBrush, -2.6f, -6.1f, 5.2f, 5.2f);
            graphics.DrawLine(redPen, -8, 17, -2.5f, 17);
            graphics.DrawLine(redPen, 2.5f, 17, 8, 17);
            graphics.DrawLine(redPen, -5, 25, 5, 25);
        }

        graphics.Restore(saved);
    }
}

#if BUILD_ICON
// Compile this file with BUILD_ICON to regenerate the standalone icon from the window artwork.
internal static class MtsRemoteIconBuilder
{
    private static void Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
        byte[][] frames = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            int size = sizes[i];
            using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (var stream = new MemoryStream())
            {
                MtsRemoteArtwork.DrawIcon(graphics, size);
                bitmap.Save(stream, ImageFormat.Png);
                frames[i] = stream.ToArray();
            }
        }

        using (var writer = new BinaryWriter(File.Create(args[0])))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dimension = (byte)(sizes[i] % 256);
                writer.Write(dimension);
                writer.Write(dimension);
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(frames[i].Length);
                writer.Write(offset);
                offset += frames[i].Length;
            }

            foreach (byte[] frame in frames)
            {
                writer.Write(frame);
            }
        }
    }
}
#endif

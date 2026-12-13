using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class MtsRemoteMapper
{
    private const int WmSysCommand = 0x0112;
    private const int ScMaximize = 0xF030;
    private const int WmCaptionDrag = 0x00A1;
    private readonly string themeSettingsPath;
    private Size roundedWindowSize;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    protected override CreateParams CreateParams
    {
        get
        {
            const int systemMenu = 0x00080000, minimizeBox = 0x00020000, maximizeBox = 0x00010000;
            CreateParams parameters = base.CreateParams;
            parameters.Style = (parameters.Style | systemMenu | minimizeBox) & ~maximizeBox;
            return parameters;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateWindowCorners();
    }

    protected override void OnResize(EventArgs e)
    {
        if (themeReveal != null) themeReveal.Dispose();
        base.OnResize(e);
        UpdateWindowCorners();
    }

    private void UpdateWindowCorners()
    {
        if (!IsHandleCreated || Disposing || WindowState == FormWindowState.Minimized) return;

        Size size = Size;
        if (size == roundedWindowSize && Region != null) return;

        int radius = Math.Min(ScaleWindowUnit(17), Math.Min(size.Width, size.Height) / 2);
        if (radius <= 0) return;

        roundedWindowSize = size;
        using (GraphicsPath path = MtsRemoteArtwork.Rounded(new Rectangle(Point.Empty, size), radius))
        {
            Region = new Region(path);
        }
    }

    private int ScaleWindowUnit(int value)
    {
        return (int)Math.Round(value * (DeviceDpi / 96f));
    }

    private void BeginWindowDrag()
    {
        const int captionArea = 2;
        Point cursor = Cursor.Position;
        int position = unchecked((int)((uint)(ushort)cursor.X | ((uint)(ushort)cursor.Y << 16)));
        ReleaseCapture();
        SendMessage(Handle, WmCaptionDrag, new IntPtr(captionArea), new IntPtr(position));
    }

    private static Palette GetPalette(Control control)
    {
        var window = control.FindForm() as MtsRemoteMapper;
        return window != null ? window.palette : Palette.Light;
    }

    private void ApplyTheme(bool dark)
    {
        palette = dark ? Palette.Dark : Palette.Light;
        BackColor = palette.Canvas;
        ForeColor = palette.Ink;
        statusDetail.ForeColor = palette.Muted;
        windowBar.UpdateThemeButton();
        Invalidate(true);
    }

    private static string ThemePath()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MtsRemoteMapper", "theme.txt");
    }

    private static string ReadPreference(string path)
    {
        try { return File.ReadAllText(path); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static void WritePreference(string path, string value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, value);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class Palette
    {
        public static readonly Palette Light = new Palette(false,
            0xFAF6F7, 0xFFFFFF, 0x281E23, 0x6C565F, 0xEFE2E7, 0xFCEBF0, 0xA90030, 0x331523);
        public static readonly Palette Dark = new Palette(true,
            0x19151B, 0x241E26, 0xFCF1F4, 0xC8B2BD, 0x3D303B, 0x402431, 0xFFB7CB, 0x211822);

        public readonly bool IsDark;
        public readonly Color Canvas, Surface, Ink, Muted, Line, Tint, AccentText, Chrome;

        private Palette(bool dark, int canvas, int surface, int ink, int muted, int line, int tint, int accent, int chrome)
        {
            IsDark = dark;
            Canvas = Opaque(canvas);
            Surface = Opaque(surface);
            Ink = Opaque(ink);
            Muted = Opaque(muted);
            Line = Opaque(line);
            Tint = Opaque(tint);
            AccentText = Opaque(accent);
            Chrome = Opaque(chrome);
        }

        private static Color Opaque(int rgb)
        {
            return Color.FromArgb(unchecked((int)0xFF000000) | rgb);
        }
    }

    private enum WindowGlyph { Theme, Minimize, Close }

    private sealed class WindowBar : Panel
    {
        private readonly MtsRemoteMapper owner;
        private readonly ToolTip hint = new ToolTip();
        private readonly WindowButton themeButton;

        public Point ThemeCenter
        {
            get
            {
                var center = new Point(themeButton.Width / 2, themeButton.Height / 2);
                return owner.PointToClient(themeButton.PointToScreen(center));
            }
        }

        public WindowBar(MtsRemoteMapper owner)
        {
            this.owner = owner;
            AccessibleName = "Панель окна";
            DoubleBuffered = true;
            ResizeRedraw = true;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Right, BackColor = Color.Transparent, WrapContents = false,
                Width = 125, Padding = new Padding(0, 6, 5, 6), Margin = Padding.Empty
            };
            Controls.Add(buttons);
            themeButton = AddButton(buttons, WindowGlyph.Theme, "Тёмная тема", owner.ToggleTheme);
            AddButton(buttons, WindowGlyph.Minimize, "Свернуть", delegate { owner.WindowState = FormWindowState.Minimized; });
            AddButton(buttons, WindowGlyph.Close, "Закрыть в трей", owner.Close);
        }

        private WindowButton AddButton(Control parent, WindowGlyph glyph, string name, Action action)
        {
            var button = new WindowButton(glyph) { AccessibleName = name };
            button.Click += delegate { action(); };
            hint.SetToolTip(button, name);
            parent.Controls.Add(button);
            return button;
        }

        public void UpdateThemeButton()
        {
            themeButton.Alternate = owner.palette.IsDark;
            themeButton.AccessibleName = themeButton.Alternate ? "Светлая тема" : "Тёмная тема";
            hint.SetToolTip(themeButton, themeButton.AccessibleName);
            themeButton.Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(owner.palette.Chrome);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int iconSize = owner.ScaleWindowUnit(23);
            var saved = e.Graphics.Save();
            e.Graphics.TranslateTransform(owner.ScaleWindowUnit(13), (Height - iconSize) / 2f);
            MtsRemoteArtwork.DrawIcon(e.Graphics, iconSize);
            e.Graphics.Restore(saved);
            TextRenderer.DrawText(e.Graphics, AppName, Font,
                new Rectangle(owner.ScaleWindowUnit(43), 0, owner.ScaleWindowUnit(180), Height), Color.White,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Clicks == 1) owner.BeginWindowDrag();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) hint.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class WindowButton : Button
    {
        private readonly WindowGlyph glyph;
        private bool hot;
        public bool Alternate { get; set; }

        public WindowButton(WindowGlyph glyph)
        {
            this.glyph = glyph;
            Size = new Size(38, 31);
            Margin = new Padding(1, 0, 1, 0);
            FlatStyle = FlatStyle.Flat;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(GetPalette(this).Chrome);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (hot)
            {
                using (var hover = new SolidBrush(glyph == WindowGlyph.Close ? MtsRemoteArtwork.Red : Color.FromArgb(25, Color.White)))
                using (var shape = MtsRemoteArtwork.Rounded(new RectangleF(1, 1, Width - 2, Height - 2), 8))
                {
                    e.Graphics.FillPath(hover, shape);
                }
            }

            var saved = e.Graphics.Save();
            float scale = Height / 31f;
            e.Graphics.TranslateTransform(Width / 2f, Height / 2f);
            e.Graphics.ScaleTransform(scale, scale);
            using (var pen = new Pen(Color.White, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var brush = new SolidBrush(Color.White))
            {
                switch (glyph)
                {
                    case WindowGlyph.Theme:
                        if (Alternate) DrawSun(e.Graphics, pen);
                        else DrawMoon(e.Graphics, brush);
                        break;
                    case WindowGlyph.Minimize: e.Graphics.DrawLine(pen, -5, 2, 5, 2); break;
                    case WindowGlyph.Close:
                        e.Graphics.DrawLine(pen, -4, -4, 4, 4);
                        e.Graphics.DrawLine(pen, 4, -4, -4, 4);
                        break;
                }
            }
            e.Graphics.Restore(saved);

            if (Focused && ShowFocusCues)
            {
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
            }
        }

        private static void DrawSun(Graphics graphics, Pen pen)
        {
            graphics.DrawEllipse(pen, -3, -3, 6, 6);
            for (int i = 0; i < 8; i++)
            {
                graphics.DrawLine(pen, 0, -5.4f, 0, -7.1f);
                graphics.RotateTransform(45);
            }
        }

        private static void DrawMoon(Graphics graphics, Brush brush)
        {
            using (var moon = new GraphicsPath())
            {
                moon.AddBezier(0, -6, -4, -6.5f, -6.5f, -3.2f, -6.5f, 0.3f);
                moon.AddBezier(-6.5f, 0.3f, -6.5f, 5.8f, 1, 8.5f, 5.5f, 2.8f);
                moon.AddBezier(5.5f, 2.8f, 0.5f, 4.4f, -2.6f, -1.5f, 0, -6);
                moon.CloseFigure();
                graphics.FillPath(brush, moon);
            }
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class MtsRemoteMapper
{
    private ThemeReveal themeReveal;

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);

    private void ToggleTheme()
    {
        const uint getClientAreaAnimation = 0x1042;
        int enabled;
        bool dark = !palette.IsDark;
        if (!Visible || WindowState == FormWindowState.Minimized ||
            !SystemParametersInfo(getClientAreaAnimation, 0, out enabled, 0) || enabled == 0)
        {
            if (themeReveal != null) themeReveal.Dispose();
            ApplyTheme(dark);
        }
        else if (themeReveal != null)
        {
            ApplyTheme(dark);
            themeReveal.Reverse();
        }
        else
        {
            themeReveal = new ThemeReveal(this);
            try
            {
                themeReveal.Start(dark);
            }
            catch (Exception ex)
            {
                themeReveal.Dispose();
                if (!(ex is ExternalException || ex is ArgumentException || ex is OutOfMemoryException)) throw;
                ApplyTheme(dark);
            }
        }
        WritePreference(themeSettingsPath, dark ? "dark" : "light");
    }

    private sealed class ThemeReveal : Control
    {
        private const double DurationMs = 340;
        private readonly MtsRemoteMapper owner;
        private readonly Timer timer = new Timer { Interval = 15 };
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Point center;
        private readonly float radius;
        private Bitmap before;
        private TextureBrush after;
        private double progress;
        private int direction = 1;

        public ThemeReveal(MtsRemoteMapper owner)
        {
            this.owner = owner;
            Bounds = owner.ClientRectangle;
            center = owner.windowBar.ThemeCenter;
            double dx = Math.Max(center.X, Width - center.X);
            double dy = Math.Max(center.Y, Height - center.Y);
            radius = (float)Math.Sqrt(dx * dx + dy * dy) + 2;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.Opaque, true);
            DoubleBuffered = true;
            timer.Tick += Advance;
        }

        public void Start(bool dark)
        {
            // Render both palettes once at identical coordinates, keeping text still.
            before = Snapshot();
            owner.Controls.Add(this);
            BringToFront();
            Update();
            owner.ApplyTheme(dark);
            using (Bitmap target = Snapshot()) after = new TextureBrush(target, WrapMode.Clamp);
            clock.Start();
            timer.Start();
        }

        private Bitmap Snapshot()
        {
            var image = new Bitmap(Width, Height, PixelFormat.Format32bppRgb);
            try
            {
                owner.root.DrawToBitmap(image, ClientRectangle);
                return image;
            }
            catch
            {
                image.Dispose();
                throw;
            }
        }

        public void Reverse()
        {
            direction = -direction;
            clock.Restart();
        }

        private void Advance(object sender, EventArgs e)
        {
            progress += direction * clock.Elapsed.TotalMilliseconds / DurationMs;
            clock.Restart();
            if (progress <= 0 || progress >= 1) Dispose();
            else Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImageUnscaled(before, 0, 0);
            if (after == null || progress <= 0) return;
            float r = radius * (float)(progress * progress * (3 - 2 * progress));
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(after, center.X - r, center.Y - r, 2 * r, 2 * r);
        }

        protected override void WndProc(ref Message message)
        {
            // Pass clicks through to the real buttons, including another theme switch.
            const int wmNcHitTest = 0x0084, htTransparent = -1;
            if (message.Msg == wmNcHitTest) { message.Result = new IntPtr(htTransparent); return; }
            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                owner.themeReveal = null;
                timer.Dispose();
                if (before != null) before.Dispose();
                if (after != null) after.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

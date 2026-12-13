using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class MtsRemoteMapper
{
    private sealed class ModeToast : NativeWindow, IDisposable
    {
        private const int DesignWidth = 356;
        private const int DesignHeight = 104;
        private const uint NoActivate = 0x0010;
        private const uint KeepPositionAndSize = 0x0003;
        private const uint KeepZOrder = 0x0004;
        private const uint ShowWindow = 0x0040;
        private const uint HideWindow = 0x0080;
        private readonly Timer hideTimer = new Timer { Interval = 2400 };

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        public ModeToast()
        {
            hideTimer.Tick += delegate
            {
                hideTimer.Stop();
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, NoActivate | HideWindow | KeepPositionAndSize | KeepZOrder);
            };
        }

        public bool ShowMode(bool mouse, Palette colors, int dpi)
        {
            if (Handle == IntPtr.Zero)
            {
                const int popup = unchecked((int)0x80000000);
                const int layeredNoActivateToolWindow = 0x080800A0; // Layered, click-through, and excluded from Alt+Tab.
                CreateHandle(new CreateParams { Caption = AppName, Style = popup, ExStyle = layeredNoActivateToolWindow });
            }

            float scale = dpi / 96f;
            var size = new Size((int)Math.Ceiling(DesignWidth * scale), (int)Math.Ceiling(DesignHeight * scale));
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            int margin = (int)Math.Round(10 * scale);
            var destination = new Point(work.Right - size.Width - margin, work.Bottom - size.Height - margin);
            if (!MtsRemoteLayer.Paint(Handle, size, destination, delegate(Graphics graphics)
            {
                graphics.ScaleTransform(scale, scale);
                DrawCard(graphics, mouse, colors);
            }) ||
                !SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, NoActivate | ShowWindow | KeepPositionAndSize))
            {
                return false;
            }

            hideTimer.Stop();
            hideTimer.Start();
            return true;
        }

        public static void DrawCard(Graphics graphics, bool mouse, Palette colors)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var card = new RectangleF(9, 6, 338, 85);

            for (int i = 7; i >= 1; i--)
            {
                var shadow = RectangleF.Inflate(card, i, i);
                shadow.Offset(0, 4);
                using (GraphicsPath path = MtsRemoteArtwork.Rounded(shadow, 17 + i))
                using (var fill = new SolidBrush(Color.FromArgb(7, 29, 11, 24)))
                    graphics.FillPath(fill, path);
            }

            using (GraphicsPath path = MtsRemoteArtwork.Rounded(card, 17))
            using (var fill = new SolidBrush(colors.Surface))
            using (var outline = new Pen(colors.Line, 1))
            {
                graphics.FillPath(fill, path);
                graphics.DrawPath(outline, path);
            }

            GraphicsState saved = graphics.Save();
            graphics.TranslateTransform(24, 23);
            MtsRemoteArtwork.DrawIcon(graphics, 50);
            graphics.Restore(saved);

            using (var title = new Font("Segoe UI", 17, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var detail = new Font("Segoe UI", 13, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var ink = new SolidBrush(colors.Ink))
            using (var muted = new SolidBrush(colors.Muted))
            {
                graphics.DrawString(mouse ? "Режим мыши" : "Режим клавиатуры", title, ink, 84, 26, StringFormat.GenericTypographic);
                graphics.DrawString(mouse ? "Кольцо двигает курсор" : "Кольцо работает как стрелки",
                    detail, muted, 84, 52, StringFormat.GenericTypographic);
            }
        }

        public void Dispose()
        {
            hideTimer.Dispose();
            DestroyHandle();
        }
    }
}

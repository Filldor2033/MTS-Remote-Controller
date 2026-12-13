using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class MtsRemoteMapper
{
    private enum TrayGlyph { Open, Mode, Connection, Exit }

    private sealed class TrayMenu : ContextMenuStrip
    {
        private const int ExtendedStyle = -20;
        private const int LayeredWindow = 0x00080000;
        private const int MenuWidth = 248;
        private const int FadeDuration = 110;
        private readonly TrayMenuRenderer style = new TrayMenuRenderer();
        private readonly Timer frameTimer = new Timer { Interval = 16 };
        private readonly Stopwatch openingFade = new Stopwatch();
        private bool layerActive;
        private bool paintingLayer;
        private Size paintedSize;
        private ToolStripItem paintedSelection;
        private byte paintedOpacity;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr window, int index, int value);

        public TrayMenu()
        {
            Renderer = style;
            ShowImageMargin = false;
            ShowCheckMargin = false;
            DropShadowEnabled = false;
            Padding = new Padding(6);
            Font = new Font("Segoe UI", 9.5f);
            frameTimer.Tick += delegate { RefreshLayer(); };
        }

        public ToolStripMenuItem AddAction(string label, TrayGlyph glyph, EventHandler action)
        {
            var item = new ToolStripMenuItem(label)
            {
                Tag = glyph, Padding = new Padding(0, 7, 0, 7), Margin = new Padding(0, 1, 0, 1)
            };
            item.Click += action;
            Items.Add(item);
            return item;
        }

        public void SetDarkTheme(bool dark)
        {
            style.IsDark = dark;
            BackColor = style.Surface;
            ForeColor = style.Ink;
            Invalidate();
        }

        protected override Size MaxItemSize
        {
            get
            {
                Size size = base.MaxItemSize;
                size.Width = Math.Max(size.Width, (int)Math.Round(MenuWidth * DeviceDpi / 96f));
                return size;
            }
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            Region = null;
            int current = GetWindowLong(Handle, ExtendedStyle);
            SetWindowLong(Handle, ExtendedStyle, current | LayeredWindow);
            layerActive = true;
            paintedSize = Size.Empty;
            if (SystemInformation.IsMenuAnimationEnabled) openingFade.Restart();
            RefreshLayer();
            if (layerActive) frameTimer.Start();
        }

        protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
        {
            DisableLayer();
            base.OnClosed(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (layerActive) RefreshLayer();
            else base.OnPaint(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisableLayer();
                frameTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private void RefreshLayer()
        {
            if (!layerActive || paintingLayer || !IsHandleCreated || !Visible) return;

            ToolStripItem selected = null;
            foreach (ToolStripItem item in Items)
            {
                if (!item.Selected) continue;
                selected = item;
                break;
            }

            byte opacity = openingFade.IsRunning ? MenuOpacity(openingFade.ElapsedMilliseconds) : byte.MaxValue;
            if (opacity == byte.MaxValue) openingFade.Reset();
            if (Size == paintedSize && selected == paintedSelection && opacity == paintedOpacity) return;

            paintingLayer = true;
            paintedSize = Size;
            paintedSelection = selected;
            paintedOpacity = opacity;
            bool painted;
            try
            {
                painted = MtsRemoteLayer.Paint(Handle, Size, Location, delegate(Graphics graphics)
                {
                    style.DrawMenu(graphics, this);
                }, opacity);
            }
            finally { paintingLayer = false; }
            if (painted) return;

            DisableLayer();
            int radius = Math.Min((int)Math.Round(11 * DeviceDpi / 96f), Math.Min(Width, Height) / 2);
            if (radius <= 0) return;

            using (var path = MtsRemoteArtwork.Rounded(ClientRectangle, radius))
            {
                Region = new Region(path);
            }

            Invalidate();
        }

        private static byte MenuOpacity(long elapsedMilliseconds)
        {
            if (elapsedMilliseconds >= FadeDuration) return byte.MaxValue;

            double remaining = 1.0 - elapsedMilliseconds / (double)FadeDuration;
            return (byte)Math.Round(byte.MaxValue - 145 * remaining * remaining);
        }

        private void DisableLayer()
        {
            if (!layerActive) return;
            layerActive = false;
            frameTimer.Stop();
            openingFade.Reset();
            if (!IsHandleCreated) return;

            int current = GetWindowLong(Handle, ExtendedStyle);
            SetWindowLong(Handle, ExtendedStyle, current & ~LayeredWindow);
        }
    }

    private sealed class TrayMenuRenderer : ToolStripRenderer
    {
        public bool IsDark { get; set; }
        public Color Surface { get { return IsDark ? Color.FromArgb(28, 26, 33) : Color.White; } }
        public Color Ink { get { return IsDark ? Color.FromArgb(244, 241, 245) : Color.FromArgb(37, 37, 45); } }
        private Color Outline { get { return IsDark ? Color.FromArgb(67, 63, 74) : Color.FromArgb(221, 223, 229); } }
        private Color Muted { get { return IsDark ? Color.FromArgb(141, 135, 152) : Color.FromArgb(126, 128, 138); } }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Surface);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var bounds = Rectangle.Inflate(e.ToolStrip.ClientRectangle, -1, -1);
            float radius = Math.Min(e.ToolStrip.DeviceDpi / 96f * 11, Math.Min(bounds.Width, bounds.Height) / 2f);
            if (radius <= 0) return;

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var border = new Pen(Outline))
            using (var path = MtsRemoteArtwork.Rounded(bounds, radius))
            {
                e.Graphics.DrawPath(border, path);
            }
        }

        private Color ItemInk(ToolStripItem item)
        {
            if (!item.Enabled) return Muted;
            if (item.Selected) return IsDark ? Color.White : Color.FromArgb(9, 9, 15);
            return Ink;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            float scale = e.ToolStrip.DeviceDpi / 96f;
            Color text = ItemInk(e.Item);
            int inset = (int)Math.Round(38 * scale);
            var bounds = new Rectangle(inset, 0, Math.Max(0, e.Item.Width - inset - 8), e.Item.Height);
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, bounds, text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            DrawItemGlyph(e.Graphics, e.Item, new Rectangle(Point.Empty, e.Item.Size), text, scale);
        }

        public void DrawMenu(Graphics graphics, TrayMenu menu)
        {
            float scale = menu.DeviceDpi / 96f;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var frame = new RectangleF(1.5f * scale, 0.75f * scale, menu.Width - 3 * scale, menu.Height - 3.25f * scale);
            float radius = Math.Min(12 * scale, Math.Min(frame.Width, frame.Height) / 2f);
            if (radius <= 0) return;

            var shadow = frame;
            shadow.Offset(0, 1.5f * scale);
            using (var edge = new Pen(Outline, scale))
            using (var surface = new SolidBrush(Surface))
            using (var shadowFill = new SolidBrush(Color.FromArgb(44, Color.Black)))
            using (var shadowPath = MtsRemoteArtwork.Rounded(shadow, radius))
            using (var framePath = MtsRemoteArtwork.Rounded(frame, radius))
            {
                graphics.FillPath(shadowFill, shadowPath);
                graphics.FillPath(surface, framePath);
                graphics.DrawPath(edge, framePath);
            }

            using (var format = new StringFormat(StringFormat.GenericDefault)
            {
                LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            })
            {
                Rectangle content = Rectangle.Round(RectangleF.Inflate(frame, -2 * scale, -1.5f * scale));
                int sideInset = (int)Math.Ceiling(3.5f * scale);
                content.X = sideInset;
                content.Width = Math.Max(0, menu.ClientSize.Width - 2 * sideInset);
                foreach (ToolStripItem item in menu.Items)
                {
                    if (!item.Available) continue;

                    Rectangle bounds = Rectangle.Intersect(item.Bounds, content);
                    if (bounds.IsEmpty) continue;
                    Color ink = ItemInk(item);
                    DrawItemGlyph(graphics, item, bounds, ink, scale);
                    var textBounds = new RectangleF(bounds.Left + 38 * scale, bounds.Top,
                        Math.Max(0, bounds.Width - 50 * scale), bounds.Height);
                    using (var font = new Font(item.Font.FontFamily, item.Font.SizeInPoints * (96f / 72f) * scale,
                        item.Font.Style, GraphicsUnit.Pixel))
                    using (var brush = new SolidBrush(ink))
                    {
                        graphics.DrawString(item.Text, font, brush, textBounds, format);
                    }
                }
            }
        }

        private static void DrawItemGlyph(Graphics graphics, ToolStripItem item, Rectangle bounds, Color ink, float scale)
        {
            if (!(item.Tag is TrayGlyph)) return;

            const int oversample = 4;
            int size = (int)Math.Round(20 * scale);
            int highSize = size * oversample;
            using (var image = new Bitmap(highSize, highSize, PixelFormat.Format32bppPArgb))
            {
                using (Graphics high = Graphics.FromImage(image))
                using (var stroke = new Pen(ink, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    high.SmoothingMode = SmoothingMode.AntiAlias;
                    high.TranslateTransform(highSize / 2f, highSize / 2f);
                    high.ScaleTransform(highSize / 17f, highSize / 17f);
                    DrawGlyph(high, stroke, (TrayGlyph)item.Tag);
                }

                GraphicsState saved = graphics.Save();
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                var target = new Rectangle(bounds.Left + (int)Math.Round(20 * scale) - size / 2,
                    bounds.Top + (bounds.Height - size) / 2, size, size);
                graphics.DrawImage(image, target, 0, 0, highSize, highSize, GraphicsUnit.Pixel);
                graphics.Restore(saved);
            }
        }

        private static void DrawGlyph(Graphics graphics, Pen stroke, TrayGlyph glyph)
        {
            switch (glyph)
            {
                case TrayGlyph.Open:
                    graphics.DrawRectangle(stroke, -6, -5, 12, 10);
                    graphics.DrawLine(stroke, -6, -2, 6, -2);
                    break;
                case TrayGlyph.Mode:
                    graphics.DrawLine(stroke, -6, -2.5f, 6, -2.5f);
                    graphics.DrawLine(stroke, -6, 2.5f, 6, 2.5f);
                    graphics.DrawLines(stroke, new[] { new PointF(3, -5.5f), new PointF(6, -2.5f), new PointF(3, 0.5f) });
                    graphics.DrawLines(stroke, new[] { new PointF(-3, -0.5f), new PointF(-6, 2.5f), new PointF(-3, 5.5f) });
                    break;
                case TrayGlyph.Connection:
                    graphics.DrawArc(stroke, -6, -6, 12, 12, -55, 290);
                    graphics.DrawLine(stroke, 0, -7, 0, 0);
                    break;
                case TrayGlyph.Exit:
                    graphics.DrawLines(stroke, new[] { new PointF(-1, -6), new PointF(-6, -6),
                        new PointF(-6, 6), new PointF(-1, 6) });
                    graphics.DrawLine(stroke, -2, 0, 6, 0);
                    graphics.DrawLines(stroke, new[] { new PointF(3, -3), new PointF(6, 0), new PointF(3, 3) });
                    break;
            }
        }
    }
}

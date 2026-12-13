using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed partial class MtsRemoteMapper
{
    private Palette palette = Palette.Light;
    private WindowBar windowBar;
    private readonly TableLayoutPanel root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty };

    private readonly Label statusTitle = new Label();
    private readonly Label statusDetail = new Label();
    private readonly Panel statusDot = new Panel();
    private readonly ActionButton toggle = new ActionButton();
    private readonly KeyBadge arrowBadge = new KeyBadge { ShowDirectionKeys = true };
    private readonly OkKeyButton okBadge = new OkKeyButton();

    private enum StatusTone { Idle, BluetoothConnected, Waiting, Ready, Error }

    private void BuildView()
    {
        Text = AppName;
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 9F);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(522, 483);

        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        windowBar = new WindowBar(this) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        root.Controls.Add(windowBar, 0, 0);
        var page = new TableLayoutPanel { ColumnCount = 1, Margin = Padding.Empty, Dock = DockStyle.Fill };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 135));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(page, 0, 1);

        var header = new Header { Dock = DockStyle.Fill, Margin = Padding.Empty };
        page.Controls.Add(header, 0, 0);
        header.Controls.Add(new Label
        {
            Text = AppName,
            Location = new Point(24, 30),
            Font = new Font(Font.FontFamily, 21F, FontStyle.Bold),
            AutoSize = true,
            BackColor = Color.Transparent,
            ForeColor = Color.White
        });
        header.Controls.Add(new Label
        {
            Text = "Управление Windows по Bluetooth",
            Location = new Point(29, 82),
            Font = new Font(Font.FontFamily, 10.5F),
            AutoSize = true,
            BackColor = Color.Transparent,
            ForeColor = Color.White
        });

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty, Padding = new Padding(22, 16, 22, 18)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        page.Controls.Add(body, 0, 1);

        body.Controls.Add(BuildStatusCard(), 0, 0);
        body.Controls.Add(BuildKeyCard(), 0, 1);

        toggle.Dock = DockStyle.Fill;
        toggle.Margin = Padding.Empty;
        toggle.Font = new Font(Font.FontFamily, 11F, FontStyle.Bold);
        toggle.Enabled = false;
        toggle.Click += delegate { ToggleMapping(); };
        body.Controls.Add(toggle, 0, 2);
        ApplyTheme(ReadPreference(themeSettingsPath) == "dark");
        UpdateModeBadges();
        ShowIdle();
    }

    private Control BuildStatusCard()
    {
        var card = new Card { Margin = new Padding(0, 0, 0, 11) };
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(15, 10, 14, 8), ColumnCount = 2
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 20));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(content);

        statusDot.BackColor = Color.Transparent;
        statusDot.Size = new Size(12, 12);
        statusDot.Anchor = AnchorStyles.Left;
        statusDot.Margin = Padding.Empty;
        statusDot.Paint += delegate(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(statusDot.ForeColor))
            {
                e.Graphics.FillEllipse(fill, 1, 1, statusDot.Width - 2, statusDot.Height - 2);
            }
        };
        content.Controls.Add(statusDot, 0, 0);

        statusTitle.Dock = DockStyle.Fill;
        statusTitle.Margin = Padding.Empty;
        statusTitle.BackColor = Color.Transparent;
        statusTitle.Font = new Font(Font.FontFamily, 11F, FontStyle.Bold);
        statusTitle.TextAlign = ContentAlignment.MiddleLeft;
        content.Controls.Add(statusTitle, 1, 0);

        statusDetail.Dock = DockStyle.Fill;
        statusDetail.Margin = Padding.Empty;
        statusDetail.BackColor = Color.Transparent;
        content.Controls.Add(statusDetail, 1, 1);
        return card;
    }

    private Control BuildKeyCard()
    {
        var card = new Card { Margin = new Padding(0, 0, 0, 13) };
        var keys = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(15, 6, 15, 6), ColumnCount = 2
        };
        keys.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        keys.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 151));
        card.Controls.Add(keys);

        string[] labels = { "Стрелки на кольце", "OK", "Канал + / Канал −" };
        string[] output = { "↑   ↓   ←   →", "Enter", "Page Up / Down" };
        for (int i = 0; i < labels.Length; i++)
        {
            keys.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / labels.Length));
            keys.Controls.Add(new Label
            {
                Text = labels[i], Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent
            }, 0, i);
            Control badge = i == 0 ? (Control)arrowBadge : i == 1 ? (Control)okBadge : new KeyBadge();
            badge.Text = output[i];
            badge.Font = new Font(Font.FontFamily, 9.5F, FontStyle.Bold);
            keys.Controls.Add(badge, 1, i);
        }

        okBadge.Click += delegate
        {
            if (mouseMode) return;
            keyboardOkKey = keyboardOkKey == Keys.Enter ? Keys.Space : Keys.Enter;
            UpdateModeBadges();
            WritePreference(okKeySettingsPath, okBadge.Text);
        };

        return card;
    }

    private void UpdateModeBadges()
    {
        arrowBadge.ShowDirectionKeys = !mouseMode;
        arrowBadge.Text = mouseMode ? "Движение курсора" : "↑   ↓   ←   →";
        okBadge.Text = mouseMode ? "Левый клик" : keyboardOkKey == Keys.Space ? "Space" : "Enter";
        okBadge.AccessibleName = mouseMode ? "OK на пульте выполняет левый клик" :
            "OK на пульте отправляет " + okBadge.Text + ". Нажми, чтобы сменить назначение.";
        okBadge.Enabled = !mouseMode;
        okBadge.Cursor = mouseMode ? Cursors.Default : Cursors.Hand;
        arrowBadge.Invalidate();
    }

    private void SetStatus(string title, string detail, StatusTone tone)
    {
        if (statusTitle.Text == title && statusDetail.Text == detail)
        {
            return;
        }

        statusTitle.Text = title;
        statusDetail.Text = detail;
        statusDot.ForeColor = tone == StatusTone.Ready || tone == StatusTone.BluetoothConnected ? Color.FromArgb(18, 123, 80) :
            tone == StatusTone.Idle ? Color.FromArgb(137, 110, 119) : MtsRemoteArtwork.Red;
        statusDot.Invalidate();
        toggle.Secondary = tone != StatusTone.Idle && tone != StatusTone.BluetoothConnected;
        toggle.Invalidate();
    }

    private sealed class Header : Panel
    {
        public Header()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Width > 0 && Height > 0)
            {
                MtsRemoteArtwork.DrawHeader(e.Graphics, ClientRectangle, GetPalette(this).IsDark);
            }
        }
    }

    private sealed class Card : Panel
    {
        public Card()
        {
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Palette colors = GetPalette(this);
            e.Graphics.Clear(colors.Canvas);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = MtsRemoteArtwork.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 14))
            using (var border = new Pen(colors.Line))
            using (var fill = new SolidBrush(colors.Surface))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }
    }

    private sealed class KeyBadge : Label
    {
        private static readonly int[] ArrowAngles = { 0, 180, -90, 90 };
        public bool ShowDirectionKeys { get; set; }

        public KeyBadge()
        {
            AutoSize = false;
            Size = new Size(133, 24);
            Anchor = AnchorStyles.Right;
            Margin = Padding.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette colors = GetPalette(this);
            e.Graphics.Clear(colors.Surface);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (ShowDirectionKeys)
            {
                DrawDirectionKeys(e.Graphics, colors);
                return;
            }

            PaintBadge(e.Graphics, ClientRectangle, colors, Text, Font, false);
        }

        private void DrawDirectionKeys(Graphics graphics, Palette colors)
        {
            float scale = Height / 24f;
            float gap = 4 * scale;
            float keyWidth = (Width - 3 * gap) / 4f;
            using (var fill = new SolidBrush(colors.Tint))
            using (var edge = new Pen(colors.Line, scale))
            using (var arrow = new Pen(colors.AccentText, 1.55f)
            {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
            })
            {
                for (int i = 0; i < ArrowAngles.Length; i++)
                {
                    float x = i * (keyWidth + gap);
                    using (GraphicsPath key = MtsRemoteArtwork.Rounded(
                        new RectangleF(x + 0.5f, 0.5f, keyWidth - 1, Height - 1), 6 * scale))
                    {
                        graphics.FillPath(fill, key);
                        graphics.DrawPath(edge, key);
                    }

                    GraphicsState saved = graphics.Save();
                    graphics.TranslateTransform(x + keyWidth / 2f, Height / 2f);
                    graphics.ScaleTransform(scale, scale);
                    graphics.RotateTransform(ArrowAngles[i]);
                    graphics.DrawLine(arrow, 0, -5, 0, 5);
                    graphics.DrawLines(arrow, new[] { new PointF(-3.3f, -1.6f), new PointF(0, -5), new PointF(3.3f, -1.6f) });
                    graphics.Restore(saved);
                }
            }
        }
    }

    private static void PaintBadge(Graphics graphics, Rectangle bounds, Palette colors, string text, Font font, bool highlight)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath pill = MtsRemoteArtwork.Rounded(Rectangle.Inflate(bounds, -1, -1), 8))
        using (var fill = new SolidBrush(colors.Tint))
        {
            graphics.FillPath(fill, pill);
            if (highlight)
            {
                using (var edge = new Pen(colors.AccentText)) graphics.DrawPath(edge, pill);
            }
        }

        TextRenderer.DrawText(graphics, text, font, bounds, colors.AccentText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private sealed class OkKeyButton : Button
    {
        private bool hot;

        public OkKeyButton()
        {
            Size = new Size(133, 24);
            Anchor = AnchorStyles.Right;
            Margin = Padding.Empty;
            FlatStyle = FlatStyle.Flat;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette colors = GetPalette(this);
            e.Graphics.Clear(colors.Surface);
            PaintBadge(e.Graphics, ClientRectangle, colors, Text, Font, Enabled && (hot || (Focused && ShowFocusCues)));
            if (!Enabled) return;

            float scale = Height / 24f;
            float left = Width - 20 * scale;
            float right = Width - 10 * scale;
            float middle = Height / 2f;
            using (var arrow = new Pen(colors.AccentText, 1.2f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                e.Graphics.DrawLine(arrow, left, middle, right, middle);
                e.Graphics.DrawLines(arrow, new[] { new PointF(left + 2.5f * scale, middle - 2.5f * scale),
                    new PointF(left, middle), new PointF(left + 2.5f * scale, middle + 2.5f * scale) });
                e.Graphics.DrawLines(arrow, new[] { new PointF(right - 2.5f * scale, middle - 2.5f * scale),
                    new PointF(right, middle), new PointF(right - 2.5f * scale, middle + 2.5f * scale) });
            }
        }
    }

    private sealed class ActionButton : Button
    {
        public bool Secondary { get; set; }
        private bool hot;

        public ActionButton()
        {
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hot = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hot = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette colors = GetPalette(this);
            e.Graphics.Clear(colors.Canvas);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = colors.Line;
            Color text = colors.Muted;
            if (Enabled)
            {
                fill = Secondary ? (hot ? colors.Tint : colors.Surface) : (hot ? Color.FromArgb(171, 0, 34) : MtsRemoteArtwork.Red);
                text = Secondary ? colors.AccentText : Color.White;
            }

            using (GraphicsPath path = MtsRemoteArtwork.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 11))
            using (var brush = new SolidBrush(fill))
            using (var border = new Pen(Secondary && Enabled ? colors.Line : fill))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(border, path);
            }

            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues)
            {
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -5, -5), text, fill);
            }
        }
    }
}

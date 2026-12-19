using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SAM.UI
{
    // Icon codes in the Segoe Fluent Icons / Segoe MDL2 Assets fonts.
    internal static class Glyph
    {
        public static readonly string Save = ((char)0xE74E).ToString();
        public static readonly string Refresh = ((char)0xE72C).ToString();
        public static readonly string Reset = ((char)0xE777).ToString();
        public static readonly string Schedule = ((char)0xE823).ToString();
        public static readonly string Palette = ((char)0xE790).ToString();
        public static readonly string Lock = ((char)0xE72E).ToString();
        public static readonly string Unlock = ((char)0xE785).ToString();
        public static readonly string Invert = ((char)0xE8AB).ToString();
        public static readonly string Add = ((char)0xE710).ToString();
        public static readonly string Search = ((char)0xE721).ToString();
        public static readonly string Download = ((char)0xE896).ToString();
        public static readonly string Clear = ((char)0xE711).ToString();
        public static readonly string Image = ((char)0xEB9F).ToString();
        public static readonly string System = ((char)0xE770).ToString();
        public static readonly string Light = ((char)0xE706).ToString();
        public static readonly string Dark = ((char)0xE708).ToString();
        public static readonly string Check = ((char)0xE73E).ToString();
        public static readonly string Sort = ((char)0xE8CB).ToString();
        public static readonly string Ascending = ((char)0xE74A).ToString();  // up arrow
        public static readonly string Descending = ((char)0xE74B).ToString(); // down arrow
    }

    internal static class Draw
    {
        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // Windows 11 checkbox: rounded square, accent fill with a tick when checked.
        public static void CheckBox(Graphics g, Rectangle box, bool isChecked, bool enabled, Color back, bool hover = false) =>
            CheckBox(g, box, isChecked ? 1.0 : 0.0, enabled, back, hover);

        // progress runs 0 (unchecked) to 1 (checked): the box fills with the accent first, then the
        // tick draws itself in from its short end.
        public static void CheckBox(Graphics g, Rectangle box, double progress, bool enabled, Color back, bool hover = false)
        {
            var p = Theme.Current;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(box.X, box.Y, box.Width - 1, box.Height - 1);
            double fillAmount = Math.Max(0, Math.Min(1, progress / 0.6));
            double tickAmount = Math.Max(0, Math.Min(1, (progress - 0.3) / 0.7));

            Color off = Palette.Mix(back, p.Text, hover && enabled ? 0.09 : 0.04);
            Color on = enabled == false ? p.TextDisabled : hover ? p.AccentHover : p.Accent;
            Color border = enabled ? p.TextMuted : p.TextDisabled;
            using (var path = RoundRect(rect, Theme.S(4)))
            using (var brush = new SolidBrush(Palette.Mix(off, on, fillAmount)))
            using (var pen = new Pen(Palette.Mix(border, on, fillAmount)))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            if (tickAmount <= 0)
            {
                return;
            }
            var a = new PointF(box.Left + (box.Width * 0.27f), box.Top + (box.Height * 0.52f));
            var b = new PointF(box.Left + (box.Width * 0.44f), box.Top + (box.Height * 0.69f));
            var c = new PointF(box.Left + (box.Width * 0.74f), box.Top + (box.Height * 0.33f));
            double first = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
            double second = Math.Sqrt(Math.Pow(c.X - b.X, 2) + Math.Pow(c.Y - b.Y, 2));
            double length = (first + second) * tickAmount;
            PointF Along(PointF from, PointF to, double part) =>
                new PointF(from.X + (float)((to.X - from.X) * part), from.Y + (float)((to.Y - from.Y) * part));
            var points = length <= first
                ? new[] { a, Along(a, b, length / first) }
                : new[] { a, b, Along(b, c, (length - first) / second) };
            using (var pen = new Pen(p.AccentText, Math.Max(1.6f, Theme.S(2))))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, points);
            }
        }
    }

    // A CheckBox drawn like the achievement list's checkboxes instead of the classic white square.
    internal sealed class ModernCheckBox : CheckBox
    {
        private bool _Hover;

        public ModernCheckBox()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        private static int BoxSize => Theme.S(20);
        private static int Gap => Theme.S(10);

        public override Size GetPreferredSize(Size proposedSize)
        {
            var text = TextRenderer.MeasureText(this.Text, this.Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            return new Size(
                this.Padding.Horizontal + BoxSize + Gap + text.Width,
                this.Padding.Vertical + Math.Max(BoxSize, text.Height) + Theme.S(4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);

            var area = new Rectangle(
                this.Padding.Left, this.Padding.Top,
                this.Width - this.Padding.Horizontal, this.Height - this.Padding.Vertical);
            var box = new Rectangle(area.Left, area.Top + ((area.Height - BoxSize) / 2), BoxSize, BoxSize);
            Draw.CheckBox(g, box, this._Check, this.Enabled, this.BackColor, this._Hover);

            if (this.Focused == true && this.ShowFocusCues == true)
            {
                using (var path = Draw.RoundRect(Rectangle.Inflate(box, Theme.S(3), Theme.S(3)), Theme.S(6)))
                using (var pen = new Pen(p.Accent, Math.Max(1.5f, Theme.S(2) * 0.75f)))
                {
                    g.DrawPath(pen, path);
                }
            }

            var textRect = new Rectangle(box.Right + Gap, area.Top, Math.Max(0, area.Right - box.Right - Gap), area.Height);
            TextRenderer.DrawText(g, this.Text, this.Font, textRect, this.Enabled ? this.ForeColor : p.TextDisabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseEnter(EventArgs e) { this._Hover = true; this.Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { this._Hover = false; this.Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { this.Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { this.Invalidate(); base.OnLostFocus(e); }

        // Checking fills the box and draws the tick in; unchecking reverses it.
        private static readonly TimeSpan CheckTime = TimeSpan.FromMilliseconds(220);
        private readonly System.Diagnostics.Stopwatch _CheckClock = new();
        private System.Windows.Forms.Timer _CheckTimer;
        private double _Check, _CheckFrom, _CheckTo;

        protected override void OnCheckedChanged(EventArgs e)
        {
            double target = this.Checked ? 1.0 : 0.0;
            if (SystemInformation.UIEffectsEnabled == false || this.IsHandleCreated == false || this.Visible == false)
            {
                this._CheckTimer?.Stop();
                this._Check = this._CheckTo = target;
            }
            else
            {
                this._CheckFrom = this._Check;
                this._CheckTo = target;
                this._CheckClock.Restart();
                if (this._CheckTimer == null)
                {
                    this._CheckTimer = new System.Windows.Forms.Timer { Interval = 10 };
                    this._CheckTimer.Tick += this.OnCheckTick;
                }
                this._CheckTimer.Start();
            }
            this.Invalidate();
            base.OnCheckedChanged(e);
        }

        private void OnCheckTick(object sender, EventArgs e)
        {
            double distance = Math.Max(0.001, Math.Abs(this._CheckTo - this._CheckFrom));
            double t = Math.Min(1.0, this._CheckClock.Elapsed.TotalMilliseconds / (CheckTime.TotalMilliseconds * distance));
            double eased = 1 - Math.Pow(1 - t, 3); // ease-out cubic
            this._Check = this._CheckFrom + ((this._CheckTo - this._CheckFrom) * eased);
            if (t >= 1.0)
            {
                this._Check = this._CheckTo;
                this._CheckTimer.Stop();
            }
            this.Invalidate();
        }

        // A box created already checked starts filled.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (this._CheckTimer?.Enabled != true)
            {
                this._Check = this._CheckTo = this.Checked ? 1.0 : 0.0;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this._CheckTimer?.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal enum ButtonKind
    {
        Secondary,
        Primary,
        Subtle,
        Chip,      // pill-shaped toggle (filters); accent-filled while Checked
        Danger,    // outlined in red, for destructive actions
    }

    // A flat, rounded button in the Windows 11 style, with an optional Fluent icon.
    internal class ModernButton : Button
    {
        private bool _Hover;
        private bool _Pressed;
        private ButtonKind _Kind;
        private bool _Checked;
        private string _Glyph;

        // Raised when a Chip button is toggled.
        public event EventHandler CheckedChanged;

        [DefaultValue(false)]
        public bool Checked
        {
            get => this._Checked;
            set
            {
                if (this._Checked == value)
                {
                    return;
                }
                this._Checked = value;
                this.AnimateChip();
                this.Invalidate();
                this.CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        // A Chip crossfades between its plain and accent-filled looks when toggled.
        // 0 = plain, 1 = filled.
        private static readonly TimeSpan ChipTime = TimeSpan.FromMilliseconds(167);
        private readonly System.Diagnostics.Stopwatch _ChipClock = new();
        private System.Windows.Forms.Timer _ChipTimer;
        private double _Chip, _ChipFrom, _ChipTo;

        private void AnimateChip()
        {
            double target = this._Checked ? 1.0 : 0.0;
            if (this._Kind != ButtonKind.Chip || SystemInformation.UIEffectsEnabled == false ||
                this.IsHandleCreated == false || this.Visible == false)
            {
                this._ChipTimer?.Stop();
                this._Chip = this._ChipTo = target;
                return;
            }
            this._ChipFrom = this._Chip;
            this._ChipTo = target;
            this._ChipClock.Restart();
            if (this._ChipTimer == null)
            {
                this._ChipTimer = new System.Windows.Forms.Timer { Interval = 10 };
                this._ChipTimer.Tick += this.OnChipTick;
            }
            this._ChipTimer.Start();
        }

        private void OnChipTick(object sender, EventArgs e)
        {
            double distance = Math.Max(0.001, Math.Abs(this._ChipTo - this._ChipFrom));
            double t = Math.Min(1.0, this._ChipClock.Elapsed.TotalMilliseconds / (ChipTime.TotalMilliseconds * distance));
            this._Chip = this._ChipFrom + ((this._ChipTo - this._ChipFrom) * (1 - Math.Pow(1 - t, 3))); // ease-out cubic
            if (t >= 1.0)
            {
                this._Chip = this._ChipTo;
                this._ChipTimer.Stop();
            }
            this.Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (this._ChipTimer?.Enabled != true)
            {
                this._Chip = this._ChipTo = this._Checked ? 1.0 : 0.0;
            }
        }

        // Icon character from Glyph; drawn before the text, or alone when Text is empty.
        [DefaultValue(null)]
        public string Glyph
        {
            get => this._Glyph;
            set
            {
                this._Glyph = value;
                this.Invalidate();
            }
        }

        // Content starts at the left (menu-style rows) instead of being centred.
        [DefaultValue(false)]
        public bool LeftAligned { get; set; }

        // Draws an accent tick on the right while Checked (menu-style rows).
        [DefaultValue(false)]
        public bool ShowCheck { get; set; }

        private string _Badge;

        // A short extra after the text in a softer colour, such as a count on a filter chip
        // ("Locked 3"). Only for buttons without an icon.
        [DefaultValue(null)]
        public string Badge
        {
            get => this._Badge;
            set
            {
                if (this._Badge == value)
                {
                    return;
                }
                this._Badge = value;
                this.Invalidate();
                this.Parent?.PerformLayout(this, nameof(this.Badge));
            }
        }

        private bool ShowsBadge => string.IsNullOrEmpty(this._Badge) == false && this.ShowsGlyph == false;

        private int BadgeWidth => TextRenderer.MeasureText(this._Badge, this.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;

        private System.Windows.Forms.Timer _SpinTimer;
        private System.Diagnostics.Stopwatch _SpinClock;
        private bool _Spinning;

        // Rotates the icon continuously (e.g. Refresh while a refresh is in progress).
        [DefaultValue(false)]
        public bool Spinning
        {
            get => this._Spinning;
            set
            {
                if (this._Spinning == value)
                {
                    return;
                }
                this._Spinning = value;
                if (value == true)
                {
                    this._SpinClock ??= new System.Diagnostics.Stopwatch();
                    this._SpinClock.Restart();
                    if (this._SpinTimer == null)
                    {
                        this._SpinTimer = new System.Windows.Forms.Timer { Interval = 16 };
                        this._SpinTimer.Tick += (sender, e) => this.Invalidate();
                    }
                    this._SpinTimer.Start();
                }
                else
                {
                    this._SpinTimer?.Stop();
                }
                this.Invalidate();
            }
        }

        // One full turn per second, with an ease so it reads as a spinner rather than a wheel.
        private float SpinAngle
        {
            get
            {
                double turn = (this._SpinClock?.Elapsed.TotalMilliseconds ?? 0) / 1000.0 % 1.0;
                double eased = turn < 0.5 ? 4 * turn * turn * turn : 1 - (Math.Pow((-2 * turn) + 2, 3) / 2);
                return (float)(eased * 360.0);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this._SpinTimer?.Dispose();
                this._ChipTimer?.Dispose();
                this._HoverTimer?.Dispose();
            }
            base.Dispose(disposing);
        }

        private bool ShowsGlyph => string.IsNullOrEmpty(this._Glyph) == false && Theme.HasGlyphs == true;
        private static int GlyphSize => Theme.S(16);

        protected override void OnClick(EventArgs e)
        {
            if (this._Kind == ButtonKind.Chip)
            {
                this.Checked = !this.Checked;
            }
            base.OnClick(e);
        }

        public ModernButton()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.FlatStyle = FlatStyle.Flat;
            this.UseVisualStyleBackColor = false;
            this.AutoSize = true;
            this.Margin = new Padding(0, 0, Theme.S(8), 0);
        }

        [DefaultValue(ButtonKind.Secondary)]
        public ButtonKind Kind
        {
            get => this._Kind;
            set
            {
                this._Kind = value;
                this.Invalidate();
            }
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int height = Math.Max(Theme.S(this._Kind == ButtonKind.Chip ? 30 : 34), this.Font.Height + Theme.S(14));
            bool hasText = string.IsNullOrEmpty(this.Text) == false;
            if (hasText == false && this.ShowsGlyph == true)
            {
                return new Size(height, height); // square icon button
            }

            var text = TextRenderer.MeasureText(this.Text, this.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            int width = text.Width + Theme.S(this._Kind == ButtonKind.Chip ? 28 : 32);
            if (this.ShowsBadge == true)
            {
                width += Theme.S(6) + this.BadgeWidth;
            }
            if (this.ShowsGlyph == true)
            {
                width += GlyphSize + Theme.S(8);
            }
            return new Size(width, height);
        }

        protected override void OnMouseEnter(EventArgs e) { this._Hover = true; this.AnimateHover(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { this._Hover = false; this._Pressed = false; this.AnimateHover(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { this._Pressed = true; this.Invalidate(); base.OnMouseDown(e); }

        // The hover colour fades in when the pointer arrives and out when it leaves.
        private static readonly TimeSpan HoverTime = TimeSpan.FromMilliseconds(120);
        private readonly System.Diagnostics.Stopwatch _HoverClock = new();
        private System.Windows.Forms.Timer _HoverTimer;
        private double _HoverLevel, _HoverFrom, _HoverTo;

        private void AnimateHover()
        {
            double target = this._Hover ? 1.0 : 0.0;
            if (SystemInformation.UIEffectsEnabled == false || this.IsHandleCreated == false || this.Visible == false)
            {
                this._HoverTimer?.Stop();
                this._HoverLevel = this._HoverTo = target;
                this.Invalidate();
                return;
            }
            this._HoverFrom = this._HoverLevel;
            this._HoverTo = target;
            this._HoverClock.Restart();
            if (this._HoverTimer == null)
            {
                this._HoverTimer = new System.Windows.Forms.Timer { Interval = 10 };
                this._HoverTimer.Tick += this.OnHoverTick;
            }
            this._HoverTimer.Start();
            this.Invalidate();
        }

        private void OnHoverTick(object sender, EventArgs e)
        {
            double distance = Math.Max(0.001, Math.Abs(this._HoverTo - this._HoverFrom));
            double t = Math.Min(1.0, this._HoverClock.Elapsed.TotalMilliseconds / (HoverTime.TotalMilliseconds * distance));
            this._HoverLevel = this._HoverFrom + ((this._HoverTo - this._HoverFrom) * (1 - Math.Pow(1 - t, 3))); // ease-out cubic
            if (t >= 1.0)
            {
                this._HoverLevel = this._HoverTo;
                this._HoverTimer.Stop();
            }
            this.Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) { this._Pressed = false; this.Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { this.Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { this.Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { this.Invalidate(); base.OnLostFocus(e); }

        // Text width for the glyph layout, measured once per text/font rather than on every
        // paint (hover fades repaint the button many times a second).
        private string _MeasuredText;
        private Font _MeasuredFont;
        private int _MeasuredWidth;

        private int MeasuredTextWidth()
        {
            if (ReferenceEquals(this._MeasuredText, this.Text) == false || ReferenceEquals(this._MeasuredFont, this.Font) == false)
            {
                this._MeasuredText = this.Text;
                this._MeasuredFont = this.Font;
                this._MeasuredWidth = TextRenderer.MeasureText(this.Text, this.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;
            }
            return this._MeasuredWidth;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            Color back = this.BackColor;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            bool enabled = this.Enabled;
            // On a card (Surface) the neutral button is drawn in the window colour, and vice versa.
            Color neutral = back == p.Surface ? p.Background : p.Surface;
            // The resting and hovered looks; the hover fades between them. Pressing is immediate.
            void Look(bool hover, out Color fill, out Color? border, out Color text)
            {
                border = null;
                switch (this._Kind)
                {
                    case ButtonKind.Primary:
                        fill = !enabled ? Palette.Mix(back, p.Text, 0.08)
                            : this._Pressed ? p.AccentPressed
                            : hover ? p.AccentHover
                            : p.Accent;
                        text = enabled ? p.AccentText : p.TextDisabled;
                        break;

                    case ButtonKind.Subtle:
                        fill = enabled && this._Pressed ? Palette.Mix(back, p.Text, 0.10)
                            : enabled && hover ? Palette.Mix(back, p.Text, 0.06)
                            : this.ShowCheck && this._Checked ? Palette.Mix(back, p.Text, 0.04)
                            : back;
                        text = enabled ? p.Text : p.TextDisabled;
                        break;

                    case ButtonKind.Danger:
                        fill = enabled && this._Pressed ? Palette.Mix(neutral, p.Danger, 0.18)
                            : enabled && hover ? Palette.Mix(neutral, p.Danger, 0.10)
                            : neutral;
                        border = enabled ? p.Danger : p.Border;
                        text = enabled ? p.Danger : p.TextDisabled;
                        break;

                    case ButtonKind.Chip:
                    {
                        // Blend the plain look (bordered, neutral) into the checked one (accent-filled).
                        Color onFill = !enabled ? Palette.Mix(back, p.Text, 0.08)
                            : this._Pressed ? p.AccentPressed
                            : hover ? p.AccentHover
                            : p.Accent;
                        Color offFill = enabled && this._Pressed ? Palette.Mix(neutral, p.Text, 0.08)
                            : enabled && hover ? Palette.Mix(neutral, p.Text, 0.04)
                            : neutral;
                        double on = this._Chip;
                        fill = Palette.Mix(offFill, onFill, on);
                        border = Palette.Mix(p.Border, onFill, on);
                        text = enabled ? Palette.Mix(p.Text, p.AccentText, on) : p.TextDisabled;
                        break;
                    }

                    default:
                        fill = enabled && this._Pressed ? Palette.Mix(neutral, p.Text, 0.08)
                            : enabled && hover ? Palette.Mix(neutral, p.Text, 0.04)
                            : neutral;
                        border = p.Border;
                        text = enabled ? p.Text : p.TextDisabled;
                        break;
                }
            }

            Look(false, out Color restFill, out Color? restBorder, out _);
            Look(true, out Color hotFill, out Color? hotBorder, out Color text);
            double lit = enabled ? this._HoverLevel : 0;
            Color fill = Palette.Mix(restFill, hotFill, lit);
            Color? border = restBorder.HasValue || hotBorder.HasValue
                ? Palette.Mix(restBorder ?? restFill, hotBorder ?? hotFill, lit)
                : (Color?)null;

            var bounds = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            int radius = this._Kind == ButtonKind.Chip ? this.Height / 2 : Theme.S(4);
            using (var path = Draw.RoundRect(bounds, radius))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (border.HasValue == true)
                {
                    using (var pen = new Pen(border.Value))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            var content = this.ClientRectangle;
            if (this.LeftAligned == true && this.ShowsGlyph == false)
            {
                // Rows without an icon (or without the icon font) still line up on one left edge.
                content = new Rectangle(Theme.S(12), 0, Math.Max(0, this.Width - Theme.S(12) - (this.ShowCheck ? Theme.S(40) : Theme.S(12))), this.Height);
            }
            if (this.ShowsGlyph == true)
            {
                bool hasText = string.IsNullOrEmpty(this.Text) == false;
                int textWidth = hasText ? this.MeasuredTextWidth() : 0;
                int total = GlyphSize + (hasText ? Theme.S(8) + textWidth : 0);
                int left = this.LeftAligned ? Theme.S(12) : (this.Width - total) / 2;
                {
                    var font = Theme.SharedGlyphFont(GlyphSize); // shared: not disposed
                    if (this._Spinning == true)
                    {
                        // GDI+ text honours the rotation (TextRenderer does not). Accent colour so
                        // the activity stands out even though the button is disabled meanwhile.
                        var state = g.Save();
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        g.TranslateTransform(left + (GlyphSize / 2f), this.Height / 2f);
                        g.RotateTransform(this.SpinAngle);
                        using (var brush = new SolidBrush(p.Accent))
                        using (var format = new StringFormat(StringFormat.GenericTypographic))
                        {
                            format.Alignment = StringAlignment.Center;
                            format.LineAlignment = StringAlignment.Center;
                            g.DrawString(this._Glyph, font, brush, new RectangleF(-GlyphSize, -GlyphSize, GlyphSize * 2f, GlyphSize * 2f), format);
                        }
                        g.Restore(state);
                    }
                    else
                    {
                        TextRenderer.DrawText(
                            g, this._Glyph, font, new Rectangle(left, 0, GlyphSize, this.Height), text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    }
                }
                content = new Rectangle(left + GlyphSize + Theme.S(8), 0, textWidth + Theme.S(2), this.Height);
                if (hasText == false)
                {
                    content = Rectangle.Empty;
                }
            }

            if (content.Width > 0 && this.ShowsBadge == true && this.LeftAligned == false)
            {
                // Text and badge centred together; the badge a step towards the fill colour.
                int textWidth = this.MeasuredTextWidth();
                int badgeWidth = this.BadgeWidth;
                int left = (this.Width - textWidth - Theme.S(6) - badgeWidth) / 2;
                var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g, this.Text, this.Font, new Rectangle(left, 0, textWidth + Theme.S(2), this.Height), text, flags);
                TextRenderer.DrawText(
                    g, this._Badge, this.Font, new Rectangle(left + textWidth + Theme.S(6), 0, badgeWidth + Theme.S(2), this.Height),
                    enabled ? Palette.Mix(text, fill, 0.35) : text, flags);
            }
            else if (content.Width > 0)
            {
                TextRenderer.DrawText(
                    g, this.Text, this.Font, content, text,
                    (this.ShowsGlyph || this.LeftAligned ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }

            if (this.ShowCheck == true && this._Checked == true && Theme.HasGlyphs == true)
            {
                {
                    var font = Theme.SharedGlyphFont(Theme.S(14)); // shared: not disposed
                    TextRenderer.DrawText(
                        g, SAM.UI.Glyph.Check, font,
                        new Rectangle(this.Width - Theme.S(12) - GlyphSize, 0, GlyphSize, this.Height), p.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                }
            }

            if (this.Focused == true && this.ShowFocusCues == true)
            {
                var ring = Rectangle.Inflate(bounds, -Theme.S(2), -Theme.S(2));
                using (var path = Draw.RoundRect(ring, Math.Max(Theme.S(3), radius - Theme.S(2))))
                using (var pen = new Pen(p.Accent, Math.Max(1.5f, Theme.S(2) * 0.75f)))
                {
                    g.DrawPath(pen, path);
                }
            }
        }
    }

    // A rounded panel for grouping related controls on the window background.
    internal class CardPanel : Panel
    {
        public CardPanel()
        {
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
            this.Padding = new Padding(Theme.S(12));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (var path = Draw.RoundRect(bounds, Theme.S(6)))
            using (var brush = new SolidBrush(p.Surface))
            using (var pen = new Pen(p.Border))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    // Tab headers as plain labels with an accent underline under the selected one (like the
    // Windows 11 pivot), used instead of the old-style tab strip.
    internal sealed class PivotBar : Control
    {
        private readonly string[] _Items;
        private Rectangle[] _Rects = new Rectangle[0];
        private int _Selected;
        private int _Hover = -1;

        public event EventHandler SelectedIndexChanged;

        public PivotBar(params string[] items)
        {
            this._Items = items;
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable | ControlStyles.StandardClick, true);
            this.TabStop = true;
            this.Height = Theme.S(44);
            this.Dock = DockStyle.Fill;
        }

        public int SelectedIndex
        {
            get => this._Selected;
            set
            {
                if (value < 0 || value >= this._Items.Length || value == this._Selected)
                {
                    return;
                }
                this._Selected = value;
                this.Invalidate();
                this.SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public override Size GetPreferredSize(Size proposedSize) => new Size(0, Theme.S(44));

        private Font TabFont => this.Font;

        private void ComputeRects()
        {
            var rects = new Rectangle[this._Items.Length];
            int x = Theme.S(4);
            for (int i = 0; i < this._Items.Length; i++)
            {
                var size = TextRenderer.MeasureText(this._Items[i], this.TabFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                int width = size.Width + Theme.S(28);
                rects[i] = new Rectangle(x, 0, width, this.Height);
                x += width;
            }
            this._Rects = rects;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            this.ComputeRects();

            for (int i = 0; i < this._Rects.Length; i++)
            {
                bool selected = i == this._Selected;
                Color color = selected || i == this._Hover ? p.Text : p.TextMuted;
                var rect = this._Rects[i];
                TextRenderer.DrawText(
                    g, this._Items[i], this.TabFont, new Rectangle(rect.X, rect.Y, rect.Width, rect.Height - Theme.S(4)), color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

                if (selected == true)
                {
                    var text = TextRenderer.MeasureText(this._Items[i], this.TabFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                    int bar = Math.Max(text.Width, Theme.S(20));
                    var underline = new Rectangle(rect.X + (rect.Width - bar) / 2, this.Height - Theme.S(7), bar, Theme.S(3));
                    using (var path = Draw.RoundRect(underline, Theme.S(1)))
                    using (var brush = new SolidBrush(p.Accent))
                    {
                        g.FillPath(brush, path);
                    }
                }
            }

            if (this.Focused == true && this.ShowFocusCues == true && this._Selected < this._Rects.Length)
            {
                var ring = Rectangle.Inflate(this._Rects[this._Selected], -Theme.S(2), -Theme.S(6));
                using (var pen = new Pen(p.Accent))
                {
                    g.DrawRectangle(pen, ring);
                }
            }
        }

        private int HitTest(Point point)
        {
            for (int i = 0; i < this._Rects.Length; i++)
            {
                if (this._Rects[i].Contains(point) == true)
                {
                    return i;
                }
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hover = this.HitTest(e.Location);
            if (hover != this._Hover)
            {
                this._Hover = hover;
                this.Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            this._Hover = -1;
            this.Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int index = this.HitTest(e.Location);
            if (index >= 0)
            {
                this.Focus();
                this.SelectedIndex = index;
            }
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left)
            {
                this.SelectedIndex = this._Selected - 1;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                this.SelectedIndex = this._Selected + 1;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { this.Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { this.Invalidate(); base.OnLostFocus(e); }
    }

    // A tab control whose tab strip and page border are hidden; a PivotBar switches its pages.
    internal sealed class HeaderlessTabControl : TabControl
    {
        private const int TCM_ADJUSTRECT = 0x1328;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == TCM_ADJUSTRECT && this.DesignMode == false)
            {
                // Report the whole control as the page area: no header, no border.
                m.Result = (IntPtr)1;
                return;
            }
            base.WndProc(ref m);
        }
    }

    // A 1-pixel divider line in the theme's border colour.
    internal sealed class Separator : Control
    {
        public Separator()
        {
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            this.Height = 1;
            this.Margin = Padding.Empty;
            this.TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var brush = new SolidBrush(Theme.Current.Border))
            {
                e.Graphics.FillRectangle(brush, this.ClientRectangle);
            }
        }
    }

    // A Windows 11 style search field: rounded box, magnifier icon, placeholder text, a clear
    // button while it has text, and an accent underline while focused.
    internal sealed class SearchBox : Control
    {
        private readonly PlaceholderTextBox _Box = new() { BorderStyle = BorderStyle.None };
        private bool _ClearHover;

        public SearchBox()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Height = Theme.S(36);
            this.Cursor = Cursors.IBeam;
            // Size the inner box ourselves: its automatic height is based on the GDI+ font height,
            // which is shorter than the line the edit control actually draws (text got clipped).
            this._Box.AutoSize = false;
            this.Controls.Add(this._Box);

            this._Box.TextChanged += (sender, e) =>
            {
                this.Invalidate();
                this.OnTextChanged(e);
            };
            this._Box.GotFocus += (sender, e) => this.AnimateUnderline();
            this._Box.LostFocus += (sender, e) => this.AnimateUnderline();
            this._Box.MouseDown += (sender, e) => this.Invalidate();
            this._Box.KeyDown += (sender, e) => this.OnKeyDown(e);
        }

        public TextBox InnerBox => this._Box;

        public string Placeholder
        {
            get => this._Box.Placeholder;
            set => this._Box.Placeholder = value;
        }

        // False for a plain text field (no magnifier icon).
        public bool ShowIcon { get; set; } = true;

        // Empty strip (window background) on the right, e.g. a gap before a neighbour that this box
        // slides over.
        public int RightInset { get; set; }

        private int BoxWidth => Math.Max(Theme.S(20), this.Width - this.RightInset);

        public override string Text
        {
            get => this._Box.Text;
            set => this._Box.Text = value;
        }

        private bool _HasError;

        // Red border and underline, e.g. for a rejected value.
        public bool HasError
        {
            get => this._HasError;
            set
            {
                if (this._HasError != value)
                {
                    this._HasError = value;
                    this.AnimateUnderline();
                }
            }
        }

        public new void Focus() => this._Box.Focus();

        // The underline grows out from the centre and fades in on focus, and reverses on blur
        // (Windows 11 field motion). 0 = hidden, 1 = full width.
        private static readonly TimeSpan UnderlineTime = TimeSpan.FromMilliseconds(167);
        private readonly System.Diagnostics.Stopwatch _UnderlineClock = new();
        private System.Windows.Forms.Timer _UnderlineTimer;
        private double _Underline, _UnderlineFrom, _UnderlineTo;

        private void AnimateUnderline()
        {
            double target = this._Box.Focused || this._HasError ? 1.0 : 0.0;
            if (target == this._UnderlineTo && (this._UnderlineTimer?.Enabled == true || this._Underline == target))
            {
                this.Invalidate();
                return;
            }

            this._UnderlineTo = target;
            if (SystemInformation.UIEffectsEnabled == false || this.IsHandleCreated == false || this.Visible == false)
            {
                // Animations turned off in Windows (or nothing on screen yet): jump straight there.
                this._UnderlineTimer?.Stop();
                this._Underline = target;
                this.Invalidate();
                return;
            }

            this._UnderlineFrom = this._Underline;
            this._UnderlineClock.Restart();
            if (this._UnderlineTimer == null)
            {
                this._UnderlineTimer = new System.Windows.Forms.Timer { Interval = 10 };
                this._UnderlineTimer.Tick += this.OnUnderlineTick;
            }
            this._UnderlineTimer.Start();
        }

        private void OnUnderlineTick(object sender, EventArgs e)
        {
            // Scale the duration by the distance left, so reversing mid-way isn't slower than a full run.
            double distance = Math.Max(0.001, Math.Abs(this._UnderlineTo - this._UnderlineFrom));
            double t = Math.Min(1.0, this._UnderlineClock.Elapsed.TotalMilliseconds / (UnderlineTime.TotalMilliseconds * distance));
            double eased = 1 - Math.Pow(1 - t, 3); // ease-out cubic
            this._Underline = this._UnderlineFrom + ((this._UnderlineTo - this._UnderlineFrom) * eased);
            if (t >= 1.0)
            {
                this._Underline = this._UnderlineTo;
                this._UnderlineTimer.Stop();
            }
            this.Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this._UnderlineTimer?.Dispose();
            }
            base.Dispose(disposing);
        }

        private Rectangle ClearBounds => new Rectangle(this.BoxWidth - Theme.S(34), 0, Theme.S(30), this.Height);

        // Colours: the box fill is passed in by the theme (it depends on what is behind it).
        public void ApplyTheme(Color fill)
        {
            this._Box.BackColor = fill;
            this._Box.ForeColor = Theme.Current.Text;
            this._Box.PlaceholderColor = Theme.Current.TextMuted;
            this.Tag = fill;
            this.Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            this._Box.Font = this.Font;
            base.OnFontChanged(e);
            this.PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int left = this.ShowIcon && Theme.HasGlyphs ? Theme.S(38) : Theme.S(12);
            int right = Theme.S(36) + this.RightInset;
            // The edit control draws its single line at the top, so a box exactly one line tall,
            // centred vertically, centres the text.
            int lineHeight = TextRenderer.MeasureText("Ag", this._Box.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Height;
            int height = Math.Min(this.Height - Theme.S(4), lineHeight + 1);
            this._Box.SetBounds(left, (this.Height - height) / 2, Math.Max(10, this.Width - left - right), height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = this.Tag is Color color ? color : p.Surface;
            var bounds = new Rectangle(0, 0, this.BoxWidth - 1, this.Height - 1);
            using (var path = Draw.RoundRect(bounds, Theme.S(5)))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(this._HasError ? p.Danger : p.Border))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            if (this._Underline > 0)
            {
                // Accent underline, as on Windows 11 text fields (red when the value is rejected),
                // growing from the centre and fading in as it animates.
                float full = this.BoxWidth - Theme.S(8);
                float width = full * (float)this._Underline;
                Color line = this._HasError ? p.Danger : p.Accent;
                using (var brush = new SolidBrush(Color.FromArgb((int)Math.Round(255 * Math.Min(1.0, this._Underline * 1.5)), line)))
                {
                    g.FillRectangle(brush, Theme.S(4) + ((full - width) / 2), this.Height - Theme.S(2), width, Theme.S(2));
                }
            }

            if (Theme.HasGlyphs == true)
            {
                {
                    var font = Theme.SharedGlyphFont(Theme.S(15)); // shared: not disposed
                    if (this.ShowIcon == true)
                    {
                        TextRenderer.DrawText(
                            g, SAM.UI.Glyph.Search, font, new Rectangle(Theme.S(10), 0, Theme.S(20), this.Height), p.TextMuted,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }

                    if (this._Box.TextLength > 0)
                    {
                        var clear = this.ClearBounds;
                        if (this._ClearHover == true)
                        {
                            var hover = Rectangle.Inflate(clear, -Theme.S(4), -Theme.S(6));
                            using (var path = Draw.RoundRect(hover, Theme.S(4)))
                            using (var brush = new SolidBrush(Palette.Mix(fill, p.Text, 0.08)))
                            {
                                g.SmoothingMode = SmoothingMode.AntiAlias;
                                g.FillPath(brush, path);
                            }
                        }
                        {
                            var small = Theme.SharedGlyphFont(Theme.S(11)); // shared: not disposed
                            TextRenderer.DrawText(
                                g, SAM.UI.Glyph.Clear, small, clear, p.TextMuted,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                    }
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hover = this._Box.TextLength > 0 && this.ClearBounds.Contains(e.Location);
            if (hover != this._ClearHover)
            {
                this._ClearHover = hover;
                this.Cursor = hover ? Cursors.Default : Cursors.IBeam;
                this.Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            this._ClearHover = false;
            this.Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (this._Box.TextLength > 0 && this.ClearBounds.Contains(e.Location))
            {
                this._Box.Clear();
            }
            this._Box.Focus();
            base.OnMouseDown(e);
        }
    }

    internal sealed class ModernColorTable : ProfessionalColorTable
    {
        private static Palette P => Theme.Current;

        public override Color ToolStripDropDownBackground => P.Surface;
        public override Color ImageMarginGradientBegin => P.Surface;
        public override Color ImageMarginGradientMiddle => P.Surface;
        public override Color ImageMarginGradientEnd => P.Surface;
        public override Color MenuBorder => P.Border;
        public override Color MenuItemBorder => P.Hover;
        public override Color MenuItemSelected => P.Hover;
        public override Color SeparatorDark => P.Border;
        public override Color SeparatorLight => P.Border;
        public override Color ToolStripBorder => P.Background;
        public override Color ToolStripGradientBegin => P.Background;
        public override Color ToolStripGradientMiddle => P.Background;
        public override Color ToolStripGradientEnd => P.Background;
        public override Color StatusStripGradientBegin => P.Background;
        public override Color StatusStripGradientEnd => P.Background;
        public override Color OverflowButtonGradientBegin => P.Background;
        public override Color OverflowButtonGradientMiddle => P.Background;
        public override Color OverflowButtonGradientEnd => P.Background;
    }

    // Flat toolbar buttons with rounded hover/pressed fills, an accent style for the main action,
    // and Windows 11 style menus.
    internal sealed class ModernToolStripRenderer : ToolStripProfessionalRenderer
    {
        public ModernToolStripRenderer()
            : base(new ModernColorTable())
        {
            this.RoundedEdges = false;
        }

        private static Palette P => Theme.Current;

        private static bool IsAccent(ToolStripItem item) => item.Tag is string tag && tag == "accent";

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Color color = e.ToolStrip is ToolStripDropDown ? P.Surface : e.ToolStrip.BackColor;
            using (var brush = new SolidBrush(color))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(P.Border))
            {
                if (e.ToolStrip is ToolStripDropDown)
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                }
                else if (e.ToolStrip is StatusStrip)
                {
                    e.Graphics.DrawLine(pen, 0, 0, e.ToolStrip.Width, 0);
                }
            }
        }

        private void PaintItem(ToolStripItemRenderEventArgs e, bool isChecked)
        {
            var item = e.Item;
            var rect = new Rectangle(1, 2, item.Width - 3, item.Height - 5);
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            Color? fill = null;
            Color? border = null;
            if (IsAccent(item) == true)
            {
                fill = item.Enabled == false ? Palette.Mix(P.Background, P.Text, 0.08)
                    : item.Pressed ? P.AccentPressed
                    : item.Selected ? P.AccentHover
                    : P.Accent;
            }
            else if (item.Enabled == true)
            {
                if (item.Pressed == true)
                {
                    fill = P.Pressed;
                }
                else if (isChecked == true)
                {
                    fill = P.Selected;
                    border = P.Accent;
                }
                else if (item.Selected == true)
                {
                    fill = P.Hover;
                }
            }

            if (fill.HasValue == false)
            {
                return;
            }

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Draw.RoundRect(rect, Theme.S(4)))
            using (var brush = new SolidBrush(fill.Value))
            {
                g.FillPath(brush, path);
                if (border.HasValue == true)
                {
                    using (var pen = new Pen(border.Value))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) =>
            this.PaintItem(e, (e.Item as ToolStripButton)?.Checked == true);

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e) =>
            this.PaintItem(e, false);

        protected override void OnRenderSplitButtonBackground(ToolStripItemRenderEventArgs e) =>
            this.PaintItem(e, false);

        protected override void OnRenderOverflowButtonBackground(ToolStripItemRenderEventArgs e) =>
            this.PaintItem(e, false);

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var item = e.Item;
            e.TextColor = item.Enabled == false ? P.TextDisabled
                : IsAccent(item) ? P.AccentText
                : item is ToolStripStatusLabel ? P.TextMuted
                : item is ToolStripLabel label && label.Tag is string tag && tag == "muted" ? P.TextMuted
                : P.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item.Enabled == true ? P.Text : P.TextDisabled;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(P.Border))
            {
                var item = e.Item;
                if (e.Vertical == true)
                {
                    int x = item.Width / 2;
                    e.Graphics.DrawLine(pen, x, Theme.S(6), x, item.Height - Theme.S(6));
                }
                else
                {
                    int y = item.Height / 2;
                    e.Graphics.DrawLine(pen, Theme.S(8), y, item.Width - Theme.S(8), y);
                }
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var item = e.Item;
            if (item.Enabled == false || (item.Selected == false && item.Pressed == false))
            {
                return;
            }

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(Theme.S(3), 1, item.Width - Theme.S(6), item.Height - 2);
            using (var path = Draw.RoundRect(rect, Theme.S(4)))
            using (var brush = new SolidBrush(Palette.Mix(P.Surface, P.Text, 0.07)))
            {
                g.FillPath(brush, path);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // No separate icon column.
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            var r = e.ImageRectangle;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(P.Accent, Math.Max(1.6f, Theme.S(2) * 0.8f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[]
                {
                    new PointF(r.Left + r.Width * 0.2f, r.Top + r.Height * 0.55f),
                    new PointF(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.75f),
                    new PointF(r.Left + r.Width * 0.8f, r.Top + r.Height * 0.28f),
                });
            }
        }

        protected override void OnRenderStatusStripSizingGrip(ToolStripRenderEventArgs e)
        {
            // No resize grip.
        }
    }
}

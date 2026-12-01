using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace SAM.UI
{
    // A number field drawn like SearchBox (rounded box, accent underline that grows in on focus)
    // with small up/down buttons on the right. Stands in for NumericUpDown: Value, Minimum,
    // Maximum, DecimalPlaces, Increment and ValueChanged behave the same way. Typed text is
    // committed on Enter or when the field loses focus; Up/Down keys, the mouse wheel and the
    // buttons (hold to repeat) step the value.
    internal sealed class NumberBox : Control
    {
        private readonly TextBox _Box = new() { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center };
        private decimal _Value;
        private decimal _Minimum;
        private decimal _Maximum = 100m;
        private int _DecimalPlaces;
        private int _SpinHover; // +1 up, -1 down, 0 none
        private int _SpinPressed;

        public event EventHandler ValueChanged;

        public NumberBox()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Height = Theme.S(32);
            this.Width = Theme.S(84);
            this.Cursor = Cursors.IBeam;
            this._Box.AutoSize = false;
            this.Controls.Add(this._Box);
            this.ShowValue();

            this._Box.GotFocus += (sender, e) => this.AnimateUnderline();
            this._Box.LostFocus += (sender, e) =>
            {
                this.Commit();
                this.AnimateUnderline();
            };
            this._Box.KeyDown += this.OnBoxKeyDown;
            this._Box.KeyPress += this.OnBoxKeyPress;
            this._Box.MouseWheel += (sender, e) =>
            {
                if (this._Box.Focused == true && e.Delta != 0)
                {
                    this.Step(Math.Sign(e.Delta));
                }
            };

            this._Repeat.Tick += (sender, e) =>
            {
                this._Repeat.Interval = 60;
                this.Step(this._SpinPressed);
            };
        }

        #region value
        [DefaultValue(typeof(decimal), "0")]
        public decimal Value
        {
            get => this._Value;
            set
            {
                decimal next = this.Normalize(value);
                if (next != this._Value)
                {
                    this._Value = next;
                    this.ShowValue();
                    this.ValueChanged?.Invoke(this, EventArgs.Empty);
                }
                else
                {
                    this.ShowValue();
                }
            }
        }

        [DefaultValue(typeof(decimal), "0")]
        public decimal Minimum
        {
            get => this._Minimum;
            set
            {
                this._Minimum = value;
                if (this._Maximum < value)
                {
                    this._Maximum = value;
                }
                this.Value = this._Value;
            }
        }

        [DefaultValue(typeof(decimal), "100")]
        public decimal Maximum
        {
            get => this._Maximum;
            set
            {
                this._Maximum = value;
                if (this._Minimum > value)
                {
                    this._Minimum = value;
                }
                this.Value = this._Value;
            }
        }

        [DefaultValue(0)]
        public int DecimalPlaces
        {
            get => this._DecimalPlaces;
            set
            {
                this._DecimalPlaces = Math.Max(0, Math.Min(10, value));
                this.Value = this._Value;
            }
        }

        [DefaultValue(typeof(decimal), "1")]
        public decimal Increment { get; set; } = 1m;

        private decimal Normalize(decimal value) =>
            Math.Max(this._Minimum, Math.Min(this._Maximum, Math.Round(value, this._DecimalPlaces, MidpointRounding.AwayFromZero)));

        private void ShowValue()
        {
            string text = this._Value.ToString("F" + this._DecimalPlaces.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture);
            if (this._Box.Text != text)
            {
                this._Box.Text = text;
            }
        }

        // Takes what was typed; anything unreadable goes back to the current value.
        private void Commit()
        {
            if (decimal.TryParse(this._Box.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal typed) == true)
            {
                this.Value = typed;
            }
            else
            {
                this.ShowValue();
            }
        }

        private void Step(int direction)
        {
            if (direction == 0 || this.Enabled == false)
            {
                return;
            }
            this.Commit();
            this.Value = this._Value + (direction * this.Increment);
            this._Box.SelectAll();
        }

        private void OnBoxKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Up:
                    this.Step(1);
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Down:
                    this.Step(-1);
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Enter:
                    this.Commit();
                    this._Box.SelectAll();
                    e.SuppressKeyPress = true;
                    break;
            }
            this.OnKeyDown(e);
        }

        // Digits, editing keys, the decimal separator (when decimals are allowed) and a minus sign
        // (when negatives are allowed).
        private void OnBoxKeyPress(object sender, KeyPressEventArgs e)
        {
            var format = CultureInfo.CurrentCulture.NumberFormat;
            string key = e.KeyChar.ToString();
            bool ok = char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar) ||
                (this._DecimalPlaces > 0 && key == format.NumberDecimalSeparator) ||
                (this._Minimum < 0 && key == format.NegativeSign);
            if (ok == false)
            {
                e.Handled = true;
            }
        }
        #endregion

        #region theme and layout
        public void ApplyTheme(Color fill)
        {
            this._Box.BackColor = fill;
            this._Box.ForeColor = Theme.Current.Text;
            this.Tag = fill;
            this.Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            this._Box.Font = this.Font;
            base.OnFontChanged(e);
            this.PerformLayout();
        }

        private int SpinWidth => Theme.S(24);

        private Rectangle SpinBounds(int direction)
        {
            int half = (this.Height - Theme.S(4)) / 2;
            int x = this.Width - this.SpinWidth - Theme.S(3);
            return direction > 0
                ? new Rectangle(x, Theme.S(2), this.SpinWidth, half)
                : new Rectangle(x, Theme.S(2) + half, this.SpinWidth, half);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int left = Theme.S(8);
            int right = this.SpinWidth + Theme.S(6);
            // As SearchBox: a box exactly one line tall, centred vertically, centres the text.
            int lineHeight = TextRenderer.MeasureText("Ag", this._Box.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Height;
            int height = Math.Min(this.Height - Theme.S(4), lineHeight + 1);
            this._Box.SetBounds(left, (this.Height - height) / 2, Math.Max(10, this.Width - left - right), height);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            this._Box.ForeColor = this.Enabled ? Theme.Current.Text : Theme.Current.TextDisabled;
            this.AnimateUnderline();
        }
        #endregion

        #region painting
        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = this.Tag is Color color ? color : p.Surface;
            var bounds = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (var path = Draw.RoundRect(bounds, Theme.S(5)))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(this.Enabled ? p.Border : Palette.Mix(p.Border, fill, 0.5)))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            // Up/down buttons: a hover tint behind a small chevron.
            foreach (int direction in new[] { 1, -1 })
            {
                var spin = this.SpinBounds(direction);
                if (this.Enabled == true && (this._SpinHover == direction || this._SpinPressed == direction))
                {
                    using (var path = Draw.RoundRect(Rectangle.Inflate(spin, -Theme.S(1), -Theme.S(1)), Theme.S(3)))
                    using (var brush = new SolidBrush(Palette.Mix(fill, p.Text, this._SpinPressed == direction ? 0.12 : 0.07)))
                    {
                        g.FillPath(brush, path);
                    }
                }
                float cx = spin.X + (spin.Width / 2f);
                float cy = spin.Y + (spin.Height / 2f);
                float w = Theme.S(4);
                float h = (float)Theme.S(2) * direction;
                using (var pen = new Pen(this.Enabled ? p.TextMuted : p.TextDisabled, Math.Max(1.2f, Theme.S(1) * 1.3f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new[] { new PointF(cx - w, cy + h), new PointF(cx, cy - h), new PointF(cx + w, cy + h) });
                }
            }

            if (this._Underline > 0)
            {
                float full = this.Width - Theme.S(8);
                float width = full * (float)this._Underline;
                using (var brush = new SolidBrush(Color.FromArgb((int)Math.Round(255 * Math.Min(1.0, this._Underline * 1.5)), p.Accent)))
                {
                    g.FillRectangle(brush, Theme.S(4) + ((full - width) / 2), this.Height - Theme.S(2), width, Theme.S(2));
                }
            }
        }
        #endregion

        #region mouse
        private readonly Timer _Repeat = new() { Interval = 400 };

        private int SpinAt(Point point) =>
            this.SpinBounds(1).Contains(point) ? 1 : this.SpinBounds(-1).Contains(point) ? -1 : 0;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hover = this.SpinAt(e.Location);
            if (hover != this._SpinHover)
            {
                this._SpinHover = hover;
                this.Cursor = hover != 0 ? Cursors.Default : Cursors.IBeam;
                this.Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            this._SpinHover = 0;
            this.Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            this._Box.Focus();
            int spin = this.SpinAt(e.Location);
            if (spin != 0 && e.Button == MouseButtons.Left)
            {
                this._SpinPressed = spin;
                this.Step(spin);
                this._Repeat.Interval = 400; // hold to keep stepping
                this._Repeat.Start();
                this.Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            this._Repeat.Stop();
            this._SpinPressed = 0;
            this.Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (this._Box.Focused == false && e.Delta != 0)
            {
                this.Step(Math.Sign(e.Delta));
            }
            base.OnMouseWheel(e);
        }
        #endregion

        #region underline
        // As SearchBox: grows from the centre and fades in on focus, reverses on blur.
        private static readonly TimeSpan UnderlineTime = TimeSpan.FromMilliseconds(167);
        private readonly System.Diagnostics.Stopwatch _UnderlineClock = new();
        private Timer _UnderlineTimer;
        private double _Underline, _UnderlineFrom, _UnderlineTo;

        private void AnimateUnderline()
        {
            double target = this._Box.Focused && this.Enabled ? 1.0 : 0.0;
            if (SystemInformation.UIEffectsEnabled == false || this.IsHandleCreated == false || this.Visible == false)
            {
                this._UnderlineTimer?.Stop();
                this._Underline = this._UnderlineTo = target;
                this.Invalidate();
                return;
            }
            this._UnderlineFrom = this._Underline;
            this._UnderlineTo = target;
            this._UnderlineClock.Restart();
            if (this._UnderlineTimer == null)
            {
                this._UnderlineTimer = new Timer { Interval = 10 };
                this._UnderlineTimer.Tick += (sender, e) =>
                {
                    double distance = Math.Max(0.001, Math.Abs(this._UnderlineTo - this._UnderlineFrom));
                    double t = Math.Min(1.0, this._UnderlineClock.Elapsed.TotalMilliseconds / (UnderlineTime.TotalMilliseconds * distance));
                    this._Underline = this._UnderlineFrom + ((this._UnderlineTo - this._UnderlineFrom) * (1 - Math.Pow(1 - t, 3)));
                    if (t >= 1.0)
                    {
                        this._Underline = this._UnderlineTo;
                        this._UnderlineTimer.Stop();
                    }
                    this.Invalidate();
                };
            }
            this._UnderlineTimer.Start();
        }
        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this._UnderlineTimer?.Dispose();
                this._Repeat.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

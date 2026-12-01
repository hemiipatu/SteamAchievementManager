using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SAM.UI
{
    // A Windows 11 style vertical scroll bar: no arrows, just a slim rounded thumb that widens and
    // brightens while the pointer is over it. A drop-in for VScrollBar: the same Minimum (always 0
    // here), Maximum, LargeChange, SmallChange and Value rules (the largest Value is
    // Maximum - LargeChange + 1). ValueChanged fires on every change; Scroll only on the user's
    // (dragging the thumb, clicking the track a page at a time, or the wheel over the bar).
    internal sealed class SlimScrollBar : Control
    {
        private int _Maximum = 100;
        private int _LargeChange = 10;
        private int _Value;
        private readonly Motion _Hover;
        private int _DragOffset = -1;

        public event EventHandler Scroll;

        public event EventHandler ValueChanged;

        // Always zero; there is no setter because the bar does not support another minimum.
        public int Minimum => 0;

        public int SmallChange { get; set; } = 1;

        public SlimScrollBar()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.SetStyle(ControlStyles.Selectable, false);
            this.TabStop = false;
            this.Width = Theme.S(12);
            this._Hover = new Motion(this);
            this._Hover.Changed += this.Invalidate;
        }

        public int Maximum
        {
            get => this._Maximum;
            set
            {
                this._Maximum = Math.Max(0, value);
                if (this._Value > this._Maximum)
                {
                    this.Value = this._Maximum;
                }
                this.Invalidate();
            }
        }

        public int LargeChange
        {
            get => this._LargeChange;
            set { this._LargeChange = Math.Max(1, value); this.Invalidate(); }
        }

        private int MaxValue => Math.Max(0, this._Maximum - this._LargeChange + 1);

        public int Value
        {
            get => this._Value;
            set
            {
                int next = Math.Max(0, Math.Min(this.MaxValue, value));
                if (next != this._Value)
                {
                    this._Value = next;
                    this.Invalidate();
                    this.ValueChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        private void ScrollTo(int value)
        {
            int before = this._Value;
            this.Value = value;
            if (this._Value != before)
            {
                this.Scroll?.Invoke(this, EventArgs.Empty);
            }
        }

        private Rectangle Track => new Rectangle(0, Theme.S(4), this.Width, Math.Max(1, this.Height - Theme.S(8)));

        private Rectangle Thumb
        {
            get
            {
                var track = this.Track;
                int height = Math.Max(Theme.S(28), (int)((long)track.Height * this._LargeChange / Math.Max(this._LargeChange, this._Maximum + 1)));
                height = Math.Min(height, track.Height);
                int value = Math.Min(this._Value, this.MaxValue);
                int top = this.MaxValue == 0 ? track.Y : track.Y + (int)((long)(track.Height - height) * value / this.MaxValue);
                return new Rectangle(0, top, this.Width, height);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            double hover = this._Hover.Value;
            var thumb = this.Thumb;
            float width = (float)(Theme.S(3) + ((Theme.S(7) - Theme.S(3)) * hover));
            var shape = new RectangleF(thumb.X + ((thumb.Width - width) / 2f), thumb.Y, width, thumb.Height);

            if (hover > 0)
            {
                // A faint track behind the thumb while it is in use.
                using (var path = Pill(new RectangleF(shape.X, this.Track.Y, width, this.Track.Height)))
                using (var brush = new SolidBrush(Color.FromArgb((int)(255 * hover), Palette.Mix(this.BackColor, p.Text, 0.05))))
                {
                    g.FillPath(brush, path);
                }
            }

            double strength = (this._DragOffset >= 0 ? 0.62 : 0.36) + (0.16 * hover);
            using (var path = Pill(shape))
            using (var brush = new SolidBrush(Palette.Mix(this.BackColor, p.Text, strength)))
            {
                g.FillPath(brush, path);
            }
        }

        private static GraphicsPath Pill(RectangleF r)
        {
            var path = new GraphicsPath();
            float d = Math.Min(r.Width, r.Height);
            path.AddArc(r.X, r.Y, d, d, 180, 180);
            path.AddArc(r.X, r.Bottom - d, d, d, 0, 180);
            path.CloseFigure();
            return path;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            this._Hover.To(1, 120);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (this._DragOffset < 0)
            {
                this._Hover.To(0, 200);
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var thumb = this.Thumb;
                if (thumb.Contains(e.Location) == true)
                {
                    this._DragOffset = e.Y - thumb.Y;
                    this.Capture = true;
                    this.Invalidate();
                }
                else
                {
                    // A page towards the click.
                    this.ScrollTo(this._Value + (e.Y < thumb.Y ? -this._LargeChange : this._LargeChange));
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (this._DragOffset >= 0 && this.MaxValue > 0)
            {
                var track = this.Track;
                int travel = Math.Max(1, track.Height - this.Thumb.Height);
                double position = (e.Y - this._DragOffset - track.Y) / (double)travel;
                this.ScrollTo((int)Math.Round(position * this.MaxValue));
                // Paint now: while the pointer keeps moving, Windows holds repaints back (the
                // mouse messages come first), so a slow-to-paint list would only catch up once the
                // drag stopped.
                this.Parent?.Update();
                this.Update();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (this._DragOffset >= 0)
            {
                this._DragOffset = -1;
                this.Capture = false;
                if (this.ClientRectangle.Contains(e.Location) == false)
                {
                    this._Hover.To(0, 200);
                }
                this.Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            this.ScrollTo(this._Value - (Math.Sign(e.Delta) * 3 * Math.Max(1, this.SmallChange)));
            base.OnMouseWheel(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this._Hover.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

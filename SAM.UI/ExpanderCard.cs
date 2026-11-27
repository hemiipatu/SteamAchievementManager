using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SAM.UI
{
    // A card that rests as a button (its title and a chevron) and grows open into the full card
    // when clicked: the width and height ease out together around the centre, the divider under
    // the title fades in and the content is revealed as the card grows over it.
    //
    // Once open, it closes on its own a moment after the pointer has left it (only after the
    // pointer has been inside, so opening it from the keyboard doesn't close it straight away,
    // and never mid-drag). Clicking the title, or Enter/Space while it has focus, toggles it.
    internal sealed class ExpanderCard : CardPanel
    {
        private readonly string _Title;
        private readonly Control _Content;
        private readonly Motion _Open;
        private readonly Motion _Hover;
        private readonly Timer _Watch = new() { Interval = 60 };
        private bool _Armed;
        private DateTime _OutsideSince = DateTime.MaxValue;

        private static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(350);

        public ExpanderCard(string title, Control content)
        {
            this._Title = title;
            this._Content = content;
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            this.TabStop = true;
            this.AutoSize = false;
            this.Padding = Padding.Empty;
            this.Cursor = Cursors.Hand;

            content.Visible = false;
            content.Cursor = Cursors.Default;
            this.Controls.Add(content);
            content.SizeChanged += (sender, e) => this.ApplyProgress();

            this._Open = new Motion(this);
            this._Open.Changed += this.ApplyProgress;
            this._Open.Finished += () =>
            {
                if (this._Open.Value == 0)
                {
                    this._Content.Visible = false;
                }
            };
            this._Hover = new Motion(this);
            this._Hover.Changed += this.Invalidate;
            this._Watch.Tick += this.OnWatch;
            this.ApplyProgress();
        }

        public bool IsOpen => this._Open.Target > 0;

        public Font TitleFont { get; set; } = Theme.MakeFont(10f, FontStyle.Bold);

        #region geometry
        private int HeaderHeight => Theme.S(40);

        private int SidePadding => Theme.S(24);

        private int ContentGap => Theme.S(18);

        private int BottomPadding => Theme.S(14);

        private Size TitleSize => TextRenderer.MeasureText(this._Title, this.TitleFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);

        private int ChevronSpace => Theme.S(20);

        private Size ClosedSize => new Size(this.TitleSize.Width + this.ChevronSpace + (Theme.S(18) * 2), this.HeaderHeight);

        private Size OpenSize
        {
            get
            {
                var content = this._Content.GetPreferredSize(Size.Empty);
                return new Size(
                    Math.Max(this.ClosedSize.Width, content.Width + (this.SidePadding * 2)),
                    this.HeaderHeight + 1 + this.ContentGap + content.Height + this.BottomPadding);
            }
        }

        private static int Lerp(int a, int b, double t) => (int)Math.Round(a + ((b - a) * t));

        private void ApplyProgress()
        {
            double t = this._Open.Value;
            var closed = this.ClosedSize;
            var open = this.OpenSize;
            var size = new Size(Lerp(closed.Width, open.Width, t), Lerp(closed.Height, open.Height, t));
            if (this.Size != size)
            {
                this.Size = size; // the parent layout re-centres the card
            }
            var content = this._Content.GetPreferredSize(Size.Empty);
            var location = new Point((size.Width - content.Width) / 2, this.HeaderHeight + 1 + this.ContentGap);
            if (this._Content.Location != location)
            {
                this._Content.Location = location;
            }
            this.Invalidate();
        }
        #endregion

        #region open and close
        public void Toggle()
        {
            if (this.IsOpen == true)
            {
                this.Close();
            }
            else
            {
                this.Open();
            }
        }

        public void Open()
        {
            this._Content.Visible = true;
            this._Armed = this.PointerInside;
            this._OutsideSince = DateTime.MaxValue;
            this._Watch.Start();
            this._Open.To(1, 300);
        }

        public void Close()
        {
            this._Watch.Stop();
            if (this.ContainsFocus == true && this.Focused == false)
            {
                // Moving focus out of the fields commits anything typed into them.
                this.Focus();
            }
            this._Open.To(0, 240);
        }

        private bool PointerInside => this.IsHandleCreated && this.RectangleToScreen(this.ClientRectangle).Contains(Cursor.Position);

        private void OnWatch(object sender, EventArgs e)
        {
            if (this.PointerInside == true)
            {
                this._Armed = true;
                this._OutsideSince = DateTime.MaxValue;
                return;
            }
            if (this._Armed == false || Control.MouseButtons != MouseButtons.None)
            {
                return;
            }
            if (this._OutsideSince == DateTime.MaxValue)
            {
                this._OutsideSince = DateTime.UtcNow;
            }
            else if (DateTime.UtcNow - this._OutsideSince >= CloseDelay)
            {
                this.Close();
            }
        }
        #endregion

        #region input
        private bool OverHeader(Point point) => point.Y < this.HeaderHeight;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool header = this.OverHeader(e.Location);
            this.Cursor = header ? Cursors.Hand : Cursors.Default;
            this._Hover.To(header ? 1 : 0, 120);
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            this._Hover.To(0, 200);
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && this.OverHeader(e.Location))
            {
                this.Focus();
                this.Toggle();
            }
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                this.Toggle();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape && this.IsOpen == true)
            {
                this.Close();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); this.Invalidate(); }

        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); this.Invalidate(); }
        #endregion

        #region painting
        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double t = this._Open.Value;

            // A button's hover tint on the title strip (over the whole card while it is closed).
            var bounds = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (var path = Draw.RoundRect(bounds, Theme.S(6)))
            using (var brush = new SolidBrush(p.Surface))
            using (var pen = new Pen(this.Focused && this.ShowFocusCues ? p.Accent : p.Border))
            {
                g.FillPath(brush, path);
                if (this._Hover.Value > 0)
                {
                    var clip = g.Clip;
                    g.SetClip(new Rectangle(0, 0, this.Width, this.HeaderHeight));
                    using (var hover = new SolidBrush(Color.FromArgb((int)(255 * this._Hover.Value), Palette.Mix(p.Surface, p.Text, 0.06))))
                    {
                        g.FillPath(hover, path);
                    }
                    g.Clip = clip;
                }
                g.DrawPath(pen, path);
            }

            // Title and chevron, centred together in the title strip; the chevron turns from
            // pointing down (closed) to up (open).
            var title = this.TitleSize;
            int total = title.Width + this.ChevronSpace;
            int x = (this.Width - total) / 2;
            var titleRect = new Rectangle(x, 0, title.Width + Theme.S(2), this.HeaderHeight);
            TextRenderer.DrawText(g, this._Title, this.TitleFont, titleRect, p.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            float cx = x + title.Width + this.ChevronSpace - Theme.S(6);
            float cy = this.HeaderHeight / 2f;
            float w = Theme.S(4);
            float h = (float)(Theme.S(2) * (1 - (2 * t)));
            using (var pen = new Pen(p.TextMuted, Math.Max(1.2f, Theme.S(1) * 1.4f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] { new PointF(cx - w, cy - h), new PointF(cx, cy + h), new PointF(cx + w, cy - h) });
            }

            // Divider under the title, fading in as the card opens.
            if (t > 0)
            {
                g.SmoothingMode = SmoothingMode.None;
                using (var pen = new Pen(Palette.Mix(p.Surface, p.Border, Math.Min(1.0, t * 1.5))))
                {
                    g.DrawLine(pen, this.SidePadding, this.HeaderHeight, this.Width - this.SidePadding - 1, this.HeaderHeight);
                }
            }
        }
        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this._Watch.Dispose();
                this._Open.Dispose();
                this._Hover.Dispose();
                this.TitleFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Game
{
    // How far a saved schedule has got, under its status line: a thin accent bar and
    // "7 of 12 unlocked". Painted on the card's own colour, so it follows the theme.
    internal sealed class ScheduleProgress : Control
    {
        private int _Done;
        private int _Total;

        public ScheduleProgress()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Margin = new Padding(0, Theme.S(6), 0, 0);
            this.Size = this.GetPreferredSize(Size.Empty); // a plain Control starts at 0 x 0
        }

        public void SetProgress(int done, int total)
        {
            done = Math.Max(0, Math.Min(done, total));
            if (done != this._Done || total != this._Total)
            {
                this._Done = done;
                this._Total = total;
                this.Invalidate();
            }
        }

        private string ProgressText => string.Format(CultureInfo.CurrentCulture, "{0:N0} of {1:N0} unlocked", this._Done, this._Total);

        public override Size GetPreferredSize(Size proposedSize) =>
            new Size(Theme.S(320), Math.Max(Theme.S(20), this.Font.Height + Theme.S(2)));

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);

            var flags = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            string text = this.ProgressText;
            int textWidth = TextRenderer.MeasureText(g, text, this.Font, Size.Empty, flags).Width;
            TextRenderer.DrawText(g, text, this.Font, new Rectangle(this.Width - textWidth, 0, textWidth, this.Height), p.TextMuted, flags);

            int barHeight = Theme.S(4);
            var track = new Rectangle(0, (this.Height - barHeight) / 2, Math.Max(0, this.Width - textWidth - Theme.S(12)), barHeight);
            if (track.Width <= 0)
            {
                return;
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = Draw.RoundRect(track, barHeight / 2))
            using (var brush = new SolidBrush(Palette.Mix(this.BackColor, p.Text, 0.12)))
            {
                g.FillPath(brush, path);
            }
            int filled = this._Total > 0 ? (int)Math.Round(track.Width * (double)this._Done / this._Total) : 0;
            if (filled > 0)
            {
                var bar = new Rectangle(track.X, track.Y, Math.Max(barHeight, filled), barHeight);
                using (var path = Draw.RoundRect(bar, barHeight / 2))
                using (var brush = new SolidBrush(p.Accent))
                {
                    g.FillPath(brush, path);
                }
            }
        }
    }
}

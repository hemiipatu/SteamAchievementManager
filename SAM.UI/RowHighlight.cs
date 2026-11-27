using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SAM.UI
{
    // Hover and selection for list rows, shared by the achievement list and the statistics grid.
    //   - Hovering a row fades a soft tint in and out.
    //   - Selected rows (the owner decides when, e.g. only while it has focus) get a slightly
    //     stronger tint and a Windows 11 style accent pill on the left that grows from its centre.
    //   - The divider under a row fades away as the row lights up.
    // Levels move at a steady rate and are eased when read. With Windows animation effects off
    // they jump straight to their targets.
    internal sealed class RowHighlight : IDisposable
    {
        private const double FadeMs = 120; // unlit to fully lit

        private readonly Control _Owner;
        private readonly Dictionary<int, double> _Hover = new();
        private readonly Dictionary<int, double> _Select = new();
        private readonly HashSet<int> _SelectTargets = new();
        private readonly Stopwatch _Clock = new();
        private Timer _Timer;
        private int _HoverTarget = -1;

        // Where a row is on screen (empty when it isn't shown). When set, an animation frame
        // repaints only the rows that are changing instead of the whole control.
        public Func<int, Rectangle> RowBounds { get; set; }

        public RowHighlight(Control owner)
        {
            this._Owner = owner;
        }

        public int HoverRow
        {
            get => this._HoverTarget;
            set
            {
                if (value != this._HoverTarget)
                {
                    this._HoverTarget = value;
                    this.Start();
                }
            }
        }

        public void SetSelected(IEnumerable<int> rows)
        {
            var next = new HashSet<int>(rows.Where(row => row >= 0));
            if (next.SetEquals(this._SelectTargets) == false)
            {
                this._SelectTargets.Clear();
                this._SelectTargets.UnionWith(next);
                this.Start();
            }
        }

        // Rows were replaced: forget everything without animating.
        public void Reset()
        {
            this._Timer?.Stop();
            this._Hover.Clear();
            this._Select.Clear();
            this._SelectTargets.Clear();
            this._HoverTarget = -1;
        }

        private static double Ease(double v) => v * v * (3 - (2 * v)); // smoothstep

        public double Hover(int row) => this._Hover.TryGetValue(row, out var level) ? Ease(level) : 0;

        public double Select(int row) => this._Select.TryGetValue(row, out var level) ? Ease(level) : 0;

        // The colour behind a row's content (tint, hover, selection), or null for the bare page.
        public Color? Fill(int row, Color back, Color? tint)
        {
            var p = Theme.Current;
            double hover = this.Hover(row);
            double select = this.Select(row);
            if (tint.HasValue == false && hover <= 0 && select <= 0)
            {
                return null;
            }
            Color fill = tint ?? back;
            fill = Palette.Mix(fill, Palette.Mix(back, p.Text, 0.05), hover);
            fill = Palette.Mix(fill, Palette.Mix(back, p.Text, 0.085), select);
            return fill;
        }

        // Paints a row's background: page colour, divider (when wanted), rounded fill and pill.
        // Restores the Graphics' smoothing mode afterwards.
        public void Paint(Graphics g, int index, Rectangle row, Color back, Color? tint, bool divider, int dividerLeft)
        {
            var p = Theme.Current;
            var inner = Rectangle.Inflate(row, 0, -Theme.S(2));
            var smoothing = g.SmoothingMode;

            // No anti-aliasing for straight fills, or their edges half-paint into dark lines.
            g.SmoothingMode = SmoothingMode.None;
            using (var brush = new SolidBrush(back))
            {
                g.FillRectangle(brush, row);
            }

            double lit = Math.Max(this.Hover(index), this.Select(index));
            if (divider == true && tint.HasValue == false && lit < 1)
            {
                using (var pen = new Pen(Palette.Mix(Palette.Mix(back, p.Border, 0.7), back, lit)))
                {
                    g.DrawLine(pen, row.Left + dividerLeft, row.Bottom - 1, row.Right - Theme.S(8), row.Bottom - 1);
                }
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            var fill = this.Fill(index, back, tint);
            if (fill.HasValue == true)
            {
                using (var path = Draw.RoundRect(inner, Theme.S(6)))
                using (var brush = new SolidBrush(fill.Value))
                {
                    g.FillPath(brush, path);
                }
            }

            double select = this.Select(index);
            if (select > 0)
            {
                float height = Theme.S(16) * (float)(0.35 + (0.65 * select));
                float width = Math.Max(2f, Theme.S(3));
                var pill = new RectangleF(inner.X + Theme.S(4), inner.Y + ((inner.Height - height) / 2f), width, height);
                using (var path = new GraphicsPath())
                using (var brush = new SolidBrush(Color.FromArgb((int)Math.Round(255 * Math.Min(1.0, select * 1.4)), p.Accent)))
                {
                    path.AddArc(pill.X, pill.Y, width, width, 180, 180);
                    path.AddArc(pill.X, pill.Bottom - width, width, width, 0, 180);
                    path.CloseFigure();
                    g.FillPath(brush, path);
                }
            }
            g.SmoothingMode = smoothing;
        }

        private void Start()
        {
            if (SystemInformation.UIEffectsEnabled == false || this._Owner.IsHandleCreated == false || this._Owner.Visible == false)
            {
                this._Timer?.Stop();
                this._Hover.Clear();
                if (this._HoverTarget >= 0)
                {
                    this._Hover[this._HoverTarget] = 1;
                }
                this._Select.Clear();
                foreach (int row in this._SelectTargets)
                {
                    this._Select[row] = 1;
                }
                this._Owner.Invalidate();
                return;
            }
            if (this._Timer == null)
            {
                this._Timer = new Timer { Interval = 10 };
                this._Timer.Tick += (sender, e) => this.Step();
            }
            if (this._Timer.Enabled == false)
            {
                this._Clock.Restart();
                this._Timer.Start();
            }
            this.Step();
        }

        private void Step()
        {
            double step = this._Clock.Elapsed.TotalMilliseconds / FadeMs;
            this._Clock.Restart();
            // The rows this frame can change: any still lit, plus the targets.
            var rows = new HashSet<int>(this._Hover.Keys);
            rows.UnionWith(this._Select.Keys);
            rows.UnionWith(this._SelectTargets);
            if (this._HoverTarget >= 0)
            {
                rows.Add(this._HoverTarget);
            }
            bool moving = Move(this._Hover, row => row == this._HoverTarget, new[] { this._HoverTarget }, step);
            moving |= Move(this._Select, row => this._SelectTargets.Contains(row), this._SelectTargets, step);
            this.InvalidateRows(rows);
            if (moving == false)
            {
                this._Timer?.Stop();
            }
        }

        private void InvalidateRows(IEnumerable<int> rows)
        {
            if (this.RowBounds == null)
            {
                this._Owner.Invalidate();
                return;
            }
            foreach (int row in rows)
            {
                var bounds = this.RowBounds(row);
                if (bounds.IsEmpty == false)
                {
                    bounds.Inflate(1, 1);
                    this._Owner.Invalidate(bounds);
                }
            }
        }

        // Moves each row's level towards 1 (lit) or 0; returns whether any is still moving.
        private static bool Move(Dictionary<int, double> levels, Func<int, bool> lit, IEnumerable<int> targets, double step)
        {
            bool moving = false;
            foreach (int row in levels.Keys.Concat(targets.Where(row => row >= 0)).Distinct().ToList())
            {
                double current = levels.TryGetValue(row, out var value) ? value : 0;
                double target = lit(row) ? 1 : 0;
                double next = target > current ? Math.Min(target, current + step) : Math.Max(target, current - step);
                if (next <= 0)
                {
                    levels.Remove(row);
                }
                else
                {
                    levels[row] = next;
                }
                moving |= next != target;
            }
            return moving;
        }

        public void Dispose()
        {
            this._Timer?.Dispose();
        }
    }
}

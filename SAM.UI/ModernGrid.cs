using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SAM.UI
{
    // A DataGridView drawn like the achievement list: no grid lines or boxed cells; rows sit on the
    // page with dividers between them and editable cells drawn as input boxes.
    //
    // Motion (all skipped when Windows animation effects are off):
    //   - hovering a row fades a soft tint in and out;
    //   - the selected row shows only while the grid is in use (it, or its editor, has focus): a
    //     tint plus a Windows 11 style accent pill on the left that grows from its centre;
    //   - when a column becomes editable (or read-only again) its input boxes fade in (or out);
    //   - the cell being edited gets the accent underline used by SearchBox, growing from the
    //     centre as it fades in and shrinking back when editing ends.
    // Colours come from Theme.StyleGrid; this class owns layout, painting and motion.
    internal sealed class ModernGrid : DataGridView
    {
        private int _HoverRow = -1;

        public ModernGrid()
        {
            this.DoubleBuffered = true;
            this.BorderStyle = BorderStyle.None;
            this.CellBorderStyle = DataGridViewCellBorderStyle.None;
            this.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            this.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.ColumnHeadersHeight = Theme.S(40);
            this.EnableHeadersVisualStyles = false;
            this.RowHeadersVisible = false;
            this.AllowUserToResizeRows = false;
            this.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            this.MultiSelect = false;
            this.EditMode = DataGridViewEditMode.EditOnEnter;
            this.RowTemplate.Height = Theme.S(44);
            this.UseSlimScrollBar = true;
        }

        // Optional per-row background (e.g. protected rows), looked up when the row is painted.
        public Func<int, Color?> RowTint { get; set; }

        #region slim scroll bar
        // On by default: replaces the standard scroll bar (which runs alongside the header too) with
        // a slim one that starts under the header. Scrolls by whole rows; the wheel moves three.
        private SlimScrollBar _Slim;

        public bool UseSlimScrollBar
        {
            get => this._Slim != null;
            set
            {
                if (value == false || this._Slim != null)
                {
                    return;
                }
                this.ScrollBars = ScrollBars.None;
                this._Slim = new SlimScrollBar { Visible = false };
                this._Slim.Scroll += (sender, e) => this.ScrollToRow(this._Slim.Value);
                this.Controls.Add(this._Slim);
                this.UpdateSlimScrollBar();
            }
        }

        private int HeaderSpace => this.ColumnHeadersVisible ? this.ColumnHeadersHeight : 0;

        private int RowsInView => Math.Max(1, (this.ClientSize.Height - this.HeaderSpace) / Math.Max(1, this.RowTemplate.Height));

        private int SlimSpace => this._Slim?.Visible == true ? this._Slim.Width + Theme.S(4) : 0;

        private void ScrollToRow(int row)
        {
            int max = Math.Max(0, this.RowCount - this.RowsInView);
            row = Math.Max(0, Math.Min(max, row));
            if (this.RowCount > 0 && row != this.FirstDisplayedScrollingRowIndex)
            {
                this.FirstDisplayedScrollingRowIndex = row;
            }
            this.UpdateSlimScrollBar();
        }

        private void UpdateSlimScrollBar()
        {
            if (this._Slim == null)
            {
                return;
            }
            int view = this.RowsInView;
            bool needed = this.RowCount > view;
            if (this._Slim.BackColor != this.BackgroundColor)
            {
                this._Slim.BackColor = this.BackgroundColor;
            }
            if (needed == true)
            {
                this._Slim.Maximum = this.RowCount - 1;
                this._Slim.LargeChange = view;
                this._Slim.Value = Math.Max(0, this.FirstDisplayedScrollingRowIndex);
                int top = this.HeaderSpace;
                var bounds = new Rectangle(this.ClientSize.Width - this._Slim.Width, top, this._Slim.Width, Math.Max(1, this.ClientSize.Height - top));
                if (this._Slim.Bounds != bounds)
                {
                    this._Slim.Bounds = bounds;
                }
            }
            if (this._Slim.Visible != needed)
            {
                this._Slim.Visible = needed;
                this.Invalidate(); // rows make room for it (or take the space back)
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            this.UpdateSlimScrollBar(); // cheap; catches scrolling from the keyboard and selection
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            this.UpdateSlimScrollBar();
        }

        protected override void OnRowsAdded(DataGridViewRowsAddedEventArgs e)
        {
            base.OnRowsAdded(e);
            this.UpdateSlimScrollBar();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (this._Slim == null)
            {
                base.OnMouseWheel(e);
                return;
            }
            if (this._Slim.Visible == true && e.Delta != 0)
            {
                this.ScrollToRow(Math.Max(0, this.FirstDisplayedScrollingRowIndex) - (Math.Sign(e.Delta) * 3));
            }
            if (e is HandledMouseEventArgs handled)
            {
                handled.Handled = true;
            }
        }
        #endregion

        private bool IsEditable(int column, int row) =>
            row >= 0 && column >= 0 && this.ReadOnly == false && this[column, row].ReadOnly == false;

        // Editable, or a column whose input boxes are still fading out.
        private bool ShowsInput(int column, int row) =>
            this.IsEditable(column, row) || (row >= 0 && column == this._FadeColumn && this._InputFade.Value > 0);

        // The input box drawn in an editable cell; the editing control sits inside it.
        // At most 200 px (scaled) wide and centred in the cell, so a wide column doesn't stretch it.
        private static Rectangle InputBox(Rectangle cell)
        {
            int width = Math.Min(cell.Width - Theme.S(8), Theme.S(200));
            return new Rectangle(cell.X + ((cell.Width - width) / 2), cell.Y + Theme.S(6), width, cell.Height - Theme.S(12));
        }

        private static Padding InputPadding => new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(10));

        protected override void OnCellFormatting(DataGridViewCellFormattingEventArgs e)
        {
            base.OnCellFormatting(e);
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && this.ShowsInput(e.ColumnIndex, e.RowIndex))
            {
                // Keeps the text (and the editing control) inside the input box.
                e.CellStyle.Padding = InputPadding;
            }
        }

        private static TextFormatFlags HorizontalFlags(DataGridViewContentAlignment alignment)
        {
            switch (alignment)
            {
                case DataGridViewContentAlignment.TopCenter:
                case DataGridViewContentAlignment.MiddleCenter:
                case DataGridViewContentAlignment.BottomCenter:
                    return TextFormatFlags.HorizontalCenter;
                case DataGridViewContentAlignment.TopRight:
                case DataGridViewContentAlignment.MiddleRight:
                case DataGridViewContentAlignment.BottomRight:
                    return TextFormatFlags.Right;
                default:
                    return TextFormatFlags.Left;
            }
        }

        // Hover and selection tints, the selection pill and fading dividers, shared with the achievement list.
        // Created on first use: DataGridView's constructor can call the overrides below before ours runs.
        private RowHighlight _Highlight;
        private RowHighlight Highlight => this._Highlight ??= new RowHighlight(this)
        {
            RowBounds = row => row >= 0 && row < this.RowCount ? this.GetRowDisplayRectangle(row, false) : Rectangle.Empty,
        };

        private Color? RowFill(int row) => this.Highlight.Fill(row, this.BackgroundColor, this.RowTint?.Invoke(row));

        protected override void OnRowPrePaint(DataGridViewRowPrePaintEventArgs e)
        {
            base.OnRowPrePaint(e);
            var rowBounds = e.RowBounds;
            rowBounds.Width = Math.Max(0, Math.Min(rowBounds.Width, this.ClientSize.Width - rowBounds.X - this.SlimSpace));
            if (rowBounds.Right < e.RowBounds.Right)
            {
                // The strip beside the slim scroll bar: cells don't paint their own background.
                var smoothing = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.None;
                using (var brush = new SolidBrush(this.BackgroundColor))
                {
                    e.Graphics.FillRectangle(brush, rowBounds.Right, e.RowBounds.Top, e.RowBounds.Right - rowBounds.Right, e.RowBounds.Height);
                }
                e.Graphics.SmoothingMode = smoothing;
            }
            this.Highlight.Paint(e.Graphics, e.RowIndex, rowBounds, this.BackgroundColor, this.RowTint?.Invoke(e.RowIndex),
                e.RowIndex < this.RowCount - 1, Theme.S(8));

            // Cells draw only their content on top of this.
            e.PaintParts &= ~(DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground |
                              DataGridViewPaintParts.Focus | DataGridViewPaintParts.Border);
        }

        protected override void OnRowPostPaint(DataGridViewRowPostPaintEventArgs e)
        {
            base.OnRowPostPaint(e);
            // Row headers are hidden, so show a row's error (e.g. a rejected value) at its right end.
            string error = this.Rows[e.RowIndex].ErrorText;
            if (string.IsNullOrEmpty(error) == false)
            {
                var bounds = new Rectangle(e.RowBounds.Left, e.RowBounds.Top, e.RowBounds.Width - Theme.S(16), e.RowBounds.Height);
                TextRenderer.DrawText(e.Graphics, error, this.Font, bounds, Theme.Current.Danger,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }

        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            base.OnCellPainting(e);
            var p = Theme.Current;
            var g = e.Graphics;

            if (e.RowIndex == -1)
            {
                // Column header: a bold label in the body text colour (so it stands apart from the
                // regular-weight entries), on the page background with a divider underneath.
                if (e.ColumnIndex < 0)
                {
                    return;
                }
                var headerSmoothing = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.None;
                using (var brush = new SolidBrush(this.BackgroundColor))
                {
                    g.FillRectangle(brush, e.CellBounds);
                }
                // Centred in the space above the divider (the cell's last pixel row), nudged up a
                // pixel because the line box includes descender space these labels don't use.
                var text = new Rectangle(e.CellBounds.X + Theme.S(12), e.CellBounds.Y - Theme.S(1), e.CellBounds.Width - Theme.S(24), e.CellBounds.Height - 1);
                TextRenderer.DrawText(g, e.Value as string, this.HeaderFont, text, p.Text,
                    HorizontalFlags(e.CellStyle.Alignment) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                using (var pen = new Pen(p.Border))
                {
                    g.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
                }
                g.SmoothingMode = headerSmoothing;
                e.Handled = true;
                return;
            }

            if (e.ColumnIndex < 0 || this.ShowsInput(e.ColumnIndex, e.RowIndex) == false)
            {
                return;
            }

            // Editable cell: an input box like SearchBox, with the value inside. While the inputs
            // fade in or out, the box blends with the row behind it; the value stays put.
            bool editing = this.IsCurrentCellInEditMode && this.CurrentCell.RowIndex == e.RowIndex && this.CurrentCell.ColumnIndex == e.ColumnIndex;
            bool error = string.IsNullOrEmpty(this.Rows[e.RowIndex].ErrorText) == false;
            var box = InputBox(e.CellBounds);
            Color rowBack = this.BackgroundColor;
            Color under = this.RowFill(e.RowIndex) ?? rowBack;
            double shown = e.ColumnIndex == this._FadeColumn ? this._InputFade.Value : 1.0;
            var smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Draw.RoundRect(new Rectangle(box.X, box.Y, box.Width - 1, box.Height - 1), Theme.S(5)))
            using (var brush = new SolidBrush(Palette.Mix(under, InputFill(rowBack), shown)))
            using (var pen = new Pen(Palette.Mix(under, error ? p.Danger : p.Border, shown)))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            // Accent underline (red on an error), as on SearchBox: grows from the centre and fades in.
            double underline = error ? shown
                : e.RowIndex == this._UnderlineRow && e.ColumnIndex == this._UnderlineColumn ? this._Underline.Value * shown
                : 0;
            if (underline > 0)
            {
                g.SmoothingMode = SmoothingMode.None;
                float full = box.Width - Theme.S(8);
                float width = full * (float)underline;
                Color line = error ? p.Danger : p.Accent;
                using (var brush = new SolidBrush(Color.FromArgb((int)Math.Round(255 * Math.Min(1.0, underline * 1.5)), line)))
                {
                    g.FillRectangle(brush, box.X + Theme.S(4) + ((full - width) / 2), box.Bottom - Theme.S(2), width, Theme.S(2));
                }
            }
            g.SmoothingMode = smoothing;

            if (editing == false)
            {
                e.PaintContent(e.CellBounds);
            }
            e.Handled = true;
        }

        private Font _HeaderFont;
        private Font HeaderFont => this._HeaderFont ??= Theme.MakeFont(10f, FontStyle.Bold);

        private static Color InputFill(Color back) => back == Theme.Current.Surface ? Theme.Current.Background : Theme.Current.Surface;

        // Where the text box sits while editing: inside the drawn input box, clear of its rounded
        // border and underline.
        private static Rectangle InputInterior(Rectangle cell)
        {
            var box = InputBox(cell);
            return new Rectangle(box.X + Theme.S(8), box.Y + Theme.S(4), box.Width - Theme.S(16), box.Height - Theme.S(8));
        }

        // Text cells host their editor inside the input box. Left to the default, the editing panel
        // covers the whole cell and paints a flat block over the box and the row highlight.
        private sealed class InputCell : DataGridViewTextBoxCell
        {
            public override Rectangle PositionEditingPanel(Rectangle cellBounds, Rectangle cellClip, DataGridViewCellStyle cellStyle,
                bool singleVerticalBorderAdded, bool singleHorizontalBorderAdded, bool isFirstDisplayedColumn, bool isFirstDisplayedRow)
            {
                var inner = InputInterior(cellBounds);
                var style = new DataGridViewCellStyle(cellStyle) { Padding = Padding.Empty };
                return base.PositionEditingPanel(inner, Rectangle.Intersect(cellClip, inner), style,
                    false, false, isFirstDisplayedColumn, isFirstDisplayedRow);
            }
        }

        protected override void OnColumnAdded(DataGridViewColumnEventArgs e)
        {
            base.OnColumnAdded(e);
            if (e.Column is DataGridViewTextBoxColumn column && column.CellTemplate?.GetType() == typeof(DataGridViewTextBoxCell))
            {
                column.CellTemplate = new InputCell();
            }
        }

        protected override void OnEditingControlShowing(DataGridViewEditingControlShowingEventArgs e)
        {
            base.OnEditingControlShowing(e);
            Color fill = InputFill(this.BackgroundColor);
            if (e.Control is TextBox box)
            {
                box.BorderStyle = BorderStyle.None;
                box.BackColor = fill;
                box.ForeColor = Theme.Current.Text;
            }
            if (e.Control.Parent != null)
            {
                e.Control.Parent.BackColor = fill; // the editing panel around the text box
            }
            e.CellStyle.BackColor = fill;
        }

        protected override void OnCellBeginEdit(DataGridViewCellCancelEventArgs e)
        {
            base.OnCellBeginEdit(e);
            if (e.Cancel == false)
            {
                this._UnderlineRow = e.RowIndex;
                this._UnderlineColumn = e.ColumnIndex;
                this._Underline.Value = 0;
                this.AnimateTo(this._Underline, 1, UnderlineTime);
            }
            this.InvalidateRow(e.RowIndex);
        }

        protected override void OnCellEndEdit(DataGridViewCellEventArgs e)
        {
            base.OnCellEndEdit(e);
            this.AnimateTo(this._Underline, 0, UnderlineTime); // shrinks back on the cell just left
            this.InvalidateRow(e.RowIndex);
            this.UpdateRowTargets();
        }

        // When a column becomes editable its input boxes fade in; when it turns read-only they fade out.
        protected override void OnColumnStateChanged(DataGridViewColumnStateChangedEventArgs e)
        {
            base.OnColumnStateChanged(e);
            if (e.StateChanged == DataGridViewElementStates.ReadOnly)
            {
                if (this._FadeColumn != e.Column.Index)
                {
                    this._FadeColumn = e.Column.Index;
                    this._InputFade.Value = e.Column.ReadOnly ? 1 : 0;
                }
                this.AnimateTo(this._InputFade, e.Column.ReadOnly ? 0 : 1, InputFadeTime);
            }
        }

        #region hover and selection
        protected override void OnCellMouseEnter(DataGridViewCellEventArgs e)
        {
            base.OnCellMouseEnter(e);
            this.SetHoverRow(e.RowIndex);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            // Moving onto the editing text box also "leaves" the grid; keep the hover if the
            // pointer is still over the row.
            var point = this.PointToClient(Cursor.Position);
            this.SetHoverRow(this.ClientRectangle.Contains(point) ? this.HitTest(point.X, point.Y).RowIndex : -1);
        }

        private void SetHoverRow(int row)
        {
            if (row == this._HoverRow)
            {
                return;
            }
            this._HoverRow = row;
            this.UpdateRowTargets();
        }

        protected override void OnSelectionChanged(EventArgs e)
        {
            base.OnSelectionChanged(e);
            this.UpdateRowTargets();
        }

        // Enter/Leave cover focus moving into the editing text box as well as the grid itself.
        protected override void OnEnter(EventArgs e) { base.OnEnter(e); this.UpdateRowTargets(); }
        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            // Focus hasn't finished moving (and an edit may still be closing), so look once it has.
            if (this.IsHandleCreated == true)
            {
                this.BeginInvoke(new Action(this.UpdateRowTargets));
            }
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); this.UpdateRowTargets(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); this.UpdateRowTargets(); }

        protected override void OnRowsRemoved(DataGridViewRowsRemovedEventArgs e)
        {
            base.OnRowsRemoved(e);
            this.Highlight.Reset();
            this._HoverRow = -1;
            this.UpdateSlimScrollBar();
        }

        private void UpdateRowTargets()
        {
            this.Highlight.HoverRow = this._HoverRow;
            // Selection only shows while the grid (or its editing text box) has focus.
            this.Highlight.SetSelected(this.ContainsFocus
                ? this.SelectedRows.Cast<DataGridViewRow>().Select(row => row.Index)
                : Enumerable.Empty<int>());
        }
        #endregion

        #region animation
        private static readonly TimeSpan UnderlineTime = TimeSpan.FromMilliseconds(167); // as SearchBox
        private static readonly TimeSpan InputFadeTime = TimeSpan.FromMilliseconds(250);

        private sealed class Tween
        {
            public double Value, From, To, Ms;
            public readonly Stopwatch Clock = new();
            public bool Running;
        }

        private readonly Tween _Underline = new();
        private readonly Tween _InputFade = new() { Value = 1, To = 1 };
        private int _UnderlineRow = -1, _UnderlineColumn = -1;
        private int _FadeColumn = -1;

        private Timer _Timer;

        private static bool Animations => SystemInformation.UIEffectsEnabled;

        private void AnimateTo(Tween tween, double to, TimeSpan time)
        {
            if (tween.To == to && (tween.Running || tween.Value == to))
            {
                return;
            }
            tween.From = tween.Value;
            tween.To = to;
            // Scale by the distance left, so reversing mid-way isn't slower than a full run.
            tween.Ms = time.TotalMilliseconds * Math.Max(0.001, Math.Abs(to - tween.From));
            tween.Clock.Restart();
            tween.Running = true;
            this.StartAnimating();
        }

        private void StartAnimating()
        {
            if (Animations == false || this.IsHandleCreated == false || this.Visible == false)
            {
                this.FinishAll();
                this.Invalidate();
                return;
            }
            if (this._Timer == null)
            {
                this._Timer = new Timer { Interval = 10 };
                this._Timer.Tick += (sender, e) => this.Step();
            }
            if (this._Timer.Enabled == false)
            {
                this._Timer.Start();
            }
            this.Step();
        }

        private void FinishAll()
        {
            this._Timer?.Stop();
            foreach (var tween in new[] { this._Underline, this._InputFade })
            {
                tween.Value = tween.To;
                tween.Running = false;
            }
        }

        private void Step()
        {
            bool busy = false;

            foreach (var tween in new[] { this._Underline, this._InputFade })
            {
                if (tween.Running == false)
                {
                    continue;
                }
                double t = Math.Min(1.0, tween.Clock.Elapsed.TotalMilliseconds / Math.Max(1, tween.Ms));
                double eased = 1 - Math.Pow(1 - t, 3); // ease-out cubic
                tween.Value = tween.From + ((tween.To - tween.From) * eased);
                if (t >= 1.0)
                {
                    tween.Value = tween.To;
                    tween.Running = false;
                }
                else
                {
                    busy = true;
                }
            }

            this.Invalidate();
            if (busy == false)
            {
                this._Timer?.Stop();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this._Timer?.Dispose();
                this._Highlight?.Dispose();
                this._HeaderFont?.Dispose();
            }
            base.Dispose(disposing);
        }
        #endregion
    }
}

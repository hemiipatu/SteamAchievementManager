using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Game
{
    // The achievements list in the Windows 11 style: one row per achievement with a checkbox,
    // icon, name, description and unlock time. Rows are the same ListViewItem objects the
    // manager has always used (Checked, Text, SubItems, ImageIndex, Tag = AchievementInfo), so
    // the store / schedule logic is unchanged; only the visible rows are drawn.
    internal sealed class AchievementList : Control
    {
        // Row collection that tells the list to re-layout when it changes.
        internal sealed class RowCollection : Collection<ListViewItem>
        {
            private readonly AchievementList _Owner;

            public RowCollection(AchievementList owner)
            {
                this._Owner = owner;
            }

            public void AddRange(IEnumerable<ListViewItem> items)
            {
                foreach (var item in items)
                {
                    this.Items.Add(item);
                }
                this._Owner.OnRowsChanged();
            }

            protected override void InsertItem(int index, ListViewItem item)
            {
                base.InsertItem(index, item);
                this._Owner.OnRowsChanged();
            }

            protected override void RemoveItem(int index)
            {
                base.RemoveItem(index);
                this._Owner.OnRowsChanged();
            }

            protected override void ClearItems()
            {
                base.ClearItems();
                this._Owner.OnRowsChanged();
            }
        }

        private readonly SlimScrollBar _Scroll = new() { Dock = DockStyle.Right, Visible = false };
        private int _Hover = -1;
        private int _Focus = -1;

        // Hover and selection tints, the selection pill and fading dividers, shared with the statistics grid.
        private RowHighlight _Highlight;
        private RowHighlight Highlight => this._Highlight ??= new RowHighlight(this)
        {
            RowBounds = row => row >= 0 && row < this.Items.Count ? this.RowBounds(row) : Rectangle.Empty,
        };

        // Row checkboxes animate like ModernCheckBox whenever a row's checked state changes (a
        // click, Space, or a bulk lock/unlock); rows seen for the first time just show their state.
        private sealed class CheckMotion
        {
            public double From, To, Start;
        }

        private static readonly double CheckMs = 220;
        private readonly Dictionary<ListViewItem, CheckMotion> _Checks = new();
        private readonly System.Diagnostics.Stopwatch _CheckClock = System.Diagnostics.Stopwatch.StartNew();
        private Timer _CheckTimer;
        private readonly HashSet<ListViewItem> _AnimatingChecks = new();

        private double CheckProgress(CheckMotion motion)
        {
            double distance = Math.Max(0.001, Math.Abs(motion.To - motion.From));
            double t = Math.Min(1.0, (this._CheckClock.Elapsed.TotalMilliseconds - motion.Start) / (CheckMs * distance));
            return motion.From + ((motion.To - motion.From) * (1 - Math.Pow(1 - t, 3))); // ease-out cubic
        }

        private bool IsMoving(CheckMotion motion) =>
            this._CheckClock.Elapsed.TotalMilliseconds - motion.Start < CheckMs * Math.Abs(motion.To - motion.From);

        // Starts an animation for every row whose checked state changed since it was last drawn.
        private void TrackChecks()
        {
            bool animate = SystemInformation.UIEffectsEnabled && this.IsHandleCreated && this.Visible;
            bool started = false;
            foreach (var item in this.Items)
            {
                double target = item.Checked ? 1.0 : 0.0;
                if (this._Checks.TryGetValue(item, out var motion) == false)
                {
                    this._Checks[item] = new CheckMotion { From = target, To = target };
                }
                else if (motion.To != target)
                {
                    double now = animate ? this.CheckProgress(motion) : target;
                    motion.From = now;
                    motion.To = target;
                    motion.Start = this._CheckClock.Elapsed.TotalMilliseconds;
                    started |= animate;
                    if (animate == true)
                    {
                        this._AnimatingChecks.Add(item);
                    }
                }
            }
            if (started == true)
            {
                if (this._CheckTimer == null)
                {
                    this._CheckTimer = new Timer { Interval = 10 };
                    this._CheckTimer.Tick += (sender, e) => this.StepChecks();
                }
                this._CheckTimer.Start();
            }
        }

        // Repaints just the rows whose checkbox is animating (the whole list for a bulk change),
        // including one last frame at the final state.
        private void StepChecks()
        {
            if (this._AnimatingChecks.Count > 24)
            {
                this.Invalidate();
            }
            else
            {
                foreach (var item in this._AnimatingChecks)
                {
                    int index = this.Items.IndexOf(item);
                    if (index >= 0)
                    {
                        var bounds = this.RowBounds(index);
                        bounds.Inflate(1, 1);
                        this.Invalidate(bounds);
                    }
                }
            }
            this._AnimatingChecks.RemoveWhere(item => this._Checks.TryGetValue(item, out var motion) == false || this.IsMoving(motion) == false);
            if (this._AnimatingChecks.Count == 0)
            {
                this._CheckTimer.Stop();
            }
        }

        // The focused row shows as selected only while the list has focus.
        private void UpdateSelection() =>
            this.Highlight.SetSelected(this.Focused && this._Focus >= 0 ? new[] { this._Focus } : new int[0]);
        private int _Updating;
        private int _Rows;

        // Same signature as ListView.ItemCheck: handlers may veto by resetting NewValue.
        public event ItemCheckEventHandler ItemCheck;

        // Raised after the user toggled a row.
        public event EventHandler RowToggled;

        // Shown in place of the rows while there are none (null: nothing).
        private string _EmptyText;

        public string EmptyText
        {
            get => this._EmptyText;
            set
            {
                if (this._EmptyText != value)
                {
                    this._EmptyText = value;
                    this.Invalidate();
                }
            }
        }

        public AchievementList()
        {
            this.Items = new RowCollection(this);
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            this.TabStop = true;
            this.Controls.Add(this._Scroll);
            this._Scroll.ValueChanged += (sender, e) => this.ScrollContent();
        }

        public RowCollection Items { get; }

        // Section headings drawn above rows (key: the index of the first row under the heading),
        // used to group achievements by DLC. They take no row index, so Items, ItemCheck and the
        // manager's store logic see only achievements.
        private Dictionary<int, string> _Headers = new();

        public void SetHeaders(IDictionary<int, string> headers)
        {
            this._Headers = headers == null ? new Dictionary<int, string>() : new Dictionary<int, string>(headers);
            this.OnRowsChanged();
        }

        private bool HasHeader(int index) => index >= 0 && index < this.Items.Count && this._Headers.ContainsKey(index);

        private ImageList _Icons;
        private readonly Dictionary<int, Bitmap> _IconCache = new();

        // Source of the icons (full size); the list keeps its own scaled copies.
        public ImageList Icons
        {
            get => this._Icons;
            set
            {
                this._Icons = value;
                this.ClearIconCache();
            }
        }

        // Drawn at 40% opacity for locked achievements.
        private static readonly System.Drawing.Imaging.ImageAttributes FadedIcon = CreateFade(0.4f);

        private static System.Drawing.Imaging.ImageAttributes CreateFade(float opacity)
        {
            var matrix = new System.Drawing.Imaging.ColorMatrix { Matrix33 = opacity };
            var attributes = new System.Drawing.Imaging.ImageAttributes();
            attributes.SetColorMatrix(matrix);
            return attributes;
        }

        // The icon index for a row: from its AchievementInfo, falling back to the item.
        private int IconIndexOf(ListViewItem item) =>
            item.Tag is Stats.AchievementInfo info && info.IconImageIndex >= 0 ? info.IconImageIndex : item.ImageIndex;

        // A copy of the icon scaled to the row's icon size with high-quality filtering, made once
        // per icon. Index 0 is the blank placeholder.
        private Bitmap GetIcon(int index)
        {
            if (this._Icons == null || index <= 0 || index >= this._Icons.Images.Count)
            {
                return null;
            }
            if (this._IconCache.TryGetValue(index, out var cached) == true)
            {
                return cached;
            }

            using (var source = this._Icons.Images[index]) // returns a new copy each time
            {
                var scaled = new Bitmap(IconSize, IconSize, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, IconSize, IconSize));
                }
                this._IconCache[index] = scaled;
                return scaled;
            }
        }

        private void ClearIconCache()
        {
            foreach (var bitmap in this._IconCache.Values)
            {
                bitmap.Dispose();
            }
            this._IconCache.Clear();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this.ClearIconCache();
                this._Highlight?.Dispose();
                this._CheckTimer?.Dispose();
            }
            base.Dispose(disposing);
        }

        public void BeginUpdate() => this._Updating++;

        public void EndUpdate()
        {
            if (this._Updating > 0)
            {
                this._Updating--;
            }
            if (this._Updating == 0)
            {
                this.OnRowsChanged();
            }
        }

        private void OnRowsChanged()
        {
            if (this._Updating > 0)
            {
                return;
            }
            if (this._Focus >= this.Items.Count)
            {
                this._Focus = this.Items.Count - 1;
            }
            this._Hover = -1;
            this.Highlight.Reset();
            this.UpdateSelection();
            // Forget rows that are gone; new rows start at their current state.
            var current = new HashSet<ListViewItem>(this.Items);
            foreach (var gone in this._Checks.Keys.Where(item => current.Contains(item) == false).ToList())
            {
                this._Checks.Remove(gone);
            }
            this.RecalculateLayout();
            this.Invalidate();
        }

        #region geometry

        private static int RowHeight => Theme.S(68);
        private static int SidePadding => Theme.S(16);
        private static int TopPadding => Theme.S(4);
        private static int IconSize => Theme.S(48);
        private static int RightColumn => Theme.S(200);
        private static int HeaderHeight => Theme.S(44);
        private int Offset => this._Scroll.Visible ? this._Scroll.Value : 0;
        private int ViewWidth => this.ClientSize.Width - (this._Scroll.Visible ? this._Scroll.Width : 0);

        // Top of each row in content coordinates (before scrolling), headings included.
        private int[] _Tops = new int[0];

        private int RowTop(int index)
        {
            if (index >= 0 && index < this._Tops.Length)
            {
                return this._Tops[index];
            }
            // Rows added while updating: laid out properly once the update ends.
            return TopPadding + (index * RowHeight);
        }

        // The row at a content y, or the one under the nearest heading above it.
        private int RowAt(int y)
        {
            int low = 0, high = this._Tops.Length - 1, found = -1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                if (this._Tops[middle] <= y)
                {
                    found = middle;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }
            return found;
        }

        private void RecalculateLayout()
        {
            this._Rows = this.Items.Count;
            this._Tops = new int[this._Rows];
            int y = TopPadding;
            for (int index = 0; index < this._Rows; index++)
            {
                if (this._Headers.ContainsKey(index) == true)
                {
                    y += HeaderHeight;
                }
                this._Tops[index] = y;
                y += RowHeight;
            }
            int content = y + TopPadding;
            int view = this.ClientSize.Height;
            if (content > view && view > 0)
            {
                this._Scroll.LargeChange = Math.Max(1, view);
                this._Scroll.SmallChange = Math.Max(1, RowHeight / 2);
                this._Scroll.Maximum = Math.Max(0, content - 1);
                int max = Math.Max(0, content - view);
                if (this._Scroll.Value > max)
                {
                    this._Scroll.Value = max;
                }
                this._Scroll.Visible = true;
            }
            else
            {
                this._Scroll.Visible = false;
                this._Scroll.Value = 0;
            }
        }

        private Rectangle RowBounds(int index) => new Rectangle(
            SidePadding,
            this.RowTop(index) - this.Offset,
            Math.Max(0, this.ViewWidth - (SidePadding * 2)),
            RowHeight);

        private int HitTest(Point point)
        {
            if (point.X >= this.ViewWidth)
            {
                return -1;
            }
            int index = this.RowAt(point.Y + this.Offset);
            return index >= 0 && index < this.Items.Count && this.RowBounds(index).Contains(point) ? index : -1;
        }

        private void InvalidateRow(int index)
        {
            if (index >= 0 && index < this.Items.Count)
            {
                var bounds = this.RowBounds(index);
                bounds.Inflate(2, 2);
                this.Invalidate(bounds);
            }
        }

        private void EnsureVisible(int index)
        {
            if (index < 0 || this._Scroll.Visible == false)
            {
                return;
            }
            var bounds = this.RowBounds(index);
            int value = this._Scroll.Value;
            int above = this.HasHeader(index) ? HeaderHeight : 0; // keep the row's heading in view
            if (bounds.Top - above < 0)
            {
                value += bounds.Top - above - TopPadding;
            }
            else if (bounds.Bottom > this.ClientSize.Height)
            {
                value += bounds.Bottom - this.ClientSize.Height + TopPadding;
            }
            this.ScrollTo(value);
        }

        private void ScrollTo(int value)
        {
            if (this._Scroll.Visible == false)
            {
                return;
            }
            int max = Math.Max(0, this._Scroll.Maximum - this._Scroll.LargeChange + 1);
            this._Scroll.Value = Math.Max(0, Math.Min(max, value));
        }

        #endregion

        #region painting

        private static bool IsProtected(ListViewItem item) =>
            item.Tag is Stats.AchievementInfo info && (info.Permission & 3) != 0;

        private static bool IsPending(ListViewItem item) =>
            item.Tag is Stats.AchievementInfo info && item.Checked != info.IsAchieved;

        // Scrolling moves the pixels already on screen and paints only the strip that comes into
        // view (see FastScroll), instead of repainting every row for every step.
        private int _ShownOffset; // the offset the pixels on screen were drawn at

        private void ScrollContent()
        {
            int offset = this.Offset;
            int delta = this._ShownOffset - offset;
            this._ShownOffset = offset;
            FastScroll.Scroll(this, delta, new Rectangle(0, 0, this.ViewWidth, this.ClientSize.Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            this._ShownOffset = this.Offset; // whatever is painted now is drawn at this offset
            this.TrackChecks();
            if (this.Items.Count == 0)
            {
                if (string.IsNullOrEmpty(this._EmptyText) == false)
                {
                    var area = new Rectangle(Theme.S(24), TopPadding + Theme.S(24), Math.Max(0, this.ViewWidth - Theme.S(48)), Theme.S(60));
                    TextRenderer.DrawText(
                        g, this._EmptyText, this.Font, area, p.TextMuted, this.BackColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                }
                return;
            }

            {
                var titleFont = Theme.SharedFont(10f, FontStyle.Bold); // shared: not disposed
                int first = Math.Max(0, this.RowAt(this.Offset + e.ClipRectangle.Top));
                int last = Math.Min(this.Items.Count - 1, Math.Max(0, this.RowAt(this.Offset + e.ClipRectangle.Bottom)) + 1);
                for (int index = first; index <= last; index++)
                {
                    if (this.HasHeader(index) == true)
                    {
                        this.PaintHeader(g, p, index);
                    }
                    this.PaintRow(g, p, index, titleFont);
                }
            }
        }

        // A set heading above its first row: the set's name and progress, with a line under it.
        private void PaintHeader(Graphics g, Palette p, int index)
        {
            var row = this.RowBounds(index);
            var area = new Rectangle(row.Left + Theme.S(12), row.Top - HeaderHeight, Math.Max(0, row.Width - Theme.S(24)), HeaderHeight);
            var font = Theme.SharedFont(10.5f, FontStyle.Bold); // shared: not disposed
            TextRenderer.DrawText(g, this._Headers[index], font, new Rectangle(area.X, area.Y, area.Width, area.Height - Theme.S(6)), p.Text,
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            using (var pen = new Pen(p.Border))
            {
                g.DrawLine(pen, area.Left, area.Bottom - 1, area.Right, area.Bottom - 1);
            }
        }

        private void PaintRow(Graphics g, Palette p, int index, Font titleFont)
        {
            var item = this.Items[index];
            var row = this.RowBounds(index);
            bool isProtected = IsProtected(item);
            bool pending = IsPending(item);

            // Row background: protected tint, animated hover and selection (with the accent pill),
            // rounded like Windows 11 list items, and a divider under plain rows.
            this.Highlight.Paint(g, index, row, this.BackColor, isProtected ? p.ProtectedRow : (Color?)null,
                index < this.Items.Count - 1 && this.HasHeader(index + 1) == false, Theme.S(56));
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Checkbox.
            int box = Theme.S(20);
            var check = new Rectangle(row.Left + Theme.S(12), row.Top + ((row.Height - box) / 2), box, box);
            double progress = this._Checks.TryGetValue(item, out var motion) ? this.CheckProgress(motion) : (item.Checked ? 1.0 : 0.0);
            Draw.CheckBox(g, check, progress, isProtected == false, this.BackColor);

            // Icon: full strength when checked (unlocked), faded when locked.
            var icon = new Rectangle(check.Right + Theme.S(14), row.Top + ((row.Height - IconSize) / 2), IconSize, IconSize);
            var bitmap = this.GetIcon(this.IconIndexOf(item));
            if (bitmap != null)
            {
                if (item.Checked == true)
                {
                    g.DrawImageUnscaled(bitmap, icon.X, icon.Y);
                }
                else
                {
                    g.DrawImage(bitmap, icon, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, FadedIcon);
                }
            }
            else
            {
                // Still downloading (or no icon): a quiet placeholder.
                using (var path = Draw.RoundRect(new Rectangle(icon.X, icon.Y, icon.Width - 1, icon.Height - 1), Theme.S(4)))
                using (var brush = new SolidBrush(Palette.Mix(this.BackColor, p.Text, 0.06)))
                {
                    g.FillPath(brush, path);
                }
            }
            using (var path = Draw.RoundRect(new Rectangle(icon.X, icon.Y, icon.Width - 1, icon.Height - 1), Theme.S(4)))
            using (var pen = new Pen(p.Border))
            {
                g.DrawPath(pen, path);
            }

            // Name and description.
            int textLeft = icon.Right + Theme.S(14);
            // The date column gives up width to the name in a narrow window.
            int rightWidth = Math.Min(RightColumn, Math.Max(Theme.S(140), (row.Right - icon.Right) / 3));
            int rightLeft = row.Right - rightWidth;
            int textWidth = Math.Max(Theme.S(40), rightLeft - textLeft - Theme.S(12));
            string description = item.SubItems.Count > 1 ? item.SubItems[1].Text : "";
            var titleRect = new Rectangle(textLeft, row.Top + Theme.S(12), textWidth, titleFont.Height + Theme.S(2));
            TextRenderer.DrawText(g, item.Text, titleFont, titleRect, p.Text,
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            // Only whole lines: a narrow window ends the description with "…" rather than cutting a line in half.
            int lines = Math.Max(1, (row.Bottom - titleRect.Bottom - Theme.S(8)) / this.Font.Height);
            var descriptionRect = new Rectangle(textLeft, titleRect.Bottom + Theme.S(2), textWidth, lines * this.Font.Height);
            TextRenderer.DrawText(g, description, this.Font, descriptionRect, p.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            // Right column: pending change, unlock time, protection.
            var right = new Rectangle(rightLeft, row.Top, rightWidth - Theme.S(12), row.Height);
            string status = null;
            Color statusColor = p.Accent;
            if (pending == true)
            {
                status = item.Checked ? "Unlocks when committed" : "Locks when committed";
            }
            else if (isProtected == true)
            {
                status = "Protected";
                statusColor = p.TextMuted;
            }
            string time = item.SubItems.Count > 2 ? item.SubItems[2].Text : "";
            if (string.IsNullOrEmpty(time) == true && pending == false && isProtected == false)
            {
                // Locked achievements Steam won't unlock: archived, or in DLC this account doesn't own.
                time = item.Checked ? "Unlocked"
                    : item.Tag is Stats.AchievementInfo info && info.CanUnlock == false ? "Can't be unlocked" : "Locked";
            }

            var flags = TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (status != null && string.IsNullOrEmpty(time) == false)
            {
                int half = this.Font.Height + Theme.S(2);
                int top = row.Top + ((row.Height - (half * 2)) / 2);
                TextRenderer.DrawText(g, status, this.Font, new Rectangle(right.X, top, right.Width, half), statusColor, flags);
                TextRenderer.DrawText(g, time, this.Font, new Rectangle(right.X, top + half, right.Width, half), p.TextMuted, flags);
            }
            else
            {
                TextRenderer.DrawText(g, status ?? time, this.Font, right, status != null ? statusColor : p.TextMuted,
                    flags | TextFormatFlags.VerticalCenter);
            }
        }

        #endregion

        #region input

        // Toggles a row the way a click on its checkbox would, letting ItemCheck veto it.
        public void Toggle(int index)
        {
            if (index < 0 || index >= this.Items.Count)
            {
                return;
            }

            var item = this.Items[index];
            var current = item.Checked ? CheckState.Checked : CheckState.Unchecked;
            var args = new ItemCheckEventArgs(index, item.Checked ? CheckState.Unchecked : CheckState.Checked, current);
            this.ItemCheck?.Invoke(this, args);
            if (args.NewValue != current)
            {
                item.Checked = args.NewValue == CheckState.Checked;
                this.InvalidateRow(index);
                this.RowToggled?.Invoke(this, EventArgs.Empty);
                if (this.IsHandleCreated == true)
                {
                    this.AccessibilityNotifyClients(AccessibleEvents.StateChange, index);
                }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            this.RecalculateLayout();
            this.Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hover = this.HitTest(e.Location);
            if (hover != this._Hover)
            {
                this._Hover = hover;
                this.Highlight.HoverRow = hover;
                this.Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            this._Hover = -1;
            this.Highlight.HoverRow = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            this.Focus();
            int index = this.HitTest(e.Location);
            if (index >= 0 && e.Button == MouseButtons.Left)
            {
                this._Focus = index;
                this.UpdateSelection();
                this.NotifyFocus();
                this.Toggle(index);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int lines = SystemInformation.MouseWheelScrollLines > 0 ? SystemInformation.MouseWheelScrollLines : 3;
            this.ScrollTo(this._Scroll.Value - ((e.Delta / 120) * Math.Max(Theme.S(16), (RowHeight * lines) / 3)));
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                case Keys.Space:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int count = this.Items.Count;
            if (count > 0)
            {
                int current = Math.Max(0, this._Focus);
                int page = Math.Max(1, this.ClientSize.Height / RowHeight);
                int? next = e.KeyCode switch
                {
                    Keys.Up => current - 1,
                    Keys.Down => this._Focus < 0 ? 0 : current + 1,
                    Keys.PageUp => current - page,
                    Keys.PageDown => current + page,
                    Keys.Home => 0,
                    Keys.End => count - 1,
                    _ => null,
                };

                if (next.HasValue == true)
                {
                    this._Focus = Math.Max(0, Math.Min(count - 1, next.Value));
                    this.UpdateSelection();
                    this.EnsureVisible(this._Focus);
                    this.NotifyFocus();
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Space && this._Focus >= 0)
                {
                    this.Toggle(this._Focus);
                    e.Handled = true;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { this.UpdateSelection(); base.OnGotFocus(e); this.NotifyFocus(); }

        private void NotifyFocus()
        {
            if (this._Focus >= 0 && this.Focused && this.IsHandleCreated)
            {
                this.AccessibilityNotifyClients(AccessibleEvents.Focus, this._Focus);
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance() => new ListAccessible(this);

        // Screen readers see a list of check boxes: each named by its achievement, ticked when it
        // is (or will be, once committed) unlocked, with its description and state.
        private sealed class ListAccessible : ControlAccessibleObject
        {
            private readonly AchievementList _List;

            public ListAccessible(AchievementList list) : base(list) => this._List = list;

            public override AccessibleRole Role => AccessibleRole.List;

            public override int GetChildCount() => this._List.Items.Count;

            public override AccessibleObject GetChild(int index) =>
                index >= 0 && index < this._List.Items.Count ? new RowAccessible(this._List, this, index) : null;

            public override AccessibleObject GetFocused() =>
                this._List.Focused && this._List._Focus >= 0 ? this.GetChild(this._List._Focus) : null;
        }

        private sealed class RowAccessible : AccessibleObject
        {
            private readonly AchievementList _List;
            private readonly AccessibleObject _Parent;
            private readonly int _Index;

            public RowAccessible(AchievementList list, AccessibleObject parent, int index)
            {
                this._List = list;
                this._Parent = parent;
                this._Index = index;
            }

            private ListViewItem Item => this._Index < this._List.Items.Count ? this._List.Items[this._Index] : null;

            public override string Name => this.Item?.Text;

            public override string Description
            {
                get
                {
                    var item = this.Item;
                    if (item == null)
                    {
                        return null;
                    }
                    string description = item.SubItems.Count > 1 ? item.SubItems[1].Text : "";
                    string state = item.Tag is Stats.AchievementInfo info
                        ? info.Wanted != info.IsAchieved
                            ? (item.Checked ? "unlocks when committed" : "locks when committed")
                            : (info.Permission & 3) != 0 ? "protected"
                            : item.Checked ? "unlocked" : info.CanUnlock ? "locked" : "can't be unlocked"
                        : "";
                    return string.IsNullOrEmpty(description) ? state : description + ". " + state;
                }
            }

            public override AccessibleRole Role => AccessibleRole.CheckButton;

            public override AccessibleObject Parent => this._Parent;

            public override string DefaultAction => this.Item?.Checked == true ? "Untick" : "Tick";

            public override void DoDefaultAction() => this._List.Toggle(this._Index);

            public override Rectangle Bounds => this._List.RectangleToScreen(this._List.RowBounds(this._Index));

            public override AccessibleStates State
            {
                get
                {
                    var state = AccessibleStates.Focusable | AccessibleStates.Selectable;
                    if (this.Item?.Checked == true)
                    {
                        state |= AccessibleStates.Checked;
                    }
                    if (this._Index == this._List._Focus)
                    {
                        state |= AccessibleStates.Selected;
                        if (this._List.Focused)
                        {
                            state |= AccessibleStates.Focused;
                        }
                    }
                    return state;
                }
            }
        }
        protected override void OnLostFocus(EventArgs e) { this.UpdateSelection(); base.OnLostFocus(e); }

        #endregion
    }
}

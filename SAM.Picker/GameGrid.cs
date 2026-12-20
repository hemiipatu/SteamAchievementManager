using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Picker
{
    // A scrolling grid of game cards (logo on top, name centred underneath).
    //
    // Speed: each card in (or near) the view is rendered once into its own bitmap - background,
    // logo and name - and re-rendered only when its look changes (hover, selection, its logo
    // arriving, the theme). Painting is then just copying those bitmaps, so scrolling through a
    // library of thousands of games stays smooth. Cards that scroll well out of view are dropped
    // from the cache, so memory stays bounded.
    internal sealed class GameGrid : Control
    {
        private readonly SlimScrollBar _Scroll = new() { Dock = DockStyle.Right, Visible = false };
        private IReadOnlyList<GameInfo> _Items = Array.Empty<GameInfo>();
        private IReadOnlyList<Bitmap> _Logos;
        private Size _LogoSize = new(184, 69);

        private sealed class CachedCard
        {
            public Bitmap Bitmap;
            public int Index;  // position when rendered (eviction)
            public int State;  // 0 normal, 1 hover, 2 selected
            public int Image;  // logo index drawn
            public int Stamp;  // theme/size/font generation drawn with
            public int Progress; // whole percent drawn, -1 for none, NoAchievements for that badge
        }

        private readonly Dictionary<GameInfo, CachedCard> _Cache = new();
        private int _Stamp;
        private Font _StampFont;
        private int _Selected = -1;
        private int _Hover = -1;
        private int _Columns = 1;
        private int _Rows;
        private int _Left;
        private int _VisibleFirst = -1;
        private int _VisibleLast = -1;
        private string _Typed = "";
        private DateTime _TypedAt;

        private Bitmap _CardNormal;
        private Bitmap _CardHover;
        private Bitmap _CardSelected;
        private Palette _CardPalette;
        private Size _CardBitmapSize;

        // Raised when a card is double-clicked or Enter is pressed.
        public event EventHandler ItemActivate;

        // Raised when the range of cards in (or just around) the view changes.
        public event EventHandler VisibleRangeChanged;

        public GameGrid()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            this.TabStop = true;
            this.Controls.Add(this._Scroll);
            this._Scroll.ValueChanged += (sender, e) =>
            {
                this.UpdateVisibleRange();
                this.ScrollContent();
            };
        }

        // Logos by GameInfo.ImageIndex, all of the given size. Index 0 (no logo yet, or none)
        // is drawn as a letter tile instead.
        public void SetLogos(IReadOnlyList<Bitmap> logos, Size size)
        {
            this._Logos = logos;
            this._LogoSize = size;
            this.RecalculateLayout();
            this.InvalidateAll();
        }

        // Redraw one card (e.g. its logo has just arrived) without repainting the whole grid.
        public void InvalidateItem(int index) => this.InvalidateCard(index);

        public int Count => this._Items.Count;

        public int SelectedIndex
        {
            get => this._Selected;
            set
            {
                int index = this._Items.Count == 0 ? -1 : Math.Max(-1, Math.Min(value, this._Items.Count - 1));
                if (index == this._Selected)
                {
                    return;
                }
                this.InvalidateCard(this._Selected);
                this._Selected = index;
                this.InvalidateCard(index);
                this.EnsureVisible(index);
                if (index >= 0 && this.IsHandleCreated == true)
                {
                    this.AccessibilityNotifyClients(AccessibleEvents.Selection, index);
                    if (this.Focused == true)
                    {
                        this.AccessibilityNotifyClients(AccessibleEvents.Focus, index);
                    }
                }
            }
        }

        // First and last index worth loading logos for: the cards in view plus two rows either side.
        public bool IsIndexInView(int index) => index >= this._VisibleFirst && index <= this._VisibleLast;

        public int VisibleFirst => this._VisibleFirst;
        public int VisibleLast => this._VisibleLast;

        #region scrolling
        // Scrolling moves the pixels already on screen and paints only the strip that comes
        // into view (see FastScroll), instead of repainting every card for every step.
        private int _ShownOffset; // the offset the pixels on screen were drawn at

        private void ScrollContent()
        {
            int offset = this.Offset;
            int delta = this._ShownOffset - offset;
            this._ShownOffset = offset;
            FastScroll.Scroll(this, delta, new Rectangle(0, 0, this.ViewWidth, this.ClientSize.Height));
        }

        // Anything that redraws the whole view (new items, a new layout) resets the baseline.
        private void InvalidateAll()
        {
            this._ShownOffset = this.Offset;
            this.Invalidate();
        }
        #endregion

        public void SetItems(IReadOnlyList<GameInfo> items)
        {
            this._Items = items ?? Array.Empty<GameInfo>();
            this._Selected = -1;
            this._Hover = -1;
            this._Scroll.Value = 0;
            this._VisibleFirst = this._VisibleLast = -1; // new items: always report the range
            this.RecalculateLayout();
            this.InvalidateAll();
        }

        #region geometry

        private Size LogoSize => this._LogoSize;
        // The space round the cards; the page lines its content up with the cards, not this.
        public static int OuterPadding => Theme.S(12);
        private static int Gap => Theme.S(12);
        private static int CardPadding => Theme.S(8);
        private static int TextHeight => Theme.S(26);

        private Size CardSize
        {
            get
            {
                var logo = this.LogoSize;
                return new Size(
                    logo.Width + (CardPadding * 2),
                    CardPadding + logo.Height + Theme.S(4) + TextHeight + Theme.S(4));
            }
        }

        private int CellWidth => this.CardSize.Width + Gap;
        private int CellHeight => this.CardSize.Height + Gap;
        private int Offset => this._Scroll.Visible ? this._Scroll.Value : 0;
        private int ViewWidth => this.ClientSize.Width - (this._Scroll.Visible ? this._Scroll.Width : 0);

        private void RecalculateLayout()
        {
            int viewHeight = this.ClientSize.Height;
            int count = this._Items.Count;
            bool barVisible = false;
            int columns = 1, rows = 0, contentHeight = 0;

            // Work out whether the scrollbar is needed; it can only become needed, never unneeded,
            // when it takes width away, so two passes are enough.
            for (int pass = 0; pass < 2; pass++)
            {
                int width = this.ClientSize.Width - (barVisible ? this._Scroll.Width : 0);
                columns = Math.Max(1, (width - (OuterPadding * 2) + Gap) / this.CellWidth);
                rows = count == 0 ? 0 : (count + columns - 1) / columns;
                contentHeight = rows == 0 ? 0 : (OuterPadding * 2) + (rows * this.CellHeight) - Gap;
                bool needed = contentHeight > viewHeight;
                if (needed == barVisible)
                {
                    break;
                }
                barVisible = needed;
            }

            this._Columns = columns;
            this._Rows = rows;

            if (barVisible == true && viewHeight > 0)
            {
                this._Scroll.LargeChange = Math.Max(1, viewHeight);
                this._Scroll.SmallChange = Math.Max(1, this.CellHeight / 3);
                this._Scroll.Maximum = Math.Max(0, contentHeight - 1);
                int maxValue = Math.Max(0, contentHeight - viewHeight);
                if (this._Scroll.Value > maxValue)
                {
                    this._Scroll.Value = maxValue;
                }
                this._Scroll.Visible = true;
            }
            else
            {
                this._Scroll.Visible = false;
                this._Scroll.Value = 0;
            }

            // Centre the columns so the left and right margins match and nothing is cut off.
            int gridWidth = (columns * this.CellWidth) - Gap;
            // Cards start at the left, in line with the page's other content; spare width is on the right.
            this._Left = OuterPadding;

            this.UpdateVisibleRange();
        }

        private Rectangle CardBounds(int index)
        {
            int row = index / this._Columns;
            int column = index % this._Columns;
            var size = this.CardSize;
            return new Rectangle(
                this._Left + (column * this.CellWidth),
                OuterPadding + (row * this.CellHeight) - this.Offset,
                size.Width,
                size.Height);
        }

        private int HitTest(Point point)
        {
            if (point.X >= this.ViewWidth)
            {
                return -1;
            }

            int column = (point.X - this._Left) / this.CellWidth;
            int row = (point.Y + this.Offset - OuterPadding) / this.CellHeight;
            if (point.X < this._Left || column >= this._Columns || point.Y + this.Offset < OuterPadding)
            {
                return -1;
            }

            int index = (row * this._Columns) + column;
            if (index < 0 || index >= this._Items.Count)
            {
                return -1;
            }
            return this.CardBounds(index).Contains(point) ? index : -1;
        }

        private void UpdateVisibleRange()
        {
            int first = -1, last = -1;
            if (this._Items.Count > 0 && this._Rows > 0)
            {
                int firstRow = Math.Max(0, ((this.Offset - OuterPadding) / this.CellHeight) - 2);
                int lastRow = Math.Min(this._Rows - 1, ((this.Offset + this.ClientSize.Height - OuterPadding) / this.CellHeight) + 2);
                first = firstRow * this._Columns;
                last = Math.Min(this._Items.Count - 1, ((lastRow + 1) * this._Columns) - 1);
            }

            if (first != this._VisibleFirst || last != this._VisibleLast)
            {
                this._VisibleFirst = first;
                this._VisibleLast = last;
                this.EvictCards();
                this.VisibleRangeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void EnsureVisible(int index)
        {
            if (index < 0 || this._Scroll.Visible == false)
            {
                return;
            }

            var bounds = this.CardBounds(index);
            int value = this._Scroll.Value;
            if (bounds.Top < OuterPadding)
            {
                value += bounds.Top - OuterPadding;
            }
            else if (bounds.Bottom > this.ClientSize.Height - OuterPadding)
            {
                value += bounds.Bottom - (this.ClientSize.Height - OuterPadding);
            }
            this.ScrollTo(value);
        }

        // A card's top edge in the view, so a re-sort can put it back at the same height.
        public int CardTop(int index) => this.CardBounds(index).Top;

        // Scrolls so the card's top edge sits at top (clamped to the scroll range).
        public void ScrollCardTo(int index, int top)
        {
            if (index < 0 || index >= this._Items.Count)
            {
                return;
            }
            this.ScrollTo(this._Scroll.Value + this.CardBounds(index).Top - top);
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

        private void InvalidateCard(int index)
        {
            if (index >= 0 && index < this._Items.Count)
            {
                var bounds = this.CardBounds(index);
                bounds.Inflate(2, 2);
                this.Invalidate(bounds);
            }
        }

        #endregion

        #region painting

        private void EnsureCardBitmaps()
        {
            var palette = Theme.Current;
            var size = this.CardSize;
            if (this._CardNormal != null && ReferenceEquals(palette, this._CardPalette) && size == this._CardBitmapSize)
            {
                return;
            }

            this.DisposeCardBitmaps();
            this._CardPalette = palette;
            this._CardBitmapSize = size;
            this._CardNormal = RenderCard(size, palette.Background, palette.Surface, palette.Border, 1f);
            this._CardHover = RenderCard(size, palette.Background, palette.SurfaceHover, Palette.Mix(palette.Border, palette.Text, 0.15), 1f);
            this._CardSelected = RenderCard(size, palette.Background, palette.Selected, palette.Accent, Math.Max(2f, Theme.S(2)));
        }

        private static Bitmap RenderCard(Size size, Color background, Color fill, Color border, float borderWidth)
        {
            var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            using (var backBrush = new SolidBrush(background))
            using (var fillBrush = new SolidBrush(fill))
            using (var pen = new Pen(border, borderWidth))
            {
                g.FillRectangle(backBrush, 0, 0, size.Width, size.Height);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int inset = (int)Math.Ceiling(borderWidth / 2);
                var rect = new Rectangle(inset, inset, size.Width - 1 - (inset * 2), size.Height - 1 - (inset * 2));
                using (var path = Draw.RoundRect(rect, Theme.S(6)))
                {
                    g.FillPath(fillBrush, path);
                    g.DrawPath(pen, path);
                }
            }
            return bitmap;
        }

        private void DisposeCardBitmaps()
        {
            this._CardNormal?.Dispose();
            this._CardHover?.Dispose();
            this._CardSelected?.Dispose();
            this._CardNormal = this._CardHover = this._CardSelected = null;
        }

        // Drop cached cards that are no longer near the view (or no longer at that position).
        private void EvictCards()
        {
            if (this._Cache.Count == 0)
            {
                return;
            }
            List<GameInfo> gone = null;
            foreach (var pair in this._Cache)
            {
                int index = pair.Value.Index;
                bool keep = index >= this._VisibleFirst && index <= this._VisibleLast &&
                    index < this._Items.Count && ReferenceEquals(this._Items[index], pair.Key);
                if (keep == false)
                {
                    (gone ??= new()).Add(pair.Key);
                }
            }
            if (gone != null)
            {
                foreach (var info in gone)
                {
                    this._Cache[info].Bitmap.Dispose();
                    this._Cache.Remove(info);
                }
            }
        }

        private void ClearCardCache()
        {
            foreach (var card in this._Cache.Values)
            {
                card.Bitmap.Dispose();
            }
            this._Cache.Clear();
        }

        // CachedCard.Progress for a game Steam lists with no achievements at all.
        private const int NoAchievements = -2;

        // A neutral tile with the game's initial, shown in the logo's place.
        private void DrawLetterTile(Graphics g, string name, Rectangle logo, Color cardFill)
        {
            var palette = Theme.Current;
            var tile = Palette.Mix(cardFill, Color.FromArgb(127, 127, 127), 0.16);
            using (var back = new SolidBrush(tile))
            {
                g.FillRectangle(back, logo);
            }
            using (var font = Theme.MakeFont(this.Font.SizeInPoints * 2.5f, FontStyle.Bold))
            {
                TextRenderer.DrawText(
                    g, GameArt.Initial(name), font, logo, palette.TextMuted, tile,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        // Achievement completion in the logo's top-right corner: accent coloured at 100%,
        // otherwise a dark pill that reads on any logo. NoAchievements shows that in words.
        private void DrawProgressBadge(Graphics g, int percent, Rectangle logo)
        {
            var palette = Theme.Current;
            string text = percent == NoAchievements
                ? "No achievements"
                : percent.ToString(System.Globalization.CultureInfo.CurrentCulture) + "%";
            var oldHint = g.TextRenderingHint;
            var oldSmoothing = g.SmoothingMode;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var font = new Font(this.Font.FontFamily, this.Font.Size * 0.85f, FontStyle.Bold))
            using (var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                var measured = g.MeasureString(text, font, PointF.Empty, format);
                int width = (int)Math.Ceiling(measured.Width) + Theme.S(10);
                int height = (int)Math.Ceiling(measured.Height) + Theme.S(4);
                var badge = new Rectangle(logo.Right - width - Theme.S(4), logo.Top + Theme.S(4), width, height);
                bool complete = percent >= 100;
                using (var path = Draw.RoundRect(badge, height / 2))
                using (var back = new SolidBrush(complete ? palette.Accent : Color.FromArgb(200, 0, 0, 0)))
                using (var fore = new SolidBrush(complete ? palette.AccentText : Color.White))
                {
                    g.FillPath(back, path);
                    g.DrawString(text, font, fore, badge, format);
                }
            }
            g.TextRenderingHint = oldHint;
            g.SmoothingMode = oldSmoothing;
        }

        // The card for an item, rendered if it isn't cached or its look has changed.
        private Bitmap GetCard(int index)
        {
            var info = this._Items[index];
            int state = index == this._Selected ? 2 : index == this._Hover ? 1 : 0;
            int image = this._Logos != null && info.ImageIndex > 0 && info.ImageIndex < this._Logos.Count && this._Logos[info.ImageIndex] != null
                ? info.ImageIndex
                : 0;
            int progress = info.Progress is { } known
                ? (known.Total > 0 ? (int)Math.Floor(known.Percent) : NoAchievements)
                : -1;
            if (this._Cache.TryGetValue(info, out var cached) == true)
            {
                cached.Index = index;
                if (cached.State == state && cached.Image == image && cached.Stamp == this._Stamp && cached.Progress == progress)
                {
                    return cached.Bitmap;
                }
                cached.Bitmap.Dispose();
            }
            else
            {
                cached = new CachedCard();
                this._Cache[info] = cached;
            }

            var size = this.CardSize;
            var logoSize = this.LogoSize;
            // 32-bit RGB without alpha: GDI text drawn into an alpha bitmap comes out see-through.
            Bitmap fast;
            using (var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    var background = state == 2 ? this._CardSelected : state == 1 ? this._CardHover : this._CardNormal;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(background, 0, 0);
                    g.CompositingMode = CompositingMode.SourceOver;

                    var palette = Theme.Current;
                    Color fill = state == 2 ? palette.Selected : state == 1 ? palette.SurfaceHover : palette.Surface;
                    int logoX = (size.Width - logoSize.Width) / 2;
                    int logoY = CardPadding;
                    var logos = this._Logos;
                    var logo = logos != null && image > 0 ? logos[image] : null;
                    if (logo == null)
                    {
                        this.DrawLetterTile(g, info.Name, new Rectangle(logoX, logoY, logoSize.Width, logoSize.Height), fill);
                    }
                    else
                    {
                        if (logo.Size == logoSize)
                        {
                            g.DrawImageUnscaled(logo, logoX, logoY);
                        }
                        else
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(logo, new Rectangle(logoX, logoY, logoSize.Width, logoSize.Height));
                        }
                    }

                    if (progress >= 0 || progress == NoAchievements)
                    {
                        this.DrawProgressBadge(g, progress, new Rectangle(logoX, logoY, logoSize.Width, logoSize.Height));
                    }
                    if (progress >= 0 && info.Progress is { } shown)
                    {
                        // A thin bar along the logo's foot, so progress reads at a glance.
                        int barHeight = Math.Max(2, Theme.S(3));
                        var bar = new Rectangle(logoX, logoY + logoSize.Height - barHeight, logoSize.Width, barHeight);
                        int done = (int)Math.Round(bar.Width * shown.Percent / 100.0);
                        using (var track = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
                        using (var fillBrush = new SolidBrush(palette.Accent))
                        {
                            g.FillRectangle(track, bar);
                            g.FillRectangle(fillBrush, bar.X, bar.Y, done, bar.Height);
                        }
                    }

                    var textRect = new Rectangle(CardPadding, logoY + logoSize.Height + Theme.S(4), size.Width - (CardPadding * 2), TextHeight);
                    TextRenderer.DrawText(
                        g, info.Name, this.Font, textRect, palette.Text, fill,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }

                // Copied to premultiplied ARGB (fully opaque): the format GDI+ draws fastest.
                fast = bitmap.Clone(new Rectangle(0, 0, size.Width, size.Height), PixelFormat.Format32bppPArgb);
            }
            cached.Bitmap = fast;
            cached.State = state;
            cached.Image = image;
            cached.Progress = progress;
            cached.Stamp = this._Stamp;
            return fast;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(this.BackColor);
            this._ShownOffset = this.Offset; // whatever is painted now is drawn at this offset

            if (this._Items.Count == 0 || this._Rows == 0)
            {
                return;
            }

            // A new theme, card size or font: every cached card is stale.
            var palette = Theme.Current;
            bool fresh = this._CardNormal == null || ReferenceEquals(palette, this._CardPalette) == false || this.CardSize != this._CardBitmapSize;
            this.EnsureCardBitmaps();
            if (fresh == true || ReferenceEquals(this.Font, this._StampFont) == false)
            {
                this._StampFont = this.Font;
                this._Stamp++;
                this.ClearCardCache();
            }

            var clip = e.ClipRectangle;
            int firstRow = Math.Max(0, (this.Offset + clip.Top - OuterPadding) / this.CellHeight);
            int lastRow = Math.Min(this._Rows - 1, (this.Offset + clip.Bottom - OuterPadding) / this.CellHeight);
            int first = firstRow * this._Columns;
            int last = Math.Min(this._Items.Count - 1, ((lastRow + 1) * this._Columns) - 1);

            // Opaque bitmaps copied 1:1: no blending or scaling needed.
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            for (int index = first; index <= last; index++)
            {
                var card = this.CardBounds(index);
                if (card.IntersectsWith(clip) == true)
                {
                    g.DrawImageUnscaled(this.GetCard(index), card.X, card.Y);
                }
            }
        }

        #endregion

        #region input

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            this.RecalculateLayout();
            this.InvalidateAll();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hover = this.HitTest(e.Location);
            if (hover != this._Hover)
            {
                this.InvalidateCard(this._Hover);
                this._Hover = hover;
                this.InvalidateCard(hover);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            this.InvalidateCard(this._Hover);
            this._Hover = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            this.Focus();
            int index = this.HitTest(e.Location);
            if (index >= 0)
            {
                this.SelectedIndex = index;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (this.HitTest(e.Location) >= 0 && this._Selected >= 0)
            {
                this.ItemActivate?.Invoke(this, EventArgs.Empty);
            }
            base.OnMouseDoubleClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int lines = SystemInformation.MouseWheelScrollLines > 0 ? SystemInformation.MouseWheelScrollLines : 3;
            int step = Math.Max(Theme.S(16), (this.CellHeight * lines) / 6);
            this.ScrollTo(this._Scroll.Value - ((e.Delta / 120) * step));
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                case Keys.Enter:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int count = this._Items.Count;
            if (count > 0)
            {
                int current = Math.Max(0, this._Selected);
                int rowsPerPage = Math.Max(1, this.ClientSize.Height / this.CellHeight);
                int? next = e.KeyCode switch
                {
                    Keys.Left => current - 1,
                    Keys.Right => current + 1,
                    Keys.Up => current - this._Columns,
                    Keys.Down => current + this._Columns,
                    Keys.PageUp => current - (this._Columns * rowsPerPage),
                    Keys.PageDown => current + (this._Columns * rowsPerPage),
                    Keys.Home => 0,
                    Keys.End => count - 1,
                    _ => null,
                };

                if (next.HasValue == true)
                {
                    this.SelectedIndex = Math.Max(0, Math.Min(count - 1, next.Value));
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Enter && this._Selected >= 0)
                {
                    this.ItemActivate?.Invoke(this, EventArgs.Empty);
                    e.Handled = true;
                }
            }
            base.OnKeyDown(e);
        }

        // Type the start of a name to jump to it, like the old list.
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (char.IsControl(e.KeyChar) == false && this._Items.Count > 0)
            {
                var now = DateTime.UtcNow;
                if ((now - this._TypedAt).TotalMilliseconds > 1000)
                {
                    this._Typed = "";
                }
                this._TypedAt = now;
                this._Typed += e.KeyChar;

                int count = this._Items.Count;
                int start = this._Typed.Length == 1 ? this._Selected + 1 : Math.Max(0, this._Selected);
                for (int i = 0; i < count; i++)
                {
                    int index = (start + i + count) % count;
                    var name = this._Items[index].Name;
                    if (name != null && name.StartsWith(this._Typed, StringComparison.CurrentCultureIgnoreCase) == true)
                    {
                        this.SelectedIndex = index;
                        break;
                    }
                }
                e.Handled = true;
            }
            base.OnKeyPress(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            this.InvalidateCard(this._Selected);
            base.OnGotFocus(e);
            if (this._Selected >= 0)
            {
                this.AccessibilityNotifyClients(AccessibleEvents.Focus, this._Selected);
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance() => new GridAccessible(this);

        // Screen readers see a list of games: each item is named by the game, with its progress.
        private sealed class GridAccessible : ControlAccessibleObject
        {
            private readonly GameGrid _Grid;

            public GridAccessible(GameGrid grid) : base(grid) => this._Grid = grid;

            public override AccessibleRole Role => AccessibleRole.List;

            public override int GetChildCount() => this._Grid._Items.Count;

            public override AccessibleObject GetChild(int index) =>
                index >= 0 && index < this._Grid._Items.Count ? new CardAccessible(this._Grid, this, index) : null;

            public override AccessibleObject GetFocused() =>
                this._Grid.Focused && this._Grid._Selected >= 0 ? this.GetChild(this._Grid._Selected) : null;

            public override AccessibleObject GetSelected() =>
                this._Grid._Selected >= 0 ? this.GetChild(this._Grid._Selected) : null;
        }

        private sealed class CardAccessible : AccessibleObject
        {
            private readonly GameGrid _Grid;
            private readonly AccessibleObject _Parent;
            private readonly int _Index;

            public CardAccessible(GameGrid grid, AccessibleObject parent, int index)
            {
                this._Grid = grid;
                this._Parent = parent;
                this._Index = index;
            }

            private GameInfo Info => this._Index < this._Grid._Items.Count ? this._Grid._Items[this._Index] : null;

            public override string Name => this.Info?.Name;

            public override string Description => this.Info?.Progress is { } progress
                ? progress.Total > 0
                    ? $"{progress.Unlocked} of {progress.Total} achievements unlocked"
                    : "No achievements"
                : null;

            public override AccessibleRole Role => AccessibleRole.ListItem;

            public override AccessibleObject Parent => this._Parent;

            public override string DefaultAction => "Open";

            public override void DoDefaultAction()
            {
                this._Grid.SelectedIndex = this._Index;
                this._Grid.ItemActivate?.Invoke(this._Grid, EventArgs.Empty);
            }

            public override Rectangle Bounds => this._Grid.RectangleToScreen(this._Grid.CardBounds(this._Index));

            public override AccessibleStates State
            {
                get
                {
                    var state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                    if (this._Index == this._Grid._Selected)
                    {
                        state |= AccessibleStates.Selected;
                        if (this._Grid.Focused == true)
                        {
                            state |= AccessibleStates.Focused;
                        }
                    }
                    return state;
                }
            }
        }
        protected override void OnLostFocus(EventArgs e) { this.InvalidateCard(this._Selected); base.OnLostFocus(e); }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this.DisposeCardBitmaps();
                this.ClearCardCache();
            }
            base.Dispose(disposing);
        }
    }
}

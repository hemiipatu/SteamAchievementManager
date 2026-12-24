using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SAM.UI
{
    // The left column every SAM page shares: a fixed-width stack of cards holding that page's
    // settings and actions, beside the page's content.
    internal static class Pane
    {
        // Wide enough for "Games without achievements" and its count; grows a little with
        // Windows' text size so the column's labels wrap instead of clipping.
        public static int Width => Theme.S((int)Math.Round(288 * Math.Min(Theme.TextScale, 1.4f)));

        // The spacing every page shares: the window's side margin (the title, the tabs and the
        // left column's cards all start here), the gap between the column and the content
        // beside it, and the space above both under the tabs.
        public static int Edge => Theme.S(24);
        public static int Gutter => Theme.S(24);
        public static int Top => Theme.S(16);

        // Where the window's title starts: text is drawn a little in from its label's edge, so
        // the label starts that much before Edge.
        public static int TitleInset => Theme.S(16);

        // The top of a window: its title, the line under it, then the tabs.
        public static Label Title(string text) => new()
        {
            Text = text,
            AutoSize = true,
            AutoEllipsis = true,
            UseMnemonic = false,
            Font = Theme.MakeFont(20f, FontStyle.Bold, display: true),
            Margin = new Padding(0, 0, 0, Theme.S(2)),
        };

        public static Label Subtitle() => new()
        {
            AutoSize = true,
            Tag = "muted",
            UseMnemonic = false,
            Margin = new Padding(Theme.S(4), 0, 0, 0), // in line with the title's first letter
        };

        // The title lines on the left, the "···" menu's button on the right.
        public static TableLayoutPanel Header(ModernButton menuButton, params Control[] lines)
        {
            var stack = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Margin = Padding.Empty,
            };
            stack.Controls.AddRange(lines);

            menuButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            menuButton.Margin = new Padding(0, Theme.S(4), 0, 0);
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = new Padding(TitleInset, Theme.S(18), Edge, Theme.S(6)),
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.Controls.Add(stack, 0, 0);
            header.Controls.Add(menuButton, 1, 0);
            return header;
        }

        // The tabs, their text in line with the title.
        public static Panel Tabs(PivotBar pivot)
        {
            pivot.Dock = DockStyle.Top;
            var host = new Panel { Dock = DockStyle.Top, Height = pivot.Height, Padding = new Padding(Edge - PivotBar.TextInset, 0, 0, 0) };
            host.Controls.Add(pivot);
            return host;
        }

        // The scrolling column the cards go in. Its scroll bar takes room only while it shows
        // (a short window), so the gap to the content stays the same otherwise.
        public static FlowLayoutPanel Column()
        {
            int width = Width + Edge;
            var column = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Dock = DockStyle.Left,
                Width = width,
                Padding = new Padding(Edge, Top, 0, Top),
                Margin = Padding.Empty,
            };
            column.Layout += (sender, e) =>
            {
                int wanted = width + (column.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
                if (column.Width != wanted)
                {
                    column.Width = wanted;
                }
            };
            return column;
        }

        // The panel the page's content fills, beside the column: the gutter on its left, the
        // window's margin on its right (none when the content runs to the edge with its own
        // scroll bar), and the same space as the column above and below.
        public static Panel ContentHost(bool toRightEdge = false, int inset = 0) => new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(Gutter - inset, Top - inset, toRightEdge ? 0 : Edge, toRightEdge ? 0 : Top),
        };

        // A label that wraps inside a card.
        public static Label Text(string text, bool muted = true) => new()
        {
            Text = text,
            AutoSize = true,
            UseMnemonic = false,
            MaximumSize = new Size(PaneCard.InnerWidth, 0),
            Tag = muted ? "muted" : null,
            Margin = new Padding(0, 0, 0, Theme.S(6)),
        };

        // A link-style action inside a card.
        public static LinkLabel Link(string text, Action action)
        {
            var link = new LinkLabel
            {
                Text = text,
                AutoSize = true,
                LinkBehavior = LinkBehavior.HoverUnderline,
                Margin = new Padding(0, Theme.S(4), Theme.S(12), Theme.S(2)),
                TabStop = true,
            };
            link.LinkClicked += (sender, e) => action();
            return link;
        }

        // A row of controls side by side (buttons, links).
        public static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = true,
                MaximumSize = new Size(PaneCard.InnerWidth, 0),
                Margin = new Padding(0, Theme.S(6), 0, 0),
            };
            row.Controls.AddRange(controls);
            return row;
        }
    }

    internal enum CardTone
    {
        Normal,
        Info,     // something waiting on you (pending changes)
        Success,  // something that just worked (committed)
    }

    // A rounded card in the left column: an optional heading, then its rows top to bottom.
    internal sealed class PaneCard : FlowLayoutPanel
    {
        private static int PadX => Theme.S(16);

        public static int InnerWidth => Pane.Width - (2 * PadX);

        private CardTone _Tone;

        public PaneCard(string heading = null)
        {
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            this.FlowDirection = FlowDirection.TopDown;
            this.WrapContents = false;
            this.AutoSize = true;
            this.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this.MinimumSize = new Size(Pane.Width, 0);
            this.MaximumSize = new Size(Pane.Width, 0);
            this.Padding = new Padding(PadX, Theme.S(14), PadX, Theme.S(12));
            this.Margin = new Padding(0, 0, 0, Theme.S(12));
            if (heading != null)
            {
                this.Heading = new Label
                {
                    Text = heading,
                    AutoSize = true,
                    MaximumSize = new Size(InnerWidth, 0),
                    Tag = "muted",
                    Font = Theme.MakeFont(9f, FontStyle.Bold),
                    Margin = new Padding(0, 0, 0, Theme.S(8)),
                };
                this.Controls.Add(this.Heading);
            }
        }

        public Label Heading { get; }

        public CardTone Tone
        {
            get => this._Tone;
            set
            {
                if (this._Tone != value)
                {
                    this._Tone = value;
                    Theme.RestyleCard(this);
                }
            }
        }

        // The card's fill; its children are drawn on it.
        public Color Fill
        {
            get
            {
                var p = Theme.Current;
                return this._Tone switch
                {
                    CardTone.Info => p.IsHighContrast ? p.Surface : Palette.Mix(p.Surface, p.Accent, p.IsDark ? 0.10 : 0.05),
                    CardTone.Success => p.IsHighContrast ? p.Surface : Palette.Mix(p.Surface, p.Success, p.IsDark ? 0.12 : 0.06),
                    _ => p.Surface,
                };
            }
        }

        private Color Edge
        {
            get
            {
                var p = Theme.Current;
                return this._Tone switch
                {
                    CardTone.Info => p.IsHighContrast ? p.Text : Palette.Mix(p.Border, p.Accent, 0.45),
                    CardTone.Success => p.IsHighContrast ? p.Text : Palette.Mix(p.Border, p.Success, 0.45),
                    _ => p.Border,
                };
            }
        }

        public T Add<T>(T control) where T : Control
        {
            this.Controls.Add(control);
            return control;
        }

        // The order rows were added in. WinForms can move a hidden control when it is shown for
        // the first time, so the order is put back before each layout.
        private readonly List<Control> _Order = new();

        protected override void OnControlAdded(ControlEventArgs e)
        {
            this._Order.Add(e.Control);
            base.OnControlAdded(e);
        }

        protected override void OnControlRemoved(ControlEventArgs e)
        {
            this._Order.Remove(e.Control);
            base.OnControlRemoved(e);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            for (int i = 0; i < this._Order.Count; i++)
            {
                if (this.Controls.GetChildIndex(this._Order[i]) != i)
                {
                    this.Controls.SetChildIndex(this._Order[i], i);
                }
            }
            base.OnLayout(levent);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(this.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (var path = Draw.RoundRect(bounds, Theme.S(8)))
            using (var brush = new SolidBrush(this.Fill))
            using (var pen = new Pen(this.Edge))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }
    }

    // "9 of 14 unlocked  64%" over a thin bar, with an optional muted line under it: the first
    // thing in the game window's Achievements column and the library's left column.
    internal sealed class ProgressMeter : Control
    {
        private int _Unlocked, _Total;
        private string _Note;

        // "9 of 14 unlocked" for one game; set Noun to "achievements" for a library.
        public string Noun { get; set; } = "unlocked";

        // A muted line under the bar, such as which games the count covers; null for none.
        public string Note
        {
            get => this._Note;
            set
            {
                if (this._Note != value)
                {
                    this._Note = value;
                    this.Height = Theme.S(string.IsNullOrEmpty(value) ? 40 : 64);
                    this.AccessibleDescription = value;
                    this.Invalidate();
                }
            }
        }

        public ProgressMeter()
        {
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.AccessibleRole = AccessibleRole.ProgressBar;
            this.Size = new Size(PaneCard.InnerWidth, Theme.S(40));
            this.Margin = Padding.Empty;
        }

        public void Set(int unlocked, int total)
        {
            if (unlocked == this._Unlocked && total == this._Total)
            {
                return;
            }
            this._Unlocked = unlocked;
            this._Total = total;
            this.AccessibleName = total > 0 ? $"{unlocked:N0} of {total:N0} achievements unlocked" : "No achievements";
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            string left = this._Total > 0 ? $"{this._Unlocked:N0} of {this._Total:N0} {this.Noun}" : "No achievements";
            string right = this._Total > 0 ? $"{Math.Floor(this._Unlocked * 100.0 / this._Total):0}%" : "";
            var bold = Theme.SharedFont(10.5f, FontStyle.Bold);
            int textHeight = TextRenderer.MeasureText("0", bold).Height;
            TextRenderer.DrawText(g, left, bold, new Rectangle(0, 0, this.Width, textHeight), p.Text,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, right, this.Font, new Rectangle(0, 0, this.Width, textHeight), p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            int barHeight = Theme.S(6);
            int barTop = textHeight + Theme.S(12);
            var bar = new Rectangle(0, barTop, this.Width - 1, barHeight);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new SolidBrush(p.IsHighContrast ? p.Background : Palette.Mix(this.BackColor, p.Text, 0.12)))
            using (var path = Draw.RoundRect(bar, barHeight / 2))
            {
                g.FillPath(track, path);
                if (p.IsHighContrast)
                {
                    using (var pen = new Pen(p.Text))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
            int done = this._Total > 0 ? (int)Math.Round(bar.Width * (double)this._Unlocked / this._Total) : 0;
            if (done > 0)
            {
                using (var fill = new SolidBrush(p.Accent))
                using (var path = Draw.RoundRect(new Rectangle(bar.X, bar.Y, Math.Max(done, barHeight), barHeight), barHeight / 2))
                {
                    g.FillPath(fill, path);
                }
            }
            if (string.IsNullOrEmpty(this._Note) == false)
            {
                TextRenderer.DrawText(g, this._Note, this.Font, new Rectangle(0, bar.Bottom + Theme.S(8), this.Width, this.Height - bar.Bottom - Theme.S(8)),
                    p.TextMuted, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }
    }

    // A Windows 11 toggle switch; the text beside it names the setting.
    internal sealed class ToggleSwitch : CheckBox
    {
        private bool _Hover;
        private readonly Motion _Knob;

        public ToggleSwitch()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.AutoSize = true;
            this._Knob = new Motion(this);
            this._Knob.Changed += this.Invalidate;
            this.AccessibleRole = AccessibleRole.CheckButton;
        }

        private static Size Track => new(Theme.S(40), Theme.S(20));
        private static int Gap => Theme.S(12);

        public override Size GetPreferredSize(Size proposedSize)
        {
            var text = TextRenderer.MeasureText(this.Text, this.Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            return new Size(
                this.Padding.Horizontal + Track.Width + Gap + text.Width,
                this.Padding.Vertical + Math.Max(Track.Height, text.Height) + Theme.S(8));
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            if (SystemInformation.UIEffectsEnabled == false || this.IsHandleCreated == false || this.Visible == false)
            {
                this._Knob.Snap(this.Checked ? 1 : 0);
            }
            else
            {
                this._Knob.To(this.Checked ? 1 : 0, 167);
            }
            base.OnCheckedChanged(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            this._Knob.Snap(this.Checked ? 1 : 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var size = Track;
            var track = new Rectangle(this.Padding.Left, (this.Height - size.Height) / 2, size.Width, size.Height);
            double on = this._Knob.Value;
            bool enabled = this.Enabled;
            Color offFill = Palette.Mix(this.BackColor, p.Text, this._Hover && enabled ? 0.06 : 0.0);
            Color onFill = enabled == false ? p.TextDisabled : this._Hover ? p.AccentHover : p.Accent;
            Color offEdge = enabled ? p.TextMuted : p.TextDisabled;
            using (var path = Draw.RoundRect(new Rectangle(track.X, track.Y, track.Width - 1, track.Height - 1), track.Height / 2))
            using (var brush = new SolidBrush(Palette.Mix(offFill, onFill, on)))
            using (var pen = new Pen(Palette.Mix(offEdge, onFill, on)))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            int knob = Theme.S(this._Hover && enabled ? 14 : 12);
            int travel = track.Width - Theme.S(8) - knob;
            int x = track.X + Theme.S(4) + (int)Math.Round(travel * on);
            Color knobColor = Palette.Mix(offEdge, enabled ? p.AccentText : p.Background, on);
            using (var brush = new SolidBrush(knobColor))
            {
                g.FillEllipse(brush, x, track.Y + ((track.Height - knob) / 2f), knob, knob);
            }

            if (this.Focused == true && this.ShowFocusCues == true)
            {
                Draw.FocusRing(g, Rectangle.Inflate(track, Theme.S(3), Theme.S(3)), (track.Height / 2) + Theme.S(3));
            }

            var textRect = new Rectangle(track.Right + Gap, 0, Math.Max(0, this.Width - track.Right - Gap), this.Height);
            TextRenderer.DrawText(g, this.Text, this.Font, textRect, enabled ? this.ForeColor : p.TextDisabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseEnter(EventArgs e) { this._Hover = true; this.Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { this._Hover = false; this.Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { this.Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { this.Invalidate(); base.OnLostFocus(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this._Knob.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // A Windows 11 radio button, with an optional count on the right ("Locked  4").
    internal sealed class ModernRadioButton : RadioButton
    {
        private bool _Hover;
        private string _Trailing;

        public ModernRadioButton()
        {
            this.SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.AutoSize = false;
        }

        // Muted text at the right edge, such as how many items the choice shows.
        public string Trailing
        {
            get => this._Trailing;
            set
            {
                if (this._Trailing != value)
                {
                    this._Trailing = value;
                    this.AccessibleDescription = value;
                    this.Invalidate();
                }
            }
        }

        private static int Dot => Theme.S(20);

        public override Size GetPreferredSize(Size proposedSize)
        {
            var text = TextRenderer.MeasureText(this.Text, this.Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            return new Size(Dot + Theme.S(10) + text.Width, Math.Max(Dot, text.Height) + Theme.S(10));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(this.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool enabled = this.Enabled;
            var circle = new Rectangle(0, (this.Height - Dot) / 2, Dot - 1, Dot - 1);
            Color edge = enabled ? (this.Checked ? (this._Hover ? p.AccentHover : p.Accent) : p.TextMuted) : p.TextDisabled;
            using (var fill = new SolidBrush(this.Checked ? edge : Palette.Mix(this.BackColor, p.Text, this._Hover && enabled ? 0.09 : 0.04)))
            using (var pen = new Pen(edge))
            {
                g.FillEllipse(fill, circle);
                g.DrawEllipse(pen, circle);
            }
            if (this.Checked == true)
            {
                int inner = Theme.S(this._Hover ? 10 : 8);
                using (var brush = new SolidBrush(enabled ? p.AccentText : p.Background))
                {
                    g.FillEllipse(brush, circle.X + ((circle.Width - inner) / 2f), circle.Y + ((circle.Height - inner) / 2f), inner, inner);
                }
            }
            if (this.Focused == true && this.ShowFocusCues == true)
            {
                Draw.FocusRing(g, Rectangle.Inflate(circle, Theme.S(3), Theme.S(3)), (circle.Width / 2) + Theme.S(3));
            }

            int trailing = 0;
            if (string.IsNullOrEmpty(this._Trailing) == false)
            {
                trailing = TextRenderer.MeasureText(this._Trailing, this.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                TextRenderer.DrawText(g, this._Trailing, this.Font, new Rectangle(this.Width - trailing - Theme.S(2), 0, trailing + Theme.S(2), this.Height),
                    enabled ? p.TextMuted : p.TextDisabled, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            var textRect = new Rectangle(circle.Right + Theme.S(10), 0, Math.Max(0, this.Width - circle.Right - Theme.S(10) - trailing - Theme.S(8)), this.Height);
            TextRenderer.DrawText(g, this.Text, this.Font, textRect, enabled ? this.ForeColor : p.TextDisabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnCheckedChanged(EventArgs e) { this.Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnMouseEnter(EventArgs e) { this._Hover = true; this.Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { this._Hover = false; this.Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { this.Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { this.Invalidate(); base.OnLostFocus(e); }
    }

    // A menu that opens from a "···" button: rows with an optional shortcut on the right, thin
    // separators, and rows that show or enable themselves each time the menu opens.
    internal sealed class MenuFlyout : Flyout
    {
        private readonly FlowLayoutPanel _Layout;
        private readonly List<(Control Row, Func<bool> Visible, Func<bool> Enabled, Func<bool> Checked)> _Items = new();

        public MenuFlyout()
        {
            this.Padding = new Padding(Theme.S(4));
            this._Layout = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Margin = Padding.Empty,
            };
            this.Controls.Add(this._Layout);
            this.VisibleChanged += (sender, e) =>
            {
                if (this.Visible == true)
                {
                    this.Sync();
                }
            };
            Theme.Attach(this);
        }

        private static int RowWidth => Theme.S((int)Math.Round(264 * Math.Min(Theme.TextScale, 1.4f)));

        public ModernButton Add(string text, string shortcut, Action action, bool danger = false, Func<bool> visible = null, Func<bool> enabled = null, Func<bool> isChecked = null)
        {
            var row = new ModernButton
            {
                Kind = ButtonKind.Subtle,
                Text = text,
                Trailing = shortcut,
                DangerText = danger,
                LeftAligned = true,
                AutoSize = false,
                Size = new Size(RowWidth, Theme.S(36)),
                Margin = new Padding(0, 0, 0, Theme.S(2)),
                AccessibleName = text,
                AccessibleDescription = shortcut,
                AccessibleRole = isChecked == null ? AccessibleRole.MenuItem : AccessibleRole.RadioButton,
                ShowCheck = isChecked != null,
            };
            row.Click += (sender, e) =>
            {
                this.HideFlyout();
                action();
            };
            this._Items.Add((row, visible, enabled, isChecked));
            this._Layout.Controls.Add(row);
            return row;
        }

        public void AddSeparator(Func<bool> visible = null)
        {
            var line = new Separator { Width = RowWidth - Theme.S(8), Margin = new Padding(Theme.S(4), Theme.S(3), Theme.S(4), Theme.S(5)) };
            this._Items.Add((line, visible, null, null));
            this._Layout.Controls.Add(line);
        }

        private void Sync()
        {
            foreach (var (row, visible, enabled, isChecked) in this._Items)
            {
                row.Visible = visible?.Invoke() ?? true;
                row.Enabled = enabled?.Invoke() ?? true;
                if (isChecked != null && row is ModernButton button)
                {
                    button.Checked = isChecked();
                }
            }
            foreach (Control row in this._Layout.Controls)
            {
                if (row is ModernButton && row.Visible && row.Enabled)
                {
                    row.Focus();
                    break;
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                this._Layout.SelectNextControl(this.ActiveControl, e.KeyCode == Keys.Down, true, true, true);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        // A "···" button that opens this menu.
        public ModernButton CreateButton(string accessibleName = "More options")
        {
            var button = new ModernButton
            {
                Kind = ButtonKind.Subtle,
                Glyph = Glyph.More,
                Text = Theme.HasGlyphs ? "" : "···",
                AutoSize = false,
                Size = new Size(Theme.S(40), Theme.S(32)),
                AccessibleName = accessibleName,
                AccessibleRole = AccessibleRole.ButtonMenu,
            };
            button.Click += (sender, e) => this.ShowNear(button);
            return button;
        }
    }

    // Where Help and the shortcut list point.
    internal static class HelpLinks
    {
        private const string Readme = "https://github.com/hemiipatu/SteamAchievementManager#";

        public const string Library = "usage";
        public const string Achievements = "usage";
        public const string Statistics = "usage";
        public const string Schedule = "scheduling-achievements";
        public const string Schedules = "the-schedules-tab";
        public const string Steam = "steam-is-not-running";

        public static void Open(IWin32Window owner, string section)
        {
            string url = Readme + section;
            if (Browser.TryOpen(url) == false)
            {
                ThemedMessageBox.Show(owner, "Couldn't open the browser. The help is at:\n" + url, "Help",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static void ShowShortcuts(IWin32Window owner, string shortcuts) =>
            ThemedMessageBox.Show(owner, shortcuts, "Keyboard shortcuts", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}

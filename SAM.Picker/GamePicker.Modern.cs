using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Picker
{
    // Windows 11 style layout for the game picker:
    //   header  - "Library" title with a live count (and short-lived error messages)
    //             filter chips on the left; search, Add game, Refresh and Theme on the right
    //   divider - 1px line
    //   grid    - game cards, scrollbar flush with the window edge
    internal partial class GamePicker
    {
        // A panel that paints through a back buffer, so children moving inside it don't flicker.
        private sealed class BufferedPanel : Panel
        {
            public BufferedPanel()
            {
                this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            }
        }

        private SearchBox _SearchBox;
        private Label _SubtitleLabel;
        private AddGameBox _AddGameBox;
        private System.Windows.Forms.Timer _MessageTimer;
        private string _HeaderMessage;

        // The library order: name A to Z / Z to A, or completion either way, with a tick on the
        // current one. Laid out like the theme menu: every row has an icon, so all rows share one
        // left edge, one gap and one tick position; the heading and note line up with the icons.
        private sealed class SortFlyout : Flyout
        {
            private static readonly LibrarySort[] Sorts =
            {
                LibrarySort.NameAscending,
                LibrarySort.NameDescending,
                LibrarySort.ProgressDescending,
                LibrarySort.ProgressAscending,
            };

            private readonly (LibrarySort Sort, ModernButton Row)[] _Rows;
            private readonly Func<LibrarySort> _Get;

            // Sort-direction icons, as in Explorer's column headers: up ascending, down descending.
            private static string GlyphFor(LibrarySort sort) =>
                sort == LibrarySort.NameAscending || sort == LibrarySort.ProgressAscending
                    ? Glyph.Ascending
                    : Glyph.Descending;

            public SortFlyout(Func<LibrarySort> get, Action<LibrarySort> set)
            {
                this._Get = get;
                this.Padding = new Padding(Theme.S(4));

                var layout = new FlowLayoutPanel
                {
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    AutoSize = true,
                    Margin = Padding.Empty,
                };
                layout.Controls.Add(new Label
                {
                    Text = "Sort by",
                    AutoSize = true,
                    Tag = "muted",
                    Margin = new Padding(Theme.S(12), Theme.S(4), 0, Theme.S(4)),
                });

                // Every row the same size: wide enough for the longest label, its icon and the
                // tick, and never narrower than the theme menu.
                int rowWidth = Theme.S(216);
                using (var measure = new ModernButton { Kind = ButtonKind.Subtle, Glyph = Glyph.Sort })
                {
                    foreach (var sort in Sorts)
                    {
                        measure.Text = LibrarySorting.Label(sort);
                        rowWidth = Math.Max(rowWidth, measure.GetPreferredSize(Size.Empty).Width + Theme.S(28));
                    }
                }

                this._Rows = new (LibrarySort, ModernButton)[Sorts.Length];
                for (int i = 0; i < Sorts.Length; i++)
                {
                    var sort = Sorts[i];
                    var row = new ModernButton
                    {
                        Kind = ButtonKind.Subtle,
                        Text = LibrarySorting.Label(sort),
                        Glyph = GlyphFor(sort),
                        LeftAligned = true,
                        ShowCheck = true,
                        AutoSize = false,
                        Size = new Size(rowWidth, Theme.S(36)),
                        Margin = new Padding(0, 0, 0, Theme.S(2)),
                    };
                    row.Click += (sender, e) =>
                    {
                        set(sort);
                        this.UpdateChecks();
                        this.HideFlyout();
                    };
                    this._Rows[i] = (sort, row);
                    layout.Controls.Add(row);
                }

                layout.Controls.Add(new Label
                {
                    Text = "Completion is known for games opened in SAM\nor viewed in your Steam library.",
                    AutoSize = true,
                    MaximumSize = new Size(rowWidth - Theme.S(24), 0),
                    Tag = "muted",
                    Margin = new Padding(Theme.S(12), Theme.S(4), Theme.S(12), Theme.S(4)),
                });

                this.Controls.Add(layout);
                this.VisibleChanged += (sender, e) => this.UpdateChecks();
                Theme.Attach(this);
            }

            private void UpdateChecks()
            {
                var current = this._Get();
                foreach (var (sort, row) in this._Rows)
                {
                    row.Checked = sort == current;
                }
            }
        }

        private ModernButton CreateFilterChip(string text, ToolStripMenuItem source)
        {
            var chip = new ModernButton
            {
                Text = text,
                Kind = ButtonKind.Chip,
                Checked = source.Checked,
                Anchor = AnchorStyles.Left,
            };
            chip.Click += (sender, e) => source.Checked = chip.Checked;
            source.CheckedChanged += (sender, e) => chip.Checked = source.Checked;
            return chip;
        }

        private static ModernButton CreateIconButton(string glyph, string fallbackText)
        {
            return new ModernButton
            {
                Kind = ButtonKind.Subtle,
                Glyph = glyph,
                Text = Theme.HasGlyphs ? "" : fallbackText,
            };
        }

        // Validates an app ID typed into the Add game box and adds the game. Returns null on
        // success, or a message for the user.
        private string TryAddGame(string text)
        {
            if (uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) == false || id == 0)
            {
                return "Enter a Steam app ID (a number, for example 480).";
            }
            if (this.OwnsGame(id) == false)
            {
                return $"App {id} isn't in your Steam library.";
            }

            // Reuse the existing add logic (it reads the old text box).
            this._AddGameTextBox.Text = text;
            this.OnAddGame(this, EventArgs.Empty);
            return null;
        }

        private void UpdateSubtitle()
        {
            if (this._HeaderMessage != null)
            {
                this._SubtitleLabel.Text = this._HeaderMessage;
                this._SubtitleLabel.ForeColor = Theme.Current.Danger;
                return;
            }

            string text = this._PickerStatusLabel.Text;
            if (this._DownloadStatusLabel.Available == true)
            {
                text += "  ·  " + this._DownloadStatusLabel.Text;
            }
            this._SubtitleLabel.Text = text;
            this._SubtitleLabel.ForeColor = Theme.Current.TextMuted;
        }

        private LinkLabel _UpdateLink;

        // Asks UpdateCheck (once a day at most, off the UI thread) and shows the link if a newer
        // release is out.
        private async void ShowUpdateIfAny()
        {
            Version newer = await UpdateCheck.FindNewerAsync();
            if (newer == null || this.IsDisposed == true || this._UpdateLink == null)
            {
                return;
            }
            string version = $"Version {newer.ToString(3)} is available";
            const string off = "Don't check again";
            this._UpdateLink.Text = version + "  ·  " + off;
            this._UpdateLink.Links.Clear();
            this._UpdateLink.Links.Add(0, version.Length, UpdateRelease.ReleasePage(newer));
            this._UpdateLink.Links.Add(this._UpdateLink.Text.Length - off.Length, off.Length, null);
            this.ColorUpdateLink();
            this._UpdateLink.Visible = true;
        }

        private void ColorUpdateLink()
        {
            if (this._UpdateLink != null)
            {
                this._UpdateLink.LinkColor = Theme.Current.Accent;
                this._UpdateLink.ActiveLinkColor = Theme.Current.Accent;
                this._UpdateLink.ForeColor = Theme.Current.TextMuted;
            }
        }

        private void OnUpdateLinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            if (e.Link.LinkData is string url)
            {
                try
                {
                    using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }))
                    {
                    }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
                {
                    this.ShowHeaderMessage("Couldn't open the browser: " + url);
                }
                return;
            }
            UpdateCheck.TurnOff();
            this._UpdateLink.Visible = false;
        }

        // Shows a message in red under the title for a few seconds.
        private void ShowHeaderMessage(string message)
        {
            this._HeaderMessage = message;
            this.UpdateSubtitle();
            this._MessageTimer.Stop();
            this._MessageTimer.Start();
        }

        // Clicking empty parts of the header moves focus off the search box.
        private void ClearFocusOnClick(Control control)
        {
            control.MouseDown += (sender, e) => this._GameGrid.Focus();
            foreach (Control child in control.Controls)
            {
                if (child is Label || child is Panel)
                {
                    this.ClearFocusOnClick(child);
                }
            }
        }

        private void InitializeModernUI()
        {
            this.SuspendLayout();
            var tips = new ToolTip(this.components);

            // The old toolbars and status bar are replaced by the header below; their items are
            // still used by the existing logic.
            this._PickerToolStrip.Items.Clear();
            this.Controls.Remove(this._PickerToolStrip);
            this._PickerStatusStrip.Visible = false;

            // --- Title and live count
            var title = new Label
            {
                Text = "Library",
                AutoSize = true,
                Font = Theme.MakeFont(20f, FontStyle.Bold, display: true),
                Margin = new Padding(0, 0, 0, Theme.S(2)),
            };
            this._SubtitleLabel = new Label
            {
                AutoSize = true,
                Tag = "muted",
                Margin = Padding.Empty,
            };
            var titleStack = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, Theme.S(16)),
            };
            titleStack.Controls.Add(title);
            titleStack.Controls.Add(this._SubtitleLabel);

            // A newer release on GitHub (see UpdateCheck): hidden until there is one.
            this._UpdateLink = new LinkLabel
            {
                AutoSize = true,
                Visible = false,
                Tag = "muted",
                LinkBehavior = LinkBehavior.HoverUnderline,
                Margin = new Padding(0, Theme.S(2), 0, 0),
            };
            this._UpdateLink.LinkClicked += this.OnUpdateLinkClicked;
            titleStack.Controls.Add(this._UpdateLink);

            this._MessageTimer = new System.Windows.Forms.Timer(this.components) { Interval = 4000 };
            this._MessageTimer.Tick += (sender, e) =>
            {
                this._MessageTimer.Stop();
                this._HeaderMessage = null;
                this.UpdateSubtitle();
            };
            this._PickerStatusLabel.TextChanged += (sender, e) => this.UpdateSubtitle();
            this._DownloadStatusLabel.TextChanged += (sender, e) => this.UpdateSubtitle();
            this._DownloadStatusLabel.AvailableChanged += (sender, e) => this.UpdateSubtitle();
            Theme.Changed += (sender, e) =>
            {
                this.UpdateSubtitle();
                this.ColorUpdateLink();
            };

            // --- Filter chips (left of the toolbar row)
            var chips = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Left,
            };
            chips.Controls.Add(this.CreateFilterChip("Games", this._FilterGamesMenuItem));
            chips.Controls.Add(this.CreateFilterChip("Demos", this._FilterDemosMenuItem));
            chips.Controls.Add(this.CreateFilterChip("Mods", this._FilterModsMenuItem));
            chips.Controls.Add(this.CreateFilterChip("Other", this._FilterJunkMenuItem));

            // Hide completed: spaced like the type chips beside it.
            var hideCompletedChip = new ModernButton
            {
                Text = "Hide completed",
                Kind = ButtonKind.Chip,
                Checked = this.HideCompleted,
                Anchor = AnchorStyles.Left,
            };
            hideCompletedChip.Click += (sender, e) => this.HideCompleted = hideCompletedChip.Checked;
            tips.SetToolTip(hideCompletedChip, "Hide games with every achievement unlocked");
            chips.Controls.Add(hideCompletedChip);

            var hideNoAchievementsChip = new ModernButton
            {
                Text = "Hide no achievements",
                Kind = ButtonKind.Chip,
                Checked = this.HideNoAchievements,
                Anchor = AnchorStyles.Left,
            };
            hideNoAchievementsChip.Click += (sender, e) => this.HideNoAchievements = hideNoAchievementsChip.Checked;
            tips.SetToolTip(hideNoAchievementsChip, "Hide games Steam lists without any achievements");
            chips.Controls.Add(hideNoAchievementsChip);

            // --- Search (right of the chips)
            int searchWidth = Theme.S(340);
            this._SearchBox = new SearchBox
            {
                Width = searchWidth,
                Font = Theme.MakeFont(10f),
                Anchor = AnchorStyles.Right,
                Margin = new Padding(Theme.S(16), 0, Theme.S(8), 0),
                Placeholder = "Search by name or app ID",
            };
            this._SearchBox.TextChanged += (sender, e) =>
            {
                this._SearchTimer.Stop();
                this._SearchTimer.Start();
            };
            this._SearchBox.KeyDown += (sender, e) =>
            {
                switch (e.KeyCode)
                {
                    case Keys.Down:
                        this._GameGrid.Focus();
                        e.SuppressKeyPress = true;
                        break;
                    case Keys.Enter:
                        this.OnSearchEnter();
                        e.SuppressKeyPress = true;
                        break;
                    case Keys.Escape:
                        this._SearchBox.Text = "";
                        e.SuppressKeyPress = true;
                        break;
                }
            };

            // --- Add game: a button that expands into an App ID field. Search and Add game share one
            // fixed-width slot and the animation only moves the split between them, so nothing
            // outside the slot (chips, Refresh, Theme) is laid out again while it runs.
            this._AddGameBox = new AddGameBox
            {
                Font = Theme.MakeFont(10f),
                TryAdd = this.TryAddGame,
            };
            this._AddGameBox.SetToolTip(tips);
            this._AddGameBox.Error += this.ShowHeaderMessage;

            int gap = Theme.S(8);
            int rowHeight = Theme.S(36);
            var searchSlot = new BufferedPanel
            {
                Size = new Size(searchWidth + gap + this._AddGameBox.CollapsedWidth, rowHeight),
                Anchor = AnchorStyles.Right,
                Margin = new Padding(Theme.S(16), 0, Theme.S(8), 0),
            };
            this._SearchBox.Margin = Padding.Empty;
            this._SearchBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            this._SearchBox.RightInset = gap;
            this._AddGameBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            searchSlot.Controls.Add(this._AddGameBox);
            searchSlot.Controls.Add(this._SearchBox);
            searchSlot.Controls.SetChildIndex(this._SearchBox, 0); // on top, covering the add box

            // The add box never moves: it sits at its full width against the right of the slot.
            // The search box lies on top of it and only its width changes, uncovering the add box's
            // field as it shrinks and covering it again as it grows (its gap is part of it).
            void PlaceAddGameBox() =>
                this._AddGameBox.SetBounds(searchSlot.Width - this._AddGameBox.ExpandedWidth, 0, this._AddGameBox.ExpandedWidth, rowHeight);
            void LayoutSearch() =>
                this._SearchBox.SetBounds(0, 0, Math.Max(Theme.S(120), searchSlot.Width - this._AddGameBox.RevealWidth), rowHeight);
            PlaceAddGameBox();
            LayoutSearch();
            this._AddGameBox.RevealChanged += (sender, e) => LayoutSearch();

            // --- Sort: shows the current order; opens the order menu
            var sortButton = new ModernButton
            {
                Kind = ButtonKind.Subtle,
                Glyph = Glyph.Sort,
                LeftAligned = true,
            };
            // A fixed width (the longest label's), so changing the order doesn't resize the button
            // and shift the search box beside it.
            int sortWidth = 0;
            foreach (LibrarySort sort in Enum.GetValues(typeof(LibrarySort)))
            {
                sortButton.Text = LibrarySorting.ShortLabel(sort);
                sortWidth = Math.Max(sortWidth, sortButton.GetPreferredSize(Size.Empty).Width);
            }
            int sortHeight = sortButton.GetPreferredSize(Size.Empty).Height;
            sortButton.AutoSize = false;

            // In a narrow window the button drops its label and shows just the icon (see FitHeader).
            bool sortCompact = false;
            void ShowSort()
            {
                string label = LibrarySorting.ShortLabel(this.Sort);
                sortButton.Text = sortCompact ? "" : label;
                sortButton.LeftAligned = sortCompact == false;
                sortButton.Size = sortCompact ? new Size(sortHeight, sortHeight) : new Size(sortWidth, sortHeight);
                tips.SetToolTip(sortButton, "Sort your library (" + label + ")");
            }
            ShowSort();

            SortFlyout sortFlyout = null;
            sortButton.Click += (sender, e) =>
            {
                sortFlyout ??= new SortFlyout(() => this.Sort, sort =>
                {
                    this.Sort = sort;
                    ShowSort();
                });
                sortFlyout.ShowNear(sortButton);
            };
            this.FormClosed += (sender, e) => sortFlyout?.Dispose();

            // --- Schedules: every saved schedule and the queue
            var schedulesButton = CreateIconButton(Glyph.Schedule, "Schedules");
            tips.SetToolTip(schedulesButton, "Schedules");
            schedulesButton.Click += (sender, e) => this.ShowSchedules();

            // --- Refresh (spins while the library reloads) and Theme
            var refreshButton = CreateIconButton(Glyph.Refresh, "Refresh");
            var themeButton = CreateIconButton(Glyph.Palette, "Theme");
            themeButton.Margin = Padding.Empty;
            tips.SetToolTip(refreshButton, "Reload your library");
            tips.SetToolTip(themeButton, "Theme");

            void SyncRefresh()
            {
                bool idle = this._RefreshGamesButton.Enabled;
                refreshButton.Enabled = idle;
                refreshButton.Spinning = idle == false;
                tips.SetToolTip(refreshButton, idle ? "Reload your library" : "Loading your library...");
            }
            SyncRefresh();
            this._RefreshGamesButton.EnabledChanged += (sender, e) => SyncRefresh();
            refreshButton.Click += (sender, e) => this.OnRefresh(sender, e);

            ThemeFlyout themeFlyout = null;
            themeButton.Click += (sender, e) =>
            {
                themeFlyout ??= new ThemeFlyout();
                themeFlyout.ShowNear(themeButton);
            };
            this.FormClosed += (sender, e) => themeFlyout?.Dispose();

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Right,
            };
            actions.Controls.AddRange(new Control[] { schedulesButton, sortButton, refreshButton, themeButton });

            // --- Header grid: title on its own row; chips | search | actions on the next.
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = 2,
                Margin = Padding.Empty,
                Padding = new Padding(Theme.S(24), Theme.S(20), Theme.S(24), Theme.S(16)),
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.Controls.Add(titleStack, 0, 0);
            header.SetColumnSpan(titleStack, 3);
            header.Controls.Add(chips, 0, 1);
            header.Controls.Add(searchSlot, 1, 1);
            header.Controls.Add(actions, 2, 1);

            // --- Page: header, divider, grid (no side margin, so the scrollbar meets the edge)
            this._GameGrid.VisibleRangeChanged += this.OnGridVisibleRangeChanged;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = Padding.Empty,
            };
            // One column as wide as the window: without it the column sizes to the header's widest
            // layout, so the header never narrows (see FitHeader) and its right end is cut off.
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            this.Controls.Remove(this._GameGrid);
            this._GameGrid.Dock = DockStyle.Fill;
            this._GameGrid.Margin = Padding.Empty;
            root.Controls.Add(header, 0, 0);
            root.Controls.Add(new Separator { Dock = DockStyle.Fill }, 0, 1);
            root.Controls.Add(this._GameGrid, 0, 2);
            this.Controls.Add(root);
            this.Controls.SetChildIndex(root, 0);

            this.ClearFocusOnClick(header);
            this.ClearFocusOnClick(root);

            this.StartPosition = FormStartPosition.CenterScreen;
            this.ClientSize = new Size(Theme.S(1040), Theme.S(720));
            this.MinimumSize = new Size(Theme.S(860), Theme.S(460));
            this.ResumeLayout(true);

            // --- Narrow windows: the toolbar row gives way in steps, so nothing is pushed off the
            // edge. First the search slot narrows (never so far that the expanded Add game box is
            // cut off), then the Sort button drops its label. The window can't be made narrower
            // than the row at its most compact.
            int slotMax = searchSlot.Width;
            int slotMin = Math.Min(slotMax, this._AddGameBox.ExpandedWidth + gap + Theme.S(120));
            int ActionsWidth(bool compact)
            {
                int width = actions.Padding.Horizontal;
                foreach (Control control in actions.Controls)
                {
                    int controlWidth = control == sortButton ? (compact ? sortHeight : sortWidth) : control.Width;
                    width += controlWidth + control.Margin.Horizontal;
                }
                return width;
            }
            int FixedWidth() =>
                header.Padding.Horizontal + chips.PreferredSize.Width + chips.Margin.Horizontal +
                searchSlot.Margin.Horizontal + actions.Margin.Horizontal;

            void FitHeader()
            {
                int room = header.ClientSize.Width - FixedWidth();
                bool compact = room < slotMin + ActionsWidth(false);
                int slot = Math.Max(slotMin, Math.Min(slotMax, room - ActionsWidth(compact)));

                header.SuspendLayout();
                if (compact != sortCompact)
                {
                    sortCompact = compact;
                    ShowSort();
                }
                if (slot != searchSlot.Width)
                {
                    searchSlot.Width = slot;
                    PlaceAddGameBox();
                    LayoutSearch();
                }
                header.ResumeLayout(true);
            }

            int chrome = this.Width - this.ClientSize.Width;
            this.MinimumSize = new Size(
                Math.Max(this.MinimumSize.Width, FixedWidth() + slotMin + ActionsWidth(true) + chrome),
                this.MinimumSize.Height);
            header.SizeChanged += (sender, e) => FitHeader();
            FitHeader();

            this.Shown += (sender, e) => this._SearchBox.Focus();
            Theme.Attach(this);
        }
    }
}

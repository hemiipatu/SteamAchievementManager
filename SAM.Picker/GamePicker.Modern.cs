using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Picker
{
    // Windows 11 style layout for the Library window:
    //   header - the open tab's name with a live count, and a "···" menu for the rest
    //   tabs   - Library | Schedules (with how many schedules are running)
    //   page   - Library: a left column (search, what to show, sort) beside the game cards;
    //            Schedules: every saved schedule and the queue (SchedulesView)
    internal partial class GamePicker
    {
        private SearchBox _SearchBox;
        private Label _TitleLabel;
        private Label _SubtitleLabel;
        private System.Windows.Forms.Timer _MessageTimer;
        private string _HeaderMessage;
        private bool _HeaderMessageIsError;
        private PivotBar _Pivot;
        private Control _LibraryPage;
        private SchedulesView _Schedules;
        private MenuFlyout _Menu;
        private ModernButton _MenuButton;
        private ThemeFlyout _ThemeFlyout;
        private ModernCheckBox _ShowGames, _ShowDemos, _ShowMods, _ShowOther, _HideCompletedBox, _HideNoAchievementsBox;
        private LinkLabel _ResetFilters;
        private ProgressMeter _AccountMeter;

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
                this._SubtitleLabel.ForeColor = this._HeaderMessageIsError ? Theme.Current.Danger : Theme.Current.TextMuted;
                return;
            }
            if (this._Pivot != null && this.OnLibraryTab == false)
            {
                this._SubtitleLabel.Text = this._Schedules.Summary;
                this._SubtitleLabel.ForeColor = Theme.Current.TextMuted;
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
            if (newer == null || this.IsDisposed == true)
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
            this._UpdateLink.LinkColor = Theme.Current.Link;
            this._UpdateLink.ActiveLinkColor = Theme.Current.Link;
            this._UpdateLink.ForeColor = Theme.Current.TextMuted;
        }

        private void OnUpdateLinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            if (e.Link.LinkData is string url)
            {
                if (Browser.TryOpen(url) == false)
                {
                    this.ShowHeaderMessage("Couldn't open the browser: " + url);
                }
                return;
            }
            UpdateCheck.TurnOff();
            this._UpdateLink.Visible = false;
        }

        // Shows a message under the title for a few seconds (in red for an error), and reads it
        // out to screen readers.
        private void ShowHeaderMessage(string message) => this.ShowHeaderMessage(message, error: true);

        private void ShowHeaderMessage(string message, bool error)
        {
            this._HeaderMessage = message;
            this._HeaderMessageIsError = error;
            if (error)
            {
                Announce.Important(this, message);
            }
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

        // A filter option bound to one of the old menu items, which the filtering still reads.
        private static ModernCheckBox CreateFilter(string text, ToolStripMenuItem source)
        {
            var box = new ModernCheckBox { Text = text, Checked = source.Checked };
            box.CheckedChanged += (sender, e) => source.Checked = box.Checked;
            source.CheckedChanged += (sender, e) => box.Checked = source.Checked;
            return box;
        }

        private static void SizeFilter(ModernCheckBox box)
        {
            box.AutoSize = false;
            box.Size = new Size(PaneCard.InnerWidth, Theme.S(32));
            box.Margin = Padding.Empty;
        }

        private bool FiltersAreDefault =>
            this._FilterGamesMenuItem.Checked && !this._FilterDemosMenuItem.Checked &&
            !this._FilterModsMenuItem.Checked && !this._FilterJunkMenuItem.Checked &&
            !this._HideCompleted && !this._HideNoAchievements;

        // Called after every filtering: the counts beside each option, and Reset filters.
        private void UpdateFilterCounts()
        {
            if (this._ShowGames == null)
            {
                return;
            }
            string Count(string type) =>
                (this._TypeCounts.TryGetValue(type, out int count) ? count : 0).ToString("N0", CultureInfo.CurrentCulture);
            this._ShowGames.Trailing = Count("normal");
            this._ShowDemos.Trailing = Count("demo");
            this._ShowMods.Trailing = Count("mod");
            this._ShowOther.Trailing = Count("junk");
            this._HideCompletedBox.Trailing = this._CompletedCount.ToString("N0", CultureInfo.CurrentCulture);
            this._HideNoAchievementsBox.Trailing = this._NoAchievementsCount.ToString("N0", CultureInfo.CurrentCulture);
            this._ResetFilters.Visible = this.FiltersAreDefault == false;

            this._AccountMeter.Set(this._AccountUnlocked, this._AccountTotal);
            int perfect = this._CompletedCount;
            this._AccountMeter.Note = this._GamesWithProgress == 0
                ? "Open a game to count its achievements."
                : $"{(perfect == 1 ? "1 game" : perfect.ToString("N0", CultureInfo.CurrentCulture) + " games")} complete, of {this._GamesWithProgress:N0} with known progress";
        }

        private void ResetFilters()
        {
            this._FilterGamesMenuItem.Checked = true;
            this._FilterDemosMenuItem.Checked = false;
            this._FilterModsMenuItem.Checked = false;
            this._FilterJunkMenuItem.Checked = false;
            this.HideCompleted = false;
            this.HideNoAchievements = false;
            this._HideCompletedBox.Checked = false;
            this._HideNoAchievementsBox.Checked = false;
            Announce.Polite(this, "Filters reset. " + this._PickerStatusLabel.Text);
        }

        // Switches to the Schedules tab (used to open a separate window).
        internal void ShowSchedules() => this._Pivot.SelectedIndex = 1;

        private bool OnLibraryTab => this._Pivot.SelectedIndex == 0;

        private void ShowTab(int index)
        {
            bool library = index == 0;
            this._LibraryPage.Visible = library;
            this._Schedules.Visible = library == false;
            this._TitleLabel.Text = library ? "Library" : "Schedules";
            Settings.WriteInt(AppPaths.LibraryTabSetting, index);
            this.UpdateSubtitle();
            if (this.ContainsFocus == true)
            {
                if (library)
                {
                    this._GameGrid.Focus();
                }
                else
                {
                    this._Schedules.FocusList();
                }
            }
        }

        // The first launch only: what SAM does, in three steps.
        private PaneCard CreateWelcomeCard()
        {
            var card = new PaneCard("Welcome to SAM") { Tone = CardTone.Info };
            card.Heading.Tag = null; // full-strength heading
            card.Add(Pane.Text("1. Pick a game to see its achievements.", muted: false));
            card.Add(Pane.Text("2. Tick or untick them; nothing reaches Steam until you press Commit.", muted: false));
            card.Add(Pane.Text("3. Schedules can unlock them at another player's pace.", muted: false));
            var gotIt = new ModernButton { Text = "Got it", Kind = ButtonKind.Primary, Margin = new Padding(0, 0, Theme.S(12), 0) };
            gotIt.Click += (sender, e) =>
            {
                Settings.Write(AppPaths.WelcomeSeenSetting, "1");
                card.Parent?.Controls.Remove(card);
                card.Dispose();
                this._SearchBox.Focus();
            };
            var help = Pane.Link("Open help (F1)", () => HelpLinks.Open(this, HelpLinks.Library));
            help.Margin = new Padding(0, Theme.S(8), 0, 0);
            card.Add(Pane.Row(gotIt, help));
            return card;
        }

        private Control CreateLibraryPage(ToolTip tips)
        {
            var column = Pane.Column();

            // How far the whole account has got.
            var account = new PaneCard();
            this._AccountMeter = account.Add(new ProgressMeter { Noun = "achievements" });
            this._AccountMeter.Note = " ";
            column.Controls.Add(account);

            if (Settings.Read(AppPaths.WelcomeSeenSetting) == null)
            {
                column.Controls.Add(this.CreateWelcomeCard());
            }

            // --- Search
            this._SearchBox = new SearchBox
            {
                Width = Pane.Width,
                Font = Theme.MakeFont(10f),
                Margin = new Padding(0, 0, 0, Theme.S(12)),
                Placeholder = "Search name or app ID",
                AccessibleName = "Search your library by name or app ID",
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
            column.Controls.Add(this._SearchBox);

            // --- What to show
            var filters = new PaneCard("Show");
            this._ShowGames = CreateFilter("Games", this._FilterGamesMenuItem);
            this._ShowDemos = CreateFilter("Demos", this._FilterDemosMenuItem);
            this._ShowMods = CreateFilter("Mods", this._FilterModsMenuItem);
            this._ShowOther = CreateFilter("Other", this._FilterJunkMenuItem);
            tips.SetToolTip(this._ShowOther, "Tools, soundtracks, videos and other apps Steam lists");
            this._HideCompletedBox = new ModernCheckBox { Text = "Completed games", Checked = this.HideCompleted };
            this._HideCompletedBox.CheckedChanged += (sender, e) => this.HideCompleted = this._HideCompletedBox.Checked;
            tips.SetToolTip(this._HideCompletedBox, "Hide games with every achievement unlocked");
            this._HideNoAchievementsBox = new ModernCheckBox { Text = "Games without achievements", Checked = this.HideNoAchievements };
            this._HideNoAchievementsBox.CheckedChanged += (sender, e) => this.HideNoAchievements = this._HideNoAchievementsBox.Checked;
            tips.SetToolTip(this._HideNoAchievementsBox, "Hide games Steam lists without any achievements");
            foreach (var box in new[] { this._ShowGames, this._ShowDemos, this._ShowMods, this._ShowOther })
            {
                SizeFilter(box);
                filters.Add(box);
            }
            var hideHeading = filters.Add(new Label
            {
                Text = "Hide",
                AutoSize = true,
                Tag = "muted",
                Font = Theme.MakeFont(9f, FontStyle.Bold),
                Margin = new Padding(0, Theme.S(12), 0, Theme.S(6)),
            });
            foreach (var box in new[] { this._HideCompletedBox, this._HideNoAchievementsBox })
            {
                SizeFilter(box);
                box.AccessibleName = "Hide " + box.Text.ToLower(CultureInfo.CurrentCulture);
                filters.Add(box);
            }
            this._ResetFilters = filters.Add(Pane.Link("Reset filters", this.ResetFilters));
            this._ResetFilters.Margin = new Padding(0, Theme.S(8), 0, 0);
            column.Controls.Add(filters);

            // --- Sort
            var sortCard = new PaneCard("Sort by");
            var sortButton = sortCard.Add(new ModernButton
            {
                Chevron = true,
                LeftAligned = true,
                AutoSize = false,
                Size = new Size(PaneCard.InnerWidth, Theme.S(34)),
                Margin = Padding.Empty,
            });
            void ShowSort()
            {
                sortButton.Text = LibrarySorting.Label(this.Sort);
                sortButton.AccessibleName = "Sort by: " + sortButton.Text;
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
            column.Controls.Add(sortCard);

            // --- The cards, filling the rest (no right margin, so the scrollbar meets the edge)
            this._GameGrid.VisibleRangeChanged += this.OnGridVisibleRangeChanged;
            this.Controls.Remove(this._GameGrid);
            this._GameGrid.Dock = DockStyle.Fill;
            this._GameGrid.Margin = Padding.Empty;
            this._GameGrid.AccessibleName = "Games";

            var page = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            // The grid keeps its own margin round the cards, and its scroll bar meets the window's edge.
            var gridHost = Pane.ContentHost(toRightEdge: true, inset: GameGrid.OuterPadding);
            gridHost.Padding = new Padding(gridHost.Padding.Left, gridHost.Padding.Top, Pane.Edge - GameGrid.OuterPadding, 0);
            gridHost.Controls.Add(this._GameGrid);
            page.Controls.Add(gridHost);
            page.Controls.Add(column);
            this.ClearFocusOnClick(column);
            return page;
        }

        private void InitializeModernUI()
        {
            this.SuspendLayout();
            var tips = new ToolTip(this.components);

            // The old toolbars and status bar are replaced by the layout below; their items are
            // still used by the existing logic.
            this._PickerToolStrip.Items.Clear();
            this.Controls.Remove(this._PickerToolStrip);
            this._PickerStatusStrip.Visible = false;
            this.Text = "Steam Achievement Manager";

            // --- Title, live count and the update notice
            this._TitleLabel = new Label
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
                UseMnemonic = false,
                Margin = new Padding(Theme.S(4), 0, 0, 0), // in line with the title's first letter
            };
            var titleStack = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Margin = Padding.Empty,
            };
            titleStack.Controls.Add(this._TitleLabel);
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

            // --- The "···" menu: everything used now and then
            this._Menu = new MenuFlyout();
            this._Menu.Add("Add game by app ID…", null, () =>
            {
                this._Pivot.SelectedIndex = 0;
                this._SearchBox.Text = "";
                this._SearchBox.Focus();
                this.ShowHeaderMessage("Type the app ID in the search box and press Enter.", error: false);
            });
            this._Menu.Add("Reload library", "F5", () => this.OnRefresh(this, EventArgs.Empty),
                enabled: () => this._RefreshGamesButton.Enabled);
            this._Menu.AddSeparator();
            this._Menu.Add("Theme…", null, () =>
            {
                this._ThemeFlyout ??= new ThemeFlyout();
                this._ThemeFlyout.ShowNear(this._MenuButton);
            });
            this._Menu.Add("Help", "F1", () => this.OpenHelp());
            this._Menu.Add("Keyboard shortcuts", "Ctrl+/", () => this.ShowShortcuts());
            this._MenuButton = this._Menu.CreateButton();
            this._MenuButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this._MenuButton.Margin = new Padding(0, Theme.S(4), 0, 0);
            tips.SetToolTip(this._MenuButton, "Add a game, reload, theme and help");
            this.FormClosed += (sender, e) =>
            {
                this._Menu.Dispose();
                this._ThemeFlyout?.Dispose();
            };

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = new Padding(Pane.TitleInset, Theme.S(18), Pane.Edge, Theme.S(6)),
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.Controls.Add(titleStack, 0, 0);
            header.Controls.Add(this._MenuButton, 1, 0);

            // --- Tabs
            this._Pivot = new PivotBar("Library", "Schedules")
            {
                Dock = DockStyle.Top,
                AccessibleName = "Library pages",
            };
            var pivotHost = new Panel { Dock = DockStyle.Top, Height = this._Pivot.Height, Padding = new Padding(Pane.Edge - PivotBar.TextInset, 0, 0, 0) };
            pivotHost.Controls.Add(this._Pivot);

            // --- Pages
            this._LibraryPage = this.CreateLibraryPage(tips);
            this._Schedules = new SchedulesView(this._SteamClient.SteamUser.GetSteamId(), this.NameOf)
            {
                Dock = DockStyle.Fill,
                Visible = false,
            };
            this._Schedules.SummaryChanged += (sender, e) =>
            {
                this._Pivot.SetBadge(1, this._Schedules.RunningCount > 0 ? $"{this._Schedules.RunningCount} running" : null);
                this.UpdateSubtitle();
            };
            this._Pivot.SetBadge(1, this._Schedules.RunningCount > 0 ? $"{this._Schedules.RunningCount} running" : null);
            var pages = new Panel { Dock = DockStyle.Fill };
            pages.Controls.Add(this._LibraryPage);
            pages.Controls.Add(this._Schedules);

            this.Controls.Add(pages);
            this.Controls.Add(new Separator { Dock = DockStyle.Top });
            this.Controls.Add(pivotHost);
            this.Controls.Add(header);
            this.Controls.SetChildIndex(pages, 0);
            this.ClearFocusOnClick(header);

            this._Pivot.SelectedIndexChanged += (sender, e) => this.ShowTab(this._Pivot.SelectedIndex);
            int lastTab = Settings.ReadInt(AppPaths.LibraryTabSetting, 0);
            if (lastTab == 1)
            {
                this._Pivot.SelectedIndex = 1;
                this.ShowTab(1);
            }
            else
            {
                this.ShowTab(0);
            }

            this.StartPosition = FormStartPosition.CenterScreen;
            this.MinimumSize = new Size(Theme.S(860), Theme.S(520));
            this.ClientSize = new Size(Theme.S(1120), Theme.S(740));
            Settings.RememberSize(this, AppPaths.LibraryWindowSetting);
            this.KeyPreview = true;
            this.ResumeLayout(true);

            this.Shown += (sender, e) =>
            {
                if (this.OnLibraryTab)
                {
                    this._SearchBox.Focus();
                }
                else
                {
                    this._Schedules.FocusList();
                }
            };
            Theme.Attach(this);
            this.UpdateFilterCounts();
        }

        private void OpenHelp() => HelpLinks.Open(this, this.OnLibraryTab ? HelpLinks.Library : HelpLinks.Schedules);

        private void ShowShortcuts() => HelpLinks.ShowShortcuts(this,
            "Ctrl+F\tSearch your library\n" +
            "Enter\tOpen the selected game\n" +
            "Esc\tClear the search\n" +
            "F5\tReload your library\n" +
            "Ctrl+1\tLibrary tab\n" +
            "Ctrl+2\tSchedules tab\n" +
            "F1\tHelp\n" +
            "Ctrl+/\tThis list");

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.F:
                    this._Pivot.SelectedIndex = 0;
                    this._SearchBox.Focus();
                    return true;
                case Keys.F5:
                    if (this._RefreshGamesButton.Enabled == true)
                    {
                        this.OnRefresh(this, EventArgs.Empty);
                    }
                    return true;
                case Keys.Control | Keys.D1:
                    this._Pivot.SelectedIndex = 0;
                    return true;
                case Keys.Control | Keys.D2:
                    this._Pivot.SelectedIndex = 1;
                    return true;
                case Keys.F1:
                    this.OpenHelp();
                    return true;
                case Keys.Control | Keys.OemQuestion:
                    this.ShowShortcuts();
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}

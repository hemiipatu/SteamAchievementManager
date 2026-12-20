using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Game
{
    // Windows 11 style layout for the game window, matching the Library window:
    //   header - the game's name and how it stands with Steam; a "···" menu for the rest
    //   tabs   - Achievements / Statistics / Schedule
    //   page   - a left column with the page's settings and actions, beside its list:
    //            Achievements: progress, what to show, change everything shown, then the
    //                          changes waiting to be committed (or, after a commit, Revert)
    //            Statistics: the Edit values switch and what the labels mean
    //            Schedule: the SchedulePanel, once opened (a note until then)
    internal partial class Manager
    {
        private TabPage _ScheduleTabPage;
        private Label _ScheduleWaitLabel;
        private PivotBar _Pivot;
        private SearchBox _AchievementSearch;
        private Label _SubtitleLabel;
        private ToggleSwitch _GroupBySetChip;
        private ModernRadioButton _ChipAll, _ChipLocked, _ChipUnlocked;
        private ModernButton _LockShownButton, _InvertShownButton, _UnlockShownButton, _DiscardButton, _CommitButton;
        private ProgressMeter _Meter;
        private PaneCard _PendingCard, _CommittedCard;
        private Label _PendingText, _CommittedText;
        private LinkLabel _RevertLink;
        private System.Windows.Forms.Timer _RevertTimer;
        private ToolTip _Tips;
        private MenuFlyout _Menu;
        private ModernButton _MenuButton;
        private ThemeFlyout _ThemeFlyout;

        // Grouped under DLC headings only for games that have achievement sets.
        private bool IsGroupedBySet => this._GroupBySetChip?.Checked == true && this._AchievementSets.Count > 0;

        private static bool LoadGroupBySetSetting()
        {
            try
            {
                string path = AppPaths.GroupBySetSetting;
                return File.Exists(path) == true && File.ReadAllText(path).Trim() == "1";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void SaveGroupBySetSetting(bool grouped)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                File.WriteAllText(AppPaths.GroupBySetSetting, grouped ? "1" : "0");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // the choice just isn't remembered
            }
        }

        // The Group by DLC switch shows only when the game splits its achievements into sets.
        private void UpdateGroupBySetChip()
        {
            if (this._GroupBySetChip != null)
            {
                this._GroupBySetChip.Visible = this._AchievementSets.Count > 0;
            }
        }


        private static Color AchievementRowColor(int permission) =>
            (permission & 3) == 0 ? Theme.Current.Surface : Theme.Current.ProtectedRow;

        // Every pending change, including achievements the filters are hiding.
        private int PendingChangeCount() =>
            this._Achievements.Count(info => info.Wanted != info.IsAchieved) +
            this._Statistics.Count(stat => stat.IsModified);

        // The counts beside each Show option, the progress, what each bulk action would change
        // among the shown achievements (the ones SetAllAchievements skips are left out), and the
        // pending changes card.
        private void UpdateCounts(int pending)
        {
            if (this._ChipAll == null)
            {
                return;
            }

            int all = this._Achievements.Count;
            int unlocked = this._Achievements.Count(info => info.Wanted);
            bool loaded = all > 0;
            this._ChipAll.Trailing = loaded ? all.ToString("N0", CultureInfo.CurrentCulture) : null;
            this._ChipLocked.Trailing = loaded ? (all - unlocked).ToString("N0", CultureInfo.CurrentCulture) : null;
            this._ChipUnlocked.Trailing = loaded ? unlocked.ToString("N0", CultureInfo.CurrentCulture) : null;
            this._Meter.Set(this._Achievements.Count(info => info.IsAchieved), all);

            int toLock = 0, toUnlock = 0;
            foreach (ListViewItem item in this._AchievementListView.Items)
            {
                if (item.Tag is not Stats.AchievementInfo info || (info.Permission & 3) != 0)
                {
                    continue;
                }
                if (item.Checked == true)
                {
                    toLock++;
                }
                else if (info.CanUnlock == true)
                {
                    toUnlock++;
                }
            }
            void Bulk(ModernButton button, int count, string verb)
            {
                button.Enabled = count > 0;
                string tip = count == 0 ? $"Nothing shown to {verb.ToLowerInvariant()}"
                    : count == 1 ? $"{verb} the 1 shown achievement"
                    : $"{verb} the {count} shown achievements";
                if (this._Tips.GetToolTip(button) != tip) // this runs on every list change
                {
                    this._Tips.SetToolTip(button, tip);
                    button.AccessibleDescription = tip;
                }
            }
            Bulk(this._LockShownButton, toLock, "Lock");
            Bulk(this._InvertShownButton, toLock + toUnlock, "Invert");
            Bulk(this._UnlockShownButton, toUnlock, "Unlock");

            this.UpdateCommitCards(pending);
        }

        // While changes wait: "2 changes not committed" with Commit and Discard. After a commit,
        // for five minutes: "2 changes committed" with Revert. Otherwise neither.
        private void UpdateCommitCards() => this.UpdateCommitCards(this.PendingChangeCount());

        private void UpdateCommitCards(int pending)
        {
            if (this._PendingCard == null)
            {
                return;
            }
            bool showPending = pending > 0;
            if (showPending)
            {
                var changes = this.PendingChanges();
                this._PendingCard.Heading.Text = Plural(pending, "change") + " not committed";
                this._PendingText.Text = Summarize(changes, done: false);
                this._CommitButton.Text = "Commit " + Plural(pending, "change");
                this._CommitButton.Enabled = this._StoreButton.Enabled;
                this._DiscardButton.Enabled = this._StoreButton.Enabled;
            }
            if (this._PendingCard.Visible != showPending)
            {
                this._PendingCard.Visible = showPending;
            }

            TimeSpan left = this.RevertTimeLeft;
            bool showCommitted = showPending == false && this._LastCommit != null && left > TimeSpan.Zero;
            if (showCommitted)
            {
                this._CommittedCard.Heading.Text = Plural(this._LastCommit.Count, "change") + " committed";
                this._CommittedText.Text = Summarize(this._LastCommit, done: true);
                string time = $"{(int)left.TotalMinutes}:{left.Seconds:00} left";
                this._RevertLink.Text = "Revert  · " + time;
                this._RevertLink.LinkArea = new LinkArea(0, "Revert".Length);
                this._RevertLink.AccessibleName = "Revert, " + time;
                this._RevertLink.Enabled = this._StoreButton.Enabled;
                this._RevertTimer.Enabled = true;
            }
            else
            {
                this._RevertTimer.Enabled = false;
                if (this._LastCommit != null && left <= TimeSpan.Zero)
                {
                    this._LastCommit = null;
                }
            }
            if (this._CommittedCard.Visible != showCommitted)
            {
                this._CommittedCard.Visible = showCommitted;
            }
        }

        // Status line under the game name: last status message and icon downloads.
        private void UpdateSubtitle()
        {
            if (this._SubtitleLabel == null)
            {
                return;
            }

            string text = this._GameStatusLabel.Text;
            if (this._DownloadStatusLabel.Available == true)
            {
                text += "  ·  " + this._DownloadStatusLabel.Text;
            }
            this._SubtitleLabel.Text = text;
            this.UpdateCounts(this.PendingChangeCount());
        }

        // The Schedule tab says when its schedule is running.
        private void UpdateScheduleBadge() =>
            this._Pivot?.SetBadge(2, this._SchedulePanel?.IsRunning == true ? "Running" : null);

        private static ModernButton BulkButton(string glyph, string text) => new()
        {
            Kind = ButtonKind.Secondary,
            Glyph = glyph,
            Text = text,
            AutoSize = false,
            Size = new Size((PaneCard.InnerWidth - Theme.S(16)) / 3, Theme.S(34)),
            Margin = new Padding(0, 0, Theme.S(8), 0),
        };

        private Control CreateAchievementsPage()
        {
            var column = Pane.Column();

            // --- Progress and what to show
            var show = new PaneCard();
            this._Meter = show.Add(new ProgressMeter { Margin = new Padding(0, 0, 0, Theme.S(14)) });
            show.Add(new Label
            {
                Text = "Show",
                AutoSize = true,
                Tag = "muted",
                Font = Theme.MakeFont(9f, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, Theme.S(4)),
            });
            ModernRadioButton Radio(string text, bool isChecked) => show.Add(new ModernRadioButton
            {
                Text = text,
                Checked = isChecked,
                Size = new Size(PaneCard.InnerWidth, Theme.S(32)),
                Margin = Padding.Empty,
            });
            this._ChipAll = Radio("All", true);
            this._ChipLocked = Radio("Locked", false);
            this._ChipUnlocked = Radio("Unlocked", false);
            void SetFilter(object sender, EventArgs e)
            {
                if (sender is RadioButton { Checked: true })
                {
                    this._DisplayLockedOnlyButton.Checked = this._ChipLocked.Checked;
                    this._DisplayUnlockedOnlyButton.Checked = this._ChipUnlocked.Checked;
                    this.GetAchievements();
                }
            }
            this._ChipAll.CheckedChanged += SetFilter;
            this._ChipLocked.CheckedChanged += SetFilter;
            this._ChipUnlocked.CheckedChanged += SetFilter;

            this._GroupBySetChip = show.Add(new ToggleSwitch
            {
                Text = "Group by DLC",
                Checked = LoadGroupBySetSetting(),
                Visible = false,
                Margin = new Padding(0, Theme.S(10), 0, 0),
            });
            this._Tips.SetToolTip(this._GroupBySetChip, "Group achievements by DLC, base game first, as the Steam library does");
            this._GroupBySetChip.CheckedChanged += (sender, e) =>
            {
                SaveGroupBySetSetting(this._GroupBySetChip.Checked);
                this.GetAchievements();
            };
            column.Controls.Add(show);

            // --- Change everything shown
            var bulk = new PaneCard("Change everything shown");
            this._UnlockShownButton = BulkButton(Glyph.Unlock, "Unlock");
            this._LockShownButton = BulkButton(Glyph.Lock, "Lock");
            this._InvertShownButton = BulkButton(Glyph.Invert, "Invert");
            this._InvertShownButton.Margin = Padding.Empty;
            var bulkRow = Pane.Row(this._UnlockShownButton, this._LockShownButton, this._InvertShownButton);
            bulkRow.Margin = Padding.Empty;
            bulkRow.WrapContents = false;
            bulk.Add(bulkRow);
            var note = bulk.Add(Pane.Text("Protected ones are left as they are."));
            note.Margin = new Padding(0, Theme.S(8), 0, 0);
            this._UnlockShownButton.Click += (sender, e) => this.OnUnlockAll(sender, e);
            this._LockShownButton.Click += (sender, e) => this.OnLockAll(sender, e);
            this._InvertShownButton.Click += (sender, e) => this.OnInvertAll(sender, e);
            column.Controls.Add(bulk);

            // --- Pending changes, or the last commit
            this._PendingCard = new PaneCard("Changes not committed") { Tone = CardTone.Info, Visible = false };
            this._PendingCard.Heading.Tag = null;
            this._PendingText = this._PendingCard.Add(Pane.Text("", muted: false));
            this._CommitButton = new ModernButton { Kind = ButtonKind.Primary, Glyph = Glyph.Save, Text = "Commit", Margin = new Padding(0, 0, Theme.S(8), 0) };
            this._DiscardButton = new ModernButton { Kind = ButtonKind.Secondary, Text = "Discard", Margin = Padding.Empty };
            this._Tips.SetToolTip(this._CommitButton, "Send these changes to Steam (Ctrl+S)");
            this._Tips.SetToolTip(this._DiscardButton, "Undo the changes you haven't committed");
            this._CommitButton.Click += (sender, e) => this.OnStore(sender, e);
            this._DiscardButton.Click += (sender, e) => this.OnDiscard(sender, e);
            this._PendingCard.Add(Pane.Row(this._CommitButton, this._DiscardButton));
            column.Controls.Add(this._PendingCard);

            this._CommittedCard = new PaneCard("Changes committed") { Tone = CardTone.Success, Visible = false };
            this._CommittedCard.Heading.Tag = null;
            this._CommittedText = this._CommittedCard.Add(Pane.Text("", muted: false));
            this._RevertLink = this._CommittedCard.Add(Pane.Link("Revert", this.OnRevert));
            this._RevertTimer = new System.Windows.Forms.Timer(this.components) { Interval = 1000 };
            this._RevertTimer.Tick += (sender, e) => this.UpdateCommitCards();
            column.Controls.Add(this._CommittedCard);

            // --- Filter and the list
            this._AchievementSearch = new SearchBox
            {
                Dock = DockStyle.Top,
                Font = Theme.MakeFont(10f),
                Placeholder = "Filter achievements",
                AccessibleName = "Filter achievements by name or description",
            };
            this._AchievementSearch.TextChanged += (sender, e) =>
            {
                this._FilterTimer.Stop();
                this._FilterTimer.Start();
            };
            this._AchievementSearch.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    this._AchievementSearch.Text = "";
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Down)
                {
                    this._AchievementListView.Focus();
                    e.SuppressKeyPress = true;
                }
            };

            this._AchievementsTabPage.Controls.Remove(this._AchievementListView);
            this._AchievementListView.Dock = DockStyle.Fill;
            this._AchievementListView.Margin = Padding.Empty;
            this._AchievementListView.AccessibleName = "Achievements";
            var listHost = Pane.ContentHost();
            listHost.Padding = new Padding(listHost.Padding.Left, listHost.Padding.Top, listHost.Padding.Right, 0); // the list runs to the bottom
            listHost.Controls.Add(this._AchievementListView);
            listHost.Controls.Add(new Panel { Dock = DockStyle.Top, Height = Theme.S(10) }); // space under the filter
            listHost.Controls.Add(this._AchievementSearch);

            var page = new Panel { Dock = DockStyle.Fill };
            page.Controls.Add(listHost);
            page.Controls.Add(column);
            return page;
        }

        private Control CreateStatisticsPage()
        {
            var column = Pane.Column();
            var edit = new PaneCard();
            var editSwitch = edit.Add(new ToggleSwitch { Text = "Edit values", Margin = new Padding(0, 0, 0, Theme.S(6)) });
            edit.Add(Pane.Text("Off keeps statistics read-only. Changing them can break a game's progress, so only edit values you understand."));
            editSwitch.AccessibleDescription = "Statistics can break a game's progress if changed";
            editSwitch.CheckedChanged += (sender, e) => this._EnableStatsEditingCheckBox.Checked = editSwitch.Checked;
            this._EnableStatsEditingCheckBox.CheckedChanged += (sender, e) => editSwitch.Checked = this._EnableStatsEditingCheckBox.Checked;
            column.Controls.Add(edit);

            var about = new PaneCard("About these");
            about.Add(Pane.Text("Increment only: can only go up."));
            about.Add(Pane.Text("Protected: set by the game's servers and can't be changed."));
            column.Controls.Add(about);

            // The grid: names, values and labels, all read from the left.
            var grid = this._StatisticsDataGridView;
            this._StatisticsTabPage.Controls.Remove(this._EnableStatsEditingCheckBox);
            this._StatisticsTabPage.Controls.Remove(grid);
            grid.Dock = DockStyle.Fill;
            grid.AccessibleName = "Statistics";
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = Theme.S(44);
            grid.Columns[0].HeaderText = "Statistic";
            grid.Columns[1].HeaderText = "Value";
            grid.Columns[2].HeaderText = "";
            // Name and value share the width up to a point, then stop growing so a value stays near
            // its name in a wide window; the flags column takes the rest.
            void SizeColumns()
            {
                int width = grid.ClientSize.Width;
                grid.Columns[0].Width = Math.Max(Theme.S(140), Math.Min(Theme.S(420), width * 46 / 100));
                grid.Columns[1].Width = Math.Max(Theme.S(100), Math.Min(Theme.S(240), width * 24 / 100));
            }
            for (int i = 0; i < grid.Columns.Count; i++)
            {
                var gridColumn = grid.Columns[i];
                gridColumn.AutoSizeMode = i < 2 ? DataGridViewAutoSizeColumnMode.None : DataGridViewAutoSizeColumnMode.Fill;
                gridColumn.MinimumWidth = Theme.S(100);
                gridColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
                gridColumn.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
            }
            grid.Resize += (sender, e) => SizeColumns();
            grid.ColumnAdded += (sender, e) => SizeColumns();
            SizeColumns();
            grid.RowTint = index =>
                grid.Rows[index].DataBoundItem is Stats.StatInfo stat && (stat.Permission & 3) != 0
                    ? Theme.Current.ProtectedRow
                    : (Color?)null;
            grid.CellFormatting += (sender, e) =>
            {
                // "IncrementOnly, Protected" -> "Increment only · Protected"; nothing for "None".
                if (e.ColumnIndex == 2 && e.Value is string flags)
                {
                    e.Value = flags == "None" ? "" : string.Join("  ·  ", flags.Split(new[] { ", " }, StringSplitOptions.None).Select(flag =>
                        flag == nameof(Stats.StatFlags.IncrementOnly) ? "Increment only"
                        : flag == nameof(Stats.StatFlags.UnknownPermission) ? "Unknown permission"
                        : flag));
                    e.CellStyle.ForeColor = Theme.Current.TextMuted;
                    e.CellStyle.SelectionForeColor = Theme.Current.TextMuted;
                    e.FormattingApplied = true;
                }
            };
            this._EnableStatsEditingCheckBox.CheckedChanged += (sender, e) => grid.Invalidate(); // value cells turn into inputs

            var gridHost = Pane.ContentHost();
            gridHost.Controls.Add(grid);
            var page = new Panel { Dock = DockStyle.Fill };
            page.Controls.Add(gridHost);
            page.Controls.Add(column);
            return page;
        }

        private void InitializeModernUI(string title)
        {
            this.SuspendLayout();
            var tips = new ToolTip(this.components);
            this._Tips = tips;

            // The old toolbars and status bar are replaced below; their items still carry state
            // (enabled flags, status text) that the existing logic uses.
            this.Controls.Remove(this._MainToolStrip);
            this._AchievementsTabPage.Controls.Remove(this._AchievementsToolStrip);
            this._MainStatusStrip.Visible = false;

            // --- Header: game name and subtitle, the "···" menu on the right
            var titleLabel = new Label
            {
                Text = title,
                AutoSize = true,
                AutoEllipsis = true,
                UseMnemonic = false,
                Font = Theme.MakeFont(20f, FontStyle.Bold, display: true),
                Margin = new Padding(0, 0, 0, Theme.S(2)),
            };
            this._SubtitleLabel = new Label
            {
                AutoSize = true,
                Tag = "muted",
                UseMnemonic = false,
                Margin = new Padding(Theme.S(4), 0, 0, 0),
            };
            var titleStack = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Margin = Padding.Empty,
            };
            titleStack.Controls.Add(titleLabel);
            titleStack.Controls.Add(this._SubtitleLabel);

            this._GameStatusLabel.TextChanged += (sender, e) => this.UpdateSubtitle();
            this._DownloadStatusLabel.TextChanged += (sender, e) => this.UpdateSubtitle();
            this._DownloadStatusLabel.AvailableChanged += (sender, e) => this.UpdateSubtitle();
            this._AchievementListView.RowToggled += (sender, e) => this.UpdateSubtitle();
            this._StatisticsDataGridView.CellValueChanged += (sender, e) => this.UpdateSubtitle();
            this._ReloadButton.EnabledChanged += (sender, e) => this.UpdateSubtitle();
            this._StoreButton.EnabledChanged += (sender, e) => this.UpdateSubtitle();

            this._Menu = new MenuFlyout();
            this._Menu.Add("Reload from Steam", "F5", () => this.OnRefresh(this, EventArgs.Empty),
                enabled: () => this._ReloadButton.Enabled);
            this._Menu.Add("Reset game…", null, () => this.OnResetAllStats(this, EventArgs.Empty), danger: true,
                enabled: () => this._ReloadButton.Enabled);
            this._Menu.AddSeparator();
            this._Menu.Add("Theme…", null, () =>
            {
                this._ThemeFlyout ??= new ThemeFlyout();
                this._ThemeFlyout.ShowNear(this._MenuButton);
            });
            this._Menu.Add("Help for this screen", "F1", this.OpenHelp);
            this._Menu.Add("Keyboard shortcuts", "Ctrl+/", this.ShowShortcuts);
            this._MenuButton = this._Menu.CreateButton();
            this._MenuButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this._MenuButton.Margin = new Padding(0, Theme.S(4), 0, 0);
            tips.SetToolTip(this._MenuButton, "Reload, reset, theme and help");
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

            // --- Tabs instead of the old tab strip
            this._Pivot = new PivotBar("Achievements", "Statistics", "Schedule")
            {
                Dock = DockStyle.Top,
                AccessibleName = "Game pages",
            };
            var pivotHost = new Panel { Dock = DockStyle.Top, Height = this._Pivot.Height, Padding = new Padding(Pane.Edge - PivotBar.TextInset, 0, 0, 0) };
            pivotHost.Controls.Add(this._Pivot);
            this._Pivot.SelectedIndexChanged += (sender, e) => this._MainTabControl.SelectedIndex = this._Pivot.SelectedIndex;
            this._MainTabControl.SelectedIndexChanged += (sender, e) =>
            {
                this._Pivot.SelectedIndex = this._MainTabControl.SelectedIndex;
                // Achievements or Statistics is remembered; the Schedule tab is opened on purpose.
                if (this._MainTabControl.SelectedIndex < 2)
                {
                    Settings.WriteInt(AppPaths.GameTabSetting, this._MainTabControl.SelectedIndex);
                }
                if (this._MainTabControl.SelectedTab == this._ScheduleTabPage)
                {
                    this.OpenSchedule();
                }
            };

            // --- Schedule page: unlock achievements at the pace of another player's unlocks. The
            // panel is made the first time the tab is shown (see OpenSchedule); until then, a note.
            this._ScheduleTabPage = new TabPage("Schedule") { Padding = Padding.Empty };
            this._ScheduleWaitLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Tag = "muted",
                Text = "The schedule opens once the game's achievements have loaded.",
            };
            this._ScheduleTabPage.Controls.Add(this._ScheduleWaitLabel);
            this._MainTabControl.TabPages.Add(this._ScheduleTabPage);

            // --- Achievements and Statistics pages
            this._AchievementsTabPage.Padding = Padding.Empty;
            this._AchievementsTabPage.Controls.Add(this.CreateAchievementsPage());
            this._StatisticsTabPage.Padding = Padding.Empty;
            this._StatisticsTabPage.Controls.Add(this.CreateStatisticsPage());

            this.Controls.Remove(this._MainTabControl);
            this._MainTabControl.Dock = DockStyle.Fill;
            this._MainTabControl.Margin = Padding.Empty;
            this.Controls.Add(this._MainTabControl);
            this.Controls.Add(new Separator { Dock = DockStyle.Top });
            this.Controls.Add(pivotHost);
            this.Controls.Add(header);
            this.Controls.SetChildIndex(this._MainTabControl, 0);

            // Clicking empty space takes focus out of the search box.
            void ClearFocusOnClick(Control control)
            {
                control.MouseDown += (sender, e) => this._AchievementListView.Focus();
                foreach (Control child in control.Controls)
                {
                    if (child is Label || child is Panel)
                    {
                        ClearFocusOnClick(child);
                    }
                }
            }
            ClearFocusOnClick(header);

            this.MinimumSize = new Size(Theme.S(860), Theme.S(520));
            this.ClientSize = new Size(Theme.S(1080), Theme.S(720));
            Settings.RememberSize(this, AppPaths.GameWindowSetting);
            this.KeyPreview = true;
            if (Settings.ReadInt(AppPaths.GameTabSetting, 0) == 1)
            {
                this._MainTabControl.SelectedIndex = 1;
                this._Pivot.SelectedIndex = 1; // the tab control raises no event before its handle exists
            }
            this.ResumeLayout(true);

            Theme.Attach(this);
            EventHandler repaint = (sender, e) =>
            {
                this._AchievementListView.Invalidate();
                this.UpdateSubtitle();
            };
            Theme.Changed += repaint;
            this.FormClosed += (sender, e) => Theme.Changed -= repaint;
            this.UpdateSubtitle();
        }

        private void OpenHelp() => HelpLinks.Open(this,
            this._MainTabControl.SelectedTab == this._ScheduleTabPage ? HelpLinks.Schedule
            : this._MainTabControl.SelectedTab == this._StatisticsTabPage ? HelpLinks.Statistics
            : HelpLinks.Achievements);

        private void ShowShortcuts() => HelpLinks.ShowShortcuts(this,
            "Ctrl+F\tFilter achievements\n" +
            "Space\tTick or untick the selected achievement\n" +
            "Ctrl+S\tCommit changes\n" +
            "Esc\tClear the filter\n" +
            "F5\tReload from Steam\n" +
            "Ctrl+1\tAchievements tab\n" +
            "Ctrl+2\tStatistics tab\n" +
            "Ctrl+3\tSchedule tab\n" +
            "F1\tHelp\n" +
            "Ctrl+/\tThis list");

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.F:
                    this._Pivot.SelectedIndex = 0;
                    this._AchievementSearch.Focus();
                    return true;
                case Keys.Control | Keys.S:
                    if (this.PendingChangeCount() > 0)
                    {
                        this.OnStore(this, EventArgs.Empty);
                    }
                    return true;
                case Keys.F5:
                    if (this._ReloadButton.Enabled == true)
                    {
                        this.OnRefresh(this, EventArgs.Empty);
                    }
                    return true;
                case Keys.Control | Keys.D1:
                case Keys.Control | Keys.D2:
                case Keys.Control | Keys.D3:
                    this._Pivot.SelectedIndex = (int)(keyData & Keys.KeyCode) - (int)Keys.D1;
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

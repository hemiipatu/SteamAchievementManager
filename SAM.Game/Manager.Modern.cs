using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Game
{
    // Windows 11 style layout for the game window, matching the picker:
    //   header  - game name with a live subtitle; Refresh, Theme, Reset, Discard, Commit changes
    //   pivot   - Achievements / Statistics / Schedule, then a divider
    //   page    - Achievements: All / Locked / Unlocked chips with counts, bulk actions (how many
    //             each would change in the tooltip), search, the list
    //             Statistics: the stats grid and the editing confirmation
    //             Schedule: the SchedulePanel, once opened (a note until then)
    internal partial class Manager
    {
        private TabPage _ScheduleTabPage;
        private Label _ScheduleWaitLabel;
        private PivotBar _Pivot;
        private SearchBox _AchievementSearch;
        private Label _SubtitleLabel;
        private ModernButton _GroupBySetChip;
        private ModernButton _ChipAll, _ChipLocked, _ChipUnlocked;
        private ModernButton _LockShownButton, _InvertShownButton, _UnlockShownButton, _DiscardButton;
        private ToolTip _Tips;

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

        // The By DLC chip shows only when the game splits its achievements into sets.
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

        // The counts on the filter chips, what each bulk action would change among the shown
        // achievements (the same ones SetAllAchievements skips are left out), and Discard.
        private void UpdateCounts(int pending)
        {
            if (this._ChipAll == null)
            {
                return;
            }

            int all = this._Achievements.Count;
            int unlocked = this._Achievements.Count(info => info.Wanted);
            bool loaded = all > 0;
            this._ChipAll.Badge = loaded ? all.ToString(CultureInfo.CurrentCulture) : null;
            this._ChipLocked.Badge = loaded ? (all - unlocked).ToString(CultureInfo.CurrentCulture) : null;
            this._ChipUnlocked.Badge = loaded ? unlocked.ToString(CultureInfo.CurrentCulture) : null;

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
                    : count == 1 ? $"{verb} 1 shown achievement"
                    : $"{verb} {count} shown achievements";
                if (this._Tips.GetToolTip(button) != tip) // this runs on every list change
                {
                    this._Tips.SetToolTip(button, tip);
                }
            }
            Bulk(this._LockShownButton, toLock, "Lock");
            Bulk(this._InvertShownButton, toLock + toUnlock, "Invert");
            Bulk(this._UnlockShownButton, toUnlock, "Unlock");

            this._DiscardButton.Enabled = pending > 0 && this._StoreButton.Enabled == true;
        }

        // Status line under the game name: last status message, icon downloads, pending changes.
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
            int pending = this.PendingChangeCount();
            if (pending > 0)
            {
                text += pending == 1 ? "  ·  1 change pending" : $"  ·  {pending} changes pending";
            }
            this._SubtitleLabel.Text = text;
            this.UpdateCounts(pending);
        }

        private static ModernButton IconButton(string glyph, string fallbackText) => new ModernButton
        {
            Kind = ButtonKind.Subtle,
            Glyph = glyph,
            Text = Theme.HasGlyphs ? "" : fallbackText,
        };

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

            // --- Header: game name and subtitle; actions on the right
            var titleLabel = new Label
            {
                Text = title,
                AutoSize = true,
                AutoEllipsis = true,
                Font = Theme.MakeFont(20f, FontStyle.Bold, display: true),
                Margin = new Padding(0, 0, 0, Theme.S(2)),
            };
            this._SubtitleLabel = new Label { AutoSize = true, Tag = "muted", Margin = Padding.Empty };
            var titleStack = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Left,
            };
            titleStack.Controls.Add(titleLabel);
            titleStack.Controls.Add(this._SubtitleLabel);

            this._GameStatusLabel.TextChanged += (sender, e) => this.UpdateSubtitle();
            this._DownloadStatusLabel.TextChanged += (sender, e) => this.UpdateSubtitle();
            this._DownloadStatusLabel.AvailableChanged += (sender, e) => this.UpdateSubtitle();
            this._AchievementListView.RowToggled += (sender, e) => this.UpdateSubtitle();
            this._StatisticsDataGridView.CellValueChanged += (sender, e) => this.UpdateSubtitle();

            var refresh = IconButton(Glyph.Refresh, "Refresh");
            var reset = new ModernButton { Kind = ButtonKind.Danger, Glyph = Glyph.Reset, Text = "Reset" };
            var theme = IconButton(Glyph.Palette, "Theme");
            var discard = new ModernButton { Kind = ButtonKind.Secondary, Text = "Discard", Enabled = false };
            this._DiscardButton = discard;
            var commit = new ModernButton
            {
                Kind = ButtonKind.Primary,
                Glyph = Glyph.Save,
                Text = "Commit changes",
                Margin = Padding.Empty,
            };
            tips.SetToolTip(refresh, "Reload achievements and statistics");
            tips.SetToolTip(reset, "Reset achievements and/or statistics for this game");
            tips.SetToolTip(theme, "Theme");
            tips.SetToolTip(commit, "Save the checked achievements and edited statistics to Steam");
            tips.SetToolTip(discard, "Undo the changes you haven't committed");

            // Mirror the old buttons' enabled state (set by the loading/storing logic).
            void SyncEnabled()
            {
                refresh.Enabled = this._ReloadButton.Enabled;
                refresh.Spinning = this._ReloadButton.Enabled == false; // loading in progress
                commit.Enabled = this._StoreButton.Enabled;
                this.UpdateSubtitle();
            }
            SyncEnabled();
            this._ReloadButton.EnabledChanged += (sender, e) => SyncEnabled();
            this._StoreButton.EnabledChanged += (sender, e) => SyncEnabled();

            refresh.Click += (sender, e) => this.OnRefresh(sender, e);
            reset.Click += (sender, e) => this.OnResetAllStats(sender, e);
            commit.Click += (sender, e) => this.OnStore(sender, e);
            discard.Click += (sender, e) => this.OnDiscard(sender, e);

            ThemeFlyout themeFlyout = null;
            theme.Click += (sender, e) =>
            {
                themeFlyout ??= new ThemeFlyout();
                themeFlyout.ShowNear(theme);
            };
            this.FormClosed += (sender, e) => themeFlyout?.Dispose();

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Right,
            };
            actions.Controls.AddRange(new Control[] { refresh, theme, reset, discard, commit });

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = new Padding(Theme.S(24), Theme.S(20), Theme.S(24), Theme.S(4)),
            };
            header.Controls.Add(titleStack, 0, 0);

            // --- Pivot instead of the old tab strip, with the actions on the same row (right)
            this._Pivot = new PivotBar("Achievements", "Statistics", "Schedule")
            {
                Font = Theme.MakeFont(11f),
                Margin = new Padding(Theme.S(12), 0, 0, 0),
            };
            var pivotRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = new Padding(0, 0, Theme.S(24), 0),
            };
            pivotRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pivotRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pivotRow.Controls.Add(this._Pivot, 0, 0);
            pivotRow.Controls.Add(actions, 1, 0);
            this._Pivot.SelectedIndexChanged += (sender, e) => this._MainTabControl.SelectedIndex = this._Pivot.SelectedIndex;
            this._MainTabControl.SelectedIndexChanged += (sender, e) =>
            {
                this._Pivot.SelectedIndex = this._MainTabControl.SelectedIndex;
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

            // --- Achievements page: chips, bulk actions and search above the list
            var chipAll = new ModernButton { Kind = ButtonKind.Chip, Text = "All", Checked = true };
            var chipLocked = new ModernButton { Kind = ButtonKind.Chip, Text = "Locked" };
            var chipUnlocked = new ModernButton { Kind = ButtonKind.Chip, Text = "Unlocked" };
            this._ChipAll = chipAll;
            this._ChipLocked = chipLocked;
            this._ChipUnlocked = chipUnlocked;
            void SetFilter(ModernButton chosen)
            {
                chipAll.Checked = chosen == chipAll;
                chipLocked.Checked = chosen == chipLocked;
                chipUnlocked.Checked = chosen == chipUnlocked;
                this._DisplayLockedOnlyButton.Checked = chosen == chipLocked;
                this._DisplayUnlockedOnlyButton.Checked = chosen == chipUnlocked;
                this.GetAchievements();
            }
            chipAll.Click += (sender, e) => SetFilter(chipAll);
            chipLocked.Click += (sender, e) => SetFilter(chipLocked);
            chipUnlocked.Click += (sender, e) => SetFilter(chipUnlocked);

            this._GroupBySetChip = new ModernButton
            {
                Kind = ButtonKind.Chip,
                Text = "By DLC",
                Checked = LoadGroupBySetSetting(),
                Visible = false,
                Margin = new Padding(Theme.S(16), 0, 0, 0),
            };
            tips.SetToolTip(this._GroupBySetChip, "Group achievements by DLC, base game first, as the Steam library does");
            this._GroupBySetChip.Click += (sender, e) =>
            {
                SaveGroupBySetSetting(this._GroupBySetChip.Checked);
                this.GetAchievements();
            };

            var lockAll = IconButton(Glyph.Lock, "Lock all");
            var invertAll = IconButton(Glyph.Invert, "Invert");
            var unlockAll = IconButton(Glyph.Unlock, "Unlock all");
            lockAll.Margin = new Padding(Theme.S(16), 0, Theme.S(4), 0);
            invertAll.Margin = new Padding(0, 0, Theme.S(4), 0);
            unlockAll.Margin = Padding.Empty;
            this._LockShownButton = lockAll;
            this._InvertShownButton = invertAll;
            this._UnlockShownButton = unlockAll;
            lockAll.Click += (sender, e) => this.OnLockAll(sender, e);
            invertAll.Click += (sender, e) => this.OnInvertAll(sender, e);
            unlockAll.Click += (sender, e) => this.OnUnlockAll(sender, e);

            var tools = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Left,
            };
            tools.Controls.AddRange(new Control[] { chipAll, chipLocked, chipUnlocked, this._GroupBySetChip, lockAll, invertAll, unlockAll });

            this._AchievementSearch = new SearchBox
            {
                Width = Theme.S(300),
                Font = Theme.MakeFont(10f),
                Anchor = AnchorStyles.Right,
                Margin = new Padding(Theme.S(16), 0, 0, 0),
                Placeholder = "Filter achievements",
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

            var toolbar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = new Padding(Theme.S(24), Theme.S(14), Theme.S(24), Theme.S(10)),
            };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            toolbar.Controls.Add(tools, 0, 0);
            toolbar.Controls.Add(this._AchievementSearch, 1, 0);

            this._AchievementsTabPage.Padding = Padding.Empty;
            this._AchievementsTabPage.Controls.Add(toolbar);
            this._AchievementListView.Margin = Padding.Empty;
            this._AchievementsTabPage.Controls.SetChildIndex(this._AchievementListView, 0); // fill below the toolbar

            // --- Statistics page: rows on the page like the achievement list (same side inset),
            // the editing confirmation underneath, aligned with the row text.
            var grid = this._StatisticsDataGridView;
            // No top padding: the header row runs from the divider above the page down to its own
            // divider, so the column labels sit centred between the two lines.
            this._StatisticsTabPage.Padding = new Padding(Theme.S(16), 0, Theme.S(16), Theme.S(4));
            grid.Dock = DockStyle.Fill;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = Theme.S(48); // the 8 px the page padding used to add above it
            grid.Columns[2].HeaderText = "Flags";
            // Three equal columns, everything centred in them, so each label sits over the middle
            // of its entries and the table reads evenly at any window width.
            foreach (DataGridViewColumn column in grid.Columns)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                column.FillWeight = 100;
                column.MinimumWidth = Theme.S(120);
                column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            grid.Columns[0].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft; // names read best left-aligned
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
            this._EnableStatsEditingCheckBox.AutoSize = false;
            this._EnableStatsEditingCheckBox.Dock = DockStyle.Bottom;
            this._EnableStatsEditingCheckBox.Height = Theme.S(52);
            this._EnableStatsEditingCheckBox.Padding = new Padding(Theme.S(12), 0, 0, 0);
            this._EnableStatsEditingCheckBox.CheckedChanged += (sender, e) => grid.Invalidate(); // value cells turn into inputs
            this._StatisticsTabPage.Controls.SetChildIndex(grid, 0);

            // --- Page: header, pivot, divider, pages
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Margin = Padding.Empty,
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            this.Controls.Remove(this._MainTabControl);
            this._MainTabControl.Dock = DockStyle.Fill;
            this._MainTabControl.Margin = Padding.Empty;
            root.Controls.Add(header, 0, 0);
            root.Controls.Add(pivotRow, 0, 1);
            root.Controls.Add(new Separator { Dock = DockStyle.Fill }, 0, 2);
            root.Controls.Add(this._MainTabControl, 0, 3);
            this.Controls.Add(root);
            this.Controls.SetChildIndex(root, 0);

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
            ClearFocusOnClick(pivotRow);
            ClearFocusOnClick(toolbar);

            this.ClientSize = new Size(Theme.S(1000), Theme.S(700));
            this.MinimumSize = new Size(Theme.S(820), Theme.S(480));
            this.ResumeLayout(true);

            Theme.Attach(this);
            EventHandler repaint = (sender, e) =>
            {
                this._AchievementListView.Invalidate();
                this.UpdateSubtitle();
            };
            Theme.Changed += repaint;
            this.FormClosed += (sender, e) => Theme.Changed -= repaint;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using SAM.Game;
using SAM.UI;

namespace SAM.Picker
{
    // The Schedules tab of the Library window: every saved schedule for the Steam account, with
    // the queue. The left column acts on the selected schedule and holds the queue setting; the
    // list fills the rest. Each schedule still runs in its own game window; this tab asks those
    // windows through ScheduleControl, and refreshes itself every few seconds.
    internal sealed class SchedulesView : UserControl
    {
        private static readonly string[] ColumnTitles = { "Game", "Status", "Progress", "Next unlock" };
        private static readonly int[] ColumnWeights = { 30, 22, 22, 26 };
        private const int GameColumn = 0;
        private const int StatusColumn = 1;
        private const int ProgressColumn = 2;

        private readonly ulong _AccountId;
        private readonly Func<long, string> _NameOf;
        private readonly Timer _Timer;

        private readonly ModernGrid _List = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeColumns = false,
            AccessibleName = "Schedules",
        };

        private readonly Label _SelectedName = new()
        {
            AutoSize = true,
            Font = Theme.MakeFont(10.5f, FontStyle.Bold),
            UseMnemonic = false, // game names can hold "&"
            MaximumSize = new Size(PaneCard.InnerWidth, 0),
            Margin = new Padding(0, 0, 0, Theme.S(2)),
        };
        private readonly Label _SelectedState = Pane.Text("");
        private readonly Label _Message = Pane.Text("");
        private readonly ModernButton _Primary = new() { Kind = ButtonKind.Primary };
        private readonly ModernButton _Open = new() { Text = "Open" };
        private readonly ModernButton _More;
        private readonly MenuFlyout _MoreMenu = new();
        private readonly MenuFlyout _ModeMenu = new();
        private readonly ModernButton _Mode = new() { Chevron = true, LeftAligned = true, AutoSize = false };

        private List<Entry> _Entries = new();
        private ScheduleQueueState _Queue = new();
        private string _LastMessage; // the result of the last action, shown until the next one

        // "2 running · 2 queued · 1 paused" for the window's subtitle; raised when it changes.
        public string Summary { get; private set; } = "";
        public int RunningCount { get; private set; }
        public event EventHandler SummaryChanged;

        public SchedulesView(ulong accountId, Func<long, string> nameOf)
        {
            this._AccountId = accountId;
            this._NameOf = nameOf;
            this.Font = Theme.MakeFont(9f);

            // --- Left column: the selected schedule, then the queue setting
            var column = Pane.Column();

            var selected = new PaneCard("Selected");
            selected.Add(this._SelectedName);
            selected.Add(this._SelectedState);
            this._Primary.Margin = new Padding(0, 0, Theme.S(8), 0);
            this._Open.Margin = new Padding(0, 0, Theme.S(8), 0);
            this._More = this._MoreMenu.CreateButton("More actions for the selected schedule");
            this._More.Margin = Padding.Empty;
            selected.Add(Pane.Row(this._Primary, this._Open, this._More));
            this._Message.Margin = new Padding(0, Theme.S(10), 0, 0);
            selected.Add(this._Message);
            column.Controls.Add(selected);

            var mode = new PaneCard("When one starts while another runs");
            this._Mode.Size = new Size(PaneCard.InnerWidth, Theme.S(34));
            this._Mode.Margin = Padding.Empty;
            this._Mode.AccessibleName = "When one schedule starts while another runs";
            this._Mode.Click += (sender, e) => this._ModeMenu.ShowNear(this._Mode);
            mode.Add(this._Mode);
            column.Controls.Add(mode);


            foreach (var (queueMode, text) in new[]
            {
                (QueueMode.OneAtATime, "One at a time (queue it)"),
                (QueueMode.Several, "Several at once"),
                (QueueMode.Ask, "Ask each time"),
            })
            {
                this._ModeMenu.Add(text, null, () => this.OnModeChosen(queueMode), isChecked: () => this._Queue.Mode == queueMode);
            }

            this._MoreMenu.Add("Run alongside", null, () => this.Act(entry =>
            {
                ScheduleControl.RunAlongside(this._AccountId, entry.GameId);
                return $"{entry.Name} runs alongside the queue.";
            }), visible: () => this.Selected?.QueuePosition > 0);
            this._MoreMenu.Add("Move up", null, this.OnMoveUp, visible: () => this.Selected?.QueuePosition > 0);
            this._MoreMenu.Add("Move down", null, this.OnMoveDown, visible: () => this.CanMoveDown(this.Selected));
            this._MoreMenu.Add("Take out of queue", null, this.OnTakeOut, visible: () => this.Selected?.QueuePosition > 0);
            this._MoreMenu.Add("Pause", null, this.OnPause, visible: () => this.Selected is { } entry && entry.QueuePosition == 0 && entry.Schedule.Active && entry.Counting == false && entry.Complete == false);
            this._MoreMenu.AddSeparator();
            this._MoreMenu.Add("Delete schedule…", null, this.OnDelete, danger: true);

            this._Primary.Click += (sender, e) => this.OnPrimary();
            this._Open.Click += (sender, e) => this.OnOpen();

            // --- The list
            for (int i = 0; i < ColumnTitles.Length; i++)
            {
                var gridColumn = new DataGridViewTextBoxColumn
                {
                    HeaderText = ColumnTitles[i],
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    FillWeight = ColumnWeights[i],
                    MinimumWidth = Theme.S(100),
                };
                gridColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
                gridColumn.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
                this._List.Columns.Add(gridColumn);
            }
            // Room for the status dot and the progress bar drawn before their text.
            this._List.Columns[StatusColumn].DefaultCellStyle.Padding = new Padding(Theme.S(12) + Theme.S(16), 0, Theme.S(12), 0);
            // The progress column's bar and "3 of 5" are both drawn in OnPaintCell, so the bar can shrink in a narrow window.
            this._List.CellPainting += this.OnPaintCell;
            this._List.SelectionChanged += (sender, e) => this.UpdateSelected();
            this._List.CellDoubleClick += (sender, e) =>
            {
                if (e.RowIndex >= 0)
                {
                    this.OnOpen();
                }
            };
            // Enter opens the selected row's game, as Open does (not the grid's next row).
            this._List.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter && this._List.CurrentRow != null)
                {
                    this.OnOpen();
                    e.Handled = true;
                }
            };

            // Two lines a row: the game, and under it whose unlocks it follows.
            this._List.RowTemplate.Height = Theme.S(56);
            var listHost = Pane.ContentHost();
            listHost.Controls.Add(this._List);
            listHost.Controls.Add(new Label
            {
                Text = "Double-click a game, or press Enter, to open its game window.",
                Dock = DockStyle.Bottom,
                AutoSize = false,
                Height = Theme.S(28),
                TextAlign = ContentAlignment.BottomLeft,
                Tag = "muted",
            });
            this.Controls.Add(listHost);
            this.Controls.Add(column);

            // Quick while you look at it, slower in the background (it only feeds the tab's badge).
            this._Timer = new Timer { Interval = 2000 };
            this._Timer.Tick += (sender, e) => this.RefreshList();
            this.VisibleChanged += (sender, e) =>
            {
                this._Timer.Interval = this.Visible ? 2000 : 10000;
                if (this.Visible == true)
                {
                    this.RefreshList();
                }
            };
            this._Timer.Start();
            this.Disposed += (sender, e) =>
            {
                this._Timer.Dispose();
                this._MoreMenu.Dispose();
                this._ModeMenu.Dispose();
            };

            this.RefreshList();
        }

        public void FocusList() => this._List.Focus();

        // One schedule file, with what the queue and the open windows say about it.
        private sealed class Entry
        {
            public long GameId;
            public string Name;
            public AchievementSchedule Schedule;
            public bool Open;          // a game window has the schedule open
            public DateTime WrittenUtc; // when its file was last saved (progress is saved every 30 s)
            public int QueuePosition;  // 1 and up while queued
            public bool IsQueueRunner; // the queue is on this one

            public bool Complete => this.Schedule.Position >= this.Schedule.Items.Count;

            // Its wait is counting down in its game window.
            public bool Counting => this.Schedule.Active && this.Open && this.Complete == false;
        }

        private List<Entry> LoadEntries(ScheduleQueueState queue)
        {
            var entries = new List<Entry>();
            foreach (var (gameId, path) in ScheduleFiles.List(this._AccountId))
            {
                AchievementSchedule schedule;
                DateTime written;
                try
                {
                    schedule = ScheduleFiles.Load(path);
                    written = System.IO.File.GetLastWriteTimeUtc(path);
                }
                catch (Exception e) when (ScheduleFiles.IsFileProblem(e))
                {
                    continue; // being written, or unusable; its game window reports that
                }
                if (schedule?.Items == null || schedule.Items.Count == 0 || schedule.AccountId != this._AccountId)
                {
                    continue;
                }
                entries.Add(new Entry
                {
                    GameId = gameId,
                    Name = this._NameOf(gameId) ?? "App " + gameId.ToString(CultureInfo.InvariantCulture),
                    Schedule = schedule,
                    Open = ScheduleControl.IsScheduleOpen(this._AccountId, gameId),
                    WrittenUtc = written,
                    QueuePosition = queue.PositionOf(gameId),
                    IsQueueRunner = queue.Running == gameId,
                });
            }

            // The queue's schedule, then the queue in order, then the rest by how active they are.
            int Rank(Entry e) =>
                e.Complete ? 5 :
                e.IsQueueRunner ? 0 :
                e.QueuePosition > 0 ? 1 :
                e.Counting ? 2 :
                e.Schedule.Active ? 3 : 4;
            return entries
                .OrderBy(Rank)
                .ThenBy(e => e.QueuePosition)
                .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private bool QueueInUse =>
            this._Queue.Queued.Count > 0 || this._Entries.Any(e => e.IsQueueRunner && e.Complete == false);

        private void RefreshList()
        {
            try
            {
                ScheduleControl.KeepQueueMoving(this._AccountId);
            }
            catch (Exception e) when (e is TimeoutException || ScheduleFiles.IsFileProblem(e))
            {
                // Tried again on the next refresh.
            }

            this._Queue = ScheduleControl.ReadQueue(this._AccountId);
            this._Entries = this.LoadEntries(this._Queue);
            this.UpdateSummary();
            if (this.Visible == false && this._List.Rows.Count > 0)
            {
                return; // the list is redrawn when the tab is shown
            }

            bool queueInUse = this.QueueInUse;
            long selected = this.Selected?.GameId ?? 0;
            int firstRow = this._List.FirstDisplayedScrollingRowIndex;
            this._List.SuspendLayout();
            this._List.Rows.Clear();
            foreach (var entry in this._Entries)
            {
                int index = this._List.Rows.Add(
                    entry.Name,
                    StatusOf(entry, queueInUse),
                    $"{entry.Schedule.Position} of {entry.Schedule.Items.Count}",
                    this.NextUnlockOf(entry));
                this._List.Rows[index].Tag = entry;
            }
            this._List.ClearSelection();
            for (int i = 0; i < this._List.Rows.Count; i++)
            {
                if (((Entry)this._List.Rows[i].Tag).GameId == selected)
                {
                    this._List.Rows[i].Selected = true;
                    this._List.CurrentCell = this._List.Rows[i].Cells[0];
                    break;
                }
            }
            if (firstRow >= 0 && firstRow < this._List.Rows.Count)
            {
                this._List.FirstDisplayedScrollingRowIndex = firstRow;
            }
            this._List.ResumeLayout();
            this.UpdateSelected();
        }

        private void UpdateSummary()
        {
            int running = this._Entries.Count(e => e.Counting);
            int queued = this._Queue.Queued.Count;
            int paused = this._Entries.Count(e => e.Complete == false && e.Counting == false && e.QueuePosition == 0);
            int complete = this._Entries.Count(e => e.Complete);
            var parts = new List<string>();
            if (running > 0) parts.Add($"{running} running");
            if (queued > 0) parts.Add($"{queued} queued");
            if (paused > 0) parts.Add($"{paused} paused");
            if (complete > 0) parts.Add($"{complete} complete");
            string summary = this._Entries.Count == 0
                ? "No schedules yet. Open a game and use its Schedule tab to make one."
                : string.Join(" · ", parts);
            if (summary != this.Summary || running != this.RunningCount)
            {
                this.Summary = summary;
                this.RunningCount = running;
                this.SummaryChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private static string StatusOf(Entry entry, bool queueInUse)
        {
            if (entry.Complete)
            {
                return "Complete";
            }
            if (entry.QueuePosition > 0)
            {
                return $"Queued · {entry.QueuePosition.ToString(CultureInfo.CurrentCulture)}";
            }
            if (entry.Counting)
            {
                return entry.IsQueueRunner || queueInUse == false ? "Running" : "Alongside";
            }
            if (entry.Schedule.Active)
            {
                return "Stopped: window closed";
            }
            return entry.IsQueueRunner ? "Paused, holding the queue" : "Paused";
        }

        // How long until the next unlock, worked out from the progress saved in the file (every 30
        // seconds while running), so it can be up to half a minute out.
        private string NextUnlockOf(Entry entry)
        {
            if (entry.Complete)
            {
                return "Done";
            }
            if (entry.QueuePosition > 0)
            {
                string ahead = this.AheadOf(entry);
                return ahead == null ? "Waiting its turn" : "After " + ahead;
            }
            if (entry.Counting == false)
            {
                return entry.Schedule.Active ? "When its window opens" : "Paused";
            }
            var schedule = entry.Schedule;
            long remaining = schedule.EffectiveWaitTicks(schedule.Position) - schedule.ElapsedTicks -
                (DateTime.UtcNow - entry.WrittenUtc).Ticks;
            return remaining <= TimeSpan.FromMinutes(1).Ticks ? "Under a minute" : "In " + Duration(TimeSpan.FromTicks(remaining));
        }

        // The schedule that runs just before a queued one: the one above it in the queue, or for
        // number 1 the queue's running schedule.
        private string AheadOf(Entry entry)
        {
            long ahead = entry.QueuePosition > 1
                ? this._Queue.Queued[entry.QueuePosition - 2]
                : this._Entries.FirstOrDefault(other => other.IsQueueRunner && other.Complete == false)?.GameId ?? 0;
            return ahead == 0 ? null : this._NameOf(ahead) ?? "App " + ahead.ToString(CultureInfo.InvariantCulture);
        }

        private static string Following(Entry entry) =>
            "following " + (entry.Schedule.SourceName ?? "Steam ID " + entry.Schedule.SourceId.ToString(CultureInfo.InvariantCulture));

        private static string Duration(TimeSpan span)
        {
            if (span.TotalDays >= 1)
            {
                return $"{(int)span.TotalDays} d {span.Hours} h";
            }
            if (span.TotalHours >= 1)
            {
                return $"{(int)span.TotalHours} h {span.Minutes} min";
            }
            return $"{Math.Max(1, (int)Math.Round(span.TotalMinutes))} min";
        }

        // A coloured dot before the status (the words carry the meaning; the dot helps scanning),
        // and a thin bar before "3 of 5".
        private void OnPaintCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || this._List.Rows[e.RowIndex].Tag is not Entry entry)
            {
                return;
            }
            var p = Theme.Current;
            var g = e.Graphics;
            if (e.ColumnIndex == GameColumn)
            {
                // The name, and under it in muted text whose unlocks it follows.
                e.Paint(e.CellBounds, e.PaintParts & ~DataGridViewPaintParts.ContentForeground);
                bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
                var inner = new Rectangle(e.CellBounds.Left + Theme.S(12), e.CellBounds.Top, e.CellBounds.Width - Theme.S(24), e.CellBounds.Height);
                int half = inner.Height / 2;
                TextRenderer.DrawText(g, entry.Name, this._List.Font, new Rectangle(inner.Left, inner.Top + Theme.S(4), inner.Width, half - Theme.S(4)),
                    selected ? e.CellStyle.SelectionForeColor : e.CellStyle.ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, Following(entry), this._List.Font, new Rectangle(inner.Left, inner.Top + half, inner.Width, half - Theme.S(4)),
                    p.IsHighContrast && selected ? e.CellStyle.SelectionForeColor : p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                e.Handled = true;
                return;
            }
            if (e.ColumnIndex != StatusColumn && e.ColumnIndex != ProgressColumn)
            {
                return;
            }
            e.Paint(e.CellBounds, e.ColumnIndex == ProgressColumn ? e.PaintParts & ~DataGridViewPaintParts.ContentForeground : e.PaintParts);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int left = e.CellBounds.Left + Theme.S(12);
            int middle = e.CellBounds.Top + (e.CellBounds.Height / 2);
            if (e.ColumnIndex == StatusColumn)
            {
                Color dot = entry.Complete ? p.TextMuted
                    : entry.Counting ? p.Success
                    : entry.QueuePosition > 0 ? p.Accent
                    : entry.Schedule.Active ? p.Danger
                    : p.TextMuted;
                int size = Theme.S(8);
                using (var brush = new SolidBrush(dot))
                {
                    g.FillEllipse(brush, left, middle - (size / 2f), size, size);
                }
            }
            else
            {
                // "3 of 5" always shows; the bar before it takes what room is left, up to 60, and
                // goes when there's too little for it to read as a bar.
                string text = Convert.ToString(e.FormattedValue, System.Globalization.CultureInfo.CurrentCulture);
                int textWidth = TextRenderer.MeasureText(g, text, e.CellStyle.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                int width = Math.Min(Theme.S(60), e.CellBounds.Width - textWidth - Theme.S(12 * 3));
                int textLeft = width >= Theme.S(24) ? left + width + Theme.S(12) : left;
                TextRenderer.DrawText(g, text, e.CellStyle.Font, new Rectangle(textLeft, e.CellBounds.Top, e.CellBounds.Right - textLeft - Theme.S(8), e.CellBounds.Height),
                    (e.State & DataGridViewElementStates.Selected) != 0 ? e.CellStyle.SelectionForeColor : e.CellStyle.ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                if (width < Theme.S(24))
                {
                    e.Handled = true;
                    return;
                }
                int height = Theme.S(4);
                var track = new Rectangle(left, middle - (height / 2), width, height);
                int total = Math.Max(1, entry.Schedule.Items.Count);
                int done = (int)Math.Round(width * Math.Min(1.0, entry.Schedule.Position / (double)total));
                using (var trackBrush = new SolidBrush(p.IsHighContrast ? p.Background : Palette.Mix(p.Surface, p.Text, 0.12)))
                using (var fillBrush = new SolidBrush(p.Accent))
                using (var path = Draw.RoundRect(track, height / 2))
                {
                    g.FillPath(trackBrush, path);
                    if (p.IsHighContrast)
                    {
                        using (var pen = new Pen(p.Text))
                        {
                            g.DrawPath(pen, path);
                        }
                    }
                    if (done > 0)
                    {
                        using (var donePath = Draw.RoundRect(new Rectangle(track.X, track.Y, done, height), height / 2))
                        {
                            g.FillPath(fillBrush, donePath);
                        }
                    }
                }
            }
            e.Handled = true;
        }

        private Entry Selected =>
            this._List.SelectedRows.Count > 0 ? this._List.SelectedRows[0].Tag as Entry : null;

        private bool CanMoveDown(Entry entry) =>
            entry != null && ((entry.QueuePosition > 0 && entry.QueuePosition < this._Queue.Queued.Count) ||
                (entry.IsQueueRunner && entry.Complete == false && entry.QueuePosition == 0 && this._Queue.Queued.Count > 0));

        // The selected card: its name, where it stands, and the one action that fits it.
        private void UpdateSelected()
        {
            this._Mode.Text = this._Queue.Mode switch
            {
                QueueMode.OneAtATime => "One at a time (queue it)",
                QueueMode.Several => "Several at once",
                _ => "Ask each time",
            };

            var entry = this.Selected;
            this._Message.Text = this._LastMessage ?? "";
            this._Message.Visible = string.IsNullOrEmpty(this._LastMessage) == false;
            if (entry == null)
            {
                this._SelectedName.Text = this._Entries.Count == 0 ? "No schedules yet" : "Nothing selected";
                this._SelectedState.Text = this._Entries.Count == 0
                    ? "Open a game and use its Schedule tab to make one."
                    : "Select a schedule in the list to act on it.";
                this._Primary.Visible = this._Open.Visible = this._More.Visible = false;
                return;
            }

            this._SelectedName.Text = entry.Name;
            string state = StatusOf(entry, this.QueueInUse);
            string next = NextUnlockOf(entry);
            string ahead = entry.QueuePosition > 0 ? this.AheadOf(entry) : null;
            this._SelectedState.Text = entry.QueuePosition > 0
                ? ahead == null ? $"{state} · starts when the schedules ahead of it finish" : $"{state} · starts after {ahead}"
                : entry.Counting
                    ? $"{state} · {entry.Schedule.Position} of {entry.Schedule.Items.Count} · next unlock {next.ToLower(CultureInfo.CurrentCulture)}"
                    : $"{state} · {entry.Schedule.Position} of {entry.Schedule.Items.Count} unlocked";

            string primary = entry.Complete ? null
                : entry.QueuePosition > 0 ? "Run now"
                : entry.Counting ? "Pause"
                : entry.Schedule.Active ? "Open to resume"
                : entry.Schedule.Position > 0 ? "Resume" : "Start";
            this._Primary.Visible = primary != null;
            if (primary != null)
            {
                this._Primary.Text = primary;
            }
            this._Open.Visible = this._More.Visible = true;
        }

        // Runs an action on the selected schedule, shows its result and refreshes the list.
        private void Act(Func<Entry, string> action)
        {
            var entry = this.Selected;
            if (entry == null)
            {
                return;
            }
            try
            {
                this._LastMessage = action(entry);
            }
            catch (Exception e) when (e is TimeoutException || ScheduleFiles.IsFileProblem(e))
            {
                this._LastMessage = null;
                ThemedMessageBox.Show(this, e.Message, "Schedules", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            this.RefreshList();
        }

        private bool Confirm(string text, string caption) =>
            ThemedMessageBox.Show(this, text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        private void OnPrimary()
        {
            var entry = this.Selected;
            if (entry == null)
            {
                return;
            }
            if (entry.QueuePosition > 0)
            {
                this.Act(e => this.RunNow(e.GameId));
            }
            else if (entry.Counting)
            {
                this.OnPause();
            }
            else
            {
                this.OnStart();
            }
        }

        private void OnStart() => this.Act(entry =>
        {
            if (entry.Schedule.Active)
            {
                // It was running when its window closed: reopen the window and it carries on.
                ScheduleControl.Activate(this._AccountId, entry.GameId);
                return $"Opening {entry.Name}; its schedule carries on.";
            }

            if (ThemedMessageBox.Show(this,
                    $"Start the schedule for {entry.Name}? Achievements will be unlocked on your account, " +
                    "in its game's window. Automated unlocks may break leaderboard rules.",
                    "Start schedule", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return null;
            }

            var decision = ScheduleControl.DecideStart(this._AccountId, entry.GameId, this.AskQueueOrAlongside);
            switch (decision)
            {
                case StartDecision.RunInQueue:
                case StartDecision.RunAlongside:
                    ScheduleControl.Activate(this._AccountId, entry.GameId);
                    return decision == StartDecision.RunAlongside
                        ? $"{entry.Name} runs alongside the queue."
                        : $"Starting {entry.Name}.";
                case StartDecision.Queued:
                    return $"{entry.Name} is queued: number {ScheduleControl.ReadQueue(this._AccountId).PositionOf(entry.GameId)}.";
                default:
                    return null;
            }
        });

        private StartChoice AskQueueOrAlongside()
        {
            var result = ThemedMessageBox.Show(this,
                "Another schedule is running. Queue this one to start when the schedules ahead of it finish, or run it alongside now?",
                "Start schedule",
                new[] { ("Queue it", DialogResult.Yes), ("Run alongside", DialogResult.No), ("Cancel", DialogResult.Cancel) },
                DialogResult.Cancel, MessageBoxIcon.Question);
            return result switch
            {
                DialogResult.Yes => StartChoice.Queue,
                DialogResult.No => StartChoice.RunAlongside,
                _ => StartChoice.Cancel,
            };
        }

        private void OnPause() => this.Act(entry =>
        {
            ScheduleControl.Pause(this._AccountId, entry.GameId);
            return entry.IsQueueRunner
                ? $"{entry.Name} is paused. The queue waits until it is resumed."
                : $"{entry.Name} is paused.";
        });

        private void OnTakeOut() => this.Act(entry =>
        {
            ScheduleControl.UpdateQueue(this._AccountId, queue => queue.Queued.Remove(entry.GameId));
            return $"{entry.Name} is out of the queue and stays paused.";
        });

        private string RunNow(long gameId)
        {
            ScheduleControl.RunNow(this._AccountId, gameId);
            return $"Starting {this._NameOf(gameId) ?? "the game"} now.";
        }

        private void OnMoveUp() => this.Act(entry =>
        {
            if (entry.QueuePosition == 1)
            {
                var runner = this._Entries.FirstOrDefault(other => other.IsQueueRunner && other.Complete == false);
                if (runner != null && this.Confirm(
                        $"Run {entry.Name} now? {runner.Name} goes back to number 1 in the queue, where it left off.",
                        "Run now") == false)
                {
                    return null;
                }
                return this.RunNow(entry.GameId);
            }
            ScheduleControl.UpdateQueue(this._AccountId, queue => queue.MoveUp(entry.GameId));
            return null;
        });

        private void OnMoveDown() => this.Act(entry =>
        {
            if (entry.IsQueueRunner && entry.QueuePosition == 0)
            {
                // The queue's schedule swaps with number 1.
                long next = this._Queue.Queued[0];
                string nextName = this._NameOf(next) ?? "the next game";
                if (this.Confirm($"Run {nextName} now? {entry.Name} goes back to number 1 in the queue, where it left off.",
                        "Run now") == false)
                {
                    return null;
                }
                return this.RunNow(next);
            }
            ScheduleControl.UpdateQueue(this._AccountId, queue => queue.MoveDown(entry.GameId));
            return null;
        });

        private void OnOpen() => this.Act(entry =>
        {
            ScheduleControl.LaunchGame(entry.GameId);
            return null;
        });

        private void OnDelete() => this.Act(entry =>
        {
            if (ThemedMessageBox.Show(this,
                    $"Delete the schedule for {entry.Name}? Achievements it already unlocked stay unlocked.",
                    "Delete schedule", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return null;
            }
            ScheduleControl.Delete(this._AccountId, entry.GameId);
            return $"Deleted the schedule for {entry.Name}.";
        });

        private void OnModeChosen(QueueMode mode)
        {
            var before = this._Queue;
            try
            {
                if (mode == QueueMode.Several && before.Queued.Count > 0 && this.Confirm(
                        $"Run every schedule at once? The {before.Queued.Count} queued schedules start alongside now.",
                        "Several at once") == false)
                {
                    this.RefreshList();
                    return;
                }
                ScheduleControl.SetMode(this._AccountId, mode);
                this._LastMessage = mode switch
                {
                    QueueMode.OneAtATime => "New schedules wait in the queue while another runs. Running ones carry on.",
                    QueueMode.Several => "New schedules run alongside the others.",
                    _ => "SAM asks each time whether to queue a schedule or run it alongside.",
                };
            }
            catch (Exception e) when (e is TimeoutException || ScheduleFiles.IsFileProblem(e))
            {
                ThemedMessageBox.Show(this, e.Message, "Schedules", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            this.RefreshList();
        }
    }
}

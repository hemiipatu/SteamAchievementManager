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
    // Every saved schedule for the Steam account, with the queue: what runs, what waits and what
    // is paused, and the controls to start, pause, reorder and delete them. Each schedule still
    // runs in its own game window; this window asks those windows through ScheduleControl, and
    // refreshes itself every two seconds.
    internal sealed class SchedulesWindow : Form
    {
        private static readonly string[] ColumnTitles = { "#", "Game", "Player", "State", "Progress", "Next unlock" };
        private static readonly int[] ColumnWeights = { 7, 27, 20, 22, 11, 15 };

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
        };
        private readonly Label _Status = new() { AutoSize = true, Tag = "muted", Margin = new Padding(0, Theme.S(10), 0, 0) };

        private readonly ModernButton _Start = new() { Text = "Start / resume", Kind = ButtonKind.Primary };
        private readonly ModernButton _Pause = new() { Text = "Pause", Kind = ButtonKind.Secondary };
        private readonly ModernButton _RunNow = new() { Text = "Run now", Kind = ButtonKind.Secondary };
        private readonly ModernButton _RunAlongside = new() { Text = "Run alongside", Kind = ButtonKind.Secondary };
        private readonly ModernButton _MoveUp = new() { Text = "Move up", Kind = ButtonKind.Secondary };
        private readonly ModernButton _MoveDown = new() { Text = "Move down", Kind = ButtonKind.Secondary };
        private readonly ModernButton _Open = new() { Text = "Open game", Kind = ButtonKind.Secondary };
        private readonly ModernButton _Delete = new() { Text = "Delete", Kind = ButtonKind.Danger };

        private readonly Dictionary<QueueMode, ModernButton> _ModeChips = new();

        private List<Entry> _Entries = new();
        private ScheduleQueueState _Queue = new();
        private string _Message; // the result of the last action, shown until the next one

        public SchedulesWindow(ulong accountId, Func<long, string> nameOf)
        {
            this._AccountId = accountId;
            this._NameOf = nameOf;

            this.Text = "Schedules";
            this.Font = Theme.MakeFont(9f);
            this.StartPosition = FormStartPosition.Manual;
            this.ClientSize = new Size(Theme.S(1000), Theme.S(620));
            this.MinimumSize = new Size(Theme.S(820), Theme.S(440));
            this.ShowInTaskbar = true;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(Theme.S(24), Theme.S(20), Theme.S(24), Theme.S(16)),
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            layout.Controls.Add(new Label
            {
                Text = "Schedules",
                AutoSize = true,
                Font = Theme.MakeFont(20f, FontStyle.Bold, display: true),
                Margin = new Padding(0, 0, 0, Theme.S(2)),
            });
            layout.Controls.Add(new Label
            {
                Text = "Every saved schedule for this Steam account. Each one runs in its game's window.",
                AutoSize = true,
                Tag = "muted",
                Margin = new Padding(0, 0, 0, Theme.S(14)),
            });

            // --- What starting a schedule does while another is running
            var modeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.S(12)) };
            modeRow.Controls.Add(new Label
            {
                Text = "Starting a schedule while another runs:",
                AutoSize = true,
                Margin = new Padding(0, Theme.S(9), Theme.S(12), 0),
            });
            var tips = new ToolTip();
            this.FormClosed += (sender, e) => tips.Dispose();
            foreach (var (mode, text, tip) in new[]
            {
                (QueueMode.OneAtATime, "One at a time", "Queue it: schedules run one after another, like a single player"),
                (QueueMode.Several, "Several at once", "Run it alongside the others"),
                (QueueMode.Ask, "Ask each time", "Choose between queueing it and running it alongside"),
            })
            {
                var chip = new ModernButton { Text = text, Kind = ButtonKind.Chip, Margin = new Padding(0, 0, Theme.S(8), 0) };
                chip.Click += (sender, e) => this.OnModeChosen(mode);
                tips.SetToolTip(chip, tip);
                this._ModeChips[mode] = chip;
                modeRow.Controls.Add(chip);
            }
            layout.Controls.Add(modeRow);

            // --- The list
            for (int i = 0; i < ColumnTitles.Length; i++)
            {
                var column = new DataGridViewTextBoxColumn
                {
                    HeaderText = ColumnTitles[i],
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    FillWeight = ColumnWeights[i],
                    MinimumWidth = Theme.S(i == 0 ? 48 : 90),
                };
                column.DefaultCellStyle.Alignment = i == 1 || i == 2
                    ? DataGridViewContentAlignment.MiddleLeft
                    : DataGridViewContentAlignment.MiddleCenter;
                column.HeaderCell.Style.Alignment = column.DefaultCellStyle.Alignment;
                this._List.Columns.Add(column);
            }
            this._List.SelectionChanged += (sender, e) => this.UpdateButtons();
            this._List.CellDoubleClick += (sender, e) =>
            {
                if (e.RowIndex >= 0)
                {
                    this.OnOpen(sender, e);
                }
            };
            // Enter opens the selected row's game, as Open game does (not the grid's next row).
            this._List.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter && this._List.CurrentRow != null)
                {
                    this.OnOpen(sender, e);
                    e.Handled = true;
                }
            };
            layout.Controls.Add(this._List);

            // --- Actions, in a card under the list
            var actions = new CardPanel
            {
                Anchor = AnchorStyles.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(Theme.S(12)),
                Margin = new Padding(0, Theme.S(12), 0, 0),
            };
            var actionRow = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = Padding.Empty,
                Location = new Point(actions.Padding.Left, actions.Padding.Top),
            };
            var buttons = new[] { this._Start, this._Pause, this._RunNow, this._RunAlongside, this._MoveUp, this._MoveDown, this._Open, this._Delete };
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].Margin = new Padding(i == 0 ? 0 : Theme.S(8), 0, 0, 0);
            }
            actionRow.Controls.AddRange(buttons);
            actions.Controls.Add(actionRow);
            layout.Controls.Add(actions);
            this._Status.Anchor = AnchorStyles.None;
            layout.Controls.Add(this._Status);

            tips.SetToolTip(this._RunNow, "Run it now; the queue's current schedule goes back to number 1, where it left off");
            tips.SetToolTip(this._RunAlongside, "Take it out of the queue and run it next to the queue");
            tips.SetToolTip(this._Pause, "Pause it. A queued schedule is taken out of the queue");

            this._Start.Click += this.OnStart;
            this._Pause.Click += this.OnPause;
            this._RunNow.Click += (sender, e) => this.Act(entry => this.RunNow(entry.GameId));
            this._RunAlongside.Click += (sender, e) => this.Act(entry =>
            {
                ScheduleControl.RunAlongside(this._AccountId, entry.GameId);
                return $"{entry.Name} runs alongside the queue.";
            });
            this._MoveUp.Click += this.OnMoveUp;
            this._MoveDown.Click += this.OnMoveDown;
            this._Open.Click += this.OnOpen;
            this._Delete.Click += this.OnDelete;

            this.Controls.Add(layout);

            this._Timer = new Timer { Interval = 2000 };
            this._Timer.Tick += (sender, e) => this.RefreshList();
            this.Shown += (sender, e) => this._Timer.Start();
            this.FormClosed += (sender, e) => this._Timer.Dispose();

            this.RefreshList();
            Theme.Attach(this);
        }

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
            bool queueInUse = this._Queue.Queued.Count > 0 ||
                this._Entries.Any(e => e.IsQueueRunner && e.Complete == false);

            long selected = this.Selected?.GameId ?? 0;
            int firstRow = this._List.FirstDisplayedScrollingRowIndex;
            this._List.SuspendLayout();
            this._List.Rows.Clear();
            foreach (var entry in this._Entries)
            {
                int index = this._List.Rows.Add(
                    QueueLabel(entry),
                    entry.Name,
                    entry.Schedule.SourceName ?? "Steam ID " + entry.Schedule.SourceId.ToString(CultureInfo.InvariantCulture),
                    StateOf(entry, queueInUse),
                    $"{entry.Schedule.Position} of {entry.Schedule.Items.Count}",
                    NextUnlockOf(entry));
                this._List.Rows[index].Tag = entry;
            }
            this._List.ClearSelection();
            for (int i = 0; i < this._List.Rows.Count; i++)
            {
                if (((Entry)this._List.Rows[i].Tag).GameId == selected)
                {
                    this._List.Rows[i].Selected = true;
                    this._List.CurrentCell = this._List.Rows[i].Cells[1];
                    break;
                }
            }
            if (firstRow >= 0 && firstRow < this._List.Rows.Count)
            {
                this._List.FirstDisplayedScrollingRowIndex = firstRow;
            }
            this._List.ResumeLayout();

            foreach (var pair in this._ModeChips)
            {
                pair.Value.Checked = pair.Key == this._Queue.Mode;
            }

            this._Status.Text = this._Message ?? (this._Entries.Count == 0
                ? "No schedules yet. Open a game and use its Schedule tab to make one."
                : this.Summary());
            this.UpdateButtons();
        }

        private string Summary()
        {
            int running = this._Entries.Count(e => e.Counting);
            int queued = this._Queue.Queued.Count;
            int paused = this._Entries.Count(e => e.Complete == false && e.Counting == false && e.QueuePosition == 0);
            return $"{running} running, {queued} queued, {paused} paused or stopped.";
        }

        private static string QueueLabel(Entry entry) =>
            entry.IsQueueRunner && entry.Complete == false ? "Now" :
            entry.QueuePosition > 0 ? entry.QueuePosition.ToString(CultureInfo.CurrentCulture) : "";

        private static string StateOf(Entry entry, bool queueInUse)
        {
            if (entry.Complete)
            {
                return "Complete";
            }
            if (entry.QueuePosition > 0)
            {
                return "Queued";
            }
            if (entry.Counting)
            {
                return entry.IsQueueRunner || queueInUse == false ? "Running" : "Running alongside";
            }
            if (entry.Schedule.Active)
            {
                return "Stopped: game window closed";
            }
            return entry.IsQueueRunner ? "Paused, holding the queue" : "Paused";
        }

        // How long until the next unlock, worked out from the progress saved in the file (every 30
        // seconds while running), so it can be up to half a minute out.
        private static string NextUnlockOf(Entry entry)
        {
            if (entry.Counting == false)
            {
                return "—";
            }
            var schedule = entry.Schedule;
            long remaining = schedule.EffectiveWaitTicks(schedule.Position) - schedule.ElapsedTicks -
                (DateTime.UtcNow - entry.WrittenUtc).Ticks;
            return remaining <= TimeSpan.FromMinutes(1).Ticks ? "Under a minute" : "In " + Duration(TimeSpan.FromTicks(remaining));
        }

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

        private Entry Selected =>
            this._List.SelectedRows.Count > 0 ? this._List.SelectedRows[0].Tag as Entry : null;

        private void UpdateButtons()
        {
            var entry = this.Selected;
            bool queued = entry?.QueuePosition > 0;
            bool runnerWithQueue = entry != null && entry.IsQueueRunner && entry.Complete == false && this._Queue.Queued.Count > 0;

            this._Start.Enabled = entry != null && entry.Complete == false && queued == false && entry.Counting == false;
            this._Pause.Enabled = entry != null && entry.Complete == false && (entry.Schedule.Active || queued);
            this._RunNow.Enabled = queued;
            this._RunAlongside.Enabled = queued;
            this._MoveUp.Enabled = queued;
            this._MoveDown.Enabled = (queued && entry.QueuePosition < this._Queue.Queued.Count) || runnerWithQueue;
            this._Open.Enabled = entry != null;
            this._Delete.Enabled = entry != null;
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
                this._Message = action(entry);
            }
            catch (Exception e) when (e is TimeoutException || ScheduleFiles.IsFileProblem(e))
            {
                this._Message = null;
                ThemedMessageBox.Show(this, e.Message, "Schedules", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            this.RefreshList();
        }

        private bool Confirm(string text, string caption) =>
            ThemedMessageBox.Show(this, text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        private void OnStart(object sender, EventArgs e) => this.Act(entry =>
        {
            if (entry.Schedule.Active)
            {
                // It was running when its window closed: reopen the window and it carries on.
                ScheduleControl.Activate(this._AccountId, entry.GameId);
                return $"Opening {entry.Name}; its schedule carries on.";
            }

            if (ThemedMessageBox.Show(this,
                    $"Start or resume the schedule for {entry.Name}? Achievements will be unlocked on your account, " +
                    "in its game's window. Automated unlocks may violate leaderboard rules.",
                    "Confirm schedule", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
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

        private void OnPause(object sender, EventArgs e) => this.Act(entry =>
        {
            if (entry.QueuePosition > 0)
            {
                ScheduleControl.UpdateQueue(this._AccountId, queue => queue.Queued.Remove(entry.GameId));
                return $"{entry.Name} is out of the queue and stays paused.";
            }
            ScheduleControl.Pause(this._AccountId, entry.GameId);
            return entry.IsQueueRunner
                ? $"{entry.Name} is paused. The queue waits until it is resumed."
                : $"{entry.Name} is paused.";
        });

        private string RunNow(long gameId)
        {
            ScheduleControl.RunNow(this._AccountId, gameId);
            return $"Starting {this._NameOf(gameId) ?? "the game"} now.";
        }

        private void OnMoveUp(object sender, EventArgs e) => this.Act(entry =>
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

        private void OnMoveDown(object sender, EventArgs e) => this.Act(entry =>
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

        private void OnOpen(object sender, EventArgs e) => this.Act(entry =>
        {
            ScheduleControl.LaunchGame(entry.GameId);
            return null;
        });

        private void OnDelete(object sender, EventArgs e) => this.Act(entry =>
        {
            if (ThemedMessageBox.Show(this,
                    $"Delete the schedule for {entry.Name}? Already unlocked achievements will not be changed.",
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
                this._Message = mode switch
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

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Serialization;
using SAM.API.Types;
using SAM.UI;

namespace SAM.Game
{
    // The game window's Schedule tab. One instance lives for as long as its game window
    // (Manager), and a running schedule keeps going while another tab is shown. When the game
    // window closes, progress is saved and the schedule's Active flag is kept, so it resumes
    // automatically the next time SAM opens this game.
    internal sealed class SchedulePanel : UserControl
    {
        private static readonly string[] ColumnTitles = { "Achievement", "Source unlock (local time)", "Wait after previous" };

        private readonly long _GameId;
        private readonly ulong _AccountId;
        private readonly API.Client _Client;
        private readonly List<Stats.AchievementDefinition> _Definitions;
        private readonly string _Path;
        private readonly Mutex _Mutex;
        private readonly SearchBox _Profile = new()
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            ShowIcon = false,
            Placeholder = "Steam Community or Steam Hunters profile URL (https://steamcommunity.com/id/...)",
        };
        private readonly ModernButton _Load = new() { Text = "Load player", Kind = ButtonKind.Secondary };
        private readonly ModernButton _FindPlayers = new() { Text = "Find players", Kind = ButtonKind.Secondary };
        private readonly Motion _LoadReveal;
        private readonly ModernButton _Start = new() { Text = "Start / resume", Kind = ButtonKind.Primary };
        private readonly ModernButton _SavePaused = new() { Text = "Save paused", Kind = ButtonKind.Secondary };
        private readonly ModernButton _Pause = new() { Text = "Pause", Kind = ButtonKind.Secondary };
        private readonly ModernButton _Delete = new() { Text = "Delete schedule", Kind = ButtonKind.Danger };
        private readonly ModernButton _ResetEdits = new() { Text = "Reset edited waits", Kind = ButtonKind.Danger };
        // Shown instead of Start / resume while the schedule waits in the queue.
        private readonly ModernButton _RunNow = new() { Text = "Run now", Kind = ButtonKind.Primary };
        private readonly ModernButton _RunAlongside = new() { Text = "Run alongside", Kind = ButtonKind.Secondary };
        private readonly ModernButton _Unqueue = new() { Text = "Take out of queue", Kind = ButtonKind.Secondary };
        // Another player's schedule in place of the saved one, which stays until the new one is saved.
        private readonly ModernButton _New = new() { Text = "New schedule", Kind = ButtonKind.Secondary };
        private readonly ModernButton _CancelNew = new() { Text = "Cancel", Kind = ButtonKind.Secondary };
        private readonly ModernButton[] _ActionButtons;
        private readonly ScheduleProgress _Progress = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
        private readonly ToolTip _Tips = new();
        private readonly ModernGrid _List = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeColumns = false,
        };
        private readonly Label _Status = new() { AutoSize = true, Tag = "muted", TextAlign = ContentAlignment.MiddleCenter, Margin = Padding.Empty };
        private readonly FlowLayoutPanel _Settings = new() { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.None };
        private readonly ModernCheckBox _BreakEnabled = new() { Text = "Treat gaps longer than", AutoSize = true, Checked = true };
        private readonly NumberBox _ThresholdHours = new() { DecimalPlaces = 1, Minimum = 0.1m, Maximum = 8760m, Value = 6m, Width = Theme.S(96) };
        private readonly NumberBox _BreakMinutes = new() { Minimum = 0m, Maximum = 10080m, Value = 10m, Width = Theme.S(96) };
        private readonly NumberBox _Speed = new() { DecimalPlaces = 1, Minimum = 1m, Maximum = 1000m, Value = 1m, Width = Theme.S(96) };
        private readonly Label _Summary = new() { AutoSize = true, Tag = "muted" };
        private bool _LoadingSettings;
        private readonly System.Windows.Forms.Timer _Timer = new() { Interval = 1000 };
        private readonly Stopwatch _Clock = new();
        private readonly List<(string Id, string Text)> _Excluded = new();

        // Achievement icons beside the names: loaded through the same disk/CDN cache as the main
        // window, a few at a time, and kept here already scaled to the row's icon size.
        private readonly Dictionary<string, Bitmap> _Icons = new();
        private readonly HashSet<string> _IconsRequested = new();
        private readonly Queue<string> _IconQueue = new();
        private int _IconLoads;
        private static int ListIconSize => Theme.S(28);
        private AchievementSchedule _Schedule;
        private ulong _RequestedUser;
        private string _RequestedName;
        private DateTime _RequestDeadline;
        private DateTime _StoreDeadline;
        private static readonly TimeSpan CheckpointSaveInterval = TimeSpan.FromSeconds(30);
        private DateTime _NextCheckpointSave;
        private bool _HasLock;
        private bool _Running;
        private bool _WaitingForStore;
        private bool _Resolving;
        private bool _Persisted;
        private bool _StoreTimeoutReported;
        private bool _NeedsRestart;
        private bool _NeedsSave;
        private bool _ShutDown;
        private int _SortColumn = -1; // -1: schedule order
        private int _QueuePosition; // 0: not waiting in the queue
        private DateTime _NextQueueCheck;
        // While a new schedule is being made: the saved one (still on disk) and its skipped list.
        private AchievementSchedule _Saved;
        private List<(string Id, string Text)> _SavedExcluded;

        private bool Replacing => this._Saved != null;

        // The schedule shown is the one on disk, so changes to it are saved straight away.
        private bool ShowsSaved => this._Persisted && !this.Replacing;
        private bool _SortDescending;

        // Raised after each scheduled achievement is confirmed unlocked (argument: achievement id).
        public event Action<string> AchievementUnlocked;

        // Raised before a message about the schedule, so the game window can show this tab first.
        public event Action ShowRequested;

        public SchedulePanel(long gameId, API.Client client, List<Stats.AchievementDefinition> definitions)
        {
            this._GameId = gameId;
            this._Client = client;
            this._AccountId = client.SteamUser.GetSteamId();
            this._Definitions = definitions.ToList();
            this._Path = ScheduleFiles.PathOf(this._AccountId, gameId);
            this._Mutex = new Mutex(false, ScheduleFiles.ScheduleMutexName(this._AccountId, gameId));

            this.Font = Theme.MakeFont(9f);

            // Explanation, profile row, list, adjustment card, actions, status. The game window's
            // header above already names the game.
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(Theme.S(24), Theme.S(14), Theme.S(24), Theme.S(12)),
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var subtitleLabel = new Label
            {
                Text = "Unlock this game's achievements at the same pace as another player.",
                AutoSize = true,
                Tag = "muted",
                Margin = new Padding(0, 0, 0, Theme.S(14)),
            };

            // "Load player" stays hidden until there is something to load: it slides in from the
            // right (the address field giving up the room) once the field has text. "Find players"
            // always sits at the end of the row.
            var input = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true };
            input.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            input.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));
            this._FindPlayers.Margin = new Padding(Theme.S(10), 0, 0, 0);
            this._FindPlayers.Width = Math.Max(Theme.S(120), this._FindPlayers.GetPreferredSize(Size.Empty).Width);
            this._FindPlayers.Height = this._Profile.Height;
            input.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this._FindPlayers.Width + Theme.S(10)));
            this._Profile.Margin = Padding.Empty;
            this._Load.Margin = Padding.Empty;
            this._Load.Dock = DockStyle.Right;
            this._Load.Width = Math.Max(Theme.S(120), this._Load.GetPreferredSize(Size.Empty).Width);
            var loadHost = new Panel { Margin = Padding.Empty, Height = this._Profile.Height, Dock = DockStyle.Fill };
            loadHost.Controls.Add(this._Load);
            input.Controls.Add(this._Profile, 0, 0);
            input.Controls.Add(loadHost, 1, 0);
            input.Controls.Add(this._FindPlayers, 2, 0);
            int loadSpace = this._Load.Width + Theme.S(10);
            this._LoadReveal = new Motion(this);
            this._LoadReveal.Changed += () =>
            {
                float width = (float)Math.Round(loadSpace * this._LoadReveal.Value);
                if (input.ColumnStyles[1].Width != width)
                {
                    input.ColumnStyles[1].Width = width;
                }
                loadHost.Visible = width > 0;
            };
            this._LoadReveal.Snap(0);
            this._Profile.TextChanged += (sender, e) => this.UpdateLoadButton();
            // Enter in the profile box: Load player, when it could be clicked.
            this._Profile.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true; // no beep
                    if (this._Load.Enabled && string.IsNullOrWhiteSpace(this._Profile.Text) == false)
                    {
                        this.OnLoadPlayer(this._Profile, EventArgs.Empty);
                    }
                }
            };

            // Drawn like the Statistics tab: bold centred headers, names on the left, the rest centred.
            int[] weights = { 44, 26, 30 };
            for (int i = 0; i < ColumnTitles.Length; i++)
            {
                var column = new DataGridViewTextBoxColumn
                {
                    HeaderText = ColumnTitles[i],
                    SortMode = DataGridViewColumnSortMode.NotSortable, // sorted by OnColumnClick
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    FillWeight = weights[i],
                    MinimumWidth = Theme.S(120),
                };
                column.DefaultCellStyle.Alignment = i == 0 ? DataGridViewContentAlignment.MiddleLeft : DataGridViewContentAlignment.MiddleCenter;
                column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
                this._List.Columns.Add(column);
            }
            // The space above the list belongs to the header, so the titles sit midway between the
            // address field and the divider under them.
            this._List.ColumnHeadersHeight = Theme.S(44) + Theme.S(14);
            // Room for the icon drawn before each name.
            this._List.Columns[0].DefaultCellStyle.Padding = new Padding(Theme.S(12) + ListIconSize + Theme.S(12), 0, Theme.S(12), 0);
            this._List.CellPainting += this.OnPaintIcon;
            this._List.Margin = new Padding(0, 0, 0, Theme.S(12));

            // The actions sit in their own card, centred under the Wait adjustment card.
            var actions = new CardPanel
            {
                Anchor = AnchorStyles.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(Theme.S(12)),
                Margin = new Padding(0, Theme.S(10), 0, 0),
            };
            var actionRow = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = Padding.Empty,
                // Padding only applies to docked children, so place the row inside it ourselves.
                Location = new Point(actions.Padding.Left, actions.Padding.Top),
            };
            this._ActionButtons = new[]
            {
                this._Start, this._RunNow, this._RunAlongside, this._Unqueue, this._SavePaused, this._Pause,
                this._New, this._CancelNew, this._ResetEdits, this._Delete,
            };
            actionRow.Controls.AddRange(this._ActionButtons);
            this._Tips.SetToolTip(this._RunNow, "Run it now in the queue's place; the queue's schedule goes back to number 1, where it left off");
            this._Tips.SetToolTip(this._RunAlongside, "Take it out of the queue and run it next to the queue");
            this._Tips.SetToolTip(this._Unqueue, "Take it out of the queue; it stays paused until you choose Start / resume");
            this._Tips.SetToolTip(this._New, "Load another player; this schedule stays until you start or save the new one");
            this._Tips.SetToolTip(this._CancelNew, "Keep the saved schedule");
            actions.Controls.Add(actionRow);

            // The options rest behind a "Wait adjustment" button centred under the list, which
            // grows open into a card (and closes again once the pointer leaves it).
            var cardLayout = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = Padding.Empty,
            };
            var speedRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.None, Margin = new Padding(0, Theme.S(4), 0, 0) };
            this._Settings.Margin = Padding.Empty;
            cardLayout.Controls.Add(this._Settings);
            cardLayout.Controls.Add(speedRow);
            this._Summary.Anchor = AnchorStyles.None;
            this._Summary.TextAlign = ContentAlignment.MiddleCenter;
            this._Summary.MaximumSize = new Size(Theme.S(640), 0);
            this._Summary.Margin = new Padding(0, Theme.S(8), 0, 0);
            cardLayout.Controls.Add(this._Summary);
            var card = new ExpanderCard("Wait adjustment", cardLayout)
            {
                Anchor = AnchorStyles.Top,
                Margin = Padding.Empty,
            };

            layout.Controls.Add(subtitleLabel, 0, 0);
            layout.Controls.Add(input, 0, 1);
            // Labels and the checkbox line up with the middle of the number fields.
            var labelMargin = new Padding(Theme.S(4), Theme.S(8), Theme.S(4), 0);
            this._Settings.Controls.AddRange(new Control[]
            {
                this._BreakEnabled,
                this._ThresholdHours,
                new Label { Text = "hours as a break of", AutoSize = true, Margin = labelMargin },
                this._BreakMinutes,
                new Label { Text = "minutes.", AutoSize = true, Margin = labelMargin },
            });
            speedRow.Controls.AddRange(new Control[]
            {
                new Label { Text = "Speed up other waits  ×", AutoSize = true, Margin = labelMargin },
                this._Speed,
            });
            this._BreakEnabled.Margin = new Padding(0, Theme.S(4), Theme.S(4), 0);
            foreach (var box in new[] { this._ThresholdHours, this._BreakMinutes, this._Speed })
            {
                box.Margin = new Padding(Theme.S(4), 0, Theme.S(4), 0);
            }
            layout.Controls.Add(this._List, 0, 2);
            layout.Controls.Add(card, 0, 3);
            layout.Controls.Add(actions, 0, 4);
            // The status line sits in a small box centred under the actions: just tall enough for
            // its text, with the same space above and below it.
            var statusBox = new CardPanel
            {
                Anchor = AnchorStyles.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(Theme.S(16), Theme.S(7), Theme.S(16), Theme.S(7)),
                Margin = new Padding(0, Theme.S(12), 0, 0), // matches the window's bottom padding
            };
            this._Status.MaximumSize = new Size(Theme.S(860), 0);
            this._Status.Anchor = AnchorStyles.None;
            // The status line, and under it the progress of a saved schedule.
            var statusStack = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = Padding.Empty,
                // Padding only applies to docked children, so place the stack inside it ourselves.
                Location = new Point(statusBox.Padding.Left, statusBox.Padding.Top),
            };
            statusStack.Controls.Add(this._Status, 0, 0);
            statusStack.Controls.Add(this._Progress, 0, 1);
            statusBox.Controls.Add(statusStack);
            layout.Controls.Add(statusBox, 0, 5);
            this.Controls.Add(layout);

            this._BreakEnabled.CheckedChanged += this.OnSettingsChanged;
            this._ThresholdHours.ValueChanged += this.OnSettingsChanged;
            this._BreakMinutes.ValueChanged += this.OnSettingsChanged;
            this._Speed.ValueChanged += this.OnSettingsChanged;

            this._Load.Click += this.OnLoadPlayer;
            this._FindPlayers.Click += this.OnFindPlayers;
            this._Start.Click += this.OnStart;
            this._SavePaused.Click += this.OnSavePaused;
            this._Pause.Click += this.OnPause;
            this._Delete.Click += this.OnDelete;
            this._ResetEdits.Click += this.OnResetEdits;
            this._RunNow.Click += (sender, e) => this.OnRunFromQueue(alongside: false);
            this._RunAlongside.Click += (sender, e) => this.OnRunFromQueue(alongside: true);
            this._Unqueue.Click += this.OnUnqueue;
            this._New.Click += this.OnNewSchedule;
            this._CancelNew.Click += (sender, e) => this.KeepSaved("Kept the saved schedule.");
            this._List.CellDoubleClick += (sender, e) =>
            {
                if (e.RowIndex >= 0)
                {
                    this.OnEditWait(this._List.Rows[e.RowIndex]);
                }
            };
            this._List.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter && this._List.CurrentRow != null)
                {
                    this.OnEditWait(this._List.CurrentRow);
                    e.Handled = true;
                }
            };
            this._List.ColumnHeaderMouseClick += this.OnColumnClick;
            this._Timer.Tick += this.OnTick;
            this._Status.Text = "Enter a Steam or Steam Hunters profile URL.";
            this.UpdateButtons();

            // Colours come from the game window's theme, which styles this tab with the rest.
            EventHandler recolor = (sender, e) =>
            {
                this.RefreshList();
                this._Progress.Invalidate();
            };
            Theme.Changed += recolor;
            this.Disposed += (sender, e) =>
            {
                Theme.Changed -= recolor;
                this._Tips.Dispose();
                this._LoadReveal.Dispose();
                foreach (var icon in this._Icons.Values)
                {
                    icon.Dispose();
                }
                this._Icons.Clear();
            };
        }

        public static bool HasAutoResumeSchedule(ulong accountId, long gameId)
        {
            try
            {
                return ScheduleFiles.Load(ScheduleFiles.PathOf(accountId, gameId))?.ShouldAutoResume() == true;
            }
            catch (Exception ex) when (ScheduleFiles.IsFileProblem(ex))
            {
                return false;
            }
        }

        // Takes the per-account/game lock and loads any saved schedule. Returns false when the
        // schedule is open elsewhere or the saved file is unusable; the dialog must then be disposed.
        // Takes this account and game's schedule lock and loads its saved schedule, if any.
        // Returns null when ready, or why the schedule can't be opened here.
        public string Initialize()
        {
            try
            {
                // The Schedules window takes the lock for a moment while it edits a schedule.
                this._HasLock = this._Mutex.WaitOne(TimeSpan.FromSeconds(2));
            }
            catch (AbandonedMutexException)
            {
                this._HasLock = true;
            }

            if (!this._HasLock)
            {
                return "This game's schedule is already open in another SAM window.";
            }

            try
            {
                this._Schedule = ScheduleFiles.Load(this._Path);
                if (this._Schedule != null)
                {
                    this.ValidateSchedule();
                    this._Persisted = true;
                    this.LoadSettingsFromSchedule();
                    string source = ScheduleSource.Describe(this._Schedule.SourceName, this._Schedule.SourceId);
                    int queued = ScheduleControl.ReadQueue(this._AccountId).PositionOf(this._GameId);
                    this._QueuePosition = queued;
                    this._Status.Text = queued > 0
                        ? $"Saved schedule loaded. Source: {source}. Queued: number {queued}; it starts when the schedules ahead of it finish."
                        : this._Schedule.ShouldAutoResume()
                            ? $"Saved schedule loaded. Source: {source}."
                            : $"Saved schedule loaded paused. Source: {source}. Review it before resuming.";
                    this.RefreshList();
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is XmlException)
            {
                this._Schedule = null;
                this._Mutex.ReleaseMutex();
                this._HasLock = false;
                return "The saved schedule couldn't be loaded: " + ex.Message;
            }

            this._Timer.Start();
            this.UpdateButtons();
            return null;
        }

        // Continues a schedule that was running when the game window or SAM was last closed, without
        // asking again (the user already confirmed it when they started it).
        public bool ResumeAutomatically()
        {
            if (this._Running || this._NeedsRestart || this._Schedule?.ShouldAutoResume() != true)
            {
                return false;
            }

            this.StartRunning();
            if (this._Running)
            {
                this._Status.Text = "Schedule resumed automatically.";
            }
            return this._Running;
        }

        private void ValidateSchedule()
        {
            var eligibleIds = new HashSet<string>(
                this._Definitions.Where(def => (def.Permission & 3) == 0 && def.CanUnlock).Select(def => def.Id),
                StringComparer.Ordinal);
            if (this._Schedule == null || this._Schedule.GameId != this._GameId ||
                this._Schedule.AccountId != this._AccountId || this._Schedule.Items == null ||
                !IsSteamId(this._Schedule.SourceId) || this._Schedule.SourceId == this._AccountId ||
                this._Schedule.Items.Count == 0 || this._Schedule.Position < 0 || !this._Schedule.HasValidSettings() || !this._Schedule.HasValidOverrides() ||
                this._Schedule.Position > this._Schedule.Items.Count || this._Schedule.ElapsedTicks < 0 ||
                this._Schedule.Items.Any(item => item == null || string.IsNullOrEmpty(item.Id) || item.WaitTicks < 0 ||
                    !eligibleIds.Contains(item.Id)) ||
                this._Schedule.Items.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != this._Schedule.Items.Count ||
                !ScheduleTiming.HasValidTiming(this._Schedule.Items))
            {
                throw new InvalidOperationException("The schedule is invalid or no longer matches this game.");
            }
        }

        private static bool IsSteamId(ulong id) => (id >> 32) == 0x01100001 && (uint)id != 0;

        // The player's 64-bit Steam ID and, if Steam Community gives it, their profile name.
        private static async Task<(ulong Id, string Name)> ResolveProfile(string text)
        {
            if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo) ||
                !(uri.Host.Equals("steamcommunity.com", StringComparison.OrdinalIgnoreCase) ||
                  uri.Host.Equals("steamhunters.com", StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("Enter an HTTPS Steam Community or Steam Hunters profile URL.");
            }
            var parts = uri.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !(parts[0].Equals("id", StringComparison.OrdinalIgnoreCase) ||
                                      parts[0].Equals("profiles", StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("The URL must contain /id/ or /profiles/ followed by a player identifier.");
            }
            string identifier = Uri.UnescapeDataString(parts[1]);
            if (ulong.TryParse(identifier, NumberStyles.None, CultureInfo.InvariantCulture, out ulong numericId))
            {
                if (!IsSteamId(numericId))
                {
                    throw new ArgumentException("The profile does not contain a valid 64-bit Steam ID.");
                }
                return (numericId, await TryGetProfileName(numericId));
            }
            if (!parts[0].Equals("id", StringComparison.OrdinalIgnoreCase) ||
                identifier.Length == 0 || identifier.Any(c => !char.IsLetterOrDigit(c) && c != '_' && c != '-'))
            {
                throw new ArgumentException("The profile identifier is invalid.");
            }

            var document = await LoadProfileXml(
                new Uri("https://steamcommunity.com/id/" + Uri.EscapeDataString(identifier) + "/?xml=1"));
            string value = document.DocumentElement?.SelectSingleNode("steamID64")?.InnerText;
            if (!ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out numericId) || !IsSteamId(numericId))
            {
                throw new InvalidOperationException("Steam could not resolve this profile. Use its Steam Community profile URL instead.");
            }
            return (numericId, ScheduleSource.CleanName(document.DocumentElement?.SelectSingleNode("steamID")?.InnerText));
        }

        private static async Task<XmlDocument> LoadProfileXml(Uri uri)
        {
            string xml = await Http.Client.GetStringAsync(uri);
            using var reader = XmlReader.Create(new StringReader(xml),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var document = new XmlDocument { XmlResolver = null };
            document.Load(reader);
            return document;
        }

        // The profile name for a numeric profile URL. Only for display, so any failure just
        // leaves the name out.
        private static async Task<string> TryGetProfileName(ulong steamId)
        {
            try
            {
                var document = await LoadProfileXml(new Uri(
                    "https://steamcommunity.com/profiles/" + steamId.ToString(CultureInfo.InvariantCulture) + "/?xml=1"));
                return ScheduleSource.CleanName(document.DocumentElement?.SelectSingleNode("steamID")?.InnerText);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is XmlException)
            {
                return null;
            }
        }

        private async void OnLoadPlayer(object sender, EventArgs e)
        {
            this._Resolving = true;
            this.UpdateButtons();
            try
            {
                this._Status.Text = "Resolving player...";
                var (id, name) = await ResolveProfile(this._Profile.Text);
                if (this.IsDisposed || this.Disposing)
                {
                    return;
                }
                if (id == this._AccountId)
                {
                    throw new ArgumentException("Choose another player's profile.");
                }
                this._RequestedUser = id;
                this._RequestedName = name;
                this._RequestDeadline = DateTime.UtcNow.AddSeconds(30);
                if (this._Client.SteamUserStats.RequestUserStats(id) == API.CallHandle.Invalid)
                {
                    this._RequestedUser = 0;
                    throw new InvalidOperationException("Steam rejected the request for this player's statistics.");
                }
                this._Status.Text = $"Requesting achievements for {ScheduleSource.Describe(name, id)}...";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is HttpRequestException || ex is TaskCanceledException ||
                                       ex is XmlException || ex is InvalidOperationException)
            {
                if (!this.IsDisposed && !this.Disposing)
                {
                    this._Status.Text = "Could not load the player.";
                    this.ShowMessage(ex.Message, "Schedule error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                this._Resolving = false;
                if (!this.IsDisposed && !this.Disposing)
                {
                    this.UpdateButtons();
                }
            }
        }

        public void OnUserStatsReceived(UserStatsReceived result)
        {
            if (this._RequestedUser == 0 || result.SteamIdUser != this._RequestedUser || result.GameId != (ulong)this._GameId)
            {
                return;
            }
            ulong source = this._RequestedUser;
            string sourceName = this._RequestedName;
            this._RequestedUser = 0;
            this._RequestedName = null;
            if (result.Result != 1)
            {
                this._Status.Text = "Steam could not retrieve the player's achievements.";
                this.ShowMessage($"Steam returned error {result.Result}. Check the player's privacy settings and game access.",
                    "Schedule error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                this.UpdateButtons();
                return;
            }

            var items = new List<ScheduledAchievement>();
            int noTime = 0;
            int protectedCount = 0;
            int alreadyUnlocked = 0;
            int unavailable = 0;
            this._Excluded.Clear();
            foreach (var def in this._Definitions.Where(def => !string.IsNullOrEmpty(def.Id)))
            {
                if (!this._Client.SteamUserStats.GetUserAchievementAndUnlockTime(source, def.Id, out bool unlocked, out uint time) ||
                    !this._Client.SteamUserStats.GetAchievement(def.Id, out bool ownUnlocked))
                {
                    this._Status.Text = "Failed to read an achievement; no schedule was created.";
                    this.ShowMessage($"Steam could not read achievement {def.Id}.", "Schedule error",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    this.UpdateButtons();
                    return;
                }
                if (!unlocked) continue;
                if (ownUnlocked) { alreadyUnlocked++; this._Excluded.Add((def.Id, $"Already unlocked: {def.Name ?? def.Id}")); continue; }
                if ((def.Permission & 3) != 0) { protectedCount++; this._Excluded.Add((def.Id, $"Protected: {def.Name ?? def.Id}")); continue; }
                if (!def.CanUnlock) { unavailable++; this._Excluded.Add((def.Id, $"DLC not owned or archived: {def.Name ?? def.Id}")); continue; }
                if (time == 0) { noTime++; this._Excluded.Add((def.Id, $"Missing unlock time: {def.Name ?? def.Id}")); continue; }
                items.Add(new ScheduledAchievement { Id = def.Id, Name = def.Name ?? def.Id, SourceTime = time });
            }

            items = ScheduleTiming.Order(items);
            this._Schedule = items.Count == 0 ? null : new AchievementSchedule
            {
                GameId = this._GameId, AccountId = this._AccountId, SourceId = source, SourceName = sourceName, Items = items,
            };
            if (this._Schedule != null)
            {
                this.ClampBreak();
                this.ApplySettingsTo(this._Schedule);
            }
            this._Status.Text = $"Source: {ScheduleSource.Describe(sourceName, source)}. Eligible: {items.Count}; already unlocked: {alreadyUnlocked}; missing time: {noTime}; protected: {protectedCount}" +
                (unavailable > 0 ? $"; DLC not owned or archived: {unavailable}." : ".");
            this.RefreshList();
            this.UpdateButtons();
        }

        // Steam has no list of the players who completed a game, so this opens Steam Hunters' list
        // in the browser; a player's profile URL from there can be pasted into the field.
        private void OnFindPlayers(object sender, EventArgs e)
        {
            string url = "https://steamhunters.com/apps/" + this._GameId.ToString(CultureInfo.InvariantCulture) + "/users?state=perfect";
            if (Browser.TryOpen(url) == false)
            {
                this._Status.Text = "Could not open the browser. Players who completed this game: " + url;
            }
        }

        #region icons and the Load player button
        private void UpdateLoadButton() =>
            this._LoadReveal.To(string.IsNullOrWhiteSpace(this._Profile.Text) ? 0 : 1, 260);

        // Icon key by achievement id, built once (this is looked up for every row painted).
        private Dictionary<string, string> _IconKeys;

        private string IconKeyOf(string id)
        {
            if (id == null)
            {
                return null;
            }
            if (this._IconKeys == null)
            {
                this._IconKeys = new Dictionary<string, string>();
                foreach (var definition in this._Definitions)
                {
                    if (definition.Id != null && this._IconKeys.ContainsKey(definition.Id) == false)
                    {
                        // The colour icon, as in the main window.
                        this._IconKeys[definition.Id] = string.IsNullOrEmpty(definition.IconNormal) == false
                            ? definition.IconNormal
                            : definition.IconLocked;
                    }
                }
            }
            return this._IconKeys.TryGetValue(id, out var key) ? key : null;
        }

        private void RequestIcon(string id)
        {
            string key = this.IconKeyOf(id);
            if (string.IsNullOrEmpty(key) == true || this._IconsRequested.Add(key) == false)
            {
                return;
            }
            this._IconQueue.Enqueue(key);
            this.LoadNextIcons();
        }

        private void LoadNextIcons()
        {
            while (this._IconLoads < 4 && this._IconQueue.Count > 0)
            {
                this._IconLoads++;
                this.LoadIcon(this._IconQueue.Dequeue());
            }
        }

        private async void LoadIcon(string key)
        {
            Bitmap scaled = null;
            try
            {
                long gameId = this._GameId;
                int size = ListIconSize;
                scaled = await Task.Run(async () =>
                {
                    using (var source = await IconCache.LoadAsync(gameId, key, new Size(64, 64)).ConfigureAwait(false))
                    {
                        if (source == null)
                        {
                            return null;
                        }
                        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        using (var g = Graphics.FromImage(bitmap))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                            g.DrawImage(source, new Rectangle(0, 0, size, size));
                        }
                        return bitmap;
                    }
                });
            }
            catch (Exception)
            {
                scaled = null; // leave the placeholder
            }
            finally
            {
                this._IconLoads--;
            }

            if (this.IsDisposed == true || this.Disposing == true)
            {
                scaled?.Dispose();
                return;
            }
            if (scaled != null)
            {
                this._Icons[key] = scaled;
                this._List.InvalidateColumn(0);
            }
            this.LoadNextIcons();
        }

        private static readonly System.Drawing.Imaging.ImageAttributes FadedIcon = CreateFade(0.45f);

        private static System.Drawing.Imaging.ImageAttributes CreateFade(float opacity)
        {
            var attributes = new System.Drawing.Imaging.ImageAttributes();
            attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = opacity });
            return attributes;
        }

        // The icon before each name (faded on done and skipped rows), with rounded corners; a soft
        // placeholder until it has loaded. The name is drawn after this, inside the cell padding.
        private void OnPaintIcon(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 0 || this._List.Rows[e.RowIndex].Tag is not ScheduleRowKey key)
            {
                return;
            }
            int size = ListIconSize;
            var box = new Rectangle(e.CellBounds.X + Theme.S(12), e.CellBounds.Y + ((e.CellBounds.Height - size) / 2), size, size);
            bool dim = key.IsSkipped || (this._Schedule != null && key.Order < this._Schedule.Position);
            string iconKey = this.IconKeyOf(key.Id);
            var g = e.Graphics;
            var state = g.Save();
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = Draw.RoundRect(box, Theme.S(4)))
            {
                if (iconKey != null && this._Icons.TryGetValue(iconKey, out var icon) == true)
                {
                    g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);
                    if (dim == true)
                    {
                        g.DrawImage(icon, box, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, FadedIcon);
                    }
                    else
                    {
                        g.DrawImageUnscaled(icon, box.X, box.Y);
                    }
                }
                else
                {
                    using (var brush = new SolidBrush(Palette.Mix(this._List.BackgroundColor, Theme.Current.Text, 0.07)))
                    {
                        g.FillPath(brush, path);
                    }
                }
            }
            g.Restore(state);
        }
        #endregion

        private void RefreshList()
        {
            Color muted = Theme.Current.TextMuted;
            DataGridViewRow MakeRow(ScheduleRowKey key, bool dim, params object[] values)
            {
                // From the template, so rows get the grid's row height.
                var row = (DataGridViewRow)this._List.RowTemplate.Clone();
                row.Tag = key;
                this.RequestIcon(key.Id);
                row.CreateCells(this._List, values);
                if (dim == true)
                {
                    row.DefaultCellStyle.ForeColor = muted;
                    row.DefaultCellStyle.SelectionForeColor = muted;
                }
                return row;
            }

            var rows = new List<DataGridViewRow>();
            if (this._Schedule != null)
            {
                for (int i = 0; i < this._Schedule.Items.Count; i++)
                {
                    var entry = this._Schedule.Items[i];
                    bool done = i < this._Schedule.Position;
                    long wait = this._Schedule.EffectiveWaitTicks(i);
                    string waitText = entry.HasOverride
                        ? $"{TimeSpan.FromTicks(wait)} (edited, was {TimeSpan.FromTicks(entry.WaitTicks)})"
                        : wait == entry.WaitTicks
                            ? TimeSpan.FromTicks(wait).ToString()
                            : $"{TimeSpan.FromTicks(wait)} (was {TimeSpan.FromTicks(entry.WaitTicks)})";
                    rows.Add(MakeRow(
                        new ScheduleRowKey { Id = entry.Id, Order = i, Name = entry.Name, SourceTime = entry.SourceTime, WaitTicks = wait },
                        done,
                        (done ? "Done  ·  " : "") + entry.Name,
                        DateTimeOffset.FromUnixTimeSeconds(entry.SourceTime).LocalDateTime.ToString(),
                        waitText));
                }
            }
            int order = rows.Count;
            foreach (var (excludedId, excluded) in this._Excluded)
            {
                rows.Add(MakeRow(
                    new ScheduleRowKey { Id = excludedId, Order = order++, IsSkipped = true, Name = excluded },
                    true,
                    "Skipped  ·  " + excluded, "", ""));
            }

            // Keep the scroll position across refreshes (they happen after every unlock).
            int firstShown = this._List.FirstDisplayedScrollingRowIndex;
            this._List.SuspendLayout();
            try
            {
                this._List.Rows.Clear();
                this._List.Rows.AddRange(rows.ToArray());
                if (this._SortColumn >= 0)
                {
                    this._List.Sort(new RowComparer((ScheduleColumn)this._SortColumn, this._SortDescending));
                }
                if (firstShown > 0 && firstShown < this._List.RowCount)
                {
                    this._List.FirstDisplayedScrollingRowIndex = firstShown;
                }
            }
            finally
            {
                this._List.ResumeLayout();
            }

            this.UpdateSummary();
        }

        private void UpdateSummary()
        {
            if (this._Schedule == null)
            {
                this._Summary.Text = "";
                return;
            }

            var s = this._Schedule.Summarize();
            this._Summary.Text =
                $"Total wait: {TimeSpan.FromTicks(s.TotalTicks)} (unadjusted {TimeSpan.FromTicks(s.OriginalTicks)}). " +
                $"Longest single wait: {TimeSpan.FromTicks(s.LongestTicks)}. " +
                $"Shortened: {s.ShortenedCount}; edited: {s.EditedCount} of {this._Schedule.Items.Count}. " +
                "Double-click a row to edit its wait.";
        }

        private bool CanAdjust => !this._Running && !this._WaitingForStore && !this._NeedsRestart;

        // Double-click a row to edit the wait before that achievement. Only achievements that
        // have not been unlocked yet can be edited, and only while the schedule is not running.
        private void OnEditWait(DataGridViewRow row)
        {
            if (this._Schedule == null || row?.Tag is not ScheduleRowKey key || key.IsSkipped)
            {
                return;
            }

            int index = key.Order;
            if (index < this._Schedule.Position)
            {
                this.ShowMessage("This achievement has already been unlocked.", "Schedule",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!this.CanAdjust)
            {
                this.ShowMessage("Pause the schedule before editing a wait.", "Schedule",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var entry = this._Schedule.Items[index];
            long minimum = index == 0 ? 0 : AchievementSchedule.MinEditedWaitTicks;
            long alreadyWaited = index == this._Schedule.Position ? this._Schedule.ElapsedTicks : 0;
            using (var dialog = new ScheduleWaitDialog(entry.Name, this._Schedule.EffectiveWaitTicks(index),
                entry.WaitTicks, minimum, alreadyWaited, entry.HasOverride))
            {
                if (dialog.ShowDialog(this.FindForm()) != DialogResult.OK)
                {
                    return;
                }

                entry.HasOverride = !dialog.ResetRequested;
                entry.OverrideWaitTicks = dialog.ResetRequested ? 0 : dialog.ResultTicks;
            }

            this.RefreshList();
            if (this.ShowsSaved)
            {
                this.Save();
            }
            this.UpdateButtons();
        }

        private void OnResetEdits(object sender, EventArgs e)
        {
            if (this._Schedule == null || !this.CanAdjust || !this._Schedule.HasAnyOverride() ||
                this.ShowMessage("Reset every edited wait back to the automatic value?", "Reset edited waits",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            foreach (var item in this._Schedule.Items)
            {
                item.HasOverride = false;
                item.OverrideWaitTicks = 0;
            }
            this.RefreshList();
            if (this.ShowsSaved)
            {
                this.Save();
            }
            this.UpdateButtons();
        }

        // A break longer than the threshold would make no sense; pull it back to the threshold.
        private void ClampBreak()
        {
            if (this._BreakEnabled.Checked)
            {
                decimal limit = Math.Min(this._BreakMinutes.Maximum, Math.Round(this._ThresholdHours.Value * 60m));
                if (this._BreakMinutes.Value > limit)
                {
                    this._LoadingSettings = true;
                    this._BreakMinutes.Value = limit;
                    this._LoadingSettings = false;
                }
            }
        }

        private void ApplySettingsTo(AchievementSchedule schedule)
        {
            schedule.BreakThresholdTicks = this._BreakEnabled.Checked
                ? TimeSpan.FromHours((double)this._ThresholdHours.Value).Ticks
                : 0;
            schedule.BreakTicks = TimeSpan.FromMinutes((double)this._BreakMinutes.Value).Ticks;
            if (schedule.BreakThresholdTicks > 0 && schedule.BreakTicks > schedule.BreakThresholdTicks)
            {
                schedule.BreakTicks = schedule.BreakThresholdTicks;
            }
            schedule.SpeedFactor = (double)this._Speed.Value;
        }

        private static decimal Clamp(decimal value, NumberBox box) =>
            Math.Max(box.Minimum, Math.Min(box.Maximum, value));

        private void LoadSettingsFromSchedule()
        {
            this._LoadingSettings = true;
            try
            {
                bool enabled = this._Schedule.BreakThresholdTicks > 0;
                this._BreakEnabled.Checked = enabled;
                if (enabled)
                {
                    this._ThresholdHours.Value = Clamp(Math.Round((decimal)TimeSpan.FromTicks(this._Schedule.BreakThresholdTicks).TotalHours, 1), this._ThresholdHours);
                    this._BreakMinutes.Value = Clamp(Math.Round((decimal)TimeSpan.FromTicks(this._Schedule.BreakTicks).TotalMinutes), this._BreakMinutes);
                }
                this._Speed.Value = Clamp(Math.Round((decimal)this._Schedule.SpeedFactor, 1), this._Speed);
            }
            finally
            {
                this._LoadingSettings = false;
            }
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            if (this._LoadingSettings)
            {
                return;
            }

            this.ClampBreak();
            if (this._Schedule != null)
            {
                this.ApplySettingsTo(this._Schedule);
                this.RefreshList();
                if (this.ShowsSaved)
                {
                    this.Save();
                }
            }
            this.UpdateButtons();
        }

        // Click a header to sort by it; click it again to reverse. Skipped rows stay at the bottom.
        private void OnColumnClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0)
            {
                return;
            }
            if (e.ColumnIndex == this._SortColumn)
            {
                this._SortDescending = !this._SortDescending;
            }
            else
            {
                this._SortColumn = e.ColumnIndex;
                this._SortDescending = false;
            }

            for (int i = 0; i < this._List.Columns.Count; i++)
            {
                this._List.Columns[i].HeaderText = i == this._SortColumn
                    ? ColumnTitles[i] + (this._SortDescending ? " ▼" : " ▲")
                    : ColumnTitles[i];
            }

            this._List.Sort(new RowComparer((ScheduleColumn)this._SortColumn, this._SortDescending));
        }

        private sealed class RowComparer : IComparer
        {
            private readonly ScheduleColumn _Column;
            private readonly bool _Descending;

            public RowComparer(ScheduleColumn column, bool descending)
            {
                this._Column = column;
                this._Descending = descending;
            }

            public int Compare(object x, object y) => ScheduleSorting.Compare(
                (ScheduleRowKey)((DataGridViewRow)x).Tag, (ScheduleRowKey)((DataGridViewRow)y).Tag, this._Column, this._Descending);
        }

        private void UpdateButtons()
        {
            bool busy = this._Resolving || this._RequestedUser != 0 || this._WaitingForStore || this._NeedsRestart;
            this._Load.Enabled = !busy && !this._Running && (!this._Persisted || this.Replacing);
            this._Profile.Enabled = this._Load.Enabled;
            this._Start.Enabled = !busy && !this._Running && this._Schedule != null &&
                this._Schedule.Position < this._Schedule.Items.Count;
            // Only a new schedule, not yet saved: Start saves it too, and Pause saves a saved one.
            this._SavePaused.Enabled = !busy && !this._Running && this._Schedule != null && !this.ShowsSaved;
            this._Pause.Enabled = this._Running && !this._WaitingForStore;
            this._Delete.Enabled = !busy && !this._Running && this._Schedule != null && !this.Replacing;

            // Waiting in the queue: run it now, beside the queue, or take it out.
            bool queued = this.ShowsSaved && !this._Running && this._QueuePosition > 0;
            this._RunNow.Enabled = this._RunAlongside.Enabled = this._Unqueue.Enabled = !busy && !this._Running;
            this._New.Enabled = !busy;
            this._CancelNew.Enabled = !this._Resolving;
            // Worked out here, not read back from Visible, which is false while the tab is hidden.
            bool Shows(ModernButton button) =>
                button == this._Start ? !queued
                : button == this._RunNow || button == this._RunAlongside || button == this._Unqueue ? queued
                : button == this._New ? this.ShowsSaved
                : button != this._CancelNew || this.Replacing;
            // Buttons shown for the first time can come back in another order, so keep it here.
            var row = this._Start.Parent;
            for (int i = 0; row != null && i < this._ActionButtons.Length; i++)
            {
                if (row.Controls.GetChildIndex(this._ActionButtons[i]) != i)
                {
                    row.Controls.SetChildIndex(this._ActionButtons[i], i);
                }
            }
            bool first = true;
            foreach (var button in this._ActionButtons)
            {
                bool shown = Shows(button);
                button.Visible = shown;
                if (shown)
                {
                    button.Margin = new Padding(first ? 0 : Theme.S(8), 0, 0, 0);
                    first = false;
                }
            }

            bool showProgress = this.ShowsSaved && this._Schedule != null;
            this._Progress.Visible = showProgress;
            if (showProgress)
            {
                this._Progress.SetProgress(this._Schedule.Position, this._Schedule.Items.Count);
            }

            // Adjustments can be changed while paused, not while a schedule is running.
            bool canAdjust = this.CanAdjust;
            this._ResetEdits.Enabled = canAdjust && this._Schedule != null && this._Schedule.HasAnyOverride();
            this._BreakEnabled.Enabled = canAdjust;
            this._ThresholdHours.Enabled = canAdjust && this._BreakEnabled.Checked;
            this._BreakMinutes.Enabled = canAdjust && this._BreakEnabled.Checked;
            this._Speed.Enabled = canAdjust;
        }

        // Shows a message box; brings the Schedule tab to the front first so the user can see
        // which schedule the message is about.
        private DialogResult ShowMessage(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (!this._ShutDown)
            {
                this.ShowRequested?.Invoke();
            }
            var owner = this.FindForm();
            return owner != null && owner.Visible
                ? SAM.UI.ThemedMessageBox.Show(owner, text, caption, buttons, icon)
                : SAM.UI.ThemedMessageBox.Show(text, caption, buttons, icon);
        }

        private bool Save()
        {
            try
            {
                ScheduleFiles.Write(this._Path, this._Schedule);
                this._Persisted = true;
                // A new schedule written over the saved one has replaced it.
                this._Saved = null;
                this._SavedExcluded = null;
                this._NeedsSave = false;
                this._NextCheckpointSave = DateTime.UtcNow + CheckpointSaveInterval;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                this._Running = false;
                this._Clock.Stop();
                this._NeedsSave = true;
                this._Status.Text = "Schedule paused: could not save progress.";
                this.ShowMessage("Could not save schedule progress: " + ex.Message, "Schedule error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                this.UpdateButtons();
                return false;
            }
        }

        private void Checkpoint()
        {
            if (this._Clock.IsRunning)
            {
                this._Schedule.ElapsedTicks += this._Clock.Elapsed.Ticks;
                this._Clock.Restart();
            }
        }

        private void OnStart(object sender, EventArgs e)
        {
            if (this.ShowMessage(
                $"Start or resume the schedule for {ScheduleSource.Describe(this._Schedule.SourceName, this._Schedule.SourceId)}? " +
                "Achievements will be unlocked on your account. A new schedule starts with the first eligible achievement immediately. " +
                "It keeps running when this window is closed, and resumes automatically when SAM is reopened, until you pause or delete it. " +
                "Automated unlocks may violate leaderboard rules.",
                "Confirm schedule", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            StartDecision decision;
            try
            {
                decision = ScheduleControl.DecideStart(this._AccountId, this._GameId, this.AskQueueOrAlongside);
            }
            catch (Exception ex) when (ex is TimeoutException || ScheduleFiles.IsFileProblem(ex))
            {
                this.ShowMessage("Could not check the schedule queue: " + ex.Message, "Schedule error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            switch (decision)
            {
                case StartDecision.RunInQueue:
                case StartDecision.RunAlongside:
                    this.StartRunning();
                    break;
                case StartDecision.Queued:
                    this.ShowQueued();
                    break;
            }
        }

        // QueueMode.Ask: another schedule is running, so the user chooses.
        private StartChoice AskQueueOrAlongside()
        {
            var result = this.FindForm() is { Visible: true } owner
                ? SAM.UI.ThemedMessageBox.Show(owner,
                    "Another schedule is running. Queue this one to start when the schedules ahead of it finish, or run it alongside now?",
                    "Start schedule",
                    new[] { ("Queue it", DialogResult.Yes), ("Run alongside", DialogResult.No), ("Cancel", DialogResult.Cancel) },
                    DialogResult.Cancel, MessageBoxIcon.Question)
                : DialogResult.Cancel;
            return result switch
            {
                DialogResult.Yes => StartChoice.Queue,
                DialogResult.No => StartChoice.RunAlongside,
                _ => StartChoice.Cancel,
            };
        }

        // Saved paused, so the queue can start it later.
        private void ShowQueued()
        {
            this._Schedule.Active = false;
            if (!this.Save())
            {
                return;
            }
            int position = ScheduleControl.ReadQueue(this._AccountId).PositionOf(this._GameId);
            this._QueuePosition = position;
            this._Status.Text = position > 0
                ? QueuedStatus(position)
                : "Queued. It starts when the schedules ahead of it finish.";
            this.UpdateButtons();
        }

        // Run now / Run alongside on a queued schedule: it starts here straight away. The queue
        // also asks this window to start it, which does nothing once it is running.
        private void OnRunFromQueue(bool alongside)
        {
            if (this._Schedule == null || this._Running || !this.ShowsSaved ||
                this.TryChangeQueue(alongside
                    ? () => ScheduleControl.RunAlongside(this._AccountId, this._GameId)
                    : () => ScheduleControl.RunNow(this._AccountId, this._GameId)) == false)
            {
                return;
            }
            this._QueuePosition = 0;
            this.StartRunning();
        }

        private void OnUnqueue(object sender, EventArgs e)
        {
            if (this.TryChangeQueue(() => ScheduleControl.UpdateQueue(this._AccountId, queue => queue.Queued.Remove(this._GameId))) == false)
            {
                return;
            }
            this._QueuePosition = 0;
            this._Status.Text = "Out of the queue. It stays paused until you choose Start / resume.";
            this.UpdateButtons();
        }

        // False, after telling the user, when the queue file couldn't be changed.
        private bool TryChangeQueue(Action change)
        {
            try
            {
                change();
                return true;
            }
            catch (Exception ex) when (ex is TimeoutException || ScheduleFiles.IsFileProblem(ex))
            {
                this.ShowMessage("Could not change the schedule queue: " + ex.Message, "Schedule error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private static string QueuedStatus(int position) =>
            $"Queued: number {position}. It starts when the schedules ahead of it finish, or choose Run now.";

        // The queue can change from other windows (the Schedules window, another game finishing),
        // so a paused saved schedule checks its place now and then.
        private void CheckQueuePosition()
        {
            if (this._Running || !this.ShowsSaved || DateTime.UtcNow < this._NextQueueCheck)
            {
                return;
            }
            this._NextQueueCheck = DateTime.UtcNow.AddSeconds(2);
            int position = ScheduleControl.ReadQueue(this._AccountId).PositionOf(this._GameId);
            if (position != this._QueuePosition)
            {
                this._QueuePosition = position;
                if (position > 0)
                {
                    this._Status.Text = QueuedStatus(position);
                }
                this.UpdateButtons();
            }
        }

        // New schedule: the form opens again for another player, and the saved schedule stays on
        // disk (and in its place in the queue) until the new one is started or saved paused.
        private void OnNewSchedule(object sender, EventArgs e)
        {
            if (this._Schedule == null || this.Replacing || this._WaitingForStore)
            {
                return;
            }
            if (this._Running)
            {
                this.OnPause(this, EventArgs.Empty);
                if (this._Running)
                {
                    return;
                }
            }
            this._Saved = this._Schedule;
            this._SavedExcluded = this._Excluded.ToList();
            this._Schedule = null;
            this._Excluded.Clear();
            this._Status.Text = "Enter another player's profile URL. The saved schedule stays until you start or save the new one.";
            this.RefreshList();
            this.UpdateButtons();
            this._Profile.Focus();
        }

        // Back to the saved schedule, dropping a new one that wasn't saved (status: null keeps
        // the status line as it is).
        private void KeepSaved(string status)
        {
            if (!this.Replacing)
            {
                return;
            }
            this._RequestedUser = 0; // a player still loading is ignored
            this._RequestedName = null;
            this._Schedule = this._Saved;
            this._Excluded.Clear();
            this._Excluded.AddRange(this._SavedExcluded);
            this._Saved = null;
            this._SavedExcluded = null;
            this.LoadSettingsFromSchedule();
            if (status != null)
            {
                this._Status.Text = status;
            }
            this.RefreshList();
            this.UpdateButtons();
        }

        // A request from the Schedules window (or another game window moving the queue on).
        public void RunCommand(string command)
        {
            // Commands are about the saved schedule, not a new one still being made.
            this.KeepSaved(null);
            switch (command)
            {
                case ScheduleControl.StartCommand:
                    if (this._Schedule != null && !this._Running && !this._WaitingForStore && !this._NeedsRestart &&
                        this._Schedule.Position < this._Schedule.Items.Count)
                    {
                        this.StartRunning();
                    }
                    break;
                case ScheduleControl.PauseCommand:
                    if (this._Running)
                    {
                        this.OnPause(this, EventArgs.Empty);
                    }
                    else if (this._Schedule != null && this._Schedule.Active && this._Persisted)
                    {
                        this._Schedule.Active = false;
                        this.Save();
                        this.UpdateButtons();
                    }
                    break;
                case ScheduleControl.DeleteCommand:
                    if (this._Schedule != null && !this._WaitingForStore)
                    {
                        this._Running = false;
                        this._Clock.Stop();
                        this.DeleteNow();
                    }
                    break;
            }
        }

        private void StartRunning()
        {
            this._Schedule.Active = true;
            if (!this.Save())
            {
                this._Schedule.Active = false;
                return;
            }
            this._Running = true;
            this._Clock.Restart();
            this.UpdateButtons();
            this.OnTick(this, EventArgs.Empty);
        }

        // Keeps a new schedule without starting it: it is saved paused, so it neither runs now
        // nor resumes when SAM starts, and Start / resume runs it later.
        private void OnSavePaused(object sender, EventArgs e)
        {
            if (this._Schedule == null || this._Running || this._Persisted)
            {
                return;
            }
            this._Schedule.Active = false;
            if (this.Save())
            {
                this._Status.Text = "Schedule saved paused. Choose Start / resume to run it.";
            }
            this.UpdateButtons();
        }

        private void OnPause(object sender, EventArgs e)
        {
            this.Checkpoint();
            this._Clock.Stop();
            this._Running = false;
            this._Schedule.Active = false;
            if (this.Save())
            {
                this._Status.Text = ScheduleControl.ReadQueue(this._AccountId).Running == this._GameId
                    ? "Schedule paused. It will not resume automatically, and the queued schedules wait until it does."
                    : "Schedule paused. It will not resume automatically.";
            }
            this.UpdateButtons();
        }

        private void OnTick(object sender, EventArgs e)
        {
            this.CheckQueuePosition();
            if (this._RequestedUser != 0 && DateTime.UtcNow >= this._RequestDeadline)
            {
                this._RequestedUser = 0;
                this._Status.Text = "The Steam request timed out.";
                this.UpdateButtons();
                this.ShowMessage("Steam did not return the player's statistics within 30 seconds.", "Schedule error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            if (this._WaitingForStore && !this._StoreTimeoutReported && DateTime.UtcNow >= this._StoreDeadline)
            {
                this._StoreTimeoutReported = true;
                this._Status.Text = "Steam has not confirmed the unlock. Waiting for its response.";
                this.ShowMessage("Steam has not confirmed the unlock. Keep waiting, or close and restart SAM; the schedule re-checks the achievement when it resumes.",
                    "Schedule warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            if (!this._Running || this._WaitingForStore) return;

            this.Checkpoint();
            // Progress is tracked in memory every tick; persisting it is only needed for crash
            // recovery, so throttle the (fsync'd) write instead of hitting the disk every second.
            // State transitions (start, pause, advance, close) still save immediately.
            if (DateTime.UtcNow >= this._NextCheckpointSave)
            {
                if (!this.Save()) return;
            }
            var entry = this._Schedule.Items[this._Schedule.Position];
            long remaining = Math.Max(0, this._Schedule.EffectiveWaitTicks(this._Schedule.Position) - this._Schedule.ElapsedTicks);
            this._Status.Text = $"Next: {entry.Name}; remaining: {TimeSpan.FromTicks(remaining)}.";
            if (remaining > 0) return;

            if (!this._Client.SteamUserStats.GetAchievement(entry.Id, out bool unlocked))
            {
                this.Fail("Steam could not read the current achievement state.");
                return;
            }
            if (unlocked)
            {
                this.Advance();
                return;
            }
            if (!this._Client.SteamUserStats.SetAchievement(entry.Id, true))
            {
                this.Fail("Steam could not unlock " + entry.Id + ".");
                return;
            }
            this._Clock.Stop();
            this._WaitingForStore = true;
            this._StoreDeadline = DateTime.UtcNow.AddSeconds(60);
            this._StoreTimeoutReported = false;
            this.UpdateButtons();
            if (!this._Client.SteamUserStats.StoreStats())
            {
                this._WaitingForStore = false;
                this._NeedsRestart = true;
                this.Fail("Steam could not submit the achievement. Steam may retry pending changes later. Restart this game window and verify the achievement before resuming.");
            }
            else
            {
                this._Status.Text = "Waiting for Steam to confirm the unlock...";
            }
        }

        public void OnUserStatsStored(UserStatsStored result)
        {
            if (!this._WaitingForStore || result.GameId != (ulong)this._GameId) return;
            this._WaitingForStore = false;
            if (result.Result != 1)
            {
                this._NeedsRestart = true;
                this.Fail($"Steam rejected the achievement update (error {result.Result}). Steam may retry pending changes later. Restart this game window and verify the achievement before resuming.");
                return;
            }
            this.Advance();
        }

        private void Advance()
        {
            string unlockedId = this._Schedule.Items[this._Schedule.Position].Id;
            this._Schedule.Position++;
            this._Schedule.ElapsedTicks = 0;
            this._Clock.Reset();
            bool completed = this._Schedule.Position == this._Schedule.Items.Count;
            if (completed)
            {
                this._Schedule.Active = false;
            }
            if (!this.Save()) return;
            this.RefreshList();
            this.AchievementUnlocked?.Invoke(unlockedId);
            if (completed)
            {
                this._Running = false;
                this._Status.Text = "Schedule completed.";
                this.MoveQueueOn();
            }
            else
            {
                this._Clock.Start();
            }
            this.UpdateButtons();
        }

        // Steam errors stop the schedule and clear Active, so it is not retried automatically on
        // the next launch; the user reviews it and resumes manually.
        private void Fail(string message)
        {
            this._Running = false;
            this._Clock.Stop();
            this._Schedule.Active = false;
            this._NeedsSave = true;
            this._Status.Text = "Schedule paused due to a Steam error.";
            this.UpdateButtons();
            this.ShowMessage(message, "Schedule error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            this.Save();
        }

        private void OnDelete(object sender, EventArgs e)
        {
            if (this.ShowMessage("Delete this schedule? Already unlocked achievements will not be changed.",
                "Delete schedule", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            this.DeleteNow();
        }

        private void DeleteNow()
        {
            try
            {
                if (this._Persisted) File.Delete(this._Path);
                this._Schedule = null;
                this._Excluded.Clear();
                this._Persisted = false;
                this._Status.Text = "Schedule deleted.";
                this.RefreshList();
                this.UpdateButtons();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                this.ShowMessage("Could not delete the schedule: " + ex.Message, "Schedule error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            this.MoveQueueOn();
        }

        // This schedule is finished with (completed or deleted): the next queued one starts.
        private void MoveQueueOn()
        {
            try
            {
                ScheduleControl.Finished(this._AccountId, this._GameId);
            }
            catch (Exception ex) when (ex is TimeoutException || ScheduleFiles.IsFileProblem(ex))
            {
                this._Status.Text += " The next queued schedule could not be started: " + ex.Message;
            }
        }

        // Saves progress and releases the lock. The Active flag is left as it is, so a running
        // schedule resumes automatically next time. Returns false if the user cancelled.
        // Safe to call more than once.
        public bool Shutdown(bool interactive)
        {
            if (this._ShutDown)
            {
                return true;
            }

            // A new schedule that wasn't saved is dropped; the saved one is what gets saved.
            this.KeepSaved(null);

            if (interactive && this._WaitingForStore &&
                this.ShowMessage("Steam has not confirmed the pending unlock. Close anyway? The schedule re-checks the achievement when it resumes.",
                    "Pending Steam update", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return false;
            }

            if (this._HasLock && this._Schedule != null && (this._Running || this._WaitingForStore))
            {
                this.Checkpoint();
                this._Clock.Stop();
                this._Running = false;
                this._NeedsSave = true;
            }
            if (this._HasLock && this._Schedule != null && this._NeedsSave && !this.Save() && interactive &&
                SAM.UI.ThemedMessageBox.Show("Close without saving the latest schedule progress?", "Schedule warning",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return false;
            }

            this._ShutDown = true;
            this._Timer.Stop();
            this._Timer.Dispose();
            if (this._HasLock)
            {
                this._Mutex.ReleaseMutex();
                this._HasLock = false;
            }
            this._Mutex.Dispose();
            return true;
        }
    }
}

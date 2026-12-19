/* Copyright (c) 2024 Rick (rick 'at' gibbed 'dot' us)
 *
 * This software is provided 'as-is', without any express or implied
 * warranty. In no event will the authors be held liable for any damages
 * arising from the use of this software.
 *
 * Permission is granted to anyone to use this software for any purpose,
 * including commercial applications, and to alter it and redistribute it
 * freely, subject to the following restrictions:
 *
 * 1. The origin of this software must not be misrepresented; you must not
 *    claim that you wrote the original software. If you use this software
 *    in a product, an acknowledgment in the product documentation would
 *    be appreciated but is not required.
 *
 * 2. Altered source versions must be plainly marked as such, and must not
 *    be misrepresented as being the original software.
 *
 * 3. This notice may not be removed or altered from any source
 *    distribution.
 */

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using static SAM.UI.InvariantShorthand;
using APITypes = SAM.API.Types;

namespace SAM.Game
{
    internal partial class Manager : Form
    {
        private readonly long _GameId;
        private readonly API.Client _SteamClient;

        private const int MaxConcurrentIconDownloads = 4;

        // Icon keys (file names) waiting to be downloaded, plus every key queued or in flight so a
        // key is never queued twice. Waiters map a key to the *currently displayed* achievements
        // that need it; it is rebuilt whenever the list is rebuilt.
        private readonly Queue<string> _IconQueue = new();
        private readonly HashSet<string> _IconsRequested = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Stats.AchievementInfo>> _IconWaiters = new(StringComparer.OrdinalIgnoreCase);
        private int _ActiveIconDownloads;

        // Achievement state as last read from Steam; filtering works on this instead of
        // querying Steam again for every achievement on each keystroke.
        private readonly List<Stats.AchievementInfo> _Achievements = new();
        private readonly System.Windows.Forms.Timer _FilterTimer;

        private readonly List<Stats.StatDefinition> _StatDefinitions = new();

        private readonly List<Stats.AchievementDefinition> _AchievementDefinitions = new();

        private readonly BindingList<Stats.StatInfo> _Statistics = new();

        private readonly API.Callbacks.UserStatsReceived _UserStatsReceivedCallback;
        private readonly API.Callbacks.UserStatsStored _UserStatsStoredCallback;
        private SchedulePanel _SchedulePanel;
        private bool _AutoResumeChecked;

        // Tells the Schedules window (and other game windows) that this game's window is open, so
        // they send it commands instead of changing its schedule file.
        private System.Threading.EventWaitHandle _WindowSignal;
        private System.Threading.EventWaitHandle _ShowSignal; // set by a second SAM.Game.exe for this game
        private System.Windows.Forms.Timer _CommandTimer;

        //private API.Callback<APITypes.UserStatsStored> UserStatsStoredCallback;

        public Manager(long gameId, API.Client client)
        {
            SAM.UI.Theme.Initialize();
            this.Font = SAM.UI.Theme.MakeFont(9f);
            this.InitializeComponent();

            this._MainTabControl.SelectedTab = this._AchievementsTabPage;
            //this.statisticsList.Enabled = this.checkBox1.Checked;

            this._AchievementImageList.Images.Add("Blank", new Bitmap(64, 64));

            this._StatisticsDataGridView.AutoGenerateColumns = false;

            this._StatisticsDataGridView.Columns.Add("name", "Name");
            this._StatisticsDataGridView.Columns[0].ReadOnly = true;
            this._StatisticsDataGridView.Columns[0].Width = 200;
            this._StatisticsDataGridView.Columns[0].DataPropertyName = "DisplayName";

            this._StatisticsDataGridView.Columns.Add("value", "Value");
            this._StatisticsDataGridView.Columns[1].ReadOnly = this._EnableStatsEditingCheckBox.Checked == false;
            this._StatisticsDataGridView.Columns[1].Width = 90;
            this._StatisticsDataGridView.Columns[1].DataPropertyName = "Value";

            this._StatisticsDataGridView.Columns.Add("extra", "Extra");
            this._StatisticsDataGridView.Columns[2].ReadOnly = true;
            this._StatisticsDataGridView.Columns[2].Width = 200;
            this._StatisticsDataGridView.Columns[2].DataPropertyName = "Extra";

            this._StatisticsDataGridView.DataSource = new BindingSource()
            {
                DataSource = this._Statistics,
            };

            this._GameId = gameId;
            this._SteamClient = client;

            // Debounce the search box so the list is rebuilt once typing pauses, not per key.
            this._FilterTimer = new(this.components) { Interval = 250 };
            this._FilterTimer.Tick += (sender, e) =>
            {
                this._FilterTimer.Stop();
                this.GetAchievements();
            };

            string name = this._SteamClient.SteamApps001.GetAppData((uint)this._GameId, "name");
            if (name != null)
            {
                base.Text += " | " + name;
            }
            else
            {
                base.Text += " | " + this._GameId.ToString(CultureInfo.InvariantCulture);
            }

            this._UserStatsReceivedCallback = client.CreateAndRegisterCallback<API.Callbacks.UserStatsReceived>();
            this._UserStatsReceivedCallback.OnRun += this.OnUserStatsReceived;

            this._UserStatsStoredCallback = client.CreateAndRegisterCallback<API.Callbacks.UserStatsStored>();
            this._UserStatsStoredCallback.OnRun += this.OnUserStatsStored;

            this.FormClosing += this.OnManagerClosing;

            ulong accountId = this._SteamClient.SteamUser.GetSteamId();
            this._WindowSignal = new System.Threading.EventWaitHandle(
                false, System.Threading.EventResetMode.ManualReset, ScheduleFiles.WindowSignalName(accountId, this._GameId));
            this._ShowSignal = new System.Threading.EventWaitHandle(
                false, System.Threading.EventResetMode.AutoReset, GameInstance.ShowSignalName(this._GameId));
            this._CommandTimer = new(this.components) { Interval = 1000 };
            this._CommandTimer.Tick += (sender, e) =>
            {
                if (this._ShowSignal.WaitOne(0) == true)
                {
                    this.BringForward();
                }
                this.CheckScheduleCommand(accountId);
            };
            this._CommandTimer.Start();
            this.FormClosed += (sender, e) =>
            {
                this._CommandTimer.Stop();
                this._WindowSignal.Dispose();
                this._ShowSignal.Dispose();
            };

            //this.UserStatsStoredCallback = new API.Callback(1102, new API.Callback.CallbackFunction(this.OnUserStatsStored));

            this.InitializeModernUI(name ?? ("App " + this._GameId.ToString(CultureInfo.InvariantCulture)));

            this.RefreshStats();
        }

        private static string GetIconKey(Stats.AchievementInfo info)
        {
            // Always the colour icon: locked achievements are shown faded instead of with Steam's grey icon.
            return string.IsNullOrEmpty(info.IconNormal) == false ? info.IconNormal : info.IconLocked;
        }

        private void DownloadNextIcons()
        {
            while (this._ActiveIconDownloads < MaxConcurrentIconDownloads && this._IconQueue.Count > 0)
            {
                var key = this._IconQueue.Dequeue();
                if (this._IconWaiters.ContainsKey(key) == false)
                {
                    // Nothing displayed needs this icon any more (filtered out); allow it to be
                    // queued again later instead of downloading it now.
                    this._IconsRequested.Remove(key);
                    continue;
                }

                this._ActiveIconDownloads++;
                this.DownloadIcon(key);
            }

            int pending = this._IconQueue.Count + this._ActiveIconDownloads;
            string text = $"loading {pending} icons";
            if (this._DownloadStatusLabel.Text != text)
            {
                this._DownloadStatusLabel.Text = text;
            }
            // Available (not Visible): the status bar itself is hidden; the header shows this.
            if (this._DownloadStatusLabel.Available != pending > 0)
            {
                this._DownloadStatusLabel.Available = pending > 0;
            }
        }

        private async void DownloadIcon(string key)
        {
            Bitmap bitmap = null;
            long gameId = this._GameId;
            var size = this._AchievementImageList.ImageSize;
            try
            {
                // Disk cache first, then Steam's CDN (several hosts, with retries); decoding and
                // scaling happen on a worker thread. The await resumes on the UI thread.
                bitmap = await Task.Run(() => IconCache.LoadAsync(gameId, key, size));
            }
            catch (Exception)
            {
                bitmap?.Dispose();
                bitmap = null;
            }
            finally
            {
                this._ActiveIconDownloads--;
            }

            if (this.IsDisposed == true || this.Disposing == true)
            {
                bitmap?.Dispose();
                return;
            }

            this._IconWaiters.TryGetValue(key, out var waiters);
            this._IconWaiters.Remove(key);

            if (bitmap == null)
            {
                // Every host and retry failed. Forget the request so the icon is tried again the
                // next time the list is rebuilt (filter, refresh), instead of staying blank.
                this._IconsRequested.Remove(key);
            }
            else
            {
                int imageIndex = this._AchievementImageList.Images.Count;
                this._AchievementImageList.Images.Add(key, bitmap);
                if (waiters != null)
                {
                    foreach (var info in waiters)
                    {
                        info.ImageIndex = imageIndex;
                    }
                    this._AchievementListView.Invalidate();
                }
            }

            this.DownloadNextIcons();
        }

        private const string NoAchievementsOrStats = "This game has no achievements or stats.";

        private static string GetLocalizedString(KeyValue kv, string language, string defaultValue)
        {
            var name = kv[language].AsString("");
            if (string.IsNullOrEmpty(name) == false)
            {
                return name;
            }

            if (language != "english")
            {
                name = kv["english"].AsString("");
                if (string.IsNullOrEmpty(name) == false)
                {
                    return name;
                }
            }

            name = kv.AsString("");
            if (string.IsNullOrEmpty(name) == false)
            {
                return name;
            }

            return defaultValue;
        }

        // Reads the game's achievement and stat definitions from Steam's schema file. noStats is
        // true when it failed because Steam has no schema, or an empty one, for this game: it has
        // no achievements or stats, rather than something having gone wrong.
        private bool LoadUserGameStatsSchema(out bool noStats)
        {
            noStats = false;
            string path;
            try
            {
                string fileName = _($"UserGameStatsSchema_{this._GameId}.bin");
                path = API.Steam.GetInstallPath();
                path = Path.Combine(path, "appcache", "stats", fileName);
                if (File.Exists(path) == false)
                {
                    noStats = true;
                    return false;
                }
            }
            catch (Exception)
            {
                return false;
            }

            var kv = KeyValue.LoadAsBinary(path);
            if (kv == null)
            {
                return false;
            }

            var currentLanguage = this._SteamClient.SteamApps008.GetCurrentGameLanguage();

            this._AchievementDefinitions.Clear();
            this._StatDefinitions.Clear();

            var app = kv[this._GameId.ToString(CultureInfo.InvariantCulture)];
            this._AchievementSets = Stats.AchievementSets.Parse(
                app,
                (node, fallback) => GetLocalizedString(node, currentLanguage, fallback),
                "Base game");

            var stats = app["stats"];
            if (stats.Valid == false || stats.Children == null)
            {
                noStats = true;
                return false;
            }

            foreach (var stat in stats.Children)
            {
                if (stat.Valid == false)
                {
                    continue;
                }

                APITypes.UserStatType type;

                // schema in the new format?
                var typeNode = stat["type"];
                if (typeNode.Valid == true && typeNode.Type == KeyValueType.String)
                {
                    if (Enum.TryParse((string)typeNode.Value, true, out type) == false)
                    {
                        type = APITypes.UserStatType.Invalid;
                    }
                }
                else
                {
                    type = APITypes.UserStatType.Invalid;
                }

                // schema in the old format?
                if (type == APITypes.UserStatType.Invalid)
                {
                    var typeIntNode = stat["type_int"];
                    var rawType = typeIntNode.Valid == true
                        ? typeIntNode.AsInteger(0)
                        : typeNode.AsInteger(0);
                    type = (APITypes.UserStatType)rawType;
                }

                switch (type)
                {
                    case APITypes.UserStatType.Invalid:
                    {
                        break;
                    }

                    case APITypes.UserStatType.Integer:
                    {
                        var id = stat["name"].AsString("");
                        string name = GetLocalizedString(stat["display"]["name"], currentLanguage, id);

                        this._StatDefinitions.Add(new Stats.IntegerStatDefinition()
                        {
                            Id = stat["name"].AsString(""),
                            DisplayName = name,
                            MinValue = stat["min"].AsInteger(int.MinValue),
                            MaxValue = stat["max"].AsInteger(int.MaxValue),
                            MaxChange = stat["maxchange"].AsInteger(0),
                            IncrementOnly = stat["incrementonly"].AsBoolean(false),
                            SetByTrustedGameServer = stat["bSetByTrustedGS"].AsBoolean(false),
                            DefaultValue = stat["default"].AsInteger(0),
                            Permission = stat["permission"].AsInteger(0),
                        });
                        break;
                    }

                    case APITypes.UserStatType.Float:
                    case APITypes.UserStatType.AverageRate:
                    {
                        var id = stat["name"].AsString("");
                        string name = GetLocalizedString(stat["display"]["name"], currentLanguage, id);

                        this._StatDefinitions.Add(new Stats.FloatStatDefinition()
                        {
                            Id = stat["name"].AsString(""),
                            DisplayName = name,
                            MinValue = stat["min"].AsFloat(float.MinValue),
                            MaxValue = stat["max"].AsFloat(float.MaxValue),
                            MaxChange = stat["maxchange"].AsFloat(0.0f),
                            IncrementOnly = stat["incrementonly"].AsBoolean(false),
                            DefaultValue = stat["default"].AsFloat(0.0f),
                            Permission = stat["permission"].AsInteger(0),
                        });
                        break;
                    }

                    case APITypes.UserStatType.Achievements:
                    case APITypes.UserStatType.GroupAchievements:
                    {
                        if (stat.Children != null)
                        {
                            foreach (var bits in stat.Children.Where(
                                b => string.Compare(b.Name, "bits", StringComparison.InvariantCultureIgnoreCase) == 0))
                            {
                                if (bits.Valid == false || bits.Children == null)
                                {
                                    continue;
                                }

                                foreach (var bit in bits.Children)
                                {
                                    string id = bit["name"].AsString("");
                                    string name = GetLocalizedString(bit["display"]["name"], currentLanguage, id);
                                    string desc = GetLocalizedString(bit["display"]["desc"], currentLanguage, "");

                                    this._AchievementDefinitions.Add(new()
                                    {
                                        Id = id,
                                        Name = name,
                                        Description = desc,
                                        IconNormal = bit["display"]["icon"].AsString(""),
                                        IconLocked = bit["display"]["icon_gray"].AsString(""),
                                        IsHidden = bit["display"]["hidden"].AsBoolean(false),
                                        Permission = bit["permission"].AsInteger(0),
                                        GroupId = bit["groupid"].AsInteger(0),
                                        IsArchived = bit["archived"].AsBoolean(false),
                                    });
                                }
                            }
                        }

                        break;
                    }

                    default:
                    {
                        throw new InvalidOperationException("invalid stat type");
                    }
                }
            }

            this.MarkUnavailableAchievements();
            return true;
        }

        // Achievement sets in display order (empty when the game has none); see Stats.AchievementSets.
        private List<Stats.AchievementSet> _AchievementSets = new();

        // DLC ownership, asked once per DLC app id while the window is open.
        private readonly Dictionary<uint, bool> _OwnedDlc = new();

        private bool IsDlcOwned(uint appId)
        {
            if (this._OwnedDlc.TryGetValue(appId, out bool owned) == false)
            {
                // IsSubscribedApp also counts Family Sharing and DLC that isn't downloaded.
                owned = this._SteamClient.SteamApps008.IsSubscribedApp(appId);
                this._OwnedDlc[appId] = owned;
            }
            return owned;
        }

        // Steam won't unlock archived achievements or those in a DLC set this account can't play,
        // and refuses a whole store that asks for one, so bulk unlocks and the schedule skip them.
        private void MarkUnavailableAchievements()
        {
            foreach (var def in this._AchievementDefinitions)
            {
                def.CanUnlock = Stats.AchievementSets.CanUnlock(def.GroupId, def.IsArchived, this._AchievementSets, this.IsDlcOwned);
            }
        }

        // The set heading's text: name, progress, and why it can't be unlocked if so.
        private string SetHeading(Stats.AchievementSet set)
        {
            var members = this._Achievements
                .Where(info => Stats.AchievementSets.Resolve(info.GroupId, this._AchievementSets) == set.Id)
                .ToList();
            string text = $"{set.Name}  ·  {members.Count(info => info.IsAchieved)} of {members.Count} unlocked";
            if (set.IsArchived == true)
            {
                text += "  ·  Archived";
            }
            else if (set.IsDlc == true && this.IsDlcOwned(set.DlcAppId) == false)
            {
                text += "  ·  DLC not owned";
            }
            return text;
        }

        private void OnUserStatsReceived(APITypes.UserStatsReceived param)
        {
            if (param.GameId != (ulong)this._GameId)
            {
                return;
            }

            if (param.SteamIdUser != this._SteamClient.SteamUser.GetSteamId())
            {
                this._SchedulePanel?.OnUserStatsReceived(param);
                return;
            }

            if (param.Result != 1)
            {
                this._GameStatusLabel.Text = StatsMessages.Refusal(param.Result);
                this.EnableInput();
                return;
            }

            if (this.LoadUserGameStatsSchema(out bool noStats) == false)
            {
                if (noStats == true)
                {
                    // Not an error: remembered so the library can show the game has none.
                    this.RecordNoAchievements();
                    this._GameStatusLabel.Text = NoAchievementsOrStats;
                    this._AchievementListView.EmptyText = "This game has no achievements, and Steam has no stats for it.";
                }
                else
                {
                    this._GameStatusLabel.Text = "Steam's achievement and stats list for this game couldn't be read; try Refresh.";
                }
                this.EnableInput();
                return;
            }

            try
            {
                this.LoadAchievements();
                this.GetAchievements();
            }
            catch (Exception e)
            {
                this._GameStatusLabel.Text = "Error when handling achievements retrieval.";
                this.EnableInput();
                SAM.UI.ThemedMessageBox.Show(
                    "Error when handling achievements retrieval:\n" + e,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            try
            {
                this.GetStatistics();
            }
            catch (Exception e)
            {
                this._GameStatusLabel.Text = "Error when handling stats retrieval.";
                this.EnableInput();
                SAM.UI.ThemedMessageBox.Show(
                    "Error when handling stats retrieval:\n" + e,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            int achievementCount = this._AchievementListView.Items.Count;
            int statCount = this._StatisticsDataGridView.Rows.Count;
            if (this._AchievementDefinitions.Count == 0 && this._StatDefinitions.Count == 0)
            {
                this.RecordNoAchievements();
                this._GameStatusLabel.Text = NoAchievementsOrStats;
                this._AchievementListView.EmptyText = "This game has no achievements, and Steam has no stats for it.";
            }
            else if (this._AchievementDefinitions.Count == 0)
            {
                this.RecordNoAchievements();
                this._AchievementListView.EmptyText = "This game has no achievements. Its stats are on the Statistics tab.";
                this._GameStatusLabel.Text = statCount == 1
                    ? "This game has no achievements. Retrieved 1 statistic."
                    : $"This game has no achievements. Retrieved {statCount} statistics.";
            }
            else
            {
                this._GameStatusLabel.Text = $"Retrieved {achievementCount} achievements and {statCount} statistics.";
            }
            this.EnableInput();
            this.TryAutoResumeSchedule();
            if (this._MainTabControl.SelectedTab == this._ScheduleTabPage)
            {
                this.OpenSchedule(); // the tab was waiting for the achievements
            }
        }

        private void OnUserStatsStored(APITypes.UserStatsStored param)
        {
            this._SchedulePanel?.OnUserStatsStored(param);
        }

        // Opens this game's schedule in the Schedule tab, the first time the tab is shown once the
        // achievements have loaded. Until then the tab says what it's waiting for.
        private void OpenSchedule()
        {
            if (this._SchedulePanel != null)
            {
                return;
            }

            if (this._AchievementDefinitions.Count == 0 || !this._StoreButton.Enabled)
            {
                this._ScheduleWaitLabel.Text = this._StoreButton.Enabled == true && this._AchievementDefinitions.Count == 0
                    ? "This game has no achievements to schedule."
                    : "The schedule opens once the game's achievements have loaded.";
                return;
            }

            if (this.PendingChangeCount() > 0)
            {
                this._ScheduleWaitLabel.Text = "Commit or discard your pending changes first, then come back to this tab.";
                return;
            }

            this._ScheduleWaitLabel.Text = this.CreateSchedulePanel() ?? "";
        }

        // Returns null once the schedule is open in its tab, or why it couldn't be opened.
        private string CreateSchedulePanel()
        {
            // The field owns the panel from the start, so a panel that can't open is discarded through it.
            // Nothing else reads the field before this method returns: Initialize runs no message loop.
            this._SchedulePanel = new SchedulePanel(this._GameId, this._SteamClient, this._AchievementDefinitions)
            {
                Dock = DockStyle.Fill,
            };
            try
            {
                string problem = this._SchedulePanel.Initialize();
                if (problem != null)
                {
                    this.DiscardSchedulePanel();
                    return problem;
                }

                this._SchedulePanel.AchievementUnlocked += this.OnScheduledAchievementUnlocked;
                this._SchedulePanel.ShowRequested += this.ShowScheduleTab;
                this._ScheduleWaitLabel.Visible = false;
                this._ScheduleTabPage.Controls.Add(this._SchedulePanel);
            }
            catch
            {
                this.DiscardSchedulePanel();
                throw;
            }

            SAM.UI.Theme.Restyle(this);
            return null;
        }

        private void DiscardSchedulePanel()
        {
            this._SchedulePanel.Dispose();
            this._SchedulePanel = null;
        }

        private void ShowScheduleTab()
        {
            if (this.IsDisposed == false)
            {
                this._MainTabControl.SelectedTab = this._ScheduleTabPage;
            }
        }

        // Runs once, after this game's stats first load: continue a schedule that was running
        // when its game window or SAM was last closed.
        private void TryAutoResumeSchedule()
        {
            if (this._AutoResumeChecked == true || this._SchedulePanel != null)
            {
                return;
            }
            this._AutoResumeChecked = true;

            if (SchedulePanel.HasAutoResumeSchedule(this._SteamClient.SteamUser.GetSteamId(), this._GameId) == false)
            {
                return;
            }

            // If the schedule is already running in another SAM window, leave it there.
            if (this.CreateSchedulePanel() != null)
            {
                return;
            }

            if (this._SchedulePanel.ResumeAutomatically() == true)
            {
                this.ShowScheduleTab();
            }
        }

        private void BringForward()
        {
            if (this.WindowState == FormWindowState.Minimized)
            {
                this.WindowState = FormWindowState.Normal;
            }
            this.Activate();
        }

        // Runs a request from the Schedules window, once the achievements have loaded (the
        // schedule needs them). The schedule opens in its tab first if it isn't open yet.
        private void CheckScheduleCommand(ulong accountId)
        {
            if (this._AchievementDefinitions.Count == 0 || this._StoreButton.Enabled == false)
            {
                return; // not loaded yet (or nothing to schedule); the command waits
            }

            string command = ScheduleControl.TakeCommand(accountId, this._GameId);
            if (command == null)
            {
                return;
            }
            if (this._SchedulePanel == null && this.CreateSchedulePanel() != null)
            {
                return; // open in another SAM window, or the file is unusable
            }
            this._SchedulePanel.RunCommand(command);
        }

        // Reflect a scheduled unlock in the achievement list without asking Steam again. An item
        // the user has edited (checkbox differs from its saved state) keeps the user's choice.
        private void OnScheduledAchievementUnlocked(string id)
        {
            var info = this._Achievements.FirstOrDefault(a => a.Id == id);
            if (info == null || info.IsAchieved == true)
            {
                return;
            }

            info.IsAchieved = true;
            info.Wanted = true;
            info.UnlockTime = DateTime.Now;

            var item = info.Item;
            if (item == null || this._AchievementListView.Items.Contains(item) == false)
            {
                return; // filtered out; the next rebuild uses the updated state
            }

            this._IsUpdatingAchievementList = true;
            try
            {
                item.Checked = true;
                item.SubItems[2].Text = info.UnlockTime.Value.ToString();
            }
            finally
            {
                this._IsUpdatingAchievementList = false;
            }
            this._AchievementListView.Invalidate();
            this.UpdateSubtitle();

            this.AddAchievementToIconQueue(info); // switch to the unlocked icon
            this.DownloadNextIcons();
        }

        private void OnManagerClosing(object sender, FormClosingEventArgs e)
        {
            if (e.Cancel == true)
            {
                return;
            }

            // Only when the user closes it: not at sign-out, shutdown or from Task Manager.
            if (e.CloseReason == CloseReason.UserClosing && this.ConfirmDiscard("Close and discard") == false)
            {
                e.Cancel = true;
                return;
            }

            if (this._SchedulePanel == null)
            {
                return;
            }

            // Saves schedule progress; a running schedule resumes next time this game is opened.
            if (this._SchedulePanel.Shutdown(interactive: e.CloseReason == CloseReason.UserClosing) == false)
            {
                e.Cancel = true;
            }
        }

        private void RefreshStats()
        {
            this._FilterTimer.Stop();
            this._AchievementListView.Items.Clear();
            this._AchievementListView.EmptyText = null;
            this._Achievements.Clear();
            this._IconWaiters.Clear();
            this._StatisticsDataGridView.Rows.Clear();

            var steamId = this._SteamClient.SteamUser.GetSteamId();

            // This still triggers the UserStatsReceived callback, in addition to the callresult.
            // No need to implement callresults for the time being.
            var callHandle = this._SteamClient.SteamUserStats.RequestUserStats(steamId);
            if (callHandle == API.CallHandle.Invalid)
            {
                SAM.UI.ThemedMessageBox.Show(this, "Failed.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            this._GameStatusLabel.Text = "Retrieving stat information...";
            this.DisableInput();
        }

        private bool _IsUpdatingAchievementList;

        // Reads every achievement's state from Steam once per stats refresh.
        private void LoadAchievements()
        {
            this._Achievements.Clear();
            foreach (var def in this._AchievementDefinitions)
            {
                if (string.IsNullOrEmpty(def.Id) == true)
                {
                    continue;
                }

                if (this._SteamClient.SteamUserStats.GetAchievementAndUnlockTime(
                    def.Id,
                    out bool isAchieved,
                    out var unlockTime) == false)
                {
                    continue;
                }

                this._Achievements.Add(new()
                {
                    Id = def.Id,
                    IsAchieved = isAchieved,
                    Wanted = isAchieved,
                    UnlockTime = isAchieved == true && unlockTime > 0
                        ? DateTimeOffset.FromUnixTimeSeconds(unlockTime).LocalDateTime
                        : null,
                    IconNormal = string.IsNullOrEmpty(def.IconNormal) ? null : def.IconNormal,
                    IconLocked = string.IsNullOrEmpty(def.IconLocked) ? def.IconNormal : def.IconLocked,
                    Permission = def.Permission,
                    GroupId = def.GroupId,
                    IsArchived = def.IsArchived,
                    CanUnlock = def.CanUnlock,
                    Name = def.Name,
                    Description = def.Description,
                });
            }

            // Remembered for the library's achievement sort and badges (see AchievementProgress).
            if (this._Achievements.Count > 0)
            {
                SAM.UI.AchievementProgress.Record(
                    this._SteamClient.SteamUser.GetSteamId(),
                    (uint)this._GameId,
                    this._Achievements.Count(achievement => achievement.IsAchieved),
                    this._Achievements.Count);
            }
        }

        // Records that the game has no achievements, so the library shows that on its card.
        private void RecordNoAchievements()
        {
            SAM.UI.AchievementProgress.Record(this._SteamClient.SteamUser.GetSteamId(), (uint)this._GameId, 0, 0);
        }

        // Rebuilds the displayed list from the cached state, applying the current filters.
        private void GetAchievements()
        {
            var textSearch = this._AchievementSearch.Text.Trim().Length > 0
                ? this._AchievementSearch.Text.Trim()
                : null;

            bool wantLocked = this._DisplayLockedOnlyButton.Checked == true;
            bool wantUnlocked = this._DisplayUnlockedOnlyButton.Checked == true;
            this.UpdateGroupBySetChip();

            this._IsUpdatingAchievementList = true;
            this._AchievementListView.BeginUpdate();
            try
            {
                this._AchievementListView.Items.Clear();
                this._IconWaiters.Clear();

                List<ListViewItem> items = new(this._Achievements.Count);
                foreach (var info in this._Achievements)
                {
                    // Filtered by the ticked state, so the counts on the chips match the list.
                    bool wanted = (wantLocked == false && wantUnlocked == false) || (info.Wanted ? wantUnlocked : wantLocked);
                    if (wanted == false)
                    {
                        continue;
                    }

                    if (textSearch != null &&
                        (info.Name ?? "").IndexOf(textSearch, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (info.Id ?? "").IndexOf(textSearch, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (info.Description ?? "").IndexOf(textSearch, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    ListViewItem item = new()
                    {
                        Checked = info.Wanted,
                        Tag = info,
                        Text = info.Name,
                        BackColor = AchievementRowColor(info.Permission),
                    };

                    info.Item = item;

                    if (item.Text.StartsWith("#", StringComparison.InvariantCulture) == true)
                    {
                        item.Text = info.Id;
                        item.SubItems.Add("");
                    }
                    else
                    {
                        item.SubItems.Add(info.Description);
                    }

                    item.SubItems.Add(info.UnlockTime.HasValue == true
                        ? info.UnlockTime.Value.ToString()
                        : "");

                    info.ImageIndex = 0;

                    this.AddAchievementToIconQueue(info);
                    items.Add(item);
                }

                var headers = new Dictionary<int, string>();
                if (this.IsGroupedBySet == true)
                {
                    // Base game first, then each DLC set in Steam's order; alphabetical inside a set.
                    items = Stats.AchievementSets.GroupBySet(
                        items,
                        item => ((Stats.AchievementInfo)item.Tag).GroupId,
                        item => item.Text,
                        this._AchievementSets,
                        out var starts);
                    foreach (var (index, set) in starts)
                    {
                        headers[index] = this.SetHeading(set);
                    }
                }
                else
                {
                    // Alphabetical, as the old list sorted itself.
                    items.Sort((a, b) => string.Compare(a.Text, b.Text, StringComparison.CurrentCulture));
                }
                this._AchievementListView.SetHeaders(headers);
                this._AchievementListView.Items.AddRange(items);
            }
            finally
            {
                this._AchievementListView.EndUpdate();
                this._IsUpdatingAchievementList = false;
            }

            this.UpdateSubtitle(); // the counts follow what is shown
            this.DownloadNextIcons();
        }

        private void GetStatistics()
        {
            this._Statistics.Clear();
            foreach (var stat in this._StatDefinitions)
            {
                if (string.IsNullOrEmpty(stat.Id) == true)
                {
                    continue;
                }

                if (stat is Stats.IntegerStatDefinition intStat)
                {
                    if (this._SteamClient.SteamUserStats.GetStatValue(intStat.Id, out int value) == false)
                    {
                        continue;
                    }
                    this._Statistics.Add(new Stats.IntStatInfo()
                    {
                        Id = intStat.Id,
                        DisplayName = intStat.DisplayName,
                        IntValue = value,
                        OriginalValue = value,
                        IsIncrementOnly = intStat.IncrementOnly,
                        Permission = intStat.Permission,
                    });
                }
                else if (stat is Stats.FloatStatDefinition floatStat)
                {
                    if (this._SteamClient.SteamUserStats.GetStatValue(floatStat.Id, out float value) == false)
                    {
                        continue;
                    }
                    this._Statistics.Add(new Stats.FloatStatInfo()
                    {
                        Id = floatStat.Id,
                        DisplayName = floatStat.DisplayName,
                        FloatValue = value,
                        OriginalValue = value,
                        IsIncrementOnly = floatStat.IncrementOnly,
                        Permission = floatStat.Permission,
                    });
                }
            }
        }

        private void AddAchievementToIconQueue(Stats.AchievementInfo info)
        {
            var key = GetIconKey(info);
            if (string.IsNullOrEmpty(key) == true)
            {
                return; // no icon in the schema; keep the blank image
            }

            int imageIndex = this._AchievementImageList.Images.IndexOfKey(key);
            if (imageIndex >= 0)
            {
                info.ImageIndex = imageIndex;
                return;
            }

            if (this._IconWaiters.TryGetValue(key, out var waiters) == false)
            {
                this._IconWaiters[key] = waiters = new();
            }
            waiters.Add(info);

            if (this._IconsRequested.Add(key) == true)
            {
                this._IconQueue.Enqueue(key);
            }
        }

        // Every pending change, including ones the filters are hiding.
        private int StoreAchievements()
        {
            List<Stats.AchievementInfo> achievements = new();
            foreach (var achievementInfo in this._Achievements)
            {
                if (achievementInfo.IsAchieved == achievementInfo.Wanted)
                {
                    continue;
                }

                achievementInfo.IsAchieved = achievementInfo.Wanted;
                achievements.Add(achievementInfo);
            }

            if (achievements.Count == 0)
            {
                return 0;
            }

            foreach (var info in achievements)
            {
                if (this._SteamClient.SteamUserStats.SetAchievement(info.Id, info.IsAchieved) == false)
                {
                    SAM.UI.ThemedMessageBox.Show(
                        this,
                        $"An error occurred while setting the state for {info.Id}, aborting store.",
                        "Error",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return -1;
                }
            }

            return achievements.Count;
        }

        private int StoreStatistics()
        {
            if (this._Statistics.Count == 0)
            {
                return 0;
            }

            var statistics = this._Statistics.Where(stat => stat.IsModified == true).ToList();
            if (statistics.Count == 0)
            {
                return 0;
            }

            foreach (var stat in statistics)
            {
                if (stat is Stats.IntStatInfo intStat)
                {
                    if (this._SteamClient.SteamUserStats.SetStatValue(
                        intStat.Id,
                        intStat.IntValue) == false)
                    {
                        SAM.UI.ThemedMessageBox.Show(
                            this,
                            $"An error occurred while setting the value for {stat.Id}, aborting store.",
                            "Error",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                        return -1;
                    }
                }
                else if (stat is Stats.FloatStatInfo floatStat)
                {
                    if (this._SteamClient.SteamUserStats.SetStatValue(
                        floatStat.Id,
                        floatStat.FloatValue) == false)
                    {
                        SAM.UI.ThemedMessageBox.Show(
                            this,
                            $"An error occurred while setting the value for {stat.Id}, aborting store.",
                            "Error",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                        return -1;
                    }
                }
                else
                {
                    throw new InvalidOperationException("unsupported stat type");
                }
            }

            return statistics.Count;
        }

        private void DisableInput()
        {
            this._ReloadButton.Enabled = false;
            this._StoreButton.Enabled = false;
        }

        private void EnableInput()
        {
            this._ReloadButton.Enabled = true;
            this._StoreButton.Enabled = true;
        }

        private void OnTimer(object sender, EventArgs e)
        {
            this._CallbackTimer.Enabled = false;
            this._SteamClient.RunCallbacks(false);
            this._CallbackTimer.Enabled = true;
        }

        private void OnRefresh(object sender, EventArgs e)
        {
            if (this.ConfirmDiscard("Reload and discard") == false)
            {
                return;
            }
            this.RefreshStats();
        }

        // True when nothing is pending, or the user agreed to lose the pending changes.
        private bool ConfirmDiscard(string action)
        {
            int pending = this.PendingChangeCount();
            return pending == 0 || SAM.UI.ThemedMessageBox.Show(
                this,
                pending == 1 ? $"{action} 1 pending change?" : $"{action} {pending} pending changes?",
                "Pending changes",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        // Discard: every tick and statistic back to what Steam has, without asking Steam again.
        private void OnDiscard(object sender, EventArgs e)
        {
            if (this.PendingChangeCount() == 0 || this.ConfirmDiscard("Discard") == false)
            {
                return;
            }
            foreach (var info in this._Achievements)
            {
                info.Wanted = info.IsAchieved;
            }
            if (this._StatisticsDataGridView.IsCurrentCellInEditMode == true)
            {
                this._StatisticsDataGridView.CancelEdit();
            }
            foreach (var stat in this._Statistics)
            {
                stat.Revert();
            }
            this._Statistics.ResetBindings();
            this.GetAchievements();
        }

        // Bulk actions skip protected achievements (they can't be changed anyway), and leave
        // locked the ones Steam won't unlock (archived, or in DLC this account doesn't own).
        private void SetAllAchievements(Func<bool, bool> newState)
        {
            int skipped = 0;
            foreach (ListViewItem item in this._AchievementListView.Items)
            {
                if (item.Tag is Stats.AchievementInfo info && (info.Permission & 3) != 0)
                {
                    continue;
                }
                bool state = newState(item.Checked);
                if (state == true && item.Checked == false && item.Tag is Stats.AchievementInfo locked && locked.CanUnlock == false)
                {
                    skipped++;
                    continue;
                }
                item.Checked = state;
                if (item.Tag is Stats.AchievementInfo changed)
                {
                    changed.Wanted = state;
                }
            }
            this._AchievementListView.Invalidate();
            if (skipped > 0)
            {
                this._GameStatusLabel.Text = skipped == 1
                    ? "Left 1 achievement locked: Steam won't unlock it (DLC not owned, or archived)."
                    : $"Left {skipped} achievements locked: Steam won't unlock them (DLC not owned, or archived).";
            }
            this.UpdateSubtitle();
        }

        private void OnLockAll(object sender, EventArgs e) => this.SetAllAchievements(state => false);

        private void OnInvertAll(object sender, EventArgs e) => this.SetAllAchievements(state => !state);

        private void OnUnlockAll(object sender, EventArgs e) => this.SetAllAchievements(state => true);

        private bool Store()
        {
            if (this._SteamClient.SteamUserStats.StoreStats() == false)
            {
                SAM.UI.ThemedMessageBox.Show(
                    this,
                    "An error occurred while storing, aborting.",
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return false;
            }

            return true;
        }

        private void OnStore(object sender, EventArgs e)
        {
            int achievements = this.StoreAchievements();
            if (achievements < 0)
            {
                this.RefreshStats();
                return;
            }

            int stats = this.StoreStatistics();
            if (stats < 0)
            {
                this.RefreshStats();
                return;
            }

            if (this.Store() == false)
            {
                this.RefreshStats();
                return;
            }

            SAM.UI.ThemedMessageBox.Show(
                this,
                $"Stored {achievements} achievements and {stats} statistics.",
                "Information",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            this.RefreshStats();
        }

        private void OnStatDataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            if (e.Context != DataGridViewDataErrorContexts.Commit)
            {
                return;
            }

            var view = (DataGridView)sender;
            if (e.Exception is Stats.StatIsProtectedException)
            {
                e.ThrowException = false;
                e.Cancel = true;
                view.Rows[e.RowIndex].ErrorText = "Stat is protected! -- you can't modify it";
            }
            else
            {
                e.ThrowException = false;
                e.Cancel = true;
                view.Rows[e.RowIndex].ErrorText = "Invalid value";
            }
        }

        private void OnStatAgreementChecked(object sender, EventArgs e)
        {
            this._StatisticsDataGridView.Columns[1].ReadOnly = this._EnableStatsEditingCheckBox.Checked == false;
        }

        private void OnStatCellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            var view = (DataGridView)sender;
            view.Rows[e.RowIndex].ErrorText = "";
        }

        private void OnResetAllStats(object sender, EventArgs e)
        {
            if (SAM.UI.ThemedMessageBox.Show(
                "Are you absolutely sure you want to reset stats?",
                "Warning",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) == DialogResult.No)
            {
                return;
            }

            bool achievementsToo = DialogResult.Yes == SAM.UI.ThemedMessageBox.Show(
                "Do you want to reset achievements too?",
                "Question",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (SAM.UI.ThemedMessageBox.Show(
                "Really really sure?",
                "Warning",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Error) == DialogResult.No)
            {
                return;
            }

            if (this._SteamClient.SteamUserStats.ResetAllStats(achievementsToo) == false)
            {
                SAM.UI.ThemedMessageBox.Show(this, "Failed.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            this.RefreshStats();
        }

        private void OnCheckAchievement(object sender, ItemCheckEventArgs e)
        {
            if (ReferenceEquals(sender, this._AchievementListView) == false)
            {
                return;
            }

            if (this._IsUpdatingAchievementList == true)
            {
                return;
            }

            if (this._AchievementListView.Items[e.Index].Tag is not Stats.AchievementInfo info)
            {
                return;
            }

            if ((info.Permission & 3) != 0)
            {
                SAM.UI.ThemedMessageBox.Show(
                    this,
                    "Sorry, but this is a protected achievement and cannot be managed with Steam Achievement Manager.",
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                e.NewValue = e.CurrentValue;
            }
            else if (e.NewValue == CheckState.Checked && info.IsAchieved == false && info.CanUnlock == false)
            {
                // Steam rejects the whole commit if it asks for one of these, so don't queue it.
                SAM.UI.ThemedMessageBox.Show(
                    this,
                    info.IsArchived == true || this.IsInArchivedSet(info)
                        ? "This achievement is archived. Steam no longer unlocks it."
                        : "This achievement belongs to DLC this account doesn't own. Steam only unlocks it for owners of the DLC.",
                    "Can't unlock",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                e.NewValue = e.CurrentValue;
            }

            info.Wanted = e.NewValue == CheckState.Checked;
        }

        private bool IsInArchivedSet(Stats.AchievementInfo info)
        {
            int id = Stats.AchievementSets.Resolve(info.GroupId, this._AchievementSets);
            return this._AchievementSets.Any(set => set.Id == id && set.IsArchived);
        }

        private void OnDisplayUncheckedOnly(object sender, EventArgs e)
        {
            if ((sender as ToolStripButton).Checked == true)
            {
                this._DisplayLockedOnlyButton.Checked = false;
            }

            this.GetAchievements();
        }

        private void OnDisplayCheckedOnly(object sender, EventArgs e)
        {
            if ((sender as ToolStripButton).Checked == true)
            {
                this._DisplayUnlockedOnlyButton.Checked = false;
            }

            this.GetAchievements();
        }

        private void OnFilterUpdate(object sender, KeyEventArgs e)
        {
            this._FilterTimer.Stop();
            this._FilterTimer.Start();
        }
    }
}

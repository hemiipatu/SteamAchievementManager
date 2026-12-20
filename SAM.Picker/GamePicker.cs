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
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using System.Xml.XPath;
using static SAM.UI.InvariantShorthand;
using APITypes = SAM.API.Types;
using SAM.UI;

namespace SAM.Picker
{
    internal partial class GamePicker : Form
    {
        private const int MaxConcurrentLogoDownloads = 8;
        private static readonly Uri GameListUri = new("https://gib.me/sam/games.xml");

        private readonly API.Client _SteamClient;

        private readonly Dictionary<uint, GameInfo> _Games;
        private readonly List<GameInfo> _FilteredGames;

        // Logos by GameInfo.ImageIndex (0 means none: the grid draws a letter tile instead of the
        // blank bitmap kept in that slot). Kept as plain bitmaps rather than in an ImageList: the
        // grid draws them into its cached cards directly, instead of going through GDI for every
        // logo on every repaint.
        private readonly List<Bitmap> _Logos = new();

        // Memory stays bounded however far the library is scrolled: past this many loaded logos,
        // those far from the view are released (slots reused) and load again from the disk
        // cache if they come back into view.
        private const int MaxLoadedLogos = 400;
        private readonly Stack<int> _FreeLogoSlots = new();
        private int _LoadedLogos;

        // Logo index by URL.
        private readonly Dictionary<string, int> _LogoIndexByUrl = new(StringComparer.OrdinalIgnoreCase);

        // All games in the chosen order; re-sorted only when the set of games, a name, the order
        // or the known progress changes, not on every keystroke in the search box.
        private List<GameInfo> _SortedGames;
        private bool _SortedGamesDirty;

        // Library order, and per-game achievement progress from the local caches (see
        // AchievementProgress). The caches are read again when the window is reactivated, so
        // progress recorded by a SAM.Game window shows up when you come back.
        private LibrarySort _Sort;
        private Dictionary<uint, GameProgress> _Progress = new();
        private string _ProgressSignature;

        // All logo state is touched only on the UI thread (downloads resume there via async/await).
        private readonly HashSet<string> _LogosAttempting;
        private readonly HashSet<string> _LogosAttempted;
        private readonly Queue<GameInfo> _LogoQueue;
        private int _ActiveLogoDownloads;

        // Logos that failed for a moment (no answer, a busy CDN): tried again when their card is
        // next shown after this time. Logos Steam doesn't have stay in _LogosAttempted instead.
        private static readonly TimeSpan LogoRetryAfter = TimeSpan.FromMinutes(1);
        private readonly Dictionary<string, DateTime> _LogoRetryAt = new(StringComparer.OrdinalIgnoreCase);


        // Hides games with every achievement unlocked (remembered between runs).
        private bool _HideCompleted;

        // Hides games Steam lists with no achievements at all (on until switched off).
        private bool _HideNoAchievements;

        private string _CurrentLanguage;
        private readonly System.Windows.Forms.Timer _SearchTimer;

        private readonly API.Callbacks.AppDataChanged _AppDataChangedCallback;

        public GamePicker(API.Client client)
        {
            this._Games = new();
            this._FilteredGames = new();
            this._SortedGames = new();
            this._LogosAttempting = new();
            this._LogosAttempted = new();
            this._LogoQueue = new();

            SAM.UI.Theme.Initialize();
            this.Font = SAM.UI.Theme.MakeFont(9f);
            this.InitializeComponent();

            Bitmap blank = new(this._LogoImageList.ImageSize.Width, this._LogoImageList.ImageSize.Height);
            using (var g = Graphics.FromImage(blank))
            {
                g.Clear(Color.DimGray);
            }

            this._Logos.Add(blank);
            this._GameGrid.SetLogos(this._Logos, this._LogoImageList.ImageSize);
            this.FormClosed += (sender, e) =>
            {
                foreach (var logo in this._Logos)
                {
                    logo?.Dispose();
                }
                this._Logos.Clear();
            };

            // Debounce the search box so the list is filtered once typing pauses, not per key.
            this._SearchTimer = new(this.components) { Interval = 200 };
            this._SearchTimer.Tick += (sender, e) =>
            {
                this._SearchTimer.Stop();
                this.OnFilterUpdate(sender, e);
                Announce.Polite(this, this._PickerStatusLabel.Text); // what the search found
            };

            this._ListWorker.WorkerReportsProgress = true;
            this._ListWorker.ProgressChanged += this.OnDownloadListProgress;

            this._SteamClient = client;

            this._AppDataChangedCallback = client.CreateAndRegisterCallback<API.Callbacks.AppDataChanged>();
            this._AppDataChangedCallback.OnRun += this.OnAppDataChanged;

            this._Sort = LoadSortSetting();
            this._HideCompleted = LoadHideCompletedSetting();
            this._HideNoAchievements = LoadHideNoAchievementsSetting();
            this.LoadProgress();
            this.Activated += (sender, e) =>
            {
                if (this.LoadProgress() == true)
                {
                    this.OnProgressChanged();
                }
            };

            this.InitializeModernUI();
            this.ShowUpdateIfAny();

            this.AddGames();
            this.ResumeSchedules();
        }

        // Reopens the game window for every achievement schedule that was still running when SAM
        // was closed; the game window then resumes the schedule by itself. Schedules already
        // running in an open game window are left alone.
        public LibrarySort Sort
        {
            get => this._Sort;
            set
            {
                if (this._Sort == value)
                {
                    return;
                }
                this._Sort = value;
                SaveSortSetting(value);
                this.RefreshKeepingSelection(resort: true);
            }
        }

        public bool HideCompleted
        {
            get => this._HideCompleted;
            set
            {
                if (this._HideCompleted == value)
                {
                    return;
                }
                this._HideCompleted = value;
                SaveHideCompletedSetting(value);
                this.RefreshKeepingSelection(resort: false);
            }
        }

        public bool HideNoAchievements
        {
            get => this._HideNoAchievements;
            set
            {
                if (this._HideNoAchievements == value)
                {
                    return;
                }
                this._HideNoAchievements = value;
                SaveHideNoAchievementsSetting(value);
                this.RefreshKeepingSelection(resort: false);
            }
        }

        // A game counts as completed when its known progress has every achievement unlocked.
        private static bool IsCompleted(GameInfo game) => game.Progress?.IsComplete == true;

        // A game has no achievements when its known progress has none at all; games whose
        // progress isn't known yet stay visible.
        private static bool HasNoAchievements(GameInfo game) => game.Progress is { Total: 0 };

        // Re-sorts or re-filters without the view jumping to the top: the selected game stays
        // selected and at the same height on screen, and the other cards rearrange around it.
        // (If the selected game is hidden, the first game is selected instead.)
        private void RefreshKeepingSelection(bool resort)
        {
            int index = this._GameGrid.SelectedIndex;
            var selected = index >= 0 && index < this._FilteredGames.Count ? this._FilteredGames[index] : null;
            int top = selected != null ? this._GameGrid.CardTop(index) : 0;

            if (resort == true)
            {
                this._SortedGamesDirty = true;
            }
            this.RefreshGames();

            if (selected != null && selected.FilteredIndex >= 0)
            {
                this._GameGrid.SelectedIndex = selected.FilteredIndex;
                this._GameGrid.ScrollCardTo(selected.FilteredIndex, top);
            }
        }

        // Re-reads the progress caches if either file changed. Returns true when it did.
        private bool LoadProgress()
        {
            ulong steamId;
            string installPath;
            try
            {
                steamId = this._SteamClient.SteamUser.GetSteamId();
                installPath = API.Steam.GetInstallPath();
            }
            catch (Exception e) when (e is InvalidOperationException || e is IOException)
            {
                return false;
            }

            string steamCache = AchievementProgress.SteamCachePath(installPath, steamId);
            string signature = FileSignature(steamCache) + "|" + FileSignature(AchievementProgress.CachePath);
            if (signature == this._ProgressSignature)
            {
                return false;
            }
            this._ProgressSignature = signature;
            this._Progress = AchievementProgress.Load(installPath, steamId);
            return true;
        }

        private static string FileSignature(string path)
        {
            try
            {
                var file = new FileInfo(path ?? "");
                return file.Exists ? _($"{file.LastWriteTimeUtc.Ticks}:{file.Length}") : "-";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                return "-";
            }
        }

        private void OnProgressChanged()
        {
            if (this._Sort == LibrarySort.ProgressAscending || this._Sort == LibrarySort.ProgressDescending)
            {
                // The order may change: re-sort, keeping the selected game where it is.
                this.RefreshKeepingSelection(resort: true);
                return;
            }

            foreach (var game in this._Games.Values)
            {
                game.Progress = this._Progress.TryGetValue(game.Id, out var progress) ? progress : null;
            }

            if (this._HideCompleted == true || this._HideNoAchievements == true)
            {
                // A game may just have been completed, or found to have no achievements: filter again.
                this.RefreshKeepingSelection(resort: false);
                return;
            }
            this._GameGrid.Invalidate();
            this.CountGames(); // the account's progress moved
            this.UpdateFilterCounts();
        }

        private static LibrarySort LoadSortSetting()
        {
            try
            {
                string path = AppPaths.LibrarySortSetting;
                return File.Exists(path) ? LibrarySorting.Parse(File.ReadAllText(path)) : LibrarySort.NameAscending;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return LibrarySort.NameAscending;
            }
        }

        private static void SaveSortSetting(LibrarySort sort)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                File.WriteAllText(AppPaths.LibrarySortSetting, sort.ToString());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // the order just isn't remembered
            }
        }

        private static bool LoadHideCompletedSetting()
        {
            try
            {
                string path = AppPaths.HideCompletedSetting;
                return File.Exists(path) == true && File.ReadAllText(path).Trim() == "1";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void SaveHideCompletedSetting(bool hide)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                File.WriteAllText(AppPaths.HideCompletedSetting, hide ? "1" : "0");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // the choice just isn't remembered
            }
        }

        // On unless switched off: only a saved "0" shows games without achievements.
        private static bool LoadHideNoAchievementsSetting()
        {
            try
            {
                string path = AppPaths.HideNoAchievementsSetting;
                return File.Exists(path) == false || File.ReadAllText(path).Trim() != "0";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return true;
            }
        }

        private static void SaveHideNoAchievementsSetting(bool hide)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                File.WriteAllText(AppPaths.HideNoAchievementsSetting, hide ? "1" : "0");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // the choice just isn't remembered
            }
        }

        // A game's name by app ID, for the Schedules tab; null when it isn't in the library.
        private string NameOf(long id) =>
            id > 0 && id <= uint.MaxValue && this._Games.TryGetValue((uint)id, out var game) ? game.Name : null;

        // How many games of each kind the library has, and how many the hide options would hide:
        // the counts beside the Library tab's filter options.
        private readonly Dictionary<string, int> _TypeCounts = new();
        private int _CompletedCount;
        private int _NoAchievementsCount;

        // Across the whole account: achievements unlocked and in all, over the games whose
        // progress SAM knows (opened in SAM or seen in the Steam library), and how many those are.
        private int _AccountUnlocked;
        private int _AccountTotal;
        private int _GamesWithProgress;

        private void CountGames()
        {
            this._TypeCounts.Clear();
            this._CompletedCount = 0;
            this._NoAchievementsCount = 0;
            this._AccountUnlocked = 0;
            this._AccountTotal = 0;
            this._GamesWithProgress = 0;
            foreach (var game in this._Games.Values)
            {
                if (game.Progress is { Total: > 0 } progress)
                {
                    this._AccountUnlocked += Math.Min(progress.Unlocked, progress.Total);
                    this._AccountTotal += progress.Total;
                    this._GamesWithProgress++;
                }
                this._TypeCounts[game.Type] = this._TypeCounts.TryGetValue(game.Type, out int count) ? count + 1 : 1;
                if (IsCompleted(game) == true)
                {
                    this._CompletedCount++;
                }
                if (HasNoAchievements(game) == true)
                {
                    this._NoAchievementsCount++;
                }
            }
        }

        private void ResumeSchedules()
        {
            try
            {
                string directory = SAM.UI.AppPaths.Schedules;
                if (Directory.Exists(directory) == false)
                {
                    return;
                }

                ulong accountId = this._SteamClient.SteamUser.GetSteamId();

                // A queued schedule whose turn came while SAM was closed starts now.
                try
                {
                    SAM.Game.ScheduleControl.KeepQueueMoving(accountId);
                }
                catch (Exception e) when (e is TimeoutException || SAM.Game.ScheduleFiles.IsFileProblem(e))
                {
                    // It starts the next time the queue is checked.
                }

                string prefix = accountId.ToString(CultureInfo.InvariantCulture) + "_";
                foreach (var path in Directory.GetFiles(directory, prefix + "*.xml"))
                {
                    string suffix = Path.GetFileNameWithoutExtension(path).Substring(prefix.Length);
                    if (uint.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out uint gameId) == false ||
                        gameId == 0 ||
                        IsScheduleActive(path) == false)
                    {
                        continue;
                    }

                    if (SAM.Game.ScheduleControl.IsScheduleOpen(accountId, gameId) == true)
                    {
                        continue;
                    }

                    try
                    {
                        Process.Start("SAM.Game.exe", gameId.ToString(CultureInfo.InvariantCulture));
                    }
                    catch (Win32Exception)
                    {
                        // Leave it; the schedule still resumes when the game is opened manually.
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Auto-resume is best effort.
            }
        }

        // Reads the schedule file written by SAM.Game: <AchievementSchedule> with <Active>,
        // <Position> and <Items><ScheduledAchievement/>...</Items>.
        private static bool IsScheduleActive(string path)
        {
            try
            {
                using var reader = XmlReader.Create(path, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                });
                var navigator = new XPathDocument(reader).CreateNavigator();
                bool active = navigator.SelectSingleNode("/AchievementSchedule/Active")?.ValueAsBoolean == true;
                int position = navigator.SelectSingleNode("/AchievementSchedule/Position")?.ValueAsInt ?? 0;
                int count = Convert.ToInt32(navigator.Evaluate("count(/AchievementSchedule/Items/ScheduledAchievement)"), CultureInfo.InvariantCulture);
                return active == true && position < count;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is XmlException || e is FormatException || e is InvalidCastException)
            {
                return false;
            }
        }

        private void OnAppDataChanged(APITypes.AppDataChanged param)
        {
            if (param.Result == false)
            {
                return;
            }

            if (this._Games.TryGetValue(param.Id, out var game) == false)
            {
                return;
            }

            game.Name = this._SteamClient.SteamApps001.GetAppData(game.Id, "name");
            game.ImageUrl = null; // app data changed; resolve the logo's addresses again
            game.ImageUrls = null;
            this._SortedGamesDirty = true;

            this.AddGameToLogoQueue(game);
            this.DownloadNextLogo();
        }

        private static string GameListCachePath
        {
            get
            {
                SAM.UI.AppPaths.MigrateLegacy();
                return SAM.UI.AppPaths.GameListCache;
            }
        }

        // Downloads games.xml with a conditional request against a local cache, so an unchanged
        // list is not downloaded again, and the cached copy is used when the server is unreachable.
        // Runs on the list worker thread.
        private static byte[] DownloadGameList()
        {
            string cachePath = GameListCachePath;
            string metaPath = cachePath + ".meta";

            byte[] cached = null;
            string etag = null;
            string lastModified = null;
            try
            {
                if (File.Exists(cachePath) == true)
                {
                    cached = File.ReadAllBytes(cachePath);
                    if (File.Exists(metaPath) == true)
                    {
                        var lines = File.ReadAllLines(metaPath);
                        etag = lines.Length > 0 && lines[0].Length > 0 ? lines[0] : null;
                        lastModified = lines.Length > 1 && lines[1].Length > 0 ? lines[1] : null;
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                cached = null;
            }

            using HttpRequestMessage request = new(HttpMethod.Get, GameListUri);
            if (cached != null)
            {
                if (etag != null)
                {
                    request.Headers.TryAddWithoutValidation("If-None-Match", etag);
                }
                if (lastModified != null)
                {
                    request.Headers.TryAddWithoutValidation("If-Modified-Since", lastModified);
                }
            }

            HttpResponseMessage response;
            try
            {
                response = Http.Client.SendAsync(request).GetAwaiter().GetResult();
            }
            catch (Exception e) when (cached != null && (e is HttpRequestException || e is TaskCanceledException))
            {
                return cached; // offline: fall back to the last good list
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.NotModified && cached != null)
                {
                    return cached;
                }

                if (response.IsSuccessStatusCode == false && cached != null)
                {
                    return cached;
                }

                response.EnsureSuccessStatusCode();
                var bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                    string temporary = cachePath + ".tmp";
                    File.WriteAllBytes(temporary, bytes);
                    if (File.Exists(cachePath) == true)
                    {
                        File.Replace(temporary, cachePath, null);
                    }
                    else
                    {
                        File.Move(temporary, cachePath);
                    }
                    File.WriteAllLines(metaPath, new[]
                    {
                        response.Headers.ETag?.ToString() ?? "",
                        response.Content.Headers.LastModified?.ToString("R", CultureInfo.InvariantCulture) ?? "",
                    });
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // Caching is best effort.
                }

                return bytes;
            }
        }

        private void DoDownloadList(object sender, DoWorkEventArgs e)
        {
            var worker = (BackgroundWorker)sender;

            byte[] bytes = DownloadGameList();

            List<KeyValuePair<uint, string>> pairs = new();
            using (MemoryStream stream = new(bytes, false))
            {
                XPathDocument document = new(stream);
                var navigator = document.CreateNavigator();
                var nodes = navigator.Select("/games/game");
                while (nodes.MoveNext() == true)
                {
                    string type = nodes.Current.GetAttribute("type", "");
                    if (string.IsNullOrEmpty(type) == true)
                    {
                        type = "normal";
                    }
                    pairs.Add(new((uint)nodes.Current.ValueAsLong, type));
                }
            }

            // UI controls and _Games must only be touched on the UI thread: report progress and
            // return the owned games as the result, merged in OnDownloadList.
            worker.ReportProgress(0, "Checking which games you own...");
            HashSet<uint> seen = new();
            List<GameInfo> games = new();
            foreach (var kv in pairs)
            {
                if (seen.Add(kv.Key) == false)
                {
                    continue;
                }

                var info = this.TryCreateGame(kv.Key, kv.Value);
                if (info != null)
                {
                    games.Add(info);
                }
            }

            e.Result = games;
        }

        private void OnDownloadListProgress(object sender, ProgressChangedEventArgs e)
        {
            if (e.UserState is string status)
            {
                this._PickerStatusLabel.Text = status;
            }
        }

        private void OnDownloadList(object sender, RunWorkerCompletedEventArgs e)
        {
            if (e.Error != null || e.Cancelled == true)
            {
                this.AddDefaultGames();
                if (e.Error != null)
                {
                    SAM.UI.ThemedMessageBox.Show(e.Error.ToString(), "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else if (e.Result is List<GameInfo> games)
            {
                foreach (var info in games)
                {
                    if (this._Games.ContainsKey(info.Id) == false)
                    {
                        this._Games.Add(info.Id, info);
                    }
                }
                this._SortedGamesDirty = true;
            }

            this.RefreshGames();
            this._RefreshGamesButton.Enabled = true;
            this.DownloadNextLogo();
        }

        private void RefreshGames()
        {
            var nameSearch = this._SearchBox.Text.Trim().Length > 0
                ? this._SearchBox.Text.Trim()
                : null;

            var wantNormals = this._FilterGamesMenuItem.Checked == true;
            var wantDemos = this._FilterDemosMenuItem.Checked == true;
            var wantMods = this._FilterModsMenuItem.Checked == true;
            var wantJunk = this._FilterJunkMenuItem.Checked == true;

            if (this._SortedGamesDirty == true)
            {
                foreach (var game in this._Games.Values)
                {
                    game.Progress = this._Progress.TryGetValue(game.Id, out var progress) ? progress : null;
                }
                var sort = this._Sort;
                this._SortedGames = this._Games.Values.ToList();
                this._SortedGames.Sort((a, b) =>
                {
                    int result = LibrarySorting.Compare(a.Name, a.Progress, b.Name, b.Progress, sort);
                    return result != 0 ? result : a.Id.CompareTo(b.Id);
                });
                this._SortedGamesDirty = false;
            }

            // Progress is kept up to date for every game (see OnProgressChanged) whether or not
            // the list was re-sorted, so the completed and no-achievements filters can rely on it.
            bool hideCompleted = this._HideCompleted;
            bool hideNoAchievements = this._HideNoAchievements;
            int completedHidden = 0;
            int noAchievementsHidden = 0;

            // A search of digits is also an app ID: that game is shown even when a chip or a
            // hide option would hide it, and Enter opens it.
            uint? searchId = SearchedAppId(nameSearch);
            GameInfo exactMatch = null;

            this._FilteredGames.Clear();
            foreach (var info in this._SortedGames)
            {
                info.FilteredIndex = -1;
                if (searchId == info.Id)
                {
                    exactMatch = info;
                    info.FilteredIndex = this._FilteredGames.Count;
                    this._FilteredGames.Add(info);
                    continue;
                }

                if (nameSearch != null &&
                    info.Name.IndexOf(nameSearch, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                bool wanted = info.Type switch
                {
                    "normal" => wantNormals,
                    "demo" => wantDemos,
                    "mod" => wantMods,
                    "junk" => wantJunk,
                    _ => true,
                };
                if (wanted == false)
                {
                    continue;
                }

                if (hideCompleted == true && IsCompleted(info) == true)
                {
                    completedHidden++;
                    continue;
                }

                if (hideNoAchievements == true && HasNoAchievements(info) == true)
                {
                    noAchievementsHidden++;
                    continue;
                }

                info.FilteredIndex = this._FilteredGames.Count;
                this._FilteredGames.Add(info);
            }

            this._GameGrid.SetItems(this._FilteredGames);
            this.CountGames();
            this.UpdateFilterCounts();
            string status = this._FilteredGames.Count == this._Games.Count
                ? $"{this._Games.Count:N0} games"
                : $"{this._FilteredGames.Count:N0} of {this._Games.Count:N0} games";
            var hidden = new List<string>();
            if (completedHidden > 0)
            {
                hidden.Add($"{completedHidden:N0} completed");
            }
            if (noAchievementsHidden > 0)
            {
                hidden.Add($"{noAchievementsHidden:N0} without achievements");
            }
            if (hidden.Count > 0)
            {
                status += $" ({string.Join(", ", hidden)} hidden)";
            }
            if (searchId.HasValue == true && exactMatch == null)
            {
                status += $"  ·  Press Enter to open app {searchId.Value}";
            }
            this._PickerStatusLabel.Text = status;

            if (exactMatch != null)
            {
                this._GameGrid.SelectedIndex = exactMatch.FilteredIndex;
            }
            else if (this._FilteredGames.Count > 0)
            {
                this._GameGrid.SelectedIndex = 0;
            }
        }

        // The app ID a search stands for: digits only, not 0.
        internal static uint? SearchedAppId(string search) =>
            search != null &&
            uint.TryParse(search, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) == true &&
            id > 0
                ? id
                : null;

        // Enter in the search box: the selected game, or an app ID that isn't in the list,
        // which opens it the way Add game does.
        private void OnSearchEnter()
        {
            uint? id = SearchedAppId(this._SearchBox.Text.Trim());
            if (id.HasValue == true && this._Games.ContainsKey(id.Value) == false)
            {
                string error = this.TryAddGame(id.Value.ToString(CultureInfo.InvariantCulture));
                if (error != null)
                {
                    this.ShowHeaderMessage(error);
                }
                return;
            }
            this.OnActivateGame(this, EventArgs.Empty);
        }

        // Queue logos for the cards in (and just around) the view.
        private void OnGridVisibleRangeChanged(object sender, EventArgs e)
        {
            int first = this._GameGrid.VisibleFirst;
            int last = this._GameGrid.VisibleLast;
            if (first < 0)
            {
                return;
            }

            for (int i = first; i <= last && i < this._FilteredGames.Count; i++)
            {
                var info = this._FilteredGames[i];
                if (info.ImageIndex <= 0)
                {
                    this.AddGameToLogoQueue(info);
                }
            }
            this.DownloadNextLogo();
        }

        private async void DownloadLogo(GameInfo info)
        {
            var imageUrl = info.ImageUrl;
            var imageUrls = info.ImageUrls;
            this._LogosAttempted.Add(imageUrl);

            Bitmap bitmap = null;
            bool transient = true;
            var logoSize = this._LogoImageList.ImageSize;
            try
            {
                // Disk cache first, then the network; decoding and resizing happen on a worker
                // thread. The await resumes on the UI thread.
                (bitmap, transient) = await Task.Run(() => LogoCache.LoadAsync(imageUrls, logoSize));
            }
            catch (Exception)
            {
                bitmap?.Dispose();
                bitmap = null;
            }
            finally
            {
                this._ActiveLogoDownloads--;
            }

            if (this.IsDisposed == true || this.Disposing == true)
            {
                bitmap?.Dispose();
                return;
            }

            if (bitmap == null && transient == true)
            {
                // Failed for now: the card keeps its letter tile, and the logo is asked for again
                // when the card is next shown a while from now.
                this._LogosAttempted.Remove(imageUrl);
                this._LogosAttempting.Remove(imageUrl);
                this._LogoRetryAt[imageUrl] = DateTime.UtcNow + LogoRetryAfter;
            }

            if (bitmap != null)
            {
                if (this._Games.TryGetValue(info.Id, out var gameInfo) == true)
                {
                    int imageIndex;
                    if (this._FreeLogoSlots.Count > 0)
                    {
                        imageIndex = this._FreeLogoSlots.Pop();
                        this._Logos[imageIndex] = bitmap;
                    }
                    else
                    {
                        imageIndex = this._Logos.Count;
                        this._Logos.Add(bitmap);
                    }
                    this._LoadedLogos++;
                    this._LogoIndexByUrl[imageUrl] = imageIndex;
                    gameInfo.ImageIndex = imageIndex;
                    this._GameGrid.InvalidateItem(gameInfo.FilteredIndex); // just that card
                    this.TrimLogos();
                }
                else
                {
                    bitmap.Dispose();
                }
            }

            this.DownloadNextLogo();
        }

        // Releases logos for games well away from the view once too many are loaded.
        private void TrimLogos()
        {
            int first = this._GameGrid.VisibleFirst;
            int last = this._GameGrid.VisibleLast;
            // A big screen showing many cards gets a proportionally bigger budget.
            int budget = Math.Max(MaxLoadedLogos, (last - first + 1) * 8);
            if (this._LoadedLogos <= budget || first < 0)
            {
                return;
            }
            int margin = Math.Max(50, (last - first + 1) * 3);
            int keepFirst = first - margin;
            int keepLast = last + margin;

            // Logos still needed near the view stay, even when another (far) game shares one.
            var needed = new HashSet<int>();
            var far = new List<GameInfo>();
            foreach (var info in this._Games.Values)
            {
                if (info.ImageIndex <= 0)
                {
                    continue;
                }
                if (info.FilteredIndex >= keepFirst && info.FilteredIndex <= keepLast && info.FilteredIndex >= 0)
                {
                    needed.Add(info.ImageIndex);
                }
                else
                {
                    far.Add(info);
                }
            }

            foreach (var info in far)
            {
                int index = info.ImageIndex;
                if (needed.Contains(index) == true)
                {
                    continue;
                }
                info.ImageIndex = 0;
                var bitmap = this._Logos[index];
                if (bitmap != null)
                {
                    this._Logos[index] = null;
                    bitmap.Dispose();
                    this._FreeLogoSlots.Push(index);
                    this._LoadedLogos--;
                }
                if (string.IsNullOrEmpty(info.ImageUrl) == false)
                {
                    // Lets it be queued (from the disk cache) again when it comes back into view.
                    this._LogoIndexByUrl.Remove(info.ImageUrl);
                    this._LogosAttempted.Remove(info.ImageUrl);
                    this._LogosAttempting.Remove(info.ImageUrl);
                }
            }

            // Logos no game uses any more (the list was refreshed or replaced).
            if (this._LoadedLogos > budget)
            {
                var referenced = new HashSet<int>();
                foreach (var info in this._Games.Values)
                {
                    referenced.Add(info.ImageIndex);
                }
                foreach (var pair in new List<KeyValuePair<string, int>>(this._LogoIndexByUrl))
                {
                    int index = pair.Value;
                    if (index <= 0 || referenced.Contains(index) == true || this._Logos[index] == null)
                    {
                        continue;
                    }
                    this._Logos[index].Dispose();
                    this._Logos[index] = null;
                    this._FreeLogoSlots.Push(index);
                    this._LoadedLogos--;
                    this._LogoIndexByUrl.Remove(pair.Key);
                    this._LogosAttempted.Remove(pair.Key);
                    this._LogosAttempting.Remove(pair.Key);
                }
            }
        }

        private void DownloadNextLogo()
        {
            while (this._ActiveLogoDownloads < MaxConcurrentLogoDownloads && this._LogoQueue.Count > 0)
            {
                var info = this._LogoQueue.Dequeue();

                if (info.FilteredIndex < 0 || this._GameGrid.IsIndexInView(info.FilteredIndex) == false)
                {
                    // Scrolled away or filtered out; it is queued again when it comes back into view.
                    this._LogosAttempting.Remove(info.ImageUrl);
                    continue;
                }

                this._ActiveLogoDownloads++;
                this.DownloadLogo(info);
            }

            // Only touch the status bar when something changed; updating it on every call made it
            // re-layout constantly while scrolling.
            int pending = this._ActiveLogoDownloads + this._LogoQueue.Count;
            string text = $"loading {pending} images";
            if (this._DownloadStatusLabel.Text != text)
            {
                this._DownloadStatusLabel.Text = text;
            }
            // Available (not Visible): the status strip itself may be hidden.
            if (this._DownloadStatusLabel.Available != pending > 0)
            {
                this._DownloadStatusLabel.Available = pending > 0;
            }
        }

        // Every address worth trying for a game's logo, best first: its small capsule (in Steam's
        // language, then English), its community logo, then its store header at Steam's newer and
        // its classic address, which most games have even when the app data names no logo.
        private string[] GetGameImageUrls(uint id)
        {
            var urls = new List<string>();
            void Add(string url)
            {
                if (urls.Contains(url) == false)
                {
                    urls.Add(url);
                }
            }

            // Read once: this used to be a native call for every game drawn.
            var currentLanguage = this._CurrentLanguage ??= this._SteamClient.SteamApps008.GetCurrentGameLanguage();

            string candidate = this._SteamClient.SteamApps001.GetAppData(id, _($"small_capsule/{currentLanguage}"));
            if (string.IsNullOrEmpty(candidate) == false)
            {
                Add(_($"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{id}/{candidate}"));
            }

            if (currentLanguage != "english")
            {
                candidate = this._SteamClient.SteamApps001.GetAppData(id, "small_capsule/english");
                if (string.IsNullOrEmpty(candidate) == false)
                {
                    Add(_($"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{id}/{candidate}"));
                }
            }

            candidate = this._SteamClient.SteamApps001.GetAppData(id, "logo");
            if (string.IsNullOrEmpty(candidate) == false)
            {
                Add(_($"https://cdn.steamstatic.com/steamcommunity/public/images/apps/{id}/{candidate}.jpg"));
            }

            Add(_($"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{id}/header.jpg"));
            Add(_($"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/header.jpg"));
            return urls.ToArray();
        }

        private void AddGameToLogoQueue(GameInfo info)
        {
            if (info.ImageIndex > 0)
            {
                return;
            }

            // Resolve the addresses once per game instead of making up to three native
            // GetAppData calls every time the item is redrawn.
            if (info.ImageUrls == null)
            {
                info.ImageUrls = this.GetGameImageUrls(info.Id);
                info.ImageUrl = info.ImageUrls[0];
            }
            var imageUrl = info.ImageUrl;

            if (this._LogoRetryAt.TryGetValue(imageUrl, out var retryAt) == true)
            {
                if (DateTime.UtcNow < retryAt)
                {
                    return; // failed a moment ago: the letter tile stays for now
                }
                this._LogoRetryAt.Remove(imageUrl);
            }

            if (this._LogoIndexByUrl.TryGetValue(imageUrl, out int imageIndex) == true)
            {
                info.ImageIndex = imageIndex;
                this._GameGrid.InvalidateItem(info.FilteredIndex);
            }
            else if (
                this._LogosAttempting.Contains(imageUrl) == false &&
                this._LogosAttempted.Contains(imageUrl) == false)
            {
                this._LogosAttempting.Add(imageUrl);
                this._LogoQueue.Enqueue(info);
            }
        }

        private bool OwnsGame(uint id)
        {
            return this._SteamClient.SteamApps008.IsSubscribedApp(id);
        }

        private GameInfo TryCreateGame(uint id, string type)
        {
            if (this.OwnsGame(id) == false)
            {
                return null;
            }

            GameInfo info = new(id, type);
            info.Name = this._SteamClient.SteamApps001.GetAppData(info.Id, "name");
            return info;
        }

        private void AddGame(uint id, string type)
        {
            if (this._Games.ContainsKey(id) == true)
            {
                return;
            }

            var info = this.TryCreateGame(id, type);
            if (info == null)
            {
                return;
            }

            this._Games.Add(id, info);
            this._SortedGamesDirty = true;
        }

        private void AddGames()
        {
            this._Games.Clear();
            this._SortedGamesDirty = true;
            this._RefreshGamesButton.Enabled = false;
            this._PickerStatusLabel.Text = "Loading your library...";
            this._ListWorker.RunWorkerAsync();
        }

        private void AddDefaultGames()
        {
            this.AddGame(480, "normal"); // Spacewar
        }

        private void OnTimer(object sender, EventArgs e)
        {
            this._CallbackTimer.Enabled = false;
            this._SteamClient.RunCallbacks(false);
            this._CallbackTimer.Enabled = true;
        }

        private void OnActivateGame(object sender, EventArgs e)
        {
            var index = this._GameGrid.SelectedIndex;
            if (index < 0 || index >= this._FilteredGames.Count)
            {
                return;
            }

            var info = this._FilteredGames[index];
            if (info == null)
            {
                return;
            }

            try
            {
                Process.Start("SAM.Game.exe", info.Id.ToString(CultureInfo.InvariantCulture));
            }
            catch (Win32Exception)
            {
                SAM.UI.ThemedMessageBox.Show(
                    this,
                    "Failed to start SAM.Game.exe.",
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void OnRefresh(object sender, EventArgs e)
        {
            this._AddGameTextBox.Text = "";
            this.AddGames();
        }

        private void OnAddGame(object sender, EventArgs e)
        {
            uint id;

            if (uint.TryParse(this._AddGameTextBox.Text, out id) == false)
            {
                SAM.UI.ThemedMessageBox.Show(
                    this,
                    "Please enter a valid game ID.",
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            if (this.OwnsGame(id) == false)
            {
                SAM.UI.ThemedMessageBox.Show(this, "You don't own that game.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            while (this._LogoQueue.Count > 0)
            {
                // clear the download queue because we will be showing only one app
                var logo = this._LogoQueue.Dequeue();
                this._LogosAttempted.Remove(logo.ImageUrl);
            }

            this._AddGameTextBox.Text = "";
            this._Games.Clear();
            this._SortedGamesDirty = true;
            this.AddGame(id, "normal");
            this._FilterGamesMenuItem.Checked = true;
            this.RefreshGames();
            this.DownloadNextLogo();
        }

        private void OnSearchKeyUp(object sender, KeyEventArgs e)
        {
            this._SearchTimer.Stop();
            this._SearchTimer.Start();
        }

        private void OnFilterUpdate(object sender, EventArgs e)
        {
            this.RefreshGames();
        }
    }
}

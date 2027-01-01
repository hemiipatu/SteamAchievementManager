using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using SAM.Game;
using SAM.Picker;
using SAM.UI;

namespace SAM.Screenshots
{
    // Opens SAM's library and game windows on the made-up data, steps through them and saves
    // a PNG of each view. Usage: SamScreenshots.exe [output folder] [dark]
    // (default: docs\images in the repository). With "dark", the same views in dark mode. See take.sh.
    internal static class Program
    {
        private static string _Output;
        private static ThemeMode _Mode = ThemeMode.Light;
        private static readonly List<string> _Saved = new();

        [STAThread]
        private static int Main(string[] args)
        {
            _Output = Path.GetFullPath(args.Length > 0
                ? args[0]
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\docs\images"));

            if (args.Contains("dark"))
            {
                _Mode = ThemeMode.Dark;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.AddMessageFilter(new IgnoreMouse());

            // Never move anything from a real SAM's old per-user folder into the demo.
            typeof(AppPaths).GetField("_Migrated", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
            DemoFiles.Prepare();
            DemoHttp.Install();
            Theme.Initialize();
            Theme.SetMode(_Mode);

            Exception failure = null;
            var start = new Timer { Interval = 1 };
            start.Tick += async (sender, e) =>
            {
                start.Stop();
                try
                {
                    await RunAsync();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Application.ExitThread();
                }
            };
            start.Start();
            Application.Run();

            foreach (var file in _Saved)
            {
                Console.WriteLine("saved " + file);
            }
            if (failure != null)
            {
                Console.Error.WriteLine(failure);
                return 1;
            }
            return 0;
        }

        // Keeps whatever the mouse pointer happens to rest on from being highlighted in the pictures.
        private sealed class IgnoreMouse : IMessageFilter
        {
            private const int WM_NCMOUSEMOVE = 0x00A0;
            private const int WM_MOUSEMOVE = 0x0200;

            public bool PreFilterMessage(ref Message m) => m.Msg == WM_MOUSEMOVE || m.Msg == WM_NCMOUSEMOVE;
        }

        private static async Task RunAsync()
        {
            // --- The library
            var client = new API.Client();
            client.Initialize(0);
            var picker = new GamePicker(client) { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            picker.Show();
            await WaitUntil(() => PickerIdle(picker), "the library to load");
            // The first launch: the welcome card above the filters.
            Field<GameGrid>(picker, "_GameGrid").Focus();
            await Settle();
            Save(WindowCapture.Capture(picker), @"gallery\welcome.png");
            Find<ModernButton>(picker, b => b.Text == "Got it").PerformClick();

            // Show the games without achievements (hidden by default) so their badge is in the picture.
            SetCheck(picker, "Games without achievements", false);
            Field<GameGrid>(picker, "_GameGrid").Focus();
            await Settle();
            Save(WindowCapture.Capture(picker), "games-list.png");

            // Hide completed and Hide no achievements, sorted by completion, with the sort menu open
            SetCheck(picker, "Completed games", true);
            SetCheck(picker, "Games without achievements", true);
            await ChooseSort(picker, LibrarySort.ProgressDescending);
            var size = picker.Size;
            picker.Height += 330; // room for the menu under Sort by
            SortButton(picker).PerformClick();
            await Settle();
            var flyout = OpenFlyout();
            Save(WindowCapture.Capture(picker, flyout), @"gallery\sort-and-hide.png");
            flyout.HideFlyout();
            picker.Size = size;
            await Settle();
            SetCheck(picker, "Completed games", false);
            SetCheck(picker, "Games without achievements", false);
            await ChooseSort(picker, LibrarySort.NameAscending);
            await WaitUntil(() => PickerIdle(picker), "the library's art");

            if (_Mode == ThemeMode.Light)
            {
                Theme.SetMode(ThemeMode.Dark);
                await Settle();
                Save(WindowCapture.Capture(picker), @"gallery\dark-games.png");
                Theme.SetMode(_Mode);
                await Settle();
            }

            // --- A game's achievements and statistics
            var manager = await OpenGame(DemoData.ShownGame, new Point(80, 70));
            Save(WindowCapture.Capture(manager), "game-achievements.png");

            // Two changes waiting to be committed: the first locked achievement ticked, the first
            // unlocked one unticked.
            var achievements = Field<List<SAM.Game.Stats.AchievementInfo>>(manager, "_Achievements");
            var toUnlock = achievements.First(info => info.IsAchieved == false && info.CanUnlock && (info.Permission & 3) == 0);
            var toLock = achievements.Last(info => info.IsAchieved && (info.Permission & 3) == 0);
            toUnlock.Wanted = true;
            toLock.Wanted = false;
            Invoke(manager, "GetAchievements");
            await Settle();
            Save(WindowCapture.Capture(manager), @"gallery\pending-changes.png");
            toUnlock.Wanted = false;
            toLock.Wanted = true;
            Invoke(manager, "GetAchievements");

            Field<TabControl>(manager, "_MainTabControl").SelectedIndex = 1;
            await Settle();
            Save(WindowCapture.Capture(manager), @"gallery\game-statistics.png");
            Field<TabControl>(manager, "_MainTabControl").SelectedIndex = 0;

            if (_Mode == ThemeMode.Light)
            {
                Theme.SetMode(ThemeMode.Dark);
                await Settle();
                Save(WindowCapture.Capture(manager), @"gallery\dark-game.png");
                Theme.SetMode(_Mode);
                await Settle();
            }

            // The Schedule tab, before a profile is chosen
            Field<TabControl>(manager, "_MainTabControl").SelectedIndex = 2;
            await Settle();
            var schedule = Field<SchedulePanel>(manager, "_SchedulePanel");
            Save(WindowCapture.Capture(manager), @"gallery\schedule.png");

            // ... and with another (made-up) player's unlock times loaded
            Field<SearchBox>(schedule, "_Profile").Text = DemoData.SourceProfileUrl;
            typeof(SchedulePanel).GetMethod("OnLoadPlayer", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(schedule, new object[] { schedule, EventArgs.Empty });
            await WaitUntil(() => Field<AchievementSchedule>(schedule, "_Schedule") != null, "the schedule preview");
            await Task.Delay(1500); // its icons
            Save(WindowCapture.Capture(manager), "schedule-preview.png");

            // --- A game Steam has no achievements or stats for
            var empty = await OpenGame(DemoData.NoStatsGame, new Point(120, 100));
            Save(WindowCapture.Capture(empty), @"gallery\no-achievements.png");

            // --- The Schedules tab, over a few made-up schedules in every state
            DemoSchedules.Write();
            picker.Activate();
            picker.ShowSchedules();
            var schedules = Field<SchedulesView>(picker, "_Schedules");
            typeof(SchedulesView).GetMethod("RefreshList", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(schedules, null);
            // The first queued game selected, so its actions show.
            var list = Field<ModernGrid>(schedules, "_List");
            list.ClearSelection();
            list.Rows[1].Selected = true;
            list.CurrentCell = list.Rows[1].Cells[1];
            list.Focus();
            await Settle();
            Save(WindowCapture.Capture(picker), "schedules.png");

            // --- Waiting for Steam (shown at start when Steam isn't running)
            using (var wait = new SteamWaitWindow(() => null) { StartPosition = FormStartPosition.Manual, Location = new Point(200, 200) })
            {
                wait.Show();
                await Settle();
                Save(WindowCapture.Capture(wait), @"gallery\steam-waiting.png");
            }
        }

        private static async Task<Manager> OpenGame(uint id, Point location)
        {
            var client = new API.Client();
            client.Initialize(id);
            var manager = new Manager(id, client) { StartPosition = FormStartPosition.Manual, Location = location };
            manager.Show();
            await WaitUntil(
                () => Field<bool>(manager, "_InputEnabled") &&
                    Field<string>(manager, "_DownloadStatus") == null,
                "the game to load");
            await Settle();
            return manager;
        }

        private static void Invoke(object owner, string method) =>
            owner.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, null);

        private static void SetCheck(Control root, string text, bool value) =>
            Find<CheckBox>(root, box => box.Text == text).Checked = value;

        private static ModernButton SortButton(GamePicker picker) =>
            Find<ModernButton>(picker, b => b.AccessibleName?.StartsWith("Sort by", StringComparison.Ordinal) == true);

        private static async Task ChooseSort(GamePicker picker, LibrarySort sort)
        {
            SortButton(picker).PerformClick();
            await Settle();
            var flyout = OpenFlyout();
            Find<ModernButton>(flyout, b => b.Text == LibrarySorting.Label(sort)).PerformClick();
            await Settle();
        }

        private static Flyout OpenFlyout() =>
            Application.OpenForms.OfType<Flyout>().Single(form => form.Visible);

        private static bool PickerIdle(GamePicker picker) =>
            Field<bool>(picker, "_LibraryLoading") == false &&
            Field<int>(picker, "_ActiveLogoDownloads") == 0 &&
            Field<Queue<GameInfo>>(picker, "_LogoQueue").Count == 0;

        // Lets animations (fades, chips, flyouts) finish before a capture.
        private static Task Settle() => Task.Delay(700);

        private static async Task WaitUntil(Func<bool> condition, string what)
        {
            var clock = Stopwatch.StartNew();
            while (condition() == false)
            {
                if (clock.Elapsed > TimeSpan.FromSeconds(30))
                {
                    throw new TimeoutException("Timed out waiting for " + what + ".");
                }
                await Task.Delay(100);
            }
        }

        private static T Field<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);

        private static T Find<T>(Control root, Func<T, bool> match)
            where T : Control
        {
            foreach (Control child in root.Controls)
            {
                if (child is T found && match(found) == true)
                {
                    return found;
                }
                var deeper = Find(child, match);
                if (deeper != null)
                {
                    return deeper;
                }
            }
            return null;
        }

        private static void Save(Bitmap capture, string name)
        {
            using (capture)
            using (var image = WindowCapture.WithoutFrame(capture))
            {
                string path = Path.Combine(_Output, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                image.Save(path, ImageFormat.Png);
                _Saved.Add(path);
            }
        }
    }
}

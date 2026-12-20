using System;
using System.IO;

namespace SAM.UI
{
    // Everything SAM saves lives in its own folder, so the folder is portable: copy or move it and
    // the settings, schedules and caches go with it. Inside it:
    //   data\    your settings and schedules (kept when updating SAM)
    //   cache\   downloaded game list, icons and logos (safe to delete; fetched again)
    // The program files sit at the top, so an update just replaces those.
    internal static class AppPaths
    {
        public static string Root => AppDomain.CurrentDomain.BaseDirectory;

        public static string Data => Path.Combine(Root, "data");

        public static string Schedules => Migrated(Path.Combine(Data, "schedules"));

        public static string ThemeSetting => Path.Combine(Data, "theme.txt");

        public static string LibrarySortSetting => Path.Combine(Data, "library-sort.txt");

        public static string HideCompletedSetting => Path.Combine(Data, "hide-completed.txt");

        public static string HideNoAchievementsSetting => Path.Combine(Data, "hide-no-achievements.txt");

        public static string GroupBySetSetting => Path.Combine(Data, "group-by-dlc.txt");

        // Set once the Library's welcome card has been closed.
        public static string WelcomeSeenSetting => Path.Combine(Data, "welcome-seen.txt");

        // Window sizes ("width,height,max|normal") and the last tab each window showed.
        public static string LibraryWindowSetting => Path.Combine(Data, "library-window.txt");
        public static string LibraryTabSetting => Path.Combine(Data, "library-tab.txt");
        public static string GameWindowSetting => Path.Combine(Data, "game-window.txt");
        public static string GameTabSetting => Path.Combine(Data, "game-tab.txt");

        public static string GameListCache => Path.Combine(Root, "cache", "games.xml");

        // Where earlier builds saved data: the per-user AppData folder, and before the data
        // folder existed, loose in this folder.
        private static string Legacy => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SteamAchievementManager");

        private static bool _Migrated;

        // Call before reading the theme setting or the game list cache, so older copies are
        // picked up.
        public static void MigrateLegacy() => _ = Schedules;

        // On first use, moves older copies into place (never overwriting anything already there),
        // then removes the old folders once they are empty.
        private static string Migrated(string schedules)
        {
            if (_Migrated == false)
            {
                _Migrated = true;
                try
                {
                    // Loose in this folder (the previous portable layout).
                    MoveFiles(Path.Combine(Root, "schedules"), schedules);
                    MoveFile(Path.Combine(Root, "theme.txt"), ThemeSetting);
                    RemoveIfEmpty(Path.Combine(Root, "schedules"));

                    // The per-user AppData folder.
                    MoveFiles(Path.Combine(Legacy, "Schedules"), schedules);
                    MoveFile(Path.Combine(Legacy, "theme.txt"), ThemeSetting);
                    MoveFile(Path.Combine(Legacy, "games.xml"), GameListCache);
                    MoveFile(Path.Combine(Legacy, "games.xml.meta"), GameListCache + ".meta");
                    RemoveIfEmpty(Path.Combine(Legacy, "Schedules"));
                    RemoveIfEmpty(Legacy);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // the old copy stays where it is
                }
            }
            return schedules;
        }

        private static void MoveFiles(string from, string to)
        {
            if (Directory.Exists(from) == false)
            {
                return;
            }
            foreach (var file in Directory.GetFiles(from))
            {
                MoveFile(file, Path.Combine(to, Path.GetFileName(file)));
            }
        }

        private static void MoveFile(string from, string to)
        {
            try
            {
                if (File.Exists(from) == false || File.Exists(to) == true)
                {
                    return; // nothing to move, or the copy already in place wins
                }
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Move(from, to);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // left in place (another SAM window may be moving it right now)
            }
        }

        private static void RemoveIfEmpty(string directory)
        {
            if (Directory.Exists(directory) == true && Directory.GetFileSystemEntries(directory).Length == 0)
            {
                Directory.Delete(directory);
            }
        }
    }
}

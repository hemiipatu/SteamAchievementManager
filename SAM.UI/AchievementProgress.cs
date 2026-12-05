using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SAM.UI
{
    // How far through a game's achievements an account is.
    internal readonly struct GameProgress
    {
        public readonly int Unlocked;
        public readonly int Total;
        public readonly long Time; // unix seconds when this was recorded

        public GameProgress(int unlocked, int total, long time)
        {
            this.Unlocked = unlocked;
            this.Total = total;
            this.Time = time;
        }

        public double Percent => this.Total > 0 ? Math.Min(100.0, this.Unlocked * 100.0 / this.Total) : 0.0;

        // Every achievement unlocked (a game with none is never complete).
        public bool IsComplete => this.Total > 0 && this.Unlocked >= this.Total;
    }

    // Per-game achievement progress, without asking Steam about every game (that would show the
    // account as playing each one). It comes from two local caches:
    //   - Steam's own library cache (userdata\<account>\config\librarycache\achievement_progress.json),
    //     filled in for games you've looked at in the Steam library;
    //   - SAM's cache (cache\achievement-progress.txt), written by SAM.Game whenever it loads a
    //     game's achievements.
    // The newer entry wins. Games in neither have no known progress.
    internal static class AchievementProgress
    {
        private static readonly Regex JsonObject = new(@"\{[^{}]*\}", RegexOptions.Compiled);
        private static readonly Regex JsonNumber = new(@"""(\w+)""\s*:\s*(-?\d+(?:\.\d+)?)", RegexOptions.Compiled);

        public static string CachePath => Path.Combine(AppPaths.Root, "cache", "achievement-progress.txt");

        // Steam's cache for the account, or null if Steam isn't found.
        public static string SteamCachePath(string steamInstallPath, ulong steamId)
        {
            if (string.IsNullOrEmpty(steamInstallPath) == true || steamId == 0)
            {
                return null;
            }
            uint accountId = (uint)(steamId & 0xFFFFFFFF);
            return Path.Combine(
                steamInstallPath,
                "userdata",
                accountId.ToString(CultureInfo.InvariantCulture),
                "config",
                "librarycache",
                "achievement_progress.json");
        }

        public static Dictionary<uint, GameProgress> Load(string steamInstallPath, ulong steamId)
        {
            var result = new Dictionary<uint, GameProgress>();
            Merge(result, ReadSteamCache(SteamCachePath(steamInstallPath, steamId)));
            Merge(result, ReadSamCache(CachePath, steamId));
            return result;
        }

        private static void Merge(Dictionary<uint, GameProgress> into, Dictionary<uint, GameProgress> from)
        {
            foreach (var kv in from)
            {
                if (into.TryGetValue(kv.Key, out var existing) == false || kv.Value.Time >= existing.Time)
                {
                    into[kv.Key] = kv.Value;
                }
            }
        }

        public static Dictionary<uint, GameProgress> ReadSteamCache(string path)
        {
            try
            {
                return path != null && File.Exists(path) == true
                    ? ParseSteamCache(File.ReadAllText(path))
                    : new Dictionary<uint, GameProgress>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return new Dictionary<uint, GameProgress>();
            }
        }

        // achievement_progress.json is {"nVersion":N,"mapCache":[[appid,{...}],...]}; each entry's
        // object is flat, so its numbers are read directly rather than with a JSON library
        // (.NET Framework 4.8 doesn't ship one).
        public static Dictionary<uint, GameProgress> ParseSteamCache(string json)
        {
            var result = new Dictionary<uint, GameProgress>();
            if (string.IsNullOrEmpty(json) == true)
            {
                return result;
            }

            foreach (Match match in JsonObject.Matches(json))
            {
                var values = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (Match number in JsonNumber.Matches(match.Value))
                {
                    if (double.TryParse(number.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) == true)
                    {
                        values[number.Groups[1].Value] = value;
                    }
                }

                if (values.TryGetValue("appid", out double appId) == false ||
                    values.TryGetValue("unlocked", out double unlocked) == false ||
                    values.TryGetValue("total", out double total) == false ||
                    appId <= 0 || appId > uint.MaxValue || unlocked < 0 || total < 0)
                {
                    continue;
                }
                values.TryGetValue("cache_time", out double time);
                result[(uint)appId] = new GameProgress((int)unlocked, (int)total, (long)time);
            }
            return result;
        }

        // SAM's cache: one line per account and game, "steamid<TAB>appid<TAB>unlocked<TAB>total<TAB>time".
        public static Dictionary<uint, GameProgress> ReadSamCache(string path, ulong steamId)
        {
            var result = new Dictionary<uint, GameProgress>();
            foreach (var (id, app, progress) in ReadLines(path))
            {
                if (id == steamId)
                {
                    result[app] = progress;
                }
            }
            return result;
        }

        private static List<(ulong SteamId, uint AppId, GameProgress Progress)> ReadLines(string path)
        {
            var result = new List<(ulong, uint, GameProgress)>();
            string[] lines;
            try
            {
                if (File.Exists(path) == false)
                {
                    return result;
                }
                lines = File.ReadAllLines(path, Encoding.UTF8);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return result;
            }

            foreach (var line in lines)
            {
                var parts = line.Split('\t');
                if (parts.Length == 5 &&
                    ulong.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out ulong steamId) == true &&
                    uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint appId) == true &&
                    int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int unlocked) == true &&
                    int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int total) == true &&
                    long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long time) == true)
                {
                    result.Add((steamId, appId, new GameProgress(unlocked, total, time)));
                }
            }
            return result;
        }

        // Records a game's progress in SAM's cache. Best effort: several SAM.Game windows may write
        // at once, so it retries briefly and otherwise gives up quietly.
        public static void Record(ulong steamId, uint appId, int unlocked, int total) =>
            Record(CachePath, steamId, appId, unlocked, total, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        public static void Record(string path, ulong steamId, uint appId, int unlocked, int total, long time)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    {
                        string existing;
                        using (var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, leaveOpen: true))
                        {
                            existing = reader.ReadToEnd();
                        }

                        var output = new StringBuilder();
                        foreach (var line in existing.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var trimmed = line.TrimEnd('\r');
                            var parts = trimmed.Split('\t');
                            if (parts.Length >= 2 &&
                                parts[0] == steamId.ToString(CultureInfo.InvariantCulture) &&
                                parts[1] == appId.ToString(CultureInfo.InvariantCulture))
                            {
                                continue;
                            }
                            output.Append(trimmed).Append('\n');
                        }
                        output.Append(string.Join("\t",
                            steamId.ToString(CultureInfo.InvariantCulture),
                            appId.ToString(CultureInfo.InvariantCulture),
                            unlocked.ToString(CultureInfo.InvariantCulture),
                            total.ToString(CultureInfo.InvariantCulture),
                            time.ToString(CultureInfo.InvariantCulture))).Append('\n');

                        var bytes = new UTF8Encoding(false).GetBytes(output.ToString());
                        stream.SetLength(0);
                        stream.Write(bytes, 0, bytes.Length);
                    }
                    return;
                }
                catch (IOException)
                {
                    Thread.Sleep(50);
                }
                catch (UnauthorizedAccessException)
                {
                    return;
                }
            }
        }
    }

    internal enum LibrarySort
    {
        NameAscending,
        NameDescending,
        ProgressDescending,
        ProgressAscending,
    }

    internal static class LibrarySorting
    {
        public static string Label(LibrarySort sort) => sort switch
        {
            LibrarySort.NameDescending => "Name (Z to A)",
            LibrarySort.ProgressDescending => "Completion (highest first)",
            LibrarySort.ProgressAscending => "Completion (lowest first)",
            _ => "Name (A to Z)",
        };

        public static string ShortLabel(LibrarySort sort) => sort switch
        {
            LibrarySort.NameDescending => "Z to A",
            LibrarySort.ProgressDescending => "Most complete",
            LibrarySort.ProgressAscending => "Least complete",
            _ => "A to Z",
        };

        // Name sorts are case-insensitive. Progress sorts put games with a known percentage first
        // (ties by name, A to Z) and games without one (unknown, or no achievements) last, by name.
        public static int Compare(string nameA, GameProgress? progressA, string nameB, GameProgress? progressB, LibrarySort sort)
        {
            int byName = string.Compare(nameA, nameB, StringComparison.CurrentCultureIgnoreCase);
            switch (sort)
            {
                case LibrarySort.NameDescending:
                    return -byName;

                case LibrarySort.ProgressDescending:
                case LibrarySort.ProgressAscending:
                {
                    bool knownA = progressA.HasValue && progressA.Value.Total > 0;
                    bool knownB = progressB.HasValue && progressB.Value.Total > 0;
                    if (knownA != knownB)
                    {
                        return knownA ? -1 : 1;
                    }
                    if (knownA == true)
                    {
                        int byPercent = progressA.Value.Percent.CompareTo(progressB.Value.Percent);
                        if (byPercent != 0)
                        {
                            return sort == LibrarySort.ProgressDescending ? -byPercent : byPercent;
                        }
                    }
                    return byName;
                }

                default:
                    return byName;
            }
        }

        public static LibrarySort Parse(string text) =>
            Enum.TryParse(text?.Trim(), out LibrarySort sort) == true && Enum.IsDefined(typeof(LibrarySort), sort) == true
                ? sort
                : LibrarySort.NameAscending;
    }
}

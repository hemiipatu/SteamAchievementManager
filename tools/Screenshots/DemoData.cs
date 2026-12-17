using System;
using System.Collections.Generic;
using System.Linq;

namespace SAM.Screenshots
{
    // The made-up library the screenshots show. Every game, achievement and number here is
    // invented; app IDs are far above any real Steam app's, so nothing points at a real game.
    internal static class DemoData
    {
        // Made-up accounts: account numbers far above any Steam has given out, so the IDs shown
        // (the Schedule tab prints the source player's) belong to no one.
        public const ulong SteamId = 76561197960265728UL + 4000000001UL;

        internal sealed class Game
        {
            public uint Id;
            public string Name;
            public string Type = "normal";
            public bool HasArt = true;   // false: Steam has no art, so it keeps its letter tile
            public int? Unlocked;        // null: progress not known yet
            public int Total;
            public int Hue;              // for its made-up art
        }

        private static Game G(uint id, string name, int? unlocked, int total, int hue, bool art = true, string type = "normal") =>
            new() { Id = id, Name = name, Unlocked = unlocked, Total = total, Hue = hue, HasArt = art, Type = type };

        public static readonly Game[] Games =
        {
            G(9000101, "Ashen Orchard", 31, 40, 18),
            G(9000102, "Brass Lighthouse", 12, 12, 40),
            G(9000103, "Cinder & Sail", 5, 50, 8),
            G(9000104, "Lanternfall", 9, 14, 32),
            G(9000105, "Moss Kingdom Racers", 20, 20, 110),
            G(9000106, "Northwind Postal Co.", 3, 25, 205, art: false),
            G(9000107, "Paper Comet", null, 0, 260),
            G(9000108, "Quiet Harbour", 0, 32, 195),
            G(9000109, "Rook & Raven", 18, 30, 280),
            G(9000110, "Saltglass", null, 0, 175, art: false),
            G(9000111, "Signal Garden", 44, 44, 135),
            G(9000112, "Tidepool Toolkit", 0, 0, 185),
            G(9000113, "Umbral Bakery", 7, 21, 330),
            G(9000114, "Velvet Circuit", 2, 60, 300),
            G(9000115, "Whistlestop", 10, 10, 50, art: false),
            G(9000116, "Yonder Isles", null, 0, 160),
            G(9000117, "Zephyr Drift", 15, 38, 220),
            G(9000118, "Clockwork Tea Party", 33, 35, 25),
            G(9000119, "Driftwood Diaries", 0, 0, 35),
            G(9000120, "Hollow Bell", 1, 18, 240),
            G(9000121, "Paper Comet Demo", null, 0, 260, type: "demo"),
            G(9000122, "Ashen Orchard: Deep Roots", null, 0, 18, type: "mod"),
        };

        // The game opened in the game window, and one Steam has no achievements or stats for.
        public const uint ShownGame = 9000104;
        public const uint NoStatsGame = 9000112;

        public static Game Find(uint id) => Games.FirstOrDefault(game => game.Id == id);

        public static bool Owns(uint id) => Find(id) != null;

        public static string AppData(uint id, string key)
        {
            var game = Find(id);
            if (game == null)
            {
                return null;
            }
            if (key == "name")
            {
                return game.Name;
            }
            if (key.StartsWith("small_capsule/", StringComparison.Ordinal) == true)
            {
                return game.HasArt ? "capsule_184x69.jpg" : null;
            }
            return null;
        }

        internal sealed class Achievement
        {
            public string Id;
            public string Name;
            public string Description;
            public bool Hidden;
            public DateTimeOffset? Unlocked;
            public int Hue;
            public string Symbol;
        }

        private static DateTimeOffset At(int month, int day, int hour, int minute) =>
            new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

        // Lanternfall's achievements: 9 of 14 unlocked, like its card in the library.
        public static readonly Achievement[] Achievements =
        {
            new() { Id = "FIRST_LIGHT", Name = "First Light", Description = "Light your first lantern.", Unlocked = At(9, 2, 19, 14), Hue = 40, Symbol = "1" },
            new() { Id = "MOTH_WHISPERER", Name = "Moth Whisperer", Description = "Lead a swarm of moths through the Mire.", Unlocked = At(9, 3, 20, 41), Hue = 280, Symbol = "M" },
            new() { Id = "LONG_WAY_ROUND", Name = "The Long Way Round", Description = "Walk 40 miles in a single run.", Unlocked = At(9, 6, 21, 5), Hue = 120, Symbol = "W" },
            new() { Id = "FOX_FRIEND", Name = "Fox Friend", Description = "Befriend 5 foxes.", Unlocked = At(9, 9, 18, 30), Hue = 20, Symbol = "F" },
            new() { Id = "BELL_RINGER", Name = "Bell Ringer", Description = "Ring every bell in Old Wick.", Unlocked = At(9, 14, 22, 2), Hue = 200, Symbol = "B" },
            new() { Id = "NIGHT_SHIFT", Name = "Night Shift", Description = "Keep a lantern lit from dusk until dawn.", Unlocked = At(9, 20, 23, 48), Hue = 230, Symbol = "N" },
            new() { Id = "CARTOGRAPHER", Name = "Cartographer", Description = "Uncover the whole map.", Unlocked = At(10, 1, 17, 12), Hue = 160, Symbol = "C" },
            new() { Id = "STORMCHASER", Name = "Stormchaser", Description = "Survive three storms without shelter.", Unlocked = At(10, 11, 21, 37), Hue = 260, Symbol = "S" },
            new() { Id = "HEARTH_KEEPER", Name = "Hearth Keeper", Description = "Restore the inn at Lowmere.", Unlocked = At(10, 24, 19, 55), Hue = 10, Symbol = "H" },
            new() { Id = "THREE_HUNDRED", Name = "Three Hundred Flames", Description = "Light 300 lanterns.", Hue = 45, Symbol = "3" },
            new() { Id = "NO_DARKNESS", Name = "Not Afraid of the Dark", Description = "Finish a chapter without lighting a lantern.", Hue = 250, Symbol = "D" },
            new() { Id = "QUICK_FEET", Name = "Quick Feet", Description = "Reach the summit in under 20 minutes.", Hue = 100, Symbol = "Q" },
            new() { Id = "ALL_FOXES", Name = "Den Mother", Description = "Befriend every fox in the valley.", Hue = 25, Symbol = "D" },
            new() { Id = "THE_LAST_LANTERN", Name = "The Last Lantern", Description = "Hidden achievement.", Hidden = true, Hue = 0, Symbol = "?" },
        };

        internal sealed class StatInfo
        {
            public string Id;
            public string Name;
            public bool IsFloat;
            public double Value;
        }

        public static readonly StatInfo[] Stats =
        {
            new() { Id = "lanterns_lit", Name = "Lanterns lit", Value = 212 },
            new() { Id = "miles_walked", Name = "Miles walked", IsFloat = true, Value = 48.6 },
            new() { Id = "foxes_befriended", Name = "Foxes befriended", Value = 7 },
            new() { Id = "storms_survived", Name = "Storms survived", Value = 3 },
            new() { Id = "bells_rung", Name = "Bells rung", Value = 18 },
        };

        public static bool AchievementState(uint appId, string id, out bool achieved, out uint unlockTime)
        {
            achieved = false;
            unlockTime = 0;
            if (appId != ShownGame)
            {
                return false;
            }
            var achievement = Achievements.FirstOrDefault(a => a.Id == id);
            if (achievement == null)
            {
                return false;
            }
            achieved = achievement.Unlocked.HasValue;
            unlockTime = achievement.Unlocked.HasValue ? (uint)achievement.Unlocked.Value.ToUnixTimeSeconds() : 0;
            return true;
        }

        public static double Stat(uint appId, string id) =>
            appId == ShownGame ? Stats.FirstOrDefault(s => s.Id == id)?.Value ?? 0 : 0;

        // Icons are named after their achievement: "<ID>.jpg", and "<ID>_gray.jpg" when locked.
        public static Achievement AchievementForIcon(string file)
        {
            string id = System.IO.Path.GetFileNameWithoutExtension(file ?? "");
            if (id.EndsWith("_gray", StringComparison.Ordinal) == true)
            {
                id = id.Substring(0, id.Length - "_gray".Length);
            }
            return Achievements.FirstOrDefault(a => a.Id == id);
        }

        // Another made-up player, whose unlock times the Schedule tab copies: they have every
        // achievement, unlocked a few hours apart over a week in August.
        public const ulong SourcePlayer = SteamId + 1;
        public const string SourcePlayerName = "Moth Lantern";

        public static string SourceProfileUrl => "https://steamcommunity.com/profiles/" + SourcePlayer.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool SourceState(uint appId, string id, out bool achieved, out uint unlockTime)
        {
            achieved = false;
            unlockTime = 0;
            int index = Array.FindIndex(Achievements, a => a.Id == id);
            if (appId != ShownGame || index < 0)
            {
                return false;
            }
            achieved = true;
            var at = new DateTimeOffset(2026, 8, 3, 18, 0, 0, TimeSpan.Zero)
                .AddHours((index * 11) + ((index * 7) % 5))
                .AddMinutes((index * 23) % 60);
            unlockTime = (uint)at.ToUnixTimeSeconds();
            return true;
        }
    }
}

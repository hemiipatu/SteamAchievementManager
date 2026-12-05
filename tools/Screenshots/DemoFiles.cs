using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SAM.Game;

namespace SAM.Screenshots
{
    // Everything the demo reads from disk, made fresh in the tool's own folder on every run:
    // SAM's data and cache folders (as next to SAM.Picker.exe) and a pretend Steam folder.
    internal static class DemoFiles
    {
        private static string Root => AppDomain.CurrentDomain.BaseDirectory;

        public static string SteamRoot => Path.Combine(Root, "demo-steam");

        public static void Prepare()
        {
            foreach (var folder in new[] { "cache", "data", "demo-steam" })
            {
                string path = Path.Combine(Root, folder);
                if (Directory.Exists(path) == true)
                {
                    Directory.Delete(path, recursive: true);
                }
            }

            WriteProgress();
            WriteSchema();
        }

        // Steam's library cache of achievement progress, which the library's badges and sorting
        // read (see SAM.UI/AchievementProgress.cs). Games with no known progress are left out.
        private static void WriteProgress()
        {
            uint account = (uint)(DemoData.SteamId & 0xFFFFFFFF);
            string path = Path.Combine(SteamRoot, "userdata", account.ToString(CultureInfo.InvariantCulture),
                "config", "librarycache", "achievement_progress.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            long time = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
            var entries = DemoData.Games
                .Where(game => game.Unlocked.HasValue)
                .Select(game => string.Format(CultureInfo.InvariantCulture,
                    "[{0},{{\"appid\":{0},\"unlocked\":{1},\"total\":{2},\"percentage\":{3},\"cache_time\":{4}}}]",
                    game.Id, game.Unlocked.Value, game.Total,
                    game.Total > 0 ? Math.Round(game.Unlocked.Value * 100.0 / game.Total, 2) : 0, time));
            File.WriteAllText(path, "{\"nVersion\":1,\"mapCache\":[" + string.Join(",", entries) + "]}");
        }

        // Steam's stats schema for the game shown in the game window, in Steam's binary
        // KeyValues format (see SAM.Game/KeyValue.cs). Only that game has one; the game with no
        // achievements has none, as Steam does for such apps.
        private static void WriteSchema()
        {
            string path = Path.Combine(SteamRoot, "appcache", "stats",
                string.Format(CultureInfo.InvariantCulture, "UserGameStatsSchema_{0}.bin", DemoData.ShownGame));
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            using var s = new MemoryStream();
            Begin(s, DemoData.ShownGame.ToString(CultureInfo.InvariantCulture));
            Begin(s, "stats");

            int index = 1;
            foreach (var stat in DemoData.Stats)
            {
                Begin(s, (index++).ToString(CultureInfo.InvariantCulture));
                Int(s, "type", stat.IsFloat ? 2 : 1);
                Text(s, "name", stat.Id);
                Begin(s, "display");
                Begin(s, "name");
                Text(s, "english", stat.Name);
                End(s);
                End(s);
                End(s);
            }

            Begin(s, (index++).ToString(CultureInfo.InvariantCulture));
            Int(s, "type", 4); // achievements
            Begin(s, "bits");
            int bit = 0;
            foreach (var achievement in DemoData.Achievements)
            {
                Begin(s, (bit++).ToString(CultureInfo.InvariantCulture));
                Text(s, "name", achievement.Id);
                Begin(s, "display");
                Begin(s, "name");
                Text(s, "english", achievement.Name);
                End(s);
                Begin(s, "desc");
                Text(s, "english", achievement.Description);
                End(s);
                Text(s, "icon", achievement.Id + ".jpg");
                Text(s, "icon_gray", achievement.Id + "_gray.jpg");
                Int(s, "hidden", achievement.Hidden ? 1 : 0);
                End(s);
                End(s);
            }
            End(s); // bits
            End(s); // achievements stat

            End(s); // stats
            End(s); // game
            End(s); // file
            File.WriteAllBytes(path, s.ToArray());
        }

        private static void Name(Stream s, KeyValueType type, string name)
        {
            s.WriteByte((byte)type);
            var bytes = Encoding.UTF8.GetBytes(name);
            s.Write(bytes, 0, bytes.Length);
            s.WriteByte(0);
        }

        private static void Begin(Stream s, string name) => Name(s, KeyValueType.None, name);

        private static void End(Stream s) => s.WriteByte((byte)KeyValueType.End);

        private static void Text(Stream s, string name, string value)
        {
            Name(s, KeyValueType.String, name);
            var bytes = Encoding.UTF8.GetBytes(value);
            s.Write(bytes, 0, bytes.Length);
            s.WriteByte(0);
        }

        private static void Int(Stream s, string name, int value)
        {
            Name(s, KeyValueType.Int32, name);
            var bytes = BitConverter.GetBytes(value);
            s.Write(bytes, 0, bytes.Length);
        }
    }
}

using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SAM.Picker
{
    // The pure part of the update check (see UpdateCheck): reading release versions and the
    // small state file, so it can be tested without the network.
    internal static class UpdateRelease
    {
        public const string Repository = "hemiipatu/SteamAchievementManager";

        // Release tags look like v7.2.8 (release.yml). Anything else isn't a release.
        public static Version ParseTag(string tag)
        {
            var match = Regex.Match(tag ?? "", @"^v?(\d{1,6})\.(\d{1,6})\.(\d{1,6})$");
            return match.Success
                ? new Version(Parse(match.Groups[1].Value), Parse(match.Groups[2].Value), Parse(match.Groups[3].Value))
                : null;
        }

        private static int Parse(string digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);

        // The running version from its informational version ("7.2.8", maybe "+commit").
        public static Version ParseRunning(string informational) =>
            ParseTag((informational ?? "").Split('+')[0].Trim());

        // Release builds have a patch number from the workflow; local builds keep .0 and never
        // show the notice, which would otherwise always be there.
        public static bool IsReleaseBuild(Version running) => running != null && running.Build > 0;

        public static bool IsNewer(Version latest, Version running) =>
            latest != null && IsReleaseBuild(running) && latest > new Version(running.Major, running.Minor, running.Build);

        // tag_name from GitHub's latest-release JSON. A pattern, not a JSON parser: only one
        // string field is needed and .NET Framework has no JSON reader built in.
        public static string TagFromJson(string json)
        {
            var match = Regex.Match(json ?? "", "\"tag_name\"\\s*:\\s*\"([^\"\\\\]{1,40})\"");
            return match.Success ? match.Groups[1].Value : null;
        }

        public static string ReleasePage(Version version) =>
            $"https://github.com/{Repository}/releases/tag/v{version.Major}.{version.Minor}.{version.Build}";

        // data\update-check.txt: when GitHub was last asked, the newest release it named, and
        // whether checking is turned off. "name = value" lines; anything unreadable is ignored.
        public sealed class State
        {
            public DateTime LastCheckUtc = DateTime.MinValue;
            public Version Latest;
            public bool Off;

            public static State Parse(string text)
            {
                var state = new State();
                foreach (var raw in (text ?? "").Split('\n'))
                {
                    string line = raw.Trim();
                    int equals = line.IndexOf('=');
                    if (line.Length == 0 || line[0] == '#' || equals <= 0)
                    {
                        continue;
                    }
                    string name = line.Substring(0, equals).Trim().ToLowerInvariant();
                    string value = line.Substring(equals + 1).Trim();
                    switch (name)
                    {
                        case "last-check":
                            if (DateTime.TryParseExact(value, "o", CultureInfo.InvariantCulture,
                                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when))
                            {
                                state.LastCheckUtc = when;
                            }
                            break;
                        case "latest":
                            state.Latest = ParseTag(value);
                            break;
                        case "check-for-updates":
                            state.Off = value.Equals("false", StringComparison.OrdinalIgnoreCase) || value == "0";
                            break;
                    }
                }
                return state;
            }

            public string Format()
            {
                var text = new StringBuilder();
                text.Append("# SAM's update check. check-for-updates = false turns it off.\r\n");
                text.Append("check-for-updates = ").Append(this.Off ? "false" : "true").Append("\r\n");
                if (this.LastCheckUtc > DateTime.MinValue)
                {
                    text.Append("last-check = ").Append(this.LastCheckUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)).Append("\r\n");
                }
                if (this.Latest != null)
                {
                    text.Append("latest = ").Append(this.Latest.ToString(3)).Append("\r\n");
                }
                return text.ToString();
            }

            // GitHub is asked at most once a day; in between, the last answer is used.
            public bool IsDue(DateTime nowUtc) => this.Off == false && (nowUtc - this.LastCheckUtc) >= TimeSpan.FromDays(1);
        }
    }
}

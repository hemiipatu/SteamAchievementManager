using System.Globalization;

namespace SAM.Game
{
    // What SAM says when Steam won't give a game's stats (kept apart from the window, so the
    // tests can check it).
    internal static class StatsMessages
    {
        // Why Steam wouldn't give this game's stats, in words, with its result code for reference.
        // The library lists free licences, tools and other apps too, and most of those have no
        // achievements or stats, so "no stats" is the common case.
        public static string Refusal(int result)
        {
            string reason = result switch
            {
                2 => "Steam returned no stats for this game (it may have no achievements or stats, or this account may not own it)",
                8 or 9 or 42 => "Steam returned no stats for this game (it may have no achievements or stats)",
                15 => "Steam refused: this account may not own the game",
                3 => "Steam isn't connected; try again once it's online",
                10 or 16 or 20 or 48 => "Steam didn't answer in time; try again",
                _ => "Steam couldn't read this game's stats",
            };
            string name = result switch
            {
                2 => "Fail",
                3 => "NoConnection",
                8 => "InvalidParam",
                9 => "FileNotFound",
                10 => "Busy",
                15 => "AccessDenied",
                16 => "Timeout",
                20 => "ServiceUnavailable",
                42 => "NoMatch",
                48 => "TryAnotherCM",
                _ => null,
            };
            return name != null
                ? string.Format(CultureInfo.InvariantCulture, "{0} (result {1}, {2}).", reason, result, name)
                : string.Format(CultureInfo.InvariantCulture, "{0} (result {1}).", reason, result);
        }
    }
}

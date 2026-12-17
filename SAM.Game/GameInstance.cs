using System.Globalization;
using System.Threading;

namespace SAM.Game
{
    // One game window per game. A second SAM.Game.exe for a game that is already open asks the
    // open window to come forward and exits, so the library, the Schedules window and the queue
    // can open a game without ever making a second window for it.
    internal static class GameInstance
    {
        public static string MutexName(long gameId) =>
            "Local\\SAM_GameProcess_" + gameId.ToString(CultureInfo.InvariantCulture);

        public static string ShowSignalName(long gameId) =>
            "Local\\SAM_GameShow_" + gameId.ToString(CultureInfo.InvariantCulture);

        public static void ShowExisting(long gameId)
        {
            if (EventWaitHandle.TryOpenExisting(ShowSignalName(gameId), out var show))
            {
                using (show)
                {
                    show.Set();
                }
            }
        }
    }
}

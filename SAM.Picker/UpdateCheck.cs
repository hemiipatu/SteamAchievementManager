using System;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using SAM.UI;

namespace SAM.Picker
{
    // Tells people when a newer release is on GitHub. Nothing is downloaded or installed: the
    // library shows a link to the release page. GitHub is asked at most once a day, any failure
    // is silent, and check-for-updates = false in data\update-check.txt turns it off.
    internal static class UpdateCheck
    {
        private static readonly Uri LatestUri = new($"https://api.github.com/repos/{UpdateRelease.Repository}/releases/latest");

        private static string StatePath => Path.Combine(AppPaths.Data, "update-check.txt");

        private static Version Running =>
            UpdateRelease.ParseRunning(typeof(UpdateCheck).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

        // The newer release, or null (up to date, a local build, turned off, or GitHub not reached).
        public static async Task<Version> FindNewerAsync()
        {
            var running = Running;
            if (UpdateRelease.IsReleaseBuild(running) == false)
            {
                return null;
            }

            var state = ReadState();
            if (state.Off == true)
            {
                return null;
            }
            if (state.IsDue(DateTime.UtcNow) == true)
            {
                var latest = await AskGitHubAsync().ConfigureAwait(false);
                state.LastCheckUtc = DateTime.UtcNow; // also after a failure, so it isn't retried every start
                if (latest != null)
                {
                    state.Latest = latest;
                }
                WriteState(state);
            }
            return UpdateRelease.IsNewer(state.Latest, running) ? state.Latest : null;
        }

        public static void TurnOff()
        {
            var state = ReadState();
            state.Off = true;
            WriteState(state);
        }

        private static async Task<Version> AskGitHubAsync()
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, LatestUri);
                request.Headers.UserAgent.ParseAdd("SteamAchievementManager");
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10));
                using var response = await Http.Client.SendAsync(request, timeout.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode == false)
                {
                    return null;
                }
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return UpdateRelease.ParseTag(UpdateRelease.TagFromJson(json));
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is IOException || e is InvalidOperationException)
            {
                return null;
            }
        }

        private static UpdateRelease.State ReadState()
        {
            try
            {
                return File.Exists(StatePath) ? UpdateRelease.State.Parse(File.ReadAllText(StatePath)) : new UpdateRelease.State();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return new UpdateRelease.State();
            }
        }

        private static void WriteState(UpdateRelease.State state)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                File.WriteAllText(StatePath, state.Format());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // read-only folder: it asks again next time
            }
        }
    }
}

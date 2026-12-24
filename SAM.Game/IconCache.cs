using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using SAM.UI;

namespace SAM.Game
{
    // Achievement icons are kept on disk in SAM's folder (cache\icons\<app id>\<icon file>), so a
    // game's icons only download once. Icon file names are content hashes from the game's schema,
    // so a changed icon gets a new name and stale files are simply never used.
    // Downloads try several Steam CDN hosts and retry briefly, because a single failed request
    // used to leave that icon blank for the rest of the session. Runs off the UI thread.
    internal static class IconCache
    {
        private static readonly string Root = Path.Combine(AppPaths.Root, "cache", "icons");

        // Order matters. Checked against a real schema (66 icons): the Akamai host served all of
        // them; cdn.steamstatic.com answered 503 for about a third (the icons that stayed blank);
        // the Cloudflare host returned 404 for most and is only a last resort.
        private static readonly string[] Hosts =
        {
            "https://cdn.akamai.steamstatic.com",
            "https://cdn.steamstatic.com",
            "https://shared.cloudflare.steamstatic.com",
        };

        private static string PathFor(long gameId, string key)
        {
            // The key is a file name from the schema; keep it to a plain, safe file name.
            string name = new string(Path.GetFileName(key).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            return Path.Combine(Root, gameId.ToString(CultureInfo.InvariantCulture), name);
        }

        // Returns the icon scaled to size, or null if it could not be loaded. Call via Task.Run.
        public static async Task<Bitmap> LoadAsync(long gameId, string key, Size size)
        {
            string path = PathFor(gameId, key);

            byte[] data = ImageFiles.TryRead(path);
            if (data != null)
            {
                var cached = ImageFiles.Decode(data, size);
                if (cached != null)
                {
                    return cached;
                }
                ImageFiles.TryDelete(path); // corrupt or truncated; fetch it again
            }

            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt > 0)
                {
                    await Task.Delay(400 * attempt).ConfigureAwait(false);
                }

                foreach (var host in Hosts)
                {
                    try
                    {
                        var uri = new Uri(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}/steamcommunity/public/images/apps/{1}/{2}",
                            host,
                            gameId,
                            Uri.EscapeDataString(key)));
                        data = await Http.Client.GetByteArrayAsync(uri).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException)
                    {
                        continue; // try the next host
                    }

                    var bitmap = ImageFiles.Decode(data, size);
                    if (bitmap != null)
                    {
                        ImageFiles.TryWrite(path, data);
                        return bitmap;
                    }
                }
            }

            return null;
        }
    }
}

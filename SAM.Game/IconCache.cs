using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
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
        private static readonly string Root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "icons");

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

            byte[] data = TryRead(path);
            if (data != null)
            {
                var cached = Decode(data, size);
                if (cached != null)
                {
                    return cached;
                }
                TryDelete(path); // corrupt or truncated; fetch it again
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

                    var bitmap = Decode(data, size);
                    if (bitmap != null)
                    {
                        TryWrite(path, data);
                        return bitmap;
                    }
                }
            }

            return null;
        }

        // Decodes and resizes to the list's icon size with high-quality scaling.
        private static Bitmap Decode(byte[] data, Size size)
        {
            try
            {
                using (var stream = new MemoryStream(data, false))
                using (var source = new Bitmap(stream))
                {
                    var result = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
                    using (var g = Graphics.FromImage(result))
                    using (var attributes = new ImageAttributes())
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        attributes.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(
                            source,
                            new Rectangle(0, 0, size.Width, size.Height),
                            0, 0, source.Width, source.Height,
                            GraphicsUnit.Pixel,
                            attributes);
                    }
                    return result;
                }
            }
            catch (Exception e) when (e is ArgumentException || e is ExternalException || e is OutOfMemoryException)
            {
                return null;
            }
        }

        private static byte[] TryRead(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static void TryWrite(string path, byte[] data)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temporary, data);
                if (File.Exists(path) == true)
                {
                    File.Delete(temporary);
                }
                else
                {
                    File.Move(temporary, path);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Caching is best effort (e.g. SAM in a read-only folder).
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // ignore
            }
        }
    }
}

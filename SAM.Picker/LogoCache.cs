using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using SAM.UI;

namespace SAM.Picker
{
    // Game logos are kept on disk in SAM's folder (cache\logos), so after the first visit a
    // logo loads from disk instead of the network. Files are named after a hash of the logo URL;
    // when Steam changes a game's logo the URL changes, so a stale file is simply never used.
    //
    // Each game has a list of addresses, best first (its small capsule, then its store header at
    // the newer and the classic address). A download that fails for a moment (a timeout, a busy
    // CDN) is tried once more after a pause; an address Steam doesn't have moves on to the next.
    // When Steam has none of them, that is remembered (a .missing file) and the game keeps its
    // letter tile without asking Steam again for a day.
    // All work here runs off the UI thread.
    internal static class LogoCache
    {
        private static readonly string Directory = Path.Combine(AppPaths.Root, "cache", "logos");

        private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan RecheckMissingAfter = TimeSpan.FromDays(1);

        private enum Fetch
        {
            Loaded,
            NotFound,  // Steam answered that it doesn't have it
            Transient, // no answer, or a server error: may work later
        }

        private static string PathFor(string url, string extension)
        {
            using (var sha = SHA1.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(url));
                var name = new StringBuilder(hash.Length * 2);
                foreach (var b in hash)
                {
                    name.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                }
                return Path.Combine(Directory, name + extension);
            }
        }

        // The logo scaled to size, or null. Transient is true when it failed only for reasons that
        // may pass (the caller can try again later); false when Steam has no logo for the game.
        // Call via Task.Run.
        public static async Task<(Bitmap Bitmap, bool Transient)> LoadAsync(IReadOnlyList<string> urls, Size size)
        {
            if (urls == null || urls.Count == 0)
            {
                return (null, false);
            }

            foreach (var url in urls)
            {
                string path = PathFor(url, ".img");
                byte[] cached = TryRead(path);
                if (cached != null)
                {
                    var bitmap = Decode(cached, size);
                    if (bitmap != null)
                    {
                        return (bitmap, false);
                    }
                    TryDelete(path); // corrupt or truncated; fetch it again
                }
            }

            string missingPath = PathFor(urls[0], ".missing");
            if (IsRecent(missingPath, RecheckMissingAfter) == true)
            {
                return (null, false);
            }

            bool transient = false;
            foreach (var url in urls)
            {
                var (data, result) = await DownloadAsync(url).ConfigureAwait(false);
                if (result == Fetch.Transient)
                {
                    await Task.Delay(RetryPause).ConfigureAwait(false);
                    (data, result) = await DownloadAsync(url).ConfigureAwait(false);
                }

                if (result == Fetch.Transient)
                {
                    transient = true;
                    continue;
                }

                var bitmap = result == Fetch.Loaded ? Decode(data, size) : null;
                if (bitmap != null)
                {
                    TryWrite(PathFor(url, ".img"), data, replace: false);
                    TryDelete(missingPath);
                    return (bitmap, false);
                }
                // Not there, or not an image: try the next address.
            }

            if (transient == false)
            {
                TryWrite(missingPath, Array.Empty<byte>(), replace: true); // replaced, so its time is now
            }
            return (null, transient);
        }

        private static async Task<(byte[] Data, Fetch Result)> DownloadAsync(string url)
        {
            try
            {
                using (var response = await Http.Client.GetAsync(new Uri(url)).ConfigureAwait(false))
                {
                    if (response.IsSuccessStatusCode == true)
                    {
                        return (await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false), Fetch.Loaded);
                    }

                    switch (response.StatusCode)
                    {
                        case HttpStatusCode.NotFound:
                        case HttpStatusCode.Forbidden:
                        case HttpStatusCode.Gone:
                        case HttpStatusCode.BadRequest:
                            return (null, Fetch.NotFound);
                        default:
                            return (null, Fetch.Transient); // 429, 5xx and the like
                    }
                }
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is IOException)
            {
                return (null, Fetch.Transient);
            }
        }

        // Decodes and resizes to exactly the list's logo size with high-quality scaling, so the
        // UI thread only has to copy the result in. An image of another shape (a store header) is
        // cropped from its centre to fill the space rather than stretched.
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
                        attributes.SetWrapMode(WrapMode.TileFlipXY); // no dark fringe at the edges
                        var crop = GameArt.CoverCrop(source.Size, size);
                        g.DrawImage(
                            source,
                            new Rectangle(0, 0, size.Width, size.Height),
                            crop.X, crop.Y, crop.Width, crop.Height,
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

        private static bool IsRecent(string path, TimeSpan age)
        {
            try
            {
                return File.Exists(path) == true && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < age;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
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

        // Writes through a temporary file, so a reader never sees half a file. Without replace, an
        // existing file is kept (another download got there first).
        private static void TryWrite(string path, byte[] data, bool replace)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                File.WriteAllBytes(temporary, data);
                if (File.Exists(path) == true)
                {
                    if (replace == false)
                    {
                        return;
                    }
                    File.Delete(path);
                }
                File.Move(temporary, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Caching is best effort (e.g. SAM in a read-only folder).
            }
            finally
            {
                TryDelete(temporary); // gone already when it was moved into place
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

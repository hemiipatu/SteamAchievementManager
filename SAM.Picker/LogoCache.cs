using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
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
    // All work here runs off the UI thread.
    internal static class LogoCache
    {
        private static readonly string Directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "logos");

        private static string PathFor(string url)
        {
            using (var sha = SHA1.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(url));
                var name = new StringBuilder(hash.Length * 2);
                foreach (var b in hash)
                {
                    name.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                }
                return Path.Combine(Directory, name + ".img");
            }
        }

        // Returns the logo scaled to size, or null if it cannot be loaded. Call via Task.Run.
        public static async Task<Bitmap> LoadAsync(string url, Size size)
        {
            string path = PathFor(url);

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

            data = await Http.Client.GetByteArrayAsync(new Uri(url)).ConfigureAwait(false);
            var bitmap = Decode(data, size);
            if (bitmap != null)
            {
                TryWrite(path, data);
            }
            return bitmap;
        }

        // Decodes and resizes to exactly the list's logo size with high-quality scaling, so the
        // UI thread only has to copy the result in.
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
                System.IO.Directory.CreateDirectory(Directory);
                string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temporary, data);
                if (File.Exists(path) == true)
                {
                    File.Delete(temporary); // another download got there first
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

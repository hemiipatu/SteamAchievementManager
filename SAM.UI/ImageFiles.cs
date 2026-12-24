using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace SAM.UI
{
    // Downloaded pictures kept on disk, shared by the achievement icons and the game logos.
    // Everything is best effort: a cache that can't be read or written only means downloading again.
    internal static class ImageFiles
    {
        // Decodes and resizes with high-quality scaling, so the UI thread only has to copy the
        // result in. The whole picture is stretched to size unless crop picks the part to use.
        // Null when the data isn't a picture.
        public static Bitmap Decode(byte[] data, Size size, Func<Size, Size, Rectangle> crop = null)
        {
            try
            {
                using (var stream = new MemoryStream(data, false))
                using (var source = new Bitmap(stream))
                {
                    var part = crop?.Invoke(source.Size, size) ?? new Rectangle(Point.Empty, source.Size);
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
                            new Rectangle(Point.Empty, size),
                            part.X, part.Y, part.Width, part.Height,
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

        public static byte[] TryRead(string path)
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
        public static void TryWrite(string path, byte[] data, bool replace = false)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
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

        public static void TryDelete(string path)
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

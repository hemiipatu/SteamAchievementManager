using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SAM.Screenshots
{
    // Captures a window as Windows draws it (title bar included, without the invisible resize
    // border), whatever is in front of it.
    internal static class WindowCapture
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;

            public Rectangle ToRectangle() => Rectangle.FromLTRB(this.Left, this.Top, this.Right, this.Bottom);
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect value, int size);

        private const uint RenderFullContent = 2;
        private const int ExtendedFrameBounds = 9;

        // The window's visible bounds on screen.
        public static Rectangle Bounds(Form form)
        {
            if (DwmGetWindowAttribute(form.Handle, ExtendedFrameBounds, out var frame, Marshal.SizeOf(typeof(Rect))) == 0)
            {
                return frame.ToRectangle();
            }
            GetWindowRect(form.Handle, out var window);
            return window.ToRectangle();
        }

        public static Bitmap Capture(Form form)
        {
            GetWindowRect(form.Handle, out var windowRect);
            var window = windowRect.ToRectangle();
            var visible = Bounds(form);

            using (var full = new Bitmap(window.Width, window.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(full))
                {
                    IntPtr dc = g.GetHdc();
                    try
                    {
                        PrintWindow(form.Handle, dc, RenderFullContent);
                    }
                    finally
                    {
                        g.ReleaseHdc(dc);
                    }
                }

                var crop = new Rectangle(visible.X - window.X, visible.Y - window.Y, visible.Width, visible.Height);
                crop.Intersect(new Rectangle(Point.Empty, full.Size));
                var result = new Bitmap(crop.Width, crop.Height, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(result))
                {
                    g.DrawImage(full, new Rectangle(Point.Empty, crop.Size), crop, GraphicsUnit.Pixel);
                }
                return result;
            }
        }

        // The picture without the black lines at its edges, where Windows draws the window's border itself.
        public static Bitmap WithoutFrame(Bitmap image)
        {
            bool Black(int x, int y) => (image.GetPixel(x, y).ToArgb() & 0xFFFFFF) == 0;
            bool Column(int x) => Enumerable.Range(image.Height / 4, image.Height / 2).All(y => Black(x, y));
            bool Row(int y) => Enumerable.Range(image.Width / 4, image.Width / 2).All(x => Black(x, y));

            int left = 0, top = 0, right = image.Width, bottom = image.Height;
            while (left < 4 && Column(left)) left++;
            while (image.Width - right < 4 && Column(right - 1)) right--;
            while (top < 4 && Row(top)) top++;
            while (image.Height - bottom < 4 && Row(bottom - 1)) bottom--;
            return image.Clone(Rectangle.FromLTRB(left, top, right, bottom), image.PixelFormat);
        }

        // A window with a popup (a flyout) drawn over it where it sits on screen, with the thin rounded
        // outline Windows gives it, which isn't in its own picture.
        public static Bitmap Capture(Form form, Form popup)
        {
            var image = Capture(form);
            using (var top = Capture(popup))
            using (var g = Graphics.FromImage(image))
            {
                var at = Bounds(popup);
                var origin = Bounds(form);
                var place = new Rectangle(at.X - origin.X, at.Y - origin.Y, top.Width - 1, top.Height - 1);
                int corner = 16 * form.DeviceDpi / 96;
                using (var fill = new TextureBrush(top))
                using (var line = new Pen(Color.FromArgb(0xCC, 0xCC, 0xCC)))
                using (var shape = new GraphicsPath())
                {
                    shape.AddArc(place.X, place.Y, corner, corner, 180, 90);
                    shape.AddArc(place.Right - corner, place.Y, corner, corner, 270, 90);
                    shape.AddArc(place.Right - corner, place.Bottom - corner, corner, corner, 0, 90);
                    shape.AddArc(place.X, place.Bottom - corner, corner, corner, 90, 90);
                    shape.CloseFigure();
                    fill.TranslateTransform(place.X, place.Y);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPath(fill, shape);
                    g.DrawPath(line, shape);
                }
            }
            return image;
        }
    }
}

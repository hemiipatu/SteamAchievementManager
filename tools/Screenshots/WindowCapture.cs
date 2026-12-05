using System;
using System.Drawing;
using System.Drawing.Imaging;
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

        // A window with a popup (a flyout) drawn over it where it sits on screen.
        public static Bitmap Capture(Form form, Form popup)
        {
            var image = Capture(form);
            using (var top = Capture(popup))
            using (var g = Graphics.FromImage(image))
            {
                var at = Bounds(popup);
                var origin = Bounds(form);
                g.DrawImageUnscaled(top, at.X - origin.X, at.Y - origin.Y);
            }
            return image;
        }
    }
}

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SAM.UI
{
    // Scrolling by moving the pixels already on screen, so only the strip that comes into view
    // is painted (as native lists do) instead of every row or card on every scroll step.
    internal static class FastScroll
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        private static extern int ScrollWindowEx(IntPtr hWnd, int dx, int dy, ref RECT scroll, ref RECT clip, IntPtr updateRegion, IntPtr updateRect, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetUpdateRect(IntPtr hWnd, IntPtr rect, bool erase);

        private const uint SW_INVALIDATE = 0x0002;

        // Moves what is drawn inside `view` down by `dy` pixels (up when negative) and invalidates
        // the uncovered strip. Repaints the whole control instead when shifting can't help (the
        // jump is a full page or more) or isn't safe (part of the control is still waiting to be
        // painted, which would then be drawn in the wrong place).
        public static void Scroll(Control control, int dy, Rectangle view)
        {
            if (dy == 0)
            {
                return;
            }
            if (control.IsHandleCreated == false || Math.Abs(dy) >= view.Height ||
                GetUpdateRect(control.Handle, IntPtr.Zero, false) == true)
            {
                control.Invalidate();
                return;
            }
            var rect = new RECT { Left = view.Left, Top = view.Top, Right = view.Right, Bottom = view.Bottom };
            ScrollWindowEx(control.Handle, 0, dy, ref rect, ref rect, IntPtr.Zero, IntPtr.Zero, SW_INVALIDATE);
        }
    }
}

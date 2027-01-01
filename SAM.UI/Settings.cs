using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace SAM.UI
{
    // Small settings kept as one text file each under data\. A setting that can't be read or
    // written is simply not remembered.
    internal static class Settings
    {
        public static string Read(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        public static void Write(string path, string value)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, value);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // not remembered
            }
        }

        public static int ReadInt(string path, int fallback) =>
            int.TryParse(Read(path), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;

        public static void WriteInt(string path, int value) => Write(path, value.ToString(CultureInfo.InvariantCulture));

        // On/off settings, saved as 1 or 0.
        public static bool ReadFlag(string path, bool fallback) => ReadInt(path, fallback ? 1 : 0) != 0;

        public static void WriteFlag(string path, bool value) => WriteInt(path, value ? 1 : 0);

        // Opens the window at the size it was last closed at (and maximised if it was), as long
        // as that still fits on a screen; saves it again on closing.
        public static void RememberSize(Form form, string path)
        {
            string[] parts = Read(path)?.Split(',');
            if (parts != null && parts.Length == 3 &&
                int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int width) &&
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int height))
            {
                var area = Screen.FromControl(form).WorkingArea;
                if (width >= form.MinimumSize.Width && height >= form.MinimumSize.Height &&
                    width <= area.Width && height <= area.Height)
                {
                    form.Size = new Size(width, height);
                }
                if (parts[2] == "max")
                {
                    form.WindowState = FormWindowState.Maximized;
                }
            }
            form.FormClosing += (sender, e) =>
            {
                var bounds = form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
                Write(path, string.Join(",",
                    bounds.Width.ToString(CultureInfo.InvariantCulture),
                    bounds.Height.ToString(CultureInfo.InvariantCulture),
                    form.WindowState == FormWindowState.Maximized ? "max" : "normal"));
            };
        }
    }
}

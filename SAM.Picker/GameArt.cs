using System;
using System.Drawing;
using System.Globalization;

namespace SAM.Picker
{
    // The parts of drawing game art that don't need a window (so the tests can check them).
    internal static class GameArt
    {
        // The first letter or digit of a game's name, for its tile until (or unless) its logo
        // arrives.
        public static string Initial(string name)
        {
            if (string.IsNullOrEmpty(name) == false)
            {
                for (int i = 0; i < name.Length; i++)
                {
                    if (char.IsSurrogate(name[i]) == true)
                    {
                        continue;
                    }
                    if (char.IsLetterOrDigit(name[i]) == true)
                    {
                        return char.ToUpper(name[i], CultureInfo.CurrentCulture).ToString();
                    }
                }
            }
            return "?";
        }

        // The largest centred part of an image of size source with the shape of target.
        public static Rectangle CoverCrop(Size source, Size target)
        {
            if (source.Width <= 0 || source.Height <= 0 || target.Width <= 0 || target.Height <= 0)
            {
                return new Rectangle(Point.Empty, source);
            }

            // Compared as cross products, so a source of exactly the target's shape is used whole.
            long sourceWide = (long)source.Width * target.Height;
            long targetWide = (long)target.Width * source.Height;
            if (sourceWide > targetWide)
            {
                int width = (int)Math.Round((double)source.Height * target.Width / target.Height);
                return new Rectangle((source.Width - width) / 2, 0, width, source.Height);
            }
            if (sourceWide < targetWide)
            {
                int height = (int)Math.Round((double)source.Width * target.Height / target.Width);
                return new Rectangle(0, (source.Height - height) / 2, source.Width, height);
            }
            return new Rectangle(Point.Empty, source);
        }
    }
}

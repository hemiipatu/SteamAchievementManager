using System;
using System.Drawing;

namespace SAM.UI
{
    internal enum ThemeMode
    {
        System,
        Light,
        Dark,
    }

    internal static class ThemeModeText
    {
        public static ThemeMode Parse(string text)
        {
            switch ((text ?? "").Trim().ToLowerInvariant())
            {
                case "light": return ThemeMode.Light;
                case "dark": return ThemeMode.Dark;
                default: return ThemeMode.System;
            }
        }

        public static string ToText(ThemeMode mode) => mode.ToString().ToLowerInvariant();
    }

    // Colours modelled on the Windows 11 (Fluent) light and dark themes.
    internal sealed class Palette
    {
        public readonly bool IsDark;
        public Color Background;      // window and toolbar background
        public Color Surface;         // cards, lists, inputs
        public Color SurfaceHover;
        public Color Text;
        public Color TextMuted;
        public Color TextDisabled;
        public Color Border;
        public Color Accent;
        public Color AccentHover;
        public Color AccentPressed;
        public Color AccentText;      // text on an accent-coloured fill
        public Color Hover;           // subtle hover fill on the window background
        public Color Pressed;
        public Color Selected;        // selected row / checked toggle
        public Color ProtectedRow;    // achievements that cannot be changed
        public Color Danger;          // error text
        public Color Success;         // something that worked (committed changes)
        public Color Link;            // link text
        public bool IsHighContrast;   // built from the Windows high contrast colours

        private Palette(bool isDark)
        {
            this.IsDark = isDark;
        }

        private static Color Rgb(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

        public static readonly Palette Light = new Palette(isDark: false)
        {
            Background = Rgb(0xF3F3F3),
            Surface = Rgb(0xFFFFFF),
            SurfaceHover = Rgb(0xF6F6F6),
            Text = Rgb(0x1A1A1A),
            TextMuted = Rgb(0x5E5E5E),
            TextDisabled = Rgb(0xA0A0A0),
            Border = Rgb(0xDCDCDC),
            Accent = Rgb(0x0067C0),
            AccentHover = Rgb(0x1975C5),
            AccentPressed = Rgb(0x00589E),
            AccentText = Rgb(0xFFFFFF),
            Hover = Rgb(0xE6E6E6),
            Pressed = Rgb(0xDADADA),
            Selected = Rgb(0xD3E6F7),
            ProtectedRow = Rgb(0xFBE3E5),
            Danger = Rgb(0xC42B1C),
            Success = Rgb(0x0F7B0F),
            Link = Rgb(0x0067C0),
        };

        public static readonly Palette Dark = new Palette(isDark: true)
        {
            Background = Rgb(0x202020),
            Surface = Rgb(0x2B2B2B),
            SurfaceHover = Rgb(0x323232),
            Text = Rgb(0xFFFFFF),
            TextMuted = Rgb(0xC8C8C8),
            TextDisabled = Rgb(0x787878),
            Border = Rgb(0x3D3D3D),
            Accent = Rgb(0x60CDFF),
            AccentHover = Rgb(0x55BDEB),
            AccentPressed = Rgb(0x48A9D6),
            AccentText = Rgb(0x000000),
            Hover = Rgb(0x2F2F2F),
            Pressed = Rgb(0x292929),
            Selected = Rgb(0x2F4B60),
            ProtectedRow = Rgb(0x4A2A2C),
            Danger = Rgb(0xFF99A4),
            Success = Rgb(0x6CCB5F),
            Link = Rgb(0x60CDFF),
        };

        // When Windows high contrast is on, every colour comes from the user's contrast theme:
        // SAM's own tints would undo what they chose. Meaning is carried by words and borders.
        public static Palette HighContrast()
        {
            Color window = SystemColors.Window;
            Color text = SystemColors.WindowText;
            Color highlight = SystemColors.Highlight;
            return new Palette(isDark: window.GetBrightness() < 0.5f)
            {
                IsHighContrast = true,
                Background = window,
                Surface = window,
                SurfaceHover = window,
                Text = text,
                TextMuted = text,
                TextDisabled = SystemColors.GrayText,
                Border = text,
                Accent = highlight,
                AccentHover = highlight,
                AccentPressed = highlight,
                AccentText = SystemColors.HighlightText,
                Hover = window,
                Pressed = window,
                Selected = highlight,
                ProtectedRow = window,
                Danger = text,
                Success = text,
                Link = SystemColors.HotTrack,
            };
        }

        // Blends two colours; amount 0 gives a, 1 gives b.
        public static Color Mix(Color a, Color b, double amount)
        {
            int Blend(int x, int y) => (int)Math.Round(x + (y - x) * amount);
            return Color.FromArgb(255, Blend(a.R, b.R), Blend(a.G, b.G), Blend(a.B, b.B));
        }
    }

    internal static class Contrast
    {
        private static double Channel(int value)
        {
            double v = value / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        private static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);

        // WCAG contrast ratio, 1 (none) to 21 (black on white).
        public static double Ratio(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }
    }
}

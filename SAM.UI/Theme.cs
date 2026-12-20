using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SAM.UI
{
    // Windows 11 style theming for the WinForms windows: light, dark or follow the system.
    // The chosen mode is stored in theme.txt next to the SAM executables and shared by
    // SAM.Picker and SAM.Game.
    internal static class Theme
    {
        private static bool _Initialized;
        private static ThemeMode _Mode = ThemeMode.System;
        private static DateTime _SettingStamp;
        private static float _DpiScale;
        private static string _FontName;
        private static string _DisplayFontName;
        private static string _GlyphFontName;
        private static bool _GlyphFontChecked;
        private static Palette _HighContrast;
        private static float _TextScale;

        public static Palette Current { get; private set; } = Palette.Light;
        public static ThemeMode Mode => _Mode;

        // Raised after the palette changed (mode switched, or the Windows setting changed).
        public static event EventHandler Changed;

        // In SAM's own folder (where SAM.Picker.exe and SAM.Game.exe live). If that folder is
        // read-only, the choice still applies for the session but is not remembered.
        private static string SettingPath => AppPaths.ThemeSetting;

        public static void Initialize()
        {
            if (_Initialized)
            {
                return;
            }
            _Initialized = true;

            _Mode = Load();
            Current = Resolve();
            ToolStripManager.Renderer = new ModernToolStripRenderer();
            SystemEvents.UserPreferenceChanged += (sender, e) =>
            {
                // High contrast overrides the chosen mode, whichever it is.
                if (_Mode == ThemeMode.System || SystemInformation.HighContrast == true || Current.IsHighContrast == true)
                {
                    _HighContrast = null;
                    Refresh();
                }
            };
        }

        #region mode and persistence

        private static Palette Resolve()
        {
            if (SystemInformation.HighContrast == true)
            {
                return _HighContrast ??= Palette.HighContrast();
            }
            switch (_Mode)
            {
                case ThemeMode.Light: return Palette.Light;
                case ThemeMode.Dark: return Palette.Dark;
                default: return SystemUsesLightApps() ? Palette.Light : Palette.Dark;
            }
        }

        private static bool SystemUsesLightApps()
        {
            try
            {
                return Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme",
                    1) is not int value || value != 0;
            }
            catch (Exception e) when (e is System.Security.SecurityException || e is IOException || e is UnauthorizedAccessException)
            {
                return true;
            }
        }

        private static ThemeMode Load()
        {
            try
            {
                string path = SettingPath;
                if (File.Exists(path) == true)
                {
                    _SettingStamp = File.GetLastWriteTimeUtc(path);
                    return ThemeModeText.Parse(File.ReadAllText(path));
                }

                // One-time move of everything from the earlier per-user location.
                AppPaths.MigrateLegacy();
                if (File.Exists(path) == true)
                {
                    _SettingStamp = File.GetLastWriteTimeUtc(path);
                    return ThemeModeText.Parse(File.ReadAllText(path));
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // fall through to the default
            }
            return ThemeMode.System;
        }

        private static void Save()
        {
            try
            {
                string path = SettingPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, ThemeModeText.ToText(_Mode));
                _SettingStamp = File.GetLastWriteTimeUtc(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // The choice still applies for this session.
            }
        }

        private static void Refresh()
        {
            var palette = Resolve();
            if (ReferenceEquals(palette, Current) == true)
            {
                return;
            }
            Current = palette;
            Changed?.Invoke(null, EventArgs.Empty);
        }

        public static void SetMode(ThemeMode mode)
        {
            _Mode = mode;
            Save();
            Refresh();
        }

        // Picks up a change made in the other SAM window (they share one setting file).
        private static void ReloadFromDisk()
        {
            try
            {
                if (File.Exists(SettingPath) == true && File.GetLastWriteTimeUtc(SettingPath) != _SettingStamp)
                {
                    _Mode = Load();
                    Refresh();
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // ignore
            }
        }

        #endregion

        #region fonts, scale and glyph icons

        public static float DpiScale
        {
            get
            {
                if (_DpiScale == 0)
                {
                    using (var g = Graphics.FromHwnd(IntPtr.Zero))
                    {
                        _DpiScale = g.DpiX / 96f;
                    }
                }
                return _DpiScale;
            }
        }

        public static int S(int pixels) => (int)Math.Round(pixels * DpiScale);

        // Windows' "Text size" setting (Accessibility > Text size), 1 to 2.25. SAM's fonts are
        // set in points, so Windows doesn't enlarge them by itself; they are multiplied by this.
        public static float TextScale
        {
            get
            {
                if (_TextScale == 0)
                {
                    _TextScale = 1f;
                    try
                    {
                        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", 100) is int percent &&
                            percent > 100 && percent <= 225)
                        {
                            _TextScale = percent / 100f;
                        }
                    }
                    catch (Exception e) when (e is System.Security.SecurityException || e is IOException || e is UnauthorizedAccessException)
                    {
                        // normal size
                    }
                }
                return _TextScale;
            }
        }

        private static string Pick(params string[] names)
        {
            using (var fonts = new InstalledFontCollection())
            {
                foreach (var name in names)
                {
                    if (fonts.Families.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        return name;
                    }
                }
            }
            return null;
        }

        // Shared, never-disposed fonts for painting code: creating a Font means a font-family
        // lookup in GDI+, which paint handlers did on every repaint. Callers must not dispose
        // these. (MakeFont still returns a new font the caller owns.)
        private static readonly Dictionary<(string Name, float Size, FontStyle Style, GraphicsUnit Unit), Font> SharedFonts = new();

        private static Font Shared(string name, float size, FontStyle style, GraphicsUnit unit)
        {
            var key = (name, size, style, unit);
            if (SharedFonts.TryGetValue(key, out var font) == false)
            {
                font = new Font(name, size, style, unit);
                SharedFonts[key] = font;
            }
            return font;
        }

        public static Font SharedFont(float points, FontStyle style = FontStyle.Regular, bool display = false)
        {
            string name = display
                ? (_DisplayFontName ??= Pick("Segoe UI Variable Display", "Segoe UI") ?? "Segoe UI")
                : (_FontName ??= Pick("Segoe UI Variable Text", "Segoe UI") ?? "Segoe UI");
            return Shared(name, points * TextScale, style, GraphicsUnit.Point);
        }

        public static Font SharedGlyphFont(int pixels) =>
            Shared(GlyphFontName ?? "Segoe UI", pixels, FontStyle.Regular, GraphicsUnit.Pixel);

        public static Font MakeFont(float points, FontStyle style = FontStyle.Regular, bool display = false)
        {
            string name = display
                ? (_DisplayFontName ??= Pick("Segoe UI Variable Display", "Segoe UI") ?? "Segoe UI")
                : (_FontName ??= Pick("Segoe UI Variable Text", "Segoe UI") ?? "Segoe UI");
            return new Font(name, points * TextScale, style);
        }

        private static string GlyphFontName
        {
            get
            {
                if (_GlyphFontChecked == false)
                {
                    _GlyphFontName = Pick("Segoe Fluent Icons", "Segoe MDL2 Assets");
                    _GlyphFontChecked = true;
                }
                return _GlyphFontName;
            }
        }

        public static bool HasGlyphs => GlyphFontName != null;

        public static int IconSize => S(18);

        #endregion

        #region native

        private static class Native
        {
            [DllImport("dwmapi.dll")]
            public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

            [StructLayout(LayoutKind.Sequential)]
            public struct Margins
            {
                public int Left, Right, Top, Bottom;
            }

            [DllImport("dwmapi.dll")]
            public static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

            [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
            public static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);
        }

        private static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

        private static void SetAttribute(IntPtr handle, int attribute, int value)
        {
            try
            {
                Native.DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                // Older Windows: the title bar simply keeps the system look.
            }
        }

        // Dark title bar plus a caption and border matching the window background (Windows 11).
        private static void ApplyTitleBar(Form form)
        {
            if (form.IsHandleCreated == false)
            {
                return;
            }

            var p = Current;
            IntPtr handle = form.Handle;
            int dark = p.IsDark ? 1 : 0;
            SetAttribute(handle, 20, dark); // DWMWA_USE_IMMERSIVE_DARK_MODE
            SetAttribute(handle, 19, dark); // same switch on early Windows 10 builds
            SetAttribute(handle, 35, ColorRef(p.Background)); // DWMWA_CAPTION_COLOR
            SetAttribute(handle, 36, ColorRef(p.Text)); // DWMWA_TEXT_COLOR
            SetAttribute(handle, 34, ColorRef(p.Border)); // DWMWA_BORDER_COLOR
        }

        // Flyouts: rounded corners, a themed 1px border and the DWM drop shadow (Windows 11).
        public static void ApplyPopupFrame(Form popup)
        {
            if (popup.IsHandleCreated == false)
            {
                return;
            }

            IntPtr handle = popup.Handle;
            SetAttribute(handle, 2, 2); // DWMWA_NCRENDERING_POLICY = enabled: lets DWM draw the shadow
            SetAttribute(handle, 33, 2); // DWMWA_WINDOW_CORNER_PREFERENCE = round
            SetAttribute(handle, 34, ColorRef(Current.Border)); // DWMWA_BORDER_COLOR
            try
            {
                var margins = new Native.Margins { Left = 1, Right = 1, Top = 1, Bottom = 1 };
                Native.DwmExtendFrameIntoClientArea(handle, ref margins);
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                // no DWM shadow; CS_DROPSHADOW is used instead on older Windows
            }
        }

        private static void SetControlTheme(Control control, string darkTheme, string lightTheme)
        {
            OnHandle(control, () =>
            {
                try
                {
                    Native.SetWindowTheme(control.Handle, Current.IsDark ? darkTheme : lightTheme, null);
                }
                catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
                {
                    // not themed
                }
            });
        }

        private static void OnHandle(Control control, Action action)
        {
            if (control.IsHandleCreated == true)
            {
                action();
                return;
            }

            EventHandler handler = null;
            handler = (sender, e) =>
            {
                control.HandleCreated -= handler;
                action();
            };
            control.HandleCreated += handler;
        }

        #endregion

        #region applying the theme

        // Styles the form and everything on it now, and again whenever the theme changes.
        public static void Attach(Form form)
        {
            Initialize();

            EventHandler changed = (sender, e) => ApplyForm(form);
            Changed += changed;
            form.FormClosed += (sender, e) => Changed -= changed;
            form.HandleCreated += (sender, e) => ApplyTitleBar(form);
            form.Activated += (sender, e) => ReloadFromDisk();
            ApplyForm(form);
        }

        // A card whose tone changed: its children are drawn on the new fill.
        public static void RestyleCard(PaneCard card)
        {
            StyleChildren(card, card.Fill);
            card.Invalidate(true);
        }

        // Styles a window again, for controls added after it was attached.
        public static void Restyle(Form form) => ApplyForm(form);

        private static void ApplyForm(Form form)
        {
            var p = Current;
            Color back = p.Background; // flyouts match the window they open from
            form.BackColor = back;
            form.ForeColor = p.Text;
            StyleChildren(form, back);
            ApplyTitleBar(form);
            form.Invalidate(true);
        }

        private static void StyleChildren(Control parent, Color back)
        {
            foreach (Control child in parent.Controls)
            {
                Style(child, back);
            }
        }

        private static Color InputBack(Color back) => back == Current.Surface ? Current.Background : Current.Surface;

        private static void Style(Control c, Color back)
        {
            var p = Current;
            c.ForeColor = p.Text;

            switch (c)
            {
                case PaneCard paneCard:
                    paneCard.BackColor = back;
                    StyleChildren(paneCard, paneCard.Fill);
                    paneCard.Invalidate();
                    return;

                case ModernButton button:
                    button.BackColor = back;
                    button.Invalidate();
                    return;

                case SearchBox search:
                    search.BackColor = back;
                    search.ApplyTheme(InputBack(back));
                    return;

                case NumberBox number:
                    number.BackColor = back;
                    number.ApplyTheme(InputBack(back));
                    return;

                case Separator separator:
                    separator.Invalidate();
                    return;

                case PivotBar pivot:
                    pivot.BackColor = back;
                    pivot.Invalidate();
                    return;

                case TextBox box:
                    box.BackColor = InputBack(back);
                    box.BorderStyle = BorderStyle.FixedSingle;
                    SetControlTheme(box, "DarkMode_CFD", null);
                    return;

                case NumericUpDown number:
                    number.BackColor = InputBack(back);
                    number.BorderStyle = BorderStyle.FixedSingle;
                    foreach (Control part in number.Controls)
                    {
                        SetControlTheme(part, "DarkMode_Explorer", null);
                    }
                    return;

                case ListView list:
                    list.BackColor = list.Tag is string tag && tag == "canvas" ? p.Background : p.Surface;
                    list.BorderStyle = BorderStyle.None;
                    SetControlTheme(list, "DarkMode_ItemsView", "Explorer");
                    return;

                case DataGridView grid:
                    StyleGrid(grid, back);
                    return;

                case ToolStrip strip:
                    StyleToolStrip(strip, back);
                    return;

                case TabControl tabs:
                    foreach (TabPage page in tabs.TabPages)
                    {
                        page.UseVisualStyleBackColor = false;
                        page.BackColor = back;
                        page.ForeColor = p.Text;
                        StyleChildren(page, back);
                    }
                    return;

                case LinkLabel link:
                    link.BackColor = back;
                    link.ForeColor = p.TextMuted;
                    link.LinkColor = p.Link;
                    link.ActiveLinkColor = p.Link;
                    link.VisitedLinkColor = p.Link;
                    link.DisabledLinkColor = p.TextDisabled;
                    return;

                case Label label:
                    label.BackColor = back;
                    label.ForeColor = label.Tag is string kind
                        ? (kind == "muted" ? p.TextMuted : kind == "danger" ? p.Danger : p.Text)
                        : p.Text;
                    return;

                case CheckBox check:
                    check.BackColor = back;
                    return;

                case ScrollBar _:
                    SetControlTheme(c, "DarkMode_Explorer", null);
                    return;

                default:
                    c.BackColor = back;
                    StyleChildren(c, back);
                    return;
            }
        }

        private static void StyleGrid(DataGridView grid, Color back)
        {
            // Colours only; ModernGrid owns the layout and painting. Rows sit on the page like the
            // achievement list rather than in a boxed panel.
            var p = Current;
            grid.BackgroundColor = back;
            grid.GridColor = p.Border;

            var header = grid.ColumnHeadersDefaultCellStyle;
            header.BackColor = back;
            header.ForeColor = p.TextMuted;
            header.SelectionBackColor = back;
            header.SelectionForeColor = p.TextMuted;

            var cells = grid.DefaultCellStyle;
            cells.BackColor = back;
            cells.ForeColor = p.Text;
            cells.SelectionBackColor = p.Selected;
            cells.SelectionForeColor = p.IsHighContrast ? p.AccentText : p.Text;
            cells.Padding = new Padding(S(12), 0, S(12), 0);

            foreach (Control part in grid.Controls)
            {
                if (part is ScrollBar)
                {
                    SetControlTheme(part, "DarkMode_Explorer", null);
                }
            }
            grid.Invalidate();
        }

        private static void StyleToolStrip(ToolStrip strip, Color back)
        {
            var p = Current;
            strip.BackColor = back;
            strip.ForeColor = p.Text;
            strip.GripStyle = ToolStripGripStyle.Hidden;
            if (strip is StatusStrip status)
            {
                status.SizingGrip = false;
            }
            else if (HasGlyphs == true)
            {
                strip.ImageScalingSize = new Size(IconSize, IconSize);
            }
            StyleItems(strip.Items);
            strip.Invalidate();
        }

        private static void StyleItems(ToolStripItemCollection items)
        {
            var p = Current;
            foreach (ToolStripItem item in items)
            {
                item.ForeColor = item is ToolStripStatusLabel ? p.TextMuted : p.Text;

                if (item is ToolStripTextBox textBox)
                {
                    textBox.TextBox.BackColor = p.Surface;
                    textBox.TextBox.ForeColor = p.Text;
                    textBox.BorderStyle = BorderStyle.FixedSingle;
                }
                else if (item is ToolStripLabel label && label.Tag is string tag && tag == "muted")
                {
                    label.ForeColor = p.TextMuted;
                }

                if (item is ToolStripDropDownItem dropDown && dropDown.HasDropDownItems == true)
                {
                    dropDown.DropDown.BackColor = p.Surface;
                    StyleItems(dropDown.DropDownItems);
                }
            }
        }

        #endregion
    }
}

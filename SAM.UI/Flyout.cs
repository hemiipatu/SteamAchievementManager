using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SAM.UI
{
    // A Windows 11 style flyout: a borderless popup with rounded corners and a shadow that opens
    // next to a button and closes when you click elsewhere or press Esc.
    internal class Flyout : Form
    {
        // Opening slides the flyout a few pixels out from its button while it fades in; closing
        // fades it out quickly. Eased like the rest of SAM's motion (see Motion).
        private const double OpenMs = 150;
        private const double CloseMs = 80;

        private DateTime _HiddenAt;
        private Motion _Reveal;
        private Point _Target;
        private int _Slide;
        private bool _Closing;

        public Flyout()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.Manual;
            this.KeyPreview = true;
            this.AutoSize = true;
            this.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this.Padding = new Padding(Theme.S(8));
            this.Font = Theme.MakeFont(9f);
            this.DoubleBuffered = true;
        }

        private static bool IsWindows11 => Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: not in Alt+Tab
                if (IsWindows11 == false)
                {
                    cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW (Windows 11 uses the DWM shadow)
                }
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => false;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyPopupFrame(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (IsWindows11 == false)
            {
                // Windows 11 draws a rounded border itself; earlier versions get a square one.
                using (var pen = new Pen(Theme.Current.Border))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, this.Width - 1, this.Height - 1);
                }
            }
        }

        // A form's Padding only affects docked children, so place the content inside the padding
        // ourselves; AutoSize then adds the same padding on the right and bottom.
        protected override void OnLayout(LayoutEventArgs levent)
        {
            foreach (Control child in this.Controls)
            {
                if (child.Dock == DockStyle.None)
                {
                    child.Location = new Point(this.Padding.Left, this.Padding.Top);
                }
            }
            base.OnLayout(levent);
        }

        // You clicked somewhere else. Hiding while Windows is still moving activation away
        // makes it pick "the next window", which can be another application, so hide only once
        // the switch has finished. Activation has already gone where you clicked.
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (this.Visible == true)
            {
                this._HiddenAt = DateTime.UtcNow;
                this.BeginInvoke(new Action(() =>
                {
                    if (this.IsDisposed == false && Form.ActiveForm != this)
                    {
                        this.FadeOut();
                    }
                }));
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                this.HideFlyout();
            }
            base.OnKeyDown(e);
        }

        // Closing from inside the flyout (Esc, a choice, Add): hand activation back to the SAM
        // window first, so Windows doesn't bring another application to the front.
        public void HideFlyout()
        {
            if (this.Visible == false)
            {
                return;
            }

            this._HiddenAt = DateTime.UtcNow;
            if (Form.ActiveForm == this && this.Owner != null && this.Owner.IsDisposed == false)
            {
                this.Owner.Activate();
            }
            this.FadeOut();
        }

        private Motion Reveal
        {
            get
            {
                if (this._Reveal == null)
                {
                    this._Reveal = new Motion(this);
                    this._Reveal.Changed += this.OnRevealChanged;
                    this._Reveal.Finished += this.OnRevealFinished;
                    this.Disposed += (sender, e) => this._Reveal.Dispose();
                }
                return this._Reveal;
            }
        }

        private void OnRevealChanged()
        {
            double value = this._Reveal.Value;
            this.Opacity = Math.Max(0.0, Math.Min(1.0, value));
            if (this._Closing == false)
            {
                this.Location = new Point(this._Target.X, this._Target.Y + (int)Math.Round((1 - value) * this._Slide));
            }
        }

        private void OnRevealFinished()
        {
            if (this._Closing == true && this._Reveal.Value <= 0)
            {
                this._Closing = false;
                this.Hide();
                this.Opacity = 1.0;
            }
        }

        private void FadeOut()
        {
            if (this.Visible == false || this._Closing == true)
            {
                return;
            }
            this._Closing = true;
            this.Reveal.To(0, CloseMs);
        }

        public void ShowNear(Control anchor) =>
            this.ShowNear(anchor.RectangleToScreen(anchor.ClientRectangle), anchor.FindForm());

        public void ShowNear(ToolStripItem anchor) =>
            this.ShowNear(anchor.Owner.RectangleToScreen(anchor.Bounds), anchor.Owner.FindForm());

        // Opens below the anchor, right edges aligned, kept on screen. Clicking the anchor again
        // while open closes it (the click first deactivates the flyout, so ignore an immediate reopen).
        public void ShowNear(Rectangle anchor, Form owner)
        {
            if ((DateTime.UtcNow - this._HiddenAt).TotalMilliseconds < 250)
            {
                return;
            }

            this.CreateControl();
            this.PerformLayout();
            var size = this.Size;
            var area = Screen.FromRectangle(anchor).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(anchor.Right - size.Width, area.Right - size.Width));
            int y = anchor.Bottom + Theme.S(6);
            // Slides away from the button: down when below it, up when there's only room above.
            this._Slide = -Theme.S(8);
            if (y + size.Height > area.Bottom)
            {
                y = anchor.Top - Theme.S(6) - size.Height;
                this._Slide = Theme.S(8);
            }
            this._Target = new Point(x, y);

            if (this.Owner != owner)
            {
                this.Owner = owner;
            }

            // Reopened while still fading out: carry on from where the fade got to.
            bool fromHidden = this.Visible == false;
            this._Closing = false;
            if (fromHidden == true)
            {
                this.Opacity = 0;
                this.Location = new Point(x, y + this._Slide);
            }
            this.Show();
            this.Activate();
            if (fromHidden == true)
            {
                this.Reveal.Snap(0);
            }
            this.Reveal.To(1, OpenMs);
        }
    }

    // The theme picker: System / Light / Dark rows with a tick on the current one.
    internal sealed class ThemeFlyout : Flyout
    {
        private readonly (ThemeMode Mode, ModernButton Row)[] _Rows;

        public ThemeFlyout()
        {
            this.Padding = new Padding(Theme.S(4));

            var layout = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Margin = Padding.Empty,
            };

            layout.Controls.Add(new Label
            {
                Text = "Theme",
                AutoSize = true,
                Tag = "muted",
                Margin = new Padding(Theme.S(12), Theme.S(4), 0, Theme.S(4)),
            });

            var entries = new[]
            {
                (Mode: ThemeMode.System, Text: "Use system setting", Glyph: SAM.UI.Glyph.System),
                (Mode: ThemeMode.Light, Text: "Light", Glyph: SAM.UI.Glyph.Light),
                (Mode: ThemeMode.Dark, Text: "Dark", Glyph: SAM.UI.Glyph.Dark),
            };
            this._Rows = new (ThemeMode, ModernButton)[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var mode = entries[i].Mode;
                var row = new ModernButton
                {
                    Kind = ButtonKind.Subtle,
                    Text = entries[i].Text,
                    Glyph = entries[i].Glyph,
                    LeftAligned = true,
                    ShowCheck = true,
                    AutoSize = false,
                    Size = new Size(Theme.S(216), Theme.S(36)),
                    Margin = new Padding(0, 0, 0, Theme.S(2)),
                };
                row.Click += (sender, e) =>
                {
                    Theme.SetMode(mode);
                    this.UpdateChecks();
                    this.HideFlyout();
                };
                this._Rows[i] = (mode, row);
                layout.Controls.Add(row);
            }

            this.Controls.Add(layout);
            this.VisibleChanged += (sender, e) => this.UpdateChecks();
            Theme.Attach(this);
        }

        private void UpdateChecks()
        {
            foreach (var (mode, row) in this._Rows)
            {
                row.Checked = mode == Theme.Mode;
            }
        }
    }

    // A text box that draws its own placeholder in the theme's muted colour (the system cue
    // banner renders inconsistently in borderless and dark-themed boxes).
    internal sealed class PlaceholderTextBox : TextBox
    {
        private string _Placeholder;
        private Color _PlaceholderColor = SystemColors.GrayText;

        public string Placeholder
        {
            get => this._Placeholder;
            set
            {
                this._Placeholder = value;
                this.Invalidate();
            }
        }

        public Color PlaceholderColor
        {
            get => this._PlaceholderColor;
            set
            {
                this._PlaceholderColor = value;
                this.Invalidate();
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // No inner margins, so the placeholder and typed text start at the same spot.
            SendMessage(this.Handle, 0x00D3 /* EM_SETMARGINS */, (IntPtr)3 /* left | right */, IntPtr.Zero);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            switch (m.Msg)
            {
                // Besides WM_PAINT, the edit control repaints its text area directly (no
                // WM_PAINT) when clicked, focused or typed in, which wiped the hint. Draw it
                // again after each of those so it is always there, faded while focused.
                case 0x000F: // WM_PAINT
                case 0x0007: // WM_SETFOCUS
                case 0x0008: // WM_KILLFOCUS
                case 0x0201: // WM_LBUTTONDOWN
                case 0x0202: // WM_LBUTTONUP
                case 0x0203: // WM_LBUTTONDBLCLK
                case 0x0100: // WM_KEYDOWN
                case 0x0101: // WM_KEYUP
                case 0x00B1: // EM_SETSEL
                    this.DrawPlaceholder();
                    break;
            }
        }

        private void DrawPlaceholder()
        {
            if (this.TextLength != 0 || string.IsNullOrEmpty(this._Placeholder) == true || this.IsHandleCreated == false)
            {
                return;
            }

            // While the box has focus the hint fades back, but stays until you type.
            Color color = this.Focused == true
                ? Palette.Mix(this._PlaceholderColor, this.BackColor, 0.55)
                : this._PlaceholderColor;
            using (var g = this.CreateGraphics())
            {
                TextRenderer.DrawText(
                    g, this._Placeholder, this.Font, this.ClientRectangle, color, this.BackColor,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (this.TextLength == 0)
            {
                this.Invalidate();
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            this.Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            this.Invalidate();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Windows.Forms;

namespace SAM.UI
{
    // A drop-in replacement for MessageBox.Show drawn in SAM's theme, laid out like a Windows 11
    // content dialog: a coloured status icon, a bold title (the caption), the message, and a
    // footer band with the buttons centred (the first affirmative one in the accent colour).
    // Behaves like MessageBox: Enter picks the default button, Esc the cancel one (when the
    // buttons have one), the matching system sound plays, and Ctrl+C copies the text.
    internal static class ThemedMessageBox
    {
        public static DialogResult Show(string text) =>
            Show(null, text, "", MessageBoxButtons.OK, MessageBoxIcon.None);

        public static DialogResult Show(string text, string caption) =>
            Show(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None);

        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons) =>
            Show(null, text, caption, buttons, MessageBoxIcon.None);

        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) =>
            Show(null, text, caption, buttons, icon);

        public static DialogResult Show(IWin32Window owner, string text) =>
            Show(owner, text, "", MessageBoxButtons.OK, MessageBoxIcon.None);

        public static DialogResult Show(IWin32Window owner, string text, string caption) =>
            Show(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None);

        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons) =>
            Show(owner, text, caption, buttons, MessageBoxIcon.None);

        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            Theme.Initialize();
            using (var dialog = new Dialog(text ?? "", caption ?? "", buttons, icon, owner != null))
            {
                return owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
            }
        }

        // A box with its own button labels, first one the default; Esc and the close box give
        // cancel (DialogResult.None disables them).
        public static DialogResult Show(IWin32Window owner, string text, string caption,
            (string Text, DialogResult Result)[] choices, DialogResult cancel, MessageBoxIcon icon)
        {
            Theme.Initialize();
            using (var dialog = new Dialog(text ?? "", caption ?? "", choices, cancel, icon, owner != null))
            {
                return owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
            }
        }

        private enum Kind { None, Error, Warning, Information, Question }

        // MessageBoxIcon has aliases with the same values (Hand = Stop = Error, and so on).
        private static Kind KindOf(MessageBoxIcon icon) => icon switch
        {
            MessageBoxIcon.Error => Kind.Error,
            MessageBoxIcon.Warning => Kind.Warning,
            MessageBoxIcon.Information => Kind.Information,
            MessageBoxIcon.Question => Kind.Question,
            _ => Kind.None,
        };

        private static (string Text, DialogResult Result)[] ButtonsOf(MessageBoxButtons buttons) => buttons switch
        {
            MessageBoxButtons.OKCancel => new[] { ("OK", DialogResult.OK), ("Cancel", DialogResult.Cancel) },
            MessageBoxButtons.YesNo => new[] { ("Yes", DialogResult.Yes), ("No", DialogResult.No) },
            MessageBoxButtons.YesNoCancel => new[] { ("Yes", DialogResult.Yes), ("No", DialogResult.No), ("Cancel", DialogResult.Cancel) },
            MessageBoxButtons.RetryCancel => new[] { ("Retry", DialogResult.Retry), ("Cancel", DialogResult.Cancel) },
            MessageBoxButtons.AbortRetryIgnore => new[] { ("Abort", DialogResult.Abort), ("Retry", DialogResult.Retry), ("Ignore", DialogResult.Ignore) },
            _ => new[] { ("OK", DialogResult.OK) },
        };

        // What Esc (and the close box) mean, as with MessageBox; None when they are disabled.
        private static DialogResult CancelOf(MessageBoxButtons buttons) => buttons switch
        {
            MessageBoxButtons.OK => DialogResult.OK,
            MessageBoxButtons.OKCancel => DialogResult.Cancel,
            MessageBoxButtons.YesNoCancel => DialogResult.Cancel,
            MessageBoxButtons.RetryCancel => DialogResult.Cancel,
            _ => DialogResult.None,
        };

        private sealed class Dialog : Form
        {
            private readonly string _Text;
            private readonly string _Caption;
            private readonly Kind _Kind;
            private readonly DialogResult _Cancel;
            private readonly Panel _Footer = new() { Dock = DockStyle.Bottom };
            private readonly Panel _Icon = new();

            public Dialog(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, bool hasOwner)
                : this(text, caption, ButtonsOf(buttons), CancelOf(buttons), icon, hasOwner)
            {
            }

            public Dialog(string text, string caption, (string Text, DialogResult Result)[] choices, DialogResult cancel,
                MessageBoxIcon icon, bool hasOwner)
            {
                this._Text = text;
                this._Caption = caption;
                this._Kind = KindOf(icon);
                this._Cancel = cancel;

                // The caption is shown as the heading, so the title bar only needs it when the box
                // has its own taskbar entry.
                this.Text = hasOwner ? "" : caption;
                this.Font = Theme.MakeFont(9f);
                this.FormBorderStyle = FormBorderStyle.FixedDialog;
                this.MaximizeBox = false;
                this.MinimizeBox = false;
                this.ShowIcon = false;
                this.ShowInTaskbar = hasOwner == false; // a startup error still needs a taskbar entry
                this.StartPosition = hasOwner ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                this.KeyPreview = true;
                this.AutoScaleMode = AutoScaleMode.None;
                this.ControlBox = this._Cancel != DialogResult.None;

                // --- Body: icon, title and message.
                int pad = Theme.S(24);
                int iconSize = this._Kind == Kind.None ? 0 : Theme.S(32);
                int iconGap = iconSize > 0 ? Theme.S(16) : 0;
                int textWidth = Theme.S(420);

                var title = new Label
                {
                    Text = caption,
                    AutoSize = true,
                    MaximumSize = new Size(textWidth, 0),
                    Font = Theme.MakeFont(13f, FontStyle.Bold, display: true),
                    UseMnemonic = false,
                    Visible = string.IsNullOrEmpty(caption) == false,
                };
                var message = new Label
                {
                    Text = text,
                    AutoSize = true,
                    MaximumSize = new Size(textWidth, 0),
                    UseMnemonic = false,
                };

                var made = new List<ModernButton>();
                for (int i = 0; i < choices.Length; i++)
                {
                    made.Add(new ModernButton
                    {
                        Text = choices[i].Text,
                        DialogResult = choices[i].Result,
                        Kind = i == 0 ? ButtonKind.Primary : ButtonKind.Secondary,
                        AutoSize = false,
                    });
                }
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
                foreach (var button in made)
                {
                    row.Controls.Add(button);
                }
                this.AcceptButton = made[0];
                foreach (var button in made)
                {
                    if (button.DialogResult == this._Cancel)
                    {
                        this.CancelButton = button;
                    }
                }
                this._Footer.Paint += this.OnPaintFooter;
                this._Footer.Controls.Add(row);
                this._Icon.Paint += this.OnPaintIcon;
                this._Icon.Visible = iconSize > 0;
                this.Controls.Add(title);
                this.Controls.Add(message);
                this.Controls.Add(this._Icon);
                this.Controls.Add(this._Footer);

                Theme.Attach(this);
                // The footer band is a step off the window colour, like a Windows 11 dialog's.
                this.ApplyFooterColours();
                Theme.Changed += this.OnThemeChanged;

                // Measured once the theme has set the final fonts.
                this.Load += (sender, e) => Arrange();

                void Arrange()
                {
                    int left = pad + iconSize + iconGap;
                    title.Location = new Point(left, pad);
                    var titleSize = title.Visible ? title.GetPreferredSize(Size.Empty) : Size.Empty;
                    int messageTop = title.Visible ? pad + titleSize.Height + Theme.S(8) : pad;
                    message.Location = new Point(left, messageTop);
                    var messageSize = message.GetPreferredSize(Size.Empty);

                    int contentWidth = Math.Max(Math.Max(titleSize.Width, messageSize.Width), Theme.S(260));
                    int bodyHeight = Math.Max(messageTop + messageSize.Height, pad + iconSize) + pad;

                    // Centred between the top of the dialog and the footer.
                    this._Icon.SetBounds(pad, (bodyHeight - iconSize) / 2, iconSize, iconSize);
                    // --- Footer: buttons centred, equal widths, the first in the accent colour.
                    int buttonWidth = Theme.S(96);
                    foreach (var button in made)
                    {
                        buttonWidth = Math.Max(buttonWidth, button.GetPreferredSize(Size.Empty).Width);
                    }
                    int buttonHeight = made[0].GetPreferredSize(Size.Empty).Height;
                    for (int i = 0; i < made.Count; i++)
                    {
                        made[i].Size = new Size(buttonWidth, buttonHeight);
                        made[i].Margin = new Padding(i == 0 ? 0 : Theme.S(8), 0, 0, 0);
                    }

                    int footerPad = Theme.S(20);
                    var rowSize = row.GetPreferredSize(Size.Empty);
                    this._Footer.Height = rowSize.Height + (footerPad * 2);

                    int width = Math.Max(left + contentWidth + pad, rowSize.Width + (pad * 2));
                    this.ClientSize = new Size(width, bodyHeight + this._Footer.Height);
                    row.Location = new Point((width - rowSize.Width) / 2, footerPad);
                }
            }

            private void OnThemeChanged(object sender, EventArgs e) => this.ApplyFooterColours();

            private void ApplyFooterColours()
            {
                var p = Theme.Current;
                Color band = p.Surface;
                this._Footer.BackColor = band;
                foreach (Control child in this._Footer.Controls)
                {
                    child.BackColor = band;
                    foreach (Control button in child.Controls)
                    {
                        button.BackColor = band;
                        button.Invalidate();
                    }
                }
                this._Icon.BackColor = this.BackColor;
                this._Footer.Invalidate();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                Theme.Changed -= this.OnThemeChanged;
                base.OnFormClosed(e);
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                switch (this._Kind)
                {
                    case Kind.Error: SystemSounds.Hand.Play(); break;
                    case Kind.Warning: SystemSounds.Exclamation.Play(); break;
                    case Kind.Information: SystemSounds.Asterisk.Play(); break;
                    case Kind.Question: SystemSounds.Question.Play(); break;
                }
                (this.AcceptButton as Control)?.Focus();
            }

            // Closing with the title bar's X (or Alt+F4) answers like MessageBox: Cancel, OK for a
            // lone OK button, and not at all for Yes/No and Abort/Retry/Ignore.
            protected override void OnFormClosing(FormClosingEventArgs e)
            {
                if (this.DialogResult == DialogResult.None || this.DialogResult == DialogResult.Cancel && this._Cancel != DialogResult.Cancel)
                {
                    if (this._Cancel == DialogResult.None && e.CloseReason == CloseReason.UserClosing)
                    {
                        e.Cancel = true;
                        return;
                    }
                    this.DialogResult = this._Cancel;
                }
                base.OnFormClosing(e);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.Control == true && e.KeyCode == Keys.C)
                {
                    // Same layout as a standard message box's copy.
                    try
                    {
                        Clipboard.SetText($"---------------------------\r\n{this._Caption}\r\n---------------------------\r\n{this._Text}\r\n---------------------------");
                    }
                    catch (System.Runtime.InteropServices.ExternalException)
                    {
                        // Clipboard busy; nothing to do.
                    }
                    e.Handled = true;
                }
                base.OnKeyDown(e);
            }

            private void OnPaintFooter(object sender, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Current.Border))
                {
                    e.Graphics.DrawLine(pen, 0, 0, this._Footer.Width, 0);
                }
            }

            // A filled circle in the status colour with a white symbol, like Windows 11's.
            private void OnPaintIcon(object sender, PaintEventArgs e)
            {
                var p = Theme.Current;
                var g = e.Graphics;
                g.Clear(this.BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color color = this._Kind switch
                {
                    Kind.Error => p.Danger,
                    Kind.Warning => p.IsDark ? Color.FromArgb(0xFC, 0xE1, 0x00) : Color.FromArgb(0x9D, 0x5D, 0x00),
                    _ => p.Accent,
                };
                Color mark = this._Kind == Kind.Warning && p.IsDark ? Color.FromArgb(0x20, 0x20, 0x20) : Color.White;
                var circle = new RectangleF(0.5f, 0.5f, this._Icon.Width - 1.5f, this._Icon.Height - 1.5f);
                using (var brush = new SolidBrush(color))
                {
                    g.FillEllipse(brush, circle);
                }

                float cx = circle.X + (circle.Width / 2f);
                float cy = circle.Y + (circle.Height / 2f);
                float unit = circle.Width / 32f;
                using (var pen = new Pen(mark, 2.6f * unit) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var dot = new SolidBrush(mark))
                {
                    switch (this._Kind)
                    {
                        case Kind.Error:
                            g.DrawLine(pen, cx - (6 * unit), cy - (6 * unit), cx + (6 * unit), cy + (6 * unit));
                            g.DrawLine(pen, cx + (6 * unit), cy - (6 * unit), cx - (6 * unit), cy + (6 * unit));
                            break;
                        case Kind.Warning:
                            g.DrawLine(pen, cx, cy - (8 * unit), cx, cy + (2 * unit));
                            g.FillEllipse(dot, cx - (1.8f * unit), cy + (5.5f * unit), 3.6f * unit, 3.6f * unit);
                            break;
                        case Kind.Information:
                            g.FillEllipse(dot, cx - (1.8f * unit), cy - (9.5f * unit), 3.6f * unit, 3.6f * unit);
                            g.DrawLine(pen, cx, cy - (2 * unit), cx, cy + (8 * unit));
                            break;
                        case Kind.Question:
                            using (var path = new GraphicsPath())
                            {
                                path.AddArc(cx - (5 * unit), cy - (10 * unit), 10 * unit, 10 * unit, 180, 270);
                                path.AddLine(cx, cy, cx, cy + (2.5f * unit));
                                g.DrawPath(pen, path);
                            }
                            g.FillEllipse(dot, cx - (1.8f * unit), cy + (6 * unit), 3.6f * unit, 3.6f * unit);
                            break;
                    }
                }
            }
        }
    }
}

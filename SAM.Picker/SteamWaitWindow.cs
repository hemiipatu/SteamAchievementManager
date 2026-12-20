using System;
using System.Drawing;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Picker
{
    // Shown at start when Steam isn't running (or isn't signed in yet): it offers to start
    // Steam, then tries again every two seconds and closes by itself once Steam answers.
    internal sealed class SteamWaitWindow : Form
    {
        private readonly Func<API.Client> _Connect;
        private readonly Timer _Retry = new() { Interval = 2000 };

        // The connected client, once Steam answered; null if the window was closed first.
        public API.Client Client { get; private set; }

        public SteamWaitWindow(Func<API.Client> connect)
        {
            this._Connect = connect;
            this.Text = "Steam Achievement Manager";
            this.Font = Theme.MakeFont(9f);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.AutoScaleMode = AutoScaleMode.None;
            this.Icon = Resources.WindowIcon;

            int width = Theme.S(460);
            var layout = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(Theme.S(28), Theme.S(24), Theme.S(28), Theme.S(24)),
            };
            var heading = new Label
            {
                Text = "Steam isn't running",
                AutoSize = true,
                Font = Theme.MakeFont(16f, FontStyle.Bold, display: true),
                Margin = new Padding(0, 0, 0, Theme.S(8)),
            };
            var body = new Label
            {
                Text = "SAM reads and changes achievements through the Steam app on this PC. " +
                    "Start Steam and sign in; this window carries on by itself as soon as Steam is ready.",
                AutoSize = true,
                MaximumSize = new Size(width, 0),
                Tag = "muted",
                Margin = new Padding(0, 0, 0, Theme.S(18)),
            };
            var start = new ModernButton { Text = "Start Steam", Kind = ButtonKind.Primary, Margin = new Padding(0, 0, Theme.S(12), 0) };
            start.Click += (sender, e) =>
            {
                if (Browser.TryOpen("steam://open/main") == false)
                {
                    ThemedMessageBox.Show(this, "Couldn't start Steam. Start it from the Start menu instead.",
                        "Start Steam", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            var waiting = new ModernButton
            {
                Text = "Waiting for Steam…",
                Kind = ButtonKind.Subtle,
                Glyph = Glyph.Refresh,
                Spinning = true,
                TabStop = false, // a status, not an action
                Margin = Padding.Empty,
                AccessibleName = "Waiting for Steam",
            };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, Theme.S(14)) };
            row.Controls.Add(start);
            row.Controls.Add(waiting);
            var why = new LinkLabel
            {
                Text = "Why does SAM need Steam?",
                AutoSize = true,
                LinkBehavior = LinkBehavior.HoverUnderline,
                Margin = Padding.Empty,
            };
            why.LinkClicked += (sender, e) => HelpLinks.Open(this, HelpLinks.Steam);

            layout.Controls.AddRange(new Control[] { heading, body, row, why });
            this.Controls.Add(layout);
            this.ClientSize = layout.PreferredSize;
            this.AcceptButton = start;

            this._Retry.Tick += (sender, e) => this.TryConnect();
            this.Shown += (sender, e) =>
            {
                start.Focus();
                Announce.Polite(this, "Steam isn't running. Waiting for Steam.");
                this._Retry.Start();
            };
            this.FormClosed += (sender, e) => this._Retry.Dispose();
            Theme.Attach(this);
        }

        private void TryConnect()
        {
            var client = this._Connect();
            if (client != null)
            {
                this._Retry.Stop();
                this.Client = client;
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F1)
            {
                HelpLinks.Open(this, HelpLinks.Steam);
                return true;
            }
            if (keyData == Keys.Escape)
            {
                this.Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}

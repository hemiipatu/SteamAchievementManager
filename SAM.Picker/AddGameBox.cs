using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Picker
{
    // "Add game" in the picker header. Collapsed it is a button; clicked, it animates open into
    // an App ID field with Add and close buttons, and animates shut again afterwards.
    internal sealed class AddGameBox : Control
    {
        private static readonly TimeSpan AnimationTime = TimeSpan.FromMilliseconds(200);

        private readonly ModernButton _Open = new()
        {
            Text = "Add game",
            Glyph = SAM.UI.Glyph.Add,
            Kind = ButtonKind.Secondary,
            AutoSize = false,
            Margin = Padding.Empty,
        };
        private readonly SearchBox _Field = new()
        {
            ShowIcon = false,
            Placeholder = "App ID, e.g. 480",
            Margin = Padding.Empty,
        };
        private readonly ModernButton _Add = new()
        {
            Text = "Add",
            Kind = ButtonKind.Primary,
            AutoSize = false,
            Margin = Padding.Empty,
        };
        private readonly ModernButton _Close = new()
        {
            Kind = ButtonKind.Subtle,
            Glyph = SAM.UI.Glyph.Clear,
            AutoSize = false,
            Margin = Padding.Empty,
        };

        private readonly Timer _Timer = new() { Interval = 5 };
        private readonly Stopwatch _Clock = new();
        private int _From;
        private int _To;
        private int _Reveal;
        private bool _Expanded;

        public AddGameBox()
        {
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            this.Height = Theme.S(36);
            // Always full size and fixed in place; the search box (above it) covers all but the
            // revealed part, so the animation never moves a window (which smeared the content).
            this.Width = this.ExpandedWidth;
            this._Reveal = this.CollapsedWidth;
            this.Controls.AddRange(new Control[] { this._Open, this._Field, this._Add, this._Close });
            this.ShowExpandedParts(false);

            if (Theme.HasGlyphs == false)
            {
                this._Close.Text = "x";
            }

            this._Open.Click += (sender, e) => this.Expand();
            this._Add.Click += (sender, e) => this.Submit();
            this._Close.Click += (sender, e) => this.Collapse();
            this._Field.TextChanged += (sender, e) => this._Field.HasError = false;
            this._Field.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    this.Submit();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    this.Collapse();
                }
            };

            // Clicking elsewhere closes it, unless an ID has been typed (so it isn't lost).
            this._Field.InnerBox.LostFocus += (sender, e) =>
            {
                if (this.IsHandleCreated == false)
                {
                    return;
                }
                this.BeginInvoke(new Action(() =>
                {
                    if (this._Expanded == true && this.ContainsFocus == false && this._Field.Text.Trim().Length == 0)
                    {
                        this.Collapse();
                    }
                }));
            };

            this._Timer.Tick += this.OnAnimationTick;
        }

        public int CollapsedWidth => Theme.S(124);
        public int ExpandedWidth => Theme.S(300);

        // How much of the box (from its right edge) should be visible; animated.
        public int RevealWidth => this._Reveal;

        // Raised on every animation step; the owner shrinks or grows the search box to match.
        public event EventHandler RevealChanged;

        // Checks and adds the game; returns null on success or a message explaining the problem.
        public Func<string, string> TryAdd { get; set; }

        // Raised with the message when TryAdd rejects the ID.
        public event Action<string> Error;

        public void SetToolTip(ToolTip tips)
        {
            tips.SetToolTip(this._Open, "Add a game you own by its Steam app ID");
            tips.SetToolTip(this._Add, "Add this game");
            tips.SetToolTip(this._Close, "Close");
        }

        private void ShowExpandedParts(bool expanded)
        {
            this._Open.Visible = !expanded;
            this._Field.Visible = expanded;
            this._Add.Visible = expanded;
            this._Close.Visible = expanded;
            this.PerformLayout();
        }

        public void Expand()
        {
            if (this._Expanded == true)
            {
                this._Field.Focus();
                return;
            }

            this._Expanded = true;
            this.ShowExpandedParts(true);
            this.AnimateTo(this.ExpandedWidth);
            this._Field.Focus();
        }

        public void Collapse()
        {
            if (this._Expanded == false)
            {
                return;
            }

            this._Expanded = false;
            this._Field.Text = "";
            this._Field.HasError = false;
            this.AnimateTo(this.CollapsedWidth);
        }

        private void Submit()
        {
            string error = this.TryAdd?.Invoke(this._Field.Text.Trim());
            if (error != null)
            {
                this._Field.HasError = true;
                this._Field.Focus();
                this.Error?.Invoke(error);
                return;
            }
            this.Collapse();
        }

        private void AnimateTo(int width)
        {
            this._From = this._Reveal;
            this._To = width;
            this._Clock.Restart();
            this.StartTimer();
        }

        private void OnAnimationTick(object sender, EventArgs e)
        {
            double t = Math.Min(1.0, this._Clock.Elapsed.TotalMilliseconds / AnimationTime.TotalMilliseconds);
            double eased = 1 - Math.Pow(1 - t, 3); // ease-out cubic
            this._Reveal = (int)Math.Round(this._From + ((this._To - this._From) * eased));
            this.RevealChanged?.Invoke(this, EventArgs.Empty);

            if (t >= 1.0)
            {
                this.StopTimer();
                if (this._Expanded == false)
                {
                    this.ShowExpandedParts(false);
                }
            }
        }

        // The standard timer only fires about every 15 ms; raise the system timer resolution
        // just while animating so the motion gets enough frames to look smooth.
        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint period);

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint period);

        private bool _HighResolution;

        private void StartTimer()
        {
            if (this._HighResolution == false)
            {
                try
                {
                    timeBeginPeriod(1);
                    this._HighResolution = true;
                }
                catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
                {
                    // fall back to the normal resolution
                }
            }
            this._Timer.Start();
        }

        private void StopTimer()
        {
            this._Timer.Stop();
            if (this._HighResolution == true)
            {
                timeEndPeriod(1);
                this._HighResolution = false;
            }
        }

        // Everything sits at its final position: the button on the right while collapsed, the field,
        // Add and close across the full width while expanded. The animation only uncovers it.
        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int width = this.Width;
            int height = this.Height;
            this._Open.SetBounds(width - this.CollapsedWidth, 0, this.CollapsedWidth, height);

            int closeWidth = height;
            int addWidth = Theme.S(64);
            int gap = Theme.S(6);
            int closeX = width - closeWidth;
            int addX = closeX - gap - addWidth;
            int fieldWidth = Math.Max(Theme.S(10), this.ExpandedWidth - closeWidth - addWidth - (gap * 2));
            this._Close.SetBounds(closeX, 0, closeWidth, height);
            this._Add.SetBounds(addX, 0, addWidth, height);
            this._Field.SetBounds(addX - gap - fieldWidth, 0, fieldWidth, height);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            this._Field.Font = this.Font;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(this.BackColor);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing == true)
            {
                this.StopTimer();
                this._Timer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

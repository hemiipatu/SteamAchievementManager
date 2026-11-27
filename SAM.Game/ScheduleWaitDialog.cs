using System;
using System.Windows.Forms;
using SAM.UI;

namespace SAM.Game
{
    // Small dialog for editing one achievement's wait before it unlocks.
    internal sealed class ScheduleWaitDialog : Form
    {
        private readonly NumberBox _Days = new() { Minimum = 0, Maximum = 3650, Width = Theme.S(84) };
        private readonly NumberBox _Hours = new() { Minimum = 0, Maximum = 23, Width = Theme.S(72) };
        private readonly NumberBox _Minutes = new() { Minimum = 0, Maximum = 59, Width = Theme.S(72) };
        private readonly NumberBox _Seconds = new() { Minimum = 0, Maximum = 59, Width = Theme.S(72) };
        private readonly ModernButton _Ok = new() { Text = "OK", DialogResult = DialogResult.OK, Kind = ButtonKind.Primary };
        private readonly ModernButton _Reset = new() { Text = "Reset to automatic", Kind = ButtonKind.Subtle };
        private readonly ModernButton _Cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Kind = ButtonKind.Secondary };
        private readonly Label _Hint = new() { AutoSize = true, Tag = "muted", MaximumSize = new System.Drawing.Size(380, 0) };
        private readonly long _MinTicks;

        // The wait to use, valid when the dialog returns OK and ResetRequested is false.
        public long ResultTicks => this.CurrentTicks();

        // True when the user chose to drop the manual edit and go back to the automatic wait.
        public bool ResetRequested { get; private set; }

        public ScheduleWaitDialog(string name, long currentTicks, long originalTicks, long minTicks, long alreadyWaitedTicks, bool isEdited)
        {
            this._MinTicks = minTicks;
            this.Font = Theme.MakeFont(9f);

            this.Text = "Edit wait";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.AutoSize = true;
            this.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this.Padding = new Padding(Theme.S(20));

            var layout = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                AutoSize = true,
                WrapContents = false,
            };

            layout.Controls.Add(new Label
            {
                Text = $"Wait before unlocking \"{name}\":",
                AutoSize = true,
                MaximumSize = new System.Drawing.Size(380, 0),
            });

            // Labels line up with the middle of the number fields.
            var margin = new Padding(Theme.S(2), Theme.S(8), Theme.S(10), 0);
            var fields = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.S(8), 0, 0) };
            foreach (var box in new[] { this._Days, this._Hours, this._Minutes, this._Seconds })
            {
                box.Margin = new Padding(0, 0, Theme.S(4), 0);
            }
            fields.Controls.AddRange(new Control[]
            {
                this._Days, new Label { Text = "days", AutoSize = true, Margin = margin },
                this._Hours, new Label { Text = "hours", AutoSize = true, Margin = margin },
                this._Minutes, new Label { Text = "min", AutoSize = true, Margin = margin },
                this._Seconds, new Label { Text = "sec", AutoSize = true, Margin = margin },
            });
            layout.Controls.Add(fields);

            var info = $"Source player's gap: {TimeSpan.FromTicks(originalTicks)}.";
            if (alreadyWaitedTicks > 0)
            {
                info += $" Already waited: {TimeSpan.FromTicks(alreadyWaitedTicks)}.";
            }
            layout.Controls.Add(new Label
            {
                Text = info,
                AutoSize = true,
                Tag = "muted",
                Margin = new Padding(3, Theme.S(8), 3, 0),
                MaximumSize = new System.Drawing.Size(380, 0),
            });
            layout.Controls.Add(this._Hint);

            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.S(14), 0, 0) };
            buttons.Controls.AddRange(new Control[] { this._Ok, this._Reset, this._Cancel });
            layout.Controls.Add(buttons);
            // Padding only applies to docked children, so place the content inside it ourselves;
            // the auto-sized form then adds the right and bottom padding around it.
            layout.Location = new System.Drawing.Point(this.Padding.Left, this.Padding.Top);
            this.Controls.Add(layout);

            this.AcceptButton = this._Ok;
            this.CancelButton = this._Cancel;
            this._Reset.Enabled = isEdited;
            this._Reset.Click += (sender, e) =>
            {
                this.ResetRequested = true;
                this.DialogResult = DialogResult.OK;
            };

            var shown = TimeSpan.FromTicks(Math.Min(currentTicks, AchievementSchedule.MaxEditedWaitTicks));
            this._Days.Value = shown.Days;
            this._Hours.Value = shown.Hours;
            this._Minutes.Value = shown.Minutes;
            this._Seconds.Value = shown.Seconds;

            foreach (var box in new[] { this._Days, this._Hours, this._Minutes, this._Seconds })
            {
                box.ValueChanged += (sender, e) => this.UpdateState();
            }
            this.UpdateState();

            Theme.Attach(this);
        }

        private long CurrentTicks() =>
            new TimeSpan((int)this._Days.Value, (int)this._Hours.Value, (int)this._Minutes.Value, (int)this._Seconds.Value).Ticks;

        private void UpdateState()
        {
            long ticks = this.CurrentTicks();
            if (ticks < this._MinTicks)
            {
                this._Hint.Text = $"The wait must be at least {TimeSpan.FromTicks(this._MinTicks)}.";
                this._Ok.Enabled = false;
            }
            else if (ticks > AchievementSchedule.MaxEditedWaitTicks)
            {
                this._Hint.Text = "The wait must be at most 3650 days.";
                this._Ok.Enabled = false;
            }
            else
            {
                this._Hint.Text = this._MinTicks > 0 ? $"Minimum: {TimeSpan.FromTicks(this._MinTicks)}." : "";
                this._Ok.Enabled = true;
            }
        }
    }
}

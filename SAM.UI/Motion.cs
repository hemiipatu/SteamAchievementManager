using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace SAM.UI
{
    // One animated value (0..1 or any range) for a control, eased out (cubic) like the rest of
    // SAM's motion. Durations scale with the distance left, so reversing part-way isn't slower than
    // a full run. Jumps straight to the target when Windows animation effects are off or the
    // control isn't on screen yet. Changed runs after every step, including the last.
    internal sealed class Motion : IDisposable
    {
        private readonly Control _Owner;
        private readonly Stopwatch _Clock = new();
        private Timer _Timer;
        private double _From, _To, _Ms;

        public Motion(Control owner, double value = 0)
        {
            this._Owner = owner;
            this.Value = this._To = value;
        }

        public double Value { get; private set; }

        public double Target => this._To;

        public bool Running => this._Timer?.Enabled == true;

        public event Action Changed;

        public event Action Finished;

        public void Snap(double value)
        {
            this._Timer?.Stop();
            this.Value = this._To = value;
            this.Changed?.Invoke();
            this.Finished?.Invoke();
        }

        public void To(double target, double milliseconds)
        {
            if (target == this._To && (this.Running || this.Value == target))
            {
                return;
            }
            if (SystemInformation.UIEffectsEnabled == false || this._Owner.IsHandleCreated == false || this._Owner.Visible == false)
            {
                this.Snap(target);
                return;
            }
            this._From = this.Value;
            this._To = target;
            this._Ms = milliseconds * Math.Min(1.0, Math.Max(0.001, Math.Abs(target - this._From)));
            this._Clock.Restart();
            if (this._Timer == null)
            {
                this._Timer = new Timer { Interval = 10 };
                this._Timer.Tick += (sender, e) => this.Step();
            }
            this._Timer.Start();
            this.Step();
        }

        private void Step()
        {
            double t = Math.Min(1.0, this._Clock.Elapsed.TotalMilliseconds / this._Ms);
            this.Value = this._From + ((this._To - this._From) * (1 - Math.Pow(1 - t, 3)));
            if (t >= 1.0)
            {
                this.Value = this._To;
                this._Timer.Stop();
                this.Changed?.Invoke();
                this.Finished?.Invoke();
                return;
            }
            this.Changed?.Invoke();
        }

        public void Dispose() => this._Timer?.Dispose();
    }
}

using System;
using System.Collections.Generic;
using PhysioVR.Maths;

namespace PhysioVR.Modules.NeckMobility
{
    /// <summary>Head speed recorded during one movement, cut down to the part where the head was moving.</summary>
    public sealed class SpeedProfile
    {
        /// <summary>Fixed so that sessions can be compared.</summary>
        public const double RateHz = 60;

        // The movement runs from the first to the last sample above this fraction of its peak speed.
        // Cutting at 10% instead would clip the ends enough to make a perfect movement look less smooth.
        const double MovingFraction = 0.05;

        // Below this the recording is only sway and tracking noise (degrees per second).
        const double MinPeak = 3;

        readonly List<double> times = new List<double>(4096), speeds = new List<double>(4096);

        public double Peak { get; private set; }

        public void Clear()
        {
            times.Clear();
            speeds.Clear();
            Peak = 0;
        }

        public void Add(double time, double speed)
        {
            times.Add(time);
            speeds.Add(speed);
            Peak = Math.Max(Peak, speed);
        }

        /// <summary>Speed at <see cref="RateHz"/> without the still parts at either end. Empty if the head did not move.</summary>
        public List<double> Moving()
        {
            if (Peak < MinPeak) return new List<double>();
            var even = Series.Resample(times, speeds, RateHz);
            double limit = Peak * MovingFraction;
            int first = even.FindIndex(v => v >= limit);
            int last = even.FindLastIndex(v => v >= limit);
            return first < 0 ? new List<double>() : even.GetRange(first, last - first + 1);
        }
    }
}

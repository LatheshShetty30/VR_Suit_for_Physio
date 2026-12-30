using System;
using PhysioVR.Maths;

namespace PhysioVR.Modules.Gaze
{
    /// <summary>
    /// Speed of one head angle in degrees per second, never negative. The change is filtered with its
    /// sign, so tracking noise around a still head averages out instead of adding up.
    /// </summary>
    public sealed class AxisSpeed
    {
        readonly LowPass filter = new LowPass(AngularSpeed.CutoffHz);
        double last;

        /// <summary>False until two samples have been seen since the last Reset.</summary>
        public bool HasValue { get; private set; }
        public double Value => Math.Abs(filter.Value);
        bool hasLast;

        public void Update(double angleDeg, double deltaSeconds)
        {
            if (deltaSeconds <= 0) return;
            if (hasLast && deltaSeconds <= AngularSpeed.LongestStepS + 1e-9)
            {
                filter.Update((angleDeg - last) / deltaSeconds, deltaSeconds);
                HasValue = true;
            }
            last = angleDeg;
            hasLast = true;
        }

        public void Reset()
        {
            hasLast = HasValue = false;
            filter.Reset();
        }
    }

    /// <summary>
    /// Splits a head angle into half-cycles: the movement from one turning point to the next.
    /// A turning point counts once the head has come back from it by the hysteresis. The first
    /// movement after a Reset starts anywhere, so it is not a half-cycle.
    /// </summary>
    public sealed class SwingDetector
    {
        readonly double hysteresis;
        int direction;           // +1 rising, -1 falling, 0 not known yet
        double low, high;        // range seen while the direction is not known
        double extreme, extremeTime, start, startTime;
        double peak, peakAfterExtreme;
        bool empty, hasStart;

        /// <summary>The last completed half-cycle.</summary>
        public double AmplitudeDeg { get; private set; }
        public double DurationS { get; private set; }
        public double PeakSpeed { get; private set; }

        public SwingDetector(double hysteresisDeg)
        {
            hysteresis = hysteresisDeg;
            Reset();
        }

        public void Reset()
        {
            direction = 0;
            peak = peakAfterExtreme = 0;
            empty = true;
            hasStart = false;
        }

        /// <summary>True when this sample completes a half-cycle.</summary>
        public bool Update(double time, double angle, double speed)
        {
            if (direction == 0)
            {
                low = empty ? angle : Math.Min(low, angle);
                high = empty ? angle : Math.Max(high, angle);
                empty = false;
                if (angle - low >= hysteresis) direction = 1;
                else if (high - angle >= hysteresis) direction = -1;
                extreme = angle;
                extremeTime = time;
                return false;
            }

            peakAfterExtreme = Math.Max(peakAfterExtreme, speed);
            if ((angle - extreme) * direction > 0)
            {
                extreme = angle;
                extremeTime = time;
                peak = Math.Max(peak, peakAfterExtreme);
                peakAfterExtreme = 0;
                return false;
            }
            if ((extreme - angle) * direction < hysteresis) return false;

            bool completed = hasStart;
            if (completed)
            {
                AmplitudeDeg = Math.Abs(extreme - start);
                DurationS = extremeTime - startTime;
                PeakSpeed = peak;
            }
            hasStart = true;
            start = extreme;
            startTime = extremeTime;
            direction = -direction;
            extreme = angle;
            extremeTime = time;
            peak = peakAfterExtreme; // speed since the turning point belongs to the new half-cycle
            peakAfterExtreme = 0;
            return completed;
        }
    }

    /// <summary>Two ticks per cycle, the first one half a cycle after Reset.</summary>
    public sealed class Pacer
    {
        double interval, untilNext;

        public void Reset(double cyclesPerSecond) => untilNext = interval = 0.5 / cyclesPerSecond;

        /// <summary>True when a tick is due. A long frame gives one tick and keeps the rhythm.</summary>
        public bool Update(double deltaSeconds)
        {
            untilNext -= deltaSeconds;
            if (untilNext > 0) return false;
            while (untilNext <= 0) untilNext += interval;
            return true;
        }
    }
}

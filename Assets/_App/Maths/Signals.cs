using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysioVR.Maths
{
    /// <summary>First-order low-pass filter that copes with uneven frame times.</summary>
    public sealed class LowPass
    {
        readonly double timeConstant;
        bool primed;

        public double Value { get; private set; }

        public LowPass(double cutoffHz) => timeConstant = 1.0 / (2.0 * Math.PI * cutoffHz);

        public double Update(double sample, double deltaSeconds)
        {
            if (!primed) Value = sample;
            else Value += (sample - Value) * (deltaSeconds / (timeConstant + deltaSeconds));
            primed = true;
            return Value;
        }

        public void Reset()
        {
            primed = false;
            Value = 0;
        }
    }

    /// <summary>Angular speed in degrees per second. Call Reset after a pause.</summary>
    public sealed class AngularSpeed
    {
        /// <summary>Fixed so that sessions can be compared.</summary>
        public const double CutoffHz = 6;
        /// <summary>A longer frame is a gap: its average says nothing about the speed now.</summary>
        public const double LongestStepS = 0.1;

        readonly LowPass filter = new LowPass(CutoffHz);
        Quaternion last;
        bool hasLast;

        public double Value => filter.Value;

        public double Update(Quaternion rotation, double deltaSeconds)
        {
            // Without a frame time the pose is not a sample: the next change would be read as one frame's movement.
            if (deltaSeconds <= 0) return filter.Value;
            if (hasLast && deltaSeconds <= LongestStepS + 1e-9)
                filter.Update(Angles.Between(last, rotation) / deltaSeconds, deltaSeconds);
            last = rotation;
            hasLast = true;
            return filter.Value;
        }

        public void Reset()
        {
            hasLast = false;
            filter.Reset();
        }
    }

    public static class Series
    {
        /// <summary>Linear interpolation of unevenly timed samples onto a fixed rate.</summary>
        public static List<double> Resample(IReadOnlyList<double> times, IReadOnlyList<double> values, double rateHz)
        {
            var result = new List<double>();
            if (times.Count == 0 || times.Count != values.Count || rateHz <= 0) return result;
            int index = 0;
            int count = (int)Math.Floor((times[times.Count - 1] - times[0]) * rateHz + 1e-9) + 1;
            for (int i = 0; i < count; i++)
            {
                double t = times[0] + i / rateHz;
                while (index < times.Count - 2 && times[index + 1] < t) index++;
                if (times.Count == 1) { result.Add(values[0]); continue; }
                double span = times[index + 1] - times[index];
                double a = span > 0 ? Math.Max(0, Math.Min(1, (t - times[index]) / span)) : 0;
                result.Add(values[index] + (values[index + 1] - values[index]) * a);
            }
            return result;
        }
    }

    public static class Smoothness
    {
        /// <summary>
        /// Spectral arc length (SPARC, Balasubramanian et al. 2015) of the speed profile of one
        /// movement, sampled at a fixed rate. Zero or negative; closer to zero is smoother. It does
        /// not depend on how large or fast the movement is. NaN if there is nothing to measure.
        /// </summary>
        public static double Sparc(IReadOnlyList<double> speed, double rateHz, double cutoffHz = 10, double threshold = 0.05)
        {
            int n = speed.Count;
            if (n < 4 || rateHz <= 0) return double.NaN;

            int size = 1;
            while (size < n) size <<= 1;
            size <<= 4; // zero padding for a finely sampled spectrum
            double step = rateHz / size;
            int bins = Math.Min((int)Math.Floor(cutoffHz / step) + 1, size / 2 + 1);

            var magnitude = new double[bins];
            double peak = 0;
            for (int k = 0; k < bins; k++)
            {
                double angle = -2.0 * Math.PI * k / size;
                double stepRe = Math.Cos(angle), stepIm = Math.Sin(angle);
                double phaseRe = 1, phaseIm = 0, re = 0, im = 0;
                for (int i = 0; i < n; i++)
                {
                    re += speed[i] * phaseRe;
                    im += speed[i] * phaseIm;
                    double next = phaseRe * stepRe - phaseIm * stepIm;
                    phaseIm = phaseRe * stepIm + phaseIm * stepRe;
                    phaseRe = next;
                }
                magnitude[k] = Math.Sqrt(re * re + im * im);
                peak = Math.Max(peak, magnitude[k]);
            }
            if (peak < 1e-9) return double.NaN;

            int first = -1, last = -1;
            for (int k = 0; k < bins; k++)
            {
                magnitude[k] /= peak;
                if (magnitude[k] < threshold) continue;
                if (first < 0) first = k;
                last = k;
            }
            if (last <= first) return double.NaN;

            double length = 0, frequencyStep = 1.0 / (last - first);
            for (int k = first + 1; k <= last; k++)
            {
                double change = magnitude[k] - magnitude[k - 1];
                length += Math.Sqrt(frequencyStep * frequencyStep + change * change);
            }
            return -length;
        }
    }

    /// <summary>Counts a repetition when a value rises to <c>high</c> and then returns to <c>low</c>.</summary>
    public sealed class RepCounter
    {
        readonly double high, low;
        bool away;

        public int Count { get; private set; }

        public RepCounter(double high, double low)
        {
            if (low >= high) throw new ArgumentException("low must be below high");
            this.high = high;
            this.low = low;
        }

        public bool Update(double value)
        {
            if (!away)
            {
                away = value >= high;
                return false;
            }
            if (value > low) return false;
            away = false;
            Count++;
            return true;
        }
    }
}

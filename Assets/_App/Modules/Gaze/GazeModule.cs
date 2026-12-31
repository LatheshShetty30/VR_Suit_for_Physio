using System;
using System.Collections.Generic;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using UnityEngine;

namespace PhysioVR.Modules.Gaze
{
    /// <summary>
    /// The patient follows a ball that sweeps side to side or up and down, turning or nodding the head with it.
    /// Only the head is measured. Where the eyes point is not known and not reported.
    /// </summary>
    public sealed class GazeModule : ModuleBehaviour
    {
        // Every default is a placeholder: NEEDS CLINICIAN REVIEW.
        static readonly ParameterSpec Distance = new ParameterSpec("targetDistance", "Target distance", "m", 1.5, 0.75, 4);
        static readonly ParameterSpec Axis = new ParameterSpec("axis", "Head movement: 1 = side to side, 2 = up and down", "", 1, 1, 2);
        static readonly ParameterSpec Frequency = new ParameterSpec("pacingFrequency", "Pacing, full cycles per second", "Hz", 0.5, 0.1, 2);
        static readonly ParameterSpec Amplitude = new ParameterSpec("swingAmplitude", "Ball sweep and head swing, end to end", "deg", 20, 8, 60);
        static readonly ParameterSpec Cycles = new ParameterSpec("cyclesPerSet", "Cycles per set", "", 10, 1, 60);
        static readonly ParameterSpec Sets = new ParameterSpec("sets", "Sets", "", 2, 1, 10);
        static readonly ParameterSpec RestTime = new ParameterSpec("restSeconds", "Rest between sets", "s", 30, 0, 180);
        static readonly ParameterSpec TooFast = new ParameterSpec("tooFastSpeed", "Head speed that shows the slow-down message", "deg/s", 100, 20, 400);

        static readonly ParameterSpec Tolerance = new ParameterSpec("swingTolerancePercent", "Head swing size and pace may be off by", "%", 50, 10, 90);

        static readonly ParameterSpec[] Specs = { Distance, Axis, Frequency, Amplitude, Cycles, Sets, RestTime, TooFast, Tolerance };

        // Signal processing and layout, not treatment settings.
        const double HysteresisDeg = 3;     // more than head sway and tracking noise, less than the smallest swing
        const double SlowDownHoldS = 2;     // long enough to read, and one event per burst of fast movement
        const float BallAngleDeg = 3;       // ball size as seen from the start position, at any distance
        const int SampleRate = 48000;
        const float TickHz = 1000, TickLengthS = 0.03f, TickVolume = 0.5f;
        const double HintS = 2, HintSoundGapS = 3; // long enough to read; not a nag
        const int GoodSwingsPerPing = 4;    // a ping on every good movement would blur into the ticks

        const string SlowDownPrompt = "Too fast. Slow your head down\nand follow the ball.";
        const string DonePrompt = "All sets done.\nRest your head.";

        readonly AxisSpeed speed = new AxisSpeed();
        readonly SwingDetector swing = new SwingDetector(HysteresisDeg);
        readonly Pacer pacer = new Pacer();
        AudioSource speaker;
        AudioClip tickClip;
        Transform ball;
        float ballDistance;
        double setTime; // running time of the set: the ball's clock, the same frames as the pacer's

        bool vertical, resting, complete;
        int halfCyclesPerSet, setsPlanned, setsDone, halfCyclesInSet, restShown;
        double frequency, restLength, tooFast, restLeft, slowDownLeft;
        string movePrompt = "", restPrompt = "", hint = "";
        double asked, tolerance, hintLeft, nextHintSound;
        int goodInRow;

        int halfCycles;
        double activeTime, measuredTime, travel, maxSpeed, peakSum, amplitudeSum, halfCycleTime;

        public override IReadOnlyList<ParameterSpec> Parameters => Specs;
        public override bool IsComplete => complete;

        public override string PatientPrompt =>
            complete ? DonePrompt : resting ? restPrompt : slowDownLeft > 0 ? SlowDownPrompt : hintLeft > 0 ? hint : movePrompt;

        protected override void OnBegin(ModuleContext context)
        {
            vertical = context.Value(Axis) >= 1.5;
            frequency = context.Value(Frequency);
            halfCyclesPerSet = 2 * (int)Math.Round(context.Value(Cycles));
            setsPlanned = (int)Math.Round(context.Value(Sets));
            restLength = context.Value(RestTime);
            tooFast = context.Value(TooFast);
            asked = context.Value(Amplitude);
            tolerance = context.Value(Tolerance) / 100;
            nextHintSound = 0;

            movePrompt = "Follow the ball with your eyes, " +
                         (vertical ? "tipping\nyour head up and down with it." : "turning\nyour head left and right with it.");
            restPrompt = "";

            resting = complete = false;
            setsDone = halfCyclesInSet = restShown = halfCycles = 0;
            restLeft = slowDownLeft = 0;
            activeTime = measuredTime = travel = maxSpeed = peakSum = amplitudeSum = halfCycleTime = 0;

            BuildTarget((float)context.Value(Distance));
            BuildSpeaker();
            StartSet();
        }

        void BuildTarget(float distance)
        {
            ballDistance = distance;
            float diameter = 2 * distance * Mathf.Tan(BallAngleDeg / 2 * Mathf.Deg2Rad);
            ball = ModuleKit.Shape(Content, "Target", PrimitiveType.Sphere, Vector3.zero, Vector3.one * diameter, Colour.Orange);
        }

        // Degrees from the start direction, right or up positive. It eases out from the middle to one end by
        // the first tick, then crosses from end to end between ticks.
        double BallAngle(double seconds)
        {
            double between = 0.5 / frequency, end = asked / 2;
            return seconds < between
                ? end * Math.Sin(Math.PI / 2 * seconds / between)
                : end * Math.Cos(Math.PI * (seconds - between) / between);
        }

        void PlaceBall(double degrees) =>
            ball.localPosition = ModuleKit.Direction(vertical ? 0 : degrees, vertical ? degrees : 0) * ballDistance;

        void BuildSpeaker()
        {
            speaker = null;
            if (!Application.isPlaying) return; // no sound in EditMode tests
            if (tickClip == null)
            {
                var samples = new float[(int)(SampleRate * TickLengthS)];
                for (int i = 0; i < samples.Length; i++)
                {
                    float fade = 1 - (float)i / samples.Length;
                    samples[i] = TickVolume * fade * fade * fade * Mathf.Sin(2 * Mathf.PI * TickHz * i / SampleRate);
                }
                tickClip = AudioClip.Create("Tick", samples.Length, 1, SampleRate, false);
                tickClip.SetData(samples, 0);
            }
            speaker = Content.gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0; // 2D: the same in both ears wherever the head points
            speaker.clip = tickClip;
        }

        void OnDestroy()
        {
            if (tickClip != null) Destroy(tickClip);
        }

        void StartSet()
        {
            resting = false;
            halfCyclesInSet = 0;
            pacer.Reset(frequency);
            setTime = 0;
            PlaceBall(0);
            RestartMeasurement();
        }

        // Forgets the last pose, so a gap is never seen as movement. Totals are kept.
        void RestartMeasurement()
        {
            speed.Reset();
            swing.Reset();
            slowDownLeft = hintLeft = 0;
            goodInRow = 0;
        }

        public override void Pause()
        {
            if (speaker != null) speaker.Stop();
        }

        public override void Resume() => RestartMeasurement();

        protected override void OnTick(in FrameInput local)
        {
            double dt = local.DeltaTime;
            if (complete || dt <= 0) return;
            if (resting)
            {
                Rest(dt);
                return;
            }

            activeTime += dt;
            slowDownLeft = Math.Max(0, slowDownLeft - dt);
            hintLeft = Math.Max(0, hintLeft - dt);
            setTime += dt;
            PlaceBall(BallAngle(setTime));
            if (pacer.Update(dt) && speaker != null) speaker.Play();

            double angle = vertical ? Angles.Pitch(local.Head.rotation) : Angles.Yaw(local.Head.rotation);
            speed.Update(angle, dt);
            if (speed.HasValue)
            {
                measuredTime += dt;
                travel += speed.Value * dt;
                maxSpeed = Math.Max(maxSpeed, speed.Value);
                if (speed.Value > tooFast)
                {
                    if (slowDownLeft <= 0)
                    {
                        Context.Sound(Cue.Warning);
                        Context.LogEvent("head_too_fast", speed.Value);
                    }
                    slowDownLeft = SlowDownHoldS;
                }
            }

            if (!swing.Update(activeTime, angle, speed.Value)) return;
            halfCycles++;
            peakSum += swing.PeakSpeed;
            amplitudeSum += swing.AmplitudeDeg;
            halfCycleTime += swing.DurationS;
            JudgeSwing();
            if (++halfCyclesInSet >= halfCyclesPerSet) FinishSet();
        }

        // Only the head can be judged: whether the eyes stay on the ball is not known.
        void JudgeSwing()
        {
            double expected = 0.5 / frequency;
            string wrong = swing.AmplitudeDeg > asked * (1 + tolerance) ? "Make smaller movements,\nas far as the ball goes."
                : swing.AmplitudeDeg < asked * (1 - tolerance) ? "Move a little further,\nall the way with the ball."
                : swing.DurationS > expected * (1 + tolerance) ? "Keep up with the ball."
                : swing.DurationS < expected * (1 - tolerance) ? "Wait for the ball.\nGo at its speed."
                : null;
            if (wrong == null)
            {
                hintLeft = 0;
                if (goodInRow++ % GoodSwingsPerPing == 0) Context.Sound(Cue.OnTarget);
                return;
            }
            goodInRow = 0;
            hint = wrong;
            hintLeft = HintS;
            if (activeTime < nextHintSound) return;
            nextHintSound = activeTime + HintSoundGapS;
            Context.Sound(Cue.Miss);
        }

        void FinishSet()
        {
            setsDone++;
            Context.LogEvent("set_completed", setsDone);
            if (setsDone >= setsPlanned) { complete = true; return; } // the core plays the finishing sound
            Context.Sound(Cue.Success);
            if (restLength <= 0) StartSet();
            else
            {
                resting = true;
                PlaceBall(0);
                restLeft = restLength;
                restShown = 0;
                ShowRest();
            }
        }

        void Rest(double dt)
        {
            restLeft -= dt;
            if (restLeft > 0) ShowRest();
            else
            {
                StartSet();
                Context.Sound(Cue.NewTarget);
            }
        }

        void ShowRest()
        {
            int seconds = (int)Math.Ceiling(restLeft);
            if (seconds == restShown) return;
            restShown = seconds;
            restPrompt = "Rest. Next set in " + seconds + " s.\nSets done: " + setsDone + " of " + setsPlanned;
        }

        public override IReadOnlyList<Metric> Metrics()
        {
            var metrics = new List<Metric>(7);
            if (measuredTime > 0)
                metrics.Add(new Metric("head_speed_mean_deg_s", "Mean head speed during sets", "deg/s", travel / measuredTime));
            if (halfCycles > 0)
                metrics.Add(new Metric("head_speed_peak_deg_s", "Peak head speed, mean of all half-cycles", "deg/s", peakSum / halfCycles));
            if (measuredTime > 0)
                metrics.Add(new Metric("head_speed_max_deg_s", "Highest head speed", "deg/s", maxSpeed));
            metrics.Add(new Metric("cycles_completed", "Head movement cycles completed", "", halfCycles / 2.0));
            if (halfCycles > 0)
            {
                metrics.Add(new Metric("achieved_frequency_hz", "Head movement frequency achieved", "Hz", halfCycles / (2 * halfCycleTime)));
                metrics.Add(new Metric("mean_amplitude_deg", "Mean head swing, end to end", "deg", amplitudeSum / halfCycles));
            }
            metrics.Add(new Metric("active_time_s", "Time in head movement sets", "s", activeTime));
            return metrics;
        }
    }
}

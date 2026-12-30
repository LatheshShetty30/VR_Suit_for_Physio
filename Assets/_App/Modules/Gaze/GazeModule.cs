using System;
using System.Collections.Generic;
using System.Globalization;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using UnityEngine;

namespace PhysioVR.Modules.Gaze
{
    /// <summary>
    /// The patient is asked to look at a fixed letter while turning or nodding the head to a beat.
    /// Only the head is measured. Where the eyes point is not known and not reported.
    /// </summary>
    public sealed class GazeModule : ModuleBehaviour
    {
        // Every default is a placeholder: NEEDS CLINICIAN REVIEW.
        static readonly ParameterSpec Distance = new ParameterSpec("targetDistance", "Target distance", "m", 1.5, 0.75, 4);
        static readonly ParameterSpec Axis = new ParameterSpec("axis", "Head movement: 1 = side to side, 2 = up and down", "", 1, 1, 2);
        static readonly ParameterSpec Frequency = new ParameterSpec("pacingFrequency", "Pacing, full cycles per second", "Hz", 0.5, 0.1, 2);
        static readonly ParameterSpec Amplitude = new ParameterSpec("swingAmplitude", "Head swing asked for, end to end", "deg", 20, 8, 60);
        static readonly ParameterSpec Cycles = new ParameterSpec("cyclesPerSet", "Cycles per set", "", 10, 1, 60);
        static readonly ParameterSpec Sets = new ParameterSpec("sets", "Sets", "", 2, 1, 10);
        static readonly ParameterSpec RestTime = new ParameterSpec("restSeconds", "Rest between sets", "s", 30, 0, 180);
        static readonly ParameterSpec TooFast = new ParameterSpec("tooFastSpeed", "Head speed that shows the slow-down message", "deg/s", 100, 20, 400);

        static readonly ParameterSpec[] Specs = { Distance, Axis, Frequency, Amplitude, Cycles, Sets, RestTime, TooFast };

        // Signal processing and layout, not treatment settings.
        const double HysteresisDeg = 3;     // more than head sway and tracking noise, less than the smallest swing
        const double SlowDownHoldS = 2;     // long enough to read, and one event per burst of fast movement
        const float LetterAngleDeg = 2;     // letter height as seen from the start position, at any distance
        const int SampleRate = 48000;
        const float TickHz = 1000, TickLengthS = 0.03f, TickVolume = 0.5f;

        const string SlowDownPrompt = "Too fast. Slow your head down\nand follow the ticks.";
        const string DonePrompt = "All sets done.\nRest your head.";

        readonly AxisSpeed speed = new AxisSpeed();
        readonly SwingDetector swing = new SwingDetector(HysteresisDeg);
        readonly Pacer pacer = new Pacer();
        AudioSource speaker;
        AudioClip tickClip;

        bool vertical, resting, complete;
        int halfCyclesPerSet, setsPlanned, setsDone, halfCyclesInSet, restShown;
        double frequency, restLength, tooFast, restLeft, slowDownLeft;
        string movePrompt = "", restPrompt = "";

        int halfCycles;
        double activeTime, measuredTime, travel, maxSpeed, peakSum, amplitudeSum, halfCycleTime;

        public override IReadOnlyList<ParameterSpec> Parameters => Specs;
        public override bool IsComplete => complete;

        public override string PatientPrompt =>
            complete ? DonePrompt : resting ? restPrompt : slowDownLeft > 0 ? SlowDownPrompt : movePrompt;

        protected override void OnBegin(ModuleContext context)
        {
            vertical = context.Value(Axis) >= 1.5;
            frequency = context.Value(Frequency);
            halfCyclesPerSet = 2 * (int)Math.Round(context.Value(Cycles));
            setsPlanned = (int)Math.Round(context.Value(Sets));
            restLength = context.Value(RestTime);
            tooFast = context.Value(TooFast);

            string each = (context.Value(Amplitude) / 2).ToString("0.#", CultureInfo.InvariantCulture);
            movePrompt = "Look at the E. On each tick, " + (vertical ? "tip\nyour head up or down" : "turn\nyour head left or right") +
                         ", about " + each + "°.";
            restPrompt = "";

            resting = complete = false;
            setsDone = halfCyclesInSet = restShown = halfCycles = 0;
            restLeft = slowDownLeft = 0;
            activeTime = measuredTime = travel = maxSpeed = peakSum = amplitudeSum = halfCycleTime = 0;

            BuildTarget((float)context.Value(Distance));
            BuildSpeaker();
            StartSet();
        }

        // The letter's middle is at eye height, straight ahead. Nothing moves it afterwards.
        void BuildTarget(float distance)
        {
            var target = new GameObject("Target").transform;
            target.SetParent(Content, false);
            target.localPosition = new Vector3(0, 0, distance);

            float letter = 2 * distance * Mathf.Tan(LetterAngleDeg / 2 * Mathf.Deg2Rad);
            float bar = letter / 5; // the usual 5 x 5 letter grid
            float depth = bar / 4, boardDepth = 0.01f, board = letter * 4;
            ModuleKit.Shape(target, "Board", PrimitiveType.Cube, new Vector3(0, 0, (depth + boardDepth) / 2),
                new Vector3(board, board, boardDepth), Colour.White);
            ModuleKit.Shape(target, "Spine", PrimitiveType.Cube, new Vector3(-2 * bar, 0, 0),
                new Vector3(bar, letter, depth), Colour.Wood);
            for (int i = -1; i <= 1; i++)
                ModuleKit.Shape(target, "Arm", PrimitiveType.Cube, new Vector3(bar / 2, 2 * bar * i, 0),
                    new Vector3(4 * bar, bar, depth), Colour.Wood);
        }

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
            RestartMeasurement();
        }

        // Forgets the last pose, so a gap is never seen as movement. Totals are kept.
        void RestartMeasurement()
        {
            speed.Reset();
            swing.Reset();
            slowDownLeft = 0;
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
                    if (slowDownLeft <= 0) Context.LogEvent("head_too_fast", speed.Value);
                    slowDownLeft = SlowDownHoldS;
                }
            }

            if (!swing.Update(activeTime, angle, speed.Value)) return;
            halfCycles++;
            peakSum += swing.PeakSpeed;
            amplitudeSum += swing.AmplitudeDeg;
            halfCycleTime += swing.DurationS;
            if (++halfCyclesInSet >= halfCyclesPerSet) FinishSet();
        }

        void FinishSet()
        {
            setsDone++;
            Context.LogEvent("set_completed", setsDone);
            if (setsDone >= setsPlanned) complete = true;
            else if (restLength <= 0) StartSet();
            else
            {
                resting = true;
                restLeft = restLength;
                restShown = 0;
                ShowRest();
            }
        }

        void Rest(double dt)
        {
            restLeft -= dt;
            if (restLeft <= 0) StartSet();
            else ShowRest();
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

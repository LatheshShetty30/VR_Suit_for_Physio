using System;
using System.Collections.Generic;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using UnityEngine;

namespace PhysioVR.Modules.Balance
{
    /// <summary>
    /// Seated balance. First sit still while head sway is recorded, then steer a dot on a static board
    /// by shifting the upper body. Everything is measured from the head position: sway is a
    /// head-movement proxy, not centre of pressure.
    /// </summary>
    public sealed class BalanceModule : ModuleBehaviour
    {
        // NEEDS CLINICIAN REVIEW: every default and limit is a placeholder. The limits keep the centre and
        // target discs apart (excursion at least twice the tolerance).
        static readonly ParameterSpec Settle = new ParameterSpec("settleSeconds", "Settling time before the sway recording", "s", 3, 0, 15);
        static readonly ParameterSpec Still = new ParameterSpec("stillSeconds", "Sitting still, sway recording (0 = skip)", "s", 30, 0, 120);
        static readonly ParameterSpec Excursion = new ParameterSpec("excursionCm", "Head shift needed to reach a target", "cm", 8, 5, 15);
        static readonly ParameterSpec Tolerance = new ParameterSpec("toleranceCm", "Tolerance around a target and the centre", "cm", 2, 0.5, 2.5);
        static readonly ParameterSpec Hold = new ParameterSpec("holdSeconds", "Time to hold on a target", "s", 1, 0.2, 3);
        static readonly ParameterSpec Trials = new ParameterSpec("trialsPerDirection", "Targets in each of the 4 directions", "", 3, 1, 10);
        static readonly ParameterSpec Timeout = new ParameterSpec("timeoutSeconds", "Time allowed for each target", "s", 10, 5, 60);
        static readonly ParameterSpec Onset = new ParameterSpec("onsetCm", "Head shift that counts as reacting", "cm", 1, 0.3, 2);
        static readonly ParameterSpec[] Specs = { Settle, Still, Excursion, Tolerance, Hold, Trials, Timeout, Onset };

        const double FilterHz = 5;          // signal processing: keeps postural sway, removes most tracking jitter
        const float BoardDistance = 1.8f;   // metres
        const float LargestGain = 3;        // display scale: 1 cm of head shift moves the dot up to 3 cm on the board
        const float LargestBoardHalf = 0.4f; // metres; a larger board would hide the instruction below it
        const double BoardMarginCm = 3;     // display only, in head centimetres
        const string Proxy = " (head-movement proxy, not centre of pressure)";

        // Direction numbers are used in the event log: 0 right, 1 left, 2 forward, 3 back.
        static readonly int[] DirectionX = { 1, -1, 0, 0 }, DirectionZ = { 0, 0, 1, -1 };
        static readonly string[] ShiftKeys = { "max_shift_right_cm", "max_shift_left_cm", "max_shift_forward_cm", "max_shift_back_cm" };
        static readonly string[] ShiftLabels =
        {
            "Largest head shift towards right targets", "Largest head shift towards left targets",
            "Largest head shift towards forward targets", "Largest head shift towards back targets"
        };
        static readonly string[] ShiftPrompts =
        {
            "Shift your upper body to the right\nHold the blue dot on the orange disc",
            "Shift your upper body to the left\nHold the blue dot on the orange disc",
            "Shift your upper body forward\nHold the blue dot on the orange disc",
            "Shift your upper body back\nHold the blue dot on the orange disc"
        };

        enum Phase { Settle, Still, Centre, Target, Done }

        readonly LowPass filterX = new LowPass(FilterHz), filterZ = new LowPass(FilterHz);
        readonly SwayStats sway = new SwayStats();
        readonly List<double> reactions = new List<double>();
        readonly List<int> order = new List<int>();
        readonly double[] maxShift = { double.NaN, double.NaN, double.NaN, double.NaN };
        System.Random random;

        double settleSeconds, stillSeconds, excursion, tolerance, holdSeconds, timeoutSeconds, onset;
        double phaseStart, heldSince, centreHold, swaySeconds, neutralX, neutralZ, shownX, shownZ, shiftBefore;
        bool swayRecorded, reacted;
        int trial, presented, reached;
        float boardHalf, gain;
        Phase phase;
        Transform cursor, target;

        public override IReadOnlyList<ParameterSpec> Parameters => Specs;
        public override bool IsComplete => phase == Phase.Done;

        public override string PatientPrompt
        {
            get
            {
                switch (phase)
                {
                    case Phase.Settle: return "Sit up, a little away from the backrest\nLook at the white dot and sit still";
                    case Phase.Still: return "Sit still\nKeep looking at the white dot";
                    case Phase.Centre: return "Come back to the middle\nHold the blue dot on the white dot";
                    case Phase.Target: return ShiftPrompts[order[trial]];
                    default: return "All done\nSit back and rest";
                }
            }
        }

        protected override void OnBegin(ModuleContext context)
        {
            settleSeconds = context.Value(Settle);
            stillSeconds = context.Value(Still);
            excursion = context.Value(Excursion);
            tolerance = context.Value(Tolerance);
            holdSeconds = context.Value(Hold);
            timeoutSeconds = context.Value(Timeout);
            onset = context.Value(Onset);

            random = new System.Random();
            order.Clear();
            int perDirection = (int)Math.Round(context.Value(Trials));
            for (int i = 0; i < perDirection * 4; i++) order.Add(i % 4);

            filterX.Reset();
            filterZ.Reset();
            sway.Reset();
            reactions.Clear();
            for (int i = 0; i < 4; i++) maxShift[i] = double.NaN;
            swaySeconds = neutralX = neutralZ = shownX = shownZ = 0; // neutral = eyes at the start, until sway is recorded
            swayRecorded = reacted = false;
            trial = presented = reached = 0;
            ShuffleFrom(0);

            Build();
            Enter(stillSeconds > 0 ? Phase.Settle : Phase.Centre, double.NaN);
        }

        void Build()
        {
            float reach = (float)(excursion + tolerance + BoardMarginCm) / 100;
            gain = Mathf.Min(LargestGain, LargestBoardHalf / reach);
            boardHalf = reach * gain;
            var board = new GameObject("Board").transform;
            board.SetParent(Content, false);
            board.localPosition = new Vector3(0, 0, BoardDistance);
            ModuleKit.Shape(board, "Back", PrimitiveType.Cube, new Vector3(0, 0, 0.02f), new Vector3(boardHalf * 2, boardHalf * 2, 0.02f), Colour.Wood);
            Disc(board, "Centre", 0.004f, 0.04f, Colour.White);
            target = Disc(board, "Target", 0.007f, (float)tolerance * 2 * gain / 100, Colour.Orange);
            cursor = Disc(board, "Cursor", 0, 0.03f, Colour.Blue);
        }

        static Transform Disc(Transform board, string name, float depth, float diameter, Colour colour)
        {
            var disc = ModuleKit.Shape(board, name, PrimitiveType.Cylinder, new Vector3(0, 0, depth), new Vector3(diameter, 0.001f, diameter), colour);
            disc.localRotation = Quaternion.Euler(90, 0, 0);
            return disc;
        }

        /// <summary>A NaN time means "from the next tick".</summary>
        void Enter(Phase next, double time)
        {
            phase = next;
            phaseStart = time;
            heldSince = double.NaN;
            // An unpredictable wait, so the patient cannot time their movement to the next target.
            if (next == Phase.Centre) centreHold = holdSeconds * (1 + random.NextDouble());
            target.gameObject.SetActive(next == Phase.Target);
            // Hidden while sway is recorded: seeing it would let the patient correct their sway.
            cursor.gameObject.SetActive(next == Phase.Centre || next == Phase.Target);
        }

        protected override void OnTick(in FrameInput input)
        {
            if (phase == Phase.Done) return;
            double time = input.Time;
            if (double.IsNaN(phaseStart)) phaseStart = time;
            double x = input.Head.position.x * 100.0, z = input.Head.position.z * 100.0; // centimetres
            double smoothX = filterX.Update(x, input.DeltaTime), smoothZ = filterZ.Update(z, input.DeltaTime);

            if (phase == Phase.Settle && time - phaseStart >= settleSeconds)
            {
                sway.Reset();
                Enter(Phase.Still, time);
            }
            if (phase == Phase.Settle) return;

            if (phase == Phase.Still)
            {
                sway.Add(smoothX, smoothZ, input.DeltaTime);
                if (time - phaseStart >= stillSeconds) FinishSway(time);
                return;
            }

            MoveCursor(x - neutralX, z - neutralZ);
            if (phase == Phase.Centre) TickCentre(x, z, time);
            else TickTarget(x, z, smoothX, smoothZ, time);
        }

        void FinishSway(double time)
        {
            swaySeconds = time - phaseStart;
            swayRecorded = true;
            neutralX = sway.MeanX;
            neutralZ = sway.MeanZ;
            Context.LogEvent("sway_recorded_s", swaySeconds);
            Context.Sound(Cue.Success); // the still part is over
            Enter(Phase.Centre, time);
        }

        void TickCentre(double x, double z, double time)
        {
            if (!HeldAt(x - neutralX, z - neutralZ, time, centreHold)) return;

            int direction = order[trial];
            target.localPosition = new Vector3(DirectionX[direction], DirectionZ[direction], 0) * (float)(excursion * gain / 100)
                                   + Vector3.forward * target.localPosition.z;
            presented++;
            reacted = false;
            shownX = x;
            shownZ = z;
            shiftBefore = maxShift[direction];
            if (double.IsNaN(shiftBefore)) maxShift[direction] = 0;
            Enter(Phase.Target, time);
            Context.Sound(Cue.NewTarget);
            Context.LogEvent("target_shown", direction);
        }

        void TickTarget(double x, double z, double smoothX, double smoothZ, double time)
        {
            int direction = order[trial];
            int dirX = DirectionX[direction], dirZ = DirectionZ[direction];
            maxShift[direction] = Math.Max(maxShift[direction], (smoothX - neutralX) * dirX + (smoothZ - neutralZ) * dirZ);

            if (!reacted && Distance(x - shownX, z - shownZ) > onset)
            {
                reacted = true;
                reactions.Add(time - phaseStart);
                Context.LogEvent("reaction_time_s", time - phaseStart);
            }

            bool wasOn = !double.IsNaN(heldSince);
            bool hit = HeldAt(x - neutralX - excursion * dirX, z - neutralZ - excursion * dirZ, time, holdSeconds);
            if (!wasOn && !double.IsNaN(heldSince) && !hit) Context.Sound(Cue.OnTarget); // there: now hold
            if (!hit && time - phaseStart < timeoutSeconds) return;
            Context.Sound(hit ? Cue.Success : Cue.Miss);
            if (hit) reached++;
            Context.LogEvent(hit ? "target_reached" : "target_missed", direction);
            trial++;
            Enter(trial < order.Count ? Phase.Centre : Phase.Done, time);
        }

        /// <summary>True once the offset has stayed within the tolerance for long enough.</summary>
        bool HeldAt(double offsetX, double offsetZ, double time, double seconds)
        {
            if (Distance(offsetX, offsetZ) > tolerance)
            {
                heldSince = double.NaN;
                return false;
            }
            if (double.IsNaN(heldSince)) heldSince = time;
            return time - heldSince >= seconds;
        }

        void MoveCursor(double right, double forward)
        {
            float edge = boardHalf - 0.015f; // keeps the dot on the board
            cursor.localPosition = new Vector3(
                Mathf.Clamp((float)right * gain / 100, -edge, edge), Mathf.Clamp((float)forward * gain / 100, -edge, edge), 0);
        }

        static double Distance(double x, double z) => Math.Sqrt(x * x + z * z);

        void ShuffleFrom(int start)
        {
            for (int i = order.Count - 1; i > start; i--)
            {
                int j = random.Next(start, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
        }

        /// <summary>
        /// The head may have moved during the pause. A broken sway recording starts again, and an
        /// interrupted target is discarded and repeated later, once the patient is back in the middle.
        /// </summary>
        public override void Resume()
        {
            if (Content == null || phase == Phase.Done) return;
            filterX.Reset();
            filterZ.Reset();
            if (phase == Phase.Settle || phase == Phase.Still)
            {
                if (phase == Phase.Still) Context.LogEvent("sway_restarted", 0);
                Enter(Phase.Settle, double.NaN);
                return;
            }
            if (phase == Phase.Target)
            {
                Context.LogEvent("target_discarded", order[trial]);
                presented--;
                maxShift[order[trial]] = shiftBefore;
                if (reacted) reactions.RemoveAt(reactions.Count - 1);
                ShuffleFrom(trial); // the patient has already seen this one
            }
            Enter(Phase.Centre, double.NaN);
        }

        public override IReadOnlyList<Metric> Metrics()
        {
            var metrics = new List<Metric>(12);
            if (swayRecorded)
            {
                metrics.Add(new Metric("sway_path_cm", "Sway path length" + Proxy, "cm", sway.PathCm));
                metrics.Add(new Metric("sway_rms_ml_cm", "Sway RMS side to side" + Proxy, "cm", sway.RmsMlCm));
                metrics.Add(new Metric("sway_rms_ap_cm", "Sway RMS front to back" + Proxy, "cm", sway.RmsApCm));
                metrics.Add(new Metric("sway_velocity_cm_s", "Sway mean velocity" + Proxy, "cm/s", sway.PathCm / swaySeconds));
                metrics.Add(new Metric("sway_area_cm2", "Sway 95 % ellipse area" + Proxy, "cm²", sway.AreaCm2));
            }
            if (reactions.Count > 0)
            {
                double sum = 0;
                foreach (double value in reactions) sum += value;
                metrics.Add(new Metric("reaction_time_s", "Mean time from target to head movement (includes system delay)", "s", sum / reactions.Count));
            }
            metrics.Add(new Metric("targets_reached", "Targets reached", "", reached));
            metrics.Add(new Metric("targets_presented", "Targets presented", "", presented));
            for (int i = 0; i < 4; i++)
                if (!double.IsNaN(maxShift[i])) metrics.Add(new Metric(ShiftKeys[i], ShiftLabels[i], "cm", maxShift[i]));
            return metrics;
        }
    }
}

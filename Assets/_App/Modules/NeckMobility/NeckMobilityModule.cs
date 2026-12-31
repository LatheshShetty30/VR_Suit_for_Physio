using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using UnityEngine;

namespace PhysioVR.Modules.NeckMobility
{
    /// <summary>
    /// The patient turns, nods and tilts the head to follow targets and comes back to the middle after each.
    /// How each number is worked out: docs/measurements/neck-mobility.md
    /// </summary>
    public sealed class NeckMobilityModule : ModuleBehaviour
    {
        // Every default is a placeholder: NEEDS CLINICIAN REVIEW.
        static readonly ParameterSpec Rounds = new ParameterSpec("rounds", "Rounds", "", 3, 1, 10);
        static readonly ParameterSpec TurnTarget = new ParameterSpec("turnTargetDeg", "Turn target", "deg", 40, 10, 70);
        static readonly ParameterSpec UpTarget = new ParameterSpec("upTargetDeg", "Look up target", "deg", 25, 5, 50);
        static readonly ParameterSpec DownTarget = new ParameterSpec("downTargetDeg", "Look down target", "deg", 30, 5, 50);
        static readonly ParameterSpec TiltTarget = new ParameterSpec("tiltTargetDeg", "Tilt target", "deg", 20, 5, 40);
        static readonly ParameterSpec Tolerance = new ParameterSpec("toleranceDeg", "Target tolerance", "deg", 5, 1, 10);
        static readonly ParameterSpec Hold = new ParameterSpec("holdSeconds", "Hold at target", "s", 0.5, 0, 3);
        static readonly ParameterSpec Timeout = new ParameterSpec("timeoutSeconds", "Time allowed per target", "s", 10, 3, 30);

        static readonly ParameterSpec[] Specs = { Rounds, TurnTarget, UpTarget, DownTarget, TiltTarget, Tolerance, Hold, Timeout };

        enum Axis { Turn, Nod, Tilt }

        sealed class Movement
        {
            public readonly Axis Axis;
            public readonly int Sign; // of the angle in this direction
            public readonly ParameterSpec Target;
            public readonly Func<Calibration, double> Comfort;
            public readonly string RomKey, RomLabel, Prompt, Shown, Reached, TimedOut;

            public Movement(string name, string rom, Axis axis, int sign, ParameterSpec target, Func<Calibration, double> comfort,
                string label, string prompt)
            {
                Axis = axis;
                Sign = sign;
                Target = target;
                Comfort = comfort;
                RomKey = rom;
                RomLabel = label;
                Prompt = prompt + "\nOnly as far as is comfortable.";
                Shown = name + "_shown";
                Reached = name + "_reached";
                TimedOut = name + "_timeout";
            }
        }

        // Tilt has no calibrated range, so nothing caps it.
        static readonly Movement[] Movements =
        {
            new Movement("turn_right", "rom_right_deg", Axis.Turn, 1, TurnTarget, c => c.ComfortYawRightDeg,
                "Largest turn right", "Turn your head right to the ball."),
            new Movement("turn_left", "rom_left_deg", Axis.Turn, -1, TurnTarget, c => c.ComfortYawLeftDeg,
                "Largest turn left", "Turn your head left to the ball."),
            new Movement("look_up", "rom_up_deg", Axis.Nod, 1, UpTarget, c => c.ComfortPitchUpDeg,
                "Largest look up", "Tip your head up to the ball."),
            new Movement("look_down", "rom_down_deg", Axis.Nod, -1, DownTarget, c => c.ComfortPitchDownDeg,
                "Largest look down", "Tip your head down to the ball."),
            new Movement("tilt_right", "rom_tilt_right_deg", Axis.Tilt, 1, TiltTarget, c => 0,
                "Largest tilt right", "Tilt your head right to match the bar."),
            new Movement("tilt_left", "rom_tilt_left_deg", Axis.Tilt, -1, TiltTarget, c => 0,
                "Largest tilt left", "Tilt your head left to match the bar."),
        };

        const float TargetDistance = 1.5f, PointerDistance = 1.4f;

        readonly AngularSpeed speed = new AngularSpeed();
        readonly SpeedProfile profile = new SpeedProfile();
        readonly double[] targets = new double[Movements.Length], tolerances = new double[Movements.Length];
        readonly double[] rom = new double[Movements.Length]; // NaN until that direction has been asked for

        // Computed off the main thread: a long movement would otherwise cost a visible frame.
        readonly List<Task<double>> smoothness = new List<Task<double>>();

        Transform ball, targetBar, headBar, pointer;
        double neutralPitch, neutralRoll, holdSeconds, timeoutSeconds;
        Vector3 startPosition, lastPosition;
        bool started, resumed, done;

        int step, stepCount;
        bool outbound;       // going to the target, otherwise coming back to the middle
        bool repeat;         // the target was interrupted by a pause and is shown again
        bool countReturn;    // the way back still belongs to this movement
        double phaseSeconds;
        double held;         // seconds inside the target zone, -1 when outside

        int presented, reached;
        double peakSpeed, movingSpeedSum, headTravel;
        int movingSamples;
        string prompt = "";

        public override IReadOnlyList<ParameterSpec> Parameters => Specs;
        public override bool IsComplete => done;
        public override string PatientPrompt => prompt;

        protected override void OnBegin(ModuleContext context)
        {
            double tolerance = context.Value(Tolerance);
            for (int i = 0; i < Movements.Length; i++)
            {
                double target = context.Value(Movements[i].Target);
                double comfort = context.Calibration == null ? 0 : Movements[i].Comfort(context.Calibration);
                targets[i] = comfort > 0 ? Math.Min(target, comfort) : target;
                // Keeps "at the target" and "back in the middle" apart when the target is small.
                tolerances[i] = Math.Min(tolerance, targets[i] / 3);
                rom[i] = double.NaN;
            }
            holdSeconds = context.Value(Hold);
            timeoutSeconds = context.Value(Timeout);
            stepCount = (int)Math.Round(context.Value(Rounds)) * Movements.Length;

            speed.Reset();
            profile.Clear();
            smoothness.Clear();
            neutralPitch = neutralRoll = 0;
            startPosition = lastPosition = Vector3.zero;
            started = resumed = done = false;
            step = 0;
            outbound = repeat = countReturn = false;
            phaseSeconds = 0;
            held = -1;
            presented = reached = 0;
            peakSpeed = movingSpeedSum = headTravel = 0;
            movingSamples = 0;
            prompt = "Sit tall and look straight ahead.";

            var ahead = Vector3.forward * TargetDistance;
            ball = ModuleKit.Shape(Content, "Target", PrimitiveType.Sphere, ahead, Vector3.one * 0.12f, Colour.Orange);
            targetBar = ModuleKit.Shape(Content, "TiltTarget", PrimitiveType.Cube, ahead, new Vector3(0.6f, 0.05f, 0.02f), Colour.Orange);
            headBar = ModuleKit.Shape(Content, "HeadTilt", PrimitiveType.Cube, ahead, new Vector3(0.6f, 0.015f, 0.02f), Colour.Blue);
            pointer = ModuleKit.Shape(Content, "HeadPointer", PrimitiveType.Sphere, Vector3.forward * PointerDistance, Vector3.one * 0.03f, Colour.Blue);
            targetBar.gameObject.SetActive(false);
            headBar.gameObject.SetActive(false);
        }

        public override void Resume()
        {
            speed.Reset();
            if (!started || done) return;
            // The patient may have moved during the pause: start again from the middle, and count nothing on the way there.
            resumed = true;
            repeat |= outbound;
            countReturn = false;
            StartPhase(false);
        }

        protected override void OnTick(in FrameInput local)
        {
            if (done) return;
            var head = local.Head;
            if (!started)
            {
                started = true;
                neutralPitch = Angles.Pitch(head.rotation);
                neutralRoll = Angles.Roll(head.rotation);
                startPosition = head.position;
                PlaceBars();
                ShowTarget();
            }
            // Keep the displacement of before the pause, so that shifting in the chair meanwhile is not counted.
            if (resumed) startPosition += head.position - lastPosition;
            resumed = false;
            lastPosition = head.position;
            headTravel = Math.Max(headTravel, Vector3.Distance(head.position, startPosition));

            double speedNow = speed.Update(head.rotation, local.DeltaTime);
            int m = step % Movements.Length;
            double angle = Excursion(Movements[m], head.rotation);
            if (outbound || countReturn) rom[m] = Math.Max(rom[m], angle);
            if (outbound) profile.Add(local.Time, speedNow);
            ShowHead(head.rotation);

            phaseSeconds += local.DeltaTime;
            bool inside = outbound ? angle >= targets[m] - tolerances[m] : Math.Abs(angle) <= tolerances[m];
            if (inside != held >= 0) PaintTarget(inside);
            if (inside && held < 0 && outbound) Context.Sound(Cue.OnTarget); // there: now hold
            held = !inside ? -1 : held < 0 ? 0 : held + local.DeltaTime;

            if (inside && held >= holdSeconds - 1e-9) EndPhase(true);
            else if (!inside && phaseSeconds >= timeoutSeconds) EndPhase(false);
        }

        double Excursion(Movement movement, Quaternion head)
        {
            switch (movement.Axis)
            {
                case Axis.Turn: return movement.Sign * Angles.Yaw(head);
                case Axis.Nod: return movement.Sign * (Angles.Pitch(head) - neutralPitch);
                default: return movement.Sign * (Angles.Roll(head) - neutralRoll);
            }
        }

        void EndPhase(bool success)
        {
            int m = step % Movements.Length;
            if (outbound)
            {
                if (success) reached++;
                Context.Sound(success ? Cue.Success : Cue.Miss);
                Context.LogEvent(success ? Movements[m].Reached : Movements[m].TimedOut, success ? phaseSeconds : rom[m]);
                AddMovement();
                countReturn = true;
                StartPhase(false);
                return;
            }

            if (!success) Context.LogEvent("return_timeout", phaseSeconds);
            if (!repeat) step++;
            if (step < stepCount) ShowTarget();
            else Finish();
        }

        void AddMovement()
        {
            var moving = profile.Moving();
            if (moving.Count == 0) return;
            peakSpeed = Math.Max(peakSpeed, profile.Peak);
            foreach (double value in moving) movingSpeedSum += value;
            movingSamples += moving.Count;
            smoothness.Add(Task.Run(() => Smoothness.Sparc(moving, SpeedProfile.RateHz)));
        }

        void ShowTarget()
        {
            int m = step % Movements.Length;
            if (repeat) Context.LogEvent("repeated_after_pause", targets[m]);
            else
            {
                presented++;
                Context.LogEvent(Movements[m].Shown, targets[m]);
            }
            repeat = false;
            if (double.IsNaN(rom[m])) rom[m] = 0;
            profile.Clear();
            Context.Sound(Cue.NewTarget);
            StartPhase(true);
        }

        void Finish()
        {
            done = true;
            prompt = "All done.\nRest your neck.";
            foreach (var shape in new[] { ball, targetBar, headBar, pointer }) shape.gameObject.SetActive(false);
            Context.LogEvent("complete", reached);
        }

        void StartPhase(bool toTarget)
        {
            outbound = toTarget;
            phaseSeconds = 0;
            held = -1;

            int m = step % Movements.Length;
            var movement = Movements[m];
            prompt = toTarget ? movement.Prompt : "Come back to the middle.";
            bool tilt = movement.Axis == Axis.Tilt;
            ball.gameObject.SetActive(!tilt);
            pointer.gameObject.SetActive(!tilt);
            targetBar.gameObject.SetActive(tilt);
            headBar.gameObject.SetActive(tilt);

            double angle = toTarget ? movement.Sign * targets[m] : 0;
            if (tilt) targetBar.localRotation = BarRotation(angle);
            else ball.localPosition = TargetDistance * ModuleKit.Direction(
                movement.Axis == Axis.Turn ? angle : 0, neutralPitch + (movement.Axis == Axis.Nod ? angle : 0));
            PaintTarget(false);
        }

        void PlaceBars()
        {
            var ahead = ModuleKit.Direction(0, neutralPitch);
            targetBar.localPosition = ahead * TargetDistance;
            headBar.localPosition = ahead * (TargetDistance - 0.03f);
        }

        // Facing the patient, turned clockwise as they see it for a tilt to the right.
        Quaternion BarRotation(double tiltDeg) => Quaternion.Euler((float)-neutralPitch, 0, (float)-tiltDeg);

        // The pointer shows the measured angle, not the gaze line from wherever the head is now,
        // so that it lies on the target exactly when the measurement says so.
        void ShowHead(Quaternion head)
        {
            if (pointer.gameObject.activeSelf)
                pointer.localPosition = PointerDistance * ModuleKit.Direction(Angles.Yaw(head), Angles.Pitch(head));
            else headBar.localRotation = BarRotation(Angles.Roll(head) - neutralRoll);
        }

        void PaintTarget(bool inside)
        {
            var colour = inside ? Colour.Green : Colour.Orange;
            ModuleKit.Paint(ball, colour);
            ModuleKit.Paint(targetBar, colour);
        }

        protected override void OnStop()
        {
            // Normally finished long ago; makes the stored result complete.
            foreach (var task in smoothness) task.Wait();
        }

        public override IReadOnlyList<Metric> Metrics()
        {
            var metrics = new List<Metric>(12);
            for (int i = 0; i < Movements.Length; i++)
                if (!double.IsNaN(rom[i])) metrics.Add(new Metric(Movements[i].RomKey, Movements[i].RomLabel, "deg", rom[i]));

            if (movingSamples > 0)
            {
                metrics.Add(new Metric("peak_speed_deg_s", "Peak head speed", "deg/s", peakSpeed));
                metrics.Add(new Metric("mean_speed_deg_s", "Mean head speed while moving to targets", "deg/s", movingSpeedSum / movingSamples));
            }

            double sum = 0;
            int count = 0;
            foreach (var task in smoothness)
            {
                if (!task.IsCompleted || double.IsNaN(task.Result)) continue;
                sum += task.Result;
                count++;
            }
            if (count > 0) metrics.Add(new Metric("smoothness_sparc", "Smoothness (SPARC, closer to 0 is smoother)", "", sum / count));

            metrics.Add(new Metric("targets_reached", "Targets reached", "", reached));
            metrics.Add(new Metric("targets_presented", "Targets shown", "", presented));
            if (started) metrics.Add(new Metric("head_travel_cm", "Largest head shift from start", "cm", headTravel * 100));
            return metrics;
        }
    }
}

using System.Collections.Generic;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using UnityEngine;

namespace PhysioVR.Modules.Reach
{
    /// <summary>
    /// Touch a target at a low, middle or high position, then lower the arm. That is one repetition.
    /// The shoulder is an assumed point fixed at the start, so angles are estimates.
    /// </summary>
    public sealed class ReachModule : ModuleBehaviour, ITherapistConfirms
    {
        enum Phase { Lower, Reach, Done }

        const int Heights = 3;
        const float ClearanceM = 0.03f;       // beyond the touch radius, so jitter at its edge is not a new touch
        const double MinExtension = 0.5;      // of arm length: closer to the shoulder, the angle says little about the arm
        const float HandMarkerDiameterM = 0.04f;
        const float RestRadiusM = 0.10f;        // this close to where the hand rested at the start counts as lowered
        const double HighestRestDeg = 55;       // a hand resting in the lap or on an armrest is about 45
        const double AboveRestDeg = 15;       // after a confirmed rest, the low target is at least this much higher
        const double LookDownDeg = 35;          // targets further below eye level than this need a cue
        const double LostAfterS = 1;

        static readonly ParameterSpec LowAngle = new ParameterSpec("lowAngleDeg", "Low target: arm angle (0 = hanging)", "deg", 60, 40, 80);
        static readonly ParameterSpec HighAngle = new ParameterSpec("highAngleDeg", "High target: arm angle (90 = level)", "deg", 100, 70, 130);
        static readonly ParameterSpec ReachPercent = new ParameterSpec("reachPercent", "Target distance, share of arm length", "%", 85, 60, 100);
        static readonly ParameterSpec ArmLength = new ParameterSpec("armLengthCm", "Arm length if not calibrated", "cm", 60, 30, 90);
        static readonly ParameterSpec RepsPerHeight = new ParameterSpec("repsPerHeight", "Repetitions per height", "", 5, 1, 20);
        static readonly ParameterSpec RestAngle = new ParameterSpec("restAngleDeg", "Arm counts as lowered below (under low target)", "deg", 50, 10, 55);
        static readonly ParameterSpec TouchRadius = new ParameterSpec("touchRadiusCm", "Target size (touch radius)", "cm", 6, 3, 12);
        static readonly ParameterSpec Timeout = new ParameterSpec("targetTimeoutS", "Time limit per target", "s", 20, 5, 120);

        static readonly ParameterSpec[] Specs =
            { LowAngle, HighAngle, ReachPercent, ArmLength, RepsPerHeight, RestAngle, TouchRadius, Timeout };

        readonly Vector3[] targets = new Vector3[Heights];
        Transform targetShape, handShape;
        Vector3 shoulder, restHand;
        bool seenHand, restKnown, handTracked, confirmPending;
        double lowAngle;
        double lostSeconds;
        string lostPrompt = "";
        double armLength, restAngle, touchRadius, timeout;
        int planned;

        Phase phase;
        bool repPending;        // the last target was touched and the arm is not lowered yet
        int finished;           // targets touched or timed out
        double targetSeconds;   // tracked running time since the current target appeared
        int presented, reached, reps;
        double totalReachSeconds, headTravel;
        double maxHeight = double.NaN, maxAboveShoulder = double.NaN, maxElevation = double.NaN; // NaN = no data
        string reachPrompt = "", lowerPrompt = "";

        public override IReadOnlyList<ParameterSpec> Parameters => Specs;
        public override bool IsComplete => phase == Phase.Done;

        public string ConfirmLabel =>
            Content != null && phase == Phase.Lower && handTracked
                ? $"{(Context.AffectedSide == Side.Left ? "Left" : "Right")} hand is in the lap\nNext target" : null;

        public void Confirm() => confirmPending = ConfirmLabel != null;

        public override void Pause() => confirmPending = false;
        public override string PatientPrompt =>
            lostSeconds >= LostAfterS && phase != Phase.Done ? lostPrompt
            : phase == Phase.Reach ? (LowTarget ? reachPrompt + "\nLook down" : reachPrompt)
            : phase == Phase.Lower ? lowerPrompt : "Finished.\nRest your arm.";

        // The module origin is at the eyes, so the target's own position gives the angle below eye level.
        bool LowTarget
        {
            get
            {
                var target = targets[finished % Heights];
                return Mathf.Atan2(-target.y, target.z) * Mathf.Rad2Deg > LookDownDeg;
            }
        }

        protected override void OnBegin(ModuleContext context)
        {
            shoulder = Body.Shoulder(context.AffectedSide);
            double calibratedArm = context.Calibration?.ArmLengthM ?? 0;
            armLength = calibratedArm > 0 ? calibratedArm : context.Value(ArmLength) / 100;
            // A hand resting in the lap measured 36 to 48 degrees on the headset. The gap stops a rest counting as a reach.
            restAngle = System.Math.Min(context.Value(RestAngle), context.Value(LowAngle) - 5);
            touchRadius = context.Value(TouchRadius) / 100;
            timeout = context.Value(Timeout);
            planned = Heights * Mathf.RoundToInt((float)context.Value(RepsPerHeight));

            phase = Phase.Lower;
            repPending = false;
            finished = presented = reached = reps = 0;
            targetSeconds = totalReachSeconds = 0;
            maxHeight = maxAboveShoulder = maxElevation = headTravel = double.NaN;
            string side = context.AffectedSide == Side.Left ? "left" : "right";
            reachPrompt = $"Pick the orange fruit\nwith your {side} hand";
            lowerPrompt = $"Rest your {side} hand\nin your lap";
            lostPrompt = $"Hold your {side} controller\nwhere it can be seen";
            seenHand = restKnown = handTracked = confirmPending = false;
            lostSeconds = 0;
            lowAngle = context.Value(LowAngle);

            PlaceTargets(context);
            targetShape = ModuleKit.Shape(Content, "Target", PrimitiveType.Sphere, targets[0],
                Vector3.one * (float)(2 * touchRadius), Colour.Orange);
            handShape = ModuleKit.Shape(Content, "Hand", PrimitiveType.Sphere, Vector3.zero,
                Vector3.one * HandMarkerDiameterM, Colour.White);
            targetShape.gameObject.SetActive(false);
            handShape.gameObject.SetActive(false);
        }

        void PlaceTargets(ModuleContext context)
        {
            double low = lowAngle, high = context.Value(HighAngle);
            double distance = armLength * context.Value(ReachPercent) / 100;
            double comfort = context.Calibration?.ComfortReachHeightM ?? 0; // above the floor
            // Relative to the eye height it was captured with, so another chair does not move the limit.
            double eyeHeight = context.Calibration?.ReachEyeHeightM ?? 0;
            if (eyeHeight <= 0) eyeHeight = context.Calibration?.EyeHeightM ?? 0;
            if (eyeHeight <= 0) eyeHeight = context.Eyes.position.y;
            double ceiling = comfort > 0 ? comfort - eyeHeight : double.PositiveInfinity;
            for (int i = 0; i < Heights; i++)
            {
                double wanted = low + (high - low) * i / (Heights - 1);
                double allowed = ReachGeometry.LimitElevation(wanted, shoulder.y, distance, ceiling);
                targets[i] = ReachGeometry.Target(shoulder, distance, wanted, ceiling);
                if (allowed < wanted) context.LogEvent("target_lowered_to_comfort_height_deg", allowed);
            }
        }

        protected override void OnTick(in FrameInput local)
        {
            var input = local.Hand(Context.AffectedSide);
            bool confirmed = confirmPending;
            confirmPending = false;
            handTracked = input.Tracked;
            if (handShape.gameObject.activeSelf != input.Tracked) handShape.gameObject.SetActive(input.Tracked);
            if (!input.Tracked)
            {
                bool wasLost = lostSeconds >= LostAfterS;
                lostSeconds += local.DeltaTime;
                if (!wasLost && lostSeconds >= LostAfterS) Context.LogEvent("hand_tracking_lost", finished);
                return;
            }
            if (lostSeconds >= LostAfterS) Context.LogEvent("hand_tracking_regained", finished);
            lostSeconds = 0;

            var hand = input.Pose.position;
            handShape.localPosition = hand;
            if (phase == Phase.Done) return;

            double elevation = Body.ElevationDeg(shoulder, hand);
            Measure(hand, elevation, local.Head.position);
            if (!seenHand)
            {
                seenHand = true;
                restKnown = elevation <= HighestRestDeg;
                restHand = hand;
            }

            if (phase == Phase.Lower)
            {
                if (confirmed) AcceptRest(hand, elevation);
                bool lowered = confirmed || elevation <= restAngle ||
                               (restKnown && Vector3.Distance(hand, restHand) <= RestRadiusM);
                if (lowered && IsClearOfTargets(hand)) ArmLowered();
                return;
            }
            targetSeconds += local.DeltaTime;
            if (Vector3.Distance(hand, targets[finished % Heights]) <= touchRadius) TargetReached();
            else if (targetSeconds >= timeout) TargetTimedOut();
        }

        // The therapist sees the hand resting. Remember where, so that coming back there counts by itself, and
        // keep the low target clearly above it: a bent arm in the lap can be as high as the low target.
        void AcceptRest(Vector3 hand, double elevation)
        {
            restHand = hand;
            restKnown = true;
            Context.LogEvent("rest_confirmed_by_therapist_angle_deg", elevation);
            double low = System.Math.Min(elevation + AboveRestDeg, Context.Value(HighAngle));
            if (low <= lowAngle) return;
            lowAngle = low;
            PlaceTargets(Context);
            Context.LogEvent("low_target_raised_to_deg", low);
        }

        void Measure(Vector3 hand, double elevation, Vector3 head)
        {
            Raise(ref headTravel, head.magnitude); // the origin is where the eyes were at the start
            if (presented == 0) return; // stretching before the first target is not a reach
            Raise(ref maxHeight, hand.y + Context.Eyes.position.y);
            Raise(ref maxAboveShoulder, hand.y - shoulder.y);
            if (Vector3.Distance(shoulder, hand) >= MinExtension * armLength) Raise(ref maxElevation, elevation);
        }

        static void Raise(ref double max, double value)
        {
            if (double.IsNaN(max) || value > max) max = value;
        }

        bool IsClearOfTargets(Vector3 hand)
        {
            double clear = touchRadius + ClearanceM;
            if (finished > 0 && Vector3.Distance(hand, targets[(finished - 1) % Heights]) <= clear) return false;
            return finished >= planned || Vector3.Distance(hand, targets[finished % Heights]) > clear;
        }

        void ArmLowered()
        {
            if (repPending)
            {
                repPending = false;
                reps++;
                Context.LogEvent("rep", reps);
            }
            targetShape.gameObject.SetActive(false);
            if (finished >= planned)
            {
                phase = Phase.Done;
                return;
            }
            phase = Phase.Reach;
            targetSeconds = 0;
            presented++;
            targetShape.localPosition = targets[finished % Heights];
            ModuleKit.Paint(targetShape, Colour.Orange);
            targetShape.gameObject.SetActive(true);
            Context.Sound(Cue.NewTarget); // also says that the arm was lowered far enough
            Context.LogEvent("target_shown_angle_deg", Body.ElevationDeg(shoulder, targets[finished % Heights]));
        }

        void TargetReached()
        {
            reached++;
            finished++;
            totalReachSeconds += targetSeconds;
            repPending = true;
            phase = Phase.Lower;
            ModuleKit.Paint(targetShape, Colour.Green); // stays in place as "picked" until the arm is lowered
            Context.Sound(Cue.Success);
            Context.LogEvent("target_reached_s", targetSeconds);
        }

        void TargetTimedOut()
        {
            Context.Sound(Cue.Miss);
            Context.LogEvent("target_timed_out_angle_deg", Body.ElevationDeg(shoulder, targets[finished % Heights]));
            finished++;
            targetShape.gameObject.SetActive(false);
            phase = finished >= planned ? Phase.Done : Phase.Lower;
        }

        public override IReadOnlyList<Metric> Metrics()
        {
            var metrics = new List<Metric>(8)
            {
                new Metric("reps", "Repetitions (touched, then arm lowered)", "", reps),
                new Metric("targets_presented", "Targets shown", "", presented),
                new Metric("targets_reached", "Targets touched", "", reached),
            };
            if (!double.IsNaN(maxHeight))
            {
                metrics.Add(new Metric("max_reach_height_m", "Highest controller height above the floor", "m", maxHeight));
                metrics.Add(new Metric("max_reach_above_shoulder_cm", "Highest reach relative to estimated shoulder (negative = below)", "cm", maxAboveShoulder * 100));
            }
            if (!double.IsNaN(maxElevation))
                metrics.Add(new Metric("max_elevation_deg", "Largest arm angle, estimated (90 = level)", "deg", maxElevation));
            if (reached > 0)
                metrics.Add(new Metric("mean_time_to_reach_s", "Mean time to touch a target", "s", totalReachSeconds / reached));
            if (!double.IsNaN(headTravel))
                metrics.Add(new Metric("head_travel_cm", "Furthest head position from the start (trunk lean indicator)", "cm", headTravel * 100));
            return metrics;
        }
    }
}

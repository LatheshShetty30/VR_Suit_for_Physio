using System;
using System.Collections.Generic;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using UnityEngine;

namespace PhysioVR.Modules.Mirror
{
    /// <summary>
    /// The healthy hand moves a virtual hand and its mirror image on the affected side.
    /// The controller on the affected side is never read.
    /// </summary>
    public sealed class MirrorModule : ModuleBehaviour
    {
        const double SpeedCutoffHz = 6; // fixed so that sessions can be compared

        static readonly ParameterSpec ReachDistance = new ParameterSpec("reachDistanceCm", "Forward reach that counts", "cm", 20, 5, 50);
        static readonly ParameterSpec GripClose = new ParameterSpec("gripClosePercent", "Grip squeeze that counts", "%", 70, 20, 95);
        static readonly ParameterSpec WristTurn = new ParameterSpec("wristTurnDeg", "Wrist turn that counts", "deg", 40, 10, 80);
        static readonly ParameterSpec ReturnShare = new ParameterSpec("returnPercent", "Counts as returned below this share of each movement", "%", 40, 10, 80);
        static readonly ParameterSpec TargetReps = new ParameterSpec("targetReps", "Target repetitions in total (0 = no limit)", "reps", 30, 0, 300);
        static readonly ParameterSpec TableDrop = new ParameterSpec("tableBelowEyesCm", "Table height below the eyes", "cm", 55, 30, 90);
        static readonly ParameterSpec MovingSpeed = new ParameterSpec("movingSpeedCmS", "Hand counts as moving above", "cm/s", 5, 1, 30);
        static readonly ParameterSpec ShowHealthy = new ParameterSpec("showHealthyHand", "Show the healthy-side hand (1 = yes, 0 = no)", "", 1, 0, 1);

        static readonly ParameterSpec[] All =
            { ReachDistance, GripClose, WristTurn, ReturnShare, TargetReps, TableDrop, MovingSpeed, ShowHealthy };

        readonly LowPass velocityX = new LowPass(SpeedCutoffHz), velocityY = new LowPass(SpeedCutoffHz), velocityZ = new LowPass(SpeedCutoffHz);

        Side healthy;
        HandModel healthyHand, mirroredHand;
        RepTracker reach, grip, wrist;
        Pose rest;
        Vector3 lastPosition;
        bool hasRest, hasLast, tracked, showHealthy;
        double sessionSeconds, movingSeconds, movingSpeed;
        int targetReps;
        string movePrompt = "", prompt = "";

        public override IReadOnlyList<ParameterSpec> Parameters => All;
        public override string PatientPrompt => prompt;
        public override bool IsComplete => targetReps > 0 && TotalReps >= targetReps;

        int TotalReps => reach == null ? 0 : reach.Count + grip.Count + wrist.Count;

        protected override void OnBegin(ModuleContext context)
        {
            healthy = context.AffectedSide == Side.Left ? Side.Right : Side.Left;
            double returnShare = context.Value(ReturnShare) / 100;
            reach = Tracker(context.Value(ReachDistance) / 100, returnShare);
            grip = Tracker(context.Value(GripClose) / 100, returnShare);
            wrist = Tracker(context.Value(WristTurn), returnShare);
            targetReps = (int)Math.Round(context.Value(TargetReps));
            movingSpeed = context.Value(MovingSpeed) / 100;
            showHealthy = context.Value(ShowHealthy) >= 0.5;

            rest = Pose.identity;
            hasRest = tracked = false;
            sessionSeconds = movingSeconds = 0;
            ForgetMotion();

            movePrompt = healthy == Side.Right
                ? "Move your right hand and watch the left hand.\nReach forward, grip, or turn your wrist."
                : "Move your left hand and watch the right hand.\nReach forward, grip, or turn your wrist.";
            prompt = LostPrompt(healthy);

            float table = -(float)context.Value(TableDrop) / 100;
            ModuleKit.Shape(Content, "Table", PrimitiveType.Cube, new Vector3(0, table - 0.015f, 0.5f), new Vector3(0.9f, 0.03f, 0.5f), Colour.Wood);
            ModuleKit.Shape(Content, "Midline", PrimitiveType.Cube, new Vector3(0, table + 0.002f, 0.5f), new Vector3(0.01f, 0.004f, 0.5f), Colour.White);

            // Hidden until the healthy hand has been seen once.
            healthyHand = new HandModel(Content, "HealthyHand", healthy);
            mirroredHand = new HandModel(Content, "MirroredHand", context.AffectedSide);
            healthyHand.Root.gameObject.SetActive(false);
            mirroredHand.Root.gameObject.SetActive(false);
        }

        static RepTracker Tracker(double high, double returnShare) => new RepTracker(high, high * returnShare);

        static string LostPrompt(Side side) => side == Side.Right
            ? "Hold the right controller\nin front of you."
            : "Hold the left controller\nin front of you.";

        protected override void OnTick(in FrameInput local)
        {
            if (local.DeltaTime > 0) sessionSeconds += local.DeltaTime;

            var hand = local.Hand(healthy);
            if (hand.Tracked != tracked) SetTracked(hand.Tracked);
            if (!tracked) return; // the virtual hands stay where they were
            var pose = MirrorMaths.Hand(hand.Pose);

            if (!hasRest)
            {
                rest = pose;
                hasRest = true;
                healthyHand.Root.gameObject.SetActive(showHealthy);
                mirroredHand.Root.gameObject.SetActive(true);
            }

            float squeeze = Mathf.Max(hand.Trigger, hand.Grip);
            healthyHand.Place(pose);
            healthyHand.Curl(squeeze);
            mirroredHand.Place(MirrorMaths.Reflect(pose));
            mirroredHand.Curl(squeeze);

            MeasureMovement(pose.position, local.DeltaTime);

            bool wasComplete = IsComplete;
            Count(reach, pose.position.z - rest.position.z, "rep_reach");
            Count(grip, squeeze, "rep_grip");
            Count(wrist, Math.Abs(MirrorMaths.TurnDeg(rest.rotation, pose.rotation)), "rep_wrist");
            if (!wasComplete && IsComplete) Context.LogEvent("target_reached", TotalReps);
        }

        void SetTracked(bool now)
        {
            tracked = now;
            prompt = now ? movePrompt : LostPrompt(healthy);
            if (!now) Interrupt();
            if (hasRest) Context.LogEvent(now ? "hand_tracking_regained" : "hand_tracking_lost", sessionSeconds);
        }

        void Count(RepTracker tracker, double value, string eventName)
        {
            if (!tracker.Update(value)) return;
            Context.Sound(Cue.Success);
            Context.LogEvent(eventName, tracker.Count);
        }

        // The velocity is filtered before taking its size, so that jitter in changing directions cancels out.
        void MeasureMovement(Vector3 position, double deltaSeconds)
        {
            if (hasLast)
            {
                if (deltaSeconds <= 0) return;
                var step = position - lastPosition;
                double x = velocityX.Update(step.x / deltaSeconds, deltaSeconds);
                double y = velocityY.Update(step.y / deltaSeconds, deltaSeconds);
                double z = velocityZ.Update(step.z / deltaSeconds, deltaSeconds);
                if (Math.Sqrt(x * x + y * y + z * z) > movingSpeed) movingSeconds += deltaSeconds;
            }
            lastPosition = position;
            hasLast = true;
        }

        void ForgetMotion()
        {
            hasLast = false;
            velocityX.Reset();
            velocityY.Reset();
            velocityZ.Reset();
        }

        void Interrupt()
        {
            ForgetMotion();
            reach.Interrupt();
            grip.Interrupt();
            wrist.Interrupt();
        }

        public override void Resume()
        {
            if (reach != null) Interrupt();
        }

        protected override void OnStop() => healthyHand = mirroredHand = null;

        public override IReadOnlyList<Metric> Metrics()
        {
            var metrics = new List<Metric>(6);
            if (reach == null) return metrics;
            metrics.Add(new Metric("session_time_s", "Session time", "s", sessionSeconds));
            if (hasRest) metrics.Add(new Metric("hand_moving_time_s", "Time the healthy hand was moving", "s", movingSeconds));
            metrics.Add(new Metric("reps_reach", "Forward reaches", "reps", reach.Count));
            metrics.Add(new Metric("reps_grip", "Grips", "reps", grip.Count));
            metrics.Add(new Metric("reps_wrist", "Wrist turns", "reps", wrist.Count));
            metrics.Add(new Metric("reps_total", "Repetitions in total", "reps", TotalReps));
            return metrics;
        }
    }
}

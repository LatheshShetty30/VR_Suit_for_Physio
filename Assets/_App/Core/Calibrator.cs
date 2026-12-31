using System;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using UnityEngine;

namespace PhysioVR.Core
{
    /// <summary>Turns a pose into the patient's measurements.</summary>
    public static class Calibrator
    {
        public static double SeatedEyeHeight(FrameInput frame) => frame.Head.position.y;

        /// <summary>Estimated shoulder to controller, with the arm held straight out.</summary>
        public static double ArmLength(FrameInput frame, Side side)
        {
            var shoulder = frame.Head.position + ModuleBehaviour.LevelYaw(frame.Head.rotation) * Body.Shoulder(side);
            return Vector3.Distance(shoulder, frame.Hand(side).Pose.position);
        }

        public static double HandHeight(FrameInput frame, Side side) => frame.Hand(side).Pose.position.y;
    }

    /// <summary>
    /// Records how far the patient turns and nods comfortably. It begins with a countdown, like a session,
    /// and takes "straight ahead" from the average head pose at its end: at the moment of the therapist's
    /// click the head may be turned towards the screen.
    /// </summary>
    public sealed class NeckRangeCapture
    {
        const double AverageSeconds = 1;

        Quaternion facing;
        double pitchAtStart, countdown, elapsed;
        Vector3 forwardSum, upSum;

        public bool Active { get; private set; }
        public bool CountingDown => Active && elapsed < countdown;
        public double CountdownLeft => CountingDown ? countdown - elapsed : 0;
        /// <summary>Whose range is being captured.</summary>
        public string PatientId { get; private set; }
        public double Left { get; private set; }
        public double Right { get; private set; }
        public double Up { get; private set; }
        public double Down { get; private set; }

        public void Start(double countdownSeconds, string patientId = null)
        {
            PatientId = patientId;
            countdown = countdownSeconds;
            elapsed = 0;
            forwardSum = upSum = Vector3.zero;
            Left = Right = Up = Down = 0;
            Active = true;
        }

        public void Add(Pose head, double deltaSeconds)
        {
            if (!Active) return;
            if (CountingDown)
            {
                elapsed += deltaSeconds;
                if (elapsed >= countdown - AverageSeconds)
                {
                    forwardSum += head.rotation * Vector3.forward;
                    upSum += head.rotation * Vector3.up;
                }
                if (CountingDown) return;
                var ahead = Quaternion.LookRotation(forwardSum, upSum);
                facing = ModuleBehaviour.LevelYaw(ahead);
                pitchAtStart = Angles.Pitch(ahead);
                return;
            }
            double yaw = Angles.Yaw(Quaternion.Inverse(facing) * head.rotation);
            double pitch = Angles.Pitch(head.rotation) - pitchAtStart;
            Right = Math.Max(Right, yaw);
            Left = Math.Max(Left, -yaw);
            Up = Math.Max(Up, pitch);
            Down = Math.Max(Down, -pitch);
        }

        /// <returns>False if nothing was measured yet, in which case the old values are kept.</returns>
        public bool Finish(Calibration calibration)
        {
            bool measured = Active && !CountingDown;
            Active = false;
            if (!measured) return false;
            calibration.ComfortYawLeftDeg = Captured(Left);
            calibration.ComfortYawRightDeg = Captured(Right);
            calibration.ComfortPitchUpDeg = Captured(Up);
            calibration.ComfortPitchDownDeg = Captured(Down);
            return true;
        }

        // 0 means "not captured", which would remove the limit. A patient who could not move
        // that way must get the smallest limit, not none.
        static double Captured(double degrees) => Math.Max(1, Math.Min(90, Math.Round(degrees)));

        public void Cancel() => Active = false;
    }
}

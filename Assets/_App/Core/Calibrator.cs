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

    /// <summary>Records how far the patient turns and nods comfortably while capture is on.</summary>
    public sealed class NeckRangeCapture
    {
        Quaternion facing;
        double pitchAtStart;

        public bool Active { get; private set; }
        /// <summary>Whose range is being captured.</summary>
        public string PatientId { get; private set; }
        public double Left { get; private set; }
        public double Right { get; private set; }
        public double Up { get; private set; }
        public double Down { get; private set; }

        public void Start(Pose head, string patientId = null)
        {
            PatientId = patientId;
            facing = ModuleBehaviour.LevelYaw(head.rotation);
            pitchAtStart = Angles.Pitch(head.rotation);
            Left = Right = Up = Down = 0;
            Active = true;
        }

        public void Add(Pose head)
        {
            if (!Active) return;
            double yaw = Angles.Yaw(Quaternion.Inverse(facing) * head.rotation);
            double pitch = Angles.Pitch(head.rotation) - pitchAtStart;
            Right = Math.Max(Right, yaw);
            Left = Math.Max(Left, -yaw);
            Up = Math.Max(Up, pitch);
            Down = Math.Max(Down, -pitch);
        }

        public void Finish(Calibration calibration)
        {
            if (!Active) return;
            Active = false;
            calibration.ComfortYawLeftDeg = Captured(Left);
            calibration.ComfortYawRightDeg = Captured(Right);
            calibration.ComfortPitchUpDeg = Captured(Up);
            calibration.ComfortPitchDownDeg = Captured(Down);
        }

        // 0 means "not captured", which would remove the limit. A patient who could not move
        // that way must get the smallest limit, not none.
        static double Captured(double degrees) => Math.Max(1, Math.Min(90, Math.Round(degrees)));

        public void Cancel() => Active = false;
    }
}

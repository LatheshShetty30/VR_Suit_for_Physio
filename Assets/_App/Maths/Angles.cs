using System;
using UnityEngine;

namespace PhysioVR.Maths
{
    /// <summary>Angles of a rotation in a level frame where +Z is neutral. Degrees.</summary>
    public static class Angles
    {
        const double ToDegrees = 180.0 / Math.PI;

        /// <summary>Turn: positive to the right.</summary>
        public static double Yaw(Quaternion rotation)
        {
            var f = rotation * Vector3.forward;
            return Math.Atan2(f.x, f.z) * ToDegrees;
        }

        /// <summary>Nod: positive looking up.</summary>
        public static double Pitch(Quaternion rotation)
        {
            var f = rotation * Vector3.forward;
            return Math.Asin(Math.Max(-1.0, Math.Min(1.0, f.y))) * ToDegrees;
        }

        /// <summary>Side tilt: positive towards the right shoulder. 0 when looking straight up or down.</summary>
        public static double Roll(Quaternion rotation)
        {
            var f = rotation * Vector3.forward;
            var levelUp = Vector3.ProjectOnPlane(Vector3.up, f);
            if (levelUp.sqrMagnitude < 1e-6f) return 0;
            return -Vector3.SignedAngle(levelUp, rotation * Vector3.up, f);
        }

        /// <summary>
        /// Angle between two rotations. Unity's Quaternion.Angle reports 0 below about 0.16 degrees,
        /// which at 72 Hz would erase any movement slower than about 11 degrees per second.
        /// </summary>
        public static double Between(Quaternion a, Quaternion b)
        {
            var d = Quaternion.Inverse(a) * b;
            double axis = Math.Sqrt((double)d.x * d.x + (double)d.y * d.y + (double)d.z * d.z);
            return 2.0 * Math.Atan2(axis, Math.Abs((double)d.w)) * ToDegrees;
        }
    }
}

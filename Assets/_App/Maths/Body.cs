using PhysioVR.Contracts;
using UnityEngine;

namespace PhysioVR.Maths
{
    /// <summary>
    /// Where the shoulders are is not tracked. These are assumed offsets from the eyes of a seated
    /// adult facing forward, so anything derived from them is an estimate.
    /// </summary>
    public static class Body
    {
        public const float ShoulderHalfWidth = 0.18f, ShoulderBelowEyes = 0.22f, ShoulderBehindEyes = 0.08f;

        /// <summary>Estimated shoulder position in the module frame (origin at the eyes).</summary>
        public static Vector3 Shoulder(Side side) => new Vector3(
            side == Side.Right ? ShoulderHalfWidth : -ShoulderHalfWidth, -ShoulderBelowEyes, -ShoulderBehindEyes);

        /// <summary>Angle of the shoulder-to-hand line from straight down: 90 = level, 180 = overhead.</summary>
        public static double ElevationDeg(Vector3 shoulder, Vector3 hand) => Vector3.Angle(Vector3.down, hand - shoulder);
    }
}

using System;
using UnityEngine;

namespace PhysioVR.Modules.Reach
{
    /// <summary>Where targets go, in the module frame (metres, origin at the eyes).</summary>
    public static class ReachGeometry
    {
        /// <summary>
        /// The highest angle, up to <paramref name="elevationDeg"/>, that keeps a hand at this distance
        /// from the shoulder at or below <paramref name="ceilingY"/>. 0 = arm hanging, 90 = level.
        /// </summary>
        public static double LimitElevation(double elevationDeg, double shoulderY, double distance, double ceilingY)
        {
            double cos = (shoulderY - ceilingY) / distance;
            double highest = Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
            return Math.Min(elevationDeg, highest);
        }

        /// <summary>A point straight in front of the shoulder at an elevation, never above the ceiling.</summary>
        public static Vector3 Target(Vector3 shoulder, double distance, double elevationDeg, double ceilingY)
        {
            double angle = LimitElevation(elevationDeg, shoulder.y, distance, ceilingY) * Math.PI / 180;
            double y = shoulder.y - distance * Math.Cos(angle);
            // The minimum matters only if the ceiling is lower than a hanging arm of this length.
            return new Vector3(shoulder.x, (float)Math.Min(y, ceilingY), (float)(shoulder.z + distance * Math.Sin(angle)));
        }
    }
}

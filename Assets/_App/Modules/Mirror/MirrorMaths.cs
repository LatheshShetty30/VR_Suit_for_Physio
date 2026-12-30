using System;
using PhysioVR.Maths;
using UnityEngine;

namespace PhysioVR.Modules.Mirror
{
    public static class MirrorMaths
    {
        // Within 30 degrees of pointing straight back from rest, the turn is not well defined.
        static readonly double MinSwingCosine = Math.Cos(75 * Math.PI / 180);

        /// <summary>
        /// The core supplies the OpenXR grip pose, whose +Z runs along the controller handle from the little
        /// finger to the thumb. In a normal hold the hand points roughly this many degrees below that axis.
        /// Approximate; set it to 0 if the core ever supplies the aim (pointer) pose instead.
        /// </summary>
        public const float HandleTiltDeg = 60;

        /// <summary>Controller pose to hand pose: +Z along the hand, +Y towards the thumb side.</summary>
        public static Pose Hand(Pose controller) =>
            new Pose(controller.position, controller.rotation * Quaternion.Euler(HandleTiltDeg, 0, 0));

        /// <summary>Reflection across the x = 0 plane of the module frame.</summary>
        public static Pose Reflect(Pose pose) => new Pose(
            new Vector3(-pose.position.x, pose.position.y, pose.position.z),
            new Quaternion(pose.rotation.x, -pose.rotation.y, -pose.rotation.z, pose.rotation.w));

        /// <summary>
        /// Turn about the hand's own forward (+Z) axis relative to the rest rotation, -180..180 degrees,
        /// with changes of pointing direction (the swing) taken out. NaN when it is not defined.
        /// </summary>
        public static double TurnDeg(Quaternion rest, Quaternion current)
        {
            var d = Quaternion.Inverse(rest) * current;
            double z = d.z, w = d.w;
            if (Math.Sqrt(z * z + w * w) < MinSwingCosine) return double.NaN;
            if (w < 0) { z = -z; w = -w; } // q and -q are the same rotation
            return 2 * Math.Atan2(z, w) * 180 / Math.PI;
        }
    }

    /// <summary>
    /// A RepCounter that can be interrupted. A repetition counts only if all of it was seen: after the
    /// start, a pause or a tracking loss the value must be seen back at <c>low</c> before counting begins.
    /// </summary>
    public sealed class RepTracker
    {
        readonly double high, low;
        RepCounter counter;
        bool ready;

        public int Count { get; private set; }

        public RepTracker(double high, double low)
        {
            this.high = high;
            this.low = low;
            Interrupt();
        }

        public void Interrupt()
        {
            counter = new RepCounter(high, low);
            ready = false;
        }

        public bool Update(double value)
        {
            if (double.IsNaN(value)) return false;
            if (!ready)
            {
                ready = value <= low;
                return false;
            }
            if (!counter.Update(value)) return false;
            Count++;
            return true;
        }
    }
}

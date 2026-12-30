using PhysioVR.Contracts;
using UnityEngine;
using UnityEngine.XR;

namespace PhysioVR.Core
{
    static class Devices
    {
        // Speed filters skip long frames themselves; this only stops a freeze from running out the timers.
        const float LongestStep = 1f;

        public static FrameInput Read(Transform head, Transform trackingSpace) => new FrameInput
        {
            DeltaTime = Mathf.Min(Time.unscaledDeltaTime, LongestStep),
            Head = new Pose(head.position, head.rotation),
            Left = Hand(XRNode.LeftHand, trackingSpace),
            Right = Hand(XRNode.RightHand, trackingSpace),
        };

        static HandInput Hand(XRNode node, Transform trackingSpace)
        {
            var hand = new HandInput { Pose = Pose.identity };
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid) return hand;
            if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 position) &&
                device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion rotation))
            {
                hand.Pose = new Pose(trackingSpace.TransformPoint(position), trackingSpace.rotation * rotation);
                // Both, so that a guessed or frozen pose does not count.
                hand.Tracked = device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trackingState, out InputTrackingState state)
                               && (state & InputTrackingState.Position) != 0
                               && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool seen) && seen;
            }
            device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out hand.Trigger);
            device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out hand.Grip);
            return hand;
        }
    }
}

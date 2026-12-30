using UnityEngine.XR;

namespace PhysioVR.Core
{
    public static class Readiness
    {
        /// <param name="worn">Null when the runtime does not report a presence sensor.</param>
        public static bool HeadsetReady(bool connected, bool appFocused, bool? worn, InputTrackingState tracking)
        {
            const InputTrackingState needed = InputTrackingState.Position | InputTrackingState.Rotation;
            return connected && appFocused && worn != false && (tracking & needed) == needed;
        }
    }
}

using UnityEngine;

namespace PhysioVR.Contracts
{
    /// <summary>
    /// Shows a module's layout during a session. Content is authored around the patient's eyes
    /// (0,0,0, facing +Z) and placed there once, at the start. It never follows the head.
    /// </summary>
    public sealed class StaticSceneModule : MonoBehaviour, IModule
    {
        [SerializeField] GameObject content;

        public bool Visible => content.activeSelf;

        void Awake() => content.SetActive(false);

        public void Begin(Pose eyes)
        {
            var facing = Vector3.ProjectOnPlane(eyes.rotation * Vector3.forward, Vector3.up);
            var yaw = facing.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(facing, Vector3.up) : Quaternion.identity;
            transform.SetPositionAndRotation(eyes.position, yaw);
            content.SetActive(true);
        }

        public void Pause() { }

        public void Resume() { }

        public void Stop() => content.SetActive(false);
    }
}

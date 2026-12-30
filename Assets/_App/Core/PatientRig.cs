using PhysioVR.Contracts;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    /// <summary>Headset camera, a static floor and the patient's message panel.</summary>
    public sealed class PatientRig : MonoBehaviour
    {
        public Camera Head { get; private set; }
        /// <summary>The transform that device poses are relative to.</summary>
        public Transform TrackingSpace { get; private set; }

        Text message;
        Transform panel;

        public static PatientRig Create()
        {
            var root = new GameObject("PatientRig");
            root.SetActive(false);
            var rig = root.AddComponent<PatientRig>();
            rig.Build();
            root.SetActive(true);
            // Set after activation: XROrigin may start a coroutine here.
            root.GetComponent<XROrigin>().RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            return rig;
        }

        void Build()
        {
            var offset = new GameObject("CameraOffset");
            offset.transform.SetParent(transform, false);
            TrackingSpace = offset.transform;

            var head = new GameObject("Head") { tag = "MainCamera" };
            head.transform.SetParent(offset.transform, false);
            Head = head.AddComponent<Camera>();
            Head.nearClipPlane = 0.05f;
            Head.clearFlags = CameraClearFlags.SolidColor;
            Head.backgroundColor = new Color(0.08f, 0.10f, 0.14f);
            head.AddComponent<AudioListener>();

            var driver = head.AddComponent<TrackedPoseDriver>();
            driver.positionInput = Property("<XRHMD>/centerEyePosition", "Vector3");
            driver.rotationInput = Property("<XRHMD>/centerEyeRotation", "Quaternion");
            driver.trackingStateInput = Property("<XRHMD>/trackingState", "Integer");

            var origin = gameObject.AddComponent<XROrigin>();
            origin.Origin = gameObject;
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = Head;

            var sun = new GameObject("Light").AddComponent<Light>();
            sun.transform.SetParent(transform, false);
            sun.transform.localRotation = Quaternion.Euler(50, -30, 0);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.None;

            BuildFloor();
            BuildMessagePanel();
        }

        static InputActionProperty Property(string binding, string type)
        {
            var action = new InputAction(binding: binding, expectedControlType: type);
            action.Enable();
            return new InputActionProperty(action);
        }

        // A static floor grid gives a stable reference. Nothing here moves.
        void BuildFloor()
        {
            var material = Resources.Load<Material>("Reference");
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                var tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tile.name = "FloorTile";
                tile.transform.SetParent(transform, false);
                tile.transform.localPosition = new Vector3(x, -0.01f, z);
                tile.transform.localScale = new Vector3(0.96f, 0.02f, 0.96f);
                if (material != null) tile.GetComponent<Renderer>().sharedMaterial = material;
            }
        }

        void BuildMessagePanel()
        {
            var canvas = Ui.Canvas("PatientMessage", RenderMode.WorldSpace, transform);
            canvas.worldCamera = Head;
            var rect = (RectTransform)canvas.transform;
            rect.sizeDelta = new Vector2(1100, 300);
            panel = rect;

            message = Ui.Text(canvas.transform, "", 56, TextAnchor.MiddleCenter);
            Ui.Stretch(message.rectTransform);
            PlacePanel(new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity), false);
        }

        /// <summary>
        /// Puts the panel in front of where the patient faces now, once. During a session it sits
        /// low and small so that it does not cover the exercise. It never follows the head.
        /// </summary>
        public void PlacePanel(Pose head, bool running)
        {
            var facing = ModuleBehaviour.LevelYaw(head.rotation);
            var offset = running ? new Vector3(0, -0.65f, 2f) : new Vector3(0, 0, 1.8f);
            var position = head.position + facing * offset;
            panel.SetPositionAndRotation(position, Quaternion.LookRotation(position - head.position, Vector3.up));
            panel.localScale = Vector3.one * (running ? 0.001f : 0.0015f);
        }

        /// <summary>True when the panel is more than this far to the side of where the patient faces.</summary>
        public bool FacingAway(Pose head, float degrees)
        {
            var toPanel = Vector3.ProjectOnPlane(panel.position - head.position, Vector3.up);
            return Vector3.Angle(ModuleBehaviour.LevelYaw(head.rotation) * Vector3.forward, toPanel) > degrees;
        }

        public void Show(string text)
        {
            if (message.text != text) message.text = text;
        }
    }
}

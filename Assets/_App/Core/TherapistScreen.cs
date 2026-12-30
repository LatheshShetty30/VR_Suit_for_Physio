using System.Collections.Generic;
using PhysioVR.Contracts;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    /// <summary>The PC monitor: session buttons, status and a live view of what the patient faces.</summary>
    public sealed class TherapistScreen : MonoBehaviour
    {
        const float SpectatorInterval = 1f / 30f;

        SessionControl session;
        Transform head;
        Camera spectator;
        RenderTexture view;
        Button start, pause, resume, stop, reset;
        Text status;
        ModuleHost modules;
        readonly Dictionary<ModuleDefinition, Button> moduleButtons = new Dictionary<ModuleDefinition, Button>();
        float nextSpectatorFrame;

        public static TherapistScreen Create(SessionControl session, Camera head, ModuleHost modules = null)
        {
            var screen = new GameObject("TherapistScreen").AddComponent<TherapistScreen>();
            screen.session = session;
            screen.modules = modules;
            screen.head = head.transform;
            screen.Build(head);
            return screen;
        }

        void Build(Camera headCamera)
        {
            var events = new GameObject("EventSystem", typeof(EventSystem));
            events.transform.SetParent(transform, false);
            events.GetComponent<EventSystem>().sendNavigationEvents = false;
            UseMouseOnly(events.AddComponent<InputSystemUIInputModule>());

            // Clears the monitor window; the headset image is not mirrored to it.
            var background = NewDesktopCamera("DesktopBackground");
            background.cullingMask = 0;
            background.clearFlags = CameraClearFlags.SolidColor;
            background.backgroundColor = new Color(0.12f, 0.13f, 0.15f);

            view = new RenderTexture(640, 360, 24);
            spectator = NewDesktopCamera("Spectator");
            spectator.CopyFrom(headCamera);
            spectator.stereoTargetEye = StereoTargetEyeMask.None;
            spectator.targetTexture = view;
            spectator.fieldOfView = 70;
            // URP draws the overlay UI after the last camera, so the screen camera must sort last.
            spectator.depth = -10;
            background.depth = 10;

            var canvas = Ui.Canvas("TherapistCanvas", RenderMode.ScreenSpaceOverlay, transform);
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            var root = canvas.transform;

            Ui.Place(Ui.Text(root, "PhysioVR: therapist screen (prototype, not a medical device)", 28, TextAnchor.UpperLeft).rectTransform, 30, 20, 1200, 40);

            var live = Ui.Rect("LiveView", root).gameObject.AddComponent<RawImage>();
            live.texture = view;
            live.raycastTarget = false;
            Ui.Place(live.rectTransform, 30, 80, 640, 360);

            status = Ui.Text(root, "", 24, TextAnchor.UpperLeft);
            Ui.Place(status.rectTransform, 700, 80, 550, 380);
            status.fontSize = 20;

            start = Place(Ui.Button(root, "Start therapy", new Color(0.13f, 0.50f, 0.25f), () => session.Start(Actor.Therapist)), 30);
            pause = Place(Ui.Button(root, "Pause", new Color(0.55f, 0.40f, 0.05f), () => session.Pause(Actor.Therapist)), 270);
            resume = Place(Ui.Button(root, "Resume", new Color(0.13f, 0.38f, 0.55f), () => session.Resume(Actor.Therapist)), 510);
            stop = Place(Ui.Button(root, "STOP (Esc)", new Color(0.70f, 0.12f, 0.12f), () => session.Stop(Actor.Therapist)), 750);
            reset = Place(Ui.Button(root, "New session", new Color(0.30f, 0.32f, 0.36f), () => session.Reset(Actor.Therapist)), 990);

            if (modules != null) BuildModuleButtons(root);
        }

        void BuildModuleButtons(Transform root)
        {
            Ui.Place(Ui.Text(root, "Module", 24, TextAnchor.UpperLeft).rectTransform, 30, 572, 300, 30);
            float width = Mathf.Min(240, 1220f / Mathf.Max(1, modules.Modules.Count));
            for (int i = 0; i < modules.Modules.Count; i++)
            {
                var module = modules.Modules[i];
                var button = Ui.Button(root, module.title, Color.white, () =>
                {
                    if (session.CanChooseModule) modules.Select(module);
                });
                button.GetComponentInChildren<Text>().fontSize = 18;
                Ui.Place((RectTransform)button.transform, 30 + i * width, 608, width - 10, 70);
                moduleButtons[module] = button;
            }
        }

        // The therapist screen listens to the PC mouse and nothing else. The default UI actions
        // include XR controllers, which would let a patient's trigger click these buttons.
        static void UseMouseOnly(InputSystemUIInputModule module)
        {
            module.UnassignActions();
            var actions = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = actions.AddActionMap("Therapist");
            var point = map.AddAction("Point", InputActionType.PassThrough, "<Mouse>/position");
            var click = map.AddAction("Click", InputActionType.PassThrough, "<Mouse>/leftButton");
            module.actionsAsset = actions;
            module.point = InputActionReference.Create(point);
            module.leftClick = InputActionReference.Create(click);
            actions.Enable();
        }

        static Button Place(Button button, float x)
        {
            Ui.Place((RectTransform)button.transform, x, 470, 220, 80);
            return button;
        }

        Camera NewDesktopCamera(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var camera = go.AddComponent<Camera>();
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
            return camera;
        }

        public void Refresh(string details)
        {
            start.interactable = session.CanStart;
            pause.interactable = session.CanPause;
            resume.interactable = session.CanResume;
            stop.interactable = session.CanStop;
            reset.interactable = session.CanReset;
            status.text = details;
            foreach (var pair in moduleButtons)
            {
                pair.Value.interactable = session.CanChooseModule;
                pair.Value.image.color = modules.Selected == pair.Key ? new Color(0.13f, 0.45f, 0.65f) : new Color(0.30f, 0.32f, 0.36f);
            }
        }

        void LateUpdate()
        {
            // Render the live view at a reduced rate to leave GPU time for the headset.
            bool due = Time.unscaledTime >= nextSpectatorFrame;
            if (due) nextSpectatorFrame = Time.unscaledTime + SpectatorInterval;
            spectator.enabled = due;
            spectator.transform.SetPositionAndRotation(head.position, head.rotation);
        }

        void OnDestroy()
        {
            if (view != null) view.Release();
        }
    }
}

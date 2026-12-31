using PhysioVR.Contracts;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    /// <summary>
    /// The PC monitor. Left: live view, status and the session buttons, always visible.
    /// Right: tabs for the patient, exercise, calibration, ratings and records.
    /// </summary>
    public sealed class TherapistScreen : MonoBehaviour
    {
        const float SpectatorInterval = 1f / 30f;

        SessionControl session;
        Transform head, root;
        Camera spectator;
        RenderTexture view;
        Button start, pause, resume, stop, reset, confirm;
        Text status, startLabel, confirmLabel;
        float nextSpectatorFrame;

        Station station;
        Panel[] panels;
        Button[] tabs;
        int current, revision = -1;
        SessionState lastState;

        public static TherapistScreen Create(SessionControl session, Camera head)
        {
            var screen = new GameObject("TherapistScreen").AddComponent<TherapistScreen>();
            screen.session = session;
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
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            root = canvas.transform;

            Ui.Label(root, 20, 12, 1200, 30, "PhysioVR: therapist screen (prototype, not a medical device)", 22);

            var live = Ui.Area("LiveView", root, 20, 46, 480, 270).gameObject.AddComponent<RawImage>();
            live.texture = view;
            live.raycastTarget = false;

            status = Ui.Label(root, 20, 320, 480, 226, "", 15);
            status.verticalOverflow = VerticalWrapMode.Overflow; // a warning must never be cut off

            start = Ui.Button(root, 20, 548, 235, 70, "Start therapy", Ui.Green, () => session.Start(Actor.Therapist), 22);
            startLabel = start.GetComponentInChildren<Text>();
            // In the Start button's place: Start can never be used while an exercise runs.
            confirm = Ui.Button(root, 20, 548, 235, 70, "Confirm", Ui.Blue,
                () => (station?.Runner.Module as ITherapistConfirms)?.Confirm(), 17);
            confirmLabel = confirm.GetComponentInChildren<Text>();
            confirm.gameObject.SetActive(false);
            pause = Ui.Button(root, 265, 548, 112, 70, "Pause", Ui.Amber, () => session.Pause(Actor.Therapist), 20);
            resume = Ui.Button(root, 388, 548, 112, 70, "Resume", Ui.Blue, () => session.Resume(Actor.Therapist), 20);
            stop = Ui.Button(root, 20, 628, 345, 80, "STOP (Esc)", Ui.Red, () => session.Stop(Actor.Therapist), 28);
            reset = Ui.Button(root, 375, 628, 125, 80, "New session", Ui.Grey, () => session.Reset(Actor.Therapist), 18);
        }

        internal void Attach(Station attached)
        {
            station = attached;
            panels = new Panel[]
            {
                new PatientPanel(), new ExercisePanel(), new CalibratePanel(), new RatingsPanel(), new RecordsPanel(),
            };
            tabs = new Button[panels.Length];
            for (int i = 0; i < panels.Length; i++)
            {
                int index = i;
                tabs[i] = Ui.Button(root, 520 + i * 149, 46, 144, 40, panels[i].Title, Ui.Grey, () => ShowTab(index));
                panels[i].Station = station;
                panels[i].Root = Ui.Area(panels[i].Title + "Panel", root, 520, 96, 740, 612);
                panels[i].Build();
            }
            ShowTab(0);
        }

        public void ShowTab(string title)
        {
            for (int i = 0; panels != null && i < panels.Length; i++)
                if (string.Equals(panels[i].Title, title, System.StringComparison.OrdinalIgnoreCase)) ShowTab(i);
        }

        void ShowTab(int index)
        {
            // A capture left running would record the next exercise as a "comfortable range".
            if (!(panels[index] is CalibratePanel)) station.Neck.Cancel();
            current = index;
            for (int i = 0; i < panels.Length; i++)
            {
                panels[i].Root.gameObject.SetActive(i == index);
                tabs[i].image.color = i == index ? Ui.Blue : Ui.Grey;
            }
            panels[index].Redraw();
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

        Camera NewDesktopCamera(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var camera = go.AddComponent<Camera>();
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
            return camera;
        }

        /// <param name="details">New status text, or null to keep the old one.</param>
        /// <param name="blocked">Why a session cannot be started now, or null.</param>
        public void Refresh(string details, string blocked)
        {
            start.interactable = session.CanStart;
            // Grey with the reason on it: a dimmed green button still looks like it should work.
            start.image.color = blocked == null ? Ui.Green : Ui.Grey;
            startLabel.text = blocked == null ? "Start therapy" : "Cannot start yet\n" + blocked;
            startLabel.fontSize = blocked == null ? 22 : 14;
            pause.interactable = session.CanPause;
            resume.interactable = session.CanResume;
            stop.interactable = session.CanStop;
            reset.interactable = session.CanReset;
            if (details != null) status.text = details;
            if (station == null) return;

            var runner = station.Runner;
            var asks = session.State == SessionState.Running && !runner.CountingDown ? runner.Module as ITherapistConfirms : null;
            string question = asks?.ConfirmLabel;
            confirm.gameObject.SetActive(question != null);
            start.gameObject.SetActive(question == null);
            if (question != null) confirmLabel.text = question;

            // Jump to the ratings when a session ends, so the after-session rating is not forgotten.
            if (session.State != lastState && session.State == SessionState.Stopped) ShowTab(3);
            bool changed = station.Clinic.Revision != revision || session.State != lastState;
            lastState = session.State;
            revision = station.Clinic.Revision;
            if (changed) panels[current].Redraw();
            else if (details != null) panels[current].Tick();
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

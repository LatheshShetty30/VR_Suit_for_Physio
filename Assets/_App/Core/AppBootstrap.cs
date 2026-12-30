using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;

namespace PhysioVR.Core
{
    public sealed class AppBootstrap : MonoBehaviour
    {
        // NEEDS CLINICIAN REVIEW: how long the patient holds the button to stop.
        [SerializeField] float patientStopHoldSeconds = 1f;

        readonly SessionControl session = new SessionControl();
        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        PatientRig rig;
        TherapistScreen screen;
        ModuleHost modules;
        InputAction patientStop;
        HoldToConfirm patientHold;
        float smoothedFrameTime;
        bool presenceReported;

        void Start()
        {
            Application.runInBackground = true;
            // Caps the desktop-only case; the XR runtime paces frames when a headset is running.
            Application.targetFrameRate = 90;
            rig = PatientRig.Create();
            modules = gameObject.AddComponent<ModuleHost>();
            screen = TherapistScreen.Create(session, rig.Head, modules);
            patientHold = new HoldToConfirm(patientStopHoldSeconds);

            patientStop = new InputAction("PatientStop", InputActionType.Button);
            patientStop.AddBinding("<XRController>{LeftHand}/secondaryButton");
            patientStop.AddBinding("<XRController>{RightHand}/secondaryButton");
            patientStop.Enable();

            var screenshot = Argument("-screenshot");
            if (screenshot != null) StartCoroutine(CaptureAndQuit(screenshot));
            if (float.TryParse(Argument("-vrcheck"), out float seconds)) StartCoroutine(VrCheck(seconds));
        }

        void Update()
        {
            XRSettings.gameViewRenderMode = GameViewRenderMode.None;
            session.SetTracking(HeadsetReady());
            session.SetPatientStop(ControllerReady(XRNode.LeftHand) || ControllerReady(XRNode.RightHand));

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) session.Stop(Actor.Therapist);
            if (patientHold.Update(session.CanStop && patientStop.IsPressed(), Time.unscaledDeltaTime)) session.Stop(Actor.Patient);
            session.Tick(Time.unscaledDeltaTime);
            // While the headset sleeps, nothing paces the loop (targetFrameRate is ignored in XR).
            // No headset runs above 200 Hz, so a frame this short means it can safely wait.
            if (Time.unscaledDeltaTime < 0.005f) System.Threading.Thread.Sleep(8);
            session.SetModuleReady(modules.Ready);
            var head = rig.Head.transform;
            modules.Follow(session.State, new Pose(head.position, head.rotation));

            smoothedFrameTime = Mathf.Lerp(smoothedFrameTime, Time.unscaledDeltaTime, 0.05f);
            rig.Show(PatientMessage(), session.State == SessionState.Running);
            screen.Refresh(Details());
        }

        bool HeadsetReady()
        {
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!head.isValid) return false;
            presenceReported = head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.userPresence, out bool worn);
            head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trackingState, out InputTrackingState tracking);
            return Readiness.HeadsetReady(true, OpenXRUtility.IsSessionFocused, presenceReported ? worn : (bool?)null, tracking);
        }

        static bool ControllerReady(XRNode hand)
        {
            var controller = InputDevices.GetDeviceAtXRNode(hand);
            return controller.isValid &&
                   controller.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && tracked;
        }

        string PatientMessage()
        {
            switch (session.State)
            {
                case SessionState.Running: return "Session running\nHold B or Y to stop";
                case SessionState.Paused: return "Paused\nPlease wait for your therapist\nHold B or Y to stop";
                case SessionState.Stopped: return "Session stopped";
                default: return "Please wait\nYour therapist will start the session";
            }
        }

        string Details()
        {
            SubsystemManager.GetSubsystems(displays);
            bool xr = displays.Count > 0 && displays[0].running;
            float fps = smoothedFrameTime > 0 ? 1f / smoothedFrameTime : 0;
            if (!xr || !displays[0].TryGetDisplayRefreshRate(out float refresh)) refresh = 0;
            var time = TimeSpan.FromSeconds(session.ActiveSeconds);
            string warnings = "";
            if (!Application.isFocused) warnings += "\nWINDOW NOT FOCUSED: click here before using Esc";
            if (session.TrackingOk && !presenceReported) warnings += "\nNo presence sensor: check the headset is worn";
            var module = modules.Selected;
            string chosen = module == null ? "none, choose one below" : module.title;
            string note = module == null ? "" : "\n" + module.therapistNote;
            return $"Module: {chosen}{note}\n\nState: {session.State}\n{session.LastEvent}\n\n" +
                   $"Active time: {(int)time.TotalMinutes:00}:{time.Seconds:00}\n\n" +
                   $"VR display: {(xr ? "running" : "not running")}\n" +
                   $"Headset: {(session.TrackingOk ? "ready" : "NOT READY, start is disabled")}\n" +
                   $"Patient stop: {(session.PatientStopOk ? "controller ready" : "NO CONTROLLER, start is disabled")}\n" +
                   $"Frame rate: {fps:0} fps" + (refresh > 0 ? $" (headset {refresh:0} Hz)" : "") + warnings;
        }

        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        // Developer check with a headset: -vrcheck <seconds> [-module <id>] logs once a second, then quits.
        IEnumerator VrCheck(float seconds)
        {
            var wanted = Argument("-module");
            foreach (var module in modules.Modules)
                if (module.id == wanted) modules.Select(module);

            for (int second = 1; second <= seconds; second++)
            {
                yield return new WaitForSecondsRealtime(1);
                SubsystemManager.GetSubsystems(displays);
                bool xr = displays.Count > 0 && displays[0].running;
                if (!xr || !displays[0].TryGetDisplayRefreshRate(out float hz)) hz = 0;
                var head = rig.Head.transform;
                Debug.Log($"VRCHECK t={second} xr={xr} hz={hz:0} fps={1f / smoothedFrameTime:0} " +
                          $"headsetReady={session.TrackingOk} focused={OpenXRUtility.IsSessionFocused} presenceSensor={presenceReported} " +
                          $"left={ControllerReady(XRNode.LeftHand)} right={ControllerReady(XRNode.RightHand)} " +
                          $"devices=[{string.Join(", ", UnityEngine.InputSystem.InputSystem.devices.Select(d => d.layout))}] " +
                          $"eyeHeight={head.position.y:0.00} yaw={head.eulerAngles.y:0} state={session.State} canStart={session.CanStart}");
            }
            Application.Quit();
        }

        // Developer check of the desktop screen: -screenshot <file.png> [-module <id>]
        IEnumerator CaptureAndQuit(string path)
        {
            yield return new WaitForSecondsRealtime(3);
            var wanted = Argument("-module");
            foreach (var module in modules.Modules)
                if (module.id == wanted) modules.Select(module);
            yield return new WaitForSecondsRealtime(2);
            // Never shift the camera of someone wearing a headset.
            if (wanted != null && !XRSettings.isDeviceActive)
            {
                // Layout preview with no headset: a typical seated eye height, for the picture only.
                var head = rig.Head.transform;
                head.parent.localPosition = new Vector3(0, 1.2f, 0); // the pose driver owns the head itself
                foreach (var root in UnityEngine.SceneManagement.SceneManager.GetSceneByName(modules.Selected.sceneName).GetRootGameObjects())
                    root.GetComponent<PhysioVR.Contracts.IModule>()?.Begin(new Pose(head.position, head.rotation));
                yield return new WaitForSecondsRealtime(1);
            }
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(2);
            Application.Quit();
        }
    }
}

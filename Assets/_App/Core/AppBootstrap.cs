using System;
using System.Collections;
using System.Collections.Generic;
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
            screen = TherapistScreen.Create(session, rig.Head);
            patientHold = new HoldToConfirm(patientStopHoldSeconds);

            patientStop = new InputAction("PatientStop", InputActionType.Button);
            patientStop.AddBinding("<XRController>{LeftHand}/secondaryButton");
            patientStop.AddBinding("<XRController>{RightHand}/secondaryButton");
            patientStop.Enable();

            var screenshot = Argument("-screenshot");
            if (screenshot != null) StartCoroutine(CaptureAndQuit(screenshot));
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

            smoothedFrameTime = Mathf.Lerp(smoothedFrameTime, Time.unscaledDeltaTime, 0.05f);
            rig.Show(PatientMessage());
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
            return $"State: {session.State}\n{session.LastEvent}\n\n" +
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

        // Developer check of the desktop screen: -screenshot <file.png>
        IEnumerator CaptureAndQuit(string path)
        {
            yield return new WaitForSecondsRealtime(5);
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(2);
            Application.Quit();
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PhysioVR.Contracts;
using PhysioVR.Storage;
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
        const float StatusInterval = 0.25f;

        readonly SessionControl session = new SessionControl();
        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
        Station station;
        PatientRig rig;
        TherapistScreen screen;
        Sounds sounds;
        int neckCount = -1;
        InputAction patientStop;
        HoldToConfirm patientHold;
        float smoothedFrameTime, nextStatus;
        bool presenceReported, shownReady, shownCountdown, recentred;
        SessionState shownState;
        string promptShown, promptMessage;

        void Start()
        {
            Application.runInBackground = true;
            // Caps the desktop-only case; the XR runtime paces frames when a headset is running.
            Application.targetFrameRate = 90;

            // In a build dataPath is <app>/PhysioVR_Data, so its parent is the install folder.
            var dataRoot = Argument("-data") ?? DataRoot.Resolve(Path.GetDirectoryName(Application.dataPath));
            var clinic = new Clinic(dataRoot);
            rig = PatientRig.Create();
            station = new Station
            {
                Session = session,
                Clinic = clinic,
                Modules = gameObject.AddComponent<ModuleHost>(),
                Runner = new SessionRunner(session, clinic.Store),
            };
            sounds = new Sounds(rig.Head.gameObject);
            station.Sound = station.Runner.Sound = sounds.Play;
            screen = TherapistScreen.Create(session, rig.Head);
            screen.Attach(station);
            patientHold = new HoldToConfirm(patientStopHoldSeconds);

            patientStop = new InputAction("PatientStop", InputActionType.Button);
            patientStop.AddBinding("<XRController>{LeftHand}/secondaryButton");
            patientStop.AddBinding("<XRController>{RightHand}/secondaryButton");
            patientStop.Enable();

            SubsystemManager.GetSubsystems(inputs);
            foreach (var input in inputs) input.trackingOriginUpdated += OnRecentred;

            var screenshot = Argument("-screenshot");
            if (screenshot != null) StartCoroutine(CaptureAndQuit(screenshot));
            else if (Demo) SetUpDemoPatient();
            if (float.TryParse(Argument("-vrcheck"), out float seconds)) StartCoroutine(VrCheck(seconds));
        }

        void Update()
        {
            XRSettings.gameViewRenderMode = GameViewRenderMode.None;
            var clinic = station.Clinic;
            var modules = station.Modules;

            session.SetTracking(HeadsetReady());
            session.SetPatientStop(ControllerReady(XRNode.LeftHand) || ControllerReady(XRNode.RightHand));
            if (modules.Ready && clinic.ModuleId != modules.Selected.id)
                clinic.UseModule(modules.Selected.id, modules.Module.Parameters);
            var missing = clinic.Missing(modules.Ready);
            session.SetSetupComplete(missing == null);

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) session.Stop(Actor.Therapist);
            if (patientHold.Update(session.CanStop && patientStop.IsPressed(), Time.unscaledDeltaTime)) session.Stop(Actor.Patient);
            session.Tick(Time.unscaledDeltaTime);
            // While the headset sleeps, nothing paces the loop (targetFrameRate is ignored in XR).
            // No headset runs above 200 Hz, so a frame this short means it can safely wait.
            if (Time.unscaledDeltaTime < 0.005f) System.Threading.Thread.Sleep(8);

            station.Frame = Devices.Read(rig.Head.transform, rig.TrackingSpace);
            // A capture belongs to one patient and never runs on into an exercise.
            if (station.Neck.Active && (session.InSession || station.Neck.PatientId != clinic.Patient?.Id)) station.Neck.Cancel();
            if (station.Neck.Active && session.TrackingOk) station.Neck.Add(station.Frame.Head, station.Frame.DeltaTime);
            sounds.Volume = (float)clinic.Limits.SoundPercent / 100;
            NeckCaptureSounds();
            station.Runner.Frame(station.Frame, Plan);
            if (recentred)
            {
                recentred = false;
                station.Neck.Cancel(); // its straight-ahead no longer matches
                station.Runner.Recentred();
            }

            // A new session needs new before-session ratings.
            if (session.State == SessionState.Waiting && shownState == SessionState.Stopped)
                clinic.PainBefore = clinic.DizzinessBefore = null;
            UpdatePatientPanel();

            smoothedFrameTime = Mathf.Lerp(smoothedFrameTime, Time.unscaledDeltaTime, 0.05f);
            string status = null;
            if (Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + StatusInterval;
                status = Status(Blocked(missing));
            }
            screen.Refresh(status, Blocked(missing));
        }

        // The same countdown ticks as before a session.
        void NeckCaptureSounds()
        {
            var neck = station.Neck;
            int left = !neck.Active ? -1 : neck.CountingDown ? (int)Math.Ceiling(neck.CountdownLeft) : 0;
            if (left != neckCount && left >= 0) sounds.Play(left > 0 ? Cue.Tick : Cue.Go);
            neckCount = left;
        }

        void OnApplicationQuit() => station?.Runner.Close();

        void OnRecentred(XRInputSubsystem subsystem) => recentred = true;

        void OnDestroy()
        {
            foreach (var input in inputs) input.trackingOriginUpdated -= OnRecentred;
        }

        SessionPlan Plan()
        {
            var clinic = station.Clinic;
            var modules = station.Modules;
            if (clinic.Patient == null || !modules.Ready) return null;
            var definition = modules.Selected;
            return new SessionPlan
            {
                Patient = clinic.Patient,
                Module = modules.Module,
                ModuleId = definition.id,
                ModuleVersion = definition.version,
                ModuleTitle = definition.title,
                AppVersion = Application.version,
                Context = new ModuleContext
                {
                    Calibration = clinic.CalibrationCopy(),
                    AffectedSide = clinic.Patient.AffectedSide,
                    Parameters = clinic.AllParameters(),
                },
                Limits = clinic.Limits,
                PainBefore = clinic.PainBefore,
                DizzinessBefore = clinic.DizzinessBefore,
            };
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

        void UpdatePatientPanel()
        {
            // Placed when the headset is put on and when the state changes. While waiting or counting
            // down it is also brought back if the patient faces well away, so they are not led to start
            // the exercise turned to one side. During the exercise it never moves.
            bool ready = session.TrackingOk;
            bool countdown = station.Runner.CountingDown;
            bool exercising = session.State == SessionState.Running && !countdown;
            var head = station.Frame.Head;
            // While a neck range is measured the patient is meant to look away: the panel must stay.
            bool measuring = station.Neck.Active && !station.Neck.CountingDown;
            if (session.State != shownState || countdown != shownCountdown || (ready && !shownReady) ||
                (ready && !measuring && (countdown || session.State == SessionState.Waiting) && rig.FacingAway(head, 45)))
                rig.PlacePanel(head, exercising);
            shownState = session.State;
            shownReady = ready;
            shownCountdown = countdown;
            rig.Show(PatientMessage());
        }

        string PatientMessage()
        {
            var runner = station.Runner;
            var neck = station.Neck;
            if (neck.Active && !session.InSession)
                return neck.CountingDown
                    ? $"Sit tall, face forward and look straight ahead\nStarting in {Math.Ceiling(neck.CountdownLeft):0}"
                    : "Turn and look only as far as is comfortable";
            switch (session.State)
            {
                case SessionState.Running:
                    if (runner.CountingDown)
                        return "Sit tall, face forward and look straight ahead\nRest your hands\n" +
                               $"Starting in {Math.Ceiling(runner.CountdownLeft):0}";
                    if (runner.OutOfBounds) return "Please move back to your seat";
                    var prompt = runner.Module?.PatientPrompt ?? "";
                    if (prompt != promptShown)
                    {
                        promptShown = prompt;
                        promptMessage = (prompt.Length == 0 ? "" : prompt + "\n") + "Hold B or Y to stop";
                    }
                    return promptMessage ?? "Hold B or Y to stop";
                case SessionState.Paused:
                    if (!session.TrackingOk) return "Headset tracking lost\nPlease wait for your therapist";
                    if (!session.PatientStopOk) return "Paused\nPlease pick up a controller";
                    if (runner.OutOfBounds) return "Paused\nPlease sit back down\nHold B or Y to stop";
                    return "Paused\nPlease wait for your therapist\nHold B or Y to stop";
                case SessionState.Stopped: return "Session finished";
                default: return "Please wait\nYour therapist will start the session";
            }
        }

        // Why Start is greyed out, in the words shown on the button and in the status; null if it is not.
        string Blocked(string missing)
        {
            if (session.State == SessionState.Stopped) return "Press New session first";
            if (session.State != SessionState.Waiting) return null;
            if (missing != null) return missing;
            if (!session.TrackingOk) return "Headset not ready: is it being worn?";
            return session.PatientStopOk ? null : "Pick up a controller, so the patient can stop";
        }

        string Status(string blocked)
        {
            SubsystemManager.GetSubsystems(displays);
            bool xr = displays.Count > 0 && displays[0].running;
            float fps = smoothedFrameTime > 0 ? 1f / smoothedFrameTime : 0;
            if (!xr || !displays[0].TryGetDisplayRefreshRate(out float refresh)) refresh = 0;
            var runner = station.Runner;
            var clinic = station.Clinic;
            var time = TimeSpan.FromSeconds(session.State == SessionState.Waiting ? 0 : runner.ExerciseSeconds);

            string next = session.State != SessionState.Waiting ? session.LastEvent
                : blocked != null ? "To start: " + blocked : "Ready to start";
            if (runner.CountingDown && session.State == SessionState.Running)
                next = $"Get ready: starting in {Math.Ceiling(runner.CountdownLeft):0}";

            string warnings = "";
            if (runner.OutOfBounds) warnings += "\nPATIENT IS OUTSIDE THE SEATED BOUNDARY";
            if (runner.Error != null) warnings += "\n" + runner.Error;
            if (clinic.Warning != null) warnings += "\n" + clinic.Warning;
            if (clinic.TooYoung) warnings += $"\nPATIENT IS UNDER {Clinic.MinimumAge}: NO HEADSET";
            if (session.State == SessionState.Waiting &&
                Math.Max(clinic.PainBefore ?? 0, clinic.DizzinessBefore ?? 0) >= clinic.Limits.StopRating)
                warnings += "\nRATING IS ALREADY AT THE STOP LIMIT";
            double calibratedEyes = clinic.Calibration.EyeHeightM;
            double eyesNow = station.Frame.Head.position.y;
            if (session.State == SessionState.Waiting && session.TrackingOk && calibratedEyes > 0 &&
                Math.Abs(eyesNow - calibratedEyes) > 0.08)
                warnings += $"\nEye height {eyesNow:0.00} m, calibrated {calibratedEyes:0.00} m: recapture eye and reach height?";
            if (!Application.isFocused) warnings += "\nWINDOW NOT FOCUSED: click here before using Esc";
            if (session.TrackingOk && !presenceReported) warnings += "\nNo presence sensor: check the headset is worn";

            var patient = clinic.Patient;
            var shown = session.InSession && !runner.CountingDown ? runner.Module?.PatientPrompt : null;
            // Warnings come first, so a long list never pushes one behind the buttons.
            return $"{next}{warnings}\n" +
                   $"State: {session.State}    Time: {(int)time.TotalMinutes:00}:{time.Seconds:00}\n" +
                   $"Patient: {patient?.Name ?? "none"}" +
                   (patient == null ? "" : $"  ({patient.AffectedSide.ToString().ToUpperInvariant()} side affected)") + "\n" +
                   $"Exercise: {station.Modules.Selected?.title ?? "none"}\n" +
                   $"Headset: {(session.TrackingOk ? "ready" : "NOT READY")}    VR display: {(xr ? "running" : "not running")}\n" +
                   $"Controllers: left {(station.Frame.Left.Tracked ? "ok" : "--")}, right {(station.Frame.Right.Tracked ? "ok" : "--")}    " +
                   $"Patient stop: {(session.PatientStopOk ? "ready" : "NONE")}\n" +
                   $"Frame rate: {fps:0} fps" + (refresh > 0 ? $" (headset {refresh:0} Hz)" : "") +
                   (string.IsNullOrEmpty(shown) ? "" : "\nPatient sees: " + shown.Replace('\n', ' '));
        }

        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        // Made-up patient, only ever in the folder given with -data. For screenshots and recordings.
        static bool Demo => Environment.GetCommandLineArgs().Contains("-demo") && Argument("-data") != null;

        void SetUpDemoPatient()
        {
            var clinic = station.Clinic;
            if (clinic.Unlock("demo-passphrase", "demo-passphrase") != null) return; // not a demo folder
            var form = new PatientForm
            {
                Name = "Demo Person", DateOfBirth = "1980-01-01", Height = "170", Weight = "70", AffectedSide = Side.Left,
            };
            var existing = clinic.Registry.All.FirstOrDefault();
            if (existing != null) clinic.Select(existing);
            else clinic.SavePatient(form, null, false);
            clinic.PainBefore = clinic.DizzinessBefore = 0;
        }

        void SelectFromCommandLine()
        {
            var wanted = Argument("-module");
            foreach (var module in station.Modules.Modules)
                if (module.id == wanted) station.Modules.Select(module);
        }

        // Developer check with a headset: -vrcheck <seconds> [-module <id>] logs once a second, then quits.
        IEnumerator VrCheck(float seconds)
        {
            SelectFromCommandLine();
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
                          $"devices=[{string.Join(", ", InputSystem.devices.Select(d => d.layout))}] " +
                          $"eyeHeight={head.position.y:0.00} yaw={head.eulerAngles.y:0} state={session.State} canStart={session.CanStart} " +
                          $"module={station.Modules.Selected?.id} event=\"{session.LastEvent}\"");
            }
            Application.Quit();
        }

        // Developer check of the desktop screen, without a headset:
        // -screenshot <file.png> [-data <folder> -demo] [-module <id>] [-tab <name>]
        IEnumerator CaptureAndQuit(string path)
        {
            yield return new WaitForSecondsRealtime(2);
            var clinic = station.Clinic;
            if (Demo) SetUpDemoPatient();
            SelectFromCommandLine();
            yield return new WaitForSecondsRealtime(2);
            if (Argument("-tab") != null) screen.ShowTab(Argument("-tab"));

            // Never shift the camera of someone wearing a headset.
            var shown = station.Modules.Module;
            if (Argument("-module") != null && shown != null && !XRSettings.isDeviceActive)
            {
                // Layout preview: a typical seated eye height, for the picture only.
                var head = rig.Head.transform;
                head.parent.localPosition = new Vector3(0, 1.2f, 0); // the pose driver owns the head itself
                var eyes = new Pose(head.position, head.rotation);
                shown.Begin(new ModuleContext { Eyes = eyes, Parameters = clinic.AllParameters() });
                for (int i = 0; i < 5; i++)
                {
                    shown.Tick(new FrameInput { Head = eyes, DeltaTime = 1.0 / 72, Time = i / 72.0 });
                    yield return null;
                }
            }
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(2);
            Application.Quit();
        }
    }
}

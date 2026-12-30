# PCVR physiotherapy app: approved plan

Goal: one Windows installer containing all five modules. See README.md for the current state.

## Where the docs disagree with the brief
- **Hand tracking:** Meta supports it over Link only in the Unity Editor, not in a built .exe. Forum users report that "Developer runtime features" makes it work, which is unofficial. Plan: controllers only; try hand tracking later as an experiment.
- **One installer:** it can install our app, but not Meta Horizon Link, the Meta account or the headset setup. Each clinic PC needs those first.
- **Patient details:** a later decision (name, DOB, height, weight) replaces "no names, pseudonymous IDs only". Local storage with no cloud upload stays.
- **Children:** Meta sets a minimum age of 10. The app will block VR sessions below that, using the DOB.
- **Clinic use:** Meta's commercial terms apply. Please read them before using this with patients.
- **Research:** identifiable health data generally needs written consent, ethics committee approval and compliance with local data law. The app records consent but cannot provide any of these.

## Packages (versions bundled with Unity 6000.7.0f1)
- URP 17.7.0, Input System 6.7.0, XR Plugin Management 6.0.0, OpenXR 1.19.0
- XR Interaction Toolkit 3.7.0 (includes the simulator), Test Framework 1.9.0, Newtonsoft JSON 3.2.2
- XR Hands 1.10.0 only for the later experiment; Meta OpenXR is left out
- Windows 64-bit, DX12, Mono backend (IL2CPP is not installed); Inno Setup for the installer (to be installed)

## Folders and scenes
- `Assets/_App/`: `Contracts`, `Core`, `TherapistUI`, `Maths` (plain C#), `Modules/<Name>`, `Tests`
- `Installer/`, `docs/`, `CLAUDE.md`, and a git repository
- A `Boot` scene stays loaded (XR rig, therapist screen, safety, storage). Each module is one scene loaded on top.

## Module interface
- `ModuleDefinition` asset: ID, version, title, scene, editable parameters with limits, metric names
- `IModule`: `Configure`, `Begin`, `Pause`, `Resume`, `Stop`, `Result`, plus a live-metrics event
- The core finds definitions automatically and the build script adds their scenes, so a sixth module needs no core change.

## Data
- Default folder: `C:\ProgramData\PhysioVR\Data`, changeable at install, never deleted by uninstall
- `identity/`: name, DOB, consent, random patient ID; encrypted, opened with a therapist passphrase (if lost, names are unrecoverable)
- `sessions/<patient ID>/<date-time>/`: `session.json` (module, parameters, height, weight, pain and dizziness before and after, results) and `motion.csv`
- Returning patients are found by name and DOB; the therapist confirms the match, since two people can share both.
- Exports: clinical CSV and one-page report; research CSV for consented patients only, without name or DOB (age in years instead)
- Height and weight are saved per session, so changes over time are kept. Add a backup button.

## Session control
- Only the therapist starts or resumes a session, from the PC. The headset shows a waiting screen until then.
- The patient can stop at any time but cannot start or restart.

## Safety
- Stop on screen, keyboard and held controller button; tracking loss pauses the session
- Seated boundary: our own warning when the head leaves a set radius around the calibrated position
- No artificial camera motion. Clinical values are editable placeholders marked "NEEDS CLINICIAN REVIEW".

## Measurements and main error sources
- Neck: head angle relative to the calibrated neutral. Trunk movement and headset slip add error.
- Smoothness: jerk computed from recorded positions and rotations; tracking noise inflates it, so the filter is fixed and logged.
- Reach: shoulder position is estimated, not tracked, so the angle is approximate and trunk lean distorts it.
- Balance: head sway as a proxy, not centre of pressure; reaction time includes display and input delay.
- Mirror: healthy controller reflected across the calibrated midline; reps counted with two thresholds to ignore jitter.
- Gaze: head speed and symptom rating only; no eye measurement.

## Phases (stop after each with a headset checklist)
- 0: project setup, then prove a built .exe runs over Link with a separate desktop therapist screen
- 1: core, storage, a dummy module, and a first installer so packaging problems show early
- 2 to 6: modules 1 to 5, one at a time
- 7: final installer, clean-PC install test, therapist guide

## Test plan
- Unit tests: angles, sway, smoothness, reps, scoring, age, export without identifiers
- Play mode tests with the XR Interaction Simulator; headset checks for comfort, frame rate and tracking
- Every report separates tested, untested and assumed.

Sources: [Meta hand tracking](https://developers.meta.com/horizon/documentation/unity/unity-handtracking-overview/), [Unity Link setup](https://docs.unity3d.com/Packages/com.unity.xr.meta-openxr@2.7/manual/get-started/link.html), [OpenXR 1.19](https://docs.unity3d.com/Packages/com.unity.xr.openxr@1.19/manual/index.html), [Unity 6.7 LTS](https://discussions.unity.com/t/unity-6-7-lts-is-now-available/1743329), [Meta safety centre](https://www.meta.com/in/quest/safety-center/), [Meta terms](https://www.meta.com/legal/supplemental-terms-of-service/)

# PhysioVR

A Windows PCVR physiotherapy prototype (Unity, OpenXR, Meta Quest over Link), used under the supervision of a physiotherapist.

**This is a prototype, not a certified medical device.** It makes no treatment or diagnostic claims. Every default value is a placeholder that needs clinician review.

## What it does
- Therapist screen on the PC: only the therapist starts or resumes a session; the patient can stop at any time.
- Five exercises: neck mobility, shoulder and arm reach, seated balance, virtual mirror, gaze stabilisation.
- Patient records stored on the local PC only, with names and dates of birth encrypted.
- Per-patient calibration, pain and dizziness ratings, session history, one-page report, CSV exports and backup.

## Current state
The first headset check (therapist screen and session control, on a Quest 3S) passed. **The five exercises, calibration and records have not yet been tried on a headset**: see the [headset checklist](docs/headset-checklist.md).

## Documentation
[Install](docs/install.md), [therapist guide](docs/therapist-guide.md), [data storage](docs/data.md), [what each exercise measures](docs/measurements), [plan](docs/plan.md).

## Requirements
- Windows 10 or 11, a VR-capable GPU
- Meta Quest headset, Link, and the Meta Horizon Link app set as the OpenXR runtime
- To build from source: Unity 6000.7.0f1, and Inno Setup 6 for the installer

## Build
Open the project in Unity, then run **PhysioVR > 1. Configure project** and **PhysioVR > 2. Build Windows app**. Restart the Editor if it asks about the input system. For the installer, run `Installer\build.ps1`.

## Patient data
The app stores data only on the local PC. Never add patient data to this repository.

## License
[MIT](LICENSE). Unity and its packages have their own licenses and are not covered by it.

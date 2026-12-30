# PhysioVR

A Windows PCVR physiotherapy prototype (Unity, OpenXR, Meta Quest over Link), used under the supervision of a physiotherapist.

**This is a prototype, not a certified medical device.** It makes no treatment or diagnostic claims.

## Planned modules
Neck mobility, shoulder and arm reach, balance, virtual mirror therapy, gaze stabilisation. See [the plan](docs/plan.md).

## Current state
Phase 0: project setup, therapist screen and therapist-controlled session start. No modules yet. Not yet confirmed on a headset.

## Requirements
- Windows 10 or 11, a VR-capable GPU
- Meta Quest headset, Link, and the Meta Horizon Link app set as the OpenXR runtime
- Unity 6000.7.0f1 to build from source

## Build
Open the project in Unity, then run **PhysioVR > 1. Configure project** and **PhysioVR > 2. Build Windows app**. Restart the Editor if it asks about the input system.

## Patient data
The app will store data only on the local PC. Never add patient data to this repository.

## License
[MIT](LICENSE). Unity and its packages have their own licenses and are not covered by it.

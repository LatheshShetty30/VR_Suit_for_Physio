# PhysioVR

PCVR physiotherapy prototype for supervised clinic use. Not a certified medical device; no treatment or diagnostic claims in UI or docs. This repository will be open source: never commit patient data or personal details.

## Environment
- Unity 6000.7.0f1, C#, URP, OpenXR, Windows 64-bit (Mono), Meta Quest over Link
- Project at the repository root; code in `Assets/_App`

## Decisions (approved 2026-12-30)
- Full plan: `docs/plan.md`
- Controllers only. Meta supports hand tracking over Link only in the Editor.
- Only the therapist starts or resumes a session, from the PC. Patients can stop, never start.
- Identity (name, DOB) is stored encrypted, apart from session data. Research export has no name or DOB.
- Clinical values are editable placeholders marked "NEEDS CLINICIAN REVIEW".
- One phase at a time; stop after each with a headset checklist.

## Rules
- Never say something works in VR unless it was confirmed on the headset. Separate tested, untested, assumed.
- Hypercho Game Dev Dictionary (https://hypercho.com/dictionary) for technique names and typical values.

## Commands
- Configure: `Unity.exe -batchmode -quit -projectPath . -executeMethod PhysioVR.EditorTools.ProjectSetup.Configure`
- Test: `Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults Logs/results.xml`
- Play mode test: same as Test with `-testPlatform PlayMode`
- Build: `Unity.exe -batchmode -quit -projectPath . -executeMethod PhysioVR.EditorTools.ProjectSetup.Build`

## Status
Phase 0 passed the owner's headset check on a Quest 3S (2026-12-30). Five module scenes exist as static layouts (`Assets/_App/Modules`); no measurement logic. Next: Phase 1.
- Tested on the PC: EditMode and PlayMode tests, Windows build.
- Confirmed on the headset: the owner ran the Phase 0 checks and reported they worked as intended. Controller dropouts in the log were from putting both down to use the mouse (one held controller is enough).
- Open: the log showed below 68 fps on a 72 Hz headset for 21 of 181 seconds (lowest 43). Cause unknown.
- Untested: long sessions, comfort over time, other headsets.
- MIT licensed, public repository.
- The therapist screen must stay mouse-only: default UI actions let a patient trigger press Start (covered by a PlayMode test).

## Adding a module
A folder under `Assets/_App/Modules` with a scene (one `IModule` on a root object) and a `ModuleDefinition` in a `Resources/Modules` folder. The core and build pick it up. `Editor/ModuleScenes.cs` only creates missing scenes, so hand edits are kept.

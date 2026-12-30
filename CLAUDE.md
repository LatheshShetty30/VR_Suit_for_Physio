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
- One phase at a time was the plan; on 2026-12-30 the owner asked for all phases in one run, with one headset checklist at the end.
- A countdown after Start sets "straight ahead" from the averaged head pose. Modules never take the neutral from a single unannounced frame.

## Rules
- Never say something works in VR unless it was confirmed on the headset. Separate tested, untested, assumed.
- Hypercho Game Dev Dictionary (https://hypercho.com/dictionary) for technique names and typical values.

## Commands
- Configure: `Unity.exe -batchmode -quit -projectPath . -executeMethod PhysioVR.EditorTools.ProjectSetup.Configure`
- Test: `Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults Logs/results.xml`
- Play mode test: same as Test with `-testPlatform PlayMode`
- Build: `Unity.exe -batchmode -quit -projectPath . -executeMethod PhysioVR.EditorTools.ProjectSetup.Build`
- Installer: `powershell -ExecutionPolicy Bypass -File Installer\build.ps1` (Inno Setup 6)
- Developer runs without opening on the headset: set `XR_RUNTIME_JSON` to a missing file; `-data <folder> -demo -screenshot <png> -tab <name>`

## Status
All planned phases are built (version 0.2.0, 2026-12-30): core, encrypted records, five modules, installer, guides.
- Confirmed on the headset: **only Phase 0** (therapist screen and session control, Quest 3S). Controller dropouts then were from putting both down to use the mouse.
- **Not tried on a headset:** the five modules, countdown, calibration, boundary, recentre, records, report, exports, anything added after Phase 0. Next: the owner runs `docs/headset-checklist.md`.
- Tested on the PC: EditMode and PlayMode tests, Windows build, screenshots of the built app, silent per-user install and uninstall.
- Untested: installer wizard screens, all-users install, a clean PC, printing, spreadsheets, long sessions, comfort, other headsets.
- Assumed: the grip pose to hand angle (60°, mirror), shoulder position from the head (reach), every clinical default.
- Open: Phase 0 log showed below 68 fps on 72 Hz for 21 of 181 seconds (lowest 43). Cause unknown.
- MIT licensed, public repository.

## Layout and traps
- `Contracts` (module interface), `Maths`, `Storage`, `Core` (session, therapist screen), `Modules/<Name>`; docs for data and measurements in `docs/`.
- The therapist screen must stay mouse-only: default UI actions let a patient trigger press Start (covered by a PlayMode test).
- Legacy `InputField` works with Input System only (tested in the build); UI is UGUI built in code.
- Storage validates patient IDs (`P-` + 8 characters); tests need valid ones.

## Adding a module
A folder under `Assets/_App/Modules` with an asmdef referencing Contracts and Maths, a class deriving from `ModuleBehaviour`, a scene with that component on a root object, and a `ModuleDefinition` in a `Resources/Modules` folder. The core and build pick it up without changes. `Editor/ModuleScenes.cs` creates the five existing ones only if missing, so hand edits are kept.

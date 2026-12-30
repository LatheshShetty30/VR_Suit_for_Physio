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
Phase 0 built, waiting for the headset checklist (`docs/phase-0-headset-checklist.md`). Do not start Phase 1 before it passes.
- Tested on the PC: 9 EditMode and 1 PlayMode tests, Windows build, therapist screen with no headset.
- Untested: everything on a headset.
- No LICENSE yet; the owner chooses one before the repository goes public.
- The therapist screen must stay mouse-only: default UI actions let a patient trigger press Start (covered by the PlayMode test).

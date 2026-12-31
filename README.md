# PhysioVR

Seated physiotherapy exercises in virtual reality. The **patient** wears a Meta Quest headset. The **therapist** runs
the session from a Windows PC.

> **This is a prototype, not a certified medical device.** It is for use under a physiotherapist's supervision and makes
> no treatment or diagnostic claims. Every default setting is a placeholder that a clinician must review.

![The therapist screen, with the steps of a session numbered 1 to 6](docs/images/therapist-screen.png)

## What do you want to do?

| I want to | Go to |
|---|---|
| See what the exercises are | [The five exercises](#the-five-exercises) |
| Put it on my PC | [Set up](#set-up-once) |
| Run a session with a patient | [Run a session](#run-a-session) |
| Fix a problem | [If something goes wrong](#if-something-goes-wrong) |
| Change the code | [For developers](#for-developers) |

## What you need

- A Windows 10 or 11 PC with a graphics card that can run PC VR
- A Meta Quest headset with its controllers, and a Link connection to the PC
- The [Meta Horizon Link](https://www.meta.com/help/quest/1517439565442928/) app on the PC
- A stable chair with a back

Without a headset you can open the therapist screen, but you cannot start a session.

## Set up (once)

**1. Get the app.**
1. Download **PhysioVR-Setup-0.2.0.exe** from the
   [latest release](https://github.com/LatheshShetty30/VR_Suit_for_Physio/releases/latest).
2. Run it. The installer is not signed, so Windows may show "Windows protected your PC". Choose **More info > Run anyway**
   only if you downloaded it from that page.

**2. Connect the headset.**
1. Install Meta Horizon Link and sign in.
2. In its settings, make Meta Horizon Link the active OpenXR runtime.
3. Connect the headset with Link.
4. Start PhysioVR. With the headset on, the screen shows **Headset: ready**.

Where the patient data goes, upgrading and uninstalling: see [install](docs/install.md).

## Run a session

The numbers match the picture at the top.

| Step | Do this |
|---|---|
| **1. Patient** | Type your passphrase and press **Unlock** (the first time, type a new one twice and press **Create records**). Choose the patient, or add one |
| **2. Exercise** | Pick one of the five and check its settings |
| Seat the patient | Tell them: **to stop, hold B or Y for one second**. Put the headset on them |
| **3. Calibrate** | Capture what the exercise needs |
| **4. Ratings** | Ask for pain and dizziness, 0 to 10, and enter both |
| **5. Start therapy** | They face forward for the countdown. Watch them. Use **Pause**, **Resume** or **STOP** (Esc) |
| **6. Records** | Open the report. For another exercise, press **New session** |

**Click by click, for each exercise: [exercise steps](docs/exercise-steps.md).**

### Safety
- Only the therapist starts or resumes. The patient can stop at any time.
- Stop for pain, dizziness or feeling sick.
- Not for anyone under 10: the headset must not be used, and the app will not start.
- Clear the space around the chair, and read Meta's safety information.

## The five exercises

| What the patient sees | Exercise | What the patient does | Controller |
|---|---|---|---|
| <img src="docs/images/neck.png" width="240" alt="A ball above the floor and a small dot showing where the head points"> | **Neck mobility** | Turns, tips and tilts the head to reach targets | Either hand |
| <img src="docs/images/reach.png" width="240" alt="An orange fruit and a white marker for the patient's hand"> | **Shoulder and arm reach** | Picks fruit at three heights, resting the hand in between | Affected side |
| <img src="docs/images/balance.png" width="240" alt="A board with a target disc"> | **Balance (seated)** | Sits still, then leans to move a dot to targets | Either hand |
| <img src="docs/images/mirror.png" width="240" alt="Two virtual hands over a table"> | **Virtual mirror** | Moves the healthy hand and sees both hands move | Healthy side |
| <img src="docs/images/gaze.png" width="240" alt="A small orange ball"> | **Gaze stabilisation** | Follows a moving ball with eyes and head | Either hand |

## If something goes wrong

| You see | Do this |
|---|---|
| **Cannot start yet** | Read the button: it says what is missing |
| **Headset: NOT READY** | Put the headset on. Check that Link is connected and Meta Horizon Link is the OpenXR runtime |
| **Patient stop: NONE** | Hold a controller where the headset can see it |
| The session paused by itself | A controller or the headset lost tracking. Fix that, then press **Resume** |
| The view was recentred | Stop and start a new session |
| The patient hears nothing | Press **Play test sound** (Calibrate). Check the headset volume, then make the headset the Windows sound output and restart |

## Patient data

Records stay on your PC, with names and dates of birth encrypted. **If the passphrase is lost, those cannot be
recovered.** Never add patient data to this repository.

## What has been tried

- **On a Quest 3S:** the therapist screen, session control and all five exercises.
- **Not yet on a headset:** the neck capture countdown, recentre and the Records buttons.
- **Not tried at all:** other headsets, long sessions, and comfort.

The [headset checklist](docs/headset-checklist.md) has not been gone through line by line.

## For developers

**Build it yourself.**
1. Get the code: `git clone https://github.com/LatheshShetty30/VR_Suit_for_Physio.git`, or **Code > Download ZIP**.
2. Install [Unity 6000.7.0f1](https://unity.com/releases/editor/whats-new/6000.7.0f1) with Unity Hub.
3. In Unity Hub choose **Add > Add project from disk**, pick the folder and open it.
4. Click **PhysioVR > 1. Configure project**. If Unity asks to restart for the input system, let it.
5. Click **PhysioVR > 2. Build Windows app**. The app is now at `Builds\Windows\PhysioVR.exe`.
6. For an installer (needs Inno Setup 6): `powershell -ExecutionPolicy Bypass -File Installer\build.ps1`

| Where | What |
|---|---|
| `Assets/_App/Core` | Session control and therapist screen |
| `Assets/_App/Modules` | One folder for each exercise |
| `Assets/_App/Storage` | Encrypted records |
| `Assets/_App/Tests` | EditMode and PlayMode tests (run them in Unity's Test Runner) |

More: [plan](docs/plan.md), [data storage](docs/data.md), [what each exercise measures](docs/measurements),
[therapist guide](docs/therapist-guide.md).

## License

[MIT](LICENSE). Unity and its packages have their own licenses and are not covered by it.

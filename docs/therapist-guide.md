# Therapist guide

PhysioVR is a prototype for use under the supervision of a physiotherapist. It is not a medical device. It does not
diagnose or treat, and its numbers are not clinical measurements.

**Every default setting is a placeholder that a clinician must review** (marked NEEDS CLINICIAN REVIEW).

## Before the first patient
- Set up the PC, headset and Meta Horizon Link: see [install.md](install.md).
- Read Meta's safety information and its terms for commercial use. The headset must not be used under age 10. The app
  will not calibrate or start a session below that age.
- Use a stable chair with a back. A chair without armrests works best for the reach exercise.
- Clear the space around the chair and set the headset's own boundary.
- Try every exercise yourself first.

## A session
Start PhysioVR and unlock the records **before** the patient puts on the headset (unlocking pauses the app for about a
second). Then seat the patient and help them with the headset. The left side of the PC screen shows what the patient
sees, the status and the session buttons. The tabs on the right are the steps.

1. **Patient.** The first time, create a passphrase (8 characters or more). **If it is lost, patient names and dates of
   birth cannot be recovered.** Then find the patient by name, or add one: name, date of birth, height, weight,
   affected side and whether they gave written consent for research use. For a listed patient, a click on the side or
   consent button is saved at once. Changing the name or date of birth asks you to confirm, so that one person's
   history is not given to another: for a new person press **New patient (clear)** first.
2. **Exercise.** Choose one and check its settings. The limits at the top are remembered for the patient; the rest for
   the patient and that exercise.
3. **Calibrate.** With the patient seated upright and looking ahead: capture eye height, arm length (affected arm
   straight out in front), comfortable reach height, and the comfortable neck range. You can type the values instead.
   0 means not captured, which means **no limit is applied from it**. If the affected side is changed, capture arm length and reach height again.
4. **Ratings.** Ask for pain and dizziness, 0 to 10. Both are needed before Start.
5. **Start therapy.** Only you can start or resume, and only with the PC mouse.

The status text says what is still missing if Start is greyed out.

## The countdown
After Start the patient sees "Sit tall, face forward and look straight ahead" and a countdown (3 seconds by default).
**The exercise takes its "straight ahead" from the last second of it.** Watch that the patient is facing forward in the
chair, not turned towards you, with hands resting. If they were not, stop and start again. Pausing or recentring during
the countdown restarts it.

## Stopping
- **You:** the red STOP button, or Esc (only when the PhysioVR window is focused).
- **The patient:** hold **B** (right controller) or **Y** (left controller) for one second.

Tell the patient this before every session, and that they should stop for pain, dizziness or feeling sick.
A stopped session cannot be resumed; press **New session** to begin another.

The session also pauses by itself if the headset loses tracking or is taken off, if no controller is tracked, or if the
headset view is recentred. **After a recentre, stop and start a new session**: positions no longer match. It ends by
itself at the time limit, when the exercise is complete, or when a rating you record reaches your limit.

The **seated boundary** warning appears when the patient's head is further than the set distance from where it was at
the end of the countdown, in any direction, including standing up. It warns both of you; it does not stop the session.

## During the session
- Watch the patient, not only the screen. **Patient sees** in the status shows the current instruction.
- Check the status shows the controller the exercise needs: the affected side for reach, the healthy side for mirror.
- To record a rating, use the middle row of the **Ratings** tab.
- Keep the other controller within the patient's reach: losing both pauses the session.

## Afterwards
Enter the after-session ratings and any notes on the **Ratings** tab and press **Save to the session**, before starting
the next session. **Do not write names in notes: they are not encrypted.**

The **Records** tab has:
- the report of the last session, without or with the patient's name (delete named files after printing)
- CSV export for one patient or all sessions
- research export: consented patients only, without name or date of birth
- backup, and the data folder

A research export is not anonymous just because names are removed. Check what your ethics approval and data law allow
before sharing it.

A session listed as "Interrupted" ended without the app closing normally. Its results are the last ones saved, up to
about 10 seconds before the end.

## What the numbers mean
Each exercise has a short note on what is measured, how, and what makes it wrong:
[neck](measurements/neck-mobility.md), [reach](measurements/reach.md), [balance](measurements/balance.md),
[mirror](measurements/mirror.md), [gaze](measurements/gaze.md).

## Known limits
- Head movement is measured, not eye movement. Head sway is not centre of pressure.
- The shoulder is estimated from the head, so arm angles are approximate and change if the patient leans.
- Controllers only; no hand tracking.
- Balance: ask the patient to sit a little away from the backrest, or they cannot shift backwards. If they cannot
  return to the middle, the next target keeps waiting: stop the session.
- Reach: the low target is well below eye level; the patient has to look down for it.
- Mirror: the healthy hand's resting position is taken at the start. If it then rests somewhere else, reaches may not
  count; stop and start again.

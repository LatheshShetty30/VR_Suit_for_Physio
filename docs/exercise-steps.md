# How to use each exercise, step by step

PhysioVR is a prototype for use under the supervision of a physiotherapist. It is not a medical device.
**Every default value below is a placeholder: NEEDS CLINICIAN REVIEW.**

Words in **bold** are buttons, tabs or settings on the PC screen. "Affected side" is the side set for the patient.
More background: [therapist guide](therapist-guide.md), [install](install.md), [what is measured](measurements).

- [Every session](#every-session)
- [Neck mobility](#neck-mobility)
- [Shoulder and arm reach](#shoulder-and-arm-reach)
- [Balance (seated)](#balance-seated)
- [Virtual mirror](#virtual-mirror)
- [Gaze stabilisation](#gaze-stabilisation)

## Every session

### Set up (patient not yet wearing the headset)
1. Connect the headset to the PC with Meta Horizon Link.
2. Start PhysioVR.
3. On the **Patient** tab, type the passphrase and press **Unlock**. The first time, type a new one twice and press
   **Create records**. If it is lost, names and dates of birth cannot be recovered.
4. Choose the patient from the list, or fill in a new one and press **Save**. Check **Affected side**. The app will not
   start a session for anyone under 10.

### Seat the patient
5. Use a stable chair with a back, with space around it.
6. Tell the patient, before the headset goes on:
   - **To stop at any time, hold B (right controller) or Y (left controller) for one second.**
   - Stop for pain, dizziness or feeling sick.
   - Short sounds say when a target appears, when they are on it, and when it counts.
7. Put the headset on them and give them the controllers. The status must show **Headset: ready** and **Patient stop:
   ready**.

### Run the exercise
8. On the **Exercise** tab, choose the exercise and check its settings.
9. On the **Calibrate** tab, capture what that exercise needs (see below). **Play test sound** checks they can hear.
10. On the **Ratings** tab, ask for pain and dizziness, 0 to 10, and enter both under **Before the session**.
    **RATING IS ALREADY AT THE STOP LIMIT** warns you but does not block Start: decide whether to go ahead.
11. Press **Start therapy** (if it is greyed out, the button says why). The patient sees "Sit tall, face forward and look straight ahead" and a countdown.
    **Check they face forward:** the end of the countdown becomes "straight ahead". If they did not, stop and start again.
12. Watch the patient. **Patient sees** in the status shows their instruction.
    - **Pause** holds the session; **Resume** continues. While paused the exercise is hidden.
    - **STOP** ends it, as does Esc while the PhysioVR window is focused. A stopped session cannot be resumed.
    - To note a rating partway, use **During the session** and **Record now**. A rating at your stop limit ends the session.

### Afterwards
13. On the **Ratings** tab, enter **After the session** ratings and any notes, then press **Save to the session**.
    Do not write names in notes: they are not encrypted.
14. **Records** tab: **Open report of last session** for a one-page report.
15. For another exercise, press **New session** and go back to step 8.

### Settings every exercise has
| Setting | Default | Range |
|---|---|---|
| Maximum session length | 10 min | 1 to 60 |
| Seated boundary radius | 35 cm | 10 to 100 |
| Stop if pain or dizziness reaches | 7 | 1 to 10 |
| Get-ready countdown | 3 s | 2 to 15 |
| Patient sound volume (0 = off) | 70 % | 0 to 100 |

### When the session is paused
The exercise is hidden and the patient reads a message.

| The patient reads | Why | Do this |
|---|---|---|
| Paused. Please wait for your therapist | You paused it, the view was recentred, or a lost controller was found again | Press **Resume**. After a recentre, stop and start a new session: positions no longer match |
| Paused. Please pick up a controller | No controller is tracked | Have them hold one where the headset can see it, then **Resume** |
| Headset tracking lost | The headset lost tracking or was taken off | Check it is on and the room is lit, then **Resume** |
| Paused. Please sit back down | Paused while they were outside the seat area | Seat them where they started, then **Resume** |

Leaving the seat area does not pause by itself. The patient reads "Please move back to your seat" and you see
**PATIENT IS OUTSIDE THE SEATED BOUNDARY**.

---

## Neck mobility

The patient turns, tips and tilts the head to reach targets, coming back to the middle after each.
Records how far the head went in each direction, its speed and smoothness. Trunk movement and headset slip add error.

**The patient needs:** a controller in one hand, only to be able to stop.

### Calibrate (recommended)
1. **Calibrate** tab, **Start neck capture**. The patient faces forward during the countdown.
2. Ask them to turn left and right, then look up and down, only as far as is comfortable.
3. Press **Finish neck capture** and check the four values. Targets will not go further than these.
   0 means not captured: no limit is applied. Tilt has no captured limit.

### Settings
| Setting | Default | Range |
|---|---|---|
| Rounds | 3 | 1 to 10 |
| Turn target | 40° | 10 to 70 |
| Look up target | 25° | 5 to 50 |
| Look down target | 30° | 5 to 50 |
| Tilt target | 20° | 5 to 40 |
| Target tolerance | 5° | 1 to 10 |
| Hold at target | 0.5 s | 0 to 3 |
| Time allowed per target | 10 s | 3 to 30 |

### Steps for the patient
1. Sit tall and face forward during the countdown.
2. An orange ball appears. A small blue dot shows where the head is pointing.
3. Turn or tip the head until the dot reaches the ball. The ball turns green: hold still until the success sound.
4. Come back to the middle and hold there for the next target.
5. For tilting, an orange bar appears: tilt the head until the blue bar lines up with it.
6. One round is: turn right, turn left, look up, look down, tilt right, tilt left. The session ends after the last round.

**If a target is too far:** it is skipped after the time allowed. Lower that target, or capture the neck range again.

---

## Shoulder and arm reach

The patient picks "fruit" at low, middle and high positions with the affected hand, lowering the arm after each.
Records repetitions, time to reach and estimated arm angle. The shoulder position is assumed, so angles are estimates.

**The patient needs:** the affected-side controller in that hand. The other controller within reach, for stopping.
A chair without armrests works best.

### Calibrate (recommended)
1. **Eye height:** patient sits upright and looks ahead. Press **Capture**.
2. **Arm length:** affected arm straight out in front. Press **Capture**.
3. **Comfortable reach height:** affected hand raised as high as is comfortable. Press **Capture**.

Capture all three in the same sitting. Without an arm length, the setting **Arm length if not calibrated** is used.
No target is placed above the captured reach height. Capture again if the affected side changes, or if the screen
says the eye height now differs from the calibrated one.

### Settings
| Setting | Default | Range |
|---|---|---|
| Low target: arm angle (0 = hanging) | 60° | 40 to 80 |
| High target: arm angle (90 = level) | 100° | 70 to 130 |
| Target distance, share of arm length | 85 % | 60 to 100 |
| Arm length if not calibrated | 60 cm | 30 to 90 |
| Repetitions per height | 5 | 1 to 20 |
| Arm counts as lowered below | 50° | 10 to 55 |
| Target size (touch radius) | 6 cm | 3 to 12 |
| Time limit per target | 20 s | 5 to 120 |

### Steps for the patient
1. Sit tall and face forward during the countdown, hand resting **low in the lap, close to the body**.
2. The message says "Rest your left (or right) hand in your lap". A fruit appears once the app sees the arm is lowered.
3. Touch the orange fruit with the affected hand. It turns green. Look down for the low one.
4. Bring the hand back to the lap. The next fruit appears at the next height.
5. The session ends after the last fruit and a final lowering of the arm.

**If no fruit appears:** the app cannot always tell the hand is resting, especially when it rests towards the knee.
A blue button, **Left** or **Right hand is in the lap**, takes the place of Start. Look at the hand, then press it.
That place then counts by itself, and the low target may move higher. Compare such sessions only with each other.

---

## Balance (seated)

The patient first sits still, then moves the upper body to steer a dot to four targets.
Records head sway, reaction time and how far they shifted. Head movement stands in for body sway: it is not centre of
pressure.

**The patient needs:** a controller in one hand, only to be able to stop.
**Seating:** ask them to sit a little away from the backrest, or they cannot move backwards. Stay close by.

No calibration is needed.

### Settings
| Setting | Default | Range |
|---|---|---|
| Settling time before the sway recording | 3 s | 0 to 15 |
| Sitting still, sway recording (0 = skip) | 30 s | 0 to 120 |
| Head shift needed to reach a target | 8 cm | 5 to 15 |
| Tolerance around a target and the centre | 2 cm | 0.5 to 2.5 |
| Time to hold on a target | 1 s | 0.2 to 3 |
| Targets in each of the 4 directions | 3 | 1 to 10 |
| Time allowed for each target | 10 s | 5 to 60 |
| Head shift that counts as reacting | 1 cm | 0.3 to 2 |

### Steps for the patient
1. Sit tall and face forward during the countdown.
2. A board with a white dot appears. Look at the dot and sit still until the success sound.
3. A blue dot appears and follows the upper body. Hold it on the white dot.
4. An orange disc appears to the right, left, forward or back. Move the upper body that way until the blue dot is on the
   disc, and hold it there.
5. Come back to the middle. The next disc appears after a short, varying wait.
6. The session ends after the last target.

**If they cannot return to the middle:** the next target keeps waiting. Stop the session.

---

## Virtual mirror

The patient moves the healthy hand and sees it, plus a mirror image on the affected side.
Records session time, time spent moving and repetitions. Only the healthy-side controller is followed.

**The patient needs:** the controller in the **healthy-side** hand (the opposite of the affected side), held in front.

No calibration is needed.

### Settings
| Setting | Default | Range |
|---|---|---|
| Forward reach that counts | 20 cm | 5 to 50 |
| Grip squeeze that counts | 70 % | 20 to 95 |
| Wrist turn that counts | 40° | 10 to 80 |
| Counts as returned below this share of each movement | 40 % | 10 to 80 |
| Target repetitions in total (0 = no limit) | 30 | 0 to 300 |
| Table height below the eyes | 55 cm | 30 to 90 |
| Hand counts as moving above | 5 cm/s | 1 to 30 |
| Show the healthy-side hand (1 = yes, 0 = no) | 1 | 0 or 1 |

### Steps for the patient
1. Before the countdown ends, hold the controller where each movement should start. That becomes the resting position.
2. A table and two hands appear. Watch the hand on the affected side.
3. Do any of these, returning to the start each time:
   - reach forward
   - squeeze the grip or trigger
   - turn the wrist
4. A sound marks each counted repetition.
5. The session ends at the target number. With 0, end it with **STOP** or wait for the maximum length.

**If reaches do not count:** the hand moved less than the set distance, or now rests somewhere else. Stop and start again.

---

## Gaze stabilisation

A ball sweeps side to side, or up and down. The patient keeps their eyes on it and turns or tips the head with it.
Records head speed, swing size and pace. **Eye movement is not measured.**

**For the clinician:** following a moving target with the head is usually called VOR cancellation. Gaze stabilisation
normally keeps the target still while the head moves. Confirm this is the exercise you want for the patient.

**The patient needs:** a controller held where the headset can see it, to be able to stop.
This exercise can bring on dizziness. Ask during it, and use **Record now** on the **Ratings** tab.

No calibration is needed.

### Settings
| Setting | Default | Range |
|---|---|---|
| Target distance | 1.5 m | 0.75 to 4 |
| Head movement: 1 = side to side, 2 = up and down | 1 | 1 or 2 |
| Pacing, full cycles per second | 0.5 Hz | 0.1 to 2 |
| Ball sweep and head swing, end to end | 20° | 8 to 60 |
| Cycles per set | 10 | 1 to 60 |
| Sets | 2 | 1 to 10 |
| Rest between sets | 30 s | 0 to 180 |
| Head speed that shows the slow-down message | 100°/s | 20 to 400 |
| Head swing size and pace may be off by | 50 % | 10 to 90 |

### Steps for the patient
1. Sit tall and face forward during the countdown.
2. An orange ball appears and starts to move, right first (or up). A tick sounds each time it reaches an end.
3. Keep your eyes on the ball and move your head with it. A high ping means the movements are good.
4. Follow the advice if it appears: make smaller or larger movements, keep up, wait for the ball, or slow down.
5. Rest between sets. The ball waits in the middle.
6. The session ends after the last set.

**Stop** if dizziness or feeling sick builds up.

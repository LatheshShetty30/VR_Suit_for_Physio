# Balance (seated): what is measured and how far to trust it

Prototype, not a medical device. The numbers describe head movement during an exercise. They are not a
balance assessment, and there are no reference values to compare them with.

**All sway numbers are a head-movement proxy, not centre of pressure.** Centre of pressure is where the
ground or seat reaction force acts and needs a force plate. A headset only knows where the head is. The two
can differ in size, timing and direction, so do not compare these values with force-plate values.

## Frame and signals

- Positions are the headset's position in a level frame fixed when the session starts: x = right,
  z = forward. Vertical movement is ignored. The camera is never moved and the board never moves.
- Sway and largest shifts use the position after a first-order 5 Hz low-pass filter on each axis. Unfiltered
  tracking jitter would add to the path length on every frame, more so at higher frame rates.
  At 72 Hz the filter keeps about 99 % of a 0.5 Hz movement, 97 % at 1 Hz and 64 % at 5 Hz, with about 0.03 s of
  lag. Faster tremor is under-reported.
- The dot, the target test and the reaction time use the unfiltered position, to avoid that lag.

## Order of the exercise

1. Settling time, not recorded. The patient is asked to sit a little away from the backrest, so that shifting back is
   possible. Then they sit still and look at a white dot. The steering dot is
   hidden, because seeing it would let the patient correct their sway.
2. Neutral = the mean head position of that recording, or the start position if the recording is set to 0 s.
3. The patient holds the blue dot on the centre for a random 1 to 2 times the hold time. Then one target
   appears: right, left, forward (up on the board) or back (down). It counts as reached when the head stays within
   the tolerance for the hold time. Otherwise it is missed at the time limit. The order is random, with the same number per direction.

The board is 1.8 m ahead and 1 cm of head shift moves the dot 3 cm. With a large excursion the scale is reduced so that
the board stays 80 cm square at most and does not cover the instruction.

**Pauses.** The head may move during a pause. A sway recording that is interrupted starts again from
the settling time, so it is always one unbroken period. An interrupted target is discarded, with its reaction
time and shift, and is repeated later in a random place. The patient must return to the centre first.

## Metrics

| Key | How it is computed |
|---|---|
| `sway_path_cm` | Sum of the horizontal distances between consecutive filtered positions. Grows with recording time, so compare only recordings of equal length. |
| `sway_rms_ml_cm` | Side to side: square root of the mean squared distance of x from its own mean. |
| `sway_rms_ap_cm` | Front to back: the same for z. |
| `sway_velocity_cm_s` | Path length divided by the recorded time. |
| `sway_area_cm2` | 95 % ellipse: π × 5.991 × √(var x · var z − cov²). 5.991 is the 95 % point of chi-square with 2 degrees of freedom. |
| `reaction_time_s` | Mean time from the frame a target is shown to the first frame where the head is further than the onset threshold from where it was at that moment, in any horizontal direction. |
| `targets_reached`, `targets_presented` | Counts. A target still showing when the session is stopped counts as presented. |
| `max_shift_right_cm`, `max_shift_left_cm`, `max_shift_forward_cm`, `max_shift_back_cm` | Largest head shift from neutral along that direction, only while a target in that direction is showing. |

Means and variances are weighted by frame time, so uneven frames do not bias them. Sway appears only after a
complete recording. The other metrics are left out until there is data for them.
Each reaction time is also in the event log. Direction numbers there are 0 right, 1 left, 2 forward, 3 back.

## Error sources

**Sway and shifts**
- Turning or nodding moves the headset without any trunk movement, because it sits in front of the neck. If it
  is about 10 cm in front, a 5° turn moves it about 0.9 cm. This can be as large as quiet sitting sway.
- A shift of the head can come from the trunk, the neck, the hips or the arms pushing on the chair. The headset
  cannot tell them apart. The therapist should watch how the movement is made.
- Headset slip and slow tracking drift look like movement. Neutral is not updated, so if the patient settles
  into a new posture later, every shift is offset by that amount. The next target waits until they return to the centre. Stop and start again if they cannot.
- Slow drift in posture increases RMS and area but hardly changes path length.
- The ellipse assumes normally distributed positions. With drift or a single large movement it is only a rough size.
- The fixed board and floor give a visual reference. Sway with other surroundings or closed eyes may differ.
- The largest shift is mostly set by where the target is. It is not the furthest the patient can lean.

**Reaction time**: do not read it as a laboratory reaction time.

- Since module version 0.2 a tone sounds when the target appears, so the patient reacts to sound and sight together.
  Do not compare with sessions that had the patient sound off (volume 0, stored with each session) or came from an
  earlier version.
- Travel to the threshold is included. At 10 cm/s, a 1 cm threshold adds 0.1 s. Slower movement adds more,
  so a slow mover appears to react late. Compare only sessions with the same threshold.
- Display delay: the clock starts when the app shows the target. The patient sees it later, after rendering,
  streaming to the headset and display. This makes the value too long, by an amount we have not measured.
- Tracking delay and the runtime's prediction of the head position shift the detected onset by a further unmeasured amount.
- Frame steps: at 72 Hz the head is sampled about every 14 ms. Onset is seen on the first frame after it
  happens, 0 to 14 ms late, about 7 ms on average. Dropped frames make this worse.
- Ordinary sway or a movement that had already started can cross the threshold and give a value that is too short.
  A small threshold makes this more likely. Any direction counts, so a first move the wrong way is accepted.
- Targets with no detected movement have no reaction time, so the mean covers only the others.
- The patient prompt changes at the same moment as the target. Reading it may add time.

## Parameters

All defaults and limits are placeholders: **NEEDS CLINICIAN REVIEW**.

| Key | Default | Limits |
|---|---|---|
| `settleSeconds` | 3 s | 0 to 15 |
| `stillSeconds` (0 = skip) | 30 s | 0 to 120 |
| `excursionCm` | 8 cm | 5 to 15 |
| `toleranceCm` | 2 cm | 0.5 to 2.5 |
| `holdSeconds` | 1 s | 0.2 to 3 |
| `trialsPerDirection` | 3 (12 targets) | 1 to 10 |
| `timeoutSeconds` | 10 s | 5 to 60 |
| `onsetCm` | 1 cm | 0.3 to 2 |

The time limit includes the hold time, so keep it clearly longer.

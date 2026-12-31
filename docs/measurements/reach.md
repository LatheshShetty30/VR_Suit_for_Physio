# Shoulder and arm reach: what is measured

Prototype, not a medical device. Every number the therapist can edit is a placeholder: NEEDS CLINICIAN REVIEW.

## What is tracked, and what is assumed

The headset and the controller are tracked. The shoulder, elbow and trunk are not.

All positions use a frame fixed when the session starts: origin at the eyes, +X to the patient's right, +Y up,
+Z the way they faced. The shoulder S is an assumed point in that frame: 18 cm to the side of the eyes, 22 cm below
and 8 cm behind (`Maths/Body.cs`). It is the same for every patient and does not follow the body.
The hand H is the tracked point of the controller on the affected side, not the fingertips.

## Target positions

For distance r and arm angle θ (0 = hanging, 90 = level):

    target = S + r (0, -cos θ, sin θ)

- r = arm length × "Target distance". Arm length comes from calibration, or from the parameter if not captured.
- The low and high angles are parameters (60° and 100° by default). The middle angle is halfway between them.
- A target more than 35° below eye level adds "Look down" to the instruction.
- The order is low, middle, high, repeating.
- If a comfortable reach height was captured, no target centre is placed above it. The height is taken relative to
  the eye height at the moment it was captured, so a different chair does not move the limit. Recapturing eye height
  alone does not change it. The angle is lowered to
  θ = acos((S_y - height) / r), and the event `target_lowered_to_comfort_height_deg` is logged.
  Several targets can then end up in the same place.

## One repetition

1. The target appears once the arm is lowered, with the controller clear of the target. "Lowered" means the arm angle is
   at or below the rest angle, or the controller is back within 10 cm of where it rested at the start (if that was no
   higher than 55°, such as in the lap or on an armrest).
   The rest angle is 50° by default: in the first headset run a hand in the lap read 36 to 48°, and a hand held forward
   at desk height about 80°, which does not count.
2. The controller comes within the touch radius of the target centre. The target is drawn with exactly that radius.
   It turns green and stays where it is.
3. The arm is lowered again. The repetition counts and the next target appears.

A target not touched within the time limit is hidden and counts as shown but not touched. The arm must be lowered
before the next one. The exercise ends when every planned target has been touched or has timed out and the arm is
lowered after the last touch. There is no time limit on lowering the arm; the session's maximum length still applies.
If the affected-side controller is not tracked for a second, the instruction asks the patient to bring it into view.

## Metrics

| Key | How it is found |
|---|---|
| `reps` | Targets touched and followed by a lowered arm |
| `targets_presented` | Targets shown so far |
| `targets_reached` | Targets touched. One more than `reps` if stopped before the arm was lowered |
| `max_reach_height_m` | Largest H_y + starting eye height above the floor |
| `max_reach_above_shoulder_cm` | Largest H_y - S_y. Negative if the hand stayed below the estimated shoulder |
| `max_elevation_deg` | Largest angle between straight down and the line from S to H |
| `mean_time_to_reach_s` | Mean time from a target appearing to being touched. Includes reaction time (a tone sounds with each new target unless the volume is 0). Missed targets are left out |
| `head_travel_cm` | Largest straight-line distance of the eyes from where they started. Not the length of the path |

The largest values count from the moment the first target appears, including movement between targets, until the last
target is finished.
The arm angle is recorded only while the hand is at least half an arm length from S: with the hand close to the
shoulder the line from S to H says little about the upper arm. A metric without data is left out.

Frames without a tracked controller are ignored completely, and the clock for the target stops. Time spent paused is not
counted. A changed sitting position after a pause does show up in `head_travel_cm`, because the shoulder estimate is then
off by the same amount.

## Error sources

- **Assumed shoulder.** An error e across the line of the arm changes the angle by about atan(e / distance): 5 cm at
  60 cm is about 5°. Body size, posture and the head position at the start all matter. The angle is an estimate and not
  comparable to a goniometer. For the same patient, errors are similar only if they sit the same way each time.
- **Trunk lean and shrugging.** The estimated shoulder stays put while the real one moves. A 10 cm lean moves the hand
  10 cm without any arm movement. This can change the height and angle, and can help touch a target.
  Read `head_travel_cm` beside them.
- **Head movement is not trunk movement.** The eyes sit in front of the neck, so nodding or turning alone moves them
  several centimetres. Headset slip adds more.
- **Direction.** The angle is measured in any direction. Raising the arm sideways or behind the body counts like raising
  it forwards. It does not separate the shoulder joint from the shoulder blade.
- **Bent elbow.** The angle describes the line to the hand, not the upper arm.
- **Largest values are single frames.** One tracking jump can set them.
- **Floor height.** `max_reach_height_m` carries any error in the headset's floor setting. The height relative to the
  shoulder does not.
- **Time to touch** is quantised to one frame and is slightly short if tracking was lost during the reach.
- **Resting position.** It is taken from the first frame of the exercise, after the countdown. If the hand was raised
  then, only the rest angle counts. The rest angle is always held at least 5° under the low target.
- **View.** The low target is well below eye level (about 50° with default settings). The patient must bend the head to
  see it, which adds to `mean_time_to_reach_s` and `head_travel_cm`.

## Rest confirmed by the therapist

A bent arm in the lap can read about 60 degrees, above the rest angle. The therapist can then press **hand is in the
lap**. The app remembers that hand position (returning within 10 cm of it counts as lowered) and, if needed, raises the
low target to 15 degrees above the resting arm, never above the high target. Both are logged
(`rest_confirmed_by_therapist_angle_deg`, `low_target_raised_to_deg`). **A raised low target makes the exercise
different:** compare such sessions only with each other.


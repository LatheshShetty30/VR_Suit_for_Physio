# Virtual mirror: what is measured and how

Prototype, not a medical device. All thresholds are placeholders: NEEDS CLINICIAN REVIEW.

Only the controller in the healthy hand is measured. The controller on the affected side is never read, so nothing here
says anything about how the affected hand moved.

## The mirror image
The module frame is fixed at the start: origin at the eyes, +X right, +Y up, +Z the way the patient faced. The mirror is
the plane x = 0. A point (x, y, z) appears at (-x, y, z), and a rotation (x, y, z, w) becomes (x, -y, -z, w). The
mirrored hand model is built as the opposite hand, so its thumb is on the correct side.

- If the head is off the body midline at the start, the image shifts sideways by twice the offset.
- If the head is turned at the start, the image is turned by twice that angle: 5 degrees moves a hand 0.5 m away by about 9 cm.
- The mirror does not follow later movement of the trunk or chair.

## From controller to hand
The controller pose is the OpenXR grip pose, whose forward axis runs along the handle from the little finger to the
thumb. The hand's forward axis is taken as 60 degrees below it (`HandleTiltDeg`). This is an assumed typical hold, not
measured for the patient or confirmed on the headset. It affects how the virtual hand looks and the wrist turn, not
reach, grip or the times.

## Repetitions
Each movement has a counting threshold and a return threshold (a share of the first, `returnPercent`). A repetition is
counted when the value reaches the first and then comes back to the second, so jitter around one threshold does not add
repetitions. The rest pose is the first tracked pose after the countdown, in which the patient is asked to rest their hands.

| Metric | Value compared with the thresholds |
|---|---|
| `reps_reach` | Forward (+Z) distance of the controller from rest. Sideways, upward and backward movement is ignored. |
| `reps_grip` | The larger of the trigger and grip buttons, 0 to 100 %. |
| `reps_wrist` | Turn about the hand's own forward axis relative to rest, in either direction. Each direction is its own repetition if the hand passes near rest in between. |
| `reps_total` | Sum of the three. One movement that reaches, grips and turns counts three times. |

**Wrist turn.** The rotation since rest, q = rest⁻¹ · current, is split into a turn about the forward axis followed by a
change of pointing direction (swing-twist). The turn is 2·atan2(q.z, q.w), so pointing the hand elsewhere does not by
itself look like a turn. It is not evaluated when the hand points more than 150 degrees away from its rest direction.

**Interrupted repetitions.** A repetition counts only if all of it was seen. After the start, a pause or a loss of
tracking, the value must be seen back below the return threshold before counting begins.

Error sources:
- Reach is hand movement, not arm movement: leaning the trunk forward counts as well.
- If the patient settles further forward than the return distance, reaches stop being counted. A hand that is not at rest
  on the first tracked frame has the same effect. Restart the session to take a new rest pose.
- The buttons measure how far they are pressed, not grip force or finger range.
- The controller, not the forearm, is measured. If the assumed hand axis is off by an angle a, a turn t is read as
  2·atan(tan(t/2)·cos a): 40 degrees reads as 39 when a is 15 degrees and as 29 when a is 45 degrees. The controller
  rolling in the hand adds directly to the angle.
- Pointing the hand both sideways and up or down leaves some apparent turn: about 15 degrees for 40 degrees of each.
- Short tracking dropouts during a movement lose that repetition, so counts can be low but not inflated by dropouts.

## Times
- `session_time_s`: sum of the frame times while the session runs. Pauses are excluded; time without controller tracking
  is included.
- `hand_moving_time_s`: sum of the frame times in which the speed of the healthy controller is above `movingSpeedCmS`.
  Velocity is the change in position divided by the frame time. Each component goes through a first-order 6 Hz low-pass
  filter before the speed is taken, so that tracking jitter in changing directions mostly cancels. Left out if the
  controller was never tracked.

Error sources:
- This is movement of the controller's position. Gripping, and turning the wrist on the spot, add little or nothing.
- Trunk movement moves the hand and counts.
- The filter reacts late: after a fast movement it stays above the threshold for some hundredths of a second.
- Time without tracking adds nothing, so the value is low if tracking was often lost. The filter restarts after a pause
  or a tracking loss, so a jump in position is not counted.

## Events
`rep_reach`, `rep_grip`, `rep_wrist` (value: count so far), `target_reached` (value: total), `hand_tracking_lost`,
`hand_tracking_regained` (value: session time in seconds).

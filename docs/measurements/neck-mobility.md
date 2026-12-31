# Neck mobility: how each number is measured

The patient follows targets by turning, nodding and tilting the head: right, left, up, down, tilt right, tilt left, coming
back to the middle after each. The headset reports its own position and rotation and nothing else, so everything here
describes **the head in the room, not the neck relative to the trunk**. Prototype, not a medical device. Every target angle,
tolerance, hold and time limit is a placeholder: NEEDS CLINICIAN REVIEW.

## Frame and neutral

- After Start there is a countdown in which the patient is asked to sit tall and look straight ahead. The average head
  pose over its last second is the start pose. The frame is fixed there: origin at the eyes, level, +Z the way the patient
  faced, +X to their right.
- Turn (yaw) is the direction of the headset's forward axis seen from above. Its neutral is 0, the direction faced at the start.
- Nod (pitch) is the angle of the forward axis above the horizon. Tilt (roll) is the rotation about the forward axis, away
  from level. For both, the angle in the start pose is the neutral and is subtracted, because a headset rarely sits level.
  The calibrated comfort limits are measured the same way: **Start neck capture** runs the same countdown first, so the
  moment of the click does not matter.
- An error in the neutral shifts every later angle. A head turned 3 degrees right at the start takes 3 degrees off
  `rom_right_deg` and adds 3 to `rom_left_deg`. The sum of both sides is not affected.

## One movement

1. The target appears at the chosen angle, or at the calibrated comfortable limit for that direction if that is smaller.
   Tilt has no calibrated limit. Targets for turn and nod are placed at the neutral height.
2. It is reached when the angle stays at or beyond *target minus tolerance* for the hold time. Going further is allowed.
   For small targets the tolerance is limited to a third of the target, so that "at the target" and "in the middle" cannot overlap.
3. If the time runs out first, the target counts as shown but not reached.
4. The middle target appears. The next movement starts after the same hold within the tolerance of neutral, so that it begins
   from rest, or when the time runs out.

The dot (turn, nod) and the thin bar (tilt) show the measured angle itself. They follow only the rotation of the head, so
leaning does not move them.

After a pause, an interrupted movement starts again from the middle and is not counted twice. Nothing is measured until
the head is back in the middle or the time allowed for that has run out.

## Metrics

### `rom_right_deg`, `rom_left_deg`, `rom_up_deg`, `rom_down_deg`, `rom_tilt_right_deg`, `rom_tilt_left_deg`

The largest angle from neutral in that direction while that direction was being asked for (from the target appearing until
the next one), over all rounds, as a positive number. 0 means the head never moved that way. A direction that was never
asked for is left out.

- **It is the range used to follow the target, not the largest possible range.** Most people stop at the target, so the result
  depends on the target angle. Compare sessions only with the same settings.
- Trunk rotation or leaning adds directly to the angle: 10 degrees of trunk turn reads as 10 degrees more neck turn.
- A headset that slips on the head changes the angle by the amount it slipped.
- It is a maximum, so one overshoot or tracking jump sets it. It is not an average over rounds.
- Neck movements are coupled: turning usually brings some tilt. Only the asked-for angle is recorded. Near straight up or
  down, turn and tilt can no longer be told apart; the targets stay away from there.

### `peak_speed_deg_s`

The highest angular speed on the way to any target. Speed is the full rotation angle between two frames divided by the frame
time, about whatever axis the head turned, passed through a fixed 6 Hz first-order low-pass filter. It includes the hold,
but not the way back. A frame longer than 0.1 s is left out, because its average says nothing about the speed then.

- Dividing by a short frame time amplifies tracking noise: 0.02 degrees between frames at 72 Hz is 1.4 degrees per second.
  The filter reduces this.
- The filter also lowers short peaks. For an ideal smooth 45 degree movement in 1 s the result is about 1% low; for faster
  movements it is more.
- One tracking jump can set the peak.

### `mean_speed_deg_s`

Average of the same speed over the moving part of all movements to targets, sampled at 60 Hz. The moving part runs from the
first to the last sample above 5% of that movement's peak, which leaves out the reaction time and most of the hold. It is
close to total angle travelled divided by total time moving, so longer movements weigh more.

- Stops on the way count as moving time. After an attempt that times out, sway or small corrections above 5% of the peak
  extend the moving part and lower the mean.
- The filter's delay adds about 0.1 s to the end of each movement.

### `smoothness_sparc`

Mean spectral arc length (SPARC, Balasubramanian et al. 2015) of the movements to targets. The moving part of the speed
profile described above is resampled to 60 Hz, its frequency spectrum is scaled to a maximum of 1, and the length of that
curve up to 10 Hz (ignoring parts below 5%) is taken as a negative number. A single smooth bell-shaped movement gives about
-1.4. Stops, corrections and tremor add bumps to the spectrum, which makes the number more negative.

- The size and speed of the movement cancel out for movements of the same shape, but not perfectly in practice.
- Searching for the target, hesitating, and trying again before a timeout all lower it. It describes the whole attempt, not only the neck.
- Tracking noise lowers it, mostly for slow movements. The filter hides changes faster than about 6 Hz.
- One mean covers all six directions, so sessions with different targets are not comparable.

Speed and smoothness use only movements that ended (reached or timed out), were not interrupted by a pause, and had a peak of
at least 3 degrees per second. Without any such movement they are left out.

### `targets_reached`, `targets_presented`

Counts. A repeat after a pause is not counted as another target. They depend directly on the target angle, tolerance, hold and time limit.

### `head_travel_cm`

The largest straight-line distance of the headset from where it was in the first frame, over the whole session. A large value
suggests that the trunk moved, which means the angles above are partly trunk movement.

- **It is not zero for a still trunk.** The headset sits in front of and above the point the head turns about. With the eyes
  about 10 cm in front of the turning axis, a 40 degree turn moves them 2 x 10 cm x sin(20 degrees) = 6.8 cm. The exact
  amount depends on the person.
- Turning the trunk about the same axis hardly changes it, so a small value does not prove that the trunk was still.
- Movement during a pause is not counted. If the patient or the chair was moved during a pause, the angles still refer to the
  old neutral: stop and start a new session instead.

## Checked so far

Edit mode tests feed synthetic head movements with known angles, speeds and shifts. No comparison with a goniometer or
another reference has been made.

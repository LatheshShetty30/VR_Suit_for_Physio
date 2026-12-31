# Gaze stabilisation: what is measured

The patient follows a ball that sweeps side to side, or up and down, turning or nodding the head with it.
The app measures **how the head moves, and nothing else**.

**This is not the same exercise as holding the gaze on a still target.** Here the head and eyes move together with the
target, which is usually called VOR cancellation; gaze stabilisation (VOR x1) keeps the target still and the eyes turn
against the head. Whether this is the right exercise for a patient NEEDS CLINICIAN REVIEW.

**Eye movement and fixation are not measured.** The app has no eye tracking data. It cannot tell whether the
patient looked at the ball, whether it looked steady or blurred, or how well any reflex works. Good head
numbers do not mean the exercise was done as asked. The patient's own symptom rating before and after the session
is recorded by the app separately. This is a prototype, not a medical device.

## Set-up

- The ball starts at the height of the eyes when the session starts, straight ahead, at the chosen distance. It moves
  on an arc round that starting point, whatever the patient does.
- The sweep is the swing asked for, end to end, at the pacing frequency. It is smooth (a sine): fastest in the middle,
  slowest at the ends. It goes right first, or up first. In rests it waits in the middle.
- The ball is 3 degrees across as seen from the start position, whatever the distance:
  diameter = 2 x distance x tan(1.5 degrees), about 8 cm at 1.5 m. This size is fixed in the code and, like every
  parameter default, NEEDS CLINICIAN REVIEW.
- There is one tick at each end of the sweep, so two per cycle, when the ball is there. The first comes half a cycle
  after the set starts.

## Feedback while moving

Each completed half-cycle is compared with what was asked for: its size (the swing, end to end) and its duration (one
tick to the next). **Head swing size and pace may be off by** (default 50 %, NEEDS CLINICIAN REVIEW) sets how far off
it may be. When it is further off, the patient reads "Make smaller movements", "Move a little further", "Keep up with
the ball" or "Wait for the ball", with a low sound at most every 3 seconds. Every fourth good movement in a row gives a
ping. Nothing checks that the head is pointing at the ball, only how big each movement is and how long it takes.

## From headset to angle and speed

The headset gives its rotation in the room. It is taken relative to the direction the patient faced at the start,
made level. The direction the head points is a unit vector f (x right, y up, z forward):

- side to side: angle = atan2(f.x, f.z), positive to the right
- up and down: angle = asin(f.y), positive up

Only the chosen axis is used; movement about the others is not in the results.

Speed is the change of that angle between two frames divided by the time between them, then a first-order low-pass
filter at 6 Hz, then the size without the sign. A frame longer than 0.1 s is left out of the filter. The filter lowers a steady 1 Hz swing by about 1.5 % and a 2 Hz swing
by about 5 %, and lowers short jerks more.

A **half-cycle** is the movement from one turning point to the next. A turning point is the furthest angle reached
before the head comes back by 3 degrees, so smaller movements are never counted. Three consequences:

- The first movement of a set, from the middle to one side, is not a half-cycle.
- The set ends when the head has come back 3 degrees from the last turning point.
- After a pause, the unfinished half-cycle is dropped and the next one starts at the next turning point.

For a smooth swing of end-to-end size A at frequency F, the highest speed in each half-cycle is pi x A x F and the
mean speed is 2 x A x F. For example 20 degrees at 0.5 Hz gives 31 and 20 degrees per second. This helps when choosing
the slow-down speed: it must be well above pi x A x F, or a correct swing will trigger the message.

## Metrics

Rests, pauses and the time after the last set are never included. A metric without data is left out.

| Key | Meaning | How |
|---|---|---|
| `head_speed_mean_deg_s` | Mean head speed during sets | sum of (speed x frame time) / measured time |
| `head_speed_peak_deg_s` | Peak head speed, mean of all half-cycles | highest speed in each completed half-cycle, averaged |
| `head_speed_max_deg_s` | Highest head speed | highest single value in any set, unfinished half-cycles included |
| `cycles_completed` | Head movement cycles completed | completed half-cycles / 2, all sets, so it can end in .5 |
| `achieved_frequency_hz` | Head movement frequency achieved | half-cycles / (2 x total time between their turning points) |
| `mean_amplitude_deg` | Mean head swing, end to end | angle between the two turning points, averaged over half-cycles |
| `active_time_s` | Time in head movement sets | sum of frame times during sets |

Events: `head_too_fast` (value: speed when the limit was passed; one per burst, where a burst ends after 2 s below the
limit) and `set_completed` (value: number of sets done).

## Error sources

- **The headset is not the skull.** A loose strap lets it lag or slide on the head, which changes angles and speeds.
- **Head, neck or trunk.** Turning the whole body looks the same as turning the neck.
- **Oblique movement.** Side-to-side angle is read on the level plane. With the head tipped up or down by p degrees,
  the same turn of the skull about its own axis reads larger, by about 1 / cos(p): 6 % at 20 degrees.
- **Waiting counts.** Standing still during a set, for example before the first tick, lowers the mean speed. The peak
  and frequency are not affected by waiting before the first turning point.
- **Turning points are single samples.** Tracking noise makes swings read very slightly large. At 72 frames per second a
  turning point is timed to about 14 ms or, if the patient holds still at the end, less exactly. This averages out over a set.
- **Highest speed is one value**, so one tracking jump can set it. The mean of the peaks is more robust.
- **The cycle count is not a quality check.** Any swing over 3 degrees counts, even when a larger one was asked for.
  Compare the mean swing with the swing asked for. The app does not check that movements fall on the ticks.
- **The task changed.** Module version 0.3 has a moving ball; earlier versions had a still letter (0.1 also gave no
  feedback). Do not compare sessions across versions.
- **Tick timing** is accurate to about one frame, plus the constant delay of the audio link.
- **Near targets.** The eyes sit in front of the axis the head turns on, so they also shift sideways. A head that
  points exactly at the ball has turned a little less than the ball's sweep: a few per cent at 1.5 m.

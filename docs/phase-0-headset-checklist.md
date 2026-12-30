# Phase 0 headset checklist

Setup: connect the headset with Link, set Meta Horizon Link as the OpenXR runtime, run `Builds/Windows/PhysioVR.exe`.

1. The headset shows the floor tiles and "Please wait, your therapist will start the session".
2. The floor height matches the real floor.
3. The PC window shows the therapist screen, not a copy of the headset image, and all buttons stay visible and clickable while the headset is worn.
4. The PC live view follows head turns.
5. Rest the mouse over "Start therapy", then press A, B, X, Y, both triggers and grips: nothing starts. Repeat over "Resume" while paused and "New session" after a stop.
6. "Start therapy" stays disabled until a module is chosen. It then starts the session and the timer, and the module appears around where you are facing. Repeat for all five modules: note anything too high, low, far or near.
7. Holding B or Y stops it. No headset button can restart it.
8. Taking the headset off pauses it; putting it back on does not resume it.
9. Escape on the PC stops it.
10. Note the frame rate shown and the headset refresh rate. Note any stutter.
11. While running, open the Meta menu: the session pauses.
12. While running, set both controllers aside until they sleep: the session pauses.
13. Click another PC window: the screen warns that Esc needs focus. Check that holding B or Y still stops.
14. Close the app and run it again with the headset disconnected: "Start therapy" is disabled.

15. Start the app before connecting Link, then connect: note whether the headset picks it up.

If the headset stays black, run `PhysioVR.exe -force-d3d11` and report it.

Report each item as pass or fail, with the headset model and refresh rate.

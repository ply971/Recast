# Quality tour

`Tools/run-quality-tour.ps1` plays every mode on the simulated desk, the way a player would, and writes
`Docs/TestResults/Quality/report.md` with screenshots beside it. Close the Unity editor first; it needs a graphics device.

It is a quality check, not a pass or fail gate (that is the normal PlayMode suite and the simulated desk playthroughs).
Read the report and look at the screenshots.

## What it checks

- **Every screen, at phone (2400x1080, Galaxy A73) and tablet (2048x1536) size:** text cut off or spilling out of its
  box, text under 11 sp, text hidden behind another panel, controls off screen, controls covered by something smaller
  than a full-screen dialog, controls that overlap, and touch targets under 40 dp.
- **Tiny World (desk and Ground mode):** result, stars, the robot's route against the straight line, how close it came to
  a real-object block (negative means it walked through), time stuck.
- **Reality Defense with four scripted players:** idle, zaps only, towers only, towers and zaps. Result, Core health,
  kills, leaks, tower hit rate, coins. A good balance: idle loses early, one tool alone is a close fight, both win.
- **Free Builder:** props dropped on card boxes, settle time, props that fell off or sank into a real-object block.

## What it cannot check

Anything about the phone: camera alignment, tracking, marker detection range, frame rate, heat, sunlight. Those are
DEVICE_TESTS.md. Editor frame times in the report are not phone frame times.

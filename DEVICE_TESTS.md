# DEVICE_TESTS: run these on your phone

You are the only reliable hardware gate. Agents cannot verify camera alignment, tracking, depth, latency or thermals. Every hardware-affecting PR and every sprint exit needs the named test run and evidence attached.

## Test IDs

D01 to D08 are the named scenarios from the source plan. D09 to D22 are additional tests this pack derives from the device verification lines inside the task descriptions. The source also uses task-style IDs. Mapping:

| Source ID | This pack |
|-----------|-----------|
| S1-D01 | D01 (plus D09 for permissions) |
| S2-D02 | D02 |
| S3-D01 | D04 x10, and D05 for binding |
| S4-D01 | D10 |

## Running on iOS

Every test below applies to both platforms. Android is run first at each gate. iOS runs at the checkpoints in SPRINTS.md. Differences to expect on iOS:

- The build is made on a Mac (Xcode) and installed by cable, ad hoc or TestFlight. Write which route you used in the evidence.
- Record the iPhone model, iOS version, and **whether it has LiDAR**. Depth tests (D03) have two expected outcomes: LiDAR uses depth, non-LiDAR shows the plane-projected fallback as reduced confidence.
- There is no hardware back button. Replace "press back" steps with the on-screen back control or edge swipe.
- Camera permission denial and re-enable go through iOS Settings (D09).
- There is no Exit item to test. Confirm it is hidden or replaced.
- Use the same desk and objects as on Android so results can be compared.

## Setup for every test

1. Reference phone with USB debugging on. Record model, Android version, ARCore version, depth support.
2. Install the exact APK under test. Record the **build hash** shown in the debug overlay.
3. Test space: a desk with a matte, textured, well-lit surface. Lamp or daylight, no glare. Keep the same space for repeat runs.
4. Test objects (supported classes): a bottle, a cup, a book, a box. Use the same objects each time.
5. For perception tests turn on AI Vision (full) and the performance panel.
6. Record 15 to 30 seconds of screen video per test. Export logs (share the ring-buffer log file).

## Evidence template

Copy into the PR or `Docs/QA/`:

```
Test ID:
Date:
Tester:
Device / Android / ARCore:
Build hash:
Result: PASS / FAIL / PARTIAL
Measurements (FPS, latency, ID switches, jitter):
Video: <path or link>
Log file: <path or link>
Notes / observations:
```

## Bug report format (for the agent)

```
Expected behavior:
Actual behavior:
Device / OS / build hash:
Reproduction steps:
Logs attached:
Video observations:
```

The agent replies with a diagnosis, then a minimal patch and regression test. You re-run the identical scenario and compare metrics.

---

## D01 Scan and place

Sprint 1. Task S1-T04.

1. Cold-launch the app. Open a mode. Grant camera permission.
2. Move the phone slowly over the desk until the coaching text clears and a plane shows.
3. Tap to place the cube. Walk around it 360 degrees at two distances.
4. Repeat placement from three different camera angles.
5. Pause, resume, return to menu.

**Pass:** desk plane acquired, tracking indicator reaches usable, the marker stays anchored while you walk around, all three angles place correctly, pause/resume/menu work.

## D02 Track moving object

Sprint 2. Tasks S2-T03, S2-T05.

1. AI Vision to Labels+IDs. Put bottle, cup and book in view.
2. Slide the bottle across the view at normal speed. Repeat with the cup and the book.
3. Briefly cover an object with your hand for about a second, then uncover.
4. Repeat each object 5 times.

**Pass:** the track ID stays the same through normal movement and short occlusion in most runs. Record ID switches and losses per run.

## D03 3D proxy

Sprint 2. Task S2-T04.

1. AI Vision to full proxies. Put a supported object on the desk.
2. Walk around it and change height, staying in view.
3. Hold still for 30 seconds and record the proxy position variance (jitter) from the log.
4. If the phone lacks depth, or depth is turned off in Settings, repeat with the fallback.

**Pass:** the proxy stays approximately attached to the object as the viewpoint changes. Jitter at rest is recorded. Low-confidence or no-depth state is visible in the overlay, not silent.

## D04 Dynamic collision

Sprint 3. Tasks S3-T02, S3-T03. **Repeat 10 times.**

1. Place a virtual ball above the desk near a real book. Drop it and confirm it hits the book's proxy.
2. Move the book by hand a hand-width or more. Drop the ball again.
3. Repeat with a box and a bottle.

**Pass:** the same entity and proxy follow the book. The ball collides at the new position. Record per run: ID switches, jitter, end-to-end movement latency (target <250 ms median).

## D05 Bound content

Sprint 3. Task S3-T04.

1. Bind a virtual marker or tower to the book.
2. Move the book. Then cover it briefly with your hand. Uncover.
3. Repeat 5 times.

**Pass:** the virtual content follows the moved object, survives the short occlusion, restores on reacquire, no duplicate bindings and no teleporting.

## D06 Dynamic path

Sprint 3. Task S3-T06. Later reused by Tiny World and Defense.

1. Show the debug path from a start point to a goal across the desk, with a real obstacle on the route.
2. Move the obstacle off the route, then back onto it.
3. Do this without restarting the AR session.

**Pass:** the path recomputes each time without a session restart, and a blocked route reports no path instead of erroring.

## D07 Lifecycle

Sprint 6 (spot-check earlier). Tasks S1-T05, S6-T02, S6-T03.

1. Pause and resume 20 times.
2. Background the app (home button) and return, 20 times.
3. Rotate the phone and lock/unlock the screen once each.
4. Enter and leave a mode 20 times.

**Pass:** no lost app state, no duplicated providers or managers, no missing cameras, no event spam in the log.

## D08 Soak

Sprint 6. Task S6-T03.

1. Free Builder. AI Vision on. Scan, move objects, place and bind props continuously for 20 minutes.
2. Record memory and FPS from the performance panel every minute.

**Pass:** no crash, no sustained memory growth, FPS stays at or above 30.

## D09 Permission flow

Sprint 1. Task S1-T04.

1. Fresh install. Deny the camera permission. Confirm the app explains and does not crash.
2. Re-enable through the in-app path or Android settings. Confirm recovery.
3. Revoke permission while the app is running (Android settings), return to the app.

**Pass:** denial and revocation are handled with a clear screen and a recovery path.

## D10 Builder end to end

Sprint 4. Tasks S4-T01, S4-T05.

1. Place at least three props. Move, rotate, scale, duplicate and delete one.
2. Bind a prop to a real object. Move the real object. Prop follows.
3. Spawn a ball and a crate. Use reset.
4. Toggle AI Vision and proxy visibility.
5. Play uninterrupted for 10 minutes.

**Pass:** all edit tools work, the bound prop follows, no critical action needs debug UI, no crash in 10 minutes.

## D11 Builder save and load

Sprint 4. Task S4-T02.

1. Build a scene with bound and unbound props. Save to a slot.
2. Fully close the app, relaunch, load the slot in the same room.
3. Load again after removing the bound real object from the scene.

**Pass:** load works without a crash. Missing bindings show as unbound with clear UI. A "re-scan may be required" message appears when anchors are not valid.

## D12 Tiny World navigation

Sprint 4. Task S4-T03.

1. Set start and goal on the desk with a real obstacle between them.
2. Let the robot walk. Move the obstacle mid-walk.
3. Block the route completely, then open it.

**Pass:** the robot reaches the goal around the real obstacle, reacts to the move, shows a blocked state when there is no path, and pauses safely if tracking degrades.

## D13 Tiny World usability

Sprint 4. Task S4-T04.

1. Give the phone to 2 or 3 people who have not seen the app. Say nothing beyond "play this".
2. Note where each one hesitates, misreads a prompt or gets stuck. Time each run (target 3 to 5 minutes).

**Pass:** each tester completes the tutorial from cold launch without help. Log every confusion point and fix the blockers.

## D14 Defense playthrough and dynamic barrier

Sprint 7. Task S7-T03 (replaces S5-T01, S5-T02).

1. Place the Core, then a portal at least 25 cm away. Put a marker card block or a marked block between them.
2. Buy a Blaster on the desk and a Sniper on top of the block. Start.
3. Play five full waves. Win once, lose once, restart once (pause menu, then Restart).
4. During a wave, move the block with the tower on it. Repeat 10 times. The tower should ride along.
5. Wall the Core in completely with real objects for one wave. Enemies should wait, then launch themselves at the Core after about 6 s.
6. Count enemies that get stuck.

**Pass:** the game can be won, lost and restarted without an app reset. Moving a barrier visibly changes routing without breaking enemy AI. A tower on a block follows it. Stuck-agent count is recorded.

## D15 Puzzle playthrough

Sprint 5. Task S5-T04.

1. Fresh install. Play all six puzzles with the documented supported objects.
2. Use hints and reset in at least two puzzles.
3. Record any puzzle blocked by a detector miss.

**Pass:** all six complete in a normal tabletop setup with touch. Detector-related blockers are logged.

## D16 Twenty mode switches

Sprint 7. Task S7-T04 (was S5-T05).

1. Switch across the three modes (Free Builder, Tiny World, Reality Defense) and back to the menu, 20 switches in one session.
2. Watch for leftover enemies, proxies, bindings or UI.
3. Each mode opens with its intro card. Tick "Don't show again" in one mode and check it stays hidden there, and that Settings > "Show mode intros again" brings it back.
4. Listen for the sounds: button taps, placing, a marker card found and lost, tower shots and hits, win and lose.

**Pass:** no stale objects or UI, no AR service corruption, no crash.

## D17 Failure injection on device

Sprint 6. Task S6-T02.

Cover the lens to lose tracking. Dim the room. Disable depth in Settings. Revoke camera permission mid-session. Background and foreground the app. Rotate the screen. Hide an object with your hand.

**Pass:** every case gives a user-facing recovery state or a clear exit, never a silent failure or crash.

## D18 Performance capture

Sprint 6. Task S6-T01.

1. Run Balanced for 10 minutes in Free Builder with AI Vision off, then again with it on.
2. Repeat for Battery Saver and Quality.
3. Capture FPS, detector ms, memory, thermal warnings and battery drop. Archive with the build hash.

**Pass:** Balanced meets the agreed demo target and is stable for 10 minutes with no sustained memory climb. Each preset measurably changes runtime parameters.

## D19 Final release verification

Sprint 6. Task S6-T06.

1. Build `RealityForge > Build > Release Android APK` (`Builds/Android/RealityForge-<version>-<hash>.apk`).
2. Uninstall any development build, install the release APK on the presentation phone, reboot the phone.
3. Open Settings: the version and build hash at the top right match the APK file name.
4. Android Settings > Apps > RealityForge AR > Permissions: only Camera is listed. Nothing asks for internet.
5. Launch and run the full 3 to 5 minute demo sequence in [SEMINAR_NOTES.md](Docs/SEMINAR_NOTES.md) section 7.
6. Record the fallback demo video.

**Pass:** the release APK works after reboot, Settings shows the right build, Camera is the only permission, the demo
sequence runs cleanly, the fallback video exists.

## D20 Hand input and touch fallback

Sprint 3. Task S3-T05.

1. Complete every interaction with touch only (tap, drag, pinch, rotate).
2. Turn hand tracking on. Use the mapped gestures for 5 minutes.
3. Hide your hand, move fast, and dim the room so tracking fails.

**Pass:** every interaction works with touch. Hand failure automatically falls back to touch and never blocks play. Hand debug visualization is clear.

## D22 AI Vision alignment

Sprint 2. Task S2-T05. Needs a build with the models installed.

1. Settings, AI Vision **Labels + IDs**. Put a bottle, a cup and a book on the desk. Enter Free Builder and scan.
2. Check the outlines sit on the objects, not beside them.
3. Rotate the phone to the other landscape direction. Check again.
4. Move an object. The outline should follow it without jumping to another place.
5. Switch to **Full**. Check the 3D cubes appear near the objects, and that the distance and the depth word (good, ok, low, plane only) make sense.

**If the outlines are mirrored or upside down:** Settings, turn **Debug overlay** on. Two buttons appear in the overlay panel, **Flip X** and **Flip Y**. Tap them until the outlines sit on the objects, in both landscape directions. Tell the agent which combination fixed it for each direction and it will make that the default. This is a known risk: the exact orientation of the camera image on the phone could not be checked without the phone.

**Pass:** outlines line up with objects in both landscape directions (with the flips at their defaults, or with a recorded combination that fixes it), moving objects keep their ID, state words and markers are readable without relying on colour, and Full mode shows a cube near each confirmed object.

## D21 Inference soak

Sprint 2. Task S2-T01.

1. Run inference continuously for 5 minutes with the timing panel visible.
2. Note detector ms, FPS, memory at start and end.
3. Force a model-load failure (renamed model file in a dev build).

**Pass:** no crash, no unbounded memory growth, timings shown in diagnostics. A model-load failure shows the diagnostic message and the non-ML fallback screen.

## D23 Perception clock continuity

Sprint 2 corrective task S2-T06. Status: **not verified on device**.

1. Install the S2-T06 development APK on the reference Galaxy A73. Record the build hash, phone/Android version and ARCore version. Select Balanced and YOLOX-Nano; enable Full AI Vision and the timing panel.
2. Leave the app at the main menu for 30 seconds, then enter Free Builder. Scan a desk containing a bottle, cup and book. Keep perception running for at least 30 seconds; export the log and record 15 to 30 seconds of the screen.
3. Check every populated `latency_ms` value: it must be finite and nonnegative. This counter measures CPU-image acquisition to result collection, not sensor exposure latency. Record the values; a positive value alone does not demonstrate the performance target was met.
4. Move the phone slowly around the objects, then briefly hide one object. Record whether IDs and 3D markers remain stable, disappear after extended loss and recover. Compare with D22; any remaining drift or ID churn still needs diagnosis.
5. Return to the menu, wait 15 seconds, then re-enter Free Builder. Repeat step 2. The latency must not acquire an offset equal to the menu time. Also pause/background the app for 10 seconds, resume and check recovery.
6. Repeat with YOLOX-Tiny to check the same timing path; do not treat this as selecting the final model. Export separate logs for each model. Re-run D21 and D22 before clearing the Sprint 2 gate.

**Pass for D23:** populated latency values remain finite and nonnegative after delayed entry, re-entry and resume, with no crash or timestamp-offset jump. Record tracking/alignment and performance failures separately; D23 does not replace D02, D03, D21 or D22.

## D24 Marker cards and tap-to-mark

Sprint 7. Task S7-T01. Status: **not verified on device**.

1. Print `Docs/Markers/marker-cards-A4.pdf` at 100% and check the ruler measures 10 cm. Cut out the cards.
2. Install the S7-T01 development APK. In Settings, leave "AI objects in game" off. Open Free Builder and scan the desk until planes show.
3. Put Card A on top of a book or box about 10 to 25 cm tall. Within 2 seconds of the card being in view, turn on the proxy view: a block stands under the card, from the desk up to the card.
4. Drop a ball on it. It lands on top of the object, not on the desk.
5. Slide the object 30 cm. The block follows within about 1 second and does not jump.
6. Look away for 30 seconds and back. The block is still there.
7. Put Cards B and C on two more objects. Each gets its own block.
8. (After S7-T02 adds the button.) Use "Mark object" on an object without a card, size the block, confirm, drop a ball on it, then delete it.

**Pass:** steps 3 to 7 hold. Note the distance at which cards are first found and any block that drifts while the card is in view.

## D25 Ground mode (floor and outdoors)

Sprint 7. Task S7-T06. Status: **not verified on device**.

1. Print `Docs/Markers/ground-cards-A4.pdf` at 100% (one card per page) and check each ruler measures 10 cm. Glue the cards to cardboard.
2. In Settings, tap Play area until it says "Ground". Open Tiny World. The intro says "Find the ground".
3. Indoors first: stand on an open floor of at least 3 by 3 m, point at the floor and walk slowly until it lights up. Then outdoors on a lawn or a paved yard, in daylight without hard noon shadows if possible.
4. Put Ground Card A on a box 30 to 60 cm tall, about 2 m away. Within a few seconds a block stands under it. Place the robot and the flag about 3 m apart with the box between them. The robot walks around the box, never through it.
5. Open Reality Defense. Place the Core and a portal 3 m apart. Enemies and towers are clearly visible from standing height (about 4x their desk size).
6. With a table or bench in view, the game stays on the ground, not on the table.

**Pass:** steps 2 to 6 hold. Note the distance at which ground cards are first found, how long grass takes to be found (if at all), and the frame rate outdoors in sunlight (thermals).

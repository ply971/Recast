# Pending device tests

The automated gates (EditMode, PlayMode, format) pass for everything merged. These tests **cannot** be run by an agent because they need the reference phone (Samsung Galaxy A73 5G). Until a test is marked PASS with evidence, the behaviour it covers is **not verified on a device**.

Test definitions: [DEVICE_TESTS.md](../../DEVICE_TESTS.md). Setup and commands: [DEVICE_QUICKSTART.md](../DEVICE_QUICKSTART.md).

Record each result with the evidence template in DEVICE_TESTS.md and change the status here.

## Ship build: run these first

Build `RealityForge-1.0-16732cd.apk` (release, `RealityForge > Build > Release Android APK`; it is in
`Builds/Android/` of the worktree that built it). Settings shows "Version 1.0  build 16732cd". Uninstall any older
development build first (`adb uninstall com.realityforge.ar`). Print both card sheets at 100% and check the 10 cm
ruler. Run in this order; the sections further down are the older plan and are not needed for the seminar.

| Order | Test | What it proves | Status | Build hash | Evidence |
|-------|------|----------------|--------|------------|----------|
| 1 | D24 Marker cards and tap-to-mark | Cards become solid blocks that follow the object; Mark object works | PENDING | | |
| 2 | D12 Tiny World navigation | The robot walks around real objects, reacts to a moved object, reaches the flag | PENDING | | |
| 3 | D14 Defense playthrough | Five waves can be won, lost and restarted; moving a block reroutes enemies | PENDING | | |
| 4 | D16 Twenty mode switches | No leftovers or crashes across 20 switches; intros and sounds | PENDING | | |
| 5 | D25 Ground mode | Floor indoors, then a lawn: ground cards found, game stays on the ground, 4x scale reads well | PENDING | | |
| 6 | D13 Tiny World usability | 2 or 3 people who have not seen it finish Tiny World without help | PENDING | | |
| 7 | D19 Final release verification | Release APK after reboot: only Camera permission, right version in Settings, demo runs, fallback video recorded | PENDING | | |

For each, note the build hash, what failed and when, and send the exported log (Settings > Developer options >
Export log) with a screen recording (`adb shell screenrecord --time-limit 60 /sdcard/test.mp4`).

| Test | Task | What it proves | Status | Build hash | Evidence |
|------|------|----------------|--------|------------|----------|
| D09 Permission flow | S1-T04 | Deny, permanent deny, re-enable and revoke are handled without a crash | PENDING | | |
| D01 Scan and place | S1-T04 | Camera opens, a desk plane is found, markers stay anchored while you walk around | PENDING | | |
| Sprint 1 checklist: settings persist | S1-T03 | Settings survive closing and reopening the app | PENDING | | |
| Sprint 1 checklist: back button | S1-T03 | Back closes a dialog, then pauses, then asks before leaving | PENDING | | |
| Sprint 1 checklist: 20 enter/exit cycles | S1-T03 | No duplicated cameras, managers or event spam on the real device | PENDING | | |
| Sprint 1 checklist: APK installs from clean build | S1-T02 | Build pipeline output installs and launches | PENDING | | |
| Debug overlay | S1-T05 | Settings, Debug overlay shows FPS, AR state, planes, memory and the build hash. Off by default on a fresh install | PENDING | | |
| Log export | S1-T05 | Settings, Export log opens the share sheet and saves a file. The header names the build hash and device. Also readable with `adb pull /sdcard/Android/data/com.realityforge.ar/files/logs/` | PENDING | | |

### Sprint 2 (perception). These need a build with the models installed

| Test | Task | What it proves | Status | Build hash | Evidence |
|------|------|----------------|--------|------------|----------|
| Model benchmark | S2-T01, S2-T02 | Nano and Tiny measured on the phone, decision recorded. Follow [MODEL_BENCHMARK.md](../MODEL_BENCHMARK.md) | PENDING | | |
| D21 Inference soak | S2-T01 | 5 minutes of inference with no crash and no memory growth. A missing model shows the failure screen | PENDING | | |
| D02 Track moving object | S2-T03 | The same track ID survives normal movement and short hand occlusion | FAILED owner report; controlled repeat pending | 20d8f53+dirty | Owner retest: IDs change during movement or occlusion. [Captured run and limitations](SGOF_DEVICE_FIX_2026-09-30.md). No quantified ID-switch score. |
| D03 3D proxy | S2-T04 | The 3D cube stays attached as the camera moves. Jitter at rest is recorded. Weak or missing depth is labelled | PENDING | | |
| D22 AI Vision alignment | S2-T05 | Outlines sit on the objects in both landscape directions | PENDING | | |
| D23 Perception clock continuity | S2-T06 | Nonnegative latency after menu delays, mode re-entry and app resume | PENDING | | See TASKS/S2-T06.md diagnosis; pre-fix phone log contains negative latency |
| Depth on the A73 | S2-T04 | Does the phone deliver ARCore depth? The Full mode timing panel says "Depth unavailable" or shows a quality | PENDING (ARCore lists "Environment Depth" as supported and requested on the A73; depth quality not yet checked) | a1cd821+dirty | [2026-10-04-a73-session-a1cd821.txt](EVIDENCE/2026-10-04-a73-session-a1cd821.txt), "Supported Features" line |

**Sprint 2 is a hard gate.** If tracking and the 3D marker are not reliable on the phone, game features do not start.

## Sprint 1 exit gate

Passes when every row above is PASS. See ACCEPTANCE_TESTS.md, "Sprint 1".

### Sprint 3 (real-world physics, binding, input, navigation). Branch `sprint-3/S3-T01-world-model-registry`

These need a build from the Sprint 3 branch. All its Unity tests pass.

| Test | Task | Exact steps on the phone | Status | Build hash | Evidence |
|------|------|--------------------------|--------|------------|----------|
| D04 Dynamic collision (x10) | S3-T02, S3-T03 | Settings, AI Vision **Full** so proxies show as boxes. Free Builder, scan the desk, put a book on it. Tap **Ball** in the palette, then tap the book: the ball drops from 20 cm above that point and should land on the book, not sink through. Slide the book a hand-width, wait a second, drop again: the ball should land where the book is now. (Builds before S4-T01: Drop ball button instead.) Repeat with a bottle and a cup. Per run note: same ID before and after the move (AI Vision label), ball hit yes/no, and whether the box lagged. | PENDING (1 of 10: cup, WorldSpace, ball rested on it; owner report 2026-10-04) | a1cd821+dirty | See the S3-T09 Tracking A/B row. |
| D05 Bound content | S3-T04, S4-T01 | Free Builder (build with S4-T01). Tap **Tower**, tap the top of a book. With the tower selected, tap **Bind**: a line joins it to the book and the hint says it rides on the book. Slide the book a hand-width: the tower follows and stays on top. Cover the book with a hand for 2 s: the line turns orange and the tower holds still; uncover: it follows again. Tap **Unbind**, move the book: the tower stays. | PENDING | | |
| S3-T09 Tracking A/B | S3-T09 | Debug overlay on, AI Vision Full, Free Builder. Run the four checks (look away 10 s, slide 15 cm, hand over the cup 1.5 s, lift the cup out of view) once with the overlay's **Tracking: WorldSpace** and once with **Tracking: Legacy**, as described in [S3-T09-RESULTS.md](SIMLAB/S3-T09-RESULTS.md). With S3-T10 also slide the cup in front of a bottle and wait 5 s: each keeps its own ID and proxy ([S3-T10-RESULTS.md](SIMLAB/S3-T10-RESULTS.md)). Send the `[ML] perf` lines (they name the tracking model) and note per check: same ID, proxy kept or removed in time. | PASS (owner report, 2026-10-04; WorldSpace clearly better than Legacy) | a1cd821+dirty | Owner's observations: cup in front of bottle, cup lifted away and ball on cup passed; on look-away, slide and hand cover "the label moved but it's more accurate now" (not a clean same-ID pass). Log: [2026-10-04-a73-session-a1cd821.txt](EVIDENCE/2026-10-04-a73-session-a1cd821.txt). Legacy, process 29328: tracks fell to 0, with 8 created and 4 lost. WorldSpace, process 32509, 105 s in Free Builder: about 7 Hz, 160 ms inference, 41 ms frames, no errors; 42 created, 14 lost (8 on evidence, 1 on timeout), 5 duplicates merged, 20 support matches. The log has totals only, no per-object lines, so ID stability is the owner's judgement, not a measured score. |
| D06 Dynamic path | S3-T06 | **Tiny World** (Free Builder now places props instead of the test cubes, S4-T01). Tap two points on the desk on either side of a book (the first two cubes are start and goal). A blue line shows the route around the book; AI Vision on also shows red outlines round obstacles. Move the book onto the route, then off it. Push it so it blocks the whole way: the line turns red and straight. No AR reset between steps. The log line `path probe Found/NoPath` records each change. | PENDING | | |
| D20 Touch input | S3-T05 | Touch only for now: hand tracking is greyed out in Settings because no provider exists yet (Docs/PROJECT_DECISIONS.md). Check the debug overlay line says `input Touch, hand not available`. | PENDING | | |

### Sprint 4 (Free Builder and Tiny World). Branch `sprint-4/S4-T01-free-builder`

| Test | Task | Exact steps on the phone | Status | Build hash | Evidence |
|------|------|--------------------------|--------|------------|----------|
| D10 Builder end to end | S4-T01 | Free Builder, scan the desk with a book on it. **1.** Tap **Tower**, tap the desk; tap **Robot**, tap the desk; tap **Block**, tap the desk. On one of them: drag it with one finger (it slides along the desk), twist two fingers (it turns), pinch (it resizes, within limits), then use **Copy** (a copy appears beside it) and **Delete**. Repeat once with the edit panel buttons only (Turn, Smaller/Bigger, Left/Right/Away/Closer). **2.** Place a tower on the book, **Bind**, slide the book: the tower follows. **3.** Tap **Ball**, tap the book; tap **Crate**, tap the desk: both fall and land. Tap **Reset scene**: everything goes, the real objects stay. **4.** Tap **AI Vision** until it says full, **Proxies** on and off, **Axes**, **Status**. **5.** Keep building for 10 minutes. Note per step: worked yes/no; anything that needed the debug toggles to work; crashes. The log lines `builder placed / bound / deleted / scene reset` record each action. | PENDING | | Not verified on device. |
| D11 Builder save and load | S4-T02 | Free Builder, scan the desk with a book on it. **1.** Place a tower on the book and **Bind** it; place a block and a pillar on the desk (unbound). Tap **Saves**, **Save** on slot 1, **Rename** it ("Desk"). **2.** Close the app fully (swipe it away from recent apps). Reopen, Free Builder, stand where you started, scan the desk and wait until the book is tracked (AI Vision on shows its box). **Saves**, **Load** slot 1: three props appear; the hint says the tower rides on its real object; slide the book and the tower follows. **3.** Take the book away, load slot 1 again: the tower loads unbound, the hint says it could not find its real object, and selecting it shows "Tower: book not found". **4.** Reopen the app from a different spot or height, load: the hint says "Re-scan may be required". **5.** Save over slot 1 (two taps) and delete slot 1 (two taps). Note: crashes, wrong messages, props far from where they were. The log lines `builder saved / restored / load ... refused` record each action. Saves are in `/sdcard/Android/data/com.realityforge.ar/files/builder/`. | PENDING | | Not verified on device. |

# Project status

## Where we are (2026-11-17)

**Everything that can be done without the phone is done.** The ship plan ([SHIP_PLAN.md](SHIP_PLAN.md)) is
implemented and merged to local `main` (not pushed):

| Task | What | Result |
|------|------|--------|
| S7-T01 | Marker cards and tap-to-mark feed the world model; ML off in gameplay by default | Merged |
| S7-T02 | Tiny World: one level, energy cells, flag, up to 3 stars | Merged, plays to the end on the simulated desk |
| S7-T03 | Reality Defense: 3 towers, 3 enemies, 5 waves, zaps | Merged, winnable and losable on the simulated desk |
| S7-T04 | Product shell: menu without Puzzle, intros, pause and restart, sounds, settings | Merged |
| S7-T05 | Simulated desk and end-to-end playthroughs | Merged |
| S7-T06 | Ground mode, release APK, README, seminar notes | Merged. Release APK `RealityForge-1.0-16732cd.apk` passes its own check |
| S7-T07 | Quality tour and the fixes it found | Merged. No UI issues at phone or tablet size |

**Not verified on device.** None of S7 has run on the phone. What is left needs the owner:

1. Print both card sheets at 100% (`Docs/Markers/`).
2. Install the release APK and run the tests in [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md), section
   "Ship build", in that order.
3. Record the fallback demo video ([SEMINAR_NOTES.md](SEMINAR_NOTES.md) section 7).
4. Report what goes wrong with the exported log (Settings > Developer options > Export log) and a screen recording.

## 2026-11-17: S7-T06 Release APK, README and seminar notes

- **Release APK.** `RealityForge > Build > Release Android APK` or batch `BuildScript.BuildReleaseApkBatch` writes
  `Builds/Android/RealityForge-<version>-<hash>.apk`: not a development build, INTERNET removed from the manifest, and
  the build fails unless aapt confirms both on the finished APK. Settings shows "Version 1.0  build <hash>" at the top
  right. D19 updated with the permission and version checks.
- **README** rewritten for players and builders: what the game is, install, printing the desk and ground cards, play,
  build, test without a phone. **Seminar notes** in `Docs/SEMINAR_NOTES.md`: course change, architecture, the A73
  measurements, automated testing, limitations, demo plan.
- **Tests.** EditMode 630: 626 passed, 0 failed, 4 skipped. PlayMode 122: 111 passed, 0 failed, 11 skipped. Quality
  tour: no UI issues at phone or tablet size.
- **Device.** Not verified on device. The owner runs D19 and records the fallback video.

## 2026-11-17: S7-T06 Ground mode and S7-T07 quality tour

- **Ground mode.** Settings > Play area: Desk or Ground. Ground plays on a floor or lawn with everything 4x bigger: the AR rig scales the XR Origin to 1/4, so the games and their tuning are unchanged. The ground (not a table or bench) is chosen as the play surface. Hints and intros say "ground". Four new 18 cm ground cards, one per A4 page (`Docs/Markers/ground-cards-A4.pdf`), score 100 in ARCore's image check. New device test D25.
- **Quality tour.** `Tools/run-quality-tour.ps1` plays every mode on the simulated desk with screenshots, audits every screen at phone and tablet size, and measures gameplay (Docs/QUALITY_TOUR.md). Fixed from what it found:
  - Settings were cut off at the top and bottom on a 2400x1080 phone; the UI now keeps the whole design area on screen (Expand), and Settings are three columns of 104 unit rows.
  - Generated columns ignored item heights: buttons were 100 units and toggles 20 whatever they asked for.
  - The AI Vision timing panel covered the score line and the Builder palette; it moved to the right edge and no longer shows as an empty box on the menu.
  - The debug panel covered the developer settings; it steps aside while a dialog is open.
  - Sliders restyled; the Builder lamp no longer burns out its surroundings; results say "3 stars of 3" instead of "***".
  - Touch targets: settings rows, bottom bar, towers, Pause, menu, intro, Builder palette and Mark object buttons are now 110 to 112 units (about 42 to 43 dp on the A73; they were as small as 25 dp).
  - Text that spilled or was under 11 sp: the Mark object status, the build line and the AI Vision timing.
  - Defense was too easy (towers alone won without a scratch). Now: idle loses at wave 2, zaps only loses at wave 5, towers only win with the Core at 67%, towers and zaps win cleanly. Zap every 0.8 s instead of 0.25 s, at most 6 towers, lower income, heavier waves 4 and 5.
- **Tests.** EditMode 623: 619 passed, 0 failed, 4 skipped. PlayMode 122: 111 passed, 0 failed, 11 skipped (GPU-only and the opt-in tour).
- **Device.** Not verified on device. Ground mode needs D25 (floor indoors, then a lawn); the new layout needs a look on the A73.

## 2026-11-17: S7-T05 Simulated desk and end-to-end playthroughs

- **What.** RealityForge > Play With Simulated Desk plays the whole app in the editor on a virtual desk with four virtual marker cards (two on boxes, two hidden; keys 1-4, arrows, Q/E, H move them; right-drag orbits). Only the AR providers are simulated; the menu, modes, world model, physics, navigation, games and UI are the real ones.
- **Tests.** New PlayMode playthroughs go from the menu through each intro to the result: Tiny World around a card block, Reality Defense won with a tower riding a moved card, Free Builder dropping a prop on a card box and marking an object.
- **Bug found and fixed.** Marker-card and marked blocks carried no navigation tags (they are not in the detector class map), so the robot and enemies walked through them. Every class from 1000 up is now an obstacle and cover.
- **Tests.** EditMode 617: 613 passed, 0 failed, 4 GPU-only skips. PlayMode 120: 110 passed, 0 failed, 10 GPU-only skips.
- **Device.** Simulation is not device evidence. The device pass (D24, D12/D13, D14, D16) is still the owner's.

## 2026-11-17: S7-T04 Product shell and polish

- **Menu.** Free Builder, Tiny World, Reality Defense, Settings, Exit. Reality Puzzle is out of the menu and the build. The debug "Finish (test)" button is gone.
- **Intros.** Each mode opens with a three-step card (find the desk, bring in real objects, how to play) with "Don't show again"; Settings can bring the intros back.
- **Settings.** New "AI objects in game". Detector model, hand tracking and log export show only with the debug overlay on.
- **Sounds.** Tap, place, marker found and lost, tower fire, hit, win and lose, synthesized in code (no audio files).
- **Builder.** Gains the Mark object tool.
- **Tests.** EditMode 616: 612 passed, 0 failed, 4 GPU-only skips. PlayMode 117: 107 passed, 0 failed, 10 GPU-only skips (one Builder test first failed on the extra gesture listener and was updated).
- **Device.** D16 updated. Not verified on device; sound levels are untested on the phone speaker.

## 2026-11-17: S7-T03 Reality Defense playable

- **What.** Place the Core and one or two portals; three enemy kinds come in five waves and walk around real objects to the Core, re-routing when one moves. Tap enemies to zap them. Kills and cleared waves pay coins for three towers (Blaster 30, Sniper 50, Mortar 70), built on the desk or on top of a marker card block or marked block, where they ride along. Win, lose, restart from the pause menu; the results panel shows waves, score, kills and leaks.
- **Blocked route.** Enemies with no route wait, then after 6 s launch themselves at the Core as a leak (decision log, 2026-11-17).
- **Tests.** EditMode 616: 612 passed, 0 failed, 4 GPU-only skips. PlayMode 113: 103 passed, 0 failed, 10 GPU-only skips. A scripted defender wins all five waves; without defence the Core falls in wave 3.
- **Device.** D14 rewritten for towers and blocks. Not verified on device. Balance for a human player is untested.

## 2026-11-17: S7-T02 Tiny World playable

- **What.** Put the robot down, then the flag. Three energy cells appear between them. The robot fetches each cell, then walks to the flag around real objects (marker cards, marked blocks), and re-routes when one moves. Stars: finishing, all energy, under the 90 s par. The results panel shows stars, energy and time.
- **Mark object.** A shared tool for every mode: tap where a real object touches the desk, then size, move or delete the block. Mode taps are ignored while marking.
- **Fixed.** The Tiny World test harness ran its scripted world about 10 times faster than the game clock, so objects vanished mid-test. It now follows game time.
- **Tests.** EditMode 602: 598 passed, 0 failed, 4 GPU-only skips. PlayMode 108: 98 passed, 0 failed, 10 GPU-only skips.
- **Device.** D12 and D13 (Tiny World) and D24 step 8 (Mark object). Not verified on device.

## 2026-11-17: Ship plan, S7-T01 marker cards and tap-to-mark

- **Plan.** The owner rescoped to finish by 2026-12-01 without depending on ML: [SHIP_PLAN.md](SHIP_PLAN.md). Modes: Free Builder, Tiny World, Reality Defense. Reality Puzzle is cut.
- **S7-T01, merged to `main` locally.** Real objects come from printed marker cards (AR image tracking) and tap-to-mark blocks, fed into the existing world model. ML detections reach the game only with the new "AI objects in game" setting, off by default. The four cards score 100 in ARCore's `arcoreimg`; the printable sheet is [Markers/marker-cards-A4.pdf](Markers/marker-cards-A4.pdf).
- **Tests.** EditMode 569 total, 564 passed with 1 failure, which was fixed (its class then passed 10/10), 4 GPU-only skips. PlayMode 94 total: 84 passed, 0 failed, 10 GPU-only skips.
- **Device.** D24 (marker cards) is written. Not verified on device. The tap-to-mark button arrives with S7-T02.

## 2026-10-04: S4-T02 Builder save and load

- **Where.** Branch `sprint-4/S4-T02-builder-save-load`. S4-T01 was merged to `main` locally. Nothing is pushed.
- **What.** Four save slots in Free Builder: save, load, rename and delete, with two-tap confirmation.
  - Saves are versioned JSON, written atomically.
  - Bindings are saved as descriptions. On load, a prop rides again on a tracked object with the same name, or loads unbound and says which object is missing.
  - When the desk does not match the save, the hint says "Re-scan may be required".
  - Damaged, empty and newer saves are refused with a message; nothing crashes.
  - Help: [BUILDER_SAVES.md](BUILDER_SAVES.md).
- **Tests.** EditMode 559/559, PlayMode 81 (+10 GPU-only skips).
- **Device.** D11 steps are in [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md). Not verified on device.

## 2026-10-04: Sprint 4 started, S4-T01 Free Builder

- **Where.** Branch `sprint-4/S4-T01-free-builder`, from `main` with S3-T10 merged. Not merged, not pushed.
- **What.** Free Builder is a real mode now:
  - a palette of ten props;
  - placing on the desk or on real objects;
  - select, drag, pinch, twist, copy and delete, with a button for every gesture;
  - binding a prop to a tracked real object so it follows;
  - balls and crates that land on real-object proxies;
  - reset scene, and AI Vision, proxies, axes and status toggles.
- **Tests.** EditMode 542/542, PlayMode 74 (+10 GPU-only skips). This includes entering and leaving Free Builder three times through the app state machine, with no props, bindings or listeners left behind.
- **Device.** D10 (Builder end to end) and D05 (bound content) can now be run; steps are in [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md). Not verified on device. D06 now runs in Tiny World.

## 2026-10-04: WorldSpace tracking is the default

- **Phone A/B (Galaxy A73, build a1cd821).** By the owner's report, WorldSpace was clearly better than Legacy:
  - cup in front of bottle, cup removal and ball-on-cup passed;
  - labels still moved a little during look-away and slides;
  - Legacy lost every track for stretches, which WorldSpace never did.

  The log has totals only, so this is the owner's judgement, not a measured ID score. Evidence: [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md).
- **Changes.** `TrackingModel` defaults to WorldSpace, and S3-T10 is merged to `main` locally. Legacy stays one tap away in the debug overlay.
- **ARCore Depth.** ARCore lists Environment Depth as supported on the A73. Depth quality is not checked yet.
- **Still pending on the phone:**
  - D09 deny paths
  - D21 soak
  - D22 alignment
  - D23 clock
  - D04 runs 2 to 10
  - D06
  - D20
  - the 20-cycle and settings checks

  None of them blocks Sprint 4, by the owner's decision of 2026-10-04.

## 2026-10-04: S3-T10 world-space association

- **Where.** S3-T09 was merged to `main` locally (Legacy still the default). S3-T10 is on `sprint-3/S3-T10-world-space-association`, not merged.
- **What it does.** In WorldSpace, detections are placed on the desk and matched to tracks by place: a gate, 3D-supported matches, existence-only support from merged or faint boxes, re-anchoring, and duplicate suppression and merging.
- **SimLab, A73 emulation:**
  - The cup slid in front of the bottle keeps its own track. The bottle has no ID switches (was 8).
  - D04 passes every check.
  - S3 and S4 stay at 100% availability with no flicker.
  - Removal in 1.77 s.
  - Ghost proxies 0.
- **Known issues:** one short S2 cup blip (detector recall), and the laptop in S3. See [S3-T10-RESULTS.md](QA/SIMLAB/S3-T10-RESULTS.md).
- **Device:** not verified on device. The phone A/B check now includes "cup in front of a bottle".
- **Next:**
  - S3-T11: multi-view 3D estimator and placement (the laptop is still 25 cm off).
  - Containment suppression (laptop/keyboard).
  - ARCore Depth on the A73.
  - Switching the default to WorldSpace after the phone A/B.

## 2026-10-03: Sprint 3 merged, virtual test room, S3-T09 tracking

- **Merged.** S3-T07 (Sprint 3 audit) and S3-T08 (SimLab) were merged to `main` locally, at the owner's request, before device evidence; nothing is pushed. The merge also brought in S2-T06 and OpenGL ES 3 only for Android.
- **Tests.** Unity tests run again in batch mode: EditMode 520/520, PlayMode 59 passed (plus 10 SimLab tests that skip without a GPU), SimLab 10/10 with `-WithGraphics`. The development APK builds.
- **SimLab (S3-T08).** A virtual desk room rendered through the real AR, detector and world-model code in the editor, scored against ground truth (`python Tools/sim_assets.py`, then RealityForge > Play With AR Simulation (Test Room), or the SimLab tests). It found and fixed three placement bugs:
  - objects fused onto the floor;
  - the camera 1.12 m above the planes;
  - a laptop taken for the desk.
- **S3-T09, on branch `sprint-3/S3-T09-track-existence`.** A WorldSpace tracking model that keeps existence separate from geometry. Under A73 emulation in SimLab, cup and bottle proxies stay available 100% through a 1.5 s occlusion and a 10 s look-away (Legacy 47-88%), with no flicker and no ID switches, and a removed cup loses its proxy in 1.8 s.
  - Known issues for S3-T10 and a separate task: cup/bottle mixing when one stands in front of the other, and the laptop/keyboard double detection.
  - Legacy stays the default. The debug overlay's Tracking button switches models on the phone.
  - See [S3-T09-RESULTS.md](QA/SIMLAB/S3-T09-RESULTS.md).
- **Device.** All of this is **not verified on device**. D04, D05, D06 and D20 and the S3-T09 A/B checks are pending; see [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md). The S2-T07 perception lifecycle fix is still separate. iOS is not built.
- **Next tasks.**
  - S3-T10: world-space association.
  - S3-T11: multi-view 3D estimator.
  - Containment suppression (laptop/keyboard).
  - ARCore Depth check on the A73: Google lists it as Depth API capable.

## Sprint 3 completion audit: 2026-10-03

Active branch: `sprint-3/S3-T07-completion-audit` in `D:/Unity/work/recast-s3`, authorized by the owner for a full Sprint 3 audit. **Sprint 3 is not accepted as complete.** Targeted repairs and regression tests were added for proxy rotation, duplicate observations, pose-jump limits, binding loss policies, UI touch ownership, navigation endpoints and diagnostics. (Later the same day the Unity licence was active again and all suites passed; see the section above.) See [the requirement matrix, actual verification results, remaining blockers and device steps](QA/SPRINT3_COMPLETION_AUDIT_2026-10-03.md). Existing uncommitted perception/settings edits are preserved; nothing was pushed or merged.

## Active Sprint 3 worktree update: 2026-09-30

This update applies to `D:/Unity/work/recast-s3`, branch `sprint-3/S3-T01-world-model-registry`; the older main-branch status below is historical. Phone testing has now occurred and **failed acceptance**: the owner reports poor environment detection, supported by high track creation and few confirmed objects in the captured logs.

Measured results are in [PERCEPTION_METHOD.md](RESEARCH/PERCEPTION_METHOD.md) and [MODEL_BENCHMARK.md](MODEL_BENCHMARK.md). Four faults have been reproduced and patched: gated detections outliving tracker deadlines (`42ed2f9`), and camera display-transform/crop rejection blocking image-to-world projection (`fab1a0b`), opaque filled detection outlines hiding the camera, and camera prediction discarding learned object motion. The normal Unity runner passes **434 EditMode and 57 PlayMode tests**. The owner specifically reports disappearing objects and changing IDs; that remains unresolved. This is not device acceptance; D04, D06, D20 and D22 remain unpassed. See [the exact validation record and repeat steps](QA/SGOF_DEVICE_FIX_2026-09-30.md).

No push or merge has occurred. Further perception research, visual redesign and Sprint 4 have not been completed; reliable phone perception remains the immediate work. iOS is **not built**.

Last updated: 2026-09-19. Branch `main`. Android only for the seminar. iOS deferred.

## Historical overview (2026-09-19)

Kept for the record. The ship plan of 2026-11-17 replaced the plan described here.

**Sprint 1 (foundation and AR vertical slice) and Sprint 2 (perception, tracking, AI Vision) are implemented and merged.** Every automated gate passes. Nothing has been run on the phone yet, so every behaviour that depends on the camera, ARCore, depth or GPU speed is **not verified on a device**. Those checks are listed in [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md).

Sprint 3 onwards has **not been started**. The plan makes Sprint 2 a hard gate: if tracking and the 3D marker are not reliable on the phone, game features do not start. That gate needs you and the phone.

### Sprint 1

| Task | What it is | Automated result |
|------|-----------|------------------|
| S1-T01 | Unity project, packages, assemblies, layering tests | Compiles, clean-copy import unchanged |
| S1-T02 | CI workflows, format check, build script, build hash | Verified locally. GitHub workflows **not run** (no remote, no licence secrets) |
| S1-T03 | App state machine, main menu, settings, back button, mode shells | Unit tests and 20 enter/exit cycles per route on real scenes |
| S1-T04 | Camera permission, AR session, planes, tap to place | Logic unit tested with mocks. APK builds |
| S1-T05 | Structured logger, ring buffer, export, debug overlay, counters | Unit and PlayMode tests |

### Sprint 2

| Task | What it is | Automated result |
|------|-----------|------------------|
| S2-T01 | Perception pipeline, real YOLOX detector on Unity Inference Engine | Real YOLOX-Nano finds both cats in a test photo, scores within 0.06 of the Python run |
| S2-T02 | 15 supported classes, generated label map, evaluation tools, model card | 46 Python tests, drift check between yaml and Unity |
| S2-T03 | Tracker with stable IDs, occlusion and reacquire | 0 ID switches in the crossing test, 0 bytes allocated per update |
| S2-T04 | Depth-assisted 3D fusion with plane fallback | Closed-form geometry tests, deliberate y-flip bug is caught |
| S2-T05 | AI Vision: boxes, IDs, states, 3D gizmos, timings | PlayMode tests on real scenes, 20 enter/exit cycles clean |

Test counts at the last run: 233 EditMode (4 need a GPU and run with `-WithGraphics`), 17 PlayMode, 46 Python, format check clean.

### Sprint 3 (in progress on branch `sprint-3/S3-T01-world-model-registry`, not merged)

| Task | What it is | Result so far |
|------|-----------|---------------|
| S3-T01 | World model: stable entity IDs, movement states, queries, scripted mock world | Unity tests pass |
| S3-T02 | Invisible physics proxies for real objects and the desk | Unity tests pass, a virtual ball lands on a proxy in a physics test |
| S3-T03 | Perception feeds the world; Drop ball test tool | Unity tests pass. APK built (71a6e1d) |
| S3-T04 | Bind virtual content to real objects | Unity tests pass |
| S3-T05 | Touch gestures and an optional hand layer (interface + mock only) | Unity tests pass |
| S3-T06 | Tabletop navigation grid with A* and a path probe | Unity tests pass. NavMesh comparison recorded in PROJECT_DECISIONS |

All Sprint 3 automated tests pass (401 EditMode, 53 PlayMode on 2026-09-29). Every behaviour is **not verified on the phone** until D04, D06 and D20 are run.

### What only you could do (2026-09-19)

1. Install the latest development APK from `Builds/Android/` and run the tests in [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md). Setup steps are in [DEVICE_QUICKSTART.md](DEVICE_QUICKSTART.md).
2. Run the **model benchmark** ([MODEL_BENCHMARK.md](MODEL_BENCHMARK.md)). It decides between YOLOX-Nano and YOLOX-Tiny and needs the phone.
3. Tell the agent what you saw. The bug report template is in the quickstart.
4. Decide about a GitHub remote. CI only runs there ([CI.md](CI.md)).

### Known gaps at the time

- **Nothing has run on the phone.** The camera, ARCore tracking, planes, depth, the display-matrix mapping that lines boxes up with the picture, and GPU inference speed are all unverified. The most likely first problems are: boxes drawn in the wrong place or orientation, GPU compute not working, and the model being too slow. The benchmark and D22 are written to catch them.
- **No model is chosen.** Both candidates are in the development APK. The app defaults to Nano.
- **The ML runtime was chosen by the agent while you were away:** Unity Inference Engine 2.6.1. It is the only option that runs ONNX on Android and iOS without a native plugin. Only the Perception assembly depends on it, so it is reversible.
- **Depth on the A73 is unknown.** If ARCore delivers no depth, placement falls back to the desk plane, and the overlay says "plane only".
- **The development APK is debuggable** and includes the INTERNET permission Unity adds for profiling. A release build must drop it (S6-T05).
- **Unity licence.** Batch mode logs "Access token is unavailable". Everything worked, but confirm the licence is active by opening the editor once from the Hub.
- **Unity 6000.3.24f1** is the newest LTS in the Hub release list. It has not been checked against Unity's website.
- **GitHub Actions is untested.** Workflow files parse as valid YAML and mirror the local commands.
- **Model files are not in git.** Run `./Tools/install-models.ps1` on a fresh checkout, then build.

### Next at the time

1. You run the benchmark and the Sprint 2 device tests.
2. If they pass, Sprint 3 (world model, proxies, movement, binding, input, navigation) starts, with your measured numbers to tune against.
3. If they fail, the fixes come first. Bring the exported log and a screen recording.

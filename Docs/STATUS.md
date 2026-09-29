# Project status

Last updated: 2026-09-19. Branch `main`. Android only for the seminar. iOS deferred.

## Where we are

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
| S3-T04 | Bind virtual content to real objects | Compiles. Unity tests **not run** (licence) |
| S3-T05 | Touch gestures and an optional hand layer (interface + mock only) | 22 recogniser tests pass outside Unity. Unity tests **not run** |
| S3-T06 | Tabletop navigation grid with A* and a path probe | 22 grid tests pass outside Unity. Unity tests and the NavMesh comparison **not run** |

Blocked on 2026-09-29: Unity reported "No valid Unity Editor license found". Open Unity Hub, sign in, make sure a licence is active, then the agent runs the tests, regenerates scenes and builds.

## What only you can do

1. Install the latest development APK from `Builds/Android/` and run the tests in [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md). Setup steps are in [DEVICE_QUICKSTART.md](DEVICE_QUICKSTART.md).
2. Run the **model benchmark** ([MODEL_BENCHMARK.md](MODEL_BENCHMARK.md)). It decides between YOLOX-Nano and YOLOX-Tiny and needs the phone.
3. Tell the agent what you saw. The bug report template is in the quickstart.
4. Decide about a GitHub remote. CI only runs there ([CI.md](CI.md)).

## Known gaps and honest caveats

- **Nothing has run on the phone.** The camera, ARCore tracking, planes, depth, the display-matrix mapping that lines boxes up with the picture, and GPU inference speed are all unverified. The most likely first problems are: boxes drawn in the wrong place or orientation, GPU compute not working, and the model being too slow. The benchmark and D22 are written to catch them.
- **No model is chosen.** Both candidates are in the development APK. The app defaults to Nano.
- **The ML runtime was chosen by the agent while you were away:** Unity Inference Engine 2.6.1. It is the only option that runs ONNX on Android and iOS without a native plugin. Only the Perception assembly depends on it, so it is reversible.
- **Depth on the A73 is unknown.** If ARCore delivers no depth, placement falls back to the desk plane, and the overlay says "plane only".
- **The development APK is debuggable** and includes the INTERNET permission Unity adds for profiling. A release build must drop it (S6-T05).
- **Unity licence.** Batch mode logs "Access token is unavailable". Everything worked, but confirm the licence is active by opening the editor once from the Hub.
- **Unity 6000.3.24f1** is the newest LTS in the Hub release list. It has not been checked against Unity's website.
- **GitHub Actions is untested.** Workflow files parse as valid YAML and mirror the local commands.
- **Model files are not in git.** Run `./Tools/install-models.ps1` on a fresh checkout, then build.

## Next

1. You run the benchmark and the Sprint 2 device tests.
2. If they pass, Sprint 3 (world model, proxies, movement, binding, input, navigation) starts, with your measured numbers to tune against.
3. If they fail, the fixes come first. Bring the exported log and a screen recording.

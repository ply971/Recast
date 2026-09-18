# ACCEPTANCE_TESTS: Definition of Done

Three levels: task, sprint exit, project. Automated checks are enforced by CI. Device checks are run by the human using [DEVICE_TESTS.md](DEVICE_TESTS.md). Merge only with evidence attached (test log, screenshot or video, metric capture, or checklist).

## 1. Automated test pyramid

| Layer | Examples | Runs |
|-------|----------|------|
| Pure C# / EditMode | World-model lifecycle, relation rules, save schema, smoothing math, query filters, state machines | Every PR |
| PlayMode | Mode transitions, mocked provider events, proxy creation, navigation response, win/lose loops | Every PR where reliable, otherwise nightly |
| Python ML tools | Model metadata, label map, export checks, evaluation scripts | Every ML change |
| Build smoke | Unity batch compile + Android development build | At least daily and before release |
| Device hardware | Camera, depth, tracking, dynamic movement, thermals, background/resume | Per hardware-affecting PR and sprint exit |

## 2. Task acceptance

Every task is done only when all its acceptance criteria hold AND the universal checks below pass.

Universal checks for every PR:
- [ ] Compiles in Unity batch mode. Formatting check passes.
- [ ] New logic has EditMode or PlayMode tests. Failure paths are covered.
- [ ] No per-frame allocations added to camera-frame hot paths (or justified and measured).
- [ ] No stale event subscriptions. Native resources disposed.
- [ ] No game code references concrete ML providers or AR Foundation types.
- [ ] No duplicated detector/tracker/fusion logic inside `Gameplay/`.
- [ ] Debug overlays remain behind a runtime setting, off by default.
- [ ] Unity and package versions unchanged unless the task allows it.
- [ ] Handoff OUTPUT block complete and truthful.
- [ ] Device test named in the task is either passed with evidence or listed as pending for the human.

Per-task acceptance criteria and verification are in each file under [TASKS/](TASKS/).

### Task acceptance summary

| Task | Acceptance | Verification |
|------|-----------|--------------|
| S1-T01 | Fresh clone opens without package churn or missing references. No generated-cache folders tracked. | Clean-clone smoke test, Unity batch compile |
| S1-T02 | PR cannot merge with compile/test failure. Dev build reproducible, includes build hash. | Intentionally break a test, see CI fail, restore |
| S1-T03 | All menu routes work without exceptions. Repeated enter/exit does not leak managers/events. | PlayMode test cycles each route 20 times with mocked loaders |
| S1-T04 | On phone: enter a mode, scan a desk, place a cube, walk around it, pause/resume, return to menu. | D01, D09 |
| S1-T05 | Overlay toggles. Logs keep enough context to diagnose failures and include build hash. | Enter/exit loop shows no repeated subscriptions or errors |
| S2-T01 | Inference runs 5 min without crash or unbounded memory growth. Timings in diagnostics. | Profiling capture, memory soak, parser unit tests with saved outputs (D21) |
| S2-T02 | Model card and repeatable export command exist. Unity label map generated from the same source as Python. | Python smoke test, 20 to 50 image comparison |
| S2-T03 | Same track ID through normal motion and short occlusion in most runs. | Recorded-frame unit tests, D02 |
| S2-T04 | 3D marker stays approximately attached as the camera moves. Low-quality depth is surfaced. | Jitter at rest measured, no-depth path via mock provider, D03 |
| S2-T05 | Viewer sees 2D detections and matching 3D proxies while moving the phone. Overlay does not break placement. | Overlay off/on perf comparison |
| S3-T01 | Games run against a mocked world with no camera/ML. Lifecycle unit tested. | EditMode add/update/occlude/lost/reacquire and query tests |
| S3-T02 | Virtual ball reliably collides with the proxy of a stationary object. | PlayMode physics tests, D04 |
| S3-T03 | Moved real object: same entity/proxy follows, ball collides at new spot within latency envelope. | D04 x10, log ID switches, jitter, latency |
| S3-T04 | Bound content follows and survives short occlusion, no duplicate bindings. | PlayMode lifecycle tests, D05 |
| S3-T05 | Every interaction possible with touch. Hand failure never blocks play. | PlayMode input tests, D20 |
| S3-T06 | Moving a real obstacle updates the debug path with no session restart. | Synthetic map tests, D06 |
| S4-T01 | User builds a scene, binds a prop to a real object, moves it, prop follows. | D10 |
| S4-T02 | Save/reload without crash. Missing bindings show as unbound with clear UI. | Serialization tests, D11 |
| S4-T03 | Robot goes from start to goal around synthetic and real obstacles. | Mock-world PlayMode tests, D12 |
| S4-T04 | First-time tester completes the mission from cold launch unaided. | D13, 2 to 3 person usability test |
| S4-T05 | Modes feel playable, not like engineering demos. No critical action needs debug UI. | Checklist review, 10-minute play (D10) |
| S5-T01 | Five-wave game can be won, lost, restarted without resetting the app. | Mock-world wave test, D14 |
| S5-T02 | Player moves a real object during a wave and causes a visible routing change without breaking AI. | D14 barrier test x10, stuck-agent count |
| S5-T03 | Puzzles authorable as data. Rule tests run on mocked entities. | EditMode tests for every rule type incl. boundaries |
| S5-T04 | All six puzzles completable in a normal tabletop setup with touch. | D15 |
| S5-T05 | Switch between four modes repeatedly with no stale enemies, proxies, bindings, UI. | Lifecycle test, D16 |
| S6-T01 | Balanced preset meets the demo target, stable 10 min, no sustained memory climb. | Profiler captures in `Docs/Performance/` with build hash (D18) |
| S6-T02 | No known P0/P1. Every provider failure has a fallback or clear exit. | Failure-injection tests, D17 |
| S6-T03 | Release candidate has no reproducible critical crash. All four modes pass acceptance scripts. | `Docs/QA/ReleaseCandidate.md` (D07, D08, D19) |
| S6-T04 | Results table and graphs are seminar-ready. Every number states device/build/conditions. | Re-run measurements twice |
| S6-T05 | New tester understands the app and finishes one mode unaided. No placeholder text or broken icons. | Fresh-user test, screenshot review |
| S6-T06 | Another developer can clone and build. Release APK works after reboot. Live demo and fallback video ready. | Final release checklist signed |

## 3. Sprint exit gates

### Sprint 1
- [ ] APK installs from a clean build.
- [ ] First-run permission flow works. Denial handled without crash.
- [ ] Main menu and settings persist across relaunch.
- [ ] AR tracking reaches a usable state on a desk.
- [ ] Plane placement works from at least three camera angles.
- [ ] 20 enter/exit cycles: no duplicate managers, missing cameras or event spam.
- [ ] CI blocks a deliberately broken test.

### Sprint 2 (hard gate)
- [ ] Point at a supported object: it gets a stable track ID.
- [ ] A 3D debug proxy appears at an approximately correct world position.
- [ ] Move the camera: the proxy stays associated.
- [ ] Inference ran 5 minutes without crash or unbounded memory growth.
- [ ] Low-quality depth is shown as low confidence, not silently trusted.
- [ ] If not reliable: STOP. Do not start game features.

### Sprint 3 (signature demo)
- [ ] Place a virtual ball or robot path near a real book.
- [ ] Move the book. The same tracked entity and invisible collider move.
- [ ] The virtual interaction or path changes accordingly.
- [ ] D04 repeated 10 times with ID switches, jitter and latency logged.
- [ ] Touch covers every interaction. Hand tracking off does not lose features.

### Sprint 4
- [ ] Builder: place, edit, bind, save, load all work on device.
- [ ] Tiny World tutorial completable by a first-time tester from cold launch.
- [ ] Objective evaluator uses world-model events, not ML calls.
- [ ] No game-specific detection or tracking code exists.

### Sprint 5
- [ ] Reality Defense: 5 waves winnable and losable, restartable.
- [ ] Reality Puzzle: 6 puzzles completable.
- [ ] Both use the shared engine only.
- [ ] 20 mode switches leave no stale state.
- [ ] Stretch backlog may now be considered.

### Sprint 6
- [ ] Performance tuned, presets verified, no sustained memory climb.
- [ ] No known P0/P1 bugs.
- [ ] 20-minute Builder soak passes.
- [ ] Metrics documented with device, build hash and conditions.
- [ ] Release APK and demo kit complete, fallback video exists.

### iOS checkpoint gates (deferred until after the seminar)

**Not required for the seminar release.** Android is the only platform that must pass every gate and the final checklist before the seminar. These gates apply when iOS work resumes, on the reference iPhone after the matching Android gate. See SPRINTS.md.

- [ ] iOS-0: Xcode project builds from a clean clone on a Mac. App installs. Camera permission prompt and denial flow work. D01 and D09 pass.
- [ ] iOS-1: D02 and D03 pass. On a non-LiDAR iPhone the plane-projected fallback is shown as reduced confidence. On a LiDAR iPhone depth is used. D21 passes.
- [ ] iOS-2: D04, D05 and D06 pass (signature demo).
- [ ] iOS-3: all four modes are playable. D16 passes.
- [ ] iOS-4: D07, D08, D18 and D19 pass on iOS. The chosen distribution route works after a reboot.
- [ ] No banned platform symbols outside adapters (automated check).
- [ ] Every iOS failure found is recorded with device, iOS version and build hash.

## 4. Project-wide Definition of Done

- [ ] Main menu exposes Free Builder, Tiny World, Reality Defense, Reality Puzzle, Settings and Exit.
- [ ] All required actions have touch controls. Hand tracking is never a hard dependency.
- [ ] At least one supported physical object can be moved while tracked. The same world entity/proxy updates and changes a virtual interaction.
- [ ] All four modes use the shared Reality Engine interfaces. No duplicate detector or tracker implementation in game folders.
- [ ] AI Vision shows labels, IDs, proxies and timings, and can be disabled.
- [ ] App handles permission denial, unsupported depth, tracking loss and model-load failure without crashing.
- [ ] All four modes have complete start/play/end or start/play/return loops and can be switched repeatedly.
- [ ] No P0/P1 bugs. Release candidate passes the 20-minute soak and the documented regression checklist.
- [ ] Performance evaluation, ML model card, architecture, known limitations and build instructions are included.
- [ ] Final APK verified on the reference phone. Fallback demo recording exists.
- [ ] (Post-seminar, not required for the seminar release) iOS build verified on the reference iPhone, with iOS depth limits documented.

## 5. Final release checklist

- [ ] Unity and package versions pinned. Clean clone validated.
- [ ] Android release/development signing process documented.
- [ ] Main menu, four modes, settings and exit/back behavior complete.
- [ ] Camera permission, AR support and depth capability paths tested.
- [ ] ML model source, license and model card committed.
- [ ] Object tracking IDs stable enough for the chosen demo objects.
- [ ] Dynamic proxy movement and collision/path update pass D04 and D06.
- [ ] Free Builder save/load and binding pass.
- [ ] Tiny World tutorial complete.
- [ ] Reality Defense 5-wave session complete.
- [ ] Reality Puzzle 6-puzzle set complete.
- [ ] AI Vision/debug overlay works and is off by default.
- [ ] Balanced/Quality/Battery presets verified.
- [ ] No P0/P1 bugs. 20-minute soak passes.
- [ ] Performance and evaluation data archived with build hash.
- [ ] All third-party licenses and credits finalized.
- [ ] INSTALL, ARCHITECTURE, USER GUIDE, TEST REPORT, KNOWN LIMITATIONS complete.
- [ ] Release APK installed after device reboot and smoke-tested.
- [ ] Live demo objects prepared and fallback video available.
- [ ] Repository tagged for final submission.

## 6. Bug priorities

| Level | Meaning |
|-------|---------|
| P0 | Crash, data loss, app unusable, core signature demo broken |
| P1 | A mode cannot be completed, a required fallback missing, sustained memory growth |
| P2 | Wrong but recoverable behavior, visual glitch with workaround |
| P3 | Cosmetic |

Release requires zero known P0 and P1.

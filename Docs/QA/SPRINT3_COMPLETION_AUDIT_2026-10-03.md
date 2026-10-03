# Sprint 3 completion audit — 2026-10-03

**Status: NOT ACCEPTED (device gates pending).** All automated Unity tests pass after the repairs below (EditMode 471/471, PlayMode 59/59, batch mode, 2026-10-03). Device behavior is not verified.

Workspace: `D:/Unity/work/recast-s3`, branch `sprint-3/S3-T07-completion-audit`, based on `fdaac45` plus preserved incoming edits. Owner approved one audit/fix branch despite the original unmerged, combined Sprint 3 branch. No push or merge performed. Scope is [S3-T07](../../TASKS/S3-T07.md).

## Task-to-implementation matrix

| Task | Present implementation and existing test coverage | Completion assessment |
|---|---|---|
| S3-T01 world model | `WorldEntities`, `ObjectRegistry`, `MockWorldProvider`, `SceneGraph`; lifecycle, query filters, stable IDs, relation storage and deterministic replay in `WorldModelTests` | Real implementation, not a stub. Added stale/duplicate observation regressions. Unseen is represented by absence and reacquisition by an event/blend rather than dedicated enum values. Contract placement differs from architecture; see blockers. |
| S3-T02 proxies | Box/capsule/convex bodies, bounded pools, score/distance culling, margins, confidence, collision layers, hysteresis and kinematic movement; `ProxyMathTests`, `ProxyPhysicsPlayModeTests` | Added rotation-in-place fix and interface service registration. Stationary-ball collision, extent changes, loss, culling and allocation tests exist, but have not run in this pass. D04 pending. |
| S3-T03 movement | Start/stop hysteresis, pose/movement events, occlusion, reassociation, blending, navigation dirty thresholds, world feeder and real-scene physics tests | Added absolute per-observation jump limit including sparse reacquisition, capture-to-proxy timing and static-pose residual diagnostics. Diagnostics added here need Unity/device validation; they do not prove the latency target. D04 x10 pending. |
| S3-T04 binding | Offset capture, position-only/orientation modes, freeze/hide/detach, unreliable/recovery callbacks, duplicate prevention, teardown, gizmo selection state; `BindingTests`, `BindingPlayModeTests` | Added immediate loss-policy handling when binding an already-lost entity. Tests include 100 bind/unbind cycles. D05 currently lacks a phone binding tool; Builder UI is explicitly S4-T01, not an unfinished binding-service implementation. |
| S3-T05 input | Input System pointers, UI ownership, tap/drag/pinch/rotate, hand confidence/debounce/cancellation, settings/status, simulated sources; recognizer and PlayMode suites | Fixed a UI-owned second finger joining a world drag. Hand implementation is intentionally interface + mock per recorded decision; real hand inference is not delivered. Phone D20 must test touch now; five-minute real-hand acceptance is inapplicable without a provider. |
| S3-T06 navigation | Grid/A*, per-obstacle restamping, bounded queue processing, no-path/search-budget results, surface loss/resize, pooled debug lines; grid/field/profiling tests | Fixed same-cell snapped goal ending inside an obstacle and debug visibility/disable cleanup. Existing desktop comparison is documented in PROJECT_DECISIONS; no new timing measurements claimed. D06 pending. |

Relation **evaluation** belongs to S5-T03; Sprint 3 requires storage and queries only. Full Builder edit UI/save, Tiny World controller/objectives, Defense and Puzzle gameplay belong to later tasks. Their absence is not evidence that Sprint 3 subsystem code is a placeholder.

## Repairs in this pass

Diagnosis is in the task file. New tests were authored before the corresponding initial fixes, but a red/green Unity run was not possible because the editor failed before test execution.

- `ProxyState.Step`: positional hysteresis no longer suppresses a real turn; tiny angular noise stays held. Regression tests cover both.
- `ObjectRegistry.Apply`: duplicate/older observations cannot confirm a candidate or rewind its clock. Added candidate and active-entity regressions.
- `WorldSettings.MaxJumpPerUpdate`: bounds a large pose change after a long observation gap, including during reacquisition. Added both gap scenarios.
- `TouchGestureRecognizer`: a second pointer belonging to UI ends the active world drag and cannot pinch/rotate it. Added a mixed-ownership regression.
- `BindingService`: immediately applies freeze/hide/detach to already-lost anchors. Parameterized coverage for all three policies.
- `GridPathfinder`: snaps a blocked goal before its same-cell fast return. Regression asserts all returned points are outside the obstacle. Existing blocked-start behavior/tests are preserved.
- `ProxyManager`: registers/unregisters `IProxyProvider`; added service lifecycle coverage.
- `PathProbe`: respects AI Vision Off and hides on disable. `NavigationDebugView` also hides on disable. These cleanup changes still need Unity visual/lifecycle validation.
- Movement diagnostics: feeder retains capture time separately from fusion time; physics records a timing sample only when a kinematic command is pushed, once per detection. Added feeder and physical-update regressions. Static pose residual and track reassociation counts are diagnostics, not ground-truth accuracy measures.
- `PerformanceCounters.Median`: uses bounded reusable scratch storage; tests cover empty, odd/even and overwritten windows without changing the latest sample.
- `ObjectRegistry.UpdatePose` (found by the first PlayMode run of this pass): the new absolute jump cap had also removed the old 5 cm minimum step. The speed clamp is applied before smoothing, so at high observation rates an entity moving at a normal hand speed fell further behind every update and never caught up (PlayMode `MovingTheRealObjectMovesTheProxyAndTheNextBallLandsThere`: proxy at 0.126 m instead of 0.5 m). Restored the floor as `WorldSettings.MinJumpPerUpdate = 0.05`, still bounded by `MaxJumpPerUpdate`. EditMode regression `AHighObservationRateDoesNotLeaveAMovingObjectBehind` feeds 240 Hz observations.
- `Tools/run-unity.ps1`: only reports XML modified during the current invocation; nonzero/no-result startup failures cannot display an old green result as current. Helper process starts hidden.

## Validation performed

| Command | Actual result |
|---|---|
| `python Tools/check_format.py` | Passed: 234 files. |
| `git diff --check` | Passed; line-ending conversion notices only. |
| `./Tools/run-unity.ps1 -Tests EditMode -WithGraphics -LogDir D:/Unity/work/sprint3-audit-20261003` | Unity exit 198: `No valid Unity Editor license found. Please activate your license.` No current tests executed. The old 401-test XML is historical and must not be used. |
| Same EditMode command with `-LogDir .../recheck`, after runner fix | Exit 1 during startup, no fresh test results. Log shows licensing-client validation failure. Runner correctly suppresses historical XML. |
| `dotnet build D:/Unity/work/sprint3-audit-20261003/compile/AuditCompile.csproj --nologo -v:q` | All project C# sources and test sources compiled against installed Unity/package assemblies: 0 warnings, 0 errors. This combined-assembly check does **not** validate asmdef boundaries, native execution, shader compilation, scenes, IL2CPP or Android packaging. |
| `dotnet run --project D:/Unity/work/sprint3-audit-20261003/counter-check/CounterCheck.csproj --nologo` | 7 existing/new pure performance-counter tests passed on .NET. Unity-specific allocation test excluded and not claimed passing. |
| PlayMode in the open editor (license now active), before the jump-floor fix | 58/59 passed. Failed: `WorldRuntimePlayModeTests.MovingTheRealObjectMovesTheProxyAndTheNextBallLandsThere`, "The proxy followed. Expected 0.5 +/- 0.06, was 0.126". Fixed as described above. |
| `./Tools/run-unity.ps1 -Tests EditMode -WithGraphics` after the fix | Exit 0. total=471 passed=471 failed=0. |
| `./Tools/run-unity.ps1 -Tests PlayMode` after the fix | Exit 0. total=59 passed=59 failed=0. |
| `./Tools/run-unity.ps1 -Method RealityForge.Editor.BuildScript.BuildDevelopmentApkBatch -BuildTarget Android` | Exit 0, "Build Finished, Result: Success". `Builds/Android/RealityForge-dev-5a7986a+dirty.apk`, 118,512,533 bytes. `+dirty` is only Unity's own uncommitted ProjectSettings edits. Not installed or run on a phone. |
| iOS | **Not built.** |

External compile/check harnesses are local audit artifacts in `D:/Unity/work/sprint3-audit-20261003`; they add no project dependency.

## Remaining blockers and limitations

1. **RESOLVED — Unity results.** License active; full EditMode and PlayMode pass in batch mode (see Validation).
2. **BLOCKER — contract placement conflicts with architecture.** `ARCHITECTURE.md:78` mandates provider contracts/data in Core. Existing `IWorldProvider` is in `WorldModel/MockWorldProvider.cs:11`; `IInteractionInput` and `IHandPoseProvider` are in `Interaction/InteractionContracts.cs`; `INavigationField` is in `Navigation/NavigationContracts.cs`. Associated data types also live in subsystem assemblies, and multiple public types share files despite coding standards. Some task Context sections assign the code to those subsystem folders. This pass preserves public identities; resolving the layout requires an explicit scoped contract relocation and the architecture-required reviewer sign-off, not a silent rename or relaxed rule.
3. **BLOCKER — device gates remain unpassed.** Latest historical phone reports include disappearing objects/ID churn. Automated mocks cannot establish recognition, camera alignment, tracking, depth, jitter, latency or thermals.
4. **MAJOR — perception lifecycle fix is absent here.** `PerceptionDriver.Wanted()` still checks AI Vision/demand without AppFlow pause/results. Separate S2-T07 work exists in `D:/Unity/work/recast-s2-t06`; it was not merged or copied over the incoming perception edits. Integrate and regression-test that correction before lifecycle sign-off.
5. **Measurement limits:** new `capture_to_proxy_median_ms` measures detection capture to the first physics command for that detection, not visual settling time. `static_pose_residual_mm` is measurement-to-held-pose distance, not surveyed world-position error. `reassociations` is not a ground-truth ID-switch counter. Inference duration remains available in ML performance logs; per-observation inference-completion timestamps are not transported through the current fusion contract. Full D04 latency/ID-switch evidence remains incomplete.
6. The live world models the supporting plane as a 4 m rectangle, not a measured surface polygon. That approximation is present and must be assessed on the device.

## Exact human verification after a fresh successful build

Do not use an older APK to validate these repairs. Record phone/OS/build hash, video and exported structured logs.

- **D04 static and dynamic, ten runs:** enable AI Vision Full; scan the desk; place a supported book, bottle or cup; drop a virtual ball above its proxy. Move the object a hand-width, rotate it in place, and drop again. Cover briefly then uncover, including a longer observation gap. Record stable ID before/after, collisions at the old/new locations, jumps, visible jitter, and lag. Inspect `[Physics] movement` samples alongside `[ML] perf`; count true ID switches from the controlled video. Target remains <250 ms median end-to-end movement latency; do not equate the diagnostic first-command metric with complete settling.
- **D05:** currently blocked on a device-accessible binding probe/Builder UI. Once available, bind a marker to a book, move/cover/uncover five times; test hide and detach after long loss, restore without duplicate binding, and repeat unbind/rebind. The service has automated tests, but this device case is **not verified**.
- **D06:** enable AI Vision, place two markers as route endpoints, move a tagged obstacle onto/off the route without restarting. Fully block the field and confirm no path. Turn AI Vision Off and confirm the path disappears; turn it on and confirm it returns. Lose/rescan the surface and check recovery.
- **D20:** exercise touch-only tap, drag, pinch and rotation for five minutes using a suitable interaction probe/Builder UI. During a world drag, press UI with a second finger: no scale/rotate should leak through. With the current mock-only hand decision, the real-hand setting is unavailable and real-hand dropout validation is **not verified**, not passing.

All listed hardware behavior: **not verified on device**.

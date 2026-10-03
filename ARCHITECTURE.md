# ARCHITECTURE: Reality Engine

Exact architecture for RealityForge AR. Agents MUST follow it. Changing a public interface listed here needs an explicit issue and reviewer sign-off.

## 1. Principle

Gameplay code MUST NEVER call a specific ML model directly.

```
Camera/AR ──► ML providers ──► Perception fusion ──► World model ──► Reality Gameplay API ──► Game modes
 (AR Found.)   (detector,       (2D + tracking       (entities,        (queries + events)      (Builder, Tiny World,
                tracker,         + depth = 3D)        scene graph)                              Defense, Puzzle)
                hand pose)                               │
                                              Physics/Navigation (proxies, obstacle map, binding)
```

The ML stack emits normalized observations. The Reality Engine fuses them with AR tracking and depth into a persistent world model. Games subscribe to world-model events and query stable entities. A model can be replaced without touching games.

## 2. Layers

| Layer | Responsibilities | Key interfaces / outputs |
|-------|------------------|--------------------------|
| Presentation | Menus, HUD, onboarding, settings, pause/end screens | UI events, mode state |
| Game Modes | Builder, Tiny World, Defense, Puzzle | Game rules only. Consume the Reality API. |
| Reality Gameplay API | Queries and events shared by all modes | `GetObjects()`, `OnObjectMoved`, `BindVirtualToReal`, `GetSurface`, `GetRelation` |
| World Model | Persistent IDs, semantic class, pose, extents, movement state, confidence, relations | `RealWorldObjectEntity`, `SurfaceEntity`, `SceneGraph` |
| Physics/Navigation | Proxy colliders, obstacle map, binding, occlusion helpers, smoothing | `DynamicProxy`, `CollisionProxy`, `NavigationObstacle` |
| Perception Fusion | 2D detections/masks + tracking + depth to 3D | `ObjectObservation3D` |
| ML Providers | Detector/segmenter, tracker, hand pose | Provider interfaces, model-specific adapters |
| AR Providers | Camera, session tracking, planes, depth, anchors, occlusion | AR Foundation adapters |
| Diagnostics | Logs, profiler counters, AI Vision overlays, metadata capture/replay | `PerformanceMetrics`, `DebugOverlay` |

## 3. Dependency rules

Dependencies point downward only. Each folder is its own assembly definition.

1. Game Modes depend on the Reality Gameplay API, UI, Audio, Core. They MUST NOT reference Perception, ML providers, or AR Foundation types.
2. World Model depends on Core only plus data contracts. It MUST run with no camera and no ML (mock world provider).
3. Perception depends on provider interfaces, never on a game.
4. Only the `AR/` assembly may reference `UnityEngine.XR.ARFoundation` and `UnityEngine.XR.ARSubsystems`.
5. Only adapters in `Perception/` may reference a concrete ML runtime.
6. Diagnostics may be read from anywhere. It MUST NOT be required for gameplay.
7. Duplicated detection, tracking or fusion logic inside `Gameplay/` is a **blocker**.

## 4. Repository layout

```
Assets/
  RealityForge/
    Core/           bootstrap, app state, service registry
    AR/             AR Foundation adapters
    Perception/     model adapters, frame pipeline, tracking
    WorldModel/     entities, registry, scene graph
    Physics/        proxies, colliders, smoothing
    Navigation/     grid / NavMesh adapters
    Interaction/    touch + hand input abstraction
    Debugging/      AI Vision, perf HUD, logs
    Shell/          Sprint 1 AR shell shared by all modes: permission, session start, coaching, placement
    Bootstrap/      composition root: builds services, wires implementations to interfaces
    Gameplay/
      Builder/
      TinyWorld/
      Defense/
      Puzzle/
    UI/
    Audio/
    Editor/         scene/bootstrap generators, build scripts
    Tests/
      EditMode/
      PlayMode/
MLTools/            Python evaluation and conversion scripts
Docs/               architecture, test matrix, model cards, performance, QA
.github/workflows/  CI, build, test
```

## 5. Provider interfaces (minimum surface)

Provider interfaces and data contracts live in `Core`, and adapters live in the assembly that owns the platform or model dependency (`AR/`, `Perception/`, `Interaction/`). This keeps game and shell code free of references to AR Foundation and ML runtimes.

Names below are fixed. Exact signatures are finalized in the task that creates them. Implemented so far (S1-T04): `ISessionProvider`, `IPlaneProvider`, `ICameraProvider`, `ICameraPermission`.

| Interface | Owner task | Purpose |
|-----------|-----------|---------|
| `ICameraProvider`, `ISessionProvider`, `IPlaneProvider`, `ICameraPermission` | S1-T04 | AR camera, tracking state, planes, camera permission. Games never touch AR Foundation. |
| `IObjectDetector`, `IObjectSegmenter` | S2-T01 | Frame in, `ObjectObservation2D[]` out. |
| `IObjectTracker` | S2-T03 | Detections in, `TrackedObject2D` with stable IDs out. |
| `IDepthProvider` | S2-T04 | Depth availability, confidence, sample at image coordinate. |
| `IHandPoseProvider` | S3-T05 | Optional hand pose. Never required. |
| `IInteractionInput` | S3-T05 | Select/drag/grab/point independent of touch or hand source. |
| `IWorldProvider` | S3-T01 | Real world model and the deterministic mock used by tests. |
| `INavigationField` | S3-T06 | `HasPath(start, goal)`, `RequestPath(...)`, obstacle updates. |

## 6. Core data contracts

| Type | Minimum fields |
|------|----------------|
| `ObjectObservation2D` | frameId, classId/label, confidence, bbox, mask/contour (optional), embedding (optional), source timestamp |
| `TrackedObject2D` | trackId, label, smoothed bbox/mask, age, lostFrames, velocity2D, existence (log-odds) |
| `ObjectObservation3D` | trackId, world position, orientation estimate, extents, confidence3D, depth sample quality, position and size uncertainty |
| `RealWorldObjectEntity` | stableId, semantic label, current pose, extents, movement state, proxy type, lastSeen, confidence, existence, position and size covariance, tags/game roles |
| `SurfaceEntity` | surfaceId, plane type, center pose, bounds/polygon, tracking quality |
| `RelationEdge` | subjectId, relation (on/near/left/right/in-front/holding), objectId, confidence |
| `PerformanceMetrics` | camera FPS, render FPS, detector ms/FPS, tracking ms, fusion ms, active proxy count, memory/thermal warning |

Rules:
- Observation confidence and entity stability are separate. Entity IDs survive detector update cycles.
- Existence (is the object there?) and geometric uncertainty (how well is it placed?) are separate fields. Contract changes are additive: the older `confidence` fields stay and are derived read-only from the new state, so existing consumers keep compiling (decision 2026-10-03, S3-T09).
- Every observation carries a capture timestamp so end-to-end latency can be measured.
- Data contracts are plain types with no Unity object references, so EditMode tests can construct them.

## 7. Perception pipeline

1. **Frame acquisition:** explicit timestamps and throttling. Document orientation and color space. No per-frame allocations.
2. **Detect/segment:** small mobile model, 10 to 20 classes, run off the render-critical path. Target 8 to 15 inference updates per second, or lower if the tracker stays stable. Detector-only fallback if segmentation is too slow.
3. **Track:** persistent IDs between low-rate detections. Interpolate between detections. Re-identification only if ID switches are a measured problem.
4. **Depth fusion:** prefer AR depth. Robust median centroid plus extents from valid samples. Reject outliers and low-quality depth. No-depth fallback: project onto the surface the object stands on. **Missing or poor depth widens the position and size uncertainty (covariance). It never lowers existence**, the belief that the object is there. Existence and geometric uncertainty are separate quantities (decision 2026-10-03, S3-T09).
5. **Pose:** position plus approximate orientation from the supporting plane or principal geometry. Full arbitrary 6DoF is a non-goal.
6. **Proxy:** box/capsule/convex from extents, with margins, smoothing and hysteresis. No mesh reconstruction.

Model-load failure MUST produce a diagnostic message and a non-ML fallback screen, never a crash.

## 8. Object movement state machine

| State | Entry condition | Behavior |
|-------|-----------------|----------|
| Unseen | No observation yet | No entity, no proxy |
| Candidate | Detected but not stable | Subtle scan hint. Require N consistent observations. |
| Tracked-Static | Stable ID, low velocity | Proxy active. Normal gameplay. |
| Tracked-Moving | Velocity/pose delta above threshold | Update proxy at controlled rate. Flag navigation dirty. |
| Occluded | Missed for a short grace period | Freeze or predict briefly. Do not delete or teleport. |
| Dormant | Unseen for 10 s, up to the long unseen timeout | Proxy stays, marked stale. Can be reacquired with its ID. Looking away never removes proxies. |
| Lost | **Evidence of absence** (its region is visible, the detector ran on it, and the expected detection rate there is high, yet it is not detected), **or** unseen for longer than the long unseen timeout (configurable, default 60 s) | Disable proxy. Emit `OnObjectLost`. |
| Reacquired | Matching track/entity returns | Blend to new pose. Restore game binding if confidence is enough. |

Loss is decided by evidence, not by a short timer (decision 2026-10-03, S3-T09). The `TrackingModel` setting keeps the previous behaviour as `Legacy` (Lost after the short grace period; no-depth observations at reduced confidence) for A/B comparison in SimLab.

Events emitted by the world model: object added, updated, lost, `OnObjectMoveStarted`, `OnObjectPoseUpdated`, `OnObjectMoveEnded`. Poses that jump implausibly are clamped and blended, never applied raw.

## 9. Binding

`BindVirtualToReal(entityId, virtualTransform, offsetPolicy)`

- Modes: position-only, position+orientation.
- Occlusion/loss: freeze for the grace period, then hide or detach per binding policy, restore on reacquire.
- No duplicate bindings after occlusion and reacquire.
- Callback when the real anchor becomes unreliable.

## 10. Navigation

Choose after profiling in S3-T06: dynamic NavMesh obstacles, or a 2D grid with A* over the detected plane. Project relevant proxies into the obstacle representation. Update only changed regions. Expose `HasPath(start, goal)` and `RequestPath`. Visualize obstacles and paths in debug mode. Navigation is marked dirty only when movement exceeds a meaningful threshold.

## 11. Interaction

`IInteractionInput` delivers select/drag/grab/point independent of source. Touch is implemented first and is canonical: tap, drag, pinch, rotate. Hand tracking is optional, maps one or two gestures, uses confidence and debounce, and falls back to touch automatically.

## 12. Diagnostics

- Structured logger, categories: App, AR, ML, World, Physics, Game, UI. Severity on every entry.
- Ring-buffer log export to a shareable text file. Logs include the build hash.
- Debug overlay: FPS, tracking state, active planes, build hash. Later: detector FPS and latency, active tracks, depth availability.
- AI Vision modes: Off / Labels / Labels+IDs / Full proxies+timings. All overlays are behind a runtime setting and OFF by default.
- Performance counters service records capture, inference, fusion and proxy-update timestamps for latency measurement.

## 13. App state machine

States: `AppState`, `MainMenu`, `ModeLoading`, `ModePlaying`, `Paused`, `Results`. Android back: close modal, then pause, then menu confirmation. Mode teardown resets game objects without corrupting AR services. Repeated enter/exit MUST NOT leak managers or event subscriptions.

## 14. Performance budgets

| Metric | Target | Notes |
|--------|--------|-------|
| Render frame rate | 30 FPS minimum on reference device | 60 is stretch. Prioritize stable tracking and thermals. |
| ML inference | ~8 to 15 updates/s or lower if tracker is stable | Never force the model every render frame. |
| Proxy updates | ~10 to 20 Hz with smoothing | |
| End-to-end movement latency | <250 ms median | Log capture, inference, fusion and proxy update timestamps. |
| Active dynamic proxies | 10 to 20 | Cull or downgrade distant/low-value objects. |
| Memory | No sustained growth in a 20-minute soak | Pool overlays and proxies. |
| Thermal | No severe throttling in a 10-minute demo | Presets and degradation policy. |

Presets (Battery Saver / Balanced / Quality) MUST change real runtime parameters: detector frequency, render scale, effects, collider update rate. A thermal or low-FPS policy reduces detector frequency and effects first.

## 15. Platform support (Android and iOS)

| Concern | Android (reference) | iOS |
|---------|--------------------|-----|
| AR provider | ARCore via AR Foundation | ARKit via AR Foundation |
| Depth | ARCore Depth API on supported phones | ARKit scene depth on LiDAR devices only. Otherwise none. |
| Camera frames | `XRCpuImage` | `XRCpuImage` |
| ML inference | Cross-platform runtime, GPU/CPU | Same runtime, Metal/CPU |
| Camera permission | Runtime permission prompt | `NSCameraUsageDescription` in Info.plist plus system prompt |
| Back navigation | Hardware/gesture back | No hardware back. On-screen controls only. |
| Exit menu item | Quits the app | Hidden or replaced. Do not rely on programmatic quit. |
| Thermal/low-power signals | Platform thermal APIs | Platform thermal state API |
| Build host | Windows/macOS/Linux | **macOS with Xcode only** |

Rules:
1. Platform-specific code lives only in adapters behind the interfaces in section 5. Use `#if UNITY_ANDROID` / `#if UNITY_IOS` only inside those adapters or build scripts, never in game, world-model or UI logic.
2. `IDepthProvider` reports capability and confidence. On iOS non-LiDAR devices it reports unavailable and fusion uses the plane-projected fallback. Both platforms exercise the fallback path in tests.
3. The ML runtime and model format MUST be supported on both platforms. Verify before adopting.
4. Back handling is an abstract `IBackInput` in `Core/`. Android maps the system back, iOS maps on-screen back or edge swipe. State machine behavior is identical.
5. A platform capability table (depth, hand tracking, thermal API) is exposed through a `PlatformCapabilities` service so UI and presets adapt without `#if`.
6. Performance budgets in section 14 apply on both reference devices.
7. CI compiles an iOS player on a macOS runner (or documents why not) so platform-neutrality regressions are caught early.

## 16. Testing seams

- The world model runs against a deterministic **mock world provider**. All game logic tests use it.
- Provider interfaces have mock implementations for failure injection: no depth, model-load failure, tracking loss, permission revoked.
- Recorded-frame fixtures and saved model outputs test parsers and trackers without a device.

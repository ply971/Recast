# PROJECT_SPEC: RealityForge AR

> **Ship scope (2026-11-17).** [Docs/SHIP_PLAN.md](Docs/SHIP_PLAN.md) overrides this spec where they differ: real objects come from marker cards and tap-to-mark instead of ML, ML is optional, and Reality Puzzle is cut.

Agent-readable game design document. Version 1.0, September 2026. Working title. Android-first. Unity + AR Foundation + on-device ML.

Normative words: **MUST** and **MUST NOT** are hard requirements. **SHOULD** is the default unless there is a measured reason. **STRETCH** items are locked until the Sprint 5 exit gate passes.

---

## 1. Thesis

Build one reusable ML-driven **Reality Engine** that converts a live phone-camera view into a tracked world model of real objects and surfaces. Run four modes on top of it: Free Builder, Tiny World, Reality Defense, Reality Puzzle. The system MUST react when supported real objects move, while keeping gameplay responsive on a phone.

RealityForge AR is **not four separate AR games**. It is one shared perception-and-world-model platform with four experiences. Detection, tracking, depth, object identity, collider generation, hand interaction, persistence, diagnostics and performance controls are shared services. Each game consumes them through a stable gameplay API.

### Scope rule

Do not reconstruct every object as a perfect 3D model. The camera already shows the real object. The engine needs an approximate, tracked 3D proxy/collider plus semantic metadata.

### 1.1 Definition of success

- **Core perception:** the camera recognizes a controlled set of real objects, segments or bounds them, gives persistent IDs, tracks movement.
- **Spatial mapping:** recognized objects are mapped into Unity world space using AR tracking and depth/plane information.
- **Dynamic interaction:** a supported physical object can be moved, its Unity proxy/collider follows with stable smoothing, virtual objects react.
- **Reusable gameplay layer:** all four modes use the same Reality Engine. No duplicated AR/ML logic.
- **Playable product:** main menu, Free Builder, three games, settings, pause/restart flows, onboarding, local save/settings, audio, basic polish.
- **Seminar evidence:** AI Vision debug mode exposes detections, track IDs, depth/proxy geometry, FPS/inference timing, object state.
- **Engineering quality:** automated tests, repeatable builds, crash logging, profiling, documented architecture, reproducible agent workflow.

### 1.2 Non-goals

- Perfect photorealistic 3D reconstruction of every object.
- Multiplayer, cloud accounts, networking, live services, any backend.
- Unlimited object vocabulary in release 1. Controlled supported set only. Open-vocabulary is STRETCH.
- Physics-accurate deformables, cloth, liquids, articulated furniture.
- Autonomous agents shipping code without human device acceptance tests. Camera alignment and hardware behavior MUST be checked on a real phone.

### 1.3 Delivery model

| Item | Decision |
|------|----------|
| Cadence | 6 sprints x 2 weeks (12 weeks). May be compressed. Acceptance gates MUST NOT be merged. |
| Platform | Android-first: one reference ARCore-capable phone is the primary optimization target and the first acceptance gate. **iOS is also a supported target** (ARKit via AR Foundation). See section 2.3a. |
| Engine | Unity current LTS at kickoff, pinned. URP + AR Foundation + Input System. |
| ML | On-device inference. Small segmentation/detection model first. Model abstracted behind interfaces. |
| Data | Camera frames processed locally. No cloud upload for core gameplay. |
| AI coding | One primary implementation agent, one independent review agent, issue-based branches/PRs, automated tests/builds, human hardware acceptance. |
| MVP geometry | Planes + depth-assisted object proxies. Box/capsule/convex before any mesh reconstruction. |

---

## 2. Game design

### 2.1 High concept

The player points a phone at the real world. The game interprets supported objects and surfaces as a live, editable level. Physical objects become obstacles, platforms, anchors, objectives, cover or puzzle pieces. Moving them changes the game world. Virtual characters and projectiles interact with generated proxy geometry while the real scene stays visible through the camera.

### 2.2 Design pillars

| Pillar | Player feels | Design test |
|--------|--------------|-------------|
| Reality becomes the level | "My desk is the game map." | A new environment yields a visibly different play space without authoring a Unity level. |
| Physical movement matters | "I can rearrange the real world to change the game." | Moving a supported object causes a meaningful gameplay response, not only an overlay move. |
| AI is visible and understandable | "I can see what the system thinks." | AI Vision exposes labels, IDs, proxies, timing. |
| Fast to understand | "I can play in under a minute." | Each mode has a short scan/onboarding flow and one clear objective. |
| Shared engine, different play | "These feel like distinct games." | Each mode emphasizes a different Reality Engine capability. |

### 2.3 Audience and platform

- Audience: students, AR/ML enthusiasts, casual players, seminar viewers.
- Device: modern Android with ARCore. Depth-capable preferred, not mandatory if the fallback exists.
- Orientation: landscape for game modes. A single orientation reduces QA. Portrait for menus only if desired.
- Play space: tabletop/desk and small room. Tabletop-first is the safest path.

### 2.3a iOS support (added by owner decision)

**Scope for the seminar: Android only.** iOS validation is deferred until after the seminar. The rules below still bind code written now, so iOS can be added later without a rewrite. Nothing in this section requires a Mac, an iPhone or an iOS build before the seminar. Consequences when iOS resumes:

- **Android stays the reference platform.** Sprint gates are passed on the Android reference phone first. iOS is validated at defined checkpoints (see SPRINTS.md) so it cannot block the core proof.
- **Platform-neutral by construction.** All game, world-model, perception-fusion and UI code is platform-neutral C#. Android-only or iOS-only APIs live only in adapters (`AR/` and platform adapters in `Perception/`, `Interaction/`).
- **AR:** AR Foundation with ARCore on Android and ARKit on iOS. Only `AR/` references either.
- **Depth is device-dependent on iOS.** ARKit scene depth needs a LiDAR device (iPhone Pro and iPad Pro models). Other iPhones have no depth. The plane-projected no-depth fallback (2.5D, reduced confidence) is therefore a first-class path, not an edge case. Modes that need precise depth MUST degrade gracefully.
- **ML runtime MUST run on both platforms.** No Android-only native inference plugin. The chosen runtime and model format are recorded in `Docs/PROJECT_DECISIONS.md` and checked on both.
- **No hardware back button on iOS.** Navigation and pause flows MUST work from on-screen controls on both platforms. The Exit menu item is hidden or replaced with a sensible alternative on iOS.
- **Building for iOS needs macOS and Xcode.** It cannot be built on Windows. A Mac (or a macOS CI runner) is required. Running on a real iPhone needs an Apple ID, and a paid Apple Developer account for anything beyond short-lived development installs.
- **Hand tracking** stays optional and MUST use a provider that exists on both platforms or be disabled on the platform without one. Touch is canonical everywhere.
- **Reference iPhone.** One reference iPhone is chosen alongside the Android reference. Performance budgets apply to both. Record both in `Docs/PROJECT_DECISIONS.md`.

### 2.4 Main menu

| Item | Purpose | Required state |
|------|---------|----------------|
| Free Builder | Sandbox: scan, bind, place, manipulate, save | Available after permissions/onboarding |
| Tiny World | Character navigation using real objects and proxies | Tutorial + short objectives |
| Reality Defense | Defend a core with virtual towers and real barriers | Wave system, score, restart |
| Reality Puzzle | Solve spatial/semantic challenges by moving/finding objects | Puzzle list, hints, completion state |
| Settings | Performance, ML quality, overlays, audio, accessibility, reset | Persistent locally |
| Exit | Quit cleanly | Android back handled consistently |

### 2.5 Session flow

1. Launch, splash/loading, permissions check.
2. Main menu, select mode.
3. Environment setup: move phone slowly, find a horizontal surface, wait for tracking quality.
4. Perception warm-up: detect supported objects, show unobtrusive confirmation outlines.
5. Play: dynamic tracking stays active, gameplay consumes world-model events.
6. Pause: resume / restart / return to menu.
7. End state: score/completion summary where relevant, replay or return.

### 2.6 Controls

| Input | Default action | Fallback |
|-------|----------------|----------|
| Tap | Select/place/confirm | Always available |
| Drag | Move a virtual object on a detected surface | Nudge controls in Builder |
| Pinch | Scale virtual object in Builder | Size slider |
| Two-finger rotate | Rotate virtual object | Rotation slider/buttons |
| Hand gesture (optional) | Point/select, open-palm where stable | Touch stays canonical |
| Physical movement | Move a supported real object, tracker updates proxy and gameplay state | If confidence drops, freeze proxy briefly and reacquire. MUST NOT teleport. |

Hand tracking MUST NOT be a hard dependency. Every required action works with touch.

### 2.7 Mode: Free Builder

Sandbox and integration test bed. It exposes every stable Reality Engine capability without a mission.

- **Scan:** planes, supported real objects, tracking quality, dynamic-object state.
- **Place:** reusable virtual props: robot, tower, bridge/ramp, portal, target, ball, crate, light/effect, decorative primitives.
- **Bind:** attach a virtual prop to a tracked real object so it follows.
- **Physics:** drop/throw simple virtual objects against real-world proxy colliders.
- **Edit:** select, move, rotate, scale, duplicate, delete.
- **Save/load:** persist a lightweight session description where anchors remain valid. Otherwise save the virtual layout relative to the current origin with a clear "re-scan may be required" message.
- **Debug:** toggle AI Vision, collider view, world axes, tracking status, performance panel.

**Builder rule:** do not create 3D copies of real objects. Real objects stay real. The engine makes semantic metadata and invisible proxy geometry. 3D assets are for virtual content.

### 2.8 Mode: Tiny World

- Fantasy: a small robot/creature on the desk treats real objects as terrain.
- Loop: scan, set start/goal, move or use objects to make a safe route, character traverses, collect/finish.
- Real-object roles: obstacle, platform anchor, cover, goal marker, moving carrier.
- Virtual mechanics: jump pads, bridge pieces, coins/energy, hazards, checkpoints.
- **Key demonstration:** move a tracked physical object and the navigable space updates without restarting the level.
- Scope control: horizontal-plane navigation + dynamic obstacles first. No free-climbing on arbitrary 3D meshes unless the core is already stable.

### 2.9 Mode: Reality Defense

- Player places a virtual Core on a detected surface.
- Enemies spawn from one or more virtual portals and move toward the Core.
- Towers go on surfaces or bind to tracked real objects.
- Real objects act as dynamic blockers/cover via proxy colliders projected into the navigation field.
- Moving a real barrier updates enemy routing. If live NavMesh rebuild is too expensive, use a grid/A* field or NavMeshObstacle carving.
- Win: survive N waves. Lose: Core health reaches zero.
- In-session progression: currency from kills, tower purchase/upgrade. Content stays small: 3 tower types, 3 enemy types, 5 waves.

### 2.10 Mode: Reality Puzzle

- Categories: find an object, move an object, create a spatial relation, open a route, support/bridge an area, match a semantic property.
- Example: "Put a book between the robot and the goal." The scene graph checks relation changes.
- Example: "Find something you can drink from." MVP uses supported semantic classes. Open-vocabulary/VLM is STRETCH.
- Example: "Clear the route." Move a detected obstacle until the planner reports a valid path.
- Each puzzle has a **deterministic rule evaluator**. A generative model MUST NOT decide win/lose in the core version.
- Hints and a debug explanation in AI Vision show which rule is unsatisfied.

### 2.11 Progression and scoring

- No accounts. Progress is local.
- Tiny World: stars/energy for time, collectibles, resets used.
- Reality Defense: wave reached, Core health, score, tower efficiency.
- Reality Puzzle: completed puzzles, hints used, completion time.
- Free Builder: no score. Saved creations are the reward.
- Achievements are optional polish, not sprint-critical.

### 2.12 Visual, audio, UX

- Clean stylized sci-fi/miniature look so virtual content stays readable on unpredictable backgrounds.
- Outlines, drop shadows/contact indicators, simple emissive accents separate virtual from camera feed.
- Detection overlays show only during scan/debug or when confidence is uncertain. Normal play MUST NOT look like a computer-vision demo.
- Audio: UI feedback, scan lock, bound/unbound, tower fire, hit/goal, puzzle success/fail, optional ambient loop.
- Onboarding: visual arrows and 1-2 sentence prompts. No long text while the user holds the phone.

### 2.13 Settings

| Setting | Options |
|---------|---------|
| Performance preset | Battery Saver / Balanced / Quality. Changes detector frequency, render scale, effects, collider update rate. |
| ML confidence threshold | Simple slider with safe default. Advanced option hidden behind Developer/AI Vision. |
| AI Vision | Off / Labels / Labels+IDs / Full proxies+timings |
| Depth/occlusion | Auto / On / Off when supported |
| Hand tracking | On/Off. Touch remains fallback. |
| Audio | Master, SFX, music/ambient |
| Accessibility | Text size, reduce motion, high-contrast UI outlines, haptics on/off |
| Reset | Tutorials, settings, saved creations/progress, each separately |

---

## 3. Content limits

| Area | Must-have | STRETCH (locked until Sprint 5 exit gate) |
|------|-----------|-------------------------------------------|
| Perception | Controlled classes, stable IDs, depth-assisted 3D position | Open-vocabulary/VLM, re-identification embeddings |
| Geometry | Box/capsule/convex proxies, plane-aware positioning | Dense per-object meshes |
| Interaction | Touch, physical movement, virtual-real collision | Complex hand gestures, two-hand manipulation |
| Builder | Place/edit/bind/save basic props | Asset marketplace, procedural generation |
| Tiny World | One polished tutorial mission + collectibles | Multiple campaigns, climbing arbitrary objects |
| Defense | 3 towers, 3 enemies, 5 waves, dynamic barriers | Boss AI, dozens of upgrades |
| Puzzle | 6 deterministic puzzles | Natural-language puzzle generation |
| Persistence | Local settings/progress/Builder slots | Cloud sync/accounts |
| Platform | Android reference device, plus iOS (ARKit) support per section 2.3a | Full iOS feature parity on non-LiDAR iPhones for depth-dependent features |
| Presentation | AI Vision + measured evaluation | Remote dashboard/telemetry |

Detector classes: 10 to 20 supported. Prioritize bottle, cup, book, box, chair, laptop, backpack, table-adjacent objects.

Asset kit minimum: 1 hero robot, 3 enemies, 3 towers, 8 to 12 Builder props, 3 to 5 VFX, portal/core, UI icon set, environment indicators. Use primitives and editor-generated placeholders until mechanics are locked. Log licenses in `Docs/THIRD_PARTY_ASSETS.md`.

---

## 4. Seminar framing

Research question: can a mobile AR system combine on-device machine perception, persistent object tracking and depth-assisted proxy geometry to turn a previously unknown physical tabletop into a dynamically editable game world in real time?

Measured: detection quality, track stability (ID switches/losses), position jitter, movement latency, performance by preset, gameplay task success.

Live demo sequence:
1. Open AI Vision in Free Builder, show labels and stable track IDs.
2. Bind a virtual marker/tower to a real book or box, move it, virtual content follows.
3. Drop a virtual ball or show the collision/path gizmo so the moved proxy changes behavior.
4. Launch Tiny World or Reality Defense, move a real obstacle, route changes.
5. Complete one short Reality Puzzle that depends on a relation or path change.
6. End on the performance panel and one slide of results and limitations.

A fallback demo video MUST exist.

---

## 5. Risks

| Risk | Impact | Mitigation |
|------|--------|------------|
| Generic moving-object 3D pose unstable | High | No perfect pose. Depth centroid + extents + supporting-plane orientation, smoothing, hysteresis, restricted object set. |
| Mobile segmentation too slow | High | Smaller model, lower resolution, throttled inference, tracker between detections, detector-only fallback. |
| Depth unavailable/noisy | High | Capability detection, plane-projected 2.5D fallback, low-confidence marking, limit modes if needed. |
| Dynamic NavMesh expensive | High | Obstacle carving or tabletop 2D grid/A*, update changed obstacles only. |
| Track ID switches during hand occlusion | Medium/High | Grace period, motion prediction, appearance cues if needed, binding policy tolerating brief uncertainty. |
| Agents damage Unity scene/assets | High | Editor scripts and prefabs, small PRs, clean-clone tests, independent diff review. |
| Scope explosion | High | Stretch locked until Sprint 5 exit. No multiplayer/cloud/open-vocab dependency. |
| Demo environment fails | Medium | Pre-demo calibration, known objects, controlled lighting, fallback video, offline operation. |
| Asset/license problem | Medium | Track every asset/model, replace unlicensed prototypes before release. |
| Thermal throttling | Medium | Presets, inference rate adaptation, pooled allocations, 10-minute demo target. |

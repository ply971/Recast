# PROJECT_DECISIONS

Decisions that agents must read and never guess. The human fills these in. Agents append entries only when a task says to, with evidence.

## Open decisions (human, before the named task)

| Decision | Needed before | Value | Date | Evidence |
|----------|---------------|-------|------|----------|
| Reference phone (model, Android version, ARCore version) | S1-T04 | Samsung Galaxy A73 5G (Snapdragon 778G). Android and ARCore versions to record from the device in D01. | 2026-09-18 | Owner. ARCore support and Depth API support NOT yet verified on the device. No ToF sensor is listed, so expect depth-from-motion at best. D03 measures it. |
| Reference iPhone (model, iOS version, LiDAR yes/no) | iOS-0 (Sprint 1 exit) | | | |
| Mac with Xcode (macOS and Xcode versions) or a macOS CI runner | S1-T02 (iOS job) | | | |
| Apple Developer account type and iOS distribution route (dev install, ad hoc, TestFlight) | iOS-0 and S6-T06 | | | |
| Depth API supported on reference phone (yes/no) | S1-T04 | | | |
| Unity LTS version | S1-T01 | | | |
| Unity license method for CI | S1-T02 | | | |
| Sprint calendar dates | Sprint 1 start | see SPRINTS.md | | |
| ML runtime (must run on Android AND iOS) | S2-T01 | **Unity Inference Engine 2.6.1** (`com.unity.ai.inference`), ONNX models. Implemented and verified in the editor on a real model. | 2026-09-19 | Chosen by the agent while the owner was away, because it is the only option that runs ONNX on Android and iOS without a native plugin. Reversible: only the Perception assembly depends on it. iOS itself is untested. |
| Chosen detector/segmenter model and license | S2-T01 | **Pending the phone benchmark.** Candidates: YOLOX-Nano and YOLOX-Tiny, both Apache-2.0. | | Follow Docs/MODEL_BENCHMARK.md. Both models are in the dev APK. |
| Hand tracking provider (or "interface + mock only") | S3-T05 | **Interface + mock only** for now. The Hand tracking setting is greyed out because no provider reports support. | 2026-09-29 | ARCore has no hand tracking, and no hand SDK or model is in the project. A candidate (for example a small hand-landmark ONNX model on the existing Inference Engine) needs a licence and size review and a stability run on the A73 before it is added (CLAUDE.md: no dependency without justification). Touch covers every interaction. Hand gestures plug in behind `IHandPoseProvider`; confidence hysteresis, debounce and cancel-on-dropout are already implemented and tested. Chosen by the agent. |
| Navigation method (NavMesh obstacles vs grid/A*) | S4-T03 | **2D grid with A\* over the primary surface** (2.5 cm cells, line-of-sight smoothing). Phone timing still to confirm in D06. | 2026-09-29 | Measured outside Unity (.NET 10, desktop CPU, 4 m x 4 m field, 160 x 160 cells, 12 obstacles): moving one obstacle 0.003 ms, worst-case corner-to-corner search 0.5 ms Release / 1.8 ms Debug, 0 bytes allocated per search. In the Unity editor on the same scene (12 obstacles, one moving, 4 m x 4 m): NavMesh full build 13.1 ms, NavMesh update after one move 6.1 ms, NavMesh path 0.02 ms; grid restamp 0.03 ms, grid worst-case search 1.7 ms. Movement events dominate on a tabletop, so the grid's cheap updates win; searches are rare and budgeted. Phone numbers: not measured. Chosen by the agent; the field sits behind `INavigationField`, so it can be swapped. |
| Balanced preset demo target (FPS, latency, memory) | S6-T01 | | | |
| Feature/content lock date and commit | S6-T05 | | | |

## Standing decisions

- **Models:** use pretrained small models. Fine-tune only if a needed class (for example box) is missing. Record the licence in the model card. (2026-09-18, owner)
- **Platforms:** Android only for the seminar. iOS is deferred until after the seminar. Code stays platform-neutral. (2026-09-18, owner)
- **Unity version:** 6000.3.24f1 with Android Build Support, SDK, NDK and OpenJDK, installed in `D:\Unity\Editors`. Chosen as the newest LTS from the Hub release list (not verified against Unity's site). Owner to confirm.

- **Frame preprocessing:** letterbox, not stretch. On the same photo, YOLOX-Nano scored 0.71 and 0.75 letterboxed and clearly lower stretched (asserted in a test). The AR frame source pads a grey square. (2026-09-19, measured)
- **Model files:** not in git. `Tools/install-models.ps1` downloads them with hash checks into a gitignored Resources folder, and they are bundled into the APK. (2026-09-19)

## Decision log

Append newest at the bottom. Format: date, decision, reason, who decided.
- 2026-09-29: Navigation provisionally uses a tabletop grid with A* instead of runtime NavMesh. Reason: grid restamp and search measured well inside a frame, no new package, and updates touch only the moved object's cells. Pending: phone timing. Agent.
- 2026-09-29: In-editor comparison ran: NavMesh update 6.1 ms per moved obstacle against 0.03 ms for the grid. Grid confirmed. Agent.
- 2026-09-29: Hand tracking ships as interface plus mock only. Reason: no provider in the project and none verified on the reference phone; touch covers every interaction. Revisit before the hand-ball feature (PROJECT_SPEC.md section 2.7a). Agent.
- 2026-09-29: Added the editor-only tool "MCP for Unity" (com.coplaydev.unity-mcp v10.0.0, MIT) so the agent can drive the editor, read the console and take screenshots. It is not used by runtime code. Also enabled AR Foundation XR Simulation for the Standalone target so AR flows run in the editor; Android still uses ARCore only. Owner approved.
- 2026-10-03: Object tracking separates existence from geometry (tasks S3-T09, S3-T10, S3-T11). Reason: one "confidence" number stood for detector belief, 3D accuracy and existence at once. Without depth a 0.55 detection entered at 0.55 x 0.35 = 0.19, below the 0.2 proxy threshold, so it could never get a collider. Each missed update multiplied by 0.92, about x0.56 per second at 7 Hz, so a 1 to 2 s miss during a hand move removed the collider. SimLab measured it: a cup at 0.27 before a 16 cm move and 0.08 after, with no proxy. Decisions: (1) public contracts change additively: tracks and entities gain existence (log-odds) and covariance, ObjectObservation3D gains uncertainty, and `confidence` stays as a read-only value derived from the new state; (2) ARCHITECTURE.md section 7: missing depth widens covariance and never lowers existence; (3) section 8: a track is Lost on evidence of absence or after a long unseen timeout (default 60 s), and between 10 s and that timeout it is Dormant, keeps its proxy marked stale, and can be reacquired, so looking away never removes proxies; (4) `TrackingModel = Legacy` keeps the old section 7/8 behaviour exactly, for A/B in SimLab; (5) the work is split into S3-T09 (existence model, collider hysteresis, the switch), S3-T10 (world-space association) and S3-T11 (multi-view 3D estimator). Source: research report of 2026-10-03 and the S3-T08 SimLab D04 run. Owner approved.
- 2026-10-03: S3-T07 and S3-T08 merged to main (locally, not pushed) before device evidence, at the owner's request. D04, D05, D06 and D20 remain not verified on device. Owner.
- 2026-10-04: `TrackingModel` defaults to WorldSpace, and S3-T10 is merged to main (locally, not pushed). Reason: in the owner's A/B on the Galaxy A73 (build a1cd821), WorldSpace was clearly better than Legacy. Cup in front of bottle, cup removal and ball-on-cup passed; labels still moved a little during look-away and slides. Legacy also lost every track for stretches, which WorldSpace never did. Legacy stays selectable from the debug overlay, and saved settings keep their value. The evidence is the owner's observation plus totals in the session log, not a measured per-object ID score. Owner.
- 2026-11-17: Ship plan (Docs/SHIP_PLAN.md). Finish in two weeks, by 2026-12-01. Real objects enter the game from printed marker cards (AR Foundation image tracking) and tap-to-mark blocks, not from the ML detector. The ML code stays, off in gameplay by default, as an optional AI Vision demo. Modes: Free Builder, Tiny World, Reality Defense. Reality Puzzle, the Sprint 6 detector evaluation, S3-T11 and the hand-ball stretch are cut. Reason: phone perception stayed unreliable on the A73, and the deadline. Owner.
- 2026-11-17: Reality Defense, fully blocked route (S7-T03). An enemy with no route to the Core waits and re-plans, as decided on 2026-11-04, but after 6 s without a route it launches itself at the Core and counts as a leak. It still never walks through or damages a real object. Reason: a wall of real objects should buy time to zap and build, not win the game alone. The task wording (attack the nearest blocking proxy) was simplified to this because the game cannot damage a real object. Agent.

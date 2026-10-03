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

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
| ML runtime (must run on Android AND iOS) | S2-T01 | | | Evidence it runs on both |
| Chosen detector/segmenter model and license | S2-T01 | | | Benchmark of two models on the phone |
| Hand tracking provider (or "interface + mock only") | S3-T05 | | | |
| Navigation method (NavMesh obstacles vs grid/A*) | S4-T03 | | | S3-T06 profiling numbers |
| Balanced preset demo target (FPS, latency, memory) | S6-T01 | | | |
| Feature/content lock date and commit | S6-T05 | | | |

## Standing decisions

- **Models:** use pretrained small models. Fine-tune only if a needed class (for example box) is missing. Record the licence in the model card. (2026-09-18, owner)
- **Platforms:** Android only for the seminar. iOS is deferred until after the seminar. Code stays platform-neutral. (2026-09-18, owner)
- **Unity version:** 6000.3.24f1 with Android Build Support, SDK, NDK and OpenJDK, installed in `D:\Unity\Editors`. Chosen as the newest LTS from the Hub release list (not verified against Unity's site). Owner to confirm.

## Decision log

Append newest at the bottom. Format: date, decision, reason, who decided.

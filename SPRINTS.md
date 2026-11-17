# SPRINTS

> **Ship scope (2026-11-17).** [Docs/SHIP_PLAN.md](Docs/SHIP_PLAN.md) overrides this plan where they differ: real objects come from marker cards and tap-to-mark instead of ML, ML is optional, and Reality Puzzle is cut.

Six sprints, two weeks each. Compressing is allowed. Merging or skipping an exit gate is not.

## Calendar (fill in at kickoff)

| Sprint | Start | End | Reference phone build hash at exit | Gate passed (date) |
|--------|-------|-----|------------------------------------|--------------------|
| 1 | | | | |
| 2 | | | | |
| 3 | | | | |
| 4 | | | | |
| 5 | | | | |
| 6 | | | | |

## Rules

- One task at a time per primary agent. Each task has its own branch and PR.
- A task starts only when its dependencies are merged.
- Human device tests are mandatory for every hardware-affecting task and at every sprint exit.
- Sprint 2 exit gate is hard. If tracking and the 3D proxy are not reliable, do not start game features.
- Stretch items stay locked until the Sprint 5 exit gate passes.
- Sprint 6 is fixes, measurement and packaging only. No new features.

## iOS checkpoints

**Status (owner decision, 2026-09-18): Android only for the seminar. All iOS checkpoints below are deferred until after the seminar.** No Mac, iPhone, macOS CI job or iOS build is required before then, and no sprint gate depends on iOS. The platform-neutral coding rules still apply now so iOS can be added later without a rewrite.

Android stays the reference platform and every sprint gate is passed on it first. When iOS work resumes, it is validated at these checkpoints. The schedule is a proposal.

| Checkpoint | When | What runs on the reference iPhone |
|------------|------|-----------------------------------|
| iOS-0 | Sprint 1 exit | Xcode project builds on a Mac. App installs. Menu works. D01 scan and place, D09 permission flow |
| iOS-1 | Sprint 2 exit | D02 tracking, D03 3D proxy (with and without LiDAR depth), D21 inference soak |
| iOS-2 | Sprint 3 exit | Signature demo D04, D05, D06 |
| iOS-3 | Sprint 5 exit | All four modes playable, D16 mode switches |
| iOS-4 | Sprint 6 | D07, D08, D18, D19 on iOS, plus TestFlight or install route verified |

Prerequisites the human must arrange before iOS-0: a Mac with Xcode, an iPhone (note whether it has LiDAR), an Apple ID, and a paid Apple Developer account if you need installs beyond short-lived development builds. Record them in `Docs/PROJECT_DECISIONS.md`.

If the Mac or iPhone is not available at a checkpoint, iOS work is deferred but not dropped. The compile check on CI and the platform-neutrality rules still apply.

## Dependency table

| Task | Depends on |
|------|-----------|
| S1-T01 | none |
| S1-T02 | S1-T01 |
| S1-T03 | S1-T01 |
| S1-T04 | S1-T01, S1-T03 |
| S1-T05 | S1-T02, S1-T04 |
| S2-T01 | S1-T04, S1-T05 |
| S2-T02 | S2-T01 |
| S2-T03 | S2-T01 |
| S2-T04 | S2-T03, S1-T04 |
| S2-T05 | S2-T03, S2-T04 |
| S2-T06 | S2-T01, S2-T03, S2-T04, S2-T05 |
| S3-T01 | S2-T03, S2-T04 |
| S3-T02 | S3-T01 |
| S3-T03 | S3-T02 |
| S3-T04 | S3-T03 |
| S3-T05 | S1-T03, S3-T01 |
| S3-T06 | S3-T03 |
| S4-T01 | S3-T04, S3-T05 |
| S4-T02 | S4-T01 |
| S4-T03 | S3-T06 |
| S4-T04 | S4-T03 |
| S4-T05 | S4-T01, S4-T04 |
| S5-T01 | S3-T06 |
| S5-T02 | S5-T01, S3-T04 |
| S5-T03 | S3-T01, S3-T06 |
| S5-T04 | S5-T03 |
| S5-T05 | S4-T05, S5-T02, S5-T04 |
| S6-T01 | all prior sprints |
| S6-T02 | S6-T01 |
| S6-T03 | S6-T02 |
| S6-T04 | S6-T01 |
| S6-T05 | S6-T03 |
| S6-T06 | S6-T04, S6-T05 |

Note: the source lists S2-T02 (model evaluation) after S2-T01 but also says to benchmark two small models on the phone at Sprint 2 kickoff. Do both: benchmark first, then record the choice in `Docs/PROJECT_DECISIONS.md` before S2-T01 loads a model.

---

## Sprint 1: Foundation and AR vertical slice

**Goal:** a reproducible Unity project, Android build pipeline, app shell and the smallest AR interaction. No ML. If this sprint is unstable, later sprints collapse.

**Exit evidence:** clean clone, CI tests, Android build. On phone: main menu opens, a mode shell launches the AR camera, a plane is found, a virtual cube is placed, pause and back work.

| Task | Title | Agent |
|------|-------|-------|
| [S1-T01](TASKS/S1-T01.md) | Repository, version pinning, project bootstrap | Primary |
| [S1-T02](TASKS/S1-T02.md) | CI and quality gates | Primary + reviewer |
| [S1-T03](TASKS/S1-T03.md) | App state machine and main menu | Primary |
| [S1-T04](TASKS/S1-T04.md) | AR session, permissions, plane placement | Primary |
| [S1-T05](TASKS/S1-T05.md) | Diagnostics skeleton | Primary |

**Exit gate:** Sprint 1 device acceptance checklist in [ACCEPTANCE_TESTS.md](ACCEPTANCE_TESTS.md) passes. Device tests D01 and D09.

Suggested order: T01, then T02 and T03 in parallel branches (merge one at a time), then T04, then T05.

---

## Sprint 2: Perception, tracking and AI Vision

**Goal:** camera frames become stable semantic object tracks with a debug proxy at the estimated 3D position. Gameplay stays minimal.

| Task | Title | Agent |
|------|-------|-------|
| [S2-T01](TASKS/S2-T01.md) | Frame acquisition and inference pipeline | ML/Unity |
| [S2-T02](TASKS/S2-T02.md) | Object-class MVP and evaluation harness | ML |
| [S2-T03](TASKS/S2-T03.md) | Persistent 2D tracking | Primary |
| [S2-T04](TASKS/S2-T04.md) | Depth-assisted 3D fusion | Primary |
| [S2-T05](TASKS/S2-T05.md) | AI Vision debug mode | Primary |
| [S2-T06](TASKS/S2-T06.md) | Correct perception clock origin (device bug follow-up) | Primary + QA |

**Exit gate (must work before Sprint 3):** point at a supported object, it gets a stable track ID, a 3D debug proxy appears at an approximately correct world position, the camera moves and the proxy stays associated. Device tests D02, D03, D21.

S2-T06 corrects the negative latency found during the first phone run. Add D23 to its retest; passing clock checks alone does not clear the tracking/alignment gate.

Kickoff action: benchmark two small object models on the actual phone. Choose by measured latency.

---

## Sprint 3: Reality Engine, dynamic proxies and interaction

**Goal:** persistent game entities. Prove the core differentiator: moving a real object moves its gameplay proxy and changes virtual interaction.

| Task | Title | Agent |
|------|-------|-------|
| [S3-T01](TASKS/S3-T01.md) | World model and entity registry | Primary |
| [S3-T02](TASKS/S3-T02.md) | Dynamic proxy/collider generation | Primary |
| [S3-T03](TASKS/S3-T03.md) | Real-object movement propagation | Primary |
| [S3-T04](TASKS/S3-T04.md) | Binding virtual content to real entities | Primary |
| [S3-T05](TASKS/S3-T05.md) | Unified interaction input (touch + optional hand) | Primary |
| [S3-T06](TASKS/S3-T06.md) | Navigation obstacle adapter | Primary |

**Exit gate (signature demo):** place a virtual ball or robot path near a real book, move the book, the same tracked entity and invisible collider move, the virtual interaction or path changes. Device tests D04, D05, D06, D20.

---

## Sprint 4: Free Builder and Tiny World

**Goal:** the first two complete player-facing experiences using only shared Reality Engine APIs. Game-specific detection or tracking code is a blocker.

| Task | Title | Agent |
|------|-------|-------|
| [S4-T01](TASKS/S4-T01.md) | Free Builder scene and edit tools | Primary |
| [S4-T02](TASKS/S4-T02.md) | Builder local save/load | Primary |
| [S4-T03](TASKS/S4-T03.md) | Tiny World character controller | Primary |
| [S4-T04](TASKS/S4-T04.md) | Tiny World tutorial objective | Primary |
| [S4-T05](TASKS/S4-T05.md) | Audio/VFX/UI pass | Primary + reviewer |

**Exit gate:** Builder is usable. Tiny World tutorial is complete using dynamic real-object state. Device tests D10, D11, D12, D13.

---

## Sprint 5: Reality Defense and Reality Puzzle

**Goal:** the remaining two games. Prove the shared engine supports several genres. Content stays deliberately small.

| Task | Title | Agent |
|------|-------|-------|
| [S5-T01](TASKS/S5-T01.md) | Reality Defense core loop | Primary |
| [S5-T02](TASKS/S5-T02.md) | Defense towers and real-object tactics | Primary |
| [S5-T03](TASKS/S5-T03.md) | Puzzle framework and deterministic rule engine | Primary |
| [S5-T04](TASKS/S5-T04.md) | Reality Puzzle content | Primary |
| [S5-T05](TASKS/S5-T05.md) | Cross-mode UX and persistence | Primary |

**Exit gate:** both games playable end to end with scoring or completion, using the shared engine only. Device tests D14, D15, D16. Passing this gate unlocks stretch items.

---

## Sprint 6: Hardening, evaluation and final delivery

**Goal:** stop adding features. Measure, optimize, fix, document, package.

| Task | Title | Agent |
|------|-------|-------|
| [S6-T01](TASKS/S6-T01.md) | Performance profiling and budgets | Primary + reviewer |
| [S6-T02](TASKS/S6-T02.md) | Robustness and recovery | Primary |
| [S6-T03](TASKS/S6-T03.md) | Full regression and soak suite | QA/review + primary |
| [S6-T04](TASKS/S6-T04.md) | ML/AR evaluation for seminar | ML + technical lead |
| [S6-T05](TASKS/S6-T05.md) | Final UX/polish and content lock | Primary |
| [S6-T06](TASKS/S6-T06.md) | Release packaging and seminar demo kit | Technical lead + primary |

**Exit gate:** performance tuned, bugs closed, 20-minute soak passes, metrics documented, release APK and presentation-ready demo complete. Device tests D07, D08, D17, D18, D19.

---

## Immediate next actions

1. Choose the reference Android phone. Confirm ARCore and Depth API support.
2. Freeze the deadline. Fill in the calendar above.
3. Create the Git repo, protect `main`. AGENTS.md, CLAUDE.md and the docs are already in this pack.
4. Create issues S1-T01 to S1-T05 from the task files.
5. Assign one primary agent and one independent reviewer. Do not rotate agents randomly mid-task.
6. Build and install the Sprint 1 vertical slice before spending any time on ML model selection.
7. At Sprint 2 kickoff, benchmark two small object models on the phone. Choose by measured latency, not hype.

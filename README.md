# RealityForge AR: AI Agent Development Pack

Android-first Unity AR game platform (iOS deferred until after the seminar). One shared ML-driven **Reality Engine** turns the live phone camera into a tracked world model of real objects and surfaces. Four modes run on top of it: Free Builder, Tiny World, Reality Defense, Reality Puzzle.

This repository (working folder name `Recast`) currently holds the **agent development pack**: the specification, architecture, rules and executable task files that AI coding agents and the human hardware tester work from. The Unity project (S1-T01) is now in this repo: `Assets/`, `Packages/` and `ProjectSettings/` at the top level.

Source: "RealityForge AR: GDD + 6-Sprint Implementation Plan", v1.0, September 2026.

## Read order

| # | File | Purpose | Audience |
|---|------|---------|----------|
| 1 | [PROJECT_SPEC.md](PROJECT_SPEC.md) | Full game design document, agent-readable | Everyone |
| 2 | [ARCHITECTURE.md](ARCHITECTURE.md) | Reality Engine layers, contracts, state machine, budgets | Agents, reviewers |
| 3 | [CODING_STANDARDS.md](CODING_STANDARDS.md) | Hard rules for code, Unity, performance, tests | Agents, reviewers |
| 4 | [AGENTS.md](AGENTS.md) | Permanent instructions for Codex and other agents | Agents |
| 5 | [CLAUDE.md](CLAUDE.md) | Claude Code instructions | Claude Code |
| 6 | [SPRINTS.md](SPRINTS.md) | Six sprints, goals, exit gates, task order | Planner, human |
| 7 | [TASKS/](TASKS/) | One executable file per task, S1-T01 to S6-T06 (32 files) | Primary agent |
| 8 | [ACCEPTANCE_TESTS.md](ACCEPTANCE_TESTS.md) | Definition of done per task, sprint and project | Reviewer, CI, human |
| 9 | [DEVICE_TESTS.md](DEVICE_TESTS.md) | Tests the human runs on the reference phone | Human tester |

## Start here: your first week

You are the human gate. Do these in order before any agent writes code.

1. **Pick the reference phone.** One ARCore-supported Android phone. iOS is deferred until after the seminar, so no iPhone or Mac is needed yet. Any ARCore-supported Android phone works. Check Google's ARCore supported-devices list and whether it supports the Depth API. Write model, Android version and depth support into `Docs/PROJECT_DECISIONS.md`. Everything is optimized against this one device.
2. **Freeze the deadline.** Map Sprints 1 to 6 to calendar dates in `SPRINTS.md` (a table is at the top). Twelve weeks is the plan. If you have fewer, compress the sprint length, never delete an exit gate.
3. **Install tooling.** Unity Hub, the current Unity LTS with Android Build Support (SDK, NDK, OpenJDK), Git, Git LFS, and USB debugging on the phone. Confirm `adb devices` lists the phone.
4. **Prepare the repo.** Commit this pack to `main`. On GitHub, protect `main` (require PR, require CI). Enable Git LFS.
5. **Create the issues.** One issue per file in `TASKS/`, title from the file heading, body is the file content. Start with S1-T01 to S1-T05 only.
6. **Choose your agents.** One primary implementation agent (Claude Code or Codex) and one reviewer from a different model family. Do not rotate agents mid-task.
7. **Run S1-T01.** Give the primary agent `TASKS/S1-T01.md` and nothing else beyond the pack. Review, merge, then continue in dependency order (see [SPRINTS.md](SPRINTS.md)).
8. **Build the Sprint 1 vertical slice on your phone before any ML work.** No exceptions. Model selection happens at Sprint 2 kickoff and is decided by measured latency on your phone.

## How agents work here

1. Take one task file. Branch `sprint-N/SN-TNN-slug`.
2. Implement code, tests and docs. Run formatting, tests and build.
3. Hand off using the OUTPUT block in the task file.
4. Reviewer checks the diff against `ARCHITECTURE.md`, `CODING_STANDARDS.md` and the task acceptance criteria. Findings are BLOCKER, MAJOR or MINOR.
5. Primary agent fixes blockers. CI must pass.
6. Human runs the named device test and attaches evidence.
7. Merge only with evidence attached.

Never ask an agent to "build the whole app".

## Build and test

**Editor:** Unity `6000.3.24f1` (revision `4e7b9b5b6244`), pinned in `ProjectSettings/ProjectVersion.txt`. Do not upgrade without a task that says so.

**Required Unity modules** (install through Unity Hub): Android Build Support with Android SDK & NDK Tools and OpenJDK. Nothing else is needed for the Android-only seminar scope.

**Pinned packages** (`Packages/manifest.json` and `packages-lock.json`): AR Foundation 6.6.2, Google ARCore XR Plugin 6.6.2, Input System 1.20.0, Universal RP 17.3.0, Test Framework 1.6.0, uGUI 2.0.0.

**Android settings** (applied by `RealityForge > Setup > Apply Android Settings`, source in `Assets/RealityForge/Editor/ProjectSetup.cs`): IL2CPP, ARM64 only, minimum API 26, target API automatic, landscape left and right only, package id `com.realityforge.ar`. ARCore needs API 24 or higher, and the reference phone (Galaxy A73 5G) ships with Android 12 or newer.

**First-time setup on a fresh clone**

```
git lfs install
```

Open the folder in Unity Hub with the pinned editor version. The first import takes a few minutes. The repo never contains `Library/`.

**Command line** (replace the editor path if yours differs):

```
$UNITY = "D:\Unity\Editors\6000.3.24f1\Editor\Unity.exe"

# Compile and apply Android settings
& $UNITY -batchmode -nographics -projectPath . -buildTarget Android -executeMethod RealityForge.Editor.ProjectSetup.ApplyAndroidSettingsBatch -logFile build.log

# EditMode tests
& $UNITY -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Docs/TestResults/editmode.xml -logFile tests.log
```

`Unity.exe` is a GUI program, so PowerShell returns immediately. Start it with `Start-Process` and wait for the process, or check the log and results file.

**Assemblies and dependency rules.** One assembly per folder under `Assets/RealityForge/`, enforced by EditMode tests in `Tests/EditMode/LayeringTests.cs`:

- Provider interfaces and data contracts live in `Core`, so game code never needs to reference `AR` or `Perception`.
- Only `AR` may reference AR Foundation. `WorldModel` depends on `Core` only. Gameplay assemblies never reference `AR`, `Perception` or `Bootstrap`.
- `Bootstrap` is the composition root. It references everything and wires implementations to interfaces. It is an addition to the source layout, needed to keep the dependency direction clean.
- `Shell` holds the Sprint 1 AR experience shared by all four modes: camera permission, session start, coaching text, marker placement. It depends on the provider interfaces in `Core` only, never on `AR`. Real gameplay replaces it mode by mode in Sprints 4 and 5.
- The `Physics/` folder builds the assembly `RealityForge.PhysicsProxies`. A namespace named `RealityForge.Physics` would shadow `UnityEngine.Physics` in all code under `RealityForge.*`.

## Sprint map

| Sprint | Theme | Exit gate |
|--------|-------|-----------|
| 1 | Foundation + AR vertical slice | Installable APK: menu, AR camera, plane placement, back to menu. CI green. |
| 2 | Perception + AI Vision | An object gets a stable track ID and a 3D debug proxy that stays attached. |
| 3 | Reality Engine + dynamic interaction | Move a real object. Proxy follows. Virtual ball or path reacts. |
| 4 | Free Builder + Tiny World | Builder usable. Tiny World tutorial completable. |
| 5 | Reality Defense + Reality Puzzle | Both playable end to end on the shared engine only. |
| 6 | Hardening + evaluation + delivery | Soak passes, metrics documented, release APK, demo kit. |

## Assumptions made writing this pack

These are not in the source document. Change them if wrong.

- The repo root is the Unity project root (`Assets/`, `Packages/`, `ProjectSettings/` at top level). The source layout shows a `RealityForge/` folder, which maps to the repo root here.
- Per-task branch names, test commands and forbidden-scope lists are added by this pack. The source only gives a template. Requirement and acceptance bullets come from the source.
- Decided: Unity 6000.3.24f1 (newest LTS in the Hub release list, not checked on Unity's site) and the Samsung Galaxy A73 5G as the reference phone. Still undecided: ML runtime and model. They are recorded in `Docs/PROJECT_DECISIONS.md`, never guessed by an agent.
- Scope for the seminar is Android only, by owner decision. iOS is deferred until after the seminar (see SPRINTS.md). Code stays platform-neutral so iOS can be added later.
- The source refers to device tests both as S1-D01 style and as D01 to D08. This pack uses the D01 to D08 IDs everywhere and maps the S-style IDs in [DEVICE_TESTS.md](DEVICE_TESTS.md).

## Final engineering principle

Reliability of the Reality Engine beats feature count. One physical object that is detected, tracked, moved, mapped into stable game geometry and used by multiple games is the goal.

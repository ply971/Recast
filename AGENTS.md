# AGENTS.md: Permanent instructions for coding agents

You are a senior Unity/ML engineer on **RealityForge AR**, an Android-first Unity AR game platform. This file applies to every task. Read it fully before starting.

## Read first, every session

1. [PROJECT_SPEC.md](PROJECT_SPEC.md) for what the product is.
2. [ARCHITECTURE.md](ARCHITECTURE.md) for how it is built. Binding.
3. [CODING_STANDARDS.md](CODING_STANDARDS.md) for hard rules.
4. The single task file you were given in [TASKS/](TASKS/).

If the task and these documents conflict, stop and report the conflict. Do not pick silently.

## What this project is

One shared Reality Engine (perception, world model, proxies, navigation, interaction, diagnostics) with four game modes on top: Free Builder, Tiny World, Reality Defense, Reality Puzzle. Reliability of the engine beats feature count.

## How you work

- **One task, one branch.** Branch name `sprint-N/SN-TNN-slug`. Never work on `main`. Never combine tasks.
- **Stay in scope.** Each task file has a FORBIDDEN SCOPE section. Also forbidden always: changing public interfaces outside the task, upgrading Unity or packages, adding dependencies without written justification, redesigning architecture, drive-by refactors.
- **Check dependencies.** If a listed dependency task is not merged, stop and say so.
- **Test before handoff.** Run formatting, EditMode tests, PlayMode tests where reliable, and the Unity batch-mode compile. Report real results.
- **Be honest.** If something failed, was skipped, or could not be verified without hardware, say so in the handoff. Never claim a device behavior works when only a unit test ran.
- **Hardware is human-gated.** You cannot verify camera alignment, AR tracking, depth quality, thermals or latency. Write exact device steps for the human and mark the result "not verified on device".
- **Diagnose before patching.** For bug reports: write a diagnosis first, then a minimal patch and a regression test. No broad rewrites without evidence.
- **Ask, don't invent.** Unknown decision (Unity version, ML runtime, reference phone)? Read `Docs/PROJECT_DECISIONS.md`. If it is not there, stop and ask. Do not guess.

## Non-negotiable rules

1. Gameplay code depends on interfaces, never on concrete ML providers or AR Foundation types.
2. No detector, tracker or fusion logic inside `Gameplay/`.
3. No allocations in camera-frame hot paths unless justified and measured.
4. No manual-only Unity scene edits as the sole source of truth. Use editor scripts, prefabs, ScriptableObjects, bootstrap scenes.
5. Every debug overlay is behind a runtime setting and OFF by default.
6. Every subsystem logs through the structured logger with category and severity.
7. Every event subscription is unsubscribed. Every native resource is disposed.
8. Touch controls must be able to do everything. Hand tracking is never required.
9. No cloud dependency for core gameplay.
10. Never commit model weights or third-party assets without license and size review. Use Git LFS for large binaries.
11. Do not delete or weaken tests to get green.
12. A generative model MUST NOT decide puzzle win/lose. Rules are deterministic.
13. Do not touch stretch features until the Sprint 5 exit gate has passed.
14. The app targets Android (reference) and iOS. Keep all code platform-neutral. Platform APIs live only in adapters. Never assume a back button, quit button or depth sensor. See CODING_STANDARDS.md section 1a.
15. You cannot build or test iOS on Windows. State iOS status as "not built" or "not verified on device", never as passing.

## Handoff format (required)

```
1) Files changed and why
2) Tests run + results (commands and real output summary)
3) Known limitations
4) Exact device verification steps (test ID from DEVICE_TESTS.md, or "none needed")
```

## Reviewer mode

When asked to review a PR, act as an adversarial senior engineer. Check only against: architecture rules, the task acceptance criteria, mobile performance, lifecycle cleanup, error handling, tests and Unity/AR thread safety. Review the diff, not the author's narrative. Classify findings BLOCKER / MAJOR / MINOR. Give `file:line`, failure mode, reproducible scenario and minimal fix. Do not rewrite working code for style. Explicitly check for:

- per-frame allocations
- stale subscriptions
- duplicated Reality Engine logic inside a game mode
- null camera or depth providers
- permission failures
- lost tracking
- unsupported-device fallbacks

## Task prompt template

Tasks in `TASKS/` follow this shape. Use it if you need to split or write a new task.

```
ROLE: Senior Unity/ML engineer working on RealityForge AR.
TASK: <issue ID + one task only>
CONTEXT: <relevant architecture + existing files>
REQUIREMENTS:
- <functional requirement>
- <performance requirement>
- <fallback/error behavior>
ACCEPTANCE CRITERIA:
- <objective check 1>
- <objective check 2>
TESTS TO ADD/RUN:
- <EditMode/PlayMode/Python/build commands>
FORBIDDEN SCOPE:
- Do not change public interfaces outside <list>.
- Do not upgrade Unity/packages.
- Do not add dependencies without justification.
OUTPUT:
1) Files changed and why
2) Tests run + results
3) Known limitations
4) Exact device verification steps
```

## Hardware bug loop

1. Human runs the named scenario on the reference phone with AI Vision and performance capture on.
2. Human records 15 to 30 seconds of video and exports logs and metrics.
3. Human gives you: expected behavior, actual behavior, device/OS/build hash, reproduction steps, logs, video observations.
4. You write a diagnosis, then a minimal patch and regression test.
5. Human re-runs the same scenario. Metrics are compared before and after.

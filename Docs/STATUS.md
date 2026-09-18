# Project status

Last updated: 2026-09-19. Branch `main`. Android only for the seminar. iOS deferred.

## Where we are

**Sprint 1 (foundation and AR vertical slice): all five tasks are implemented and merged.** Every automated gate passes. The behaviour that needs a phone is **not verified on a device yet** and is listed in [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md).

| Task | What it is | Automated result | Device result |
|------|-----------|------------------|---------------|
| S1-T01 | Unity project, packages, assemblies, layering tests | Compiles, clean-copy import unchanged | Not needed |
| S1-T02 | CI workflows, format check, build script, build hash | Format check and failing-test exit code verified locally. GitHub workflows written, **not run** (no remote, no Unity licence secrets) | APK install pending |
| S1-T03 | App state machine, main menu, settings, back button, mode shells | Unit tests plus 20 enter/exit cycles per route on real scenes, no leaks | Pending |
| S1-T04 | Camera permission, AR session, plane detection, tap to place | Logic unit tested with mocks. Editor run reaches the unsupported screen cleanly. **APK builds** | **Pending, this is the important one** |
| S1-T05 | Structured logger, ring buffer, export, debug overlay, counters | Unit and PlayMode tests | Pending |

Test counts at the last run: 135 EditMode, 11 PlayMode, format check clean.

## What only you can do

1. Plug in the Galaxy A73 5G, install the latest development APK and run the tests in [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md). Steps are in [DEVICE_QUICKSTART.md](DEVICE_QUICKSTART.md).
2. Tell the agent what you saw. The bug report template is at the end of the quickstart.
3. Decide whether to give the repo a GitHub remote. CI only runs there. See [CI.md](CI.md) for the secrets and branch protection to set.

## Known gaps and honest caveats

- **Nothing has run on the phone.** The AR camera, tracking, plane detection, permission prompts and touch placement have only been checked through unit tests, an editor run and the APK manifest.
- **The APK is a development build.** It is debuggable and includes the INTERNET permission that Unity adds for profiling. A release build must drop it (S6-T05).
- **Unity licence.** Batch mode logs "Access token is unavailable". Everything worked, but confirm the licence is active by opening the editor once from Unity Hub.
- **The installed editor is 6000.3.24f1.** That is the newest LTS in the Hub's release list. It has not been checked against Unity's website.
- **GitHub Actions is untested.** The workflow files parse as valid YAML and their steps mirror the local commands. Game CI image availability for this exact Unity patch is unconfirmed (see CI.md).
- **Depth API on the A73 is unknown.** It has no time-of-flight sensor. Sprint 2 measures it and falls back to the plane if it is missing.

## Next

Sprint 2 (perception and AI Vision) starts with a model benchmark on the phone. Decisions needed from you before S2-T01: the ML runtime and which two models to benchmark. See `Docs/PROJECT_DECISIONS.md`. The plan says not to start game features until Sprint 2's exit gate passes on the phone.

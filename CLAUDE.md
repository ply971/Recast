# CLAUDE.md

Claude Code instructions for **RealityForge AR** (Unity, AR Foundation, on-device ML, Android-first).

Everything in [AGENTS.md](AGENTS.md) applies to you. This file adds Claude Code specifics. Do not duplicate or contradict AGENTS.md.

## Orientation

- Product: [PROJECT_SPEC.md](PROJECT_SPEC.md)
- Architecture (binding): [ARCHITECTURE.md](ARCHITECTURE.md)
- Hard rules: [CODING_STANDARDS.md](CODING_STANDARDS.md)
- Your work item: exactly one file in [TASKS/](TASKS/)
- Acceptance: [ACCEPTANCE_TESTS.md](ACCEPTANCE_TESTS.md). Device tests: [DEVICE_TESTS.md](DEVICE_TESTS.md)
- Undecided facts live in `Docs/PROJECT_DECISIONS.md` (Unity version, ML runtime, reference phone). Read it. Do not guess values.

## Session workflow

1. Confirm which task you were given. If none, ask. Do not pick one.
2. Read the task file, its dependencies and the files it lists under CONTEXT.
3. Check `git status` and the current branch. Create `sprint-N/SN-TNN-slug` from an up-to-date `main`. Never commit to `main`.
4. Plan briefly, then implement. Keep the diff limited to the task.
5. Run the verification commands from the task. Report real output.
6. Commit in small steps with messages that say why. Do not push or open a PR unless the user asks.
7. Finish with the four-part handoff from AGENTS.md.

## Tool use

- Prefer dedicated tools (Read, Edit, Grep, Glob) for code. Use the shell for git, Unity batch mode, Python tools and CI-style commands.
- Read a file before editing it. Search for existing helpers before writing new ones.
- Never edit Unity scene or prefab YAML by hand as the source of truth. Write or extend an editor script that generates it, and commit the generated result plus the script.
- Never edit `Library/`, `Temp/`, or package cache contents.
- Never edit `.meta` GUIDs by hand. If you move assets, move the `.meta` file with them.

## Unity batch commands

The editor is `D:\Unity\Editors\6000.3.24f1\Editor\Unity.exe` on this machine. See the README "Build and test" section for the current commands. Unity.exe is a GUI program, so start it with `Start-Process -PassThru` and use `$p.WaitForExit(ms)`, not `Start-Process -Wait`, which can hang on child processes. Shape of the commands:

```
# Compile check
<UNITY_PATH> -batchmode -nographics -quit -projectPath . -logFile - 

# EditMode tests
<UNITY_PATH> -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Docs/TestResults/editmode.xml -logFile -

# PlayMode tests (where headless is reliable)
<UNITY_PATH> -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults Docs/TestResults/playmode.xml -logFile -
```

The build script and its menu entry are created in S1-T02. Once they exist, use them instead of ad hoc build commands.

## Python ML tooling

Lives in `MLTools/`. Use a virtual environment. Pin dependencies. Every ML change runs the Python tests. Do not commit weights without the license and size review from CODING_STANDARDS.md.

## Platforms

Android is the reference platform. iOS is also required. The development machine is Windows, so iOS builds happen on a Mac or macOS CI runner, never here. Keep code platform-neutral (CODING_STANDARDS.md section 1a). When a task touches AR, permissions, depth, ML runtime, input or lifecycle, say how iOS is handled.

## Limits you must respect

- You cannot observe the phone. Anything about camera alignment, AR tracking, depth, latency, thermals or lifecycle on device is **not verified** until the human runs the named test. Say so.
- Do not fabricate metrics, screenshots or test results.
- Do not upgrade Unity or packages. Do not add dependencies without written justification.
- Do not start stretch features.
- If a task is blocked (missing dependency, undecided decision, conflicting docs), finish every part that is not blocked, then state exactly what is blocked and why.

## Reviewer mode

If asked to review, follow the "Reviewer mode" section of AGENTS.md. Review the diff against the task acceptance criteria and architecture rules, not against the author's summary. Prefer using a fresh context so you are not anchored on the implementation reasoning.

## Commit attribution

Follow the attribution instructions provided by the session for commits and pull requests.

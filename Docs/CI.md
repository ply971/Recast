# CI and quality gates

## What runs

| Check | Where | Needs Unity licence | Runs on |
|-------|-------|---------------------|---------|
| Format check (`Tools/check_format.py`) | `.github/workflows/ci.yml`, job `format` | No | Every PR and push to `main` |
| MLTools Python tests | `ci.yml`, job `mltools` | No | Every PR. Skips until `MLTools/tests` exists. |
| Unity compile and EditMode tests | `ci.yml`, job `unity-editmode` | Yes | Every PR from a branch in this repo, and pushes to `main` |
| Android development APK | `.github/workflows/android-build.yml` | Yes | Manual and nightly |

PlayMode tests are added to the Unity job when they can run headless reliably. Until then they run nightly or by hand.

## One-time setup (human)

1. **Repository secrets.** Add `UNITY_LICENSE`, `UNITY_EMAIL` and `UNITY_PASSWORD` under Settings, Secrets and variables, Actions. The licence file is produced by the game-ci activation flow (see https://game.ci/docs/github/activation). Without these secrets the Unity jobs fail and only the format and Python jobs are meaningful.
2. **Branch protection on `main`.** Settings, Branches, add a rule for `main`:
   - Require a pull request before merging.
   - Require status checks to pass: `Format check`, `MLTools tests`, `Unity compile and EditMode tests`.
   - Require branches to be up to date before merging.
   - Do not allow bypassing the rules.
   - Block force pushes and deletions.
3. **Git LFS.** Enable LFS for the repository. Run `git lfs install` once per clone.
4. **Runner image.** The workflows use `game-ci` images for Unity `6000.3.24f1`. If that exact patch has no image yet, pick the closest published `6000.3.x` image, update `UNITY_VERSION` in both workflows and record the change in `Docs/PROJECT_DECISIONS.md`.

## Local equivalents

```
python Tools/check_format.py
```

Unity compile and tests: see the README "Build and test" section.

## Development APK

Menu `RealityForge > Build > Development Android APK`, or in batch mode:

```
Unity.exe -batchmode -nographics -projectPath . -buildTarget Android -executeMethod RealityForge.Editor.BuildScript.BuildDevelopmentApkBatch -logFile build.log
```

Output: `Builds/Android/RealityForge-dev-<shortHash>.apk`. The build script writes `Assets/RealityForge/Generated/Resources/BuildMetadata.json` (git commit, version, build date, dirty flag) before building. That folder is gitignored. Runtime code reads it through `BuildMetadata.Current`, and the debug screen shows the short hash.

## Proving the gate works

1. Break a test on a scratch branch, for example change an expected value in `SmokeTests`.
2. Push and confirm the PR check fails and the merge button is blocked.
3. Restore the test and confirm the check passes.

The same idea works locally: the format checker exits 1 on a violation, and Unity's `-runTests` exits non-zero when a test fails.

# S2-T06 handoff: perception clock correction

Implementation commit: `92b8d11`. Branch: `sprint-2/S2-T06-perception-clock`.
Isolated checkout: `D:/Unity/work/recast-s2-t06`. The user's original checkout and open Unity editor were preserved.

## 1) Files changed and why

- `PerceptionDriver.cs`: use Unity uptime instead of restarting a Stopwatch when a mode opens. Camera acquisition, tracking, simulated inputs and pose lookup now share one clock origin.
- `ArFoundationFrameSource.cs`: stamp CPU-image acquisition before conversion so its cost is included in the reported latency.
- `PerceptionPipeline.cs`: document the shared clock requirement without changing public signatures.
- EditMode/PlayMode tests: cover delayed startup, timestamp continuity on mode re-entry, latency and stale-track expiry.
- `TASKS/S2-T06.md`, `SPRINTS.md`, `DEVICE_TESTS.md`, `Docs/MODEL_BENCHMARK.md` and the pending-device checklist: record the diagnosis, scope, metric limitations and D23 retest.

The supplied pre-fix phone log contains `latency_ms=-144620.7`. The new real-scene regression failed against the old code: application time was 17.012 to 17.363 seconds while a track reported 0.222 seconds. This proves the clock-origin mismatch independently of the author's handoff.

## 2) Tests run + results

Unity executable: `D:/Unity/Editors/6000.3.24f1/Editor/Unity.exe`.
Project path: `D:/Unity/work/recast-s2-t06`.
Evidence directory: `D:/Unity/work/s2-t06-evidence` (local, not committed).
Unity was launched with `Start-Process -WindowStyle Hidden` and the following arguments:

```text
-batchmode -nographics -projectPath D:/Unity/work/recast-s2-t06 -runTests -testPlatform PlayMode -testFilter RealityForge.Tests.PlayMode.AiVisionPlayModeTests.DelayedModeEntryAndReentryUseTheCameraClockForTracksAndFusion -testResults D:/Unity/work/s2-t06-evidence/baseline.xml -logFile D:/Unity/work/s2-t06-evidence/baseline.log
-batchmode -nographics -projectPath D:/Unity/work/recast-s2-t06 -runTests -testPlatform PlayMode -testResults D:/Unity/work/s2-t06-evidence/playmode.xml -logFile D:/Unity/work/s2-t06-evidence/playmode.log
-batchmode -projectPath D:/Unity/work/recast-s2-t06 -runTests -testPlatform EditMode -testResults D:/Unity/work/s2-t06-evidence/editmode.xml -logFile D:/Unity/work/s2-t06-evidence/editmode.log
-batchmode -nographics -projectPath D:/Unity/work/recast-s2-t06 -buildTarget Android -executeMethod RealityForge.Editor.BuildScript.BuildDevelopmentApkBatch -logFile D:/Unity/work/s2-t06-evidence/android-build.log
```

| Check | Result |
|-------|--------|
| Pre-fix regression | 1 failed, as expected: wrong clock origin |
| Full PlayMode suite after fix | 18 passed, 0 failed, 0 skipped |
| Full EditMode suite with graphics after fix | 239 passed, 0 failed, 0 skipped, including real-model tests |
| `python Tools/check_format.py` | Passed, 179 files checked |
| `git diff --check` | Passed |
| Android batch compile/APK | Passed: `Build Successful`; APK written with no C# compile errors |
| `adb install -r <apk>` | Success on the reference phone; existing app data preserved |
| `adb shell am start -W -n com.realityforge.ar/com.unity3d.player.UnityPlayerGameActivity` | Status `ok`, cold launch; app process remained running during the startup check |

APK: `Builds/Android/RealityForge-dev-92b8d11+dirty.apk`, 76,523,697 bytes.
SHA-256: `65faad4277be63f05c0d41cbca82c4dc88140bfb38777d725d1d29f43271868a`.
The dirty suffix records build-time generated settings (the existing Android setup applies OpenGL ES 3; the Inference Engine package adds its editor analytics define). Runtime source is commit `92b8d11`; these generated settings are excluded from the code patch.

The captured process-scoped startup log (`device-startup.log`) identifies build `92b8d11+dirty` on the reference A73. No managed or Android fatal exception matched the captured startup window. This is a startup smoke check only; no AR hardware acceptance is claimed. Build-generated tracked settings were restored after packaging, without touching the original checkout.

Packaged manifest checked with SDK 36.0.0 `aapt dump permissions`, `aapt dump badging`, and `aapt dump xmltree <apk> AndroidManifest.xml`: ARM64 only, minimum API 26, target API 36. Platform permissions are CAMERA and INTERNET, plus the app's signature-protected AndroidX receiver permission. The launcher is exported; ARCore's install activity and the AndroidX startup provider are not. The APK is debuggable, as expected for the development build. INTERNET and debugging must be reassessed for the release build; this APK is not release security acceptance. The generated Inference Engine analytics define is referenced in its Editor code, with no matching analytics call found in that package's Runtime source.

Existing model weights and the test photo were copied from the original checkout into ignored folders; no new model or dependency was introduced. The pre-existing `TextureTransform.SetDimensions` deprecation warning remains. Python tests were not run because this task changes no Python code.

## 3) Known limitations

- **Not verified on device.** Automated tests do not establish camera alignment, real tracking quality, depth quality, thermals or physical movement latency. Sprint 2's hardware gate remains open; do not start Sprint 3 gameplay work.
- The metric is acquisition-to-result collection, not sensor exposure-to-result or full movement-to-proxy latency. This patch does not establish capture-aligned depth/pose synchronization.
- Remaining ID churn, inference speed and unexpected AR session restarts need separate evidence and fixes. The existing Reset AR button already clears markers; do not infer a missing clear operation from the handoff alone.
- Security review here is limited to this change and development-build configuration. No new dependencies, network calls or permissions were added by the patch. This is not a full product security certification or a release build.
- iOS: **not built**. GitHub CI: not run during this task. No merge to main was performed.

## 4) Exact device verification steps

Run [D23](../../DEVICE_TESTS.md#d23-perception-clock-continuity), then D21 and D22. Wait 30 seconds in the menu before entering Free Builder; collect at least 30 seconds of logs, return to the menu for 15 seconds, re-enter and repeat. Also background/resume for 10 seconds. Check finite, nonnegative latency and record remaining ID/alignment failures. Test Nano and Tiny separately.

Connected device identified through ADB: Samsung `SM-A736B`, Android 14; ARCore package version `1.56.262080393`. Record the new build hash with phone evidence. ADB connection and app installation are not device acceptance.

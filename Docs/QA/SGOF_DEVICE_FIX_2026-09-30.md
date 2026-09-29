# A73 perception failure and first corrective patch

Worktree: `D:/Unity/work/recast-s3`. Branch: `sprint-3/S3-T01-world-model-registry`.

## 1) Files changed and why

- `e684dd8`: record the failed owner run in `Docs/RESEARCH/PERCEPTION_METHOD.md`, `Docs/MODEL_BENCHMARK.md` and the filtered verbatim log at `Docs/QA/EVIDENCE/2026-09-30-a73-sgof-2d0b5b1.txt`. No still/pan/moving-cup labels were invented.
- `42ed2f9`: `SurpriseGate.cs` now accepts the actual tracker settings and refreshes live observations before their deadline, reserving inference time and a 50 ms frame margin. `PerceptionDriver.cs` wires those settings and uses a 500 ms occlusion grace to accommodate two serial ~170 ms results. The 1.2 s loss timeout is unchanged. Empty views still use the 2 s discovery floor, and the preset ceiling still applies.
- `SurpriseGateTests.cs`: real-tracker regressions for a book, chair and cup at measured 170.1 ms detector delay and 30 Hz render ticks. They check one ID, no false occlusion, the rate ceiling, and normal loss after disappearance.

The owner reports that environment detection did not work. This patch addresses one demonstrated scheduling fault, not every possible detection, camera-alignment, depth or physics fault. The raw data supports a failed acceptance run: the longest Free Builder segment has median logged `infer_ms=170.1`, `hz=1.4`, and 27 new tracks over 60.100 s, with zero confirmed tracks in six of seven samples.

### Second diagnosis: camera mapping

The `42ed2f9` retest showed live detections and available depth in the HUD, but no visible detection outlines in a screenshot. The installed ARCore 6 shader (`ARCoreBackground.shader`, URP vertex path) explicitly samples `mul(float4(u, v, 1, 0), _UnityDisplayTransform).xy`. `ArFoundationViewProjector` was passing this raw matrix to `DeviceViewProjector`, which inverted it as a 3D affine transform and required a unit-square permutation. That loses the third-row 2D translation and rejects aspect crops; unused native 4x4 rows can also make its determinant zero despite a valid 2D transform. Fusion exits early when the image ray cannot be computed.

The correction converts the six native 2D coefficients to a canonical affine transform at the AR adapter boundary. The pure projector accepts finite, invertible transforms that map the viewport into the image, including aspect crops; singular, non-finite and out-of-image transforms remain rejected. Existing identity, rotation, mirroring, invalid-matrix and reprojection tests remain intact. A structured AR diagnostic records mapping validity and six actual phone coefficients once per enabled camera; it does not log every frame.

Four new mapping regressions all failed before this correction. Afterward, the normal Unity runner passed **431/431 EditMode** (2026-09-29 23:01:19Z-23:01:26Z) and **56/56 PlayMode** (23:02:29Z-23:03:16Z), with no skipped tests. Results are locally retained as `mapping-EditMode.xml` and `mapping-PlayMode.xml` alongside the earlier run. This establishes the mapping math, not the final visual alignment on the A73. Add **D22** in both landscape directions to the repeat below.

Mapping fix commit: `fab1a0b`. Its Android build succeeded in 80.490 s, **0 errors, 349 warnings**, using the same repository build menu. The warnings include an immutable-package alteration notice emitted by Unity; no package files were edited by the agent. `RealityForge-dev-fab1a0b+dirty.apk` is 103,513,554 bytes; SHA-256 `c608f7be254b4f097a46ed8b090c6f7ca1ade3aad8e801b4c59c1c34ec49a0ef`; ZIP CRC check passed. `adb -s 172.17.1.189:5555 install --no-streaming -r -t <apk>` returned **Success**, exit 0, in 65.619 s. `am start -W` returned **Status: ok, LaunchState: COLD**, 2751 ms. Installation and launch are verified; recognition accuracy and spatial alignment remain **not verified on device** until the retest is assessed.

### Third diagnosis: opaque detection overlays

On `fab1a0b`, the phone reports mapping `valid=True`, `x=u`, `y=0.9-0.8v`; a laptop label is now visible. The screenshot also shows a solid cyan rectangle obscuring the camera. `AiVisionView` puts a Unity UI `Outline` with `useGraphicAlpha=false` on a filled `Image`. The outline duplicates the entire quad with opaque colour, including its interior.

`DetectionBoxGraphic` replaces that combination with a faint fill and four hollow border strips, using pooled canvas mesh buffers. The runtime widget pool, labels, raycast behavior and high-contrast width remain. The regression inspects the actual rendered mesh: before the fix, an interior triangle has alpha 255 and fails the required faint-fill range. An intermediate run caught a missing `CanvasRenderer` requirement (56/57 passed); adding the required component corrected it. Final full PlayMode: **57/57 passed**, zero skipped, `2026-09-29 23:20:28Z-23:21:14Z`. EditMode: **431/431 passed**, zero skipped, `23:13:32Z-23:13:40Z`. No test was removed or weakened.

The owner's latest clarification is **objects disappear or IDs keep changing**. That is an unresolved tracking acceptance failure. The ten pre-pause mapping-build samples still create 33 tracks in 90.186 s. Current aggregate telemetry cannot attribute each disappearance to missing model output versus failed association. The display fix is not presented as a tracking fix, and no unmeasured association/retention threshold is changed.

## 2) Tests run and real results

- `python Tools/check_format.py`: passed, 220 files after removing the temporary verification helper.
- `git diff --check`: passed.
- Unity MCP bridge on `127.0.0.1:6400`: project identity verified as this worktree, Unity 6000.3.24f1. Console inspection exposed an earlier APK replacement failure caused by a file lock. The old APK's ZIP CRC check passed, and buffered phone startup logs establish that the owner's run used `2d0b5b1+dirty`.
- Before the patch, `run_tests` filtered to the new regression completed three tests and failed all three: book confirmed three times, chair never confirmed, cup had 11 false occlusions.
- Initial broad MCP runs completed 424 EditMode tests with four real-model failures and 56 PlayMode tests with one AI Vision state failure. These are not reported as passes. Package-source inspection also showed that MCP's PlayMode runner disables domain reload temporarily, contrary to the handoff requirement.
- Final verification invoked Unity `TestRunnerApi.Execute(new ExecutionSettings(new Filter { testMode = ... }))` through temporary local menu items triggered by MCP `execute_menu_item`. Domain and scene reload remained enabled. After recompilation: **427/427 EditMode passed, 0 failed, 0 skipped** (2026-09-29 22:46:10Z-22:46:17Z), including the four real-model tests and three new regressions; **56/56 PlayMode passed, 0 failed, 0 skipped** (22:46:54Z-22:47:42Z). The helper was removed before committing. Its source and both XML result files remain locally in `Logs/Device/2026-09-30-sgof/`.
- MCP `execute_menu_item` with `RealityForge/Build/Development Android APK`: the bridge request timed out while Unity kept building; it was not submitted again. MCP `manage_build` / `status` then returned **succeeded**, Android, **0 errors, 348 warnings**, 76.523 s, output `Builds/Android/RealityForge-dev-42ed2f9+dirty.apk`. Console warnings include package shaders and existing deprecated `TextureTransform.SetDimensions` and camera-permission callback usage. No package was upgraded.
- Patched APK: 103,515,485 bytes; SHA-256 `3e7c8211827b48a8b7fa63884f2367a457f1ef9bcc433f4c677d7f9732c7ef7b`; ZIP CRC check passed.
- `adb -s 172.17.1.189:5555 install --no-streaming -r -t Builds/Android/RealityForge-dev-42ed2f9+dirty.apk`: **exit 0, Success**, 121.343 s. Transfer reported 1.9 MB/s. `adb ... shell am start -W -n com.realityforge.ar/com.unity3d.player.UnityPlayerGameActivity`: **Status: ok, LaunchState: COLD**, 2966 ms Android launch time. The captured Unity startup at phone time `09-29 19:53:09.053` confirms `42ed2f9+dirty`, built `2026-09-29T22:48:55Z`. This launch time is not an inference or gameplay-latency measurement.
- Standalone Unity batch compile: **not run**, because the same project remains open in the owner's editor. Editor compilation and the Android player build succeeded instead. Python ML tests: not run; no Python ML code changed. iOS: **not built**.

## 3) Known limitations

- This is a dirty-worktree APK: graphics, project and quality settings were already modified when the session began and are excluded from the commits. Unity's build/test workflow may rewrite local settings. Recovery files, the owner's untracked handoff and other checkouts were left alone. No push or merge occurred.
- Original `adb -s 172.17.1.189:5555 install -r -t <2d0b5b1 APK>` did not return a success result and its stalled client was stopped. The already-installed owner's run was identified from the startup log; `am start` delivered to its running activity. It is not described as a successful reinstall.
- Detector accuracy, display alignment, depth quality, collision accuracy, end-to-end movement latency, energy, thermals and post-patch improvement are **not verified on device**. A screenshot taken with the phone inactive was black and provides no AR-quality evidence.
- D04, D06 and D20 have no acceptance pass. One `path probe Found` line is not enough to pass D06. The run has no controlled scenario timestamps, visual scorecard, Tiny comparison or matched fixed-rate baseline.
- Further depth-model integration, crop inference, visual redesign and Sprint 4 remain pending while the failed perception gate is addressed. Do not claim that installing a new APK passes that gate.

## 4) Exact device verification steps

1. On the patched build, select Nano, Balanced, AI Vision Full and Debug overlay; open Free Builder. Record the displayed build hash. Capture `adb -s 172.17.1.189:5555 logcat -v threadtime -s Unity` without clearing the previous evidence.
2. Use the same lit desk with a cup and book. Record start/end phone timestamps for 60 s still, 60 s slow pan and 60 s moving the cup. Keep objects visible. Record whether outlines actually fit, IDs stay constant and proxies follow. Export the log and a short screen recording showing any failure. Compare per-segment counter deltas, not sums across resets. A lower `created` count is only useful if real objects remain detected.
3. **D04**, ten repetitions: Drop ball above a book, move it a hand-width, wait, and drop again. Repeat with a box/bottle per `DEVICE_TESTS.md`. Record hits, ID switches, jitter and movement-to-proxy latency; do not substitute `latency_ms` for that last measure.
4. **D06**: place the first two cubes on opposite sides of a book. Move the book onto and off the path without resetting AR; block the route completely. Record both the visible reroute and `Found`/`NoPath` transitions.
5. **D20**: verify the touch-only interactions actually exposed by this build, plus the `input Touch, hand not available` diagnostic. Hand-provider behavior remains unavailable; the full hand-gesture portion of D20 cannot pass on an interface-only provider.

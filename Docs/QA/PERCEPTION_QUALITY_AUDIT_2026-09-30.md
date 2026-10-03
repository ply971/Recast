# Perception quality audit after Claude's changes

Scope: `D:/Unity/work/recast-s3`, `sprint-3/S3-T01-world-model-registry`, commits `5faf516`, `8fdb169`, `fdaac45`, plus the owner's uncommitted frame-orientation changes. The owner confirmed Claude has finished editing. No other checkout is used; no push or merge is authorized.

## Starting evidence

- The earlier `8634999` movement fix passed 434 EditMode and 57 PlayMode tests. Those results do not validate the subsequent changes.
- The latest Unity build report at audit start is **failed**, one error, 345 warnings, output `RealityForge-dev-fdaac45+dirty.apk`. The existing APK passes a ZIP CRC check, which does not establish successful completion of the latest build.
- Detection, tracking and approximate depth/plane-backed proxies are implemented. No segmentation model is wired. Sprint 3 engine code exists, but the device gates remain unpassed; full gameplay and visual polish are later work.
- Incoming uncommitted changes are preserved in the local ignored `Logs/Device/2026-09-30-quality-audit/incoming-worktree.patch`.

## Diagnosis before changes

1. **BLOCKER, camera input hot path:** `ArFoundationFrameSource.CaptureIfRequested` fetches the persistent-data path and combines strings on every acquired image, even without a capture request. These are avoidable managed allocations and filesystem work in preprocessing. Reproduce with Unity's allocation constraint, then cache paths and poll the development-only trigger outside acquisition.
2. **MAJOR, stale letterbox pixels:** `EnsureTextures` initializes the square's grey padding only once. If a later crop has smaller converted dimensions, `Graphics.CopyTexture` overwrites only that smaller area and leaves old camera pixels in its padding. Reproduce by alternating wide/tall or low-resolution crop shapes and reading back the actual GPU input. Clear padding when the content shape changes.
3. **BLOCKER, repeating texture allocation:** alternating full-frame and tile shapes destroys and recreates `_content`. Cache a bounded set of conversion textures and verify alternating warmed shapes allocate nothing; dispose every owned texture at teardown.
4. **MAJOR hypothesis, tile starvation:** the driver combines `SurpriseGate` and `TilePlanner`, but the existing small-object tests omit the gate and return results immediately despite reporting 150 ms. Deadline-forced full-frame passes may repeatedly prevent the tiles needed to observe small objects. Reproduce with both real components and delayed collection before changing scheduling.
5. **MAJOR hypothesis, confidence floor:** the weak matching stage includes detections below `TrackerSettings.ConfidenceLow`. Test whether below-floor output can keep a stale track alive indefinitely. Preserve legitimate weak detections above the floor.

Camera orientation is also being checked for normalized-coordinate round trips. Pure tests cannot establish the sensor orientation on the phone or prove recognition quality. Those remain **not verified on device** until D02/D22 and the measured benchmark are repeated.

## Reproduction results

The incoming combined code passes the original **450/450 EditMode** suite (13.152 s, no skipped tests). The five new targeted tests pass 1 and fail 4. Actual GPU readback finds red stale camera pixels where grey padding is required; crop switching returns a different texture; Unity's allocation constraint fails the disabled-capture path; and ten below-floor detections all match the stale track. The gate+tiles integration test passes with 12 confirmed objects, 12 created tracks, 73 tile passes and 110 submissions over 30 simulated seconds. The tile-starvation hypothesis is not reproduced and scheduling is unchanged.

The fixes cache up to eight crop conversion textures, reset GPU padding on shape changes, poll the development capture trigger at 1 Hz outside acquisition using cached paths, and enforce the configured weak-match floor. Initial allocation for a new camera/crop shape is retained; repeated warmed full/tile shapes must allocate nothing. The texture cache is bounded and fully disposed, including in editor tests. Explicit PNG capture allocates by design only after a developer requests it.

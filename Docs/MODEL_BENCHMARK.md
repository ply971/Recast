# Model benchmark on the phone

Goal: choose between YOLOX-Nano and YOLOX-Tiny using measurements from the Samsung Galaxy A73 5G, as the plan requires. Desktop numbers do not count.

## 2026-09-30: initial surprise-gate run failed acceptance

Build `2d0b5b1+dirty`, A73 SM-A736B / Android 14 / Adreno 642L, Nano / Balanced. The owner reports the run did not work. [Raw perf and mode-transition evidence](QA/EVIDENCE/2026-09-30-a73-sgof-2d0b5b1.txt) was recovered from Wi-Fi adb logcat, including its buffered history. AI Vision mode and separate still/pan/cup phase boundaries are not established by these logs.

Seven non-initial Free Builder samples (`19:30:21.022`-`19:31:21.122`, phone clock) give median logged `infer_ms=170.1`, `latency_ms=175.3`, `hz=1.4`, `frame_ms=34.6`. Across 60.100 s, `created` rose 5 -> 32, `gate_runs` 17 -> 90 and `gate_skips` 211 -> 1578. Six samples had no confirmed tracks; one had one. `dropped=0` and `stalls=0` in this segment, but the earlier startup segment logged one stall. Full aggregation rules, ranges and limitations are in [PERCEPTION_METHOD.md](RESEARCH/PERCEPTION_METHOD.md#phone-evidence-captured-2026-09-30).

The earlier ~150 ms / ~7 Hz Nano numbers are approximate historical context, not a matched baseline. Lower detector activity has not demonstrated better tracking or lower energy use. No Tiny comparison was captured, and the object-by-object visual scorecard is incomplete. **No model-selection decision or device gate passes on this evidence.** D04, D06, D20 and motion-to-proxy latency remain **not verified on device** to their full acceptance criteria. The gate/tracker refresh-deadline mismatch must be regression-tested before another comparison.

Follow-up on gate fix `42ed2f9+dirty`: the APK installed and launched successfully. Three post-startup Free Builder samples on **Nano / Quality** give median logged `infer_ms=155.4`, `latency_ms=160.1`, `hz=6.0`, `frame_ms=37.1`. Over their 20.062 s endpoint span, `created=20 -> 44`, `gate_runs=48 -> 124`, `gate_skips=186 -> 432`. This is a different preset and uncontrolled scene, so it does not establish improvement over Balanced. [Evidence](QA/EVIDENCE/2026-09-30-a73-sgof-42ed2f9.txt) and the newly diagnosed camera-projector failure are described in [the research record](RESEARCH/PERCEPTION_METHOD.md#phone-follow-up-on-42ed2f9dirty). No benchmark decision is made.

Follow-up on mapping fix `fab1a0b+dirty`: ten pre-pause Free Builder samples on Nano / Quality (`20:08:08.379`-`20:09:38.565`, 90.186 s) give median `infer_ms=169.5`, `latency_ms=175.4`, logged `hz=4.5`, `frame_ms=38.3`. Counters: `created=4 -> 37`, `gate_runs=52 -> 314`, `gate_skips=93 -> 1399`; startup stalls remain 1. Native camera mapping now reports valid, but an opaque overlay defect was also found. [Raw evidence](QA/EVIDENCE/2026-09-30-a73-sgof-fab1a0b.txt). The owner still reports inaccurate tracking. No matched comparison, model-selection decision or device acceptance pass follows.

D02 retest on `20d8f53+dirty`, Nano / Quality: 14 nonzero pre-pause samples over 130.361 s give median `infer_ms=164.2`, `latency_ms=169.45`, logged `hz=2.65`, `frame_ms=38.5`. `created=2 -> 64`, `gate_runs=17 -> 402`, `gate_skips=33 -> 1903`; one startup stall. The owner reports movement/occlusion ID changes. [Evidence and AR interruptions](QA/EVIDENCE/2026-09-30-a73-overlay-retest-20d8f53.txt). No accuracy improvement or model-selection decision is established.

The development APK already contains both models and a switch between them. You do not need to build anything. You need about 30 minutes, a desk and a USB cable.

## Before you start

1. Install the latest development APK (see [DEVICE_QUICKSTART.md](DEVICE_QUICKSTART.md)). The build hash is shown at the bottom right of the main menu. Write it down.
2. Fully charge the phone, close other apps, turn Wi-Fi on and Bluetooth off, and set the screen brightness to about half. Use the same settings for every run.
3. Prepare a desk with a plain, matte surface and good even light. Put on it: a bottle, a cup, a book, a laptop, a phone or remote, a bowl or vase. Keep the layout the same for every run. Take a photo of it and save it with the results.

## Settings for every run

- Settings, Performance: **Balanced** (10 detections per second target).
- Settings, AI Vision: **Full**.
- Settings, Debug overlay: **on**.
- Mode: Free Builder.

## Run A: YOLOX-Nano

1. Settings, Detector model: **Nano**. Close Settings.
2. Free Builder. Allow the camera. Scan the desk until surfaces appear.
3. **60 seconds still:** hold the phone steady, all objects in view. Do not touch anything.
4. **60 seconds moving:** walk slowly around the desk, then move the bottle and the book by hand a few times.
5. Settings, **Export log**. Send it to yourself or pull it with adb (see the quickstart).

## Run B: YOLOX-Tiny

Repeat run A with Detector model set to **Tiny**. Let the phone cool for a few minutes between runs, so the second run does not start hot.

## What to read from the log

Every ten seconds the app writes one line, for example:

```
perf model=yolox_nano preset=Balanced hz=9.8 infer_ms=41.2 latency_ms=68.0 fusion_ms=0.12 frame_ms=24.5 dropped=3 stalls=0 tracks=4 created=5 lost=1
```

| Field | Meaning | Plan target |
|-------|---------|-------------|
| `hz` | Detections finished per second | 8 to 15, or lower if tracking stays stable |
| `infer_ms` | Time from submit to result | Lower is better. Must fit inside 1000 / Hz |
| `latency_ms` | CPU-image acquisition to result collection, using Unity's monotonic uptime (S2-T06) | Excludes sensor exposure-to-acquisition delay and subsequent fusion/proxy work. The whole movement-latency target remains under 250 ms median; this counter alone cannot prove it. |
| `frame_ms` | Average render frame time | 33 ms or less (30 FPS minimum) |
| `dropped` | Frames the detector refused | Should stay near zero |
| `stalls` | Detector did not answer for 2 s | Must be zero |
| `created` vs `tracks` | Tracks made vs objects present | `created` growing fast means IDs are churning |

Take the median of the lines in the still period and the median in the moving period, per model. If a line says `Detector failed`, copy the message. It is the answer to a different question (see Troubleshooting).

## What to write down by eye

For each model, for each object on the desk, note whether it was found **consistently** while still (yes or no) and whether its ID stayed the same while you moved it (yes or no). Note any false objects that appeared. Note whether the phone got warm.

| Object | Nano found | Nano stable ID | Tiny found | Tiny stable ID |
|--------|-----------|----------------|-----------|----------------|
| bottle | | | | |
| cup | | | | |
| book | | | | |
| laptop | | | | |
| phone or remote | | | | |
| bowl or vase | | | | |

## Decision rule

Pick **Tiny** only if all of these hold. Otherwise pick **Nano**.

1. Tiny holds at least 8 detections per second in the moving period.
2. Average frame time stays at 33 ms or less.
3. Tiny finds at least two more of the desk objects consistently than Nano does.
4. The phone does not become uncomfortably warm after the 2-minute run.

If Nano also misses more than half of the objects, do not choose a model. Report it, because that is a data problem (lighting, angle) or a model-quality problem, and the next step is a small fine-tune, not a bigger model.

## Record the result

Fill in the table in [MODEL_CARD.md](MODEL_CARD.md) (decision record) and add the row to `Docs/PROJECT_DECISIONS.md`. Attach the two exported logs, the desk photo and the filled table. Then tell the agent, and it will set the default model and preset mapping.

## Troubleshooting

| What you see | Likely cause | What to do |
|--------------|--------------|------------|
| `Detector failed: No detection model is installed` | The APK was built without the models | Run `Tools/install-models.ps1`, rebuild, reinstall |
| `Detector failed: Model could not be loaded` | The runtime could not load the ONNX file | Send the exported log to the agent |
| `Detector failed: Inference could not start` | GPU compute is not usable on the device | Send the log. A CPU fallback will be added if needed |
| No boxes but the log says `Running` | Nothing detected, or overlay off | Check AI Vision is Full and the light is good |
| Boxes are drawn in the wrong place, mirrored or upside down | The camera display mapping is wrong for this phone | Do device test D22. Debug overlay on, then use the Flip X and Flip Y buttons |
| `stalls` above zero | The GPU is being starved | Close other apps. Report the log |
| Very low `hz` with high `infer_ms` | The model is too slow at this resolution | That result is the benchmark. Record it |

# Surprise-Gated Object Fusion: a proposed perception method for phone AR

Status: **partially implemented; first phone run failed acceptance.** Reprojection and the first surprise gate exist at `2d0b5b1`; metric-depth prompting, photometric surprise and crop inference are not implemented. Written 2026-09-29 by the agent from a literature scan (abstracts and summaries of the works below, not full-text reading). Every claim of novelty here is a hypothesis until the related work is read in full and the method is measured.

## Phone evidence captured 2026-09-30

The owner reports that the phone run did not work. This is a failed acceptance run, not evidence that the proposed method improves tracking. [Verbatim evidence](../QA/EVIDENCE/2026-09-30-a73-sgof-2d0b5b1.txt) identifies build `2d0b5b1+dirty`, Galaxy A73 SM-A736B, Android 14, Adreno 642L, YOLOX-Nano and Balanced. Capture used `adb -s 172.17.1.189:5555 logcat -v threadtime -s Unity`, including buffered logs. Phone timestamps are preserved; the phone and host clocks differ. This was the already-installed owner run, not the subsequent reinstall attempt.

The longest Free Builder segment has seven non-initial perf lines from phone time `09-29 19:30:21.022` through `19:31:21.122` (60.100 s between endpoints). The initial line at `19:30:11.012` has `hz=0` and is excluded from medians. Still-desk, slow-pan and cup-movement boundaries were not recorded, so these samples cannot be separated into those scenarios or called a controlled 2-3 minute benchmark.

| Field | Measured value in those seven lines |
|---|---|
| `hz` | Median 1.4; range 1.0-3.2 (logged estimator, not segment throughput) |
| `infer_ms` | Median 170.1; range 169.5-171.2 |
| `latency_ms` | Median 175.3; range 174.6-176.6 |
| `frame_ms` | Median 34.6; range 33.9-36.2; reciprocal of median about 28.9 FPS |
| `created` | 5 -> 32: 27 additional tracks |
| `lost` | 1 -> 9: 8 additional confirmed tracks lost |
| `tracks` | Six samples report 0; one reports 1 |
| `gate_runs` | 17 -> 90: 73 additional submissions, about 1.21/s |
| `gate_skips` | 211 -> 1578: 1367 skipped eligible decisions |
| `gate_cost_ms` | Median 170; range 167-179 |
| `dropped`, `stalls` | Both remain 0 in this segment |

The earlier Free Builder entry logged one watchdog stall during startup; it is not hidden by selecting the later segment. The skip fraction is 1367 / (1367 + 73) = 94.93% of logged eligible decisions, **not** a measured energy saving or fraction of fixed-rate inference avoided. Counters reset on perception restart; do not sum endpoint values across modes. Inference and latency lines contain counter averages, so their median is not a per-frame latency percentile. `latency_ms` excludes movement-to-proxy latency.

Compared with the earlier approximate Nano baseline (~150 ms, ~7 Hz), this run has higher inference time and lower detector activity. There is no matched fixed-rate recording, so no accuracy, speed, energy or thermal improvement is established. The count of created tracks alone does not measure ID switches, but the low confirmed-track counts and owner feedback fail the reliability gate. D04 and D06 remain unpassed; exact collision, movement latency, alignment and touch behavior are **not verified on device**. iOS is **not built**.

### Diagnosis before tuning

The scheduler's default 2 s discovery interval exceeds the tracker's 1.2 s loss timeout. It also budgets inference by aggregate score without a refresh deadline for each live track. At the measured ~170 ms detector cost, even a single stationary book's occlusion-weighted score needs roughly 1.42 s between submissions (0.02 * 170 / (0.5 * 1.2 * 4)); its track expires earlier. A chair candidate can also expire before receiving the three detections required for confirmation. These are reproducible code-level causes of avoidable ID churn, not proof that every observed phone failure has the same cause. Add a real-tracker regression at measured inference delay before changing the gate. Do not fix this by lengthening stale-object retention or claiming that missed objects are reliable.

### First corrective tuning

The new regression uses the real `ObjectTracker` and `PerceptionPipeline`, a continuously visible object, 170.1 ms inference delay and 30 Hz render ticks. Before the fix, the book confirmed three times, the chair never confirmed, and the cup entered false occlusion 11 times in ten seconds. This isolates a scheduler/lifecycle defect without claiming to simulate detector accuracy.

The driver now gives the gate the same `TrackerSettings` used by the tracker. Each live track gets an observation deadline, reserving measured inference time plus 50 ms for frame quantization. The existing preset still caps submissions; detections never overlap. Empty views retain the 2 s discovery floor. Score-only experiments can omit the tracker settings, but runtime wiring enables deadlines.

The driver's occlusion grace is 500 ms instead of 350 ms: two serial ~170 ms detections and 30 Hz frame quantization can exceed 350 ms even with the gate continuously open. The actual loss timeout stays 1.2 s. The regression requires one confirmed ID, no false occlusion, and normal loss within two seconds after the object disappears. All three classes pass after the change. This trades some active-scene inference savings for reliable refreshes; detector recognition, box alignment, depth accuracy, movement response, frame rate and thermals after the patch are **not verified on device**. This is not a claim that the broader environment-detection complaint is solved.

### Phone follow-up on `42ed2f9+dirty`

The corrected gate APK installed successfully and its startup hash was captured. [Follow-up log](../QA/EVIDENCE/2026-09-30-a73-sgof-42ed2f9.txt) shows **Nano / Quality**, not the earlier Balanced preset, and switches between Free Builder and Tiny World. Do not present this as a matched A/B comparison.

In the first Free Builder segment, three post-startup lines at `19:53:36.175`, `19:53:46.224` and `19:53:56.237` report median `hz=6.0`, `infer_ms=155.4`, `latency_ms=160.1`, and `frame_ms=37.1`. Across those 20.062 s, `created` rises 20 -> 44, `gate_runs` 48 -> 124 and `gate_skips` 186 -> 432; confirmed `tracks` are 1, 2 and 3. The startup stall counter remains 1. Track creation is still high. No claim of improved recognition, stable IDs, collision accuracy or thermal behavior follows from this short, differently configured run.

A live Tiny World screenshot reports five tracks and `Depth Good`, but no object labels/outlines are visible. This is a HUD observation, not depth-quality ground truth. Source inspection then identified a separate projector defect: the installed ARCore shader uses `(u, v, 1, 0) * display`, while the adapter forwards the raw matrix to a 3D affine inverse; the projector also requires every screen corner to land exactly on an image corner, rejecting valid aspect crops. Four new regressions (two cropped affine conventions and two native row-vector orientations) all fail before the mapping fix. This explains how detections can exist while overlay projection and 3D fusion reject them. A second phone validation is required after correcting that mapping.

### Phone follow-up on `fab1a0b+dirty`

[Captured evidence](../QA/EVIDENCE/2026-09-30-a73-sgof-fab1a0b.txt) confirms the native camera mapping at `20:07:47.438`: `valid=True`, with `x=u`, `y=0.9-0.8v`. This is precisely the aspect crop and third-row translation the old projector rejected. A screenshot now shows a laptop label, but an opaque cyan box hides the camera view. Source inspection identifies a separate display bug: `Outline` duplicates the filled `Image` quad with opaque outline colour. A hollow-border graphic is being regression-tested. This display correction does not improve model recognition by itself.

Ten non-initial Free Builder perf samples from `20:08:08.379` through `20:09:38.565` span 90.186 s, on Nano / Quality. The sample after the pause at `20:09:46.642` is excluded. Median logged `hz=4.5`, `infer_ms=169.5`, `latency_ms=175.4`, `frame_ms=38.3`. Endpoint counters: `created=4 -> 37` (+33), `lost=2 -> 7` (+5), `gate_runs=52 -> 314` (+262, 2.91 submissions/s), `gate_skips=93 -> 1399` (+1306). The startup stall counter stays 1. These are medians of logged averages, not frame-level percentiles. Scene phases are still unlabelled and this is not a matched Balanced comparison.

The owner specifically reports that objects disappear or IDs keep changing (D02 failure report; controlled repeat pending). No ID-stability, recognition, physical-alignment, collision or navigation acceptance pass is established. Those behaviors remain **not verified on device** to their acceptance criteria. New-track counts are not a ground-truth ID-switch score.

### D02 retest on `20d8f53+dirty`

The owner reports **IDs change during movement or occlusion**. [Retest evidence](../QA/EVIDENCE/2026-09-30-a73-overlay-retest-20d8f53.txt) records Nano / Quality. Fourteen nonzero, pre-pause perf samples (`20:39:42.593`-`20:41:52.954`, 130.361 s) have median logged `infer_ms=164.2`, `latency_ms=169.45`, `hz=2.65`, `frame_ms=38.5`. The first nonzero sample includes startup frame time `91.7 ms`; it is retained, not hidden. Endpoint counters: `created=2 -> 64` (+62), `lost=0 -> 17`, `gate_runs=17 -> 402` (+385), `gate_skips=33 -> 1903` (+1870). The startup stall counter remains 1. Samples after the pause at `20:42:00.739` are excluded. No still/pan/occlusion boundary or object-level ground truth is available; medians are of logged averages.

AR briefly reinitializes at `20:39:57.106` and `20:41:08.271`, and reports `Limited (InsufficientLight)` at `20:41:46.194` before recovering. These can affect tracking but do not prove the cause of every ID switch. A screenshot shows a visible camera through a hollow detection border; alignment and recognition do not pass from that image.

Source inspection found that successful camera reprojection bypasses the track's learned object velocity. A real-projector regression with 170.1 ms delayed results, camera rotation, a moving cup and a 0.6 s hidden interval fails before correction: without depth it creates three tracks, with depth two; each reports one ID switch and one lost track. This demonstrates a code-level contributor, not complete attribution of the phone failures. The correction combines camera reprojection with separately learned residual object motion, keeping public image-space velocity and existing expiry settings unchanged. Phone improvement remains **not verified on device**.

## 1. The problem we actually have

RealityForge needs, on a mid-range Android phone with **no LiDAR** (Galaxy A73: Snapdragon 778G, Adreno 642L; Galaxy S10+):

1. Stable 3D objects: each real object gets one ID, an accurate position and size, and an invisible collider, while the phone and the object move.
2. Fast reaction: when a hand moves a book, the collider follows within about 250 ms.
3. A budget: the whole perception stack must share the GPU with rendering and stay cool for 10+ minutes.

What we measured on the A73 so far: YOLOX-Nano at ~150 ms per frame (about 7 Hz), YOLOX-Tiny at ~200 ms, and many short-lived false tracks. Running a detector on every frame at a fixed rate is both too slow and wasteful: most frames show nothing new.

## 2. What the literature offers (2025 to 2026)

| Line of work | Representative papers | What it gives us | Why it does not solve our problem alone |
|---|---|---|---|
| Online 3D instance segmentation | EmbodiedSAM (ICLR 2025 oral), OnlineAnySeg (2025), Online Segment Any 3D Thing as Instance Tracking (NeurIPS 2025), MoonSeg3R (CVPR 2026 findings) | Lifting 2D masks into consistent 3D instances over time; memory-based identity | Built for desktop GPUs and mostly RGB-D. ESAM is ~100 ms per frame on a desktop GPU even with FastSAM. MoonSeg3R needs a large reconstruction model (CUT3R) |
| Feed-forward 3D reconstruction and SLAM | VGGT, MASt3R-SLAM (CVPR 2025), SLAM3R (CVPR 2025), VGGT-SLAM 2.0 | Dense geometry from plain RGB | Hundreds of millions of parameters; far beyond a phone at interactive rates. ARCore already gives us pose for free |
| Metric depth with a cheap depth prompt | Prompt Depth Anything (CVPR 2025) | Sharp metric depth by prompting a depth foundation model with low-res LiDAR | Needs LiDAR. Our phones have none |
| On-device segmentation and tracking | EdgeTAM (CVPR 2025): SAM 2 tracking at 16 FPS on an iPhone 15 Pro Max | Cheap mask propagation between detections | Flagship phone numbers; unknown on Adreno 642L |
| Open-vocabulary detection | YOLOE (ICCV 2025) | Detect named objects beyond COCO | Licence to check before use |
| Selective inference on phones | ARIA (MobiSys 2025): full-frame VFM on GPU periodically, dynamic regions updated on the NPU | Evidence that updating only changing regions keeps accuracy under a deadline | Decides by 2D image change, not by what the 3D object map needs |
| Object-level maps | QuadricSLAM, superquadric SLAM, EM-Fusion, UniQuadric | Compact object shapes and uncertainty, dynamic objects | Mostly offline or desktop; not coupled to a compute scheduler |
| Mobile Gaussian splatting | Mobile-GS (ICLR 2026), PocketGS | Photoreal scene capture on device | Rendering and capture, not interaction-grade object geometry at low cost |

## 3. The gap

None of the works above, as far as the abstracts show, combine these three things on a phone-class device **without depth hardware**:

- a per-object 3D map with explicit uncertainty that games can use as colliders,
- metric depth obtained by aligning a small relative-depth network to the phone's own tracking data, and
- a scheduler that decides **when, where and which** neural model to run by predicting how much each run will reduce the error of the 3D object map, per millisecond of compute.

ARIA is the closest system idea, but it schedules by 2D change. Uncertainty-driven active mapping (for example GAVIS, CVPR 2026) chooses where a robot should look, not when a phone should spend compute.

## 4. Proposed method: Surprise-Gated Object Fusion (SGOF)

Working name. Five parts, cheapest first.

### 4.1 Free geometry from the phone

ARCore already runs visual-inertial odometry. Every frame it gives the camera pose, gravity, horizontal planes and a sparse cloud of tracked feature points with known 3D positions. These cost nothing extra and carry true metric scale.

### 4.2 VIO-prompted metric depth (the no-LiDAR analogue of Prompt Depth Anything)

A small relative-depth network (candidate: Depth Anything V2 Small, about 25M parameters, licence to verify) runs only on selected keyframes. Its output is relative depth with unknown scale and shift. We solve for them per frame with a robust fit against the ARCore feature points and plane depths visible in that frame (RANSAC plus weighted least squares on a few dozen to a few hundred points, well under a millisecond). The fit residuals give a per-frame depth uncertainty. This is test-time alignment, not training, so no dataset is needed to start.

### 4.3 Object layer with uncertainty

The detector (YOLOX now, open-vocabulary later if the licence allows) runs on keyframes or crops. Each object keeps a 3D state: gravity-aligned oriented box (later a superquadric), velocity and covariance. Depth samples inside the box or mask update it with weights from 4.2. Between detections, the object is reprojected from its 3D state, so the 2D box follows the camera for free instead of coasting in image space. The existing world model (stable IDs, move states, hysteresis) and physics proxies consume this state unchanged.

### 4.4 The surprise signal (cheap, every frame)

For each object we predict what the camera should see from the current 3D map and compare it with what it does see, at very low resolution:

- photometric residual inside the object's reprojected region (a 32x32 or 64x64 downsampled patch, a fraction of a millisecond),
- covariance growth from camera motion and time since the last measurement,
- a class prior for how likely the object is to move (a cup moves more than a laptop),
- unseen areas of the frame that the map has no object hypotheses for (new objects can appear there).

### 4.5 The scheduler (the proposed contribution)

Every frame, the scheduler estimates for each candidate action (full-frame detection, crop detection around one object, depth keyframe, or do nothing) the expected reduction in total map error divided by its measured cost in milliseconds on this phone. It runs the best action that fits the remaining frame budget and the thermal state. Consequences:

- a still room costs almost nothing, so the phone stays cool,
- a moved book triggers a crop detection around that book within one or two frames instead of waiting for the next fixed-rate cycle,
- the budget automatically shrinks when the phone heats up.

## 5. Why it should be fast enough

| Step | Rate | Expected cost on A73 (to be measured) |
|---|---|---|
| ARCore pose, planes, points | every frame | already paid |
| Surprise signal | every frame | under 1 ms |
| Scheduler decision | every frame | under 0.2 ms |
| Crop detection | on surprise | a fraction of the 150 ms full frame, depending on crop size |
| Full-frame detection | rare: new areas, periodic sweep | ~150 ms (measured, Nano) |
| Depth keyframe | when geometry is uncertain | unknown until measured |
| Scale and shift fit | per depth keyframe | under 1 ms |

## 6. How we would prove it (what a paper needs)

- **Baselines:** fixed-rate detection (today's app); ARIA-style 2D change gating; always-on depth plus detection.
- **Metrics:** 3D centroid and extent error against measured ground truth, ID switches, time from real movement to proxy update, perception energy per minute, thermal throttling after 10 minutes, frame rate.
- **Data:** our own phone recordings with tape-measured objects and scripted moves (so licences are clean), plus public sets such as ARKitScenes and ScanNet++ for comparison where their licences allow research use.
- **Ablations:** remove each surprise term, remove VIO alignment, remove crop inference.

## 7. Honest limits

- "Perfect" does not exist. Realistic targets: centroid error under 3 cm on desk objects that depth can see, movement reaction under 250 ms median, a stable frame rate.
- Novelty is a hypothesis. Before any paper, the closest works (ARIA, EmbodiedSAM, OnlineAnySeg, MoonSeg3R, uncertainty-driven active mapping) must be read in full.
- Model licences (Depth Anything V2 Small, EdgeTAM, YOLOE) must be checked before anything ships.
- Speeds of every new model on the Adreno 642L are unknown until measured on the phone.

## 8. Build order

1. Measure: per-model latency on the phone for crops of several sizes and for a small depth model.
2. VIO-prompted depth alignment, with the fit residual as uncertainty. Compare against ARCore depth where available.
3. 3D reprojection of tracked objects between detections (replaces image-space coasting). Expected to remove most of the false tracks seen on the A73.
4. Surprise signal and a simple greedy scheduler; log every decision for evaluation.
5. Crop inference, then open-vocabulary detection if licences allow.
6. Evaluation harness and recordings for the paper.

## Sources

- EmbodiedSAM: https://arxiv.org/abs/2408.11811
- OnlineAnySeg: https://arxiv.org/abs/2503.01309
- Online Segment Any 3D Thing as Instance Tracking: https://arxiv.org/abs/2512.07599
- MoonSeg3R: https://arxiv.org/abs/2512.15577
- Prompt Depth Anything: https://promptda.github.io/
- EdgeTAM: https://openaccess.thecvf.com/content/CVPR2025/papers/Zhou_EdgeTAM_On-Device_Track_Anything_Model_CVPR_2025_paper.pdf
- YOLOE: https://arxiv.org/abs/2503.07465
- ARIA (MobiSys 2025): https://dl.acm.org/doi/10.1145/3711875.3729161
- Mobile-GS: https://arxiv.org/abs/2603.11531
- 3R SLAM list (MASt3R-SLAM, SLAM3R, VGGT-SLAM): https://github.com/3D-Vision-World/All-3R-SLAM-in-this-Repo
- Uncertainty-driven 3DGS active mapping (GAVIS, CVPR 2026): https://openaccess.thecvf.com/content/CVPR2026/papers/Xue_Uncertainty-driven_3D_Gaussian_Splatting_Active_Mapping_via_Anisotropic_Visibility_Field_CVPR_2026_paper.pdf
- Superquadric SLAM: https://arxiv.org/pdf/2109.09627

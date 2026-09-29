# Surprise-Gated Object Fusion: a proposed perception method for phone AR

Status: **research design, not implemented, not evaluated.** Written 2026-09-29 by the agent from a literature scan (abstracts and summaries of the works below, not full-text reading). Every claim of novelty here is a hypothesis until the related work is read in full and the method is measured.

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

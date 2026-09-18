# Model card: object detection

Status: **candidates only. No model is chosen or bundled yet.** The choice is made from a benchmark on the Samsung Galaxy A73 5G, not from this document. See [MODEL_BENCHMARK.md](MODEL_BENCHMARK.md).

## Purpose

Find a small set of everyday tabletop objects in the phone camera image and give each a class and a box. Boxes feed the tracker, and the tracker feeds depth fusion, which places the object in 3D. Games never see the model (ARCHITECTURE.md section 1).

## Decision so far

- **Pretrained models only.** Nothing is trained from scratch. Fine-tuning is allowed only to add a class the pretrained model lacks (see gaps).
- **Detector, not segmenter, for the first release.** The plan allows a detector-only fallback and segmentation is slower. A segmenter can replace it later behind the same `IObjectDetector` interface.
- **The runtime must work on Android and iOS.** iOS is deferred, but a runtime that cannot run there is ruled out. ONNX through Unity's Inference Engine qualifies. An Android-only native plugin would not.

## Candidates

| | YOLOX-Nano | YOLOX-Tiny |
|---|---|---|
| Source | Megvii-BaseDetection/YOLOX release 0.1.1rc0 | same |
| Licence | Apache-2.0 | Apache-2.0 |
| Format | ONNX | ONNX |
| Input | 416 x 416, BGR, 0 to 255 floats, channels first | same |
| File size | 3.7 MB | 20.2 MB |
| Parameters | about 0.9 M | about 5 M |
| Output | raw grid predictions, shape 1 x 3549 x 85 | same |
| Classes | 80 COCO classes, of which 15 are used | same |
| Reproduce | `python -m rf_ml.models --download yolox_nano` | `python -m rf_ml.models --download yolox_tiny` |

File hashes are recorded in `MLTools/models.lock.json` on the first download and enforced afterwards.

A third option, MediaPipe EfficientDet-Lite0 (Apache-2.0, 13.8 MB), exists as TFLite. It would need conversion to ONNX first. It is not benchmarked unless both YOLOX models fail.

## Pre- and post-processing

- **Preprocess:** resize the image to fit 416, keeping its aspect ratio. Place it at the **top left** of a 416 x 416 canvas filled with grey 114. Convert to BGR, keep values 0 to 255, arrange channels first. No mean or scale.
- **Postprocess:** decode the raw grid (`(xy + cell) * stride`, `exp(wh) * stride`, strides 8, 16, 32), score is objectness times class score, keep scores of at least 0.3, class-aware non-maximum suppression at 0.45, undo the letterbox and normalize by the original image.
- **On the phone** the camera image is stretched to a square instead of letterboxed. Boxes are normalized, so this does not change where an object is reported, but it distorts shapes a little and may cost some accuracy. The device benchmark measures the real effect.

Implemented and tested in `MLTools/rf_ml/decode.py`. The Unity adapter follows the same steps.

## Supported classes (15)

Defined once in `MLTools/classes.yaml`. The Unity label map (`Assets/RealityForge/Perception/Resources/ClassMap.json`) is generated from it, and `python -m rf_ml.classmap --check` fails if they drift apart.

bottle, cup, bowl, book, chair, laptop, backpack, cell phone, mouse, keyboard, remote, vase, scissors, clock, teddy bear.

Ids are the contiguous 0 to 79 COCO indices the models output. Real COCO annotation files use sparse ids from 1 to 90. `evaluate.py` converts between them.

## What has been verified

Desktop only, on one photo, to prove the decoding is right. It is **not** an accuracy benchmark.

- YOLOX-Nano on the COCO validation photo `000000039769` (two cats on a couch, 640 x 480) gave two cat boxes at scores 0.75 and 0.71 covering the left and right halves, and one full-frame couch/bed box at 0.53. That matches the picture, which confirms the grid decode, letterbox handling and class indices.
- The two small remote controls in the same photo were **not** found by Nano at a 0.3 threshold. Small objects are the expected weak spot of the smallest model, which is one reason a second candidate is benchmarked.

Automated tests cover the maths (`MLTools/tests`, 46 tests).

## Known gaps and limits

- **No "box" class.** A cardboard box is one of the plan's example objects and is not a COCO class. Options: drop it, or fine-tune a pretrained model on a few hundred of your own photos.
- **Small and distant objects** are missed more often, especially by Nano.
- **COCO is not a desk dataset.** Lighting, clutter and camera angle in your test room will differ from the training photos. Measure on your own desk.
- **Depth is separate.** The detector gives a 2D box only. Placement in 3D comes from depth or the supporting plane.
- **Accuracy on the phone is unmeasured.** Latency and quality numbers must come from the reference phone.

## Licences and data

- YOLOX code and released weights: Apache-2.0. Keep the licence text and a credit in the app's About screen.
- The COCO annotations are CC BY 4.0. COCO images carry their own per-image licences, so they must not be committed or shipped. Evaluate with your own photos.
- Weights are **not** committed to git. Download them with the script and check the recorded hash. If a model is bundled in a release build, it goes through Git LFS after this review.

## How to evaluate a model

```
cd MLTools
pip install -r requirements.txt
python -m rf_ml.models --download yolox_nano yolox_tiny
python -m rf_ml.evaluate --model models/yolox_nano.onnx --images data/desk --annotations data/desk.json --out results/nano.json
```

`data/desk.json` uses normalized boxes (see the module docstring), or pass `--coco` for a COCO file. 20 to 50 photos of your own desk with the supported objects is enough to compare candidates before integrating one.

## Decision record

Fill in after the phone benchmark.

| Field | Value |
|-------|-------|
| Chosen model | |
| Date | |
| Measured latency on the A73 (median, p95) | |
| Measured quality on the desk set | |
| Why | |

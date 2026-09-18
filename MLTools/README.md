# MLTools

Python tools for the detection model: the class list, the Unity label map, decoding, evaluation and hash-checked model download. Nothing here runs on the phone. It exists so the model choice and its numbers are reproducible.

Read [Docs/MODEL_CARD.md](../Docs/MODEL_CARD.md) first.

## Setup

```
cd MLTools
python -m venv .venv
.venv\Scripts\activate
pip install -r requirements.txt
```

## Commands

| Task | Command |
|------|---------|
| Run the tests | `python -m pytest tests -q` |
| Regenerate the Unity label map | `python -m rf_ml.classmap --write` |
| Check the label map is up to date | `python -m rf_ml.classmap --check` |
| List model candidates | `python -m rf_ml.models --list` |
| Download and hash-check candidates | `python -m rf_ml.models --download yolox_nano yolox_tiny` |
| Evaluate a model on labelled photos | `python -m rf_ml.evaluate --model models/yolox_nano.onnx --images DIR --annotations FILE.json` |

## One source of truth for classes

`classes.yaml` lists the supported objects. `python -m rf_ml.classmap --write` writes `Assets/RealityForge/Perception/Resources/ClassMap.json`, which Unity loads. The test `test_committed_unity_label_map_is_in_step_with_the_yaml` fails when they drift, and CI runs it.

## Files

| File | Purpose |
|------|---------|
| `classes.yaml` | Supported classes and their game roles |
| `rf_ml/classmap.py` | Validate the class list, generate and check the Unity JSON |
| `rf_ml/decode.py` | YOLOX grid decode, non-maximum suppression, letterbox maths |
| `rf_ml/metrics.py` | Precision, recall and average precision |
| `rf_ml/evaluate.py` | Run an ONNX model over labelled images, COCO and simple annotation formats |
| `rf_ml/models.py` | Candidate registry with licences, and hash-checked download |
| `models.lock.json` | Recorded model hashes. Weights themselves are not committed |

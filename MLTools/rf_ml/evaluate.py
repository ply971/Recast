"""Run an ONNX detector over labelled images and report detection quality and desktop latency.

    python -m rf_ml.evaluate --model models/yolox_nano.onnx --images data/val --annotations data/val.json

Annotations use a small JSON format of normalized boxes (origin top left, y down):
    {"images": {"desk1.jpg": [{"class_id": 39, "box": [x1, y1, x2, y2]}]}}
COCO instance files are also accepted (--coco). Latency here is desktop CPU time and says nothing about the
phone. The phone benchmark is the one that decides the model.
"""
from __future__ import annotations

import argparse
import json
import sys
import time
from pathlib import Path
from typing import Callable

import numpy as np

from . import decode
from .classmap import DEFAULT_YAML, load_classes
from .decode import Detection
from .metrics import EvalResult, GroundTruth, evaluate

Predictor = Callable[[Path], list[Detection]]


def load_annotations(path: Path, coco: bool = False) -> dict[str, list[GroundTruth]]:
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    return from_coco(data) if coco else from_simple(data)


def from_simple(data: dict) -> dict[str, list[GroundTruth]]:
    out: dict[str, list[GroundTruth]] = {}
    for name, items in data["images"].items():
        out[name] = [GroundTruth(int(i["class_id"]), *[float(v) for v in i["box"]]) for i in items]
    return out


def coco_index_map(data: dict) -> dict[int, int]:
    """
    COCO category ids are sparse (1 to 90). Detection models and classes.yaml use the contiguous 0 to 79 index,
    which is the rank of the category id among all categories.
    """
    ids = sorted(int(c["id"]) for c in data["categories"]) if "categories" in data else None
    return {cid: i for i, cid in enumerate(ids)} if ids else {}


def from_coco(data: dict) -> dict[str, list[GroundTruth]]:
    """COCO uses pixel boxes as [x, y, width, height]. Convert them to normalized corner boxes."""
    index = coco_index_map(data)
    sizes = {im["id"]: (im["file_name"], im["width"], im["height"]) for im in data["images"]}
    out: dict[str, list[GroundTruth]] = {name: [] for name, _, _ in sizes.values()}
    for a in data["annotations"]:
        if a.get("iscrowd"):
            continue
        name, w, h = sizes[a["image_id"]]
        x, y, bw, bh = a["bbox"]
        cid = int(a["category_id"])
        out[name].append(GroundTruth(index.get(cid, cid), x / w, y / h, (x + bw) / w, (y + bh) / h))
    return out


def onnx_predictor(model: Path, input_size: int, class_ids: set[int], score: float = 0.25, nms: float = 0.45) -> Predictor:
    """YOLOX-style predictor on onnxruntime. Imports lazily so the rest of the tools work without it."""
    import onnxruntime as ort
    from PIL import Image

    session = ort.InferenceSession(str(model), providers=["CPUExecutionProvider"])
    input_name = session.get_inputs()[0].name

    def predict(image_path: Path) -> list[Detection]:
        image = Image.open(image_path).convert("RGB")
        width, height = image.size
        scale, pad = decode.letterbox_params((width, height), input_size)
        resized = image.resize((round(width * scale), round(height * scale)), Image.BILINEAR)
        canvas = np.full((input_size, input_size, 3), 114, dtype=np.uint8)
        canvas[: resized.height, : resized.width] = np.asarray(resized)
        tensor = canvas[:, :, ::-1].transpose(2, 0, 1)[None].astype(np.float32)  # RGB to BGR, channels first
        output = session.run(None, {input_name: tensor})[0]
        return decode.postprocess(output, input_size, (width, height), scale, pad, score, nms, class_ids)

    return predict


def run(predict: Predictor, image_dir: Path, ground_truth: dict[str, list[GroundTruth]], class_ids: list[int],
        iou: float = 0.5, operating_score: float = 0.3) -> tuple[EvalResult, list[float]]:
    predictions: dict[str, list[Detection]] = {}
    latencies: list[float] = []
    for name in ground_truth:
        start = time.perf_counter()
        predictions[name] = predict(Path(image_dir) / name)
        latencies.append((time.perf_counter() - start) * 1000.0)
    return evaluate(predictions, ground_truth, class_ids, iou, operating_score), latencies


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--model", type=Path, required=True)
    p.add_argument("--images", type=Path, required=True)
    p.add_argument("--annotations", type=Path, required=True)
    p.add_argument("--coco", action="store_true", help="annotations are a COCO instances file")
    p.add_argument("--classes", type=Path, default=DEFAULT_YAML)
    p.add_argument("--input-size", type=int, default=416)
    p.add_argument("--score", type=float, default=0.3, help="operating score threshold")
    p.add_argument("--iou", type=float, default=0.5)
    p.add_argument("--out", type=Path, help="write results as JSON")
    args = p.parse_args(argv)

    classes = load_classes(args.classes)
    ids = [c.id for c in classes]
    labels = {c.id: c.label for c in classes}
    gt = load_annotations(args.annotations, args.coco)
    # Keep only supported classes in the ground truth, since the game never asks for the others.
    gt = {img: [g for g in items if g.class_id in ids] for img, items in gt.items()}

    predictor = onnx_predictor(args.model, args.input_size, set(ids), min(args.score, 0.25))
    result, latencies = run(predictor, args.images, gt, ids, args.iou, args.score)

    print(result.table(labels))
    lat = np.array(latencies)
    print(f"\nimages {len(lat)}  desktop CPU latency ms: mean {lat.mean():.1f}  p95 {np.percentile(lat, 95):.1f}"
          f"  (this PC, not the phone)")
    if args.out:
        payload = result.to_dict(labels)
        payload["model"] = args.model.name
        payload["desktop_cpu_latency_ms"] = {"mean": float(lat.mean()), "p95": float(np.percentile(lat, 95))}
        args.out.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())

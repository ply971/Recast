"""Writes a small fixture that the Unity YoloxDecoder tests read, so the C# port is checked against this Python code.

    python make_parity_fixture.py

The raw model output for 416 x 416 input has 3549 predictions of 85 values each, mostly zero. The fixture stores
only the non-zero predictions and the detections the Python decoder produces from them.
"""
from __future__ import annotations

import json
from pathlib import Path

import numpy as np

from rf_ml import decode

OUT = Path(__file__).resolve().parents[1] / "Assets" / "RealityForge" / "Tests" / "EditMode" / "Fixtures" / "yolox_parity.json"
SIZE = 416
CLASSES = 80


def raw_for_pixel_box(index: int, cx: float, cy: float, w: float, h: float, stride: int, grid_x: int, grid_y: int):
    return [cx / stride - grid_x, cy / stride - grid_y, float(np.log(w / stride)), float(np.log(h / stride))]


def build_case():
    """Several objects, one duplicate that NMS must suppress, one weak prediction, and one unsupported class."""
    grid, stride = decode.grids_and_strides(SIZE)
    predictions = []

    def add(cx, cy, w, h, objectness, class_id, class_score, strd=8):
        n = SIZE // strd
        offset = {8: 0, 16: 52 * 52, 32: 52 * 52 + 26 * 26}[strd]
        gx, gy = int(cx // strd), int(cy // strd)
        index = offset + gy * n + gx
        predictions.append({
            "index": index, "raw": raw_for_pixel_box(index, cx, cy, w, h, strd, gx, gy),
            "objectness": objectness, "class_id": class_id, "class_score": class_score,
        })

    add(120, 100, 64, 96, 0.95, 39, 0.90)          # bottle
    add(124, 104, 60, 92, 0.80, 39, 0.85)          # duplicate of the bottle, lower score, must be suppressed
    add(300, 260, 80, 60, 0.90, 41, 0.80, 16)      # cup on the 16 stride scale
    add(200, 340, 150, 110, 0.85, 73, 0.75, 32)    # book on the 32 stride scale
    add(60, 300, 40, 40, 0.50, 45, 0.50)           # weak bowl, score 0.25, below threshold
    add(340, 60, 70, 70, 0.95, 0, 0.95)            # person: not a supported class
    return predictions


def main():
    predictions = build_case()
    output = np.zeros((1, 3549, 5 + CLASSES), dtype=np.float32)
    for p in predictions:
        output[0, p["index"], 0:4] = p["raw"]
        output[0, p["index"], 4] = p["objectness"]
        output[0, p["index"], 5 + p["class_id"]] = p["class_score"]

    supported = {39, 41, 45, 73, 56, 63, 24, 67, 64, 66, 65, 75, 76, 74, 77}
    stretched = decode.postprocess(output, SIZE, (SIZE, SIZE), 1.0, (0.0, 0.0), 0.3, 0.45, supported)

    image_w, image_h = 800, 600
    scale, pad = decode.letterbox_params((image_w, image_h), SIZE)
    letterboxed = decode.postprocess(output, SIZE, (image_w, image_h), scale, pad, 0.3, 0.45, supported)

    def dump(dets):
        return [{"class_id": d.class_id, "score": d.score, "box": [d.x1, d.y1, d.x2, d.y2]} for d in dets]

    fixture = {
        "input_size": SIZE,
        "supported_classes": sorted(supported),
        "score_threshold": 0.3,
        "nms_iou": 0.45,
        "predictions": predictions,
        "expected_stretched": dump(stretched),
        "letterbox": {"image_width": image_w, "image_height": image_h, "scale": scale, "pad_x": pad[0], "pad_y": pad[1]},
        "expected_letterboxed": dump(letterboxed),
    }
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(fixture, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"wrote {OUT} with {len(stretched)} stretched and {len(letterboxed)} letterboxed detections")


if __name__ == "__main__":
    main()

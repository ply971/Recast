"""Model output decoding for YOLOX-style detectors, and non-maximum suppression.

YOLOX ONNX files from the official release output raw grid predictions of shape (1, N, 85):
[cx, cy, w, h, objectness, 80 class scores]. The raw form needs the grid and stride decode below.
Input to the model is a letterboxed BGR image, 0 to 255 floats, channels first. No mean or scale.
Boxes returned here are normalized to the ORIGINAL image, origin top left, y down, like Unity's
ObjectObservation2D (PROJECT_SPEC and ARCHITECTURE section 6).
"""
from __future__ import annotations

from dataclasses import dataclass

import numpy as np

STRIDES = (8, 16, 32)


@dataclass(frozen=True)
class Detection:
    class_id: int
    score: float
    x1: float
    y1: float
    x2: float
    y2: float

    @property
    def box(self) -> tuple[float, float, float, float]:
        return (self.x1, self.y1, self.x2, self.y2)


def grids_and_strides(input_size: int, strides: tuple[int, ...] = STRIDES) -> tuple[np.ndarray, np.ndarray]:
    """Cell coordinates and stride for every prediction, in the order the model concatenates its scales."""
    grids, expanded = [], []
    for s in strides:
        n = input_size // s
        ys, xs = np.meshgrid(np.arange(n), np.arange(n), indexing="ij")
        grids.append(np.stack((xs, ys), axis=2).reshape(-1, 2))
        expanded.append(np.full((n * n, 1), s))
    return np.concatenate(grids, axis=0).astype(np.float32), np.concatenate(expanded, axis=0).astype(np.float32)


def decode_raw(output: np.ndarray, input_size: int) -> np.ndarray:
    """Turn raw grid predictions into pixel-space centre/size predictions. Returns a new array."""
    out = np.array(output, dtype=np.float32, copy=True).reshape(-1, output.shape[-1])
    grid, stride = grids_and_strides(input_size)
    if out.shape[0] != grid.shape[0]:
        raise ValueError(f"expected {grid.shape[0]} predictions for input {input_size}, got {out.shape[0]}")
    out[:, :2] = (out[:, :2] + grid) * stride
    out[:, 2:4] = np.exp(out[:, 2:4]) * stride
    return out


def iou_matrix(box: np.ndarray, boxes: np.ndarray) -> np.ndarray:
    """IoU of one box (x1, y1, x2, y2) against many."""
    x1 = np.maximum(box[0], boxes[:, 0])
    y1 = np.maximum(box[1], boxes[:, 1])
    x2 = np.minimum(box[2], boxes[:, 2])
    y2 = np.minimum(box[3], boxes[:, 3])
    inter = np.clip(x2 - x1, 0, None) * np.clip(y2 - y1, 0, None)
    area_a = max(0.0, (box[2] - box[0]) * (box[3] - box[1]))
    area_b = np.clip(boxes[:, 2] - boxes[:, 0], 0, None) * np.clip(boxes[:, 3] - boxes[:, 1], 0, None)
    union = area_a + area_b - inter
    return np.where(union > 0, inter / np.maximum(union, 1e-12), 0.0)


def nms(boxes: np.ndarray, scores: np.ndarray, iou_threshold: float) -> list[int]:
    """Greedy non-maximum suppression. Returns indices of kept boxes, best first."""
    order = np.argsort(-scores)
    keep: list[int] = []
    while order.size > 0:
        i = int(order[0])
        keep.append(i)
        if order.size == 1:
            break
        overlaps = iou_matrix(boxes[i], boxes[order[1:]])
        order = order[1:][overlaps <= iou_threshold]
    return keep


def postprocess(
    output: np.ndarray,
    input_size: int,
    image_size: tuple[int, int],
    scale: float,
    pad: tuple[float, float] = (0.0, 0.0),
    score_threshold: float = 0.3,
    nms_threshold: float = 0.45,
    class_ids: set[int] | None = None,
    already_decoded: bool = False,
) -> list[Detection]:
    """
    output: model output (1, N, 5 + classes). image_size: original (width, height).
    scale: letterbox scale applied to the image. pad: (left, top) padding in input pixels.
    class_ids: keep only these classes, or all when None.
    """
    preds = np.asarray(output).reshape(-1, output.shape[-1])
    preds = preds if already_decoded else decode_raw(preds, input_size)

    scores_all = preds[:, 4:5] * preds[:, 5:]
    class_idx = np.argmax(scores_all, axis=1)
    scores = scores_all[np.arange(len(preds)), class_idx]
    mask = scores >= score_threshold
    if class_ids is not None:
        mask &= np.isin(class_idx, list(class_ids))
    if not mask.any():
        return []

    preds, class_idx, scores = preds[mask], class_idx[mask], scores[mask]
    cx, cy, w, h = preds[:, 0], preds[:, 1], preds[:, 2], preds[:, 3]
    boxes = np.stack((cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2), axis=1)

    # Undo the letterbox: remove padding, divide by scale, then normalize by the original image size.
    boxes[:, [0, 2]] = (boxes[:, [0, 2]] - pad[0]) / scale / image_size[0]
    boxes[:, [1, 3]] = (boxes[:, [1, 3]] - pad[1]) / scale / image_size[1]
    boxes = np.clip(boxes, 0.0, 1.0)

    result: list[Detection] = []
    for cid in np.unique(class_idx):  # class-aware NMS
        sel = np.where(class_idx == cid)[0]
        for k in nms(boxes[sel], scores[sel], nms_threshold):
            j = sel[k]
            b = boxes[j]
            result.append(Detection(int(cid), float(scores[j]), float(b[0]), float(b[1]), float(b[2]), float(b[3])))
    result.sort(key=lambda d: -d.score)
    return result


def letterbox_params(image_size: tuple[int, int], input_size: int, centered: bool = False) -> tuple[float, tuple[float, float]]:
    """
    Scale and (left, top) padding that fit an image into a square input while keeping its aspect ratio.
    YOLOX places the resized image at the top left and pads right and bottom (centered=False).
    """
    w, h = image_size
    scale = min(input_size / w, input_size / h)
    if not centered:
        return scale, (0.0, 0.0)
    new_w, new_h = round(w * scale), round(h * scale)
    return scale, ((input_size - new_w) / 2.0, (input_size - new_h) / 2.0)

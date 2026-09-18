"""Detection quality metrics: per-class precision, recall and average precision at an IoU threshold."""
from __future__ import annotations

from dataclasses import dataclass, field

import numpy as np

from .decode import Detection, iou_matrix


@dataclass(frozen=True)
class GroundTruth:
    class_id: int
    x1: float
    y1: float
    x2: float
    y2: float

    @property
    def box(self) -> tuple[float, float, float, float]:
        return (self.x1, self.y1, self.x2, self.y2)


@dataclass
class ClassResult:
    class_id: int
    ground_truth: int = 0
    detections: int = 0
    true_positives: int = 0
    false_positives: int = 0
    false_negatives: int = 0
    precision: float = 0.0
    recall: float = 0.0
    average_precision: float = 0.0


@dataclass
class EvalResult:
    iou_threshold: float
    score_threshold: float
    per_class: dict[int, ClassResult] = field(default_factory=dict)

    @property
    def mean_ap(self) -> float:
        with_gt = [c.average_precision for c in self.per_class.values() if c.ground_truth > 0]
        return float(np.mean(with_gt)) if with_gt else 0.0

    @property
    def precision(self) -> float:
        tp = sum(c.true_positives for c in self.per_class.values())
        fp = sum(c.false_positives for c in self.per_class.values())
        return tp / (tp + fp) if tp + fp else 0.0

    @property
    def recall(self) -> float:
        tp = sum(c.true_positives for c in self.per_class.values())
        gt = sum(c.ground_truth for c in self.per_class.values())
        return tp / gt if gt else 0.0

    def table(self, labels: dict[int, str] | None = None) -> str:
        labels = labels or {}
        rows = [f"{'class':<14}{'GT':>5}{'det':>6}{'TP':>5}{'FP':>5}{'FN':>5}{'prec':>7}{'recall':>8}{'AP':>7}"]
        for cid in sorted(self.per_class):
            c = self.per_class[cid]
            name = labels.get(cid, str(cid))
            rows.append(f"{name:<14}{c.ground_truth:>5}{c.detections:>6}{c.true_positives:>5}{c.false_positives:>5}"
                        f"{c.false_negatives:>5}{c.precision:>7.2f}{c.recall:>8.2f}{c.average_precision:>7.2f}")
        rows.append(f"{'ALL':<14}{sum(c.ground_truth for c in self.per_class.values()):>5}"
                    f"{sum(c.detections for c in self.per_class.values()):>6}"
                    f"{sum(c.true_positives for c in self.per_class.values()):>5}"
                    f"{sum(c.false_positives for c in self.per_class.values()):>5}"
                    f"{sum(c.false_negatives for c in self.per_class.values()):>5}"
                    f"{self.precision:>7.2f}{self.recall:>8.2f}{self.mean_ap:>7.2f}")
        rows.append(f"IoU {self.iou_threshold:.2f}, operating score threshold {self.score_threshold:.2f}, mAP over classes with ground truth")
        return "\n".join(rows)

    def to_dict(self, labels: dict[int, str] | None = None) -> dict:
        labels = labels or {}
        return {
            "iou_threshold": self.iou_threshold,
            "score_threshold": self.score_threshold,
            "mean_ap": self.mean_ap,
            "precision": self.precision,
            "recall": self.recall,
            "classes": [
                {"class_id": c.class_id, "label": labels.get(c.class_id), "ground_truth": c.ground_truth,
                 "detections": c.detections, "tp": c.true_positives, "fp": c.false_positives, "fn": c.false_negatives,
                 "precision": c.precision, "recall": c.recall, "average_precision": c.average_precision}
                for _, c in sorted(self.per_class.items())
            ],
        }


def average_precision(recall: np.ndarray, precision: np.ndarray) -> float:
    """Area under the precision-recall curve, all-point interpolation (Pascal VOC 2010 style)."""
    if recall.size == 0:
        return 0.0
    r = np.concatenate(([0.0], recall, [1.0]))
    p = np.concatenate(([0.0], precision, [0.0]))
    for i in range(p.size - 2, -1, -1):
        p[i] = max(p[i], p[i + 1])
    idx = np.where(r[1:] != r[:-1])[0]
    return float(np.sum((r[idx + 1] - r[idx]) * p[idx + 1]))


def evaluate(
    predictions: dict[str, list[Detection]],
    ground_truth: dict[str, list[GroundTruth]],
    class_ids: list[int],
    iou_threshold: float = 0.5,
    operating_score: float = 0.3,
) -> EvalResult:
    """
    predictions and ground_truth map an image id to its detections and labelled boxes, both normalized.
    AP uses every detection. Precision, recall and the TP/FP/FN counts use only detections at or above
    operating_score, the threshold the game would actually run with.
    """
    result = EvalResult(iou_threshold, operating_score)
    images = set(predictions) | set(ground_truth)

    for cid in class_ids:
        cr = ClassResult(cid)
        gt_by_image = {img: [g for g in ground_truth.get(img, []) if g.class_id == cid] for img in images}
        cr.ground_truth = sum(len(v) for v in gt_by_image.values())

        dets = [(d.score, img, d) for img in images for d in predictions.get(img, []) if d.class_id == cid]
        dets.sort(key=lambda t: -t[0])
        cr.detections = sum(1 for s, _, _ in dets if s >= operating_score)

        matched: dict[str, set[int]] = {img: set() for img in images}
        tp_flags: list[int] = []
        for score, img, d in dets:
            gts = gt_by_image[img]
            hit = 0
            if gts:
                overlaps = iou_matrix(np.array(d.box), np.array([g.box for g in gts]))
                for j in np.argsort(-overlaps):
                    if overlaps[j] < iou_threshold:
                        break
                    if int(j) not in matched[img]:
                        matched[img].add(int(j))
                        hit = 1
                        break
            tp_flags.append(hit)
            if score >= operating_score:
                if hit:
                    cr.true_positives += 1
                else:
                    cr.false_positives += 1

        cr.false_negatives = cr.ground_truth - cr.true_positives
        tp_cum = np.cumsum(tp_flags) if tp_flags else np.array([])
        fp_cum = np.cumsum([1 - f for f in tp_flags]) if tp_flags else np.array([])
        if cr.ground_truth and tp_flags:
            recall = tp_cum / cr.ground_truth
            precision = tp_cum / np.maximum(tp_cum + fp_cum, 1e-12)
            cr.average_precision = average_precision(recall, precision)
        if cr.true_positives + cr.false_positives:
            cr.precision = cr.true_positives / (cr.true_positives + cr.false_positives)
        if cr.ground_truth:
            cr.recall = cr.true_positives / cr.ground_truth
        result.per_class[cid] = cr
    return result

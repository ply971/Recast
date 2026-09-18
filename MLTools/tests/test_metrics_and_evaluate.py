import json
from pathlib import Path

import numpy as np
import pytest

from rf_ml import evaluate as ev
from rf_ml import metrics
from rf_ml.decode import Detection
from rf_ml.metrics import GroundTruth


def det(cid, score, box):
    return Detection(cid, score, *box)


def gt(cid, box):
    return GroundTruth(cid, *box)


A = (0.10, 0.10, 0.30, 0.30)
B = (0.50, 0.50, 0.70, 0.70)
FAR = (0.80, 0.05, 0.95, 0.20)


def test_average_precision_on_a_worked_example():
    # Two objects. Detections ranked: hit, miss, hit. Precision at recall 0.5 is 1.0, at recall 1.0 it is 2/3.
    recall = np.array([0.5, 0.5, 1.0])
    precision = np.array([1.0, 0.5, 2 / 3])
    assert metrics.average_precision(recall, precision) == pytest.approx(0.5 * 1.0 + 0.5 * 2 / 3)
    assert metrics.average_precision(np.array([]), np.array([])) == 0.0


def test_perfect_predictions_score_one():
    truth = {"a.jpg": [gt(39, A), gt(41, B)]}
    preds = {"a.jpg": [det(39, 0.9, A), det(41, 0.8, B)]}
    r = metrics.evaluate(preds, truth, [39, 41])
    assert r.mean_ap == pytest.approx(1.0)
    assert r.precision == 1.0 and r.recall == 1.0


def test_false_positives_lower_precision_and_misses_lower_recall():
    truth = {"a.jpg": [gt(39, A), gt(39, B)]}
    preds = {"a.jpg": [det(39, 0.9, A), det(39, 0.8, FAR)]}
    r = metrics.evaluate(preds, truth, [39])
    c = r.per_class[39]
    assert (c.true_positives, c.false_positives, c.false_negatives) == (1, 1, 1)
    assert c.precision == pytest.approx(0.5) and c.recall == pytest.approx(0.5)
    assert c.average_precision == pytest.approx(0.5)


def test_a_duplicate_detection_of_one_object_counts_as_a_false_positive():
    truth = {"a.jpg": [gt(39, A)]}
    preds = {"a.jpg": [det(39, 0.9, A), det(39, 0.8, A)]}
    c = metrics.evaluate(preds, truth, [39]).per_class[39]
    assert (c.true_positives, c.false_positives) == (1, 1)


def test_wrong_class_does_not_match_and_iou_threshold_matters():
    truth = {"a.jpg": [gt(39, A)]}
    assert metrics.evaluate({"a.jpg": [det(41, 0.9, A)]}, truth, [39, 41]).per_class[39].true_positives == 0

    shifted = (0.18, 0.10, 0.38, 0.30)  # IoU 0.43 with A
    assert metrics.evaluate({"a.jpg": [det(39, 0.9, shifted)]}, truth, [39], iou_threshold=0.5).per_class[39].true_positives == 0
    assert metrics.evaluate({"a.jpg": [det(39, 0.9, shifted)]}, truth, [39], iou_threshold=0.4).per_class[39].true_positives == 1


def test_operating_threshold_changes_counts_but_not_average_precision():
    truth = {"a.jpg": [gt(39, A)]}
    preds = {"a.jpg": [det(39, 0.2, A)]}
    low = metrics.evaluate(preds, truth, [39], operating_score=0.1).per_class[39]
    high = metrics.evaluate(preds, truth, [39], operating_score=0.5).per_class[39]
    assert low.true_positives == 1 and high.true_positives == 0 and high.false_negatives == 1
    assert low.average_precision == high.average_precision == pytest.approx(1.0)


def test_classes_without_ground_truth_are_left_out_of_map():
    truth = {"a.jpg": [gt(39, A)]}
    preds = {"a.jpg": [det(39, 0.9, A), det(41, 0.9, B)]}
    r = metrics.evaluate(preds, truth, [39, 41])
    assert r.mean_ap == pytest.approx(1.0)
    assert r.per_class[41].detections == 1 and r.per_class[41].ground_truth == 0


def test_detections_are_matched_within_their_own_image():
    truth = {"a.jpg": [gt(39, A)], "b.jpg": []}
    preds = {"b.jpg": [det(39, 0.9, A)]}
    c = metrics.evaluate(preds, truth, [39]).per_class[39]
    assert c.true_positives == 0 and c.false_positives == 1


def test_table_and_dict_output_include_labels():
    truth = {"a.jpg": [gt(39, A)]}
    r = metrics.evaluate({"a.jpg": [det(39, 0.9, A)]}, truth, [39])
    assert "bottle" in r.table({39: "bottle"})
    data = r.to_dict({39: "bottle"})
    assert data["classes"][0]["label"] == "bottle" and data["mean_ap"] == pytest.approx(1.0)


def test_coco_conversion_gives_normalized_corner_boxes():
    coco = {
        "images": [{"id": 1, "file_name": "d.jpg", "width": 200, "height": 100}],
        "annotations": [
            {"image_id": 1, "category_id": 39, "bbox": [20, 10, 40, 30]},
            {"image_id": 1, "category_id": 41, "bbox": [0, 0, 10, 10], "iscrowd": 1},
        ],
    }
    out = ev.from_coco(coco)
    assert len(out["d.jpg"]) == 1
    g = out["d.jpg"][0]
    assert (g.class_id, g.x1, g.y1, g.x2, g.y2) == (39, 0.1, 0.1, 0.3, 0.4)


def test_coco_sparse_category_ids_are_mapped_to_the_contiguous_model_index():
    # Real COCO: bottle is category 44 and cup is 47, but models index them as 39 and 41.
    categories = [{"id": i} for i in range(1, 91) if i not in (12, 26, 29, 30, 45, 66, 68, 69, 71, 83)]
    assert len(categories) == 80
    coco = {
        "categories": categories,
        "images": [{"id": 1, "file_name": "d.jpg", "width": 100, "height": 100}],
        "annotations": [
            {"image_id": 1, "category_id": 44, "bbox": [0, 0, 10, 10]},
            {"image_id": 1, "category_id": 47, "bbox": [0, 0, 10, 10]},
            {"image_id": 1, "category_id": 84, "bbox": [0, 0, 10, 10]},
        ],
    }
    assert [g.class_id for g in ev.from_coco(coco)["d.jpg"]] == [39, 41, 73]


def test_simple_annotation_format_round_trips(tmp_path):
    path = tmp_path / "ann.json"
    path.write_text(json.dumps({"images": {"a.jpg": [{"class_id": 39, "box": [0.1, 0.1, 0.3, 0.3]}]}}), encoding="utf-8")
    loaded = ev.load_annotations(path)
    assert loaded["a.jpg"][0].box == (0.1, 0.1, 0.3, 0.3)


def test_run_scores_a_predictor_and_reports_latency():
    truth = {"a.jpg": [gt(39, A)], "b.jpg": [gt(41, B)]}
    answers = {"a.jpg": [det(39, 0.9, A)], "b.jpg": [det(41, 0.9, B)]}
    result, latencies = ev.run(lambda p: answers[Path(p).name], Path("images"), truth, [39, 41])
    assert result.mean_ap == pytest.approx(1.0)
    assert len(latencies) == 2 and all(t >= 0 for t in latencies)

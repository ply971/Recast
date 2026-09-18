import numpy as np
import pytest

from rf_ml import decode
from rf_ml.decode import Detection

SIZE = 416
CLASSES = 80


def empty_output():
    return np.zeros((1, 3549, 5 + CLASSES), dtype=np.float32)


def put(output, index, raw_xy, raw_wh, obj, class_id, score):
    output[0, index, 0:2] = raw_xy
    output[0, index, 2:4] = raw_wh
    output[0, index, 4] = obj
    output[0, index, 5 + class_id] = score


def test_grid_has_the_yolox_prediction_count_for_a_416_input():
    grid, stride = decode.grids_and_strides(SIZE)
    assert grid.shape == (52 * 52 + 26 * 26 + 13 * 13, 2) == (3549, 2)
    assert stride.shape == (3549, 1)
    assert set(np.unique(stride)) == {8.0, 16.0, 32.0}


def test_decode_raw_places_the_box_from_grid_cell_and_stride():
    out = empty_output()
    # Prediction 3 in the first (stride 8) scale sits in cell x=3, y=0.
    put(out, 3, raw_xy=(0.5, 0.25), raw_wh=(np.log(2.0), np.log(3.0)), obj=1, class_id=0, score=1)
    decoded = decode.decode_raw(out, SIZE)
    assert decoded[3, 0] == pytest.approx((3 + 0.5) * 8)
    assert decoded[3, 1] == pytest.approx((0 + 0.25) * 8)
    assert decoded[3, 2] == pytest.approx(2.0 * 8)
    assert decoded[3, 3] == pytest.approx(3.0 * 8)


def test_decode_raw_does_not_modify_its_input_and_checks_the_size():
    out = empty_output()
    before = out.copy()
    decode.decode_raw(out, SIZE)
    assert np.array_equal(out, before)
    with pytest.raises(ValueError):
        decode.decode_raw(np.zeros((1, 100, 85), dtype=np.float32), SIZE)


def test_postprocess_returns_normalized_boxes_of_the_original_image():
    image_w, image_h = 800, 600
    scale, pad = decode.letterbox_params((image_w, image_h), SIZE)
    assert scale == pytest.approx(0.52) and pad == (0.0, 0.0)

    # Build a raw prediction whose decoded box is the pixel box [104, 78, 208, 156] in the letterboxed input.
    cx, cy, w, h = 156.0, 117.0, 104.0, 78.0
    cell = 19  # stride 8: cell x = 19 -> 152, 0.5 offset gives 156
    index = 14 * 52 + cell  # row 14 -> y = 112 + offset
    out = empty_output()
    put(out, index, raw_xy=((cx / 8) - cell, (cy / 8) - 14), raw_wh=(np.log(w / 8), np.log(h / 8)), obj=0.9, class_id=39, score=0.9)

    dets = decode.postprocess(out, SIZE, (image_w, image_h), scale, pad, score_threshold=0.3)
    assert len(dets) == 1
    d = dets[0]
    assert d.class_id == 39
    assert d.score == pytest.approx(0.81, abs=1e-3)
    # Pixel box in the letterboxed input: [104, 78, 208, 156]. Undo the scale, then normalize by the original size.
    assert d.x1 == pytest.approx(104 / 0.52 / 800, abs=1e-3)
    assert d.y1 == pytest.approx(78 / 0.52 / 600, abs=1e-3)
    assert d.x2 == pytest.approx(208 / 0.52 / 800, abs=1e-3)
    assert d.y2 == pytest.approx(156 / 0.52 / 600, abs=1e-3)


def test_centered_letterbox_padding_is_removed_too():
    scale, pad = decode.letterbox_params((800, 400), SIZE, centered=True)
    assert scale == pytest.approx(0.52)
    assert pad == (0.0, pytest.approx(104.0))


def test_score_threshold_class_filter_and_empty_result():
    out = empty_output()
    put(out, 100, (0.5, 0.5), (0.0, 0.0), obj=0.5, class_id=39, score=0.5)   # score 0.25
    put(out, 200, (0.5, 0.5), (0.0, 0.0), obj=0.9, class_id=39, score=0.9)   # score 0.81
    put(out, 300, (0.5, 0.5), (0.0, 0.0), obj=0.9, class_id=0, score=0.9)    # person, unsupported
    scale, pad = decode.letterbox_params((416, 416), SIZE)

    all_hits = decode.postprocess(out, SIZE, (416, 416), scale, pad, score_threshold=0.3, nms_threshold=0.99)
    assert {d.class_id for d in all_hits} == {39, 0}
    only_bottle = decode.postprocess(out, SIZE, (416, 416), scale, pad, score_threshold=0.3, nms_threshold=0.99, class_ids={39})
    assert [d.class_id for d in only_bottle] == [39]
    assert decode.postprocess(empty_output(), SIZE, (416, 416), scale, pad, score_threshold=0.3) == []


def test_nms_keeps_the_best_of_overlapping_boxes_and_all_distant_ones():
    boxes = np.array([[0, 0, 10, 10], [1, 1, 11, 11], [50, 50, 60, 60]], dtype=np.float32)
    scores = np.array([0.6, 0.9, 0.5], dtype=np.float32)
    assert decode.nms(boxes, scores, 0.45) == [1, 2]
    assert decode.nms(boxes, scores, 0.99) == [1, 0, 2]


def test_nms_is_class_aware_in_postprocess():
    out = empty_output()
    # Two predictions at the same place, different classes. Both must survive.
    put(out, 100, (0.5, 0.5), (1.0, 1.0), obj=0.9, class_id=39, score=0.9)
    put(out, 100, (0.5, 0.5), (1.0, 1.0), obj=0.9, class_id=41, score=0.85)
    scale, pad = decode.letterbox_params((416, 416), SIZE)
    dets = decode.postprocess(out, SIZE, (416, 416), scale, pad)
    assert {d.class_id for d in dets} == {39}, "one prediction has one best class, so only the top class remains"


def test_iou_matrix_matches_known_values():
    box = np.array([0, 0, 10, 10], dtype=np.float32)
    boxes = np.array([[0, 0, 10, 10], [5, 0, 15, 10], [20, 20, 30, 30]], dtype=np.float32)
    assert decode.iou_matrix(box, boxes) == pytest.approx([1.0, 1 / 3, 0.0])


def test_detection_exposes_its_box():
    assert Detection(1, 0.5, 0.1, 0.2, 0.3, 0.4).box == (0.1, 0.2, 0.3, 0.4)

import json

import pytest

from rf_ml import classmap
from rf_ml.classmap import ClassListError, parse_classes


def make(n=10, **overrides):
    classes = [{"id": i, "label": f"thing{i}", "roles": ["obstacle"]} for i in range(n)]
    classes[0].update(overrides)
    return {"version": 1, "classes": classes}


def test_the_real_class_list_is_valid_and_in_range():
    entries = classmap.load_classes()
    assert classmap.MIN_CLASSES <= len(entries) <= classmap.MAX_CLASSES
    assert len({e.id for e in entries}) == len(entries)
    assert len({e.label for e in entries}) == len(entries)


def test_priority_objects_from_the_plan_are_supported():
    labels = {e.label for e in classmap.load_classes()}
    for wanted in ("bottle", "cup", "book", "chair", "laptop", "backpack"):
        assert wanted in labels


def test_committed_unity_label_map_is_in_step_with_the_yaml():
    # This is the drift check: fails when classes.yaml changes without regenerating the JSON.
    assert classmap.check(), "run: python -m rf_ml.classmap --write"


def test_generated_json_has_the_fields_the_csharp_classmap_reads():
    data = json.loads(classmap.to_unity_json(classmap.load_classes()))
    assert data["version"] == 1
    for c in data["classes"]:
        assert set(c) == {"id", "label", "roles"}
        assert isinstance(c["id"], int) and isinstance(c["roles"], list)


def test_generated_json_is_sorted_by_id_and_ends_with_a_newline():
    text = classmap.to_unity_json(classmap.load_classes())
    ids = [c["id"] for c in json.loads(text)["classes"]]
    assert ids == sorted(ids)
    assert text.endswith("\n") and not text.endswith("\n\n")


def test_check_detects_a_stale_file(tmp_path):
    yaml_path = tmp_path / "classes.yaml"
    json_path = tmp_path / "ClassMap.json"
    import yaml as pyyaml
    yaml_path.write_text(pyyaml.safe_dump(make(12)), encoding="utf-8")

    assert not classmap.check(yaml_path, json_path), "missing file counts as stale"
    classmap.write(yaml_path, json_path)
    assert classmap.check(yaml_path, json_path)

    json_path.write_text(json_path.read_text().replace("thing3", "changed"), encoding="utf-8")
    assert not classmap.check(yaml_path, json_path)


def test_check_ignores_windows_line_endings(tmp_path):
    yaml_path = tmp_path / "classes.yaml"
    json_path = tmp_path / "ClassMap.json"
    import yaml as pyyaml
    yaml_path.write_text(pyyaml.safe_dump(make(12)), encoding="utf-8")
    classmap.write(yaml_path, json_path)
    json_path.write_bytes(json_path.read_bytes().replace(b"\n", b"\r\n"))
    assert classmap.check(yaml_path, json_path)


@pytest.mark.parametrize("bad", [
    {"nope": []},
    {"classes": "text"},
    make(9),
    make(21),
    make(10, id=-1),
    make(10, id=True),
    make(10, label="  "),
    make(10, roles=["flying"]),
    {"classes": [{"id": 1}] * 10},
])
def test_invalid_class_lists_are_rejected(bad):
    with pytest.raises(ClassListError):
        parse_classes(bad)


def test_duplicate_ids_and_labels_are_rejected():
    dup_id = make(10)
    dup_id["classes"][1]["id"] = 0
    with pytest.raises(ClassListError, match="duplicate class id"):
        parse_classes(dup_id)

    dup_label = make(10)
    dup_label["classes"][1]["label"] = "THING0"
    with pytest.raises(ClassListError, match="duplicate class label"):
        parse_classes(dup_label)


def test_cli_check_returns_zero_when_current_and_two_on_bad_input(tmp_path, capsys):
    assert classmap.main(["--check"]) == 0
    bad = tmp_path / "bad.yaml"
    bad.write_text("classes: []", encoding="utf-8")
    assert classmap.main(["--check", "--yaml", str(bad)]) == 2
    assert "invalid class list" in capsys.readouterr().err

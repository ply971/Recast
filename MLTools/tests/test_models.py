import json

import pytest

from rf_ml import models


def test_every_candidate_has_a_permissive_licence_and_a_sane_size():
    assert models.CANDIDATES
    for spec in models.CANDIDATES.values():
        assert spec.license == "Apache-2.0", f"{spec.name}: review the licence before adopting it"
        assert spec.url.startswith("https://")
        assert 1_000_000 < spec.size_bytes < 100_000_000
        assert spec.filename.endswith(".onnx")


def test_there_are_two_candidates_of_different_sizes_for_the_phone_benchmark():
    sizes = sorted(s.size_bytes for s in models.CANDIDATES.values())
    assert len(sizes) >= 2 and sizes[-1] > sizes[0] * 2


def test_sha256_of_a_known_file(tmp_path):
    f = tmp_path / "x.bin"
    f.write_bytes(b"abc")
    assert models.sha256_of(f) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"


def test_download_rejects_a_wrong_size_and_a_changed_hash(tmp_path, monkeypatch):
    lock = tmp_path / "models.lock.json"
    monkeypatch.setattr(models, "LOCK_FILE", lock)
    spec = models.CANDIDATES["yolox_nano"]
    target = tmp_path / spec.filename

    target.write_bytes(b"too small")
    with pytest.raises(RuntimeError, match="size"):
        models.download("yolox_nano", tmp_path)

    target.write_bytes(b"x" * spec.size_bytes)
    path = models.download("yolox_nano", tmp_path)
    assert path == target
    recorded = json.loads(lock.read_text())["yolox_nano"]
    assert recorded["size_bytes"] == spec.size_bytes and recorded["license"] == "Apache-2.0"

    target.write_bytes(b"y" * spec.size_bytes)
    with pytest.raises(RuntimeError, match="sha256"):
        models.download("yolox_nano", tmp_path)


def test_cli_lists_candidates_without_downloading(capsys):
    assert models.main(["--list"]) == 0
    assert "yolox_nano" in capsys.readouterr().out

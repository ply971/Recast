"""Candidate detection models: where they come from, their licences, and hash-verified download.

The choice between candidates is made from a benchmark on the reference phone, not from these numbers
(Docs/PROJECT_DECISIONS.md). This module only makes the candidates reproducible.

    python -m rf_ml.models --list
    python -m rf_ml.models --download yolox_nano yolox_tiny
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
import urllib.request
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MODELS_DIR = ROOT / "models"
LOCK_FILE = ROOT / "models.lock.json"


@dataclass(frozen=True)
class ModelSpec:
    name: str
    url: str
    license: str
    input_size: int
    size_bytes: int
    notes: str

    @property
    def filename(self) -> str:
        return self.url.rsplit("/", 1)[-1]


CANDIDATES: dict[str, ModelSpec] = {
    "yolox_nano": ModelSpec(
        "yolox_nano",
        "https://github.com/Megvii-BaseDetection/YOLOX/releases/download/0.1.1rc0/yolox_nano.onnx",
        "Apache-2.0", 416, 3659407,
        "Smallest option. 0.9M parameters. Detector only, 80 COCO classes, raw grid output.",
    ),
    "yolox_tiny": ModelSpec(
        "yolox_tiny",
        "https://github.com/Megvii-BaseDetection/YOLOX/releases/download/0.1.1rc0/yolox_tiny.onnx",
        "Apache-2.0", 416, 20219662,
        "Larger and more accurate than nano. 5M parameters. Same output format.",
    ),
}


def sha256_of(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def load_lock() -> dict:
    return json.loads(LOCK_FILE.read_text(encoding="utf-8")) if LOCK_FILE.exists() else {}


def save_lock(lock: dict) -> None:
    LOCK_FILE.write_text(json.dumps(lock, indent=2, sort_keys=True) + "\n", encoding="utf-8", newline="\n")


def download(name: str, directory: Path = MODELS_DIR) -> Path:
    """Downloads a candidate and checks it. The first download records the hash. Later ones must match it."""
    spec = CANDIDATES[name]
    directory.mkdir(parents=True, exist_ok=True)
    target = directory / spec.filename
    if not target.exists():
        print(f"downloading {spec.url}")
        urllib.request.urlretrieve(spec.url, target)

    size = target.stat().st_size
    if size != spec.size_bytes:
        raise RuntimeError(f"{spec.filename}: size {size} does not match the expected {spec.size_bytes}")

    digest = sha256_of(target)
    lock = load_lock()
    known = lock.get(name, {}).get("sha256")
    if known and known != digest:
        raise RuntimeError(f"{spec.filename}: sha256 {digest} does not match the locked {known}")
    lock[name] = {"file": spec.filename, "sha256": digest, "size_bytes": size, "license": spec.license, "source": spec.url}
    save_lock(lock)
    return target


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--list", action="store_true")
    parser.add_argument("--download", nargs="+", choices=sorted(CANDIDATES))
    args = parser.parse_args(argv)

    if args.list or not args.download:
        for s in CANDIDATES.values():
            print(f"{s.name:<12} {s.license:<11} input {s.input_size}  {s.size_bytes / 1e6:5.1f} MB  {s.notes}")
        return 0
    for name in args.download:
        print(f"{name}: {download(name)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

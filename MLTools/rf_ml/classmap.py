"""Load and validate classes.yaml and generate the Unity label map from it.

The generated JSON is committed so the Unity project works without Python. A drift check (--check) fails when
the committed file no longer matches classes.yaml, which is how the two are kept in step (S2-T02).

    python -m rf_ml.classmap --write     regenerate the Unity JSON
    python -m rf_ml.classmap --check     exit 1 when the committed JSON is stale
"""
from __future__ import annotations

import argparse
import json
import sys
from dataclasses import dataclass
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_YAML = ROOT / "classes.yaml"
DEFAULT_JSON = ROOT.parent / "Assets" / "RealityForge" / "Perception" / "Resources" / "ClassMap.json"

ALLOWED_ROLES = {"obstacle", "cover", "platform-anchor", "puzzle-object"}
MIN_CLASSES = 10
MAX_CLASSES = 20


class ClassListError(ValueError):
    """The class list is invalid."""


@dataclass(frozen=True)
class ClassEntry:
    id: int
    label: str
    roles: tuple[str, ...]


def load_classes(path: Path = DEFAULT_YAML) -> list[ClassEntry]:
    data = yaml.safe_load(Path(path).read_text(encoding="utf-8"))
    return parse_classes(data)


def parse_classes(data: object) -> list[ClassEntry]:
    if not isinstance(data, dict) or "classes" not in data:
        raise ClassListError("classes.yaml needs a top-level 'classes' list")
    raw = data["classes"]
    if not isinstance(raw, list):
        raise ClassListError("'classes' must be a list")
    if not MIN_CLASSES <= len(raw) <= MAX_CLASSES:
        raise ClassListError(f"expected {MIN_CLASSES} to {MAX_CLASSES} classes, found {len(raw)}")

    seen_ids: set[int] = set()
    seen_labels: set[str] = set()
    entries: list[ClassEntry] = []
    for item in raw:
        if not isinstance(item, dict) or "id" not in item or "label" not in item:
            raise ClassListError(f"every class needs an id and a label: {item!r}")
        cid, label = item["id"], str(item["label"]).strip()
        if not isinstance(cid, int) or isinstance(cid, bool) or cid < 0:
            raise ClassListError(f"class id must be a non-negative integer: {item!r}")
        if not label:
            raise ClassListError(f"class {cid} has an empty label")
        roles = item.get("roles") or []
        if not isinstance(roles, list) or any(r not in ALLOWED_ROLES for r in roles):
            raise ClassListError(f"class {label!r} has an unknown role, allowed: {sorted(ALLOWED_ROLES)}")
        if cid in seen_ids:
            raise ClassListError(f"duplicate class id {cid}")
        if label.lower() in seen_labels:
            raise ClassListError(f"duplicate class label {label!r}")
        seen_ids.add(cid)
        seen_labels.add(label.lower())
        entries.append(ClassEntry(cid, label, tuple(roles)))
    return entries


def to_unity_json(entries: list[ClassEntry], version: int = 1) -> str:
    """The exact text written for Unity. Field names match the C# ClassMap and ClassEntry classes."""
    payload = {
        "version": version,
        "classes": [{"id": e.id, "label": e.label, "roles": list(e.roles)} for e in sorted(entries, key=lambda e: e.id)],
    }
    return json.dumps(payload, indent=2) + "\n"


def write(yaml_path: Path = DEFAULT_YAML, json_path: Path = DEFAULT_JSON) -> Path:
    text = to_unity_json(load_classes(yaml_path), _version(yaml_path))
    json_path.parent.mkdir(parents=True, exist_ok=True)
    json_path.write_text(text, encoding="utf-8", newline="\n")
    return json_path


def check(yaml_path: Path = DEFAULT_YAML, json_path: Path = DEFAULT_JSON) -> bool:
    """True when the committed JSON matches what classes.yaml would generate."""
    if not json_path.exists():
        return False
    expected = to_unity_json(load_classes(yaml_path), _version(yaml_path))
    return json_path.read_text(encoding="utf-8").replace("\r\n", "\n") == expected


def _version(yaml_path: Path) -> int:
    data = yaml.safe_load(Path(yaml_path).read_text(encoding="utf-8"))
    return int(data.get("version", 1))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--yaml", type=Path, default=DEFAULT_YAML)
    parser.add_argument("--json", type=Path, default=DEFAULT_JSON)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--write", action="store_true", help="regenerate the Unity label map")
    group.add_argument("--check", action="store_true", help="fail if the committed label map is stale")
    args = parser.parse_args(argv)

    try:
        if args.write:
            print(f"wrote {write(args.yaml, args.json)}")
            return 0
        if check(args.yaml, args.json):
            print("label map is up to date")
            return 0
        print(f"label map {args.json} is stale. Run: python -m rf_ml.classmap --write", file=sys.stderr)
        return 1
    except ClassListError as e:
        print(f"invalid class list: {e}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())

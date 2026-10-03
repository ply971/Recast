#!/usr/bin/env python3
"""Installs the editor-only 3D models for the SimLab virtual test room (S3-T08).

The models are never committed or shipped. They are downloaded from their original sites, checked against the
SHA-256 hashes in Tools/sim-assets.lock.json, and placed in the gitignored Assets/RealityForge/SimLab/ThirdParty/.
ShareTextures forbids redistribution, so its files must always come from its own site, never from a copy.

    python Tools/sim_assets.py                 install everything in the lock file
    python Tools/sim_assets.py --update-lock   rebuild the lock from the asset list below (downloads everything)

Standard library only.
"""
import argparse
import hashlib
import json
import os
import shutil
import sys
import urllib.request
import zipfile

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOCK = os.path.join(REPO, "Tools", "sim-assets.lock.json")
TARGET = os.path.join(REPO, "Assets", "RealityForge", "SimLab", "ThirdParty")
CACHE = os.path.join(REPO, "Library", "SimLabDownloads")
AGENT = {"User-Agent": "RealityForge-SimLab/1.0"}

# Poly Haven ids, CC0. The COCO class is what the detector should report for the object.
POLY_HAVEN = {
    "WoodenTable_03": None,
    "multi_cleaner_bottle": "bottle",
    "book_encyclopedia_set_01": "book",
    "ceramic_vase_01": "vase",
    "classic_laptop": "laptop",
    "wooden_bowl_01": "bowl",
    "food_apple_01": "apple",
    "bananas": "banana",
    "alarm_clock_01": "clock",
}

# ShareTextures, custom CC0 (any use, no attribution, no redistribution of the files themselves).
SHARE_TEXTURES = {
    "coffee_cup_1": {
        "coco": "cup",
        "files": [
            "https://files.sharetextures.com/file/Share-Textures/3D_coffee_cup_1.fbx",
            "https://files.sharetextures.com/file/Share-Textures/3D_coffee_cup_1-1K.zip",
        ],
    },
}


def fetch_json(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=AGENT), timeout=60) as r:
        return json.load(r)


def download(url, dest):
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    tmp = dest + ".part"
    with urllib.request.urlopen(urllib.request.Request(url, headers=AGENT), timeout=120) as r, open(tmp, "wb") as f:
        shutil.copyfileobj(r, f)
    os.replace(tmp, dest)


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def cache_path(url):
    return os.path.join(CACHE, hashlib.sha1(url.encode()).hexdigest()[:16] + "_" + url.rsplit("/", 1)[-1])


def update_lock():
    assets = []
    for asset_id, coco in POLY_HAVEN.items():
        fbx = fetch_json("https://api.polyhaven.com/files/" + asset_id)["fbx"]["1k"]["fbx"]
        files = [(fbx["url"], os.path.basename(fbx["url"]))]
        files += [(v["url"], k) for k, v in sorted(fbx["include"].items())]
        assets.append(entry(asset_id, coco, "Poly Haven", "CC0-1.0", "https://polyhaven.com/a/" + asset_id, files))
    for asset_id, spec in SHARE_TEXTURES.items():
        files = [(u, u.rsplit("/", 1)[-1]) for u in spec["files"]]
        page = "https://www.sharetextures.com/models/equipments/" + asset_id.replace("_", "-")
        assets.append(entry(asset_id, spec["coco"], "ShareTextures", "ShareTextures custom CC0 (no redistribution)", page, files))
    with open(LOCK, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"assets": assets}, f, indent=2)
        f.write("\n")
    print(f"wrote {LOCK}: {len(assets)} assets")


def entry(asset_id, coco, source, license_name, page, files):
    out = []
    for url, rel in files:
        local = cache_path(url)
        if not os.path.exists(local):
            print("download", url)
            download(url, local)
        out.append({"url": url, "path": rel, "sha256": sha256(local), "size_bytes": os.path.getsize(local)})
    return {"id": asset_id, "coco_class": coco, "source": source, "license": license_name, "page": page, "files": out}


def install():
    with open(LOCK, encoding="utf-8") as f:
        assets = json.load(f)["assets"]
    for a in assets:
        folder = os.path.join(TARGET, a["id"])
        os.makedirs(folder, exist_ok=True)
        for spec in a["files"]:
            local = cache_path(spec["url"])
            if not os.path.exists(local) or sha256(local) != spec["sha256"]:
                print("download", spec["url"])
                download(spec["url"], local)
            actual = sha256(local)
            if actual != spec["sha256"]:
                os.remove(local)
                sys.exit(f"hash mismatch for {spec['url']}: expected {spec['sha256']}, got {actual}")
            if spec["path"].lower().endswith(".zip"):
                textures = os.path.join(folder, "textures")
                os.makedirs(textures, exist_ok=True)
                with zipfile.ZipFile(local) as z:
                    for member in z.infolist():
                        name = os.path.basename(member.filename)
                        if not name:
                            continue
                        with z.open(member) as src, open(os.path.join(textures, name), "wb") as dst:
                            shutil.copyfileobj(src, dst)
            else:
                dest = os.path.join(folder, spec["path"])
                os.makedirs(os.path.dirname(dest), exist_ok=True)
                shutil.copyfile(local, dest)
        print(f"installed {a['id']} ({a['coco_class'] or 'surface'}) from {a['source']}")
    print("Done. Unity imports them on the next refresh. Then run RealityForge > SimLab > Generate Test Room.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--update-lock", action="store_true", help="rebuild the lock file from the asset list")
    args = parser.parse_args()
    update_lock() if args.update_lock else install()

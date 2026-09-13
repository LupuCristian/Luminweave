"""Fetch the small, pinned CC0 source set used by Forest Expedition.

Run with Python 3, then run build_assets.py with Blender in background mode.
The committed source manifest pins downloads. Use --refresh-sources explicitly
to discover upstream updates; ordinary rebuilds never request fresh metadata.
"""

from __future__ import annotations

import argparse
import concurrent.futures
import hashlib
import json
from pathlib import Path
import urllib.request
import zipfile
from PIL import Image

REPOSITORY = Path(__file__).resolve().parents[2]
ART = REPOSITORY / "src" / "ForestExpedition" / "Assets" / "Art"
TEXTURES = ART / "Textures"
SOURCES = ART / "SourceData~"
ASSET_IDS = (
    "forrest_ground_01", "bark_brown_02", "pine_tree_01",
    "rock_moss_set_01", "fern_02", "grass_medium_02", "gravel_ground_01", "forest_leaves_04",
)
USER_AGENT = "ForestExpeditionAssetBuild/1.0 (local game asset preparation)"
BROADLEAF_ARCHIVES = (
    {"asset": "Bark004", "size": 28326950, "md5": "d98d2ae43b1fae2748babb92f918c2a4"},
    {"asset": "LeafSet024", "size": 15211530, "md5": "6082df50f82d3e178e3ff9457c711429"},
)


def get_json(url: str) -> dict:
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    with urllib.request.urlopen(request, timeout=45) as response:
        return json.load(response)


def fetch_file(source: dict, target: Path) -> dict:
    if not target.resolve().is_relative_to(ART.resolve()):
        raise ValueError(f"Asset output escapes the art directory: {target}")
    if source["size"] > 30_000_000:
        raise ValueError(f"Individual asset exceeds the 30 MB download limit: {source['url']}")
    target.parent.mkdir(parents=True, exist_ok=True)

    def matches(data: bytes) -> bool:
        return (
            len(data) == source["size"]
            and hashlib.md5(data).hexdigest() == source["md5"]
            and ("sha256" not in source or hashlib.sha256(data).hexdigest() == source["sha256"])
        )

    data = target.read_bytes() if target.exists() else b""
    if matches(data):
        print(f"Reused {target.relative_to(ART)}", flush=True)
    else:
        request = urllib.request.Request(source["url"], headers={"User-Agent": USER_AGENT})
        with urllib.request.urlopen(request, timeout=90) as response:
            data = response.read(30_000_001)
        if not matches(data):
            raise ValueError(f"Downloaded size/checksum mismatch: {source['url']}")
        temporary = target.with_suffix(target.suffix + ".part")
        temporary.write_bytes(data)
        temporary.replace(target)
        print(f"Fetched {target.relative_to(ART)} ({len(data):,} bytes)", flush=True)
    return {
        "path": str(target.relative_to(ART)).replace("\\", "/"),
        "url": source["url"], "bytes": source["size"], "md5": source["md5"],
        "sha256": hashlib.sha256(data).hexdigest(),
    }


def discover_sources() -> list[tuple[dict, Path]]:
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as executor:
        metadata = dict(zip(ASSET_IDS, executor.map(
            lambda name: get_json(f"https://api.polyhaven.com/files/{name}"), ASSET_IDS,
        )))
    requests: list[tuple[dict, Path]] = []

    def texture(asset: str, channel: str, name: str, resolution: str = "2k", extension: str = "jpg") -> None:
        requests.append((metadata[asset][channel][resolution][extension], TEXTURES / f"{name}.{extension}"))

    for asset, prefix in [("forrest_ground_01", "forest_floor"), ("bark_brown_02", "bark"),
                          ("gravel_ground_01", "shore"), ("forest_leaves_04", "forest_litter")]:
        for channel, suffix in [("Diffuse", "albedo"), ("nor_gl", "normal"), ("Rough", "roughness")]:
            texture(asset, channel, f"{prefix}_{suffix}")
    for channel, suffix, extension in [
        ("twig_diff", "rgb", "jpg"), ("twig_alpha", "alpha", "png"),
        ("twig_nor_gl", "normal", "jpg"), ("twig_rough", "roughness", "jpg"),
    ]:
        texture("pine_tree_01", channel, f"pine_needles_{suffix}", extension=extension)

    for asset, prefix, resolution in [
        ("rock_moss_set_01", "rock", "2k"),
        ("fern_02", "fern", "2k"),
        ("grass_medium_02", "grass", "1k"),
    ]:
        model = metadata[asset]["gltf"][resolution]["gltf"]
        model_folder = SOURCES / asset
        requests.append((model, model_folder / f"{asset}.gltf"))
        for relative_path, source in model["include"].items():
            requests.append((source, model_folder / relative_path))
        for channel, suffix in [("Diffuse", "rgb" if prefix != "rock" else "albedo"), ("nor_gl", "normal"), ("Rough", "roughness")]:
            texture(asset, channel, f"{prefix}_{suffix}", resolution)
        if prefix != "rock":
            texture(asset, "Alpha", f"{prefix}_alpha", resolution, "png")

    for entry in BROADLEAF_ARCHIVES:
        filename = f"{entry['asset']}_2K-JPG.zip"
        requests.append(({**entry, "url": f"https://ambientcg.com/get?file={filename}"}, SOURCES / "broadleaf" / filename))
    return requests


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--refresh-sources", action="store_true", help="Explicitly refresh Poly Haven metadata and update the committed source lock.")
    options = parser.parse_args()
    ART.mkdir(parents=True, exist_ok=True)
    manifest_path = ART / "source-manifest.json"
    locked_files = {}
    if options.refresh_sources:
        requests = discover_sources()
    else:
        if not manifest_path.exists():
            raise FileNotFoundError("The committed source-manifest.json is missing. Restore it, or use --refresh-sources to select new upstream versions.")
        locked_files = {entry["path"]: entry for entry in json.loads(manifest_path.read_text(encoding="utf-8"))["files"]}
        requests = [({**entry, "size": entry["bytes"]}, ART / entry["path"]) for entry in locked_files.values() if "url" in entry]
        if not requests:
            raise ValueError("The source manifest contains no pinned downloads.")

    total = sum(source["size"] for source, _ in requests)
    if total > 100_000_000:
        raise ValueError(f"Source set exceeds the 100 MB budget: {total:,} bytes")
    print(f"Source set: {len(requests)} files, {total:,} bytes", flush=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as executor:
        manifest = list(executor.map(lambda item: fetch_file(*item), requests))
    for asset, prefix in [("Bark004", "birch_bark"), ("LeafSet024", "birch_leaves")]:
        archive_path = SOURCES / "broadleaf" / f"{asset}_2K-JPG.zip"
        with zipfile.ZipFile(archive_path) as archive:
            channels = [("Color", "rgb" if asset == "LeafSet024" else "albedo"), ("NormalGL", "normal"), ("Roughness", "roughness")]
            if asset == "LeafSet024":
                channels.append(("Opacity", "alpha"))
            for channel, suffix in channels:
                member = f"{asset}_2K-JPG_{channel}.jpg"
                data = archive.read(member)
                target = TEXTURES / f"{prefix}_{suffix}.jpg"
                relative_path = str(target.relative_to(ART)).replace("\\", "/")
                locked = locked_files.get(relative_path)
                if locked and hashlib.sha256(data).hexdigest() != locked["sha256"]:
                    raise ValueError(f"Archive member differs from source lock: {relative_path}")
                if not target.exists() or target.read_bytes() != data:
                    target.write_bytes(data)
                manifest.append({
                    "path": str(target.relative_to(ART)).replace("\\", "/"),
                    "archive": str(archive_path.relative_to(ART)).replace("\\", "/"),
                    "member": member, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest(),
                })
    for prefix in ("pine_needles", "fern", "grass", "birch_leaves"):
        color_path = TEXTURES / f"{prefix}_rgb.jpg"
        alpha_path = TEXTURES / f"{prefix}_alpha.{'jpg' if prefix == 'birch_leaves' else 'png'}"
        target = TEXTURES / f"{prefix}_albedo.png"
        with Image.open(color_path) as rgb, Image.open(alpha_path) as alpha:
            if rgb.size != alpha.size:
                raise ValueError(f"Mismatched color/alpha dimensions for {prefix}")
            rgba = rgb.convert("RGBA")
            rgba.putalpha(alpha.convert("L"))
            unchanged = False
            if target.exists():
                try:
                    with Image.open(target) as existing:
                        unchanged = existing.mode == "RGBA" and existing.size == rgba.size and existing.tobytes() == rgba.tobytes()
                except OSError:
                    pass
            if not unchanged:
                temporary = target.with_suffix(".part")
                rgba.save(temporary, format="PNG", optimize=True)
                temporary.replace(target)
                print(f"Packed {prefix} photographed RGB + alpha into RGBA PNG", flush=True)
        manifest.append({
            "path": str(target.relative_to(ART)).replace("\\", "/"),
            "derivedFrom": [str(path.relative_to(ART)).replace("\\", "/") for path in (color_path, alpha_path)],
            "bytes": target.stat().st_size, "sha256": hashlib.sha256(target.read_bytes()).hexdigest(),
        })
    manifest_text = json.dumps({
        "license": "CC0-1.0", "licenseUrl": "https://polyhaven.com/license",
        "additionalLicenseUrl": "https://docs.ambientcg.com/license/",
        "assets": [f"https://polyhaven.com/a/{name}" for name in ASSET_IDS] + [f"https://ambientcg.com/a/{entry['asset']}" for entry in BROADLEAF_ARCHIVES],
        "files": manifest,
    }, indent=2) + "\n"
    if not manifest_path.exists() or manifest_path.read_text(encoding="utf-8") != manifest_text:
        manifest_path.write_text(manifest_text, encoding="utf-8")
    print("Source manifest saved. Run build_assets.py with Blender next.", flush=True)


if __name__ == "__main__":
    main()

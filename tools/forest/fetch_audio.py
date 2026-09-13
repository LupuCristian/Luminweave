"""Fetch the small, licensed environmental sound library with pinned hashes and a local cache."""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "tools/forest/.cache/audio"
OUTPUT = ROOT / "src/ForestExpedition/Assets/Resources/ForestAudio"
MANIFEST = ROOT / "src/ForestExpedition/Assets/Art/audio-manifest.json"
LICENSE = "https://creativecommons.org/publicdomain/zero/1.0/"
SOURCES = [
    ("rain_light.ogg", "rain.zip", "https://opengameart.org/sites/default/files/Rain%20OGG.zip", "1.ogg",
     "Ylmir", "Rain (loopable)", "https://opengameart.org/content/rain-loopable"),
    ("rain_heavy.ogg", "rain.zip", "https://opengameart.org/sites/default/files/Rain%20OGG.zip", "3.ogg",
     "Ylmir", "Rain (loopable)", "https://opengameart.org/content/rain-loopable"),
    ("canopy_wind.mp3", "canopy_wind.mp3", "https://cdn.freesound.org/previews/463/463552_9359506-hq.mp3", None,
     "nickydunne", "Wind in trees2.WAV", "https://freesound.org/people/nickydunne/sounds/463552/"),
    ("river_current.mp3", "river_current.mp3", "https://cdn.freesound.org/previews/325/325182_5583936-hq.mp3", None,
     "kentspublicdomain", "River, stream, creek, sound of waves, moving water", "https://freesound.org/people/kentspublicdomain/sounds/325182/"),
    ("distant_thunder.mp3", "distant_thunder.mp3", "https://cdn.freesound.org/previews/234/234536_4238641-hq.mp3", None,
     "Electroviolence", "Forest Thunder", "https://freesound.org/people/Electroviolence/sounds/234536/"),
    ("tree_creak.ogg", "tree_creak.ogg", "https://opengameart.org/sites/default/files/tree_creak_0.ogg", None,
     "Department64; cleaned by AntumDeluge", "Tree Creaking", "https://opengameart.org/content/tree-creaking"),
]


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def main() -> None:
    CACHE.mkdir(parents=True, exist_ok=True)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    lock = json.loads(MANIFEST.read_text(encoding="utf-8")) if MANIFEST.exists() else {"assets": []}
    locked = {entry["file"]: entry for entry in lock["assets"]}
    entries = []
    for filename, cached_name, url, member, author, title, page in SOURCES:
        cached = CACHE / cached_name
        if not cached.exists():
            request = urllib.request.Request(url, headers={"User-Agent": "ForestExpeditionAssetFetcher/1.0"})
            with urllib.request.urlopen(request, timeout=45) as response:
                data = response.read(10 * 1024 * 1024 + 1)
            if len(data) > 10 * 1024 * 1024:
                raise ValueError(f"Audio source exceeds 10 MiB: {cached_name}")
            cached.write_bytes(data)
        source_hash = digest(cached.read_bytes())
        previous = locked.get(filename)
        if previous and previous["source_sha256"] != source_hash:
            raise ValueError(f"Audio source hash changed: {cached_name}")
        if member:
            with zipfile.ZipFile(cached) as archive:
                data = archive.read(member)
        else:
            data = cached.read_bytes()
        output_hash = digest(data)
        if previous and previous["sha256"] != output_hash:
            raise ValueError(f"Audio asset hash changed: {filename}")
        target = OUTPUT / filename
        if not target.exists() or digest(target.read_bytes()) != output_hash:
            target.write_bytes(data)
        entries.append({"file": filename, "bytes": len(data), "sha256": output_hash,
                        "source_sha256": source_hash, "source_url": url, "archive_member": member,
                        "title": title, "author": author, "license": "CC0-1.0", "license_url": LICENSE,
                        "license_evidence_url": page,
                        "format_note": "Published Freesound HQ MP3 derivative" if "freesound.org/previews" in url else "Published OGG file, unchanged"})
        print(f"Verified {filename}: {len(data):,} bytes")
    manifest = {"verified_utc_date": "2026-09-13", "assets": entries}
    text = json.dumps(manifest, indent=2, ensure_ascii=False) + "\n"
    if not MANIFEST.exists() or MANIFEST.read_text(encoding="utf-8") != text:
        MANIFEST.write_text(text, encoding="utf-8")


if __name__ == "__main__":
    main()

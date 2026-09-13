"""Restore the pinned CC0 footfall and clothing recordings used by the explorer."""

from __future__ import annotations

import hashlib
import io
import json
from pathlib import Path
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "src/ForestExpedition/Assets/Art"
OUTPUT = ROOT / "src/ForestExpedition/Assets/Resources/ForestFoley"
SOURCES = (
    {
        "archive": "surfaces.zip",
        "url": "https://opengameart.org/sites/default/files/%5Bkdd%5DDifferentSteps_0.zip",
        "source": "https://opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud",
        "author": "TinyWorlds, edited from pdsounds.org recordings",
        "sha256": "987d072b7deaa65177e005ddd8185f2351be7c9a76cd7575dea560549c39b33b",
        "files": {name + ".ogg": name for name in ("wood01", "wood02", "wood03", "stone01", "mud02", "leaves01", "leaves02", "gravel")},
    },
    {
        "archive": "clothing.zip",
        "url": "https://opengameart.org/sites/default/files/footsteps.zip",
        "source": "https://opengameart.org/content/footsteps-leather-cloth-armor",
        "author": "Brandon Morris (HaelDB / Augmentality)",
        "sha256": "94b5155d119d9378315c2b4457c00098d78a36f2a2c436d5145687d1d3bad257",
        "files": {f"footsteps/step_cloth{i}.ogg": f"cloth{i:02}" for i in range(1, 5)},
    },
)


def main() -> None:
    OUTPUT.mkdir(parents=True, exist_ok=True)
    cache = ART / "SourceData~/foley"
    cache.mkdir(parents=True, exist_ok=True)
    report = []
    for source in SOURCES:
        archive = cache / source["archive"]
        data = archive.read_bytes() if archive.exists() else b""
        if hashlib.sha256(data).hexdigest() != source["sha256"]:
            request = urllib.request.Request(source["url"], headers={"User-Agent": "ForestExpeditionAssetBuild/1.0"})
            with urllib.request.urlopen(request, timeout=45) as response:
                data = response.read(2_000_001)
            if len(data) > 2_000_000 or hashlib.sha256(data).hexdigest() != source["sha256"]:
                raise ValueError("Foley archive checksum mismatch: " + source["url"])
            archive.write_bytes(data)
        with zipfile.ZipFile(io.BytesIO(data)) as bundle:
            # Read only explicit members; never extract archive-provided filesystem paths.
            for member, name in source["files"].items():
                if bundle.getinfo(member).file_size > 1_000_000:
                    raise ValueError("Unexpected audio size: " + member)
                clip = bundle.read(member)
                if not clip.startswith(b"OggS"):
                    raise ValueError("Expected an Ogg recording: " + member)
                path = OUTPUT / (name + ".ogg")
                if not path.exists() or path.read_bytes() != clip:
                    path.write_bytes(clip)
                report.append({"path": str(path.relative_to(ROOT)).replace("\\", "/"), "bytes": len(clip),
                               "sha256": hashlib.sha256(clip).hexdigest(), "source": source["source"],
                               "archiveUrl": source["url"], "archiveSha256": source["sha256"],
                               "member": member, "author": source["author"], "license": "CC0-1.0"})
    (ART / "foley-manifest.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"Verified {len(report)} CC0 footfall and clothing recordings.")


if __name__ == "__main__":
    main()

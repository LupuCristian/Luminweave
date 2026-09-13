"""Restore legacy contact sounds and prepare isolated recorded walking/running contacts.

New contact banks use the pinned numpy/scipy/soundfile requirements shared with
fetch_weapon_audio.py. Original shared OGG resources are retained unchanged.
"""

from __future__ import annotations

import hashlib
import io
import json
import math
from pathlib import Path
import sys
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools/forest/.cache/weapon-audio/python"))
import numpy as np
import soundfile as sf
from scipy.signal import butter, resample_poly, sosfilt

ART = ROOT / "src/ForestExpedition/Assets/Art"
OUTPUT = ROOT / "src/ForestExpedition/Assets/Resources/ForestFoley"
CACHE = ROOT / "tools/forest/.cache/foley"
RATE = 48000
FIELD_SOURCES = {
    "forest_walk": {"url": "https://cdn.freesound.org/previews/201/201885_121632-hq.mp3",
        "sha256": "7ed22313d232dd97e6badb194cb610fdae69e370abecf4958056927a795ce0bb",
        "page": "https://freesound.org/people/Gutek/sounds/201885/", "author": "Gutek", "title": "Footsteps in Forest - 01.mp3",
        "license": "CC0-1.0", "peaks": [2.76, 3.355, 4.125, 6.98, 9.8, 12.06, 14.06, 15.39], "before": .09, "after": .26, "rms": .055},
    "forest_run": {"url": "https://cdn.freesound.org/previews/395/395562_7386498-hq.mp3",
        "sha256": "c9fea7b378510da936119fcd72a7447b6fe33ea9a950ee61520c9751dbb659b5",
        "page": "https://freesound.org/people/SoundsForHim/sounds/395562/", "author": "SoundsForHim", "title": "Jogging in a forest.MP3",
        "license": "CC0-1.0", "peaks": [3.425, 3.75, 4.67, 4.98, 6.35, 7.445, 9.465, 11.77], "before": .065, "after": .205, "rms": .078},
    "stone": {"url": "https://cdn.freesound.org/previews/521/521590_9395330-hq.mp3",
        "sha256": "62a89ab50b329495d917a553846795f967c76391aaed5a28419781adcd41efdf",
        "page": "https://freesound.org/people/Fission9/sounds/521590/", "author": "Fission9", "title": "Hiking Boot Footsteps on Stone",
        "license": "CC0-1.0", "peaks": [.1, .71, 1.27, 1.84, 2.4, 3.02], "before": .075, "after": .26, "rms": .07},
    "water": {"url": "https://cdn.freesound.org/previews/608/608663_10912485-hq.mp3",
        "sha256": "01cf2f15908db01a9acd6201ae383177b22126f311598f0237f605e69c5aa009",
        "page": "https://freesound.org/people/EminYILDIRIM/sounds/608663/", "author": "EminYILDIRIM", "title": "Water Footsteps",
        "license": "CC-BY-4.0", "peaks": [.07, .56, 1.025, 1.52, 2], "before": .06, "after": .30, "rms": .07},
}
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


def fetched(name, url, expected, limit=2_000_000):
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / name
    reviewed = ROOT / "tools/forest/.cache/foley-review" / name
    if not path.exists() and reviewed.exists() and hashlib.sha256(reviewed.read_bytes()).hexdigest() == expected:
        path.write_bytes(reviewed.read_bytes())
    if not path.exists():
        request = urllib.request.Request(url, headers={"User-Agent": "ForestExpeditionAssetFetcher/1.0"})
        with urllib.request.urlopen(request, timeout=45) as response:
            data = response.read(limit + 1)
    else:
        data = path.read_bytes()
    if len(data) > limit or hashlib.sha256(data).hexdigest() != expected:
        raise ValueError("Foley source checksum or size mismatch: " + url)
    if not path.exists(): path.write_bytes(data)
    return data


def filtered(data, high_pass):
    samples, rate = sf.read(io.BytesIO(data), dtype="float64", always_2d=True)
    samples = samples.mean(axis=1)
    samples = sosfilt(butter(2, high_pass, fs=rate, btype="highpass", output="sos"), samples)
    samples = sosfilt(butter(2, 12000, fs=rate, btype="lowpass", output="sos"), samples)
    divisor = math.gcd(rate, RATE)
    return resample_poly(samples, RATE // divisor, rate // divisor)


def prepare_contacts(report):
    destination = OUTPUT / "Steps"; destination.mkdir(parents=True, exist_ok=True)
    banks = {}
    for prefix, source in FIELD_SOURCES.items():
        raw = fetched(prefix + ".mp3", source["url"], source["sha256"])
        samples = filtered(raw, 110 if prefix.startswith("forest") else 65)
        clips = []
        for peak in source["peaks"]:
            start, end = max(0, peak - source["before"]), peak + source["after"]
            clips.append((samples[round(start * RATE):round(end * RATE)].copy(), dict(source,
                source_sha256=source["sha256"], start_seconds=start, end_seconds=end)))
        banks[prefix] = (clips, source["rms"])
    archive_url = "https://opengameart.org/sites/default/files/footsteps_0.zip"
    archive_hash = "542564e7f6b3a0b89a0d08542438e030e77a46303855fe5bf1644a48185861e9"
    archive = fetched("surfaces.zip", archive_url, archive_hash)
    gravel = []
    with zipfile.ZipFile(io.BytesIO(archive)) as bundle:
        for index in range(8):
            member = f"footsteps/gravel/{index}.ogg"
            raw = bundle.read(member)
            gravel.append((filtered(raw, 65), {"author": "Ali_6868; edits by congusbongus", "title": "Gravel Footsteps",
                "page": "https://freesound.org/people/Ali_6868/packs/21608/", "license": "CC-BY-3.0", "originalLicense": "CC0-1.0",
                "licenseUrl": "https://creativecommons.org/licenses/by/3.0/",
                "source_sha256": hashlib.sha256(raw).hexdigest(), "archiveUrl": archive_url,
                "archiveSha256": archive_hash, "member": member,
                "distributionPage": "https://opengameart.org/content/footsteps-on-different-surfaces"}))
    banks["gravel"] = (gravel, .06)
    for prefix, names, rms, high_pass in (("wood", ["wood01", "wood02", "wood03"], .065, 65),
        ("mud", ["mud02"], .055, 80), ("cloth", ["cloth01", "cloth02", "cloth03", "cloth04"], .025, 1200)):
        clips = []
        for name in names:
            original = OUTPUT / (name + ".ogg")
            original_entry = next(entry for entry in report if entry["path"].endswith(name + ".ogg"))
            clips.append((filtered(original.read_bytes(), high_pass), dict(original_entry,
                source_sha256=hashlib.sha256(original.read_bytes()).hexdigest())))
        banks[prefix] = (clips, rms)
    prepared = {}
    for prefix, (clips, target_rms) in banks.items():
        # Preserve intensity differences within each recorded set. The previous runtime amplified
        # every clip independently toward the same peak, including intentionally subtle cloth.
        median_rms = float(np.median([np.sqrt(np.mean(samples * samples)) for samples, _ in clips]))
        group_gain = min(18, target_rms / max(median_rms, .00001))
        for index, (samples, source) in enumerate(clips):
            hop = RATE // 1000
            count = len(samples) // hop
            envelope = np.sqrt(np.mean(samples[:count * hop].reshape(count, hop) ** 2, axis=1))
            onset = int(np.argmax(envelope > np.max(envelope) * .12))
            trim = max(0, onset - 3) * hop
            samples = samples[trim:]
            fade_in, fade_out = min(96, len(samples)), min(960, len(samples))
            samples[:fade_in] *= np.linspace(0, 1, fade_in)
            samples[-fade_out:] *= np.linspace(1, 0, fade_out)
            peak_limit = .18 if prefix == "cloth" else .58
            gain = min(group_gain, peak_limit / max(float(np.max(np.abs(samples))), .00001))
            samples *= gain
            encoded = io.BytesIO(); sf.write(encoded, samples, RATE, format="WAV", subtype="PCM_16")
            name = f"{prefix}{index + 1:02}"
            path = destination / (name + ".wav"); data = encoded.getvalue()
            if not path.exists() or path.read_bytes() != data: path.write_bytes(data)
            prepared[name] = samples
            provenance = {key: value for key, value in source.items() if key not in ("peaks", "before", "after", "rms", "sha256", "bytes", "path")}
            report.append(dict(provenance, path=str(path.relative_to(ROOT)).replace("\\", "/"), bytes=len(data),
                sha256=hashlib.sha256(data).hexdigest(), sampleRate=RATE, channels=1, durationSeconds=len(samples)/RATE,
                peak=float(np.max(np.abs(samples))), rms=float(np.sqrt(np.mean(samples*samples))),
                leadingTrimSeconds=trim/RATE, groupGain=group_gain, appliedGain=gain,
                processing="Isolated contact; mono; high/low-pass; resampled; quiet lead trimmed; boundary fades; shared bank gain with peak ceiling"))
    # A reproducible isolated comparison reel supports audition without claiming it is native output.
    reel = np.zeros(RATE * 15)
    for index in range(20):
        name = f"forest_run{index % 8 + 1:02}"; clip = prepared[name] * .52
        offset = round((1 + index / 3.3) * RATE); reel[offset:offset+len(clip)] += clip
    for index in range(12):
        name = f"forest_walk{index % 8 + 1:02}"; clip = prepared[name] * .4
        offset = round((8 + index / 2.2) * RATE); reel[offset:offset+len(clip)] += clip
    sf.write(CACHE / "forest_contact_audition.wav", reel, RATE, subtype="PCM_16")
    print(f"Prepared {len(prepared)} recorded contacts/fabric cues; audition peak {np.max(np.abs(reel)):.3f}")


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
    prepare_contacts(report)
    (ART / "foley-manifest.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    (OUTPUT / "CREDITS.txt").write_text("""Forest Expedition recorded player foley

Water Footsteps by EminYILDIRIM
https://freesound.org/people/EminYILDIRIM/sounds/608663/
Licensed under Creative Commons Attribution 4.0 International:
https://creativecommons.org/licenses/by/4.0/
Changes: five isolated contacts from the published HQ MP3 derivative; mono,
filtering, resampling, trimming, boundary fades and level adjustment.

Gravel Footsteps by Ali_6868; edits distributed by congusbongus
https://freesound.org/people/Ali_6868/packs/21608/
https://opengameart.org/content/footsteps-on-different-surfaces
The original recordings are CC0; the edited distribution is used under
Creative Commons Attribution 3.0 Unported:
https://creativecommons.org/licenses/by/3.0/
Further changes: eight contacts converted to mono, filtered, resampled,
trimmed, faded and level adjusted.

Additional recordings used under CC0 1.0:
https://creativecommons.org/publicdomain/zero/1.0/
- Footsteps in Forest - 01.mp3 by Gutek
  https://freesound.org/people/Gutek/sounds/201885/
- Jogging in a forest.MP3 by SoundsForHim
  https://freesound.org/people/SoundsForHim/sounds/395562/
- Hiking Boot Footsteps on Stone by Fission9
  https://freesound.org/people/Fission9/sounds/521590/
- Different steps on wood, stone, leaves, gravel and mud by TinyWorlds,
  edited from pdsounds.org recordings
  https://opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud
- Footsteps Leather, Cloth, Armor by Brandon Morris (HaelDB / Augmentality)
  https://opengameart.org/content/footsteps-leather-cloth-armor

Prepared source/output hashes and exact processing are recorded in
Assets/Art/foley-manifest.json in the project source distribution.
""", encoding="utf-8")
    print(f"Verified {len(report)} original and prepared foley resources.")


if __name__ == "__main__":
    main()

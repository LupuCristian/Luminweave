"""Restore and prepare the pinned CC0 recordings used by the fictional trail rifle.

Requires 7-Zip, numpy, scipy, and soundfile. No source archive paths are extracted.
"""
from __future__ import annotations

import hashlib
import io
import json
import math
from pathlib import Path
import shutil
import subprocess
import sys
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "tools/forest/.cache/weapon-audio"
sys.path.insert(0, str(CACHE / "python"))
import numpy as np
import soundfile as sf
from scipy.signal import butter, resample_poly, sosfilt

OUTPUT = ROOT / "src/ForestExpedition/Assets/Resources/WeaponAudio"
MANIFEST = ROOT / "src/ForestExpedition/Assets/Art/weapon-audio-manifest.json"
RATE = 48000
ARCHIVE_URL = "https://opengameart.org/sites/default/files/Prepared%20SFX%20Library.7z"
ARCHIVE_HASH = "cc1ab5a99a0a365105c7c5dd783f4b0b1fe90938114d3ceec53856bfe005f7d6"
AUTHORS = "Ben Jaszczak, Brian Nelson, Kevin Heras, Matthew Nanney"
LIBRARY_PAGE = "https://opengameart.org/content/the-free-firearm-sound-library"
AUTHOR_PAGE = "https://web.archive.org/web/20141217041948/http://freefirearmsfx.com/"
SOURCES = {
    "near": {"file": "C_28P.wav", "member": "Prepared SFX Library/AK-47/C_28P.wav", "author": AUTHORS,
             "page": LIBRARY_PAGE, "author_page": AUTHOR_PAGE},
    "distant": {"file": "C_31P.wav", "member": "Prepared SFX Library/AK-47/C_31P.wav", "author": AUTHORS,
                "page": LIBRARY_PAGE, "author_page": AUTHOR_PAGE},
    "magazine": {"file": "magazine.mp3", "url": "https://cdn.freesound.org/previews/363/363167_5487341-hq.mp3",
                 "hash": "850597295be377d71de50915c047a8dc773606e5203b1f24b0e596298adcaafc",
                 "author": "SamsterBirdies", "page": "https://freesound.org/people/SamsterBirdies/sounds/363167/"},
    "bolt": {"file": "bolt.mp3", "url": "https://cdn.freesound.org/previews/241/241257_3310361-hq.mp3",
             "hash": "2c7c22f02ab43cdefcaf6fe3d4ca46045d14f1bc352b893566c0a9dce91e3473",
             "author": "Danwardvs", "page": "https://freesound.org/people/Danwardvs/sounds/241257/"},
}
# Output name, source, start seconds, duration, peak amplitude, high/low-pass Hz.
CLIPS = (
    ("report01", "near", 0.604, 0.42, 0.72, 55, 16000),
    ("report02", "near", 3.245, 0.42, 0.72, 55, 16000),
    ("report03", "near", 6.015, 0.42, 0.72, 55, 16000),
    ("reflection01", "distant", 0.43, 1.04, 0.35, 80, 2200),
    ("reflection02", "distant", 4.51, 1.04, 0.35, 80, 2200),
    ("magazine_out", "magazine", 0.29, 0.27, 0.64, 110, 12000),
    ("magazine_in", "magazine", 1.50, 0.24, 0.68, 110, 12000),
    ("bolt_back", "bolt", 0.13, 0.31, 0.64, 110, 12000),
    ("bolt_forward", "bolt", 0.95, 0.37, 0.68, 110, 12000),
)


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def fetch(name: str, url: str, expected: str, limit: int) -> bytes:
    path = CACHE / name
    if path.exists():
        data = path.read_bytes()
    else:
        request = urllib.request.Request(url, headers={"User-Agent": "ForestExpeditionAssetFetcher/1.0"})
        with urllib.request.urlopen(request, timeout=60) as response:
            data = response.read(limit + 1)
    if len(data) > limit or digest(data) != expected:
        raise ValueError("Weapon recording checksum/size mismatch: " + url)
    if not path.exists():
        path.write_bytes(data)
    return data


def main() -> None:
    CACHE.mkdir(parents=True, exist_ok=True)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    fetch("prepared.7z", ARCHIVE_URL, ARCHIVE_HASH, 220 * 1024 * 1024)
    seven_zip = shutil.which("7z") or "C:/Program Files/7-Zip/7z.exe"
    source_audio, source_hashes = {}, {}
    for key, source in SOURCES.items():
        if "member" in source:
            # Stream one explicit member to stdout. No archive-supplied path reaches the filesystem.
            data = subprocess.run([seven_zip, "e", "-so", "-spd", str(CACHE / "prepared.7z"), source["member"]],
                                  check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE).stdout
            if len(data) > 10 * 1024 * 1024 or not data.startswith(b"RIFF"):
                raise ValueError("Unexpected prepared WAV member: " + source["member"])
        else:
            data = fetch(source["file"], source["url"], source["hash"], 1024 * 1024)
        source_audio[key] = sf.read(io.BytesIO(data), dtype="float64", always_2d=True)
        source_hashes[key] = digest(data)

    entries, prepared = [], {}
    for name, source_key, start, duration, peak, high_pass, low_pass in CLIPS:
        raw, rate = source_audio[source_key]
        samples = raw[round(start * rate):round((start + duration) * rate)].mean(axis=1)
        samples = sosfilt(butter(2, high_pass, btype="highpass", fs=rate, output="sos"), samples)
        samples = sosfilt(butter(2, low_pass, btype="lowpass", fs=rate, output="sos"), samples)
        divisor = math.gcd(rate, RATE)
        samples = resample_poly(samples, RATE // divisor, rate // divisor)
        fade_in = round(RATE * (0.025 if name.startswith("reflection") else 0.001))
        fade_out = round(RATE * (0.25 if name.startswith("reflection") else 0.025))
        samples[:fade_in] *= np.linspace(0, 1, fade_in)
        samples[-fade_out:] *= np.linspace(1, 0, fade_out)
        samples *= peak / max(float(np.max(np.abs(samples))), 0.000001)
        encoded = io.BytesIO()
        sf.write(encoded, samples, RATE, format="WAV", subtype="PCM_16")
        data = encoded.getvalue()
        path = OUTPUT / (name + ".wav")
        if not path.exists() or path.read_bytes() != data:
            path.write_bytes(data)
        prepared[name] = samples
        source = SOURCES[source_key]
        entries.append({"file": path.name, "bytes": len(data), "sha256": digest(data),
                        "source_sha256": source_hashes[source_key], "source_url": source.get("url", ARCHIVE_URL),
                        "archive_sha256": ARCHIVE_HASH if "member" in source else None,
                        "archive_member": source.get("member"), "author": source["author"], "license": "CC0-1.0",
                        "license_url": "https://creativecommons.org/publicdomain/zero/1.0/",
                        "license_evidence_url": source["page"], "author_evidence_url": source.get("author_page", source["page"]),
                        "start_seconds": start, "duration_seconds": len(samples) / RATE,
                        "sample_rate": RATE, "channels": 1, "peak_dbfs": round(20 * np.log10(peak), 2),
                        "processing": f"Mono excerpt; {high_pass} Hz high-pass; {low_pass} Hz low-pass; polyphase resampling; boundary fades; peak normalization",
                        "source_format": "Published HQ MP3 derivative" if "url" in source else "Prepared 96 kHz PCM WAV"})

    # Absolute-sum check over repeated nominal-pitch shots, matching runtime gains/interval.
    # This includes a loud handling cue during the tail and is stronger than testing a single clip.
    budget = np.zeros(RATE * 5)
    for index in range(20):
        start = round(index * 0.14 * RATE)
        report = np.abs(prepared[f"report{index % 3 + 1:02}"]) * 0.66
        tail = np.abs(prepared[f"reflection{index % 2 + 1:02}"]) * 0.22
        budget[start:start + len(report)] += report
        tail_start = start + round(0.075 * RATE)
        budget[tail_start:tail_start + len(tail)] += tail
    upper_bound = float(np.max(budget)) + 0.68 * 0.34
    if upper_bound >= 0.95:
        raise ValueError(f"Weapon mix exceeds conservative headroom bound: {upper_bound:.3f}")
    report = {"verified_utc_date": "2026-09-13", "assets": entries,
              "mix_nominal_pitch_absolute_sum_peak": round(upper_bound, 5),
              "mix_note": "20 overlapping nominal-pitch shots at 0.14 s intervals plus a maximum handling transient; excludes other game audio"}
    MANIFEST.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"Verified {len(entries)} CC0 recorded weapon clips; nominal-pitch absolute-sum weapon mix peak < {upper_bound:.3f}.")


if __name__ == "__main__":
    main()

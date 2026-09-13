"""Prepare three small CC0 field-recorded corvid calls, with a pinned source hash.

Uses the same Python audio dependencies as fetch_weapon_audio.py.
"""
from __future__ import annotations

import hashlib
import io
import json
import math
from pathlib import Path
import sys
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools/forest/.cache/weapon-audio/python"))
import numpy as np
import soundfile as sf
from scipy.signal import butter, resample_poly, sosfilt

CACHE = ROOT / "tools/forest/.cache/wildlife-audio"
OUTPUT = ROOT / "src/ForestExpedition/Assets/Resources/ForestWildlifeAudio"
MANIFEST = ROOT / "src/ForestExpedition/Assets/Art/wildlife-audio-manifest.json"
SOURCE = "https://cdn.freesound.org/previews/67/67356_706955-hq.mp3"
SOURCE_HASH = "90173e0c52621a37b324c735f8a1bd758cc181279fd46d6f34b2f3348010170c"
EVIDENCE = "https://freesound.org/people/Bidone/sounds/67356/"
CLIPS = (("corvid01", 0.43, 0.66), ("corvid02", 1.32, 0.72), ("corvid03", 5.86, 0.76))
RATE = 48000


def main() -> None:
    CACHE.mkdir(parents=True, exist_ok=True)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    cached = CACHE / "corvid-source.mp3"
    if cached.exists():
        data = cached.read_bytes()
    else:
        request = urllib.request.Request(SOURCE, headers={"User-Agent": "ForestExpeditionAssetFetcher/1.0"})
        with urllib.request.urlopen(request, timeout=30) as response:
            data = response.read(1024 * 1024 + 1)
    if len(data) > 1024 * 1024 or hashlib.sha256(data).hexdigest() != SOURCE_HASH:
        raise ValueError("Corvid source checksum/size mismatch.")
    if not cached.exists(): cached.write_bytes(data)
    recording, rate = sf.read(io.BytesIO(data), dtype="float64", always_2d=True)
    entries = []
    for name, start, duration in CLIPS:
        samples = recording[round(start * rate):round((start + duration) * rate)].mean(axis=1)
        samples = sosfilt(butter(2, 180, btype="highpass", fs=rate, output="sos"), samples)
        samples = sosfilt(butter(2, 5500, btype="lowpass", fs=rate, output="sos"), samples)
        divisor = math.gcd(rate, RATE)
        samples = resample_poly(samples, RATE // divisor, rate // divisor)
        fade_in, fade_out = round(RATE * 0.04), round(RATE * 0.09)
        samples[:fade_in] *= np.linspace(0, 1, fade_in)
        samples[-fade_out:] *= np.linspace(1, 0, fade_out)
        samples *= 0.58 / max(float(np.max(np.abs(samples))), 0.000001)
        buffer = io.BytesIO()
        sf.write(buffer, samples, RATE, format="WAV", subtype="PCM_16")
        encoded = buffer.getvalue()
        path = OUTPUT / (name + ".wav")
        if not path.exists() or path.read_bytes() != encoded: path.write_bytes(encoded)
        entries.append({"file": path.name, "bytes": len(encoded), "sha256": hashlib.sha256(encoded).hexdigest(),
                        "source_url": SOURCE, "source_sha256": SOURCE_HASH,
                        "title": "Raven 2.mp3", "author": "Bidone", "license": "CC0-1.0",
                        "license_url": "https://creativecommons.org/publicdomain/zero/1.0/",
                        "license_evidence_url": EVIDENCE, "source_format": "Published Freesound HQ MP3 derivative",
                        "start_seconds": start, "duration_seconds": len(samples) / RATE,
                        "sample_rate": RATE, "channels": 1, "peak_dbfs": round(20 * math.log10(0.58), 2),
                        "rms": round(float(np.sqrt(np.mean(samples * samples))), 6),
                        "processing": "Isolated field-recorded call; mono; 180 Hz high-pass; 5500 Hz low-pass; polyphase resampling; boundary fades; peak normalization"})
    total = sum(entry["bytes"] for entry in entries)
    if total > 1024 * 1024: raise ValueError("Corvid resource budget exceeded.")
    manifest = {"verified_utc_date": "2026-09-13", "total_bytes": total, "assets": entries,
                "species_note": "Uploader title identifies raven; comments identify crow. Used as a generic recorded corvid call, without claiming biological species accuracy."}
    MANIFEST.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"Verified {len(entries)} CC0 corvid calls, {total:,} bytes total, peak -4.73 dBFS.")


if __name__ == "__main__":
    main()

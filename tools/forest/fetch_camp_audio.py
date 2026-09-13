"""Prepare a small, seamlessly looped CC0 campfire recording with pinned source bytes.

Uses the same numpy/scipy/soundfile dependency environment as fetch_weapon_audio.py.
--stage DIRECTORY writes prepared outputs outside Assets during an active Unity build.
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
from pathlib import Path
import sys
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools/forest/.cache/weapon-audio/python"))
import numpy as np
import soundfile as sf
from scipy.signal import butter, resample_poly, sosfilt

CACHE = ROOT / "tools/forest/.cache/camp-audio"
URL = "https://cdn.freesound.org/previews/637/637523_612689-hq.mp3"
SOURCE_HASH = "57d07385ed5fbaf28380eae6ec88c2dd851955b64b2b924db0fa19adf06c74c9"
PAGE = "https://freesound.org/people/kyles/sounds/637523/"
RATE = 24000


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def write_changed(path: Path, data: bytes) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists() or path.read_bytes() != data:
        path.write_bytes(data)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--stage", type=Path)
    args = parser.parse_args()
    CACHE.mkdir(parents=True, exist_ok=True)
    cached = CACHE / "campfire.mp3"
    if cached.exists():
        data = cached.read_bytes()
    else:
        request = urllib.request.Request(URL, headers={"User-Agent": "ForestExpeditionAssetFetcher/1.0"})
        with urllib.request.urlopen(request, timeout=45) as response:
            data = response.read(1024 * 1024 + 1)
    if len(data) > 1024 * 1024 or digest(data) != SOURCE_HASH:
        raise ValueError("Campfire source size/checksum mismatch.")
    write_changed(cached, data)
    raw, source_rate = sf.read(io.BytesIO(data), dtype="float64", always_2d=True)
    if source_rate != 48000:
        raise ValueError("Unexpected source sample rate.")
    samples = raw[3 * source_rate:23 * source_rate].mean(axis=1)
    samples = sosfilt(butter(2, 65, btype="highpass", fs=source_rate, output="sos"), samples)
    samples = sosfilt(butter(2, 10500, btype="lowpass", fs=source_rate, output="sos"), samples)
    samples = resample_poly(samples, 1, 2)
    overlap = RATE
    phase = np.linspace(0, np.pi / 2, overlap)
    join = samples[-overlap:] * np.cos(phase) + samples[:overlap] * np.sin(phase)
    samples = np.concatenate((samples[overlap:-overlap], join))
    samples *= .66 / max(float(np.max(np.abs(samples))), .000001)
    encoded = io.BytesIO()
    sf.write(encoded, samples, RATE, format="WAV", subtype="PCM_16")
    output = encoded.getvalue()
    decoded, _ = sf.read(io.BytesIO(output), dtype="float64")
    adjacent = np.abs(np.diff(decoded))
    seam = float(abs(decoded[-1] - decoded[0]))
    if seam > float(np.percentile(adjacent, 99)):
        raise ValueError("Campfire loop seam exceeds the recording's normal sample transitions.")
    assets = ROOT / "src/ForestExpedition/Assets"
    audio_path = (args.stage / "fire_crackle.wav") if args.stage else assets / "Resources/ForestCamp/fire_crackle.wav"
    manifest_path = (args.stage / "camp-audio-manifest.json") if args.stage else assets / "Art/camp-audio-manifest.json"
    entry = {
        "file": "fire_crackle.wav", "bytes": len(output), "sha256": digest(output),
        "source_url": URL, "source_sha256": SOURCE_HASH, "source_bytes": len(data),
        "author": "kyles", "title": "fire small campfire crackling short +air tone.flac",
        "license": "CC0-1.0", "license_url": "https://creativecommons.org/publicdomain/zero/1.0/",
        "license_evidence_url": PAGE, "source_format": "Published Freesound HQ MP3 derivative of a field recording",
        "source_start_seconds": 3, "source_duration_seconds": 20, "crossfade_seconds": 1,
        "processing": "Mono; 65 Hz high-pass; 10.5 kHz low-pass; polyphase 24 kHz resampling; one-second equal-power circular overlap; peak normalization; PCM16",
        "sample_rate": RATE, "channels": 1, "duration_seconds": len(decoded) / RATE,
        "peak": float(np.max(np.abs(decoded))), "rms": float(np.sqrt(np.mean(decoded * decoded))),
        "seam_sample_delta": seam, "normal_99th_percentile_sample_delta": float(np.percentile(adjacent, 99)),
    }
    report = {"verified_utc_date": "2026-09-13", "assets": [entry]}
    write_changed(audio_path, output)
    write_changed(manifest_path, (json.dumps(report, indent=2) + "\n").encode("utf-8"))
    print(json.dumps(entry, indent=2))


if __name__ == "__main__":
    main()

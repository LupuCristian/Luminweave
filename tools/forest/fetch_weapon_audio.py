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
from scipy.ndimage import maximum_filter1d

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
    ("report01", "near", 0.604, 0.28, 0.72, 45, 19000),
    ("report02", "near", 3.250, 0.28, 0.72, 45, 19000),
    ("report03", "near", 6.013, 0.28, 0.72, 45, 19000),
    # Skip the secondary sharp arrival in the distant microphone recording.
    # Keeping it made the old delayed layer sound like another gunshot.
    ("reflection01", "distant", 0.64, 0.78, 0.28, 110, 3200),
    ("reflection02", "distant", 4.70, 0.78, 0.28, 110, 3200),
    ("magazine_out", "magazine", 0.29, 0.27, 0.64, 110, 12000),
    ("magazine_in", "magazine", 1.50, 0.24, 0.68, 110, 12000),
    ("bolt_back", "bolt", 0.13, 0.31, 0.64, 110, 12000),
    ("bolt_forward", "bolt", 0.95, 0.37, 0.68, 110, 12000),
    ("mechanism01", "bolt", 0.205, 0.11, 0.52, 1200, 10000),
    ("mechanism02", "bolt", 0.985, 0.11, 0.52, 1200, 10000),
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
        body_layer = None
        if name.startswith("report"):
            # A low, short recorded second-microphone body supports the original dry crack.
            # Both arrivals are aligned; the body contains no delayed second attack or synthesized tone.
            body_start = .343 if name != "report02" else 4.405
            body_raw, body_rate = source_audio["distant"]
            body = body_raw[round(body_start * body_rate):round((body_start + .14) * body_rate)].mean(axis=1)
            body = sosfilt(butter(2, 70, btype="highpass", fs=body_rate, output="sos"), body)
            body = sosfilt(butter(2, 1700, btype="lowpass", fs=body_rate, output="sos"), body)
            divisor = math.gcd(body_rate, RATE)
            body = resample_poly(body, RATE // divisor, body_rate // divisor)
            body *= .13 / max(float(np.max(np.abs(body))), .000001)
            body[-round(RATE * .035):] *= np.linspace(1, 0, round(RATE * .035))
            samples *= .67 / max(float(np.max(np.abs(samples))), .000001)
            samples[:len(body)] += body
            body_layer = {"source_sha256": source_hashes["distant"], "start_seconds": body_start,
                "duration_seconds": .14, "peak_before_mix": .13, "band_hz": [70, 1700]}
        fade_in = round(RATE * (0.07 if name.startswith("reflection") else 0.001))
        fade_out = round(RATE * (0.28 if name.startswith("reflection") else 0.025))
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
                        "source_format": "Published HQ MP3 derivative" if "url" in source else "Prepared 96 kHz PCM WAV",
                        "recorded_body_layer": body_layer})

    def family_envelope(prefix, gain, pitch_delta):
        clips = [clip for name, clip in prepared.items() if name.startswith(prefix)]
        count = max(len(clip) for clip in clips)
        displacement = math.ceil(count * pitch_delta / (1 - pitch_delta)) + 1
        envelope = np.zeros(count + displacement)
        for clip in clips:
            envelope[:len(clip)] = np.maximum(envelope[:len(clip)], np.abs(clip))
        # Dilate across every sample displacement allowed by the runtime pitch range.
        # The maximum over all variants is deliberately more pessimistic than a real take.
        return maximum_filter1d(envelope, displacement * 2 + 1, mode="constant") * gain

    report_envelope = family_envelope("report", .78, .008)
    action_envelope = family_envelope("mechanism", .085, 0)
    tail_envelope = family_envelope("reflection", .15, .015)
    mix_checks = []
    for interval in (.14, .22, .35):
        budget = np.zeros(round((20 * interval + 2) * RATE))
        for index in range(20):
            start = round(index * interval * RATE)
            for envelope, delay in ((report_envelope, 0), (action_envelope, .027), (tail_envelope, .19)):
                offset = start + round(delay * RATE)
                budget[offset:offset + len(envelope)] += envelope
        # Include a maximum handling transient, and even allow a reflection after every rapid
        # shot although the runtime coalesces those tails. Other game audio is outside this bound.
        mix_checks.append({"shot_interval_seconds": interval, "absolute_sum_peak": float(np.max(budget)) + .68 * .28})
    upper_bound = max(check["absolute_sum_peak"] for check in mix_checks)
    if upper_bound >= 0.95:
        raise ValueError(f"Weapon mix exceeds conservative headroom bound: {upper_bound:.3f}")
    report = {"verified_utc_date": "2026-09-13", "assets": entries,
              "mix_pitch_variant_absolute_sum_peak": round(upper_bound, 5), "mix_checks": mix_checks,
              "mix_note": "20 shots at each interval, maximum envelopes across every variation and runtime pitch displacement, per-shot actions/reflections plus a maximum handling transient; excludes other game audio"}
    MANIFEST.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"Verified {len(entries)} CC0 recorded weapon clips; pitch/variant absolute-sum weapon mix peak < {upper_bound:.3f}.")


if __name__ == "__main__":
    main()

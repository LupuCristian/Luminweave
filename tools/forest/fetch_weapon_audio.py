"""Restore and prepare the pinned CC0 recordings used by the fictional trail rifle.

Requires 7-Zip, numpy, scipy, and soundfile. No source archive paths are extracted.
"""
from __future__ import annotations

import hashlib
import argparse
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
from scipy.signal import butter, find_peaks, resample_poly, sosfilt, welch
from scipy.ndimage import gaussian_filter1d, maximum_filter1d, uniform_filter1d

OUTPUT = ROOT / "src/ForestExpedition/Assets/Resources/WeaponAudio"
MANIFEST = ROOT / "src/ForestExpedition/Assets/Art/weapon-audio-manifest.json"
RATE = 48000
ARCHIVE_URL = "https://opengameart.org/sites/default/files/Prepared%20SFX%20Library.7z"
ARCHIVE_HASH = "cc1ab5a99a0a365105c7c5dd783f4b0b1fe90938114d3ceec53856bfe005f7d6"
AUTHORS = "Ben Jaszczak, Brian Nelson, Kevin Heras, Matthew Nanney"
LIBRARY_PAGE = "https://opengameart.org/content/the-free-firearm-sound-library"
AUTHOR_PAGE = "https://web.archive.org/web/20141217041948/http://freefirearmsfx.com/"
SOURCES = {
    "pair_near": {"file": "C_29P.wav", "member": "Prepared SFX Library/AK-47/C_29P.wav", "author": AUTHORS,
                  "page": LIBRARY_PAGE, "author_page": AUTHOR_PAGE},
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
# Output name, source, start seconds, duration, peak amplitude, high/low-pass Hz, microphone channel.
# The archive's separated microphone channels have different arrival times. Reports
# align each recorded band independently; other clips select one microphone.
CLIPS = (
    # Four isolated single shots plus the final shot of a short burst. Each crop
    # starts before that microphone's impulse, and contains no subsequent shot.
    ("report01", "near", 0.607, 0.64, 0.80, 80, 19000, 1),
    ("report02", "near", 3.253, 0.64, 0.80, 80, 19000, 1),
    ("report03", "near", 6.017, 0.64, 0.80, 80, 19000, 1),
    ("report04", "near", 9.152, 0.64, 0.80, 80, 19000, 1),
    ("report05", "pair_near", 1.339, 0.64, 0.80, 80, 19000, 1),
    # Exclude the direct blast but retain the actual early outdoor reflection.
    ("reflection01", "distant", 0.412, 1.25, 0.40, 140, 7200, 0),
    ("reflection02", "distant", 4.475, 1.25, 0.40, 140, 7200, 0),
    ("magazine_out", "magazine", 0.29, 0.27, 0.64, 110, 12000, None),
    ("magazine_in", "magazine", 1.50, 0.24, 0.68, 110, 12000, None),
    ("bolt_back", "bolt", 0.13, 0.31, 0.64, 110, 12000, None),
    ("bolt_forward", "bolt", 0.95, 0.37, 0.68, 110, 12000, None),
    # Independent per-shot receiver-cycle clack; accepted report assets stay byte-identical.
    ("cycling_action", "bolt", 0.205, 0.105, 0.44, 1250, 14000, None),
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


def recorded_band(samples: np.ndarray, low: float, high: float, level: float, decay: float) -> np.ndarray:
    """A shaped band of the source recording, with bounded gain and smooth edges."""
    samples = sosfilt(butter(2, (low, high), btype='bandpass', fs=RATE, output='sos'), samples)
    times = np.arange(len(samples)) / RATE
    rms = np.sqrt(uniform_filter1d(samples * samples, round(RATE * .012), mode='constant') + 1e-8)
    gain = np.minimum(level * np.exp(-times / decay) / np.maximum(rms, .002), 25)
    gain = gaussian_filter1d(gain, RATE * .002)
    return samples * gain * np.minimum(times / .0015, 1) * np.clip((.43 - times) / .1, 0, 1)


def design_report(raw: np.ndarray, rate: int, mechanism: np.ndarray) -> np.ndarray:
    """Layer independently aligned recorded body, mid impact, crack and metal handling.

    This is authored game audio derived entirely from the licensed sources.
    Reference-game waveforms are never inputs to this reproducible pipeline.
    """
    peak0 = int(np.argmax(np.abs(raw[:round(.012 * rate), 0])))
    peak1 = int(np.argmax(np.abs(raw[:round(.012 * rate), 1])))
    body = resample_poly(raw[max(0, peak0 - round(rate * .0007)):, 0], RATE * 4, rate)
    body = recorded_band(body, 32, 520, .28, .15)
    middle = resample_poly(raw[max(0, peak0 - round(rate * .002)):, 0], RATE * 5, rate * 4)
    middle = recorded_band(middle, 350, 1800, .18, .085)
    crack = resample_poly(raw[max(0, peak1 - round(rate * .001)):, 1], RATE, rate)
    crack = recorded_band(crack, 2300, 19000, .34, .046)
    count = round(RATE * .64)
    samples = np.zeros(count)
    for layer in (body, middle, crack): samples[:min(count, len(layer))] += layer[:count]
    metal = mechanism[:round(.08 * RATE)].copy()
    metal *= np.linspace(1, 0, len(metal))
    start = round(.014 * RATE)
    samples[start:start + len(metal)] += metal
    samples /= max(float(np.max(np.abs(samples))), .000001)
    peaks = maximum_filter1d(np.abs(samples), 49, mode='constant')
    gain = 1.0
    recovery = math.exp(-1 / (RATE * .004))
    for i, value in enumerate(peaks):
        wanted = (.25 + (value - .25) / 8) / value if value > .25 else 1
        gain = min(wanted, 1 - (1 - gain) * recovery)
        samples[i] *= gain
    return samples


def prepare_excerpt(samples: np.ndarray, rate: int, high_pass: float, low_pass: float) -> np.ndarray:
    samples = sosfilt(butter(2, high_pass, btype='highpass', fs=rate, output='sos'), samples)
    samples = sosfilt(butter(2, low_pass, btype='lowpass', fs=rate, output='sos'), samples)
    divisor = math.gcd(rate, RATE)
    return resample_poly(samples, RATE // divisor, rate // divisor)


def boundary_fades(samples: np.ndarray, fade_in: float, fade_out: float) -> np.ndarray:
    attack, release = round(RATE * fade_in), round(RATE * fade_out)
    samples[:attack] *= np.linspace(0, 1, attack)
    samples[-release:] *= np.linspace(1, 0, release)
    return samples


def report_tail_gain(length: int, interval: float) -> np.ndarray:
    # Matches WeaponReportEnvelope: preserve a new attack and soften older voices
    # over 0.5 ms when the next shot arrives. It never changes rain or other audio.
    age = np.maximum(np.arange(length) / RATE - interval, 0)
    return .18 + .82 * np.exp(-age / .0005)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--stage', type=Path, help='Prepare clips/manifest outside live Assets for audition.')
    args = parser.parse_args()
    output = args.stage if args.stage else OUTPUT
    manifest = output / 'weapon-audio-manifest.json' if args.stage else MANIFEST
    CACHE.mkdir(parents=True, exist_ok=True)
    fetch("prepared.7z", ARCHIVE_URL, ARCHIVE_HASH, 220 * 1024 * 1024)
    seven_zip = shutil.which("7z") or "C:/Program Files/7-Zip/7z.exe"
    source_audio, source_hashes = {}, {}
    for key in sorted({clip[1] for clip in CLIPS}):
        source = SOURCES[key]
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

    # Reproduce the small metal handling layer directly from the pinned source;
    # the generator never consumes previously generated assets or Valve samples.
    bolt_raw, bolt_rate = source_audio['bolt']
    mechanism = bolt_raw[round(.95 * bolt_rate):round(1.32 * bolt_rate)].mean(axis=1)
    mechanism = prepare_excerpt(mechanism, bolt_rate, 110, 12000)
    mechanism = boundary_fades(mechanism, .001, .025)
    mechanism *= .68 / max(float(np.max(np.abs(mechanism))), .000001)
    mechanism = sosfilt(butter(2, (1800, 14000), btype='bandpass', fs=RATE, output='sos'), mechanism)
    mechanism *= .055 / max(float(np.max(np.abs(mechanism))), .000001)

    entries, prepared, encoded_outputs = [], {}, {}
    for name, source_key, start, duration, peak, high_pass, low_pass, channel in CLIPS:
        raw, rate = source_audio[source_key]
        excerpt = raw[round(start * rate):round((start + duration) * rate)]
        samples = excerpt.mean(axis=1) if channel is None else excerpt[:, channel].copy()
        source_peak = float(np.max(np.abs(samples)))
        source_limited_samples = int(np.count_nonzero(np.abs(samples) >= .9999))
        strong_transients = None
        if name.startswith('report'):
            # Check the raw selected source before deliberately lengthening its
            # body. An envelope-shaped body is not another recorded gunshot.
            frame_size = round(rate * .001)
            frames = np.max(np.abs(samples[:len(samples)//frame_size*frame_size].reshape(-1,frame_size)), axis=1)
            impulses, _ = find_peaks(frames, height=source_peak*.42, distance=60)
            strong_transients = len(impulses)
            if strong_transients != 1:
                raise ValueError(f'{name} contains {strong_transients} strong attacks; expected one shot.')
            samples = design_report(excerpt, rate, mechanism)
        else:
            samples = prepare_excerpt(samples, rate, high_pass, low_pass)
        samples = boundary_fades(samples,
            .008 if name.startswith('reflection') else .00035 if name.startswith('report') else .001,
            .48 if name.startswith('reflection') else .12 if name.startswith('report') else .025)
        samples *= peak / max(float(np.max(np.abs(samples))), 0.000001)
        encoded = io.BytesIO()
        # The player's direct report is deliberately centered stereo. A mono
        # 2D source receives Unity's -3 dB-per-ear center pan, which made the
        # previous near report much quieter than its asset-level peak suggested.
        channels = 2 if name.startswith('report') else 1
        delivered = np.column_stack((samples, samples)) if channels == 2 else samples
        sf.write(encoded, delivered, RATE, format="WAV", subtype="PCM_16")
        data = encoded.getvalue()
        path = output / (name + ".wav")
        encoded_outputs[path] = data
        prepared[name] = samples
        spectrum_f, spectrum_power = welch(samples[:round(RATE*.045)], RATE, nperseg=1024)
        body_f, body_power = welch(samples[:round(RATE*.15)], RATE, nperseg=2048)
        energy = np.cumsum(samples * samples)
        source = SOURCES[source_key]
        processing = ("Independently aligned recorded bands: microphone 1 body at quarter playback speed, 32-520 Hz; "
            "microphone 1 middle at 0.8 playback speed, 350-1800 Hz; microphone 2 crack at original speed, 2300-19000 Hz; "
            "12 ms RMS-following gain envelopes with bounded gain and 2 ms smoothing, 150/85/46 ms decay; "
            "14 ms delayed recorded bolt-forward layer, 1800-14000 Hz, 80 ms fade; "
            "0.5 ms look-ahead peak gain control, 8:1 above 0.25, 4 ms recovery; "
            if name.startswith('report') else
            f"{'Microphone channel '+str(channel+1) if channel is not None else 'Mono average'} excerpt; {high_pass} Hz high-pass; {low_pass} Hz low-pass; ")
        entries.append({"file": path.name, "bytes": len(data), "sha256": digest(data),
                        "source_sha256": source_hashes[source_key], "source_url": source.get("url", ARCHIVE_URL),
                        "archive_sha256": ARCHIVE_HASH if "member" in source else None,
                        "archive_member": source.get("member"), "author": source["author"], "license": "CC0-1.0",
                        "license_url": "https://creativecommons.org/publicdomain/zero/1.0/",
                        "license_evidence_url": source["page"], "author_evidence_url": source.get("author_page", source["page"]),
                        "start_seconds": start, "duration_seconds": len(samples) / RATE,
                        "sample_rate": RATE, "channels": channels, "peak_dbfs": round(20 * np.log10(peak), 2),
                        "processing": processing + "polyphase resampling; boundary fades; peak normalization",
                        "source_channels": [0, 1] if name.startswith('report') else [channel] if channel is not None else 'mono average',
                        "source_excerpt_peak": source_peak,
                        "presentation": "Centered stereo near-field report" if channels == 2 else "Mono spatial/handling recording",
                        "source_master_limited_samples": source_limited_samples,
                        "strong_transients": strong_transients,
                        "transient_check": "Raw original-speed microphone 2; 1 ms envelope, 42% source peak, 60 ms minimum separation" if name.startswith('report') else None,
                        "attack_centroid_hz": round(float(np.sum(spectrum_f*spectrum_power)/np.sum(spectrum_power)), 1),
                        "attack_energy_above_3khz": round(float(spectrum_power[spectrum_f>3000].sum()/spectrum_power.sum()), 5),
                        "source_format": "Published HQ MP3 derivative" if "url" in source else "Prepared 96 kHz PCM WAV",
                        "rms_dbfs": round(float(20 * np.log10(np.sqrt(np.mean(samples * samples)))), 2),
                        "rms_first_50ms": round(float(np.sqrt(np.mean(samples[:round(RATE*.05)]**2))), 6),
                        "rms_first_100ms": round(float(np.sqrt(np.mean(samples[:round(RATE*.1)]**2))), 6),
                        "energy_90_percent_ms": round(float(np.searchsorted(energy, energy[-1]*.9)/RATE*1000), 3),
                        "first_150ms_energy_below_500hz": round(float(body_power[body_f<500].sum()/body_power.sum()), 6),
                        "recorded_mechanism_layer": {"source_sha256": source_hashes['bolt'],
                            "source_url": SOURCES['bolt']['url'], "license_evidence_url": SOURCES['bolt']['page'],
                            "author": SOURCES['bolt']['author'], "license": "CC0-1.0", "source_start_seconds": .95,
                            "source_duration_seconds": .37} if name.startswith('report') else None})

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

    report_envelope = family_envelope("report", 1.0, .006)
    tail_envelope = family_envelope("reflection", .27, .008)
    cycling_envelope = family_envelope("cycling_action", .65, 0)
    mix_checks = []
    for interval in (.10, .14, .22, .35):
        budget = np.zeros(round((20 * interval + 2) * RATE))
        for index in range(20):
            start = round(index * interval * RATE)
            softened = report_envelope * report_tail_gain(len(report_envelope), interval) if index < 19 else report_envelope
            for envelope, delay in ((softened, 0), (cycling_envelope, .022), (tail_envelope, .19)):
                offset = start + round(delay * RATE)
                budget[offset:offset + len(envelope)] += envelope
        # Include a maximum handling transient, and even allow a reflection after every rapid
        # shot although the runtime coalesces those tails. Other game audio is outside this bound.
        mix_checks.append({"shot_interval_seconds": interval, "absolute_sum_peak": float(np.max(budget)) + .68 * .28})
    upper_bound = max(check["absolute_sum_peak"] for check in mix_checks)
    # The absolute envelope is a pessimistic diagnostic, not a model of actual
    # wave phases, mutually exclusive firing/reload, or mono spatial panning.
    # Check real waveforms over many variant/pitch sequences at the actual gain.
    rendered_checks = []
    random = np.random.default_rng(4819)
    for interval in (.10, .14, .22, .35):
        peak_mix = 0.0
        for sequence in range(48):
            mix = np.zeros(round((20 * interval + 2) * RATE))
            last = -1
            for index in range(20):
                choice = (last + 1 + int(random.integers(4))) % 5
                last = choice
                clip = prepared['report0'+str(choice+1)]
                pitch = float(random.uniform(.994,1.006))
                pitched = np.interp(np.arange(0,len(clip),pitch),np.arange(len(clip)),clip)
                if index < 19: pitched *= report_tail_gain(len(pitched), interval)
                start = round(index*interval*RATE)
                mix[start:start+len(pitched)] += pitched
                cycling = prepared['cycling_action'] * .65
                cycling_start = start + round(.022 * RATE)
                mix[cycling_start:cycling_start + len(cycling)] += cycling
                if interval >= .19 or index == 19:
                    echo = prepared['reflection0'+str(index%2+1)] * .27
                    offset = start+round(.21*RATE)
                    mix[offset:offset+len(echo)] += echo
            peak_mix = max(peak_mix,float(np.max(np.abs(mix))))
        rendered_checks.append({'shot_interval_seconds':interval,'sequences':48,'shots_per_sequence':20,'actual_waveform_peak':peak_mix})
    rendered_peak = max(row['actual_waveform_peak'] for row in rendered_checks)
    if rendered_peak >= .98:
        raise ValueError(f'Rendered sustained weapon mix lacks headroom: {rendered_peak:.3f}')
    report = {"verified_utc_date": "2026-09-13", "assets": entries,
              "mix_pitch_variant_absolute_sum_peak": round(upper_bound, 5), "mix_checks": mix_checks,
              "rendered_mix_peak": round(rendered_peak,5),"rendered_mix_checks":rendered_checks,
              "previous_report_gain": .18, "previous_report_transition_seconds": .0005,
              "cycling_gain": .65, "cycling_delay_seconds": .022,
              "mix_note": "Absolute envelope is a diagnostic upper bound with incompatible worst-case phases/reload; actual waveform check uses 48 random 20-shot variant/pitch sequences at each interval, production report-tail softening, recorded cycling clack and echo coalescing, with unattenuated mono layers. Geometry-dependent reflection mixes are verified by native listener checks. Native listener clipping remains the final complete-mix gate."}
    # Validate the complete mix before replacing any production output.
    output.mkdir(parents=True, exist_ok=True)
    for path, data in encoded_outputs.items():
        if not path.exists() or path.read_bytes() != data: path.write_bytes(data)
    manifest.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    # Explicit retired outputs owned by this generator; keep Resources free of unused cycling clips.
    for name in ("mechanism01.wav", "mechanism02.wav", "mechanism01.wav.meta", "mechanism02.wav.meta"):
        (output / name).unlink(missing_ok=True)
    print(f"Verified {len(entries)} CC0 recorded weapon clips; actual waveform mix peak {rendered_peak:.3f}; pessimistic absolute envelope {upper_bound:.3f}.")


if __name__ == "__main__":
    main()

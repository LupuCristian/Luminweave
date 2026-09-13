# Recorded trail-rifle audio

All nine shipped clips are edits of CC0 recordings. The rifle is a fictional game prop; the sound layers are selected and mixed for this forest scene.

| Game clips | Recorded source and author | Verified license evidence |
| --- | --- | --- |
| `report01`–`report03`, `reflection01`–`reflection02` | *The Free Firearm Sound Library*, Ben Jaszczak, Brian Nelson, Kevin Heras, Matthew Nanney. Prepared `C_28P.wav` near-microphone takes and `C_31P.wav` farther-microphone decay. | [OpenGameArt uploader page](https://opengameart.org/content/the-free-firearm-sound-library) and [archived authors' own website](https://web.archive.org/web/20141217041948/http://freefirearmsfx.com/) explicitly dedicate the library under CC0. |
| `magazine_out`, `magazine_in` | *Mag reload*, SamsterBirdies. Published HQ MP3 preview derivative of the author's microphone recording. | [Freesound author page](https://freesound.org/people/SamsterBirdies/sounds/363167/) labels this recording Creative Commons 0. |
| `bolt_back`, `bolt_forward` | *Shotgun Action Cycling*, Danwardvs. Published HQ MP3 preview derivative of recorded mechanical cycling. | [Freesound author page](https://freesound.org/people/Danwardvs/sounds/241257/) labels this recording Creative Commons 0. |

License: [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). Sources verified on 2026-09-13. Attribution is retained for traceability even though CC0 does not require it. The firearm archive's master sheet identifies near and farther microphone perspectives; no generated report is substituted when the nine resources load successfully.

## Preparation and reproduction

`tools/forest/fetch_weapon_audio.py` verifies pinned SHA-256 hashes before decoding. It reads only two explicitly named WAV members from the archive through 7-Zip stdout, and never extracts archive-provided paths. Source archives and the local Python dependency cache stay under ignored `tools/forest/.cache/weapon-audio/`.

Install the packages in `tools/forest/weapon-audio-requirements.txt` into a Python environment, provide 7-Zip (`7z` on PATH or the normal Windows installation), then run `python tools/forest/fetch_weapon_audio.py` from the repository root. Local validation used Python 3.13 and 7-Zip 23.01. The importer has no game runtime dependency on Python or 7-Zip.

The importer crops isolated attacks and decay, folds channels to mono for spatialization, removes low-frequency/DC noise, filters/resamples to 48 kHz, fades the boundaries, and writes 16-bit PCM WAV. Original published files include saturated peaks and MP3 overshoot; the final clips are normalized after decoding. Report peaks are −2.85 dBFS, reflections −9.12 dBFS, and handling at most −3.35 dBFS. Exact crop windows, processing, output and source hashes are in `weapon-audio-manifest.json`.

Runtime report gain is 0.66, tail gain 0.22, and handling gain 0.34. A nominal-pitch schedule of 20 shots at the game's 0.14-second interval, including overlapping tails plus a maximum handling transient, has an absolute-sum peak of 0.751. This is a weapon-only offline check, not a claim about final device loudness or the complete environmental mix.

Four report voices, eight spatial tail voices, and two handling voices form a fixed pool. Recordings have three report variations and restrained pitch variation. The outdoor tail begins 75 ms after the report and stays at its shot location while the player walks; origin rebasing translates all voices. Magazine removal/insertion and bolt pull/release follow the visible reload phases. Canceling reload stops its handling voices while allowing already-fired reports to decay.

`BallisticSmokeTest` reports the number of imported clips and actual report/handling DSP-buffer peak and RMS. Its meters attach to the weapon voices, so environmental output cannot make a silent gun pass. These are voice-stage measurements, not a sound-card loopback. Procedural emergency fallback clips remain available only if a recording is missing; the native smoke requires all nine recorded resources.

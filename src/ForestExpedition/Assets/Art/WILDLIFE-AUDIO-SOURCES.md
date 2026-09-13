# Recorded corvid calls

`ForestWildlifeAudio/corvid01`, `corvid02`, and `corvid03` are three distinct excerpts from **Raven 2.mp3** by **Bidone**, published on Freesound on 2009-02-15. The [uploader's source page](https://freesound.org/people/Bidone/sounds/67356/) explicitly labels the recording **Creative Commons 0** and tags it as a field recording. License: [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). Verified on 2026-09-13.

The title identifies a raven, while comments identify a crow. These are used as real corvid calls for the game; no species-authenticity claim is made.

The public HQ MP3 preview derivative is downloaded without an account. Its exact URL, SHA-256 hash, three crop windows, output hashes, and measured RMS are recorded in `wildlife-audio-manifest.json`. Calls are folded to mono, filtered at 180 Hz and 5500 Hz to reduce outdoor rumble/hiss, resampled to 48 kHz, faded at the boundaries, and normalized to −4.73 dBFS peak. No synthesized rasp is mixed into these excerpts. The three PCM WAV resources total less than 0.21 MiB.

Reproduce with `python tools/forest/fetch_wildlife_audio.py` from the repository root, using the shared dependencies pinned in `tools/forest/weapon-audio-requirements.txt`. The fetcher refuses changed source bytes and writes only the three named outputs. Source data stays in ignored `tools/forest/.cache/wildlife-audio/`; game builds need no Python or network access.

Runtime consumers should retain Resources ownership of these clips, rotate the three calls, and play them through spatial animal voices at restrained volume. Authored fallback calls may remain available if an import is missing, but should not replace successfully loaded recordings.

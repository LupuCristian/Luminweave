# Recorded environmental audio

These six files in `Assets/Resources/ForestAudio` replace the procedural rain,
wind and river beds with recorded environmental sound. Each source page explicitly
offered CC0 when checked on 2026-09-13. The files may be used commercially under
[CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/).

| File | Author and source | Distributed format |
| --- | --- | --- |
| `rain_light.ogg`, `rain_heavy.ogg` | Ylmir, [Rain (loopable)](https://opengameart.org/content/rain-loopable) | Unchanged `1.ogg` and `3.ogg` from the author's Rain OGG ZIP |
| `canopy_wind.mp3` | nickydunne, [Wind in trees2.WAV](https://freesound.org/people/nickydunne/sounds/463552/) | Published Freesound HQ MP3 derivative |
| `river_current.mp3` | kentspublicdomain, [River, stream, creek, sound of waves, moving water](https://freesound.org/people/kentspublicdomain/sounds/325182/) | Published Freesound HQ MP3 derivative |
| `distant_thunder.mp3` | Electroviolence, [Forest Thunder](https://freesound.org/people/Electroviolence/sounds/234536/) | Published Freesound HQ MP3 derivative |
| `tree_creak.ogg` | Department64, cleaned by AntumDeluge, [Tree Creaking](https://opengameart.org/content/tree-creaking) | Unchanged published OGG attachment |

`audio-manifest.json` records exact download URLs, archive members, byte counts,
license evidence and SHA-256 hashes for both source downloads and installed files.
Reproduce or verify them from the repository root:

```powershell
python tools/forest/fetch_audio.py
```

The fetcher reuses its ignored download cache and rejects changed content against
the manifest. Only named archive members are read. The MP3 derivatives are not
presented as original lossless recordings. No offline edits were applied.

At runtime, rain, wind and river use two scheduled audio voices per layer to
cross-fade loop boundaries. Wind gusts control the rain mix and canopy volume;
the river source tracks nearby water. Creaking timber and thunder use bounded
spatial sources. Thunder follows the lightning flash with a distance-based delay.
The short immersion/bubble cue remains procedural. Player footfall and clothing
recordings are documented separately in `FOLEY-SOURCES.md`.

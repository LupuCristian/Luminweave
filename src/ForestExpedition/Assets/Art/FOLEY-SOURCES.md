# Explorer foley sources

The explorer uses twelve original recorded sound files distributed under CC0 1.0. The recordings are stored unchanged as Ogg Vorbis in `Assets/Resources/ForestFoley`. In-game gain, pitch and timing vary with the surface, gait and exertion; water footfalls retain an original synthesized layer.

| Recording set | Author | Source / license evidence | Used files |
| --- | --- | --- | --- |
| Different steps on wood, stone, leaves, gravel and mud | TinyWorlds; edits of pdsounds.org recordings | [Uploader's page, CC0](https://opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud) | Eight surface recordings |
| Footsteps Leather, Cloth, Armor | Brandon Morris (HaelDB / Augmentality) | [Uploader's page, CC0 offered alongside OGA-BY](https://opengameart.org/content/footsteps-leather-cloth-armor) | Four cloth recordings, used under CC0 |

`foley-manifest.json` records each file's author, source page, archive URL, archive SHA-256, original member name and final SHA-256. The archives are cached outside Unity import in `SourceData~/foley`.

Reproduce with `python tools/forest/fetch_foley.py`. The tool verifies pinned hashes, uses bounded downloads, and reads only named archive members. Runtime sound generation does not require network access. These sources are separate from the weather/river recordings.

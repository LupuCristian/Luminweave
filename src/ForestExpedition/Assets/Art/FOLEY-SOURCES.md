# Explorer foley sources

The explorer uses 43 prepared recordings in `Assets/Resources/ForestFoley/Steps`: eight forest walking contacts, eight forest running contacts, six hiking-boot stone contacts, eight gravel contacts, three wood contacts, one mud contact, five water contacts and four subtle fabric cues. Twelve original CC0 Ogg files remain unchanged in the parent resource directory for shared world effects. Water footfalls use recorded splashes.

| Recording set | Author | Source / license evidence | Used files |
| --- | --- | --- | --- |
| Different steps on wood, stone, leaves, gravel and mud | TinyWorlds; edits of pdsounds.org recordings | [Uploader's page, CC0](https://opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud) | Eight surface recordings |
| Footsteps Leather, Cloth, Armor | Brandon Morris (HaelDB / Augmentality) | [Uploader's page, CC0 offered alongside OGA-BY](https://opengameart.org/content/footsteps-leather-cloth-armor) | Four cloth recordings, used under CC0 |
| Footsteps in Forest - 01.mp3 | Gutek | [Author's field recording, CC0](https://freesound.org/people/Gutek/sounds/201885/) | Eight isolated forest walking contacts |
| Jogging in a forest.MP3 | SoundsForHim | [Author's forest jogging recording, CC0](https://freesound.org/people/SoundsForHim/sounds/395562/) | Eight isolated running contacts |
| Hiking Boot Footsteps on Stone | Fission9 | [Author's hiking-boot recording, CC0](https://freesound.org/people/Fission9/sounds/521590/) | Six isolated stone contacts |
| Water Footsteps | EminYILDIRIM | [Author's page, CC BY 4.0](https://freesound.org/people/EminYILDIRIM/sounds/608663/) | Five isolated water contacts |
| Gravel Footsteps | Ali_6868; edits by congusbongus | [Original recordings, CC0](https://freesound.org/people/Ali_6868/packs/21608/); [edited distribution, CC BY 3.0](https://opengameart.org/content/footsteps-on-different-surfaces) | Eight gravel contacts, edited distribution used under CC BY 3.0 |

The [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) and [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/) credits, source links and modification notices are retained in `Resources/ForestFoley/CREDITS.txt` and copied beside the shipped executable. All remaining recordings use [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). Sources were verified on 2026-09-13. The Freesound assets use the published HQ MP3 derivatives; they are not claimed to be original uncompressed downloads.

`foley-manifest.json` records all 55 resource hashes, authors, source pages, archive members where applicable, and exact crop/gain/trim details for prepared clips. The old archives are cached outside Unity import in `SourceData~/foley`; new downloads and an isolated contact audition reel stay in ignored `tools/forest/.cache/foley`.

Preparation isolates individual real contacts, folds channels to mono, removes microphone rumble, resamples to 48 kHz PCM16, trims quiet lead-in, and fades boundaries. Shared gain within each source bank preserves natural intensity differences, with a 0.58 peak ceiling for footfalls and 0.18 for fabric. Fabric is high-passed at 1.2 kHz so its original low footstep component does not double every heel strike. It plays occasionally at low gain, rather than on every step.

The motor exposes one continuous `GaitPhase`: PI radians per contact and 2*PI per full left/right cycle. At typical full speeds, walking produces approximately 2.22 contacts/second and running 3.29; actual traveled distance drives phase. Sample choice is shuffled without immediate repetition where a bank has multiple clips. Surface changes select the next sample and do not cause extra contacts. Six contact voices and two fabric voices form fixed pools. Clip preparation happens offline; runtime does not amplify or copy recordings.

Reproduce with `python tools/forest/fetch_foley.py`, using the pinned packages in `tools/forest/weapon-audio-requirements.txt`. The tool verifies hashes, bounds downloads and reads only named archive members. The generated audition reel helps review the isolated cadence; it is not native game output. Native first-person diagnostics measure actual contact timing and player-voice PCM separately from the environment. No game runtime network access is needed.

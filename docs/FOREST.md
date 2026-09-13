# Forest Expedition

A native first-person forest prototype in `src/ForestExpedition`, built with Unity 6000.3.23f1, HDRP 17.3.0 and C#. The existing Luminweave puzzle remains a separate application in this repository.

## Play and build

The Windows build is `artifacts/forest/build/ForestExpedition.exe`. The launcher opens it directly:

```powershell
./tools/forest/play.ps1
```

Press Enter to start. WASD moves, mouse looks, Shift runs, Space jumps/ascends in water, Ctrl crouches/dives, F toggles the flashlight, and Escape releases the cursor and pauses player input. The landscape continues streaming while the menu is open.

Use 1 for the stick and 2 for the rifle. Left mouse strikes/fires or throws a carried object; right mouse inspects the stick or aims the rifle. V detaches the physical scope into the pack or reattaches it; the same conserved item and attachment state survive saving. R reloads a 30-round magazine; reserve ammunition is unlimited. E performs the indicated world interaction or picks up/drops nearby loose branches and stones. Health, stamina and breath reflect movement, injury and immersion. Sprint exhaustion requires recovery; submerged breathing reserves last 35 seconds before drowning damage. After death, the HUD offers respawn at the last safe dry ground.

Tab opens the discovery map, automatically framed around all discovered territory and the explorer. Walk to reveal ground, scroll to zoom and drag to explore your chart; saved camps are marked. Show All Discovered restores the full chart after manual navigation. I opens the pack and camp actions: pitch a tent on clear dry ground, gather wood, light/refuel the fire, fish from a bank, harvest, cook and eat. Shelter reduces exposure and fire dries and warms the body. The journal records acquired, spent and remaining supplies. Escape → Controls adjusts mouse/aim sensitivity, field of view, flashlight power, volume, heartbeat feedback and visible bullet trails. Hold B while still to steady breathing; physical cold, injury or lack of air still require action.

Ordinary play saves position, condition, exact magazine, camps/fuel, supplies, resource claims, alertness history, terrain profile and discovered ground roughly every 30 seconds while playing, on pause and on quit. The journal also has a Save Expedition button. Controls save separately. Snapshots live under Unity's local persistent-data directory in `Expedition`, with checksums, flushed atomic replacement and a prior snapshot. A damaged primary can recover from the backup; checksum-valid but unsupported data is preserved and blocks autosaving rather than being overwritten. Captures and diagnostic reports isolate player progress and disable ordinary survival unless that check explicitly exercises it.

Terrain generation is versioned and seeded. Upgrading an existing expedition freezes an east–west strip covering discovered ground, saved player/safe positions and camps, plus a 192 m margin. Original terrain heights and river shape stay exact there. Beyond the strip, a further 192 m transition introduces broader seed-dependent meanders, variable channel widths, alternating gentle and steep banks, low ridges, hollows and submerged shoals. The profile and original object-clearance reservations are saved once; exploring farther never moves that boundary. Water remains one flat surface. Tributaries, separate lakes, waterfalls and erosion simulation are future work.

The current slice has a cold overcast storm, wet ground and bark, gust-driven vegetation, photographed leaf litter, floating wood, sinking stones, wildlife and an articulated clothed first-person body. Recorded rain, wind, river, thunder, footfalls, clothing and weapon sounds supply the soundscape. The local population is bounded at 24 river fish, 7 ravens, 4 deer and 4 rabbits. Sight and hearing build suspicion before flight; deer browse, drink and recover, rabbits idle and flee with imported animation, and ravens perch, fly, land and scavenge actual remains. Wildlife has health and physical remains. Trees take damage and retire their standing render instances when they become physical falling trunks. These are scoped gameplay simulations; they are not full biological or fluid simulations of every object.

Rebuild with the installed Unity editor:

```powershell
./tools/forest/build.ps1
```

`-EditorPath` overrides the default editor location. Build scripts run the editor in the background, preserve the full log and check the build result. They do not install an editor, change system settings or publish anything.

To produce a capture from the running renderer:

```powershell
./tools/forest/play.ps1 -CapturePath ./artifacts/forest/screenshots/river.png -QuitAfterCapture
```

The game waits for terrain generation and rendering warmup, captures the actual frame, then writes a JSON timing sample beside the image. Add `-Flashlight` to start with the player's light on. The sample reports its GPU and loaded content; it is not a cross-hardware performance guarantee.

For repeatable landscape inspection, `-CapturePosition -31.49,920 -CaptureHeading -65.2` chooses global coordinates on the new broad riverbank. It requires a terrain screenshot; ordinary saved play retains its own position. Capture metrics include the terrain generation version, global camera position, regeneration-tree count and undergrowth instances.

`-View shore`, `grove`, `wildlife`, `rifle`, `body` and `underwater` select inspection positions. Capture-only `deer`, `raven`, `trout` and `rabbit` views inspect a living actor in its habitat and temporarily hold wildlife movement; they do not spawn display animals. `-CaptureUi` includes the welcome overlay. `-Exposure`, `-MistDistance`, `-WaterWind`, `-FieldOfView`, `-Rain` and the sun angles adjust the render without rebuilding. `-Clouds:$false` selects clear sky. The default is Direct3D 11; `-GraphicsApi d3d12` remains an opt-in diagnostic alternative.

`-EquipmentFill` adjusts the bounded soft bounce on the player's hands and held equipment, independently of world lighting. The near point light uses an explicit candela unit, a broad specular response for metal, no shadows or volumetrics, and only the first-person rendering layer. This is an authored readability adjustment under the dark canopy, not a simulated indirect-light transport solution.

## Architecture

### Expedition and survival iteration (0.5)

The concrete delivery sequence and current gate are in [FOREST-PLAN.md](FOREST-PLAN.md). The implementation separates pure condition/resource/discovery state from Unity scene ownership:

- `SurvivalSession` owns inventory transactions, finite resource claims, camp fuel and accounting. `SurvivalState` integrates game-tuned wetness, body temperature and hunger. `SurvivalController` translates real terrain, fish, remains, movement and camp proximity into actions and exposure; work can cancel without duplicating yields. `CampSystem` owns bounded imported tents, thin doorway colliders, fire particles, light and recorded crackle.
- `ExplorationMap` stores 32 m discovery cells in sparse 1,024 m regions using global coordinates. `DiscoveryMapRenderer` owns one reusable 224-pixel chart texture; only its bounded viewport is sampled. `ExpeditionInterface` captures input before movement/fire and keeps map, pack, records and preferences behind a single modal boundary.
- `ExpeditionProgress` validates full snapshots before applying them. `AtomicSaveFile` owns checksum verification, flush, atomic replacement and backup recovery. The bootstrap starts near a restored global position before terrain generation, preserving local floating-point precision.
- `RifleOptic` owns the live render target, lens shader and secondary HDRP camera. Its physical aperture determines the camera field of view needed for approximately 4× visible magnification. The peripheral camera retains the chosen field of view. The optic camera excludes the body/weapon, sleeps outside usable aim and reuses its target.
- `ForestAcoustics` budgets obstacle queries across a fixed registry. `AcousticEmitter` owns sound scheduling and smooth path filtering for existing spatial voices. Distant events receive a travel delay and obstacle/air filtering; Unity still owns spatial panning and distance rolloff. Thunder retains its original delayed owner. This is a bounded perceptual approximation, without wave diffraction or a complete room solver.
- `ExplorerStress` models contextual alertness and recovery using known body condition and sudden sounds actually received. `ExplorerStressPresentation` provides a quiet authored double pulse and readable sensations; it never takes over controls, alters bullet physics or supplies knowledge of unseen animals. Its volume can be disabled independently. Ground Signal's contextual self-preservation design informed this adaptation; no existing fear runtime was found to port.
- `WeatherTimeline` projects the saved expedition clock into smooth 22-minute blue-hour rain fronts. Rain, wind, temperature, fog, recorded layers and native water agitation share that sample. It is weather variation within dusk, without an accelerated astronomical day.

The new native checks exercise real lens imagery and tracer pixels (`OpticSmokeTest`), camp/food actions (`SurvivalSmokeTest`), snapshot/map/input continuity (`ProgressSmokeTest`), and recorded sound arrival/occlusion (`AcousticSmokeTest`). These run only through explicit report flags.

### First-person detail iteration (0.4)

The focus is the player's immediate experience: repeated and over-fast running contacts, rigid arm seams, weak weapon motion and generic flesh impacts. Work is divided into audio, Blender/body presentation, impacts and controller/integration lanes, with one owner for native builds and GPU validation.

1. Replace repeated footfalls with isolated recorded walking/jogging contacts and surface banks. Couple body, camera and rifle to the contact cadence; measure production-controller walking, running and crouching, then save the actual listener mix.
2. Replace separated rigid arms with continuous anatomical skin, articulated fingers, fitted sleeves and photographed fabric/leather. Inspect aiming, sprint carry, firing and reload grips in the native renderer. Preserve ammunition, projectile and reload state behavior.
3. Route living damage and corpse projectile contacts through bounded blood presentation: swept droplets, surface-conforming stains, bone-weight-bound wounds and underwater diffusion. Verify a hit produces one response, wounds follow skin, unloaded receivers retire marks and origin shifts preserve motion.
4. Run the existing ballistic, movement and ecology checks, followed by sustained traversal. Keep failed captures/reports as evidence and correct visible regressions before accepting the slice.

`ExplorerFootsteps` owns contact phase and clip selection, with six contact voices and two occasional fabric voices. The controller publishes that phase, filtered look velocity, local acceleration and real landing events; body and weapon presentation consume these signals. The camera's small lateral/vertical response settles when movement stops and reduces while aiming. Camera zoom and rifle sights share an effective aim state; reload lowers both, and holding aim restores both when the magazine is ready. Resuming through a held mouse click requires release before firing. `RifleAudio` separates recorded report, short mechanism, delayed outdoor decay and reload voices; rapid bursts share a final decay instead of layering a new long reflection onto every round.

`BloodEffects` subscribes to wildlife damage at composition time. A projectile's later hit notification is deduplicated against its preceding damage event; corpse contacts still emit. It owns 160 swept droplets, 72 receiver-bound stains and 12 underwater clouds. `WoundEffects` owns 24 patches projected onto nearby actual skin triangles, preserving their bone weights while the animal moves. Readable wildlife meshes are shared; they are not duplicated for each wound. HDRP effect material templates are prepared in the editor so the standalone build retains their shader variants. This is surface injury presentation; anatomical dismemberment and organ simulation are not implemented.

### Storm realism iteration (0.3)

This iteration addresses specific weaknesses in 0.2: repeated tree silhouettes, sparse ground cover, primitive animal anatomy, immediate rifle hits, uniform contact effects, proximity-only animal panic and synthesized sounds with little spatial variation.

Implementation sequence and acceptance checks:

1. Author improved animal joints/anatomy, weapon moving parts and irregular connected tree branches. Preserve metre scale, existing rig contracts, material slots and reproducible export validation.
2. Build a colder overcast storm with gust-driven rain/vegetation, underwater treatment and spatial sound. Inspect actual shore, grove, rifle and submerged frames; darkness must retain navigable silhouettes and flashlight readability.
3. Replace immediate rifle hits with bounded swept projectiles, travel time, gravity/drag, intermittent tracers and surface-specific impacts. Native diagnostics must prove delayed damage, thin-collider hits, water contact and origin-shift continuity.
4. Add sight/hearing, suspicion, habitat-based decisions and recovery to wildlife; improve gait/ground contact and player movement/audio. Use testable state logic, without claiming a trained ML policy.
5. Run engine-independent checks, native player/ecology/ballistic checks and a longer traversal. Record timing, memory, errors, visual captures and remaining limitations before committing and opening the build.

- `WorldSampler` is an engine-independent, deterministic height and distribution function. Global coordinates use double precision. Tile borders are sampled at the same world positions, including negative tile addresses.
- `ForestWorld` owns the lifetime of loaded tiles. It queues the nearest missing tiles first, retires distant terrain and rebases the local scene to keep rendering/physics near the origin. The global seed and coordinates remain unchanged.
- `TerrainChunk` owns its native terrain data and nearby colliders. It shares the asset library and batches vegetation by spatial tile, material and detail level.
- `VegetationBatch` renders instanced meshes with bounded visibility and a separate distant tree representation. Shared asset meshes are never duplicated per tree.
- `FirstPersonExplorer`, `WalkingStick` and `ExplorerHud` own movement, swimming, presentation and controls. The world supplies a surface callback; the player reports impacts through an event. Rocks and fallen logs reuse their imported meshes for static collision.
- `ForestAtmosphere` owns HDRP lighting, the photographed overcast sky, volumetric fog, camera treatment and native water. The calibrated HDR cubemap supplies ambient illumination and reflections; native sky distortion moves the photographed clouds. The default moves toward blue hour (220 sky lux, 24 fill, 1.4 ambient multiplier, 5° sun elevation); `-SkyLux`, `-SkyFill`, `-AmbientLight` and `-SunElevation` adjust it without rebuilding. This darker lighting does not yet activate night predators or supernatural encounters.
- `ForestWeather` owns bounded rainfall, rain rings, immersion treatment, breath bubbles and audio filtering. Native HDRP underwater extinction supplies the optical depth effect.
- `ExplorerVitals` is an engine-independent survival state. `ExplorerBody`, `ExplorerGrabber` and `RifleWeapon` separate body posing, dynamic object constraints and weapon behavior from locomotion.
- `BallisticMotion` supplies engine-independent flight integration. `BallisticProjectileSystem` owns 64 swept projectiles with travel time, gravity and drag; `BallisticImpactEffects` owns bounded contact marks, debris, rings and spatial voices. Marks follow moving struck objects and retire when their owner unloads. A short visible trail follows the actual projectile; controls select every shot, occasional or hidden trails. These are fictional game parameters; penetration and ricochet are not simulated.
- `WildlifeAwareness` owns accumulated evidence and threat memory. `WildlifeActor` makes habitat and movement decisions, `WildlifeRig` poses anatomy and planted feet, and `WildlifeCorpse` owns reusable articulated remains. This is state-based animal AI, without a trained ML model.
- `WildlifePopulation` owns bounded actor lifetime; each actor owns habitat movement, animation and death. `LivingEntity` is the damage contract shared with trees. `LooseForestObjects` owns a bounded physical prop population; water displacement and current forces run in the physics loop.
- `LeafLitter` and `VegetationBatch` respond to footsteps/contact with a bounded local simulation and shared meshes.
- `ForestAmbience` and `WorldImpactEffects` own their reusable sound/effect resources and respond to player/world events.
- `RecordedAmbientLoop` crossfades a fixed pair of scheduled voices. `DistantStorm` couples brief lightning illumination to thunder delayed by source distance. `RifleAudio` separates recorded reports and timed handling from weapon rules; `ExplorerFootsteps` synchronizes recorded surface contacts with step events.
- `ForestBootstrap` is the composition root. `ForestAssetPreparation` and `ForestBuild` prepare materials, a resource manifest and the startup scene in the editor.
- `ExpeditionCapture`, `FirstPersonSmokeTest`, `ImpactSmokeTest`, `ExplorerSmokeTest`, `BallisticSmokeTest`, `EcologySmokeTest` and `ExpeditionSoakTest` are opt-in diagnostics. They measure the running renderer, physics, wildlife and sustained traversal without adding work to an ordinary gameplay session. `NativeAudioCapture` records the actual listener mix only during an explicitly requested first-person check.

The procedural world continues as the player walks. Only a bounded neighborhood is resident, with a small hysteresis border to reduce repeated creation at tile boundaries. It is a generated landscape, not a downloaded map or a finite arena disguised by walls.

## Art pipeline

Blender 4.5.13 authors the conifers, detail meshes and walking stick. Photographed textures, rocks and understory assets come from CC0 sources. Asset origins, licensing, checksums, mesh counts and rebuild commands are recorded in `Assets/Art/SOURCES.md` and the accompanying manifests. HDRP normal maps, alpha-cutout foliage and packed roughness masks are prepared reproducibly in the editor.

`tools/forest/build_wildlife.py` authors the articulated raven. `build_explorer.py` adapts CC0 MakeHuman continuous anatomy, fitted textured outdoor clothing, footwear and eyes while retaining the articulated first-person finger/grip rig. `build_camp.py` builds the tent, scanned-stone ring and logs. The river fish uses a CC0 Microsoft Barramundi model adapted by `build_fish.py`. The production deer uses a continuous skinned CC0 source adapted by `build_deer.py`; the rifle uses Lamoot's CC0 exterior mesh, fitted sockets and photographed wood through `build_rifle.py`. Their source documents and separate manifests record authorship, hashes, skin/material contracts and reproduction commands under `Assets/Art`. Normal, AO and roughness maps remain linear data; albedo is sRGB. No existing user character model was found in this repository, so the visible body is the assembled explorer.

Texture maps are capped at 2K for this first native slice. High-detail trees are used nearby; lighter trees keep the distant forest populated. The native renderer supplies physically based sunlight, shadows, sky reflections, water refraction, ambient occlusion and mist.

Terrain layers use seamless ground scans. The boulder texture is a model UV atlas and is intentionally used only on the rock meshes. For rebuilding source assets, install the pinned Python dependency with `python -m pip install -r tools/forest/requirements.txt` and use the Blender command recorded in the art source document.

## Verification

Run the 0.5 integration sessions separately:

```powershell
./tools/forest/play.ps1 -OpticReport ./artifacts/forest/optic.json -QuitAfterOptic
./tools/forest/play.ps1 -SurvivalReport ./artifacts/forest/survival.json -QuitAfterSurvival
./tools/forest/play.ps1 -ProgressReport ./artifacts/forest/progress.json -QuitAfterProgress
./tools/forest/play.ps1 -AcousticReport ./artifacts/forest/acoustics.json -QuitAfterAcoustic
```

`capture-window.ps1 -ScreenshotPath <path>` captures only the verified foreground game client during ordinary play. Its explicit `-Action` values can start the welcome screen or open/close the map/pack. Unlike render inspection mode, this preserves ordinary survival and saving.

The first-person diagnostic drives the production inputs, captures walking/running/crouching/aiming/firing/reloading and writes a stereo WAV from the listener's actual DSP output. Its gates include measured contact cadence, synchronized gait phase, reload completion, landing and unclipped audible output. The impact diagnostic uses real projectile contacts and writes close native captures alongside skin attachment, pool, lifetime and origin-continuity checks:

```powershell
./tools/forest/play.ps1 -FirstPersonReport ./artifacts/forest/first-person.json -QuitAfterFirstPerson
./tools/forest/play.ps1 -ImpactReport ./artifacts/forest/impacts.json -QuitAfterImpact
```

Run each native session separately and keep the game focused. These diagnostics deliberately change the temporary session; they restore the initial player view/position/pause state before exiting. Audio capture allocates only when explicitly requested and writes on the main thread after recording stops. Footfall attribution is included in `AUDIO-CREDITS.txt` beside the executable.

```powershell
dotnet test tests/ForestExpedition.Tests/ForestExpedition.Tests.csproj --configuration Release
```

The engine-independent tests cover tile-edge agreement, negative coordinate addressing, reproducible revisits, river/bank heights, normalized terrain values, survival state, flight integration, water crossings and animal awareness. These tests run without the editor or a GPU. Native build logs and actual gameplay captures are separate integration evidence under `artifacts/forest`.

Run the opt-in native physics check separately from captures:

```powershell
./tools/forest/play.ps1 -SmokeReport ./artifacts/forest/smoke.json -QuitAfterSmokeTest
```

This opens a real player and checks landing on generated terrain, a stick strike against a collider, deep-water buoyancy, and coordinate rebasing with bounded terrain residency. The report records measured positions and individual pass/fail results. Keep the game focused while it runs; the test reports a failure if player input pauses after losing focus.

The extended smoke check also measures dynamic holding/throwing, rifle damage/ammunition/reload, and actual descent/ascent input with breath depletion/recovery. A separate sustained diagnostic uses the production movement controller:

```powershell
./tools/forest/play.ps1 -SoakReport ./artifacts/forest/soak.json -SoakSeconds 120 -QuitAfterSoak
```

This records actual walking, streaming, immersion, occasional rifle bursts/reload, render timing, storm events and memory. Use `-SoakSeconds 300` for five minutes. Its one deliberate long-distance teleport is counted separately from walked distance. A checkpoint is written every ten seconds so a native crash leaves evidence. The script checks restoration of the original absolute position, weapon selection and pause state. It does not prove crash-free operation on all hardware or all paths.

```powershell
./tools/forest/play.ps1 -BallisticReport ./artifacts/forest/ballistics.json -QuitAfterBallistic
```

The ballistic diagnostic measures delayed damage across 60 metres, gravity drop, a three-millimetre collider, protected geometry behind the first hit, wood/stone/water contact effects, actual muzzle obstruction, intermittent short tracers, pool saturation and projectile continuity during origin shifting. Audio gates require recorded imports and decoded output from weapon voices themselves.

Test actual wildlife and tree physics separately:

```powershell
./tools/forest/play.ps1 -EcologyReport ./artifacts/forest/ecology.json -QuitAfterEcology
```

This deliberately startles and damages actors in its temporary gameplay session. It measures fish habitat clearances, deer/raven escape motion, a deer body's collision/gravity response and a generated tree's physical fall. Both near and far standing tree instances must retire together. Falling trunks pivot on a root joint; the anchor and body move together during origin rebasing. The report retains collision contacts and requires the tree's final centre of mass to fall, with less than five centimetres of root-anchor drift. Rock placement reserves clearance around tree roots in the same tile so a generated boulder cannot trap the trunk at its base.

Before a native build, `./tools/forest/check-scripts.ps1` checks all C# sources against the installed Unity/HDRP assemblies. The native build remains authoritative for module availability and shader/resource inclusion.

The previous release did crash after its short capture passed: the preserved player log reports DXGI_ERROR_DEVICE_REMOVED with DXGI_ERROR_DEVICE_HUNG on Direct3D 12 and explicitly does not identify an out-of-memory condition. That establishes a GPU device hang, not whether the underlying cause was the driver, engine or scene workload. Direct3D 11 is the default mitigation and sustained traversal is now part of local validation. Prior player logs are archived before every launch.

Version 0.5.0 integration is checked locally on 13 September 2026 with Unity 6000.3.23f1, Direct3D 11 and an RTX 4070 SUPER at 1600×900. Build #21 is the frozen playtest candidate, with source checkpoint `b6e9642` and launch tools `8dd9191`. Reports below live under `artifacts/forest` and retain individual provenance. First-person, optic, ballistics, survival, final traversal and ordinary save continuity pass. Ecology retains the specific raven landing failure below; this is a playable prototype, not completion of the full roadmap. See [the restart checkpoint](FOREST-HANDOFF.md).

- All 102 engine-independent tests and 88 C# source checks pass. Tests cover legacy/versioned terrain, profiles, discovery, resource conservation, survival, weather, stress and game ballistics. `asset-delivery-clear-view.json` verifies 197 files against the prior full audit and corrected explorer manifest (196 production outputs plus one source input), 444 unique asset GUIDs and all fourteen bundled acknowledgments. The original audit retains its 185 hash/132 length checks and twelve older size-only model entries; final carry-forward comparison hashes every recorded output. Recorded foley attribution remains byte-identical in the build.
- `first-person-expedition-clear-view.json` passes all 29 pose groups and 4,930 arm observations, including aim/reload/sprint, moving upward aim, crouch, extreme pitch, 95-degree FOV, pause/input blocking and restoration. Actual skinned shoulder/stock separation stays below 0.390 mm, grip error below 0.008 mm and segment error below 0.006 mm. The camera now retains the controller-owned 18 mm near plane; atmosphere no longer overwrites it. Actual rendered skin/equipment have zero near-plane and 1 mm eye-slice cuts. Independent native review confirms covered cuffs, fitted fingers and continuous coat/receiver surfaces. Maximum sampled sweep motion is 14.75 mm/frame for the rifle and 7.68 mm/frame for the eye. All 40 unobstructed sampled scope views render; genuine close-ground obstruction suppresses the sight and pivots the rifle at its stock. Extreme views still have substantial coat/sleeve foreground. The imported right-hand mechanism witness passes.
- The same #21 first-person run records ten accepted shots, ten reports and ten receiver clacks using twelve weapon recordings, with at most nine of fifteen weapon voices active. Its 24.789-second listener capture peaks at 0.94640 with zero clipped samples. All five owner-accepted report WAVs remain byte-identical; all 43 foley recordings load and sixteen footfall clips play. `first-person-expedition-mechanics-gun-demo.mp3` remains an earlier six-second native listener excerpt. Waveform matching confirms thunder in that earlier take (`thunder-audibility-mechanics-analysis.json`); source lead-in and travel delay explain its distant roll.
- `optic-expedition-clear-view.json` passes live/moved-world lens pixels, 4.05657× apparent magnification, unchanged 65-degree peripheral view, one reused render target and disposal. Finite/infinite reserve, empty-magazine blocking, state restoration and 50 changed visible-tracer pixels pass. Imported handedness keeps the optic adapter left and charging/ejection hardware right; physical lens dimensions remain unchanged.
- `acoustics-expedition-geometry.json` passes distance onset, obstruction/recovery, cancellation, registry bounds and cleanup. Additional real wall reflections travel 79.479/169.534 m and are heard at 276/547 ms; a return-path screen reduces measured reflection RMS from 0.003741 to 0.001027. Empty space produces no local return. Queue/scheduled origin shifts and cycling pause/holster cancellation pass. Work peaks at nine rays/frame, fifteen total outward probes in the fixture, and registry size returns from 26 to 26. See [ACOUSTICS.md](ACOUSTICS.md) for source-probe methodology, listener evidence and sparse outdoor-reflection limits.
- The #19 `smoke-expedition-shoulder.json` passes production interaction priority, modal/pause blocking, dynamic carry/drop/throw, rifle/reload, dive/ascent, breath recovery and global restoration with the embodied eye. Hold target error is 1.483 mm, surface clearance 0.473 m and throw speed 8.123 m/s. Fifty flat-stone samples have zero drift/speed/spin; the same stone moves 1.422 m down a 42-degree slope and wakes from an actual projectile. Original friction .7/.55 is retained with corrected patch friction. This run precedes the final close-plane/obstruction correction; final ballistics, survival and traversal checks cover the changed contracts.
- `surfaces-expedition-contact.json` independently checks 5,304 imported basal vertices on 120 trees (48 young/72 mature) in preserved and frontier shore terrain. No sample floats or lacks native terrain contact; maximum burial is 0.4158 m. Seven log and 36 bark checks have zero misses and maximum mesh/collider difference 0.0435 mm. The actual controller lands on the visible log end, jumps and lands again, then restores its global position. Native shelf/grove images show softer low banks, shore glades and rooted dense cover; the separate source-LOD audit checks imported near/far bases.
- `ballistics-expedition-clear-view.json` passes delayed/swept flight, a 3 mm nearest obstacle protecting a rear target, material/water/muzzle contacts, handling cancellation, the bounded 64-projectile pool and rebasing. Its 60 m witness takes 0.25346 seconds with 0.3123 m drop and 61.52 damage; the shared-weather witness drifts 0.3409 m from calm flight. Retained energy drives prop impulse and debris/mark scale. Actual water/bark captures are retained. Gravity is 9.81 m/s²; muzzle speed, linear drag and damage remain game-tuned. Earth rotation, ammunition-specific drag curves, spin drift, penetration, ricochet and real-world scope calibration remain unimplemented requests.
- `impacts-expedition-weather.json` passes four actual flesh contacts with exactly four sprays, skin attachment, ground/underwater blood visibility, collision ordering, pool limits and restoration under darker lighting. This is bounded game-effect evidence, not anatomical simulation.
- `survival-expedition-clear-view.json` passes real camp placement/clearance, doorway/roof collision, shelter heat/rain filtering, recorded fire, fish catch and conserved harvest, cooking/eating, fuel, pause, snapshots and origin shifting. Its 50.81-second run has zero managed errors and zero camp rebase error. Weather presentation and thermal exposure agree; `survival-camp.png` shows the actual camp. Current actions still use menu/progress handling; playable embodied fishing, cooking and ignition remain on the full plan.
- `ecology-expedition-clear-view.json` is **FAIL overall** because ravens could not complete a tree-obstructed approach to remains within the existing observation window. The failed route and bounded repair are recorded in [FOREST-ECOSYSTEM.md](FOREST-ECOSYSTEM.md); earlier #19 `ecology-expedition-shoulder.json` passed on a different route. The #21 habitat, other species, physical remains, tree fall and bounded movement subchecks pass. Both look-down foot passes also pass: the new rifle stance has 333 standing/walking sole samples, zero violations, 2.70–7.43 mm ground clearance and at most 0.00114 mm leg-reach excess. This is local avoidance, not arbitrary-route pathfinding or persistent individual ecology.
- `progress-expedition-geography.json` passes full snapshots, prior-good backup recovery, magazine/resource ledger, captured input, sensitivity, saved alertness and conserved scope transfer. It checks legacy saves with distant discovered ground/camps, frozen migration boundaries, profile roundtrip and rejection of an incompatible active profile before movement. Measured yaw is 19.56006 degrees against 19.56 requested; the bounded chart automatically fits 144 discovered cells across seven regions in a 1,805 m viewport.
- `ordinary-clear-view.json` passes the final #21 ordinary saved launch/relaunch: every field except save time is identical, the generation-two profile is preserved, and maximum numeric drift is zero. The actual detached scope, inventory, magazine, position, condition and discovery remain intact. Checksum-verified before/after files and the pre-playtest backup are retained. Earlier geography-upgrade and underwater/body preset checks also pass with their own provenance. Inspection sessions never read or overwrite actual expedition progress.
- `soak-expedition-clear-view.json` passes 300.007 seconds on #21: 981.31 m of production movement, 24.63 seconds underwater, 42 shots, six lightning/thunder pairs, 13 tile transitions and two origin shifts. One explicit diagnostic teleport is excluded from travel. Position/pause/weapon restore exactly; health and breath finish full. Average rendering is 87.84 FPS, p95 frame time 11.12 ms and worst frame about 442 ms, so streaming hitches remain. Peak residency is 63 tiles, Unity allocations 631 MB and managed allocations 87.5 MB; these are not total process memory or VRAM. Zero managed errors are recorded. The earlier #16 300-second report remains archived separately.

The companion, persistent individual wildlife/dens/offspring, continuous day/night, playable fishing/cooking/ignition and optional real-world clock/weather remain follow-on work in [FOREST-PLAN.md](FOREST-PLAN.md). Distant wildlife still recycles locally; habitat harvest claims prevent duplicate yields but are not animal identity. Dense-tree raven approaches, close garment/sleeve composition, finer character/animal art, repetitive vegetation and occasional streaming hitches remain prototype limitations. The complete backlog and measured defects are preserved for the next session.

Version 0.4.0 was verified locally on 13 September 2026 with Unity 6000.3.23f1, Direct3D 11 and an RTX 4070 SUPER at 1600×900:

- All 35 engine-independent tests passed. The native build includes 53 C# sources. The final art/audio audit passed 180 distinct production outputs across 13 manifests: 168 SHA-256 checks, 129 declared byte-length checks and 12 size-only procedural model checks. Required CC BY credits accompany the executable; a missing attribution file fails the build.
- `first-person-detail-final.json` passed the production-controller walk, run, crouch, aim, fire, reload, jump/landing and resume-click checks. Measured contact cadence was 2.199 / 3.164 / 1.748 contacts per second with zero shared-phase error. All 43 foley recordings loaded; the traversal exercised 16 distinct clips. The actual 24.36-second listener mix peaked at 0.424 with RMS 0.030 and zero clipped samples. Holding aim through reload dezoomed to 63.95 degrees with sight blend below 0.001, then recovered; sprint/aim priority and recovery passed separately.
- `smoke-detail-final.json` passed landing, stick contact, holding/throwing, rifle damage/ammunition/reload, dive/ascent input and breath recovery. The thrown prop reached 9.29 m/s. Dynamic-body rebasing retained velocity exactly with 0.097 mm position error; player absolute position restored exactly. Peak terrain residency was 65 of 81 permitted tiles.
- `ballistics-detail-final.json` passed delayed flight, the 3 mm collider, protected rear target, wood/stone/water responses, muzzle obstruction, intermittent tracers and saturation of the 64-projectile pool. The 60 m flight remained 0.2535 seconds with 0.3821 m drop. All 11 recorded weapon clips loaded. Carry/holster cancellation, silent cancelled handling and pause/resume timing passed.
- `impacts-detail-verified.json` passed four real flesh contacts with four sprays, corpse hits, droplets reaching surfaces, receiver retirement and origin continuity. All 160 droplet slots were exercised; stains peaked at their 72-slot bound. Independent baked-skin comparison measured 1.603 mm wound error while the sampled wound moved 12.8 cm. Native on/off comparisons found 2,431 new red wound pixels, 1,550 soil pixels and 7,331 plume pixels outside the excluded fish bounds. Both same-sweep collision-order witnesses passed: a box 3 cm above water receives the hit first, while water intercepts before a box 3 cm below it. Seven image files were verified and no managed errors were recorded.
- `ecology-detail-final.json` passed 18,624 fish habitat, 2,563 deer ground and 7,160 planted-hoof samples with zero violations. Hoof clearance stayed between -3.41 and +3.12 cm. Deer remains used 10 dynamic segments and nine joints and settled to zero measured speed. The tree fell 76.24 degrees and ended approximately 2.75 m lower at its centre of mass.
- `soak-detail-final.json` passed 300.00 seconds on the final native build: 1,033.99 m travelled through the production controller, 24.43 seconds underwater, 42 shots, six lightning/thunder events, 14 tile transitions and two origin shifts. One deliberate diagnostic teleport is counted separately from walked distance. Health/breath ended full and position, pause and weapon selection restored exactly. Average rendering was 88.51 FPS, the 95th-percentile frame took 11.83 ms and the worst frame took 174.33 ms; occasional streaming hitches remain. Peak residency was 64 tiles, peak Unity allocations 371 MB and managed allocations 141 MB, with zero recorded errors or GPU device loss. These allocation counters are not total process memory or VRAM, and this single-machine run is not a universal stability guarantee.

Native captures exposed and corrected an intersecting wrist cuff, mirrored imported arm labels, an off-screen magazine exchange, invisible blood pigment, a specular underwater rectangle and mismatched reload zoom. The final hands use continuous adapted anatomy, articulated fingers, fitted stitched cuffs and photographed leather/cotton. The torso/boots and raven remain prototypes, and the broad riverbanks and repeated tree forms still limit realism. Blood is textured surface injury with droplets and soft underwater billboards; it does not expose anatomical tissue or dismember limbs. Stains and wounds expire or retire with distant/unloaded receivers; the surface masks can repeat at close range. Water contacts use the shared flat simulation waterline rather than individual rendered wave crests. The close torch-lit image checks prove visible rendering at their sampled views, not photorealism at every distance or a fluid simulation.

Version 0.3.0 was verified locally on 13 September 2026 with Unity 6000.3.23f1, Direct3D 11 and an RTX 4070 SUPER at 1600×900:

- All 35 engine-independent tests passed, all 46 C# sources compiled against the installed engine assemblies, and the Windows release built successfully. The source audit verified 134 hashed outputs and the sizes of 12 environment models against their manifests.
- `smoke-storm-release.json` passed landing, stick contact, holding/throwing, rifle damage/ammunition/reload, dive/ascent input, breath recovery and origin restoration. The thrown prop reached 9.29 m/s; the rebased dynamic body preserved velocity exactly with 0.088 mm position error. Peak residency was 65 tiles against the 81-tile limit.
- `ballistics-storm-release.json` passed the actual swept-flight, impact and weapon-transition gates. A 60 m shot took 0.2535 s and dropped 0.3821 m, struck a 3 mm collider and protected geometry behind it. Wood, stone, water, muzzle obstruction, short intermittent tracers and 64-projectile saturation passed. Nine recorded clips imported; the exercised shot and reload voices produced nonzero, unclipped decoded output. Carrying/holstering cancelled reloads without delayed cues; paused handling resumed with the four expected cues.
- `ecology-storm-release.json` passed 18,600 fish habitat samples and 2,559 living-deer ground samples with zero violations. All 7,166 planted-hoof samples passed, with measured clearance between −2.68 and +2.60 cm. The deer remains had 10 physical segments and 9 joints, travelled at most 0.826 m and settled completely. The tree fell 76.24 degrees with a 2.75 m final centre-of-mass drop and 1.73 mm maximum root-anchor drift.
- Actual native captures verify the adapted rifle (`rifle-storm-final.png`), grounded deer (`deer-storm-final.png`), skinned river fish (`fish-storm-skinned.png`), raven fold (`raven-storm-folded.png`), litter (`grove-storm-litter-final.png`) and near-ground flashlight (`body-storm-flashlight-final.png`). HDRP rendering layers separate the flashlight from the first-person body while retaining body shadows from world lights. Six environmental recordings loaded, and measured output was nonzero and unclipped.
- `soak-storm-release.json` passed 300.00 seconds: 1,034.16 m travelled through the production movement controller, 24.45 seconds underwater, 42 rifle shots, six lightning/thunder events, 14 chunk transitions and two origin shifts. The separate diagnostic teleport is excluded from travelled distance. Health and breath finished full; position, pause and weapon selection restored exactly. Average rendering was 89.05 FPS, with an 11.16 ms 95th-percentile frame and a 172.50 ms worst frame; occasional streaming hitches remain. Peak residency was 64 tiles, with zero recorded errors or GPU device loss. Peak Unity allocations were 366 MB and managed allocations 141 MB; these counters are not total process memory or VRAM.

Validation caught and corrected deer spawn fall-through below terrain, unreachable hoof landing targets, reload cancellation/paused audio and flashlight self-illumination. Earlier failed reports and native captures remain under `artifacts/forest`; the contact thresholds were not relaxed to make the final ecology report pass.

Version 0.2.0 was previously verified on the same local configuration:

- All 21 engine-independent tests passed and the native Windows release built successfully.
- `smoke-dusk-final.json` passed landing, stick contact, dynamic holding/throwing, rifle damage/ammunition/reload, water-surface impacts, dive/ascent input, oxygen recovery and coordinate restoration. A dynamic child body preserved its velocity exactly during rebasing, with 0.088 mm position error. Peak residency was 65 tiles, below the 81-tile bound.
- `ecology-dusk-release.json` passed all population, habitat, escape and physical remains checks. Across 18,672 fish samples there were no habitat violations. The tested generated tree fell 78.1 degrees, its centre of mass ended 2.43 m lower, its maximum root-anchor drift was 1.5 cm, and it settled against the native terrain with zero final angular velocity.
- `soak-dusk-final.json` passed 120 seconds of production-controller traversal: 431.65 m walked, 10.01 seconds underwater, six chunk transitions, two origin shifts and exact position/pause restoration. Its deliberate long teleport is excluded from the walking distance. Average rendering was 88.92 FPS; the 95th-percentile frame took 11.12 ms. One worst frame took approximately 162.5 ms, so streaming can still hitch. Peak residency was 63 tiles; no managed errors or GPU device loss were recorded. Peak Unity allocations were 304 MB and managed allocations 108 MB; these counters are not total process memory or VRAM.
- Actual renderer captures in `artifacts/forest/screenshots` verify the rifle pose (`rifle-balanced.png`), stick grip (`shore-release.png`), clothed body (`body-materials.png`) and submerged view (`underwater-materials.png`).

These are local measurements of this route and hardware, not a guarantee of crash-free long sessions or performance elsewhere. CI runs the engine-independent tests; native GPU checks remain local.

This is an exploratory forest survival slice with interaction, wildlife, local continuity and free roaming. It does not include quests, multiplayer or a claim of photogrammetric accuracy for the entire world. The art combines authored Blender models, adapted CC0 meshes and photographed environment surfaces; their origins are documented separately. Wildlife, hands, animation and fire still have visible prototype limitations. Distant understory thins at its draw limits, leaving some broad banks visibly sparse. Fishing currently uses a timed bank interaction without an animated rod/line. Wood gathering consumes finite spatial patches; it does not pick up every individual ground twig. Stress and temperature are game-tuned representations, not clinical physiology. Large forests repeat their authored forms.

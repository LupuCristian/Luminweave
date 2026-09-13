# Forest Expedition

A native first-person forest prototype in `src/ForestExpedition`, built with Unity 6000.3.23f1, HDRP 17.3.0 and C#. The existing Luminweave puzzle remains a separate application in this repository.

## Play and build

The Windows build is `artifacts/forest/build/ForestExpedition.exe`. The launcher opens it directly:

```powershell
./tools/forest/play.ps1
```

Press Enter to start. WASD moves, mouse looks, Shift runs, Space jumps/ascends in water, Ctrl crouches/dives, F toggles the flashlight, and Escape releases the cursor and pauses player input. The landscape continues streaming while the menu is open.

Use 1 for the stick and 2 for the rifle. Left mouse strikes/fires or throws a carried object; right mouse inspects the stick or aims the rifle. R reloads. E picks up/drops nearby loose branches and stones. Health, stamina and breath reflect real movement, injury and immersion. Sprint exhaustion requires recovery; submerged breathing reserves last 35 seconds before drowning damage. After death, the HUD offers respawn at the last safe dry ground.

The current slice has a cold overcast storm, wet ground and bark, gust-driven vegetation, photographed leaf litter, floating wood, sinking stones, wildlife and an articulated clothed first-person body. Recorded rain, wind, river, thunder, footfalls, clothing and weapon sounds supply the soundscape. The local population is bounded at 24 river fish, 7 ravens and 4 deer. Sight and hearing build suspicion before flight; deer browse, drink and recover, while ravens perch, take off, glide and land. Wildlife has health and physical remains. Trees take damage and retire their standing render instances when they become physical falling trunks. These are scoped gameplay simulations; they are not full biological or fluid simulations of every object.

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

`-View shore`, `grove`, `wildlife`, `rifle`, `body` and `underwater` select inspection positions. Capture-only `deer`, `raven` and `trout` views inspect a living actor in its habitat and temporarily hold wildlife movement; they do not spawn display animals. `-CaptureUi` includes the welcome overlay. `-Exposure`, `-MistDistance`, `-WaterWind`, `-FieldOfView`, `-Rain` and the sun angles adjust the render without rebuilding. `-Clouds:$false` selects clear sky. The default is Direct3D 11; `-GraphicsApi d3d12` remains an opt-in diagnostic alternative.

`-EquipmentFill` adjusts the bounded soft bounce on the player's hands and held equipment, independently of world lighting. The near point light uses an explicit candela unit, a broad specular response for metal, no shadows or volumetrics, and only the first-person rendering layer. This is an authored readability adjustment under the dark canopy, not a simulated indirect-light transport solution.

## Architecture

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
- `ForestAtmosphere` owns HDRP lighting, the photographed overcast sky, volumetric fog, camera treatment and native water. The calibrated HDR cubemap supplies ambient illumination and reflections; native sky distortion moves the photographed clouds. `-SkyLux` adjusts its intensity without rebuilding.
- `ForestWeather` owns bounded rainfall, rain rings, immersion treatment, breath bubbles and audio filtering. Native HDRP underwater extinction supplies the optical depth effect.
- `ExplorerVitals` is an engine-independent survival state. `ExplorerBody`, `ExplorerGrabber` and `RifleWeapon` separate body posing, dynamic object constraints and weapon behavior from locomotion.
- `BallisticMotion` supplies engine-independent flight integration. `BallisticProjectileSystem` owns 64 swept projectiles with travel time, gravity and drag; `BallisticImpactEffects` owns bounded contact marks, debris, rings and spatial voices. Marks follow moving struck objects and retire when their owner unloads. Every fourth shot uses a short tracer after the initial flight interval. These are fictional game parameters; penetration and ricochet are not simulated.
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

`tools/forest/build_wildlife.py` authors the articulated raven and original clothed explorer. `build_explorer.py` reuses its torso, trousers and boots, adding adapted CC0 anatomical arms and photographed materials. The river fish uses a CC0 Microsoft Barramundi model adapted by `build_fish.py`. The production deer uses a continuous skinned CC0 source adapted by `build_deer.py`; the rifle uses Lamoot's CC0 exterior mesh, fitted sockets and photographed wood through `build_rifle.py`. Their source documents and separate manifests record authorship, hashes, skin/material contracts and reproduction commands under `Assets/Art`. Normal and roughness maps remain linear data; albedo is sRGB. No existing user character model was found in the repository, so the visible body is the assembled explorer.

Texture maps are capped at 2K for this first native slice. High-detail trees are used nearby; lighter trees keep the distant forest populated. The native renderer supplies physically based sunlight, shadows, sky reflections, water refraction, ambient occlusion and mist.

Terrain layers use seamless ground scans. The boulder texture is a model UV atlas and is intentionally used only on the rock meshes. For rebuilding source assets, install the pinned Python dependency with `python -m pip install -r tools/forest/requirements.txt` and use the Blender command recorded in the art source document.

## Verification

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

This is an exploratory forest slice with interaction, wildlife and free roaming. It does not yet include quests, multiplayer, a survival economy or a claim of photogrammetric accuracy for the entire world. The art combines authored Blender models, adapted CC0 deer/fish/rifle meshes and photographed environment surfaces; their origins are documented separately. The body, ravens, fish and animation still have visible prototype limitations. Distant understory thins at its draw limits, leaving some broad banks visibly sparse; this iteration does not claim photorealistic forest density.

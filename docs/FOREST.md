# Forest Expedition

A native first-person forest prototype in `src/ForestExpedition`, built with Unity 6000.3.23f1, HDRP 17.3.0 and C#. The existing Luminweave puzzle remains a separate application in this repository.

## Play and build

The Windows build is `artifacts/forest/build/ForestExpedition.exe`. The launcher opens it directly:

```powershell
./tools/forest/play.ps1
```

Press Enter to start. WASD moves, mouse looks, Shift runs, Space jumps/ascends in water, Ctrl crouches/dives, F toggles the flashlight, and Escape releases the cursor and pauses player input. The landscape continues streaming while the menu is open.

Use 1 for the stick and 2 for the rifle. Left mouse strikes/fires or throws a carried object; right mouse inspects the stick or aims the rifle. R reloads. E picks up/drops nearby loose branches and stones. Health, stamina and breath reflect real movement, injury and immersion. Sprint exhaustion requires recovery; submerged breathing reserves last 35 seconds before drowning damage. After death, the HUD offers respawn at the last safe dry ground.

The current slice adds a rainy dusk, wet ground and bark, wind and contact response in vegetation, disturbed leaf litter, floating wood, sinking stones, wildlife and an articulated clothed first-person body. The local population is bounded at 24 trout, 7 ravens and 4 deer. Fish swim in the river channel, deer browse/flee, and ravens perch/fly/scatter. Wildlife has health and physical remains. Trees take damage and retire their standing render instances when they become physical falling trunks. These are scoped gameplay simulations; they are not full biological or fluid simulations of every object.

Rebuild with the installed Unity editor:

```powershell
./tools/forest/build.ps1
```

`-EditorPath` overrides the default editor location. Build scripts run the editor in the background, preserve the full log and check the build result. They do not install an editor, change system settings or publish anything.

To produce a capture from the running renderer:

```powershell
./tools/forest/play.ps1 -CapturePath ./artifacts/forest/screenshots/river.png -QuitAfterCapture
```

The game waits for terrain generation and rendering warmup, captures the actual frame, then writes a JSON timing sample beside the image. The sample reports its GPU and loaded content; it is not a cross-hardware performance guarantee.

`-View shore`, `grove`, `wildlife`, `rifle`, `body` and `underwater` select inspection positions. `-CaptureUi` includes the welcome overlay. `-Exposure`, `-MistDistance`, `-WaterWind`, `-FieldOfView`, `-Rain` and the sun angles adjust the render without rebuilding. `-Clouds:$false` selects clear sky. The default is Direct3D 11; `-GraphicsApi d3d12` remains an opt-in diagnostic alternative.

## Architecture

- `WorldSampler` is an engine-independent, deterministic height and distribution function. Global coordinates use double precision. Tile borders are sampled at the same world positions, including negative tile addresses.
- `ForestWorld` owns the lifetime of loaded tiles. It queues the nearest missing tiles first, retires distant terrain and rebases the local scene to keep rendering/physics near the origin. The global seed and coordinates remain unchanged.
- `TerrainChunk` owns its native terrain data and nearby colliders. It shares the asset library and batches vegetation by spatial tile, material and detail level.
- `VegetationBatch` renders instanced meshes with bounded visibility and a separate distant tree representation. Shared asset meshes are never duplicated per tree.
- `FirstPersonExplorer`, `WalkingStick` and `ExplorerHud` own movement, swimming, presentation and controls. The world supplies a surface callback; the player reports impacts through an event. Rocks and fallen logs reuse their imported meshes for static collision.
- `ForestAtmosphere` owns HDRP lighting, physical sky, volumetric fog, camera treatment and native water.
- `ForestWeather` owns bounded rainfall, rain rings, immersion treatment, breath bubbles and audio filtering. Native HDRP underwater extinction supplies the optical depth effect.
- `ExplorerVitals` is an engine-independent survival state. `ExplorerBody`, `ExplorerGrabber` and `RifleWeapon` separate body posing, dynamic object constraints and weapon behavior from locomotion.
- `WildlifePopulation` owns bounded actor lifetime; each actor owns habitat movement, animation and death. `LivingEntity` is the damage contract shared with trees. `LooseForestObjects` owns a bounded physical prop population; water displacement and current forces run in the physics loop.
- `LeafLitter` and `VegetationBatch` respond to footsteps/contact with a bounded local simulation and shared meshes.
- `ForestAmbience` and `WorldImpactEffects` own their reusable sound/effect resources and respond to player/world events.
- `ForestBootstrap` is the composition root. `ForestAssetPreparation` and `ForestBuild` prepare materials, a resource manifest and the startup scene in the editor.
- `ExpeditionCapture`, `ExplorerSmokeTest`, `EcologySmokeTest` and `ExpeditionSoakTest` are opt-in diagnostics. They measure the running renderer, physics, wildlife and sustained traversal without adding work to an ordinary gameplay session.

The procedural world continues as the player walks. Only a bounded neighborhood is resident, with a small hysteresis border to reduce repeated creation at tile boundaries. It is a generated landscape, not a downloaded map or a finite arena disguised by walls.

## Art pipeline

Blender 4.5.13 authors the conifers, detail meshes and walking stick. Photographed textures, rocks and understory assets come from CC0 sources. Asset origins, licensing, checksums, mesh counts and rebuild commands are recorded in `Assets/Art/SOURCES.md` and the accompanying manifests. HDRP normal maps, alpha-cutout foliage and packed roughness masks are prepared reproducibly in the editor.

`tools/forest/build_wildlife.py` authors the articulated trout, raven, deer, clothed explorer and fictional AK-style rifle, plus fourteen original PBR material sets. `Assets/Art/WILDLIFE-SOURCES.md` records mesh counts, dimensions, material slots and reproduction commands; `wildlife-manifest.json` records all 47 generated asset hashes. Albedo maps encode linear reflectance as sRGB; normal and roughness maps remain linear data. No existing user character model was found in the repository, so the visible body is this newly authored explorer.

Texture maps are capped at 2K for this first native slice. High-detail trees are used nearby; lighter trees keep the distant forest populated. The native renderer supplies physically based sunlight, shadows, sky reflections, water refraction, ambient occlusion and mist.

Terrain layers use seamless ground scans. The boulder texture is a model UV atlas and is intentionally used only on the rock meshes. For rebuilding source assets, install the pinned Python dependency with `python -m pip install -r tools/forest/requirements.txt` and use the Blender command recorded in the art source document.

## Verification

```powershell
dotnet test tests/ForestExpedition.Tests/ForestExpedition.Tests.csproj --configuration Release
```

The 21 engine-independent tests cover exact tile-edge agreement, negative coordinate addressing, reproducible revisits, river/bank heights, valid normalized terrain values, oxygen depletion/recovery, drowning, exhaustion, fall damage and death/respawn state. These tests run without the editor or a GPU. Native build logs and actual gameplay captures are separate integration evidence under `artifacts/forest`.

Run the opt-in native physics check separately from captures:

```powershell
./tools/forest/play.ps1 -SmokeReport ./artifacts/forest/smoke.json -QuitAfterSmokeTest
```

This opens a real player and checks landing on generated terrain, a stick strike against a collider, deep-water buoyancy, and coordinate rebasing with bounded terrain residency. The report records measured positions and individual pass/fail results. Keep the game focused while it runs; the test reports a failure if player input pauses after losing focus.

The extended smoke check also measures dynamic holding/throwing, rifle damage/ammunition/reload, and actual descent/ascent input with breath depletion/recovery. A separate sustained diagnostic uses the production movement controller:

```powershell
./tools/forest/play.ps1 -SoakReport ./artifacts/forest/soak.json -SoakSeconds 120 -QuitAfterSoak
```

This records actual walking, streaming, immersion, render timing and memory for two minutes. Its one deliberate long-distance teleport is counted separately from walked distance. A checkpoint is written every ten seconds so a native crash leaves evidence. The script checks restoration of the original absolute position and pause state. It does not prove crash-free operation on all hardware or all paths.

Test actual wildlife and tree physics separately:

```powershell
./tools/forest/play.ps1 -EcologyReport ./artifacts/forest/ecology.json -QuitAfterEcology
```

This deliberately startles and damages actors in its temporary gameplay session. It measures fish habitat clearances, deer/raven escape motion, a deer body's collision/gravity response and a generated tree's physical fall. Both near and far standing tree instances must retire together. Falling trunks pivot on a root joint; the anchor and body move together during origin rebasing. The report retains collision contacts and requires the tree's final centre of mass to fall, with less than five centimetres of root-anchor drift. Rock placement reserves clearance around tree roots in the same tile so a generated boulder cannot trap the trunk at its base.

Before a native build, `./tools/forest/check-scripts.ps1` checks all C# sources against the installed Unity/HDRP assemblies. The native build remains authoritative for module availability and shader/resource inclusion.

The previous release did crash after its short capture passed: the preserved player log reports DXGI_ERROR_DEVICE_REMOVED with DXGI_ERROR_DEVICE_HUNG on Direct3D 12 and explicitly does not identify an out-of-memory condition. That establishes a GPU device hang, not whether the underlying cause was the driver, engine or scene workload. Direct3D 11 is the default mitigation and sustained traversal is now part of local validation. Prior player logs are archived before every launch.

Version 0.2.0 was verified locally on 13 September 2026 with Unity 6000.3.23f1, Direct3D 11 and an RTX 4070 SUPER at 1600×900:

- All 21 engine-independent tests passed and the native Windows release built successfully.
- `smoke-dusk-final.json` passed landing, stick contact, dynamic holding/throwing, rifle damage/ammunition/reload, water-surface impacts, dive/ascent input, oxygen recovery and coordinate restoration. A dynamic child body preserved its velocity exactly during rebasing, with 0.088 mm position error. Peak residency was 65 tiles, below the 81-tile bound.
- `ecology-dusk-release.json` passed all population, habitat, escape and physical remains checks. Across 18,672 fish samples there were no habitat violations. The tested generated tree fell 78.1 degrees, its centre of mass ended 2.43 m lower, its maximum root-anchor drift was 1.5 cm, and it settled against the native terrain with zero final angular velocity.
- `soak-dusk-final.json` passed 120 seconds of production-controller traversal: 431.65 m walked, 10.01 seconds underwater, six chunk transitions, two origin shifts and exact position/pause restoration. Its deliberate long teleport is excluded from the walking distance. Average rendering was 88.92 FPS; the 95th-percentile frame took 11.12 ms. One worst frame took approximately 162.5 ms, so streaming can still hitch. Peak residency was 63 tiles; no managed errors or GPU device loss were recorded. Peak Unity allocations were 304 MB and managed allocations 108 MB; these counters are not total process memory or VRAM.
- Actual renderer captures in `artifacts/forest/screenshots` verify the rifle pose (`rifle-balanced.png`), stick grip (`shore-release.png`), clothed body (`body-materials.png`) and submerged view (`underwater-materials.png`).

These are local measurements of this route and hardware, not a guarantee of crash-free long sessions or performance elsewhere. CI runs the engine-independent tests; native GPU checks remain local.

This is an exploratory forest slice with interaction, wildlife and free roaming. It does not yet include quests, multiplayer, a survival economy or a claim of photogrammetric accuracy for the entire world. New animal/body/rifle geometry is authored in Blender; photographed environment sources and original generated PBR surfaces are documented separately in the art source files.

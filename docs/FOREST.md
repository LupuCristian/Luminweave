# Forest Expedition

A native first-person forest prototype in `src/ForestExpedition`, built with Unity 6000.3.23f1, HDRP 17.3.0 and C#. The existing Luminweave puzzle remains a separate application in this repository.

## Play and build

The Windows build is `artifacts/forest/build/ForestExpedition.exe`. The launcher opens it directly:

```powershell
./tools/forest/play.ps1
```

Press Enter to start. WASD moves, mouse looks, Shift runs, Space jumps, Ctrl crouches, F toggles the flashlight, left mouse taps with the stick, right mouse inspects it, and Escape releases the cursor and pauses player input. The landscape continues streaming while the menu is open.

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

`-View shore` and `-View grove` select additional inspection positions. `-CaptureUi` includes the welcome overlay. `-Exposure`, `-MistDistance`, `-WaterWind`, `-FieldOfView` and the sun angles adjust the render for visual comparisons without rebuilding. `-Clouds:$false` selects clear sky.

## Architecture

- `WorldSampler` is an engine-independent, deterministic height and distribution function. Global coordinates use double precision. Tile borders are sampled at the same world positions, including negative tile addresses.
- `ForestWorld` owns the lifetime of loaded tiles. It queues the nearest missing tiles first, retires distant terrain and rebases the local scene to keep rendering/physics near the origin. The global seed and coordinates remain unchanged.
- `TerrainChunk` owns its native terrain data and nearby colliders. It shares the asset library and batches vegetation by spatial tile, material and detail level.
- `VegetationBatch` renders instanced meshes with bounded visibility and a separate distant tree representation. Shared asset meshes are never duplicated per tree.
- `FirstPersonExplorer`, `WalkingStick` and `ExplorerHud` own movement, swimming, presentation and controls. The world supplies a surface callback; the player reports impacts through an event. Rocks and fallen logs reuse their imported meshes for static collision.
- `ForestAtmosphere` owns HDRP lighting, physical sky, volumetric fog, camera treatment and native water.
- `ForestAmbience` and `WorldImpactEffects` own their reusable sound/effect resources and respond to player/world events.
- `ForestBootstrap` is the composition root. `ForestAssetPreparation` and `ForestBuild` prepare materials, a resource manifest and the startup scene in the editor.
- `ExpeditionCapture` and `ExplorerSmokeTest` are opt-in diagnostics. They measure the running renderer and physics without adding work to an ordinary gameplay session.

The procedural world continues as the player walks. Only a bounded neighborhood is resident, with a small hysteresis border to reduce repeated creation at tile boundaries. It is a generated landscape, not a downloaded map or a finite arena disguised by walls.

## Art pipeline

Blender 4.5.13 authors the conifers, detail meshes and walking stick. Photographed textures, rocks and understory assets come from CC0 sources. Asset origins, licensing, checksums, mesh counts and rebuild commands are recorded in `Assets/Art/SOURCES.md` and the accompanying manifests. HDRP normal maps, alpha-cutout foliage and packed roughness masks are prepared reproducibly in the editor.

Texture maps are capped at 2K for this first native slice. High-detail trees are used nearby; lighter trees keep the distant forest populated. The native renderer supplies physically based sunlight, shadows, sky reflections, water refraction, ambient occlusion and mist.

Terrain layers use seamless ground scans. The boulder texture is a model UV atlas and is intentionally used only on the rock meshes. For rebuilding source assets, install the pinned Python dependency with `python -m pip install -r tools/forest/requirements.txt` and use the Blender command recorded in the art source document.

## Verification

```powershell
dotnet test tests/ForestExpedition.Tests/ForestExpedition.Tests.csproj --configuration Release
```

The world tests cover exact tile-edge agreement, negative coordinate addressing, reproducible revisits, river/bank heights and valid normalized terrain values. These tests run without the editor or a GPU. Native build logs and actual gameplay captures are separate integration evidence under `artifacts/forest`.

Run the opt-in native physics check separately from captures:

```powershell
./tools/forest/play.ps1 -SmokeReport ./artifacts/forest/smoke.json -QuitAfterSmokeTest
```

This opens a real player and checks landing on generated terrain, a stick strike against a collider, deep-water buoyancy, and coordinate rebasing with bounded terrain residency. The report records measured positions and individual pass/fail results. Keep the game focused while it runs; the test reports a failure if player input pauses after losing focus.

The Windows release was verified locally on 13 September 2026: all 12 world tests passed; the native smoke report passed landing, contact, swimming, rebasing and absolute-position restoration. The release shore capture measured 90 FPS over 120 frames at 1600×900 on an RTX 4070 SUPER, with 49 tiles and 4,264 trees loaded. Streaming peaked at 59 resident tiles during the teleport test, below the 81-tile bound. This is a short local timing sample, not a sustained traversal benchmark. CI also runs the engine-independent world tests; native GPU checks remain local.

This is an exploratory forest slice with interaction and free roaming. It does not yet include enemies, quests, multiplayer, a survival economy or a claim of photogrammetric accuracy for the entire world.

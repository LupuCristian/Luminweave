# Forest Expedition art sources

The downloaded textures and scanned meshes below are [Poly Haven CC0 assets](https://polyhaven.com/license) and [ambientCG CC0 assets](https://docs.ambientcg.com/license/). CC0 permits modification, commercial use and redistribution. No account or paid asset service is required.

| Source | Used for | Local output |
| --- | --- | --- |
| [Forest Ground 01](https://polyhaven.com/a/forrest_ground_01) | Photographed leaf litter, soil, normal and roughness | `Textures/forest_floor_*` |
| [Forest Leaves 04](https://polyhaven.com/a/forest_leaves_04) | Rob Tuytel's photographed brown leaf litter, soil and twigs, 1.5-metre coverage | `Textures/forest_litter_*` |
| [Gravel Ground 01](https://polyhaven.com/a/gravel_ground_01) | Tileable photographed gravel and sandy shore soil, 3-metre source coverage | `Textures/shore_*` |
| [Bark Brown 02](https://polyhaven.com/a/bark_brown_02) | Tree, branch, stick and fallen-log surfaces | `Textures/bark_*` |
| [Pine Tree 01](https://polyhaven.com/a/pine_tree_01) | Photographed twig color, alpha, normal and roughness atlas only | `Textures/pine_needles_*` |
| [Rock Moss Set 01](https://polyhaven.com/a/rock_moss_set_01) | Two scanned mossy rocks, simplified to 6,499 triangles each | `Models/rock_a.fbx`, `Models/rock_b.fbx`, `Textures/rock_*` |
| [Fern 02](https://polyhaven.com/a/fern_02) | Scanned fern geometry and its texture atlas | `Models/fern.fbx`, `Textures/fern_*` |
| [Grass Medium 02](https://polyhaven.com/a/grass_medium_02) | Scanned grass geometry and its texture atlas | `Models/grass_clump.fbx`, `Textures/grass_*` |
| [Bark004](https://ambientcg.com/a/Bark004) | Photographed pale broadleaf bark | `Textures/birch_bark_*` |
| [LeafSet024](https://ambientcg.com/a/LeafSet024) | Nine photographed broadleaf variants and opacity | `Textures/birch_leaves_*` |

`source-manifest.json` locks exact source URLs, byte counts, MD5 and SHA-256 values. It also records extracted archive members and the input paths and checksums of derived RGBA textures. The selected source downloads total 95,896,117 bytes, including duplicate files needed to import the original glTF materials. The large Pine Tree 01 source mesh is not downloaded or shipped.

## Authored geometry

`pine_a.fbx` and `pine_b.fbx` are deterministic, connected branch meshes with crossed needle cards. They use the photographed twig region of the atlas, excluding pinecones and texture padding. The storm iteration adds leaning trunks, flared bases, connected roots, dead lower branches and irregular secondary shoots. They contain 28,827 and 31,032 triangles and are approximately 12.8 and 15.4 metres tall. Each has two mesh parts named `Bark` and `Needles`.

The corresponding `_lod.fbx` files contain 7,729 and 8,296 triangles. Near and distant generation consume the same random sequence, retaining matching branch centres while reducing geometry and foliage cards. They share the full tree's trunk height and origin; runtime distance selection is discrete, without a material cross-fade.

`stick.fbx` is a tapered, slightly curved wooden branch with a broken twig stub. `fallen_log.fbx` is a grounded 4.75-metre pine trunk with broken branch stubs, an uneven silhouette and relief rings on its exposed ends. The latter has 3,292 triangles and separate `Bark` and `WoodEnd` mesh/material names. Its end geometry uses a plain rough wood material; it is not a scanned end-grain texture.

All authored geometry is built locally by `tools/forest/build_assets.py`. No image generation is used. `model-manifest.json` records dimensions, triangle counts and output names.

## Material and import contract

- FBX geometry uses metres, +Y up, a grounded origin and scale 1. Every file is imported again in Blender to verify dimensions within 1 mm, finite geometry and retained UVs.
- FBX textures are external. Unity should assign its own HDRP materials by the mesh/material names; texture paths inside FBX are not relied upon.
- Albedo textures use sRGB. Normal and roughness maps contain linear data. Normals use the OpenGL convention.
- Terrain layers use the tileable `forest_floor_*` and `shore_*` surface maps. The `rock_*` maps are UV atlases belonging to the scanned rock meshes; their padded regions are outside those meshes' UV islands and must not be repeated across terrain. Shore albedo was visually inspected as a complete ground surface without atlas islands or blank padding; its matching normal and roughness maps share that layout.
- `pine_needles_albedo.png`, `fern_albedo.png`, `grass_albedo.png` and `birch_leaves_albedo.png` contain photographed color in RGB and the matching opacity mask in A. This channel packing preserves the original color pixels. Use alpha clipping, double-sided rendering and alpha-coverage mipmap preservation for vegetation.
- The original `_rgb.jpg` and `_alpha.png` / `_alpha.jpg` files remain available for reproducible channel packing. They need not be referenced by the shipped scene.
- Tree albedo/normal/roughness textures and fern/ground/rock maps are 2K; grass maps are 1K. Pine cards intentionally use only the twig's portion of its 2K atlas.
- `SourceData~` and `Preview~` are build inputs and an actual Blender-rendered inspection image. Unity ignores folders ending in `~`; neither folder is a runtime asset dependency.

## Rebuild

From the PatternGame repository, with Python 3 and Pillow installed:

```powershell
python tools/forest/fetch_assets.py
& 'C:/Users/crist/source/tools/blender/4.5.13-windows-x64/blender.exe' --background --python tools/forest/build_assets.py -- --preview
```

The fetcher uses the committed source manifest by default and verifies size, MD5 and SHA-256 before reusing downloads. RGBA outputs are compared with the source channels by pixel content; unchanged textures retain their modification time. A fully cached rebuild makes no network requests. To intentionally discover upstream changes and update the lock, run `python tools/forest/fetch_assets.py --refresh-sources`, then review the manifest diff before rebuilding geometry. Each individual file is limited to 30 MB and the combined source set to 100 MB. Blender 4.5.13 LTS is installed at the path above; the fetcher was verified with Python 3.13.3 and Pillow 12.2.0. `--preview-only` renders the already-exported tree without rebuilding geometry.

## Broadleaf variation

The `birch.fbx` / `birch_lod.fbx` asset interface contains an alder-like riverside broadleaf tree with three irregular leaders and a wide, open crown. It is not a botanical reconstruction of a particular specimen. Its photographed light bark is [ambientCG Bark004](https://ambientcg.com/a/Bark004); the nine scanned leaf variants come from [ambientCG LeafSet024](https://ambientcg.com/a/LeafSet024). Both sources use CC0. The generic source scans are not represented as silver-birch-specific textures.

The near tree has 14,988 triangles and a 9.77-metre height. The distant tree has 1,764 triangles. Both contain `BirchBark` and `BirchLeaves` mesh/material parts. Six short terminal shoots branch out around each twig. The near crown uses 5,040 photographed individual leaves at 12–18 cm card lengths, with varied rolls and a slight twist; the far mesh samples the same shoot structure. This reduces oversized, flat leaf rows while preserving an open, asymmetrical crown. `birch_leaves_albedo.png` combines photographed RGB and alpha; the matching 2K normal and roughness maps retain the same atlas layout.

The build script supports `--stage-birch` to generate and validate this pair under `tools/forest/.cache/birch` without modifying live Unity assets during a build. The actual staged Blender preview is written beside the staged files.

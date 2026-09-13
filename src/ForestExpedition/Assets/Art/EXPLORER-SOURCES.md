# Explorer body and anatomical gloves

The explorer combines a continuous clothed MakeHuman body with the working
articulated glove mesh. Jacket, trousers, footwear, neck, head and eyes replace
the previous rigid primitive torso and legs. It is a generic character, not a
scan or likeness of the user. The footwear source depicts worn lace-up shoes;
it is not represented as a scanned hiking boot.

## CC0 anatomy and clothing

The [MakeHuman system asset pack](https://static.makehumancommunity.org/assets/assetpacks/makehuman_system_assets.html)
explicitly lists the selected assets as CC0. The clothing files also contain
the September 2020 CC0 release notice naming **Data Collection AB, Joel Palmius
and Jonas Hauquier**. The pipeline reads data assets only; it does not execute
MakeHuman application code or plugins.

The pipeline pins the base mesh, default skeleton and skin weights to commit
`a8bc2d54ff0ac92e78ff71431b1023eda42bf482` of the
[official MakeHuman repository](https://github.com/makehumancommunity/makehuman/tree/a8bc2d54ff0ac92e78ff71431b1023eda42bf482).
The selected system archive members are `male_casualsuit05`, `shoes02`,
`young_caucasian_male`, low-poly eyes and the brown eye texture.

The archive is
`https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip`,
SHA-256 `b542127a8e25547c7c29c19f2d1d2adb9a664c80396ecd694095dbc8028a0107`.
`explorer-manifest.json` records pinned base, rig and weight hashes and copied
material hashes. The builder verifies the archive before extracting only the
selected directories, rejecting absolute paths, parent traversal and oversized
members.

The original clothing OBJ was authored on a different body shape. The builder
reconstructs each garment vertex from its MakeClothes barycentric correspondence
and scaled offset against the pinned base, then transfers official skin weights.
It retargets complete anatomical limb segments into the existing FPS bind pose,
retaining source UVs, seams, pockets, folds and shoe shape. One subdivision
refines the silhouette. Knee and shoulder movement deforms the continuous
garment instead of separating rigid pieces.

The glove source is [fps arms (rigged only)](https://opengameart.org/content/fps-arms-rigged-only),
published by **para** under **CC0**, crediting the **MakeHuman team**. Its archive
is `https://opengameart.org/sites/default/files/fps%20arms.7z`, SHA-256
`31f6c7bd5caea8856c4aafca8461f38a3c8bfdd3d8f05c898e403b9475e54562`.
The rest-pose blend is checked against
`5c41f224f40525fa2f09c1168b3df638fc0b401ba5e59ae7fad6f88369fd6f82`.
Only mesh and armature data are appended, with scripts disabled and source
animation removed. The original glove surface continues 9.5 cm above the wrist
under the jacket and its hidden end is closed. Only that hidden extension tapers;
the anatomical wrist keeps its full width. Jacket cuff weights are interpolated
from the same continuous arm surface, with a smooth transition to the original
garment weights higher on the forearm. This removes residual torso influence
at the cuff and prevents the two source skins pulling apart during a raised-arm
pose. Finger topology, bind pivots, grip markers and limb lengths are retained.
The obsolete external cuff is omitted to avoid overlapping sleeve geometry.

## Materials

| Material | Texture prefix | Source and treatment |
| --- | --- | --- |
| ExplorerOutfit | explorer_outfit | MakeHuman clothing albedo, normal and AO, unchanged |
| ExplorerFootwear | explorer_footwear | MakeHuman shoes02 albedo, unchanged |
| ExplorerSkin | explorer_skin | MakeHuman young_caucasian_male diffuse, unchanged |
| ExplorerEyes | explorer_eyes | MakeHuman brown eye texture, unchanged |
| ExplorerLeather | explorer_leather | Poly Haven Brown Leather albedo, normal and roughness, unchanged |
| ExplorerFabric | explorer_fabric | Poly Haven Stretch Poplin; shared camp fabric and fallback sleeves |

[Brown Leather](https://polyhaven.com/a/brown_leather), by **Rob Tuytel**, and
[Stretch Poplin](https://polyhaven.com/a/stretch_poplin), photographed by
**colormass** and processed by **Rico Cilliers**, are CC0. Original 2K PNG hashes
are in the manifest. Glove UVs repeat grain at a scale appropriate to the small
surface; the leather material uses white tint.

Only albedo is sRGB. Normal, AO and roughness are linear data. The new clothing,
shoe, skin and eye sources do not provide measured roughness maps: their
constant shader roughness is an explicit approximation. The outfit normal uses
strength 0.65. Native Unity material import remains authoritative.

## Reproduce and verify

```text
blender --background --disable-autoexec --python tools/forest/build_explorer.py -- --stage --preview
blender --background --disable-autoexec --python tools/forest/build_explorer.py -- --preview
```

The first command writes `tools/forest/.cache/explorer/candidate`; the second
writes production art. `explorer_anatomy.py` is the focused source adaptation
helper. No other animal or equipment model is rebuilt. Ordinary
`build_wildlife.py` runs preserve the production explorer; the rigid fallback
requires `--procedural-explorer`.

The FBX is reimported and every bone, grip and sole marker must match within
one millimetre. All skin weights must sum to one, UVs and skin modifiers must
survive, and sampled sleeve normals must point outward. Imported finger and
knee bends must measurably deform their meshes. The manifest records measured
displacement, triangle counts, bounds and the FBX hash. Previews render the
reimported meshes on the CPU.

The current export contains 106,538 triangles, including 26,426 glove triangles,
at 1.704 metres height. The measured test deformation is 0.04185 m for the index
finger and 0.17877 m for knee-driven trousers. These are pipeline checks, not
claims about native animation quality.

## Runtime contract

The root is near the ground, +Y up and +Z forward in metres. Preserve bones
with `optimizeGameObjects=false`. Existing `UpperArm_L/R`, `Forearm_L/R`,
`Hand_L/R`, `Grip_L/R` and `<digit>_<side>_01/02/03` names remain unchanged.
The continuous body adds `Torso`, `Head`, `Thigh_L/R`, `Shin_L/R`, `Boot_L/R`
and `Sole_L/R`. Soles record the shoe bottom in the bind pose.

`ExplorerBody` resolves anatomical sides from imported positions, including
mirrored leg and sole names. It caches limb/digit references, uses the
controller's shared gait phase, rotates footwear to the sampled ground normal
and places the authored sole on that surface. Phase zero is contact; the first
half-cycle is stance and the second is swing. Landing, crouching and swimming
retain existing body response. Head and eye meshes cast shadows only in first
person; covered chest and abdomen use a separate visible skin so the coat does
not reveal a hollow torso. Looking down also smoothly retracts the torso and
hips by up to 0.18 m, keeping the coat outside the unchanged camera position.
Foot targets stay planted and arm/grip targets remain unchanged. The pose was
checked against CPU renders from the actual 0.16 m eye offset before native
validation. Both ground-aligned foot targets are sampled before the leg solve.
The shared pelvis lowering is then derived from actual hip-to-ankle horizontal
distance, terrain height and measured leg lengths. This replaces a fixed drop
that failed the native moving-reach check. Lowering responds immediately when
needed and recovers smoothly. `TryGetFootContact` exposes animated sole position
and stance state; `TryGetLegReach` exposes actual anatomical reach for diagnostics.

The native verified ecology run sampled 126 standing and 209 walking contacts
at the production 84-degree downward limit, with no violations across a 5.768 m
walk. Sole clearance was 2.45–8.85 mm and maximum excess over anatomical leg
reach was 0.000000536 m, within floating-point precision. The full wildlife and
tree-physics gates passed in the same run.

Rifle sockets and gameplay remain owned by the rifle runtime. The body follows
its support/grip poses and reload timeline. Finger segments remain cached, the
trigger finger responds to firing, and paused previews resolve the selected
grip immediately.

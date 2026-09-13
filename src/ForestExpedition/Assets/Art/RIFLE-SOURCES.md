# Rifle mesh and runtime contract

`Models/trail_rifle.fbx` adapts [Lamoot's High-poly AK-47](https://opengameart.org/content/high-poly-ak-47),
whose source page explicitly licenses the model under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/).
The reviewed static OBJ is 842,609 bytes. Its source and derived FBX SHA-256 hashes
are recorded in `rifle-manifest.json`. No external Blender file or script is loaded.

The delivered mesh contains **30,730 triangles in five meshes**. Its overall
bounds are approximately 0.076 m wide, 0.281 m high and 0.956 m long. The separate
`RifleMagazine`, `RifleBolt` and `RifleTrigger` meshes retain the existing animation
pivots. The rest is grouped by `RifleMetal` and `RifleWood`. Metal keeps the
project's original generated surface maps. Wood uses photographed
[Fine Grained Wood](https://polyhaven.com/a/fine_grained_wood) by Rob Tuytel,
released under Poly Haven CC0. Its original 1K PNG albedo, OpenGL normal and
roughness maps are unchanged; `rifle-material-manifest.json` records exact URLs,
sizes and SHA-256 hashes. The source covers 0.6 metres, which the material UV
projection preserves.

The source had no UVs, rig or normals. The build helper groups its 92 disconnected
components, fits the grip/handguard/muzzle positions to the existing viewmodel,
projects tileable materials in metre coordinates, recalculates outward normals,
marks hard contour edges and calculates weighted corner normals. Wooden grain
runs lengthwise along the stock and handguard. These are external game-prop
surfaces, without a functional internal mechanism.

The Unity contract is metres, +Y up and +Z forward. These exact existing markers
and moving pivots are checked after FBX export and reimport:

| Name | Unity root-space position (m) |
| --- | --- |
| `Grip_R`, `RifleGrip` | (0, -0.106, -0.139) |
| `Grip_L`, `RifleSupport` | (0, -0.035, 0.205) |
| `RifleMuzzle` | (0, 0.017, 0.559) |
| `RifleMagazine` pivot | (0, -0.035, 0.020) |
| `RifleBolt` pivot | (0, 0.020, 0.035) |
| `RifleTrigger` pivot | (0, -0.031, -0.071) |

The muzzle geometry ends at z=0.552 m, 7 mm behind the existing muzzle socket.
The stock ends at z=-0.404 m. Root/part scale, marker positions, dimensions,
UV presence, finite geometry and corner normals are validated after roundtrip.

Rebuild from the repository root:

```powershell
python tools/forest/fetch_rifle_materials.py
& 'C:/Users/crist/source/tools/blender/4.5.13-windows-x64/blender.exe' --background --disable-autoexec --threads 6 --python tools/forest/build_rifle.py -- --preview
```

The helper downloads only the pinned OBJ, with a 1 MiB limit. It keeps the original
under the ignored `tools/forest/.cache/rifle` directory. A derived OBJ removes
the source's reference to an unavailable preview MTL; source geometry remains
unchanged before the documented fitting step. Subsequent builds use the verified
cache. The wildlife generator does not overwrite this rifle by default.

`Preview~/trail_rifle_preview.png` and `Preview~/trail_rifle_first_person.png`
are Blender inspection renders of the exported FBX. Their roughness remap matches
the current HDRP material configuration. They are not Unity screenshots. Use
`--preview-only` to render the existing export without rewriting the FBX.

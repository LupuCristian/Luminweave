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
| `RifleBoltGrip` | (0.048, 0.032, 0.088) |
| `RifleEjection` | (0.029, 0.035, 0.060) |

The muzzle geometry ends at z=0.552 m, 7 mm behind the existing muzzle socket.
The stock ends at z=-0.404 m. Root/part scale, marker positions, dimensions,
UV presence, finite geometry and corner normals are validated after roundtrip.
The helper explicitly compensates the FBX importer's X handedness reflection;
the charging-handle mesh occupies Unity x=0.0094..0.0521 m on the right side.
Its grip socket is checked within 5 mm of the actual outer handle vertex centre.
The charging socket exports under the common root and is attached to the bolt
at runtime while preserving its imported pose. The ejection socket remains on
the receiver. The right hand releases the pistol grip to charge the handle after
the left hand returns from the magazine to the handguard. Shot cycling reaches
its rear stop 40 ms after the accepted shot, matching the recorded cycle attack.

The support hand uses an underhand cylinder grip at rifle-local
`(0, 0.005, 0.180)` metres. Its finger row follows the handguard's length;
individual finger profiles were fitted against the actual wooden surface and
trigger. Reload contact blends follow the magazine and right charging-handle
phases. Native distal-finger measurements verify the imported rig's handedness
and flexion axes. The same fingers retain their separate carrying and swimming
states, with no skin scaling or changes to authored limb lengths.

The stock is seated against an actual triangle of the skinned jacket near bind
`(0.140, 1.460, 0.091002)` metres. `SkinnedShoulderContact` caches three vertices,
their bind poses and bone weights at initialization. Six fixed iterations fit
the arms and head and re-evaluate that weighted cloth contact; ordinary play
does not bake the body mesh. The held rifle uses a 35° bladed torso stance and
up to 20° of continuous side bend as its pitch rises or falls. Its whole-body
weight shift enters the planted-foot and pelvis-height solve before the arms
are posed, preserving shoulder seams and grounded feet.

The eye follows the grounded body and physical optic fit, including its
100–186 mm eye-relief range. The head rotates about its existing neck pivot
with at most 75 mm of positional adjustment. Crouching does not shorten full-ADS
eye relief. There is no branch that teleports the rifle behind an upward gaze.
Close-world obstruction pivots the rifle about the measured stock contact and
suppresses an unusable sight; actual swept muzzle obstruction still determines
whether a shot can leave the barrel. The final arm endpoint guard bounds
temporary unreachable carrying, swimming or handling targets.

`FirstPersonExplorer` owns the 18 mm camera near plane; atmospheric setup must
not overwrite it. Native first-person diagnostics record that actual value,
fixed bone lengths, shoulder/grip error, independently baked cloth-to-stock
contact, model-eye alignment and head displacement. They inspect named skin and
equipment triangles inside the actual camera frustum at its near plane, 15 mm
and 1 mm, throughout an overhead/recovery sweep and at 95° FOV. A plane-crossing
check is not a universal closed-mesh penetration test, so actual screenshots
remain required. Player-space rifle motion and eye motion are measured every
frame to expose a transition pop; legitimate ground obstruction is reported
separately from an unobstructed sight failure. Paused external diagnostic orbits
explicitly exclude the embodied layer and retain control of their camera.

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

## Compact field optic

`Resources/WeaponOptics/field_optic.fbx` is an original project-authored static
game prop generated by `tools/forest/build_optic.py`. It uses no downloaded scope
model or textures. `optic-manifest.json` records its output size, SHA-256, mesh
counts, metre dimensions and FBX roundtrip checks. The ocular is 48 mm across,
the main tube 31 mm, the objective housing 42.8 mm and the overall length 275 mm.
Its 98 mm axis height clears the existing rifle receiver and forward sight. The
adapter reaches the actual left receiver wall, with a continuous low rail,
5 mm ring feet, chamfered close-fitting rings and recessed hex fasteners.
It shares the rifle helper's explicit handedness conversion: the plate is on
Unity negative X, clear of the positive-X charging handle; the windage cap is
on the right. The ocular dimensions and centreline remain unchanged.

The model supplies five shared mesh/material groups: `OpticMetal`, `OpticRubber`,
`OpticFasteners`, `OpticMarkings` and `OpticObjectiveGlass`. `RifleOptic` assigns
explicit HDRP materials at initialization. Shared imported meshes stay asset-owned;
the optic destroys its own six runtime materials, circular lens mesh, camera,
volume profile and render texture at teardown. The runtime ocular disc has a
20 mm radius at local z=-0.134 m. Its 4× world camera field of view is calculated
from the real aperture and eye distance; the main camera keeps its normal FOV.
The authored inspection preview does not include the runtime live lens shader.

```powershell
& 'C:/Users/crist/source/tools/blender/4.5.13-windows-x64/blender.exe' --background --disable-autoexec --python tools/forest/build_optic.py -- --preview
```

The preview imports the delivered scope and rifle FBXs together. It renders on
the CPU with six threads, writes mount and carried inspection PNGs under
`artifacts/forest/screenshots`, and performs no Unity launch. `--preview-only`
reuses the delivered model without rewriting production assets. Native aimed
and carried captures remain the acceptance check for actual lighting, hand
clearance, lens alignment and image magnification.

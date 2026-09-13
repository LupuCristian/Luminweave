# Explorer body, anatomical gloves and sleeves

The first-person arms use the continuous mesh and finger skeleton from
[fps arms (rigged only)](https://opengameart.org/content/fps-arms-rigged-only),
published by **para** on OpenGameArt under **CC0**. The author credits the
**MakeHuman team** for the source anatomy. The original torso, trousers, boots
and shadow-only head remain project-authored placeholders. This is not a scan
or likeness of the user.

The direct source archive is
`https://opengameart.org/sites/default/files/fps%20arms.7z`.
Its SHA-256 is
`31f6c7bd5caea8856c4aafca8461f38a3c8bfdd3d8f05c898e403b9475e54562`.
The extracted rest-pose blend is checked separately against
`5c41f224f40525fa2f09c1168b3df638fc0b401ba5e59ae7fad6f88369fd6f82`.

## Reproduce and verify

```text
blender --background --disable-autoexec --python tools/forest/build_explorer.py -- --stage --preview
blender --background --disable-autoexec --python tools/forest/build_explorer.py -- --preview
```

The first command writes an isolated candidate in
`tools/forest/.cache/explorer/candidate`. The second promotes the verified
`Models/explorer_body.fbx`, material maps and `explorer-manifest.json`.
The generator reuses the original body-authoring helper with output redirected
to its cache; it does not overwrite the rifle, deer, fish or raven.

The archive is hash checked and its path list must match the five reviewed
files before extraction. Blender appends only the source mesh/armature objects;
source scripts, control actions and animation drivers are not executed.
Four unused, unweighted source vertices with no face references are removed.
Source skin weights transfer into a normalized metre-scale rest pose. A single
subdivision refines the silhouette. Sleeve thickness and folds follow that
anatomy; the elbow and wrist remain parts of one continuously weighted skin.
Gloves use continuous leather, fitted cuffs and stitched rims. Cuff surfaces
are ray fitted to the subdivided wrist, have closed outer/inner faces and
inherit nearby skin weights so wrist bends do not expose an intersecting tube.

Verification reimports the actual FBX, checks every bone and grip marker within
one millimetre, requires UVs and an armature modifier, and validates normalized
skin weights. It then bends an imported index-finger joint and measures actual
vertex deformation. The manifest records the measured displacement, triangle
counts, bone positions, marker positions and hashes. Preview rendering uses
the imported skin on the CPU. Reimport also requires smooth skin faces and
checks sampled forearm surface normals point away from the anatomical axis.

## Photographed materials

Both materials are **CC0**, downloaded as original 2K PNG files from Poly Haven:

- **ExplorerFabric / explorer_fabric**: [Stretch Poplin](https://polyhaven.com/a/stretch_poplin),
  photography by **colormass**, processing by **Rico Cilliers**. The source
  depicts green cotton; a linear tint of `(0.28, 0.31, 0.45)` produces muted olive.
- **ExplorerLeather / explorer_leather**: [Brown Leather](https://polyhaven.com/a/brown_leather),
  by **Rob Tuytel**. The source is already dark leather; the native material
  uses white tint to preserve its measured reflectance.

Albedo, OpenGL normal and roughness source bytes remain unchanged. Only albedo
is imported as sRGB. Normal and roughness are linear data. Cloth UVs use a
roughly 0.3 m repeat; glove UVs use a finer grain repeat suited to the small
surface. Material tints operate in the shader and match the Blender preview.
Original boot/trim material maps retain their existing wildlife provenance.

## Runtime contract

The body origin is at the feet, with Unity +Y up and +Z forward. The imported
skin exposes `UpperArm_L/R`, `Forearm_L/R`, `Hand_L/R`, paired `Grip_L/R`
markers, and `Index`, `Middle`, `Ring`, `Pinky`, `Thumb` joints named
`<digit>_<side>_01`, `_02`, `_03`. Palm support bones retain their hierarchy.
Model import must preserve the skeleton (`optimizeGameObjects=false`).

`ExplorerBody` binds anatomical sides from actual shoulder position, extracts
each palm offset independently in metres, and translates finger motion through
the imported bind frames. Fingers curl around the support/grip poses, the
trigger finger responds to firing, and the thumb opposes the grip. Digit
segments are cached at initialization. The body uses the controller's shared
footstep gait phase and actual landing events.

`RifleWeapon` retains the existing ammunition, 2.05-second reload timeline,
projectile collision and audio cue contracts. Presentation adds acceleration
lag, angular inertia, a lowered sprint carry, landing response, obstacle
pullback and quieter motion during aim. Firing raises the sprint carry without
adding a gameplay firing delay.
The reload raises and cants the receiver to keep the support hand and magazine
exchange in the camera view. A paused preview resolves the selected grip
immediately, without waiting for gameplay time to advance.

The previous rigid explorer is available only through the explicit
`build_wildlife.py --procedural-explorer` fallback. Ordinary wildlife rebuilds
preserve the production explorer skin and its dedicated photographed maps.

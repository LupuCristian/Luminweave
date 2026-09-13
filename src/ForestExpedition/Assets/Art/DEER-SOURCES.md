# Skinned deer

The production `Models/deer.fbx` is adapted from **Deer Female**, authored by
**CDmir** with collaborator **TinyWorlds** for Kelgar and published on
OpenGameArt on November 7, 2015 under **CC0 1.0**.

- Source page and licence declaration: https://opengameart.org/content/deer-female
- Direct source: https://opengameart.org/sites/default/files/doe.blend
- Licence: https://creativecommons.org/publicdomain/zero/1.0/
- Source SHA-256: `577b9e48ce7cee955c6dac1b0a70333eccdfcad3f11eaa1f96a15900b64ca25e`

The source was downloaded directly without an account. The original file is
cached under the ignored `tools/forest/.cache/deer` directory. Its hash is
pinned and verified before each rebuild. Embedded Blender scripts are disabled;
the exporter removes authoring drivers, constraints and actions.

## Rebuild

```text
blender --background --disable-autoexec --python tools/forest/build_deer.py -- --preview
```

Use `--stage` to write a review candidate into the ignored cache. Production
output consists of a continuous skinned FBX, two source diffuse textures,
derived micro-normal and roughness maps, `deer-manifest.json` and an optional
actual-FBX preview in `Preview~`.

Changes: normalized rest-pose height to approximately 1.24 metres, applied one
silhouette subdivision while retaining skin weights and UVs, assigned readable
anatomical bone names, retained the original body/face diffuse atlases, replaced
the eye material with the project eye material, and added restrained derived
surface relief. Texture names are `DeerCoat/deer_coat` and `DeerFace/deer_face`.
Diffuse bytes remain the source's sRGB pixels; normal and roughness are linear.

The exported mesh has 18,896 triangles. The manifest records bounds, material
slots, bone positions and hashes. Validation reimports the FBX, checks metre
scale and every bone pivot within one millimetre, verifies UVs and skin weights,
then rotates the actual imported neck and verifies that the skin deforms.

## Runtime contract

Unity +Y is up and +Z is forward. The actor origin is on the ground between the
hips. `DeerHead` is the base of the neck; `DeerSkull` and paired `DeerEar_L/R`
retain the source hierarchy. Front chains are `DeerLegFront`, `DeerKneeFront`,
`DeerHoofFront`; hind chains are `DeerLegBack`, `DeerHockBack`, `DeerHoofBack`,
each with `_L` or `_R` suffixes. Other deform bones are `DeerPelvis`,
`DeerSpineRear`, `DeerShoulders` and `Main`.
Paired `DeerSoleFront_L/R` and `DeerSoleBack_L/R` markers are derived from
the source mesh's weighted hoof vertices and parented to their hoof bones.

Runtime planted-foot IK and perception-driven head/ear poses drive the skin.
An adaptive torso offset keeps downhill planted feet within limb reach on a
slope; the native ecology report samples the transformed sole markers against
actual ground contacts during idle, walking and flight from a threat.
The source's legacy control-rig actions are retained in the cached original
but are not exported as clips. Death creates physical torso, limb and neck
bodies attached to the same skin bones; the mesh stays continuous.

The original procedural deer remains an explicit fallback in
`build_wildlife.py --procedural-deer`. Normal wildlife rebuilds preserve this
production model and its dedicated surface maps.

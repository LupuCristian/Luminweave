# Rabbit source and animation

The production rabbit is adapted from [Rabbit](https://opengameart.org/content/rabbit-0),
published by **CDmir (Čestmír Dammer)** with **TinyWorlds** for Kelgar on
November 14, 2015. The source page and archive license declare **CC0**. The
author explicitly confirms that the model and animations allow commercial use.
The archive credits the original idea to Rick Hoppmann and Keppu.

- Direct archive: `https://opengameart.org/sites/default/files/rabbit-FBX.7z`
- Archive SHA-256: `dacae75ed379be049d7ab79ee228454f47333b91c2f023df4b969f3b1cf97715`
- Source FBX SHA-256: `d6f76df69c142dc6b0e7e1d6790a8380c2a44fb48038ed3a1607e9d6cdc35016`
- Alternative reviewed Blender source: `https://opengameart.org/sites/default/files/rabbit.blend`,
  SHA-256 `bb6deef1ee91b21380355138374cae87946451ce864502b1af68eb60f4750843`.

The production builder uses the FBX because it contains baked source animation
for the actual deform bones. No embedded Blender script or control rig runs.
`build_rabbit.py` verifies the archive checksum and the exact six-member path
list before extraction, then verifies the extracted FBX separately.

## Geometry and materials

The source's continuous body and fur-card meshes retain their UVs and skin
weights. One subdivision smooths the body silhouette; the fur cards retain
their original topology. The output contains **7,884 triangles**, approximately
0.478 m long, 0.186 m wide and 0.362 m tall in the rest pose. Height varies with
the source sitting, alert and running animations.

- `RabbitCoat / rabbit_coat`: original 1K diffuse and normal maps, unchanged
  source bytes. Normal strength 0.45; constant roughness is an approximation.
- `RabbitFur / rabbit_fur`: original 1K RGBA fur atlas, unchanged. Unity uses
  alpha clipping and double-sided rendering for the fur/whisker cards.

Only albedo is sRGB; the tangent normal contains linear data. This source has
painted fur and flat fur cards, not simulated strands or a photogrammetry scan.
The animal is labeled Rabbit; the source does not establish a narrower species.

## Animation and runtime

The five exported source clips are `RabbitIdle`, `RabbitRun`, `RabbitAlert`,
`RabbitDead` and `RabbitJump`; FBX prefixes them with `Armature|`. Import as
Legacy animation with `importAnimation=true` and `optimizeGameObjects=false`.
The runtime resolves clip names once by their suffix and blends the authored
idle/alert/running motion. Movement belongs to the native CharacterController;
source bone animation provides the body and limb movement.

Authoring controls and end bones are removed. Their animation channels must
also be removed, otherwise Blender rejects entire actions on export. Clips
are exported as explicit NLA strips with their action slots assigned: this
preserves the baked deform motion through the current Blender FBX exporter.

The runtime maintains four local rabbits in verified dry habitat, with short
foraging movements, alert pauses, and faster turning/bounds when disturbed.
Distance recycling shares the existing visibility guard and floating-origin
contract. A killed rabbit uses the source dead pose and a damped physical body;
it does not use the deer's multi-joint ragdoll. Harvesting shares the existing
living-entity and claimed-remains contracts.

## Rebuild and verification

```text
blender --background --disable-autoexec --python tools/forest/build_rabbit.py -- --stage --preview
blender --background --disable-autoexec --python tools/forest/build_rabbit.py -- --preview
```

The first command writes an isolated candidate; the second writes production
`Models/rabbit.fbx`, its material maps and `rabbit-manifest.json`. Every export
is reimported. Validation checks all bone pivots within 1 mm, mesh dimensions,
UVs, normalized weights, retained animation names and actual running skin
deformation. The measured run displacement is approximately 0.254 m; the
manifest records sampled clip-height bounds and output/source hashes.

The native ecology diagnostic separately checks the fixed rabbit count,
ground clearance, actual imported paw movement, and displacement after a real
startle. Those runtime results remain in `artifacts/forest/ecology-*.json`.
The integrated expedition candidate passed with four skinned rabbits, all five
clips, 0.298 m of actual paw travel, 5.301 m of startled escape, and zero ground
violations across 8,804 samples. This confirms runtime integration, not persistent
population simulation; that planned architecture is in `docs/FOREST-ECOSYSTEM.md`.

# River fish

The production `Models/trout.fbx` uses **Barramundi Fish**, created by
**Microsoft** and published under **CC0 1.0** in the official Khronos glTF
sample assets. The displayed animal is called **River fish**. It is not a
trout; the existing model filename and `Trout` joint prefix remain runtime
asset identifiers.

- Author and licence declaration: https://github.com/KhronosGroup/glTF-Sample-Assets/blob/main/Models/BarramundiFish/README.md
- Direct source: https://raw.githubusercontent.com/KhronosGroup/glTF-Sample-Assets/main/Models/BarramundiFish/glTF-Binary/BarramundiFish.glb
- Licence: https://creativecommons.org/publicdomain/zero/1.0/
- Source SHA-256: `ecc3bafb6b00f2c8b810863c388e3768a7b7ea0d0335e8cb8c574c266e571f4a`

The source is downloaded without an account and cached in the ignored
`tools/forest/.cache/fish` folder. Its hash and a 16 MiB download limit are
checked before every import. The GLB contains geometry and textures, without
embedded executable Blender scripts.

## Rebuild and verification

```text
blender --background --disable-autoexec --python tools/forest/build_fish.py -- --preview
```

Add `--stage` to generate a review candidate under
`tools/forest/.cache/fish/candidate` instead of production assets.
The tool uses Blender 4.5's bundled Python and NumPy; no additional packages
are required. It writes the FBX, four dedicated texture maps, and
`fish-manifest.json`. The optional previews render the actual reimported FBX
at rest and with its tail bent, in the ignored `Preview~` folder.

The source's entire 2,188-vertex, 3,864-triangle mesh and UV coordinates are
preserved. Normalization produces a 0.48 m long animal with its origin at the
centre of the rest-pose bounds. Four deform bones and smooth normalized skin
weights replace the original unrigged mesh's static pose. Topology identifies
the original paired pectoral surfaces; the exporter does not cut the body
into rigid sections.

Verification reimports the exported FBX and checks metre scale, every bone
pivot within 1 mm, UVs, skinning and normalized weights. It then rotates each
imported swimming joint and measures the actual deformed vertices. A
25.8-degree tail pose moves the tail by about 7.8 cm while leaving the head
stationary. Each pectoral pose moves its original fin surface by about 5 mm.

## Material and animation contract

The single material is `RiverFish`, with the `river_fish` texture prefix.
Albedo and tangent-space normal PNG files preserve their source bytes exactly.
All maps are 2048 by 2048 pixels. Roughness is the original ORM green channel.
The dedicated HDRP mask is packed as red metallic, green ambient occlusion,
blue detail weight 1, and alpha smoothness `1 - roughness`. Channel conversion
retains the original byte values and does not apply an sRGB transfer function.

Only albedo uses sRGB. Normal, roughness and mask are linear data. The material
is opaque, matching the source glTF. Albedo alpha contains UV background
padding and does not enable alpha clipping. Double-sided rendering preserves
thin fin surfaces. The metallic and smoothness mask remaps use the full 0–1
range; no arbitrary metallic multiplier is added.

Unity +Y is up and +Z points toward the head. Named joints are `TroutBody` at
the centred root, `TroutTail` 6.5 cm behind it, and `TroutPectoral_L/R` at the
original paired fin roots. `WildlifeRig` applies tail rotation around model
up and pectoral rotation around model forward, translated through each
imported bind frame. No source animation clips are required.

The original procedural fish is available only through the explicit
`build_wildlife.py --procedural-trout` fallback; normal wildlife rebuilds
preserve this production model and its dedicated surface maps.

# Camp model sources and runtime contract

`tools/forest/build_camp.py` authors the tent, log and firewood locally. Ring
stones reuse the project's simplified CC0 Poly Haven Rock Moss Set 01 scan,
with further small-object decimation preserving the original UV atlas.
Photographed materials retain their source bytes and existing CC0 provenance.

| Slot | Source prefix | Provenance |
| --- | --- | --- |
| CampCanvas | explorer_fabric | Poly Haven Stretch Poplin, CC0; EXPLORER-SOURCES.md |
| CampGroundsheet | explorer_leather | Poly Haven Brown Leather, CC0; EXPLORER-SOURCES.md |
| CampMetal | rifle_metal | Existing original procedural worn metal; RIFLE-SOURCES.md |
| CampStone | rock | Poly Haven Rock Moss Set 01, CC0; SOURCES.md |
| CampBark, CampCharred | bark | Poly Haven Bark Brown 02, CC0; SOURCES.md |
| CampWood | rifle_wood | Poly Haven Fine Grained Wood, CC0; RIFLE-SOURCES.md |
| CampAsh | forest_floor | Poly Haven Forest Ground 01, CC0; SOURCES.md |

Charred bark and ash are material tint approximations. Wood cut ends use the
existing grain map, not a photographed annual-ring cross section. The camp
manifest stores model hashes, actual bounds, triangle counts, material
prefixes/tints and the scanned rock input checksum. Source texture hashes remain
in the dedicated existing manifests.

## Models

Exports use metres, Unity +Y up and +Z forward, with ground-centred origins:

- `ForestCamp/tent`: A-frame flysheet with thin fabric thickness, sagged panels,
  seams, groundsheet, aluminium frame, four guy ropes and buried pegs. Roof
  footprint 2.4 by 2.8 m, ridge height 1.607 m, doorway facing +Z. The guy/stake
  footprint is approximately 3.8 by 3.8 m.
- `ForestCamp/fire_ring`: roughly 1.05 m diameter, scanned stones around a low
  ash bed and three crossed pieces of firewood. Flame, heat and fuel state are
  owned by the runtime camp system.
- `ForestCamp/camp_log`: 1.4 m long along X, irregular bark silhouette, cut ends
  and broken branch stub. Its small negative lower bound allows a few
  millimetres of visual burial.

FBX files contain geometry and named material slots. Runtime collision should
use tent side poles and panels, leaving the doorway and interior accessible.
Do not use a solid box enclosing the entire tent. Thin ropes need not be player
obstacles. The runtime places the ring about 2.5 m in front of the tent and the
log beside it; these placements are not baked into the models.

The static camp log uses a `MeshCollider` for each actual bark, cut-end and
branch mesh, preserving that part's imported transform. The model must remain
readable on import. A capsule aligned along Z does not represent this X-axis
log: it leaves its visible ends unsupported and adds a crosswise obstacle.
Standing forest trunks separately share their source bark geometry per terrain
tile; foliage is excluded, all standing shapes retire on felling, and the tile
destroys its collision mesh cache when unloaded.

## Build and validation

```text
blender --background --disable-autoexec --python tools/forest/build_camp.py -- --stage --preview
blender --background --disable-autoexec --python tools/forest/build_camp.py
```

Staging writes `tools/forest/.cache/camp/candidate`. Production writes the three
FBXs into `Assets/Resources/ForestCamp`. Each FBX is reimported, checked for UVs
and bounded triangles, and its bounds/hash recorded. Opaque component normals
are recalculated before export. CPU previews are saved in `artifacts/forest/camp`.

The opt-in native `--surface-report <path> --quit-after-surface` diagnostic
compares the actual visible triangles against physics hits and jumps the real
player on the camp log's outer end. The integrated candidate passed seven log
and 36 standing tree surface samples with no misses (maximum difference
0.0000216 m), followed by a 1.011 m jump and landing on the same log end.

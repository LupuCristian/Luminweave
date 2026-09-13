# Persistent forest ecosystem

## Current implementation and intended change

The prototype runs 39 local animals: 24 river fish, seven ravens, four deer and
four rabbits. They have species movement, perception, fear, physical remains,
and raven scavenging. Distant actors can be recycled around the player. The
current habitat-cell/slot harvest claims prevent repeated food collection, but
they are not a persistent individual population or a reproduction simulation.

The next architecture gives every actual animal a durable identity and history.
Loading a visible animal becomes presentation of an existing individual; leaving
view does not replace it, restore its health, or invent a new population nearby.
This roadmap describes planned work, not features already implemented.

## Known local-navigation issue — native build 21

The retained `artifacts/forest/ecology-expedition-clear-view.json` is **FAIL** only for scavenging: ravens chose real remains at `(49.794, 10.528, -4.236)` but did not forage within the 45-second observation window. Calm visitors 2/3 recorded 3,015/2,939 flight contacts with `Tree trunk` as their last obstacle; visitor 3 attempted landing for 162 frames, retried twice and stayed at least 1.02 m from its landing point. Harvest exclusion passed; departure was not exercised because landing never completed.

This is an existing route-dependent navigation limitation, not evidence of a body-pose regression. Build 19's `ecology-expedition-shoulder.json` passed at different remains coordinates `(69.436, 10.323, 6.770)`. Build 21's rifle look-down witness runs after scavenging and passed 333 sole samples without violations. `TryLandingPoint` checks the destination footprint, while the overhead approach and descent corridor rely on reactive flight sweeps; blocked approaches can exhaust the 40-second food intent without finding a route.

Re-run the isolated scenario with `./tools/forest/play.ps1 -EcologyReport artifacts/forest/ecology-scavenging-review.json -QuitAfterEcology`; preserve the failed report above. Actor timing, scene selection and corpse placement vary, so this command does not guarantee the same failure on every run. A deterministic regression fixture must retain this obstructed route and an open control route.

Next bounded repair: validate candidate approach/descent corridors with the real bird capsule; detect stalled progress against the same obstacle, then try another bounded approach or abandon with a cooldown. Verify actual landing, pecking, disturbed departure and harvested exclusion on both routes, retaining collision, the observation deadline and existing native gates. No teleport, collision bypass or longer deadline is the repair.

## 1. Durable identity and habitat registry

- Add an `AnimalRecord` independent of Unity objects: stable ID, species, birth
  time, parents, sex, health, needs, current global position, home/roost/den ID,
  destination, activity, and last simulated expedition time.
- Store records in sparse global habitat cells. Only discovered, occupied or
  causally affected cells need records. Found a suitable cell's initial community
  deterministically once, then save that fact; camera movement never rolls it again.
- Maintain an append-only birth, death and migration ledger with stable event IDs.
  Commit cross-cell migration atomically so saving or reloading cannot duplicate
  an animal. Birth IDs come from the persisted world identity and event sequence.
- Replace harvest slot claims with individual animal/remains IDs. Persist wound,
  corpse, loot and consumed state together. Compact settled physical remains to
  pose/state records while preserving their identity and remaining resources.

Acceptance: leave, cross a world-origin shift, save, reload and return; the same
individuals retain wounds, positions, relationships and consumed remains. A
ledger conservation check explains every population change.

## 2. Simulation at several distances

- A small nearby set receives full movement, senses, animation and collision.
  A larger surrounding set follows scheduled paths and needs with coarse ticks.
  Remote occupied habitats advance through scheduled events and bounded catch-up.
- All tiers update the same records against the expedition clock. An unloaded
  cell still has continuity; it does not need a GameObject or a physics scene.
  Real-world time while the game is closed is a separate explicit design choice.
- Budget physical actors, path queries, perception rays, habitat jobs and event
  catch-up independently. Queue work by relevance and next event time; never
  iterate the infinite map or freeze all remote life until the player returns.
- Activate presentation ahead of travel from the record's real position and
  motion. Keep visible/audible animals resident through a hysteresis margin;
  defer unnecessary activation in direct view rather than placing an animal there.
- Save dirty cell checkpoints plus ledger offsets. Compact old completed events
  into population/history summaries, retaining living, companion, quest and
  player-observed identities. Never prune a living record solely to save memory.

Acceptance: population and migration agree across coarse/fine transitions;
approaching from different directions produces the same established community.
Performance gates cover long travel, dense habitats and bounded save growth.

## 3. Needs, homes and life history

- Introduce hunger, thirst, fatigue, shelter and perceived threat before adding
  more species. Choose goals from actual reachable food, water, cover and safety;
  fail and seek an alternative when a resource disappears.
- Use species-appropriate places: rabbit warrens, raven roosts/nests, deer cover
  and seasonal ranges, and connected aquatic habitat. Not every animal owns a den.
- Add juvenile growth in stages with age-appropriate scale, movement, diet and
  dependency. Reproduction requires compatible adults, season, resources and
  shelter; a recorded birth creates the individual and its parent relationships.
- Add prey/predator encounters, scavenging, disease or exposure only with explicit
  causes and resource budgets. Carrying capacity limits births and encourages
  migration; animals are never silently culled to meet a rendering budget.

Acceptance: controlled habitats reproduce a traceable birth-to-adult history,
resource shortage changes behavior, and removal of food affects later population.

## 4. Companions and readable night danger

- A persistent cat or dog is an individual record with a bonded-player link,
  needs, injury and home/camp knowledge. Follow, stay and return commands affect
  goals; save/load and distance changes preserve the same companion.
- Start with one companion species and a small command vocabulary. Navigation
  recovery must explain an animal's travel, with no visible teleport or replacement.
- No animal gets free knowledge of the player's location. Sight requires cone,
  range and occlusion; hearing uses emitted sound and propagation. Memory decays,
  uncertainty widens, and scent can later provide an explicit delayed trail.
- Night changes visibility and activity schedules. Danger has readable signals:
  calls, tracks, disturbed prey, eyeshine at suitable angles, and warning behavior.
  Cover, distance, quiet movement, light and retreat provide understandable choices.

Acceptance: hide, break line of sight and stop making noise; pursuit should follow
last evidence and eventually lose certainty. A companion survives a complete
camp-to-expedition-to-save/load cycle without duplicate instances or reset needs.

## Delivery order

Ship identity/ledger and unload/reload evidence first, then distance simulation,
one species' needs and life history, and one companion. Expand ecological links
after their conservation and performance gates pass. Keep the current native
collision, animation, perception and physical-remains checks throughout.

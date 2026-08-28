# Luminweave product brief

## Promise

Luminweave gives the player a small field of uncertain fragments and the pleasure of making a hidden whole become undeniable.

The desired emotion is a quiet sequence: curiosity → intention → anticipation → sweeping recognition → authorship. Every expedition ends cleanly in roughly five to eight minutes and leaves a beautiful artifact, even when the player misses an optional goal.

## World and visual identity

The player is a Keeper in a warm, tactile archive whose damaged ceramic-glass specimens have forgotten how they belong together. The archive is ivory, mulberry, amber, coral, jade, and ink—not a navy neon galaxy or electronics panel. Fragments carry engraved glyphs and fine seam stitches. When recognized, their individual borders soften and the region reads as one irregular fused object.

Visual layers:

1. Paper-grain room and soft radial light.
2. Stable observation plate that never shifts when counters change.
3. Matte unrecognized fragments with engraved, shape-coded seams.
4. Preview contour for the exact region a placement would resolve.
5. Ordered recognition wave with restrained bloom, stitch motion, and a short generated chord.
6. Fused living-glass specimen with subtle internal texture.

## Core rules

- The observation plate is a radius-two axial hex field with 19 cells.
- A center heirloom begins each expedition; its seam signature can come from the previous archived specimen.
- Each fragment has six seams. A seam is Blank, Petal, Wave, or Spark. Each family has a distinct glyph, texture, color, and sound interval.
- A player sees the current fragment and one forecast fragment, rotates the current fragment, and places it in any empty eligible cell. Mismatched touching seams are allowed.
- Equal non-blank glyphs on touching seams create an agreement edge.
- A fragment's support is its number of agreement edges.
- A fragment newly reaching support three is a strong seed.
- Recognition travels from each new strong seed only across agreement edges and only through fragments with support two or more.
- A preview outlines the exact projected region before commit. The algorithm must never feel arbitrary.
- Recognized fragments persist. They do not clear, move, transfer resources, or repeatedly retrigger from an old seed.
- An expedition lasts 12 placements. Undo is always available for the latest placement.

## Progress and purpose

The primary measure is resolved area, not a spray of points. Secondary specimen metrics give a finished shape identity:

- area — resolved fragments;
- perimeter — exposed outer seams;
- chambers — enclosed empty cells;
- longest wave — maximum breadth-first recognition depth;
- harmony — matching seams divided by all touching seams; a plate with no touching seams has zero harmony.

At the end, the largest recognized component is procedurally named and installed into the Archive Loom. Its boundary signature becomes the next expedition's heirloom, so the archive is functional rather than a screenshot gallery.

Optional observation requests vary play without declaring failure:

- resolve one connected form of at least seven fragments;
- awaken at least nine fragments anywhere on the plate;
- carry a recognition wave two steps beyond its certain seed;
- preserve at least one enclosed chamber;
- create matching seams in all three glyph families;
- finish with at least two distinct resolved forms.

## First-run experience

The tutorial's first teaching payoff is designed to arrive in under one minute:

1. Rotate one fragment and preview an agreeing seam.
2. Place it; the matching stitch appears.
3. Prepare two-support fragments; the UI calls them “almost clear.”
4. Preview a three-support seed and see the whole projected contour.
5. Commit and watch the curated four-fragment recognition wave.

That first curated recognition completes the guided lesson. The plate then remains in play so the
player can finish the same 12-placement expedition, explore the forecast and observation request,
and archive a full specimen. Instruction is layered into play, not a wall of text, and the guided
opening can be replayed at any time.

## Ethical replay loop

- Expeditions end after 12 deliberate moves and can be resumed locally.
- The archive welcomes the player back without absence guilt.
- Completed specimens retain the seed and exact starting inputs needed for replay from the local
  archive. Sharing exports a readable result summary with the seed as a reference; this vertical
  slice does not yet provide a seed-import field.
- No streak loss, energy, paid randomness, virtual currency, ads, or telemetry.
- Future monetization, if any, should be a transparent one-time purchase after a free web demo.

## Vertical-slice acceptance gates

- First useful interaction in under 15 seconds after loading.
- First multi-fragment recognition normally occurs by move six.
- A player can predict the preview after a one-minute tutorial.
- Preview and committed recognition always agree.
- At least 8/10 playtesters can explain the dual-threshold rule.
- At least 7/10 voluntarily start a second expedition.
- Testers describe the hook as “preparing an almost-pattern and waking it at once,” not “hex pipes,” “match three,” or “Dorfromantik with wires.”
- Fully playable at 320 CSS pixels, 200% zoom, keyboard-only, touch, muted, reduced-motion, and without color perception.

## Explicitly deferred

Accounts, backend, leaderboards, daily streaks, shops, currencies, multiplayer, mobile-store packaging, procedural narrative, collectible rarity, combat, and camera/computer-vision features.

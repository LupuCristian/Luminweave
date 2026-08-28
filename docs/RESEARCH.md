# Research and prior-art record

Research was performed on August 28, 2026 before implementation. This is a product screen, not proof of novelty, market success, or legal clearance.

## Motivation and responsible retention

- Self-determination research connects enjoyment and future play with competence, autonomy, and relatedness: [Przybylski, Rigby, and Ryan](https://selfdeterminationtheory.org/SDT/documents/2010_PrzybylskiRigbyRyan_ROGP.pdf).
- UNICEF's RITEC work highlights autonomy, competence, creativity, emotion, relationships, and identity in responsible digital play: [Responsible Innovation in Technology for Children](https://www.unicef.org/innocenti/reports/responsible-innovation-technology-children).
- A CHI 2024 experiment found curiosity strongly predicted enjoyment and voluntary play, and that feedback is best when action-to-outcome links remain legible: [Juicy game feedback study](https://people.csail.mit.edu/dkao/pdf/3613904.3642656.pdf).
- Consumer and EU guidance informed the explicit rejection of scarcity pressure, disguised currencies, loss-aversion streaks, and paid randomness: [CPRC gaming dark-pattern report](https://www.cprc.org.au/wp-content/uploads/2025/03/CPRC_Gaming_PTP-Report_FINAL.pdf), [European Commission principles](https://ec.europa.eu/commission/presscorner/api/files/document/print/en/ip_25_831/IP_25_831_EN.pdf).

Product response: short complete runs, meaningful choices, transparent deterministic seeds, replay through mastery and authorship, and no manipulative retention system.

## Accessibility

- [WCAG 2.2](https://www.w3.org/TR/WCAG22/) informs focus visibility, target size, zoom, reduced motion, and pointer alternatives.
- [Accessible Games Initiative tags and criteria](https://accessiblegames.com/wp-content/uploads/2025/07/Accessible-Games-Initiative-Tags-and-Criteria_July-2025.pdf) and [Xbox accessibility guidance](https://learn.microsoft.com/en-us/xbox/accessibility/xbox-accessibility-guidelines/107) informed control, color, text, audio, and motion requirements.

Product response: real controls, keyboard/touch parity, at least 44-pixel primary targets when space allows, color-plus-shape encoding, visual equivalents for sound, reduced motion, high contrast, mute, and no rapid input.

## Technical choice

- Microsoft documents standalone Blazor WebAssembly as static-hostable, cacheable, and PWA/offline capable: [Blazor overview](https://learn.microsoft.com/en-us/aspnet/core/blazor/?view=aspnetcore-10.0), [PWA guidance](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/?view=aspnetcore-10.0).
- .NET 10 is an LTS release: [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core).
- Godot 4 C# cannot currently export to web: [Godot C# platform support](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html).
- Microsoft warns about excessive component and high-frequency event overhead, so the board remains a small semantic DOM/SVG surface with coarse interop: [Blazor rendering performance](https://learn.microsoft.com/en-us/aspnet/core/blazor/performance/rendering?view=aspnetcore-10.0).

Decision: .NET 10 Blazor WebAssembly PWA, framework-free C# core, no backend, no game engine, and tiny ES modules for browser-only capabilities.

## Prior-art gate

The first concept—rotatable light circuits, closed loops, roguelite modules, and a constellation atlas—was rejected after finding close products:

- [Coilbloom](https://apps.apple.com/us/app/coilbloom/id6796681788) combines a small hex reactor, placed/rotated colored paths, closed circuits, heat, and run modules.
- [Infinite](https://infinite.melodyho.dev/) places and rotates edge-matched hex tiles to expand a relaxing galaxy.
- [Rune Circuit](https://apps.apple.com/us/app/rune-circuit/id6761017048) uses rotatable hex light paths, junctions, portals, and cascades.
- [Dorfromantik](https://store.steampowered.com/app/1455840/Dorfromantik/) establishes cozy hex placement, matched edges, quests, and authored landscapes.
- [RoGlass](https://store.steampowered.com/app/2582540/RoGlass/) establishes tile-placement roguelite scoring and rule modifiers.

The chosen mechanic was then separately screened against threshold/cascade games:

- [Pipfall](https://cjasonmaier.github.io/pipfall/) places shapes into a numerical sandpile and transfers pips when cells topple.
- Neighbor Zero swaps and clears exact-neighbor-count tiles in chain reactions.
- Classic Tantrix and circuit games establish colored path and loop matching.

No exact precedent was found for Luminweave's dual-threshold matched-edge recognition graph. Its defense is concrete:

- mismatches remain legal;
- support is graph degree, not a stored resource;
- a new three-match seed recognizes connected two-match candidates;
- nothing transfers, clears, falls, explodes, or routes from source to destination;
- the predicted fused contour is the decision and reward;
- the archived contour affects the next expedition.

The mechanic translates Canny-style hysteresis—strong evidence retaining connected weak evidence—without copying code or using a CV runtime. See [OpenCV's conceptual explanation](https://docs.opencv.org/4.x/da/d22/tutorial_py_canny.html).

## Name screen

`Tessellume` was rejected because an exact August 2026 GitHub project exists in interactive tessellation art. Targeted game-store, GitHub, and web searches found no exact game or software product called `Luminweave`; the word does appear in unrelated woven-material marketing, so absence of a game collision is not the same as clearance. Domain or handle availability was not relied upon because it can change at any time.

This is enough for a public source preview under a clearly disclosed working name. Before marketing, production deployment, or commercial launch, commission proper EU/US Class 9, 28, and 41 clearance and secure the relevant domain and handles.

## Local reference review

`TacticalVisionAssistant` and `CV-Brain` were inspected read-only. Reused ideas are architectural or conceptual only:

- framework-free deterministic core with a thin host;
- one writer for state and immutable UI snapshots;
- primitive → semantic → component design tokens;
- shape plus color for meaning;
- connected components and dual-threshold evidence as gameplay vocabulary.

No models, datasets, assets, recordings, military-console styling, CV dependencies, or source material were copied.

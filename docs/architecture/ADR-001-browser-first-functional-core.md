# ADR-001: Browser-first PWA with a functional C# core

- Status: accepted
- Date: 2026-08-28

## Context

The game must be instantly playable, visually polished, accessible on desktop and mobile, offline after first load, and primarily C#. The core mechanic is a small deterministic graph simulation, not physics-heavy 3D action.

## Decision

Use a standalone .NET 10 Blazor WebAssembly PWA.

- `Luminweave.Core` contains deterministic state transitions, generation, recognition, metrics, and undo. It has no UI, storage, clock, browser, or third-party runtime dependency.
- `Luminweave.Web` is the imperative shell. It renders semantic HTML/SVG, translates input into core actions, animates emitted resolution waves, synthesizes audio, and persists versioned JSON locally.
- State has one writer per session. UI reads immutable snapshots.
- Time and seeds enter through explicit values. The PRNG algorithm and rules version are pinned,
  and completed archives retain their starting inputs for exact local replay. The share action uses
  the seed as a human-readable result reference; importing an arbitrary seed is deferred.
- JavaScript is limited to capabilities that the browser owns: Web Audio, storage, haptics, share/clipboard, install prompts, and preference queries. There is no per-fragment or per-frame interop.

## Rejected alternatives

- MAUI adds install/store and platform workload complexity before native capabilities are needed.
- Godot 4 cannot currently export C# games to web.
- Unity adds a large editor/build pipeline and a canvas-first accessibility burden for a small graph game.
- Blazor Server requires a persistent connection and backend, conflicting with local-first offline play.
- A generic Clean Architecture stack, MediatR, Fluxor, repositories, mapping frameworks, and a database would add ceremony without product value.

## Consequences

- First-load size is larger than hand-written JavaScript, so release publish output and compressed transfer size are measured.
- The small board uses normal controls and SVG/CSS; decorative particles must not force high-frequency component renders.
- Browser storage is best-effort. Saves are versioned, validated, and failure-tolerant.
- The initial static publish targets the root of an origin. A project-path deployment must update
  the document and service-worker base paths, audit manifest scope and shortcut URLs, and configure
  the host to fall back cold navigation requests to `index.html`.
- A later MAUI Blazor Hybrid shell may reuse the core and UI only if store or native API demand is demonstrated.

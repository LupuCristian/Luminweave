# Luminweave

## Native forest prototype

**Forest Expedition** is a separate Unity HDRP first-person forest in `src/ForestExpedition`: streamed terrain, a continuous river, storm weather, wildlife, an articulated body, recorded footsteps and a rifle with swept projectiles and surface impacts. Run `./tools/forest/play.ps1` to open its Windows build, or `./tools/forest/build.ps1` to rebuild it. See [the forest implementation, controls and validation](docs/FOREST.md). The original Luminweave app is described below.

The [restart checkpoint](docs/FOREST-HANDOFF.md) records current work and validation. The [complete forest plan](docs/FOREST-PLAN.md) preserves the requested improvements and their order across sessions.

![Luminweave — a calm, constructive pattern game](docs/luminweave-banner.svg)

[![verify](https://github.com/LupuCristian/Luminweave/actions/workflows/ci.yml/badge.svg)](https://github.com/LupuCristian/Luminweave/actions/workflows/ci.yml)

> Build the almost. Resolve the whole.

Luminweave is a calm, constructive pattern game about restoring a living-glass archive. Rotate and place ceramic fragments so their seam glyphs agree. When one fragment gains three matching seams, every connected fragment with at least two matches resolves with it in a visible wave.

The game is an installable, offline-capable Blazor WebAssembly PWA. Its rules are a deterministic, UI-independent C# library with no runtime dependencies.

| Expedition | Board | Progress | Platform |
| --- | --- | --- | --- |
| 12 deliberate placements | 19-cell hex observation plate | Local Archive Loom and exact seed replay | .NET 10 Blazor WebAssembly PWA |

## Why this game is different

Luminweave is not a pipe or circuit puzzle. Mismatched seams are legal, there is no source or destination, and nothing explodes, clears, falls, or transfers energy. The player prepares a field of ambiguous evidence and then makes one placement that causes a whole form to become recognized. A finished expedition is preserved as a named specimen, and its surviving pattern influences the next expedition.

The exact rule is:

> Match three seams on one fragment, and every connected fragment with at least two matching seams resolves with it.

## Solution

- `Luminweave.Core` — deterministic rules, generation, graph recognition, metrics, and undo.
- `Luminweave.Web` — accessible Blazor PWA, responsive SVG/HTML presentation, local saves, and synthesized sound.
- `Luminweave.Core.Tests` — unit, invariant, and fixed-seed replay tests.
- `Luminweave.Web.E2E` — Playwright journeys for gameplay, accessibility, responsive layout, persistence, and published offline use.

See [the product brief](docs/PRODUCT.md), [research notes](docs/RESEARCH.md), [architecture decision](docs/architecture/ADR-001-browser-first-functional-core.md), [quality record](docs/QUALITY.md), and [live task board](docs/TASKS.md).

## Run locally

Requires the .NET 10 SDK.

```bash
dotnet restore Luminweave.sln --locked-mode
dotnet run --project src/Luminweave.Web
```

On this machine, WSL does not expose a Linux `dotnet`; use the Windows SDK:

```bash
"/mnt/c/Program Files/dotnet/dotnet.exe" restore Luminweave.sln --locked-mode
"/mnt/c/Program Files/dotnet/dotnet.exe" run --project src/Luminweave.Web
```

Run the checks with:

```bash
dotnet build Luminweave.sln --configuration Release --no-restore
dotnet test Luminweave.sln --configuration Release --no-build
dotnet publish src/Luminweave.Web --configuration Release --no-restore

cd tests/Luminweave.Web.E2E
npm ci
npx playwright install chromium
npm test
```

The CI workflow also serves the published `wwwroot` and verifies that a weave starts and resumes after the browser is taken offline.

## Static hosting assumptions

The current publish is configured for the root of an origin, such as `https://play.example.com/`.
It uses `<base href="/">` in `wwwroot/index.html` and `const base = "/"` in the published service
worker. A root deployment must serve WebAssembly with the correct MIME type, enable the generated
Brotli/gzip assets where supported, use HTTPS outside localhost, and rewrite unknown navigation
paths such as `/play` and `/archive` to `index.html` so cold deep links reach the Blazor router.

Before deploying beneath a project path such as `https://example.github.io/PatternGame/`, change
both base-path values to that path, review the manifest start URL, scope, and shortcuts, then publish
again. The host must also fall back project-path routes such as `/PatternGame/play` to the published
`index.html`. The automated offline gate currently verifies the root-path configuration only.

## Product principles

- Mastery and curiosity, never compulsion.
- No ads, tracking, accounts, energy timers, loot boxes, or punitive streaks.
- Color is never the only signal; glyph shape and texture carry the rule.
- Pointer, keyboard, touch, reduced-motion, and high-contrast play are first-class.
- One clear systemic mechanic before content breadth.
- Local-first and private by default.

## Status

Public source preview. The deterministic core, complete 12-turn loop, Archive Loom, installable PWA, responsive layouts, and automated quality gates are working. This repository is ready for evaluation and playtesting, but it is not yet a production-release, formal accessibility, or trademark-readiness claim. `Luminweave` remains a working name until formal clearance is complete.

## License

Copyright © 2026 Lupu Cristian. Source is available for personal, non-commercial evaluation only under the [Luminweave Proprietary Source License](LICENSE). Reuse, modification, redistribution, derivative works, and commercial use require prior written permission.

# Quality record

Last local verification: 2026-08-28

## Automated evidence

- Locked NuGet restore: passed.
- Release build with warnings as errors: passed with 0 warnings and 0 errors.
- Deterministic C# tests: 51 passed, 0 failed; core line coverage 94.33% and branch coverage 84.34%. Regression coverage includes completion-in-flight race protection, stable expedition identity, stale-save recovery, retryable settings, recoverable storage failures, and idempotent archive retry after a failed removal.
- Chrome gameplay and accessibility suite: 6 passed, covering the curated four-fragment resolution, undo, persisted resume, rendered geometry-direction alignment, roving-arrow focus without page scrolling, a full 12-turn expedition, behavioral Web Share payload verification, exact archive replay, settings, 320px layout, denied local storage, and preservation of malformed local data without destructive overwrite.
- Axe WCAG 2 A/AA, 2.1 AA, and 2.2 AA scan: no serious or critical findings on Home, Play, Archive, Guide, Settings, or an active game.
- Published PWA offline suite: 1 passed; the app opened `/play`, began a weave, and resumed it after reload with the browser network disabled.
- Visual review: passed at 1440×1000, 390×844, and high-contrast settings; no horizontal overflow was observed at 320 CSS pixels.
- npm audit: 0 known vulnerabilities at verification time.
- NuGet direct/transitive vulnerability audit: no known vulnerable packages at verification time.

## Publish baseline

- Standalone published `wwwroot`: 16 MiB on disk, including raw, Brotli, and gzip variants.
- Service-worker manifest: 54 logical assets, 9,669,889 raw bytes.
- Estimated Brotli transfer for the complete offline asset set: 2,887,146 bytes when the static host serves the generated `.br` files correctly.

These numbers are a reproducible baseline, not a performance guarantee. The selected host must enable WebAssembly MIME types, Brotli/gzip static compression, HTTPS, SPA fallback, and cache headers.

## Human gates still required

- Ten observed playtest sessions and the acceptance record in `PLAYTEST.md`.
- Keyboard-only checks at 100%, 200%, and 400% zoom.
- NVDA/Firefox and VoiceOver/Safari screen-reader passes.
- Physical touch and short-landscape checks.
- Formal trademark, privacy, license, and public accessibility-claim review.

# Public source preview checklist

## Automated gates

- Restore succeeds in locked mode.
- Release build has zero warnings.
- All deterministic engine tests pass.
- Standalone Blazor WebAssembly publish succeeds.
- Browser smoke flow covers tutorial, four-fragment resolution, undo, reload/resume, completion, archive, settings persistence, desktop, and mobile layouts.
- Published service worker serves the game after the network is removed.

## Manual gates

- Keyboard-only play at 100%, 200%, and 400% zoom.
- Screen-reader pass with NVDA/Firefox and VoiceOver/Safari before any public accessibility claim.
- Touch pass at 320×568 and 390×844; short-landscape pass at 844×390.
- Reduced-motion, increased-contrast, forced-colors, muted, and denied-storage passes.
- Ten-session playtest record completed using `PLAYTEST.md`.
- Working name cleared for Classes 9, 28, and 41 before public use.

## Repository gate

The owner explicitly approved a public repository under `LupuCristian/Luminweave` on 2026-08-28. The first push must use the reviewed `main` branch, preserve the repository-authored README, and pass the secret, dependency, build, test, browser, accessibility, publish, and offline checks recorded in `QUALITY.md`.

Source publication does not itself approve production deployment, a software license, a public accessibility conformance claim, or commercial use of the working name.

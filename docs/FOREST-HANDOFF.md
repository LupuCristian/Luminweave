# Forest Expedition restart checkpoint

Updated 2026-09-13 after native build #21. **Delivery status: READY FOR OWNER PLAYTEST, with documented limitations.** The ordinary saved game is open and paused; final traversal and exhaustive save comparison pass. The complete requested roadmap remains unfinished and preserved. This checkpoint survives PC/session reset; a resumed session must read it and the plan before acting. Work does not run while the PC is off.

## Resume context

- Repository: `C:\Users\crist\source\repos\PatternGame`; branch: **`forest-expedition`**. Forest Expedition is the active Unity game; the separate Luminweave application is not this task.
- [FOREST-PLAN.md](FOREST-PLAN.md) is the authoritative complete delivery plan and long roadmap. Preserve every follow-on request; this handoff does not replace or duplicate that backlog. Planned features are not claims about the current build.
- [FOREST.md](FOREST.md) records implementation, controls and validation. Stage designs and contracts live in [FOREST-HUNTING.md](FOREST-HUNTING.md), [FOREST-ECOSYSTEM.md](FOREST-ECOSYSTEM.md), [FOREST-SURVIVAL.md](FOREST-SURVIVAL.md) and [ACOUSTICS.md](ACOUSTICS.md). Hunting/journal expansion and persistent individual ecology remain future stages; survival and acoustics documents distinguish their existing slice from limitations.
- Committed checkpoints: `1c55cba` rifle hardware/audio; `9224d4b` glove/cuff assets; `b6e9642` integrated runtime, tests, diagnostics and body correction; `8dd9191` native launch/capture/save comparison tools. The documentation commit containing this handoff preserves the full plan and evidence. Run `git status --short --branch` before further changes and preserve any new user work. No branch reset or checkout is part of recovery.
- Keep one owner for Unity builds/native runs/GPU work, sequentially. Parallel lanes may inspect or edit their assigned files; freeze live source/assets during Unity import. Root/integration owns the native queue and focused commits.

## Environment and durable tools

| Purpose | Installed path / repository entry |
| --- | --- |
| Unity project | `src/ForestExpedition` |
| Unity editor | `C:\Program Files\Unity\Hub\Editor\6000.3.23f1\Editor\Unity.exe` |
| Rendering/input | HDRP `17.3.0`, Input System `1.20.0`; versions are pinned in `src/ForestExpedition/Packages/manifest.json` |
| Blender | `C:\Users\crist\source\tools\blender\4.5.13-windows-x64\blender.exe` |
| Python | `C:\Users\crist\AppData\Local\Programs\Python\Python313\python.exe` |
| .NET | `C:\Program Files\dotnet\dotnet.exe` |
| Source compilation | `./tools/forest/check-scripts.ps1` — uses installed Unity/package assemblies; requires an imported project |
| Pure tests | `dotnet test tests/ForestExpedition.Tests/ForestExpedition.Tests.csproj` |
| Native build | `./tools/forest/build.ps1` |
| Normal paused launch | `./tools/forest/play.ps1` — no capture/report flags; Enter begins play |
| Windows executable | `artifacts/forest/build/ForestExpedition.exe` |
| Native evidence/logs | `artifacts/forest/*.json`, associated PNG/WAV files, and `artifacts/forest/logs` |

Reuse the existing `tools/forest` asset pipelines, launchers and save comparison tool. Asset source documents/manifests are under `src/ForestExpedition/Assets/Art`; bundled acknowledgments sit beside the native executable. Artifacts and build outputs are local evidence, not a substitute for committing production source/assets and the plan.

## Protect the actual expedition

Actual directory: `C:\Users\crist\AppData\LocalLow\Forest Expedition\Forest Expedition\Expedition`.

- `progress.save` is the real expedition; `progress.save.backup` is its previous-good snapshot. `controls.save` is the separate preferences file when present. No controls file existed when the checkpoint below was taken.
- Preserved copies: `artifacts/forest/checkpoints/pre-playtest-20260913-170502/{progress.save,progress.save.backup}`. Both are 2,608 bytes. These are a pre-playtest comparison/recovery reference; taking them did not change the live save. Never restore them over later player progress merely to reproduce a test.
- Pre-playtest archived primary SHA-256: `51106d6215fd184fb4a27dba02931c330b20a16b3d6618365cdb7e569a841089`; its `FOREST-SNAPSHOT-1` checksum is valid. Ordinary relaunch updates SavedUtc and therefore the file checksum; do not require this archived hash after later legitimate saves. Snapshot schema is **1**, terrain `Generation.Version` is **2**. The physical scope is **detached**, with one scope in the pack. Magazine is **16**, reserve field **150**, `infiniteReserve=true`. Do not reset scope/ammunition/terrain to make a capture match a preset.
- `Persistence/ExpeditionProgress.cs` validates a complete snapshot before applying it; the bootstrap chooses its saved terrain profile before generating chunks. Unsupported/corrupt existing progress blocks ordinary autosave rather than starting a replacement save. `AtomicSaveFile` verifies the checksum, flushes and atomically replaces the primary, retaining a valid backup. Do not bypass these protections or hand-edit saves.
- Ordinary play saves during active play, on pause after starting, and on quit. Even a launch left paused can write its restored snapshot on quit; preserve before/after copies for the final relaunch comparison. Restored position/view takes precedence over `-View underwater` and `-View body` presets.
- A capture/report launch is an **inspection session**: `ExpeditionProgress.IsInspection` recognizes `--capture`, `*-report`, `--smoke-test` and `--ballistic-test`. The bootstrap skips reading real progress; saving is disabled, and ordinary survival is disabled unless the diagnostic explicitly exercises it. `-View` alone does **not** create inspection isolation. Use `play.ps1`'s explicit report/capture switches for tests.
- Use `python tools/forest/compare_saves.py BEFORE AFTER --report OUTPUT.json` for checksum-verified exhaustive comparison. Normal relaunch may change only `SavedUtc`; the already-version-two terrain profile must remain exact. Do not use `--allow-generation-upgrade` for this final comparison.

## Evidence at this checkpoint

Report paths below are relative to `artifacts/forest`. A passing numerical report is not visual acceptance of an image.

| Candidate / check | Established result |
| --- | --- |
| #21 `first-person-expedition-clear-view.json` | **PASS**, 29 poses and 4,930 observations. Removing the atmosphere's conflicting 80 mm camera override restores the actual **18 mm** near plane. Skin/equipment cuts are zero at both the render near plane and the independent 1 mm eye plane. Maximum stock/cloth separation is **0.390 mm**; maximum observed camera step is **7.67 mm/frame**. Independent native-image review accepts continuous coat/cuff/receiver geometry. Close coat and sleeves still occupy a large part of extreme-view compositions; that readability limitation remains. |
| #21 `optic-expedition-clear-view.json` | **PASS**; apparent magnification **4.056573×**, unchanged 65° peripheral view, live/moved-world pixels, one reused/disposed render target, finite/infinite reload and visible tracer checks. |
| #21 `ballistics-expedition-clear-view.json` | **PASS**, 18.475 s; flight, weather, impact and rebase gates retained. |
| #21 `survival-expedition-clear-view.json` | **PASS**, 50.810 s; shelter/heat, recorded fire, rain response, supplies/fishing/cooking, pause, rebase and snapshot restoration; zero managed errors. |
| #21 `ecology-expedition-clear-view.json` | **FAIL overall, solely scavenging**: actual remains are selected/approached, but trunks block landing and no ground foraging or disturbed departure completes. Other gates pass. The new **rifleLookDownSoles** witness passes **333 samples, zero violations**, maximum leg-reach excess **1.13 µm**. Preserve this failure and the bounded next repair in [FOREST-ECOSYSTEM.md](FOREST-ECOSYSTEM.md#known-local-navigation-issue--native-build-21); do not relabel the report as a pass. |
| #21 `asset-delivery-clear-view.json` | **PASS**; **197 checked entries** against production manifests/baseline, **444 unique asset GUIDs**, **14 source acknowledgments**, no failures. The report distinguishes 196 production outputs from its 197 checked entries. |
| Earlier #19 `smoke-expedition-shoulder.json` | **PASS**, 17.312 s, restoration position error zero; production movement/interaction/physics evidence retained with its original candidate provenance. |
| #21 `soak-expedition-clear-view.json` | **PASS**, 300.007 s, 981.31 m production travel, 24.63 s underwater, 42 shots, six lightning/thunder pairs, 13 tile transitions and two origin shifts. Zero managed errors; all restoration gates pass. Average 87.84 FPS, p95 11.12 ms, worst frame about 442 ms: streaming hitches remain. Peak 63 tiles, 631 MB Unity/87.5 MB managed allocations (not process memory/VRAM). Earlier #16 soak remains archived. |
| #21 `ordinary-clear-view.json` | **PASS**, actual ordinary saved launch and graceful relaunch preserve every field except SavedUtc, with zero numeric drift and unchanged generation two. `ordinary-before-clear-view.save` and `ordinary-after-clear-view.save` retain the checksummed comparison; earlier #17 preset passes also remain archived. |

The #20/#21 body correction is complete for this candidate: obstruction uses the final eye and rotates around the actual buttstock, and the render near-plane override is removed. The earlier #19 first-person failure remains evidence, not the current body status. The owner-accepted rifle reports, recorded cycling, reflections and rain mix remain the audio baseline. Earlier passes retain their own candidate provenance; the current raven failure is a known route-dependent navigation limit, not evidence that all wildlife behavior is accepted.

## Resume after the playtest and PC/session reset

1. Read this checkpoint and the entire `FOREST-PLAN.md`; inspect current git state and preserve the actual latest player save. The pre-playtest copies are historical evidence, not replacements for new progress.
2. Incorporate the owner's playtest feedback first. The body/eye clearance correction, final five-minute traversal and ordinary save comparison are complete; do not rebuild those from scratch or repeat passed checks without a new change/concern.
3. Repair the recorded blocked-raven approach using the bounded route/corridor and stalled-progress plan in `FOREST-ECOSYSTEM.md`, with deterministic obstructed/open native scenarios. The failed report stays retained. Improve close sleeve/coat composition if playtest feedback calls for it, preserving actual contacts.
4. Continue the complete ordered follow-on backlog. `FOREST-HUNTING.md` gives implementation seams for shared hunting noise, physical pack load and personal records. The full plan also preserves embodied fishing/cooking/ignition, hatchet, varied river/current, weather/thermal/runoff/canopy effects, companion cat/dog, persistent individual ecology, day/night danger/fire refuge and optional chosen-location clock/weather. This list is a reminder, not a replacement for the detailed plan.
5. Keep one Unity/native owner, bounded independent lanes and actual visual/audio verification. Update this handoff and commit the next coherent checkpoint before another reset.

## Final playtest status

- Native candidate **#21**, version **0.5.0**, source **`b6e9642`**, tools **`8dd9191`**. Direct3D 11 is the tested default; an earlier Direct3D 12 process suffered device loss. Do not silently switch graphics APIs.
- FirstPerson numerical and inspected visual gates, optic, ballistics, survival, rifle soles and asset audit: **PASS**. Close coat/sleeve framing remains a presentation limitation.
- Ecology: **FAIL solely for the retained obstructed raven route**; next bounded repair documented. No all-checks-pass claim.
- Final 300-second traversal and exhaustive ordinary-save comparison: **PASS**, reports above. Preserve the existing pre-playtest checkpoint and both ordinary comparison snapshots.
- Ordinary persistence-enabled game **opened paused** at the restored expedition. `ordinary-playtest-ready.png` is the actual 1600×900 foreground-window capture. No automated movement or firing was sent to this ordinary session. Enter begins play; Escape pauses and saves after play has started; Tab opens the growing map; I opens the pack/journal.
- Next input is the owner's playtest feedback and request to resume after resetting. Follow the plan; do not invent a new project or discard postponed features.

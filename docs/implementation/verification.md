# Far Claim verification

The reference checkout at `3e03059` passed 92 scenarios. It rejected the new `--matrix` command with an argument error. The implementation uses the [research preserved in 1e3e997](../research/). A recursive comparison against the original working copies found all 40 files unchanged.

## Automated checks

Run `scripts/verify_research.sh` on a DesktopGL host with .NET 10 and Python 3. It prints a new evidence directory, uses a null audio driver and keeps test saves with the probes. The following results are from an Apple M5 Pro Mac running the arm64 .NET 10.0.404 SDK. The baseline and candidate used separate output slots.

| Check | Observed result |
| --- | --- |
| Release build and scenario runner | Zero warnings and errors. 101 of 101 passed at the research-brief build, including 1,536 chart combinations within the chart fixture. The follow-up research-brief pass built with zero warnings and the scenario runner passed 102 of 102, including the new ledger, overlay, freight-flow, temporary-order, lane-slot, claim-grace and raider-fleet fixture; the full `scripts/verify_research.sh` matrix was not re-run for that pass. |
| Economy and saves | Ordered allocation, freight, relay consumption and hostile capture matched at strategic boundaries. The 30, 60 and 120 Hz schedules and the 400 ms stall matched at tick 130. The stall discarded 266.667 ms. A separate writer was killed at four publication barriers and the primary and backup were reopened. Each save also publishes an immutable numbered generation stamped with its tick and SHA-256; the slot keeps the newest three, and the generation scenarios tamper with and truncate the newest to show loading falls back to the next readable one. |
| Compatibility | The new save inspector opened a real version 10 primary from the baseline capture at seed 41702, tick 1. New saves use version 11. Keep a separate copy of the original slot for rollback. |
| Fresh production and trade routes | [All six routes](routes.md) matched through Core and DesktopGL. Each desktop run used the save and restore bindings and matched the recorded command results, milestone states and final SHA-256. The six runs use the Seven Claim victory condition. Separate scenario fixtures exercise the other victory paths. |
| First sortie | The normal and Wake award paths used 12 and 11 visible actions respectively. Both sold 18 t, recorded 90 t delivered by crew and matched their own expected state at tick 2,842. |
| Expedition controls | The hidden probe exercised chart selection, tracking a fix, towing, stowing, relics, pause, Atlas, rival intelligence, doctrine, a paid warrant and its withdrawal, stance, role, drones, paid repair, priority and all three Grand Drydock stages. It prepares late-game prerequisites directly. |
| Audio and light | The null sink started 13 base cues, 13 occluded variants, four impact sounds and the full-hold cue. Both bloom implementations passed symmetry, kernel bounds, opaque HUD and directional rim checks. The four production PNGs passed integrity checks. |

The opening probe activates displayed controls. Longer replays feed the recorded campaign commands into the client and check selected UI operations separately. The matrix writes `campaign.replay.json` and `route.json` in each route directory. Use the [README commands](../../README.md) for independent per-tick recordings.

A separate set of seed 41702 desktop replays matched the per-tick recordings for production (91,132 ticks), trade (86,345 ticks) and the recovery drill (73,253 ticks). These commands have different stopping points and pilot actions from the combined matrix.

The extended helm checks exercise flight-button swaps, stick remapping, keyboard reset, profile persistence and controller entry, deletion, submission and cancellation. The contact list, plot and cockpit retain a common selection with changing distances under a fixed sort order. Fleet probes transmit Deliver Once, Sell Above Reserve and Mine Until Full. The Core scenario follows the goods through settlement and save restoration.

## Stress measurements

Run the Release desktop client with `--benchmark <empty-folder>`, `FAR_CLAIM_BENCHMARK_HIDDEN=1` and `FAR_CLAIM_BENCHMARK_SECONDS=60`. For the compact runs also set `FAR_CLAIM_COMPACT_CAPTURE=1` and `FAR_CLAIM_REDUCED_CAPTURE=1`. Each run warms up for two seconds and starts with 250 local and 70 remote ships. Each completed 3,600 ticks, 60 strategic phases, 617 t delivered and two remote battles. All six returned `BB86DA2E6692BFA41AA59F11A3D897B8209B41A1A95701552326CF2D6262916F`.

Times below are milliseconds. The four values in each CPU column are p50 / p95 / p99 / maximum. The last column counts draw-start intervals exceeding 16.67 ms. The maximum measured draw count was 21 calls per frame.

| Layout | Run | Tactical CPU | Tactical with strategy CPU | Draw CPU | Discarded | Long intervals |
| --- | ---: | --- | --- | --- | ---: | ---: |
| 1024×640 | 1 | 0.06 / 0.61 / 1.08 / 11.32 | 0.25 / 2.29 / 2.45 / 6.41 | 0.23 / 0.35 / 0.45 / 6.48 | 0.0 | 2/78,383 |
| 1024×640 | 2 | 0.06 / 0.64 / 1.22 / 1.58 | 0.24 / 2.62 / 3.09 / 6.48 | 0.20 / 0.36 / 0.48 / 9.92 | 0.0 | 2/89,120 |
| 1024×640 | 3 | 0.06 / 0.89 / 4.53 / 17.85 | 0.28 / 2.92 / 4.08 / 8.55 | 0.31 / 0.50 / 0.73 / 24.25 | 0.0 | 27/50,149 |
| 1440×900 | 1 | 0.06 / 0.85 / 1.47 / 12.86 | 0.27 / 2.98 / 3.44 / 9.76 | 0.25 / 0.44 / 0.55 / 8.65 | 0.0 | 5/64,675 |
| 1440×900 | 2 | 0.05 / 0.65 / 0.99 / 8.58 | 0.24 / 2.23 / 2.55 / 6.82 | 0.20 / 0.36 / 0.46 / 13.19 | 11.0 | 5/80,012 |
| 1440×900 | 3 | 0.08 / 0.92 / 1.64 / 16.33 | 0.30 / 3.33 / 4.00 / 8.74 | 0.38 / 0.60 / 0.91 / 27.05 | 0.0 | 23/35,812 |

A subsequent 1440×900 run with phase logging returned the same digest. The new `battle-phases.csv` associates each draw with the simulation tick, ship count, phase, CPU time, preceding draw-start interval and calls. The peak group includes at least 288 ships. The save group covers one simulated second starting at snapshot capture and the aftermath covers the final quarter. The remaining samples belong to the battle group. Peak, battle, save and aftermath draw CPU p95 were 1.24, 0.50, 0.41 and 0.49 ms respectively. Snapshot capture took 25.24 ms and background publication took 12.50 ms.

These are hidden application measurements with VSync disabled. Other processes shared the host. The longest draw-start interval in the six trials was 141.75 ms. Display presentation, device refresh, GPU execution time and sustained visible performance need separate instrumentation.

## Latest full verification

On 19 December 2026 the Release build completed with zero warnings and errors:

- `./scripts/verify_research.sh` passed end to end on the final tree. Its isolated scenario log reported `167/167 scenarios passed.`; the fresh-campaign matrix passed all six production and trade routes (`PASS matrix` for seeds 41702, 41703 and 41704 on both routes); all six recorded desktop replays opened their saved routes and matched; both opening/award replays clicked through their first sorties (12 and 11 visible actions, selling 18 t and recording 90 t crew-delivered); the expedition, audio probe, shader and post bloom probes and the wide and compact desktop capture sets all completed. Replays reported peak contacts, zero layout/overlap violations and body/large contrast minima from 4.53:1; the audio probe verified 13 base plus 13 occluded cues and ambient mixing; the platform and accessibility frame agreement checks passed in the capture sets.
- `dotnet run --project tests/FarClaim.Scenarios -c Release --no-build -- --soak --long 32` passed 32/32 seeds in 54.0 seconds on the final tree. Each seed ran 432,000 ticks (7,200 seconds) with per-second whole-world credit reconciliation for both the uninterrupted and resumed campaign, per-second fork state comparisons, phase state validation and economy audit, a live exchange quote sample every phase (no empty quote set), and a phase-61 save fork compared against the uninterrupted digest. Observable mean ask and median absolute quote deviation were reported for every seed as phase averages. An earlier 30/32 run exposed a long-run defect: `StepOpportunities` could open up to eight entries when the saved opportunity list already held 64 closed records, exceeding the 64-entry save bound and failing `ValidOpportunitySystems` at phase boundaries after roughly 5,500 simulated seconds. `OpportunitySystems` now reserves a closed-history slot before booking another obligation for relay scans and agreement tranches; the phase-2 supply-opportunity fixtures fill the list to the cap and confirm a booking or new scan and save round trip stay within bound.
- `CareerProgressionScenarios.AlternateVictoryPaths` is registered as its own scenario (`logistics-hegemony-and-frontier-defense-hold-proof-filing-and-save`) and verifies that Logistics Hegemony (150 s term) and Frontier Defense (120 s term) qualifications exclude the other alternate paths, advance each hold to its term, require a connected physical corridor proof, file the correct record, survive a save round trip, and settle the closing grant. It does not run a fresh normal-progression campaign for those paths; the six scripted full-campaign routes still ratify Seven-Claim Charter, and that remains open.
- `python3 scripts/check_disabled_reasons.py` scans every `Button`, `Control` and `TabButton` call in `src/FarClaim.Desktop` and reports zero disabled calls without a `disabledReason`; the remaining deck controls received specific reasons and recovery instructions.

Still open: a fresh normal-progression campaign through the three alternate victory paths (the added fixtures qualify and file those paths, while the six scripted full-campaign matrix routes still ratify Seven-Claim Charter), independent blind playtests, paired blockade/recovery and faction-loss matrix benchmarks, physical controller and Retina pointer operation, actual VoiceOver speech or braille, speaker loopback, and display/GPU timing measurement.

## 100-sector expansion

The first expansion at `51ad75d` measured 133.8 ms for **twelve** sectors (`878fa75`) and 32.0 ms for 100 sectors. Its 4.19× result used the original twelve-system catalog. That build permitted 9–12 systems and had no playable one-sector campaign.

The generated build creates 100 new sectors by default. The six old-format fixtures used seed 2 with classic and generated links at 9, 11 and 12 visible systems. Four reduced fixtures failed to load at `51ad75d`. All six now step and reload. The reduced charts keep 9 or 11 visible systems and the full charts expand to 100. For combat, the old build retained target 35 on tick 2 after a jump, transit, docking or a truce. The new build evaluated again on tick 2, selecting target 15 for the movement cases and clearing the target for the truce.

Run `python3 scripts/compare_one_sector.py` with commit `878fa75` available locally. The script builds a **synthetic** one-sector version from that archive. It keeps the original simulation steps, restricts the catalog to home and omits remote ports and fleets. It uses the same Release harness in all three cases. Each measurement covers 1,320 ticks with the brake held at seed 41702. Setup, hashing, rendering and loading are outside the timer. Each configuration must reproduce its digest.

The six process groups cover all six launch orders. The original comparison at `42d43b3` gated steady performance and reported the early samples separately.

| Sectors | Initial ships | Early median | Warm median | Warm speedup | Paired range |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 250 local | 131.91 ms | 131.91 ms | 1× | — |
| 100 | 250 local | 33.35 ms | 30.17 ms | 4.37× | 3.97–5.08× |
| 100 | 250 local and 70 remote | 40.34 ms | 31.87 ms | 4.14× | 4.01–5.34× |

The full-load early ratio was 3.27×. One of six matched-ship pairs fell slightly below 4×. The result describes sustained headless simulation on this machine. It does not predict frame rate or the cost of generating a chart.

A separate `--batch --games 100 --workers 5 --ticks 1320` run covered seeds 41702–41801. It produced 100 distinct digests in 1.611 s wall time, with median 54.11 ms and p95 62.49 ms per game under concurrency. The Release scenarios passed 171/171. The 32-seed soak passed at 28,800 ticks each. Both scripted routes passed at seeds 41702, 41703 and 41704 with their original win, outage, recovery and combat checks.

### Fresh-process simulation

The Release desktop and performance executables now set `System.Runtime.TieredCompilation.CallCountingDelayMs` to zero. This lets .NET identify frequently called methods immediately. The archived game retains its original runtime defaults. No preliminary ticks run before the first measurement.

Run `python3 scripts/compare_one_sector.py --cold` for six fresh processes per workload. Without that flag the same first runs count, followed by nine samples starting after 10 runs and nine starting after 45. Each window must clear 4× for both ship counts using both the ratio of pooled medians and the median of paired ratios. A single pair can still fall below 4×.

| Warmups | One sector, 250 ships | 100 sectors, 250 ships | 100 sectors, 320 ships | Full-load speedup |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 710.99 ms | 141.12 ms | 152.69 ms | 4.66× |
| 10 | 132.25 ms | 30.35 ms | 32.16 ms | 4.11× |
| 45 | 131.99 ms | 29.52 ms | 30.90 ms | 4.27× |

On Apple Silicon with .NET 10.0.15, all six full-load pairs cleared 4× in each window. A separate cold-only run measured 963.57 ms and 236.80 ms (4.07× pooled, 4.27× paired). Two full-load pairs in that repeat fell below 4×. Both runs reproduced all three digests.

#### What changed the first run

A separate six-launch experiment alternated the control, the previous 100-sector build (`42d43b3`) and the candidate. The same full-load game fell from 400.34 ms to 257.45 ms. Giving the previous build the new runtime configuration alone brought it to 260.87 ms. Most of the gain came from earlier optimization. The combat changes also remove redundant projectile copies and preserve the order of all 2,304 ship-grid neighborhoods.

Giving the old one-sector control the new setting reduced its median from 1,106.82 ms to 388.03 ms. That changes the comparison to **1.51×** for the ordinary JIT build. To reproduce this diagnostic, run the archived DLL with `dotnet exec --runtimeconfig <candidate.runtimeconfig.json> <archive.dll> --cold`. The historical 4× target compares the original and current Release defaults.

The Apple Silicon playtest package now uses ReadyToRun. In a separate precompiled comparison, publish both performance projects with `dotnet publish -c Release -r osx-arm64 --self-contained false -p:PublishReadyToRun=true`. Over six alternating launches, the one-sector control took 596.93 ms and the full simulation took 125.09 ms (4.77×). Using the original runtime configuration for both precompiled DLLs gave 596.93 ms and 108.09 ms (5.52×). These times cover the first 1,320 ticks, excluding startup, map creation and rendering. Compare timings within each experiment because machine load varied between runs.

The 100-game batch with five workers and `--warmups 0` produced 100 distinct digests in 2.042 s, compared with 3.530 s at `42d43b3` in the same session. A batch shares one process, so it measures throughput rather than 100 cold launches.

## Scope of verification

The [controls](controls.md) and [presentation](presentation.md) notes distinguish injected input, readback tests and native interaction. Extra hidden runs exercised 820×700 and 1920×1080, three low-flash palette variants at 1280×720, and keyboard navigation through disabled Ironman restore. The VoiceOver recording sink checked announcement text without using the system speaker.

An independent [moderated campaign](../playtesting.md), physical controller and Retina pointer checks, actual VoiceOver speech and braille, speaker loopback, and subjective readability, balance and motion comfort remain open. Version 10 compatibility was sampled with one existing save. Process interruption covers the tested filesystem. Power failure and deterministic replay across platforms remain unverified.

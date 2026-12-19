# Far Claim research implementation

The [40 research notes](../research/) describe earlier builds, proposals, experiments and comparisons. The implementation uses the refreshed notes preserved in `1e3e997`. The baseline is `3e03059`. The changes apply the Far Claim proposals to its own campaign. Competitor inventories, historical trial results, alternative technology stacks and external market observations are reference material.

## Where to look

| Notes | Player-facing changes and existing systems exercised | Evidence |
| --- | --- | --- |
| 01, 07, 09, 17, 30, 33, 35, 38 | The first sale leads to a fitting or freight appointment, a queued hull and the first autonomous receipt. A council license, new charter qualifications, four victory terms, spreading crises and a campaign record build on the seven-claim proof. | [Career](career.md), [routes](routes.md), [controls](controls.md) |
| 02, 08, 16 | Deterministic strategic ordering, validation, process interruption and replay checkpoints. Rival founding requires a physical expedition. | [Economy](economy.md), [diplomacy](diplomacy.md), [campaign tests](../../tests/FarClaim.Scenarios/Program.cs) |
| 03, 05, 12, 13, 15, 18 desktop, 25, 26, 32 | Mip levels and packed textures, rim lighting, optional bloom, readable faction palettes, sound moods, impact cues, low flash, captions, adaptive Settings, controller navigation and macOS announcements. | [Presentation](presentation.md), [controls](controls.md), [asset workbench](../../scripts/art_workbench.py) |
| 04, 06, 10, 19 supply, 36 | Physical stock, sales and upkeep are recorded. Four port priorities, staged procurement, hold reservations, relief contracts, salvage limits and progress-driven yard indicators build on the depot and freight systems. | [Economy](economy.md), [career](career.md) |
| 08, 11, 14, 20, 21 | Loaded withdrawals, wards, limited battery ammunition, reinforcement, paid claim warrants, bonded neutral transit, commercial flips and explicit war aims. Atlas marks old reports when relay coverage lapses. | [Diplomacy](diplomacy.md), [fleet command](fleet-command.md) |
| 18 studio roadmap | The setup screen, cockpit outliner, tactical pause, officers, doctrine training and reset, expedition instruments, relics, map lenses, tender groups, competing ratification terms and Open Sector projects connect formerly isolated systems to the client. | [Expedition scenarios](../../tests/FarClaim.Scenarios/ExpeditionScenarios.cs), [desktop probe](../../src/FarClaim.Desktop/ExpeditionProbe.cs), [fleet command](fleet-command.md) |
| 19 customization, 22, 29 | Hull layout, auxiliary mounts, ghost comparisons, fitting doctrines, paid blueprint development, file-based exchange and transferable captain records. | [Workshop](workshop.md), [fleet command](fleet-command.md) |
| 23, 24, 27, 28, 31, 34, 37 | Directional survey, predicted berth intercept, local fixes, tool stowage, towing, pallet processing, physical drill collection, rock clearance and trace persistence. | [Mining](mining.md), [expedition](../../src/FarClaim.Core/Expedition.cs) |

## Expedition rules

An empty slot starts at the chart. Seeds select a connected subset of the one hundred existing systems, keeping the five starting ports, stable sector IDs and at least seven mutually reachable claimable systems. Deadspace permits transit. Omitted systems are unavailable. Reduced rival counts leave public markets in place. Core security suppresses raider heat within the chosen number of hops. The chart tests enumerate 1,536 combinations of seed, size and deadspace. They sample actual routing, save restoration and forbidden actions separately.

The forward survey reaches 1.6 times the normal cold range in a 60-degree arc centered on the ship. It shares heat loss, occlusion and recharge with the full-circle pulse. Field Instruments lists local contacts, keeps live values visible while the row order is locked, and lets the pilot save and approach a position. Campaign saves use version 12; classic twelve-sector saves are expanded deterministically into the hundred-sector frontier on load. Keep the original slot and its backup if an older game build will be needed.

## Reproduction and limits

Run [the verification script](../../scripts/verify_research.sh) from a DesktopGL host with the .NET 10 SDK and Python 3. It creates a new temporary evidence folder. The campaign matrix records ordered command results and full state checkpoints at named milestones. The separate `--record` command adds a hash at every tick. The desktop runner exercises the save and restore bindings in a scratch slot, then verifies subsequent milestones and the final digest. Each opening replay clicks the displayed controls. During longer replays the desktop applies recorded commands directly except for the explicitly exercised navigation and save controls.

The hidden expedition probe drives the actual buttons. It seeds prerequisites for late panels, including a completed campaign for the drydock. Production and trade route runs start at a fresh campaign. The [moderated playtest procedure](../playtesting.md) is separate. Scripted wins, snapshots and controller-state injection do not establish unaided human discovery, subjective balance, actual hardware input or audible output.

See [verification results](verification.md) for measurements and remaining checks.

## Research implementation briefs

A follow-up pass read the 04/05/06/10 economy and interface proposals and the 30–38 audits against the tree. It added whole-world credit conservation and transaction-kind accounting, narrow-lane departure slots and queue readouts, temporary standing-order suspension and restoration, side-by-side spot/escrowed freight planning, the commodity production overlay and station history, historical freight-flow widths, clickable interrupted lanes, fleet lifecycle stages, cursor-anchored flight zoom, a photosensitivity filter, a 60-second claim supply grace period, and physical roaming raider flotillas that spawn, travel, loot exposed haulers and can be destroyed by a screen or flagship. The later phase, career, fleet and research-brief suites bring the isolated scenario run to 167/167. `ResearchBriefScenarios` covers the brief fixtures, and the long economy soak (`--soak --long 32`) verifies 32 seeds across 7,200 one-second cycles each.

# Proving the systems work together

[Plan](README.md) · [Engineering contracts](foundation.md) · [Blind playtest procedure](../../docs/playtesting.md)

All tests of proposed behavior below are **planned**. The [baseline](baseline.md) records the existing game's results separately. A green baseline cannot close any new milestone.

## What to run

Use the repository root, .NET 10, an empty evidence directory and scratch saves. The following entry points already exist. Keep all failures and exit codes. Use a DesktopGL host with Python 3 for the last script.

```sh
set -eu
out=$(mktemp -d "${TMPDIR:-/tmp}/far-claim-integration.XXXXXXXX")
git rev-parse HEAD
dotnet --version
dotnet build -c Release
dotnet run --no-build --project tests/FarClaim.Scenarios -c Release
dotnet run --no-build --project tests/FarClaim.Scenarios -c Release -- --soak 32
dotnet run --no-build --project tests/FarClaim.Scenarios -c Release -- --matrix "$out/routes"
sh scripts/verify_research.sh
```

The [existing runner](../../tests/FarClaim.Scenarios/Program.cs) supports `--only "description fragment"` for a focused case. Require a nonzero matching count. The [current matrix](../../tests/FarClaim.Scenarios/RouteMeasurements.cs) records seed, route, milestones, resources, proof and digest. The [verification script](../../scripts/verify_research.sh) reruns core checks, locates its own evidence directory and adds hidden replays, opening actions, captures and null-driver probes. Retain both output paths. Never interpret simulated input, null audio or a successful command replay as human acceptance.

Add focused scenario groups to the existing runner as features land. Use stable T identifiers in descriptions, register them in Program and extend the scripts to fail on missing cases. Use [Pilot](../../tests/FarClaim.Scenarios/Pilot.cs) for whole campaigns and [Check](../../tests/FarClaim.Scenarios/Check.cs) for compact controlled counterfactuals. Label injected prerequisites. Never patch a world directly to claim an end-to-end win.

## Test layers and stopping rules

1. **Each change** starts with a failing scenario for the intended outcome, its refusal path and its recovery. Add quote versus settlement tests, same-tick ordering, save before and after the transition, duplicate input and invalid state. Run the focused group and full suite. Update descriptions and handbook at the same time.
2. **Each connected feature** gets a fork at the last common checkpoint. Change exactly one decision. Assert the downstream differences in at least two other systems and the unchanged independent state. Record the first divergent tick, actor, before and after, payer, source, evidence ID and player-visible reason.
3. **Each phase** repeats all earlier routes, migration fixtures, the 32-seed soak, the six base campaigns, new integrated cases, relevant hidden Desktop interactions and performance comparisons. Include a decline or failure route. Failed, blocked or unrun cases remain open.
4. **Release candidate** repeats the complete cross-phase set on a clean build, verifies legacy and candidate saves, compares balance and performance, and has separate human acceptance. Keep a reproducible command, expected outcome, actual outcome and evidence per result. Repair a failure at its earliest causal transition and rerun dependent cases.

## Twelve integration runs

Start each row at its earliest owning phase and repeat after later dependencies arrive. For each run retain an uninterrupted execution, a restored execution and the alternative choice. Check exact balances at each transition. For a behavior expected to differ, assert the specified effect and avoid relying solely on digest inequality.

| Run | Scope and setup | Intervention and counterfactual | Required observations |
|---|---|---|---|
| T1 | 0A–0C, 1A–1D. New pilot, both Wake choices, equal refinery inputs | File Slipways, post the chief, train one captain while another waits, then cancel versus fulfill the order | Exactly one compatible grant, increased staffed refinery production, only qualifying work earns credit, posted-only route earns nothing, restored records match |
| T2 | 1E, 1G, 1H, 2E. Connected Sensor hub and distant buyer | Lose coverage, dispatch a scout or sell an old report, sell a rare lot or consume it | Honest age and permissions, paid kit or dispatched scout, one report payment per buyer and revision, changed buyer action, exclusive custody of the rare lot, no new claim edge |
| T3 | 1F, 2F, 5D. Gate endpoints separated by contested travel | Complete the pair or leave it unfinished, then drain or blockade one end with a booked carrier en route | Real fuel, queues, toll and detour agree with prediction. Committed transit finishes once. Ordinary adjacency, proof and hidden sector visibility remain unchanged |
| T4 | 2A–2D. Two carriers, rival relief, one relay deficit | Requisition, intercept, divert, expire on arrival or let another operator deliver first | One funded booking per unit, no material before unloading, exact payment and authority, released headroom, cargo or wreck accounted for, visible recovery before or after grace |
| T5 | 1C, 2B, 2D, 2F. Repeated losses on a premium route | Buy insurance and an escort or accept a detour, replace a captain mid-run, recover salvage | Covered loss pays at most once net of recovery. Attacks, profit and availability change. Original duty returns, career proof and client consequences match actual work |
| T6 | 3A–3D. One disputed derelict with survivors | Restore, strip, investigate, abandon or sell the lead, then let a rival contest it | One finite wreck, actual expedition and repair time, one location per survivor, buyer fleet or seller inputs change, dispute has an observable settlement |
| T7 | 1H, 3E–3G. One artifact, limited evidence and a pending design | Relocate the artifact, license or reverse-engineer a part, lose the lab, then resume | One active host, shared cooldown persists, consumables and rights reconcile, trial and field performance change, no duplicate blueprint runs or direct proof credit |
| T8 | 4A, 4B, 4E. Two otherwise equivalent settlements with limited labor | Supply and protect one, interrupt the other, overload one plant, repair and retrain | Real purchases and employment, wages, migration, demand and downtime explain divergent development. No double-counted labor or stock. Recovery follows actual work |
| T9 | 4B–4F. Dependent foreign fuel buyer and competing yard orders | Sign an exclusive agreement or diversify. Restrict arms, deliver a foreign commission, mediate and reopen | Both balance sheets change. Rival changes behavior, incompatible clause rejected, one recipient hull, no extra Freehold crew qualification, ownership and obligations survive restore |
| T10 | 5A–5C. Repeat each of eight incidents at a supplied frontier | Contain, overcharge, evacuate where eligible, ignore, then reconstruct | Distinct propagation and recovery per crisis. Verify population, energy, wear, damage, jobs and signed aid. No phantom evacuation, duplicated crisis drain or reward |
| T11 | 5D–5G. Ratified network with all three projects | Exhaust a deposit, starve a gate and besiege a drydock, then restore service in a different order | Actual finite output, assigned workforce and queue changes, alternate commerce, defenses and recovery. The next ambition is feasible and the original victory record remains fixed |
| T12 | All phases. Fresh trade-led and production-led companies | Carry trained staff, an outstanding commitment, a discovery and a regional disruption through the hold, reload and continue into Open Sector. Also fork into deliberate insolvency | Valid qualification, verified proof witnesses, stable grade and score, reconciled contracts, functioning postgame. A revoked standard run stays unratified and Ironman revocation stays final |

### One numerical acceptance fixture

Extend [StrategicBoundaryScenarios](../../tests/FarClaim.Scenarios/StrategicBoundaryScenarios.cs). Under its prepared conditions the first strategic boundary converts 2 ore to 1 alloy, delivers 5 cells for 20 credits and spends 1 cell, leaving 4. The next boundary transfers the station to Cinder with 4 cells and cleared charge. Fork at one tick before delivery. Expiry at arrival leaves all 5 aboard, returns the reserved payment and releases capacity. Add variants with an insured contract, a second sponsor, a certified captain and a charter linked to that same lot. Expect one winning settlement, one career fact and no grant in the expired branch. A captured port cannot retroactively cancel money already earned.

### Campaign and specialization coverage

Preserve production and trade routes for seeds 41702, 41703 and 41704. Extend the harness with a **proposed** set of 16 complete command runs covering two openings × four ratification paths × two proof choices. Rotate these across the three seeds and both lane modes. Use legal setups with enough counterparties for Trade Alliance and armed opponents for military requirements. Explicitly test unavailable terms, explanations and a feasible alternative on low-rival and peaceful maps. The base six do not count as all 16.

For every path verify seven connected supplied uncontested claims, five adequately crewed hulls, the delivery threshold, current path-specific terms and the correct 180, 150 or 120 second hold. Exercise an incomplete proof at timer completion, lost endpoints, erosion to zero, re-pledge, recovery and an alternate loop around a chokepoint. Check the distinction between a 60-second control grace and immediate loss of supplied eligibility. Test the five-minute revocation review below 100 credits after a previously supplied claim, recovery by either means, and closing each permitted ending.

| Company | Primary proof | Deliberately outsource or decline |
|---|---|---|
| Prospector | Sell a verified geological report that a rival acts upon | Sell the site instead of operating a mine |
| Miner | Supply a profitable raw-material route | Hire refining and freight |
| Manufacturer | Deliver a licensed foreign vessel | Import raw materials |
| Logistics operator | Meet an ongoing supply guarantee through a disruption | Buy escort coverage |
| Merchant | Profit after tolls, wages and insurance | Skip facility ownership beyond basic access |
| Security contractor | Protect a client's shipment and resolve a threat | Purchase repairs and ships |
| Research company | Develop and license useful equipment | Buy evidence and manufacturing capacity |
| Territorial administrator | Restore services and population after isolation | Commission transport and industrial work |

For each role demonstrate at least one paid loop and one failure recovery using ordinary commands, then show a feasible path toward the common victory requirements. Do not imply that a single profession removes those requirements. Cover absent rivals, deadspace, low and high richness, aggression, crisis strength, core security, demo, Ironman, data packs, depleted deposits and one minimal chart. Add focused adversarial cases for route loops, repetitive aid, conflicting title, simultaneous clients, forged rights, integer limits and stale previews.

## Regression, performance and balance

- **Conservation.** For each transaction report opening resources plus declared sources less consumption and losses versus closing holdings, including work, escrow, wrecks, reserved space and in-transit custody. Exact equality for integer units. Require nonnegative accounts and no duplicate live or terminal owner. Use [AuditEconomy](../../src/FarClaim.Core/EconomyLedger.cs) plus independent physical counts. Check before and after cancellation, interruption and capture.
- **Persistence.** Use [SaveGenerationScenarios](../../tests/FarClaim.Scenarios/SaveGenerationScenarios.cs). Restore immediately before, at and after each transition. Compare same-build command results, proofs and final digest under 30, 60 and 120 Hz scheduling and a catch-up stall. Cross-version checks compare migrated semantics. Do not assume unchanged hashes after a new rule or schema.
- **Duration.** Keep the current eight-minute 32-seed [soak](../../tests/FarClaim.Scenarios/SeedSoak.cs). Add a proposed four-simulated-hour mixed workload with saved forks, repeated offer generation, at least two independent postgame cycles, cleanup of expired projects and a check for rising retained history.
- **Performance.** Use the existing hidden 320-ship benchmark. Set `FAR_CLAIM_BENCHMARK_HIDDEN=1` and `FAR_CLAIM_BENCHMARK_SECONDS=60` with Desktop `--benchmark <empty-folder>`. Compare three warmed runs per build on the same host. Add timings for local step, strategic step, planner, save and restore. Track medians, p95, p99, memory, save bytes and discarded catch-up ticks separately. Proposed investigation thresholds are >10% p95 regression or >20% save growth at equal workload. No unbounded growth or repeatable new catch-up losses. Reprofile before changing budgets.
- **Balance.** Compare time to sale, second hull, autonomous receipt, first claim and victory, plus idle time, supply gaps, excessive alerts, unpaid intervals, bankruptcies, loss rates, recovery time and margin after costs. Use paired seeds and report distributions. Investigate a proposed >15% median opening delay, any newly impossible route, a dominant subsidy loop, or a viable profession becoming dependent on one rare roll. These are review triggers, not measured player preferences.

## Visible and independent acceptance

Extend [DesktopProbe](../../src/FarClaim.Desktop/DesktopProbe.cs), [FleetOrdersProbe](../../src/FarClaim.Desktop/FleetOrdersProbe.cs), [CampaignArcProbe](../../src/FarClaim.Desktop/CampaignArcProbe.cs), [WorkshopProbe](../../src/FarClaim.Desktop/WorkshopProbe.cs) and [ExpeditionProbe](../../src/FarClaim.Desktop/ExpeditionProbe.cs). In a scratch slot operate each new control from its advertised entry point. Capture before, confirmation, change, refusal, recovery and restored state. Verify the quote, stock count, reason, recipient and next action against Core. Test keyboard, pointer, controller navigation, compact and wide screens, accessible labels, low flash and reduced motion. Prefer hidden capture. Check actual controller hardware, audio and focus separately.

For blind play, follow [the full procedure](../../docs/playtesting.md) and [project instructions](../../AGENTS.md). Freeze the build with revision and archive checksum. Use an isolated fresh extraction and empty slot, neutral launch instructions and a fresh participant. Keep this plan and the moderator log private. Record intent, action, result, checkpoint, evidence, uncertainty and any assistance. Obtain separate permission for recording. For background play verify PID, window, bounds and foreground ownership after every action. Preserve shared input.

Reproduce supported failures and retain original evidence. Retest the same action with a copy of the participant's save in a fresh candidate extraction. Continue that campaign when possible. Use a new participant for first-time discovery. In the debrief ask what caused the interruption, what options they saw and what changed afterward. Judge unaided completion from the timeline, debrief and read-only proof on a copy using `dotnet run -c Release --project tests/FarClaim.Scenarios -- --inspect-playtest-save "<copy>"`. Record automated, agent-persona and independent human evidence separately.

## Sign-off record

Keep one row per change and per integrated run. Record revision, archive hash where relevant, runtime, seed, settings, initial save digest, case ID, evidence type, exact command or observed action, expected and actual transitions, terminal proof, logs or capture paths, gaps, owner and retest revision. Mark pending, passed, failed or blocked. A phase closes when its required cases and earlier regressions pass, the phase exit demonstration is observed and unresolved risks have an explicit disposition. Never convert an unrun human check to passed because the scripted campaign won.

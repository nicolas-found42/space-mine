# Shared engineering work

[Plan](README.md) · [Phase 1](phase-1.md) · [Verification](verification.md)

These three changes belong to the first phase. They establish contracts for later work. Introduce each type with its first consumer. Do not build an empty framework for every future feature.

## 0A Freeze the baseline and define observation points

**Requires** none

Use [Campaign.Step and Execute](../../src/FarClaim.Core/Campaign.cs), [StepExtensions](../../src/FarClaim.Core/CampaignExtensions.cs) and [UpdateEconomy](../../src/FarClaim.Core/Logistics.cs) as the integration points. The current game advances local flight at 60 ticks per second and strategic work once per second. Commands can reassess charters between strategic updates. Preserve tactical pause, seeded randomness and existing command validation.

1. Record the actual implementation parent, .NET SDK, game data pack, fixture seeds, opening times, route receipts, strategic step timings, save sizes and per-tick replay digests. Keep original version 10 and 11 slots, an in-flight contract, a held proof, a revoked run and a completed Open Sector game. Use synthetic copies for automation.
2. Instrument existing boundaries with an optional test observer for tick, stage, source ID, actor, target, reason, before and after values. Verify it consumes neither RNG nor state. Capture the first divergent field by entity on a replay mismatch.
3. Establish this ordering for new work. Apply queued commands in input order. Resolve due expiries and invalid access before accepting affected work. Use existing extension and economy order for ports, fleets, conflict and claims. Feed new outcomes to career and agreement checks at settlement. Compute new regional needs and offers from the completed strategic state for the next decision. A completion may affect this tick's victory checks. An offer cannot recursively generate and settle another offer in the same tick.
4. Keep current special cases under test. A due freight contract expires before arrival. Station production precedes the ordinary carrier pass. A delivery can power a relay before the same strategic pass ends. A later capture preserves remaining physical inventory. Existing lane and packet priority rules take precedence over any new secondary tie breaker.

**Check** Run [StrategicBoundaryScenarios](../../tests/FarClaim.Scenarios/StrategicBoundaryScenarios.cs) and [ConvoyTruthScenarios](../../tests/FarClaim.Scenarios/ConvoyTruthScenarios.cs) with observation on and off. Require identical per-tick state, payouts, cargo and terminal receipts under the same inputs. Baseline failures get their own record before comparisons.

## 0B Make settled outcomes available to other systems

**Requires** 0A

Extend the existing partial `Campaign` and `CampaignState` types. Keep one owner for each state transition. Add small typed facts emitted by existing success paths and direct deterministic consumers. Avoid a second economy, a general scripting engine or a full event-sourced rewrite.

| Fact producer | Stable identity and fields | First consumers |
|---|---|---|
| Freight, deliveries, limit fills, refinery batches, yard completion | Contract or project ID plus lot or fill sequence, source, receiver, quantity, cost, beneficiary, actual tick | Certification, charter evidence, supply history |
| Escort, rescue, combat, repair and salvage | Encounter or wreck ID, ship, assigned officer, ward, verified effect, cause, result | Careers, standing, claims on losses |
| Survey and discovery | Site ID, generation, observer, method, revision, confidence, observation tick | Atlas, research, information sales |
| Access, ownership, claim and crisis transitions | Sector or edge, previous and current owner, incident ID, transition tick | Contract revalidation, Atlas, rival planning |
| Agreement, personnel, project and settlement transitions | Stable ID, revision, parties, linked reservations, old and new state, reason | Obligations, sponsor decisions, audit and explanation |

Allocate persisted monotonic IDs for repeatable actions without one. A tick alone cannot distinguish two payments. For split loads credit each delivered lot once, close a trip once and never grant additional trip experience for remainders. A single fact can satisfy distinct objectives, but the same sponsor cannot pay twice for the same obligation. Validate the actor and current assignment when work occurs. Never infer completion from owning an item, selecting a duty or viewing a panel.

Use [EconomyLedger](../../src/FarClaim.Core/EconomyLedger.cs), [RouteRecords](../../src/FarClaim.Core/RouteRecords.cs), [SupplyForecast](../../src/FarClaim.Core/SupplyForecast.cs) and [CareerMilestones](../../src/FarClaim.Core/CareerMilestones.cs) for their existing purposes. Keep per-object progress, short rolling totals, last processed sequences and a bounded explanation history. The ledger and UI caches may roll over. Irreversible entitlements must survive that rollover. Stable order is tick, existing phase priority, stable entity ID, then local sequence.

**Check** Settle two deliveries in one second, split one load, repeat a terminal command, reverse insertion order and save at each boundary. Assert exact quantities, one credit per eligible event and identical digest. Reject negative stock, overflow, stale revision, reused identity and invalid ownership before any side effect.

## 0C Protect saves and make each consequence explainable

**Requires** 0A

[SaveGame](../../src/FarClaim.Core/SaveGame.cs) currently writes v11. Use a new save envelope for the first incompatible change, provisionally v12 if still free. Each independently shipped incompatible phase needs its own forward migration. Preserve old readers' rejection of newer formats. Do not reinterpret a released version. Extend [SaveGenerations](../../src/FarClaim.Core/SaveGenerations.cs), replay command registration, validation and inspect output in the same change as each persisted feature.

- Append stable enum values and IDs. Keep the existing 23 charter positions, earned and settled masks, historical victory, company assets, assignments and sealed proof intact. Give repeatable opportunities their own IDs. Backfill only from provable historical facts. Begin newly measured windows at migration and show collecting history.
- Persist pending work, reservations, owners, timers, generations, pending choices, deterministic seeds and terminal outcomes. Recompute previews, rankings and visibility caches without revealing hidden facts. Reject duplicate ownership, invalid links and forged payouts. Use bounded lists and checked arithmetic. Validate the complete graph before publishing a generation.
- Keep vanilla, demo, mod and Ironman slots isolated. Preserve mod fingerprints and stable module and hull IDs. Unknown later content must fail safely with an actionable explanation. Keep the old generation untouched on failure.
- A quote includes its revision, eligible actor, payer, inputs, route, estimated arrival, consequences, blockers and recovery. The command revalidates authoritative terms before mutating. A changed price or beneficiary requires a new decision. Repeated or failed commands do not charge twice.
- Use shared read models in Desktop. Present the event, cause, affected ship or port, time remaining, likely consequence and one useful action. Link to a prefilled order or quote. Opening the view never commits it. Coalesce duplicate notices and let players delegate ordinary work within explicit budgets, reserves and safe-route limits.
- Extend keyboard, controller, compact layout, reduced-motion, low-flash, accessible announcements and handbook coverage with each slice. Respect paused planning. Keep alerts local to what the player can observe.

**Check** Load old fixtures, migrate, save twice, interrupt writes, corrupt the newest generation and resume. Verify fallback, exact outstanding obligations, no duplicate grants and rejection of newer or incompatible saves. Compare the UI with the command result including a stale quote. See [verification](verification.md) for the per-slice evidence requirements.

## Ownership rules for all five phases

| Resource | Authoritative location | Rule across boundaries |
|---|---|---|
| Credits, premiums, wages, fees | Company, station, civic, rival or explicitly funded escrow account | Move money between named accounts or declare an audited external source or sink. Escrow is unavailable for other offers. |
| Commodity stock | Deposit, market, depot, hold, wreck, work in progress or consumed | Movement debits one owner and credits another. Reservations reduce availability without creating inventory. Preserve priority stock and physical capacity. |
| Research, licenses and intelligence | Design, rights or observation record | Knowledge can be copied only under its rights. A copied report is never a second physical sample or unique artifact. |
| Personnel and passengers | A single roster, workplace, ship, refuge or casualty status | Keep named officers separate from aggregate labor. A person in transit cannot staff either endpoint. |
| Network | Chart lanes, eligible transport edges, radio coverage and territorial adjacency | Evaluate these separately. A shortcut or a sensor report does not make two relays contiguous for ratification. |
| Victory | [Charters](../../src/FarClaim.Core/Charters.cs), [CorridorEvidence](../../src/FarClaim.Core/CorridorEvidence.cs), [CampaignArc](../../src/FarClaim.Core/CampaignArc.cs) | Retain all four paths, crew and tonnage tests, hold erosion, actual tracked delivery or recharge, revocation, grading and historical completion. No new activity directly sets victory. |

## Implementation boundaries and first test owners

Paths below are relative to [Core](../../src/FarClaim.Core), [Desktop](../../src/FarClaim.Desktop) and [Scenarios](../../tests/FarClaim.Scenarios). The proposed records are working names. Keep orchestration in the existing partial campaign. Add a focused file for each new state owner and introduce each command through the existing validation, execution, serialization and replay paths. Player controls and autonomous decisions must call the same legality and quote functions.

| Work | Proposed saved state and primary operations | Existing Core integration | Desktop entry and first regression suite |
|---|---|---|---|
| 1A–1D | Officer service totals by task, origin and bounded memories. File reward, post, train and credit a verified result. | Officers, CaptainCertifications, CharterRewards, Charters, Squadrons | FleetView, FleetCommandView, CharterOffice, LiveryView. CareerProgressionScenarios and FleetCommandScenarios |
| 1E, 2E | Observation with version, tick, observer, scope, certainty and sale rights. Dispatch scout, refresh and license. | RelayTelemetry, SensorKits, FrontierIntelligence, Exploration | AtlasView, StationSensorKits, MiningView. ExpeditionScenarios and CampaignArcScenarios |
| 1F, 5D | Committed trip by typed edge plus service window, charge and linked debit. Quote, queue, depart and complete. | LaneTraffic, WeightedRoutes, RoutePreview, Logistics, Flight, EndgameCrisis | AtlasOrders, RouteRecordView, FleetFuel. FleetOrdersScenarios and ConvoyTruthScenarios |
| 1G, 2A–2D, 2F | Incident, offer, agreement, tranche, policy and escrow reference. Quote, accept, fulfill, dispute, terminate and release. | FactionStanding, RegionalPostings, FreightContracts, RouteRecords, EconomyLedger | CharterDesks, FleetPostings, StationFreight, AtlasStanding. EconomyDepthScenarios and StrategicBoundaryScenarios |
| 3A–3D | Discovery rights, site balances, expedition custody, survivor and claim status. Inspect, commit a choice, contest, recover or abandon. | Exploration, WreckRecovery, DeepSurvey, Boarding, FlagshipTow, FrontierFounding | MiningView, AtlasView, FleetTenderView. MiningScenarios, ShipKillScenarios and FoundingEdgeScenarios |
| 1H, 3E–3G | Lab project, specimen identity, artifact host, licensed recipe and reserved runs. Study, transfer, install, fabricate and hand off. | Exploration, Blueprint, ShipDesigns, SpareParts, YardProjects | WorkshopBlueprints, ShipWorkshop, BlueprintExchange. WorkshopExpansionScenarios and BlueprintScenarios |
| 4A–4F | Regional population and labor accounts, bilateral consumption history, clauses, rights and work commitments. Recruit, negotiate, inspect and settle. | Industry, CivicAccounts, Commerce, StrategicDiplomacy, Rivals, YardSupply | CivicAccountView, AtlasDiplomacy, StationYardCrew, YardWorkView. DiplomacyScenarios and EconomyEndgameScenarios |
| 5A–5G | Active incident, affected batches, passenger manifest, housing hold, recovery project and operating facility. Warn, respond, transport, rebuild and reevaluate. | CorridorCrises, EndgameCrisis, Withdrawal, DepotTenders, CampaignArc | StationsView, AtlasTerritory, FleetCommandView. CampaignArcScenarios, FeatureGapScenarios and ResearchBriefScenarios |

Keep physical simulation work bounded. Run physics only where the current engine already simulates bodies. Evaluate route changes on relevant access or booking events and reuse costs only within a stable snapshot. Update regional histories, sponsor demand and diplomacy on strategic intervals in stable sector order. Schedule slow work across sectors, persist its next due time and invalidate affected quotes immediately on capture, loss or access change. Measure worst cases with every port active. Save no derived caches.

## One settlement traced through the implementation

A posted premium Cell delivery illustrates the ownership boundary. The charter office presents a sponsor's order. Freight reserves the supplier lot, receiver headroom and money once. The carrier picks up the real cargo and inherits its origin and destination. A contracting screen can show a booked arrival without reporting delivered stock.

On unloading, validate deadline, owner, signed terms and receiving space. Apply the transfer and payment, then publish the actual delivered units and responsible captain to the linked job. The job updates the remaining obligation. The career system records experience and any qualification. The route updates margin and volume. The sponsor updates standing and observed supply. Each reader references the same receipt. None of those readers performs another cargo transfer. The next relay update can consume the cell. Only that real event can satisfy a recharge witness.

If a competing delivery removes the original need before dispatch, close the unsold offer. If the player already signed, resolve the guarantee or cancellation clause. If the loaded vessel is destroyed, release the receiving hold and settle insured loss against actual recovery. If an endpoint falls, retain a record of the former owner and resolve return, redirection or compensation under the original terms. Run the same cases with an intervening save.

# Scout report: the Far Claim career as implemented

Scout pass over `src/FarClaim.Core` and the Desktop client, refreshed against HEAD `3e03059` ("feat: rework charters, corridor crises and starter belt placement"). All line references are to the working tree; no code was changed. The only measured timings in this file are the pre-rework ones (seed 41702, recorded 15 Dec 2026 at `HEAD^`); they are **stale** and were not re-run — see §11.

## 1. Start state

| Item | Value | Source |
| --- | --- | --- |
| Player treasury | 265 cr | `src/FarClaim.Core/Campaign.cs:324` |
| Rivals | Meridian, Cinder, Vesper at 3,500 cr each | `Campaign.cs:324` |
| Location | Needle's Wake, only Freehold port | `Campaign.cs:340`, `Catalog.cs:371` |
| Home facilities | Exchange + Shipyard + Relay; depot 20 Ore, 24 Silica, 16 Ice, 26 Alloy, 29 Cells (30 input, 1 Cell consumed by `Establish`); port funds 10,000 | `Campaign.cs:340-341,459-461` |
| Home exchange stock | 8 Ore / 8 Silica / 8 Ice / 8 Alloy / 8 Cells / 4 Relics | `Campaign.cs:461` |
| Home civic fund | `CivilianSpend` 76,000 (other sectors 30,000) | `Campaign.cs:334` |
| Starter ship | Wren rig "Tin Finch", 360 cr / 2 Alloy, 20 t hold, 1 crew, `Catalog.Standard` fit | `Campaign.cs:350-353`, `Catalog.cs:340,358` |
| Starter fuel | 23 | `CampaignState.cs:295` |
| Starter belt | Three rocks placed on clear 650–900 u berths: Ore 20 t r30 g2, Ore 20 t r33 g2, Ice 20 t r36 g3 with 3 trace and five pre-fracture scars | `Campaign.cs:355-386` |
| Corridor proof | Required from the first tick (`Progress.RequiresCorridorProof = true`) | `Campaign.cs:322` |
| World | 12 sectors, 19 lanes, 6 commodities | `Catalog.cs:369-393` |
| Initial relations | Freehold–Meridian Trade; Freehold–Cinder and Freehold–Vesper Neutral; Cinder at war with Meridian and Vesper | `Campaign.cs:328` |
| Starting message | "Wake Check-Out: survey the three starter rocks (Q), then cut, tractor and berth at the Exchange." | `Campaign.cs:387` |

Player faction is always index 0 (`Banner.Freehold`); `Credits` is that faction's balance. The save validates 12 sectors, 4 factions and 6 relation pairs (`SaveGame.cs:349-351`).

## 2. Progression ladder

**Credits.** Repeatable income is exchange sales, freight contracts, fleet haul payouts (`Logistics.cs:593`), regional posting sample pay (`RegionalPostings.cs:158`) and, in optional systems, anomaly salvage (`Exploration.cs:134`). Courier contracts were removed; vassal tribute still exists in core but has no client command (see §3). Charter awards remain the largest single early source.

**Recurring costs now exist** (`EconomyState.cs`, called from `Logistics.cs:38` and `Industry.cs:298`):
- **Crew wages**: 12 cr per crew per cycle (`EconomyState.cs:31,40`). Patrol/Escort duty ships pay every 60 s of on-duty time (`:112-116`); Mine and Haul ships pay at **each delivery** (`EconomyState.cs:44-49`, `Logistics.cs:607`). The flagship is exempt (`EconomyState.cs:46,120`). A Freehold ship whose treasury cannot cover the wage stands down, releases freight/shipment/assault, stashes its order in `UnpaidOrder`, and auto-resumes when paid (`:67-117`). Examples: Kestrel (2 crew) 24 cr per delivery; Keel (6 crew) 72 cr; a Pike escort (3 crew) on patrol 36 cr/min.
- **Facility upkeep**: a Level II+ port that owns a Refinery or Shipyard consumes 1 Alloy + 1 Silica per 120 s from depot stock. Shortfall sets `UpkeepThrottled`, scaling refinery rate, drydock maintenance and repair work by ×0.6 (`EconomyState.cs:126-160`, `Industry.cs:315,396,541`). Level I ports pay nothing, and the credit value of `CycleUpkeep` is never charged — only its `> 0` test is used.
- **Congestion pricing**: `AdjustedBuildPrice` (price × `1 + 0.06n + 0.01n²`) is now live for player and carrier facility builds (`Catalog.cs:72-82`, `Industry.cs:81,118`), so from home's 3 starting facilities the 4th costs ×1.27 list and the 5th ×1.40 (~40% more).
- Relay Cells, lane fuel and cell refuelling as before (§6).

**Charter awards.** 23 charters in 6 branches, earned automatically from live state and filed one at a time (`Charters.cs:45-70`, `:88-187`). Base rewards total **7,365 cr** (first-charter 60→40, second 100→75, "Cash at the Wake" 165→110; all other base values unchanged).

| Branch | Charters | Base rewards (cr) | Shares prerequisite with |
| --- | --- | --- | --- |
| Passage | First echo 40, Weight in the hold 75, Cash at the Wake 110, The rig is yours 115, An extra watch 135 | 475 | chain 0→4 |
| Prospect | New bearings 220, Material memory 280, Long-range prospector 430 | 930 | "First echo" / "New bearings" |
| Transit | Hand off the line 210, Reliable freight 320, A running book 420, Convoy office 580 | 1,530 | 4, 8, 9 |
| Industry | First furnace 240, Warehouse network 340, Slipways 470, The keel laid down 700 | 1,750 | 4, 12, 14 |
| Security | Under your colors 300, Escort season 380, A breach held 460, Freehold corridor 740, The Far Claim 0 | 1,880 | 4, 16; final ← "Freehold corridor" |
| Diplomacy | Mutual charter 300, Borders of the Wake 500 | 800 | 4, 19 |

**Every award now offers two mutually exclusive options** (`CharterRewards.cs:53-82,84-159`): for the 22 monetary awards, cash (base plus dividend, funded as below) or a tangible grant paying 0 cr — a hull blueprint BPO, a named officer, a 3-sweep probe pack, or a hub specialization license; the final award offers two tangible options (a Frigate blueprint or a hub license). The 22 monetary awards' tangible alternatives are three Probes, seven Blueprints, five Hub licenses and seven Officers (`CharterRewards.cs:32-42,63-72`). Cash dividends remain capped at 15% (25% on a branch-closing filing), rate-scaled by civic standing and liquidity and floored by a solvency buffer (`Charters.cs:307-356`).

**New thresholds now gate on optional systems** (`Charters.cs:99-124` with helpers `:611-710`): "New bearings" needs 3 surveyed sectors plus a probe operation/anomaly/intel; "Material memory" 12 t assayed or 8 t relics; "Long-range prospector" a Moon Drill + 90 t + 5 sectors; "Hand off the line" three completed funded freight contracts; "Reliable freight" a limit order or stock-target relay haul; "A running book" 500 cr trade margin; "Convoy office" 250 t delivered; "First furnace" refinery + 6 smelted; "Warehouse network" a Core Depot or hub specialization; "Slipways" a Level II port + 4 hulls; "The keel laid down" a Frigate/Capital at a Level II slipway; "Under your colors" a Named Officer + one relay claim; "Escort season" an Escort-or-larger hull + a repair + **a resolved Corridor Crisis**; "A breach held" a capture, 3 kills, or a won raid; "Mutual charter" a ratified trade treaty; "Borders of the Wake" 4 supplied claims + ≥18 t delivered + a Trade supply quota (bilateral volume ≥ 2,500); "Freehold corridor" 5 fortified supplied sectors with 5 crewed hulls; "The Far Claim" the win (`logs.Won`) and a hold of 180 economy ticks.

**Filing rules.** Reserve is home `CivilianSpend`; home-treasury backing is `FreeFunds(home) − 250` (`Charters.cs:189-194`). Filing picks the earliest affordable award, falls back to the cheapest when the reserve is short, pays from the reserve first and the home port's uncommitted funds second, and rejects with an explicit shortfall (`Charters.cs:198-305`). "Cash at the Wake" still has a dedicated `FileCharter` path offering cash / discounted Far-field array / 5 t spot freight (`WakeAwards.cs:16-46,89-118`), but **no Desktop caller sends `FileCharter`**; in the client the award instead uses the generic two-option tray, so the array/spot-freight choice is core/test-only.

**Modules / refits.** 8 slots, 27 module specs priced 75–655 cr (`Catalog.cs:307-336`, `Domain.cs:24-32`). Trade-in is 25/30/35% by yard level I/II/III; power draw must fit the core and a hold cut cannot strand cargo (`Commerce.cs:758-790`). Undo entries are written on fit (`Commerce.cs:808`).

**Hulls.** Six hulls (`Catalog.cs:340-345`): Wren 360, Kestrel 570, Tern 770, Pike 960, Stave 1,660, Keel 2,950 cr plus alloy/cell kits. Two commissioning paths remain: `BuyShip` (`Commerce.cs:820`) and `QueueYardHull`/`YardProjects` work-time builds (one project per yard, level gates by hull). No player fleet cap below the 320-ship world registry.

**Station growth.** 6 facilities, 250–650 cr list (`Catalog.cs:350-355`) now congestion-priced (§2). Ports go to Level III with `Alloy = l·9 + (l−1)²·3`, `Cells = l·4 + (l−1)²·2`, `cr = 480·l + (l−1)²·140` (`Industry.cs:29-43`). Capacity grows 365+110·level (+400 depot), market 147+32·level (+110), quota 20+6·level (+15) (`CampaignState.cs:194-196`).

## 3. Economy

**Commodities and base prices.** Ore 15, Silica 20, Ice 12, Alloy 39, Cells 26, Relics 68 (`Catalog.cs:901-910`).

**Market mechanics.** Exchange orders are single conserving transactions (`Commerce.cs:525-586`), unit price walks a marginal curve inside the order, scarcity is a bounded ratio to a per-port target, a value-chain multiplier couples Ore→Alloy, Ice→Cells and refined goods→feedstock, and order flow adds ±22% with a 90 s half-life. Half-spread is 8% ± level/relation adjustments clamped 4.5–18% with a floor of `Basis/18` (`Commerce.cs:291-296,405`), and round-trip arbitrage is blocked by mirrored midpoints. `MaxOrderUnits = 1000` (`Commerce.cs:25`).

**Relic gate (new).** A Level I exchange refuses relics above **4 t of intake** unless the port is Level II or its owner is a Trade partner of the Freehold (`Commerce.cs:496-508`, `LevelOneRelicQuota` `EconomyState.cs:32`); home starts at 4 t of stock against that gate. Sector primary tables also lost most relics: Relics are now primary only at Lacuna (6) and Sable Verge (9), secondary at The Still (11); Glass Orchard, Morrow Sound and The Sinter no longer list relics (`Catalog.cs:372-381`).

**Supply and demand.** Exchanges run a 6 s cycle: pull depot surplus above reserve up to 3+level per ware, then consume civilian demand — Ore 2+level, Ice 1+level, Silica 1+level, Relics 1–2, Alloy level every other cycle — from `CivilianSpend` (`Industry.cs:457-518`). Under fire, relic and alloy demand pauses; ore/ice/silica continue at confidence-scaled rates (silica floor 0 under fire), and confidence updates asymmetrically. Depot reserves protect strategic stock and yard demand.

**Production.** Refinery: 2 Ore→1 Alloy, 2 Ice→1 Cell at `0.25·level` work/s × hull integrity × thermal band × wear × relay grid × combat × single-line focus × **upkeep factor** (`Industry.cs:334-404`). Shipyard maintenance consumes 1 Cell + 1 Silica per 20 s for 0.35 drydock readiness and wear reduction, also scaled by the upkeep factor (`Industry.cs:306-332`). Onboard plants: Smelter 3 Ore→1 Alloy, Fractionator 2 Ice→1 Cell (`Catalog.cs:328-329`).

**Construction.** Facility builds need depot stock plus congestion-adjusted credits atomically (`Industry.cs:57-162`). A new port requires the flagship inside 450 u of the anchor at ≤110 u/s carrying the kit (`Industry.cs:12-14`).

**Freight Office.** Unchanged: Alloy/Cells only, real receiver deficit, 5–12 t, accessible Exchange ≤4 hops, visited destination; payout purchase + units·(7+3·hops); deadline 26+17·hops s plus approach (`FreightContracts.cs:13-33,59-60`). Rivals sign the same offers once they hold at least 1,300 cr (`Rivals.cs:37-44`).

**Other instruments.** Limit orders (30-sample price history, now written only while a limit order is live — `StrategicDiplomacy.cs:172-186`), moon drills (320 cr), commercial flips, vassal tribute and war-exhaustion status quo exist in core, but **`TriggerCommercialFlip`, `OfferVassalage` and `EnforceStatusQuo` have no Desktop sender**; couriers and claim warrants were deleted. The client-facing war exit is now the Border Ceasefire: 150 cr, 60 s truce, no exhaustion needed, blocks re-declaring war during the truce (`Diplomacy.cs:50-93`, `CorridorCrises.cs:40-41`).

## 4. Factions and diplomacy

Four banners with doctrine tables (`Catalog.cs:361-367`). Rivals share one rule set and run a **12 s** planner slot (`Rivals.cs:5-12`): found relays within fuel reach (the old 3-hop cap is gone), queue hulls while under 13 ships and above `760 − min(180, friction·12)` credits (`Rivals.cs:48`), upgrade ports at 1,800 cr, build a battery at 1,600 cr, sign freight, repair at home, and now prefer neutral anchors pressed against Freehold claims (+12 if Freehold-controlled, +6 adjacent, +4 at friction ≥ 3) (`Rivals.cs:123-151`). Assault target scoring also rises with border friction.

Player `SetRelation` fees are unchanged: Trade 210, Neutral 325, War→Trade 540, declare war 0, up to 25% rebate from trade volume, 30 s envoy cooldown, and a 60 s truce blocks re-declaring war (`Diplomacy.cs:21-47`). Trade posture lowers spread and a war severs shipping/docking. **Border friction** (`CorridorCrises.cs:568-606`) scores foreign sectors adjacent to Freehold space, foreign exchanges undercut by Freehold Alloy/Cell runs, armed Freehold hulls sitting in foreign space, and war (+2); it feeds rival build thresholds, rival expansion bias, raider assault scoring and corridor-crisis concessions.

## 5. Fleet

**Recruitment.** Hire only at an owned or hosted yard, up to `RequiredCrew` (Wren 1, Kestrel 2, Tern 2, Pike 3, Stave 4, Keel 6) (`Commerce.cs:846-890`, `Catalog.cs:340-345`). Signing wage 37 cr base rising to at most ×1.55 as a level-dependent pool (4+4·level) drains, 120 s decay. **Wages now recur**, unlike `HEAD^`.

**Orders.** `Mine`, `Haul`, `Patrol`, `Assault`, `Escort` (optional ward), `Salvage`, `Found`; a crew ship needs full crew before any non-standby order. Mine fills to 75% of capacity (default `ReturnLoad.Standard`) then extracts `CrewCut` t/s (1 t/s Wren; 6 t/s for a default Kestrel, up to 9 with a Bore resonator); Haul books a sale or fills from a depot; lane travel 4–10 s per hop (`Logistics.cs:176-190`; `CrewDesign.cs:40-45`; `ShipTuning.cs:59-63`).

**Fuel.** One fuel per hop, tank 23; crew ships auto-refuel at an accessible port at their policy threshold (10 default), one Cell giving +12 fuel; one Cell can be handed to a stranded ship within 310 u (410 u at a docked berth in an owned port) (`Logistics.cs:151-166`).

**Withdrawal and repair.** Withdraw sends a crew ship to the nearest repair yard through `Approach → Spooling → InLane → AtYard → WaitingForFuel/WaitingForLane → YardLost`, restores the retained order on resume, and refuses resume below 90% hull (`Withdrawal.cs`). Repair costs 1.1 cr per missing hull point × yard × alloy factor **plus 0.5 cr per module-wear point**, and a repair clears module wear (`Commerce.cs:906-960`, `EconomyState.cs:162-171`).

**Ship loss.** Losing the flagship stays a recoverable state (`LastRecovery`, recovery deck).

## 6. Relays, claims and supply lines

A relay is a 570 cr, 9 Alloy, 5 Cell facility. A sector is *supplied* when its port has a relay, positive integrity and `SupplySeconds > 0` (`Industry.cs:614-615`); *uncontested* when `HostileSeconds == 0` (`:617`). A relay eats one Cell from **depot** stock on a 16 s schedule or when ≤2 s remain for 18–20 s of charge (because recharge fires at ≤2 s remaining or on the 16 s mark, each healthy relay burns roughly a Cell per ~16–18 s, ~3.3–3.8/min), with a 12 s recharge cooldown (`Industry.cs:645-690`). Control accrues ~0.75–1.16/s when powered and quiet (level 1–3, hull dependent), falls ~0.54–1.45/s when contested or dark, caps at 22 and flips owner at 16 s (`Industry.cs:619-760`).

Corridor strength is the **largest connected component of supplied, uncontested Freehold sectors** on the lane graph (`Charters.cs:779-908`). A claim is still: build the port, deliver Cells, survive ~16 s.

## 7. Corridor crises (new)

`StepCorridorCrises` runs once per economy tick after rivals (`CampaignExtensions.cs:16`, `CorridorCrises.cs:61-90`). Claims are `max(supplied claims, largest uncontested component)` (`:67`).

| Crisis | Triggers when | Duration | Immediate effect | Ongoing effect | Resolves |
| --- | --- | --- | --- | --- | --- |
| Meridian Tariff Squeeze | claims ≥ 3 | 120 s | none | **none** | at deadline, always "weathered" |
| Cinder Raider Surge | claims ≥ 5 | 120 s | jams the farthest frontier relay, `HostileSeconds` ≥ 12 (16 if Cinder friction ≥ 5) | re-applies `HostileSeconds` ≥ 8 each tick while jammed | at deadline |
| Ratification Stress Test | claims ≥ 7 **and** `CampaignHolds > 0` or won | 300 s | rival set to the highest-friction banner | extra Cell from a relay depot per 24 s per relay (~1.7× base burn, not the advertised 1.5×); no actual contestation | on `Won` or deadline |

Each fires once per tier (`TriggeredMask`, `:92-158`). Two responses (`:269-342`):
- **Tactical Steel** — requires a crewed Escort/Frigate/Capital or a Prism/Stasis gun in a Freehold-held sector (not in transit), or an intact Freehold Battery at a Freehold port (`:396-449`); resolves free.
- **Industrial Leverage** — free if a Trade treaty with the rival has ≥2,500 volume (or Meridian trade ≥1,250 for the Cinder surge, `:327-328,369-376`); else 8 Cells + 4 Alloy from any Freehold port stock holding those (`:330-332,363-367`); else 150 / 180 / 260 cr paid **to the rival** (`:334-341`).

Observation: ignoring the Meridian squeeze costs nothing, and the Stress Test's "contestation push" is text only — the only live pressure on the 180 s hold from crises is Cinder jamming a frontier relay for 120 s and the stress-test Cell burn. There is no dedicated scenario test for corridor crises; only the reference pilot answers one when `ActiveCorridorCrisis` reports unresolved (`tests/FarClaim.Scenarios/Program.cs:517-523`).

## 8. The secondary systems layer and command surface

`Domain.cs` now carries 92 JSON-derived command records (couriers, claim warrants and the four victory-track commands were removed; `Ceasefire`, `ChooseCharterReward` and `RespondToCrisis` added). Several charters now **do** reference formerly optional systems: probe ops, Moon Drill, limit order/stock-target route, Core Depot or Hub specialization, Named Officer, Corridor Crisis, Trade supply quota (2,500 volume) and fortified claims (Battery, hub specialization, Level II port, armed reinforcement, or an armed hull parked in the sector — `Charters.cs:644-710`). Still unreferenced by any of the 23 charters: squadrons, doctrines, relic triumphs, vassals, commercial flips, megastructures and the endgame crisis — the last two are now explicitly **post-ratification** content ("Open Sector"), gated on `State.Progress.Won` (`EndgameCrisis.cs:46-105,139-141`), and their entire tick step early-returns before victory.

Client reachability of core commands: `InstallMoonDrill` (MiningView), `PlaceLimitOrder` (AtlasOrders, StationsView), `SetHubSpecialization`, `LaunchScanProbe`/`ResolveAnomaly` (AtlasOrders), `AssignOfficer` and `RespondToCrisis` (FleetView), `Ceasefire` (AtlasDiplomacy) and `ChooseCharterReward` (CharterOffice) all have Desktop senders. `TriggerCommercialFlip`, `OfferVassalage`, `EnforceStatusQuo`, `FileCharter`, `ClaimContract` and `RatifyVictoryTrack`'s replacement surface (megastructures aside) have no normal client UI control — the standalone capture/replay probe maps `ClaimContract` and `FileCharter` for the scripted opening (`DesktopProbe.cs:2784-2785`), and the reference replay still calls `ClaimContract` (`tests/FarClaim.Scenarios/Pilot.cs:329`) and `TriggerCommercialFlip` (`Program.cs:432`).

## 9. Persistence

JSON save, **version 10**, envelope `{Version, State}`, max 12 MB, atomic write with `.bak` fallback and full-payload validation (`SaveGame.cs:64-65,341-538`). New in this commit: a `Migrate` pass repairs older payloads (arrays and null lists) before validation (`SaveGame.cs:267-286`), and validation now covers strategic and endgame collections (`:288-339,356-358`). Not validated: `CharterRewards`, `CorridorCrises`, `RivalPlannerTick` and the ship wage fields — those load as-is, so a corrupt crisis mask or reward list is accepted.

## 10. Win condition and ending

`AssessCorridor` / `EvaluateVictory` (`Charters.cs:364-376,378-516`): largest uncontested supplied component ≥ 7, ≥ 5 crewed Freehold hulls, ≥ 100 t delivered through fleet orders, and standing from any one of a capture, a raider kill, or 2 trade treaties. While all hold, `CampaignHolds` increments once per economy tick (1/s) toward **180** (`:411`); the stability buffer grows by `0.12 + 0.18·resilience` per second, capped at 3.0 when the corridor has a redundant loop or more than 7 uncontested claims and otherwise 1.0 (`:406-409`), and a marginal breach spends 1.0 of it before decay starts (`:430-456`). Because the economy tick runs once per second (`Campaign.cs:847-852`; `Logistics.cs:50`), the hold is 180 real seconds, shown as `FINAL HOLD n/180S` (`CharterOffice.cs:71-72`). At 180 the win also requires the **corridor proof**: either 2 Cells from a named supplier delivered into a named outlying relay that then recharges, or recharges at two named relays (`CorridorEvidence.cs:10,15-43`). On `Won`, charter 22 is auto-earned and then filed from the office (`Charters.cs:414-422`, `CharterOffice.cs:76-86`).

Caveat checked in the code: although award 22 lists award 21 ("Freehold corridor": 5 fortified supplied sectors) as its prerequisite, `AdvanceCharters` special-cases index 22 and skips the prerequisite check (`Charters.cs:141`), so `Won` auto-earns "The Far Claim" even without "Freehold corridor". `CanFileRatification` (`Charters.cs:196`) and `SettleCharter(finalOnly: true)` (`:198-215`) therefore agree and the filing succeeds; there is no dead-end, but award 22's declared prerequisite is effectively decorative.

There is still no ending sequence: `Won` changes atlas/office captions and unlocks Open Sector megastructures and crises; the simulation keeps running.

## 11. Pacing

Design target remains 1.5–3 min to first sale and 60–120 min to victory. Measured values exist only for `HEAD^` (seed 41702, recorded 15 Dec 2026 per `38-comparison.md:3`): production-led first sale 8.6 s, first crewed Miner 34.6 s, refinery 68.6 s, 16 t of relics from Glass Orchard at 90.9 s, 4 ships 207.9 s, first frontier relay 239.7 s, 7-ship frigates 590.8 s, victory 1,171.6 s (**19.5 min**) with 5,254 cr and 13 Freehold ships; trade-led victory 1,743.5 s (**29.1 min**).

Those numbers are stale after `3e03059`: the hold alone rose 30→180 s, so the hard floor rises to ≈1,321.6 s (22.0 min), and the checked-in reference pilot was reworked to build 3 frigates, mine relics at Lacuna (sector 6, 12 t with assay) and sell at Morrow Sound (sector 4), respond to corridor crises, and force `CommercialInfluence` to 100 before flipping captured sectors rather than only capturing. The pilot harness loops up to 4 waves × 8 blocks of `pilot.Tick(8 * 60)` (480 ticks = 8 s each; ~256 s of holding budget total) (`Program.cs:514-600`). The script has not been re-run here (no build per task instructions), so do not quote 19.5 / 29.1 min as current: treat 19.5 min as a pre-rework baseline and **22.0 min as a floor**, with the realistic figure likely 25–35 min. The gap to the 60–120 min target narrows but is unlikely to close; the binding constraints remain construction materials, lane travel, yard work, crew wages and crisis disruption rather than affordability.

Reference unit economics (unchanged): Wren 360 / 2 Alloy, Kestrel 570 / 4, Tern 770 / 6, Pike 960 / 8+2, Stave 1,660 / 14+5, Keel 2,950 / 25+10; 37 cr base per crew plus 12 cr/crew recurring wages; relay 570 + 9 Alloy + 5 Cells; module refit 75–655 with 25–35% trade-in.

## 12. Notes checked against code

- 01-progression: start treasury 265; module and hull prices match; the 60–120 min victory target is still not met by the reference pilot, and the gap is smaller than at `HEAD^` (hold 180 s, wages, upkeep, congestion pricing, relic gate).
- 04-economy: catalog prices, recipes, facility list, 16 s claim, ~1 Cell/16–18 s relay and the hold structure are implemented; the 80-unit target stock and flat 3 cr spread still are not; station upkeep arrived as a **resource** cost (1 Alloy + 1 Silica/120 s on Level II+ refinery/shipyard) rather than the proposed credit formula.
- 09-progression-depth: selectable filing is now universal (cash vs tangible) through `ChooseCharterReward`; the dedicated Wake array/spot-freight path is orphaned in the client. Regional postings exist and remain outside every charter. Corridor proof is implemented and required (`Campaign.cs:322`).
- 10-economy-depth: shortage forecast, funded yard projects, funded freight contracts implemented; congestion surcharge now live.
- 19-relay-supply: relay eats depot Cells, not the build Cells; unchanged.
- 29-ship-expansion: still no persistent captain qualifications, tender groups or blueprint marketplace.

## 13. Gaps and risks

1. **Two commission, two file, two award paths.** `BuyShip` is instant for credits while `QueueYardHull` imposes work; `ClaimContract` (auto-earliest award, always cash) is used by the reference pilot while the client uses `ChooseCharterReward`; award 2 still has the orphaned `WakeAwards` route with array/spot-freight choices. Which path is canonical is undecided in code.
2. **The final award's prerequisite is bypassed.** `AdvanceCharters` exempts index 22 from prerequisite checks (`Charters.cs:141`), so `Won` earns "The Far Claim" even if award 21 "Freehold corridor" was never earned; the filing works (no dead-end), but the prerequisite text is not enforced.
3. **Crises are decorative in two of three cases.** Meridian Tariff Squeeze has no effect at all; the Ratification Stress Test claims a contestation push that no code applies, and its actual Cell burn is ≈1.7× rather than the advertised 1.5×; both auto-resolve on a timer, so waiting is optimal for the first and cheapest for the rest. Only Cinder jamming bites. There is no test that triggers a crisis directly.
4. **Client command coverage.** Vassals, commercial flips and war-exhaustion status quo have no normal client UI control (only probe/replay/test mappings), yet the reference pilot uses `TriggerCommercialFlip`. A player cannot reproduce the recorded campaign through the UI.
5. **Charters still measure a thin slice.** Squadrons, doctrines, relic triumphs and hub/feeder effects remain outside every charter; the two endgame systems are now post-victory only, which cleanly separates them but also means the pre-victory game never shows megastructures at all.
6. **Economy friction is mild.** 12 cr/crew per 60 s patrol or per mining/haul delivery is a few percent of a load's margin, and maintenance is 1 Alloy + 1 Silica per 120 s — noticeable at scale, not a survival pressure. Level I ports pay no upkeep, so the opening still has no running cost beyond fuel cells.
7. **Save validation has a hole for the new state.** `CharterRewards` (unbounded claim list, freight id list), `CorridorCrises` (masks, target sectors, rival), `RivalPlannerTick` and the EconomyState ship wage fields (`WagesPaid`, `CrewPaySeconds`, `CrewUnpaid`, `UnpaidOrder`) are not checked by `Validate`, unlike the older subsystems.
8. **Crisis state can strand a jam.** `Charter_EnsureJammedRelay` falls back to any frontier relay and `ClearCorridorCrisisJamming` zeroes that sector's `HostileSeconds`, but the jam target is not re-validated on load; an active jam whose relay was lost re-targets on the next tick, which is reasonable but untested.
9. **War is still opt-in and now cheaper to leave.** No AI ever declares war on the player; the cheapest war exit is the 150 cr cease-fire with a 60 s truce, so a peaceful player never sees escorts, batteries, assault or capture except through the Cinder surge.
10. **Rival pressure is faster but still a timer.** 12 s slots instead of 24 s, friction-discounted hull thresholds, fuel-range founding and adjacency bias make rivals contest the corridor; they still never declare war and still cap at 13 hulls.
11. **Onboarding** is still one radio line, the F10 handbook (O toggles the advanced page), state-generated side objectives, and the charter office as the only requirement text. The new charters lean harder on discoverability (Named Officer, Moon Drill, hub specialization, limit order), so the unguided player has more prerequisite surfaces to find.
12. **Small dashboard drifts.** The parity text on the chord row still encodes old thresholds in places (`CharterOffice.cs:221-227` lists 18 t and 4 haul deliveries for awards 8/9, which are now 3 freight contracts and a limit order/stock-target route; the readouts are display-only and misleading).

## Refresh 2026-12-16 (HEAD 3e03059)

Read at HEAD `3e03059`; `git show --stat HEAD` (53 files, +7,269/−1,345) was inspected and the current trees of `Charters.cs`, `CharterRewards.cs`, `CorridorCrises.cs`, `EconomyState.cs`, `Campaign.cs`, `Commerce.cs`, `Industry.cs`, `Logistics.cs`, `Diplomacy.cs`, `Rivals.cs`, `EndgameCrisis.cs`, `SaveGame.cs`, `StrategicDiplomacy.cs`, `WakeAwards.cs`, `CharterOffice.cs` and the scenario harness were read. No build, no test run, no file outside this one touched.

**What changed from the previous version of this report:**
- Added the recurring-cost reality: crew wages (12 cr/crew per 60 s on duty or per mine/haul delivery, with stand-down/unpaid-order handling), Level II+ refinery/shipyard upkeep (1 Alloy + 1 Silica/120 s, ×0.6 throttle), live congestion build pricing, and module-wear overhaul pricing. Removed the old "no salary, upkeep, tax or drain" finding and the "CycleUpkeep / AdjustedBuildPrice are dead code" claim.
- Charter list rewritten: first three rewards cut (60→40, 100→75, 165→110), base total 7,465→7,365; thresholds rewritten, most now gated by helper checks (probe operation, Moon Drill, limit order/stock-target route, Core Depot/Hub specialization, Level II port and slipway, Named Officer, corridor crisis, capture/kills, treaty supply quota 2,500, fortified claims); prerequisites relaid out; the "23 charters in 6 branches" table corrected for Security's 5 entries (including the 0 cr final).
- Added the two-option reward system (`CharterRewards.cs`: cash vs blueprint/officer/probe pack/hub license, no cash on tangibles), its offer/blocker rules, and the fact that "Cash at the Wake" is no longer the only award with a choice (and its array/spot-freight route is client-orphaned).
- Added the corridor-crisis section: three named crises, trigger thresholds 3/5/7 claims, durations 120/120/300 s, jamming, extra relay-cell burn, Tactical Steel and Industrial Leverage costs including treaty and quota-hub waivers; documented that only two of the three have live effects and the stress-test burn is ≈1.7×.
- Win/hold section updated from 30 to **180** ticks (180 s), documented the resilience buffer, marginal-breach spend, milestone and hysteresis tiers, and corrected the prerequisite note: `AdvanceCharters` exempts index 22, so the filing does not dead-end and award 22's prerequisite is not enforced.
- Rivals updated to a 12 s cadence, friction-discounted hull threshold, fuel-range founding, adjacency contestation and scoring; border friction documented.
- Diplomacy: added the 150 cr / 60 s Border Ceasefire and its truce lock; noted that `StrategicDiplomacy.cs` shrank (couriers, warrants, vassal/flip commands remain in core but lost client senders); removed the "93 command types incl. four victory tracks" wording — tracks deleted, megastructures/endgame crisis now gated on `Won`.
- Economy: added the 4 t Level I relic intake gate and the removal of relics from Glass Orchard, Morrow Sound and The Sinter; noted the max-order and spread mechanics are intact and re-cited.
- Persistence: version 9→10, `Migrate` added, validation expanded to strategic/endgame, with the remaining gap for `CharterRewards`/`CorridorCrises`.
- Onboarding: starting radio line updated to the Wake Check-Out text; noted `FleetView` crew-pay readouts.
- Pacing: marked the 19.5 / 29.1 min measured figures as pre-rework (`HEAD^`) and did **not** re-measure; stated the 22.0 min floor from the 180 s hold and listed the pilot changes that will push the real value higher. Replaced the "no first-time discovery" boilerplate with the specific new prerequisite surfaces.
- Fixed bogus references from the old version: removed "research/README still says 240" (no such file in this checkout) and any pointer to deleted `StrategicDiplomacy.cs` command handlers.

**Verified dead / unreachable code at this HEAD:**
- `TriggerCommercialFlip`, `OfferVassalage`, `EnforceStatusQuo` (`StrategicDiplomacy.cs`) — no Desktop sender; still tested and still used by the reference pilot (`Program.cs:432`).
- `FileCharter` / `QuoteWakeAward` / `SettleWakeAward` (`WakeAwards.cs`) — no Desktop sender; only `HoldApply`-style probe mapping, scenario tests and `Program.cs:208,237,277` reach it.
- `ClaimContract` → `SettleCharter` (`Campaign.cs:883`, `Charters.cs:198`) — reachable by command, but the client's redeem button emits `ChooseCharterReward` (`CharterOffice.cs:184`), so the duplicate auto-filing path lives only in tests/pilot.
- `EvaluateVictoryTracks`, `VictoryTrack`, `RatifyVictoryTrack` (`EndgameCrisis.cs`) — deleted in this commit (grep clean); do not cite them.
- `CycleUpkeep`'s credit value — computed but never charged; only its positivity test is used.
- No unreferenced method found by name scan in `CharterRewards.cs`, `CorridorCrises.cs` or `EconomyState.cs`; each declared member has a call site.

## Audit 2026-12-16 (HEAD 3e03059)

- Re-read `Campaign.cs`, `CampaignState.cs`, `Catalog.cs`, `Charters.cs`, `CharterRewards.cs`, `CorridorCrises.cs`, `CorridorEvidence.cs`, `EconomyState.cs`, `Commerce.cs`, `Industry.cs`, `Logistics.cs`, `Rivals.cs`, `Diplomacy.cs`, `Withdrawal.cs`, `SaveGame.cs`, `StrategicDiplomacy.cs`, `WakeAwards.cs`, `EndgameCrisis.cs`, `CargoSystems.cs`, `Exploration.cs`, `RegionalPostings.cs`, `FreightContracts.cs`, `CharterOffice.cs`, `FleetView.cs`, `MiningView.cs`, `StationsView.cs`, `AtlasOrders.cs`, `AtlasDiplomacy.cs`, `Domain.cs`, `Pilot.cs`, `Program.cs` and `FeatureGapScenarios.cs`; no build or tests were run in this audit.
- Verified against source: treasury/rivals 265/3,500 (`Campaign.cs:324`), starter belt radii 30/33/36 grades 2/2/3 (`Campaign.cs:355-381`), fuel 23 (`CampaignState.cs:295`), 12 cr/crew wages and 60 s/delivery charging (`EconomyState.cs:31-49,112-116`), 1 Alloy + 1 Silica/120 s upkeep with ×0.6 throttle (`EconomyState.cs:34-37,126-160`), 23 charters totalling 7,365 cr with the three reduced Passage rewards (`Charters.cs:45-70`; old values confirmed via `git show HEAD^:src/FarClaim.Core/Charters.cs`), 180-hold target (`Charters.cs:26,411`), crisis thresholds 3/5/7 and durations 120/120/300 s (`CorridorCrises.cs:67-71,160-165`), crisis concessions 150/180/260 cr and 8 Cells + 4 Alloy (`:322-342`), 92 `JsonDerivedType` records in `Domain.cs`, and save version 10 plus validation ranges (`SaveGame.cs:64,341-538`).
- Corrected: home depot starts at **29 Cells** (the 30 input is reduced by one Cell in `Establish`, `Campaign.cs:460`); the 16 Dec refresh had overwritten the older correct 29 with 30. Congestion pricing on the 5th home facility is ×1.40 (~40%), not ~30% (4th is ×1.27). The `CanFileRatification` dead-end claim was false: `AdvanceCharters` exempts index 22 from its prerequisite (`Charters.cs:141`), so a win auto-earns and files award 22; §10, gap 2 and the refresh bullet now say so. Relay burn is ~1 Cell/16–18 s (~3.3–3.8/min) and control range is ~0.75–1.16/s powered/quiet and ~0.54–1.45/s contested/dark (`Industry.cs:669-681,700-718`). Stress-test extra burn is ~1.7× base, not ~1.8× (`CorridorCrises.cs:42,183-205`; base burn from `Industry.cs:669-681`). The pilot's holding loop is 4 × 8 × 480 ticks (8 s), ~256 s total, not 8 min; it forces `CommercialInfluence` to 100 to flip (`Program.cs:430-432`). Also fixed citation shifts: `Logistics.cs:593` payout, `Commerce.cs:808` undo write, `SaveGame.cs:341-538` Validate, `SaveGame.cs:267-286` Migrate, `Program.cs:432` commercial flip, `Program.cs:208,237,277` FileCharter.
- Tightened thresholds: "New bearings" also needs 3 surveyed sectors; "Escort season" accepts Escort-or-larger; "A breach held" also accepts a won raid; "Borders of the Wake" also needs ≥18 t delivered; award 22's two tangible options and the 22-award tangible counts were stated separately. Kestrel `CrewCut` is 6 t/s with its default SplitBeam (not 6–7); fuel handoff is 310 u or 410 u at a co-berth. Freight rivals need ≥1,300 cr rather than signing "at 1,300 cr". Under fire only relic and alloy demand pauses. `CycleUpkeep` remains positivity-only; validation still ignores `CharterRewards`, `CorridorCrises`, `RivalPlannerTick` and the wage fields. `WakeAwards`, `TriggerCommercialFlip`/`OfferVassalage`/`EnforceStatusQuo` and `ClaimContract` remain test/pilot-only; `EvaluateVictoryTracks`/`RatifyVictoryTrack` are grep-clean.
- Unresolved: the stale `HEAD^` timing figures were not re-run; no external links are cited in this file; `StrategicDiplomacy` courier/warrant deletion and the `F10`/`O` onboarding wording were left as written (F10 and O bindings were confirmed in `InputBindings.cs:96,101`, side-objective wording was not separately audited).

# Scout report: the Far Claim career as implemented

Scout pass over `src/FarClaim.Core` and the Desktop client, checked against the research notebook. All line references are to the working tree; no code was changed. Timings marked **[measured]** come from running the checked-in replay recorder (`tests/FarClaim.Scenarios/Program.cs:131`) at seed 41702.

## 1. Start state

| Item | Value | Source |
| --- | --- | --- |
| Player treasury | 265 cr (research/README still say 240) | `src/FarClaim.Core/Campaign.cs:324` |
| Rivals | Meridian, Cinder, Vesper at 3,500 cr each | `Campaign.cs:324` |
| Location | Needle's Wake, only Freehold port | `Campaign.cs:340`, `Catalog.cs:371` |
| Home facilities | Exchange + Shipyard + Relay; depot stock 20 Ore, 24 Silica, 16 Ice, 26 Alloy, 29 Cells; market stock 8/8/8/8/8/4; port funds 10,000 | `Campaign.cs:340-341`, `:399-401` |
| Home civic fund | `CivilianSpend` 76,000 (other sectors 30,000) | `Campaign.cs:334` |
| Starter ship | Wren rig "Tin Finch", hull 360 cr / 2 Alloy, 20 t hold, 1 crew, full `Catalog.Standard` fit | `Campaign.cs:350-353`, `Catalog.cs:340,358` |
| Starter fuel | 23 | `CampaignState.cs:295` |
| Starter belt | First three rocks fixed: Ore 20 t, Ore 20 t, Ice 20 t, grade 2 | `Campaign.cs:355-364` |
| World | 12 sectors, 19 lanes, 6 commodities | `Catalog.cs:369-393` |
| Initial relations | Freehold–Meridian Trade; Freehold–Cinder and Freehold–Vesper Neutral; Cinder at war with Meridian and Vesper | `Campaign.cs:328` |
| Starting goal | One radio line: "Wake Exchange to Tin Finch. Scan the belt on your bow." | `Campaign.cs:370` |

Player faction is always index 0 (`Banner.Freehold`); `Credits` is that faction's balance (`Campaign.cs:304`). The save validates 12 sectors, 4 factions and 6 relation pairs (`SaveGame.cs:272-274`).

## 2. Progression ladder

**Credits.** Repeatable income is exchange sales, freight contracts, fleet haul shipment payouts (`Logistics.cs:588`), regional posting sample pay (`RegionalPostings.cs:158`), and, in optional systems, 240 cr anomaly salvage (`Exploration.cs:134`), courier rewards and vassal tribute (`StrategicDiplomacy.cs:192-200, 308`). Charter awards are the only other source (`Charters.cs:278`). There is no salary, upkeep, tax or per-second drain on the player: the grep for credit debits in `src/FarClaim.Core` returns only one-shot purchases (ships, modules, repairs, crew fees, construction, diplomacy fees, probes, officers, warrants). `Catalog.FacilitySpec.CycleUpkeep` and `AdjustedBuildPrice` (`Catalog.cs:72-92`) have no caller anywhere in `src/` — station upkeep and congestion surcharge are dead code.

**Charter awards.** 23 charters in 6 branches, earned automatically from lifetime counters and filed one at a time for credits (`Charters.cs:45-70`, `:88-152`, `:198-305`). Total base reward 7,465 cr. Filing takes the earliest affordable award, pays from Home's `CivilianSpend` first and then port funds (`Charters.cs:271-279`). Dividends up to +15% (single) or +25% (branch-closing) when the reserve has surplus (`Charters.cs:337-352`). Because the home reserve starts at 76,000 and total rewards are 7,465, award funding is not a binding constraint early; civilian consumption draws on the same reserve (`Industry.cs:602`), so a long game can exhaust it and fall back to port funds (`Charters.cs:246-248`, `:271-279`).

| Branch | Charters | Rewards (cr) | Shares prerequisite with |
| --- | --- | --- | --- |
| Passage | First echo 60, Weight in the hold 100, Cash at the Wake 165, The rig is yours 115, An extra watch 135 | 575 | chain 0→4 |
| Prospect | New bearings 220, Material memory 280, Long-range prospector 430 | 930 | "The rig is yours" |
| Transit | Hand off the line 210, Reliable freight 320, A running book 420, Convoy office 580 | 1,530 | "An extra watch" |
| Industry | First furnace 240, Warehouse network 340, Slipways 470, The keel laid down 700 | 1,750 | "An extra watch" |
| Security | Under your colors 300, Escort season 380, A breach held 460, Freehold corridor 740 | 1,880 | "An extra watch" |
| Diplomacy | Mutual charter 300, Borders of the Wake 500 | 800 | "An extra watch" |
| Final | The Far Claim (index 22), 0 cr | 0 | "Freehold corridor" |

Thresholds: 8 t collected, 12 t sold, 1 refit, 1 hull + 2 crew, 3 surveyed sectors, 8 relics or 9 trace samples, 90 t + 5 sectors visited, 18 t delivered, 4 haul deliveries, 500 cr trade margin, 210 t delivered, refinery + 6 smelted, depot + 1 field port, 1 port upgrade + 4 hulls, capital hull, 1 relay claim, escort hull + 1 repair, 1 capture or 3 kills, 1 treaty, 4 claims + 2 trade postures, 5 claims + 5 crewed ships, victory (`Charters.cs:99-124`).

**Cash at the Wake (index 2) is the only award with a choice of use**: cash, a discounted Far-field array, or a 5 t spot-freight lot with a named buyer, at most 12 cr discount (`WakeAwards.cs:12-17`, `:36-86`). The other implementation idea in [09-progression-depth](09-progression-depth.md) — selectable filing for every award — is not in the code.

**Modules / refits.** 8 slots (Drive, Beam, Hold, Core, Scanner, Shield, Gun, Plant), 27 module specs priced 75–655 cr (`Catalog.cs:307-336`, `Domain.cs:24-32`). Refit at a yard subtracts trade-in of the old part at 25/30/35% for yard level I/II/III, requires power draw ≤ core rating, and rejects a hold reduction that would strand cargo (`Commerce.cs:753-783`). Every purchase writes an undo entry (`Commerce.cs:801`; `UndoRefit` at `Domain.cs:764`). Two module pages: the six post-launch tools (`ForkCutter`…`ShieldLeech`, 285–465 cr) sit beside the base kit (`Catalog.cs:330-335`). `ShipTuning` adds free trim options (drive/economy/sprint, optics, power bus) that cost only mass/draw (`ShipTuning.cs:20-56`).

**Hulls.** Six hulls (`Catalog.cs:340-345`). Commissioning needs a yard with the materials in its depot plus the player's credits (`Commerce.cs:829-830`). Two paths exist: `Commission` pays and launches instantly (`Commerce.cs:813-836`), and `QueueHull` opens a yard project with a work target — Rig 18, Miner 30, Hauler 68, Escort 84, Frigate 138, Capital 240 work units at 4–12/s depending on drydock readiness (`YardProjects.cs:63-66`, `:99-100`), i.e. roughly 2–8 s for a Rig or Miner and 12–60 s for a Frigate/Capital when stocked. One project per yard (`Commerce.cs:820`); frigates need a level II yard, capitals level III (`Commerce.cs:822`).

**Fleet size.** No player cap below the 320-ship world registry (`Campaign.cs:31`). Charters require one commissioned hull + 2 crew for "An extra watch", four hulls for "Slipways", a capital for "The keel laid down", and five crewed ships for the final claim.

**Station growth.** 6 facilities priced 250–650 cr plus 4–10 Alloy and 1–5 Cells (`Catalog.cs:350-355`); ports go to level III, with upgrade cost `Alloy = l*9 + (l-1)²*3`, `Cells = l*4 + (l-1)²*2`, `cr = 480*l + (l-1)²*140` (`Industry.cs:29-43`). Capacity grows 365+110·level (+400 depot), market 147+32·level (+110), quota 20+6·level (+15) (`CampaignState.cs:194-196`).

## 3. Economy

**Commodities and base prices.** Ore 15, Silica 20, Ice 12, Alloy 39, Cells 26, Relics 68 (`Catalog.cs:901-910`).

**Market mechanics.** Exchange trades are one transaction that moves credits and cargo between faction and port with conservation checks (`Commerce.cs:518-586`): unit price walks a marginal curve inside one order (`:227-259`), scarcity is a bounded ratio to a per-port target stock (`:303-365`), a value-chain multiplier couples Ore→Alloy and Ice→Cells and refined goods→feedstock (`:367-403`), and order flow adds ±22% with a 90 s half-life (`:26`, `:275`). Half-spread is 8% ± level/relation adjustments, clamped 4.5–18%, with a minimum of `Basis/18` (`:405-425`). Round-trip arbitrage is prevented by evaluating buy and sell at mirrored midpoints (`:266-272`). Buying cannot exceed port stock, hold space or faction credits; selling cannot exceed port storage (`MarketIntake`) or free port funds (`Commerce.cs:536-563`), including funds reserved by inbound shipments (`:503-516`).

**Storage and quotas.** Exchange and depot stock are separate pools (`Port.Stock`, `Port.MarketStock`), with the exchange quota per commodity at 26 t at home level I — a 20 t ore dump is partly blocked until civilian demand drains it (`Commerce.cs:496-501`, `CampaignState.cs:194-197`). Selling respects `MaxOrderUnits = 1000` (`Commerce.cs:25`).

**Supply and demand.** Every exchange runs a 6 s cycle: it pulls surplus depot stock to market up to 3+level per ware above a reserve, then consumes civilian demand — Ore 2+level, Ice 1+level, Silica 1+level per cycle scaled by civic confidence, Relics 1–2, Alloy level every other cycle — paid from `CivilianSpend` (`Industry.cs:463-512`, `:579-606`). Demand shuts off under fire, and confidence updates asymmetrically (`:493-512`, `:761-780`). Depot reserves protect strategic stock and yard demand (`SupplyForecast.cs:24-36`). Forecasts expose 12×5 s buckets, inbound, ETA, depletion and a shortfall condition (`SupplyForecast.cs:59-115`).

**Production.** A refinery converts 2 Ore→1 Alloy and 2 Ice→1 Cell at 0.25·level work/s scaled by hull integrity, furnace thermal band (0.45–1.15×), industrial wear, relay grid (+10%), combat (0.68×) and single-line focus (+25%) (`Industry.cs:357-404`). Output cap 105+20·level (`Industry.cs:810`). Wear accumulates per batch and is cleared by idle time and shipyard maintenance; maintenance consumes 1 Cell + 1 Silica per 20 s and restores 0.35 drydock readiness (`Industry.cs:303-327`, `:444-449`). Onboard plants are portable versions: Smelter 3 Ore→1 Alloy, Fractionator 2 Ice→1 Cell, 7/13/30 heat depending on tune (`Commerce.cs:733-745`, `Catalog.cs:328-329`).

**Construction.** A facility needs both warehouse stock and matching credits atomically (`Industry.cs:120-162`). A new port (no existing station) needs the flagship inside 450 u of the anchor at ≤110 u/s carrying the kit (`Industry.cs:12-14`, `:57-97`).

**Freight Office.** Offers are generated only for Alloy and Cells, from a real receiver deficit (awaiting yard funding, or a relay at ≤4 s supply), 5–12 t, from an accessible Exchange ≤4 hops, requiring the destination to have been visited by the player (`FreightContracts.cs:13-33`). Payout is purchase + units·(7+3·hops); deadline 26+17·hops s plus approach time (`:30-32`, `:59-60`). Signing reserves supplier stock, deducts the receiver's payout and the carrier's purchase price; pickup and delivery each settle once; expiry, access loss and vessel loss release everything (`:44-62`, `:107-162`). Validation in the save enforces 5–12 t, 26–94 s (`:190-193`). Rivals list and sign the same offers once they have 1,300 cr (`Rivals.cs:41-48`).

**Other market instruments.** Limit orders (buy/sell at a limit price, 30-sample history), collateral couriers (5 t, 60 cr reward, 150 cr escrow), moon drills (320 cr), claim warrants (120 cr), vassal tribute, commercial flips, and war-exhaustion truces exist in `StrategicDiplomacy.cs:44-48, 60-215, 250-300` and are reachable from the Command deck.

## 4. Factions and diplomacy

Four banners with doctrine tables for trade spread, industrial yield, aggression, survey reach, raiding and defence (`Catalog.cs:361-367`, `:1048-1061`). Freehold and rivals share one rule set; rivals run a 24 s planner that builds a relay, queues hulls while under 13 ships and above 760 cr, upgrades ports at 1,800 cr, builds a battery at 1,600 cr, signs the same freight contracts, and repairs at home (`Rivals.cs:5-92`).

Player posture changes are the only source of war or peace with the player: `SetRelation` charges 210 cr for a Trade posture, 325 cr for Neutral, 540 cr for War→Trade and 0 cr to declare war, discounted up to 25% by bilateral trade volume, with a 30 s envoy cooldown (`Diplomacy.cs:28-41`). Nothing in `Rivals.cs` or `Combat.cs` sets a player relation to War; hostility is read strictly from the relation table (`Campaign.cs:664`, `Combat.cs:56`). Trade posture lowers spread (domestic −2%, trade −1.5%, otherwise +2%) and war severs shipping and docking (`Commerce.cs:415-420`, `Diplomacy.cs:49-68`, `Campaign.cs:915`). Acceptance also grants a 25% refund at high trade volume and `Treaties++` (`Commerce.cs:994-995`). Reviewing a posture previews route and market effects before committing (`Diplomacy.cs:44-70`).

## 5. Fleet

**Recruitment.** Hire only at an owned or hosted yard, max `RequiredCrew` (Wren 1, Kestrel 2, Tern 2, Pike 3, Stave 4, Keel 6) (`Commerce.cs:839-889`, `Catalog.cs:340-345`). Cost is a one-time signing wage: 37 cr base rising to at most ×1.55 as recruitment drains a level-dependent labor pool (4+4·level), decaying with a 120 s half-life (`Commerce.cs:26-28`, `:852-866`). **There is no repeated wage payment**: `BaseCrewWage` is used only in `Hire`.

**Orders.** Standing orders are `Mine`, `Haul`, `Patrol`, `Assault`, `Escort` (with optional ward), `Salvage`, `Found` (`Domain.cs:36`, `:540-565`). A crew ship needs full crew before any non-standby order (`Logistics.cs:58-59`). Mine order: fill to 75% of capacity (`CrewDesign.cs:40-45`), travel, then extract `CrewCut` tons per second — `max(1, beamRating/6) + 3 for miners`, so 1 t/s for a Wren and 6–7 t/s for a Kestrel (`ShipTuning.cs:59-62`), then deposit (`Logistics.cs:288-346`). Haul buys at an exchange or fills from a depot and books a sale (`Logistics.cs:90-143`; `Commerce.cs:130-161`). Lane travel is 4–10 s per hop depending on drive and load (`Logistics.cs:185-186`).

**Fuel.** Each hop costs one fuel; tank capacity is 23 (`CampaignState.cs:295`, `Logistics.cs:177`). Crew ships auto-refuel at an accessible port when at or below a policy threshold (10 default, 3 conserve, 12 top-off): one Cell gives +12 fuel (`Logistics.cs:205-217`, `CrewDesign.cs:32-38`). One cell can also be handed to a stranded ship within 310 u (`Logistics.cs:147-162`). This is the only ongoing operating cost in the game, and it is small: a Tern's round trip on a two-hop route burns at most a few cells (26 cr base each).

**Withdrawal and repair.** Withdraw sends a crew ship to the nearest repair yard, requires 2 s spool at the gate, consumes fuel per hop, records the phase (`Approach`, `Spooling`, `InLane`, `AtYard`, `WaitingForFuel`, `WaitingForLane`, `YardLost`), restores the retained order on resume, and refuses resumption below 90% hull (`Withdrawal.cs:35-70`, `:99-158`). Optional auto-resume repairs and resumes (`Withdrawal.cs:110-119`). Repair costs 1.1 cr per missing hull point × yard level factor × alloy availability, and charges Alloy parts only for withdrawals or hosted yards (`Commerce.cs:899-932`).

**Ship loss.** Losing the flagship is a state: `LastRecovery` records the lost ship, sector, refuge and cargo, and a recovery deck acknowledges it (`CampaignState.cs:71`, `:109`, `Domain.cs:910`).

## 6. Relays, claims and supply lines

A relay is one of the 6 facility types (570 cr, 9 Alloy, 5 Cells; `Catalog.cs:355`). A sector is *supplied* when its port has a relay, positive integrity and `SupplySeconds > 0` (`Industry.cs:608-609`); *uncontested* when `HostileSeconds == 0` (`:611`).

Supply comes from physical Cells in the port's **depot** stock, not the market: on a 16 s schedule or when ≤2 s remain, the relay eats 1 Cell and gains 18–20 s of charge (less at low hull), with a 12 s recharge cooldown; damaged relays leak charge (`Industry.cs:640-675`). So a fresh relay needs at least one Cell delivered on top of the 5 Cells spent in the kit, and each claim costs roughly 1 Cell per 18–20 s (~3 cells/min per relay; 7 relays ≈ 21 cells/min ≈ 550 cr/min at base price if bought rather than made).

Control accrues at ~0.8–1.0/s when the relay is powered and quiet, falls at 0.65–1.45/s when contested or dark, and the sector changes owner at 16 s (`Industry.cs:18`, `:694-720`, `:746-754`). Control is capped at 22 (`:19`) and decays to zero when a relay is dark or the station is disabled, with a named cause reported (`:730-743`). Jamming ramps under hostile presence (`:690-692`).

A claim is therefore: build the port (kit in the hold, anchor manoeuvre) → deliver cells → survive ~16 s. Corridor strength for the charter is the **largest connected component of supplied, uncontested Freehold sectors** on the lane graph (`Charters.cs:686-706`, `:759`).

## 7. The secondary systems layer

`Domain.cs` registers 93 command types (`Domain.cs:590-683`). Beyond the critical path, the Command deck (V / F6) exposes six tabs — Tactics & Fleet, Hubs & Officers, Explore & Intel, Diplomacy & Market, Endgame & Galaxy, Mining (`CommandView.cs:6, 21-46`) — containing squadrons, module overheating and repair paste, combined-arms tactics, hub specializations and core depots, named officers with loyalty and a doctrine tree, scan probes and blueprints, relic triumphs, limit orders, moon drills, couriers, crisis events, three megastructure projects, and four alternative victory tracks (`CommandView.cs:56-440`, `EndgameCrisis.cs:33-45`).

None of these is referenced by any of the 23 charters: no threshold in `Charters.cs:99-124` mentions officers, hubs, squadrons, probes, megastructures, crisis, limit orders or the four victory tracks. They are optional content layered on top of the ladder, not steps in it.

## 8. Persistence

JSON save, version 9, envelope `{Version, State}`, max 12 MB (`SaveGame.cs:64`, `:76`). Writes are atomic: a pending file, the previous generation copied to `.bak`, then rename (`:132-166`). Open falls back to `.bak` (`:175-180`). Load validates the full payload (counts, balances, port and ship invariants, proof cargo, yard projects) before activation (`:264-452`). Rejecting a newer version is explicit (`:17`, `:238`). Autosave every 90 s while save protection is clean, skipped when the tick has not moved (`FarClaimGame.cs:245-253`). Replays store per-tick hashes and a final digest (`SaveGame.cs:20-58`).

## 9. Onboarding

There is no scripted tutorial, objective list or gate check. What exists:

- one opening radio message (`Campaign.cs:370`);
- a paused keybind handbook (F10) with three groups, plus an advanced-helm page toggled with O (`PilotHandbook.cs:8-25`);
- context "side objectives" generated from live state: vent heat, refine surplus ore, refuel a relay under 8 s, assign an idle crewed hull (`GalaxyConfig.cs:69-100`);
- the Charter Office, which lists each branch's filed/total count, the "largest supplied group n/7" bar, the hold bar, and each requirement string (`CharterOffice.cs:22-58`);
- an opening replay/guide in README (manual controls table).

New players must therefore read the charter list to infer the critical path.

## 10. Win condition and ending

`AssessCorridor` and `EvaluateVictory` (`Charters.cs:364-420`): largest uncontested connected supplied component ≥ 7 sectors, ≥ 5 crewed ships, `Delivered` ≥ 100 t, and standing from any of one capture, one enemy kill, or 2 trade treaties (`:26-29`, `:392-397`, `:600-607`). The crewed count includes the flagship (`:563-589`), so 4 additional crewed hulls are enough.

While held, `CampaignHolds` increments once per second to a target of 30 (`:411`, `:414`); the UI prints `HOLD n/30` (`CharterOffice.cs:57`). Loss of a marginal condition spends a stability buffer (`:444-456`); otherwise holds decay at 1–4 per second, and collapse resets the corridor witness (`:458-491`). The final gate is a chosen **Corridor proof**: either 2 Cells from a named supplier delivered into a named outlying relay which then actually recharges, or actual recharges at two named relays (`CorridorEvidence.cs:10`, `:69-92`, `:135-143`). On `Won`, charter 22 is auto-earned (`Charters.cs:141`) and must be filed from the charter office (`CharterOffice.cs:57-84`).

There is no ending sequence: `Won` is a flag that changes atlas and office captions (`AtlasView.cs:31`, `CharterOffice.cs:165`) and the simulation keeps running. The four `RatifyVictoryTrack` endings and megastructures in `EndgameCrisis.cs` are a separate parallel condition set.

## 11. Pacing from the numbers

Design targets were 1.5–3 min to first sale and 60–120 min to victory ([01-progression](01-progression.md):17-27). The reference pilot (seed 41702) **[measured]**:

Production-led: first sale 8.6 s (265→887 cr after 16 t Ore plus 60+100+165 cr in the first three charters); first refit 8.6 s; first crewed Miner 34.6 s; refinery 68.6 s; 16 t of Relics from Glass Orchard, one lane hop from home, at 90.9 s (417→1,997 cr, about 81 cr/t); 4 ships 207.9 s; first frontier relay claim 239.7 s; 7-ship frigates 590.8 s (waiting on credits and Alloy); war captures and claims through 921.7 s; victory at 1,171.6 s = **19.5 min** with 5,254 cr and 13 Freehold ships. Full recording 1,283.9 s.

Trade-led (`--trade-led`): Relic sale at 57.1 s (512→2,092 cr), victory at 1,743.5 s = **29.1 min**.

Reading: the money gate is weak and the time gate is physical. 16 t of Ore at home yields ~19 cr/t on the first load (297 cr for 16 t), but 16 t of Relics one lane hop away yields ~81 cr/t (~1,300 cr) — one trip pays for a Miner, crew, and two modules. Charter awards add 325 cr inside the first 9 s, and another 240–700 cr at nearly every step, with essentially unlimited backing. What actually consumes the 15+ minutes between first claim and victory is construction materials, yard work, lane travel for 7 relays and 3+ crewed ships, and the scripted war captures, not affordability.

Unit economics for reference: hull credit costs 360 / 570 / 770 / 960 / 1,660 / 2,950 plus 2 / 4 / 6 / 8+2 / 14+5 / 25+10 Alloy/Cells and 37 cr per crew (`Catalog.cs:340-345`, `Commerce.cs:28`). A Miner with crew is 644 cr + 4 Alloy; a Hauler 844 cr + 6 Alloy; an Escort 1,071 cr + 8 Alloy + 2 Cells. Relay kit 570 cr + 9 Alloy + 5 Cells. Refit prices 75–655 cr with 25–35% trade-in. A cell costs ~26 cr and powers 18–20 s of relay time. A module refit (75–655 cr) costs about one to two Ore loads, or a fraction of one Relic load, at these prices.

## 12. Notes checked against code

- 01-progression: start treasury is 265, not 240; Ore sells at ~19 cr/t, not 12; module and hull prices match the catalog; the 60–120 min victory target is not met by the reference pilot.
- 04-economy: catalog prices, recipes (2 Ore→1 Alloy, 2 Ice→1 Cell), facility prices, 16 s claim, 1 Cell/18–20 s relay and 30-hold structure are implemented; the proposed 80-unit target stock and 3 cr spread are not — actual target stock is per-port/level (36–42 + modifiers) and spread is proportional (`Commerce.cs:303-336, 405-425`); station upkeep proposal is unimplemented.
- 09-progression-depth: selectable award filing exists only for Cash at the Wake (`WakeAwards.cs:12`); regional postings exist (`RegionalPostings.cs`, reachable from Fleet) and are not part of any charter; the corridor proof is implemented as designed.
- 10-economy-depth: shortage forecast, funded yard projects, and funded freight contracts are implemented (`SupplyForecast.cs`, `YardProjects.cs`, `FreightContracts.cs`).
- 19-relay-supply: relay uses depot Cells, not build Cells; the 15 t stock-target haul draft exists in the client (`RelaySupply.cs` referenced in that note).
- 29-ship-expansion: no persistent captain qualifications, tender groups, or online blueprint marketplace; those notes remain proposals.

## 13. Gaps and risks

1. **No recurring costs.** Crew wages are a one-time fee (`Commerce.cs:839-889`); station upkeep is dead code (`Catalog.cs:72-92`). Once a hull is bought and crewed it earns forever for the price of an occasional cell, so the mid-game has no pressure to keep trading.
2. **Relics break the early ladder.** Glass Orchard is one lane hop from home with Relics as its primary, and the home relic market starts at 4 t against a 17 t target (`Catalog.cs:372`, `CampaignState.cs:196`, `Commerce.cs:303-336`). One 16 t load is ~3–5 module purchases at 60–90 s of play.
3. **Charter payouts are not scarce.** 7,465 cr of rewards against a 76,000 cr civic fund and a 10,000 cr home port means "file award" is always available and about a third of all early income (`Charters.cs:271-279`).
4. **Victory is short.** The "30 economy ticks" hold is 30 seconds of `CampaignHolds` (`Charters.cs:411`), the proof is 2 cells (`CorridorEvidence.cs:10`), and standing can be bought with two 210 cr trade postures (`Diplomacy.cs:30-33`) instead of any combat. Reference completion is 19.5 min vs the 60–120 min design target.
5. **War is opt-in.** No AI action ever declares war on the player; only `SetRelation` does (`Commerce.cs:979-1010`; no other writer of `pair.Status`). A peaceful player never sees the combat, escort, battery, assault or capture systems the README describes as part of the corridor.
6. **Combat/capture content is gated behind a deliberate war declaration**, and the reference pilot then has to fight four stations to satisfy "standing" (`Program.cs` PlayFurther, `TakeClaim`).
7. **A second, largely unreferenced game layer.** 93 command types and six command-deck tabs exist (`Domain.cs:590-683`, `CommandView.cs:6`); none appears in the 23 charters. A player following the charter list can finish without discovering officers, hubs, doctrines, probes, limit orders, crisis, megastructures, or the four alternate victory tracks — and nothing in the ladder explains them.
8. **Two commissioning paths.** `Commission` launches instantly for credits+materials (`Commerce.cs:813-836`), while `QueueHull` imposes work (2–60 s, one berth) (`YardProjects.cs:63-100`). The API and the tests use both; whichever the UI exposes becomes the real pacing rule.
9. **`SetRelation` after war is the only exit** and costs 325 cr (Neutral) with a 30 s cooldown, so a player who declares war accidentally has no withdrawal cheaper than 325 cr plus 30 s; `EnforceStatusQuo` requires 100% war exhaustion (`StrategicDiplomacy.cs:88-105`).
10. **No first-time onboarding path.** One radio line, a keybind sheet and implicit side objectives (`Campaign.cs:370`, `PilotHandbook.cs:8-25`, `GalaxyConfig.cs:69-100`); the only requirement text is inside the charter office. The 19-relay-supply note already records a blind player stopping for lack of prerequisites.
11. **Rival pressure is slow and capped.** One hull per 24 s per rival while under 13 ships and above 760 cr; no rival wars on the player (`Rivals.cs:5-58`), so the frontier is effectively a timer rather than an adversary.
12. **Dead design hooks.** `CycleUpkeep`, `AdjustedBuildPrice` are never called; the "bonded storage" and "owned refinery scheduling" ideas from 01/04 have no direct implementation beyond the binary facility flags.
13. **The research notes' worked examples no longer predict the economy.** Starting treasury is 265, not 240 (`Campaign.cs:324`); the example Ore price of 12 ([01-progression](01-progression.md):27) is now a 15 base price plus a large scarcity premium at home (`Commerce.cs:303-365`, `Catalog.cs:901-910`); and Relics at 68 base against a 17 t target stock dominate the early curve.

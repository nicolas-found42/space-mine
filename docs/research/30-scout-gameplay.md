# Scout gameplay: the implemented player loop

Scope: what a player actually does in the shipped simulation (`src/FarClaim.Core`) and client (`src/FarClaim.Desktop`), read from source rather than README. Paths are relative to the repo root. Line citations are to the current checkout.

## 1. Core loop

`mine → collect → dock → sell → refit/expand → hand off to crew`, with the flagship as the only hands-on ship.

- One ship is the flagship (start: `Hull.Rig` named "Tin Finch", `Campaign.cs:350-353`). Everything else is a crew order or a station service.
- Simulation is fixed `60 Hz` (`Campaign.cs:26-27`). Flight, rocks, debris, tactical combat and tenders step every tick (`Campaign.cs:768-784`); economy, charters and fleet orders step once per second (`Campaign.cs:786-792`), plus per-command `AdvanceCharters()` (`Campaign.cs:856`).
- Start state: Freehold treasury `265 cr` (`Campaign.cs:324`); other banners `3500` (`Campaign.cs:324`). Home sector (0) owns `Exchange | Shipyard | Relay` with stock Ore 20, Silica 24, Ice 16, Alloy 26, Cells 30 and 10,000 civic funds (`Campaign.cs:340-341`). Three intro rocks sit at fixed positions with 20 t each, grade 2, two ore and one ice (`Campaign.cs:355-364`).
- World: 12 sectors (`Catalog.cs:393`), 19 lanes (`Catalog.cs:385-391`), four banners (`Domain.cs:20`), 31 seeded rocks per sector (`Campaign.cs:84`, `Campaign.cs:336-337`), max 38 rocks per sector (`Campaign.cs:32`, `Campaign.cs:457`). A drifted rock arrives every ~9 s per sector (`Logistics.cs:21`).
- First-sale gate: the "Cash at the Wake" charter fires at `12 t` sold (`Charters.cs:25`, `Charters.cs:49`). Docking at Home with cargo auto-opens the Station deck to the Exchange page until that threshold is passed (`FarClaimGame.cs:465-467`).

```text
flight (W/A/S/D, Q, R, F, E, J) → hold fills by cut + tractor
  → dock (E inside 146 u, <105 u/s) → sell-hold / Exchange / Store / Refit / Repair / Hire / Build
  → spend credits + materials on modules, hulls, facilities, crew
  → assign a crewed ship an Order (Fleet) so the loop runs without the flagship
```

## 2. Controls (as bound in the client)

Keyboard/mouse are read in `src/FarClaim.Desktop/FarClaimGame.cs:420-443`; command keys at `319-370`; helm extras in `Helm.cs`.

| Input | Effect | Code |
| --- | --- | --- |
| W/S, A/D (or arrows) | thrust, rotate | `FarClaimGame.cs:420-430` |
| Space, S, Down | brake | `FarClaimGame.cs:432` |
| U | reverse thrust | `FarClaimGame.cs:429-430`; reverse is 68 % authority `Flight.cs:39` |
| `,` `.` | strafe left/right | `FarClaimGame.cs:431`; side jets 55 % `Flight.cs:40` |
| L | cycle flight assist Coast→Free→Course | `FarClaimGame.cs:422-428` |
| N (hold) | boost: drains shield, ×3 authority, ×1.5 speed | `Flight.cs:76-82`, `109-112` |
| I (hold) | travel spool 45 ticks (0.75 s): ×2.3 speed, 23 % turn | `Flight.cs:74-75`, `92-113` |
| Backspace (hold) | turn to retro-brake | `FarClaimGame.cs:443`, `Flight.cs:83-85` |
| Q | survey pulse | `FarClaimGame.cs:441`, `Flight.cs:143`, `Scan` `194-224` |
| R / left mouse | cut (bulk) | `FarClaimGame.cs:434-436` |
| Z | precision/trace cut | `FarClaimGame.cs:441`, `Flight.cs:293` |
| T | strip cut (waste, hotter) | `FarClaimGame.cs:442`, `Flight.cs:292-312` |
| X (+ Space) | core pulse | `FarClaimGame.cs:441-442`, `CoreMining.cs:14-88` |
| H | skim ice vapour | `FarClaimGame.cs:442`, `Vapor.cs:40-51` |
| F / right mouse | fire fitted gun | `FarClaimGame.cs:435-437`, `Flight.cs:157`, `Combat.cs:458` |
| Left Shift + mouse | aim/steer toward cursor (mouse steering) | `FarClaimGame.cs:438-439` |
| E | dock / undock | `FarClaimGame.cs:358-362`, `Flight.cs:447-473` |
| J (Shift = together, Ctrl = ready-only) | jump along the locked lane | `FarClaimGame.cs:363-365`, `Flight.cs:475-518` |
| C | select nearest gate | `FarClaimGame.cs:370` |
| Y / G | launch cutter / tender | `FarClaimGame.cs:366-367`, `CargoSystems.cs:49-110` |
| K | run onboard plant | `FarClaimGame.cs:368-369`, `Commerce.cs:718-746` |
| B | cycle power bus | `FarClaimGame.cs:319-320`, `ShipTuning.cs:45-55` |
| P | planning pause (atlas) | `FarClaimGame.cs:339-350` |
| Tab / M | atlas | `FarClaimGame.cs:322` |
| F1 / F2 / F3 / F4 / F6 | cockpit / fleet / charter office / station / command | `FarClaimGame.cs:321-326` |
| V | command deck, Mining tab | `FarClaimGame.cs:327-333` |
| F5 / F8 / F10 | save / restore / handbook | `FarClaimGame.cs:334-337` |
| F7 | open Home defence alert | `FarClaimGame.cs:335` |

Not in README: N, I, L, U, comma/period, Backspace, Y, G, K, B, C, P, V, F6 and the Shift/Ctrl modifiers on J. README's "F5, F8, F10 Save, restore, handbook and settings" is accurate; settings live inside the handbook deck (`FarClaimGame.cs:337-338`).

## 3. Flight and heat

- Mass `= hull+fit mass + cargoTons/2`, floor 1 (`Flight.cs:556-557`). Top speed `= 330 + driveRating×0.85 − mass×0.25`, floor 40 u/s (`Flight.cs:44-47`, `559-560`). Thrust acceleration `= rating × 128 / mass × efficiency` (`Flight.cs:106`, `54`).
- Turn rate `clamp(4.8 − mass/115, 1.6, 4.1)` rad/s and slew `clamp(12×224/mass, 6, 18)` rad/s² (`Flight.cs:60`, `579-580`). Aim-at-point uses a braking P-controller capped by slew (`Flight.cs:582-587`).
- Coasting multiplies velocity by 0.9985 each tick, braking by 0.943 (`Flight.cs:41-42`, `134-135`); above 70 % of top speed prograde thrust saturates and overspeed decays with 0.5 s tau (`Flight.cs:589-607`).
- Heat 0–100 with output efficiency `1 − 0.38·smoothstep((h−80)/20)`, i.e. 0.62 at 100 (`Flight.cs:566-570`). Efficiency scales thrust, beam flux (cut rate), shield recharge and scan range (`Flight.cs:114`, `198`, `230`, `296`).
- Radiator cooling scales as absolute temperature^4, `T = 1 + 0.25h/100` (`Flight.cs:572-577`); base cooling 15/s in flight, 38/s docked, plus module `AddedCooling` (`Flight.cs:69`, `162-184`).
- Shield recharges at 5.6/s in flight or 16/s docked × trickle/surge curve × efficiency × tuning/rig multipliers, costing 0.2 heat per point, after `ShieldDelay` (`Flight.cs:167-181`, `528-530`). Taking any shield hit sets a delay of 105–240 ticks (`Combat.cs:624-640`).
- Docking: within `BerthRadius` 146 u and under `MaximumDockSpeed` 105 u/s, in a sector whose port owner is not at war with you (`Campaign.cs:29-30`, `Flight.cs:457-465`, `Campaign.cs:666-667`). Undock places the ship at `heading × 124` (`Flight.cs:453`).
- Jump: only along a connected lane, not docked, off the 160-tick jump cooldown, within `JumpRadius` 182 u of that lane's gate (`Campaign.cs:30`, `Flight.cs:475-488`). Exit speed clamps carried speed into `[105, top]` (`Flight.cs:490-497`, `621-622`); escorts in the wing spend 1 fuel and follow (`Flight.cs:500-513`); destination is marked visited (`Flight.cs:515`).
- Rock contact: Coulomb friction 0.3, damage `= (v/19)(mass/224)(v/200)` above 66 u/s (`Flight.cs:541-545`, `609-613`). Playfield is a 2200 u radius circle with a soft wall bounce (`Campaign.cs:28`, `Flight.cs:186-192`).

## 4. Survey, cutting and the rock model

### Survey (Q)
- Range `= scanner rating × tuning (Std 100 %, Deep 135 %, Rapid 70 %) / 100` × heat efficiency, plus 170 u for an Aperture rig (`ShipTuning.cs:38-39`, `Domain.cs:323`), cooldown 80 ticks by default (38 / 126 for Rapid / Deep) (`ShipTuning.cs:40`).
- A rock inside max range but outside heat-faded range, or fully eclipsed by a nearer rock, is reported as skipped (`Flight.cs:194-224`, `624-642`). Scanned state is per rock and feeds `Progress.Surveyed` / `SurveyMask` (`Flight.cs:212-217`).

### Rock / vein model
- Every rock is a 25×25 cell `RockBody` with material-enclosed shape, pitch (cell size), angle and spin, scars (≤16) and intact-grid identity (`RockBody.cs:10-30`, `17-19`, `214-223`). First cut lazily builds the body from the seeded outline (`CampaignState.cs:220-232`).
- Fields: `Material` (Ore, Silica, Ice, Alloy, Cells, Relics; rocks are seeded with a sector's Ore/Trace/Ice), `Grade` 1–4, `Units` 12–48 t, `TraceRemaining` 0–4 t, `Scanned`, `Priority` (crew seam mark), `Fracture`, `AnchorCell`, `NotchTicks` (`CampaignState.cs:205-251`).
- Sector geology: each sector has primary Ore and Trace material (`Catalog.cs:108-112`, `371-382`). Seed rules: altitude (radial band) and frontier hops raise grade and ice odds; depleted belts bias toward primary ore (`Campaign.cs:463-532`). Primary ≈57–62 %, trace 28 %, rest ore or ice (`Campaign.cs:516-532`). Tonnage scales with radius^1.32 × density × grade × jitter (`Campaign.cs:534-550`); trace reserves are seeded on grade ≥3 rocks, with a 35 % chance of 1 t on a grade-2 rock of radius ≥35 (`Campaign.cs:552-559`). One larger `GrowOutcrop` rock per sector at radius 92 (`Campaign.cs:438-453`).
- Hardness `= (4 + grade×2) × material factor` (Ice 0.78, Silica 1.12) (`Fracture.cs:41-44`). Trace material for a rock is `Catalog.Sector(id).Trace` (`CoreMining.cs:135`).

### Cut types (all require `Heat < 94`, beam not burned out, `Flight.cs:144`)
- Beam work per tick `= beamRating × cutting(±) × output × heat-eff × beamFocus(d/reach)`, where `beamFocus = 1.25/(1+(d/reach)²)` (`Flight.cs:296`, `615-619`). Reach: Needle 278, Split 314, Bore 362, Fork 244, Sieve 292, Haul 395 u, tuned by cutter optic (`ShipTuning.cs:32-37`).
- Work multiplier: precision 0.79, scanned 1.22, unscanned 0.83 (`Flight.cs:299`). A cut is reserved at an exposed cell (`rock.Fracture = body.Stress(...)`, `Flight.cs:300`); when `Fracture ≥ hardness` a connected patch is released (`Flight.cs:302`, `ReleaseCut` `CoreMining.cs:126-155`).
- **R bulk**: `2 t` unscanned, `4 t` scanned; chip width 1.85 (Needle), 0.09 (Bore), 2.8 (Split), 2.2 (Haul), 0.76 (Sieve), 0.52 (Fork) (`Flight.cs:304-312`). Fork cutter fires two half-output rays at ±10 u offset, each taking `bulk/2` (`Flight.cs:231-238`, `303-305`, `242`).
- **Z trace (assay)**: only on scanned, trace-bearing rock; removes `3 t` max, of which up to 1 t is trace (2 t with Vein sieve) and 1.31× heat (`Flight.cs:293-306`). Assay counts `Progress.Assayed` (`CoreMining.cs:132`).
- **T strip**: requires scanned rock; removes up to 7 t and converts up to 3 t of the remainder to residue (waste), 1.45× heat (`Flight.cs:292`, `305-312`, `CoreMining.cs:131`).
- **X + Space core pulse** (`CoreMining.cs:14-88`): needs a scanned rock and contact; energy accrues `(32 + beamRating) × power × dt`; holding brake caps energy to the band (`34-36`); a vent at ≥100 loses 4 t and resets (`42-52`). Marked band is `[30+6·grade, +32−4·grade]` (`10-11`). Inside the band a 90-tick split advances (45 ticks to set the first anchor, then pulse again from a second face; a second face >4 cells away shears along the chord, otherwise lifts a cap) (`57-80`, `91-98`). Yield `= 8 + 2·grade` t, trace included, rock grade drops by 1 after a split (`12`, `67-85`). Only a Bore resonator on a large body (`pitch ≥ 4`, `count ≥ 120`) resonates and drives a narrow secondary crack (`8-9`, `78-79`, `106-117`).
- Break velocity: ejection `−axis × 24` (or `53` with Bore) + jitter (`CoreMining.cs:133`); cut chip becomes a `RockBody` flotsam piece with its own motion (`CoreMining.cs:134-153`).
- Skim (H): inside a surveyed ice rock's moving cloud (radius 96 u), under 65 u/s and 70 % heat, holding H adds 1 t ice/s and 14 heat/s from the rock's reserve (`Vapor.cs:7-9`, `35-51`).

## 5. Cargo, tractor and collection

- Hold size `= hull.Cargo + hold-module rating`: hull base 20 / 34 / 60 / 19 / 37 / 66 t and hold modules add 0 / 19 / 32 (`CampaignState.cs:335`, `Catalog.cs:338-346`, `315-317`). Cargo also slows the ship (mass + 0.5 t per cargo ton) (`Flight.cs:556-557`).
- Loose material is `Flotsam` (position, velocity, material, units, ticks left) (`CampaignState.cs:253-266`). Debris lives 3600 ticks (~60 s); the 190-piece cap merges same-material nearest pairs, preserving quantity and averaging momentum (`Campaign.cs:33`, `Flight.cs:345-400`).
- Tractor radius `= 128 u` default (202 Wide, 92 Heavy, +55 Winch rig) (`ShipTuning.cs:41-42`, `Domain.cs:324`). Collection needs: not docked, a clear line to the piece (no rock in between), intake > 0 for that material, within radius, and hold room (`Flight.cs:414-443`). The pull is a critically damped spring in the ship frame at 4/s capped at 384 u/s², scaled down above 4 t (`Flight.cs:419-427`, `548-550`).
- Capture radius depends on baffle: standard 26 u, Fines 48 u for ≤2 t and slow relative speed else 14, Bulk 40 u for heavy/fast else 16 (`CargoSystems.cs:34-39`).
- `CargoSystems` adds a cargo policy: priority material, partition reserving 25/50/100 % of hold for that material (intake honours it), fuel reserve floor, search radius for prospecting, and a launch bay (pod 210 cr, collector 295 cr) (`CargoSystems.cs:5-39`).
- Haul beam: aiming `R` at loose cargo instead of rock steers it into intake range (210 u/s² scaled by pull tuning and 1/√units) (`Flight.cs:251-265`). A beam with no rock contact pushes loose cargo forward (and can damage/heat a hull in the way) (`Flight.cs:266-289`).
- Tenders: cutter (`Y`) takes up to 4 t (2 lean) from an aimed surveyed rock within 620 u (330 lean) for 2 fuel (1 lean), drops to debris collected on return; pod (`G`) takes ≤12 t to a local Freehold depot; both spend 1–2 fuel and flight time (`CargoSystems.cs:49-110`).

## 6. Combat

- Guns (slot Gun): Coil repeater 110 cr, Arc lance 405, Shard volley 330, Prism driver 430, Stasis orb 285, Shield leech 465 (`Catalog.cs:325-335`). Manual fire only needs `FireCooldown == 0` and `Heat < 92` (`Flight.cs:157`); every shot adds `gun.Heat × 0.39` heat and a recoil impulse (`Combat.cs:465`, `496-506`), and cooldown lengthens with heat above 70 (`Combat.cs:463-464`).
- Per-gun profile (cooldown ticks, muzzle u/s, lifetime ticks): ArcLance 34/860/82, Scattergun 28/670/25, Prism 32/600/60, Stasis 26/470/66, Leech 29/740/35, default (Coil) 16/670/54 (`Combat.cs:448-456`).
- Damage `= gun.Rating + hull.GunScale / rounds`; scatter fires 3 pellets at 0.095 rad spread (`Combat.cs:467-481`). Hull gun scale: Rig 7, Miner 9, Hauler 10, Escort 21, Frigate 35, Capital 61 (`Catalog.cs:338-346`, `177`).
- Shots are swept against ships, then against rock and loose cargo (rock/cargo intercepts a shot) (`Combat.cs:536-612`). A hit inside the last 10 ticks of life loses up to 26 % damage (`Combat.cs:583-590`). Shield absorbs first; hull spillover is reduced by armor (`Capital 0.24, Frigate 0.15, Hauler 0.10, else 0.04`) scaled by remaining hull integrity (`Combat.cs:642-656`). Shields also take a fraction of damage as heat and hull hits add heat (`Combat.cs:660`).
- Ship radius: Capital 43, Frigate 33, Hauler 27, others 20 u (`Combat.cs:179-182`).
- Module guns: Prism driver splits after 12 ticks (0.2 s) into two side branches at ±0.18 rad; each gets `damage/3`, the parent keeps the remainder and all three expire together (`Combat.cs:511-526`); Stasis orb multiplies a hit ship/rock/cargo velocity and spin by 0.24 (`Combat.cs:565-573`, `596`, `RockMotion.cs:150`); Shield leech restores the shooter 50 % of shield actually removed from another ship, capped at max shield (`Combat.cs:528-534`, `599-601`).
- Overheat per module: only Drive, Beam, Shield and Gun can be toggled hot; output ×1.45 while hot, building wear 14/s and heat 6/s; wear 100 burns the module out (output 0) and drops the overheat toggle (`Overheating.cs:8-11`, `30-60`, `111-128`). Repair Paste (35 cr per pack at a yard) clears one slot's wear or −50 on all slots (`Overheating.cs:62-108`). Weapon damage types bias matchups: EM ×1.30 vs shields / ×0.85 vs hull, Kinetic ×0.90 / ×1.20, Thermal ×1.10 both (`Overheating.cs:12-28`).
- Away from the flagship's sector, combat is abstracted: protectors (combat-duty ships assigned to the sector) exchange damage every 2–3 s with `Firepower = gun rating + hull gun scale`, matchup, screening, crowding damping; sector `HostileSeconds` rises while fighting (`Combat.cs:763-877`). In the local sector ships fly and aim themselves through `UpdateTactical` (`Combat.cs:184-444`).
- Ship classes and prices: Wren rig 360 (105 HP, 7 slots, 1 crew), Kestrel miner 570 (140 HP, 8 slots, 2 crew), Tern hauler 770 (190 HP, 60 t, 2 crew), Pike escort 960 (225 HP, 3 crew, gun scale 21), Stave frigate 1660 (365 HP, 4 crew, yard level II), Keel capital 2950 (620 HP, 6 crew, yard level III) (`Catalog.cs:338-346`, `Commerce.cs:822-823`). Hulls also cost materials (Alloy, plus Cells for escorts up).
- Flagship death (does not end the campaign): half of loose+packed cargo per material and some alloy are scattered as debris, and the flagship respawns as a loaner "Rescue Wren" rig (standard fit, 1 crew, 23 fuel, docked if a port is accessible) at Home or a nearby accessible port, with a recovery notice the player acknowledges (`Combat.cs:672-695`, `705-762`, `697-703`).
- Station capture: a disabled or captured port flips owner, resets control/supply, and casts off a docked flagship (`Combat.cs:879-907`).

## 7. Crew, fleet orders and automation

- Every non-flagship Freehold ship needs `RequiredCrew` (hull table) aboard; under-crewed ships wait (`Logistics.cs:58-59`, `219-223`). Hire at a service yard for 37 cr base, rising with local labour pressure (`Commerce.cs:839-889`). Ships carry 23 fuel by default; a lane hop costs 1 and a local cell adds 12 (`CampaignState.cs:295`, `Logistics.cs:177`, `211-216`).
- Order is `(Duty, Source, Destination, Material, SettleAtExchange, ProspectNearby, StockTarget, Ward)` (`Domain.cs:540-565`). Duties: Standby, Mine, Haul, Patrol, Assault, Escort, Salvage, Found (`Domain.cs:36`). Orders are set in the Fleet deck (F2) or via assignments; flagship cannot take orders (`Logistics.cs:52-85`).
- Haul needs distinct endpoints; StockTarget is 1–250 t on haul orders only (`Logistics.cs:64-67`).
- Automation, once per second (`Logistics.cs:194-273`):
  - **Mine**: fly to the source sector, pick the richest seam of the ordered material (a `Priority` seam wins), cut `min(units, hold, CrewCut)` per pass directly into the hold, then deliver to the destination port (`Logistics.cs:288-362`, `CrewCut` `ShipTuning.cs:59-63`). `ProspectNearby` with a Survey array lets it sample a posted bulletin or search another reachable belt within its search-hops budget (`Logistics.cs:300-326`, `372-396`).
  - **Haul**: buy from a foreign market or draw owner stock above a floor (4 t, or 10 t alloy/cells), carry, sell or deposit at the destination, honouring `StockTarget` and exchange intake/funds (`Logistics.cs:423-504`). Bookings reserve receiver capacity/funds and expire after 130 s (`Logistics.cs:7`, `544-604`).
  - **Patrol / Escort**: hold or alternate between source and destination every 12 s; Escort with a `Ward` trails that ship (`Logistics.cs:262-286`, `Combat.cs:174-176`). A hull escort screens lanes for pathing (`Logistics.cs:138-145`).
  - **Salvage**: scoop flotsam in the source sector then deliver (`Logistics.cs:606-628`). **Found**: fly to an unport sector and build a relay from cargo cells (`Logistics.cs:630-654`).
  - Movement: BFS lane routing avoids hostile-owned sectors unless `dangerous`; each hop costs 1 fuel and 4–10 s transit (`Logistics.cs:97-136`, `164-186`). Ships refuel +12 for one local cell (`Logistics.cs:205-218`, `147-162`).
- Withdrawals: a crew ship can break off to a shipyard, repair, and resume its retained order (`Withdrawal.cs:8-60`). Postings (Assay tender / Packet carrier) and freight contracts temporarily override an order (`RegionalPostings.cs:23-52`, `FreightContracts.cs:164-172`).
- Squadron templates, fit doctrines, bookmarks and auto-resume withdrawals exist as later-layer commands (`Domain.cs:624-634`, `CampaignState.cs:42-52`).

## 8. Station services (F4, docked)

- Facilities (cost credits + materials): Exchange 280 cr (5 alloy, 2 cells), Refinery 350 (6, 2), Depot 250 (4, 1), Shipyard 650 (10, 4), Battery 430 (7, 3), Claim relay 570 (9, 5) (`Catalog.cs:348-356`). A new facility can be installed at an existing owned port or built at an unowned anchor within 450 u and 110 u/s carrying the kit in the hold (`Industry.cs:57-97`, `99-199`).
- Port level 1–3; upgrade cost `Alloy 9L+3(L−1)², Cells 4L+2(L−1)²` and `480L+140(L−1)²` cr, capped at level III, requires >25 % integrity (`Industry.cs:17-43`, `231-269`).
- **Exchange**: buy/sell any material at marginal stock-based bid/ask with flow pressure, value-chain coupling to refined goods, congestion and working-capital effects; round-trip arbitrage is excluded by midpoint pricing (`Commerce.cs:262-301`, `344-365`). Base prices: Ore 15, Silica 20, Ice 12, Alloy 39, Cells 26, Relics 68 (`Catalog.cs:901-910`). `SellCargo` liquidates the highest-bid material first up to intake and exchange free funds (`Commerce.cs:596-681`).
- **Store**: deposit/withdraw to the Freehold warehouse when docked (`Commerce.cs:683-716`).
- **Refinery**: 2 ore → 1 alloy and 2 ice → 1 cell at a rate of ~`0.25 × level × efficiencies` batches/s, with thermal throttle and wear (`Industry.cs:330-450`, `567-577`).
- **Shipyard**: commission hulls from credits + warehouse materials (frigate needs level II, capital level III, one build at a time) (`Commerce.cs:813-837`); queue hulls (`QueueHull`); hire crew; repair hull at `ceil(damage × 1.1 × yardFactor × alloyFactor)` cr, plus alloy unless the yard is yours (`Commerce.cs:899-953`); refit any module with a 25–35 % trade-in by yard level and slot/power/cargo checks (`Commerce.cs:753-811`). Undo Refit reverses at the yard (`Domain.cs:764`).
- **Onboard plant** (K): Field smelter 3 ore → 1 alloy, Ice fractionator 2 ice → 1 cell; adds heat and is blocked when hot (`Commerce.cs:718-746`; modules `Catalog.cs:328-329`).
- **Battery / Relay**: battery raises port integrity and defends; relay claims and powers a sector from stored flux cells (`CampaignState.cs:198`, `Industry.cs:613-759`). Relay claim needs a port with a powered relay and ≥16 s uncontested control; supply drains, cells recharge it, hostility jams it (`Industry.cs:18`, `613-759`).

## 9. Charters, contracts and missions

- **Charters** are the main mission track: 23 named goals in six branches (Passage, Prospect, Transit, Industry, Security, Diplomacy) with prerequisites and cash rewards (`Charters.cs:7`, `45-70`). They are earned automatically as ledger counters cross thresholds (`Charters.cs:88-152`), then filed at the charter office (F3) against a finite civic reserve (`At(Home).CivilianSpend`, start 76000) and Home treasury (`Charters.cs:189-305`, `Campaign.cs:334`). Filing pays the base reward plus an optional standing/branch dividend, capped by reserve solvency (`Charters.cs:307-356`).
- "Cash at the Wake" (award index 2) can alternatively be taken as a discounted Survey array or 5 t starter freight at Home (`WakeAwards.cs:14-60`).
- **Freight contracts**: Alloy or Cells, 5–12 t, source exchange → destination depot within ≤4 hops; fixed purchase cost and payout `purchase + units×(7+3·hops)`, deadline 26+17·hops seconds; reserved stock and funds at signature (`FreightContracts.cs:13-33`, `44-62`). Loaded deliveries pay on arrival (`FreightContracts.cs:107-144`).
- **Regional postings**: Assay tender (Survey array samples a posted seam) or Packet carrier (Hauler prioritises short relay cell runs); require delivered ≥18 t and a crew with a delivery record (`RegionalPostings.cs:23-52`).
- **Corridor proof (final charter)**: two modes chosen in the charter office Security branch — Frontier Delivery (2 cells from the corridor supplier to the frontier relay, traced while in the hold/depot and witnessed when the relay consumes them) or Reserve Endurance (actual recharges at two named relays) (`CorridorEvidence.cs:3-38`, `83-143`, `CharterOffice.cs:211-251`).
- Other contract-like commands exist for later play: bilateral collateral couriers, moon-drill lifts (24 t/24 s or 60 t/60 s from cells+silica), deep bore deposits, scan-probe sweeps and anomalies (`Domain.cs:847-853`, `MoonMining.cs:5-17`, `DeepSurvey.cs:7`, `Exploration.cs:75-109`, `StrategicDiplomacy.cs:159-205`).

## 10. Win condition (final charter)

`EvaluateVictory` runs once per economy second (`Logistics.cs:49`; `Charters.cs:378-516`):

1. **Hold**: largest uncontested connected supplied Freehold claim cluster ≥7 sectors, ≥5 fully crewed Freehold ships, `Delivered ≥100 t`, and "standing" — at least one of `Defeated > 0`, `Captures > 0`, or `Treaties ≥2` (`Charters.cs:27-30`, `394-397`). A claim counts when the sector controller is Freehold and the relay is supplied (`Charters.cs:591-598`, `Industry.cs:608-611`).
2. **Sustain**: each qualifying evaluation adds `+1` to `CampaignHolds` up to 30; missing the hold erodes it (1–full depending on the gap) and clears the corridor witness when it reaches 0 (`Charters.cs:399-500`). Surplus claims, redundant lanes, extra crewed hulls and treaties build a stability buffer that absorbs one marginal breach (`Charters.cs:404-409`, `444-456`, `651-674`).
3. **Proof**: once holds reach 30, `CorridorCertified()` must pass — the pledged offer's endpoints still sit inside a fully supplied corridor and the witness (2 cells used at the frontier relay, or both recharges) is complete (`Charters.cs:414-421`, `CorridorEvidence.cs:83-89`).
4. `Won = true` flips the ratification state, advances charters, and the final charter ("The Far Claim", index 22, reward 0) is filed for free at the office (`Charters.cs:31`, `69`, `414-421`, `196-214`).

README's "seven connected, defensible claims, five crewed ships, an operating logistics network, and a physical proof" omits the standing requirement (one kill/capture or two trade postures), the 30-second hold counter, and the erosion/buffer rules.

## 11. Known discrepancies: docs vs code

- README says the proof is "chosen at the Security desk"; there is no desk — it is the Security branch of the charter office (F3) (`CharterOffice.cs:85`, `143`, `211-230`).
- `docs/research/23-mining-operations.md` says "The game writes version 8 saves"; `SaveGame.cs:64` writes version **9** (matches `27-rock-fracture.md`).
- `docs/research/01-progression.md` examples use a 240-credit start and 12 cr/t ore; the code starts Freehold at **265 cr** (`Campaign.cs:324`) with Ore base price **15** (`Catalog.cs:903`).
- README's control table omits many bound keys listed in §2 (H skim, N boost, I travel, L assist, U/,/. handling, Y/G tenders, K plant, B bus, P pause, C gate, V mining, F6 command, modifier+J).
- README's F10 "handbook and settings": settings (audio levels, advanced helm) are toggled inside the handbook deck rather than a separate menu (`FarClaimGame.cs:337-338`, `406-408`).
- README says "Docking at a service yard ... F4 → Fittings ... Undo Refit to reverse a purchase at the yard" — correct, but refits/trade-ins only work at a port with an intact Shipyard (`Commerce.cs:748-749`, `Withdrawal.cs:32-33`); a bare exchange port cannot service ships.
- README says Q "scanned rocks reveal their contents and yield more material per cut": true for unit drop (4 vs 2 t) and speed (1.22 vs 0.83), but scanning also gates T (strip), Z and X entirely (`Flight.cs:292-293`, `CoreMining.cs:18`).
- `docs/research/27-rock-fracture.md` describes a "second site over four cells away directs the cut towards the first anchor" — code tests chord length² > `16 × pitch²` (i.e. > 4 cells at that scale) (`CoreMining.cs:91-98`); consistent, but note the first anchor also requires holding inside the pulse band for 45 ticks and the pulse clears between anchors (`CoreMining.cs:57-64`).
- README's "Each ship can carry one of each" module: true for the 7 mandatory slots plus one Plant, but the Wren rig has only 7 slots and cannot take a Plant module (`Commerce.cs:772-773`, `Catalog.cs:340`; plant slot count 8 is on Miner+ hulls).
- Overheat burn-out message says "apply Repair Paste or dock" (`Overheating.cs:125`); docking/`Repair` restores hull only, so wear is actually cleared only by Repair Paste or flagship recovery (`Commerce.cs:934-953`, `Overheating.cs:79-108`, `Combat.cs:742`).
- README's "F5, F8, F10 Save, restore, handbook and settings" lists no separate settings screen; the only in-game options are handbook keys (O advanced helm, Shift+arrows audio levels, `P` pause) (`FarClaimGame.cs:337-349`, `406-408`).

# 38. Far Claim vs comparable games: synthesis

This file condenses the two swarms' output: four code scouts (`30`–`33`) and four market comparisons (`34`–`37`). Sources and per-claim citations live in those files. Everything about Far Claim was read from `src/` at the current checkout; the reference replay numbers were re-run on 15 Dec 2026 (seed 41702, `--record`): victory at 1,171.6 s = 19.5 min.

## Comparable set actually used

- **Mining physics / cutting:** ΔV: Rings of Saturn, Hardspace: Shipbreaker, Deep Rock Galactic, Star Citizen (mining), Elite Dangerous, Dome Keeper, Deep Space Exploitation (`34`, `37`).
- **2D top-down space career:** Endless Sky, Naev, Starsector, Space Pirates and Zombies, Transcendence, Star Valor, Astrox Imperium, Starcom: Nexus (`35`).
- **Large economy / fleet / career:** EVE Online, X4: Foundations, Elite Dangerous, Freelancer, Starsector, Star Trek Online Duty Officer roster, Star Citizen (`36`).
- **Market conversation / recent niche:** ΔV, Avorion, X4, Elite, Star Valor; 2025–26 titles Deep Space Exploitation, No Asteroids, Astronomics, Star Birds, LINTANG, BeltCorp, Star Sand Skimmer, Belt & Burn (`37`).

## 1. What is genuinely different

| Axis | Closest comparable | What Far Claim does differently |
| --- | --- | --- |
| Rock physics | ΔV (damage/ablation chunks), Star Citizen/Elite (energy/threshold fracture), DRG (voxel carve, crumble to dust), Hardspace (authored joints) | Persistent 25×25 cell body per rock; directional cuts of different widths; 16 persistent scars; flood-fill splitting into conserved fragments that inherit spin/velocity and can be recut; Bore resonator two-anchor split; holes are real geometry for beams, flight and line of sight (`31`, `34`). |
| Mining as a system | ΔV (weapon + chunk catch), Elite (charge band) | Heat is a shared hub across thrust, beam flux, shield, scan range; beam output falls as `1.25/(1+(d/reach)²)`; scanned vs unscanned changes speed and yield (1.22/2 t vs 0.83/4 t); Z/trace, T/strip and X+Space core pulse are scan-gated; fork cutter splits rays; haul beam redirects cargo (`30`, `31`). |
| Collection | ΔV excavator/drones, Hardspace grapple/tethers | Loose cargo pieces are bodies under a critically damped tractor spring, gated by line of sight, intake, hold room, 190-piece cap, baffle capture radius, plus physical Haul-beam pull and launched collector/pod tenders (`31`). |
| Command layer | Starsector (fleet/colonies, no route automation), X4 (stations/fleets, 3D), Endless Sky (no fleet orders) | Crewed ships with standing orders (Mine/Haul/Patrol/Assault/Escort/Salvage/Found) consume the same fuel cells, ports and depots the player uses, with 1-hop-per-cell lane travel, withdrawals/repairs, postings and freight contracts (`30`). |
| Win condition | None of the sampled career sandboxes ships with one; Starsector has "no official endgame"; Astrox ended as a sandbox; EV Nova/SPAZ/Starcom end only on story campaigns | Seven connected, uncontested, supplied Freehold claims + five crewed ships + 100 t delivered + standing + a 30-second hold + physical corridor proof (2 cells delivered to a frontier relay or 2 witnessed recharges) (`30`, `33`, `35`, `36`). |
| Economy provenance | Most comps sell abstracted ore | Ore → loose chip → hold → depot → exchange → refinery (2 Ore→1 Alloy, 2 Ice→1 Cell) → relay cells burned per 18–20 s of supply; marginal pricing, quotas, forecasts, freight contracts (`30`, `33`). |

**Market read:** no sampled title combines 2D cell-level rock fracture + physical fragment recovery + an owned supply chain/fleet. Physics games stop at the rock; economy games abstract the rock (`37`). The 2D automated-corporation ask is explicitly unmet in player threads ("white whale"), where answers are Avorion/X4 (3D) or Star Valor (no industry). ΔV is the default 2D answer and has no fleet or industry. Pricing anchor: $9.99 for ΔV / $8.99 Deep Space Exploitation; $15–25 for career games (Starsector, Star Valor, SPAZ, Starcom, Transcendence bundle).

## 2. Where Far Claim differs from the big career games

- **Replayable finite campaign vs open sandbox.** Endless Sky: 8–16 h main story, 100+ h content, moddability; X4/Elite/EVE: no ending; Starsector: deep systems, no endgame; Freelancer: 13 authored missions as tutorial with net-worth gates, then empty sandbox. Far Claim's charter is the only explicit, legible end condition in the sample, but in the reference replay it lands in **19.5 min** (trade-led 29.1 min) versus its own 60–120 min design target (`33`).
- **Physical logistics vs menu/abstract systems.** Starsector/X4/EVE build supply chains from station modules and NPC traders; STO's Duty Roster is menu/timer assignments; EVE skills train offline in real time. Far Claim's crews actually travel (4–10 s/hop), burn cells (12 per cell refuel), and haul physical stock (`30`, `33`, `36`).
- **Onboarding.** Every comparable is criticised for onboarding or grind (X4 Game8 64/100, ΔV steep first hour, Endless Sky debt grind, Naev/Star Valor fleet-UI friction). Far Claim has *only* one radio line, the F10 handbook and the charter office list; there is no scripted tutorial (`33`). This is the biggest parity gap, though the bar is low.
- **Scale.** Cannot match EVE's player economy, X4's ship-by-ship 3D simulation or Elite's galaxy; should not try (`36`). Can match small career framing, compact skill/unlock trees (Starsector's 40 skills / 15 points), guided first hour (Elite 2019 starter, Starsector tutorials), colony-style claims gated by materials (Starsector 1,000 crew etc.), expansion-triggered crises.
- **Design/authored content.** Frontier/Star Citizen/Hardspace production values are out of reach; the market rewards depth and moddability over fidelity (free Endless Sky at 93% / 6.5k reviews, $24.99 Star Valor at 88%, $15 Starsector by reputation). Endless Sky's plugin ecosystem and Starsector's mod support are the long-tail model Far Claim lacks (`35`).

## 3. Physics comparison in one paragraph

Far Claim is a fixed 60 Hz, 2D inertial model: directional thrust (1.0 / 0.68 reverse / 0.55 strafe), mass from hull+fit+payload/2, heat-derived efficiency `1−0.38·smoothstep((h−80)/20)`, T⁴ radiator cooling, shield regen costing heat, swept-ray weapons intercepted by rock/cargo, prism split, stasis ×0.24, shield leech 50%, and a destructible-cell asteroid with two-anchor resonance and fragment conservation (`31`). Only the flagship's sector runs 60 Hz; remote sectors tick at 1 Hz with abstract combat and instant crew cuts. Approximations: single-pass contact, rock-rock restitution 1.36, integer tons, no self-gravity/tides, no sub-cell geometry, dead damage-type multipliers, overheat gun multiplier not applied in `Fire` (`31`). By contrast: ΔV is Newtonian 2D flight with weapon-damage rock ablation and drifting ore chunks; Hardspace is 3D first-person cutting authored parts with tethers/decompression; Star Citizen and Elite are 3D threshold/energy-band fracture minigames; DRG carves voxels and deletes disconnected terrain; Endless Sky/Naev are semi-Newtonian combat with simple asteroid mining (`34`, `35`).

## 4. Design comparison

Far Claim's presentation is a bespoke top-down vector/SDF instrument console: graphite/navy, amber/cyan accents, Barlow Condensed + IBM Plex Mono bitmap atlases, code-drawn 52 glyphs, procedural hulls/stations/rocks, 1440×900 letterboxed canvas; audio is fully synthesized 24 kHz mono (13 cues, 2 loops, no music); restrained juice, reduced-motion setting; no key rebinding, UI scale or gamepad (`32`). The 2D career comps run sprite-based, text/menu-heavy UIs (Endless Sky/Naev), a gritty 2D art identity (Starsector), or an ARPG inventory layer (Star Valor), with fleet-management UI friction as a recurring complaint (`35`). ΔV is the visual/audio craft benchmark (hard-SF 2D, praised soundtrack, 93% of 2,432 reviews); Hardspace/DRG/Star Citizen are 3D productions. Far Claim's main self-consistent weaknesses: four painterly PNG backdrops clash with the flat vector gameplay art (`Exchange.png` doubles as the home station sprite), no shader/antialiasing, no music, and settings that lack the accessibility expectations of 2024–26 releases (`32`).

## 5. Career mode: measured gaps inside Far Claim

The scouts found the career ladder is structurally rich but has a soft middle and shortcuts (`33`):

1. **Pacing:** 19.5 min reference victory vs 60–120 min target; first sale 8.6 s; first crewed hull 34.6 s. Time (construction, travel, claims), not credits, is the binding constraint.
2. **Relic loop:** Glass Orchard is one lane hop from home with Relics as primary; home's relic market starts at 4 t vs a 17 t target; 16 t yields ~1,300 cr at about 90 s — enough for a Miner, crew and modules.
3. **Charters are not scarce:** 23 charters pay 7,465 cr in total against a 76,000 cr civic reserve; awards are filed earliest-affordable with dividends.
4. **No recurring costs:** crew "wage" is a one-time signing fee; `CycleUpkeep` and `AdjustedBuildPrice` have no callers; only fuel/relay cells are ongoing.
5. **War is opt-in:** only `SetRelation` changes player relations; no rival ever declares war; two 210 cr trade postures satisfy "standing" without combat.
6. **A second layer of 93 command types** (officers, hubs, squadrons, probes, crisis, megastructures, four alternative victory tracks) is reachable from the Command deck but referenced by no charter threshold.
7. **Onboarding:** one radio line, a keybind handbook and live side objectives; the win condition is inferable only from the charter list.
8. **Doc drift (reconciled after the Hard-Instrument plan):** README documents the current constants: Freehold starts with 265 cr, save format version is 10, Ore base price is 15 cr, the charter proof choice lives in the charter office's Security branch, and the final charter hold is 180 s. The earlier scout notes below are point-in-time evidence and may still quote the older 240 cr / version 9 figures.

## 6. Positioning summary

- **The pitch that falls out of the evidence:** "ΔV's flying-and-catching plus a 2D corporation game with a campaign that ends" — the cell-level rock (holes you can fly through, fragments that keep identity), physical ore provenance, and a seven-claim charter no sampled competitor offers (`37`).
- **The risks before pitching it:** first-time onboarding is thinner than every comparable's weakest day; a reference playthrough finishes in ~20 min rather than the intended 1–2 h; the early relic market skips the progression ladder; the optional systems layer is unconnected to the ladder; the art/audio layer is below the $9.99 benchmark set by ΔV.
- **Market frame:** $9.99 anchor for 2D rock work; $12.99–14.99 only if the charter/fleet layer is sold as a campaign; demo and festival discovery matter (Deep Space Exploitation's 4,626 units / ~$32k year one shows the solo niche ceiling).

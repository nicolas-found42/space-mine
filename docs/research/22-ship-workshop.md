# Building and testing a mining ship

The [original designer](19-ship-customization.md) already supported six hulls, eight sockets, utility rigs, tuning, livery, presets, a test seam and fleet orders. This pass started from `f7bba1a`. The question was how to build two ships of the same class that look different, make different decisions about cargo and pay for those decisions in handling, fuel and yard costs.

## Try a delivery before buying the equipment

1. Open **F4 → Fittings → Ship Designer**. On Fittings, **Page Down** focuses the designer and **Enter** opens it. Up and Down step through the enabled controls.
2. On a Wren, choose **Library → Pod Carrier**. Inspect the priority and fuel floor in **Cargo Systems**. For this example leave the priority on ore.
3. Open **Trial**. Start at 100 u with bulk ore, grade 2. Switch **No Launch** to **Try Launch at 2 s**. Read the tonnes still aboard, deposited and left in space after six seconds. A launch needs eligible cargo at the two-second mark. The trial consumes no campaign inventory.
4. **Pin Draft**, then try another bay in **Parts → Cargo Systems**. The pin follows that hull until the designer closes. The two runs use the same test settings. Change the distance, feed or grade to test what the design is good at.
5. Use **Save As** to keep a copy. **Fit** installs at a suitable yard. In open space, press **G** to launch the fitted bay. A pod needs a local Freehold depot. Stay in the sector to receive a collector. **F10** shows the launch key.

For a second experiment, start with **Ice Collector**. Select ice in the trial and check whether the cutter can reach the seam before paying for a longer collection range.

## What changed and why

Three research tracks covered industrial decisions, ship identity and the design workflow. The table pairs 17 published examples from six games with the corresponding Far Claim controls. The sources describe particular releases. The right column describes local choices, including numbers chosen for this simulation.

| Published example | Try it in Far Claim |
| --- | --- |
| [ΔV developer notes on baffle stiffness](https://koder.itch.io/dv-rings-of-saturn/devlog/368297/048418-folding-space) connect the intake to low-density ore collection. | **Cargo Systems → Baffle** trades pickup radius for selectivity. Fines favors up to 2 t at up to 90 u/s. Bulk favors heavier or faster fragments. Standard keeps a 26 u radius. |
| [ΔV mineral assignments](https://koder.itch.io/dv-rings-of-saturn/devlog/378600/04986-little-helpers) let players assign minerals to containers. | **Priority** and **Partition** protect a quarter, half or all of the hold for a material during loose pickup. Open preserves the original behavior. Station transfers and booked freight retain their own rules. |
| [ΔV self-returning containers](https://koder.itch.io/dv-rings-of-saturn/devlog/214554/02783-space-cargo) carry detached cargo back to a station. | A **Pod** sends up to 12 t of loose priority cargo to the local depot for two fuel. It cannot divert committed freight or witnessed cells. |
| [ΔV mining companions](https://koder.itch.io/dv-rings-of-saturn/devlog/726970/1492-birds-of-foraging) allow tuning propellant transfer. | A **Collector** fetches up to 8 t from one piece of debris within 620 u for two fuel. Lean reduces that to 4 t within 330 u for one fuel. Lean, Standard and Deep preserve one, four and eight fuel aboard respectively. |
| [Egosoft's X4 manual](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Trading%20And%20Mining) ties automatic mining and sales to captain skill. | **Prospecting** controls the search for alternate mining sites. Local searches one hop, Standard two. Veteran reaches four after three deliveries logged on that ship. A blueprint cannot transfer experience. |
| [No Man's Sky Voyagers](https://www.nomanssky.com/voyagers-update/) lets builders snap decorative and structural pieces together. | **Livery → Details** fits side accessories on two anchors. Match the port side or make an asymmetric hull. These pieces leave the collision shape unchanged. |
| [EVE strategic cruisers](https://www.eveonline.com/news/view/strategic-cruisers-a-new-breed) change shape and properties with their subsystems. | **Rigs** gives equipment distinct silhouettes in the preview and in flight. Look for the reel on the winch and the extended lens rail. |
| [EVE SKINR](https://support.eveonline.com/hc/en-us/articles/14280655446300-Using-SKINR-to-Create-Ship-SKINs) supports moving, rotating, scaling and mirroring patterns. | **Details** controls a decal's shape, color, position, angle, size and symmetry in discrete steps. |
| [EVE heraldry](https://support.eveonline.com/hc/en-us/articles/6807979979036-Heraldry-and-Emblems) displays organization emblems. | **Crew** assigns a wing crest that follows membership. A ship keeps its personal marking when it changes wings. |
| [EVE hull marks](https://support.eveonline.com/hc/en-us/articles/206403789-Killmarks) record accomplishments on the hull. | **Details → Service** displays stripes at 1, 50, 250 and 1,000 t delivered. The registry earns them. Copying the paint cannot award them. |
| [EVE's Svipul](https://www.eveonline.com/news/view/the-republic-strikes-back-the-svipul-tactical-destroyer-and-projectile-changes-in-tiamat) has physically distinct operating modes. | A working radiator spreads its fins when hot. This is a heat-driven visual state, with independent power switches for the two rigs. |
| [EVE fitting simulation](https://eveonline.com/news/view/fitting-simulation-virtual-ship-fitting-in-eve-online) previews module changes on hover and supports offline modules. | Focus or hover a socket in **Parts** to check the next option's power, dry mass and price. Taking a rig offline frees its draw and removes its effect. It still occupies its mount, adds mass and uses calibration. |
| [Cosmoteer's changelog](https://cosmoteer.net/history.html) describes saving a selection of parts as a design. | Under **Library → Manage**, choose sockets for a named part set. **Overlay** applies those sockets and their associated tuning to a compatible draft. A set stores a complete donor design with a selection mask. |
| [Avorion beta 0.28](https://steamcommunity.com/games/445220/announcements/detail/1598143152348481191) describes tags, renaming, material selection, stat categories and edit history. | Search the **Library** by name and filter by hull and tag. Change frame materials, switch between handling and mining readings, and undo or redo draft edits across hull changes. Installed refit undo remains separate. |
| [EVE fitting exchange](https://support.eveonline.com/hc/en-us/articles/213287845-Fitting-Window) supports files and clipboard text. | Export a version 1 `.ship.json` to **Blueprints** beside the save, or copy the design as text. **Import** validates the plan. Ownership, credits, service records, wing membership and salvage unlocks stay with the campaign. |
| [EVE Multibuy](https://eveonline.com/news/view/multibuy-all-the-things) opens a bulk purchase from a fitting or blueprint. | **Orders → Batch Supplies** totals missing alloy and cells. A docked player at a local Freehold yard with an Exchange can buy the shortage at the quoted price. Construction is a separate order. **Select Hulls** narrows a group refit. |
| [StarWright's repair workflow](https://blog.cosmoteer.net/2016/04/starwright-080-user-interface-revamp.html), from the developer of Cosmoteer, separates repairs from proposed changes and supports individual parts. | **Orders → Service** repairs the installed ship without losing the draft. Spend one pack to patch wear across modules or fully restore a chosen component. |

## Compare the costs

**Parts → Frame Materials** offers four choices for each of the bow, spine and stern. The changes add across sections. A carbon bow and ceramic spine together cost 250 cr, add one tonne and add one cooling point.

| Section | Mass change | Cooling change | Extra power | Price |
| --- | ---: | ---: | ---: | ---: |
| Alloy | 0 | 0 | 0 | 0 cr |
| Carbon | −5 t | −1 | 0 | 145 cr |
| Ceramic | +6 t | +2 | 0 | 105 cr |
| Laminate | −2 t | +1 | 4 | 210 cr |

These [six-second trials](../../src/FarClaim.Core/DesignTrial.cs) used a standard Wren with a Flux core and Deep beam, ice priority, grade 1 bulk ice, normal beam and launch enabled. Only the bay and distance changed. The example above uses the Pod Carrier preset and ore, so its readings differ.

| Distance | Bay | Released | Aboard | Delivered | Loose | Fuel spent |
| ---: | --- | ---: | ---: | ---: | ---: | ---: |
| 100 u | Empty | 216 t | 20 t | 0 t | 196 t | 0 |
| 100 u | Pod | 216 t | 20 t | 12 t | 184 t | 2 |
| 180 u | Empty | 192 t | 20 t | 0 t | 172 t | 0 |
| 180 u | Collector | 192 t | 20 t | 0 t | 172 t | 2 |
| 350 u | Empty | 124 t | 0 t | 0 t | 124 t | 0 |
| 350 u | Collector | 124 t | 4 t | 0 t | 120 t | 2 |

The pod made room for another 12 t of ice. At 180 u the normal intake filled the hold before the collector returned. At 350 u the collector recovered material the ship could not reach. The [flight rules](../../src/FarClaim.Core/CargoSystems.cs) allow one tender in flight at a time (`CargoSystems.cs:55`). Undeliverable material returns to space in the original sector. A collector that misses its ship cannot follow it through a gate.

## Verification and limits

- Three researchers compared publisher material using Keenable, TinyFish and web search. Jev 1.14 checked the claims against excerpts. The X4 excerpt established a skill requirement only. The search distances above are Far Claim balance choices. An empty Multibuy excerpt was replaced with CCP's full fitting and blueprint instructions and checked again. The game makes no AI calls for these features.
- At that pass the Release build passed with warnings treated as errors and scenarios increased from 52 to 58 (the HEAD scenario list has 92 entries, `tests/FarClaim.Scenarios/Program.cs:9`). [Cargo scenarios](../../tests/FarClaim.Scenarios/CargoScenarios.cs) cover intake, launches, cargo conservation and the crowded hold. [Blueprint scenarios](../../tests/FarClaim.Scenarios/BlueprintScenarios.cs) cover sharing, partial sets, stale purchases, service and 64 frame combinations on each of six hulls. Eight intentionally broken behaviors triggered failures in an isolated copy. The check counts are historical and were not re-run this pass.
- The [desktop check](../../src/FarClaim.Desktop/WorkshopProbe.cs) exercises keyboard entry, editing, library file exchange, yard actions and flight. The 1280×560 run caught a focus loop. After repair, it and the 820×700, 1024×640 and 1440×900 layouts passed. The opening replay matched after 12 visible actions. A seeded campaign reached victory with a matching replay after 77,633 ticks. These recorded runs predate the 16 Dec refresh and were not re-run.
- Saves now write version 10 (`src/FarClaim.Core/SaveGame.cs:64`), and older versions are migrated on load (`SaveGame.cs:264-286`). At this pass the build wrote version 7, and a version 6 save and its backup loaded and retained their digests after a round trip; that round-trip evidence is historical. Keep old saves if returning to an earlier build. Native clipboard transfer was checked with SDL's dummy video driver. The user's system clipboard was left untouched.
- These checks are automated. They establish repeatability and coverage of specific workflows. They do not establish first-time discovery, human acceptance, long-term economy balance or parity with every feature in the reference games.

**Audit 2026-12-16 (HEAD 3e03059).** Corrected the save-format line from version 7 to HEAD version 10 and made the tender limit precise (one in flight at a time, `CargoSystems.cs:55`). Current claims match source: pod/collector payloads and ranges (`CargoSystems.cs:49-110`), blueprint version 1 and `Blueprints/*.ship.json` exchange (`Blueprint.cs:39-59`; `BlueprintExchange.cs:8-35`), and service stripes at 1/50/250/1,000 t (`Livery.cs:15`). The trial table and desktop/replay counts are recorded measurements from the original pass, not re-run here. All 17 table links resolved; the Jev 1.14 checks are from the original pass and were not repeated.

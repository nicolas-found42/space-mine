# Ship and fleet expansion

This note records published precedents for four additions to Far Claim. The [ship workshop](22-ship-workshop.md) and [fleet endurance](20-fleet-endurance.md) notes describe the related work already documented in the project.

## Published precedents

### Transferable captain qualifications

X4 rates skills on individual crew members. Its manual identifies piloting and morale as captain abilities, says stronger captains unlock additional ship behaviors, and describes crew learning through ship activity. A crew-transfer order exchanges selected crew between two ships. Together these are a precedent for reassigning skilled people to different hulls. [X4 crew manual](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/Objects%20in%20the%20Game%20Universe/Equipment/Crew/?rev=23.1) · [X4 orders manual](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/Objects%20in%20the%20Game%20Universe/Orders%2C%20Behaviours%20and%20Assignments/)

### Simultaneous intersector tender fleets

X4's Advanced AutoMine behavior allows a mining ship to mine and trade within three jumps of its starting sector. No Man's Sky documents real-time frigate missions, interstellar sorties that can ask for advice or on-site intervention, and a patch for multiple fleet missions handing in together. This gives three distinct patterns for tender operations: a bounded operating area, a remote intervention, and individual mission settlement. [X4 orders manual](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/Objects%20in%20the%20Game%20Universe/Orders%2C%20Behaviours%20and%20Assignments/) · [No Man's Sky NEXT](https://www.nomanssky.com/next-update/#freighter-enhancements) · [Orbital](https://www.nomanssky.com/orbital-update/) · [The Abyss](https://www.nomanssky.com/abyss-update/)

### Online blueprint marketplace

Space Engineers saves a player-built grid as a blueprint and provides a publishing flow for Steam Workshop or mod.io. Valve documents an open upload/download model and a curated model whose paid items require persistent ownership tracking and an in-game store. EVE Online documents a game-economy model in which most Tech I originals can be obtained through market sell orders. Originals license unlimited manufacturing runs and copies license a limited number. These sources cover player-authored distribution, platform-managed paid items, and in-game manufacturing rights. [Space Engineers Workshop guide](https://www.spaceengineersgame.com/modding-guides/space-engineers-workshop-guide/) · [Steamworks Workshop](https://partner.steamgames.com/doc/features/workshop) · [EVE Online blueprints](https://support.eveonline.com/hc/en-us/articles/203269951-Blueprints)

### Freeform hull geometry, internal layouts and modular construction

Cosmoteer lets players shape the exterior and floor plan by placing modules such as engines, corridors and crew quarters. No Man's Sky's Voyagers corvettes use snap-together structural and decorative modules. Structural pieces are spent from inventory, and adjacent habitation modules automatically connect with doors. These examples establish player-shaped modular geometry and functional interiors. An arbitrary outline editor remains a Far Claim design choice. [Cosmoteer](https://cosmoteer.net/) · [No Man's Sky Voyagers](https://www.nomanssky.com/voyagers-update/)

## Possible Far Claim applications

- Give each captain a persistent record of certifications and qualifying deliveries. Preview unlocked and suspended orders before transferring the captain, and prevent double assignment.
- Give each tender group a home depot, permitted routes, reserves, and a separate manifest and order log. Demonstrate two groups moving through different sectors on the same campaign clock, with each arrival settled once across a save and reload.
- Let players publish a versioned blueprint with author, compatible parts, and build cost. Import into the designer for validation and trial before fabrication. Decide whether listings trade in in-game currency or simply distribute designs before choosing a payment or ownership model.
- Let the player edit a hull outline or occupied cells independently of the interior plan. Show the same resulting footprint in the trial and campaign. Check that required modules fit, connect, and have clearance, then generate a bill of materials and construction stages.

These remain proposals: at HEAD there is still no persistent captain-certification record, no tender-group structure, and no blueprint marketplace. Named officers (Captain or Station Chief, each with one trait, level, XP and loyalty) can be recruited and assigned to a single ship or owned port, but there is no qualifying-delivery record, transfer workflow or order preview for them. Blueprints are local version-1 `.ship.json` files exchanged through the campaign's `Blueprints` folder.

**Audit 2026-12-16 (HEAD 3e03059).** Reconciled with scout 33: none of the four proposals is shipped. Named officers exist in `src/FarClaim.Core/Officers.cs:14-26,98-142` (no certification/qualification tracking or transfer), tenders remain one in flight at a time (`src/FarClaim.Core/CargoSystems.cs:55`), and blueprint exchange is local-file only (`src/FarClaim.Desktop/BlueprintExchange.cs:8-35`; `src/FarClaim.Core/Blueprint.cs:39-59`). The published-precedent links were checked for resolution only; their claims were not re-verified with Jev this pass.

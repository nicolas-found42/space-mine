# Show the existing routes through an occupied frontier

In the resumed Far Claim checkpoint, Rime Cut had a Vesper port and the Atlas reported that there were no uncharted anchors. The player pressed Page Down to find out how to establish a claim. That shortcut led to trade terms, which correctly said that the port would stay Vesper. The corresponding war review showed the planned routes while the player was berthed at Rime Cut. Kestrel 27 was also using its nearby prospecting order to mine Rime Cut even though its assigned source and destination both remained Needle's Wake.

## Reference mechanics

Egosoft documents two separate conditions for gaining ownership in X4. A completed administrative centre can claim an unowned sector. If the incumbent centre is destroyed, ownership can pass to the next faction with a centre. The map's Manage Plots workflow separately offers a licence decision before planning the build. [Capturing Ships and Sectors](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Capturing%20Ships%20And%20Sectors) · [Station Building and Management](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Station%20Building%20And%20Management)

Paradox gives Stellaris territorial intent its own Claims interface. Its Console Edition diary explains that with the Claim war goal, occupied and claimed systems go to the strongest claimant under a Status Quo peace. That documented rule concerns the stated version and war goal. [Claims design diary](https://forum.paradoxplaza.com/forum/developer-diary/stellaris-dev-diary-93-war-peace-and-claims.1054054) · [War and Starbase Rework](https://forum.paradoxplaza.com/forum/developer-diary/stellaris-console-edition-dev-diary-1-war-and-starbase-rework.1379552)

## Far Claim’s decision

- Keep the port owner and the exhausted-anchor state visible in Claims. Give the player a review action before they choose how to proceed.
- Show the existing capture, relay supply, and hold conditions. A draft may open Fleet with a target and crew selected, or show an actual owned shipyard if the player has no eligible combat crew. The Fleet transmit action and the faction's war confirmation remain separate steps.
- In War review, identify the current berth release and prospective loss of any active alternate mining belt. The existing planned route impacts remain useful for planned endpoints and freight.

At HEAD these choices are implemented, not just proposed. The Claims inspector opens an occupied-claim review showing the port owner, capture conditions, post-capture relay supply and hold requirements, the adjacent Home link (or an isolated-claim warning), a **Draft Fleet Assault** action that opens Fleet with a target and combat hull selected, or the owned shipyard when no combat hull is ready ([occupied-claim review](../../src/FarClaim.Desktop/OccupiedClaim.cs)). The war-terms review lists the berth release and any active prospecting belt that closes on confirmation ([war-terms review](../../src/FarClaim.Desktop/AtlasDiplomacy.cs)).

The reference research used official publisher and developer sources located with Keenable and TinyFish. An independent agent checked the bounded source claims with Jev, and a separate manual review confirmed the specific Stellaris settlement condition after a second Jev check flagged it for review. [Station siege and capture](../../src/FarClaim.Core/StationSieges.cs) · [Relay claim resolution](../../src/FarClaim.Core/Industry.cs) · [Diplomatic route forecast](../../src/FarClaim.Core/Diplomacy.cs) · [Alternate mining belts](../../src/FarClaim.Core/Logistics.cs)

**Audit 2026-12-16 (HEAD 3e03059).** The opening checkpoint is historical playtest evidence. The implemented review paths above match `OccupiedClaim.cs:15-96` and `AtlasDiplomacy.cs:21-222`; the alternate-anchor and isolated-claim flows are exercised by `src/FarClaim.Desktop/DesktopProbe.cs` cases around lines 1420-1457 and 1649-1679. The X4 and Stellaris links were checked for resolution only; their bounded source claims were not re-verified with Jev this pass.

# Fuel information for standing hauls

The veteran agent ended a two-relay campaign session with an operational cell shuttle. They saw the Wren drop from 23 to 18 fuel hops and identified refuelling as the condition they would investigate before depending on the route. In the next session, the disabled manual transfer control led them to buy a cell and plan to meet the Wren. Fleet showed the current tank without identifying the crew’s replenishment rule or the trip cost.

Egosoft exposes automatic resupply policy in Global Orders. The auxiliary’s Storage view identifies needed wares and target amounts, and its Order Queue can show the supply orders that result. The documented service is rearmament and repair. The relevant interface pattern is a named supply source beside the automatic behavior. [X4 Resupply Ships](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4:%20Foundations%20Manual/Resupply%20Ships/)

Frontier’s player guide shows the amount a targeted jump consumes on the main fuel gauge. Its dotted galaxy-map lanes distinguish feasible distances that exceed the fuel aboard. The interface pattern is a journey cost beside the current reserve, with a distinct indication when the reserve falls short. [Elite Dangerous Players Guide, printed pages 31 and 79](https://hosting.zaonce.net/elite/website/assets/ELITE-DANGEROUS-GAME-MANUAL.pdf)

Keenable and TinyFish retrieved first-party material. The Frontier PDF’s relevant excerpts and printed pages were cross-checked against its text. Jev verified the source claims using bounded excerpts. These examples come from the publisher documentation.

In Far Claim, each lane costs one hop. Crew orders attempt to replenish at 10 hops or fewer. At an accessible owned port, one depot cell adds 12 hops. The manual transfer uses a cell available to the flagship and requires a stationary target in the same sector, sufficient tank room and transfer range, with an owned-berth exception. [Crew route and transfer rules](../../src/FarClaim.Core/Logistics.cs)

Fleet and the relay order review now show the round trip when both lanes are accessible. Fleet links to an owned endpoint's current depot stock and explains the condition disabling manual transfer. The number beside the depot is its observed stock. Other consumers can use those cells between visits. The route total is a round trip between the named endpoints. The first arrival can use a separate approach leg. [Fleet fuel display](../../src/FarClaim.Desktop/FleetFuel.cs) · [Relay route review](../../src/FarClaim.Desktop/RelaySupply.cs)

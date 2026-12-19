# Generating a new galaxy

The first 100-sector release used the same twelve inner systems and fixed frontier for every campaign. Rerolling a seed could change a belt without moving its system. New expeditions roll every position, including home. A station can still have a persistent job and name. For example, Wake Exchange serves a different home belt on a different seed.

## What the references support

The [Stellaris galaxy settings](https://stellaris.paradoxwikis.com/Galaxy_settings) separate lane density from guarantees about habitable planets near a start. Far Claim applies that distinction to its own economy. The pilot needs ore and ice for sustained operations, a nearby silica mine and access to a trading partner. A purely random draw can give a good first sale and still strand a fleet during expansion.

[Space Pirates and Zombies](https://store.steampowered.com/app/107200/Space_Pirates_and_Zombies/) describes a persistent, randomly generated galaxy with hundreds of systems and local factions. Its [sequel's deadspace update](https://store.steampowered.com/news/posts?appgroupname=Space+Pirates+and+Zombies+2&appids=252470&enddate=1497473418) describes how map controls shape movement and conflict. Far Claim previews its transit-only systems and keeps a connected set of claimable sites. This lets a player plan a relay corridor before investing in a new depot.

[Red Blob Games' galaxy experiments](https://www.redblobgames.com/x/1812-galaxy-generation/) illustrate why a connected tree can still put nearby stars many jumps apart. We first try short links that connect systems without a common neighbor. This preference does not impose a maximum detour or guarantee a bypass for every bottleneck.

These are design references. The exact Stellaris and SPAZ generators were unavailable. Two research passes covered topology, starting areas, SPAZ generation and variety, save stability, lanes, resources, rivals, map labels and measurement. The second pass used Keenable, TinyFish and Firecrawl. Some source requests hit bot challenges or returned no matching provider. The game-specific tradeoffs below are our own.

## From seed to saved game

1. Sample separated points in chart coordinates. If sampling exhausts its limit, shuffle and jitter a bounded grid. Placement uses its own random stream.
2. Grow a spanning tree with the claimable area first. Add exits to passages and local links, avoiding crossings. Dense spends a larger link budget. Uncharted slots attach after the visible graph is complete.
3. Assign home, starter neighbors and rival port roles to graph vertices. Prefer three exits for home. Rival placement favors separation and room to expand. The security radius controls the security tier. It does not promise immunity from later threats.
4. Shuffle unique two-letter names and vary the biome and resource mix. Each region favors one material. The home belt has both ore and ice. An adjacent site specializes in silica. A third home exit, when available, connects a dedicated ice site.
5. Save the descriptors, positions, actual rocks and links. Version 13 loads this map directly. An older reduced chart keeps its visible set and lane ties. Older full twelve-system saves gain the same historical frontier as before. Reusing the seed alone across future versions does not guarantee an identical chart.

## The same setup at seed 41702

Both captures use 100 sectors, three rival fleets and no deadspace. The archived build at `51ad75d` failed its contrast check on the preview. The isolated capture logged that failure and continued to save the original pixels. The candidate ran the normal contrast check.

![Classic preview with fixed frontier numbers and overlapping labels](media/galaxy-classic.png)

The generated preview shows the home ring, rival ports and two-letter marks. The Atlas displays the highlighted sector's name and minerals above the map.

![Generated preview with a home ring near the center and three red ports](media/galaxy-generated.png)

## What to verify

Run the generated galaxy scenarios and the campaign matrix. The scenarios check size, connectivity, crossing, reproducibility, spacing, actual jumps, old saves, relief history and tactical locks. In a separate sweep of 1,000 full charts (seeds 0–999, alternating density, zero to two passages) the generator produced 441 home names, 139–171 visible links and rival capitals 5–20 jumps from home. All claimable regions connected without passages and no pair of 38 × 49 targets overlapped. These samples do not establish equal win rates or human readability.

The matrix pilots now choose sites using live geology, routes and reserves. The production crew and the trade crew still need to ratify the charter, interrupt and restore a relay, prove the recovery survives reload, and land a hostile hit. A short headless timing batch measures none of those outcomes.

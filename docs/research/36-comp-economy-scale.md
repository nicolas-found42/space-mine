# Larger economy, fleet, and career comparables

Research note, December 2026. Scope: what the big space-economy games do for career/progression structure, onboarding, and end conditions; what a 2D single-player indie can reuse and what it should not attempt. All claims below carry a source link. Steam sentiment is a snapshot from SteamPeaks (dated on each page), not a live count; Starsector and Freelancer are not sold on Steam, and EVE Echoes is mobile-only.

## At a glance

| Game | Career spine | Onboarding | Win condition |
| --- | --- | --- | --- |
| EVE Online | Four career paths (AIR), real-time skill queue, player-driven industry | AIR Career Program + Career Agents + Aura AI guide | None; player-defined |
| EVE Echoes | Streamlined EVE: encounters, passive skill points, idle-friendly | Tutorials + Encounters | None; player-defined |
| X4: Foundations | Plots + missions -> stations -> fleets -> empire | Interactive tutorial, but widely called opaque | None; "Start Small. Command Everything." |
| Elite Dangerous | Missions/ranks -> credits -> ships -> Engineers | Voiced starter experience (2019), training sims | None; open galaxy |
| Freelancer (2003) | 13-mission story with "freetime" net-worth gates | Story campaign doubles as tutorial | Credits and a mid-game ship; story ends, sandbox continues |
| Starsector | Fleet -> skills -> colonies; crises after first colony | Main-menu tutorials + campaign tutorial quest | None; open-ended |
| Star Trek Online | Episodic story arcs + Duty Officer roster/assignments | Level-gated unlocks (Duty Officers at 11) | None; episodic endgame |
| Star Citizen | Alpha sandbox; pledge or earn ships | In-game tutorials/training; alpha rough edges | Not shipped; no defined end |

## EVE Online

- **Career loop.** CCP's AIR Career Program frames the game as four career paths: Explorer (navigation, scanning, hacking), Industrialist (mining, manufacturing, salvaging, trading), Enforcer (PvE combat, missions, Abyssal Deadspace), and Soldier of Fortune (PvP, faction warfare). Players pick a path, track individual goals, earn points, and claim graduation rewards; Aura suggests activities, skill plans, and freelance jobs. Any tracked goal advances whether or not it is the active one. [AIR Career Program support page](https://support.eveonline.com/hc/en-us/articles/5194673685148-AIR-Career-Program) · [CCP launch announcement](https://ccpgames.com/news/2022/eve-onlines-new-player-experience-expands-with-dedicated-career-program)
- **Progression mechanics.** Skills train in real time even while offline, with a queue of up to 150 skills; Alpha clones train at half the rate and can use daily injectors to catch up. [Skill Training](https://support.eveonline.com/hc/en-us/articles/203217062-Skill-Training) · [Everyone Starts Somewhere](https://www.eveonline.com/eve-academy/everyone-starts-somewhere) CCP pairs this with premade Skill Plans for all four academy pathways.
- **Economy scale.** CCP tunes the economy top-down: its *From Extraction to Production* update doubled ore and ice quantities, doubled moon extraction, added gas/ice holds, and rebalanced mining ships to create "clearer progression for the mining path." [EVE dev blog](https://www.eveonline.com/news/view/from-extraction-to-production) The economy is a live, player-supplied MMO system with published monthly economic reports (see `04-economy.md`).
- **Onboarding.** AIR is explicitly a guided tour of what roles exist in a player-driven economy, with how-to videos, UI pointers, and navigation guides. [CCP announcement](https://ccpgames.com/news/2022/eve-onlines-new-player-experience-expands-with-dedicated-career-program)
- **Similar/different.** Similar: four trades, goals, rewards, career identity, an AI guide, and a goal-tracking panel. Different: EVE has no win condition and its economy depends on thousands of players and CCP-operated scarcity faucets; Far Claim cannot simulate that and should not pretend to. EVE *skills* also cannot be copied — offline real-time training is an MMO retention mechanic, not a single-player campaign fit.
- **Steam sentiment.** 73.3% positive across 39,698 written reviews, "Mostly Positive"; recent 30-day share 64.2% (snapshot 21 Oct 2026). [SteamPeaks](https://steampeaks.com/app/8500/eve-online/reviews)

## EVE Echoes (mobile, NetEase/CCP)

- **What it is.** A separate game from EVE Online with no shared accounts or progress; a smaller, simpler, more accessible version co-developed by NetEase. [PC Gamer review](https://pcgamer.com/its-a-lot-smaller-but-eve-onlines-mobile-spin-off-is-so-good-i-almost-prefer-it)
- **Career loop.** Encounters act as quests across space, gated by tutorials and a star-map progression; the game streamlines EVE's sandbox while keeping its open-ended structure. [MMORPG review](https://mmorpg.com/reviews/eve-echoes-review-2000119203) Pocket Tactics calls it "the best disguised idle game," with mining, levelling, combat, and travel largely automated through small taps and a strong passive-training rhythm. [Pocket Tactics review](https://pockettactics.com/eve-echoes/review)
- **Onboarding.** Tutorials and a chain of Encounters introduce navigation, missions, and character advancement; the early loop is repetitive but gives multiple ways to progress. [MMORPG review](https://mmorpg.com/reviews/eve-echoes-review-2000119203)
- **Similar/different.** Relevant precedent for Far Claim as a *streamlined* career sandbox: fewer systems, clearer path, idle-friendly orders. Different: it has no win condition, no physical supply chain, and monetises time through Omega status rather than a charter.

## X4: Foundations

- **Career loop.** "Start Small. Command Everything": begin with one ship, then trade, fight, explore, and build toward fleets and an empire. [Steam store page](https://store.steampowered.com/app/392160/X4_Foundations/) Players claim a plot on the map, place modules, fund the build, and hire an NPC builder ship; a simple dock and small platform costs 2–3 million credits. [Egosoft Station Building manual](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Station%20Building%20And%20Management) Stations can grow from local factories into self-sufficient complexes with managers, workforce, trade rules, and assigned ships. [Same manual](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Station%20Building%20And%20Management)
- **Supply chain basics.** Energy cells come from solar modules; liquids (helium, hydrogen, methane) from nebula mining; solids (ice, ore, nividium, silicon) from asteroid mining; prices move with station stocks. [Egosoft Trading and Mining manual](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Trading%20And%20Mining/) This is the closest design match to Far Claim's ore -> alloy / ice -> cells -> hull recipe chain.
- **Story spine.** Free updates added three main story plots (Paranid Civil War, Hatikvah Trade Revolution, Free Families Conflict) with branching outcomes; the second half of the Paranid plot is pitched at intermediate players with substantial money. [Egosoft plot walkthrough](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/Tips%20and%20Walkthroughs%20%28Spoiler%29/Paranid%20Civil%20War%20Plot%20Walkthrough) Plots are optional parallel content, not a gating campaign.
- **Onboarding.** There is an interactive tutorial, [Game8 feature list](https://game8.co/reviews/x4-foundations/x4-foundations-review) but the same review scores it 64/100 and says "the game itself isn't well-equipped to teach players how to navigate its complexities." [Game8 review](https://game8.co/reviews/x4-foundations/x4-foundations-review) This is the key warning for Far Claim: presenting five interlocking systems without a narrow first hour produces confusion.
- **Win condition.** None; it is an open empire sandbox. [Steam store page](https://store.steampowered.com/app/392160/X4_Foundations/)
- **Similar/different.** Similar: single-ship start, mining/trading, station plots, fleet orders, physical wares, credits. Different: X4 is 3D, real-time, multi-threaded simulation with faction-scale ware economies and no campaign endpoint; Far Claim can adopt the *station/plot + assigned-ship* contract and the visible price/stock loop, not the simulation scale.
- **Steam sentiment.** 80.0% positive across 30,434 written reviews, "Very Positive"; recent 30-day share 74.7% (snapshot 15 Oct 2026). [SteamPeaks](https://steampeaks.com/app/392160/x4-foundations/reviews)

## Elite Dangerous

- **Career loop.** Missions and credits buy ships; Engineers modify modules beyond standard specs. Ship Engineer access has three stages: discovery, a meeting requirement (rank, reputation, travel, combat, trade, mining, or other activity), and an unlock requirement (payment, commodity/material delivery, voucher). Referrals only make the next Engineer available; they do not skip that Engineer's requirements. Reputation gates higher grades. [Elite Dangerous Field Manual: Engineers](https://edfieldmanual.com/wiki/Engineers)
- **Onboarding.** The September 2019 update introduced a new starter experience with a voiced Pilots Federation instructor teaching basic flight and scanning, supercruise/navigation, a combat exercise, the first hyperspace jump, and docking, before handing over the Sidewinder. [Frontier forum announcement](https://forums.frontier.co.uk/threads/september-update-out-now.521977) Training simulations remain available from the cockpit panel. [Same announcement](https://forums.frontier.co.uk/threads/september-update-out-now.521977)
- **Win condition.** None; it is an open 1:1 galaxy where players set their own goals. [Steam store description](https://store.steampowered.com/app/359320/Elite_Dangerous/)
- **Monetisation friction.** Adding early-access pre-built ships to the ARX store pushed recent Steam reviews to "Mixed" in 2024; Frontier framed pre-built ships as a shortcut for newer players or for veterans starting a new career path. [PC Gamer](https://www.pcgamer.com/games/sim/elite-dangerous-gets-its-own-kick-in-the-steam-ratings-shin-over-real-money-ship-sales/) Lesson: earning ships by play is part of the career fantasy; shortcuts for cash corrode it.
- **Similar/different.** Similar: reputation-gated access, multi-step unlock chains, a guided first hour, a very long tail. Different: no fleet command, crew, station building, or supply chains for the player; scope is one ship at a time and a galaxy-sized map.
- **Steam sentiment.** 77.3% positive across 107,990 written reviews, "Mostly Positive"; recent 30-day share 68.6% (snapshot 15 Oct 2026). [SteamPeaks](https://steampeaks.com/app/359320/elite-dangerous/reviews)

## Freelancer (2003, Digital Anvil / Microsoft)

- **Career loop.** The single-player campaign is split into 13 missions. Between missions, "freetime" gives the player free rein to raise net worth to a set threshold before the next mission unlocks, by any means. Completing the campaign leaves the player with a decent mid-game ship and enough credits to explore the sector. [Freelancer wiki: Single Player Campaign](https://freelancer.fandom.com/wiki/Single_Player_Campaign) Random missions at bases pay cash and shift faction reputation; reputation rises by doing missions for a faction or against its enemies. [IGN Freelancer basics](https://ign.com/wikis/freelancer/Basics)
- **Onboarding.** The story campaign itself is the tutorial: scripted missions introduce combat, trading, and faction relations, with the open sandbox opening up between story beats and after the finale. [Freelancer wiki](https://freelancer.fandom.com/wiki/Single_Player_Campaign) · [Freelancer wiki: Reputation](https://freelancer.fandom.com/wiki/Reputation)
- **Similar/different.** This is the tightest *narrative-gated career* precedent: a linear spine with explicit economic thresholds between chapters. Far Claim's charter (seven claims, five crewed ships, operating logistics network) is a stronger, more legible end condition than Freelancer's. What Freelancer has that Far Claim lacks is authored set-piece missions; what Far Claim has that Freelancer lacks is fleet, stations, and logistics. Freelancer's post-campaign sandbox had little to do — a fate Far Claim should avoid by making the charter the culmination of systems the player actually built.

## Starsector

- **Career loop.** An open-ended campaign of fleet combat, trading, exploration, and colonies; players start with a small fleet ("a hammerhead and a couple of fodder frigates" per community guides) and grow through bounty, trade, exploration salvage, and colonies. [Official Starsector guide](https://fractalsoftworks.com/starsector-preview-guide) · [Fractal Softworks forum discussion](https://fractalsoftworks.com/forum?topic=22706.0)
- **Skills.** 40 skills in four aptitude trees (Combat, Leadership, Technology, Industry), gated by tier prerequisites; skill points are earned on level-up and capped at 15 for the player (5–7 for officers). [Starsector wiki: Skills](https://starsector.wiki.gg/wiki/Skills) This is a compact, legible model Far Claim can match: a small number of meaningful choices rather than a 400-node tree.
- **Colonies.** A colony requires a fully surveyed planet and costs 1,000 crew, 100 heavy machinery, and 200 supplies (about 85,000 credits at base prices); it starts at size 3 with a free queued spaceport. [Starsector wiki: Colony](https://starsector.wiki.gg/wiki/Colony) Establishing the first colony triggers Colony Crises — hostile factions probe and harass, with threats scaling over time. [Starsector wiki: Colony Crises](https://starsector.wiki.gg/wiki/Crises)
- **Onboarding.** Official guidance strongly recommends playing the main-menu tutorials and a few standalone missions before the campaign; the campaign itself can open with a tutorial quest covering mechanics, earning credits, and acquiring ships. [Official Starsector guide](https://fractalsoftworks.com/starsector-preview-guide)
- **Similar/different.** Closest indie-scale analogue: single-player, 2D, fleet-and-colony progression, skill trees, crisis pressure after expansion. Different: real-time tactical battles, no physical supply depots or crewed ships, no fixed win condition. Starsector is sold direct, not on Steam, so no Steam sentiment applies.

## Star Trek Online

- **Career structure.** Episodic story arcs: the Steam page advertises more than 160 episodes across multiple arcs in a free-to-play MMO. [STO Steam page](https://store.steampowered.com/app/9900/Star_Trek_Online/) The career spine is level-gated unlocks layered over that episodic content.
- **Duty Officer roster.** Unlocks at level 11. Officers have species, quality, specialization, and traits, and are used two ways: slotted into active ground/space roster positions for bonuses (five slots each), and sent on assignments. Assignments come from lists based on location, require specific commodities and specializations, and can yield critical successes, commendation points, and rewards including duty officers, dilithium, and commodities. [Arc Games: Duty Officer System](https://arcgames.com/en/games/playstation/star-trek-online/news/detail/10255973-duty-officer-system)
- **Assignment timers and commendations.** Assignments run 15 minutes to 5 days in real time; commendations span eleven categories, each with four ranks to a 100,000 CXP cap, unlocking better duty officer tiers and special rewards such as transwarp locations. [STO Wiki: Duty officer](https://stowiki.net/wiki/Duty_officers) · [STO Wiki: Commendation](https://stowiki.net/wiki/Commendation)
- **Similar/different.** The Duty Roster is the best mainstream precedent for Far Claim's crewed-ship orders: named crew, role fit, discrete tasks, and career progression through a non-combat subsystem. Different: STO's assignments are menu-driven, probabilistic, and wall-clock-timed in an MMO; Far Claim should keep orders spatial and physically simulated (ships actually travel and carry cargo) and compress timers into campaign ticks.
- **Steam sentiment.** 79.1% positive across 21,398 written reviews, "Mostly Positive"; recent 30-day share 80.4% (snapshot 10 Oct 2026). [SteamPeaks](https://steampeaks.com/app/9900/star-trek-online/reviews)

## Star Citizen (alpha, Cloud Imperium Games)

- **Status and model.** Star Citizen is still alpha. A game package (ship + game) is required to play; the store also sells standalone ships and upgrades as pledges supporting development. [RSI Pledges FAQ](https://support.robertsspaceindustries.com/hc/en-us/articles/115013194987-Pledges-FAQ) Ships bought with pledges remain owned after launch. [Same FAQ](https://support.robertsspaceindustries.com/hc/en-us/articles/115013194987-Pledges-FAQ)
- **In-game economy.** During alpha, aUEC is a temporary currency so the economy can be balanced without affecting launch funds; players buy ships in-game from dealers using aUEC. [RSI: Buying Ships with aUEC](https://support.robertsspaceindustries.com/hc/en-us/articles/360011409454-Buying-Ships-with-aUEC) The eventual currency is UEC. [RSI currencies guide](https://support.robertsspaceindustries.com/hc/en-us/articles/360006492734-Currencies-of-Star-Citizen-UEC-aUEC-REC-Store-Credit-)
- **Scale and controversy.** Funding crossed $1 billion in May 2026, around the sale of a $5,000 concept capital ship not yet flyable in-game; CIG states pledge ships "will be available for in-game credits and/or will be otherwise earnable through play in the final universe" and "are not required to start or succeed at the game." [IGN](https://www.ign.com/articles/star-citizen-officially-crosses-the-1-billion-funding-raised-barrier-as-5000-spaceship-you-cant-fly-in-game-goes-on-sale) An earlier complete-ship collection was priced around $48,000. [Ars Technica](https://arstechnica.com/gaming/2024/01/a-complete-star-citizens-ship-collection-now-costs-48000)
- **Relevance to Far Claim.** Mostly a cautionary comparison: scope, monetisation, and the absence of a shipped career endpoint. Its one transferable idea is that ships are the core aspiration object and should be earnable in play; Far Claim gets this for free as a single-purchase game.

## What Far Claim can and cannot match

**Can match, at 2D indie scale**
- A small set of careers with named goals, tracked progress, and tangible graduation rewards (EVE AIR, Starsector skill trees).
- A compact skill tree with real opportunity cost: 15–30 nodes and mutually exclusive branches is enough (Starsector's 40 skills / 15 points).
- A guided first hour structured as a tutorial questline with a narrow opening contract and one new system per step (Starsector, Elite starter).
- Reputation- and unlock-gated progression chains (Elite Engineers, Freelancer factions) with visible requirements.
- Station/claim placement with explicit material costs in credits plus wares (X4 plots, Starsector colonies).
- A crew roster with roles, traits, and standing orders (STO Duty Roster, stripped of MMO timers).
- Crises triggered by expansion so growth creates pressure (Starsector colony crises).

**Cannot match, and should not try**
- EVE's player-driven economy, real-time offline skill training, and CCP-scale scarcity tuning.
- X4's ship-by-ship 3D simulation, massive station complexes, and fleet-scale pathfinding.
- Elite's 1:1 galaxy, or Star Citizen's funding-backed content volume and production values.
- Authored cinematic missions (Freelancer): a small team cannot out-produce them.
- Live-service retention loops (daily injectors, weekly ARX caps, MMO assignment timers).

**Where Far Claim's career design differs**
- It has a real win condition: the final charter (seven connected defensible claims, five crewed ships, an operating logistics network, physical proof). None of the comparables ship with one, and the absence is a common complaint — the charter is a genuine differentiator.
- Progression runs through *physical logistics* rather than abstract unlocks: cargo must be mined, carried, stored, and consumed at particular places, so claims and fleets cannot be advanced by menu clicks alone.
- Runs are finite and replayable, not persistent MMOs or 100-hour sandboxes; onboarding can therefore be a designed single campaign rather than a perpetual tutorial layer.
- Crew orders are spatial and simulated, not probabilistic timers.

## Verification

Verified with TypeSafe Jev (`jev_verify`, model `typesafe/jev-1.14-20261014`) against the cited page excerpts. Eight claims checked: 8 verified, 0 contradicted, 0 unsupported. Two verdicts (Elite starter experience, Star Citizen funding) were flagged `review` by the auto-accept threshold because confidence was 0.60–0.61 even though the verdict was "verified"; treat those two with ordinary source-reading judgment.

| # | Claim | Verdict | Confidence | Action |
| --- | --- | --- | --- | --- |
| 1 | EVE AIR Career Program has four paths: Explorer, Industrialist, Enforcer, Soldier of Fortune | verified | 1.00 | auto |
| 2 | EVE skills train offline in real time; up to 150 queued | verified | 1.00 | auto |
| 3 | X4 station plot build flow; simple dock + platform costs 2–3 million | verified | 1.00 | auto |
| 4 | Elite Dangerous 2019 voiced starter teaches flight, supercruise, combat, jump, docking | verified | 0.61 | review |
| 5 | Freelancer campaign is 13 missions with "freetime" net-worth gates | verified | 1.00 | auto |
| 6 | Starsector colony costs 1,000 crew / 100 heavy machinery / 200 supplies (~85,000¢) | verified | 1.00 | auto |
| 7 | STO Duty Officers unlock at level 11; assignments take 15 min–5 days real time | verified | 1.00 | auto |
| 8 | Star Citizen passed $1B funding in May 2026 with a $5,000 unplayable concept ship; CIG says pledge ships earnable in final game | verified | 0.60 | review |

Not Jev-verified (figures read directly from aggregator pages, snapshot dates in body): Steam review shares and counts for X4, Elite Dangerous, EVE Online, and STO; EVE Echoes and Starsector qualitative review details.

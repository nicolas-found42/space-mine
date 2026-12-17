# Far Claim

Far Claim is an original 2D space mining and empire-building game. Start at Needle's Wake with a single ship. Make the first sale, fit a better rig, hand off routes to recruited crews, and build a corridor your fleet can actually supply and defend.

## Launch

Install the .NET 10 SDK, then run from this checkout.

```sh
dotnet run --project src/FarClaim.Desktop -c Release
```

If the SDK lives in `~/.dotnet` and your shell cannot find it, use `~/.dotnet/dotnet` in place of `dotnet`. The client uses MonoGame DesktopGL. The default build uses checked-in type atlases, generated space art, and synthesized sound.

An empty save opens **Chart a new campaign**. Choose a seed, 9–12 charted systems, up to two transit-only deadspace sectors, and a core security radius. The preview keeps the starting ports and a connected path through at least seven claimable systems. Adjust ore richness, rival fleets, aggression and crisis strength. Peaceful sandbox disables war and crises. Ironman disables in-flight restore. Launch starts the campaign and saves it. Existing saves continue directly.

**Lanes** starts on Classic. Switch to Seeded to preview a new network for your seed. **Practice** opens one-minute flight, mining and combat drills with separate scores for this session. You can also start them from Settings during a campaign. **Data Mods** lets you select a [local pack of modules, hull variants and commodity prices](docs/implementation/data-mods.md) for a separate save slot on the next launch.

For a demo, append `-- --demo` to the launch command or build the desktop project with `-p:FarClaimDemo=true`. The demo uses a separate slot and ends after the five Passage charters or 90 minutes of campaign time, whichever comes first.

## First sortie

| Control | Action |
| --- | --- |
| **V** | Open Mining. Select Field Instruments to track a contact in the list, plot and cockpit. Shift locks row order. Flight Tools lets you save or approach a local fix, tow cargo, stow tools, activate a relic or set an Atlas lens. |
| **Q** | Survey the belt. In Mining, switch between the full circle and a forward 60-degree cone with 60% more reach. Scanned rocks reveal their contents and yield more material per cut. |
| **W**, **A/D**, **Space** | Thrust, rotate, and brake. Release thrust to coast. |
| **U**, **,** and **.**, **Backspace** | Reverse, slide left or right, and retro burn. |
| **N**, **I**, **B** | Shield burst, travel spool, and power tuning. |
| **Mouse / Shift** | Cursor aim is on by default in flight; hold **Shift** or toggle it in Settings. **L** cycles flight assist. |
| **R** or left mouse | Cut a rock. Close to collecting distance and make room in the hold. |
| **Middle mouse (hold) / 1–5 / wheel** | Quick-Cut mode selector: Bulk, Precision Trace, Strip, Core Pulse, Skim. |
| **Z** | Precision-cut a scanned Grade 3–4 vein or Relic seam. It runs hotter and recovers trace material. |
| **T** | Strip a surveyed surface quickly. Some material becomes waste. |
| **X** with **Space** | Steady a core pulse. Once the anchor sets, shift to a second face to cut towards it. |
| **H**, **Y**, **G**, **K** | Skim a cloud, launch a cutter or tender, and operate a fitted plant. |
| **F** or right mouse (hold to keep firing) | Fire the fitted weapon. Asteroids and loose cargo can intercept a shot. |
| **E** | Dock inside the berth ring under 105 u/s. Sell the hold in Exchange. |
| **Tab**, then pick a neighboring sector | Inspect the atlas and lock a jump lane. Reach the marker and press **J**. |
| **C**, **P**, **O** | Lock a gate, pause planning or open the flight guide. |
| **F1**, **F6**, **F7**, **F11** | Cockpit, Atlas planning, Home defense, and display mode. |
| **F2**, **F3**, **F4** | Fleet, charter office, station services (Fleet and Charters unlock after the first Exchange sale). |
| **F5**, **F8**, **F10** | Save, restore, and Pilot Handbook. **Esc** opens the dedicated Settings modal. |

In **Fleet**, cycle the order mode to make a hauler deliver an exact quantity once or sell only the surplus above an origin reserve. A miner can fill its hold and wait at the belt for new orders.

**F10 → Outfit & First Crew Order** follows your first sale through fitting, assignment and the crew's first delivery receipt. For controller users, the handbook includes the button map. In Settings, open **Controller** in the bindings section and select two flight actions to swap their buttons. The stick switch exchanges aim and thrust. Deck navigation stays fixed. When entering a name, use the D-pad to choose a character, X to add, Y to erase, A to accept or B to cancel. Settings has input, audio, text scale, contrast, motion and flash options.

On macOS, enable **VoiceOver** in the game under **Settings → Audio Mixer**, or press **Control + Shift + F9** from any deck. System VoiceOver can navigate and press the current deck’s controls. With announcements enabled, Far Claim announces the deck, focused control and its unavailable reason, and important action and flight feedback. Use the game's arrow keys or controller focus controls, and Enter or A to select. **Control + Shift + F10** reads your current sector, speed or berth, hull, shields, heat, cargo, credits and gate lock on demand.

The opening **Wake Check-Out** is a five-step guided contract: scan the three starter boulders, cut and tractor the first chunk, demonstrate precision/core splitting on the Grade-3 ice boulder, berth and sell at the Exchange, then unlock the Fleet and Charter decks progressively. It can be turned off in Settings. Key bindings live in `bindings.json` under `FarClaim` in Local Application Data and can be remapped in-game with conflict checks; a twin-stick gamepad is also supported.

Cuts stay on the face you hit. The Split cutter peels a broad chip and the Bore resonator can open a passage. If a piece breaks free, follow it and aim at solid material again. Keep a clear path between loose ore and the tractor. See [physical asteroid fracture](docs/research/27-rock-fracture.md) for the controls and simulation limits.

To split a large outcrop, fit a **Bore resonator**, scan with **Q**, and hold **X + Space** when the cockpit shows **Resonate**. Watch the crack branch along a thin section. Give the pieces time to separate, then fly through a clear gap and mine the remaining faces with **R**. [Asteroid shapes and the four-piece flight test](docs/research/28-asteroid-papers.md) describes the filmed run.

Dock at a port with an intact shipyard and open **F4 → Fittings**. Choose **Beam** or **Gun**, then **Next Modules** to reach the second page. Each ship can carry a beam and a gun. The Wren has no Plant slot. The price shown includes credit for the current part. Use **Undo Refit** to reverse a purchase at the yard.

| Module | What changes in flight |
| --- | --- |
| Fork cutter | **R** cuts two narrow paths. Line up adjacent fragments to work both faces at once. **Z**, **T** and **X** still use the center line. |
| Vein sieve | **R** or **Z** recovers up to 2 t of trace in a 3 t cut from a surveyed vein. Once the trace runs out, **R** resumes bulk cuts. |
| Haul beam | Hold **R** on loose cargo to pull it into tractor range. A clear path, space in the hold and a compatible intake are still required for collection. Aim at bare rock to cut. |
| Prism driver | **F** launches a prism that divides into three after 0.2 seconds of clear flight. The three branches share the original damage and expire together. |
| Stasis orb | **F** slows a ship, spinning rock or loose cargo on contact. Use it to settle a drifting fragment without removing ore. Ships can accelerate again immediately. |
| Shield leech | **F** restores half the shield points actually taken from another ship, up to your shield capacity. Hull damage gives no charge. |

In **Fittings → Power Order**, rank the systems that should stay on when the capacitor runs down. In the ship designer, occupied cells determine the hull’s clearance through cuts. An eligible service mount can carry an auxiliary gun with its own aim and cooldown. **Library → Manage → Copy Text** copies a share code. Paste it through **Import** or browse designs in **Blueprint Exchange**, a local folder of published designs.

To capture a disabled hostile ship, bring a flagship with at least two crew within 240 units. Choose **Board** when at least two seconds of subsystem failure remain. Maintain contact for two seconds to transfer one crew member to the prize.

Cargo mass affects acceleration and turning, and rising heat gradually reduces thrust. Outfitting shows braking time and compares cool-thrust performance at the current load.

Earned charter awards can be filed from the charter office, choosing between a cash grant and a tangible branch reward (blueprint, named officer, probe pack, or hub license). Cash at the Wake can fund an outfitting appointment or a first freight load. Configure a crewed second ship with Mine and select its work sector, commodity, and receiving port. Enable nearby prospecting if crews should seek another reachable belt when the assigned source dries up. Freehold depots supply construction and production, and public exchanges settle commodity sales for credits. The Atlas shows booked and anticipated arrivals, forecasts shortages, and lets you plot standing orders, place limit orders, launch probes, and review diplomatic costs before committing.

Order new hulls from the shipyard slipway (all hulls build through queued work). Construction begins when the yard has the materials and the faction can pay. The Freight Office offers funded depot loads with a delivery window. Fleet postings give assay crews surveyed seams to sample and let packet carriers queue first for short depot supply. Crews can withdraw, spend fuel to reach a shipyard, and repair before resuming their duty. In combat, escorts can screen a lane or name a ship as their ward, and batteries draw from the station's physical cell reserve.

Crew signing bonuses are separate from per-cycle payroll: each completed automated Mine/Haul delivery or 60 seconds of active Patrol/Escort duty charges 12 cr per crew member; unpaid crews stand down to berth and re-engage once the treasury can cover wages. Level-II–III refineries and shipyards consume 1 alloy and 1 silica per 120 seconds, throttling to 0.6x output when unstocked. Relic-rich belts lie 3–4 hops from Home; Relics never drop from unscanned bulk cuts and require scanned Grade 3–4 seams worked by precision assay, Vein Sieve, or a two-anchor core split. Level-I exchanges cap Relic intake at 4 t until upgraded or covered by a Trade treaty. Shipyards also overhaul module wear at 0.5 cr per wear point, while Repair Paste remains the field consumable.

Place a relay from a physical construction kit near the center of an unoccupied sector. Stored flux cells keep the relay powered. Loss of supply or sustained hostile presence can break a claim. The Seven-Claim Charter requires seven connected, defensible claims, five crewed ships, an operating logistics network, and a physical proof chosen in the Security branch of the Charter Office, held through 180 seconds of beacon load. Before the hold begins, the Charter Office also offers Logistics Hegemony, Trade Alliance and Frontier Defense. They carry distinct requirements and hold times while retaining the physical corridor proof. Crossing 3, 5, and 7 claims triggers telegraphed corridor crises (Meridian Tariff Squeeze, Cinder Raider Surge, Ratification Stress Test), each answerable by Tactical Steel or Industrial Leverage. A spreading crisis can affect the frontier before ratification. Open Sector unlocks staged megastructures, including paired gates and a faster drydock. A 150 cr Border Ceasefire grants a 60 s truce when diplomacy needs an exit ramp.

Use **Tactics** in flight to pause for orders. **F2 → Fleet Command** opens officers, wings, thermal control, stances, support roles, drones, company policies and depot tenders. **F4 → Fittings → Ship Designer** includes ghost fitting, hull layout and the blueprint library. **F4 → Facilities** sets the depot priority. In the Atlas, open a foreign embassy for probes, bonds, treaties, warrants and border aims. Check the report age before acting on a remote price.

The Exchange ledger shows civic funds. A crewed fleet ship working away from Freehold ports uses one of its four field stores every 90 seconds. A shortage slows work and travel. Return to a Freehold port with depot cells to restock. In Atlas diplomacy, a border objective gives you 180 seconds to earn a truce. Withdrawal costs two standing and expiry costs five.

The app saves in the current user's Local Application Data directory under `FarClaim`. It retains the previous valid generation alongside the primary save, plus the newest 3 numbered generations (`campaign.save.json.g<n>`), each stamped with its tick and digest. Loading takes the newest generation that still matches its digest; Settings → Save History lists them and restores an older one, which saves on under a new number. New saves use version 11. The reader accepts version 10. Keep a separate copy of the entire old slot before upgrading if you need to return to the previous build. Manual save acknowledges the completed snapshot's tick.

## Run checks

```sh
dotnet build -c Release
dotnet run --project tests/FarClaim.Scenarios -c Release
```

Run `dotnet run --project tests/FarClaim.Scenarios -c Release -- --soak 32` to check 32 seeds across eight simulated minutes each, including a save and resume halfway through.

Run `scripts/verify_research.sh` for the six production and trade campaigns on seeds 41702–41704, their hidden desktop replays, both opening choices, the expedition controls, rendering, audio and asset checks. It creates a fresh evidence directory and runs audio through the null driver. See the [research implementation index](docs/implementation/) for coverage and test boundaries.

For a fresh manual playtest, give the desktop game a save filename in a new directory. Relaunch with the same filename to resume. The save and its backup stay beside each other.

```sh
dotnet run --project src/FarClaim.Desktop -c Release -- --save-file "/tmp/farclaim-blind-test/campaign.save.json"
```

Use the [blind veteran playtest guide](docs/playtesting.md) to observe an unaided campaign and inspect the final saved result.

To run the seeded pilot from a new game and replay its normal commands through the rendered DesktopGL client, give both commands the same scratch directory.

```sh
dotnet run --project tests/FarClaim.Scenarios -c Release -- --record /tmp/farclaim-playtest
dotnet run --project src/FarClaim.Desktop -c Release -- --playtest /tmp/farclaim-playtest
```

The production-led replay builds a refinery early. For a trade-led opening that buys and ships its first alloy and cells before adding a refinery, use `--record /tmp/farclaim-trade-led --trade-led` and then pass that directory to `--playtest`. Add `--seed n` at the end of a recording command to choose a different seed. Recordings include per-tick proofs and a final digest for the matching build.

Use `--record /tmp/farclaim-opening --opening` with the scenario runner and `--opening-ui /tmp/farclaim-opening` with the desktop client to check the first sortie through a crew's first delivery. This run flies the recorded inputs and activates the displayed berth, exchange, charter, fitting, shipyard, and fleet controls.

Use `--record /tmp/farclaim-frontier --frontier-recovery` and `--playtest /tmp/farclaim-frontier` to exercise an outage after ratification. The pilot withdraws the remaining cells, lets the claim lapse, then picks up six new cells at Home and delivers them to the affected depot. The desktop replay opens the Atlas route layer and checks the named relay before and after recovery.

`--capture /tmp/farclaim-captures` checks the cockpit and panel entry points in a hidden DesktopGL window. Set `FAR_CLAIM_CAPTURE_SIZE` to `1920x1080`, `1440x810`, `1280x720`, `1280x560` or `820x700` to capture all states at that size. The larger `1920x1200`, `1920x900` and `1600x1320` profiles exercise dense scene rendering. Add `FAR_CLAIM_REDUCED_CAPTURE=1` to start with reduced motion enabled. Flight fills both extreme aspect ratios with its instruments anchored to the window. The wide handbook uses reflowed columns. Wide command decks keep service and layer controls in a side rail. The tall Atlas pairs a context chart with a full-height inspector and can expand the chart. In the tall Station, Fleet and Charters, use the pane tabs below the deck heading to enlarge the work area or its companion pane. The original `FAR_CLAIM_COMPACT_CAPTURE=1` option exercises 1024×640. Graphics checks need a host with an OpenGL context. The simulation runner runs without graphics. To start the feedback cues through OpenAL without speaker output, run `ALSOFT_DRIVERS=null dotnet run --project src/FarClaim.Desktop -c Release -- --audio-probe`.

Use `--benchmark /tmp/farclaim-visible` to run the shared 320-ship workload in a visible DesktopGL window with VSync requested. It writes frame submission intervals, CPU measurements, and a scratch save. Set `FAR_CLAIM_CAPTURE_SIZE=1920x1200` for the larger window and add `FAR_CLAIM_CAPTURE_STANDARD_RASTER=1` for a paired run with the 1× raster. The frame intervals measure application cadence. Physical display timing and audio output require separate instrumentation.

The [research notebook](docs/research/) includes the [campaign progression](docs/research/01-progression.md), [economy rules](docs/research/04-economy.md), [art direction](docs/research/03-visuals.md), and [veteran playtest criteria](docs/research/07-gamer-persona.md). The included font atlases derive from Barlow Condensed and IBM Plex Mono under their bundled SIL Open Font Licenses.

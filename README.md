# Far Claim

Far Claim is an original 2D space mining and empire-building game. Start at Needle's Wake with a single ship. Make the first sale, fit a better rig, hand off routes to recruited crews, and build a corridor your fleet can actually supply and defend.

## Launch

Install the .NET 10 SDK, then run from this checkout.

```sh
dotnet run --project src/FarClaim.Desktop -c Release
```

If the SDK lives in `~/.dotnet` and your shell cannot find it, use `~/.dotnet/dotnet` in place of `dotnet`. The client uses MonoGame DesktopGL. The default build uses checked-in type atlases, generated space art, and synthesized sound.

## First sortie

| Control | Action |
| --- | --- |
| **Q** | Survey the belt. Scanned rocks reveal their contents and yield more material per cut. |
| **W**, **A/D**, **Space** | Thrust, rotate, and brake. Release thrust to coast. |
| **R** or left mouse | Cut a rock. Close to collecting distance and make room in the hold. |
| **Z** | Precision-cut a scanned vein marked TRACE. It runs hotter and recovers trace material. |
| **T** | Strip a surveyed surface quickly. Some material becomes waste. |
| **X** with **Space** | Steady a core pulse. Once the anchor sets, shift to a second face to cut towards it. |
| **F** or right mouse | Fire the fitted weapon. Asteroids and loose cargo can intercept a shot. |
| **E** | Dock inside the berth ring at low speed. Sell the hold in Exchange. |
| **Tab**, then pick a neighboring sector | Inspect the atlas and lock a jump lane. Reach the marker and press **J**. |
| **F2**, **F3**, **F4** | Fleet, charter office, station services. |
| **F5**, **F8**, **F10** | Save, restore, handbook and settings. |

Cuts stay on the face you hit. The Split cutter peels a broad chip and the Bore resonator can open a passage. If a piece breaks free, follow it and aim at solid material again. Keep a clear path between loose ore and the tractor. See [physical asteroid fracture](docs/research/27-rock-fracture.md) for the controls and simulation limits.

To split a large outcrop, fit a **Bore resonator**, scan with **Q**, and hold **X + Space** when the cockpit shows **Resonate**. Watch the crack branch along a thin section. Give the pieces time to separate, then fly through a clear gap and mine the remaining faces with **R**. [Asteroid shapes and the four-piece flight test](docs/research/28-asteroid-papers.md) describes the filmed run.

Dock at a service yard and open **F4 → Fittings**. Choose **Beam** or **Gun**, then **Next Modules** to reach the second page. Each ship can carry one of each. The price shown includes credit for the current part. Use **Undo Refit** to reverse a purchase at the yard.

| Module | What changes in flight |
| --- | --- |
| Fork cutter | **R** cuts two narrow paths. Line up adjacent fragments to work both faces at once. **Z**, **T** and **X** still use the center line. |
| Vein sieve | **R** or **Z** recovers up to 2 t of trace in a 3 t cut from a surveyed vein. Once the trace runs out, **R** resumes bulk cuts. |
| Haul beam | Hold **R** on loose cargo to pull it into tractor range. A clear path, space in the hold and a compatible intake are still required for collection. Aim at bare rock to cut. |
| Prism driver | **F** launches a prism that divides into three after 0.2 seconds of clear flight. The three branches share the original damage and expire together. |
| Stasis orb | **F** slows a ship, spinning rock or loose cargo on contact. Use it to settle a drifting fragment without removing ore. Ships can accelerate again immediately. |
| Shield leech | **F** restores half the shield points actually taken from another ship, up to your shield capacity. Hull damage gives no charge. |

Cargo mass affects acceleration and turning, and rising heat gradually reduces thrust. Outfitting shows braking time and compares cool-thrust performance at the current load.

Earned charter awards can be filed from the charter office. Cash at the Wake can fund an outfitting appointment or a first freight load. Configure a crewed second ship with Mine and select its work sector, commodity, and receiving port. Enable nearby prospecting if crews should seek another reachable belt when the assigned source dries up. Freehold depots supply construction and production, and public exchanges settle commodity sales for credits. The Atlas shows booked and anticipated arrivals, forecasts shortages, and lets you plot standing orders and review diplomatic costs before committing.

Order new hulls from the shipyard. Construction begins when the yard has the materials and the faction can pay. The Freight Office offers funded depot loads with a delivery window. Fleet postings give assay crews surveyed seams to sample and let packet carriers queue first for short depot supply. Crews can withdraw, spend fuel to reach a shipyard, and repair before resuming their duty. In combat, escorts can screen a lane or name a ship as their ward, and batteries draw from the station's physical cell reserve.

Place a relay from a physical construction kit near the center of an unoccupied sector. Stored flux cells keep the relay powered. Loss of supply or sustained hostile presence can break a claim. The final charter requires seven connected, defensible claims, five crewed ships, an operating logistics network, and a physical proof chosen at the Security desk. Deliver a witnessed lot of cells to a frontier relay or demonstrate actual recharges at two named relays.

The app saves in the current user's Local Application Data directory under `FarClaim`. It retains the previous valid generation alongside the primary save. Manual save acknowledges the completed snapshot's tick.

## Run checks

```sh
dotnet build -c Release
dotnet run --project tests/FarClaim.Scenarios -c Release
```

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

Use `--record /tmp/farclaim-frontier --frontier-recovery` and `--playtest /tmp/farclaim-frontier` to exercise an outage after ratification. The pilot interrupts a depot supply route, lets the relay lose its claim, and restarts the route to deliver replacement fuel. The desktop replay also opens that hauler's standing order through the atlas.

`--capture /tmp/farclaim-captures` checks the cockpit and panel entry points in a hidden DesktopGL window. Set `FAR_CLAIM_CAPTURE_SIZE` to `1440x810`, `1280x560` or `820x700` to capture all states at that size. The larger `1920x1200`, `1920x900` and `1600x1320` profiles exercise dense scene rendering. Add `FAR_CLAIM_REDUCED_CAPTURE=1` to start with reduced motion enabled. Flight fills both extreme aspect ratios with its instruments anchored to the window. The wide handbook uses reflowed columns. Wide command decks keep service and layer controls in a side rail. The tall Atlas pairs a context chart with a full-height inspector and can expand the chart. In the tall Station, Fleet and Charters, use the pane tabs below the deck heading to enlarge the work area or its companion pane. The original `FAR_CLAIM_COMPACT_CAPTURE=1` option exercises 1024×640. Graphics checks need a host with an OpenGL context. The simulation runner runs without graphics. To start the feedback cues through OpenAL without speaker output, run `ALSOFT_DRIVERS=null dotnet run --project src/FarClaim.Desktop -c Release -- --audio-probe`.

Use `--benchmark /tmp/farclaim-visible` to run the shared 320-ship workload in a visible DesktopGL window with VSync requested. It writes frame submission intervals, CPU measurements, and a scratch save. Set `FAR_CLAIM_CAPTURE_SIZE=1920x1200` for the larger window and add `FAR_CLAIM_CAPTURE_STANDARD_RASTER=1` for a paired run with the 1× raster. The frame intervals measure application cadence. Physical display timing and audio output require separate instrumentation.

The [research notebook](docs/research/) includes the [campaign progression](docs/research/01-progression.md), [economy rules](docs/research/04-economy.md), [art direction](docs/research/03-visuals.md), and [veteran playtest criteria](docs/research/07-gamer-persona.md). The included font atlases derive from Barlow Condensed and IBM Plex Mono under their bundled SIL Open Font Licenses.

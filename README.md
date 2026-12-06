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
| **F** or right mouse | Fire the fitted weapon against hostile ships. |
| **E** | Dock inside the berth ring at low speed. Sell the hold in Exchange. |
| **Tab**, then pick a neighboring sector | Inspect the atlas and lock a jump lane. Reach the marker and press **J**. |
| **F2**, **F3**, **F4** | Fleet, charter office, station services. |
| **F5**, **F8**, **F10** | Save, restore, handbook and settings. |

Cargo mass affects acceleration and turning, and rising heat gradually reduces thrust. Outfitting shows braking time and compares cool-thrust performance at the current load.

Earned charter awards can be redeemed from the charter office. Configure a crewed second ship with Mine and select its work sector, commodity, and receiving port. Enable nearby prospecting if the crew should seek another reachable belt when the assigned source is dry. Freehold depots hold construction and production stock. Exchange orders sell to public inventory for credits. The routes and markets atlas views show each port's stock and inbound commitments. Use a haul stock target for relay supply so neighboring depots share a refinery's output.

Place a relay from a physical construction kit near the center of an unoccupied sector. Stored flux cells keep a relay powered. Loss of supply or sustained hostile presence can break a claim. The final charter requires seven connected, defensible claims, five crewed ships, and an operating logistics network.

The app saves in the current user's Local Application Data directory under `FarClaim`. It retains the previous valid generation alongside the primary save.

## Run checks

```sh
dotnet build -c Release
dotnet run --project tests/FarClaim.Scenarios -c Release
```

For a fresh manual playtest, give the desktop game a save filename in a new directory. Relaunch with the same filename to resume. The save and its backup stay beside each other.

```sh
dotnet run --project src/FarClaim.Desktop -c Release -- --save-file "/tmp/farclaim-blind-test/campaign.save.json"
```

To run the seeded pilot from a new game and replay its normal commands through the rendered DesktopGL client, give both commands the same scratch directory.

```sh
dotnet run --project tests/FarClaim.Scenarios -c Release -- --record /tmp/farclaim-playtest
dotnet run --project src/FarClaim.Desktop -c Release -- --playtest /tmp/farclaim-playtest
```

The production-led replay builds a refinery early. For a trade-led opening that buys and ships its first alloy and cells before adding a refinery, use `--record /tmp/farclaim-trade-led --trade-led` and then pass that directory to `--playtest`.

Use `--record /tmp/farclaim-opening --opening` with the scenario runner and `--opening-ui /tmp/farclaim-opening` with the desktop client to check the first sortie through a crew's first delivery. This run flies the recorded inputs and activates the displayed berth, exchange, charter, fitting, shipyard, and fleet controls.

Use `--record /tmp/farclaim-frontier --frontier-recovery` and `--playtest /tmp/farclaim-frontier` to exercise an outage after ratification. The pilot interrupts a depot supply route, lets the relay lose its claim, and restarts the route to deliver replacement fuel. The desktop replay also opens that hauler's standing order through the atlas.

`--capture /tmp/farclaim-captures` checks the cockpit and panel entry points in a hidden DesktopGL window. Use `FAR_CLAIM_COMPACT_CAPTURE=1` with the capture command to exercise 1024×640. Graphics checks need a host with an OpenGL context. The simulation runner runs without graphics. To start the feedback cues through OpenAL without speaker output, run `ALSOFT_DRIVERS=null dotnet run --project src/FarClaim.Desktop -c Release -- --audio-probe`.

The [research notebook](docs/research/) includes the [campaign progression](docs/research/01-progression.md), [economy rules](docs/research/04-economy.md), [art direction](docs/research/03-visuals.md), and [veteran playtest criteria](docs/research/07-gamer-persona.md). The included font atlases derive from Barlow Condensed and IBM Plex Mono under their bundled SIL Open Font Licenses.

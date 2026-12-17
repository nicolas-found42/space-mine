# Flying the Wake

Press **F10**, then **O** for the advanced handbook. Return to the pilot deck and press **O** in space to open the flight computer. A second press releases tracking. The helm can fly a maneuver while you monitor the gauges. Steering takes control back immediately.

## Three flights to try

1. **Work a moving deposit.** Survey ice with **Q**. Press **4**, then **8** to follow its moving cloud. Hold **H** in the collection zone. For loose cargo, use **6**, then **8**. After collection the computer briefly tries to restore your incoming velocity. If the cargo vanishes without being collected, it releases the target.
2. **Bring a load home.** Select the local berth with **1**, press **8** and watch closing speed and the berth indicator. The docking limit is 105 u/s. Press **E** when in range. To practice manually, steer to take over, turn across your path in Free mode and use the side jets to center the berth. The stop marker follows velocity even when the nose points elsewhere.
3. **Take the fleet through a depot.** In Fleet assign escorts to the flagship. On the atlas select an intermediate stop and press **R**, then select the destination and press **G**. Inspect the hop count, weakest local escort fuel reserve and depot stock. Back in space press **2**, then **8** to approach the locked gate. **Shift+J** requests the whole escort group. Repeat the approach and jump on each leg. Fuel and depot stock remain available to other orders until spent.

## Handling

| Input | Effect | What to watch |
|---|---|---|
| W, A, D | Thrust and rotate | A loaded ship takes longer to change its velocity. |
| U, comma, period | Reverse, slide left, slide right | Reverse has 68% and lateral jets 55% of forward authority. Diagonal demands share one thrust budget. |
| L | Cycle Coast, Free, Course | Coast keeps the familiar slow decay. Free preserves drift below the governor. Course spends side thrust to remove slip when the pilot releases the lateral jets. |
| Space or S | Brake | The stop estimate includes the fitted brake and overspeed decay. Braking also resists a current. |
| Backspace, held | Turn against velocity and burn to a stop | Allow room for the turn. The separate reverse estimate assumes aligned reverse thrust. |
| N, held | Spend up to 18 shield points per second for a burst | Triple normal thrust authority, 1.5 times the speed limit, extra heat and delayed shield recovery. |
| I, held | Charge travel over 45 simulation ticks, or 0.75 s | 2.3 times normal speed limit, 23% of normal turn rate. Release before a bend. A burst can cover the windup. Braking, industrial work or excessive heat cuts the charge. |
| Q | Survey the area | In Gas and Veil sectors look for a curved stream. Its central throat surges for six seconds in every eighteen. Heat and lateral force peak in the throat. |

The drift warning projects the ship’s present velocity up to 2.5 seconds ahead against rock silhouettes with hull clearance. It cannot predict a future turn. The turn estimate uses local side thrust, effective mass, heat and radius. A damaged, hot or heavily laden ship can drift outside the requested orbit.

## Flight computer

| Selection | Order |
|---|---|
| 1 berth, 2 locked gate, 3 seam | Use 8 for an approach with clearance. Docking and jumping still require confirmation. |
| 4 surveyed ice cloud, 5 allied ship, 6 cargo | 7 matches the target’s velocity. This can leave a gap. Use 8 to close it. |
| 9 hold, 0 orbit | Adjust distance with minus or plus in 25 u steps from 100 to 450 u. Press 0 again to reverse. Each hull type remembers its range during the session. |
| Left bracket, right bracket | Left bracket cycles loose, column, line or hold position; right bracket switches between 100 and 160 u spacing. |
| J, Shift+J, Ctrl+J | Standard departure, require all assigned escorts, or take only ready escorts. Check the first blocking reason before splitting the wing. |

Guidance generates ordinary flight inputs. Approach steers around the nearest intervening rock and reassesses each tick. A packed belt can still trap the ship. Take over when necessary. Switching deck or loading clears transient tracking. Course plotting uses screened lanes and one optional waypoint. Neither course plotting nor the local controller guarantees clearance through an entire system.

## Design evidence

The starting game already had mass-sensitive handling, heat, braking, surveying, a tractor, docking and lane travel. The following choices extend those systems in a two-dimensional playfield. The numerical tuning above is specific to Far Claim.

| Source | Decision |
|---|---|
| [X4 manual, piloting and travel, historical revision 60.1](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Piloting%20And%20Travel?language=en&rev=60.1) and [Elite Dangerous pilot guide](https://d1wv0x2frmpnh.cloudfront.net/elite/website/assets/English-PlayersGuide-Latest.pdf) | Separate nose and drift, expose lateral counterthrust, show the cost of sustained speed and give the pilot a legible handling limit. |
| [Endless Sky flight controls](https://github.com/endless-sky/endless-sky/wiki/PlayersManual#flying-your-ship) and [interstellar travel](https://github.com/endless-sky/endless-sky/wiki/PlayersManual#interstellar-travel) | Add a deliberate turnaround burn, manual interruption and an itinerary that advances one jump at a time. |
| [EVE Academy](https://www.eveonline.com/eve-academy/ships/flying-your-ship) and [CCP’s range preferences](https://www.eveonline.com/news/view/...and-papercuts-were-had-by-all-1) | Separate approach, hold and orbit. Keep distance settings per hull type. |
| [EVE fleet formations](https://www.eveonline.com/news/view/fleet-formations-now-live) and [Endless Sky formation patterns](https://github.com/endless-sky/endless-sky/blob/master/data/formations.txt#L1094) | Give escorts spaced slots and show who can make a coordinated departure. |
| [ΔV pilot tips](https://store.steampowered.com/quickref/846030), [relative motion](https://koder.itch.io/dv-rings-of-saturn/devlog/361998/04804-legal-combat), [resuming a trajectory](https://koder.itch.io/dv-rings-of-saturn/devlog/367109/048413-entangled-telecomunication) and [collision warnings](https://koder.itch.io/dv-rings-of-saturn/devlog/491635/06061-body-kits) | Make drift visible, match moving targets and resume the inbound drift after a successful pickup. |
| [Starsector on currents](https://fractalsoftworks.com/2021/09/24/of-slipstreams-and-sensor-ghosts/) and [Outer Wilds on scouting hazards](https://www.mobiusdigitalgames.com/outer-wilds.html) | Let the pilot survey a timed hazard and choose between riding the center or skirting its edge. |

## Verification

[Scenario tests](../../tests/FarClaim.Scenarios/FlightScenarios.cs) exercise the physics, tracking, obstruction, pickup, waypoint, formation, serialization and replay cases. [Desktop controls](../../src/FarClaim.Desktop/HelmProbe.cs) exercise the keys and capture the resulting states. Run from the repository root.

```sh
dotnet build -c Release
dotnet run --project tests/FarClaim.Scenarios -c Release --no-build
FAR_CLAIM_HELM_CAPTURE=1 dotnet run --project src/FarClaim.Desktop -c Release --no-build -- --capture /tmp/far-claim-helm
```

The first trade replay exposed a small velocity change near the Rime Cut approach. Reducing the current’s horizontal extent from 1,450 to 850 u kept that route clear. At revision `c7dd9a2` (historical), 75 scenarios passed. The opening matched after 12 UI actions. Production, trade and frontier recovery replays matched and won after 77,965, 90,474 and 84,289 ticks respectively. These revision-bound counts predate the 16 Dec refresh and were not re-run this pass; the HEAD scenario list has 92 entries (`tests/FarClaim.Scenarios/Program.cs:9`), and the reference pilot was reworked at HEAD. These are automated checks. They leave first-time discoverability and long-session handling for player evaluation.

**Audit 2026-12-16 (HEAD 3e03059).** Handling and helm keys match source: flight-computer references and hold/orbit range steps 100–450 u in 25 u steps (`src/FarClaim.Desktop/Helm.cs:70,106-115,253-278`), left bracket cycles wing shape while right bracket toggles 100/160 u spacing (`Helm.cs:57-61`; `Formation.cs:5-9`), and the 2.5 s drift lookahead (`Drift.cs:27`). Corrected the wing-key row to distinguish the left/right bracket roles. The `c7dd9a2` scenario/replay counts are labelled historical. All design-evidence links resolved; the `...and-papercuts-were-had-by-all-1` EVE URL is a real article slug ("...And Papercuts Were Had By All", 2011-11-17), and its per-ship-type Orbit/Keep-At-Range settings support the range-preferences row (Jev: verified, confidence 1.0).

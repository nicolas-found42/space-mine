# Mining from a first cut to a lunar belt

A pilot can now work the same site three ways. Cut the surface for immediate cash, mark it for a crew, or bore underneath it for a longer operation. **V** opens Mining operations. **F1** returns to the helm. Timers use campaign time, so resume flight to let work progress.

## A first expedition at Needle's Wake

1. Press **Q** near the first rock. Open **V**, select its surveyed row and choose **Deep Tap → Bore Marked Seam**. The Freehold relay spends one alloy and one cell from the depot. If the bore exposes a lantern colony, protecting it leaves 6 t in place and earns 25 operational data. Clearing it keeps the whole deposit accessible. Select **Careful**.
2. Return to flight. Aim at the rock and hold **X + Space**. Watch the split percentage. The first anchor cools the cutter halfway through. Keep holding for the second anchor. For manual control, pulse **X** and release to cool. Only time inside the marked band counts. At 100% power the rock vents up to 4 t and loses both anchors.
3. Pick a finish. **R** recovers bulk, **Z** samples trace material, and **T** strips up to 7 t at the cost of up to 3 extra tonnes lost. Fly toward the loose fragments. A successful split can still leave the entire haul floating beyond tractor range.
4. In **V**, drain the extractor bin, then open **Press**. Seal loose ore, silica or ice to make room for more. Dock at the Exchange. Sell enough loose cargo to fit the pallet, **Unpack**, then sell again. Packed material still adds mass.
5. With 320 credits at a Freehold relay, install a moon drill in **V**. Select **24 t / 24 s**, return to flight, and wait for the ready signal. Open **V → Open Into Belt** within 30 seconds. Select one of the two new seams. Matching Freehold miners prioritize it, or follow its bearing yourself.

The starter route in [MiningScenarios](../../tests/FarClaim.Scenarios/MiningScenarios.cs) uses seed 41702. It recovers 19 t from the first 20 t, loses 1 t stripping the remnant and finishes with 290 credits, a full 12 t bin and two lunar seams. It checks save and resume during both the split and the lift, then replays the serialized inputs from a fresh start.

## Choosing how to work a site

| Decision | Effect in Far Claim |
| --- | --- |
| Pulse or strip | A split releases up to 8 + twice the grade in tonnes, including available trace. A smaller, softer rock can remain. The brake steadies the cutter at the cost of a slower charge. **V → Log** separates hand cuts, vapor, remote cuts and losses. |
| Send a collector | Fit a collector bay. **Y** targets the local marked seam first, otherwise the aimed surveyed rock. A normal trip costs two fuel for up to 4 t within 620 u. Lean halves fuel and tonnage and reaches 330 u. The collector takes material on arrival. A crew can get there first. **G** still collects loose debris. |
| Skim or cut ice | Look for squares on the belt plot and confirm ice with **Q**. Stay inside the moving cloud at up to 65 u/s and below 70% heat. Hold **H** for 1 t of process ice per second from the same reserve. In **Press**, turn 2 t of loose ice into two fuel, or four with a Fractionator. |
| Travel light or keep mining | A sealed pallet holds up to 4 t, rising to 8 t when docked, with a fitted plant or with a local crewed miner on duty. Only one pallet fits. The press adds heat. |
| Careful or Rush | A bore finds a separate 18–36 t deposit. Careful draws up to 4 t every eight seconds for one cell. Rush draws up to 6 t every four seconds for two cells and destroys up to one more tonne. A full bin, missing cells or lost relay stops production. Drain to the depot as space permits. Finish and empty the tap before starting another in that sector. |
| Passive drill or lunar lift | Passive recovery supplies up to 3 t every five seconds. A lift suspends that feed. Spend two cells and one silica for 24 t over 24 seconds, or four cells and two silica for 60 t over 60 seconds. Leave room for two or three rocks. A missed window reserves a third for the depot until it fits and loses the rest. |
| Test before fitting | In **F4 → Fittings → Ship Designer → Trial**, compare Bulk, Trace, Steady Pulse and Strip under identical conditions. The six-second trial uses a synthetic sustained seam. Use its output to compare designs. A natural rock can run out much sooner. |

## Evidence and design choices

Three research tracks covered active extraction, prospecting and processing, and industrial logistics. The starting build at `07130c4` already had survey scans, bulk and trace beams, debris recovery, plants, automated crews, prospecting, passive moon income and a [ship trial](22-ship-workshop.md). The table maps the distinct decisions from six games to those systems. Timing, prices, controls, geography and yields above are Far Claim design choices.

| Publisher evidence | Application |
| --- | --- |
| [Frontier's Elite Dangerous mining guide](https://www.elitedangerous.com/news/getting-started-elite-dangerous) describes prospecting, laser and core extraction, fragment collection and refining. | Keep the scan, collector and processing equipment. Seat two anchors with the existing beam to open a core. |
| [RSI's Star Citizen Mining Basics](https://support.robertsspaceindustries.com/hc/en-us/articles/360007611573-Mining-Basics) describes reading a rock, managing energy while fracturing it and working larger fragments again. | Grade changes the useful power band. The pilot can read power, progress and overcharge risk separately, then recut a remnant. |
| [CCP's EVE release notes](https://www.eveonline.com/news/view/from-extraction-to-production-live) describe depletion from residue. [Introduction to Mining](https://support.eveonline.com/hc/en-us/articles/23655785488668-Introduction-to-Mining) covers mining drones, gas collection and compression. | Debit losses at the seam, give the collector an outbound mining trip, skim ice vapor and seal a pallet with fleet assistance. The cloud shares the rock's stock to prevent duplicate recovery. |
| [EVE moon extraction](https://support.eveonline.com/hc/en-us/articles/115005404229-Moon-Mining) produces mineable fragments after a timed lift. The [Metenox drill](https://support.eveonline.com/hc/en-us/articles/14341380413212-Metenox-Moon-Drill) offers automatic recovery and [Equinox](https://www.eveonline.com/news/view/equinox-in-focus-reinvigorating-nullsec) describes its consumables. | Choose steady income or pay supplies to open a temporary opportunity. Both drills and late-game strippers respect space booked for arriving deliveries. |
| [Egosoft's X4 9.00 mining update](https://egosoft.com/news/archive/2026June_en.php) describes shifting resources and revises how probes work. [The developer interview](https://www.egosoft.com/news/archive/2026July_en.php) discusses trading opportunities from changing supply. | Direct existing miners to a specific face in a changing belt. A probe changes their destination without increasing output per cut. |
| [Hello Games' Beyond update](https://www.nomanssky.com/beyond-update/) connects surveys to industrial extraction. [Endurance](https://www.nomanssky.com/endurance-update/) describes clusters and asteroid nests in No Man's Sky. | Survey a finite underground reserve, supply a tap and choose what to do about a colony. Lifts create dense groups of new rocks. |
| [Kodera's Ring Commander](https://games.kodera.pl/games/1-62-6-ring-commander/) connects processing speed to energy and recovery in ΔV. [Salvaged Risk](https://games.kodera.pl/games/1-89-0-salvaged-risk/) describes screening for ice ahead of identification. | Compare speed, energy and lost material at a tap. Make ice useful for fuel and show a coarse signature before a full survey. |

For the probe decision, the versioned X4 update supersedes the older efficiency interpretation. For EVE, the shipped residue description and the support guide take precedence over earlier compression proposals. A source check that treated lifting a chunk as proof of collection failed a negative control. The game tracks lifting, opening, cutting, pickup and sale separately.

## Verification boundaries

Run `dotnet build -c Release` and `dotnet run --no-build -c Release --project tests/FarClaim.Scenarios`. The [desktop probes](../../src/FarClaim.Desktop/MiningProbe.cs) use staged situations for keyboard and pointer checks. The starter scenario uses campaign inputs and starting inventory. The existing victory replay covers campaign compatibility. Human discovery, preferences and long-run economic balance remain open.

The game writes version 8 saves. A version 7 save from the preceding build loaded successfully. Keep a separate copy before continuing an older campaign if you might switch back.

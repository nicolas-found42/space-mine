# Reading flight instruments and dense charts

A miner flying toward a seam needs to compare distance with scanner reach. A trader needs to compare two balances. On a crowded chart the immediate question is which system has focus. Earlier screens gave most of these readings the same cut-corner frame. This pass gives each task a different visual cue.

## Flight

In [Elite Dangerous](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/359320/ss_4e5dd596e31a5342497f873068d4d0bd48349548.jpg?t=1759842966) the scanner and status arcs sit just below the line of travel. [Dyson Sphere Program](https://huggingface.co/datasets/taesiri/SteamScreenshots/resolve/main/1366540/4041380322481871.jpg) places two numbers on opposite sides of a dial. [Driftlode](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/5595190/718a1a9db2a4955c41dd6aa4c8540d71f871cff4/ss_718a1a9db2a4955c41dd6aa4c8540d71f871cff4.jpg?t=1796464456) puts the radar at lower left and hull and cargo at lower right, leaving the rock visible. [ΔV](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/846030/ss_0affe4f7ade03dbaf79d61c928c2e0bb9fa45666.jpg?t=1772017493) groups several precise readouts along the bottom.

Far Claim keeps the ship and seam in the field. The radar rim breaks hull and shield into quarters. The speed marker shows the fraction of rated speed, with a mint strip for docking speed. The hold has countable bays. Heat has threshold marks at 70% and 90%. The scanner has its own range scale and shows the bound key when ready. In this frame the seam is 459 units away with 900 units of reach.

**Before** · The bright scan button dominates the lower right.

![Cockpit with an unbroken radar rim and large scan button](media/flight-before.png)

**After** · Read the tick just past halfway under the bearing. The line from the station identifies the berth.

![Cockpit showing the new scanner range, quarter rings and speed scale](media/flight-after.png)

## Sector atlas

[X4](https://huggingface.co/datasets/taesiri/SteamScreenshots/resolve/main/392160/2500146249940634145.jpg) places object lists and orders on either side of the map. [Falling Frontier](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/1280190/ss_ff8e2f63b3819fcfe3323860688480180f5cfe97.jpg?t=1797516147) uses arcs to show spatial relationships and puts ship controls beside the scene. In Far Claim the inspector keeps the full sector record. On dense charts, ordinary unclaimed sectors use small points. Hover or keyboard focus restores detail. Ports, claimed systems, deadspace, the waypoint and the flagship retain their larger symbols. Sector hit areas stay the same.

**Before** · Each of 100 systems has a disk and rim.

![Atlas with full planet icons throughout the chart](media/chart-before.png)

**After** · The brackets mark the selected system. The inspector shows the full buffer message.

![Atlas with point markers, emphasized claims and the Iron Haze inspector](media/chart-after.png)

## Exchange and fittings

[Star Traders](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/335620/ss_588d98af6a15b168f53615d5f40a0f0b9a375890.jpg?t=1745422887) pairs a commodity ledger with a purchase inspector. [Starcom](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/863590/ss_e7b9ddbf854d54020e54bd9b8e88299dfaefa568.jpg?t=1723657109) separates selling and buying into aligned columns. [Endless Space](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/208140/ss_1037cc176b5042200f42867c7038146246cabb91.jpg?t=1789465751) uses leader lines to connect installed components to a hull.

Far Claim aligns tonnes at the right edge of each column. Empty stock keeps its numeric zero and loses its bar. The selected material has a colored edge and a check mark. The same edge cues the proposed module in Fittings. The ship and both trade outcomes remain visible while choosing a lot.

**Before** · Empty bins and full bins both have segmented tracks.

![Exchange with repeated tracks across six commodities](media/exchange-before.png)

**After** · With eight tonnes aboard, buying five leaves 154 credits and selling five leaves 344. The financial result is unchanged.

![Exchange with aligned balances and capacity marks only for positive stock](media/exchange-after.png)

## How the references were used

The local review set contains 384 additional frames from 55 games. Of these, 317 came from Steam and 67 from the [SteamScreenshots dataset](https://huggingface.co/datasets/taesiri/SteamScreenshots) for X4 and Dyson Sphere Program. The gallery keeps the downloaded files at source resolution, at least 1920 × 1080. Only the Far Claim captures are stored here.

The screen used file hashes, edge detail, Jev estimates of visible interface content and legibility, then image similarity against the earlier set and other candidates. Contact-sheet review removed another 39 frames from 423 finalists. This deliberately favors legible instruments over scenery. The sample includes promotional gameplay frames and community captures from different builds. A still cannot demonstrate input timing, discoverability or how players divide attention.

Five paths from curated lists to implementation details informed the design.

| Starting list | Source observation | Application |
| --- | --- | --- |
| [Dual Universe](https://github.com/DropSnorz/Awesome-DualUniverse/blob/8780158fd9d72441ed4c38acd0f276888c1d7642/README.md#L31) | [Orbital HUD](https://github.com/Dimencia/DU-Orbital-Hud/blob/b752a4ea6d7e7c238037b275f6ea1fc39e02d2c3/src/ButtonHUD.lua#L2319-L2331) prints speed in km/h. | Keep an exact number alongside our own docking scale. |
| [Open-source games](https://github.com/smshahbaj/awesome-open-source-games/blob/HEAD/README.md#L85) | [FreeOrion](https://github.com/freeorion/freeorion/blob/e1080068ffff83bd53c27058801aed72cff0f3a1/UI/SystemIcon.cpp#L433-L452) switches system art at a width threshold. | Use smaller marks when the chart is dense. |
| [Open-source games collection](https://github.com/michelpereira/awesome-open-source-games/blob/HEAD/README.md#L396) | [Endless Sky](https://github.com/endless-sky/endless-sky/blob/5ce50d2f8aa9b900c47de947e6695195b267fa48/data/_ui/interfaces.txt#L1218-L1248) anchors player status at the top right. | Keep a stable edge for ship status during work. |
| [Air traffic control](https://github.com/arquicanedo/awesome-air-traffic-control/blob/240f9c031624f0e65e66a84d4e2863447e2f754a/README.md#L32) | [omniatc](https://github.com/SOF3/omniatc/blob/530f6fc95efbb78d5f676f874469612eaa72430c/omniatc-client/src/render/twodim.rs#L35-L62) layers labels above vectors and rings. | Keep numbers and labels clear of range marks. |
| [MonoGame](https://github.com/aloisdeniel/awesome-monogame/blob/c6210d600bdd436bbef87ab6abc2152ea9a721ae/README.md#L65) | [Myra](https://github.com/MyraUI/Myra/blob/f605da2bba59074d0ad0f2de529f24a57489a080/src/Myra/Graphics2D/UI/Widget.cs#L961-L985) distinguishes pressed, focused and hovered states. | Reserve strong outlines for focus, hover and hazards. |

An [on-road AR study](https://arxiv.org/abs/2505.00879) found that drivers detected fewer stimuli in time as display tasks became more demanding. [GraphMaps](https://arxiv.org/abs/1705.05479) uses zoom levels to organize graph detail. These motivated the quieter scan prompt and density-dependent atlas symbols. Neither study tested Far Claim.

## Reproducing the comparison

Run the Release desktop executable with `--capture <output-directory>`. Compare frames `01-cockpit`, `02-atlas` and `160-exchange-balance-preview`. For the compact pass set both `FAR_CLAIM_COMPACT_CAPTURE` and `FAR_CLAIM_REDUCED_CAPTURE` to `1`.

The before images use the renderer from `5e2efb1` with capture seed 41702 and updated directional-focus and named-landmark fixtures. The original probe expected the wrong neighbor below Home. The matched baseline later stopped at the territory check. The revised fixture uses the nearest chart position for adjoining territory, since a lane can cross other sectors. The full updated probes finished at 1440 × 900 and 1024 × 640. New games still choose their own seed.

Jev's repeated-box assessment decreased on the atlas, in combat and during extraction, and increased on the exchange, in fittings and slightly in the idle cockpit. These mixed single-frame judgments guide inspection. The layout and contrast probes check geometry and text, and no blind player study was run.

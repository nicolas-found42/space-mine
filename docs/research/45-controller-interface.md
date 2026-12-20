# Finding the next action on a controller

A new pilot needs to know where to go, what a button will do and when money changes hands. The [controller guide](../controls.md) gives the short route.

## One place to look during approach

On chart 41702, start training with a controller and survey with X. The original approach split the goal between a panel over the station and another beside the gauges.

![Original approach with two instruction areas](media/pad-before.png)

The lower right now shows the load target, closing distance, sticks, brake and cutter together. The ship and its direction arrow remain visible. Combat warnings take priority.

![Approach with the next action beside the range readout](media/pad-after.png)

## A menu that stays open

[Baldur’s Gate 3](https://blog.playstation.com/2023/09/05/how-baldurs-gate-3-adapts-its-expansive-rpg-gameplay-for-your-dualsense-controller/) groups actions in customizable radial menus. [Diablo IV’s UI development update](https://news.blizzard.com/en-us/article/23308274/diablo-iv-quarterly-updatefebruary-2020) describes grid layouts for navigation. We grouped destinations on a grid so the D-pad can step between named choices. Hold View or Create, release it and take as long as needed. A tap still opens Atlas.

![Command with Field guide selected, a description under each destination and locks on Fleet and Charters](media/pad-command.png)

[Minecraft Bedrock](https://feedback.minecraft.net/hc/en-us/articles/360004127392-Minecraft-1-2-1-Bedrock) added a free inventory cursor. [Civilization VI](https://support.civilization.com/hc/en-us/articles/37661409606547-Civilization-VI-Console-FAQ) delays console tooltips until the cursor rests. Here, pointing leaves the name visible and shows the target immediately. The description stays in the tile. [Stellaris](https://www.paradoxinteractive.com/media/press-releases/paradox-interactive/stellaris-console-edition-arrives-for-xbox-and-ps4-today) documents adapting its interface and controls for console. Its announcement provides no basis for choosing a specific stick curve.

## Separate inspection from payment

On the original controller path, selecting Vector lattice spent 457 credits immediately in the funded fixture. Compare now shows the consequences first. The pilot can see the higher power draw and heat alongside the acceleration gain. Keep current starts under the ring. The quote and purchase use the existing refit or full trade-in rules.

![Vector lattice comparison with 50,000 credits now and 49,543 after installation](media/pad-compare.png)

## Implementation references

Each list led to a separate code inspection. These are implementation examples. They cannot establish that a new player will understand a screen.

| List | Code | Application |
| --- | --- | --- |
| [Awesome Steam Machine](https://github.com/royalstrawberry/awesome-steam-machine/blob/fad3288a1fe48c028790217dde560e80da9289bd/README.md#L118) | [AntiMicroX precision curve](https://raw.githubusercontent.com/AntiMicroX/antimicrox/d3945b383b08dd77e96a21b1661a8a8b7122589d/src/joybuttontypes/joybutton.cpp#L1073-L1092) | Slow small movements over a target and retain fast travel at full tilt. |
| [Awesome MonoGame](https://github.com/aloisdeniel/awesome-monogame/blob/c6210d600bdd436bbef87ab6abc2152ea9a721ae/README.md#L128) | [Apos.Input button transitions](https://github.com/Apostolique/Apos.Input/blob/aedb57c2b4fa52340bbb9485301896cb0fb57394/Source/Track/GamePadCondition.cs#L94-L101) | Act on the press edge so a held button cannot buy twice. |
| [Awesome Game Engine Dev](https://raw.githubusercontent.com/stevinz/awesome-game-engine-dev/94960ef8b0eb3abaec0731872a1b17fde28d8c47/README.md) | [Apos.Gui directional repeat](https://raw.githubusercontent.com/Apostolique/Apos.Gui/6c23a326b0e8bbf489d3e0f03fdec32b66be8800/Source/Bindings.cs) | Transfer selection from the cursor to directional focus. |
| [Awesome Space Simulators](https://github.com/Everdustapp/awesome-space-simulators/blob/fabdb4c2d1eed439417823bfdc069084a39fc1e5/README.md#L63) | [Orbiter HUD modes](https://github.com/orbitersim/orbiter/blob/1f4bde6ea00980a2c9dc7b984e17c6d61fc021ff/Src/Orbiter/Pane.cpp#L413-L440) | Give the active task its own display area. |
| [Awesome Open Source Games](https://github.com/michelpereira/awesome-open-source-games/blob/02e354e3d79a8124c7c95e6354a1c135d2257fa6/README.md#L451) | [Unknown Horizons trade hints](https://github.com/unknown-horizons/unknown-horizons/blob/bd75b6825820c1dc52f41e01099e5f165bcc5700/horizons/gui/tabs/buyselltab.py#L315-L337) | Explain a proposed transaction with the values used to price it. |

[Bihani et al.](https://arxiv.org/html/2511.01826v1) found an advantage for visual enhancements in a curved-display targeting task. [Yao et al.](https://arxiv.org/html/2408.01991v3) found a separated HUD easiest to read in their motion study. These motivated checking the ring and backed gauges at different resolutions. Neither study measures beginner performance with this stick and menu.

## Hugging Face search

Ten searches included Hub cards and CLI metadata. [HUD-Image-Detection](https://huggingface.co/datasets/shuaishuaicdp/HUD-Image-Detection/blob/613ebcd737a437704892d3a7cbbbfb6bbaf14c9b/README.md) labels regions, [Meiki](https://huggingface.co/rtr46/meiki.text.detect.v0/blob/a9cffa4f60cbf72ddb87edf19c6f98a01cd042e6/README.md) detects text and [ScreenSpot-Pro](https://huggingface.co/papers/2504.07981) identifies small targets as a challenge. [Widget Captioning](https://huggingface.co/datasets/bevaya/RICO-WidgetCaptioning) and [ClickWise](https://huggingface.co/datasets/yoonsik-park/clickwise/tree/3944aa63007e126806c4b0c969fb10306c91356d) offer ways to think about control names and unavailable targets.

[Analog logs](https://huggingface.co/datasets/obaydata/world-model-gameplay-recording), [Bleeding Edge samples](https://huggingface.co/datasets/microsoft/bleeding-edge-gameplay-sample), [Lumine2](https://huggingface.co/datasets/LumineResearch/Lumine2-data/blob/935e1050bd11cf45415c475a9ce89f73c232ef46/README.md), [Minecraft recipes](https://huggingface.co/datasets/KuroTo4ka/minecraft-crafting-vqa-ru-en) and [Diablo trace metadata](https://huggingface.co/datasets/yinhuankuang/rl-game-traces-diablo-4/blob/06cedb26c89ad38d6304cd0670a0e47feedb107f/README.md) did not establish a novice path from left-stick movement through confirmation and resulting state. No third-party dataset or model ships with the game.

## Repeat the check

```sh
FAR_CLAIM_CONTROLLER_CAPTURE=1 FAR_CLAIM_CAPTURE_SIZE=1440x900 \
  dotnet run -c Release --project src/FarClaim.Desktop -- --capture /tmp/far-claim-pad
```

The [probe](../../src/FarClaim.Desktop/ControllerProbe.cs) drives the input handler, checks the destination, exercises disabled choices, and injects a docked ship with 50,000 credits. It cancels Vector lattice, installs Spindle torch with a held Cross and checks the quoted balance of 49,778. It also tests nested Back, disconnect and a second press on the default full trade-in choice. Physical controller feel and first-time player understanding still need a playtest.

## Find a button by its position

The earlier handbook grouped symbols and actions into three lists. To find the Atlas button, you first had to know the symbol for Create.

![Previous handbook with flight and menu actions in three lists](media/layout-before.png)

Hold Create or View in flight to open Command. Press Square or X to see the layout. Follow the line from a button to its flight action. A second line describes its menu use. The left stick frees the cursor from the highlighted choice, and the D-pad snaps it back onto a choice.

![DualSense layout with the sticks together below the touchpad and Create on the left](media/layout-ps5.png)

With icons on Auto, pressing a button on a second controller switches the prompts and the diagram. The Xbox left stick sits above its D-pad. The PlayStation 4 layout uses Share in place of Create. A device that reports only a generic name and no recognized vendor defaults to Xbox. Change the icons in Settings if the driver hides the model.

![Xbox layout with offset sticks and the View button between them](media/layout-xbox.png)

# One interface for every screen

The old interface mixed two typefaces, capitals everywhere, cut corners, glows, segmented bars, corner brackets and an icon beside most captions. Several things competed for attention on each screen, and the same kind of control looked different from page to page. This note records the rules that replaced it and the sources behind them. The code is described in [flight presentation](../implementation/presentation.md#interface-system).

## How the research ran

DeepSeek V4.1 Flash children read awesome lists for game UI, open source space games, design systems and fonts, then followed the lists into the repositories. Others studied flight HUDs, strategy and trading screens, accessibility guidance, and screenshots and design write-ups of comparable games. Two children audited every existing screen capture. One took apart the interface of a local copy of Space Pirates and Zombies, read-only. No art, text or layout from it is used here, and none of its files left the machine.

The children reported far more than this note cites. Only claims checked by hand against the source page, and verified with Jev, are listed below.

## What the sources say, and the rule we took

| Source | What it says | Rule here |
| --- | --- | --- |
| [Xbox accessibility guideline 101](https://learn.microsoft.com/en-us/xbox/accessibility/xbox-accessibility-guidelines/101) | Default text on a console should be at least 18 px at 1080p. Sentence case is easier to read than capitals. Text should scale to 200%. | Labels are drawn in sentence case. No text is drawn below 13 px on the 900-line canvas, and UI scale goes up from there. |
| [Xbox accessibility guideline 102](https://learn.microsoft.com/en-us/xbox/accessibility/xbox-accessibility-guidelines/102) | Text needs 4.5:1 contrast, or 3:1 when large. Inactive elements need 3:1. | Every label in every capture is measured against 4.5:1 or 3:1. Disabled text is held to the same bar. |
| [EVE Online, Improving Photon UI](https://www.eveonline.com/news/view/improving-photon-ui) | Buttons, tabs and window headers were converged into a single style. | One control draws every button, tab, list row, switch and stepper. |
| [EVE Online, A New Way to Test Features](https://www.eveonline.com/news/view/a-new-way-to-test-features) | One colour marks the main action. Another is reserved for warnings. | One solid amber button on a screen marks the next action. Red marks danger. |
| [Pioneer's default theme](https://github.com/pioneerspacesim/pioneer/blob/5aa96504b9c53cd2d27684506f6bbc3e896ef10c/data/pigui/themes/default.lua) | Colours are named by role over a shared neutral palette. | `Ink` names roles. Panels are neutral graphite, so colour only ever means something. |
| [Dead Space interface talk](https://www.polygon.com/2013/3/31/4166250/dead-space-user-interface-gdc-2013) | A consistent colour language lets players read state without a legend. | Mint is healthy, amber needs attention, red is critical, blue is information. The word is always printed too. |
| [Factorio, FFF-246](https://factorio.com/blog/post/fff-246) | In a dialog, left goes back and right continues. Escape goes back. | Cancel sits left of confirm, and Escape is shown on the cancel button. |
| [Starsector, Revisiting the Intel UI](https://fractalsoftworks.com/2018/05/07/revisiting-the-intel-ui/) | List items can have different heights, depending on how much they need to say. | A selected row can open to show its choices. Other rows stay short. |
| [Homeworld 3, War Games feedback](https://www.homeworlduniverse.com/war-games-feedback/) | Players asked for a smaller HUD, so the default was dialled back and a scale slider added. | Free flight shows one instrument plate and one action card. Systems appear when commands are open. |
| [Space Pirates and Zombies developers](https://www.gamedeveloper.com/business/from-indies-to-indies-space-pirates-and-zombies-spaz-) | They reworked almost every screen, which took nearly four months. | Every screen changed together, so no page keeps the old style. |

The text floor misses the console guideline. Thirteen canvas pixels is about 16 px at 1080p, below the 18 px it asks for. UI scale covers the gap for players who need it.

From the local game we took two principles. A status readout should keep its place in every mode. A price or requirement belongs beside the thing it buys, not in a separate panel.

## What we rejected

- **Icons beside captions.** They repeated the word next to them. Icons remain where they carry meaning alone, such as cargo types, banners and facilities.
- **A monospaced body face.** It gave the interface a terminal look and wasted width. Barlow's figures are even enough for our tables, which align on the right.
- **Decorative frames.** Brackets, chamfers and hazard stripes drew the eye to edges instead of contents.

## How it was checked

A reviewer with the brief of a fussy interface lead went through the full, compact, reduced-motion, new-campaign and opening captures, logged each fault, and repeated the pass after the fixes. Capture probes still click every control by its label. They also fail on overlapping map marks, clipped gauges, disabled controls that give no reason, and text below the contrast bar. Agents did this review. No person has played the new interface yet.

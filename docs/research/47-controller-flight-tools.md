# Controller flight tools and single-press parity

A controller could already fly, mine, dock, trade, use the Atlas and operate every management deck. Several flight actions still needed a keyboard or a simultaneous chord, so a pad-only pilot lost tools that are part of the game. The [controller guide](../controls.md) lists the new route.

## What the code audit found

| Flow | Finding before this change |
| --- | --- |
| Drift, dash, vent and power bus | Keyboard actions only. The controller mapped sticks, triggers, shoulders, face buttons and four D-pad positions with no spare button. |
| Launch cutter, launch tender, operate plant | Keyboard actions only (`Y`, `G`, `K`). |
| Flight computer | The helm tracking references, maneuvers, orbit and range trim had keyboard shortcuts only. `DrawHelm` printed those keys even while a pad was active, and the handbook hid its flight-guide shortcut for controller users. |
| Escorts | Wing orders worked as a LB+D-pad chord, but formation, spacing and group jump had no controller path. |
| Long holds | Boost and travel already had optional toggles. Cut and fire required holding a trigger for the whole mining run or fight. |
| Analog response | Stick dead zone and axis inversion existed, but there was no response-curve adjustment; the default illustration used the same speed across all tilts. |

The existing automated controller probe covered menus, rebinding, cursor movement and Atlas plotting. It did not reach the missing flight verbs, which matches the gap in the controller layout page.

## External guidance checked

Keenable retrieved primary text from [Microsoft's Xbox Accessibility Guideline 107](https://learn.microsoft.com/en-ca/xbox/accessibility/xbox-accessibility-guidelines/107) and the [Game Accessibility Guidelines full list](https://gameaccessibilityguidelines.com/full-list/). TypeSafe Jev verified these claims against the retrieved excerpts (9 verified, 0 contradicted):

- Give players in-game control remapping, ideally by action rather than only swapping buttons.
- Offer toggles or auto-holds for controls held for long periods such as firing.
- Let players change analog sensitivity by at least 50% from the default.
- Keep UI navigation to single, non-simultaneous presses and avoid requiring two buttons at once.
- Where a chord or long hold cannot be avoided, provide a less demanding alternative.
- Prefer simple controls or a simpler alternative, and provide alternatives to requiring buttons to be held down.

These guidelines informed the shape of the change; they do not prove that a new player will discover or enjoy it.

## What changed

- Hold **Triangle** (PlayStation) or **Y** (Xbox) in flight for **Flight tools**. A tap still opens **Mining**, and the panel pauses while open. The first controller press is enough to use every tile; LB/RB switch the three pages and the tabs are also ordinary focus choices. See [Flight page](../media/pad-tools-flight.png), [Helm page](../media/pad-tools-helm.png) and [Convoy page](../media/pad-tools-convoy.png).
- **Flight** holds dash forward/left/right, vent heat, a drift toggle, power bus, launch cutter, launch tender, operate plant, flight computer, pause and plan, and the Pilot Handbook.
- **Helm** holds all six tracking references, match velocity, approach, hold station, orbit/reverse, and range tightening/widening. Disabled tiles name a missing reference or docking state before activation.
- **Convoy** holds formation, spacing, jump all/ready, wing attack/cover/regroup/hold, release flight computer, save campaign, Mining operations and Field guide. Wings missing an escort name the Fleet assignment instead of failing silently.
- **Input Options** adds Cut and Fire trigger hold/toggle choices and a 50–150% stick response curve that keeps full deflection while changing small-tilt precision. Toggle cut and fire also work from keyboard and mouse by the same latch; braking or berthing releases them. See [Input Options](../media/pad-input-options.png).
- The helm HUD, controller layout page and command hint now point to the panel when a pad is active. Keyboard behaviour, bindings, deck navigation and existing controller buttons are unchanged. See the [updated DualSense layout page](../media/pad-layout-ps5.png).

## Reproduce

```sh
FAR_CLAIM_CONTROLLER_CAPTURE=1 FAR_CLAIM_CAPTURE_SIZE=1440x900 \
  dotnet run -c Release --project src/FarClaim.Desktop -- --capture /tmp/far-claim-pad
```

`ControllerToolsProbe` runs after the original controller checks. It verifies that Tap Y still opens Mining, hold Y opens Flight tools, the three pages and disabled reasons render, cursor clicks drive representative actions on every page, dash/vent/drift/power/launch/plant/computer/helm/formation states change, Dash right keeps its direction while the movement stick is held fully left, and toggle/response settings round-trip. Captures `tools-flight`, `tools-helm`, `tools-convoy` and `tools-convoy-escort` are written to the capture directory. The text contrast gate covered 1118 labels in that run. Physical controller feel and first-time discovery remain independent playtest evidence.

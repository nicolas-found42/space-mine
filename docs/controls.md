# Controls and campaign settings

These are the default bindings. **F10** opens the Pilot Handbook with your current keys and controller map. Change bindings under **Esc → Settings → Keyboard**.

## Flight and mining

| Input | Action |
| --- | --- |
| W, A / D, Space | Thrust, turn left or right, brake. Release thrust to coast. |
| Mouse, Shift, L | Aim with the pointer, hold cursor aim, cycle flight assist. |
| U, comma / period, Backspace | Reverse, slide left or right, turn and stop. |
| N, I, B | Shield burst, travel spool, tune power. |
| Backtick, left Alt, slash | Drift, dash, vent heat. |
| Q, V | [Survey](learn.md#survey-and-recovery), open Mining. Choose full circle or a forward cone in Mining. |
| R or left mouse | Cut with the selected mode. Hold the middle button and use 1–5 or the wheel to switch modes. |
| Z, T, X + Space | Precision cut, strip with material loss, steady a core pulse. |
| H, Y, G, K | Skim a cloud, launch a cutter, launch a tender, operate a fitted plant. |
| F or right mouse | Fire. Loose cargo and rocks can intercept shots. |
| E | Dock or release. Follow the [berth approach](index.md#make-your-first-sale). |
| O, C, J | Flight guide, lock a gate, jump in range. |

To board a disabled hostile ship, bring at least two crew within 240 units. Select **Board** with at least two seconds of subsystem failure left. Stay in range for two seconds. One crew member transfers to the captured hull.

## Decks and navigation

| Input | Action |
| --- | --- |
| F1, F2, F3, F4 | Cockpit, [Fleet](crew.md), Charters, Station. |
| Tab, M or F6 | Atlas. Select a neighbor to lock its lane. |
| R, G in Atlas | Add a waypoint, plot a course. |
| 1–4 in Atlas | Claims, Routes, Markets, Production. |
| P, F7 | Pause planning, Home defense. |
| F5, F8 | [Save or restore](saves.md#recover-a-previous-save). |
| F11, Esc | Toggle display mode, open Settings or go back. |
| Arrows, Enter | Move focus and activate the selected control. |

## Controller and accessibility

The left stick controls thrust and strafe. The right stick aims. Use **X** to survey, the left shoulder to brake and **A** to berth. On a deck, use the D-pad to move, **A** to select and **B** to go back.

Choose **Controller** under Keyboard, select a flight action and press the new button. Its old action moves to the freed button. **Start** cancels binding. Deck navigation stays fixed.

On macOS, toggle announcements in **Settings → Audio Mixer** or with **Control + Shift + F9**. **Control + Shift + F10** reads the ship’s current status. See [accessibility and input checks](implementation/controls.md) for tested coverage.

## Campaign settings

Choose these on [the chart](learn.md#the-chart) before launch.

| Setting | Effect |
| --- | --- |
| Campaign seed and Lanes | Pick a seed or randomize it. Switch from Classic to Seeded for a different lane preview. |
| Charted systems and Deadspace passages | Choose 9–12 systems and up to two transit-only sectors. |
| Core security | Suppress raider pressure within 0–2 hops of Home. |
| Belt richness | Scale asteroid resources from 0.5× to 2×. |
| Rival fleets and Rival aggression | Choose 0–3 rivals and 0.5× to 2× aggression. Inactive fleets keep their ports open. |
| Crisis strength | Switch crises off or set strength from 0.5× to 2×. |
| Peaceful sandbox | Disable war and frontier crises. |
| Ironman | Autosave with in-flight restore disabled. |
| Relaxed deadlines | Give freight contracts 50% longer delivery windows. |

**Practice** opens short drills. **Data Mods** selects a [local pack](implementation/data-mods.md) for the next launch.

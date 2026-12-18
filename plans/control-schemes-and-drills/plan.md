# Control schemes, controller support, and medal drills — implementation plan

Status: plan agreed in grilling rounds (Q1–Q15, all confirmed). One branch, one PR, one acceptance pass. No players exist yet, so persistence formats may be designed freely.

## Settled decisions

| # | Decision |
|---|---|
| Q1 | New **Keyboard + mouse** scheme is ship-relative (W/S thrust/reverse, A/D strafe, nose on mouse). Selectable alongside the existing tank controls, which stay the default. No screen-relative twin-stick movement. |
| Q2 | Scope = PlayStation + Xbox **glyph families** and named **pad mapping presets**. Multiple physical pads at once: out of scope. Starting families: DualSense (PS5) and Xbox Series X\|S. Glyph family is a manual setting (MonoGame cannot reliably auto-detect pad family). |
| Q3 | Ship physics: **teach only**. No base physics constant changes (166 scenarios and replay digests pin them). Optional assist toggles are a separate future decision. |
| Q4 | Schemes selected per device in **Settings → Controls**, persisted globally like `bindings.json` today. Manual rebinding still exists; any custom edit forks the scheme into **Custom**. Hardcoded hint strings are converted to binding-driven labels **in this scope**. |
| Q5 | Phantom-cursor fix folded in: cursor-aim engages **only after actual mouse movement**; a keyboard-only configuration disables it entirely. |
| Q6 | First-run **"how do you want to fly?"** picker. |
| Q7 | No existing players — no migration worry. |
| Q8 | Picker appears on fresh install only (no settings/bindings file), once, before the chart on an empty slot, skippable, remembered; pre-highlights Controller when a pad is connected, else Classic keyboard. |
| Q9 | Keyboard + mouse layout: W/S thrust/reverse, A/D strafe, Space brake, Q survey, E dock, mouse aim (after real movement), LMB cut / RMB fire primary with R/F as alts, **Left/Right arrows as turn fallback**. Scheme is opt-in; the owner's own default stays controller or keyboard-only. |
| Q10 | Two pad presets at launch: **Standard** (today's map) and **Swapped sticks** (absorbs today's `SwapFlightSticks`). Glyph family is its own setting. No third preset yet. |
| Q13 | 20 drills in 5 categories (catalog below); Practice menu becomes a categorized list showing medals; today's 3 drills absorbed as #1/#5/#9. |
| Q14 | Medals are **time-based** gold/silver/bronze per drill. Thresholds are **designer-set data**, calibrated by real playtest runs per `docs/playtesting.md` — never derived from a perfect AI run (unattainable). Per-drill time limit above bronze; crossing it = "completed, no medal" if the objective was met, else DNF. Best time + medal persist across sessions in a profile file. |
| Q15 | One branch, one PR, everything together. Acceptance bar unchanged (below). |

## Current state (verified facts)

- Keyboard bindings live in `InputBindings.Actions` (`ActionBinding` records: id, label, default key, `BindContext`, optional) persisted to `bindings.json`; contexts: Global, Flight, Helm, Radial, Deck, Atlas. Alternates exist (`ThrustAlt`, `BrakeAlt` = S, arrow turn alts…).
- Controller: `InputBindings.FlightActions` + `FlightButtons` map, `SwapFlightSticks` bool, `PadLabel` renders Xbox dialect only (A/B/X/Y, LB/RB, LT/RT, L3/R3). Only `GamePad.GetState(PlayerIndex.One)` is read (`FarClaimGame.cs:365`); vibration likewise.
- Cursor aim (`FarClaimGame.cs:713-722`) engages from the cursor's resting position; `MouseSteering` defaults true (`InputBindings.cs:396`); any keypress clears `controllerActive` (`ControllerInput.cs:87-96`); with `Turn == 0` the ship auto-steers toward `Aim` with no deadzone (`Flight.cs:135-137`, `AimRate` at `Flight.cs:660-665`); the mining beam casts along `ship.Heading` (`Flight.cs:373-381`). This is the phantom-steering defect.
- Hints are mostly binding-driven (`Shortcut(Bind.x)` → `KeyLabel`, `FlightKey(Buttons.x)`), but hardcoded strings exist at `MiningView.cs:30-33` ("R CUT Z TRACE…") and `Helm.cs:249` ("SHIFT J all CTRL J ready").
- `FlightAssist { Coast, Free, Course }` (`Domain.cs:478`); mass-based turn rates; heat tapers output above 80%; HUD already predicts brake distance and impact time (`Helm.cs` `DrawDriftWarning`); helm computer references 1–6 + maneuvers 7/8/9/0 (`Helm.cs`).
- Practice range (`Practice.cs`): 3 drills, 60 s each, score-based, best kept **per session only** (`drillScores[3]`, "BEST THIS SESSION"); campaign restored untouched on exit. Drills run through the same input path as flight, so they are automatically scheme-agnostic.
- Recordings store `FlightInput`, not raw keys — scheme changes do not affect replay digests or the 166 scenarios.

## Work items

### WI-1 — Scheme infrastructure
New `src/FarClaim.Desktop/ControlSchemes.cs`: a scheme = named profile of (keyboard map, pad map, aim-mode flags). Registry: **Classic** (today's defaults), **Keyboard + mouse** (WI-6), **Custom** (forked on any manual rebind). Application layer pushes a scheme's map into the existing `InputBindings`/`FlightButtons` structures so all downstream readers (`Down(Bind.x)`, `Shortcut`, `FlightKey`, Wake Check-Out) keep working unchanged. Persistence: `bindings.json` v2 stores active scheme id + per-action overrides; `settings.json` gains `KeyboardScheme`, `PadPreset`, `GlyphFamily`, `FirstRunCompleted`. Settings → Controls gains three selectors (keyboard scheme, pad preset, glyph family) above the existing rebinding table; editing any binding sets scheme = Custom.

### WI-2 — Phantom-cursor fix
Track real mouse movement (`mouse.Position != lastMouse.Position`). `cursorAim` additionally requires: scheme permits mouse aim **and** actual movement has occurred since launch (per cockpit entry). Keyboard-only configuration (Classic with CURSOR STEERING off, or any future keyboard-only scheme) never engages cursor aim. Existing Settings toggle still overrides off. Touches `FarClaimGame.cs` `ReadInput` and `MouseFlight.cs`.

### WI-3 — Glyph families
`PadLabel` (`ControllerBindings.cs:19-27`) becomes family-aware: Xbox (current labels) and PlayStation (Cross/Circle/Square/Triangle, L1/R1, L2/R2, L3/R3, D-pad arrows). All controller hints (`FlightKey`, `ControllerFlightHint`, `ControllerDeckHint`, Wake Check-Out pad hints, handbook) flow through it. Setting: `GlyphFamily` in Settings → Controls.

### WI-4 — Pad presets
**Standard** = today's `FlightActions` map. **Swapped sticks** = today's `SwapFlightSticks` behavior, re-expressed as a preset (the bool is absorbed; settings UI selects presets instead). Preset application rewrites `FlightButtons`.

### WI-5 — First-run picker
Shown when `FirstRunCompleted == false` and no bindings file exists, once, before the chart on an empty slot; skippable (skip = Classic defaults); remembered via `FirstRunCompleted`. Cards: **Classic keyboard**, **Keyboard + mouse**, **Controller** (pre-highlighted when `GamePad.GetState(PlayerIndex.One).IsConnected`). Controller card carries the glyph-family choice (Xbox/PlayStation) — detail flagged below. New small deck/overlay; reuses `Control`/`hotspots` focus patterns so keyboard + pad navigation work on it.

### WI-6 — Keyboard + mouse scheme
Ship-relative map: W/S = thrust/reverse, A/D = **strafe** (reuses `Bind.StrafeLeft/Right`), Left/Right arrows = turn fallback (`TurnLeftAlt/TurnRightAlt` promoted in this scheme), Space brake, Q survey, E dock, mouse aim primary (engages after real movement per WI-2), LMB cut / RMB fire primary (already wired in `ReadInput`), R/F remain as keyboard alts. Implemented as scheme data in WI-1's registry — no new flight-model input path.

### WI-7 — Hardcoded hint conversion
Convert `MiningView.cs:30-33` beam hints and `Helm.cs:249` wing strip ("SHIFT J all CTRL J ready") to `Shortcut(Bind.x)`/`FlightKey` composition; grep sweep for any other hardcoded key strings in draw code. Acceptance: with each scheme active, every visible hint matches the active map.

### WI-8 — 20 drills with medals
New `DrillCatalog.cs` (desktop side): data per drill — id, name, category, setup action (builds the practice campaign state, extending `Practice.BeginDrill`), objective predicate, time limit, gold/silver/bronze target times. `Practice.cs` rewrite: categorized menu (5 groups) with per-drill medal display; run timer replaces the flat 60 s; objective completion stops the clock and awards the medal tier; limit crossing ends the run (completed-no-medal or DNF per Q14); best time + medal persisted to a profile file (e.g. `drill-progress.json` under `GameSettings.Folder`). Thresholds: initial designer-set values in the catalog, then calibrated during acceptance by playtest runs (agent persona + owner) per `docs/playtesting.md` — **not** computed from bot runs. Today's 3 drills are re-expressed as catalog entries #1 (brake zone, from the flight drill), #5 (bulk cut, from the mining drill), #9 (destroy the rig, from the combat drill).

Drill catalog (approved in Q13):

| # | Category | Drill | Objective (time-medaled) |
|---|---|---|---|
| 1 | Flight & momentum | Brake zone | Stop inside a marked zone from speed |
| 2 | Flight & momentum | Slalom | Pass 5 gates in sequence |
| 3 | Flight & momentum | Drift corridor | Hold drift through a marked lane |
| 4 | Flight & momentum | Docking | Berth inside the ring under 105 u/s |
| 5 | Mining | Bulk cut | Extract 20 t as fast as possible |
| 6 | Mining | Survey sweep | Survey 3 boulders, then cut |
| 7 | Mining | Precision trace | Assay a grade-3 vein |
| 8 | Mining | Core split | Steady a core pulse (X+Space) |
| 9 | Combat | Destroy the rig | Destroy the hostile rig |
| 10 | Combat | Shield discipline | Win using shield bursts |
| 11 | Combat | Heat discipline | Win without venting lockout |
| 12 | Combat | Boarding | Disable, then board with 2 crew |
| 13 | Helm & navigation | Gate approach | Track gate + approach maneuver |
| 14 | Helm & navigation | Cargo recovery | Track cargo + match velocity |
| 15 | Helm & navigation | Orbit hold | Hold station around a moving rock 10 s |
| 16 | Helm & navigation | Atlas plot | Plot and jump a 3-hop course |
| 17 | Station & fleet | Sell loop | Dock → sell hold → undock |
| 18 | Station & fleet | Refit | Buy and install a fitting |
| 19 | Station & fleet | First crew order | Commission miner, transmit mining order |
| 20 | Station & fleet | Relay supply | Deliver flux cells to a relay depot |

### WI-9 — Handbook physics primer
One new F10 page "Ship physics" in `PilotHandbook.cs`: momentum and mass (heavy ships stop slower), the three assist modes (Coast/Free/Course), the brake-distance/impact predictor, heat taper above 80%, and the helm computer (references + match/approach/hold/orbit). All key hints binding-driven.

### WI-10 — Docs
Rewrite `docs/controls.md` around schemes/presets/glyph families; update README controls link; note the drill medals in `docs/index.md`/`learn.md` where the Practice range is mentioned; keep `docs/checks.md` commands accurate.

## Files touched (expected map)

- New: `src/FarClaim.Desktop/ControlSchemes.cs`, `src/FarClaim.Desktop/DrillCatalog.cs`, possibly `FirstRunPicker.cs`
- Modified: `InputBindings.cs` (persistence v2, settings fields), `SettingsView.cs` (selectors), `ControllerBindings.cs` (PadLabel families, preset application), `ControllerInput.cs` (hints via family-aware labels), `FarClaimGame.cs` (cursor-aim gate, scheme-driven reads, picker hook), `MouseFlight.cs` (movement tracking), `MiningView.cs`, `Helm.cs` (hint conversion), `Practice.cs` (drill system rewrite), `PilotHandbook.cs` (primer page), `CampaignSetup.cs` or new file (picker deck), probe files (`BindingsProbe.cs`, `ControllerBindingsProbe.cs`, `MouseFlightProbe.cs`, `HelmProbe.cs`) extended per scheme, `docs/controls.md`, `README.md`, `docs/index.md`/`learn.md`

## Verification and acceptance (the bar, per Q12/Q15)

1. Input probes extended to cover **every scheme**: simulated keyboard/pad input per scheme asserts the expected `FlightInput` (e.g. Keyboard + mouse: A produces strafe not turn; arrows still turn; cursor aim inert until real mouse movement).
2. `dotnet run --project tests/FarClaim.Scenarios -c Release` — 166/166 green (physics untouched; recordings store `FlightInput`).
3. Hidden-window captures at laptop size (`FAR_CLAIM_CAPTURE_SIZE=1280x720 … --capture <dir>`) including the new picker, Settings selectors, categorized drill menu with medals, and handbook primer; text-contrast gate passes (≥4.5:1 body).
4. Drill threshold calibration: playtest runs per `docs/playtesting.md` (agent persona + owner, moderator log) confirm each drill is completable and medals are achievable but meaningful; thresholds adjusted in catalog data.
5. Final persona retest per `docs/playtesting.md` on a fresh extraction, empty slot, before the PR is called done.
6. Evidence collected under `plans/control-schemes-and-drills/evidence/` following the `plans/far-claim-systems/` convention.

## Risks and open details (to validate during implementation)

- **Pad family detection**: MonoGame/SDL exposes no reliable pad name; glyph family stays a manual setting (settled Q2). DualSense physical buttons arrive mapped to Xbox names via SDL — the glyph setting fixes labels, not physics.
- **"Keyboard-only scheme" interpretation** (Q5/Q9): covered by Classic + CURSOR STEERING OFF rather than a third scheme. Flagged as an assumption; revisit if the owner wants an explicit third card.
- **Picker glyph-family detail** (WI-5): proposed as a choice on the Controller card; alternative is picker sets scheme only and glyph family defaults to Xbox until changed in Settings.
- **Threshold calibration effort**: 20 drills × 3 tiers is the largest content chunk; initial values are design targets, calibrated in acceptance step 4.
- **Single large PR**: review load is high; mitigated by the probe/capture evidence pack and the work-item structure above.

## Out of scope (settled)

Screen-relative twin-stick movement · multiple physical pads/co-op · base physics changes · a third pad preset · save/bindings migration for existing players (none exist).

# 39. Controls, flight and combat comparables

Research date: 17 December 2026, against HEAD `48b4d1e` (`main`). Far Claim facts are cited to `src/...:line` at that checkout; where the older scout note [31](31-scout-physics.md) (written at HEAD `3e03059`) disagrees with the code, the code wins and the difference is called out. External facts come from official sites, developer-run wikis/manuals, Steam store pages and developer posts fetched on 17 Dec 2026 with Keenable and TinyFish; community wikis are labelled. Material external claims were checked against fetched page text with Jev (see [Verification](#verification)). The work was time-boxed to 25 minutes, so this is a breadth pass: cells that the fetched sources did not settle say "not documented".

## Far Claim baseline

### Controls

| Mechanic | Far Claim at `48b4d1e` | Source |
| --- | --- | --- |
| Keyboard flight | W thrust, A/D rotate, U reverse, `,`/`.` strafe, Space/S brake, Backspace retro burn; arrow Up also thrusts, Down brakes | `README.md:23-24`; `src/FarClaim.Desktop/FarClaimGame.cs:600-603` |
| Mouse | Cursor aim (nose follows the pointer) on by default; hold Shift or disable "mouse steering" in Settings. LMB = cut, RMB = fire; Ctrl-click picks a contact without firing | `src/FarClaim.Desktop/FarClaimGame.cs:103,604-629`; `src/FarClaim.Desktop/InputBindings.cs:70` |
| Aim model | Ship-relative: the aim point sets a heading target, the hull turns at a mass-limited rate and slew; guns fire along the heading (bow-fixed, plus spread/bloom/jam) | `src/FarClaim.Core/Flight.cs:88-107`; `src/FarClaim.Core/Combat.cs:489-500` |
| Gamepad | Twin-stick: one stick thrust/strafe, the other aim; LB brake, LT cut, RT fire, A berth, B jump, X survey, RB boost, L3 travel, R3 retro, D-pad down cycles assist; 0.18 radial dead zone | `src/FarClaim.Desktop/ControllerInput.cs:13-14,20-21`; `src/FarClaim.Desktop/FarClaimGame.cs:592,621-623` |
| Remapping | Keyboard: 40 actions in `bindings.json` with in-game rebinding and conflict checks. Controller: swap pairs of 14 flight buttons and swap aim/thrust sticks; deck navigation and analog axes fixed | `src/FarClaim.Desktop/InputBindings.cs:201,258`; `src/FarClaim.Desktop/ControllerBindings.cs:33-57`; `docs/implementation/controls.md` (Tactical selection section) |
| Not present | No dead-zone or sensitivity slider, no axis inversion, no rumble (no `SetVibration` call in `src/FarClaim.Desktop`), no hold/toggle choice per action | grep of `src/FarClaim.Desktop` on 17 Dec 2026 |
| Accessibility of controls | macOS VoiceOver announcements of deck, focus and unavailable reasons; Ctrl+Shift+F10 status readout; reduced motion, low flash, captions, text scale, contrast, Field Legibility | `README.md:43-45`; `docs/implementation/controls.md` |
| Assisted piloting | Flight computer: approach berth/gate/seam, match velocity, hold or orbit at 100–450 u, formation and departure keys | `docs/research/24-flight-operations.md` (Flight computer table); `src/FarClaim.Desktop/Helm.cs` |

### Flight

| Mechanic | Far Claim at `48b4d1e` | Source |
| --- | --- | --- |
| Model | 2D inertial, fixed 60 Hz step (≤8 steps per frame, excess time discarded) | `src/FarClaim.Core/Campaign.cs:26`; `src/FarClaim.Core/FlightClock.cs:5-17` |
| Thrust authority | `driveRating × 128 / mass`; reverse 0.68, strafe 0.55 of forward; diagonal demand normalised to one budget | `src/FarClaim.Core/Flight.cs:39-40,113,127-133` |
| Mass and turn | Mass from hull + fit + payload; turn rate `clamp(4.8 − mass/115, 1.6, 4.1)` rad/s with a slew limit | `src/FarClaim.Core/Flight.cs:51,60,90-107` |
| Top speed | `max(40, 330 + 0.85·rating − 0.25·mass)` (constants at `Flight.cs:45-47`), prograde thrust saturates near the cap, overspeed governed back | `src/FarClaim.Core/Flight.cs:45-47,110,134,144` |
| Assist modes (L) | **Coast** (×0.9985 velocity per tick), **Free** (no damping), **Course** (auto side-thrust cancels lateral slip when strafe is released) | `src/FarClaim.Core/Flight.cs:41,125-126,142`; `src/FarClaim.Desktop/ControllerInput.cs:146-150` |
| Brake / retro | Brake ×0.943 per tick (rig-modifiable); retro turns 3 s behind velocity and burns, converting to brake under 4 u/s | `src/FarClaim.Core/Flight.cs:42,85-87,122-123,141` |
| Boost (N) | Costs 18 shield/s, delays shield regen ≥1 s, ×1.5 speed cap, ×3 authority, +34 heat/s, forces Coast and no strafe | `src/FarClaim.Core/Flight.cs:78-84,114-119` |
| Travel (I) | Spool 45 high-power ticks (0.75 s), then ×2.3 speed cap, ×2.1 authority, turn ×0.23, slew ×0.4; broken by brake, tools, firing, heat ≥92 | `src/FarClaim.Core/Flight.cs:36,73-77,99-103,116-117` |
| Heat coupling | Heat derates thrust (`Efficiency`) and travel cut-out at 92 | `src/FarClaim.Core/Flight.cs:74,121` |
| Docking | Manual: enter berth ring under 105 u/s and press E; helm can auto-approach, docking still needs confirmation | `src/FarClaim.Core/Flight.cs:37,488`; `docs/research/24-flight-operations.md` |
| Lanes | Lock gate, reach marker, press J; jumps keep entry speed in [105, top] | `README.md:35`; `src/FarClaim.Core/Flight.cs:19` |
| Drift warning | Projects velocity 2.5 s ahead against rock silhouettes | `docs/research/24-flight-operations.md` (audit cites `Drift.cs:27`) |

**Note 31 drift.** Note 31 cites Course assist at `Flight.cs:117-119` and boost at `71-82,107-113`; at `48b4d1e` these are `Flight.cs:125-126` and `78-84,114-119`. The mechanics described in 31 match the code; only line numbers moved.

### Combat

| Mechanic | Far Claim at `48b4d1e` | Source |
| --- | --- | --- |
| Weapons | One gun slot: Coilgun (default), ArcLance, Scattergun (3 pellets), PrismDriver (splits), StasisOrb (×0.24 velocity), ShieldLeech (50 % siphon) | `src/FarClaim.Core/Combat.cs:458-469`; `src/FarClaim.Core/Domain.cs:29`; `README.md:60-62` |
| Projectiles | Swept ray vs 17×17 ship grid; 1,024 live-shot cap; rocks and loose cargo intercept shots before hulls | `src/FarClaim.Core/Combat.cs:458,606`; note 31 |
| Damage types | Kinetic / Thermal / EM; shield vs hull multipliers EM 1.30/0.85, Kinetic 0.90/1.20, Thermal 1.10/1.10 | `src/FarClaim.Core/Overheating.cs:3,12-17,28-33` |
| Heat | Firing adds `0.39 × gun.Heat`; cooldown up to +35 % and spread bloom at high heat; overheated gun ×1.45 damage, burned-out (wear ≥100) gun cannot fire | `src/FarClaim.Core/Combat.cs:476-483,492-495,1012`; `src/FarClaim.Core/Overheating.cs:8,43-48` |
| Shields | Regenerating shield, hold delay and collapse hysteresis, ablative hull armour 4–24 % | `src/FarClaim.Core/Combat.cs:7-11` (header) |
| Not present | No ammo, no subsystem/component hits | `src/FarClaim.Core/Combat.cs:16` |
| Enemy AI | Exact quadratic intercept, multi-factor targeting, kiting at weapon range, retreat on shield break, separation, heat ceilings 72/84/92 by mission, holds fire if a friendly is within 260 u in line | `src/FarClaim.Core/Combat.cs:4-15,381-393,1009-1010` |
| Tactical pause | `TacticalPaused` stops the simulation step; toggled from Fleet Command / "Tactics" | `src/FarClaim.Core/Tactics.cs:51-55`; `src/FarClaim.Core/Campaign.cs:835`; `src/FarClaim.Desktop/FleetCommandView.cs:18-24` |
| Fleet commands | Doctrines (Balanced, ScreenEscorts, FocusBatteries, ProtectHaulers, HuntRaiders), roles (EWAR webber/jammer, repair tender, drone carrier), sector focus target, wing shapes Loose/Column/Line/Hold at 100/160 u, standing duties incl. Patrol/Assault/Escort, squadron templates | `src/FarClaim.Core/Tactics.cs:3-5,28-48`; `src/FarClaim.Core/Formation.cs:5-9`; `src/FarClaim.Core/Domain.cs:36`; `src/FarClaim.Core/Squadrons.cs:10-24` |
| Off-screen | Remote sectors resolve combat abstractly at 1 Hz | `src/FarClaim.Core/Combat.cs:888-931`; note 31 |

## Comparable set

All URLs fetched 17 Dec 2026. "Community wiki" marks sources not run by the developer.

| Game | View | Why it is relevant | Sources used |
| --- | --- | --- | --- |
| Starsector | 2D top-down | Benchmark for 2D fleet combat: flux, shields vs armour, damage types, fleet command | [fractalsoftworks.com](https://fractalsoftworks.com/); [Flux](https://starsector.wiki.gg/wiki/Flux) and [Combat guide](https://starsector.wiki.gg/wiki/Combat_guide) (community wiki) |
| Endless Sky | 2D top-down | Open-source 2D Newtonian trader/combat game; Far Claim's helm already borrowed its turnaround burn and one-jump itinerary (note 24) | [Players' Manual, project GitHub wiki](https://github.com/endless-sky/endless-sky/wiki/PlayersManual) |
| Naev | 2D top-down | Open-source 2D action-RPG trader with "semi-Newtonian" flight | [naev.org](https://naev.org/); [Steam](https://store.steampowered.com/app/598530/Naev) |
| ΔV: Rings of Saturn | 2D top-down | Closest 2D hard-physics mining peer (notes 34, 37); autopilot-heavy control scheme | [Steam](https://store.steampowered.com/app/846030/DV_Rings_of_Saturn/); [review guide PDF on Steam CDN](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf) |
| Star Valor | 2D top-down | 2D trade/mining/combat career with turrets, crew gunners and fleet | [Steam](https://store.steampowered.com/app/833360/Star_Valor/) |
| Nova Drift | 2D top-down | Inertial Asteroids-lineage arcade shooter; the "feel" ceiling for 2D momentum combat | [Steam](https://store.steampowered.com/app/858210/Nova_Drift) |
| Cosmoteer | 2D top-down | Module-level damage and real-time fleet command in 2D | [Steam](https://store.steampowered.com/app/799600/Cosmoteer_Starship_Architect__Commander/) |
| Transcendence | 2D top-down | Classic 2D inertial shooter/RPG; shields-over-armour model, keyboard-first with later mouse | [Quick Start](https://transcendence.kronosaur.com/guidePage.hexm?id=transcendenceQuickStart); [1.7 release notes](https://transcendence.kronosaur.com/article.hexm?id=1784) |
| Elite Dangerous | 3D cockpit | Touchstone for flight-assist-off Newtonian handling | [Steam](https://store.steampowered.com/app/359320/Elite_Dangerous/); [Flight Assist](https://elite-dangerous.fandom.com/wiki/Flight_Assist) (community wiki) |
| Everspace 2 | 3D cockpit | Fast arcade-inertial looter shooter; boost/dash feel | [Steam](https://store.steampowered.com/app/1128920/EVERSPACE_2) |
| Freelancer | 3D third-person | Origin of mainstream mouse flight, cruise engines and formation keys | [Original manual scan, archive.org](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt) |

Dropped: **Rebel Galaxy Outlaw** (the Steam URL tried returned a different app and the official site had no mechanics text in this pass), **Starlathe** and twin-stick extras (not fetched within the time box).

## Comparison tables

Cells say "not documented" when the fetched sources did not state the mechanic; that is not evidence it is absent from the game.

### Controls

| Game | Aim / steering model | Strafe / reverse | Mouse | Gamepad | Remapping |
| --- | --- | --- | --- | --- | --- |
| **Far Claim** | Cursor sets heading target; bow-fixed guns (`Flight.cs:88-107`, `Combat.cs:500`) | Yes / yes, 0.55 and 0.68 authority (`Flight.cs:39-40`) | Cursor aim default; LMB cut, RMB fire, but holding RMB ≥0.16 s opens the quick-cut wheel and stops fire (`FarClaimGame.cs:487-496,611-629`) | Twin-stick, swap sticks, 14 swappable flight buttons, fixed 0.18 dead zone (`ControllerInput.cs:20-21`, `ControllerBindings.cs:33-57`) | 40 keyboard actions with conflict checks (`InputBindings.cs:201,258`) |
| Starsector | not documented in fetched pages | not documented | not documented | not documented | not documented |
| Endless Sky | Keyboard turn; "Mouse turning (hold)"; turrets and optional "automatic aiming" turn the ship to track ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | Reverse key; "Stop ship" ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | Hold-to-mouse-turn ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | not documented | Preferences "view and edit all the key controls" ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) |
| Naev | not documented | not documented | not documented | not documented | not documented |
| ΔV | WASDQE manual thrusters plus extensive mouse autopilot: RMB rotates to point, LMB selects autopilot target, LMB-drag fine-tunes velocity; manual input disables autopilot ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)) | Full RCS on WASDQE ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)) | Autopilot steering ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)) | not documented | not documented |
| Star Valor | Crew "gunners to operate turrets" ([Steam](https://store.steampowered.com/app/833360/Star_Valor/)) | not documented | not documented | not documented | not documented |
| Nova Drift | Store copy promises "smooth-as-can-be controls" ([Steam](https://store.steampowered.com/app/858210/Nova_Drift)) | not documented | not documented | not documented | not documented |
| Cosmoteer | "pilot your ships, operate their weapons" or command ([Steam](https://store.steampowered.com/app/799600/Cosmoteer_Starship_Architect__Commander/)) | not documented | not documented | not documented | not documented |
| Transcendence | Arrow keys turn/thrust, Ctrl fires ([Quick Start](https://transcendence.kronosaur.com/guidePage.hexm?id=transcendenceQuickStart)); 1.7 added "turning and thrusting with the mouse" ([1.7](https://transcendence.kronosaur.com/article.hexm?id=1784)) | not documented | Since 1.7 ([1.7](https://transcendence.kronosaur.com/article.hexm?id=1784)) | not documented | "built-in command mapping UI" for keys and mouse buttons ([1.7](https://transcendence.kronosaur.com/article.hexm?id=1784)) |
| Elite Dangerous | 3D six-axis; FA bindable as on/off or toggle ([community wiki](https://elite-dangerous.fandom.com/wiki/Flight_Assist)) | "12 vectors instead of 5" with FA off ([community wiki](https://elite-dangerous.fandom.com/wiki/Flight_Assist)) | not documented | Steam: "Keyboard or gamepad required" ([Steam](https://store.steampowered.com/app/359320/Elite_Dangerous/)) | FA toggle assignable ([community wiki](https://elite-dangerous.fandom.com/wiki/Flight_Assist)) |
| Everspace 2 | "Dodge, dash, roll, and boost" ([Steam](https://store.steampowered.com/app/1128920/EVERSPACE_2)) | not documented | not documented | not documented | not documented |
| Freelancer | Mouse Flight: "Left-click and drag (toggle with SPACEBAR)" ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) | Strafe A/D, "Brake Reverse" X, "Engine Kill" Z ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) | Primary; right-click fires active weapons ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) | not documented | not documented |

### Flight

| Game | Flight model | Assist modes | Boost / travel | Autopilot / docking |
| --- | --- | --- | --- | --- |
| **Far Claim** | 2D inertial, mass-dependent, soft speed cap, heat-derated thrust (`Flight.cs:45-47,113-144`) | Coast / Free / Course on L (`Flight.cs:125-126,142`) | Shield-fuelled burst ×1.5 cap; 0.75 s travel spool ×2.3 cap (`Flight.cs:78-120`) | Manual berth ring <105 u/s + E; helm approach/match/orbit (`Flight.cs:37,488`; note 24) |
| Starsector | not documented in fetched pages | not documented | not documented | not documented |
| Endless Sky | "no friction to slow you down… keeps moving until you apply thrust" ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | "Auto steer" key ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | "Fire afterburner"; hyperdrive needs near-standstill ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | Land key: ship "will approach the planet and slow down enough to land"; autopilot stops before jump ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) |
| Naev | "Real-time, semi-Newtonian gameplay" ([naev.org](https://naev.org/)) | not documented | not documented | not documented |
| ΔV | "No space magic, no inertial dampeners" ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)); thruster exhaust "pushes away objects" ([Steam](https://store.steampowered.com/app/846030/DV_Rings_of_Saturn/)) | Autopilot stop relative to rings or target (X) ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)) | Main drive on Shift; J to "fly to distant locations" ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)) | Autopilot target lock; excavator open for collection ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)) |
| Star Valor | not documented | not documented | not documented | not documented |
| Nova Drift | Momentum matters: Hullbreaker does "crash damage based on its velocity" ([Steam](https://store.steampowered.com/app/858210/Nova_Drift)) | not documented | Amp Shield increases velocity ([Steam](https://store.steampowered.com/app/858210/Nova_Drift)) | n/a (arena) |
| Cosmoteer | "Combat is physics-driven" ([Steam](https://store.steampowered.com/app/799600/Cosmoteer_Starship_Architect__Commander/)) | not documented | not documented | not documented |
| Transcendence | Ship "will continue to move until you thrust in the opposite direction" ([Quick Start](https://transcendence.kronosaur.com/guidePage.hexm?id=transcendenceQuickStart)) | not documented | Autopilot for faster travel (FAQ search snippet, page not fetched) | not documented |
| Elite Dangerous | Newtonian with a flight computer that still caps unsafe speed and spin when FA is off ([community wiki](https://elite-dangerous.fandom.com/wiki/Flight_Assist)) | FA on/off; separable Auto Dock, Auto Launch, Auto Land, Rotational Correction, Hyperspace Dethrottle ([community wiki](https://elite-dangerous.fandom.com/wiki/Flight_Assist)) | Supercruise assist ([community wiki](https://elite-dangerous.fandom.com/wiki/Flight_Assist)) | Optional Advanced Docking Computer ([community wiki](https://elite-dangerous.fandom.com/wiki/Flight_Assist)) |
| Everspace 2 | not documented beyond "Dodge, dash, roll, and boost" ([Steam](https://store.steampowered.com/app/1128920/EVERSPACE_2)) | not documented | Boost ([Steam](https://store.steampowered.com/app/1128920/EVERSPACE_2)) | not documented |
| Freelancer | not documented in manual extract | "Free Flight" maneuver vs Go To / Dock / Join Formation ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) | Afterburner Tab; "Cruise Engine Toggle" Shift+W ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) | Dock F3, Go To F2 ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) |

### Combat

| Game | Weapons / aiming | Shields / armour / heat | Damage types / module damage | Interception | AI / pause / fleet |
| --- | --- | --- | --- | --- | --- |
| **Far Claim** | One bow-fixed gun, 6 profiles, swept-ray bolts (`Combat.cs:458-500`) | Regenerating shield + ablative armour; shared heat hub, overheat ×1.45 / burnout (`Combat.cs:7-11,476-483`; `Overheating.cs:8,43-48`) | Kinetic/Thermal/EM with shield/hull multipliers; no subsystem hits (`Overheating.cs:28-33`; `Combat.cs:16`) | Rocks and loose cargo block shots; no point defence | Intercept-solving AI; tactical pause; doctrines, EWAR/repair/drone roles, focus target, wing shapes (`Tactics.cs:3-55`; `Formation.cs:5`) |
| Starsector | Kinetic, HE, Energy, Fragmentation, EMP weapons ([community wiki](https://starsector.wiki.gg/wiki/Combat_guide)) | Flux capacity/dissipation powers weapons and shields; hard vs soft flux; overload 4–15 s; vent at 2× ([community wiki](https://starsector.wiki.gg/wiki/Flux)); frontal vs omni shields; armour before hull ([community wiki](https://starsector.wiki.gg/wiki/Combat_guide)) | Kinetic 200 % shields / 50 % armour; HE the reverse; Energy 100/100; Frag 25/25; EMP disables weapons and engines ([community wiki](https://starsector.wiki.gg/wiki/Combat_guide)) | not documented in fetched pages | "Command your fleet in tactical battles" ([official](https://fractalsoftworks.com/)) |
| Endless Sky | Fixed guns fire where the ship faces; turrets track a selected target; missiles, beams ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | Shields, energy and heat are ship stats ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | not documented | Anti-missile systems destroy missiles ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)) | Fleet keys: fight my target, hold fire, gather, formation, hold position, harvest flotsam, scan ([manual](https://github.com/endless-sky/endless-sky/wiki/PlayersManual)); pause not documented in fetched pages |
| Naev | not documented | not documented | not documented | not documented | not documented |
| ΔV | Mining tools double as weapons; Space fires, 1–3 toggle weapons/launch drones ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)) | "no energy shields"; radiators and reactor cooling ([Steam](https://store.steampowered.com/app/846030/DV_Rings_of_Saturn/)) | not documented | not documented | Time-slowing "adrenaline booster" ([review guide](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/846030/manuals/dV-review-guide.pdf)) |
| Star Valor | Craftable weapons; crew-operated turrets ([Steam](https://store.steampowered.com/app/833360/Star_Valor/)) | not documented | not documented | not documented | "direct your fleet to help you in combat or mining" ([Steam](https://store.steampowered.com/app/833360/Star_Valor/)) |
| Nova Drift | Modular weapons, shields and bodies incl. Thermal Lance, Swords ([Steam](https://store.steampowered.com/app/858210/Nova_Drift)) | Shield variants (Warp, Halo, Amp, Volatile) ([Steam](https://store.steampowered.com/app/858210/Nova_Drift)) | Ramming/crash damage by velocity ([Steam](https://store.steampowered.com/app/858210/Nova_Drift)) | Swords "parry projectiles"; Antimatter Rounds "punch through hostile projectiles" ([Steam](https://store.steampowered.com/app/858210/Nova_Drift)) | Carrier body commands Swarm Constructs ([Steam](https://store.steampowered.com/app/858210/Nova_Drift)) |
| Cosmoteer | Player-built ships, operate weapons manually or by command ([Steam](https://store.steampowered.com/app/799600/Cosmoteer_Starship_Architect__Commander/)) | Destroyable shields and reactor ([Steam](https://store.steampowered.com/app/799600/Cosmoteer_Starship_Architect__Commander/)) | "Each module can be individually targeted and destroyed" ([Steam](https://store.steampowered.com/app/799600/Cosmoteer_Starship_Architect__Commander/)) | not documented | Real-time tactical command of ship or fleet ([Steam](https://store.steampowered.com/app/799600/Cosmoteer_Starship_Architect__Commander/)) |
| Transcendence | Primary weapon on Ctrl ([Quick Start](https://transcendence.kronosaur.com/guidePage.hexm?id=transcendenceQuickStart)) | Shields drop in proportion to damage then regenerate; armour behind (tutorial search snippet, page not fetched) | not documented | not documented | not documented |
| Elite Dangerous | not documented in fetched pages | not documented | not documented | not documented | not documented |
| Everspace 2 | "wide range of weaponry and abilities" ([Steam](https://store.steampowered.com/app/1128920/EVERSPACE_2)) | not documented | not documented | not documented | not documented |
| Freelancer | Fire active weapons on right-click, missiles Q, mines E, countermeasure C ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) | Regenerating shield, shield batteries, nanobots for hull ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) | not documented | Countermeasures ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) | Join Formation F4; Pause F1 ([manual](https://archive.org/stream/manual_Freelancer/Freelancer_djvu.txt)) |

## Ahead, at parity, behind

Recommendations are **proposals**, not decisions.

### Controls

- **Ahead.** Twin-stick gamepad plus mouse-cursor aim plus full keyboard, with in-game conflict-checked keyboard rebinding, VoiceOver announcements and an on-demand status readout (`InputBindings.cs:201`; `README.md:45`). None of the fetched 2D comparables document screen-reader support.
- **Parity.** Key remapping (Endless Sky, Transcendence 1.7); hold-to-mouse-steer (Endless Sky's "Mouse turning (hold)" vs Far Claim's Shift/cursor aim).
- **Behind / gaps.**
  - Proposal: expose controller dead-zone and stick sensitivity (fixed 0.18 at `ControllerInput.cs:20-21`) and axis inversion; players of 3D sims like Elite expect them.
  - Proposal: let controller users bind any action to any button, not only swap 14 flight buttons pairwise (`ControllerBindings.cs:33-57`); deck navigation is fixed.
  - Proposal: add rumble feedback for hits, boost and cutter contact (no `SetVibration` call found).
  - Proposal: per-action hold vs toggle (Elite lets FA be on/off or toggled) for boost, travel and cursor aim.

### Flight

- **Ahead.** Three assist modes (Coast, Free, Course) are richer than a binary FA toggle, and Course's slip removal is a distinct 2D affordance. Heat-derated thrust, shield-fuelled boost and a spool-up travel mode couple flight to the ship's systems more tightly than Endless Sky's afterburner or Freelancer's cruise toggle. The helm's approach/match/orbit with manual override parallels ΔV's autopilot (`Flight.cs:78-144`; note 24).
- **Parity.** Newtonian drift with a stop/retro aid (Endless Sky "Stop ship", ΔV autopilot stop, Freelancer engine kill/reverse); assisted docking that still requires confirmation (Endless Sky land key, Elite docking computer).
- **Behind / gaps.**
  - Proposal: an "engine kill"/drift-and-turn verb that keeps velocity while freeing the nose. Freelancer and Elite FA-off players use this to shoot sideways; in Far Claim, Free mode only removes damping, and boost/travel force Coast and zero strafe (`Flight.cs:118`).
  - Proposal: ΔV-style mouse velocity tuning (LMB-drag fine-tunes velocity) for berth and fragment approaches, to complement the 1–9 helm keys.
  - Proposal: a short dodge/dash on a cooldown; Everspace 2 advertises "Dodge, dash, roll, and boost" and Nova Drift sells momentum play. Far Claim's only burst is the shield-cost boost.
  - AI ships fly a separate, simpler velocity-target model: heading snaps toward the aim angle at a clamped turn rate (no slew), acceleration is `maxSpeed × hull factor` (1.6–3.1) rather than drive rating over mass, with reverse 0.60 and lateral 0.58 authority (`Combat.cs:438-443,1253-1274`). They *do* strafe: in a fight they orbit tangentially at preferred weapon range while facing the target (`Combat.cs:362-374`). They have no boost, travel spool or retro burn. Proposal: give hostiles a boost/dash and run them through the player's `Fly` model (mass, heat derate, slew) so the player's flight-assist skills meet an opponent bound by the same physics.
  - **Controls defect (added by parent reconciliation).** Holding the right mouse button to fire opens the quick-cut radial after 0.16 s (`FarClaimGame.cs:487-496`), and `mouseFire` requires `!RadialOpen` (`FarClaimGame.cs:611`). Every gun's cooldown is 16–34 ticks (0.27–0.57 s, `Combat.cs:461-469`), so a held RMB fires exactly one shot and then stops while the wheel is up; cursor aim also drops (`FarClaimGame.cs:626`). F and the gamepad trigger fire continuously. Freelancer, the mouse-flight reference, holds right-click to fire. Resolved after this note: the wheel now opens on a held middle button, a held right button fires continuously, and the desktop probe checks both.

### Combat

- **Ahead.** Swept-ray projectiles that rocks and loose cargo physically intercept, shields leeched or stasis-slowed, and fragments that become cover are unusual among the fetched set. Tactical pause plus doctrines, EWAR, repair and drone roles, a sector focus target and wing shapes give command depth beyond Endless Sky's fleet keys and Star Valor's "direct your fleet" (`Tactics.cs:3-55`; `Campaign.cs:835`).
- **Parity.** Shield-before-hull with regeneration (Freelancer, Transcendence); typed damage with shield/hull multipliers is the same idea as Starsector's kinetic/HE split, with milder numbers (Far Claim EM 1.30/0.85 vs Starsector Kinetic 2.0/0.5).
- **Behind / gaps.**
  - Proposal: turrets or gimballed mounts. Endless Sky separates fixed guns from tracking turrets and offers automatic aiming; Star Valor has crew gunners. Far Claim guns are bow-fixed with one gun slot (`Combat.cs:500`).
  - Proposal: point defence or countermeasures. Endless Sky has anti-missile systems and Freelancer countermeasures; Far Claim relies on rocks and cargo as cover only.
  - Proposal: subsystem/module damage, explicitly left out (`Combat.cs:16`); Cosmoteer and Starsector EMP make disabling weapons or engines a tactic.
  - Proposal: a player-facing flux-like decision. Far Claim heat already rewards overheating with ×1.45 damage, but there is no Starsector-style "vent now and be vulnerable" verb; consider an active vent that drops heat fast while disabling guns and shields.
  - Proposal: per-wing quick orders in flight (Endless Sky's "Fight my target", "Hold fire", "Gather around me") so tactical depth does not always require opening Fleet Command or pausing.

## Verification

**Verified.**

- Every Far Claim cell was read from source at `48b4d1e` with `sed`/`grep` in this session: `Flight.cs` lines 30–160, `FlightClock.cs`, `Combat.cs` header and lines 458–500, `Overheating.cs` 3–48, `Tactics.cs` 1–60, `Formation.cs`, `Squadrons.cs`, `ControllerInput.cs`, `ControllerBindings.cs`, `InputBindings.cs` and `FarClaimGame.cs` 592–640. Note 31 line references for Course assist and boost had drifted; mechanics matched.
- External pages listed in each row were fetched on 17 Dec 2026 with Keenable (`fetch_page_content`, with extraction prompts) and TinyFish (`search`, `fetch_content`). Search snippets that were not followed by a fetch are labelled in the cell.
- Jev (`jev_verify`, model `jev-1.16-20261216`) checked six material external claims against the fetched page text: Starsector overload 4–15 s, venting at 2× with movement only, kinetic 200 %/50 %; Transcendence 1.7 mouse flight and command mapping; Freelancer mouse-flight and cruise keys; Endless Sky fixed guns vs tracking turrets. All six returned **verified** (confidence 0.98–1.0, auto). The evidence was the extracted text returned by Keenable/TinyFish, not raw HTML.

**Parent reconciliation (17 Dec 2026).** The orchestrating session re-read the cited Far Claim lines and corrected two items in place: the claim that AI ships cannot strafe was wrong (they orbit with 0.58 lateral authority, `Combat.cs:362-374,1253-1274`), and the Endless Sky "pause via menu" cell was unsourced and is now "not documented". It also added the RMB fire/quick-cut wheel conflict from `FarClaimGame.cs:487-496,611,626`. Other Far Claim cells were spot-checked against code (top speed formula `Flight.cs:592-593`, damage multipliers `Overheating.cs:26-35`, AI heat ceilings `Combat.cs:1008-1010`, 260 u friendly-fire check `Combat.cs:393`, 1,024 shot limit `Combat.cs:458`, 0.18 dead zone `ControllerInput.cs:21`, 40 binding entries in `InputBindings.cs`) and matched.

**Not verified.**

- No build, test or play session was run; feel claims are inferred from code, not measured.
- Rebel Galaxy Outlaw and Starlathe were dropped; no Asteroid-style twin-stick comparator was sourced.
- Starsector cells rely on a community wiki; Fractal Softworks' own site only states fleet command. Starsector's tactical pause, command points and point-defence were not sourced.
- Elite Dangerous flight-assist cells rely on a community wiki; the Frontier pilot guide was not re-fetched.
- Naev, Everspace 2, Nova Drift, Star Valor and Cosmoteer rows rest on Steam store copy only; controller support badges were not captured by the extraction and are left "not documented".
- Transcendence autopilot and shield regeneration come from search snippets of official pages that were not fetched.
- The Freelancer manual is a third-party archive.org scan of the 2003 manual, not a publisher-hosted copy.
- All other external cells (ΔV, Elite, Nova Drift, Cosmoteer, Star Valor, Everspace 2, Naev, Endless Sky fleet keys) were not Jev-checked.
- Keenable extraction prompts summarise pages with an LLM; quotes were not all compared character-for-character with raw HTML.
- The `SetVibration` absence and "40 keyboard actions" were found by grep (`grep -c "new(Bind\."` in `InputBindings.cs`), not by running the bindings UI.

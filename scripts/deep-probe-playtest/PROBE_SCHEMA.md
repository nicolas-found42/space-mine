# Deep probe data dictionary

Schema `far-claim-deep-probe/1`. Every launch of `Play Far Claim.command` writes one session folder, `probe-logs/<session-id>/`. The session id is the launch time in UTC plus the launcher's process id, for example `2026-12-21T09-14-03Z-51234`.

The probe runs inside the game. It only reads game state; it never changes input, timing, rules or what is drawn on screen. Records go onto bounded in-memory queues. A low-priority writer thread writes them to disk, so the game thread never waits on the disk. If a queue fills up, the record is dropped and counted rather than stalling the game. Every drop is counted in `manifest.json`.

## Clock

Every record carries the same clock fields.

| Field | Unit | Meaning |
| --- | --- | --- |
| `t` | integer microseconds | Time since the session started, on one monotonic clock shared by every stream. It comes from .NET `Stopwatch`, which on macOS is the uptime clock: it never jumps backward and pauses while the Mac sleeps. |
| `f` | integer | Game update count since the session started. Records written in the same update share `f`. |
| `k` | integer | Simulation tick of the campaign (`Campaign.TicksPerSecond` ticks per in-game second). It stands still while the game is paused or docked-and-waiting, and it is `0` before a campaign is loaded. |
| `e` | string | Record kind (listed below). |

To align streams, join on `t`; use `f` to group records written in the same update. `clock.ndjson` maps `t` to wall time (see below). A jump in `utc` larger than the jump in `t` means the Mac slept.

## Files

| File | Format | Rate | What it is for |
| --- | --- | --- | --- |
| `manifest.json` | JSON | Written at start and rewritten at the end | Session index: build, save hashes, clock origin, display, settings, exit status, per-stream record and drop counts, file checksums. Read this first. |
| `controller.ndjson` | NDJSON | On change | Raw gamepad state from every slot, plus what the game made of it. |
| `keyboard_mouse.ndjson` | NDJSON | On change (mouse motion at most 30 Hz) | Keyboard and mouse input. |
| `screen.mjpeg` | Concatenated baseline JPEG frames | 5 Hz | What the player saw, scaled to at most 640 px wide. |
| `screen.ndjson` | NDJSON | One line per frame | Index into `screen.mjpeg`: timestamp, byte offset, size, resolution. |
| `ui.ndjson` | NDJSON | On change | Screens, focus, tutorial prompts, mission strip text, waypoints, enabled controls, toasts, activations. |
| `events.ndjson` | NDJSON | On occurrence | Gameplay events: commands and their results, lessons, mining beams, cargo, credits, docking and sector changes, signals, toasts, errors. |
| `state.ndjson` | NDJSON | 1 Hz, plus `start` and `end` | Snapshot of the player, ship, fleet, nearby ships, relations, tutorial and progress counters. |
| `timing.ndjson` | NDJSON | 1 Hz | Frame pacing, update and draw cost, simulation steps, GC, and the probe's own cost. |
| `clock.ndjson` | NDJSON | Start, every 10 s, seal | Monotonic-to-UTC anchors. |
| `launcher.log` | Text | — | Written by the launcher: the game's stdout and stderr, its exit status, and the result of the seal step. It is not listed in `manifest.files`, because it is still being written when the manifest is sealed. |

A line in an NDJSON file is one complete JSON object. A clean session ends every file at a line break. An interrupted session is cut back to its last complete line (see Exit status).

## manifest.json

| Field | Meaning |
| --- | --- |
| `schema` | `far-claim-deep-probe/1`. |
| `status` | `running` while the game is open. At the end: `clean` (normal quit; the game saved first), `crash` (unhandled exception; see `error`), `signal_SIGHUP`, `signal_SIGINT` or `signal_SIGTERM` (closed from outside, for example the Terminal window was closed), `process_exit` (the runtime shut down without a normal quit), or `interrupted` (the game could not seal; the launcher sealed afterwards). |
| `exit_code` | The game's exit status. `128+n` means it ended on signal *n*. `-1` means the launcher sealed a stale session it found on a later launch. |
| `sealed_by` | `game` or `launcher`. |
| `session_id`, `started_utc`, `ended_utc`, `duration_s` | Session identity and length. `duration_s` is measured on the monotonic clock: the seal time when the game sealed, the last record's `t` when the launcher sealed. |
| `clock` | `domain`, `unit`, `stopwatch_frequency_hz`, `origin_stopwatch_ticks` (raw `Stopwatch` value at `t = 0`), `origin_utc`, `anchors` (the anchor file). |
| `build` | `informational_version` (version plus the git commit), `git_revision`, `playtest_build`, `configuration`, `framework`, `os`, `architecture`, and `binaries`: the SHA-256 of `FarClaim.Desktop.dll` and `FarClaim.Core.dll`. |
| `session` | `launcher`, `pid`, `virtual_pad` (true only for scripted test runs, never for a human session) and `virtual_pad_note`. |
| `save` | The campaign save at start: `when`, `path`, `bytes`, `sha256`, `campaign_digest` (hash of the simulation state), `tick`, `seed`. |
| `baseline` | The read-only starting save: `path`, `sha256`, and `start_save_matches_baseline` (true on the first launch; false when resuming). |
| `save_at_end` | After a `clean` quit: the same fields as `save`, read after the game's final save. Compare it with `save` to see what the session changed. After any other ending, and whenever the launcher sealed the session, it describes the last autosave on disk without reading the simulation: `when`, `path`, `bytes`, `sha256`, `written_utc`. |
| `settings_at_start`, `settings_at_end` | The player's game settings (display, audio, controller dead zone, guided campaign and onboarding, and so on). `settings_at_end` is recorded only when the game seals after a normal quit, so it is present in `clean` sessions and in `interrupted` ones whose `seal_requested` is `clean`. |
| `display` | At start: `backbuffer_w`, `backbuffer_h` (pixels rendered), `window_w`, `window_h` (window points), `backing_scale` (Retina factor), `display_w`, `display_h` (desktop mode), `fullscreen`, `vsync`, `canvas_w`, `canvas_h` (the game's layout canvas). |
| `controllers_at_start` | Pads connected at launch: `slot`, `source`, `connected`, `name`, `identifier` (SDL GUID), `type`, `has_left_vibration`, `has_right_vibration`. |
| `screen` | Capture settings (`file`, `index`, `codec`, `target_hz`, `max_width`, `jpeg_quality`) and counters: `frames_captured`, `frames_written` (frames with an index line), `frames_dropped_queue_full`, `bytes`. |
| `streams` | For each NDJSON file: `records` and `dropped_queue_full`. |
| `events_dropped_total` | Total records dropped across every stream. `0` means nothing was lost. |
| `frames_updated` | Game updates in the session. |
| `writer_errors` | Errors hit by the writer thread or while closing files, if any (up to 20, each `Type: message`). |
| `writer_timeout`, `seal_requested`, `write_lock_timeout`, `seal_describe_error` | Present only if sealing could not finish cleanly. `writer_timeout`: the writer did not drain within 10 s, so the game left the session `running` and the launcher sealed it as `interrupted`; `seal_requested` is the status the game had asked for. `write_lock_timeout`: the seal could not take the record lock within 2 s (for example while another thread was crashing), so the final `seal` clock anchor is missing. `seal_describe_error`: the end-of-session description failed. |
| `files` | `bytes` and `sha256` of every stream file at seal time. Use it to detect later edits or truncation. |
| `error` | `crash` only: exception type and message. |
| `last_record_t`, `trimmed_partial_bytes`, `note` | `interrupted` only: the last complete record, the bytes cut from partial lines, from frame index lines whose image is not wholly in `screen.mjpeg`, and from images with no index line, and how much may have been lost: up to 0.5 s normally, possibly more after `writer_timeout`. Drop counts are unknown (`null`). A stream with lines that do not parse also gets `streams[file].unparsable_lines`; those lines are kept and counted in `records`. |

## controller.ndjson

| `e` | Fields | Use |
| --- | --- | --- |
| `connect` / `disconnect` | `slot`, `source` (`sdl`; `virtual` marks a scripted test pad), `device` (the same fields as `controllers_at_start`) | Hot-plug and which pad the player used. |
| `raw` | `slot`, `source`, `connected`, `packet`, `buttons` (array of held buttons, MonoGame names: A = Cross, B = Circle, X = Square, Y = Triangle, Back = Create/View, Start = Options/Menu, LeftShoulder = L1, and so on), `lx`, `ly`, `rx`, `ry` (−1 to 1, read with **no** dead zone, y up), `lt`, `rt` (0 to 1) | Every change of the physical pad, before any game processing. Gives the exact press and release times. |
| `active_pad` | `slot`, `source`, `name`, `family` (`playstation`, `xbox`, `nintendo` and so on) | The pad the game follows and whose button glyphs it shows. |
| `mapped_sticks` | `slot`, `dead_zone` (fraction), `lx`, `ly`, `rx`, `ry` | The active pad's physical left and right sticks after the radial dead zone: each stick's length is rescaled from the dead zone to 1 and its direction kept. Values are before stick swap and inversion. Use `helm` for what flight actually received. |
| `helm` | `device`, `turn`, `thrust`, `strafe`, `aim_x`, `aim_y` (when aiming), `assist` (flight assist mode), `held` (flight actions held: `cut`, `brake`, `scan`, `fire` and so on) | The flight input the simulation acted on, after bindings. Compare with `raw` to find mapping problems. |
| `rumble` | `slot`, `low`, `high` (0 to 1), `enabled` (setting), `to_device` (true when sent to the pad) | Haptics the player felt. |
| `focus_gained` / `focus_lost` | — | The game window gained or lost focus. While it is unfocused, input is not the game's. Also written to `keyboard_mouse` and `ui`. |

## keyboard_mouse.ndjson

| `e` | Fields |
| --- | --- |
| `keys` | `down` (all held keys), `pressed`, `released` (keys that changed in this update) |
| `mouse_button` | `x`, `y` (window pixels), `left`, `right`, `middle`, `wheel` |
| `mouse_move` | `x`, `y`; at most 30 records per second |

## screen.mjpeg and screen.ndjson

`screen.mjpeg` is a sequence of JPEG images. Each `frame` line in `screen.ndjson` locates one image: `seq`, `offset`, `bytes` (read `bytes` bytes from `offset`), `w`, `h` (stored size), `src_w`, `src_h` (the game's backbuffer size), `deck` (screen shown), `readback_ms` (GPU-to-CPU copy, on the game thread) and `encode_ms` (JPEG encoding, on the writer thread).

The image is the frame exactly as presented to the window, including toasts, captions and the menu pointer, captured before it is shown. `t` is the time the frame was rendered. It is read back one frame later so the game never waits for the GPU. Capture stops while the window draws nothing, such as when it is minimized.

To extract frame *n*: `dd if=screen.mjpeg bs=1 skip=<offset> count=<bytes> > n.jpg`. To make a video: `ffmpeg -f mjpeg -r 5 -i screen.mjpeg out.mp4`. Use `screen.ndjson` for true timing, because MJPEG carries no timestamps.

## ui.ndjson

| `e` | Fields | Use |
| --- | --- | --- |
| `deck` | `deck`: the main screen (`Cockpit`, `Station`, `Atlas`, `Fleet`, `Charter` and so on) | Navigation between screens. |
| `service_page` | `page`: the station tab (`Exchange`, `Facilities`, `Shipyard`, `Fittings`) | Which station service the player opened. |
| `focus` | `label`, `device` | The control under the controller or keyboard focus. |
| `guided_target` | `label`, or `null` | The control the tutorial is pointing at. Compare with `focus` and `activate`. |
| `activate` | `label`, `enabled`, `via` (`controller_focus`, `controller_pointer`, `keyboard_focus`, `mouse`, `accessibility`), `device`, `deck`, `guided_target`, `followed_guide` (true when the player activated the guided control), `lesson` | Every button press on a menu control, including disabled ones (`enabled: false` shows a player trying something that is not available). |
| `mission_strip` / `mission_strip_hidden` | `title`, `step`, `hint` | The tutorial prompt text exactly as shown. |
| `waypoints` | `markers`: [{`label`, `x`, `y` (world units), `distance` (from the ship)}] | The waypoint markers on screen. A record is written when the set of labels changes. |
| `controls` | `deck`, `enabled`, `disabled` (control labels; at most 4 records a second) | What the player could and could not press. |
| `tutorial_book` | `open`, `before_launch`, `page` | Lesson book opened or closed (shown, dismissed). |
| `guided_campaign`, `onboarding` | `enabled` | Tutorial switched on or off in settings (skipped). |
| `whats_new`, `controller_panel` | `open` | Overlays. |
| `practice_drill` | `drill` | A practice drill started or ended. |
| `input_device` | `device` (`controller` or `keyboard_mouse`) | Which device the game's prompts are drawn for. |
| `toast_shown` / `toast_hidden` | `message` | On-screen notices. |

## events.ndjson

| `e` | Fields | Use |
| --- | --- | --- |
| `session_start` | `deck`, `save_digest` | First record. |
| `lesson` | `lesson` (index, `-1` when guidance is off), `title`, `previous`, `previous_met` (the previous lesson's goal was met, rather than skipped by the route), `guided` | Tutorial progress. The route order is in the game source (`TrainingCampaign.CurrentLesson`). |
| `command` | `command` (game command type), `category` (`navigation`, `docking`, `mining`, `trade`, `services`, `diplomacy`, `fleet`, `charter`, `other`), `detail` (the command's arguments), `ok`, `message` (the game's reply), `deck`, `lesson`, `credits_before`, `credits_after`, `docked`, `sector` | Every action the player asked the simulation to do, and whether it worked. Rejected commands (`ok: false`) are friction. `category` is only a filter; use `command` for exact analysis. |
| `beam_start` / `beam_end` | `beam` (`RockCut`, `PrecisionCut`, `StripCut`, `CorePulse`, `OpenRay` = hitting nothing, and so on), `material`, `tool`, `tool_name` (`Bulk`, `Assay`, `Strip`, `Pulse`, `Skim`), `x`, `y`; at the end, `duration_ms`, `beam_ticks`, `cargo_delta` | Each use of the mining tools and what it yielded. A held trigger becomes several beams as the beam moves between rock, loose fragments (`CargoPush`, `CargoStop`, `CargoPull` move them) and open space; `material` means nothing on `OpenRay`. Cut rock breaks into fragments, so `cargo_delta` grows only once fragments are pulled in. |
| `cargo` | `docked`, `hold` (tonnes by material), `delta` | Every change to the flagship's hold: mining, collecting, selling, buying, storing. |
| `credits` | `credits`, `delta`, `docked` | Every change to the player's credits, from any source. |
| `flight_state` | `docked`, `sector`, `sector_name`, `tool`, `tool_name`, `docked_changed`, `sector_changed`, `tool_changed` | Docking and undocking, jumps between sectors, tool switches. |
| `signal` | `kind` (`Scan`, `Dock`, `Undock`, `Collect`, `Trade`, `Jump`, `Hit`, `Break`, `Shot`, `Alert`, `Claim` and so on), `player`, `player_hit`, `banner`, `material`, `beam`, `impact`, `source`, `subject` (ship ids), `x`, `y` | Simulation notices. Shots and hits between other ships are omitted. Mining beams are summarized by `beam_start` and `beam_end`. |
| `toast` | `message`, `good`, `trade`, `level` (`info` or `warning`), `deck` | Feedback text, including warnings and refusals. |
| `error` | `level`, `fatal`, `message` | Exceptions; `fatal: true` precedes a `crash` seal. |

## state.ndjson

`e: "state"`, with `reason` `start`, `periodic` (every second) or `end`.

| Field | Meaning |
| --- | --- |
| `deck`, `credits` | Current screen and credits. |
| `flagship` | `id`, `name`, `hull`, `sector`, `sector_name`, `x`, `y` (world units), `vx`, `vy` (units per second), `heading` (radians), `docked`, `hit_points`, `shield`, `heat` (percent), `fuel`, `crew`, `required_crew`, `tool`, `tools_stowed`, `cargo` (tonnes by material). |
| `fleet_ships`, `fleet_crewed` | Company ships, and how many have enough crew. |
| `nearby_ships` | Up to six other ships in the player's sector: `id`, `banner` (faction), `hull`, `duty`, `relation` (`Trade`, `Neutral` or `War`), `distance`. |
| `relations` | The player's relation with each faction. |
| `lesson`, `lesson_title`, `mission_step` | The current tutorial lesson and its instruction text. |
| `claims_linked` | Claims connected for the charter victory. |
| `progress` | Every campaign progress counter (for example `Surveyed`, `HandMined`, `Collected`, `Sold`, `Refit`, `CrewHired`, `Treaties`, `Defeated`, `TradeProfit`), with `VisitedMaskCount` and `SurveyMaskCount` (sectors visited and surveyed). |

## timing.ndjson

`e: "timing"`, once a second.

| Field | Meaning |
| --- | --- |
| `window_s` | Length of the window being summarized. |
| `updates`, `draws`, `fps` | Updates and frames drawn in the window, and the update rate. |
| `frame_ms_mean`, `frame_ms_p50`, `frame_ms_p95`, `frame_ms_p99`, `frame_ms_max` | Time between updates (frame pacing). The game targets 60 Hz (16.7 ms). Hitches show up in p99 and max. |
| `update_ms_mean`, `update_ms_max`, `draw_ms_mean`, `draw_ms_max` | CPU time spent in update and draw. |
| `sim_steps`, `sim_discarded_ms` | Fixed simulation steps run, and simulation time dropped to catch up after a stall. |
| `gc_gen0`, `gc_gen1`, `gc_gen2`, `alloc_kb_game_thread` | Garbage collections and allocation on the game thread in the window. |
| `probe_hooks_ms` | Time the probe itself spent on the game thread in the window, including screen readback. Divide by `window_s × 1000` to get the probe's share of the frame budget. |
| `screen_frames_dropped_total` | Running count of frames skipped because the encoder was behind. |

## clock.ndjson

`e: "anchor"` with `stopwatch_ticks`, `utc` (ISO 8601) and `reason` (`start`, `periodic` or `seal`). Wall time for any record is approximately `utc_anchor + (t − t_anchor)`; use the nearest earlier anchor.

## Exit status and integrity

- **Normal quit (⌘Q or closing the game window).** The game saves the campaign, then seals the session (`status: "clean"`). Every queued record is flushed, files are synced to disk, and the manifest is replaced atomically.
- **Crash or signal.** The game seals with the matching status before exiting. If its writer cannot drain within 10 s, it leaves the session `running` with `seal_requested` and the launcher seals it as `interrupted`. The campaign keeps its most recent autosave (written every 90 s of flight).
- **Force quit or power loss.** Nothing can run inside the game. After the game exits, or on the next launch for any session whose game (`session.pid`) and launcher (the number at the end of the session name) are both gone, the launcher runs `FarClaim.Desktop --seal-probe`. It cuts every file back to its last complete record or frame, counts what remains and marks the session `interrupted`. After a force quit at most the last half second of records is lost. After a power loss, data the system had not yet written to disk can be lost as well.

Check `status`, `events_dropped_total` and `screen.frames_dropped_queue_full` before trusting a session. Then compare `files[*].sha256` with the files on disk.

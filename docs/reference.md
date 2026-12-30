# Launch options

Pass arguments after the double dash in the [desktop or simulation command](index.md). Each desktop mode runs alone. Without arguments the client opens the standard campaign and the scenario runner runs its full default suite.

## Desktop

### --demo

Use the demo [slot](learn.md#save-slots). The demo ends after five Passage charters or 90 minutes of campaign time, whichever comes first.

### --save-file

Supply a filename, including its directory, for a different [slot](learn.md#save-slots). A directory alone is invalid. See [the trial command](saves.md).

### FarClaimDemo

Set `-p:FarClaimDemo=true` when building the desktop project to enforce the demo [slot](learn.md#save-slots). Off by default. A demo build rejects custom save filenames.

### FarClaimPlaytest

Build with `-p:FarClaimPlaytest=true` for an isolated participant. The default [save slot](learn.md#save-slots), settings, control bindings and drills stay in **Playtest Progress** beside the executable. Extract each copy to a writable folder. Reopen that same copy to resume. Ordinary builds still use the system profile.

## Desktop diagnostics

### --opening-ui

Read an opening [recording](learn.md#simulation-and-replay) from the given directory and activate the displayed controls. See [the paired commands](checks.md).

### --playtest

Replay a recorded campaign from a directory through the [desktop client](learn.md#rendering-and-diagnostics). Longer routes apply most commands directly. Use [every-tick replay](#FAR_CLAIM_PLAYTEST_EVERY_TICK) to measure flight at normal simulation granularity.

The replay writes draw-thread timings in milliseconds. `cockpit-draw-cpu.csv` covers cockpit draws after warmup, excluding image captures. `fragment-build-cpu.csv` covers every new asteroid tile, including warmup and captures. It includes atlas upload submission and excludes background work, deferred outlines and GPU execution. Both files contain one value per sample and are omitted for empty series.

### --capture

Write hidden-window [captures](learn.md#rendering-and-diagnostics) to a directory. Use a fresh directory for each run.

### --only {#desktop-only}

Append `--only fleet` after a desktop capture directory to render one group of [diagnostic scenes](learn.md#rendering-and-diagnostics). See [all six capture groups](checks.md#review-flight-art). This selector takes an exact group name.

### --benchmark

Run the [rendering benchmark](learn.md#rendering-and-diagnostics) in a visible window by default. The directory receives timing data and a scratch save.

### --promo

Write a scripted sequence of [rendered frames](learn.md#rendering-and-diagnostics) to a directory for the gameplay trailer.

### --audio-probe

Exercise [audio cues](learn.md#rendering-and-diagnostics) through OpenAL. Takes no path. Set the OpenAL driver to null for a silent run on a host with OpenAL Soft.


### --seal-probe

Seal a [deep probe](learn.md#rendering-and-diagnostics) session whose game ended without sealing it. Takes the session directory and the game's exit status. Trims partial records, counts what remains and marks the session `interrupted`. The playtest launcher runs it after every exit; a session the game already sealed is left unchanged.

## Scenario runner

### --only

Supply a case-insensitive substring of a [scenario](learn.md#simulation-and-replay) name. Combine with other filters; a filter that matches nothing or leaves an empty selection exits 1.

### --include

Select [scenario](learn.md#simulation-and-replay) cases whose stable ID or name contains `TEXT`. Positive filters (`--only`, `--include`, `--id`, `--tag`) combine with OR, then exclusions are applied.

### --exclude

Remove [scenario](learn.md#simulation-and-replay) cases whose stable ID or name contains `TEXT`. Exclusions also apply after `--rerun-failed`; an unknown filter or an empty result exits 1.

### --id

Supply one or more exact stable [scenario](learn.md#simulation-and-replay) IDs separated by commas. IDs are shown by [`--list`](#--list) and recorded in every timing report, so a case can be rerun without relying on its position or description.

### --tag

Select [scenario](learn.md#simulation-and-replay) cases carrying group tag `TAG`, for example `program`, `fracture`, `data-mod`, `exclusive`, `timing-sensitive` or `save-generation`. List available tags with [`--list`](#--list). Scenarios do not have separate test-file paths because they are actions registered in `tests/FarClaim.Scenarios/Program.cs`.

### --exclude-tag

Remove [scenario](learn.md#simulation-and-replay) cases carrying group tag `TAG`. Exclusions apply after positive filters and after `--rerun-failed`.

### --list

Print the selected [scenario](learn.md#simulation-and-replay) cases as ID, name, tags, required fixtures and execution mode, without running them. Fixtures are either self-created `in-memory` data, isolated `temp-dir` state, or `child-process` helpers; the built .NET 10 Release runner is the only external prerequisite.

### --dry-run

Print the selected count, worker count, execution segments, fixture summary and one `PLAN` line per selected [scenario](learn.md#simulation-and-replay) without running anything. Parallel-safe scenarios share the bounded worker pool (ordered by coarse cost hints from baseline profiling, then catalog order); exclusive scenarios run alone afterwards. `--workers 1` keeps catalog order and runs every selected scenario serially.

### --workers

Choose `auto` (default: minimum of the selected count, `16` and the logical processor count) or an explicit bounded count from `1` to `256` for independent [scenario](learn.md#simulation-and-replay) work. Worker threads are fixed per segment. Two scenarios are marked exclusive because they cannot safely overlap other work: the data-mod scenario mutates the process-wide catalog, and the 250-ship stress scenario asserts a per-tick latency threshold. On cancellation with Ctrl+C, pending scenarios are marked `not-run`, active scenarios finish, the report is marked incomplete, the isolated temporary root is removed, and the process exits 130. A scenario already executing cannot be forcibly aborted mid-case; pending work stops instead.

### --timing-report

Write a versioned JSON report (schema version 1) for the [scenario](learn.md#simulation-and-replay) run to the given file. It records catalog fingerprint, requested and effective workers, argument list, completion status, phase timings (`selectionMs`, `executionMs`, `finalizeMs`, scenario sum and maximum), total wall time, process uptime, per-scenario IDs, outcomes, durations, start/end offsets, worker assignment, failure text, and the slowest scenarios. Failed runs and cancelled runs still write the report and use distinct exit codes (1 for failures, 130 for cancellation). Scenario output remains on stdout/stderr; the default suite still prints `PASS`/`FAIL` lines, the slowest five scenarios and the final `passed/total scenarios passed.` line.

### --rerun-failed

Read failed IDs from a timing report and run only those [scenario](learn.md#simulation-and-replay) cases, applying any `--exclude` or `--exclude-tag` filters. The report catalog fingerprint is compared with the current catalog: a changed catalog is reported as `STALE selection` on stderr and flagged in the new report, while a missing failed ID is rejected with exit 1. When the selection is unchanged, the rerun report records `selection.rerunOf`.

### --slow

Print the given number of slowest [scenario](learn.md#simulation-and-replay) cases after a run (default 5).

### --help

Print the scenario runner options for the [scenario](learn.md#simulation-and-replay) suite and exit 0.

### --record

Write a [recording](learn.md#simulation-and-replay) to a directory. Defaults to the production-led campaign on seed 41702. Choose at most one route modifier below.

### --opening

End the [recording](learn.md#simulation-and-replay) after the first autonomous delivery.

### --opening-award

Record the opening with the [Wake charter](learn.md#charters-and-crew-orders) funding a survey array.

### --trade-led

Record a [trade route](learn.md#exchange-and-depot) that ships purchased supplies before building a refinery.

### --frontier-recovery

Continue the recording through a [relay outage](learn.md#claims-and-ratification) and resupply after ratification.

### --matrix

Write [campaign routes](learn.md#simulation-and-replay) to a directory. By default it runs production and trade on seeds 41702, 41703 and 41704.

### --route

After the matrix directory, choose `production` or `trade` to limit the [runs](learn.md#simulation-and-replay) to one route.

### --seed

End a recording, a route-filtered matrix or a soak command with a signed integer [seed](learn.md#the-chart) to pick a specific campaign.

### --soak

Check [simulation](learn.md#simulation-and-replay) and save invariants across 1–4096 seeds, default 32. Each run spans eight simulated minutes and compares a resumed save with continuous play.

### --long

Extend a soak run to 180 phases of 40 simulated seconds each (7,200 seconds) and fork the resumed save at phase 61. See [simulation and replay](learn.md#simulation-and-replay).

### --inspect-playtest-save

Supply a copy of a [save](learn.md#save-slots) to read its digest, progress and ratification status. See the [moderator procedure](playtesting.md#review-the-evidence).


### --choose-playtest-seed

Rank chart seeds for a [seeded playtest start](learn.md#simulation-and-replay). Takes the first seed and a count, and optionally an output file. Each chart is generated as the Setup screen would generate it and runs for 90 seconds without input. A seed qualifies when a peaceful foreign ship visits the home sector and no hostile one arrives. Qualifying seeds are ordered by a trading visitor first, then the earliest arrival, then the nearest ore.

### --interrupt-save

Internal fault test. **Use only a disposable copy** of a [slot](learn.md#save-slots). Takes a filename and a save boundary (`PendingPrimaryFlushed`, `PendingBackupFlushed`, `BackupPublished` or `PrimaryPublished`). Advances the campaign and pauses during a write so the test can interrupt the process.

## Runner regression checks

Run the black-box runner workflow checks (filters, dry runs, exclusive scheduling, reports, known failure detection, rerun by ID, stale-report flagging and cancellation cleanup) with:

```sh
python3 scripts/test_runner.py
```

## Environment variables

Set these in the desktop process environment before launch. Switches take `1` to enable and default to unset.

### FAR_CLAIM_BLUEPRINT_EXCHANGE

Use an absolute directory for shared [ship designs](learn.md#ship-designs). Otherwise the client uses the Exchange folder under the blueprint directory.

### FAR_CLAIM_STANDARD_DPI

Disable native high-DPI backing for interactive [rendering](learn.md#rendering-and-diagnostics).

### FAR_CLAIM_ACCESSIBILITY_TREE

Force the macOS accessibility tree on for [inspection](learn.md#rendering-and-diagnostics).

### FAR_CLAIM_BLOOM

Override the [rendering](learn.md#rendering-and-diagnostics) setting with `post` or `shader`. Leave unset for the Settings choice.

### FAR_CLAIM_BLOOM_PROBE

Run the bloom [diagnostic](learn.md#rendering-and-diagnostics) and exit during a probe.

### FAR_CLAIM_CAPTURE_SIZE

Choose a [capture or benchmark](learn.md#rendering-and-diagnostics) size. The default is `1440x900`. Supported overrides are `1280x720`, `1440x810`, `1920x1080`, `1280x560`, `820x700`, `1920x1200`, `1920x900` and `1600x1320`.

### FAR_CLAIM_CONTROLLER_CAPTURE

Set to `1` with [capture mode](learn.md#rendering-and-diagnostics) to exercise the [controller route](research/45-controller-interface.md) and [Flight tools](research/47-controller-flight-tools.md) with simulated gamepad states and save rendered frames. Includes a funded station fixture.

### FAR_CLAIM_VIRTUAL_PAD

Point a [playtest build](#FarClaimPlaytest) at a folder to run a [moderated](learn.md#simulation-and-replay) [agent session](playtesting.md#moderate-an-agent-with-a-virtual-controller). The game runs hidden and muted and takes controller input only from `scripts/virtual_pad.py`. Other builds exit with a usage error.

### FAR_CLAIM_VIRTUAL_PAD_NAME

Name the controller a [virtual pad](learn.md#simulation-and-replay) reports. The default is `DualSense Wireless Controller`. Use `Xbox Wireless Controller` to test Xbox icons.

### FAR_CLAIM_VIRTUAL_PAD_ID

Set the SDL identifier a [virtual pad](learn.md#simulation-and-replay) reports. With neither override set, the default is a DualSense identifier. Set only the name or only the identifier to test detection from one field.


### FAR_CLAIM_DEEP_PROBE

Point a [playtest build](#FarClaimPlaytest) at a new or empty session directory to [record](learn.md#rendering-and-diagnostics) controller, keyboard and mouse input, 5 Hz screen frames, interface changes, gameplay events, and state and timing once a second, all on one clock. The probe only reads; it does not change input, timing or what is drawn. Build a self-contained folder with `scripts/package_deep_probe_playtest.sh`; its `PROBE_SCHEMA.md` describes every file, and the [research note](research/46-playtest-deep-probe.md) explains the design. Other builds ignore it.

### FAR_CLAIM_SEED_PLAYTEST

Set to a chart seed in a [playtest build](#FarClaimPlaytest) to [start a campaign](learn.md#simulation-and-replay) in Playtest Progress through the normal first-run path, save it and exit. The packaging script uses this for its starting save.

### FAR_CLAIM_PLAYTEST_BASELINE

Name the read-only starting save of a [deep probe](learn.md#rendering-and-diagnostics) playtest folder. The probe records its hash and whether the session started from it. The playtest launcher sets it.

### FAR_CLAIM_PLAYTEST_LAUNCHER

Name the launcher that started a [deep probe](learn.md#rendering-and-diagnostics) session, for its manifest. The playtest launcher sets it.

### FAR_CLAIM_WIDE_CAPTURE

Use the wide [probe](learn.md#rendering-and-diagnostics) layout at 1280×720 unless an explicit size overrides it.

### FAR_CLAIM_COMPACT_CAPTURE

Use the compact [probe](learn.md#rendering-and-diagnostics) layout at 1024×640 unless wide mode or an explicit size overrides it.

### FAR_CLAIM_CAPTURE_STANDARD_RASTER

Use the 1× raster for [capture or benchmark](learn.md#rendering-and-diagnostics) comparisons.

### FAR_CLAIM_REDUCED_CAPTURE

Start a [probe](learn.md#rendering-and-diagnostics) with reduced motion.

### FAR_CLAIM_CAPTURE_COLORBLIND

Select a [probe palette](learn.md#rendering-and-diagnostics) by integer index 0–3. Index 0 uses the standard colors.

### FAR_CLAIM_CAPTURE_LOW_FLASH

Enable low flash during a [probe](learn.md#rendering-and-diagnostics).

### FAR_CLAIM_CAPTURE_CAPTIONS

Show audio captions during a [probe](learn.md#rendering-and-diagnostics).

### FAR_CLAIM_CAPTURE_SCALE

Draw the [capture run](learn.md#rendering-and-diagnostics) with 115 or 130 percent interface text.

### FAR_CLAIM_HELM_CAPTURE

Exercise flight controls in the [capture run](learn.md#rendering-and-diagnostics).

### FAR_CLAIM_EXPEDITION_CAPTURE

Exercise the expedition panels in the [capture run](learn.md#rendering-and-diagnostics).

### FAR_CLAIM_GALAXY_CAPTURE

Set to `1` during a [capture run](learn.md#rendering-and-diagnostics) to inspect the setup preview and Atlas at seed 41702, followed by a staged cockpit view in sector 99.

### FAR_CLAIM_BENCHMARK_HIDDEN

Hide the [benchmark](learn.md#rendering-and-diagnostics) window and disable the VSync request.

### FAR_CLAIM_BENCHMARK_SECONDS

Set the timed [benchmark](learn.md#rendering-and-diagnostics) duration to 3–120 seconds. Defaults to 60.

### FAR_CLAIM_PLAYTEST_EVERY_TICK

Set to `1` with [`--playtest`](#--playtest) to draw after each simulation tick. The default advances up to 120 ticks per draw. Both [rendering modes](learn.md#rendering-and-diagnostics) run as fast as possible without waiting for display refresh.

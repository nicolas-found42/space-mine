# Launch options

Pass arguments after the double dash in the [desktop or simulation command](index.md). Each desktop mode runs alone. Without arguments the client opens the standard campaign and the scenario runner runs its full default suite.

## Desktop

### --demo

Use the demo [slot](learn.md#save-slots). The demo ends after five Passage charters or 90 minutes of campaign time, whichever comes first.

### --save-file

Supply a filename, including its directory, for a different [slot](learn.md#save-slots). A directory alone is invalid. See [the trial command](saves.md).

### FarClaimDemo

Set `-p:FarClaimDemo=true` when building the desktop project to enforce the demo [slot](learn.md#save-slots). Off by default. A demo build rejects custom save filenames.

## Desktop diagnostics

### --opening-ui

Read an opening [recording](learn.md#simulation-and-replay) from the given directory and activate the displayed controls. See [the paired commands](checks.md).

### --playtest

Replay a recorded campaign from a directory through the [desktop client](learn.md#rendering-and-diagnostics). Longer routes apply most commands directly.

### --capture

Write hidden-window [captures](learn.md#rendering-and-diagnostics) to a directory. Use a fresh directory for each run.

### --benchmark

Run the [rendering benchmark](learn.md#rendering-and-diagnostics) in a visible window by default. The directory receives timing data and a scratch save.

### --promo

Write a scripted sequence of [rendered frames](learn.md#rendering-and-diagnostics) to a directory for the gameplay trailer.

### --audio-probe

Exercise [audio cues](learn.md#rendering-and-diagnostics) through OpenAL. Takes no path. Set the OpenAL driver to null for a silent run on a host with OpenAL Soft.

## Scenario runner

### --only

Supply a case-insensitive substring of a [scenario](learn.md#simulation-and-replay) name. Check the count in the result. A filter can match zero scenarios.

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

### --inspect-playtest-save

Supply a copy of a [save](learn.md#save-slots) to read its digest, progress and ratification status. See the [moderator procedure](playtesting.md#review-the-evidence).

### --interrupt-save

Internal fault test. **Use only a disposable copy** of a [slot](learn.md#save-slots). Takes a filename and a save boundary (`PendingPrimaryFlushed`, `PendingBackupFlushed`, `BackupPublished` or `PrimaryPublished`). Advances the campaign and pauses during a write so the test can interrupt the process.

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

### FAR_CLAIM_HELM_CAPTURE

Exercise flight controls in the [capture run](learn.md#rendering-and-diagnostics).

### FAR_CLAIM_EXPEDITION_CAPTURE

Exercise the expedition panels in the [capture run](learn.md#rendering-and-diagnostics).

### FAR_CLAIM_BENCHMARK_HIDDEN

Hide the [benchmark](learn.md#rendering-and-diagnostics) window and disable the VSync request.

### FAR_CLAIM_BENCHMARK_SECONDS

Set the timed [benchmark](learn.md#rendering-and-diagnostics) duration to 3–120 seconds. Defaults to 60.

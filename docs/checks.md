# Record and replay a sortie

Run the headless checks from the repository root:

```sh
dotnet run --project tests/FarClaim.Scenarios -c Release
```

The default run lists every scenario with a stable ID, runs independent scenarios through a bounded worker pool, serializes exclusive scenarios, prints the slowest cases and writes no files unless asked. To keep a timing report and rerun only failures:

```sh
dotnet run --project tests/FarClaim.Scenarios -c Release -- --timing-report .farclaim-timing.json
dotnet run --project tests/FarClaim.Scenarios -c Release -- --rerun-failed .farclaim-timing.json --timing-report .farclaim-rerun.json
```

Use [--list](reference.md#--list), [--dry-run](reference.md#--dry-run), [--only](reference.md#--only), [--include](reference.md#--include), [--exclude](reference.md#--exclude), [--id](reference.md#--id), [--tag](reference.md#--tag), [--workers](reference.md#--workers) and [--timing-report](reference.md#--timing-report) to inspect or narrow the suite; see the [runner options](reference.md#scenario-runner). `python3 scripts/test_runner.py` checks the runner workflow itself.

Reproduce the [first crew order](crew.md) and compare the [simulation digest](learn.md#simulation-and-replay) with the desktop result. Use the same checkout for both commands. The second needs OpenGL.

1. Create a scratch directory in a POSIX shell. Ask the scenario runner to [`--record`](reference.md#--record) the [`--opening`](reference.md#--opening).
2. Pass that directory to the client’s [`--opening-ui`](reference.md#--opening-ui) mode.

```sh
run=$(mktemp -d)
dotnet run --project tests/FarClaim.Scenarios -c Release -- --record "$run" --opening
dotnet run --project src/FarClaim.Desktop -c Release -- --opening-ui "$run"
```

Compare **First sortie replay** with **Opening UI matched**. The final digests should agree. Inspect the cockpit, Exchange, refit and fleet images in the scratch directory if a step fails.

## Review flight art

Run a short DesktopGL capture from the repository root. Each group starts from fixed fixtures, checks the scene after drawing and writes full-size PNGs, a contact sheet and a text contrast report. Use fresh directories so a previous run cannot supply stale images.

```sh
run=$(mktemp -d)
dotnet run --project src/FarClaim.Desktop -c Release -- --capture "$run" --only fleet
```

| Group | Inspect |
| --- | --- |
| `fleet` | Faction silhouettes at two scales, mixed sections, bare and fitted ships, mount counts |
| `stations` | Yards, outposts, five specializations and a live approach |
| `hardpoints` | Data-pack cutter in preview and after reload, equipment and loadouts |
| `mining` | Three aligned cutters and the extraction readout |
| `approach` | First survey, cutting, pickup, close traffic, braking and docking with gamepad and keyboard |
| `combat` | Capital ship firing a four-shot volley |
| `smoke` | Nine representative scenes including connection and equipment checks |

Open `fleet-sheet.png` first, then inspect the individual images at 100%. To compare a candidate with an accepted run, capture the same group at the same viewport into a second directory. Use Python 3.11+ with Pillow 10.1+ in a virtual environment.

```sh
python3 scripts/art_review.py compare "$before" "$after" "$after/changes-sheet.png"
python3 scripts/check_fleet_assets.py
python3 -m unittest discover -s scripts -p 'test_review_tools.py'
```

The [art guide](https://github.com/nicolas-found42/space-mine/blob/main/docs/research/43-fleet-and-ports.md#review-before-expanding-a-family) covers private references and the optional Blender rebuild. For release evidence, omit [`--only`](reference.md#desktop-only) for the full capture sequence. Run `scripts/verify_research.sh` for the campaign matrix, replays and multiple desktop sizes.

## Compare simulation performance

Run `scripts/compare_simulation.sh origin/main` from the repository root to compare a local Git revision with your working tree. Replace `origin/main` with a commit to repeat a comparison later. The script builds the same headless benchmark against both versions of the core and exits with an error if their final save digests differ.

Each workload runs for 1,320 ticks with the brake held. The combined load starts with 250 local and 70 remote ships. A new campaign starts with just the flagship nearby. The benchmark reports the first run, nine early samples starting after ten runs and nine steady samples after 45 runs. Only the first combined load starts in a fresh process. Timings include all ticks and exclude campaign setup, hashing and rendering. Repeat small comparisons on an idle machine.

Run `python3 scripts/compare_one_sector.py --cold` to test just the first 1,320 ticks of each process against the [historical one-sector control](implementation/verification.md#100-sector-expansion). This requires commit `878fa75` in your local history. Omit `--cold` to check all three windows. Each build uses its own Release runtime settings.

For timings and repeatability within one checkout, run `dotnet run --project tests/FarClaim.Performance -c Release`. The same harness also runs a batch of headless campaigns five at a time:

```sh
dotnet run --project tests/FarClaim.Performance -c Release -- --batch --games 100 --workers 5 --ticks 1320 --warmups 0
```

## Check a longer route

For a production-led campaign, omit the opening modifier and replay with [`--playtest`](reference.md#--playtest). To compare a trade-led start, add [`--trade-led`](reference.md#--trade-led) to the recording command and use a fresh directory.

For the full [route matrix](implementation/routes.md), run the following from the repository root with Python 3, the .NET 10 SDK and OpenGL available.

```sh
scripts/verify_research.sh
```

The script prints its evidence directory. See [verification boundaries](implementation/verification.md) before interpreting the results.

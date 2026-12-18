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

## Check a longer route

For a production-led campaign, omit the opening modifier and replay with [`--playtest`](reference.md#--playtest). To compare a trade-led start, add [`--trade-led`](reference.md#--trade-led) to the recording command and use a fresh directory.

For the full [route matrix](implementation/routes.md), run the following from the repository root with Python 3, the .NET 10 SDK and OpenGL available.

```sh
scripts/verify_research.sh
```

The script prints its evidence directory. See [verification boundaries](implementation/verification.md) before interpreting the results.

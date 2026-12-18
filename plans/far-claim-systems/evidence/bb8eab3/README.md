# Far Claim verification at `bb8eab3`

These automated results compare isolated Git archives of `defb31d` (main) and `bb8eab3` (game code) on macOS with .NET SDK 10.0.404. The parent directory retains the [original baseline](../../baseline.md). Each command below exited 0. Elapsed times include other work running on the same host.

| Check | Main | Game code |
|---|---:|---:|
| Release build | 0 warnings, 0 errors | 0 warnings, 0 errors |
| [Scenarios](scenarios.log) | 149/149 | 166/166 |
| [Soak](soak.log) | 32/32 | 32/32 |
| Campaign routes | 6/6 | 6/6 |
| Desktop capture | 24,128 labels checked | 24,160 labels checked |

Run in each extracted directory with an empty output directory.

```sh
set -eu
out=$(mktemp -d)
dotnet build -c Release
dotnet run --no-build --project tests/FarClaim.Scenarios -c Release
dotnet run --no-build --project tests/FarClaim.Scenarios -c Release -- --soak 32
dotnet run --no-build --project tests/FarClaim.Scenarios -c Release -- --matrix "$out/routes"
dotnet run --no-build --project src/FarClaim.Desktop -c Release -- --capture "$out/ui"
```

The candidate also passed [`sh scripts/verify_research.sh`](desktop-checks.log), including hidden route replays, both opening paths, expedition, null-driver audio, bloom and standard and compact desktop probes. The script log replaces its temporary directory with `<scratch>`.

## Route comparison

For each route, every JSON field matched both the rerun of main and the archived baseline except `WallSeconds` and `StateSha256`. The save envelope changed from v11 to v12. Matching recorded outcomes do not imply identical internal state.

| Seed | Production, ratification tick | Trade, ratification tick |
|---|---:|---:|
| 41702 | [50,640](41702-production.json) | [57,000](41702-trade.json) |
| 41703 | [54,300](41703-production.json) | [54,780](41703-trade.json) |
| 41704 | [145,560](41704-production.json) | [58,860](41704-trade.json) |

## Desktop observations

At 1440×900, the standard capture shows Company Operations in the Charter Office header. For [additional coverage](operations.log), a temporary copy of the capture driver selected the Wren blueprint lab and the Requisition Convoy directive on both builds. It then opened Company Operations on the candidate, visited Freight, Discovery, Industry, Diplomacy, People and Frontier, selected Start Shortage Incident and returned to Charters. The game reported a shortage at Needle's Wake, a dirty campaign and save revision 1. This checks the save signal only. The extra driver did not change game rules or rendering and is outside the branch.

Two layout issues remain at that size. The Operations footer runs past the right edge. In the expedition capture (`FAR_CLAIM_EXPEDITION_CAPTURE=1`, frame `06-embassy`), pressure and recovery labels overlap rival intelligence. Contrast checks passed even with these issues.

The probes cover selected actions. The full [acceptance protocol](../../verification.md), independent balance and performance comparisons, physical controls, audible output and blind playtests remain open.

# Existing campaign baseline

[Plan](README.md) · [Verification protocol](verification.md)

Measured on 17 December 2026 using .NET SDK 10.0.404, Release, in `publish-far-claim-docs`. Game source, scenarios and scripts match `0e312b93c7f9ecd1a85107545e74529a6e2d0d44`. The flight manual commits through `dad0e2f` changed documentation and its publishing setup without changing those directories. Recheck the baseline against the actual implementation parent.

| Existing check | Observed result | Limits |
|---|---|---|
| [Scenario runner](evidence/scenarios.log) | 149 of 149 passed | Core rules and scenario fixtures |
| [Seed soak](evidence/soak.log) | 32 of 32 passed, 28,800 ticks each | Eight simulated minutes per seed, with restoration |
| [Campaign matrix](../../tests/FarClaim.Scenarios/Program.cs) | Six of six passed, with ratification, hostile hit, relay recovery and command replay comparison | All six used the Seven-Claim Charter. Three used Frontier Delivery and three Reserve Endurance. |

## Scripted campaigns

Each route links to the original measurements, including state digest, markers, treasury, port inventories, crew, fleet and proof. Time is simulation time to the recorded victory at 60 ticks per second. The final tick also includes post-victory activity. Credit and cell lows are observed route minima. These figures do not estimate human completion time.

| Seed and opening | Ratification tick | Time to ratify | Final tick | Low credits | Low Home cells |
|---|---:|---:|---:|---:|---:|
| [41702 production](evidence/41702-production.json) | 50640 | 14m 04s | 81798 | 38 | 8 |
| [41702 trade](evidence/41702-trade.json) | 57000 | 15m 50s | 87201 | 81 | 0 |
| [41703 production](evidence/41703-production.json) | 54300 | 15m 05s | 82873 | 11 | 8 |
| [41703 trade](evidence/41703-trade.json) | 54780 | 15m 13s | 88660 | 54 | 0 |
| [41704 production](evidence/41704-production.json) | 145560 | 40m 26s | 217511 | 38 | 0 |
| [41704 trade](evidence/41704-trade.json) | 58860 | 16m 21s | 85738 | 81 | 3 |

Use 41704 production as a stress comparison. Its first frontier claim arrived around 222 seconds, near 224 and 216 seconds on the other production seeds. Its much later victory deserves investigation after that point. Inspect the ordered milestones, crew, route availability, relay charge, proof and hold changes before attributing the delay to any one mechanic. A zero Home cell minimum alone does not establish that a relay failed.

## Reproduce

```sh
set -eu
out=$(mktemp -d "${TMPDIR:-/tmp}/far-claim-plan.XXXXXXXX")
dotnet run --project tests/FarClaim.Scenarios -c Release > "$out/scenarios.log" 2>&1
dotnet run --no-build --project tests/FarClaim.Scenarios -c Release -- --soak 32 > "$out/soak.log" 2>&1
dotnet run --no-build --project tests/FarClaim.Scenarios -c Release -- --matrix "$out/routes"
```

The evidence folder keeps the two logs and each route's `route.json` under its seed and opening name. Rerun the commands for full recordings. No new gameplay was implemented or exercised. Desktop replay, physical controls, audio, profiling, new migration fixtures and blind acceptance remain future work.

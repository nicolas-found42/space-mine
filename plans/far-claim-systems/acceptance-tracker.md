# Far Claim systems acceptance tracker

Current branch: `feat/far-claim-systems`. Baseline 149/149 at `defb31d`; current suite **166/166**. See [verification results](evidence/bb8eab3/README.md) for the code at `bb8eab3`.

All 37 items have working code and automated completion scenarios. Statuses below include the key implementation and evidence; external acceptance limits are recorded at the end.

| Item | Status | Implementation | Evidence |
|---|---|---|---|
| 0A–0C | Implemented & automated | observation, settlement facts, save v12 | `FoundationScenarios`, scenario suite |
| 1A reward usability | Implemented & automated | `CharterRewards.cs`, `Officers.cs` | foundation/career scenarios |
| 1B officer histories | Implemented & automated | `OfficerCareers.cs` hooks | `CareerSystemsScenarios` |
| 1C qualifications | Implemented & automated | `CaptainCertifications.cs`, postings/squadrons | `CareerSystemsScenarios` |
| 1D charter evidence | Implemented & automated | `CompanyRecord.cs`, `Charters.cs` | `CareerSystemsScenarios` |
| 1E sensor hubs | Implemented & automated | `SensorNetwork.cs`, `RelayTelemetry.cs` | `sensor hubs:` + suite |
| 1F paired gates | Implemented & automated | `TransportEdges.cs`, routing | `paired gates:` + gate regression |
| 1G standing | Implemented & automated | standing terms across quotes/embassy | `standing:` + suite |
| 1H relic productive use | Implemented & automated | `RelicResearch.cs`, lab/yard | `relics:` + suite |
| 2A–2F | Implemented & automated | `PhaseTwoSystems.cs` (47 commands) | `PhaseTwoCompletionScenarios`, `phase 2:` scenarios |
| 3A–3G | Implemented & automated | `DiscoverySystems.cs`, `PhaseThreeSystems.cs` (26 commands) | `PhaseThreeCompletionScenarios`, `phase 3:` scenario |
| 4A–4F | Implemented & automated | `InstitutionsSystems.cs`, `PhaseFourSystems.cs` | `PhaseFourCompletionScenarios`, `phase 4-5:` scenario |
| 5A–5G | Implemented & automated | `PhaseFiveSystems.cs`, gate integration | `PhaseFiveCompletionScenarios`, `phase 4-5:` scenario |
| Desktop controls | Partial verification | `CompanyOperationsView.cs`, Charter Office toggle | [Six tabs and one shortage action](evidence/bb8eab3/operations.log) exercised in a temporary probe. [PR #14](https://github.com/nicolas-found42/space-mine/pull/14) compares the repaired Embassy and Operations footer at 1440×900, also checked at 1024×640. |
| Save/restore | Implemented & automated | v12 validation all phases | Reopen/RoundTrip per scenario; legacy fixtures pass |
| Soak 32 / 6-route matrix | Passed (automated) | separate runner commands | [32/32 seeds](evidence/bb8eab3/soak.log) and [6/6 routes](evidence/bb8eab3/README.md) |
| Blind agent/human playtests | Not performed | needs fresh participant per AGENTS | open external acceptance |

## Earlier implementation review
- Iteration 1: `ISS-1.01` HIGH gate route integration (fixed), `ISS-1.02` LOW operations desk hint (fixed).
- Iteration 2: `ISS-2.01` HIGH foreign gate cargo scope/access routing (fixed).
- Iteration 5: `ISS-5.01` HIGH Operations Desk actions did not mark the campaign dirty or advance save revision (fixed by mirroring Apply success state).
- Iteration 6: clean pass with fresh checks and gate exit 0 (zero remaining findings in scope).

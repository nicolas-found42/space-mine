# Far Claim systems — implementation report

Branch `feat/far-claim-systems` at code revision `bb8eab3`. The [Release scenario run](evidence/bb8eab3/scenarios.log) passed 166/166. See the [comparison with main](evidence/bb8eab3/README.md) for desktop findings and limitations.

## Work-item status

The earlier implementation review ended at iteration 6 with gate exit 0 and zero remaining in-scope findings. All 37 work items now have a core implementation and deterministic automated coverage introduced across `PhaseTwoSystems.cs`, `PhaseThreeSystems.cs`, `PhaseFourSystems.cs`, `PhaseFiveSystems.cs`, `InstitutionsSystems.cs`, `DiscoverySystems.cs`, `CommercialSystems.cs`, `OpportunitySystems.cs`, `RequisitionSystems.cs`, `SensorNetwork.cs`, `RelicResearch.cs` and the shared save/pipeline files.

| Phase | Items | Status |
|---|---|---|
| Foundation | 0A observation parity, 0B settled facts, 0C save v12 & explainability | Implemented and tested; legacy v10/v11 fixtures pass |
| Phase 1 | 1A–1H careers, company record, sensor hubs, paired gates, standing, relic productive use | Implemented and tested; Operations Desk exposes actions |
| Phase 2 | 2A–2F obligations, branch privileges, authority directives, repeat agreements, reports, risk/insurance | Implemented in `PhaseTwoSystems.cs` and existing systems with 47 typed `P2*Command` records dispatched through `ExecutePhaseCompletion`; completion scenario registered |
| Phase 3 | 3A–3G sites, distinct work, crews/hulls, rival expeditions, evidence technology, artifact hosts, faction licenses | Implemented in `DiscoverySystems.cs` + `PhaseThreeSystems.cs`; 26 commands dispatched; completion scenario registered |
| Phase 4 | 4A–4F settlements/labor, dependence and rival reactions, treaty clauses, joint infrastructure/commissions, industrial risk, identity/delegation | Implemented in `InstitutionsSystems.cs` + `PhaseFourSystems.cs`; completion scenario registered; desktop Operations Desk invokes public actions directly |
| Phase 5 | 5A–5G coordinated incidents, eight emergencies, evacuation/reconstruction, gate infrastructure, finite stripper geology, Grand Drydock employment, post-ratification politics | Implemented in `PhaseFiveSystems.cs` plus gate route/toll integration in `TransportEdges.cs`/`Logistics.cs`; completion scenario registered |

## Integration and verification

- `CampaignExtensions.cs` registers `phase2-completion`, `phase3-completion`, `phase4-completion`, `phase5-completion` stages. Phase 4 steps activate once Phase 4 state is initialized by a player action, preserving older baseline paths.
- `SaveGame.cs` validates all new state through `ValidPhaseTwoSystems` … `ValidPhaseFiveSystems`; command polymorphism includes every new `P2*`, Phase 3 and Phase 5 command; `ExecutePhaseCompletion` routes them.
- Gate infrastructure is integrated with routing: blockaded, damaged, drained or access-denied gates disappear from ordinary transport edges; repaired gates return; routed crossings consume one toll, charge and access contract use, including foreign cargo scope.
- Desktop **Charter Office → COMPANY OPERATIONS** exposes six tabs (Freight, Discovery, Industry, Diplomacy, People, Frontier) with labeled controls, disabled reasons and inline refusal/settlement messages. Capture probe passes accessibility frame and contrast checks.
- Completion scenarios `PhaseTwoCompletionScenarios.PhaseTwoCompletion`, `PhaseThreeCompletionScenarios.PhaseThreeCompletion`, `PhaseFourCompletionScenarios.PhaseFourCompletion`, `PhaseFiveCompletionScenarios.PhaseFiveCompletion` are registered in `Program.cs`; suite 166/166. The [seed soak](evidence/bb8eab3/soak.log) passed 32/32 and the [campaign matrix](evidence/bb8eab3/README.md) passed all six routes.
- Blind agent-persona and independent human playtests under `docs/playtesting.md` are not part of this automated run and remain unverified external acceptance work. The standard desktop capture checks the Charter Office entry and accessibility tree. A [supplementary probe](evidence/bb8eab3/operations.log) visited each tab and opened one incident. Other actions and full campaign acceptance remain open.

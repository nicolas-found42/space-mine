# Far Claim · Five-phase implementation plan

**Design proposal · 17 December 2026 · Gameplay baseline 0e312b9**

For the implementation at `bb8eab3`, see the [implementation report](implementation-report.md), [acceptance tracker](acceptance-tracker.md) and [verification results](evidence/bb8eab3/README.md). The original proposal and acceptance criteria follow.

[Delivery order and dependencies](delivery.md) · [Shared engineering work](foundation.md) · [Verification and playtests](verification.md) · [Measured baseline](baseline.md)

A discovery, delivery or rescue should change what somebody else can do next. The first demonstration is a captain relieving a real shortage. The final one is a region whose labor, production, freight, diplomacy and security change because of a company decision. Preserve the ability to mine personally, delegate, hire outside help, decline commitments and recover from a setback.

This plan covers 37 work items including three shared engineering items in Phase 1. Every item has a prerequisite, a player or simulation outcome and an acceptance check. The [delivery table](delivery.md) links each to its downstream work and integration runs. The order is a recommendation. New thresholds, faction specialties, costs and policies are design proposals to test. No implementation item is marked complete.

## Where to start

First record the implementation parent and establish the observation and save checks in [0A–0C](foundation.md). Then correct the Slipways officer reward in [1A](phase-1.md#1a-make-every-charter-reward-usable). An Industry officer currently receives a Captain role, while the Chief Metallurgist specialty is applied at a refinery through a Station Chief. Verify real production and legacy reassignment. Use this small change to prove the full path from award to assignment, physical result, explanation and restored save.

Next, follow **one delivery** through ship, captain, recipient, charter and ledger. Reuse that outcome for sponsored work, market exposure, faction behavior and crisis response. Resist building all possible incident categories before this delivery works.

| Phase | First playable result | What has to work before moving on | Relative scope |
|---|---|---|---|
| [1 · Connect existing systems](phase-1.md) | A captain earns a qualification through useful work and a player can explain the resulting charter | Verified grants and career credit, honest sensor coverage, usable shortcuts, trade terms and real research consumption | Medium |
| [2 · Generate work from the world](phase-2.md) | A sponsor funds a real shortfall that the player or a rival can resolve | One settlement, physical relief, credible repeat agreements, information sales, insured losses and recovery | Large |
| [3 · Persist discoveries and technology](phase-3.md) | A derelict can change the player's fleet, research or a rival's strength | Exclusive site outcomes, rescue, competition, rights, artifacts and field-tested technology | Large |
| [4 · Develop regions and political relationships](phase-4.md) | A settlement's dependence on imported fuel changes a negotiation | Reconciled labor and consumption, viable AI decisions, treaties, commissions, accidents and distinct company identities | Very large |
| [5 · Transform crises and Open Sector](phase-5.md) | A disrupted industrial center can be defended, evacuated or rebuilt | Eight distinct emergencies, all three operating megastructures, continuing rival strategy and preserved victory history | Very large |

## How the five phases meet in one campaign

1. An ice route supplies a frontier refinery. Record its actual receipt, the responsible captain, fuel costs and physical output. A canceled order teaches nobody.
2. The route is attacked. A sponsor identifies uncovered need, funds a rescue shipment, and offers a certified carrier and escort appropriate terms. A rival can remove the opportunity by solving it first.
3. The captain buys a geological report, discovers an ice field and has to choose between developing it, licensing access and selling the coordinates. If a rival buys the lead, follow the expedition.
4. A local industry and workforce grow around the new supply. A competing buyer seeks exclusive rights. The company can accept the higher price, maintain its old service guarantee or invest in a second source. Observe which stations and factions absorb the consequences.
5. A storm threatens the refinery while a gate provides a new relief route. Protect the workers or preserve output. Track what actually moves, who pays, who loses business and how rebuilding affects the next investment. Compare this outcome with the original checkpoint under another decision.

## Coverage of the twenty proposed combinations

Each row identifies the first places to implement the combination and the integrated demonstration that exercises it. Follow the [item links and dependencies](delivery.md) for exact scopes and the [T1–T12 protocols](verification.md) for expected results.

| Interaction | Work | Proof |
|---|---|---|
| Anomalies, salvage and engineering | 3A–3C, 5F | T6, T11 |
| Discovery rights, diplomacy and territory | 3D, 4C | T6, T9 |
| Mined Relics, blueprints and industry | 1H, 3E–3F | T2, T7 |
| Officers, charters and fleet history | 1A–1D | T1 |
| Captain credentials and premium freight | 1C, 2B, 2D | T5 |
| Gates, commercial routing and trade | 1F, 5D | T3 |
| Sensor hubs, probes, scouts and Atlas | 1E, 2E | T2 |
| Crises, freight and withdrawal | 5A–5C | T10 |
| Directives, contracts and escorts | 2A–2C | T4 |
| Reputation, procurement and treaties | 1G, 2D, 4C | T9 |
| Route history, piracy and insurance | 2F, 3C | T5 |
| Combat, salvage and reverse engineering | 3C, 3E, 3G | T6, T7 |
| Mining, industry and environmental risk | 3B, 4E, 5E | T8, T11 |
| Company reputation and regional postings | 1C–1D, 2B, 4F | T5, T9 |
| Station supply, civilian demand and labor | 4A, 4E | T8 |
| Charter specialization and faction behavior | 2B, 4B–4F | T9, T12 |
| Strategic infrastructure and conflict | 4D, 5D–5G | T11 |
| Design exchange and commercial shipbuilding | 3G, 4D, 5F | T7, T9 |
| Crew loyalty, destruction and recovery | 1B, 3C, 5C | T6, T10 |
| Exploration and information markets | 1E, 2E, 3A–3D | T2, T6 |

## Guardrails and decision points

- **Keep choice viable.** A specialty gives access to better work and creates obligations. An ordinary shipment, repair, survey or route must remain possible through the player, a supplier or a contractor. Test all eight professions and disclosure of commitments.
- **Keep scarcity credible.** Named accounts pay. Physical goods travel. A transfer, insurance claim, rescue and wreck cannot each create a copy of the same asset. Use special recovery aid sparingly and audit it.
- **Keep consequences readable.** Before a commitment, show its payer, affected people and resources, earliest consequence, uncertainty and alternatives. Afterward show the actual receipt, blocker or loss with a way to respond. Keep routine decisions delegable.
- **Keep the four victory paths intact.** No specialty may substitute for connected physical supply. Preserve the five opening charters, demo limits, ordinary recovery, Ironman and peaceful play. Preserve recorded ratification during continuing play.
- **Validate staged rollouts.** Use [activation timing and rollback](delivery.md#activation-timing) for later consumers. An available choice must have a real effect. If a prerequisite is missing, disclose the blocker and offer an alternate route.

## What counts as finished

Each work item needs its own positive, failure, recovery and restored-state checks plus a visible player action. Each phase replays preceding checks and demonstrates its new consequences in a connected campaign. Final acceptance includes the extended campaign matrix, independent balance and performance comparisons, and separately recorded blind play evidence. See [verification](verification.md). The current [149 scenarios, 32 soak seeds and six baseline campaigns](baseline.md) are the comparison point.

# Resource-backed rival expansion

A rival should found a sector because it can pay for the installation and meet the same claim conditions as the player. Give the planner a short, ranked list of legal sites. Size the first version around one active founding project per faction and rank sites by the shortage they resolve, cost of upkeep, and distance from current capacity. Resolve equal scores by stable sector ID. Let personality change the ranking and reserve targets while the founding rules stay shared.

Wildfire Games documents that Petra's headquarters chooses actions and its queue manager allocates available resources by priority. Petra also checks for an existing civic-centre foundation or queued project before proposing another. Far Claim can use the same separation between choosing a site and funding it. [Petra architecture](https://trac.wildfiregames.com/wiki/PetraBot) · [Petra headquarters source](https://docs.wildfiregames.com/javascript/petra/headquarters.js.html)

## Founding contract

- Run site selection on a strategic tick. Attempt the highest-ranked viable site through the same validation and accounting as a player's project. Revalidate owner, eligibility, and free stock when the order commits.
- Reserve the full cost while maintaining the faction's upkeep floor. Pay the recorded cost when construction starts and keep progress on one durable project. Apply cancellation or invalidation according to the project phase, releasing unspent reservations once and keeping spent materials accounted for.
- When an order fails, record the blocking reason and the next time or state change that permits another attempt. Expose that reason on the faction or project. A rival with other legal priorities can still invest elsewhere while the frontier is unaffordable.
- Construction completion makes the installation available to the claim rules. Transfer ownership only when the completed installation has satisfied the existing claim conditions for their full duration.

## Headless acceptance

FoundationDB documents using deterministic simulation to repeat a run and check that transactions preserve a ring structure. Its client-testing guide describes reproducing randomized failures by reusing the seed when the workload itself preserves determinism. Apply this pattern by checking founding invariants at every transition and retaining the seed, starting state, ordered interventions and first differing tick. [Simulation and Testing](https://apple.github.io/foundationdb/testing.html#simulation) · [Client Testing](https://apple.github.io/foundationdb/client-testing.html#parallelism-and-determinism)

| Scenario | Required observations |
| --- | --- |
| Exact affordability | An eligible rival with one unit less than the free cost (after upkeep reserve) produces no project, spending, or claim. Adding the missing unit permits one project on the next eligible decision tick. |
| Competing orders on one tick | Two founding orders competing for one budget result in one accepted project. Reverse the candidate storage order and confirm the selected project and resulting ledger match. In a separate fixture with two independently funded rivals, give them equal claim eligibility for one sector. Apply the existing contest rule and check that no tick emits two ownership transfers. |
| Site invalidation after reservation | Invalidate the founding project's eligibility after the hold and before construction. Cancel once, release the hold once, and prove that a second lawful site can consume the released stock. |
| Save and resume | Save immediately before the first spend and again after completion, immediately before the claim transfer. For each save, compare with uninterrupted execution, including balances, held amounts, project IDs, spend and cancellation events, claim owner, and completion ticks. |
| Upkeep interrupted | Keep a completed installation below its upkeep requirement through the known hold threshold, then restore supply. Check ownership and claim progress immediately before and after both boundaries. |

The fixture can use two rivals, two candidate sectors, one construction recipe, and scheduled stock or eligibility changes. At each transition check that stock is accounted for across free, held, and cumulative spent quantities using the fixture's explicit injections and withdrawals. Confirm at most one active founding project per faction, one spend per project, and one ownership transfer per successful claim. Extend the fixture with recorded seeds only after the exact-boundary cases pass.

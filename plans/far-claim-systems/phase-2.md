# Phase 2 · Let actual needs generate work

[Plan](README.md) · [Phase 1](phase-1.md) · [Phase 3](phase-3.md) · [Verification](verification.md)

Start with one frontier shortfall that a player or competitor can actually resolve. Reuse that lifecycle for later sponsors. Keep introductory awards and the one-time [registry relief haul](../../src/FarClaim.Core/ReliefHaul.cs) independent.

## 2A Detect needs and fund a single obligation

**Requires** 1D, 1G

Use [SupplyForecast](../../src/FarClaim.Core/SupplyForecast.cs), [YardWorkStatus](../../src/FarClaim.Core/YardWorkStatus.cs), [RouteRecords](../../src/FarClaim.Core/RouteRecords.cs) and recent incidents. Compute unmet need after usable reserves, expected consumption, staged inputs and credible inbound deliveries. Show late or threatened cargo separately. Key each incident by cause, affected entity and episode. Reopen after recovery and renewed need. Use separate open and clear thresholds, a quiet period, bounded offers per sponsor and stable sorting by urgency, creation tick and ID.

An opportunity records sponsor, actual payer, beneficiary, evidence source, objective, terms revision, availability, deadline, eligibility, completion test, funding, consequences and linked work. Use this lifecycle.

1. Detect a need and quote a feasible, affordable response. A quote makes no stock or credit changes.
2. Revalidate the chosen claimant, remaining deficit, terms, payer, available capacity and deadline on acceptance. Place linked holds atomically. If a freight contract already holds the money, reference that hold.
3. Dispatch through existing jobs. Track partial results by lot. An unaccepted opportunity closes if another party solves it. Preserve an accepted guaranteed load or pay its agreed cancellation cost if a sponsor changes course. Show the rule before acceptance.
4. Settle on a verified event. Expiry, supersession, cancellation, destruction, capture and access loss release the correct holds once. Loaded cargo stays physically accounted for. The next planning pass observes the result.

In the Charter Office distinguish permanent milestones, repeatable work and active obligations. Show who pays, why now, time remaining, alternatives and likely disruption to other orders. Provide a direct link to the responsible shipment or station.

**Check** Have two ships, a rival and an existing freight order compete for a single shortfall. Prove one reservation per unit and one payment per obligation. A late quote cannot displace the winner. Repeat around expiry, capture, exact-deadline arrival, damaged stock and save interruption.

## 2B Convert branch recognition into opportunities

**Requires** 2A

Keep Passage as guidance and make later branches overlapping qualifications. The sponsor evaluates lifetime evidence, current available capability, standing and outstanding commitments. Display reasons for both eligibility and refusal. Grant privileges only while continuing obligations are met. Allow a cure period or an orderly exit. Do not confiscate earned rewards on decline.

| Branch | Privilege and work | Responsibility and evidence |
|---|---|---|
| Prospect | Paid surveys, exclusive leads, later concessions | Deliver a timely verified report. Sale or exclusivity changes who may exploit it. |
| Transit | Premium regional postings, priority slots, insurance and negotiated corridors | Honor frequency and loss terms. A delayed route may need an alternate carrier. |
| Industry | Reconstruction, licensed manufacturing and later foreign commissions | Reserve materials and meet actual completion deadlines. |
| Security | Convoy protection, enforcement, joint patrols and foreign access | Escort the specified ward through exposure, defend the client and respect jurisdiction. |
| Diplomacy | Mediation, market access, arbitration and joint projects | Honor terms and disclose conflicting agreements. |

Generate the eight original opportunities from actual incidents. Several endangered relays create supply work. Major rival ship losses create replacement orders. Repeated lane losses create protection postings. A valuable new deposit opens a prospecting concession. Credible war warnings enable mediation. A disabled refinery requests reconstruction. A newly viable route invites commercial development. An isolated settlement requests rescue. Activate each rule only when its completion and recovery actions exist in the corresponding later phase.

**Check** Complete an ordinary freight branch through real receipts, receive a premium offer, decline it, then demonstrate a rival resolving the condition. Repeat with an accepted regional posting and verify temporary duty restoration. For every enabled template test unmet, active, solved, obsolete, unfunded and impossible cases.

## 2C Turn executive authority into physical action

**Requires** 2A, 1E

Replace [Requisition Convoy](../../src/FarClaim.Core/Officers.cs) inventory creation with a supplier and carrier search. Quote the existing 12 alloy and 6 cells from surplus inventory with an alternate supplier or separately accepted partial relief. The current [freight system](../../src/FarClaim.Core/FreightContracts.cs) handles one commodity per contract and limits concurrent destination reservations. Use a parent order with sequential single-material legs and a shared unfilled balance. Reserve headroom only once per lot. Do not bypass existing registered shipments.

Spend Authority once on successful mobilization. Charge actual purchase, wage, fuel and escort costs to the displayed payer. Use a hired available carrier or an explicitly reassigned ship. Let the player fly or protect the run. List pickup, route, risk, delay, destruction and remaining need. A failed preflight spends nothing. After launch, losing the vessel cannot refund consumed goods or grant a second mobilization.

- Emergency Overclock applies a finite work-rate change with extra inputs, equipment wear and the chief's loyalty cost. A stopped yard makes no progress.
- Deep Scan Sweep uses a functioning observation chain, a paid kit or a dispatched scout. A blocked scan cannot magically refresh the target.
- Emergency Mobilization reprioritizes uncommitted military builds and recruitment. Strategic Reserve Release authorizes a named amount at selected ports for a limited time. Emergency Procurement places capped premium limit orders against actual missing inputs. Display displaced civilian work and risks, preserve signed commitments, then restore priorities.
- Civilian Evacuation reserves transport through the same dispatcher once 5C supplies actual passengers and destinations.

Keep the existing relief job and flagship recovery available without Authority, reputation or a premium credential. For a stranded company with no usable supplier or route, offer a bounded one-use refuge tow or sealed recovery job with explicit funding and no transferable free stock. Preserve the revocation clock and Ironman finality. Prevent repeated losses from farming aid.

**Check** Test no stock, no capable carrier, occupied destination, emergency load under fire, carrier destruction, expired authority quote, diversion, partial delivery and tow. Require no destination stock before receipt. Replace the old instant-stock assertion in [FeatureGapScenarios](../../tests/FarClaim.Scenarios/FeatureGapScenarios.cs) with dispatch, travel and completion assertions. Verify every directive's failure and restoration path.

## 2D Offer repeat supply and purchasing agreements

**Requires** 2A, 2B

A sponsor and supplier negotiate commodity, tranche size, frequency, minimum reserve, unit or indexed price with a cap, quality, origin, destination, grace, collateral and termination. Fund and book the next due tranche. Show future exposure separately from real inbound inventory. Use actual market depth and depot room. Allow a substitute source, contracted carrier, self-delivery, renegotiation or capped breach settlement. Keep the parent agreement independent of a destroyed carrier.

Expose a calendar in Freight and Atlas with estimated capacity and conflicts against the company's own relay burn, escorts and yard inputs. Prefer queued repeat orders within player-set budgets. Give suppliers with a history of reliable work first refusal where standing permits. Extend to exclusive rights and political trade restrictions in 4C.

**Check** Complete two periods, partially fill a third, interrupt a lane and resume with a replacement carrier. Settle the signed price, penalty and remaining obligation exactly. A single shipment cannot pay two tranches. Show that declining a risky contract keeps the player's own frontier supplied.

## 2E Trade timely observations

**Requires** 2A, 1E

Persist saleable reports separately from the transient Atlas receiver. Record author, method, tick, subject, uncertainty, permitted buyers, version, freshness window and rights. Support geological deposits and remaining tonnage, upcoming commercial shortages and competing shipments, military reconnaissance and assault warnings, industrial production estimates, political expansion and war forecasts, navigation hazards, pirate monitoring and missing-vessel searches. Use only observations available to the seller. Display what is observed versus inferred.

Pay from a named buyer for new relevant information. Degrade price with age and uncertainty. Multiple nonexclusive buyers can pay once each. Honor exclusivity and refuse duplicate versions. A buyer must act on viable information through a normal scout, route or founding decision. Remove a lead when the site is exhausted or invalid. Feed discovered site rights from 3A and treaties from 4C into authorization.

**Check** Sell one report to two authorized buyers, attempt resale to the first, then repeat with exclusive rights, a stale observation and disconnected sensors. Compare a buyer with and without the information. Require a changed feasible decision, a visible result and no disclosure of unrelated hidden state.

## 2F Use route history for risk and insurance

**Requires** 2A, 2D

Extend origin and destination records with bounded recent traversal observations by actual path. Distinguish hull destruction, theft, late delivery and blocked departures. Show sample size and uncertainty on a new lane. Price a funded protection posting or insurance policy using realized losses, cargo value, escort coverage and current risk. Compare expected net revenue after wages, tolls, premium and replacement exposure with a safer detour.

Hold insurer liability in a finite account. Bind the policy to a manifest at loading. Record covered causes, declared value ceiling, deductible and salvage rights. Verify the loss, subtract recovery, pay once, settle later recovered property against the claim and reject self-generated duplicate losses. Preserve uninsured ordinary freight and avoid mandatory cover.

**Check** Fork a saved loaded shipment into safe arrival, pirate theft, full hull loss, voluntary disposal and later recovery. Reconcile insurer exposure, salvage, net margin and losses. Cause repeated losses to create a funded escort request, restore safety and verify demand decays.

## Exit demonstration

Run T4 and T5. A supplier, hauler and escort avert a real shortage. The same incident takes a different course when ignored or intercepted. Require the predicted shortages, authority spend, route records, crew careers, sponsor accounts and station stock to explain each other.

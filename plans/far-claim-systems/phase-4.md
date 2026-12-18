# Phase 4 · Connect settlements, industry and politics

[Plan](README.md) · [Phase 3](phase-3.md) · [Phase 5](phase-5.md) · [Verification](verification.md)

Develop one settlement and one bilateral supply relationship first. Compare identical histories with and without a real interruption. Expand to all charted regions only after the accounts reconcile.

## 4A Model local development and skilled labor

**Requires** 2D, 3C

Extend inhabited ports with population, employment by broad occupation, essential supply cover, prosperity, security and available skilled labor. Initialize from actual port size, civilian consumption and labor pool. Keep separate named people and aggregate workers. Uninhabited relays need no phantom residents. Use [CivicAccounts](../../src/FarClaim.Core/CivicAccounts.cs), [Commerce](../../src/FarClaim.Core/Commerce.cs), [Industry](../../src/FarClaim.Core/Industry.cs) and [EconomyState](../../src/FarClaim.Core/EconomyState.cs). Replace overlapping synthetic labor availability and demand term by term so the same resident is never charged twice.

Update on bounded strategic intervals using completed deliveries, actual consumption, jobs filled, pay, casualties, unmet demand, outages, nearby patrols and losses. Money must come from employer or civic balances. Unfilled jobs lower throughput gradually. Poor supply raises prices through actual orders, constrained by purchasing power. Add training, recruitment contracts and commute or migration offers between ports. Move population by reserved transport and housing capacity. No instantaneous replacement of a lost skilled crew.

Expose Station development history, labor costs, recruitment delays and shortage causes. Show change through inhabited berth traffic, facility activity and Atlas trends. Apply civilian outcomes to officers' memories. Preserve an affordable starter workforce and an explicit hardship floor for recovery.

**Check** Compare an isolated port and one with sustained deliveries. Add a yard, recruit workers, disrupt power, lose workers, restore routes and train replacements. Reconcile population, employment, available crew, wages, civic purchases and demand. Verify no explosive growth, negative unemployment or deadlock on a small peaceful map.

## 4B Measure dependence and make rivals react

**Requires** 4A, 2F, 3D

Build bounded rolling records by buyer, seller and essential material. Track settled imports, local production used, demand met, alternative suppliers, transport concentration, reserves, recent failures and replacement time. A shipment counts when received. Exclude self-trade, round trips without consumption and canceled contracts from leverage. Confidence falls for tiny samples.

Expose the player's own exposure to lost customers alongside the rival's exposure to interrupted supply. Use observed ranges for foreign estimates. Extend [Rivals](../../src/FarClaim.Core/Rivals.cs), [FrontierIntelligence](../../src/FarClaim.Core/FrontierIntelligence.cs) and [StrategicDiplomacy](../../src/FarClaim.Core/StrategicDiplomacy.cs) to rank diversification, stockpiling, substitute production, route protection, bargaining and contested expansion. Dependence can deter hostility or incentivize acquisition. Require viable finances, fleet and access. Rate-limit reversals and retain a visible reason.

**Check** Give Meridian most of its fuel from Freehold deliveries and fork into stable supply, an embargo and an alternate supplier. Compare prices, fuel availability, travel, yard work, revenue, stockpiling and next rival action. Test tiny samples, depleted budgets, peaceful rivalry and repeated circular trades.

## 4C Negotiate treaties and economic pressure

**Requires** 4B, 3G, 2D

Extend existing embassy, standing, border and contract systems with negotiated clauses. Store parties, affected rights, quota, price, duration, funding, witnesses, cure period, exit, penalties and any surviving funded commitment. Preview incompatible promises, blocked lanes, lost customers and exposed settlements in [Atlas diplomacy](../../src/FarClaim.Desktop/AtlasDiplomacy.cs). A sponsored mediation needs credible tension and signatories. Require material compliance before rewarding it.

| Observed behavior | Possible reaction or negotiation |
|---|---|
| Emergency supply, reliable buying or crew rescue | Preferred procurement, reduced bonds, access or first refusal |
| Protecting foreign merchants | Joint patrol, military assistance or licensed protection |
| Dependence on one supplier or transit corridor | Long-term deal, access demand, transit fee or diversification |
| Repeated failures and broken guarantees | Trust loss, collateral increase, restitution or suspension |
| Cheap exports displacing local production | Commercial rivalry, tariff or targeted embargo |
| Adjacent expansion or new gate bypass | Border talks, demands for access, joint ownership or opposition |
| Arms supplied to an enemy | Weapons controls, diplomatic protest and verified breach penalties |
| Rival discovery rights | Mining concession, licensed research, shared excavation or arbitration |

Implement economic warfare through actual purchases, export restrictions, sanctions, route denial and competing bids under finite budgets. A commercial restriction must affect quotes, automation and AI equally. Resolve war and lawful access before preferences. Declared hostilities can interrupt future work while protecting explicit rescue and humanitarian terms. Honor ceasefires and peaceful settings. Keep mediation, neutral suppliers and ordinary exploration feasible if a house refuses business.

**Check** Sign mutually exclusive proposals against one resource. Reject the second without taking money. Deliver through an access change, violate a verified promise, try an unwitnessed violation, pay restitution, mediate and reopen. Check signed cargo disposition, reserved funds, neutral bonds, standing and active treaty quotas. A historic pact cannot satisfy a live Trade Alliance requirement.

## 4D Build foreign commissions and joint infrastructure

**Requires** 4C, 3G

Add shipbuilding commissions to Freight and Workshop. A buyer quotes a hull specification, required equipment and permitted substitutions, crest, due date, inspection and funded payment. Source a legal design from the library or [Blueprint Exchange](../../src/FarClaim.Desktop/BlueprintExchange.cs). Verify rights, imports, staged materials, actual yard slots, skilled labor and test results. Handover removes player control, settles title and payment once and affects the recipient fleet. A foreign hull never counts as a retained Freehold crew ship. Support weapons restrictions, client refits and reconstruction agreements.

For shared stations, restored laboratories, research programs and later gates, define contributions, operating controller, access shares, upkeep, revenue split, default and buyout. Retain a single authoritative port owner and explicit contractual access. Each party must actually fund or transport its pledged share. Subsequent capture suspends services, exposes buyout or repair and recomputes access.

**Check** Compare domestic and foreign orders competing for a slipway and scarce parts. Interrupt a commission with a siege, license expiry and capture. Confirm one funded recipient, no double crew, no permanent reservation and a visible treaty outcome. In a joint build withhold one contribution, cure, complete and exercise buyout.

## 4E Give industrial expansion visible costs and recovery paths

**Requires** 4A, 3E, 2C

Track recent overload, dangerous extraction, wear, waste, energy shortages, poor staffing and deferred maintenance. Combine into readable warnings and a bounded local incident risk. Use fixed seeded choices or thresholds with visible lead time. Let players slow production, maintain equipment, train engineers, quarantine batches, process waste or finance safer automation. Link [SpareParts](../../src/FarClaim.Core/SpareParts.cs), station services, extraction hazards and actual downtime.

A stoppage removes capacity. It may create rescue, inspection, cleanup, repair, supply and rebuilding orders. Use the same material ledger for contaminated lots, repair parts and recovered inventory. Keep events local unless a tracked shipment carries an affected batch. Add a root-cause report and a recovery test. Phase 5 turns these incidents into wider emergencies.

**Check** Compare two mills with identical inputs under maintained and overloaded operation. Verify warning, avoidable failure, downtime, correct waste and stock, affected labor, repair convoy and recovery. Check that a remote incident never consumes nonexistent materials and a declined repair can attract a rival contractor.

## 4F Make company identity visible and sustainable

**Requires** 4C, 4D, 4E

Combine permanent branch credentials, recent reliability, territorial influence and faction-specific trust in sponsor decisions. Show what the company is known for, the receipt that changed it, available employment, conflicting commitments and recovery steps in the Charter Office. Keep specialization reversible, permit multiple specialties and retain the original awards. Identify convoy crests, commissioned vessels, rescued officers and commercial partners in station visits and the career history. Let rivals offer deals, seek alternatives and outbid the player for public work.

Provide configurable delegation for routine orders, hiring, rest, maintenance, procurement and escort assignment. Give each operator spending caps, protected stock, permitted danger and an exception queue. Require an explicit decision for exclusive political obligations or selling unique assets. Never make every system a mandatory checklist. Use the eight economic roles in the [verification matrix](verification.md).

**Check** Run two companies with the same credits but different histories. Confirm different offers and obligations, a path to retrain, honest explanations and a competitor completing ignored work. Verify strict budget and reserve enforcement, a working manual override and no unapproved exclusive agreement.

## Exit demonstration

Run T8 and T9. Develop a frontier settlement, export a manufactured ship, interrupt a dependent fuel market and negotiate a recovery. Show the effects at the supplier, buyer and competitor. Verify a peaceful company can profit through trade or research without conquering a station.

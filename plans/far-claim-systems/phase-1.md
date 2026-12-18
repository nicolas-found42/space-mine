# Phase 1 · Connect existing decisions to actual work

[Plan](README.md) · [Foundation](foundation.md) · [Phase 2](phase-2.md) · [Verification](verification.md)

Start with 0A–0C. Ship the officer correction first. Build the remaining slices in dependency order. Use the first completed delivery as the smallest demonstration of the shared settlement model.

## 1A Make every charter reward usable

**Requires** 0B, 0C

In [CharterRewards](../../src/FarClaim.Core/CharterRewards.cs), replace independent role and trait selection with a validated award definition shared by quote, grant and recruitment. Slipways currently pairs a Chief Metallurgist with a Captain role. [Officers](../../src/FarClaim.Core/Officers.cs) applies that specialty at a refinery through a Station Chief. Offer the chief, name the applicable assignment and show the expected benefit at an eligible refinery. Check every officer trait against its real consumer.

For a previously granted mismatch, use recorded award provenance where unambiguous. Otherwise offer an explicit, free compatible reassignment with a preview of the vacated post, retaining ID, level, loyalty and evidence. Never guess by name, displace another officer silently or issue duplicate rewards. Show a selectable eligible port for a hub grant and preserve the prior default. Explain unavailable grants and retain cash choices where they exist.

**Check** Enumerate all 23 awards and all available choices. Compare two identical staffed refineries with and without the corrected reward over complete batches. Require higher actual output under adequate inputs, unchanged funds for a noncash grant and one grant after reload. Check occupied roles, capped blueprints and unavailable hubs.

## 1B Give officers and crews working histories

**Requires** 1A

Replace unconditional assigned-time XP with progress for actual extraction, assay, completed risky freight, protected arrivals, effective support, successful defense and assault, recovery, productive refinery cycles, managing a shortage and training. Attribute credit to the responsible assignment. Cap repetitive easy work, split-trip farming and credit for safe idling. Reuse [captain delivery history](../../src/FarClaim.Core/CaptainCertifications.cs), retain existing levels and give station and escort roles comparable advancement opportunities.

Give each officer an origin, a professional preference and bounded memories tied to real events. Wages, missed pay, danger, repeated deployment, relief, promotions, ship losses, rescues, company policy, origin-faction conflict and civilian choices influence morale or loyalty. Keep Hazard Pay, Lean Margins, overclock costs and bonuses. Add XP for mentoring less experienced crews, familiar crew partnerships, rivalries, instructors and recommendations based on actual service. Allow a promoted captain to lead a wing or train a reserve. Give recruited former rivals a disclosed allegiance concern. Bind rescue and civilian events when 3C and 4A ship.

Use Fleet Command to show a short service record, last loyalty change, next qualification, transfer consequences and suggested posting. Use crests, named vessels, livery and squadron colors for recognition in records, alerts and casualty lists. Keep cosmetic choices free of statistical penalties. Let a company default handle routine assignments and rest periods.

**Check** Compare an idle and active posting of equal duration. Verify real work moves only the responsible career, an interrupted duty preserves progress, reassignment stops future credit and a ship loss releases its slot. Test thresholds, caps, paid recovery, mentoring, conflicting assignments and identical histories after reload.

## 1C Connect qualifications to paid opportunities

**Requires** 1B

Keep existing Mining, Freight and Salvage evidence. Add Military, Engineering and Survey credentials from protected engagements, completed repairs and verified observations. Use the same eligibility query in [RegionalPostings](../../src/FarClaim.Core/RegionalPostings.cs), [FreightContracts](../../src/FarClaim.Core/FreightContracts.cs) and Fleet. An optional buyer requirement can unlock high-value or hazardous loads, lower collateral, advanced deposits, capital wrecks, foreign protection, experimental repairs or archaeology. Add each specialized job as its destination system arrives. Keep ordinary paid work available to trainees.

Extend temporary orders, named wards, formations and replacement templates. A qualified lead can coordinate a convoy, recovery group or survey wing while each member retains its own fuel, cargo and readiness checks. Preview a transfer's effects at both ends. Finish an already loaded safe leg under the signed terms, then require an eligible replacement before starting another restricted leg. Reinforcing a squadron must not clone qualifications.

**Check** Run a novice through qualifying trips, a premium offer, captain transfer and a new duty. Check mismatched specialty, mentor credit, loss of a lead and a crewed replacement. Restore original orders after a posting. Repeat without opting into certification to prove a viable basic route remains.

## 1D Reward outcomes and establish a company record

**Requires** 1C

Keep the five Passage onboarding milestones, prerequisite graph, demo cutoff, single filing, finite funding and ratification rules in [Charters](../../src/FarClaim.Core/Charters.cs). Change selected later alternatives through explicit event evidence. Reliable freight needs a filled order that relieves a deficit, sustained target stock through several actual consumption cycles, or the existing completed loaded posting. An assigned officer must contribute a verified result. A specialized hub must influence a batch, feeder, observation or defense. An industrial facility must complete useful work. Retain valid alternate paths, update descriptions, progress numerators and [Charter Office](../../src/FarClaim.Desktop/CharterOffice.cs) together.

Persist a company record by branch with demonstrated services, last example and eligibility for opportunities. Preserve already earned awards. Separate lifetime recognition from current operational capacity. Keep certificate, branch and company reputation distinct. Later sponsor privileges read this record. Do not turn optional specializations into new victory gates.

**Check** Place and cancel an order, run an idle route, assign an idle officer and specialize a disconnected hub. None should advance the affected alternatives. Fulfill each, verify the receipt and visible count, then restore a settled legacy save. Run the unlock graph, both openings and all victory qualifications.

## 1E Make Sensor hubs useful for decisions

**Requires** 0B, 0C

Extend [RelayTelemetry](../../src/FarClaim.Core/RelayTelemetry.cs), [SensorKits](../../src/FarClaim.Core/SensorKits.cs), [Exploration](../../src/FarClaim.Core/Exploration.cs) and Atlas. Keep local and normal Home-chain coverage. A connected, uncontested Sensor hub can observe one more charted hop or focus on higher-quality reports. Keep its influence benefit. Show range, source, age, confidence and gaps. A scout can refresh a remote approach at the cost of fuel and exposure.

Keep paid basic probes available. Give boosted sweeps a selected kit source, consuming local stock or a delivered kit through a tender. Show the manufacturing cost in silica and cells, delivery estimate and alternate source. Avoid silently drawing from an isolated first port. Preserve the Council sweep and distinguish a one-time observation from live relay coverage.

**Check** Break the chain between Home and a Sensor hub, then restore it. Compare live, dated, never observed and scout-refreshed sectors. Block a kit shipment and confirm no charge for an unavailable upgrade. Check the receiver cache rebuild, paid report persistence when 2E ships, active hub evidence and no new claim adjacency.

## 1F Open paired gates to automated traffic

**Requires** 0B, 0C

Keep Open Sector construction and the flagship's physical gate envelope. Introduce a typed transport edge with endpoints, kind, ownership, available capacity, travel time, hop fuel and eligibility. Only completed operational pairs qualify. Use the same candidate edges in [WeightedRoutes](../../src/FarClaim.Core/WeightedRoutes.cs), [Logistics](../../src/FarClaim.Core/Logistics.cs), [RoutePreview](../../src/FarClaim.Core/RoutePreview.cs), freight quotes, waypoints, withdrawals, tenders and escort rendezvous. Preserve ordinary lane costs when no gates apply. A gate shortcut invalidates a distance heuristic based solely on ordinary lanes. Use a valid lower bound or Dijkstra.

Identify a gate separately from a parallel lane for bookings and flow history. Revalidate before departure. Finish a committed crossing exactly once if a gate fails mid-hop, then replan from arrival under current access rules. Preserve the load on refusal. Keep radio and territorial topology unchanged. Phase 5 adds tariffs, energy, shared access and conflict.

**Check** Compare a remote pair with unfinished, complete, captured and disabled endpoints on Classic and Seeded charts. Match Atlas prediction, actual fuel and arrival. Test a normal lane between the same endpoints, interrupted escort, full receiving depot and save in transit. An isolated seventh claim remains isolated.

## 1G Make standing matter outside a freight quote

**Requires** 0B, 0C

Extend [FactionStanding](../../src/FarClaim.Core/FactionStanding.cs) and [Commerce](../../src/FarClaim.Core/Commerce.cs) with one shared quote for supplier preference, collateral, tender eligibility and transit negotiations. Keep the existing freight premium and embargo. Combine Council and standing effects in a specified order with a minimum viable bond. Show the previous incident, current terms, next opportunity and a recovery action in the embassy. A poor reputation must leave a feasible neutral trading or relief route when geography permits.

**Check** Compare neutral, favored and embargoed counterparties with identical cargo. Check quote and debit equality at threshold crossings, no stacked negative collateral, war overriding preference and an independent third faction unaffected. Recover standing without needing the blocked contract.

## 1H Give mined Relics a productive use

**Requires** 0B, 0C

Keep `Material.Relics` as tradable cargo and `RelicKind` as a unique collectible. Add an optional lab order consuming a reserved lot of assayed Relic material at a supplied port for one experimental blueprint run. Reuse blueprint reservation, finite cash, paid research, yard consumption and cancellation. Show the forgone Exchange bid versus projected material savings. Correct the [production overlay](../../src/FarClaim.Core/ProductionOverlay.cs) to distinguish actual consumers from collectible powers. Preserve existing artifact passives and Triumph access.

**Check** Fork the same rare lot into sale and research. Verify the sale earns cash only, research consumes material once, cancellation returns only unspent inputs, the yard uses the run once and neither route duplicates an artifact. Check a seed with no early Relic access.

## Exit demonstration

A new pilot reaches a staffed delivery, earns a credential, uses it for a paid job and follows the outcome into the Charter Office. A second run uses ordinary trade without specialists. A completed save demonstrates the gate detour. Require runs T1, T2 and the initial gate case of T3 in [verification](verification.md).

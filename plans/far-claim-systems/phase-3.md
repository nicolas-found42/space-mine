# Phase 3 · Make discoveries and technology persist

[Plan](README.md) · [Phase 2](phase-2.md) · [Phase 4](phase-4.md) · [Verification](verification.md)

Build one derelict encounter all the way through recovery, reverse engineering or sale before expanding the catalog. Leave room for players to hire a specialist or sell the lead and move on.

## 3A Give sites identity, location and exclusive outcomes

**Requires** 2E, 2B

Extend [Exploration](../../src/FarClaim.Core/Exploration.cs) with an anchored site, generation, discoverer, observation rights, interested parties, remaining resources, active project, expiry or depletion condition and final disposition. Keep anomaly ID and legacy resolution state. Generate from sector seed and stable local IDs without perturbing unrelated randomness. Exclude omitted sectors and forbid founding in deadspace. Keep unresolved legacy sites playable and completed ones closed.

Probes and scout visits create leads. Verify range, ship, equipment and presence for work. The Atlas entry shows travel, survey accuracy, ownership, costs, time, risk, mutually exclusive outcomes, expected yield and the consequence of waiting. Recheck before commitment. Use `reported → verified → reserved → worked → exhausted, transferred or abandoned`. Abandoning a partially stripped site returns only its unspent balance. Selling knowledge transfers rights per terms, never a second resource pool.

**Check** Discover the same site from two directions and after restore. Attempt competing choices on the same tick. Exactly one claim on scarce contents survives. A duplicate report, depleted site, ship in transit or invalid chart cannot create another encounter or reward.

## 3B Give each discovery distinct work and consequences

**Requires** 3A, 2C

Connect local investigation in Mining and Flight to remote orders, sponsor work and existing extraction or construction commands. Schedule variants that rely on later capabilities when those capabilities land.

| Site | Choices and existing systems | Observable result to test |
|---|---|---|
| Derelict hulk or capital | Strip through salvage, tow for restoration, extract one design sample or sell exclusive coordinates | Hull, salvage and research draw from the same finite wreck. A buyer sends a real expedition. |
| Volatile vein | Use [Careful or Rush](../../src/FarClaim.Core/DeepSurvey.cs), specialist equipment or sell a concession | Greater output raises a visible blast risk. A failure damages nearby equipment and creates recovery work. |
| Precursor vault | Protect a multistage excavation, share access, study data or stabilize an artifact | A rival can arrive between stages. The final choice changes rights and surviving materials. |
| Signal cache | Decode a trade lead, military preparation, distress call or route survey | An expiring report changes a buyer or scout decision. A false or stale lead cannot promise current facts. |
| Abandoned station | Dismantle for stock, restore, negotiate ownership or refit as a lab | Consumed structure cannot be restored again. Control still requires ordinary relay qualification. |
| Uncharted ice field | Sell a map, hire miners or establish a supply outpost | Delivered ice changes a named refinery's output and the forecast for a frontier relay. |
| Ancient navigation beacon | Survey a safe shortcut, license the chart or reserve it for a future gate | Use a transport-only edge with surveyed access. A beacon cannot grant early megastructure access or territory. |
| Distress signal | Scout, send rescue, recover cargo, escort survivors or evade an ambush | Survivor status, cargo, pirate exposure and sponsor trust reflect what actually returned. |

Use [DeepSurvey](../../src/FarClaim.Core/DeepSurvey.cs), [WreckRecovery](../../src/FarClaim.Core/WreckRecovery.cs), [Boarding](../../src/FarClaim.Core/Boarding.cs) and the existing port and hull limits. A restored station occupies an eligible site. On occupied maps offer local salvage or retrofit instead of silently replacing a port.

**Check** For each row script at least two incompatible choices from the same checkpoint and an interrupted operation. Inspect the actual changed ship, site, resource, right or route. Validate the hazard, hazard warning and recovery under both local and remote simulation.

## 3C Recover crews, captured specialists and damaged hulls

**Requires** 3B, 1C, 2F

At a loss, reconcile existing flagship tow, loaner, withdrawal, boarding and salvage paths first. Give surviving named people one location and status. A beacon names the last observed location and rescue window. Offer a player pickup, contracted rescue, escort, negotiated release, ransom or abandonment. Reinstate rescued officers with their history. A former rival may voluntarily join after release, with origin and relationship consequences. The roster reports vacancies, mentorship interruptions and restored partnerships.

Restoration reserves a tow, engineering crew, parts, alloy and an available slipway. Keep the damaged hull unserviceable until delivered and repaired, then require a crew. A stripped or insured wreck loses corresponding recovery value. Escaping with a functioning flagship cannot also create a wreck. Route losses and insurance claims must distinguish rescue from hull recovery.

**Check** Branch one loss into rescued captain and lost hull, total loss, paid release, intact tow and salvaged components. Compare crew totals, payroll, rescue cost, survivor loyalty, title, cargo, insurance and route records. Never duplicate a hull, named officer, captured crew member or paid construction salvage.

## 3D Stage competing expeditions and disputed rights

**Requires** 3B, 1G

Separate discovery credit, report rights, extraction concessions and sector control. Let [Rivals](../../src/FarClaim.Core/Rivals.cs) evaluate publicly known or purchased leads against cash, available specialist ship, kit, travel, security and opportunity cost. Extend [FrontierFounding](../../src/FarClaim.Core/FrontierFounding.cs) patterns for reserving, deploying and returning real assets. Surface warnings only at the player's intelligence tier.

Offer joint excavation, exclusive purchase, arbitration, a time-limited concession, withdrawal or a declared contest. Respect peaceful settings and existing warrants. Tie simultaneous claims to committed work and stable IDs. Honor contracts after survey resale. A restored rival vessel joins that faction's actual fleet. Disputed technology or selling coordinates to an enemy affects standing when witnessed.

**Check** Fork a sale to a capable buyer, an unaffordable bid and an intercepted expedition. Require real travel, correct refunds and one owner. Verify treaty arbitration prevents hostility, a second claimant can win after abandonment and an unobserved rival plan stays hidden.

## 3E Develop technology from experience and recovered evidence

**Requires** 3C, 1H, 2D

Introduce a lab as a staffed port service with a queue, operating inputs, paid researchers, physical evidence, Operational Data budget, time, rights and interruptible progress. Use the existing blueprint original, copy, run, material efficiency and time efficiency model. Preserve research, doctrine and cash alternatives. Expose research versus selling the sample or installing the part in Workshop.

| Verified evidence | Candidate development | Acceptance measurement |
|---|---|---|
| Repeated fracture and core recovery | Advanced cutter or drill | Same rock and fit, changed recovery or cut time with heat cost |
| Wrecks, captured weapons or armor | Reverse-engineered defense or gun | Same engagement, changed absorption or projectile outcome |
| Long-distance consignments | Efficient drives | Same laden route, fewer fuel stops or lower measured usage |
| Surviving storm exposure after 5B | Radiation and thermal protection | Same exposure, less downtime with mass or power cost |
| Restored artifacts | Experimental sensors or power equipment | Measurable coverage or energy difference |
| High refinery utilization | Efficient batches | Changed material or work requirement reflected in actual output |
| Recovery of worn components | Repair and maintenance techniques | Less actual waste or service time |
| Coordinated wing and fleet operations | Command and coordination systems | Faster rendezvous or fewer missed protection windows |

Store consumed sample identity and provenance. Dismantling a captured part removes that part from fit or spares. No double salvage. Stolen technology can trigger a disclosed grievance. Issue a prototype run, test it in an isolated trial and require normal yard funding for deployment. Enforce fit, slot, clearance, power, crew and blueprint-run limits. Introduce module recipes independently of mod IDs.

**Check** Save during research, lose the lab and relocate unconsumed inputs. Attempt a duplicate sample, canceled run, imported design with missing rights and a rebuild after license expiry. Compare trial and field effects. Preserve ordinary research when no site is reachable.

## 3F Restore and place collectible artifacts

**Requires** 3E

Offer a reversible upgrade from the existing carried collectible. Spend assayed commodities, recovered components and lab work to enable installation. Preserve carried behavior for legacy collections until the player elects to relocate. Give each artifact one physical host or in-transit custodian. Show which passive or activated effect will cease, transfer cost, capture risk and cooldown before removal. An installed effect replaces the equivalent carried effect. Moving an artifact never refreshes its shared cooldown.

| Family | Flagship, industrial, territorial or lab outcome |
|---|---|
| Flux Condenser | Heat control, efficient reactor or fuel processing, relay capacitor endurance |
| Pre-Collapse Beacon | Long-range communications, intelligence, navigation or future gate research |
| Aegis Matrix | Ship shields, station defense or emergency protection |
| Deep Core Lens | Geological mapping, precision cutters or deep extraction |

A lab host unlocks a family research path while sacrificing the operational effect. A lost host creates a recoverable claim under the same custody rules. An artifact charge cannot fabricate a delivery receipt or count as physical recharge proof without the existing qualifying event.

**Check** Move a single artifact between ship, facility, relay and lab. Confirm precisely one active effect, persistent cooldown, predictable attribute changes, no duplicate after capture, and that ordinary mined Relics alone never activate Triumph.

## 3G Differentiate faction technology and acquisition

**Requires** 3D, 3E

Proposed emphases are Meridian hauling and fabrication, Cinder weapons and armor, Vesper surveys and navigation. Use existing faction profiles, research and fittings. Give each a trade-off and a viable domestic substitute. Offer legal purchases, production licenses, diplomatic access, captured vessels, salvage, reverse engineering, expedition awards and joint research. Define scope by module, hull, run count, end date, resale and permitted recipients. Save accepted terms. A design file carries a specification, never an entitlement or physical part.

**Check** Produce the same proposed hull through a license and a recovered sample. Compare real costs, lead time, usable equipment and reputation. Revoke rights mid-order, honor already funded terms and refuse new unauthorized batches. Repeat with absent factions and a valid data mod.

## Exit demonstration

Run T6 and T7. A discovery changes a regional supply forecast, a career and the available designs. A sold lead produces an observable rival consequence. A specialist-free player can still sell information or hire recovery help.

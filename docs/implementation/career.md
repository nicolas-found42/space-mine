# Career progression and corridor pressure

- [01, 09, 18, 30, 33, 38] The Charter Office exposes the Wake fitting and funded spot-freight offers using the existing live terms and quoted settlement command. The cash and Hub-license options still settle through the charter reward system. Early file and automatic award commands remain valid for saved replays.
- [09, 18, 30, 33, 38] Logistics, Trade Alliance and Frontier Defense reuse the seven-claim physical corridor and its actual freight/recharge proof. They add distinct live qualifications and change the required hold time. The ordinary Seven-Claim Charter retains its route and timing. A pledge can name two live relay ports within the largest component and provides the Atlas with the connected relay path. A final charter automatically earned from ratification has no contradictory intermediate prerequisite.
- [18, 30, 33, 38] Meridian customs transfers real treasury credits on loaded jumps and fleet crossings of a named lane. A local screen or treaty quota waives it. Cinder and ratification jams feed the claim and proof assessments independently of combat. Escalating Cinder pressure can spawn a spreading Rogue Swarm. The ratification challenge accelerates relay discharge during a hold.
- [09, 33] A physically completed Assay Tender or Packet Carrier posting can earn its matching charter after the service term. An empty posting grants no credit.
- [06] The Flagship Council offers its first license after a complex build or upgrade. Survey Authority grants charted anomaly sweeps. Bonded Freight halves real refundable collateral at neutral ports. New work in the first specialization opens the other license.
- [06, 33] Ratification records the route, proof, deliveries and losses at victory for the office completion summary. The same record freezes observed first salvage, first automated delivery, the last resolved corridor bottleneck, and the largest hull lost when those events occurred. Save validation checks the new record and existing charter-reward and corridor-crisis state.
- [17] Historical moderated playtests are external acceptance evidence. The current work includes deterministic scenario coverage for career state and pressure. A fresh independent blind campaign requires a participant, neutral build and session chronology.

Implementation evidence lives in `RatificationPaths.cs`, `Charters.cs`, `WakeAwards.cs`, `CorridorEvidence.cs`, `CorridorCrises.cs`, `EndgameCrisis.cs`, `CharterOffice.cs`, and the movement and relay simulation entry points. The central 99-scenario run passed the career and regional-posting cases. Career coverage exercised the customs transfer, pre-ratification crisis escalation, stress-window jam and screening, Trade Alliance with custom proof endpoints, and Council collateral. The visual probe separately exercised pledge selection and replacement. Independent human blind acceptance remains open.


## Opening and advanced work

- [01, 06, 09, 18, 33] Opening navigation prioritizes the sale once cargo is ready. It distinguishes insufficient cargo, approach, unpacking, and sale. If an exchange lacks a funded bid for the hold, the cockpit names a reachable buyer and its first hop and offers a control to plot the route. The HUD quotes the award's current base value.
- [06] A crew's first booked hauling leg records source, destination, tonnage, fuel hops, blocked departure seconds, and trade margin before wages. The Transit desk shows the retained receipt and opens fleet orders for follow-up. Timing starts at booking and covers the outbound cargo leg.
- [09, 18, 33] Existing awards also recognize real Relic Triumph activation, tonnage actually received from a two-ship hauling squadron, real feedstock transferred into Core Depots, Security Doctrine rank II, and a specialist support effect applied in an engagement. Existing requirements remain available. A bare template, a scheduled transfer, or an idle support role earns no shortcut.
- [33] Losing a jammed relay while a Cinder crisis is active and reopening the checkpoint retargets to the same surviving relay as uninterrupted play. Screening the new target preserves independent combat at the old target.

The isolated Release build completed with zero warnings or errors. All 101 scenarios passed, including the expanded career fixture. The opening-to-ratification route matrix and the standalone visual checks are tracked separately in the central implementation report.


## Shipyard work and supply [06]

- Station Shipyard takes frame completion, gantry pace, and worker status from the same live yard assessment. An unfunded frame is only a plan. A funded frame advances at the shipyard's existing work rate, slows when upkeep is short, and stops advancing when siege, damage, or access blocks work. The presentation tracks condition changes on the observed project and honors reduced motion and low flash settings.
- Atlas Claims identifies the current Freehold hull, shows work done and the active blocker, and opens existing supply controls when parts are needed. The exact missing material and quantity prefill the market limit ticket where available. A yard without its own exchange opens its incoming relief desk. These actions review supply without placing an order.
- The career scenario checks exact missing stock, funding from physically transferred Alloy, frame progress, a frozen siege checkpoint that survives save and restore, and normal pace after replenishing the actual upkeep bill. It exercises the shared read model used by both decks. The isolated Release build had zero warnings or errors and all 101 scenarios passed. The existing background desktop capture completed and showed the awaiting-materials, funded, and launched station views.

Implementation uses `YardWorkStatus.cs`, `YardWorkView.cs`, `StationsView.cs`, and `AtlasView.cs`. The prior gameplay rates and yard data schema are unchanged.

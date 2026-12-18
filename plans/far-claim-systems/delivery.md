# Delivery order and dependencies

[Plan](README.md) · [Integration runs](verification.md)

Each row is a reviewable outcome. Split large rows by scenario or vertical feature. Each change includes Core behavior, player controls, persistence, tests and its own evidence. Direct dependencies appear below. Each phase also inherits all earlier exit checks. Scope estimates are relative and do not assume staffing or dates.

| Work item | Requires | Directly enables | Integration runs |
|---|---|---|---|
| [0A · Freeze the baseline and define observation points](foundation.md#0a-freeze-the-baseline-and-define-observation-points) | none | 0B, 0C | T1, T4, T12 |
| [0B · Make settled outcomes available to other systems](foundation.md#0b-make-settled-outcomes-available-to-other-systems) | 0A | 1A, 1E, 1F, 1G, 1H | T1, T4, T5 |
| [0C · Protect saves and make each consequence explainable](foundation.md#0c-protect-saves-and-make-each-consequence-explainable) | 0A | 1A, 1E, 1F, 1G, 1H | T1–T12 |
| [1A · Make every charter reward usable](phase-1.md#1a-make-every-charter-reward-usable) | 0B, 0C | 1B | T1 |
| [1B · Give officers and crews working histories](phase-1.md#1b-give-officers-and-crews-working-histories) | 1A | 1C | T1, T5, T6 |
| [1C · Connect qualifications to paid opportunities](phase-1.md#1c-connect-qualifications-to-paid-opportunities) | 1B | 1D, 3C | T1, T5 |
| [1D · Reward outcomes and establish a company record](phase-1.md#1d-reward-outcomes-and-establish-a-company-record) | 1C | 2A | T1, T12 |
| [1E · Make Sensor hubs useful for decisions](phase-1.md#1e-make-sensor-hubs-useful-for-decisions) | 0B, 0C | 2C, 2E | T2 |
| [1F · Open paired gates to automated traffic](phase-1.md#1f-open-paired-gates-to-automated-traffic) | 0B, 0C | 5D | T3 |
| [1G · Make standing matter outside a freight quote](phase-1.md#1g-make-standing-matter-outside-a-freight-quote) | 0B, 0C | 2A, 3D | T2, T9 |
| [1H · Give mined Relics a productive use](phase-1.md#1h-give-mined-relics-a-productive-use) | 0B, 0C | 3E | T2, T7 |
| [2A · Detect needs and fund a single obligation](phase-2.md#2a-detect-needs-and-fund-a-single-obligation) | 1D, 1G | 2B, 2C, 2D, 2E, 2F | T4, T5 |
| [2B · Convert branch recognition into opportunities](phase-2.md#2b-convert-branch-recognition-into-opportunities) | 2A | 2D, 3A | T4, T5, T9 |
| [2C · Turn executive authority into physical action](phase-2.md#2c-turn-executive-authority-into-physical-action) | 2A, 1E | 3B, 4E, 5C | T4, T10 |
| [2D · Offer repeat supply and purchasing agreements](phase-2.md#2d-offer-repeat-supply-and-purchasing-agreements) | 2A, 2B | 2F, 3E, 4A, 4C | T4, T5, T9 |
| [2E · Trade timely observations](phase-2.md#2e-trade-timely-observations) | 2A, 1E | 3A | T2, T6 |
| [2F · Use route history for risk and insurance](phase-2.md#2f-use-route-history-for-risk-and-insurance) | 2A, 2D | 3C, 4B | T5, T6 |
| [3A · Give sites identity, location and exclusive outcomes](phase-3.md#3a-give-sites-identity-location-and-exclusive-outcomes) | 2E, 2B | 3B | T6 |
| [3B · Give each discovery distinct work and consequences](phase-3.md#3b-give-each-discovery-distinct-work-and-consequences) | 3A, 2C | 3C, 3D, 5E | T6, T11 |
| [3C · Recover crews, captured specialists and damaged hulls](phase-3.md#3c-recover-crews-captured-specialists-and-damaged-hulls) | 3B, 1C, 2F | 3E, 4A, 5C | T6, T10 |
| [3D · Stage competing expeditions and disputed rights](phase-3.md#3d-stage-competing-expeditions-and-disputed-rights) | 3B, 1G | 3G, 4B | T6, T9 |
| [3E · Develop technology from experience and recovered evidence](phase-3.md#3e-develop-technology-from-experience-and-recovered-evidence) | 3C, 1H, 2D | 3F, 3G, 4E | T7, T10 |
| [3F · Restore and place collectible artifacts](phase-3.md#3f-restore-and-place-collectible-artifacts) | 3E | 5F | T7, T11 |
| [3G · Differentiate faction technology and acquisition](phase-3.md#3g-differentiate-faction-technology-and-acquisition) | 3D, 3E | 4C, 4D | T7, T9 |
| [4A · Model local development and skilled labor](phase-4.md#4a-model-local-development-and-skilled-labor) | 2D, 3C | 4B, 4E, 5C | T8, T10 |
| [4B · Measure dependence and make rivals react](phase-4.md#4b-measure-dependence-and-make-rivals-react) | 4A, 2F, 3D | 4C | T8, T9 |
| [4C · Negotiate treaties and economic pressure](phase-4.md#4c-negotiate-treaties-and-economic-pressure) | 4B, 3G, 2D | 4D, 4F | T9, T10 |
| [4D · Build foreign commissions and joint infrastructure](phase-4.md#4d-build-foreign-commissions-and-joint-infrastructure) | 4C, 3G | 4F, 5D, 5F | T9, T11 |
| [4E · Give industrial expansion visible costs and recovery paths](phase-4.md#4e-give-industrial-expansion-visible-costs-and-recovery-paths) | 4A, 3E, 2C | 4F, 5A, 5E | T8, T10 |
| [4F · Make company identity visible and sustainable](phase-4.md#4f-make-company-identity-visible-and-sustainable) | 4C, 4D, 4E | 5A | T9, T12 |
| [5A · Coordinate incidents and strategic responses](phase-5.md#5a-coordinate-incidents-and-strategic-responses) | 4E, 4F | 5B, 5C, 5D, 5E, 5F | T10, T12 |
| [5B · Differentiate eight emergencies](phase-5.md#5b-differentiate-eight-emergencies) | 5A | 5G | T10 |
| [5C · Move people and reconstruct settlements](phase-5.md#5c-move-people-and-reconstruct-settlements) | 5A, 3C, 4A, 2C | 5G | T10 |
| [5D · Operate gates as strategic infrastructure](phase-5.md#5d-operate-gates-as-strategic-infrastructure) | 1F, 4D, 5A | 5G | T3, T11 |
| [5E · Tie Deep Core Strippers to geology](phase-5.md#5e-tie-deep-core-strippers-to-geology) | 3B, 4E, 5A | 5G | T11 |
| [5F · Make Grand Drydocks regional employers](phase-5.md#5f-make-grand-drydocks-regional-employers) | 4D, 3F, 5A | 5G | T11 |
| [5G · Continue politics and industry after ratification](phase-5.md#5g-continue-politics-and-industry-after-ratification) | 5B, 5C, 5D, 5E, 5F | Release review | T11, T12 |

## Parallel work and handoffs

- **First phase.** 0B and 0C can start together once 0A is recorded. Land 1A before changing officer progression. The 1A → 1B → 1C → 1D chain establishes company evidence. Sensor range, gate routing, faction terms and Relic consumption can progress independently once their save and observation contracts are stable.
- **Second phase.** Demonstrate one complete funded shortage in 2A. Build the sponsor and agreement chain 2B → 2D → 2F alongside physical directives and information sales. Reconcile the competing-reservation case before adding new sponsors.
- **Third phase.** 3A → 3B supplies the site lifecycle. Crews and rival expeditions can follow independently. Join recovery and research before adding artifact hosts. Resolve both title and evidence before faction licensing.
- **Fourth phase.** After 4A, split political dependency from industrial disruptions. Join them in 4F once licensing and commissions work. Do not base diplomatic pressure on unfulfilled order volume.
- **Fifth phase.** 5A establishes the incident contract. Build separate crisis, evacuation, gate, extraction and drydock changes. Enable the refugee scenario when evacuation is ready. 5G is the final integration point.

## Activation timing

Avoid circular dependencies by separating early behavior from later consumers. Do not show a selectable action whose settlement is still missing.

| Early behavior | Later activation and required retest |
|---|---|
| 1B tracks paid work and assignments | 3C adds rescues, recruitment and losses. 4A adds civilian effects. Repeat T1, T6 and T8. |
| 1C exposes paid specialist freight | 3B–3E add archaeology, engineering and wrecks. 4C adds foreign protection. Repeat T5–T7 and T9. |
| 1D records service, 2B offers funded work | 3D adds concessions. 4C and 4D enable arbitration, joint ownership and licensed commissions. 5C adds evacuation work. |
| 1E and 2E track market, geological and security intelligence | Signals in 3B, labor and production in 4A, diplomatic intent in 4B and storm forecasts in 5B add report types. Repeat T2 after each. |
| 1F supports owned gates | 4D records access agreements. 5D adds energy, tolls, foreign routing and disruption. Repeat T3 and T11. |
| 1H funds a limited experiment | 3E–3G add licensed prototypes and artifact families. 5B supplies actual storm experience. Repeat T7 and T10. |
| 2C mobilizes relief, 4A defines capacity | 5C moves passengers and restores work. Enable the Evacuate benefit and refugee incident together. Repeat T4 and T10. |
| 3B and 3C allow safe station and wreck recovery | 3E enables laboratory conversion. 5F adds ancient capital restoration at scale. Repeat T6, T7 and T11. |

## Rollout and recovery

1. Start each new rule in a reproducible fixture. For economic changes compare proposed quotes against live results without applying both. Keep one authoritative settlement path. Separate proposed tuning values from existing catalog values.
2. Enable a complete interaction in a scratch campaign. Test a declining player, hostile counterpart, depleted market, missing specialist, debt, lost port and restored save. Keep prior content usable during migration.
3. At a phase boundary archive the build, fixture pack, schema version, results and unmodified original save generations. Upgrade a copy. Record all open dependencies and supported departures from the suggested defaults.
4. If a defect appears, disable new offers or construction of the affected kind. Honor, explicitly unwind or compensate live commitments by their stored terms. Never delete reservations, passengers, ownership or spent stock to make a save load. Reproduce and repair with a forward migration where necessary.
5. A rollback to an earlier executable uses an untouched compatible generation and may lose newer progress. Explain that limit. Do not overwrite newer slots with an older reader. Retest every downstream row and all affected integration runs after a fix.

## When a phase can close

The named integration cases accumulate variants. Check the behaviors delivered so far and mark a later variant pending under its owning phase. Never report a later feature as tested from an earlier fixture.

| Phase | Run now | Remaining activation |
|---|---|---|
| 1 | T1, T2 coverage and material choices, T3 owned gates | T2 report sale follows in Phase 2. Gate economics follow in Phase 5. |
| 2 | Repeat prior runs, finish T2, add T4 and T5 | Use existing hull debris for salvage. Revisit named survivors and contested title in Phase 3. |
| 3 | Repeat prior runs, add T6 and T7 | Revisit foreign restrictions in Phase 4, storm research and large-scale restoration in Phase 5. |
| 4 | Repeat prior runs, add T8 and T9 | Use ordinary shared port projects first. Add operating gates and displaced populations in Phase 5. |
| 5 | Repeat T1–T9 with every deferred variant and add T10–T12 | Require the extended victory and role coverage, long soak, fresh playtest evidence and final disposition of all findings. |

For 5B and 5C, ship evacuation capacity before enabling the refugee template. The other seven incidents can be developed alongside transport. For 3B the derelict can first be sold or stripped. Expose restoration only when 3C has custody and rescue, and study only when 3E can consume a sample. Use the same rule for 1C specialist job types and 2B opportunity templates. An inactive variant remains listed for its eventual retest.

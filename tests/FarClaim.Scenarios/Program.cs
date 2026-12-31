using FarClaim.Core;
using FarClaim.Scenarios;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var runnerStartedAt = DateTimeOffset.UtcNow;
var runnerWatch = Stopwatch.StartNew();

var scenarios = new Scenario[]
{
    new("rival-yards", "funded rival orders follow the house focus", FleetArchitectureScenarios.RivalYards, new[] { "expedition" }, "in-memory"),
    new("generated-houses", "seeded focus, flags and rival fleet purchases", FleetArchitectureScenarios.Houses, new[] { "expedition" }, "in-memory"),
    new("cutter-interlocks", "full hold, linked lock and first-contact haul", FractureScenarios.CutterInterlocks, new[] { "mining" }, "in-memory"),
    new("linked-banks", "linked combat and extraction banks, storage and dorsal kit", FleetArchitectureScenarios.Banks, new[] { "combat-simulation" }, "in-memory"),
    new("specialist-launch", "specialist hull construction, stock equipment and career tiers", SpecialistLaunch, new[] { "fleet-command" }, "in-memory"),
    new("frontier-ports", "frontier ports and first-jump exclusion", GalaxyScenarios.FrontierPorts, new[] { "expedition" }, "in-memory"),
    new("specialist-targets", "specialist targets in local combat", CombatSimulationScenarios.SpecialistTargets, new[] { "combat-simulation" }, "in-memory"),
    new("generated-galaxy", "generated galaxy geography, opening routes and persisted gates", GalaxyScenarios.Charts, new[] { "expedition" }, "in-memory"),
    new("generated-galaxy-migration", "generated galaxy migration of reduced v12 maps", GalaxyScenarios.Migration, new[] { "expedition" }, "in-memory"),
    new("generated-galaxy-history", "generated galaxy relief history stays saveable", GalaxyScenarios.ReliefHistory, new[] { "expedition" }, "in-memory"),
    new("generated-galaxy-targets", "generated galaxy tactical lock invalidation", GalaxyScenarios.Targets, new[] { "expedition" }, "in-memory"),
    new("seeded-charts-deadspace-route-connectivity-and-ironman", "seeded charts, deadspace, route connectivity and Ironman", ExpeditionScenarios.Charts, new[] { "expedition" }, "in-memory", Weight: 8),
    new("navigation-fixes-drift-intercepts-tactical-pause-relic-passives-and-save-rejection", "navigation fixes, drift intercepts, tactical pause, relic passives and save rejection", ExpeditionScenarios.Instruments, new[] { "expedition" }, "in-memory"),
    new("fleet-governance-roles-tactical-pause-and-reinforcement", "fleet governance, roles, tactical pause and reinforcement", FleetCommandScenarios.Run, new[] { "fleet-command" }, "in-memory", Weight: 2),
    new("foundation-observation-is-side-effect-free-settled-facts-persist-once-and-save-v12-migrates", "foundation: observation is side-effect free, settled facts persist once and save v12 migrates", FoundationScenarios.ObservationFactsAndSaveV12, new[] { "foundation" }, "in-memory"),
    new("charter-rewards-compatible-roles-actual-refinery-output-hub-choice-and-legacy-reassignment", "charter rewards: compatible roles, actual refinery output, hub choice and legacy reassignment", FoundationScenarios.CharterRewardUsability, new[] { "foundation" }, "in-memory"),
    new("officer-careers-real-work-recovery-mentoring-loss-and-conflicting-posts", "officer careers: real work, recovery, mentoring, loss and conflicting posts", CareerSystemsScenarios.OfficerWorkingHistories, new[] { "career-systems" }, "in-memory"),
    new("qualifications-premium-freight-credentials-and-specialized-postings", "qualifications: premium freight, credentials and specialized postings", CareerSystemsScenarios.QualificationsAndPremiumWork, new[] { "career-systems" }, "in-memory"),
    new("charter-evidence-verified-outcomes-and-persistent-company-record", "charter evidence: verified outcomes and persistent company record", CareerSystemsScenarios.CharterEvidenceAndCompanyRecord, new[] { "career-systems" }, "in-memory"),
    new("sensor-hubs-coverage-focus-scouts-and-kit-sources", "sensor hubs: coverage, focus, scouts and kit sources", PhaseOneSystemsScenarios.SensorHubsUseful, new[] { "phase-one-systems" }, "in-memory"),
    new("paired-gates-automated-traffic-preview-and-interrupted-crossing", "paired gates: automated traffic, preview and interrupted crossing", PhaseOneSystemsScenarios.PairedGatesTraffic, new[] { "phase-one-systems" }, "in-memory"),
    new("standing-shared-quotes-bonds-embargo-recovery-and-transit-terms", "standing: shared quotes, bonds, embargo recovery and transit terms", PhaseOneSystemsScenarios.StandingOutsideFreight, new[] { "phase-one-systems" }, "in-memory"),
    new("relics-experimental-blueprint-runs-sale-fork-and-yard-consumption", "relics: experimental blueprint runs, sale fork and yard consumption", PhaseOneSystemsScenarios.RelicsProductiveUse, new[] { "phase-one-systems" }, "in-memory"),
    new("phase-2-supply-opportunities-branch-privileges-agreements-reports-insurance", "phase 2: supply opportunities, branch privileges, agreements, reports, insurance", PhaseTwoAndThreeScenarios.AgreementsReportsAndInsurance, new[] { "phase-two-and-three" }, "in-memory", Weight: 2),
    new("phase-2-single-funded-obligation-and-branch-privileges", "phase 2: single funded obligation and branch privileges", PhaseTwoAndThreeScenarios.OpportunitiesAndPrivileges, new[] { "phase-two-and-three" }, "in-memory"),
    new("phase-3-discovery-sites-technology-artifacts-and-officer-rescue", "phase 3: discovery sites, technology, artifacts and officer rescue", PhaseTwoAndThreeScenarios.SitesTechnologyArtifactsAndRescue, new[] { "phase-two-and-three" }, "in-memory"),
    new("phase-4-5-settlements-dependence-treaties-commissions-delegation-and-ambitions", "phase 4-5: settlements, dependence, treaties, commissions, delegation and ambitions", InstitutionsScenarios.SettlementsDependenceTreatiesAndCommissions, new[] { "institutions" }, "in-memory"),
    new("flight-outcome-signals", "flight outcome signals", PresentationScenarios.Run, new[] { "presentation" }, "in-memory"),
    new("economy-ledger-upkeep-and-bonded-freight", "economy ledger, upkeep and bonded freight", EconomyDepthScenarios.Run, new[] { "economy-depth" }, "in-memory", Weight: 4),
    new("alternate-ratification-corridor-pressure-and-frontier-crisis", "alternate ratification, corridor pressure and frontier crisis", CareerProgressionScenarios.Run, new[] { "career-progression" }, "in-memory", Weight: 2),
    new("logistics-hegemony-and-frontier-defense-hold-proof-filing-and-save", "logistics hegemony and frontier defense hold, proof, filing and save", CareerProgressionScenarios.AlternateVictoryPaths, new[] { "career-progression" }, "in-memory"),
    new("industrial-flight-and-physical-drill-collection", "industrial flight and physical drill collection", MiningOperationsScenarios.Run, new[] { "mining-operations" }, "in-memory"),
    new("frontier-projects-escalation-and-piracy", "frontier projects, escalation and piracy", DiplomacyScenarios.Run, new[] { "diplomacy" }, "in-memory", Weight: 2),
    new("data-mods-validate-modules-hulls-prices-and-protect-incompatible-saves", "data mods validate modules, hulls, prices and protect incompatible saves", DataModScenarios.Run, new[] { "data-mod", "exclusive" }, "temp-dir", true),
    new("workshop-layout-doctrine-and-blueprint-construction", "workshop layout, doctrine and blueprint construction", WorkshopExpansionScenarios.Run, new[] { "workshop-expansion" }, "in-memory"),
    new("specialist-equipment-yard-pricing-trials-saves-and-refunds", "specialist equipment, yard pricing, trials, saves and refunds", FractureScenarios.Specialists, new[] { "fracture" }, "in-memory"),
    new("independent-fork-contacts-and-centered-precision", "independent fork contacts and centered precision", FractureScenarios.Fork, new[] { "fracture" }, "in-memory"),
    new("trace-recovery-cargo-retrieval-cover-and-conservation", "trace recovery, cargo retrieval, cover and conservation", FractureScenarios.Recovery, new[] { "fracture" }, "in-memory"),
    new("prism-separation-interception-and-mid-flight-replay", "prism separation, interception and mid-flight replay", FractureScenarios.Prism, new[] { "fracture" }, "in-memory"),
    new("stasis-on-spinning-rock-loose-cargo-and-traffic", "stasis on spinning rock, loose cargo and traffic", FractureScenarios.Stasis, new[] { "fracture" }, "in-memory"),
    new("shield-recovery-depends-on-actual-loss-and-available-capacity", "shield recovery depends on actual loss and available capacity", FractureScenarios.Leech, new[] { "fracture" }, "in-memory"),
    new("irregular-outlines-and-continuous-ice-plumes-across-reloads", "irregular outlines and continuous ice plumes across reloads", FractureScenarios.Shapes, new[] { "fracture" }, "in-memory"),
    new("resonant-split-hull-clearance-and-an-independent-cut-on-every-remnant", "resonant split, hull clearance and an independent cut on every remnant", FractureScenarios.FlyThrough, new[] { "fracture" }, "in-memory", Weight: 2),
    new("local-stress-physical-chips-and-persistent-cut-surfaces", "local stress, physical chips and persistent cut surfaces", FractureScenarios.Faces, new[] { "fracture" }, "in-memory"),
    new("opposite-strikes-change-the-crater-and-reverse-the-spin", "opposite strikes change the crater and reverse the spin", FractureScenarios.MomentArm, new[] { "fracture" }, "in-memory"),
    new("bore-channel-connected-islands-and-conserved-material", "bore channel, connected islands and conserved material", FractureScenarios.Split, new[] { "fracture" }, "in-memory"),
    new("rock-impacts-with-ships-and-neighbouring-bodies", "rock impacts with ships and neighbouring bodies", FractureScenarios.Contacts, new[] { "fracture" }, "in-memory"),
    new("swept-impacts-moving-cargo-and-equipment-profiles", "swept impacts, moving cargo and equipment profiles", FractureScenarios.Cover, new[] { "fracture" }, "in-memory"),
    new("cutter-footprints-and-tractor-clearance-through-mined-channels", "cutter footprints and tractor clearance through mined channels", FractureScenarios.Tools, new[] { "fracture" }, "in-memory"),
    new("persistent-core-anchor-and-second-face-shear", "persistent core anchor and second-face shear", FractureScenarios.Anchor, new[] { "fracture" }, "in-memory"),
    new("mining-pressure-cargo-and-traffic-occlusion", "mining pressure, cargo and traffic occlusion", FractureScenarios.Interception, new[] { "fracture" }, "in-memory"),
    new("full-belt-impact-conservation-across-repeated-reloads", "full belt impact conservation across repeated reloads", FractureScenarios.Stress, new[] { "fracture" }, "in-memory"),
    new("first-ore-through-automated-delivery", "first ore through automated delivery", Opening, new[] { "program" }, "in-memory"),
    new("seeded-lanes-through-first-automated-delivery", "seeded lanes through first automated delivery", SeededOpening, new[] { "program" }, "in-memory", Weight: 2),
    new("opening-award-funds-distinct-legal-sorties-and-settles-once", "opening award funds distinct legal sorties and settles once", WakeAwardRoutes, new[] { "program" }, "in-memory"),
    new("earned-charters-use-uncommitted-home-funds-after-civilian-exhaustion", "earned charters use uncommitted Home funds after civilian exhaustion", CharterFundingRecovery, new[] { "program" }, "in-memory"),
    new("mining-facilities-respect-depot-reservations", "mining facilities respect depot reservations", MiningScenarios.DepotRoom, new[] { "mining" }, "in-memory"),
    new("pulse-anchors-thermal-loss-strip-residue-and-conserved-trace", "pulse anchors, thermal loss, strip residue and conserved trace", MiningScenarios.Core, new[] { "mining" }, "in-memory"),
    new("lunar-deadlines-fallback-recovery-physical-clusters-and-crew-targeting", "lunar deadlines, fallback recovery, physical clusters and crew targeting", MiningScenarios.Lifts, new[] { "mining" }, "in-memory"),
    new("finite-deep-deposits-refuge-energy-bin-pressure-and-loss-of-control", "finite deep deposits, refuge, energy, bin pressure and loss of control", MiningScenarios.Taps, new[] { "mining" }, "in-memory"),
    new("sealed-pallet-custody-full-hold-crew-assistance-and-fuel-reclaim", "sealed pallet custody, full hold, crew assistance and fuel reclaim", MiningScenarios.Press, new[] { "mining" }, "in-memory"),
    new("moving-vapor-scoop-shares-ice-with-the-surface-and-respects-intake", "moving vapor scoop shares ice with the surface and respects intake", MiningScenarios.Vapor, new[] { "mining" }, "in-memory"),
    new("remote-cutters-recheck-the-marked-rock-before-taking-cargo", "remote cutters recheck the marked rock before taking cargo", MiningScenarios.Drone, new[] { "mining" }, "in-memory"),
    new("draft-trials-expose-cutting-losses-without-spending-campaign-reserves", "draft trials expose cutting losses without spending campaign reserves", MiningScenarios.Bench, new[] { "mining" }, "in-memory"),
    new("new-campaign-from-surveyed-face-to-financed-lunar-cluster-through-serialized-inputs", "new campaign from surveyed face to financed lunar cluster through serialized inputs", MiningScenarios.MiningRoute, new[] { "mining" }, "temp-dir", Weight: 2),
    new("precision-assay-and-mass-balance", "precision assay and mass balance", Assay, new[] { "program" }, "in-memory"),
    new("shield-burst-travel-spool-thermal-locks-and-retro-burn", "shield burst, travel spool, thermal locks and retro burn", FlightScenarios.Drive, new[] { "flight" }, "in-memory"),
    new("drift-dash-and-heat-vent", "drift, dash and heat vent", FlightScenarios.Verbs, new[] { "flight" }, "in-memory"),
    new("relative-guidance-orbit-reversal-skimming-and-manual-takeover", "relative guidance, orbit reversal, skimming and manual takeover", FlightScenarios.Guidance, new[] { "flight" }, "in-memory"),
    new("closing-paths-braking-markers-and-clear-passes", "closing paths, braking markers and clear passes", FlightScenarios.Instruments, new[] { "flight" }, "in-memory"),
    new("curved-slipstreams-quiet-edges-and-recurring-thermal-fronts", "curved slipstreams, quiet edges and recurring thermal fronts", FlightScenarios.Current, new[] { "flight" }, "in-memory"),
    new("wing-formations-fuel-refusal-and-reserved-convoy-arrivals", "wing formations, fuel refusal and reserved convoy arrivals", FlightScenarios.Convoy, new[] { "flight" }, "in-memory"),
    new("berth-approach-around-an-intervening-asteroid", "berth approach around an intervening asteroid", FlightScenarios.Divert, new[] { "flight" }, "in-memory"),
    new("optional-waypoints-and-dynamic-lane-closures", "optional waypoints and dynamic lane closures", FlightScenarios.Itinerary, new[] { "flight" }, "in-memory"),
    new("body-jets-shared-thrust-and-selectable-drift", "body jets, shared thrust and selectable drift", FlightScenarios.Jets, new[] { "flight" }, "in-memory"),
    new("handling-trade-offs-and-denial-preserve-state", "handling trade-offs and denial preserve state", Handling, new[] { "program" }, "in-memory"),
    new("braking-and-thermal-thrust-match-the-helm-profile", "braking and thermal thrust match the helm profile", FlightProfile, new[] { "program" }, "in-memory"),
    new("market-spread-and-warehouse-separation", "market spread and warehouse separation", ExchangeRules, new[] { "program" }, "in-memory"),
    new("depot-forecasts-and-buyer-capacity-follow-physical-bookings", "depot forecasts and buyer capacity follow physical bookings", SupplyAndBuyer, new[] { "program" }, "in-memory"),
    new("reservation-cancellation-and-deterministic-recovery", "reservation cancellation and deterministic recovery", Reservation, new[] { "program" }, "in-memory"),
    new("freight-contracts-settle-physical-cargo-and-both-escrows-once", "freight contracts settle physical cargo and both escrows once", FreightCommitments, new[] { "program" }, "in-memory"),
    new("patrol-endpoints-and-manual-fuel-rescue", "patrol endpoints and manual fuel rescue", WatchAndFuel, new[] { "program" }, "in-memory"),
    new("named-wards-share-a-bounded-hit-with-exactly-one-ready-escort", "named wards share a bounded hit with exactly one ready escort", NamedWard, new[] { "program" }, "in-memory"),
    new("plotted-standing-orders-share-lane-rules-and-preserve-committed-transit", "plotted standing orders share lane rules and preserve committed transit", PlottedRoute, new[] { "program" }, "in-memory"),
    new("diplomatic-reviews-price-the-envoy-fee-and-show-real-lane-and-freight-effects", "diplomatic reviews price the envoy fee and show real lane and freight effects", DiplomacyReview, new[] { "program" }, "in-memory"),
    new("prospecting-from-a-depleted-belt", "prospecting from a depleted belt", Prospecting, new[] { "program" }, "in-memory"),
    new("regional-postings-sample-surveyed-ore-and-prioritize-a-real-packet-load", "regional postings sample surveyed ore and prioritize a real packet load", RegionalPostings, new[] { "program" }, "in-memory"),
    new("stock-target-shares-a-depot-with-other-routes", "stock target shares a depot with other routes", HaulTarget, new[] { "program" }, "in-memory"),
    new("shipyard-work-funds-once-and-launches-after-supply-and-siege-recover", "shipyard work funds once and launches after supply and siege recover", FundedYard, new[] { "program" }, "in-memory"),
    new("a-hosted-yard-can-rebuild-a-fleet-after-the-last-owned-yard-falls", "a hosted yard can rebuild a fleet after the last owned yard falls", HostedYardRecovery, new[] { "program" }, "in-memory"),
    new("displaced-rival-founder-delivers-its-construction-kit-back-home", "displaced rival founder delivers its construction kit back home", RivalFounding, new[] { "program" }, "in-memory"),
    new("rival-expansion-industry-trade-and-combat", "rival expansion, industry, trade, and combat", RivalSoak, new[] { "program" }, "in-memory", Weight: 8),
    new("relay-warnings-follow-actual-depot-fuel", "relay warnings follow actual depot fuel", RelayWarnings, new[] { "program" }, "in-memory"),
    new("supported-claims-combat-capture-and-victory", "supported claims, combat capture, and victory", Strategy, new[] { "program" }, "in-memory", Weight: 2),
    new("physical-corridor-proofs-reject-diverted-cargo-and-witness-actual-recharge", "physical corridor proofs reject diverted cargo and witness actual recharge", CorridorProofs, new[] { "program" }, "in-memory"),
    new("committed-assaults-and-battery-cells-resolve-in-the-same-strategic-tick", "committed assaults and battery cells resolve in the same strategic tick", CommittedAssault, new[] { "program" }, "in-memory"),
    new("damaged-crew-withdrawal-spends-fuel-once-and-resumes-after-physical-repair", "damaged crew withdrawal spends fuel once and resumes after physical repair", WithdrawalRecovery, new[] { "program" }, "in-memory"),
    new("tactical-bolts-resolve-the-first-hull-intersection", "tactical bolts resolve the first hull intersection", ProjectileImpact, new[] { "program" }, "in-memory"),
    new("malformed-and-interrupted-save-recovery", "malformed and interrupted save recovery", Persistence, new[] { "program" }, "temp-dir"),
    new("process-interruption-preserves-complete-save-generations-at-publication-boundaries", "process interruption preserves complete save generations at publication boundaries", SaveProcessInterruption, new[] { "program" }, "temp-dir; child-process", Weight: 8),
    new("legacy-save-migration-and-active-feedback-histories", "legacy save migration and active feedback histories", HistorySave, new[] { "program" }, "in-memory"),
    new("replay-proof-identifies-a-divergent-tick-across-frame-cadences", "replay proof identifies a divergent tick across frame cadences", ReplayCadence, new[] { "program" }, "in-memory", Weight: 2),
    new("250-ship-tactical-workload", "250-ship tactical workload", Stress, new[] { "program", "timing-sensitive", "exclusive" }, "in-memory", true, Weight: 4),
    new("shared-native-load-moves-freight-while-tactical-and-remote-combat-run", "shared native load moves freight while tactical and remote combat run", CombinedLoad, new[] { "program" }, "in-memory", Weight: 4),
    new("squadron-templates-reinforce-from-nearest-yard-and-player-withdrawals-auto-resume", "squadron templates reinforce from nearest yard and player withdrawals auto-resume", FeatureGapScenarios.SquadronsAndOutliner, new[] { "feature-gap" }, "in-memory"),
    new("mining-trials-compare-graded-feed-tender-fuel-and-loose-returns", "mining trials compare graded feed, tender fuel and loose returns", CargoScenarios.Trials, new[] { "cargo" }, "in-memory"),
    new("feed-baffles-protected-intake-and-experienced-prospecting", "feed baffles, protected intake and experienced prospecting", CargoScenarios.Intake, new[] { "cargo" }, "in-memory"),
    new("depot-pods-and-remote-collectors-conserve-cargo-in-transit", "depot pods and remote collectors conserve cargo in transit", CargoScenarios.Tenders, new[] { "cargo" }, "in-memory"),
    new("portable-blueprints-saved-part-sets-and-tag-persistence", "portable blueprints, saved part sets and tag persistence", BlueprintScenarios.Exchange, new[] { "blueprint" }, "in-memory"),
    new("yard-supply-quotes-match-two-tickets-and-reject-stale-orders", "yard supply quotes match two tickets and reject stale orders", BlueprintScenarios.Supplies, new[] { "blueprint" }, "in-memory"),
    new("frame-tradeoffs-exchange-credits-and-targeted-service", "frame tradeoffs, exchange credits and targeted service", BlueprintScenarios.FrameTrades, new[] { "blueprint" }, "in-memory"),
    new("loaded-undo-and-invalid-ship-designs", "loaded undo and invalid ship designs", ShipDesignScenarios.RefitSafety, new[] { "ship-design" }, "in-memory"),
    new("repeat-design-orders-and-atomic-group-refits", "repeat design orders and atomic group refits", ShipDesignScenarios.FleetDesigns, new[] { "ship-design" }, "in-memory"),
    new("drive-power-routing-mining-optics-survey-and-tractor-behavior", "drive, power routing, mining optics, survey and tractor behavior", ShipDesignScenarios.Tuning, new[] { "ship-design" }, "in-memory"),
    new("salvaged-ship-parts-finishes-and-registry-persistence", "salvaged ship parts, finishes and registry persistence", ShipDesignScenarios.Liveries, new[] { "ship-design" }, "in-memory"),
    new("isolated-ship-trials-for-all-hulls-and-every-module", "isolated ship trials for all hulls and every module", ShipDesignScenarios.Trials, new[] { "ship-design" }, "in-memory"),
    new("squadron-design-snapshots-supply-rules-and-yard-palettes", "squadron design snapshots, supply rules and yard palettes", ShipDesignScenarios.CrewPatterns, new[] { "ship-design" }, "in-memory"),
    new("two-sided-component-exchange-preserves-gear-money-wear-and-loaded-holds", "two-sided component exchange preserves gear, money, wear and loaded holds", ShipDesignScenarios.Transfers, new[] { "ship-design" }, "in-memory"),
    new("replay-design-commands-and-reopen-older-save-data", "replay design commands and reopen older save data", ShipDesignScenarios.DesignPersistence, new[] { "ship-design" }, "in-memory"),
    new("calibrated-utility-rails-have-physical-costs-and-distinct-outcomes", "calibrated utility rails have physical costs and distinct outcomes", ShipDesignScenarios.Utility, new[] { "ship-design" }, "in-memory"),
    new("ghost-fitting-simulator-saved-doctrines-100-swap-refund-and-refit-undo", "ghost fitting simulator, saved doctrines, 100% swap refund, and refit undo", FeatureGapScenarios.FitDoctrinesAndUndo, new[] { "feature-gap" }, "in-memory"),
    new("per-module-overheating-burnout-repair-paste-and-damage-type-counters", "per-module overheating, burnout, repair paste, and damage-type counters", FeatureGapScenarios.OverheatAndDamageMatrix, new[] { "feature-gap" }, "in-memory"),
    new("combined-arms-ewar-repair-tenders-utility-drones-focus-fire-and-tactical-pause", "combined-arms EWAR, repair tenders, utility drones, focus-fire, and tactical pause", FeatureGapScenarios.CombinedArmsAndTactics, new[] { "feature-gap" }, "in-memory"),
    new("specialized-sector-hubs-supply-line-bonuses-auto-feeders-and-siege-reinforcement-timers", "specialized sector hubs, supply-line bonuses, auto-feeders, and siege reinforcement timers", FeatureGapScenarios.HubsFeedersAndReinforcement, new[] { "feature-gap" }, "in-memory"),
    new("named-officers-loyalty-doctrine-tree-with-xp-debt-respec-policies-and-directives", "named officers, loyalty, doctrine tree with XP-debt respec, policies, and directives", FeatureGapScenarios.OfficersDoctrinesAndDirectives, new[] { "feature-gap" }, "in-memory"),
    new("probe-scanning-multi-stage-excavations-blueprint-me-te-research-relics-and-graded-intel", "probe scanning, multi-stage excavations, blueprint ME/TE research, relics, and graded intel", FeatureGapScenarios.ExplorationRelicsAndIntel, new[] { "feature-gap" }, "in-memory"),
    new("war-exhaustion-truces-border-ceasefire-vassals-commercial-flipping-raider-heat-and-limit-orders", "war exhaustion truces, border ceasefire, vassals, commercial flipping, raider heat, and limit orders", FeatureGapScenarios.StrategicDiplomacyAndMarkets, new[] { "feature-gap" }, "in-memory"),
    new("corridor-crises-situations-and-post-charter-megastructures", "corridor crises, situations, and post-Charter megastructures", FeatureGapScenarios.CrisisMegastructuresAndVictories, new[] { "feature-gap" }, "in-memory"),
    new("campaign-setup-sliders-security-tiers-deadspace-side-objectives-bookmarks-overview-and-atlas-lenses", "campaign setup sliders, security tiers, deadspace, side objectives, bookmarks, overview, and atlas lenses", FeatureGapScenarios.GalaxyConfigAndTelemetry, new[] { "feature-gap" }, "in-memory"),
    new("research-briefs-ledger-conservation-overlays-freight-flow-plans-temporary-orders-lane-slots-claim-grace-raiders-and-chart-matrix", "research briefs: ledger conservation, overlays, freight flow, plans, temporary orders, lane slots, claim grace, raiders and chart matrix", ResearchBriefScenarios.Run, new[] { "research-brief" }, "in-memory"),
    new("ai-hulls-boost-to-pursue-and-flee-at-the-player-s-shield-and-heat-price", "AI hulls boost to pursue and flee at the player's shield and heat price", CombatSimulationScenarios.PursuitBoost, new[] { "combat-simulation" }, "in-memory"),
    new("gimballed-guns-lay-bolts-on-the-lead-point-of-a-locked-target-inside-the-cone", "Gimballed guns lay bolts on the lead point of a locked target inside the cone", CombatSimulationScenarios.GimballedGuns, new[] { "combat-simulation" }, "in-memory"),
    new("a-point-defence-rig-downs-some-hostile-bolts-for-heat-and-never-friendly-ones", "A point-defence rig downs some hostile bolts for heat and never friendly ones", CombatSimulationScenarios.PointDefence, new[] { "combat-simulation" }, "in-memory"),
    new("heavy-hull-hits-knock-a-subsystem-offline-and-critical-ones-leave-it-degraded-until-a-port", "Heavy hull hits knock a subsystem offline, and critical ones leave it degraded until a port", CombatSimulationScenarios.SubsystemDamage, new[] { "combat-simulation" }, "in-memory"),
    new("neutral-traffic-contact", "Neutral haulers deflect the flagship and intercept its fire", CombatSimulationScenarios.NeutralTraffic, new[] { "combat-simulation" }, "in-memory"),
    new("hulls-of-different-banners-part-softly-bounce-and-scrape-on-a-fast-ram", "Hulls part softly, bounce and scrape on a fast ram, and own traffic gives way to the flagship", CombatSimulationScenarios.HullContact, new[] { "combat-simulation" }, "in-memory"),
    new("bolts-tear-off-the-section-they-strike-and-a-port-rebuilds-it", "Bolts tear off the section they strike and a port rebuilds it", SectionDamageScenarios.TornSection, new[] { "combat-simulation" }, "in-memory"),
    new("impact-speed-angle-and-damage-type-weigh-section-wear", "Impact speed, angle and damage type weigh section wear", SectionDamageScenarios.ImpactWeight, new[] { "combat-simulation" }, "in-memory"),
    new("a-lost-hull-separates-into-drifting-sections-instead-of-exploding", "A lost hull separates into drifting sections instead of exploding", SectionDamageScenarios.Breakup, new[] { "combat-simulation" }, "in-memory"),
    new("an-off-centre-ram-spins-both-hulls-and-wears-the-struck-sections", "An off-centre ram spins both hulls and wears the struck sections", SectionDamageScenarios.Collision, new[] { "combat-simulation" }, "in-memory"),
    new("a-torn-flank-spills-loose-cargo-first-and-section-salvage-counts-against-the-wreck", "A torn flank spills loose cargo first and section salvage counts against the wreck", SectionDamageScenarios.SectionSpill, new[] { "ship-design" }, "in-memory"),
    new("hull-sections-swap-within-a-size-class-and-the-yard-prices-and-guards-them", "Hull sections swap within a size class and the yard prices and guards them", SectionDamageScenarios.SectionBuild, new[] { "ship-design" }, "in-memory"),
    new("a-local-port-battery-fires-bolts-that-strike-a-raider-holding-course-and-miss-one-that-jinks", "A local port battery fires bolts that strike a raider holding course and miss one that jinks", CombatSimulationScenarios.BatteryBolts, new[] { "combat-simulation" }, "in-memory"),
    new("freight-outlook-reports-deadline-arrival-and-the-first-delivery-blocker-without-changing-state", "freight outlook reports deadline, arrival and the first delivery blocker without changing state", InterfaceReadoutScenarios.FreightOutlook, new[] { "interface-readout" }, "in-memory"),
    new("ratification-opens-an-ending-that-can-be-closed-once-and-survives-a-save", "ratification opens an ending that can be closed once and survives a save", CampaignArcScenarios.Ending, new[] { "campaign-arc" }, "in-memory"),
    new("ratification-records-score-grade-and-elapsed-time-from-civic-standing-pace-and-losses", "ratification records score, grade and elapsed time from civic standing, pace and losses", CampaignArcScenarios.Score, new[] { "campaign-arc" }, "in-memory"),
    new("sustained-insolvency-without-claims-warns-then-revokes-the-charter-ironman-revocation-is-final", "sustained insolvency without claims warns, then revokes the charter; Ironman revocation is final", CampaignArcScenarios.Revocation, new[] { "campaign-arc" }, "in-memory", Weight: 2),
    new("a-ruined-freehold-gets-one-sealed-registry-relief-haul-from-its-refuge-berth", "a ruined Freehold gets one sealed registry relief haul from its refuge berth", CampaignArcScenarios.Relief, new[] { "campaign-arc" }, "in-memory"),
    new("relaxed-deadlines-give-freight-contracts-half-again-as-long-set-at-launch", "relaxed deadlines give freight contracts half again as long, set at launch", CampaignArcScenarios.RelaxedDeadlines, new[] { "campaign-arc" }, "in-memory"),
    new("faction-standing-rises-with-deliveries-and-treaties-falls-with-war-and-moves-freight-pay-and-access", "faction standing rises with deliveries and treaties, falls with war, and moves freight pay and access", CampaignArcScenarios.Standing, new[] { "campaign-arc" }, "in-memory"),
    new("quick-charter-filing-settles-through-the-cash-or-grant-reward-office", "quick charter filing settles through the cash-or-grant reward office", CampaignArcScenarios.QuickFiling, new[] { "campaign-arc" }, "in-memory"),
    new("freehold-refineries-turn-silica-and-cells-into-sensor-kits-that-pay-for-scan-probes", "Freehold refineries turn Silica and Cells into sensor kits that pay for scan probes", CampaignArcScenarios.SensorKits, new[] { "campaign-arc" }, "in-memory"),
    new("an-industrial-hub-with-relay-supply-cuts-refinery-batch-time-by-a-quarter", "an Industrial hub with relay supply cuts refinery batch time by a quarter", CampaignArcScenarios.IndustrialHub, new[] { "campaign-arc" }, "in-memory"),
    new("a-foreign-refinery-smelts-the-flagship-s-ore-for-a-toll-and-holds-the-alloy-until-it-docks", "a foreign refinery smelts the flagship's ore for a toll and holds the alloy until it docks", CampaignArcScenarios.TollRefining, new[] { "campaign-arc" }, "in-memory"),
    new("the-yard-quotes-crew-cost-and-rested-hands-matching-what-recruiting-charges", "the yard quotes crew cost and rested hands, matching what recruiting charges", CampaignArcScenarios.CrewQuote, new[] { "campaign-arc" }, "in-memory"),
    new("freehold-yards-store-removed-upgrade-parts-and-fit-them-again-before-buying-new", "Freehold yards store removed upgrade parts and fit them again before buying new", CampaignArcScenarios.SpareParts, new[] { "campaign-arc" }, "in-memory"),
    new("a-long-stripped-belt-renews-one-seam-with-a-scan-notice-and-a-natural-ledger-source", "a long-stripped belt renews one seam with a Scan notice and a natural ledger source", CampaignArcScenarios.RenewingDeposits, new[] { "campaign-arc" }, "in-memory"),
    new("ship-breakup-cue-names-the-lost-hull", "ship breakup cue names the lost hull", ShipKillScenarios.Run, new[] { "ship-kill" }, "in-memory"),
    new("wing-quick-orders-attack-cover-regroup-and-hold-from-the-cockpit", "wing quick orders: attack, cover, regroup and hold from the cockpit", FleetOrdersScenarios.WingQuickOrders, new[] { "fleet-orders" }, "in-memory"),
    new("hunt-a-named-raider-flotilla-with-a-ship-or-a-squadron", "hunt a named raider flotilla with a ship or a squadron", FleetOrdersScenarios.HuntNamedRaiderFlotilla, new[] { "fleet-orders" }, "in-memory"),
    new("escort-posting-shield-an-unescorted-hauler-for-a-depot-fee", "escort posting: shield an unescorted hauler for a depot fee", FleetOrdersScenarios.EscortPosting, new[] { "fleet-orders" }, "in-memory"),
    new("postings-offer-a-choice-of-the-two-best-open-postings", "postings offer a choice of the two best open postings", FleetOrdersScenarios.PostingChoiceOfTwo, new[] { "fleet-orders" }, "in-memory"),
    new("clone-a-squadron-and-queue-its-reinforcements", "clone a squadron and queue its reinforcements", FleetOrdersScenarios.CloneSquadronQueuesReinforcements, new[] { "fleet-orders" }, "in-memory"),
    new("opt-in-flagship-tow-keeps-fit-and-cargo-loaner-as-fallback", "opt-in flagship tow keeps fit and cargo, loaner as fallback", FleetOrdersScenarios.FlagshipTowKeepsFitAndCargo, new[] { "fleet-orders" }, "in-memory"),
    new("miner-bulk-pick-leaves-high-grade-rock-intact", "miner bulk pick leaves high-grade rock intact", FleetOrdersScenarios.MinerPickBulkLeavesHighGradeIntact, new[] { "fleet-orders" }, "in-memory"),
    new("refine-and-return-haul-brings-back-only-its-own-product", "refine and return haul brings back only its own product", FleetOrdersScenarios.RefineAndReturnHaul, new[] { "fleet-orders" }, "in-memory"),
    new("weighted-routes-avoid-queues-tolls-and-threat", "weighted routes avoid queues, tolls and threat", FleetOrdersScenarios.WeightedRoutesAvoidQueuesTollsAndThreat, new[] { "fleet-orders" }, "in-memory"),
    new("route-records-track-deliveries-losses-and-margin", "route records track deliveries, losses and margin", FleetOrdersScenarios.RouteRecordsTrackDeliveriesLossesAndMargin, new[] { "fleet-orders" }, "in-memory"),
    new("rock-openings-passage-recess-tight-tunnel-and-sealed-pocket-by-ship-clearance", "rock openings: passage, recess, tight tunnel and sealed pocket by ship clearance", OpeningScenarios.Run, new[] { "opening" }, "in-memory", Weight: 2),
    new("rock-cohesion-field-separate-from-outline-shared-by-remnants-weak-material-cut-first", "rock cohesion field: separate from outline, shared by remnants, weak material cut first", CohesionScenarios.Run, new[] { "cohesion" }, "in-memory"),
    new("unlock-graph-valid-catalog-acyclic-prerequisites-opening-reaches-every-hull-and-facility-bootstrap-deadlock-reported", "unlock graph: valid catalog, acyclic prerequisites, opening reaches every hull and facility, bootstrap deadlock reported", UnlockGraphScenarios.Run, new[] { "unlock-graph" }, "in-memory"),
    new("founding-edges-exact-affordability-reversed-candidate-order-and-saves-before-the-decision-and-the-spend", "founding edges: exact affordability, reversed candidate order and saves before the decision and the spend", FoundingEdgeScenarios.Run, new[] { "founding-edge" }, "in-memory"),
    new("convoy-truth-shared-headroom-save-mid-transit-then-fill-cut-the-lane-or-lose-the-carrier-and-resume", "convoy truth: shared headroom, save mid-transit, then fill, cut the lane or lose the carrier and resume", ConvoyTruthScenarios.Run, new[] { "convoy-truth" }, "in-memory"),
    new("save-generations-five-saves-keep-the-newest-three-stamped-generations-each-round-trips-and-restoring-an-older-one-saves-as-a-new-number", "save generations: five saves keep the newest three stamped generations, each round-trips, and restoring an older one saves as a new number", SaveGenerationScenarios.RotationAndRoundTrip, new[] { "save-generation" }, "temp-dir"),
    new("save-generations-a-tampered-or-truncated-newest-generation-falls-back-to-the-next-readable-one", "save generations: a tampered or truncated newest generation falls back to the next readable one", SaveGenerationScenarios.CorruptNewestFallsBack, new[] { "save-generation" }, "temp-dir"),
    new("civic-accounts-upkeep-fees-and-wages-fund-named-sector-accounts-that-pay-civilians-conserved-across-reload", "civic accounts: upkeep, fees and wages fund named sector accounts that pay civilians, conserved across reload", EconomyEndgameScenarios.CivicAccounts, new[] { "economy-endgame" }, "in-memory"),
    new("field-stores-ships-away-from-freehold-ports-draw-stores-run-short-softly-restock-from-depot-cells-and-survive-reload", "field stores: ships away from Freehold ports draw stores, run short softly, restock from depot Cells and survive reload", EconomyEndgameScenarios.FieldStores, new[] { "economy-endgame" }, "in-memory"),
    new("hull-footprint-occupied-cells-set-rock-contact-and-cut-clearance-old-hulls-keep-the-circle", "hull footprint: occupied cells set rock contact and cut clearance, old hulls keep the circle", HullFootprintScenarios.Run, new[] { "hull-footprint" }, "in-memory"),
    new("capacitor-brownouts-capacitor-bridges-a-spike-lowest-power-priority-shuts-down-first-re-rank-sag-save-and-berth", "capacitor brownouts: capacitor bridges a spike, lowest power priority shuts down first, re-rank, sag, save and berth", ShipSystemsScenarios.Brownouts, new[] { "ship-systems" }, "in-memory"),
    new("boarding-disabled-target-broken-contact-and-a-saved-boarding-party", "boarding: disabled target, broken contact and a saved boarding party", ShipSystemsScenarios.Boarding, new[] { "ship-systems" }, "in-memory"),
    new("phase-2-completion-obligations-templates-directives-repeat-agreements-reports-and-risk", "phase 2 completion: obligations, templates, directives, repeat agreements, reports and risk", PhaseTwoCompletionScenarios.PhaseTwoCompletion, new[] { "phase-two-completion" }, "in-memory"),
    new("phase-3-completion-rival-expeditions-licenses-hull-recovery-site-work-evidence-and-artifacts", "phase 3 completion: rival expeditions, licenses, hull recovery, site work, evidence and artifacts", PhaseThreeCompletionScenarios.PhaseThreeCompletion, new[] { "phase-three-completion" }, "in-memory"),
    new("phase-4-completion-labor-dependence-treaties-joint-projects-industrial-risk-and-company-identity", "phase 4 completion: labor, dependence, treaties, joint projects, industrial risk and company identity", PhaseFourCompletionScenarios.PhaseFourCompletion, new[] { "phase-four-completion" }, "in-memory"),
    new("phase-5-completion-incidents-emergencies-evacuation-gates-strippers-drydock-and-open-sector-politics", "phase 5 completion: incidents, emergencies, evacuation, gates, strippers, drydock and open-sector politics", PhaseFiveCompletionScenarios.PhaseFiveCompletion, new[] { "phase-five-completion" }, "in-memory"),
    new("seed-soak-sample-one-generated-seed-keeps-world-money-and-save-invariants-and-a-resumed-save-tracks-the-uninterrupted-run", "seed soak sample: one generated seed keeps world, money and save invariants and a resumed save tracks the uninterrupted run", SeedSoak.Sample, new[] { "seed-soak" }, "temp-dir", Weight: 2),
};
try
{
    // The full seed soak (32 seeds by default) runs on request only; the default list runs one sample seed.
    if (args is ["--soak", .. var soakArgs])
        return SeedSoak.Run(soakArgs);
    if (args is ["--choose-playtest-seed", var firstSeed, var seedCount, .. var chooseRest] && chooseRest.Length <= 1)
        return PlaytestStart.Run(int.Parse(firstSeed), int.Parse(seedCount), chooseRest.Length == 1 ? chooseRest[0] : null);
    if (args is ["--inspect-playtest-save", var playtestSave])
    {
        InspectPlaytestSave(playtestSave);
        return 0;
    }
    var seed = 41702;
    if (args is ["--record", _, .., "--seed", var requestedSeed])
    {
        if (!int.TryParse(requestedSeed, out seed)) throw new ArgumentException("Use a signed integer campaign seed.");
        args = args[..^2];
    }
    if (args is ["--matrix", var matrixDirectory, .. var filters])
    {
        var selectedSeed = filters is [_, _, "--seed", var matrixSeed] && int.TryParse(matrixSeed, out var picked)
            ? (int?)picked : null;
        var route = filters is ["--route", "trade" or "production", ..] ? filters[1] : null;
        if (filters.Length != 0 && (route is null || filters.Length is not (2 or 4) || filters.Length == 4 && selectedSeed is null))
            throw new ArgumentException("Use --matrix directory [--route production|trade [--seed n]].");
        return RunRouteMatrix(matrixDirectory, route, selectedSeed);
    }
    if (args is ["--interrupt-save", var savePath, var boundary] && Enum.TryParse<SaveBoundary>(boundary, out var stopAt))
    {
        var campaign = Campaign.Open(savePath).Campaign;
        Check.Tick(campaign, 77);
        campaign.Save(savePath, observed =>
        {
            if (observed != stopAt) return;
            Console.WriteLine(observed);
            Console.Out.Flush();
            using var gate = new ManualResetEventSlim(false);
            gate.Wait(TimeSpan.FromSeconds(10));
        });
        return 0;
    }
    if (args is ["--record", _] || args is ["--record", _, "--trade-led" or "--opening" or "--opening-award" or "--frontier-recovery"])
    {
        var tradeLed = args is ["--record", _, "--trade-led"];
        var award = args is ["--record", _, "--opening-award"];
        var opening = award || args is ["--record", _, "--opening"];
        var recovery = args is ["--record", _, "--frontier-recovery"];
        var pilot = PlayOpening(award, recordProof: true, seed, playerCommands: true);
        if (!opening) PlayFurther(pilot, tradeLed, recovery);
        pilot.Write(args[1]);
        var route = opening ? "First sortie" : recovery ? "Frontier recovery" : tradeLed ? "Trade-led" : "Production-led";
        Console.WriteLine($"{route} replay: seed {seed}, {pilot.Segments.Count:N0} segments, {pilot.Game.State.Tick:N0} ticks, {pilot.Game.Digest()}");
        return 0;
    }
    return ScenarioRunner.Run(args, scenarios, runnerStartedAt, runnerWatch, Console.Out, Console.Error);
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}

static void InspectPlaytestSave(string filename)
{
    var loaded = Campaign.Open(Path.GetFullPath(filename));
    var campaign = loaded.Campaign;
    var state = campaign.State;
    var progress = state.Progress;
    var corridor = campaign.AssessCorridor();
    var result = new
    {
        generation = loaded.Recovered ? "backup" : "primary",
        generationNumber = loaded.Generation,
        seed = state.Seed,
        tick = state.Tick,
        stateSha256 = campaign.Digest(),
        collectedTonnes = progress.Collected,
        exchangeSoldTonnes = progress.Sold,
        refits = progress.Refit,
        shipsCommissioned = progress.Commissioned,
        crewDeliveredTonnes = progress.Delivered,
        captures = progress.Captures,
        hostilesDefeated = progress.Defeated,
        treaties = progress.Treaties,
        currentConnectedClaims = corridor.Connected,
        currentCrewedFleet = corridor.Crewed,
        ratificationPath = state.RatificationPath.ToString(),
        ratificationRecord = state.RatificationRecord,
        ratified = progress.Won
    };
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
}

static int RunRouteMatrix(string directory, string? filter, int? selectedSeed)
{
    var failed = 0;
    foreach (var seed in selectedSeed is { } specific ? new[] { specific } : new[] { 41702, 41703, 41704 })
    foreach (var route in new[] { "production", "trade" })
    {
        if (filter is not null && filter != route) continue;
        var watch = Stopwatch.StartNew();
        var output = Path.Combine(directory, $"{seed}-{route}");
        var pilot = new Pilot(seed) { MeasureRoute = true, PlayerCommands = true };
        string? failure = null;
        try
        {
            FlyOpening(pilot);
            PlayFurther(pilot, route == "trade", recovery: true);
            Check.That(pilot.Game.State.RatificationRecord is not null &&
                pilot.Markers.Any(marker => marker.Name.StartsWith("20-claim-stable-", StringComparison.Ordinal)) &&
                pilot.Markers.Any(marker => marker.Name.StartsWith("19-helm-hit-", StringComparison.Ordinal)),
                "Route ended without ratification, restored relay and post-ratification hostile hit.");
            pilot.VerifyRouteReplay();
            Console.WriteLine($"PASS matrix {seed} {route} tick={pilot.Game.State.Tick} [{watch.Elapsed.TotalSeconds:F2}s]");
        }
        catch (Exception error)
        {
            failure = error.ToString();
            failed++;
            Console.Error.WriteLine($"FAIL matrix {seed} {route}: {failure}");
        }
        pilot.Write(output);
        pilot.WriteRouteMeasurements(output, route, failure, watch.Elapsed);
    }
    return failed == 0 ? 0 : 1;
}

static Pilot PlayToFirstSale(bool recordProof = false, int seed = 41702)
{
    var pilot = new Pilot(seed, recordProof);
    FlyFirstSale(pilot);
    return pilot;
}

static void FlyFirstSale(Pilot pilot)
{
    pilot.Mark("01-cockpit");
    pilot.Tick(90, new(0, 0, false, true, false, false));
    pilot.Mark("01a-survey-return");
    var rock = pilot.Game.Local.Rocks[0];
    pilot.Mine(rock, 16);
    pilot.Mark("02-first-cargo");
    pilot.Dock();
    pilot.Command(new TradeHold());
    if (pilot.MeasureRoute) pilot.Mark("03a-first-sale");
}

static Pilot PlayOpening(bool useAward = false, bool recordProof = false, int seed = 41702, bool playerCommands = false)
{
    var pilot = new Pilot(seed, recordProof) { PlayerCommands = playerCommands };
    FlyOpening(pilot, useAward);
    return pilot;
}

static void FlyOpening(Pilot pilot, bool useAward = false)
{
    FlyFirstSale(pilot);
    if (useAward)
    {
        pilot.Mark("02a-wake-award");
        var quote = pilot.Game.QuoteWakeAward(AwardUse.SurveyArray);
        pilot.Command(new FileCharter(Campaign.WakeAward, AwardUse.SurveyArray, quote.Terms));
    }
    pilot.FileAll();
    pilot.Mark("03-exchange");
    if (!useAward) pilot.Command(new Equip(pilot.Ship.Id, Module.Torch));
    pilot.FileAll();
    pilot.Mark(useAward ? "04-survey-refit" : "04-refit");
    Ship miner;
    if (pilot.PlayerCommands)
    {
        var prior = pilot.Game.Local.Port!.LastLaunchedHull;
        pilot.Command(new QueueHull(Hull.Miner, Catalog.Home));
        for (var seconds = 0; seconds < 90 && pilot.Game.Local.Port!.LastLaunchedHull == prior; seconds++)
            pilot.Tick(Campaign.TicksPerSecond);
        var launched = pilot.Game.Local.Port!.LastLaunchedHull;
        Check.That(launched is not null && launched != prior, $"The opening miner failed to launch. {pilot.Game.State.Seed} {pilot.Game.AssessYard(Catalog.Home)} {pilot.Game.Local.Port!.Stock}");
        miner = pilot.Game.Find(launched!.Value)!;
    }
    else
    {
        pilot.Command(new QueueHull(Hull.Miner, Catalog.Home));
        for (var seconds = 0; seconds < 90 && pilot.Game.Local.Port!.Build is not null; seconds++)
            pilot.Tick(Campaign.TicksPerSecond);
        // Rival traffic can spawn while the yard works, so pick the launched miner itself.
        miner = pilot.Game.State.Ships.Last(s => s is { Banner: Banner.Freehold, Hull: Hull.Miner, Alive: true });
    }
    pilot.Command(new Recruit(miner.Id, miner.RequiredCrew));
    pilot.Command(new Assign(miner.Id, new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ore)));
    pilot.FileAll();
    pilot.Tick(26 * Campaign.TicksPerSecond);
    Check.That(miner.Deliveries > 0, $"Crew failed to deliver: {miner.Status}");
    pilot.FileAll();
    pilot.Mark("05-first-fleet");
}

static void WakeAwardRoutes()
{
    foreach (var use in Enum.GetValues<AwardUse>())
    {
        var pilot = PlayToFirstSale();
        var game = pilot.Game;
        var beforeCredits = game.Credits;
        var beforeMoney = Check.Money(game);
        var quote = game.QuoteWakeAward(use);
        Check.That(quote.Blocker is null, $"{use} was unavailable after the legal first sale: {quote.Blocker}");
        var filing = new FileCharter(Campaign.WakeAward, use, quote.Terms);
        var restored = Campaign.Deserialize(game.Serialize());
        Check.Give(restored, filing);
        pilot.Command(filing);
        Check.That(game.Digest() == restored.Digest() && Check.Money(game) == beforeMoney &&
            game.Credits == beforeCredits + quote.Payout - quote.Cost, $"{use} changed the award accounting.");
        var currentCredits = game.Credits;
        Check.That(!game.Execute(filing).Ok && game.Credits == currentCredits, "The award was settled twice.");

        switch (use)
        {
            case AwardUse.Cash:
                pilot.FileAll();
                var crew = CreateCrew(pilot, Hull.Miner);
                Check.That(game.Find(crew) is { Crew: > 0 }, "Cash failed to finance the next commission.");
                break;
            case AwardUse.SurveyArray:
                Check.That(pilot.Ship.Fit.Scanner == Module.SurveyArray, "The award did not install the quoted scanner.");
                pilot.Travel(new(1));
                pilot.Tick(30, new(0, 0, true, true, false, false));
                Check.That((game.State.Progress.SurveyMask & 2) != 0, "The outfitted rig did not survey the next sector.");
                break;
            case AwardUse.SpotFreight:
                var material = quote.Material!.Value;
                Check.That(pilot.Ship.Cargo[material] == quote.Quantity, "The award did not load physical freight.");
                var resale = Campaign.Deserialize(game.Serialize());
                if (resale.Execute(new Exchange(material, -quote.Quantity)).Ok)
                    Check.That(resale.Credits <= beforeCredits + quote.Payout, "Immediate local resale created an award arbitrage.");
                pilot.Travel(quote.Buyer!.Value);
                pilot.Dock();
                pilot.Command(new Exchange(material, -quote.Quantity));
                Check.That(pilot.Ship.Cargo[material] == 0, "The lot was not sold to the published buyer.");
                break;
        }
    }

    var changed = PlayToFirstSale().Game;
    var freight = changed.QuoteWakeAward(AwardUse.SpotFreight);
    var prior = changed.Credits;
    changed.Local.Port!.MarketStock = default;
    Check.That(!changed.Execute(new FileCharter(Campaign.WakeAward, AwardUse.SpotFreight, freight.Terms)).Ok &&
        changed.Credits == prior && changed.QuoteWakeAward(AwardUse.Cash).Blocker is null,
        "A stale freight offer prevented a later cash filing.");
}

static void SeededOpening()
{
    foreach (var seed in new[] { 41702, 41703, 41704 })
    {
        var pilot = new Pilot(seed, chart: Campaign.GenerateChart(seed, 10, 1, dense: true)) { PlayerCommands = true };
        FlyOpening(pilot);
        var game = pilot.Game;
        Check.That(game.Network.Generated && game.State.Progress is { Sold: >= 12, Commissioned: 1, Delivered: > 0 } &&
            Campaign.Deserialize(game.Serialize()).Digest() == game.Digest(), $"Seeded opening stalled or lost progress at {seed}.");
    }
}

static void Opening()
{
    var pilot = PlayOpening();
    var game = pilot.Game;
    Check.That(game.State.Progress is { Surveyed: > 0, Collected: >= 12, Sold: >= 12, Refit: 1, Commissioned: 1, Delivered: >= 18 },
        "Opening skipped a required milestone.");
    Check.That(game.Flagship.Fit.Drive == Module.Torch && game.Flagship.Docked, "Fitting or docking did not persist.");
    var crew = game.State.Ships.Single(ship => ship.Banner == Banner.Freehold && ship.Id != game.Flagship.Id);
    // A mining run now depends on the shape of the remaining rock. Observe the
    // next constrained delivery instead of sampling a single wall-clock tick.
    for (var i = 0; i < 10 && !crew.Status.Contains("depot limit"); i++) Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(crew.Status.Contains("depot limit") && crew.Status.Contains("add a depot or reroute"),
        $"The first constrained delivery should identify its material limit and a recovery action. Got: {crew.Status}");
    Console.WriteLine($"  first crew waits at {crew.Status}");
    Check.World(game);

    var buyer = Campaign.New(41702);
    buyer.Of(Banner.Freehold).Credits = 3000;
    Check.Park(buyer, Catalog.Home);
    Check.Give(buyer, new Commission(Hull.Miner, Catalog.Home));
    var seller = buyer.State.Ships[^1];
    Check.Give(buyer, new Recruit(seller.Id, seller.RequiredCrew));
    Check.Give(buyer, new Assign(seller.Id, new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ore, true)));
    seller.Cargo = new(Ore: seller.Capacity);
    buyer.Local.CivilianSpend = 0;
    buyer.Local.Port!.Funds = 0;
    Check.Tick(buyer, 60);
    Check.That(seller.Status.StartsWith("Exchange cannot fund this load") && seller.Cargo.Total == seller.Capacity,
        "Unfunded market and full depot paths must remain distinct and keep stranded cargo aboard.");
    buyer.Local.Port.Funds = 2000;
    Check.Tick(buyer, 60);
    Check.That(seller.Deliveries == 1 && seller.Cargo.Total < seller.Capacity,
        "A restored exchange treasury did not unblock a booked delivery.");
    Console.WriteLine("  unfunded exchange preserved cargo and resumed after treasury funding.");
}

static void PlayFurther(Pilot pilot, bool tradeLed, bool recovery)
{
    var game = pilot.Game;
    pilot.Command(new SetOperatingPolicy(OperatingPolicy.LeanMargins));
    if (!tradeLed)
    {
        var localRefinery = Catalog.Station(Facility.Refinery);
        Await(pilot, () => game.Credits >= localRefinery.AdjustedBuildPrice(Catalog.CountFacilities(game.At(Catalog.Home).Port!.Facilities)) &&
            game.At(Catalog.Home).Port!.Stock.Covers(localRefinery.Cost), 180, "local refinery",
            localRefinery.AdjustedBuildPrice(Catalog.CountFacilities(game.At(Catalog.Home).Port!.Facilities)));
        var before = game.At(Catalog.Home).Port!.IndustrialCycles;
        pilot.Command(new Construct(Catalog.Home, Facility.Refinery));
        Await(pilot, () => game.At(Catalog.Home).Port!.IndustrialCycles > before, 60, "first completed Wake refinery batch");
        if (pilot.MeasureRoute) pilot.Mark("06a-first-refinery-batch");
        pilot.Tick(34 * Campaign.TicksPerSecond);
        pilot.FileAll();
        pilot.Mark("06-industry");
    }
    ReturnToWake(pilot);
    // Select an actual assay site on this chart. A fixed slot can be several
    // regions away or have no recoverable relics at all.
    var relicBelt = game.State.Sectors.Where(s => game.Charted(s.Id) && !game.IsDeadspace(s.Id) &&
            s.Id != Catalog.Home && s.Rocks.Any(r => r.Material == Material.Relics && r.Grade >= 3))
        .OrderBy(s => LaneDistance(game, Catalog.Home, s.Id))
        .ThenByDescending(s => s.Rocks.Count(r => r.Material == Material.Relics && r.Grade >= 3)).First();
    pilot.Travel(relicBelt.Id);
    pilot.Tick(90, new(0, 0, true, true, false, false));
    pilot.Mark("07-relic-belt");
    FillRelics(pilot, 8);
    foreach (var market in new[] { new SectorId(4), new SectorId(8), new SectorId(9) })
    {
        if (pilot.Ship.Cargo.Relics <= 0 || !game.Accessible(Banner.Freehold, market) ||
            game.At(market).Port is not { } port || !port.Has(Facility.Exchange)) continue;
        pilot.Travel(market);
        pilot.Dock();
        var units = game.QuoteBuyer(market, Material.Relics, pilot.Ship.Cargo.Relics).ExecutableUnits;
        if (units > 0) pilot.Command(new Exchange(Material.Relics, -units));
    }
    pilot.Mark("08-relic-market");
    pilot.Travel(Catalog.Home);
    pilot.Dock();
    pilot.FileAll();
    if (tradeLed)
    {
        ReturnToWake(pilot);
        StartTradeIndustry(pilot);
        SellHomeStockAbroad(pilot, Material.Ore, 20);
    }
    FundWake(pilot, Catalog.Ship(Hull.Miner).Price + 230, "second mining crew financing", 220);
    var ice = CreateCrew(pilot, Hull.Miner);
    var iceFront = game.Network.Neighbors(Catalog.Home).ToArray()
        .Where(id => game.Charted(id) && !game.IsDeadspace(id) && game.At(id).Port is null)
        .MaxBy(id => game.At(id).Rocks.Where(r => r.Material == Material.Ice).Sum(r => r.Units));
    pilot.Command(new Assign(ice, new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ice, ProspectNearby: true)));
    pilot.FileAll();
    pilot.Tick(36 * 60);
    pilot.Mark("09-production-chain");
    if (tradeLed)
    {
        var homePort = game.At(Catalog.Home).Port!;
        foreach (var stockMaterial in new[] { Material.Alloy, Material.Ore, Material.Cells, Material.Ice })
        {
            if (game.Credits >= Campaign.UpgradePrice(homePort.Level)) break;
            SellHomeStockAbroad(pilot, stockMaterial, 20);
        }
    }

    var firstFront = tradeLed && game.Linked(Catalog.Home, iceFront) && game.At(iceFront).Port is null ? iceFront : BestFront(game);
    if (game.At(firstFront).Port is null && EstablishClaim(pilot, firstFront))
    {
        pilot.Tick(18 * 60);
        pilot.FileAll();
        pilot.Mark("10-frontier-claim");
    }

    ReturnToWake(pilot);
    var house = game.At(Catalog.Home).Port!;
    // Build diplomatic standing before committing the fleet. Capturing the same
    // corridor by force can interrupt its supporting infrastructure for several minutes.
    foreach (var banner in Catalog.Banners.Where(banner => banner != Banner.Freehold &&
        game.Between(Banner.Freehold, banner) != Relation.Trade).Take(2))
    {
        var quote = game.QuotePosture(banner, Relation.Trade);
        FundWake(pilot, quote.Fee + 155, $"treaty with {banner}", 130);
        Await(pilot, () => game.QuotePosture(banner, Relation.Trade).Blocker is null, 60, $"trade treaty with {banner}");
        pilot.Command(new SetRelation(banner, Relation.Trade));
        pilot.FileAll();
    }
    Check.That(game.State.Progress.Treaties >= 2, "Standing did not come from two signed treaties.");

    for (var attempts = 0; attempts < 20 && OwnedCorridor(game).Count < 7; attempts++)
    {
        var corridor = OwnedCorridor(game);
        Check.That(corridor.Count > 0, "Home was lost before the corridor could expand.");
        var candidate = game.State.Sectors.Where(sector => corridor.Any(owned => game.Linked(owned, sector.Id)) &&
            (sector.Port is null || sector.Port.Owner != Banner.Freehold && game.Between(Banner.Freehold, sector.Port.Owner) != Relation.War))
            .OrderByDescending(sector => GameCanFlip(game, sector.Id))
            .ThenByDescending(sector => sector.Port is null)
            .ThenBy(sector => LaneDistance(game, Catalog.Home, sector.Id))
            .ThenByDescending(sector => sector.Port?.Has(Facility.Relay) ?? false)
            .ThenByDescending(sector => game.GetCommercialInfluence(sector.Id))
            .ThenBy(sector => sector.Id.Value).FirstOrDefault()
            ?? throw new InvalidOperationException("No neutral or unoccupied site connected to the corridor.");
        var at = candidate.Id;
        if (candidate.Port is null)
        {
            if (EstablishClaim(pilot, at)) pilot.Mark($"12-claim-{at.Value}");
        }
        else
        {
            Await(pilot, () => GameCanFlip(game, at) || candidate.Port?.Owner == Banner.Freehold,
                110, $"earned influence at {game.Spec(at).Name}");
            if (candidate.Port?.Owner != Banner.Freehold)
            {
                pilot.Command(new TriggerCommercialFlip(at));
                pilot.Mark($"14-commercial-flip-{at.Value}");
            }
        }
        pilot.FileAll();
    }

    ReturnToWake(pilot);
    var ownership = OwnedCorridor(game);
    Check.That(ownership.Count >= 7, "Seven connected Freehold ports were not acquired.");
    foreach (var at in ownership.Where(at => !game.At(at).Port!.Has(Facility.Relay)).ToArray())
        BuildRelayAtOwnedPort(pilot, at);
    ReturnToWake(pilot);

    var haulerSpec = Catalog.Ship(Hull.Hauler);
    var relief = game.State.Ships.FirstOrDefault(ship => ship is { Banner: Banner.Freehold, Alive: true, Hull: Hull.Hauler,
        Order.Duty: Duty.Standby, Shipment: null } && ship.Crew >= ship.RequiredCrew && ship.Sector == Catalog.Home);
    if (relief is null)
    {
        FundWake(pilot, haulerSpec.Price + 250, "relief hauler financing", 240);
        relief = game.Find(CreateCrew(pilot, Hull.Hauler))!;
    }
    pilot.Command(new SwitchFlagship(relief.Id));
    FundWake(pilot, Catalog.Part(Module.Fractionator).Price + 200, "onboard relief fractionator", 130);
    pilot.Command(new Equip(relief.Id, Module.Fractionator));
    var cold = pilot.Ship.Fit with { Tune = pilot.Ship.Fit.Tune with { Plant = Processing.Cold } };
    pilot.Command(new InstallDesign(Catalog.Home, pilot.Ship.Hull, cold, [pilot.Ship.Id]));
    pilot.Mark("15-relief-fleet");

    if (!tradeLed)
    {
        // Production has no import tender. Work the closest ice belt as well as Home.
        FundWake(pilot, Catalog.Ship(Hull.Miner).Price + 250, "reserve ice miner", 160);
        var reserveIce = CreateCrew(pilot, Hull.Miner);
        pilot.Command(new Assign(reserveIce, new(Duty.Mine, iceFront, Catalog.Home, Material.Ice, ProspectNearby: true)));
    }
    var rig = Catalog.Ship(Hull.Rig);
    while (game.AssessCorridor().Crewed < 5)
    {
        FundWake(pilot, rig.Price + 250, "corridor watch crew", 160);
        CreateCrew(pilot, Hull.Rig);
    }

    FundWake(pilot, 1600, "corridor operating reserve", 180);
    var proofMode = tradeLed ? CorridorEvidence.ReserveEndurance : CorridorEvidence.FrontierDelivery;
    var testimony = game.QuoteCorridorProof(proofMode) ?? throw new InvalidOperationException("No corridor proof fit the controlled territory.");
    pilot.Command(new PledgeCorridor(proofMode, testimony.First, testimony.Second));
    if (proofMode == CorridorEvidence.FrontierDelivery)
    {
        MoveToPort(pilot, testimony.First);
        Await(pilot, () => game.At(testimony.First).Port!.Stock.Cells >= 2, 120, "witnessed cells at source");
        pilot.Command(new Store(Material.Cells, 2));
        pilot.Mark("16a-proof-cells-loaded");
        MoveToPort(pilot, testimony.Second);
        pilot.Command(new Store(Material.Cells, -2));
        Check.That(game.State.Progress.CorridorProof is { InDepot: 2 }, "The pledged lot did not enter its named depot.");
        pilot.Mark("16b-proof-cells-delivered");
    }
    ReturnToWake(pilot);
    var farPorts = ownership.Where(at => at != Catalog.Home).OrderByDescending(at =>
    {
        game.FindLane(Catalog.Home, at, Banner.Freehold, false, out _, out var hops);
        return hops;
    }).ThenByDescending(at => at.Value).Take(2).ToArray();
    var reservePilots = game.State.Ships.Where(ship => ship is { Banner: Banner.Freehold, Alive: true,
        Order.Duty: Duty.Standby, Cargo.Total: 0, Shipment: null } && ship.Id != pilot.Ship.Id &&
        ship.Crew >= ship.RequiredCrew).Take(farPorts.Length).ToArray();
    for (var reserve = 0; reserve < reservePilots.Length; reserve++)
        pilot.Command(new Assign(reservePilots[reserve].Id,
            new(Duty.Haul, Catalog.Home, farPorts[reserve], Material.Cells, StockTarget: tradeLed ? 16 : 28)));
    pilot.Mark("16-relay-supply-fleet");

    var suppliedMarker = false;
    for (var wave = 0; wave < 42 && !game.State.Progress.Won; wave++)
    {
        if (game.ActiveCorridorCrisis is { Resolved: false })
        {
            var crisisCost = game.QuoteCorridorCrisisCost(CorridorCrisisResponse.IndustrialLeverage);
            pilot.TryAvailable(new RespondToCrisis(CorridorCrisisResponse.IndustrialLeverage, Catalog.Home, crisisCost));
        }

        if (game.Credits < 200 && ownership.Sum(id => game.At(id).Port!.Stock.Cells) < 42)
            RaiseCashAbroad(pilot, 1400);
        ResumeIceCrew(pilot, house);
        ResupplyCorridor(pilot, ownership);
        if (proofMode == CorridorEvidence.FrontierDelivery && game.State.Progress.CorridorProof is { SecondRecharged: false, InDepot: < 2 })
        {
            if (pilot.Ship.Cargo.Cells > 0)
            {
                MoveToPort(pilot, testimony.Second);
                pilot.Command(new Store(Material.Cells, -pilot.Ship.Cargo.Cells));
            }
            MoveToPort(pilot, testimony.First);
            if (game.Local.Port!.Stock.Cells >= 2)
            {
                pilot.Command(new Store(Material.Cells, 2));
                MoveToPort(pilot, testimony.Second);
                pilot.Command(new Store(Material.Cells, -2));
            }
        }
        pilot.Tick(8 * Campaign.TicksPerSecond);
        pilot.FileAll();
        if (game.ConnectedClaims() >= 7 && !suppliedMarker)
        {
            suppliedMarker = true;
            pilot.Mark("17-seven-supplied");
        }
        Console.WriteLine($"    hold={game.State.Progress.CampaignHolds} connected={game.ConnectedClaims()} " +
            $"support={string.Join(" ", ownership.Select(id => $"{id.Value}:{game.At(id).Port?.Stock.Cells}/{game.At(id).Port?.SupplySeconds}"))} " +
            $"proof={game.State.Progress.CorridorProof}");
    }

    var proof = game.State.Progress.CorridorProof;
    Check.That(game.State.RatificationRecord is { } ratified && game.State.Progress.Won && ratified.Proof == testimony &&
        proof is { SecondRecharged: true } && (proofMode != CorridorEvidence.ReserveEndurance || proof.FirstRecharged),
        $"Legal progression stalled at hold {game.State.Progress.CampaignHolds}: {game.AssessCorridor().Status}; proof {proof}.");
    pilot.Mark("18-campaign-victory");
    if (recovery)
    {
        if (game.ConnectedClaims() < 7 && game.Credits < 350)
        {
            foreach (var crew in game.State.Ships.Where(ship => ship is { Banner: Banner.Freehold, Alive: true } &&
                ship.Id != pilot.Ship.Id && ship.Order.Duty is Duty.Haul or Duty.Mine).ToArray())
                pilot.Command(new Assign(crew.Id, Order.StandbyAt(crew.Sector)));
            RaiseCashAbroad(pilot, 1800);
        }
        for (var refill = 0; refill < 22 && game.ConnectedClaims() < 7; refill++)
            ResupplyCorridor(pilot, ownership);
        ExerciseFrontierRecovery(pilot, ownership);
        if (!pilot.MeasureRoute) return;
    }
    ReturnToWake(pilot);
    foreach (var ship in game.State.Ships.Where(ship => ship is { Alive: true, Banner: Banner.Freehold, Order.Duty: Duty.Haul }).ToArray())
        pilot.Command(new Assign(ship.Id, Order.StandbyAt(ship.Sector)));
    while (house.Level < 3)
    {
        FundWake(pilot, Campaign.UpgradePrice(house.Level) + 80, "next shipyard tier budget", 150);
        Await(pilot, () => game.Credits >= Campaign.UpgradePrice(house.Level) &&
            house.Stock.Covers(Campaign.UpgradeCost(house.Level)), 310, "next Wake shipyard tier");
        pilot.Command(new Upgrade(Catalog.Home));
    }
    var capital = Catalog.Ship(Hull.Capital);
    FundWake(pilot, capital.Price + capital.Crew * 58 + 450, "capital commission budget", 310);
    CollectYardMaterials(pilot, capital.Materials);
    FundWake(pilot, capital.Price + capital.Crew * 58 + 110, "funded capital order", 210);
    if (!house.Stock.Covers(capital.Materials)) CollectYardMaterials(pilot, capital.Materials);
    Await(pilot, () => game.Credits >= capital.Price + capital.Crew * 58 && house.Stock.Covers(capital.Materials),
        230, "capital hull and crew", capital.Price + capital.Crew * 58);
    var flagship = CreateCrew(pilot, Hull.Capital);
    pilot.Mark("18a-capital-commission");
    pilot.Command(new SwitchFlagship(flagship));
    var rival = game.State.Sectors.First(sector => sector.Port is { Owner: not Banner.Freehold } port &&
        port.Has(Facility.Shipyard)).Port!.Owner;
    if (game.Between(Banner.Freehold, rival) != Relation.War)
    {
        var channel = game.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == rival);
        Await(pilot, () => channel.ChangedAt == 0 || game.State.Tick >= channel.ChangedAt + 30 * 60, 40, "war posture cooldown");
        pilot.Command(new SetRelation(rival, Relation.War));
    }
    EngageFromHelm(pilot, rival);
}

static void CollectYardMaterials(Pilot pilot, Load required)
{
    var game = pilot.Game;
    var depot = game.At(Catalog.Home).Port!;
    foreach (var material in new[] { Material.Alloy, Material.Cells })
    {
        var need = required[material] + 3;
        if (depot.Stock[material] >= need) continue;
        var suppliers = game.State.Sectors.Where(sector => sector.Port is { } port &&
            (port.Owner == Banner.Freehold && sector.Id != Catalog.Home && port.Stock[material] > 0 ||
                port.Has(Facility.Exchange) && port.MarketStock[material] > 0) &&
            game.Accessible(Banner.Freehold, sector.Id) &&
            LaneDistance(game, Catalog.Home, sector.Id) < Catalog.SectorCount)
            .OrderBy(sector => LaneDistance(game, Catalog.Home, sector.Id))
            .ThenByDescending(sector => sector.Port!.Stock[material] + sector.Port.MarketStock[material]).ToArray();
        foreach (var supplier in suppliers)
        {
            var missing = need - depot.Stock[material] - pilot.Ship.Cargo[material];
            if (missing <= 0) break;
            MoveToPort(pilot, supplier.Id);
            var port = supplier.Port!;
            var stock = supplier.Id != Catalog.Home && port.Owner == Banner.Freehold
                ? Math.Max(0, port.Stock[material] - (material == Material.Cells ? 4 : 0)) : 0;
            var fromDepot = Math.Min(missing, stock);
            if (fromDepot > 0) pilot.Command(new Store(material, fromDepot));
            var order = Math.Min(missing - fromDepot, port.MarketStock[material]);
            while (order > 0 && !pilot.TryAvailable(new Exchange(material, order)).Ok) order--;
        }
        MoveToPort(pilot, Catalog.Home);
        if (pilot.Ship.Cargo[material] > 0)
            pilot.Command(new Store(material, -pilot.Ship.Cargo[material]));
    }
}

static void MoveToPort(Pilot pilot, SectorId endpoint)
{
    if (pilot.Ship.Sector != endpoint) pilot.Travel(endpoint);
    pilot.Dock();
}

static void BuildRelayAtOwnedPort(Pilot pilot, SectorId at)
{
    var game = pilot.Game;
    var recipe = Catalog.Station(Facility.Relay);
    ReturnToWake(pilot);
    FundWake(pilot, recipe.Price + 310, "relay retrofit", 90);
    Await(pilot, () => game.Local.Port!.Stock.Covers(recipe.Cost), 120, "relay retrofit materials");
    pilot.Command(new Store(Material.Alloy, recipe.Cost.Alloy));
    pilot.Command(new Store(Material.Cells, recipe.Cost.Cells + Math.Min(6, game.Local.Port!.Stock.Cells - recipe.Cost.Cells)));
    MoveToPort(pilot, at);
    // Construction at a friendly berth consumes the local depot.
    pilot.Command(new Store(Material.Alloy, -recipe.Cost.Alloy));
    pilot.Command(new Store(Material.Cells, -pilot.Ship.Cargo.Cells));
    pilot.Command(new Construct(at, Facility.Relay));
}

static void ExerciseFrontierRecovery(Pilot pilot, IReadOnlyList<SectorId> owned)
{
    var game = pilot.Game;
    const int replacement = 6;
    // Below 60% integrity even a stocked relay can lose its charge between
    // cycles. Stage repair alloy before draining a relay so its neighbors can carry the outage.
    foreach (var site in owned.Where(id => id != Catalog.Home).OrderBy(id => game.At(id).Port!.Integrity))
    {
        var relay = game.At(site).Port!;
        var missing = (int)Math.Ceiling(relay.MaximumIntegrity * .6) - relay.Integrity;
        if (missing <= 0) continue;
        MoveToPort(pilot, Catalog.Home);
        var alloy = Math.Min((missing + 19) / 20, Math.Min(game.Local.Port!.Stock.Alloy,
            Math.Min(pilot.Ship.Capacity - pilot.Ship.Cargo.Total, game.AvailableCapacity(site, false))));
        if (alloy <= 0) continue;
        pilot.Command(new Store(Material.Alloy, alloy));
        MoveToPort(pilot, site);
        var unload = Math.Min(alloy, game.AvailableCapacity(site, false));
        if (unload > 0) pilot.Command(new Store(Material.Alloy, -unload));
        MoveToPort(pilot, Catalog.Home);
    }
    // Carry enough reserve into the outage to avoid selling the other
    // relays' emergency stock to pay for replacement cells.
    for (var trip = 0; trip < 3 && owned.Any(id => game.At(id).Port!.Stock.Cells < 6); trip++)
        ResupplyCorridor(pilot, owned, reserveSeconds: 140);
    var candidates = owned.Where(id => id != Catalog.Home && game.At(id).Port is { Stock.Cells: > 0 } relay &&
            relay.Stock.Cells < pilot.Ship.Capacity - replacement && !relay.Has(Facility.Refinery) &&
            !game.State.Ships.Any(ship => ship is { Banner: Banner.Freehold, Alive: true, Order.Duty: Duty.Haul,
                Order.Material: Material.Cells } && ship.Order.Destination == id))
        .OrderBy(id => LaneDistance(game, pilot.Ship.Sector, id))
        .ThenBy(id => game.Network.Neighbors(id).ToArray().Count(owned.Contains)).ThenBy(id => id.Value).ToArray();
    var at = candidates[0];
    // The withdrawn lot supplies the other relays through the outage, so a lean
    // corridor interrupts its best-stocked connected relay rather than its nearest.
    if (owned.Count(id => id != at && game.At(id).Port!.Stock.Cells < 6) >= 2)
        at = candidates.Where(id => game.Linked(Catalog.Home, id))
            .OrderByDescending(id => game.At(id).Port!.Stock.Cells).DefaultIfEmpty(at).First();
    var sector = game.At(at);
    var port = sector.Port!;
    var others = owned.Where(id => id != at).ToArray();
    MoveToPort(pilot, at);
    for (var refill = 0; refill < 10 && game.ConnectedClaims() < 7; refill++)
    {
        ResupplyCorridor(pilot, owned);
        MoveToPort(pilot, at);
    }
    var initialConnected = game.ConnectedClaims();
    Check.That(initialConnected >= 7 && sector.Controller == Banner.Freehold && game.Supplied(at),
        $"Recovery exercise did not start with an operating seven-sector corridor ({initialConnected}; " +
        $"{string.Join(", ", owned.Select(id => $"{id.Value}:{game.At(id).Port?.Stock.Cells}/{game.At(id).Port?.SupplySeconds}"))}).");
    Console.WriteLine("    starting recovery: " + string.Join(", ", owned.Select(id =>
        $"{id.Value}:{game.At(id).Port?.Stock.Cells}/{game.At(id).Port?.SupplySeconds}/{game.At(id).Controller}")));
    var removed = port.Stock.Cells;
    var previousCargo = pilot.Ship.Cargo.Cells;
    if (pilot.Ship.Capacity - pilot.Ship.Cargo.Total < removed + replacement)
    {
        ReturnToWake(pilot);
        MoveToPort(pilot, at);
        removed = port.Stock.Cells;
        previousCargo = pilot.Ship.Cargo.Cells;
    }
    var held = previousCargo + removed;
    pilot.Command(new Store(Material.Cells, removed));
    pilot.ConfirmResume(5 * Campaign.TicksPerSecond, context: "interrupted relay");
    Check.That(port.Owner == Banner.Freehold && port.Stock.Cells == 0 && pilot.Ship.Cargo.Cells == held,
        "A relay outage altered ownership, inventory or physical withdrawn cargo.");
    Await(pilot, () => !game.Supplied(at), 40, "relay capacitor to discharge");
    Check.That(game.ConnectedClaims() < initialConnected, "The unpowered relay still counted in the corridor.");
    pilot.Mark($"20-claim-unpowered-{at.Value}");
    // A starved relay holds its claim for the supply grace period, then decays
    // from at most full strength at one second per second. That outage outlasts
    // the spare charge of a lean corridor, so spend the grace period moving the
    // withdrawn lot to the other relays, as a player would, and end at the Wake.
    var outageSeconds = Campaign.ClaimSupplyGraceSeconds + Campaign.MaximumClaimStrength + 10;
    var outageStarted = game.State.Tick;
    for (var refill = 0; refill < 3 && pilot.Ship.Cargo.Cells > 0 &&
        game.State.Tick - outageStarted < Campaign.ClaimSupplyGraceSeconds * Campaign.TicksPerSecond; refill++)
        LevelCorridor(pilot, others, 14, buy: false);
    MoveToPort(pilot, Catalog.Home);
    Check.That(sector.Controller == Banner.Freehold || game.State.Tick - outageStarted >=
        Campaign.ClaimSupplyGraceSeconds * Campaign.TicksPerSecond, "The claim lapsed inside its supply grace period.");
    Await(pilot, () => sector.Controller is null,
        Math.Max(1, outageSeconds - (int)((game.State.Tick - outageStarted) / Campaign.TicksPerSecond)),
        "unsupported claim to lapse");
    Check.That(port.Owner == Banner.Freehold && port.Stock.Cells == 0,
        "A relay outage altered ownership or the starved relay's inventory.");
    pilot.Mark($"20-claim-lost-{at.Value}");

    // Load a replacement lot at the Wake. Cells still aboard count. The longer
    // outage can leave the Wake depot short, so fall back to its exchange and
    // then to another relay's depot before waiting on the refinery.
    int Loose() => pilot.Ship.Cargo.Cells;
    if (Loose() < replacement && game.Local.Port!.Stock.Cells >= replacement)
        pilot.Command(new Store(Material.Cells, replacement - Loose()));
    if (Loose() < replacement && game.Local.Port!.MarketStock.Cells >= replacement - Loose())
        pilot.TryAvailable(new Exchange(Material.Cells, replacement - Loose()));
    if (Loose() < replacement && others.Where(id => id != Catalog.Home &&
            game.At(id).Port!.Stock.Cells >= replacement - Loose() + 8)
        .OrderBy(id => LaneDistance(game, Catalog.Home, id)).ThenBy(id => id.Value)
        .Select(id => (SectorId?)id).FirstOrDefault() is { } donor)
    {
        MoveToPort(pilot, donor);
        pilot.Command(new Store(Material.Cells, replacement - Loose()));
        MoveToPort(pilot, Catalog.Home);
    }
    if (Loose() < replacement)
    {
        Await(pilot, () => game.Local.Port!.Stock.Cells >= replacement - Loose(), 95, "replacement cells for interrupted relay");
        pilot.Command(new Store(Material.Cells, replacement - Loose()));
    }
    if (owned.Any(id => id != Catalog.Home && id != at && game.At(id).Port!.Stock.Cells < 4))
    {
        var spare = Math.Max(0, Math.Min(game.Local.Port!.Stock.Cells - 4,
            Math.Min(12, pilot.Ship.Capacity - pilot.Ship.Cargo.Total)));
        if (spare > 0) pilot.Command(new Store(Material.Cells, spare));
        var buy = Math.Min(game.Local.Port!.MarketStock.Cells,
            Math.Min(20 - spare, pilot.Ship.Capacity - pilot.Ship.Cargo.Total));
        while (buy > 0 && !pilot.TryAvailable(new Exchange(Material.Cells, buy)).Ok) buy /= 2;
    }
    pilot.Mark($"20-claim-routes-{at.Value}");
    MoveToPort(pilot, at);
    var aboard = pilot.Ship.Cargo.Cells;
    pilot.Command(new Store(Material.Cells, -replacement));
    Check.That(port.Stock.Cells == replacement && pilot.Ship.Cargo.Cells == aboard - replacement,
        "The recovery delivery duplicated, lost or diverted the replacement cells.");
    Await(pilot, () => sector.Controller == Banner.Freehold, 70, "replacement lot to restore the claim");
    Check.That(game.Supplied(at), "The physically delivered lot did not restore the named relay.");
    Console.WriteLine("    after six-cell recovery: " + string.Join(", ", owned.Select(id =>
        $"{id.Value}:{game.At(id).Port?.Stock.Cells}/{game.At(id).Port?.SupplySeconds}/{game.At(id).Controller}")));
    const int holdSeconds = 20;
    bool EntireCorridorSupplied(Campaign campaign) => owned.All(id => campaign.ProofEndpointsInCorridor(
        new(CorridorEvidence.ReserveEndurance, Catalog.Home, id), fullySupplied: true));
    bool Holding(Campaign campaign) => EntireCorridorSupplied(campaign) && campaign.Supplied(at) &&
        campaign.At(at).Controller == Banner.Freehold;
    // Damaged relays recharge in short bursts behind a cooldown and can flicker
    // even with cells in the depot. Simulate the hold on a copy first, so the
    // restored marker is only placed when the next 20 seconds stay supplied.
    bool ReadyForHold()
    {
        if (!Holding(game)) return false;
        var trial = Campaign.Deserialize(game.Serialize());
        for (var second = 0; second < holdSeconds; second++)
        {
            Check.Tick(trial, Campaign.TicksPerSecond);
            if (!Holding(trial)) return false;
        }
        return true;
    }
    var fundTrips = 0;
    for (var refill = 0; refill < 24 && !ReadyForHold(); refill++)
    {
        // A broke corridor in cell deficit sells Wake stock abroad so it can buy cells.
        if (pilot.Ship.Cargo.Cells < 6 && game.Credits < 150 && fundTrips++ < 2)
            RaiseCashAbroad(pilot, 1200);
        if (pilot.Ship.Cargo.Cells < 15 && game.Credits < 150 && !owned.Any(id => game.At(id).Port!.Stock.Cells > 16))
            ProcessRecoveryIce(pilot, owned);
        if (!LevelCorridor(pilot, owned, 10, buy: !owned.Any(id => game.At(id).Port!.Stock.Cells > 16)))
            ResupplyCorridor(pilot, owned, reserveSeconds: 105);
    }
    Check.That(ReadyForHold(),
        "Could not secure the restored corridor: " + string.Join(", ",
            owned.Select(id => $"{id.Value}:{game.At(id).Port?.Stock.Cells}/{game.At(id).Port?.SupplySeconds}/hp{game.At(id).Port?.Integrity}/" +
            $"{game.At(id).Port?.Owner}/{game.At(id).Controller}/{game.At(id).HostileSeconds}")));
    pilot.Mark($"20-claim-restored-{at.Value}");
    pilot.ConfirmResume(holdSeconds * Campaign.TicksPerSecond, context: "restored corridor", validate: () =>
        Check.That(Holding(game),
            $"The whole corridor did not stay supplied at tick {game.State.Tick}: {game.ConnectedClaims()} linked claims."));
    pilot.Mark($"20-claim-stable-{at.Value}");
    Console.WriteLine($"    {game.Spec(at).Name} recharged from {replacement} t delivered after {removed} t were withdrawn.");
}

// One supply trip that raises the poorest relays towards an even stock: buy
// cells on an exchange when credits allow, otherwise move cells from relays
// with a surplus, then deliver lowest endurance first. Returns false when no
// cells could be found to move.
static bool LevelCorridor(Pilot pilot, IReadOnlyList<SectorId> relays, int perRelay, bool buy = true)
{
    var game = pilot.Game;
    int Stock(SectorId at) => game.At(at).Port!.Stock.Cells;
    int Endurance(SectorId at) => 14 * Stock(at) + game.At(at).Port!.SupplySeconds;
    int Hops(SectorId to) => LaneDistance(game, pilot.Ship.Sector, to);
    int Shortfall() => relays.Sum(at => Math.Max(0, perRelay - Stock(at)));
    int Room() => pilot.Ship.Capacity - pilot.Ship.Cargo.Total;
    if (Shortfall() == 0) return false;
    var wanted = Math.Min(Room(), Shortfall() - pilot.Ship.Cargo.Cells);
    if (buy && wanted > 0)
    {
        var seller = game.State.Sectors.Where(sector => sector.Port is { MarketStock.Cells: >= 3 } port &&
                port.Has(Facility.Exchange) && game.Accessible(Banner.Freehold, sector.Id) &&
                Hops(sector.Id) < Catalog.SectorCount)
            .OrderBy(sector => Hops(sector.Id)).ThenBy(sector => sector.Id.Value).FirstOrDefault();
        if (seller is not null)
        {
            var ask = Math.Max(1, game.Market(seller.Id, Material.Cells).Ask);
            var units = Math.Min(wanted, Math.Min(seller.Port!.MarketStock.Cells, (game.Credits - 60) / ask));
            if (units > 0)
            {
                MoveToPort(pilot, seller.Id);
                units = Math.Min(units, Math.Min(Room(), game.Local.Port!.MarketStock.Cells));
                while (units > 0 && !pilot.TryAvailable(new Exchange(Material.Cells, units)).Ok) units /= 2;
            }
        }
    }
    if (pilot.Ship.Cargo.Cells == 0)
    {
        var donor = relays.Where(at => Stock(at) > perRelay + 6).OrderByDescending(Stock)
            .ThenBy(at => at.Value).Select(at => (SectorId?)at).FirstOrDefault();
        if (donor is not { } from) return false;
        MoveToPort(pilot, from);
        var take = Math.Min(Room(), Stock(from) - perRelay);
        if (take > 0) pilot.Command(new Store(Material.Cells, take));
    }
    var delivered = false;
    var pending = relays.Where(at => Stock(at) < perRelay).ToList();
    while (pilot.Ship.Cargo.Cells > 0 && pending.Count > 0)
    {
        var endpoint = pending.OrderBy(at => Endurance(at) + 22 * Hops(at)).ThenBy(at => at.Value).First();
        pending.Remove(endpoint);
        MoveToPort(pilot, endpoint);
        var give = Math.Min(pilot.Ship.Cargo.Cells, Math.Max(0, perRelay - Stock(endpoint)));
        give = Math.Min(give, game.AvailableCapacity(endpoint, false));
        if (give <= 0) continue;
        pilot.Command(new Store(Material.Cells, -give));
        delivered = true;
    }
    return delivered;
}

static void ProcessRecoveryIce(Pilot pilot, IReadOnlyList<SectorId> owned)
{
    var game = pilot.Game;
    if (pilot.Ship.Fit.Plant != Module.Fractionator) return;
    var room = pilot.Ship.Capacity - pilot.Ship.Cargo.Total;
    if (room < 8) return;
    var origin = pilot.Ship.Sector;
    var source = owned.Where(at => game.FindLane(origin, at, Banner.Freehold, false, out _, out _) &&
            (game.At(at).Port!.Stock.Ice > 0 || game.At(at).Rocks.Any(rock => rock.Material == Material.Ice && rock.Units > 0)))
        .OrderByDescending(at => game.At(at).Port!.Stock.Ice >= Math.Min(room, 46))
        .ThenBy(at => LaneDistance(game, origin, at)).ThenByDescending(at => game.At(at).Port!.Stock.Ice)
        .Select(at => (SectorId?)at).FirstOrDefault();
    if (source is not { } at) return;
    MoveToPort(pilot, at);
    var desired = Math.Min(room, 46);
    var stocked = Math.Min(desired, game.Local.Port!.Stock.Ice);
    if (stocked > 0) pilot.Command(new Store(Material.Ice, stocked));
    var visited = new HashSet<Rock>();
    while (pilot.Ship.Cargo.Ice < desired && pilot.Ship.Cargo.Total < pilot.Ship.Capacity && visited.Count < 6)
    {
        var rock = game.Local.Rocks.Where(rock => rock.Material == Material.Ice && !visited.Contains(rock))
            .Where(rock => game.Local.Rocks.All(other => other == rock ||
                Vector2.Distance(rock.Position, other.Position) > rock.Radius + other.Radius + 75))
            .MinBy(rock => Vector2.DistanceSquared(pilot.Ship.Position, rock.Position));
        if (rock is null) break;
        visited.Add(rock);
        pilot.Mine(rock, desired - pilot.Ship.Cargo.Ice, material: Material.Ice);
    }
    pilot.Dock();
    while (pilot.Ship.Cargo.Ice >= 2)
    {
        if (pilot.Ship.Heat > 82) pilot.Tick(Campaign.TicksPerSecond);
        else pilot.Command(new ServicePlant(Material.Ice));
    }
}

static void SellHomeStockAbroad(Pilot pilot, Material material, int quantity, SectorId? market = null)
{
    var game = pilot.Game;
    ReturnToWake(pilot);
    var port = game.At(Catalog.Home).Port!;
    var load = Math.Min(quantity, Math.Min(pilot.Ship.Capacity - pilot.Ship.Cargo.Total, port.Stock[material]));
    if (load <= 0) return;
    var destination = market ?? new SectorId(4);
    var requested = game.QuoteBuyer(destination, material, load).ExecutableUnits;
    if (requested == 0 || !game.FindLane(Catalog.Home, destination, Banner.Freehold, false, out _, out _)) return;
    pilot.Command(new Store(material, requested));
    MoveToPort(pilot, destination);
    var quote = game.QuoteBuyer(destination, material, pilot.Ship.Cargo[material]);
    if (quote.ExecutableUnits > 0) pilot.Command(new Exchange(material, -quote.ExecutableUnits));
    ReturnToWake(pilot);
}

static void RaiseCashAbroad(Pilot pilot, int target)
{
    var game = pilot.Game;
    ReturnToWake(pilot);
    if (!game.State.Progress.Won)
    {
        RaiseCorridorFunds(pilot, target);
        return;
    }
    for (var trip = 0; trip < 8 && game.Credits < target; trip++)
    {
        var yards = game.State.Sectors.Where(sector => sector.Port is { Owner: Banner.Freehold } &&
            game.FindLane(pilot.Ship.Sector, sector.Id, Banner.Freehold, false, out _, out _)).ToArray();
        var exchanges = game.State.Sectors.Where(sector => sector.Port is { } port && port.Has(Facility.Exchange) &&
            game.Accessible(Banner.Freehold, sector.Id)).ToArray();
        var choices = (from source in yards
                       from market in exchanges
                       let pickup = LaneDistance(game, pilot.Ship.Sector, source.Id)
                       let delivery = LaneDistance(game, source.Id, market.Id)
                       where pickup < Catalog.SectorCount && delivery < Catalog.SectorCount
                       from material in Catalog.Materials
                       let reserve = material == Material.Alloy && source.Id == Catalog.Home ? 25 :
                            material == Material.Cells && !game.State.Progress.Won ? 14 : 0
                       let load = Math.Min(pilot.Ship.Capacity - pilot.Ship.Cargo.Total, source.Port!.Stock[material] - reserve)
                       where load > 0
                       let units = game.QuoteBuyer(market.Id, material, load).ExecutableUnits
                       let score = units * game.Market(market.Id, material).Bid / (1f + 0.24f * (pickup + delivery))
                       where units > 0
                       orderby score descending, source.Id.Value, market.Id.Value, material
                       select (Source: source.Id, Buyer: market.Id, Material: material, Units: units, Score: score))
                       .FirstOrDefault();
        if (choices.Score == 0) break;
        MoveToPort(pilot, choices.Source);
        var withdrawal = Math.Min(pilot.Ship.Capacity - pilot.Ship.Cargo.Total,
            Math.Min(choices.Units, game.Local.Port!.Stock[choices.Material]));
        if (withdrawal <= 0) continue;
        pilot.Command(new Store(choices.Material, withdrawal));
        MoveToPort(pilot, choices.Buyer);
        var sold = game.QuoteBuyer(choices.Buyer, choices.Material, pilot.Ship.Cargo[choices.Material]).ExecutableUnits;
        if (sold > 0) pilot.Command(new Exchange(choices.Material, -sold));
        if (pilot.Ship.Cargo.Total > pilot.Ship.Capacity / 5) ReturnToWake(pilot);
    }
    ReturnToWake(pilot);
}

static void RaiseCorridorFunds(Pilot pilot, int target)
{
    var game = pilot.Game;
    for (var trip = 0; trip < 9 && game.Credits < target; trip++)
    {
        var home = game.At(Catalog.Home).Port!;
        var choices = (from market in game.State.Sectors
                       where market.Port is { } port && port.Has(Facility.Exchange) &&
                            game.Accessible(Banner.Freehold, market.Id) &&
                            game.FindLane(Catalog.Home, market.Id, Banner.Freehold, false, out _, out _)
                       from material in Catalog.Materials
                       let reserve = material == Material.Alloy ? 25 : material == Material.Cells ? 12 : material == Material.Ore ? 8 : 0
                       let load = Math.Min(pilot.Ship.Capacity - pilot.Ship.Cargo.Total, home.Stock[material] - reserve)
                       where load > 0
                       let units = game.QuoteBuyer(market.Id, material, load).ExecutableUnits
                       let score = units * game.Market(market.Id, material).Bid * (market.Id == Catalog.Home ? 2 : 1)
                       where units > 0
                       orderby score descending, market.Id.Value, material
                       select (market.Id, material, units, score)).FirstOrDefault();
        if (choices.score == 0) break;
        SellHomeStockAbroad(pilot, choices.material, choices.units, choices.Id);
    }
}

static int LaneDistance(Campaign game, SectorId from, SectorId to) =>
    game.FindLane(from, to, Banner.Freehold, false, out _, out var hops) ? hops : Catalog.SectorCount;

static void StartTradeIndustry(Pilot pilot)
{
    var game = pilot.Game;
    var home = game.At(Catalog.Home).Port!;
    var tender = Catalog.Ship(Hull.Hauler);
    Await(pilot, () => game.Credits > tender.Price + tender.Crew * 58 + 200 && home.Stock.Covers(tender.Materials),
        185, "trade charter and procurement tender");
    var ship = game.Find(CreateCrew(pilot, Hull.Hauler))!;
    foreach (var material in new[] { Material.Cells })
    {
        var suppliers = game.State.Sectors.Where(sector => sector.Port is { Owner: not Banner.Freehold } port &&
            port.Has(Facility.Exchange) && port.MarketStock[material] > 0 && game.Accessible(Banner.Freehold, sector.Id) &&
            game.FindLane(Catalog.Home, sector.Id, Banner.Freehold, false, out _, out _))
            .OrderBy(sector => LaneDistance(game, Catalog.Home, sector.Id))
            .ThenByDescending(sector => sector.Port!.Stock[material] + sector.Port.MarketStock[material])
            .ThenBy(sector => game.Market(sector.Id, material).Ask).Take(5).ToArray();
        Check.That(suppliers.Length > 0, $"No accessible {material} supplier for trade-led opening.");
        if (ship.Fuel <= 14)
        {
            if (pilot.Ship.Cargo.Cells == 0 && pilot.Ship.Capacity - pilot.Ship.Cargo.Total >= 1)
            {
                if (home.MarketStock.Cells > 0) pilot.TryAvailable(new Exchange(Material.Cells, 1));
                else if (home.Stock.Cells > 0) pilot.Command(new Store(Material.Cells, 1));
            }
            pilot.TryAvailable(new DeliverFuel(ship.Id));
        }
        var target = material == Material.Alloy ? 32 : 16;
        var delivered = false;
        foreach (var supplier in suppliers)
        {
            var source = supplier.Id;
            var previousDeliveries = ship.Deliveries;
            var previousMargin = ship.LifetimeMargin;
            pilot.Command(new Assign(ship.Id, new(Duty.Haul, source, Catalog.Home, material, StockTarget: target)));
            for (var i = 0; i < 120 && !(ship.Deliveries > previousDeliveries && ship.LifetimeMargin < previousMargin); i++)
            {
                pilot.Tick(60, new(0, 0, true, false, false, false));
                if (i % 30 == 0)
                {
                    pilot.FileAll();
                    RaiseWakeFunds(pilot);
                }
            }
            if (ship.Deliveries > previousDeliveries && ship.LifetimeMargin < previousMargin)
            {
                delivered = true;
                break;
            }
        }
        Check.That(delivered, $"First paid {material} shipment did not arrive. " +
            $"Status: {ship.Status}; sector {ship.Sector.Value}; fuel {ship.Fuel}; hold {ship.Cargo.Total}/{ship.Capacity}; credits {game.Credits}; " +
            $"markets {string.Join(",", suppliers.Select(sector => $"{sector.Id.Value}:{sector.Port!.MarketStock[material]}/{sector.Port.Stock[material]}"))}.");
    }
    pilot.Command(new Assign(ship.Id, Order.StandbyAt(ship.Sector)));
    Check.That(!home.Has(Facility.Refinery), "Trade-led opening relied on a local refinery before paid procurement.");
    pilot.Mark("06-import-fleet");
    Await(pilot, () => home.Stock.Covers(Catalog.Station(Facility.Refinery).Cost) &&
        game.Credits >= Catalog.Station(Facility.Refinery).AdjustedBuildPrice(Catalog.CountFacilities(home.Facilities)),
        300, "commercial capital for the refinery", Catalog.Station(Facility.Refinery).AdjustedBuildPrice(Catalog.CountFacilities(home.Facilities)));
    pilot.Command(new Construct(Catalog.Home, Facility.Refinery));
    pilot.FileAll();
}

static void Await(Pilot pilot, Func<bool> ready, int seconds, string milestone, int reserveCredits = 0)
{
    for (var i = 0; i < seconds && !ready(); i++)
    {
        pilot.Tick(60, new(0, 0, true, false, false, false));
        if (i % 30 == 0)
        {
            pilot.FileAll();
            RaiseWakeFunds(pilot);
        }
    }
    Check.That(ready(), $"Timed out waiting for {milestone} at {pilot.Game.State.Tick / 60}s / {pilot.Game.Credits} cr. " +
        $"Wake stock {pilot.Game.At(Catalog.Home).Port?.Stock} refinery={pilot.Game.At(Catalog.Home).Port?.Has(Facility.Refinery)}. " +
        string.Join(" | ", pilot.Game.State.Ships.Where(ship => ship.Banner == Banner.Freehold).Select(ship =>
            $"{ship.Name}: {ship.Status} [sector {ship.Sector.Value}, fuel {ship.Fuel}, hold {ship.Cargo.Total}/{ship.Capacity}]")));
}

static void RaiseWakeFunds(Pilot pilot)
{
    if (pilot.Ship is not { Docked: true } ship || ship.Sector != Catalog.Home ||
        pilot.Game.Local.Port is not { Owner: Banner.Freehold } port) return;
    var game = pilot.Game;
    var stalledMiners = game.State.Ships.Where(worker => worker is { Alive: true, Banner: Banner.Freehold, Order.Duty: Duty.Mine,
        Voyage: Voyage.Waiting } && !worker.Order.ProspectNearby && worker.Id != game.Flagship.Id && worker.Withdrawal is null &&
        worker.Posting is null && worker.Freight is null).ToArray();
    foreach (var worker in stalledMiners)
        pilot.Command(new Assign(worker.Id, worker.Order with { ProspectNearby = true }));
    foreach (var material in new[] { Material.Relics, Material.Silica, Material.Ice, Material.Cells, Material.Alloy, Material.Ore })
    {
        var reserve = material switch { Material.Cells => 48, Material.Alloy => 48, Material.Ice => 18, Material.Ore => 24, _ => 6 };
        var quantity = Math.Min(ship.Capacity - ship.Cargo.Total, port.Stock[material] - reserve);
        if (quantity <= 0) continue;
        var quote = game.QuoteBuyer(Catalog.Home, material, quantity);
        if (quote.ExecutableUnits < 1) continue;
        pilot.Command(new Store(material, quote.ExecutableUnits));
        pilot.Command(new Exchange(material, -quote.ExecutableUnits));
    }
    var cellRoom = Math.Min(ship.Capacity - ship.Cargo.Total, 60 - port.Stock.Cells);
    var buyCells = Math.Min(cellRoom, port.MarketStock.Cells);
    if (buyCells > 0 && ship.Cargo.Total == 0 && !game.State.Progress.Won && game.State.Progress.CorridorProof is not null &&
        game.Credits >= buyCells * game.Market(Catalog.Home, Material.Cells).Ask)
    {
        if (pilot.TryAvailable(new Exchange(Material.Cells, buyCells)).Ok)
            pilot.Command(new Store(Material.Cells, -buyCells));
    }
}

static void ReturnToWake(Pilot pilot)
{
    if (pilot.Ship.Sector != Catalog.Home) pilot.Travel(Catalog.Home);
    pilot.Dock();
    if (pilot.Ship.Cargo.Total != 0)
    {
        var game = pilot.Game;
        var port = game.Local.Port!;
        var depot = Catalog.Station(Facility.Depot);
        if (game.AvailableCapacity(Catalog.Home, false) < pilot.Ship.Cargo.Total && !port.Has(Facility.Depot) &&
            (port.Stock + pilot.Ship.Cargo).Covers(depot.Cost) &&
            game.Credits >= depot.AdjustedBuildPrice(Catalog.CountFacilities(port.Facilities)))
            pilot.Command(new Construct(Catalog.Home, Facility.Depot));
        var overflow = Math.Max(0, pilot.Ship.Cargo.Total - game.AvailableCapacity(Catalog.Home, false));
        foreach (var material in Catalog.Materials)
        {
            if (overflow == 0) break;
            var forSale = Math.Min(overflow, pilot.Ship.Cargo[material]);
            if (forSale == 0) continue;
            var quote = game.QuoteBuyer(Catalog.Home, material, forSale);
            if (quote.ExecutableUnits == 0) continue;
            pilot.Command(new Exchange(material, -quote.ExecutableUnits));
            overflow -= quote.ExecutableUnits;
        }
        UnloadAtFriendlyDepot(pilot);
        if (pilot.Ship.Cargo.Total == 0) return;

        var nearby = game.State.Sectors.Where(sector => sector.Id != Catalog.Home &&
            sector.Port is { Owner: Banner.Freehold } && game.AvailableCapacity(sector.Id, false) > 0 &&
            game.FindLane(Catalog.Home, sector.Id, Banner.Freehold, false, out _, out _))
            .OrderByDescending(sector => game.AvailableCapacity(sector.Id, false)).ToArray();
        foreach (var yard in nearby)
        {
            if (pilot.Ship.Cargo.Total == 0) break;
            MoveToPort(pilot, yard.Id);
            UnloadAtFriendlyDepot(pilot);
        }
        MoveToPort(pilot, Catalog.Home);
        Await(pilot, () => game.AvailableCapacity(Catalog.Home, false) >= pilot.Ship.Cargo.Total,
            100, "depot room for retained cargo");
        UnloadAtFriendlyDepot(pilot);
    }
}

static void UnloadAtFriendlyDepot(Pilot pilot)
{
    foreach (var material in Catalog.Materials)
    {
        var amount = Math.Min(pilot.Ship.Cargo[material], pilot.Game.AvailableCapacity(pilot.Ship.Sector, false));
        if (amount > 0) pilot.Command(new Store(material, -amount));
    }
}

static bool EstablishClaim(Pilot pilot, SectorId at)
{
    var game = pilot.Game;
    ReturnToWake(pilot);
    var home = game.At(Catalog.Home).Port!;
    var relay = Catalog.Station(Facility.Relay);
    var freeForCells = pilot.Ship.Capacity - pilot.Ship.Cargo.Total - relay.Cost.Alloy;
    FundWake(pilot, relay.Price + 240, $"frontier reserve for {game.Spec(at).Name}", 180);
    Await(pilot, () => game.Credits >= relay.Price + 160 && home.Stock.Alloy >= relay.Cost.Alloy &&
        home.Stock.Cells >= relay.Cost.Cells + 6,
        240, $"frontier kit for {game.Spec(at).Name}");
    pilot.Command(new Store(Material.Alloy, relay.Cost.Alloy));
    pilot.Command(new Store(Material.Cells, Math.Min(freeForCells, Math.Min(19, home.Stock.Cells))));
    pilot.Travel(at);
    if (game.Local.Port is not null) return false;
    pilot.FlyTo(new(0, 177), 45, 75);
    if (game.Local.Port is not null) return false;
    pilot.Command(new Construct(at, Facility.Relay));
    pilot.Dock();
    pilot.Command(new Store(Material.Cells, -pilot.Ship.Cargo.Cells));
    return true;
}

static List<SectorId> OwnedCorridor(Campaign game)
{
    var owned = new List<SectorId>();
    if (game.At(Catalog.Home).Port?.Owner != Banner.Freehold) return owned;
    owned.Add(Catalog.Home);
    for (var i = 0; i < owned.Count; i++)
        foreach (var sector in game.State.Sectors)
            if (sector.Port?.Owner == Banner.Freehold && game.Linked(owned[i], sector.Id) && !owned.Contains(sector.Id))
                owned.Add(sector.Id);
    return owned;
}

static bool GameCanFlip(Campaign game, SectorId at) =>
    game.At(at).Port is { Owner: not Banner.Freehold } port && game.GetCommercialInfluence(at) >= 100 &&
    game.Between(Banner.Freehold, port.Owner) != Relation.War && game.At(at).HostileSeconds == 0;

static SectorId BestFront(Campaign game, bool preferCapture = false, int[]? expeditions = null)
{
    var connected = OwnedCorridor(game);
    var islands = game.State.Sectors.Where(sector => sector.Port?.Owner == Banner.Freehold && !connected.Contains(sector.Id))
        .Select(sector => sector.Id).ToArray();
    var candidates = game.State.Sectors
        .Where(candidate => candidate.Port?.Owner != Banner.Freehold &&
            connected.Any(owned => game.Linked(candidate.Id, owned)))
        .OrderBy(candidate => preferCapture && candidate.Port is null)
        .ThenBy(candidate => candidate.Port is { } port && port.Has(Facility.Shipyard))
        .ThenBy(candidate => expeditions?[candidate.Id.Value] ?? 0)
        .ThenByDescending(candidate => islands.Count(island => game.Linked(candidate.Id, island)))
        .ThenBy(candidate => candidate.Port is null ? 0 :
            game.Between(Banner.Freehold, candidate.Port.Owner) == Relation.War ? 1 :
            candidate.Port.Owner == Banner.Meridian ? 3 : 2)
        .ThenBy(candidate => candidate.Port?.Integrity ?? 0)
        .ThenBy(candidate => candidate.Id.Value).ToArray();
    Check.That(candidates.Length > 0, "No candidate connected to the Freehold corridor.");
    return candidates[0].Id;
}

static void EngageFromHelm(Pilot pilot, Banner opponent)
{
    var game = pilot.Game;
    bool CanFight(Ship contact) => contact.Alive && !contact.Docked && contact.TransitSeconds == 0 &&
        contact.Banner == opponent;
    var sectors = new HashSet<SectorId>();
    var totalShots = 0;
    var bestRange = float.PositiveInfinity;
    for (var sortie = 0; sortie < 4; sortie++)
    {
        var contacts = game.State.Ships.Where(CanFight).GroupBy(ship => ship.Sector)
            .Where(group => !sectors.Contains(group.Key) &&
                game.FindLane(pilot.Ship.Sector, group.Key, Banner.Freehold, true, out _, out _))
            .OrderBy(group => group.Sum(enemy => Catalog.Ship(enemy.Hull).HullPoints))
            .ThenBy(group => LaneDistance(game, pilot.Ship.Sector, group.Key)).ThenBy(group => group.Key.Value)
            .Select(group => (SectorId?)group.Key).FirstOrDefault();
        var yard = game.State.Sectors.FirstOrDefault(sector => !sectors.Contains(sector.Id) &&
            sector.Port is { } port && port.Owner == opponent && port.Has(Facility.Shipyard));
        var target = contacts ?? yard?.Id;
        if (target is not { } at) break;
        sectors.Add(at);
        pilot.Travel(at);
        var result = TryHelmPass(pilot, opponent, at, sortie == 0 ? 395 : 265);
        totalShots += result.Shots;
        bestRange = Math.Min(bestRange, result.Closest);
        if (!result.Hit) continue;
        pilot.Mark($"19-helm-hit-{at.Value}");
        return;
    }
    throw new InvalidOperationException($"No credited hostile hit after {totalShots} shots across {sectors.Count} sectors, " +
        $"with a closest range of {bestRange:0} u.");
}

static (bool Hit, int Shots, float Closest) TryHelmPass(Pilot pilot, Banner opponent, SectorId at, int standoff)
{
    var game = pilot.Game;
    bool CanFight(Ship contact) => contact.Alive && !contact.Docked && contact.TransitSeconds == 0 &&
        contact.Banner == opponent;
    var hit = false;
    var shots = 0;
    var closest = float.PositiveInfinity;
    Ship? target = null;
    void Observe(Signal notice)
    {
        if (notice.Source != pilot.Ship.Id) return;
        if (notice.Kind == NoticeKind.Shot) shots++;
        if (notice.Kind == NoticeKind.Hit && notice.Subject is { } victim && game.Find(victim)?.Banner == opponent) hit = true;
    }
    for (var attempt = 0; attempt < 490; attempt++)
    {
        var ship = pilot.Ship;
        if (target is null || !CanFight(target) || target.Sector != at)
            target = game.State.Ships.Where(contact => CanFight(contact) && contact.Sector == at)
                .MinBy(contact => Vector2.DistanceSquared(ship.Position, contact.Position));
        if (target is null)
        {
            pilot.Tick(5, new(0, .6f, false, false, false, false, Vector2.Zero), Observe);
            continue;
        }
        var distance = Vector2.Distance(ship.Position, target.Position);
        closest = Math.Min(closest, distance);
        var relativeVelocity = target.Velocity - ship.Velocity * .4f;
        var lead = target.Position + relativeVelocity * (distance / 860);
        lead = target.Position + relativeVelocity * (Vector2.Distance(ship.Position, lead) / 860);
        var bearing = Campaign.Wrap(Campaign.Angle(lead - ship.Position) - ship.Heading);
        var fire = distance < 650 && Math.Abs(bearing) < .065f;
        pilot.Tick(5, new(0, distance > standoff && Math.Abs(bearing) < .55f ? 1 : 0,
            distance < standoff, false, false, fire, lead), Observe);
        Check.That(ship.Sector == at && ship.Name != "Rescue Wren", "Flagship was lost during the tactical pass.");
        if (hit) return (true, shots, closest);
    }
    return (false, shots, closest);
}

static void FillRelics(Pilot pilot, int target)
{
    var game = pilot.Game;
    var worked = new HashSet<Rock>();
    for (var attempts = 0; attempts < 18 && pilot.Ship.Cargo.Relics < target && pilot.Ship.Cargo.Total < pilot.Ship.Capacity; attempts++)
    {
        var rock = game.Local.Rocks.Where(candidate => candidate.Material == Material.Relics && !worked.Contains(candidate) &&
                (!candidate.Scanned || candidate.Grade >= 3))
            .OrderByDescending(candidate => candidate.Scanned)
            .ThenBy(candidate => Vector2.DistanceSquared(pilot.Ship.Position, candidate.Position)).FirstOrDefault();
        if (rock is null) break;
        if (!rock.Scanned)
        {
            var towardShip = Vector2.Normalize(pilot.Ship.Position - rock.Position);
            pilot.FlyTo(rock.Position + towardShip * (rock.Radius + 140), 42, 50);
            pilot.Tick(Math.Max(1, pilot.Ship.ScanCooldown + 1), new(0, 0, true, true, false, false));
            if (!rock.Scanned || rock.Grade < 3)
            {
                worked.Add(rock);
                continue;
            }
        }
        pilot.Mine(rock, target - pilot.Ship.Cargo.Relics, assay: true, Material.Relics);
        worked.Add(rock);
    }
    Check.That(pilot.Ship.Cargo.Relics > 0, $"No recoverable relic lot in {game.Spec(game.Local.Id).Name} after surveying and assaying.");
}

static void FundWake(Pilot pilot, int credits, string milestone, int seconds)
{
    if (pilot.Game.State.Progress.Won && pilot.Game.Credits < credits)
    {
        foreach (var ship in pilot.Game.State.Ships.Where(ship => ship is { Alive: true, Banner: Banner.Freehold, Order.Duty: Duty.Mine } &&
            ship.Id != pilot.Ship.Id && pilot.Game.Local.Port?.Stock[ship.Order.Material] > 30).ToArray())
            pilot.Command(new Assign(ship.Id, Order.StandbyAt(ship.Sector)));
    }
    for (var trip = 0; trip < 5 && pilot.Game.Credits < credits; trip++) RaiseCashAbroad(pilot, credits);
    // An alloy glut can leave no bids for anything in the depots. Cut a
    // fresh lot against live demand instead of waiting for those bids to change.
    var game = pilot.Game;
    for (var lot = 0; lot < 6 && game.State.Progress.Won && game.Credits < credits && pilot.Ship.Sector == Catalog.Home; lot++)
    {
        var rock = game.Local.Rocks.Where(r => r.Units > 0 && game.QuoteBuyer(Catalog.Home, r.Material, 8).ExecutableUnits > 0)
            .MinBy(r => Vector2.DistanceSquared(pilot.Ship.Position, r.Position));
        if (rock is not null)
        {
            pilot.Mine(rock, Math.Min(24, rock.Units), material: rock.Material);
            pilot.Dock();
            foreach (var material in Catalog.Materials)
            {
                var sale = game.QuoteBuyer(Catalog.Home, material, pilot.Ship.Cargo[material]).ExecutableUnits;
                if (sale > 0) pilot.Command(new Exchange(material, -sale));
            }
            ReturnToWake(pilot);
        }
    }
    Await(pilot, () => pilot.Game.Credits >= credits, seconds, milestone, credits);
}

static void ResumeIceCrew(Pilot pilot, Port refinery)
{
    var game = pilot.Game;
    if (refinery.Stock.Ice >= 45 || game.Credits < 80 || game.State.Ships.Any(ship => ship is
        { Banner: Banner.Freehold, Alive: true, Order.Duty: Duty.Mine, Order.Material: Material.Ice }))
        return;
    var crew = game.State.Ships.FirstOrDefault(ship => ship is { Banner: Banner.Freehold, Alive: true,
        Hull: Hull.Miner, Order.Duty: Duty.Standby, UnpaidOrder.Material: Material.Ice });
    if (crew?.UnpaidOrder is { } order) pilot.Command(new Assign(crew.Id, order));
}

static void ResupplyCorridor(Pilot pilot, IReadOnlyList<SectorId> ownership,
    int retainedCells = 0, int reserveSeconds = 245)
{
    var game = pilot.Game;
    int Stock(SectorId at) => game.At(at).Port!.Stock.Cells;
    int Available() => pilot.Ship.Cargo.Cells - retainedCells;
    int Endurance(SectorId at) => 14 * Stock(at) + game.At(at).Port!.SupplySeconds;
    int Hops(SectorId from, SectorId to) => game.FindLane(from, to, Banner.Freehold, false, out _, out var hops)
        ? hops : int.MaxValue;

    var threatened = ownership.Where(at => Endurance(at) < reserveSeconds).OrderBy(Endurance).ThenBy(at => at.Value).ToList();
    if (threatened.Count == 0)
    {
        pilot.Tick(25 * Campaign.TicksPerSecond);
        return;
    }

    var kept = Available();
    var room = pilot.Ship.Capacity - pilot.Ship.Cargo.Total;
    if (kept < 15 && room > 0)
    {
        var depot = ownership.Where(at => Stock(at) >= 18)
            .OrderByDescending(at => Math.Min(Stock(at) - 10, room) - 5 * Hops(pilot.Ship.Sector, at))
            .ThenBy(at => at.Value).Select(at => (SectorId?)at).FirstOrDefault();
        if (depot is { } supply)
        {
            MoveToPort(pilot, supply);
            var take = Math.Min(pilot.Ship.Capacity - pilot.Ship.Cargo.Total,
                Stock(supply) - (supply == Catalog.Home ? 8 : 12));
            if (take > 0) pilot.Command(new Store(Material.Cells, take));
        }
    }
    if (Available() < 35 && pilot.Ship.Fit.Plant == Module.Fractionator)
    {
        var iceSource = ownership.Where(at => game.At(at).Port!.Stock.Ice >= 24)
            .OrderByDescending(at => Math.Min(70, game.At(at).Port!.Stock.Ice) - 8 * Hops(pilot.Ship.Sector, at))
            .ThenBy(at => at.Value).Select(at => (SectorId?)at).FirstOrDefault();
        if (iceSource is { } iceAt)
        {
            MoveToPort(pilot, iceAt);
            for (var batch = 0; batch < 2 && Available() < 58; batch++)
            {
                var ice = Math.Min(game.Local.Port!.Stock.Ice, pilot.Ship.Capacity - pilot.Ship.Cargo.Total);
                ice -= ice % 2;
                if (ice < 2) break;
                pilot.Command(new Store(Material.Ice, ice));
                while (pilot.Ship.Cargo.Ice >= 2)
                {
                    if (pilot.Ship.Heat > 82) pilot.Tick(Campaign.TicksPerSecond);
                    else pilot.Command(new ServicePlant(Material.Ice));
                }
            }
        }
    }
    if (Available() < 20 && room > 0 && game.Credits >= 50)
    {
        var seller = game.State.Sectors.Where(sector => sector.Port is { MarketStock.Cells: >= 5 } port &&
            port.Has(Facility.Exchange) && game.Accessible(Banner.Freehold, sector.Id))
            .Where(sector => Hops(pilot.Ship.Sector, sector.Id) != int.MaxValue)
            .OrderByDescending(sector => sector.Port!.MarketStock.Cells - 5 * Hops(pilot.Ship.Sector, sector.Id))
            .ThenBy(sector => sector.Id.Value).FirstOrDefault();
        if (seller is not null)
        {
            MoveToPort(pilot, seller.Id);
            var buy = Math.Min(pilot.Ship.Capacity - pilot.Ship.Cargo.Total, seller.Port!.MarketStock.Cells);
            while (buy > 0 && !pilot.TryAvailable(new Exchange(Material.Cells, buy)).Ok) buy /= 2;
        }
    }
    if (Available() == 0)
    {
        MoveToPort(pilot, Catalog.Home);
        RaiseWakeFunds(pilot);
        pilot.Tick(14 * Campaign.TicksPerSecond);
        return;
    }
    while (threatened.Count > 0 && Available() > 0)
    {
        // Imminent outages go first. Otherwise prefer a short replenishment leg.
        var endpoint = threatened.OrderBy(at => Endurance(at) + 22 * Hops(pilot.Ship.Sector, at))
            .ThenBy(at => at.Value).First();
        threatened.Remove(endpoint);
        MoveToPort(pilot, endpoint);
        var desiredStock = retainedCells > 0 ? 8 : 27;
        var give = Math.Min(Available(), Math.Max(0, desiredStock - Stock(endpoint)));
        give = Math.Min(give, game.AvailableCapacity(endpoint, false));
        if (give > 0) pilot.Command(new Store(Material.Cells, -give));
    }
}

static ShipId CreateCrew(Pilot pilot, Hull hull)
{
    var game = pilot.Game;
    var port = game.At(Catalog.Home).Port!;
    var spec = Catalog.Ship(hull);
    Await(pilot, () => port.Build is null && game.Credits >= spec.Price + spec.Crew * 58 &&
        port.Stock.Covers(spec.Materials), 240, $"{hull} hull and crew", spec.Price + spec.Crew * 58);
    var previous = port.LastLaunchedHull;
    pilot.Command(new QueueHull(hull, Catalog.Home));
    for (var seconds = 0; seconds < 400 && port.LastLaunchedHull == previous; seconds++)
        pilot.Tick(Campaign.TicksPerSecond);
    Check.That(port.LastLaunchedHull != previous && port.LastLaunchedHull is not null,
        $"The {hull} failed to launch at Miner's Wake. Yard status: {game.AssessYard(Catalog.Home).Condition}.");
    var ship = game.Find(port.LastLaunchedHull!.Value)!;
    Await(pilot, () => game.Credits >= 60 * ship.RequiredCrew + 100, 180,
        $"{hull} crew signing", 60 * ship.RequiredCrew + 100);
    pilot.Command(new Recruit(ship.Id, ship.RequiredCrew));
    return ship.Id;
}

static void Assay()
{
    var game = Campaign.New(41702);
    var ship = game.Flagship;
    var rock = game.Local.Rocks[0];
    rock.TraceRemaining = 2;
    var before = rock.Units;
    ship.Position = rock.Position - new Vector2(88, 0);
    // Precision cuts a narrow bore; keep the aim on the remaining face.
    for (var tick = 0; tick < 240 && game.State.Progress.Assayed == 0; tick++)
        Check.Tick(game, 1, new(0, 0, true, tick == 0, false, false, rock.Shape.AimPoint(rock.Position, ship.Position), true));
    var after = rock.Units;
    var ejected = game.Local.Flotsam.Sum(item => item.Units);
    Check.That(game.State.Progress.Assayed == 1 && rock.TraceRemaining == 1, "Scanned trace extraction did not produce one assay.");
    Check.That(before - after == ejected + ship.Cargo.Total, "Precision cut created or destroyed chargeable mass.");
    Check.That(game.Local.Flotsam.Any(item => item.Material == game.Spec(Catalog.Home).Trace) || ship.Cargo[game.Spec(Catalog.Home).Trace] == 1,
        "Precision cut failed to expose the sector trace.");
}

static void Handling()
{
    var stock = Campaign.New(41702);
    var upgraded = Campaign.New(41702);
    upgraded.Of(Banner.Freehold).Credits = 2200;
    Check.Park(upgraded, Catalog.Home);
    Check.Give(upgraded, new Equip(upgraded.Flagship.Id, Module.Torch));
    Check.Give(upgraded, new Equip(upgraded.Flagship.Id, Module.DeepBeam));
    var account = upgraded.Credits;
    var fitting = upgraded.Flagship.Fit;
    Check.That(!upgraded.Execute(new Equip(upgraded.Flagship.Id, Module.Bulwark)).Ok &&
        upgraded.Credits == account && upgraded.Flagship.Fit == fitting, "A power-budget rejection mutated fitting or balance.");
    var powerOffer = upgraded.QuoteRefit(upgraded.Flagship, Module.Bulwark);
    Check.That(powerOffer.Blocker == "Fit a higher-output core first." && upgraded.Credits == account,
        "The fitting panel could advertise a purchase that exceeds the live reactor budget.");
    var tierThree = Campaign.New(41702);
    Check.Park(tierThree, Catalog.Home);
    tierThree.Local.Port!.Level = 3;
    var quoted = tierThree.QuoteRefit(tierThree.Flagship, Module.Torch);
    var beforeQuote = tierThree.Credits;
    Check.Give(tierThree, new Equip(tierThree.Flagship.Id, Module.Torch));
    Check.That(quoted.Blocker is null && quoted.NetCost == 212 &&
        beforeQuote - tierThree.Credits == quoted.NetCost && tierThree.Flagship.Fit == quoted.Plan,
        "The level III trade-in quote diverged from the charged refit.");


    foreach (var game in new[] { stock, upgraded })
    {
        var ship = game.Flagship;
        ship.Docked = false;
        ship.Velocity = new(116, 0);
        ship.Position = new(0, 105);
        Check.That(!game.Execute(new Dock()).Ok && !ship.Docked, "An unsafe-speed docking request succeeded.");
        ship.Position = new(-540, -80);
        ship.Heading = 0;
        ship.Velocity = default;
        Check.Tick(game, 80, new(0, 1, false, false, false, false));
        Check.Tick(game, 24, new(0, 0, true, false, false, false));
    }
    var delta = upgraded.Flagship.Position.X - stock.Flagship.Position.X;
    Check.That(delta > 18, $"Propulsion trade-off too small to measure ({delta:0.0}).");
    Console.WriteLine($"  identical throttle/brake input produced a {delta:0.0} u travel difference");
}

static void FlightProfile()
{
    const float initialSpeed = 150;
    const int brakeTicks = 30;
    Campaign Rig(int cargo, float heat, float speed)
    {
        var game = Campaign.New(41702);
        game.Local.Rocks.Clear();
        game.Flagship.Position = new(-800, 20);
        game.Flagship.Cargo = new(Ore: cargo);
        game.Flagship.Heat = heat;
        game.Flagship.Velocity = new(speed, 0);
        return game;
    }

    var empty = Rig(0, 0, initialSpeed);
    var loaded = Rig(20, 0, initialSpeed);
    var feedback = Rig(0, 100, initialSpeed);
    Check.Tick(feedback, 1, new(0, 1, false, false, false, false));
    var thrust = feedback.Flagship.DriveOutput;
    Check.That(thrust.Thrust is > .61f and < .66f && thrust.Brake == 0, "Drive feedback showed throttle instead of delivered hot thrust.");
    var reopened = Campaign.Deserialize(feedback.Serialize());
    Check.That(reopened.Flagship.DriveOutput == default && reopened.Digest() == feedback.Digest(),
        "Presentation-only drive output entered deterministic saved state.");
    Check.Tick(feedback, 1);
    Check.That(feedback.Flagship.DriveOutput == default && feedback.Flagship.Velocity.Length() > 140,
        "An unpowered drift was presented as thrust.");
    Check.Tick(feedback, 1, new(0, 0, true, false, false, false));
    Check.That(feedback.Flagship.DriveOutput is { Thrust: 0, Brake: > .9f }, "Accepted braking emitted no distinct drive sample.");
    var measured = new float[2];
    var index = 0;
    foreach (var game in new[] { empty, loaded })
    {
        var ship = game.Flagship;
        var profile = Campaign.DescribeFlight(ship.Hull, ship.Fit, ship.Cargo.Total);
        var retention = MathF.Pow(profile.BrakeRetention, brakeTicks);
        var expectedSpeed = initialSpeed * retention;
        var expectedTravel = Campaign.StepTime * initialSpeed * profile.BrakeRetention *
            (1 - retention) / (1 - profile.BrakeRetention);
        var start = ship.Position.X;
        Check.Tick(game, brakeTicks, new(0, 0, true, false, false, false));
        var travel = ship.Position.X - start;
        measured[index++] = travel;
        Check.That(Math.Abs(ship.Velocity.X - expectedSpeed) < .01f && Math.Abs(travel - expectedTravel) < .01f,
            "The outfitter brake model did not match the actual fixed-step velocity and traveled distance.");
    }
    Check.That(Math.Abs(measured[1] - measured[0]) < .01f, "Cargo changed the fixed braking rate.");
    var emptyFit = Campaign.DescribeFlight(empty.Flagship.Hull, empty.Flagship.Fit, 0);
    var loadedFit = Campaign.DescribeFlight(loaded.Flagship.Hull, loaded.Flagship.Fit, 20);
    Check.That(loadedFit.LoadedMass > emptyFit.LoadedMass && loadedFit.ColdAcceleration < emptyFit.ColdAcceleration,
        "The loaded fit did not reflect additional mass and slower acceleration.");

    var aroundOldCutoff = new float[2];
    index = 0;
    var punch = new FlightInput(0, 1, false, false, false, false);
    foreach (var heat in new[] { 94.24f, 94.26f })
    {
        var game = Rig(0, heat, 0);
        var hotFit = Campaign.DescribeFlight(game.Flagship.Hull, game.Flagship.Fit, 0);
        var coasting = Rig(0, heat, 0);
        Check.Tick(coasting, 1);
        var expectedAccel = hotFit.ColdAcceleration * FlightPerformance.ThrustOutput(coasting.Flagship.Heat) * .9985f;
        Check.Tick(game, 1, punch);
        var measuredAccel = game.Flagship.Velocity.Length() / Campaign.StepTime;
        aroundOldCutoff[index++] = measuredAccel;
        Check.That(Math.Abs(measuredAccel - expectedAccel) < .01f, "The HUD thermal curve did not match applied thrust.");
    }
    var difference = aroundOldCutoff[0] - aroundOldCutoff[1];
    Check.That(difference is > 0 and < .5f && FlightPerformance.ThrustOutput(100) is >= .619f and <= .621f,
        "The old thermal cliff remained or the hot output floor changed.");

    var cool = Rig(20, 1, 0);
    var upgradedFit = Catalog.Standard with { Drive = Module.Torch, Core = Module.HotCore };
    cool.Flagship.Fit = upgradedFit;
    var profileAfterRefit = Campaign.DescribeFlight(cool.Flagship.Hull, upgradedFit, 20);
    Check.Tick(cool, 1, punch);
    Check.That(Math.Abs(cool.Flagship.Heat - (1 + profileAfterRefit.ThrustHeatPerSecond * Campaign.StepTime)) < .01f,
        "The cool-thrust quote did not match the measured temperature change.");
    var hot = Rig(20, 94.24f, 0);
    hot.Flagship.Fit = upgradedFit;
    var restored = Campaign.Deserialize(hot.Serialize());
    Check.Tick(hot, 150, punch);
    Check.Tick(restored, 150, punch);
    Check.That(hot.Digest() == restored.Digest(), "A hot loaded flight did not continue identically after reopening.");
    Console.WriteLine($"  half-second brake {measured[0]:F2} u empty / {measured[1]:F2} u loaded; " +
        $"old cutoff now {aroundOldCutoff[0]:F2} / {aroundOldCutoff[1]:F2} u/s².");
}

static void ExchangeRules()
{
    var game = Campaign.New(41702);
    var total = Check.Money(game);
    Check.Park(game, Catalog.Home);
    var ore = game.Local.Port!.Stock.Ore;
    var before = game.Credits;
    Check.Give(game, new Exchange(Material.Ore, 5));
    var reopened = Campaign.Deserialize(game.Serialize());
    Check.That(game.Market(Catalog.Home, Material.Ore) == reopened.Market(Catalog.Home, Material.Ore) &&
        game.Digest() == reopened.Digest(), "Save lost exchange order-flow pressure.");
    Check.Give(game, new Exchange(Material.Ore, -5));
    Check.That(game.Credits < before && game.Local.Port.Stock.Ore == ore, "Round trip makes money or debits private stock.");
    Check.Give(game, new Store(Material.Ore, 5));
    Check.Give(game, new TradeHold());
    Check.That(game.Local.Port.Stock.Ore == ore - 5 && game.Local.Port.MarketStock.Ore == 13,
        "Private depot and quoted inventory were conflated.");
    Check.That(!game.Execute(new Exchange((Material)89, 1)).Ok && !game.Execute(new Exchange(Material.Ore, int.MinValue)).Ok,
        "Malformed transaction accepted.");
    Check.That(total == Check.Money(game), "Market did not conserve credits.");
    var draw = game.Flagship.Fit;
    Check.That(!game.Execute(new Equip(game.Flagship.Id, Module.Smelter)).Ok && game.Flagship.Fit == draw, "Rig accepted eighth slot.");
    var depot = game.Local.Port;
    depot.Stock = new(Ore: depot.WarehouseCapacity);
    Check.That(game.MarketIntake(Catalog.Home, Material.Relics) == 0,
        "Level-I home exchange should cap relic demand at four tons.");
    depot.Level = 2;
    depot.Stock = new(Ore: depot.WarehouseCapacity);
    game.Flagship.Cargo = new(Relics: 9);
    Check.Give(game, new TradeHold());
    Check.That(depot.Stock.Ore == depot.WarehouseCapacity && depot.MarketStock.Relics == 13 &&
        game.Flagship.Cargo.Relics == 0, "An ore-saturated depot blocked public relic sales.");
}

static void Reservation()
{
    var game = Campaign.New(41702);
    var home = game.Local.Port!;
    var sector = game.At(new(1));
    sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.None, Stock = new(Silica: 289), Funds = 1000 };
    sector.Port.Stock = new(Silica: sector.Port.WarehouseCapacity - 7);
    home.Stock = new(Ore: 80, Alloy: 24, Cells: 70);
    game.Of(Banner.Freehold).Credits = 5000;
    for (var i = 0; i < 2; i++)
    {
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var ship = game.State.Ships[^1];
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.Give(game, new Assign(ship.Id, new(Duty.Haul, Catalog.Home, new(1), Material.Ore)));
    }
    Check.Tick(game, 60);
    var freight = game.State.Ships.Last(ship => ship.Shipment is not null);
    var quota = freight.Shipment!.Units;
    Check.That(quota == 7, $"Reservation should consume the last 7 tons, got {quota}.");
    Check.That(game.Inventory(new(1), Material.Ore).Inbound == 7, "Double booked inbound.");
    var clone = Campaign.Deserialize(game.Serialize());
    Check.That(game.Digest() == clone.Digest(), "Round trip altered state.");
    Check.Tick(clone, 550);
    Check.Tick(game, 550);
    Check.That(game.Digest() == clone.Digest(), "Mid-transit replay diverged after reopening.");
    Check.That(game.Find(freight.Id)!.Deliveries == 1 && sector.Port.Stock.Ore == 7 && sector.Port.Stock.Total == sector.Port.WarehouseCapacity, "Shipment did not settle once.");

    sector.Port.Stock = new(Silica: sector.Port.WarehouseCapacity - 12);
    Ship? active = null;
    for (var i = 0; i < 20 && active is null; i++)
    {
        Check.Tick(game, 60);
        active = game.State.Ships.FirstOrDefault(ship => ship.Banner == Banner.Freehold && ship.Shipment is not null);
    }
    Check.That(active is not null, "Expected a second in-flight commitment.");
    var preserved = active!.Cargo;
    Check.Give(game, new Assign(active.Id, new(Duty.Standby, active.Sector, active.Sector)));
    Check.That(active.Shipment is null && active.Cargo == preserved, "Cancellation destroyed cargo or retained capacity.");
    Check.World(game);
}

static void FreightCommitments()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    var secondOrigin = new SectorId(1);
    var receiver = new SectorId(4);
    var target = game.At(receiver);
    target.Port = new() { Owner = Banner.Freehold, Funds = 2400, Facilities = Facilities.Relay, Stock = new(Cells: 10) };
    game.At(secondOrigin).Port = new() { Owner = Banner.Freehold, Funds = 1100, Facilities = Facilities.Exchange,
        MarketStock = new(Cells: 15) };
    game.Local.Port!.MarketStock = new(Cells: 15);
    game.State.Progress.VisitedMask |= (1 << receiver.Value) | (1 << secondOrigin.Value);
    game.Of(Banner.Freehold).Credits = 4200;
    Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
    var second = game.State.Ships[^1];
    Check.Give(game, new Recruit(second.Id, second.RequiredCrew));

    var firstOffer = game.QuoteFreight(Banner.Freehold, Catalog.Home, receiver, Material.Cells);
    var contender = game.QuoteFreight(Banner.Freehold, secondOrigin, receiver, Material.Cells);
    Check.That(firstOffer is { Units: 7 } && contender is { Units: 7 }, "The equal-volume supplier offers were unavailable.");
    var offer = firstOffer!.Value;
    var before = Check.Money(game);
    var held = game.Local.Port.MarketStock.Cells;
    var funds = target.Port.Funds;
    Check.Give(game, new SignFreight(game.Flagship.Id, offer));
    var id = game.Flagship.Freight!.Id;
    Check.That(!game.Execute(new SignFreight(second.Id, contender!.Value)).Ok && Check.Money(game) == before &&
        game.Local.Port.MarketStock.Cells == held - 7 && target.Port.Funds == funds - offer.Payout &&
        game.ReservedCapacity(receiver, false) == 7 && game.ForecastSupply(receiver, Material.Cells, StockPool.Depot).Inbound == 7,
        "A second ship booked the buyer, or stock, funds or capacity changed at acceptance.");

    var cancelled = Campaign.Deserialize(game.Serialize());
    Check.Give(cancelled, new CancelFreight(cancelled.State.Flagship, id));
    Check.That(cancelled.Local.Port!.MarketStock.Cells == held && cancelled.At(receiver).Port?.Funds == funds &&
        cancelled.ReservedCapacity(receiver, false) == 0 && Check.Money(cancelled) == before,
        "Releasing an unloaded job did not restore both escrows and the same source stock.");
    var expired = Campaign.Deserialize(game.Serialize());
    expired.State.Tick = expired.Flagship.Freight!.Deadline;
    Check.That(!expired.Execute(new LoadFreight(id)).Ok && expired.Flagship.LastFreight?.Outcome == FreightOutcome.Expired &&
        expired.Local.Port!.MarketStock.Cells == held && Check.Money(expired) == before,
        "A pickup at the exact deadline consumed already expired freight.");

    Check.Give(game, new LoadFreight(id));
    Check.That(!game.Execute(new DeliverFreight(id)).Ok && !game.Execute(new Exchange(Material.Cells, -1)).Ok &&
        !game.Execute(new Store(Material.Cells, -1)).Ok && game.Flagship.Cargo.Cells == 7 &&
        game.Local.Port.MarketStock.Cells == held - 7 && Check.Money(game) == before,
        "A wrong port, ordinary exchange, or warehouse moved a contracted lot.");
    var reopened = Campaign.Deserialize(game.Serialize());
    var lostAccess = Campaign.Deserialize(game.Serialize());
    lostAccess.At(receiver).Port!.Owner = Banner.Vesper;
    lostAccess.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == Banner.Vesper).Status = Relation.Neutral;
    Check.Give(lostAccess, new SetRelation(Banner.Vesper, Relation.War));
    Check.That(lostAccess.Flagship.LastFreight?.Outcome == FreightOutcome.AccessLost && lostAccess.Flagship.Cargo.Cells == 7 &&
        lostAccess.At(receiver).Port?.Funds == funds && lostAccess.ReservedCapacity(receiver, false) == 0 && Check.Money(lostAccess) == before,
        "Losing access discarded the loaded cargo or retained a pledge.");
    Check.Park(game, receiver);
    Check.Park(reopened, receiver);
    Check.Give(game, new DeliverFreight(id));
    Check.Give(reopened, new DeliverFreight(id));
    Check.That(!game.Execute(new DeliverFreight(id)).Ok && !reopened.Execute(new DeliverFreight(id)).Ok &&
        target.Port.Stock.Cells == 17 && game.Flagship.Cargo.Cells == 0 && game.Flagship.LastFreight?.Outcome == FreightOutcome.Delivered &&
        game.ReservedCapacity(receiver, false) == 0 && Check.Money(game) == before && game.Digest() == reopened.Digest(),
        "The loaded save did not settle once, or paid without depositing the full lot.");
}

static void WatchAndFuel()
{
    var game = Campaign.New(41702);
    Check.That(game.Supplied(Catalog.Home), "Starting registered claim has no relay buffer.");
    game.Of(Banner.Freehold).Credits = 1500;
    Check.Park(game, Catalog.Home);
    Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
    var ship = game.State.Ships[^1];
    Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
    Check.Give(game, new Assign(ship.Id, new(Duty.Escort, Catalog.Home, new(1))));
    var dock = game.Local.Port!;
    Check.Give(game, new Store(Material.Cells, 2));
    ship.Fuel = 0;
    var cargo = game.Flagship.Cargo;
    ship.Position = new(1400, 900);
    Check.That(!game.Execute(new DeliverFuel(ship.Id)).Ok && game.Flagship.Cargo == cargo && ship.Fuel == 0,
        "A distant rescue moved a cell.");
    ship.Position = new(100, 100);
    Check.Give(game, new DeliverFuel(ship.Id));
    Check.That(ship.Fuel == 12 && game.Flagship.Cargo.Cells == 1, "Rescue failed to account for one cell.");
    Check.Give(game, new Store(Material.Cells, -1));
    Check.That(!game.Execute(new DeliverFuel(ship.Id)).Ok && ship.Fuel == 12,
        "A rescue with an empty hold created fuel.");
    Check.Tick(game, 22 * 60);
    Check.That(ship.Sector == new SectorId(1) && ship.TransitSeconds == 0, "Escort ignored its second endpoint.");
    Check.Tick(game, 22 * 60);
    Check.That(ship.Sector == Catalog.Home, "Escort did not return.");
    Check.That(dock.Stock.Cells < 30, "Fuel transfer did not debit the origin cargo.");
}

static void NamedWard()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 6500;
    game.Local.Port!.Stock = new(Alloy: 54, Cells: 50);
    Check.Give(game, new SetRelation(Banner.Meridian, Relation.War));
    var escort = new Ship[2];
    for (var i = 0; i < escort.Length; i++)
    {
        Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
        escort[i] = game.State.Ships[^1];
        Check.Give(game, new Recruit(escort[i].Id, escort[i].RequiredCrew));
        Check.Give(game, new Assign(escort[i].Id, new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: game.Flagship.Id)));
        escort[i].Position = new(-640 + i * 30, 210 + i * 30);
    }
    var player = game.Flagship;
    player.Docked = false;
    player.Position = new(-660, 0);
    player.Velocity = default;
    var attacker = game.State.Ships.First(ship => ship.Banner == Banner.Meridian);
    game.State.Shots.Add(new() { Owner = attacker.Id, Banner = attacker.Banner, Position = new(-710, 0),
        Damage = 26, TicksLeft = 30, Velocity = new(3700, 0) });
    var baseline = Campaign.Deserialize(game.Serialize());
    foreach (var source in escort) baseline.Find(source.Id)!.Order = Order.StandbyAt(Catalog.Home);
    var reopened = Campaign.Deserialize(game.Serialize());
    reopened.State.Ships.Reverse();
    var shieldBefore = player.Shield;
    var escortBefore = escort[0].Shield;
    var otherBefore = escort[1].Shield;
    Check.Tick(game, 1);
    Check.Tick(reopened, 1);
    Check.Tick(baseline, 1);
    var unguarded = shieldBefore - baseline.Flagship.Shield;
    var saved = shieldBefore - player.Shield;
    var transfer = escortBefore - escort[0].Shield;
    Check.That(unguarded > saved && transfer > 0 && transfer <= 12 && saved + transfer == unguarded &&
        escort[1].Shield == otherBefore && game.AssessWard(escort[0]).Condition == WardCondition.Recovering &&
        reopened.Find(escort[0].Id)!.Shield == escort[0].Shield && reopened.Flagship.Shield == player.Shield,
        $"Ward intercept was duplicated, changed by registry ordering, or created damage ({unguarded}/{saved}/{transfer}).");
    var durable = Campaign.Deserialize(game.Serialize());
    Check.That(durable.AssessWard(durable.Find(escort[0].Id)!).Condition == WardCondition.Recovering,
        "Escort cooldown reset on reopening the campaign.");
    escort[1].Shield = 0;
    Check.That(game.AssessWard(escort[1]).Condition == WardCondition.ShieldEmpty, "Depleted guard advertised a ready shield link.");
}

static void DiplomacyReview()
{
    var game = Campaign.Legacy(41702);
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 4000;
    var broker = Banner.Meridian;
    var market = new SectorId(1);
    var endpoint = new SectorId(4);
    foreach (var sector in game.State.Sectors)
    {
        sector.Controller = null;
        sector.HostileSeconds = 0;
        if (sector.Id != Catalog.Home) sector.Port = null;
    }
    game.At(market).Port = new() { Owner = broker, Facilities = Facilities.Exchange, Funds = 2400 };
    game.At(endpoint).Port = new() { Owner = Banner.Freehold };
    var pair = game.State.Diplomacy.Single(relation => relation.A == Banner.Freehold && relation.B == broker);
    pair.Status = Relation.Neutral;
    pair.TradeVolume = 20_000;

    Ship AddCrew(Order order)
    {
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var ship = game.State.Ships[^1];
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.Give(game, new Assign(ship.Id, order));
        return ship;
    }

    var cargo = AddCrew(new(Duty.Haul, Catalog.Home, market, Material.Alloy));
    var through = AddCrew(new(Duty.Haul, Catalog.Home, endpoint, Material.Cells));
    cargo.Cargo = new(Alloy: 5);
    cargo.Shipment = new(Catalog.Home, market, broker, Material.Alloy, 5, 0, 50, 0, true);
    cargo.TransitSeconds = 3;
    cargo.Next = market;
    var before = game.Digest();
    var war = game.ReviewPosture(broker, Relation.War, market, Material.Alloy);
    var trade = game.ReviewPosture(broker, Relation.Trade, market, Material.Alloy);
    var impact = war.Routes.Single(item => item.Ship == cargo.Id);
    var reroute = war.Routes.Single(item => item.Ship == through.Id);
    Check.That(impact.LosesPort && impact.ReleasesBooking && impact.After.CommittedHop == market &&
        reroute.Before.Transfer.Length == 2 && reroute.After.Transfer.Length > 2 && game.Digest() == before,
        "A hypothetical posture changed state, lost a committed hop, or failed to show the physical detour.");
    Check.That(trade.Terms is { Fee: 158, Rebate: 52, Blocker: null } && trade.ContinuingRoutes == 1 &&
        trade.ProposedMarket != trade.CurrentMarket, "Trade review misquoted its fee, rebate, price or retained access.");

    var branch = Campaign.Deserialize(game.Serialize());
    var balance = branch.Credits;
    Check.That(!branch.Execute(new SetRelation(broker, Relation.Trade, trade.Terms.Fee + 1)).Ok && branch.Credits == balance,
        "A stale fee moved credits.");
    Check.Give(branch, new SetRelation(broker, Relation.Trade, trade.Terms.Fee));
    Check.That(branch.Credits == balance - trade.Terms.Fee && branch.Market(market, Material.Alloy) == trade.ProposedMarket,
        "Enacted trade changed the quoted market spread or envoy fee.");
    Check.Give(game, new SetRelation(broker, Relation.War, war.Terms.Fee));
    Check.That(game.PreviewOrder(through.Id, through.Order).Transfer.SequenceEqual(reroute.After.Transfer),
        "Actual war route did not match the planner's what-if detour.");
    Check.Tick(game, 5 * Campaign.TicksPerSecond);
    Check.That(cargo.Shipment is null && cargo.Cargo.Alloy == 5 && cargo.Sector == market,
        "War did not release the buyer booking after the committed hop, with the cargo still aboard.");
}

static void Prospecting()
{
    var game = Campaign.Legacy(41702);
    var basePort = game.Local.Port!;
    game.Of(Banner.Freehold).Credits = 1300;
    foreach (var sector in game.State.Sectors.Where(sector => sector.Id != new SectorId(2)))
        sector.Rocks.RemoveAll(rock => rock.Material == Material.Ice);
    Check.Give(game, new Commission(Hull.Miner, Catalog.Home));
    var miner = game.State.Ships[^1];
    Check.Give(game, new Recruit(miner.Id, miner.RequiredCrew));
    basePort.Stock = basePort.Stock with { Cells = 0 };

    miner.Fuel = 1;
    var order = new Order(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ice, ProspectNearby: true);
    Check.Give(game, new Assign(miner.Id, order));
    Check.Tick(game, 60);
    Check.That(miner.TransitSeconds == 0 && miner.ProspectingSector is null, "Crew left without return fuel.");
    Check.That(miner.Status.Contains("No reachable", StringComparison.Ordinal), "Unreachable fallback was not explained.");

    miner.Fuel = 10;
    Check.Tick(game, 60);
    Check.That(miner.ProspectingSector == new SectorId(2) && miner.Order == order && miner.Fuel == 9,
        "Prospecting failed to choose a physically reachable belt while preserving the standing order.");
    var restored = Campaign.Deserialize(game.Serialize());
    var start = miner.Deliveries;
    // Keep the transit budget fixed and allow enough work cycles for the loaded hold.
    var seconds = 19 + (int)Math.Ceiling((double)Campaign.DispatchAt(miner) / Campaign.CrewCut(miner));
    Check.Tick(game, seconds * Campaign.TicksPerSecond);
    Check.Tick(restored, seconds * Campaign.TicksPerSecond);
    Check.That(miner.Deliveries > start && basePort.Stock.Ice > 0, "Alternative belt did not deliver physical cargo.");
    Check.That(game.Digest() == restored.Digest(), "Prospecting destination or cargo diverged after reopening.");
}

static void RegionalPostings()
{
    var game = PlayOpening().Game;
    var home = game.At(Catalog.Home).Port!;
    var endpoint = new SectorId(1);
    foreach (var sector in game.State.Sectors.Where(sector => sector.Id != Catalog.Home))
    {
        sector.Port = null;
        sector.Controller = null;
        sector.HostileSeconds = 0;
    }
    game.At(endpoint).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Funds = 1500,
        SupplySeconds = 18 };
    game.Of(Banner.Freehold).Credits = 5500;
    home.Stock = new(Alloy: 42, Cells: 42);
    var miners = game.State.Ships.Where(ship => ship.Banner == Banner.Freehold && ship.Id != game.Flagship.Id).ToArray();
    var tender = miners.Single();
    tender.Cargo = default;
    Check.Give(game, new Equip(tender.Id, Module.FluxCore));
    Check.Give(game, new Equip(tender.Id, Module.SurveyArray));
    for (var i = 0; i < 2; i++)
    {
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var ship = game.State.Ships[^1];
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.Give(game, new Assign(ship.Id, new(Duty.Haul, Catalog.Home, endpoint, Material.Cells, StockTarget: 20)));
    }
    var ordinary = game.State.Ships[^2];
    var priority = game.State.Ships[^1];
    home.Stock = new(Cells: 11);
    home.SupplySeconds = 18;
    var without = Campaign.Deserialize(game.Serialize());
    var offer = game.QuotePosting(priority.Id, PostingDuty.PacketCarrier) ?? throw new InvalidOperationException("No packet opening.");
    Check.Give(game, new TakePosting(priority.Id, offer));
    Check.That(!game.Execute(new EndPosting(priority.Id)).Ok, "Packet carrier left before its minimum assignment.");
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.Tick(without, Campaign.TicksPerSecond);
    Check.That(priority.Cargo.Cells == 1 && ordinary.Cargo.Cells == 0 && without.Find(ordinary.Id)!.Cargo.Cells == 1 &&
        home.Stock.Cells == without.At(Catalog.Home).Port?.Stock.Cells && Check.Money(game) == Check.Money(without),
        "Packet priority did not change only the winner of a real one-ton allocation.");

    tender.Cargo = default;
    var site = game.At(new SectorId(2));
    var surveyed = site.Rocks.First(rock => rock.TraceRemaining > 0);
    game.Flagship.Sector = game.Flagship.Next = site.Id;
    game.Flagship.Docked = false;
    game.Flagship.Position = surveyed.Position - new Vector2(65, 0);
    game.Flagship.Velocity = Vector2.Zero;
    Check.Tick(game, 1, new(0, 0, true, true, false, false));
    var assay = game.QuotePosting(tender.Id, PostingDuty.AssayTender) ?? throw new InvalidOperationException("No known assay posting.");
    var rock = game.At(assay.Source).Rocks.Single(item => item.Id == assay.Survey);
    var traces = rock.TraceRemaining;
    var reports = game.State.Progress.Assayed;
    var former = tender.Order;
    Check.Give(game, new TakePosting(tender.Id, assay));
    for (var attempt = 0; attempt < 22 && tender.Posting is { SampleAboard: false }; attempt++)
        Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(tender.Posting is { SampleAboard: true } && tender.Cargo[assay.Material] == 1 &&
        rock.TraceRemaining == traces - 1 && game.State.Progress.Assayed == reports,
        "Assay did not take a single real sample, or credited it before delivery.");
    var recovered = Campaign.Deserialize(game.Serialize());
    Check.Tick(game, 56 * Campaign.TicksPerSecond);
    Check.Tick(recovered, 56 * Campaign.TicksPerSecond);
    Check.That(tender.LastPosting is { Outcome: PostingOutcome.Completed } && tender.Order == former &&
        game.HasCompletedCrewPosting(PostingDuty.AssayTender) && game.HasCompletedCrewPosting(PostingDuty.PacketCarrier) &&
        game.State.Progress.Assayed == reports + 1 && game.Digest() == recovered.Digest() && Check.Money(game) == Check.Money(recovered),
        "The recovered tour did not close its verified sample once or resume its original order.");
}

static void HaulTarget()
{
    var game = Campaign.Legacy(41702);
    var origin = game.Local.Port!;
    var destination = game.At(new(2));
    destination.Port = new() { Owner = Banner.Freehold, Stock = new(Cells: 5) };
    origin.Stock = origin.Stock with { Cells = 45 };
    game.Of(Banner.Freehold).Credits = 2200;
    for (var index = 0; index < 2; index++)
    {
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var ship = game.State.Ships[^1];
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.Give(game, new Assign(ship.Id, new(Duty.Haul, Catalog.Home, new(2), Material.Cells, StockTarget: 15)));
    }
    Check.Tick(game, 60);
    Check.That(game.Inventory(new(2), Material.Cells).PrivateInbound == 10, "Concurrent orders overshot the stock target.");
    Check.That(origin.Stock.Cells >= 34, "Restock bound did not protect goods for other routes.");
    Check.Tick(game, 12 * 60);
    Check.That(destination.Port.Stock.Cells == 15 && game.Inventory(new(2), Material.Cells).PrivateInbound == 0,
        "Stock target delivery did not settle the intended quantity.");
    Check.World(game);

    var empty = game.State.Ships.First(ship => ship.Banner == Banner.Freehold && ship.Hull == Hull.Hauler);
    empty.Sector = empty.Next = Catalog.Home;
    empty.TransitSeconds = 0;
    empty.Cargo = default;
    origin.Stock = origin.Stock with { Alloy = 25 };
    destination.CivilianSpend = 0;
    destination.Port.Facilities |= Facilities.Exchange;
    destination.Port.MarketStock = new(Alloy: destination.Port.MarketQuota);
    Check.Give(game, new Assign(empty.Id, new(Duty.Haul, Catalog.Home, destination.Id, Material.Alloy, SettleAtExchange: true)));
    Check.Tick(game, 60);
    Check.That(empty.Status == "Exchange intake full · buyer accepts 0 t" && empty.Cargo.Total == 0,
        "The empty hauler hid the full buyer behind a generic hold message.");
    origin.Stock = origin.Stock with { Alloy = 8 };
    Check.Tick(game, 60);
    Check.That(empty.Status == "Origin stock 8 t · reserve 10 t", "The hauler did not disclose the actual origin stock and reserve.");
}

static void PlottedRoute()
{
    var game = Campaign.Legacy(41702);
    var home = Catalog.Home;
    var target = new SectorId(4);
    Check.Park(game, home);
    game.Of(Banner.Freehold).Credits = 4500;
    Check.Give(game, new Commission(Hull.Hauler, home));
    var carrier = game.State.Ships[^1];
    Check.Give(game, new Recruit(carrier.Id, carrier.RequiredCrew));
    var order = new Order(Duty.Haul, home, target, Material.Alloy);
    var digest = game.Digest();
    var preview = game.PreviewOrder(carrier.Id, order);
    Check.That(game.FindLane(home, target, carrier.Banner, false, out var first, out var hops) &&
        preview.Transfer.Length == hops && preview.Transfer[0] == first && preview.Transfer[^1] == target &&
        preview.NextHops == hops && game.Digest() == digest, "The preview used a different route or changed the sim.");
    var alternate = game.FindAlternateBuyer(carrier.Id, order);
    Check.That(alternate is { } quote && quote.Destination != target && quote.Cost == 0 &&
        game.QuoteBuyer(quote.Destination, order.Material, quote.Units).ExecutableValue == quote.Revenue &&
        game.Digest() == digest, "The alternate buyer did not use the live funded quote.");

    carrier.Cargo = new(Alloy: 5);
    Check.Give(game, new Assign(carrier.Id, order));
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(carrier.TransitSeconds > 0 && carrier.Next == first, "The first freight hop went off the plotted route.");
    var committed = carrier.Next;
    var redirect = new Order(Duty.Patrol, new SectorId(6), home);
    preview = game.PreviewOrder(carrier.Id, redirect);
    Check.That(preview.Start == committed && preview.CommittedHop == committed,
        "The preview replaced a committed hop.");
    Check.Give(game, new Assign(carrier.Id, redirect));
    Check.That(carrier.TransitSeconds > 0 && carrier.Next == committed, "Transmission replaced a committed hop.");
    carrier.Sector = target;
    carrier.TransitSeconds = 0;
    preview = game.PreviewOrder(carrier.Id, order);
    Check.That(preview.NextHops == 0 && preview.Condition == RouteCondition.Ready,
        "A loaded carrier at its buyer was told it needed fuel before unloading.");
}

static void SupplyAndBuyer()
{
    var game = Campaign.Legacy(41702);
    var home = Catalog.Home;
    var port = game.At(home).Port!;
    Check.Park(game, home);
    var initial = game.ForecastSupply(home, Material.Cells, StockPool.Depot);
    Check.That(initial.Condition == SupplyCondition.Observing && initial.Stock == port.Stock.Cells,
        "Fresh depot presented an invented burn rate.");
    Check.Give(game, new Store(Material.Cells, 2));
    Check.Give(game, new Store(Material.Cells, -1));
    var observed = game.ForecastSupply(home, Material.Cells, StockPool.Depot);
    Check.That(observed is { Delivered: 1, Consumed: 2 } && observed.Stock == initial.Stock - 1 &&
        game.ForecastSupply(home, Material.Cells, StockPool.Exchange).Delivered == 0,
        "A private warehouse transfer was missing or attributed to the exchange.");

    port.Level = 2;
    var before = game.QuoteBuyer(home, Material.Relics, 5);
    var rival = game.State.Ships.First(ship => ship.Banner == Banner.Meridian && ship.Hull == Hull.Hauler);
    Check.That(before.ExecutableUnits == 5 && before.RivalInbound == 0, "A parked rival was reported as committed.");
    rival.Sector = home;
    rival.Cargo = new(Relics: 5);
    rival.Shipment = new(home, home, port.Owner, Material.Relics, 5, 0, 100, 0, true);
    var booked = game.QuoteBuyer(home, Material.Relics, 5);
    Check.That(booked.Intake == before.Intake - 5 && booked.RivalInbound == 5 && booked.LeadingRival == Banner.Meridian,
        "Reserved rival tonnage did not reduce actual available intake.");
    var incoming = game.ForecastSupply(home, Material.Relics, StockPool.Exchange);
    Check.That(incoming.Inbound == 5 && incoming.ArrivalSeconds == 1 && incoming.Delivered == 0,
        "The arrival forecast treated a booking as delivered stock.");
    var saved = Campaign.Deserialize(game.Serialize());
    Check.That(saved.ForecastSupply(home, Material.Cells, StockPool.Depot) == observed &&
        saved.QuoteBuyer(home, Material.Relics, 5) == booked, "Save did not preserve forecast inputs.");
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.Tick(saved, Campaign.TicksPerSecond);
    var received = game.ForecastSupply(home, Material.Relics, StockPool.Exchange);
    Check.That(received.Delivered == 5 && received.Inbound == 0 && game.Digest() == saved.Digest(),
        "A physical delivery did not settle forecast inputs exactly once.");

    port.Funds = 0;
    var unfunded = game.QuoteBuyer(home, Material.Relics, 5);
    Check.That(unfunded.Bid > 0 && unfunded.Intake > 0 && unfunded.ExecutableUnits == 0 && unfunded.Status == BuyerStatus.Unfunded,
        "Indicative bid was confused with a funded order.");
}

static void SpecialistLaunch()
{
    foreach (var (hull, tier) in new[] { (Hull.Surveyor, 0), (Hull.Dredger, 1), (Hull.Lighter, 2) })
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 4000;
        Check.Give(game, new QueueHull(hull, Catalog.Home));
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.Local.Port!.Build?.Phase == YardPhase.Building, $"Could not fund {hull}.");
        game = Campaign.Deserialize(game.Serialize());
        for (var i = 0; i < 120 && game.Local.Port!.Build != null; i++) Check.Tick(game, Campaign.TicksPerSecond);
        var loaded = Campaign.Deserialize(game.Serialize());
        Check.That(loaded.Local.Port!.LastLaunchedHull is { } id && loaded.Find(id) is { } ship &&
            ship.Hull == hull && ship.Fit == Catalog.DefaultFit(hull) && ship.Crew == 0 &&
            ship.Capacity == Catalog.CargoCapacity(hull, ship.Fit) && loaded.State.Progress.LargestHull == tier,
            $"{hull} did not resume, launch or preserve its fit and career tier.");
        Check.World(loaded);
    }
}

static void FundedYard()
{
    var game = Campaign.Legacy(41702);
    Check.Park(game, Catalog.Home);
    var yard = game.Local.Port!;
    var quote = Catalog.Ship(Hull.Hauler);
    yard.Stock = new(Cells: 35, Silica: 13);
    game.Of(Banner.Freehold).Credits = quote.Price + 500;
    var finance = Check.Money(game);
    var credits = game.Credits;
    Check.Give(game, new QueueHull(Hull.Hauler, Catalog.Home));
    var first = game.AssessYard(Catalog.Home);
    Check.That(first is { Condition: YardCondition.MissingInputs, Project.Phase: YardPhase.AwaitingFunding } &&
        first.Missing.Alloy == quote.Materials.Alloy && game.Credits == credits &&
        game.ForecastSupply(Catalog.Home, Material.Alloy, StockPool.Depot).YardDemand == quote.Materials.Alloy,
        "An unpaid job had a physical charge or failed to publish its exact demand.");
    var awaiting = Campaign.Deserialize(game.Serialize());
    Check.That(awaiting.Digest() == game.Digest() && awaiting.AssessYard(Catalog.Home) == first,
        "A pending yard and its material bill did not survive reload.");
    Check.That(!game.Execute(new QueueHull(Hull.Miner, Catalog.Home)).Ok &&
        !game.Execute(new Commission(Hull.Miner, Catalog.Home)).Ok && yard.Build?.Id == first.Project!.Id && game.Credits == credits,
        "Another order used an occupied build berth.");
    Check.Give(game, new CancelHull(Catalog.Home, first.Project!.Id));
    Check.That(yard.Build is null && finance == Check.Money(game), "Cancellation of an unpaid project moved funds.");

    Check.Give(game, new QueueHull(Hull.Hauler, Catalog.Home));
    var second = yard.Build!;
    Check.That(second.Id != first.Project.Id, "The yard reused a project identity.");
    game.Flagship.Cargo = new(Alloy: quote.Materials.Alloy);
    Check.Give(game, new Store(Material.Alloy, -quote.Materials.Alloy));
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(yard.Build is { Phase: YardPhase.Building, Work: 0 } &&
        game.Credits == credits - quote.Price && yard.Stock.Alloy == 0 &&
        game.ForecastSupply(Catalog.Home, Material.Alloy, StockPool.Depot).YardDemand == 0,
        "Funding did not charge the physical allocation exactly once.");
    Check.That(!game.Execute(new CancelHull(Catalog.Home, second.Id)).Ok, "A funded hull disappeared through unpaid cancellation.");

    game.Local.HostileSeconds = 20;
    Check.Tick(game, 4 * Campaign.TicksPerSecond);
    Check.That(game.AssessYard(Catalog.Home).Condition == YardCondition.HaltedBySiege && yard.Build?.Work == 0,
        "The besieged berth advanced work.");
    game.Local.HostileSeconds = 0;
    yard.Integrity = 1;
    Check.That(game.AssessYard(Catalog.Home).Condition == YardCondition.Damaged, "Major yard damage did not pause work.");
    yard.Integrity = yard.MaximumIntegrity;
    while (yard.Build is { } progress && progress.Work + game.AssessYard(Catalog.Home).WorkPerSecond < progress.WorkTarget)
        Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(yard.Build is { Phase: YardPhase.Building, Work: > 0 }, "The pre-launch checkpoint missed active paid work.");
    var reopened = Campaign.Deserialize(game.Serialize());
    Check.Tick(game, 2 * Campaign.TicksPerSecond);
    Check.Tick(reopened, 2 * Campaign.TicksPerSecond);
    Check.That(yard.Build is null && yard.LastLaunchedHull is { } launched &&
        game.Find(launched) is { Hull: Hull.Hauler, Crew: 0 } && game.State.Progress.Commissioned == 1 &&
        Check.Money(game) == finance && game.Digest() == reopened.Digest(),
        "Resumed work did not launch exactly one paid hull or changed checkpoint outcomes.");

    var legacy = JsonNode.Parse(Campaign.Legacy(41702).Serialize())!.AsObject();
    legacy["Version"] = 1;
    legacy["State"]!.AsObject().Remove("NextYardProject");
    var older = Campaign.Deserialize(Encoding.UTF8.GetBytes(legacy.ToJsonString()));
    Check.That(older.State.NextYardProject == 1 && older.Local.Port?.Build is null,
        "An older campaign did not migrate to an empty shipyard queue.");
}

static void RivalFounding()
{
    var game = Campaign.Legacy(41702);
    var yard = game.State.Sectors.Single(sector => sector.Port is { Owner: Banner.Vesper } port && port.Has(Facility.Shipyard));
    var founder = game.State.Ships.First(ship => ship.Banner == Banner.Vesper && ship.Hull is Hull.Hauler or Hull.Miner);
    var occupied = game.State.Sectors.First(sector => sector.Port is { Owner: not Banner.Vesper } &&
        game.FindLane(yard.Id, sector.Id, Banner.Vesper, false, out _, out var hops) && hops is > 0 and <= 3);
    var kit = Catalog.Station(Facility.Relay).Cost + new Load(Cells: 3);
    yard.Port!.Stock -= kit;
    founder.Cargo = kit;
    founder.Sector = yard.Id;
    founder.Order = new(Duty.Found, occupied.Id, yard.Id);
    var before = founder.TonsDelivered;
    var originalOwner = occupied.Port!.Owner;
    var credits = Check.Money(game);

    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(founder.Order is { Duty: Duty.Mine } order && order.Destination == yard.Id &&
        founder.Cargo.Total < kit.Total,
        "The displaced founder failed to start returning its purchased materials.");
    var restored = Campaign.Deserialize(game.Serialize());
    Check.Tick(game, 3 * Campaign.TicksPerSecond);
    Check.Tick(restored, 3 * Campaign.TicksPerSecond);
    Check.That(founder.TonsDelivered - before == kit.Total && founder.Cargo.Alloy == 0 && founder.Cargo.Cells == 0,
        $"Returned {founder.TonsDelivered - before}/{kit.Total} t and retained {founder.Cargo} after displaced construction.");
    Check.That(occupied.Port.Owner == originalOwner && Check.Money(game) == credits && game.Digest() == restored.Digest(),
        "Cancelling contested construction changed the rival port, credit supply, or replay consistency.");
    Check.World(game);
}

static void CharterFundingRecovery()
{
    var game = Campaign.Legacy(41702);
    var home = game.At(Catalog.Home);
    var treasury = home.Port!;
    var index = Enumerable.Range(0, Campaign.Charters.Count).Single(i => Campaign.Charters[i].Name == "Freehold corridor");
    var award = Campaign.Charters[index];
    var awardBit = 1UL << index;
    game.State.Progress.Earned = (awardBit << 1) - 1;
    game.State.Progress.Settled = awardBit - 1;
    home.CivilianSpend = 0;
    var carrier = game.State.Ships.First(ship => ship.Banner != Banner.Freehold);
    const int reserved = 200;
    carrier.Shipment = new(carrier.Sector, Catalog.Home, Banner.Freehold, Material.Ore, 10, 0, reserved, 0, true);
    treasury.Funds = award.Reward + reserved + 249;
    var before = game.Credits;
    Check.That(!game.Execute(new ClaimContract()).Ok && game.Credits == before && (game.State.Progress.Settled & awardBit) == 0,
        "The charter used money reserved for freight or the port's operating reserve.");
    treasury.Funds++;
    treasury.Owner = Banner.Meridian;
    Check.That(!game.Execute(new ClaimContract()).Ok && game.Credits == before,
        "The charter used the rival's treasury while Home was occupied.");
    treasury.Owner = Banner.Freehold;

    var money = Check.Money(game);
    var result = game.Execute(new ClaimContract());
    Check.That(result.Ok && result.Message.Contains("from Home treasury", StringComparison.Ordinal) &&
        game.Credits == before + award.Reward && treasury.Funds == reserved + 250 && home.CivilianSpend == 0 &&
        carrier.Shipment?.Payout == reserved && Check.Money(game) == money && (game.State.Progress.Settled & awardBit) != 0,
        "The earned commission did not settle exactly once with existing uncommitted Treasury funds.");
    Check.That(!game.Execute(new ClaimContract()).Ok && game.Credits == before + award.Reward && Check.Money(game) == money,
        "The same commission paid twice after changing its funding source.");
}

static void HostedYardRecovery()
{
    var game = Campaign.Legacy(41702);
    var refuge = new SectorId(9);
    Check.Park(game, refuge);
    var host = game.Local.Port!;
    host.Stock = new(Alloy: 60, Cells: 40);
    game.Of(Banner.Freehold).Credits = 4000;
    Check.That(!game.IsHostedYard(refuge) && !game.Execute(new QueueHull(Hull.Escort, refuge)).Ok,
        "The foreign yard opened regular military procurement while an owned yard survived.");
    game.At(Catalog.Home).Port!.Facilities &= ~Facilities.Shipyard;
    game.Flagship.HitPoints = 22;
    var repair = game.QuoteRepair(game.Flagship);
    var beforeRepair = (game.Credits, host.Funds, host.Stock);
    Check.That(game.IsHostedYard(refuge) && repair is { Blocker: null, Alloy: > 0 }, "The open refuge could not quote paid repair.");
    Check.Give(game, new Repair(game.Flagship.Id, repair.Price, repair.Alloy));
    Check.That(game.Flagship.HitPoints == game.Flagship.MaximumHull && game.Credits == beforeRepair.Credits - repair.Price &&
        host.Funds == beforeRepair.Funds + repair.Price && host.Stock.Alloy == beforeRepair.Stock.Alloy - repair.Alloy,
        "The host repaired without settling paid parts and credits exactly.");

    var hull = Catalog.Ship(Hull.Escort);
    var beforeBuild = (game.Credits, host.Funds, host.Stock);
    game.Flagship.Docked = false;
    Check.That(!game.Execute(new QueueHull(Hull.Escort, refuge)).Ok && host.Build is null && game.Credits == beforeBuild.Credits,
        "An undocked flagship could commit foreign yard resources.");
    game.Flagship.Docked = true;
    Check.Give(game, new QueueHull(Hull.Escort, refuge));
    Check.That(host.Build is { Buyer: Banner.Freehold, Phase: YardPhase.Building } && host.Stock == beforeBuild.Stock - hull.Materials &&
        game.Credits == beforeBuild.Credits - hull.Price && host.Funds == beforeBuild.Funds + hull.Price,
        "An open berth did not charge the guest and consume the host's stock exactly once.");

    var reopened = Campaign.Deserialize(game.CaptureSave().Bytes);
    var embargoed = Campaign.Deserialize(game.CaptureSave().Bytes);
    Check.Give(embargoed, new SetRelation(Banner.Vesper, Relation.War));
    Check.That(embargoed.AssessYard(refuge).Condition == YardCondition.AccessClosed && !embargoed.CanServiceAtYard(embargoed.Flagship),
        "A host still admitted work and repairs after diplomacy closed access.");
    var halted = embargoed.Local.Port!.Build;
    Check.Tick(embargoed, 2 * Campaign.TicksPerSecond);
    Check.That(embargoed.Local.Port?.Build == halted, "Embargoed shipyard work continued without access.");
    Check.Tick(game, 25 * Campaign.TicksPerSecond);
    Check.Tick(reopened, 25 * Campaign.TicksPerSecond);
    var commissioned = game.Find(host.LastLaunchedHull!.Value);
    Check.That(commissioned is { Banner: Banner.Freehold, Hull: Hull.Escort, Alive: true } && game.Digest() == reopened.Digest(),
        "The host did not launch exactly one guest hull, or resuming changed the result.");
    Check.Give(game, new Recruit(commissioned!.Id, commissioned.RequiredCrew - 1));
    Check.That(commissioned.Voyage == Voyage.Waiting && commissioned.Status.StartsWith("Crew shortfall", StringComparison.Ordinal),
        "An undermanned hosted ship did not disclose its crew shortage.");
    Check.Give(game, new Recruit(commissioned.Id, 1));
    Check.That(commissioned.Crew == commissioned.RequiredCrew && commissioned is { Voyage: Voyage.Idle, Status: "Crew ready" },
        "A fully crewed hosted ship still reported the recruitment blocker before the next logistics tick.");
    game.At(Catalog.Home).Port!.Facilities |= Facilities.Shipyard;
    Check.That(!game.IsHostedYard(refuge), "Guest emergency services remained open after the owned yard returned.");
}

static void RivalSoak()
{
    foreach (var seed in new[] { 41702, 17731, 50693 })
    {
        var game = Campaign.Legacy(seed);
        var start = Check.Money(game) + game.State.EconomyCreditsConsumed;
        var initialPorts = game.State.Sectors.Count(sector => sector.Port is not null);
        var launches = new HashSet<ShipId>();
        var destinations = new HashSet<SectorId>();
        var kit = Catalog.Station(Facility.Relay).Cost + new Load(Cells: 3);
        for (var i = 0; i < 12; i++)
        {
            for (var second = 0; second < 40; second++)
            {
                Check.Tick(game, Campaign.TicksPerSecond, new(0, 0, true, false, false, false));
                destinations.Clear();
                foreach (var founder in game.State.Ships.Where(ship => ship.Alive && ship.Order.Duty == Duty.Found))
                {
                    Check.That(destinations.Add(founder.Order.Source),
                        $"Multiple founders reserved sector {founder.Order.Source.Value} in seed {seed}.");
                    if (launches.Add(founder.Id))
                        Check.That(founder.Cargo.Covers(kit), $"Founder departed without a full physical kit in seed {seed}.");
                }
            }
            Check.World(game);
            var balances = Check.Money(game);
            Check.That(balances + game.State.EconomyCreditsConsumed == start,
                $"Currency drift in seed {seed} / phase {i}: {balances:N0} circulating + " +
                $"{game.State.EconomyCreditsConsumed:N0} declared expenses, expected {start:N0}.");
            var snapshot = game.CaptureSave();
            Check.That(Campaign.Deserialize(snapshot.Bytes).Digest() == game.Digest(),
                $"Rival activity could not round-trip through a saved generation in seed {seed} / phase {i}.");
        }
        var ports = game.State.Sectors.Count(sector => sector.Port is not null);
        var factions = game.State.Factions.Skip(1).ToArray();
        var losses = factions.Sum(faction => faction.Losses);
        var shipped = factions.Sum(faction => faction.Shipped);
        Console.WriteLine($"  seed={seed} ports={ports}/{initialPorts} shipped={shipped} losses={losses} credits={start}");
        Check.That(launches.Count > 0 && ports > initialPorts && shipped > 150 && losses > 0,
            "AI activity did not launch a founder, expand, ship, and fight.");
        Check.That(game.State.Sectors.Sum(sector => sector.Port?.IndustrialCycles ?? 0) > 100, "Industry starved in the soak.");
    }
}

static void RelayWarnings()
{
    var game = Campaign.Legacy(41702);
    Check.Park(game, Catalog.Home);
    var wake = game.Local.Port!;
    var warning = $"{Catalog.Sector(Catalog.Home).Name} relay low. Deliver flux cells to its depot.";
    for (var second = 0; second < 45; second++)
    {
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(!game.State.Log.Any(notice => notice.Kind == NoticeKind.Alert &&
            (notice.Text == warning || notice.Text.Contains("Supply reserve critical", StringComparison.Ordinal))),
            "A stocked capacitor cycle issued a critical supply warning.");
    }
    Check.That(wake.Stock.Cells > 0 && game.Supplied(Catalog.Home), "The stocked starting relay actually starved.");

    // Keep the fault local to the relay; remove the last usable depot fuel through berth services.
    wake.Stock = wake.Stock.Add(Material.Cells, 3 - wake.Stock.Cells);
    Check.Give(game, new Store(Material.Cells, 3));
    Check.Tick(game, 18 * Campaign.TicksPerSecond);
    var firstWarning = game.State.Log.Single(notice => notice.Text == warning);
    Check.That(firstWarning.Kind == NoticeKind.Alert, "A depleted depot and short buffer issued no named alert.");
    Check.Give(game, new Store(Material.Cells, -2));
    Check.Tick(game, 35 * Campaign.TicksPerSecond);
    var latestWarning = game.State.Log.Where(notice => notice.Text == warning).MaxBy(notice => notice.Tick);
    Check.That(latestWarning.Tick > firstWarning.Tick, "A real refill failed to rearm the next supply warning.");
    Console.WriteLine("  stocked relay cycles stayed quiet; the exhausted Wake depot warned again only after resupply.");
}

static void Strategy()
{
    var game = Campaign.Legacy(41702);
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 28000;
    game.Local.Port!.Stock = new(Alloy: 100, Cells: 90);
    Check.Give(game, new Upgrade(Catalog.Home));
    Check.Give(game, new Upgrade(Catalog.Home));
    for (var i = 0; i < 4; i++)
    {
        Check.Give(game, new Commission(Hull.Capital, Catalog.Home));
        var capital = game.State.Ships[^1];
        Check.Give(game, new Recruit(capital.Id, capital.RequiredCrew));
        Check.Give(game, new Assign(capital.Id, new(Duty.Assault, new(5), Catalog.Home)));
        game.Local.Port.Stock = new(Alloy: 95, Cells: 85);
    }
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
    Check.Tick(game, 70 * 60);
    Check.That(game.At(new(5)).Port is { Owner: Banner.Freehold, FrameOrigin: Banner.Cinder },
        "Assault group did not capture the station while preserving its construction frame.");
    Check.That(Campaign.Deserialize(game.Serialize()).At(new(5)).Port?.FrameOrigin == Banner.Cinder,
        "Restoring a captured station dropped the original frame.");
    Check.That(game.State.Progress.Captures > 0, "Campaign did not record military success.");

    var fixtureClaims = new SectorId[] { new(0), new(1), new(2), new(3), new(5), new(6), new(7) };
    foreach (var at in fixtureClaims)
    {
        var sector = game.At(at);
        sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Stock = new(Cells: 70) };
        sector.Controller = Banner.Freehold;
        sector.ControlSeconds = 22;
        sector.HostileSeconds = 0;
    }
    foreach (var ship in game.State.Ships.Where(ship => ship.Banner == Banner.Freehold && ship.Id != game.Flagship.Id))
        Check.Give(game, new Assign(ship.Id, new(Duty.Standby, ship.Sector, ship.Sector)));
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.Trade));
    game.State.Progress.Delivered = 180;
    var reserve = game.QuoteCorridorProof(CorridorEvidence.ReserveEndurance) ?? throw new InvalidOperationException("No endurance pair fit the claims.");
    Check.Give(game, new PledgeCorridor(reserve.Mode, reserve.First, reserve.Second));
    Check.Tick(game, 200 * 60);
    Check.That(game.ConnectedClaims() >= 7 && game.State.Progress.Won, "Supplied connected territory failed the victory hold.");
    var victoryBefore = (game.Credits, game.State.Progress.Settled);
    Check.That(game.CanFileRatification && !Campaign.Legacy(41702).Execute(new FileRatification()).Ok,
        "The final registry action was available before a witnessed victory.");
    Check.Give(game, new FileRatification());
    Check.That(game.Credits == victoryBefore.Credits && !game.CanFileRatification &&
        (game.State.Progress.Settled ^ victoryBefore.Settled) == 1UL << 22 && !game.Execute(new FileRatification()).Ok,
        "Direct filing did not settle only the final award, once and without credits.");
    Check.That(!Campaign.Deserialize(game.Serialize()).CanFileRatification,
        "An ordinary restore reopened a filed ratification.");
    var cut = game.At(new(7));
    cut.Port!.Stock = default;
    Check.Tick(game, 30 * 60);
    Check.That(cut.Controller == Banner.Freehold,
        "An unsupported relay lost its claim inside the 60 s supply grace period.");
    Check.Tick(game, 120 * 60);
    Check.That(cut.Controller is null && !game.Supplied(cut.Id), "Unsupported relay retained its claim.");
    cut.Port.Stock = new(Cells: 12);
    Check.Tick(game, 40 * 60);
    Check.That(cut.Controller == Banner.Freehold && game.Supplied(cut.Id), "Restored supply did not reassert control.");
}

static void CorridorProofs()
{
    var game = Campaign.Legacy(41702);
    Check.Park(game, Catalog.Home);
    for (var i = 0; i <= 6; i++)
    {
        var sector = game.At(new(i));
        sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Stock = new(Cells: i == 0 ? 12 : 0) };
        sector.Controller = Banner.Freehold;
        sector.ControlSeconds = Campaign.MaximumClaimStrength;
    }
    var offer = game.QuoteCorridorProof(CorridorEvidence.FrontierDelivery) ?? throw new InvalidOperationException("Fixture has no proof offer.");
    Check.That(!game.Execute(new PledgeCorridor(offer.Mode, offer.First, offer.First)).Ok,
        "A same-port circuit passed as frontier freight.");
    Check.Give(game, new PledgeCorridor(offer.Mode, offer.First, offer.Second));
    Check.Give(game, new Store(Material.Cells, 2));
    Check.Give(game, new Store(Material.Cells, -2));
    Check.That(game.State.Progress.CorridorProof is { InHold: 0, InDepot: 0, Carrier: null }, "Returning to the origin counted as delivery.");
    Check.Give(game, new Store(Material.Cells, 2));
    var resumed = Campaign.Deserialize(game.Serialize());
    Check.Park(game, offer.Second);
    Check.Park(resumed, offer.Second);
    Check.Give(game, new Store(Material.Cells, -2));
    Check.Give(resumed, new Store(Material.Cells, -2));
    Check.That(game.State.Progress.CorridorProof is { InDepot: 2, InHold: 0, SecondRecharged: false },
        "Delivery was treated as an actual recharge.");
    var diverted = Campaign.Deserialize(game.Serialize());
    Check.Give(diverted, new Store(Material.Cells, 1));
    Check.Tick(diverted, Campaign.TicksPerSecond);
    Check.That(diverted.State.Progress.CorridorProof is { InDepot: 0, SecondRecharged: false },
        "The frontier was credited for a disrupted witness lot.");
    Check.Tick(resumed, Campaign.TicksPerSecond);
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(game.State.Progress.CorridorProof is { SecondRecharged: true } && game.Local.Port!.Stock.Cells == 1 &&
        game.Digest() == resumed.Digest(), "An actual recharge did not consume a witnessed cell exactly once across restore.");

    game.State.Progress.CampaignHolds = 12;
    var reserves = game.QuoteCorridorProof(CorridorEvidence.ReserveEndurance)!.Value;
    Check.That(!game.CanPledgeCorridorProof() && !game.Execute(new PledgeCorridor(reserves.Mode, reserves.First, reserves.Second)).Ok,
        "A pledge changed during a live hold while its endpoints remained connected.");
    game.At(offer.Second).Port!.Owner = Banner.Vesper;
    var replacement = game.QuoteCorridorProof(offer.Mode)!.Value;
    Check.That(game.CanPledgeCorridorProof() && !game.ProofEndpointsInCorridor(offer) && replacement != offer &&
        !game.Execute(new PledgeCorridor(offer.Mode, offer.First, offer.Second)).Ok,
        "The lost endpoint still qualified or could not be replaced while a live hold remained.");
    Check.Give(game, new PledgeCorridor(replacement.Mode, replacement.First, replacement.Second));
    Check.That(game.State.Progress.CorridorProof == new CorridorProof(replacement) && game.State.Progress.CampaignHolds == 12,
        "Repledging inherited the old physical witness or discarded the existing corridor hold.");

    var legacy = JsonNode.Parse(Campaign.Legacy(41702).Serialize())!.AsObject();
    legacy["Version"] = 3;
    legacy["State"]!["Progress"]!.AsObject().Remove("RequiresCorridorProof");
    Check.That(!Campaign.Deserialize(Encoding.UTF8.GetBytes(legacy.ToJsonString())).State.Progress.RequiresCorridorProof,
        "An existing campaign was forced to replay a physical proof it never had.");
}

static void CommittedAssault()
{
    var game = Campaign.Legacy(41702);
    Check.Park(game, Catalog.Home);
    var at = new SectorId(4);
    var place = game.At(at);
    place.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Battery, Integrity = 380, Stock = new(Cells: 1) };
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
    Check.Give(game, new SetBatteryPolicy(at, BatteryPolicy.HoldForAssaults));
    var attacker = game.State.Ships.First(ship => ship.Banner == Banner.Cinder && ship.Hull == Hull.Escort);
    game.State.Ships.RemoveAll(ship => ship.Id != attacker.Id && ship.Id != game.Flagship.Id);
    attacker.Sector = at;
    attacker.Next = at;
    attacker.Order = new(Duty.Assault, at, at);
    attacker.Shield = 12;
    attacker.ShieldDelay = 4 * Campaign.TicksPerSecond;
    var initial = place.Port.Integrity;
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(attacker.Assault is { Interrupted: false } commit && commit.DueAt == 3 * Campaign.TicksPerSecond &&
        place.Port.Stock.Cells == 1 && place.Port.Integrity == initial &&
        game.AssessBattery(at) is { Threats: 1, NextStrikeSeconds: 2 },
        "Assault struck early or the hold policy spent a reserve during alignment.");

    var saved = Campaign.Deserialize(game.Serialize());
    var dry = Campaign.Deserialize(game.Serialize());
    dry.At(at).Port!.Stock = default;
    var aboveBreak = Campaign.Deserialize(game.Serialize());
    aboveBreak.Find(attacker.Id)!.Shield = aboveBreak.Find(attacker.Id)!.MaximumShield;
    Check.Tick(game, 2 * Campaign.TicksPerSecond);
    Check.Tick(saved, 2 * Campaign.TicksPerSecond);
    Check.Tick(dry, 2 * Campaign.TicksPerSecond);
    Check.Tick(aboveBreak, 2 * Campaign.TicksPerSecond);
    var mitigated = aboveBreak.At(at).Port!;
    Check.That(place.Port.Stock.Cells == 0 && place.Port.Integrity == initial && attacker.Assault is { Interrupted: true } &&
        attacker.Shield == 0 && game.Digest() == saved.Digest(),
        "The paid battery shot failed to interrupt the due strike or its result changed after reloading.");
    Check.That(dry.At(at).Port!.Integrity < mitigated.Integrity && mitigated.Integrity < initial && mitigated.Stock.Cells == 0,
        "The last funded burst failed to reduce damage, or an empty battery mitigated a strike.");

    var supply = Campaign.Deserialize(game.Serialize());
    supply.Of(Banner.Freehold).Credits = 2000;
    supply.At(Catalog.Home).Port!.Stock = new(Alloy: 40, Cells: 40);
    Check.Give(supply, new Commission(Hull.Hauler, Catalog.Home));
    var freighter = supply.State.Ships[^1];
    Check.Give(supply, new Recruit(freighter.Id, freighter.RequiredCrew));
    Check.Give(supply, new Assign(freighter.Id, new(Duty.Haul, Catalog.Home, at, Material.Cells)));
    freighter.Sector = at;
    freighter.Next = at;
    freighter.Fuel = 23;
    freighter.Cargo = new(Cells: 1);
    freighter.Shipment = new(Catalog.Home, at, Banner.Freehold, Material.Cells, 1, 0, 0, 3, false);
    var threat = supply.Find(attacker.Id)!;
    threat.Shield = 12;
    threat.Assault = new(at, Banner.Freehold, supply.State.Tick + Campaign.TicksPerSecond);
    Check.Tick(supply, Campaign.TicksPerSecond);
    Check.That(freighter.Deliveries == 1 && freighter.Cargo.Cells == 0 && supply.At(at).Port?.Stock.Cells == 0 &&
        supply.At(at).Port?.Integrity == initial && threat.Assault is { Interrupted: true },
        "The due battery ignored a physical same-tick delivery or debited a second cell.");
}

static void WithdrawalRecovery()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    var home = game.Local.Port!;
    home.Stock = new(Alloy: 48, Cells: 12);
    game.Of(Banner.Freehold).Credits = 3700;
    Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
    var ship = game.State.Ships[^1];
    Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
    var at = new SectorId(1);
    var order = new Order(Duty.Patrol, at, Catalog.Home);
    Check.Give(game, new Assign(ship.Id, order));
    var hostile = game.State.Ships.First(other => other.Banner == Banner.Cinder);
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
    game.State.Ships.RemoveAll(other => other.Id != game.Flagship.Id && other.Id != hostile.Id && other.Id != ship.Id);
    game.At(at).Port = null;
    game.At(at).Controller = null;
    home.Stock = home.Stock with { Cells = 0 };
    ship.Sector = ship.Next = at;
    ship.HitPoints = ship.MaximumHull * .72f;
    ship.Shield = 0;
    ship.ShieldDelay = 800;
    ship.Fuel = 1;
    var fuel = ship.Fuel;
    Check.Give(game, new Withdraw(ship.Id, Catalog.Home));
    Check.Tick(game, 2 * Campaign.TicksPerSecond);
    Check.That(ship.Withdrawal is { Phase: WithdrawalPhase.Spooling } spool && ship.Fuel == fuel && ship.Order == order &&
        !game.Execute(new ResumeDuty(ship.Id)).Ok, "Withdrawal consumed fuel while spooling or lost the retained order.");

    game.Flagship.Docked = false;
    game.Flagship.Sector = game.Flagship.Next = at;
    game.Flagship.Position = new(520, 240);
    ship.Position = new(-650, 0);
    var due = ship.Withdrawal!.ReadyAt;
    Shoot();
    Check.That(ship.Withdrawal is { Extended: true } && ship.Withdrawal.ReadyAt == due + Campaign.TicksPerSecond,
        "An actual hull hit did not extend the spool.");
    Shoot();
    Check.That(ship.Withdrawal.ReadyAt == due + Campaign.TicksPerSecond, "Two hits extended the same entry twice.");

    var restored = Campaign.Deserialize(game.Serialize());
    var stranded = Campaign.Deserialize(game.Serialize());
    stranded.Find(ship.Id)!.Fuel = 0;
    Check.Tick(stranded, 2 * Campaign.TicksPerSecond);
    Check.That(stranded.Find(ship.Id) is { Withdrawal.Phase: WithdrawalPhase.WaitingForFuel, Fuel: 0, TransitSeconds: 0 },
        "The stranded ship entered the lane or failed to show the missing cell.");
    Check.Tick(game, 14 * Campaign.TicksPerSecond);
    Check.Tick(restored, 14 * Campaign.TicksPerSecond);
    Check.That(ship is { Withdrawal.Phase: WithdrawalPhase.AtYard, Fuel: 0 } && ship.Sector == Catalog.Home &&
        game.Digest() == restored.Digest(), "Withdrawal failed to arrive after a single fuel debit and exact restore.");
    var balance = Check.Money(game);
    var parts = home.Stock.Alloy;
    var credits = game.Credits;
    Check.Give(game, new Repair(ship.Id));
    Check.Give(game, new ResumeDuty(ship.Id));
    Check.That(game.Credits < credits && home.Stock.Alloy < parts && Check.Money(game) == balance &&
        ship.Withdrawal is null && ship.Order == order && ship.HitPoints == ship.MaximumHull,
        "Repair and resume did not pay, consume parts and restore the original station duty.");

    void Shoot()
    {
        game.State.Shots.Add(new() { Owner = hostile.Id, Banner = hostile.Banner, Position = ship.Position - new Vector2(53, 0),
            Damage = 12, TicksLeft = 30, Velocity = new(5500, 0) });
        Check.Tick(game, 1);
    }
}

static void Persistence()
{
    var game = Campaign.New(-343);
    var folder = Path.Combine(Path.GetTempPath(), "farclaim-test-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(folder);
    try
    {
        var path = Path.Combine(folder, "campaign.json");
        var initial = game.Digest();
        game.Save(path);
        Check.Tick(game, 197, new(0, 0.8f, false, true, true, false, new(350, 170)));
        game.Save(path);
        var after = game.Digest();
        Check.That(Campaign.Open(path).Campaign.Digest() == after, "Primary save diverged.");
        // A damaged primary falls back to the newest numbered generation, which holds the same state.
        File.WriteAllText(path, "{truncated");
        var restore = Campaign.Open(path);
        Check.That(restore.Recovered && restore.Generation == 2 && restore.Campaign.Digest() == after,
            "Generation recovery returned the wrong snapshot.");
        game.Save(path);
        Check.That(Campaign.Open(path).Campaign.Digest() == after, "Resave after corruption lost current state.");
        File.WriteAllText(path, "{truncated");
        Check.That(Campaign.Open(path + ".bak").Campaign.Digest() == initial, "Resave overwrote the last valid backup with corruption.");
        var issues = new[] { "{}", "[]", "{\"Version\":1,\"State\":{\"Tick\":-1}}", "null" };
        foreach (var fault in issues)
        {
            try { Campaign.Deserialize(System.Text.Encoding.UTF8.GetBytes(fault)); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Corrupted save decoded.");
        }

        var backup = path + ".bak";
        var previousBackup = File.ReadAllBytes(backup);
        var currentVersion = JsonNode.Parse(game.Serialize())!["Version"]!.GetValue<int>();
        var future = Encoding.UTF8.GetBytes($"{{\"Version\":{currentVersion + 1},\"State\":[]}}");
        File.WriteAllBytes(path, future);
        RejectNewer(() => Campaign.Open(path));
        RejectNewer(() => game.Save(path));
        Check.That(File.ReadAllBytes(path).SequenceEqual(future) && File.ReadAllBytes(backup).SequenceEqual(previousBackup),
            "Refusing a newer primary changed a save generation.");

        File.WriteAllBytes(path, game.Serialize());
        future = Encoding.UTF8.GetBytes($"{{\"Metadata\":\"{new string('x', 5000)}\",\"Version\":{currentVersion + 1}}}");
        File.WriteAllBytes(backup, future);
        RejectNewer(() => game.Save(path));
        Check.That(Campaign.Open(path).Campaign.Digest() == after && File.ReadAllBytes(backup).SequenceEqual(future),
            "Refusing a newer backup changed a save generation.");

        File.WriteAllBytes(backup, previousBackup);
        var nextShip = game.State.NextShip;
        game.State.NextShip = 0;
        try
        {
            game.Save(path);
            throw new InvalidOperationException("An invalid campaign was published.");
        }
        catch (InvalidDataException) { }
        finally { game.State.NextShip = nextShip; }
        Check.That(Campaign.Open(path).Campaign.Digest() == after && File.ReadAllBytes(backup).SequenceEqual(previousBackup),
            "Rejecting an invalid snapshot changed a save generation.");
    }
    finally { Directory.Delete(folder, true); }

    static void RejectNewer(Action useSave)
    {
        try { useSave(); }
        catch (NewerCampaignSaveException) { return; }
        throw new InvalidOperationException("The newest generation was treated as a corrupt save.");
    }
}

static void SaveProcessInterruption()
{
    var root = Directory.CreateTempSubdirectory("farclaim-save-kill-");
    try
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate this scenario's executable.");
        var running = new List<(SaveBoundary Boundary, string Path, Process Process, string ExpectedPrimary, string ExpectedBackup)>();
        try
        {
            foreach (var boundary in Enum.GetValues<SaveBoundary>())
            {
                var path = Path.Combine(root.CreateSubdirectory(boundary.ToString()).FullName, "campaign.json");
                var campaign = Campaign.New(318);
                Check.Park(campaign, Catalog.Home);
                campaign.Save(path);
                var older = campaign.Digest();
                Check.Tick(campaign, 67);
                campaign.Save(path);
                var previous = campaign.Digest();
                Check.Tick(campaign, 77);
                var writing = campaign.Digest();
                var expectedPrimary = boundary == SaveBoundary.PrimaryPublished ? writing : previous;
                var expectedBackup = boundary is SaveBoundary.BackupPublished or SaveBoundary.PrimaryPublished ? previous : older;

                var args = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true };
                if (Path.GetFileNameWithoutExtension(executable) == "dotnet")
                    args.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location);
                args.ArgumentList.Add("--interrupt-save");
                args.ArgumentList.Add(path);
                args.ArgumentList.Add(boundary.ToString());
                var process = Process.Start(args) ?? throw new InvalidOperationException("Cannot launch the save writer.");
                running.Add((boundary, path, process, expectedPrimary, expectedBackup));
            }
            Task.WhenAll(running.Select(CheckBoundaryAsync)).GetAwaiter().GetResult();
            Console.WriteLine("  killed a separate writer at four publication boundaries and reopened the exact primary and backup generations.");
        }
        finally
        {
            foreach (var item in running)
            {
                var process = item.Process;
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
                process.Dispose();
            }
        }

        async Task CheckBoundaryAsync((SaveBoundary Boundary, string Path, Process Process, string ExpectedPrimary, string ExpectedBackup) item)
        {
            var (boundary, path, process, expectedPrimary, expectedBackup) = item;
            try
            {
                var observed = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(6));
                Check.That(observed == boundary.ToString() && !process.HasExited, $"Writer missed {boundary} (observed {observed}).");
                process.Kill();
                Check.That(process.WaitForExit(5000) && process.ExitCode != 0, $"Writer was not interrupted at {boundary}.");
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }

            Check.That(Campaign.Open(path).Campaign.Digest() == expectedPrimary &&
                Campaign.Open(path + ".bak").Campaign.Digest() == expectedBackup,
                $"Interrupted publication produced incomplete archive generations at {boundary}.");
            var continued = Campaign.Open(path).Campaign;
            Check.Tick(continued, 25);
            continued.Save(path);
            Check.That(Campaign.Open(path).Campaign.Digest() == continued.Digest(), $"Saving after {boundary} did not recover normally.");
        }
    }
    finally { root.Delete(recursive: true); }
}

static void HistorySave()
{
    var game = Campaign.New(4713);
    game.Of(Banner.Freehold).Credits = 700;
    Check.Park(game, Catalog.Home);
    Check.Give(game, new Construct(Catalog.Home, Facility.Refinery));
    Check.Tick(game, 22 * Campaign.TicksPerSecond);
    var state = JsonNode.Parse(game.Serialize())!["State"]!.AsObject();
    Check.That(game.Local.Port!.Processing.ExchangeCycles > 0 && game.Local.Port.Processing.LastRefinedAt > 0 &&
        game.State.Telemetry.Initialized,
        "Fixture did not exercise industry and telemetry histories.");

    var roundTrip = Campaign.Deserialize(game.Serialize());
    Check.That(roundTrip.Local.Port!.Processing.LastOperateClock == game.Local.Port.Processing.LastOperateClock &&
        roundTrip.Local.Port.Processing.LastRefinedAt == game.Local.Port.Processing.LastRefinedAt &&
        roundTrip.State.Progress.Ratification.EvaluationTick == game.State.Progress.Ratification.EvaluationTick,
        "Save dropped live industry or charter history.");
    Check.Tick(game, 90);
    Check.Tick(roundTrip, 90);
    Check.That(game.Digest() == roundTrip.Digest(), "An active history diverged after save and resume.");

    state.Remove("Telemetry");
    state["Progress"]!.AsObject().Remove("Ratification");
    foreach (var sector in state["Sectors"]!.AsArray())
    {
        sector!.AsObject().Remove("Jurisdiction");
        sector["Port"]?.AsObject().Remove("Processing");
    }
    var legacyEnvelope = new JsonObject { ["Version"] = 1, ["State"] = state.DeepClone() };
    var legacy = Campaign.Deserialize(Encoding.UTF8.GetBytes(legacyEnvelope.ToJsonString()));
    Check.That(legacy.State.Seed == game.State.Seed && legacy.Flagship.Name == game.Flagship.Name &&
        legacy.Local.Port!.Has(Facility.Refinery), "Earlier save lost its seed, ship, or refinery during migration.");
    Check.Tick(legacy, 180);
    var reopened = Campaign.Deserialize(legacy.Serialize());
    Check.That(legacy.Digest() == reopened.Digest(), "Migrated state did not persist in the new envelope.");
}

static void ReplayCadence()
{
    const int count = 120;
    const int initialSeed = 41702;
    var baseline = Campaign.New(initialSeed);
    var forward = new FlightInput(.45f, .7f, false, false, false, false);
    var values = new byte[count * ReplayRecording.ProofSize];
    var trade = new SetRelation(Banner.Vesper, Relation.Trade);
    for (var i = 0; i < count; i++)
    {
        if (i == 60) Check.Give(baseline, trade);
        baseline.Step(forward);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(values.AsSpan(i * ReplayRecording.ProofSize), baseline.ReplayHash());
    }
    // Cross a proof block boundary with a command and leave a short final block.
    var pilot = new Pilot(initialSeed, recordProof: true);
    pilot.Tick(60, forward);
    pilot.Command(trade);
    pilot.Tick(60, forward);
    var recording = pilot.Recording();
    Check.That(recording.FinalDigest == baseline.Digest() && recording.TickProof is { } proof && proof.SequenceEqual(values),
        "The recorder changed the serial per-tick proof or final digest.");
    foreach (var hertz in new[] { 30, 60, 120 })
    {
        var observed = Campaign.New(initialSeed);
        var clock = new FlightClock();
        var applications = 0;
        for (var frame = 0; frame < hertz * 2; frame++)
        {
            for (var available = clock.Advance(1.0 / hertz); available > 0; available--)
            {
                if (observed.State.Tick == 60) { Check.Give(observed, trade); applications++; }
                observed.Step(forward);
                recording.VerifyTick(observed, observed.State.Tick <= 60 ? 0 : 1);
            }
        }
        Check.That(observed.Digest() == recording.FinalDigest && applications == 1 && clock.DiscardedSeconds == 0,
            $"The {hertz} Hz schedule changed frame-derived simulation or applied the policy more than once.");
    }
    var stalled = new FlightClock();
    Check.That(stalled.Advance(.4) == FlightClock.MaximumStepsPerUpdate && stalled.DiscardedSeconds > .26 &&
        stalled.Advance(1.0 / 60) == 1, "A long frame exceeded the catch-up budget or lost its next live tick.");

    var broken = Campaign.New(initialSeed);
    for (var i = 1; i < 24; i++)
    {
        broken.Step(forward);
        recording.VerifyTick(broken, 0);
    }
    broken.Step(forward with { Thrust = .1f });
    try { recording.VerifyTick(broken, 0); }
    catch (InvalidDataException failure)
    {
        Check.That(failure.Message.Contains("tick 24, segment 1", StringComparison.Ordinal), failure.Message);
        return;
    }
    throw new InvalidOperationException("A perturbed input did not trip the first divergent tick.");
}

static void ProjectileImpact()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
    Ship Contact(Hull hull, Vector2 position, bool docked = false)
    {
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Name = "Collision fixture", Banner = Banner.Cinder, Hull = hull,
            Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(hull), Position = position,
            HitPoints = 90, Shield = 20, Crew = 1, Docked = docked, Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(ship);
        return ship;
    }
    var start = new Vector2(915, 120);
    var nearCenterMiss = Contact(Hull.Rig, start + new Vector2(10, 25));
    var docked = Contact(Hull.Capital, start + new Vector2(20, 0), true);
    var firstHit = Contact(Hull.Capital, start + new Vector2(48, 0));
    var secondHit = Contact(Hull.Frigate, start + new Vector2(42, 0));
    game.State.Shots.Add(new()
    {
        Owner = game.Flagship.Id, Banner = Banner.Freehold, Position = start,
        Velocity = new(860, 0), Damage = 15, TicksLeft = 20
    });
    var reopened = Campaign.Deserialize(game.Serialize());
    game.Step();
    reopened.Step();
    Check.That(game.Digest() == reopened.Digest(), "Reopening with a live projectile changed the next impact.");

    Check.That(firstHit.Shield < 7 && firstHit.HitPoints == 90 && game.State.Shots.Count == 0,
        "A closer center hid the first hull actually intersected by the bolt.");
    Check.That(nearCenterMiss.Shield >= 20 && secondHit.Shield >= 20 && docked.Shield >= 20 && docked.Velocity == Vector2.Zero,
        "One bolt hit multiple hulls or treated a docked fixture as an active target.");
    Check.That(game.Signals.Any(signal => signal.Kind == NoticeKind.Hit && signal.From.X > start.X + 3 &&
        signal.From.X < start.X + 7 && signal.To == firstHit.Position && signal.Source == game.Flagship.Id &&
        signal.Subject == firstHit.Id && signal.Impact == ImpactOutcome.Shield),
        "Hit feedback did not land where the projectile entered the hull.");
}

static void CombinedLoad()
{
    var game = SimulationLoad.Create();
    Check.That(game.State.Ships.Count == Campaign.MaximumShips &&
        game.State.Ships.Count(ship => ship.Sector == Catalog.Home) == 250, "Workload did not begin with 250 local and 70 remote ships.");
    var money = Check.Money(game);
    var snapshot = Campaign.Deserialize(game.Serialize());
    var brake = new FlightInput(0, 0, true, false, false, false);
    Exception? snapshotFailure = null;
    var snapshotRun = new Thread(() =>
    {
        try { Check.Tick(snapshot, 22 * Campaign.TicksPerSecond, brake); }
        catch (Exception failure) { snapshotFailure = failure; }
    }) { IsBackground = true };
    snapshotRun.Start();
    try { Check.Tick(game, 22 * Campaign.TicksPerSecond, brake); }
    finally { snapshotRun.Join(); }
    if (snapshotFailure is not null) throw new InvalidOperationException("The reopened workload failed.", snapshotFailure);
    var losses = game.State.Factions.Sum(faction => faction.Losses);
    var remote = game.State.Sectors.Count(sector => sector.Id != Catalog.Home && sector.LastBattle > 0);
    // Crew wages pay into civic accounts and stay in circulation.
    Check.That(game.State.Progress.Delivered > 0 && losses > 0 && remote > 0 && game.Digest() == snapshot.Digest() &&
        Check.Money(game) == money, $"Workload: {game.State.Progress.Delivered} t, {losses} losses, {remote} remote battles, " +
        $"identical={game.Digest() == snapshot.Digest()}, credits {money}/{Check.Money(game)}.");
}

static void Stress()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    for (var i = 0; i < 249; i++)
    {
        var banner = i % 2 == 0 ? Banner.Cinder : Banner.Vesper;
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Banner = banner, Hull = Hull.Capital, Name = $"Fixture {i}", Sector = Catalog.Home,
            Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Capital), Position = new((i % 17 - 8) * 77, (i / 17 - 7) * 76),
            HitPoints = 620, Shield = 80, Crew = 6, Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(ship);
    }
    var elapsed = new double[360];
    var maxShots = 0;
    var shotsFired = 0;
    var hits = 0;
    for (var i = 0; i < elapsed.Length; i++)
    {
        var tick = Stopwatch.GetTimestamp();
        game.Step();
        elapsed[i] = Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
        maxShots = Math.Max(maxShots, game.State.Shots.Count);
        foreach (var cue in game.Signals)
        {
            if (cue.Kind == NoticeKind.Shot) shotsFired++;
            if (cue.Kind == NoticeKind.Hit) hits++;
        }
        game.ClearSignals();
    }
    Array.Sort(elapsed);
    Console.WriteLine($"  headless 250 initial active ships, emitted={shotsFired}, hits={hits}, max live bolts={maxShots}, p95={elapsed[341]:F3} ms p99={elapsed[356]:F3} ms");
    Check.That(shotsFired > 500 && hits > 200 && maxShots <= 1024 && elapsed[341] < 16.7,
        "Stress fixture stopped exercising combat or exceeded the headless step budget.");
}

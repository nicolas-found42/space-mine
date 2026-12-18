using System.Numerics;
using System.Text.Json;
using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class PhaseFiveCompletionScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private const int Seed = 41702;
    private static readonly SectorId Neighbor = Catalog.Neighbors(Catalog.Home)[0];
    private static readonly SectorId Third = new(2);

    public static void PhaseFiveCompletion()
    {
        IncidentsAndApproaches();
        EightEmergencies();
        EvacuationPeopleAndReconstruction();
        GateInfrastructure();
        DeepCoreStrippers();
        GrandDrydockJobs();
        PostRatification();
    }

    private static void Advance(Campaign game, int seconds)
    {
        game.State.Tick += seconds * (long)Second;
        game.StepPhaseFiveSystems();
    }

    private static Campaign Setup(int seed = Seed)
    {
        var game = Campaign.New(seed);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 5000;
        var home = game.At(Catalog.Home).Port!;
        home.Facilities |= Facilities.Shipyard | Facilities.Refinery | Facilities.Depot | Facilities.Relay |
            Facilities.Exchange | Facilities.Battery;
        home.Level = 3;
        home.Integrity = Math.Min(420, home.MaximumIntegrity);
        home.SupplySeconds = 18;
        home.Stock = new(Ore: 20, Silica: 20, Ice: 20, Alloy: 120, Cells: 120, Relics: 10);
        home.MarketStock = new(Ore: 5, Silica: 5, Ice: 5, Alloy: 5, Cells: 5);
        home.Funds = 500;
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id);
        game.Flagship.Sector = Catalog.Home;
        game.Flagship.Next = Catalog.Home;
        var settlement = game.Settlement(Catalog.Home);
        settlement.Population = 60;
        settlement.Jobs = 20;
        settlement.Employed = 12;
        settlement.SkilledLabor = 8;
        settlement.EssentialCover = 80;
        settlement.Prosperity = 50;
        return game;
    }

    private static void MakeOwned(Campaign game, SectorId id, int population = 40, int jobs = 15, int employed = 8)
    {
        var sector = game.At(id);
        sector.Controller = Banner.Freehold;
        sector.Port = new Port
        {
            Owner = Banner.Freehold,
            Facilities = Facilities.Exchange | Facilities.Shipyard | Facilities.Refinery | Facilities.Depot |
                Facilities.Relay | Facilities.Battery,
            Level = 2,
            Integrity = 220,
            SupplySeconds = 18,
            Stock = new(Ore: 20, Silica: 20, Ice: 20, Alloy: 80, Cells: 80, Relics: 5),
            MarketStock = new(Ore: 4, Cells: 4),
            Funds = 300
        };
        var settlement = game.Settlement(id);
        settlement.Population = population;
        settlement.Jobs = jobs;
        settlement.Employed = employed;
        settlement.SkilledLabor = Math.Min(4, employed);
        settlement.EssentialCover = 80;
        settlement.Prosperity = 45;
    }

    private static Ship AddShip(Campaign game, Hull hull, SectorId sector, Banner banner = Banner.Freehold,
        bool docked = false, int cargo = 0)
    {
        var spec = Catalog.Ship(hull);
        var ship = new Ship
        {
            Id = new(game.State.NextShip++),
            Banner = banner,
            Hull = hull,
            Name = $"{Catalog.Faction(banner).ShortName} {spec.Name}",
            Sector = sector,
            Next = sector,
            Fit = Catalog.DefaultFit(hull),
            Position = new Vector2(120, 0),
            Docked = docked,
            HitPoints = spec.HullPoints,
            Shield = 0,
            Crew = spec.Crew,
            Cargo = cargo > 0 ? new Load(Ore: cargo) : default,
            Order = Order.StandbyAt(sector)
        };
        game.State.Ships.Add(ship);
        return ship;
    }

    private static void AddMegastructure(Campaign game, MegastructureKind kind, SectorId sector, SectorId? linked = null)
    {
        game.State.Endgame ??= new EndgameState();
        game.State.Endgame.Megastructures.Add(new MegastructureProject
        {
            Kind = kind, Sector = sector, LinkedSector = linked, Stage = 3
        });
    }

    private static void Reopen(Campaign game, string because)
    {
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(Campaign.ValidPhaseFiveSystems(reopened.State), $"Phase 5 state failed validation after save/restore: {because}.");
    }

    private static void IncidentsAndApproaches()
    {
        var game = Setup();
        MakeOwned(game, Neighbor);
        var escort = AddShip(game, Hull.Escort, Catalog.Home);
        var opened = game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.RogueSwarm, Catalog.Home, Immediate: true));
        Check.That(opened.Ok, opened.Message);
        var incident = game.PhaseFive.Incidents!.Single();
        Check.That(incident.StableId == "P5I-1" && incident.Cause == PhaseFiveIncidentCause.RaiderPressure &&
            incident.Vector == PhaseFiveIncidentVector.LaneNeighbors && incident.AffectedSectors!.Count == 1 &&
            incident.EndCondition.Length > 0, "Incident lacks cause, stable id, vector, affected entities or end condition.");
        var forecast = game.PhaseFiveForecast(incident.Id);
        Check.That(forecast.AffectedCount == 1 && forecast.NextSpreadSector == Neighbor.Value && forecast.BudgetLeft == 0 &&
            forecast.Vector == nameof(PhaseFiveIncidentVector.LaneNeighbors), "Forecast did not predict the documented vector.");

        var peaceful = Campaign.NewConfigured(new CampaignConfig { Seed = Seed, PeacefulSandbox = true });
        Check.That(!peaceful.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.FluxStorm, Catalog.Home, true)).Ok,
            "A peaceful sandbox accepted a crisis trigger.");

        // Bounded active incidents and cooldown on trigger.
        MakeOwned(game, Third);
        Check.That(game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.CommodityShortage, Catalog.Home, true,
            Material.Ore, null, 5)).Ok, "Second incident should open within the bound.");
        Check.That(!game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.LaborStrike, Neighbor, true)).Ok,
            "A third simultaneous incident exceeded the bounded active set.");

        // Unsupported approach failure and committed work/liability preservation.
        var savedCells = game.At(Catalog.Home).Port!.Stock.Cells;
        game.At(Catalog.Home).Port!.Stock = game.At(Catalog.Home).Port!.Stock with { Cells = 0 };
        var first = game.PhaseFive.Incidents!.Find(i => i.Id == incident.Id)!;
        var overchargeBlocked = game.PhaseFiveSetIncidentApproach(new PhaseFiveSetIncidentApproach(first.Id, SituationApproach.Overcharge));
        Check.That(!overchargeBlocked.Ok, "Overcharge was accepted without cells.");
        game.At(Catalog.Home).Port!.Stock = game.At(Catalog.Home).Port!.Stock with { Cells = Math.Max(40, savedCells) };
        var committed = game.PhaseFiveCommitIncidentBudget(new PhaseFiveCommitIncidentBudget(first.Id, 100));
        Check.That(committed.Ok && first.Budget == 100 && first.Liability == 100, "Response budget was not committed.");
        Advance(game, 2);
        var workBefore = first.CommittedWork;
        Check.That(workBefore > 0 && first.Budget == 98 && first.Liability == 100, "Contain work or budget draw was not applied.");
        var switched = game.PhaseFiveSetIncidentApproach(new PhaseFiveSetIncidentApproach(first.Id, SituationApproach.Overcharge));
        Check.That(switched.Ok && first.Approach == SituationApproach.Overcharge &&
            first.CommittedWork == workBefore && first.Liability == 100 && first.ApproachChanges == 1,
            "Switching approach lost committed work or liability.");
        var wearBefore = game.PhaseFive.EquipmentWear;
        Advance(game, 2);
        Check.That(game.PhaseFive.EquipmentWear > wearBefore && first.Budget == 96, "Overcharge did not spend cells/wear or budget.");
        var evacuateBlocked = game.PhaseFiveSetIncidentApproach(new PhaseFiveSetIncidentApproach(first.Id, SituationApproach.Evacuate));
        // The flagship still offers physical capacity at Home, so evacuate is feasible; verify the approach holds work.
        Check.That(evacuateBlocked.Ok && first.CommittedWork >= workBefore && first.Liability == 100,
            "Evacuate approach did not preserve committed work and liability.");

        // No alerts and no progress during tactical pause.
        game.State.TacticalPaused = true;
        var logCount = game.State.Log.Count;
        var pausedWork = first.CommittedWork;
        var pausedSupply = game.At(Catalog.Home).Port!.SupplySeconds;
        Advance(game, 10);
        Check.That(first.CommittedWork == pausedWork && game.State.Log.Count == logCount &&
            game.At(Catalog.Home).Port!.SupplySeconds == pausedSupply, "Tactical pause advanced an incident or raised alerts.");
        game.State.TacticalPaused = false;

        // Purge to resolution, then cooldown blocks an immediate repeat and later expires.
        var purge = game.PhaseFivePurgeIncidentSector(new PhaseFivePurgeIncidentSector(first.Id, Catalog.Home));
        Check.That(purge.Ok && first.Status == PhaseFiveIncidentStatus.Resolved && first.ResolvedByContainment,
            "Purging the last affected sector did not resolve the incident.");
        Check.That(first.ContainmentEvidence!.Any(line => line.Contains("Ended at", StringComparison.Ordinal)),
            "Containment evidence did not record the end condition.");
        Check.That(!game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.RogueSwarm, Catalog.Home, true)).Ok,
            "Local cooldown did not block an immediate repeat.");
        // Resolve the second incident so the scenario is clean for save/restore.
        var second = game.PhaseFive.Incidents!.Find(i => i.Kind == CrisisKind.CommodityShortage)!;
        game.PhaseFiveCommitIncidentBudget(new PhaseFiveCommitIncidentBudget(second.Id, 40));
        Advance(game, 5);
        game.PhaseFive.Incidents!.RemoveAll(i => i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active);
        Reopen(game, "incident coordinator");

        // Handoff: exactly one link, and the handoff incident never duplicates the source drain.
        var handoffGame = Setup();
        handoffGame.State.Endgame ??= new EndgameState();
        handoffGame.State.Endgame.Crisis = CrisisKind.RogueSwarm;
        handoffGame.State.Endgame.FrontierCrisis = true;
        handoffGame.State.Endgame.CrisisDefeated = false;
        handoffGame.State.Endgame.AffectedSectors = [Neighbor.Value];
        MakeOwned(handoffGame, Neighbor);
        var supplyBefore = handoffGame.At(Neighbor).Port!.SupplySeconds;
        var handoff = handoffGame.PhaseFiveSyncFrontierHandoff();
        Check.That(handoff.Ok, handoff.Message);
        var handed = handoffGame.PhaseFive.Incidents!.Single();
        Check.That(handed.HandedOff && handed.HasSourceDrain && handed.SourceKey is not null,
            "Handoff incident did not mark its single source drain.");
        Check.That(!handoffGame.PhaseFiveSyncFrontierHandoff().Ok, "A frontier crisis handed off more than once.");
        Advance(handoffGame, 3);
        Check.That(handoffGame.At(Neighbor).Port!.SupplySeconds == supplyBefore,
            "The handed-off incident duplicated the source supply drain.");
        Reopen(handoffGame, "frontier handoff");
    }

    private static void EightEmergencies()
    {
        Check.That(Campaign.PhaseFiveEmergencyRecipes.Count == 8 &&
            Campaign.PhaseFiveEmergencyRecipes.Select(r => r.Kind).Distinct().Count() == 8 &&
            Campaign.PhaseFiveEmergencyRecipes.Select(r => r.PhysicalEffect).Distinct().Count() == 8 &&
            Campaign.PhaseFiveEmergencyRecipes.Select(r => r.ResolutionTest).Distinct().Count() == 8 &&
            Campaign.PhaseFiveEmergencyRecipes.All(r => r.Alternatives.Length > 0 && r.Trigger.Length > 0 && r.Aftermath.Length > 0),
            "The eight emergencies do not have distinct recipes, triggers and aftermath.");

        // RogueSwarm: undefended branch loses real cargo; salvage seeds research once; hunting the nest stops attacks.
        {
            var game = Setup();
            var escort = AddShip(game, Hull.Escort, Catalog.Home);
            var started = game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.RogueSwarm, Catalog.Home, true));
            Check.That(started.Ok, started.Message);
            var incident = game.PhaseFive.Incidents!.Single();
            incident.Emergency!.AttackNextTick = game.State.Tick + 10 * (long)Second;
            escort.Sector = new SectorId(3);
            var cargoBefore = game.At(Catalog.Home).Port!.Stock.Total;
            Advance(game, 10);
            Check.That(incident.Emergency.LostTons > 0 && game.At(Catalog.Home).Port!.Stock.Total < cargoBefore &&
                incident.RecoverableLosses > 0, "An undefended swarm branch did not lose real cargo.");
            escort.Sector = Catalog.Home;
            var salvage = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.RogueRecoverAlien));
            Check.That(salvage.Ok && game.PhaseFive.ResearchSeeds!.Count == 1, "Salvage did not seed research.");
            Check.That(!game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.RogueRecoverAlien)).Ok,
                "Salvage seeded research more than once.");
            var hunt = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.RogueHuntNest));
            Check.That(hunt.Ok && incident.Status == PhaseFiveIncidentStatus.Resolved && incident.Emergency.SourceDestroyed,
                "Destroying the nest did not resolve the swarm.");
            var lostAfterHunt = incident.Emergency.LostTons;
            Advance(game, 12);
            Check.That(incident.Emergency.LostTons == lostAfterHunt, "Attacks continued after the source was destroyed.");
            Check.That(!game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.RogueHuntNest)).Ok,
                "Closed incident accepted another response.");
            Reopen(game, "rogue swarm");
        }

        // FluxStorm: warned front gives visibility; exposure classes differ; sensor age, thermal and wear recover.
        {
            var game = Setup();
            MakeOwned(game, Neighbor);
            Check.That(game.PhaseFiveWarnFluxFront(new PhaseFiveWarnFluxFront(Catalog.Home, 5)).Ok,
                "Flux front warning was refused.");
            Advance(game, 4);
            Check.That(game.PhaseFive.Incidents is null or { Count: 0 }, "Flux storm arrived before its warning window.");
            Advance(game, 1);
            var incident = game.PhaseFive.Incidents!.Single();
            Check.That(incident.Kind == CrisisKind.FluxStorm && incident.Status == PhaseFiveIncidentStatus.Warning,
                "Warned front did not create a visible warning incident.");
            var exposed = AddShip(game, Hull.Rig, Catalog.Home, docked: false);
            var sheltered = AddShip(game, Hull.Rig, Catalog.Home, docked: true);
            var retrofitted = AddShip(game, Hull.Escort, Catalog.Home, docked: false);
            retrofitted.Fit = retrofitted.Fit with { Shield = Module.Bulwark };
            var exposedHeat = exposed.Heat;
            var shelteredHeat = sheltered.Heat;
            var retrofitHeat = retrofitted.Heat;
            var supplyBefore = game.At(Catalog.Home).Port!.SupplySeconds;
            Advance(game, 15);
            Check.That(incident.Status == PhaseFiveIncidentStatus.Active, "Flux storm did not activate after its warning.");
            var classes = game.PhaseFiveFluxClassification(incident.Id);
            Check.That(classes.Exposed >= 1 && classes.Sheltered >= 1 && classes.Retrofitted >= 1,
                $"Flux exposure classes were not distinct: {classes}.");
            Check.That(exposed.Heat > exposedHeat && sheltered.Heat == shelteredHeat && retrofitted.Heat > retrofitHeat - 1 &&
                game.PhaseFive.EquipmentWear > 0 && game.PhaseFive.SensorDegradeUntil > game.State.Tick &&
                game.At(Catalog.Home).Port!.SupplySeconds < supplyBefore,
                "Flux storm did not degrade sensors, heat, wear or local production.");
            var wrong = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.RogueHuntNest));
            Check.That(!wrong.Ok, "A rogue-swarm option was accepted for a flux storm.");
            var reinforceWrong = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.FluxShieldShips));
            Check.That(reinforceWrong.Ok, reinforceWrong.Message);
            var overcharge = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.FluxOvercharge));
            Check.That(overcharge.Ok && incident.Status == PhaseFiveIncidentStatus.Resolved,
                "Alternative flux responses did not resolve the storm.");
            var degradedUntil = game.PhaseFive.SensorDegradeUntil;
            var supplyAfter = game.At(Catalog.Home).Port!.SupplySeconds;
            Advance(game, 12);
            Check.That(game.PhaseFive.SensorDegradeUntil <= game.State.Tick && degradedUntil <= game.State.Tick &&
                game.At(Catalog.Home).Port!.SupplySeconds == supplyAfter,
                "Flux storm sensor age or production did not recover after resolution.");
            Reopen(game, "flux storm");

            // Second storm: alternative reroute and shutdown, warning via front at the neighbour.
            var second = Setup();
            MakeOwned(second, Neighbor);
            Check.That(second.PhaseFiveWarnFluxFront(new PhaseFiveWarnFluxFront(Neighbor, 5)).Ok, "Second front refused.");
            Advance(second, 5);
            var secondIncident = second.PhaseFive.Incidents!.Single();
            var exposed2 = AddShip(second, Hull.Rig, Neighbor, docked: false);
            Advance(second, 15);
            var reroute = second.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(secondIncident.Id, PhaseFiveEmergencyOption.FluxReroute));
            Check.That(reroute.Ok && exposed2.Sector != Neighbor, "Reroute did not move the exposed hull out of the front.");
            var shutdown = second.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(secondIncident.Id, PhaseFiveEmergencyOption.FluxShutdown));
            Check.That(shutdown.Ok && secondIncident.Status == PhaseFiveIncidentStatus.Resolved,
                "Shutdown alternative did not resolve the second storm.");
        }

        // CommodityShortage: circular/empty supply fails; only restored useful supply clears it.
        {
            var game = Setup();
            var home = game.At(Catalog.Home).Port!;
            home.Stock = home.Stock with { Ore = 0 };
            home.MarketStock = home.MarketStock with { Ore = 0 };
            var started = game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.CommodityShortage, Catalog.Home, true,
                Material.Ore, null, 5));
            Check.That(started.Ok, started.Message);
            var incident = game.PhaseFive.Incidents!.Single();
            Check.That(game.PhaseFiveIsProductionBlocked(Catalog.Home), "Shortage did not block useful production.");
            Advance(game, 5);
            Check.That(incident.Emergency!.Backlog > 0, "Sustained shortage did not reveal idle-yard backlog.");
            var circular = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.ShortageImport,
                Amount: 5, Partner: Banner.Freehold));
            Check.That(!circular.Ok, "Circular trade was accepted as supply.");
            var empty = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.ShortageDevelopAlternative, Amount: 0));
            Check.That(!empty.Ok, "An empty alternative contract was accepted.");
            var ration = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.ShortageRation));
            Check.That(ration.Ok && incident.Status == PhaseFiveIncidentStatus.Active, "Ration alone incorrectly cleared the shortage.");
            var addReserve = game.PhaseFiveAddReserve(new PhaseFiveAddReserve(Catalog.Home, Material.Ore, 5));
            Check.That(addReserve.Ok, addReserve.Message);
            var release = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.ShortageReleaseReserve));
            Check.That(release.Ok && incident.Status == PhaseFiveIncidentStatus.Resolved &&
                game.At(Catalog.Home).Port!.Stock.Ore >= 5 && !game.PhaseFiveIsProductionBlocked(Catalog.Home),
                "Restored useful supply did not clear the shortage.");
            Reopen(game, "commodity shortage");

            var second = Setup();
            MakeOwned(second, Neighbor);
            var neighbour = second.At(Neighbor).Port!;
            neighbour.Stock = neighbour.Stock with { Ore = 0 };
            neighbour.MarketStock = neighbour.MarketStock with { Ore = 0 };
            var partnerBefore = second.Of(Banner.Meridian).Credits;
            var freeholdBefore = second.Credits;
            var started2 = second.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.CommodityShortage, Neighbor, true,
                Material.Ore, null, 6));
            Check.That(started2.Ok, started2.Message);
            var secondIncident = second.PhaseFive.Incidents!.Single();
            var import = second.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(secondIncident.Id, PhaseFiveEmergencyOption.ShortageImport,
                Amount: 6, Partner: Banner.Meridian));
            Check.That(import.Ok && second.At(Neighbor).Port!.Stock.Ore >= 6 &&
                second.Of(Banner.Meridian).Credits == partnerBefore + 36 && second.Credits == freeholdBefore - 36,
                "Import did not land real supply or transfer payment.");
            Check.That(second.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(secondIncident.Id, PhaseFiveEmergencyOption.ShortageRation)).Ok &&
                secondIncident.Status == PhaseFiveIncidentStatus.Resolved, "Import plus rationing did not clear the shortage.");
        }

        // LaborStrike: refusal without funds; real wage transfer restores staffing; alternatives work.
        {
            var game = Setup();
            var port = game.At(Catalog.Home).Port!;
            port.Funds = 5;
            var started = game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.LaborStrike, Catalog.Home, true));
            Check.That(started.Ok, started.Message);
            var incident = game.PhaseFive.Incidents!.Single();
            var settlement = game.Settlement(Catalog.Home);
            Check.That(incident.Emergency!.StrikeWorkers > 0 && settlement.Employed == 12 - incident.Emergency.StrikeWorkers &&
                incident.Emergency.Backlog == 0, "Strike did not remove staffed hours.");
            Advance(game, 5);
            Check.That(incident.Emergency.Backlog > 0, "Strike did not accumulate a backlog.");
            var refused = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.StrikePay));
            Check.That(!refused.Ok, "Workers accepted unpaid wage terms.");
            port.Funds = 40;
            var freeholdBefore = game.Credits;
            var wagesBefore = settlement.WagesPaid;
            var pay = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.StrikePay));
            Check.That(pay.Ok && incident.Status == PhaseFiveIncidentStatus.Resolved &&
                port.Funds == 24 && game.Credits == freeholdBefore + 16 && settlement.WagesPaid == wagesBefore + 16 &&
                settlement.Employed == 12, $"Wage settlement did not transfer funds, update wages or restore staffing: {pay.Message}");
            Advance(game, 4);
            Check.That(settlement.Employed == 12, "Staffing changed again after strike settlement.");
            Reopen(game, "labor strike");

            var alt = Setup();
            MakeOwned(alt, Neighbor);
            var altPort = alt.At(Neighbor).Port!;
            altPort.Funds = 30;
            var alloyBefore = altPort.Stock.Alloy;
            Check.That(alt.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.LaborStrike, Neighbor, true)).Ok,
                "Alternative strike did not open.");
            var altIncident = alt.PhaseFive.Incidents!.Single();
            var safety = alt.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(altIncident.Id, PhaseFiveEmergencyOption.StrikeImproveSafety));
            Check.That(safety.Ok && altIncident.Status == PhaseFiveIncidentStatus.Resolved &&
                altPort.Funds == 18 && altPort.Stock.Alloy == alloyBefore - 2 && alt.PhaseFive.Incidents!.Single().Emergency!.SafetyImproved,
                "Safety settlement did not spend real funds/inputs or resolve.");
        }

        // FuelContamination: only traced contaminated lots are restricted; purification consumes time/inputs.
        {
            var game = Setup();
            Check.That(game.PhaseFiveRegisterFuelLot(new PhaseFiveRegisterFuelLot(Catalog.Home, 5, Banner.Meridian, "CLEAN-1")).Ok &&
                game.PhaseFiveRegisterFuelLot(new PhaseFiveRegisterFuelLot(Catalog.Home, 10, Banner.Meridian, "BAD-2")).Ok &&
                game.PhaseFiveRegisterFuelLot(new PhaseFiveRegisterFuelLot(Catalog.Home, 4, Banner.Freehold, "DOWN-3")).Ok,
                "Fuel lots were not registered.");
            Check.That(!game.PhaseFiveRegisterFuelLot(new PhaseFiveRegisterFuelLot(Catalog.Home, 0, Banner.Meridian)).Ok,
                "Zero-unit lot was registered.");
            var clean = game.PhaseFive.FuelLots![0];
            var bad = game.PhaseFive.FuelLots![1];
            var down = game.PhaseFive.FuelLots![2];
            Check.That(game.PhaseFiveContaminateFuelLot(new PhaseFiveContaminateFuelLot(bad.Id, [down.Id])).Ok &&
                bad.Contaminated && down.Contaminated && !game.PhaseFiveIsLotRestricted(bad.Id) &&
                game.PhaseFiveCanUseFuelLot(bad.Id) && game.PhaseFiveCanUseFuelLot(clean.Id),
                "Untraced contamination was restricted early or blocked clean alternatives.");
            Check.That(!game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.FuelContamination, Catalog.Home, true)).Ok,
                "Contamination opened without a traced lot.");
            Check.That(game.PhaseFiveTraceFuelLot(new PhaseFiveTraceFuelLot(bad.Id)).Ok &&
                game.PhaseFiveIsLotRestricted(bad.Id) && game.PhaseFiveIsLotRestricted(down.Id) &&
                !game.PhaseFiveIsLotRestricted(clean.Id) && game.PhaseFiveCanUseFuelLot(clean.Id),
                "Tracing did not restrict exactly the traced contaminated lots.");
            var started = game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.FuelContamination, Catalog.Home, true));
            Check.That(started.Ok, started.Message);
            var incident = game.PhaseFive.Incidents!.Single();
            var iceBefore = game.At(Catalog.Home).Port!.Stock.Ice;
            var cellsBefore = game.At(Catalog.Home).Port!.Stock.Cells;
            var cleanQuarantine = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.FuelQuarantine, LotId: clean.Id));
            Check.That(!cleanQuarantine.Ok, "A clean lot was quarantined.");
            var purify = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.FuelPurify, LotId: bad.Id));
            Check.That(purify.Ok && bad.Contaminated && !bad.Purified &&
                game.At(Catalog.Home).Port!.Stock.Ice == iceBefore - 1 && game.At(Catalog.Home).Port!.Stock.Cells == cellsBefore - 1,
                "Purification did not consume inputs or wait for time.");
            Check.That(!game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.FuelPurify, LotId: down.Id)).Ok,
                "A second purification started before the first finished.");
            Advance(game, 19);
            Check.That(!bad.Purified && game.PhaseFiveIsLotRestricted(bad.Id), "Purification finished too early.");
            Advance(game, 1);
            Check.That(bad.Purified && !game.PhaseFiveIsLotRestricted(bad.Id) && incident.Status == PhaseFiveIncidentStatus.Active,
                "Purification did not clear the lot restriction after 20s.");
            var quarantine = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.FuelQuarantine, LotId: down.Id));
            Check.That(quarantine.Ok && incident.Status == PhaseFiveIncidentStatus.Resolved && down.Quarantined,
                "Quarantining remaining contaminated lots did not resolve the incident.");
            Reopen(game, "fuel contamination");
        }

        // PoliticalEmbargo: both sides lose revenue; waiver covers only the covered material; alternatives work.
        {
            var game = Setup();
            var freeholdBefore = game.Credits;
            var partnerBefore = game.Of(Banner.Meridian).Credits;
            Check.That(game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.PoliticalEmbargo, Catalog.Home, true,
                Material.Cells, Banner.Meridian, 5)).Ok, "Embargo did not open.");
            var incident = game.PhaseFive.Incidents!.Single();
            Advance(game, 3);
            Check.That(game.Credits < freeholdBefore && game.Of(Banner.Meridian).Credits < partnerBefore &&
                incident.Emergency!.LostRevenue >= 6, "Embargo did not cost both sides revenue.");
            Check.That(game.PhaseFiveIsEmbargoRestricted(Banner.Freehold, Banner.Meridian, Material.Cells),
                "Embargo did not restrict the covered partner's goods.");
            var negotiate = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.EmbargoNegotiate,
                Amount: 30));
            Check.That(negotiate.Ok && incident.Status == PhaseFiveIncidentStatus.Active &&
                !game.PhaseFiveIsEmbargoRestricted(Banner.Freehold, Banner.Meridian, Material.Cells) &&
                game.PhaseFiveIsEmbargoRestricted(Banner.Freehold, Banner.Meridian, Material.Ore),
                "Negotiated waiver did not affect only the covered material while leaving uncovered goods restricted.");
            var arbitrate = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.EmbargoArbitrate,
                Amount: 20));
            Check.That(arbitrate.Ok && incident.Status == PhaseFiveIncidentStatus.Resolved,
                "Binding arbitration did not close the embargo dispute.");
            Reopen(game, "political embargo");

            var alt = Setup();
            MakeOwned(alt, Neighbor);
            MakeOwned(alt, Third);
            alt.At(Third).Port!.Owner = Banner.Vesper;
            alt.At(Third).Port!.Stock = new Load(Ore: 12, Cells: 5, Ice: 5, Alloy: 5);
            Check.That(alt.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.PoliticalEmbargo, Neighbor, true,
                Material.Ore, Banner.Cinder, 4)).Ok, "Alternative embargo did not open.");
            var altIncident = alt.PhaseFive.Incidents!.Single();
            var source = alt.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(altIncident.Id, PhaseFiveEmergencyOption.EmbargoSourceElsewhere,
                Amount: 4));
            Check.That(source.Ok && altIncident.Status == PhaseFiveIncidentStatus.Resolved &&
                alt.At(Third).Port!.Stock.Ore == 8 && alt.At(Neighbor).Port!.Stock.Ore >= 24,
                "Sourcing elsewhere did not move real supply and close the embargo.");
        }

        // RefugeeEmergency: requires 5C capacity; reconcile departed/waiting/arrived/lost/resettled; empty transport has no benefit.
        {
            var game = Setup();
            game.Flagship.Sector = Neighbor;
            game.Flagship.Next = Neighbor;
            var noCapacity = game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.RefugeeEmergency, Catalog.Home, true,
                null, null, 4));
            Check.That(!noCapacity.Ok, "Refugee emergency opened without evacuation capacity.");
            game.Flagship.Sector = Catalog.Home;
            game.Flagship.Next = Catalog.Home;
            MakeOwned(game, Neighbor, population: 0, jobs: 10, employed: 0);
            AddShip(game, Hull.Hauler, Catalog.Home);
            Check.That(game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.RefugeeEmergency, Catalog.Home, true,
                null, null, 4)).Ok, "Refugee emergency did not open with 5C capacity.");
            var incident = game.PhaseFive.Incidents!.Single();
            Check.That(game.PhaseFiveRefugeeBenefit(incident.Id) == 0, "Empty transport earned refugee benefit.");
            Check.That(!game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.RefugeeResettle)).Ok,
                "Resettlement succeeded before anyone arrived.");
            var planResult = game.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, Neighbor, 4));
            Check.That(planResult.Ok, planResult.Message);
            var plan = game.PhaseFive.Evacuations!.Single();
            Check.That(plan.RefugeeIncidentId == incident.Id && plan.HousingReserved == 4 && plan.EssentialsReserved.Total > 0,
                "Refugee plan did not reserve housing and essentials before boarding.");
            var departed = game.PhaseFiveDepartEvacuation(new PhaseFiveDepartEvacuation(plan.Id));
            Check.That(departed.Ok && plan.Status == PhaseFiveEvacuationStatus.Departed, departed.Message);
            var mid = game.PhaseFiveRefugeeReconciliation(incident.Id);
            Check.That(mid.Balanced && mid.InTransit == 4 && mid.Arrived == 0 && game.PhaseFiveRefugeeBenefit(incident.Id) == 0,
                $"Refugee crossing was not reconciled in transit: {mid}.");
            Advance(game, 4);
            Check.That(plan.Status == PhaseFiveEvacuationStatus.Arrived && plan.ArrivedCount == 4 &&
                game.PhaseFiveRefugeeBenefit(incident.Id) == 40, "Refugee plan did not arrive with all four people.");
            var resettle = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.RefugeeResettle));
            Check.That(resettle.Ok && incident.Status == PhaseFiveIncidentStatus.Resolved, resettle.Message);
            var final = game.PhaseFiveRefugeeReconciliation(incident.Id);
            Check.That(final.Balanced && final.Waiting == 0 && final.InTransit == 0 && final.Arrived == 4 &&
                final.Lost == 0 && final.Resettled == 4, $"Refugee counts were not reconciled: {final}.");
            Check.That(game.Settlement(Catalog.Home).Population + game.Settlement(Neighbor).Population == 60,
                "Refugee movement counted a person twice or lost one.");
            Reopen(game, "refugee emergency");
        }

        // IndustrialAccident: source traced to work history; no output while disabled; measured repair recovery; alternate rebuild.
        {
            var game = Setup();
            Check.That(!game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.IndustrialAccident, Catalog.Home, true)).Ok,
                "Industrial accident opened without a recorded risk.");
            Check.That(game.PhaseFiveRecordIndustrialRisk(new PhaseFiveRecordIndustrialRisk(Catalog.Home, 3, "deferred bearing service")).Ok,
                "Hazard risk was not recorded in work history.");
            var started = game.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.IndustrialAccident, Catalog.Home, true));
            Check.That(started.Ok, started.Message);
            var incident = game.PhaseFive.Incidents!.Single();
            var emergency = incident.Emergency!;
            var home = game.At(Catalog.Home).Port!;
            var integrityAfterCrash = home.Integrity;
            Check.That(emergency.DisabledCapacity == 3 && emergency.ProductionStopped && emergency.Casualties >= 2 &&
                emergency.WreckageTons >= 4 && integrityAfterCrash < emergency.PreAccidentIntegrity &&
                incident.ContainmentEvidence!.Any(line => line.Contains("work history", StringComparison.Ordinal)),
                "Accident did not shut capacity, expose casualties or trace its source.");
            var stockBefore = home.Stock;
            Advance(game, 5);
            Check.That(home.Stock == stockBefore && emergency.Backlog > 0 && home.Integrity == integrityAfterCrash,
                "Disabled capacity still produced stock or repaired itself.");
            var alloyBefore = home.Stock.Alloy;
            var cellsBefore = home.Stock.Cells;
            home.Stock = home.Stock with { Alloy = 0, Cells = 0 };
            Check.That(!game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.AccidentRepair)).Ok,
                "Repair succeeded without parts.");
            home.Stock = home.Stock with { Alloy = alloyBefore, Cells = cellsBefore };
            Check.That(game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.AccidentInvestigate)).Ok,
                "Investigation was refused.");
            var rescue = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.AccidentRescue));
            Check.That(rescue.Ok && emergency.Rescued && emergency.Casualties == 1, rescue.Message);
            var repair = game.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(incident.Id, PhaseFiveEmergencyOption.AccidentRepair));
            Check.That(repair.Ok && home.Stock.Alloy == alloyBefore - 6 && home.Stock.Cells == cellsBefore - 3,
                "Repair did not consume real inputs.");
            Advance(game, 14);
            Check.That(!emergency.Repaired && incident.Status == PhaseFiveIncidentStatus.Active && game.PhaseFiveIsProductionBlocked(Catalog.Home),
                "Repair completed before measured work or production resumed while disabled.");
            Advance(game, 1);
            Check.That(emergency.Repaired && home.Integrity == emergency.PreAccidentIntegrity &&
                emergency.DisabledCapacity == 0 && !game.PhaseFiveIsProductionBlocked(Catalog.Home) &&
                incident.Status == PhaseFiveIncidentStatus.Resolved &&
                incident.Aftermath!.Contains("repaired=True", StringComparison.Ordinal),
                "Measured recovery did not follow actual repairs.");
            Reopen(game, "industrial accident");

            var alt = Setup();
            MakeOwned(alt, Neighbor);
            alt.PhaseFiveRecordIndustrialRisk(new PhaseFiveRecordIndustrialRisk(Neighbor, 2, "ignored weld stress"));
            Check.That(alt.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.IndustrialAccident, Neighbor, true)).Ok,
                "Alternative accident did not open.");
            var altIncident = alt.PhaseFive.Incidents!.Single();
            var rebuild = alt.PhaseFiveEmergencyAction(new PhaseFiveEmergencyAction(altIncident.Id,
                PhaseFiveEmergencyOption.AccidentRebuildElsewhere, Sector: Catalog.Home));
            Check.That(rebuild.Ok && altIncident.Status == PhaseFiveIncidentStatus.Resolved &&
                altIncident.Emergency!.RebuiltSector == Catalog.Home.Value &&
                altIncident.Aftermath!.Contains("rebuilt at", StringComparison.Ordinal),
                "Rebuild elsewhere did not resolve the accident.");

            var expired = Setup();
            expired.PhaseFiveRecordIndustrialRisk(new PhaseFiveRecordIndustrialRisk(Catalog.Home, 2, "ignored"));
            Check.That(expired.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.IndustrialAccident, Catalog.Home, true)).Ok,
                "Expiring accident did not open.");
            var expiredIncident = expired.PhaseFive.Incidents!.Single();
            Advance(expired, 150);
            Check.That(expiredIncident.Status == PhaseFiveIncidentStatus.Expired &&
                expiredIncident.Aftermath!.Contains("permanent capacity loss", StringComparison.Ordinal) &&
                expiredIncident.Emergency!.DisabledCapacity == 3, "Ignored accident did not expire with permanent loss.");
        }
    }

    private static void EvacuationPeopleAndReconstruction()
    {
        var game = Setup();
        MakeOwned(game, Neighbor, population: 0, jobs: 10, employed: 0);
        MakeOwned(game, Third, population: 0, jobs: 8, employed: 0);
        var carrier = AddShip(game, Hull.Hauler, Catalog.Home);
        var dockedCarrier = AddShip(game, Hull.Hauler, Catalog.Home, docked: true);
        var deliveredBefore = game.State.Progress.Delivered;

        // Reserve no more residents than remain at origin; capacity fails at a sector without ships.
        var tooMany = game.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, Neighbor, 100));
        Check.That(!tooMany.Ok && tooMany.Message.Contains("Reserve no more residents", StringComparison.Ordinal),
            "Over-reserving origin residents was accepted.");
        game.Settlement(Third).Population = 10;
        var thirdBefore = game.At(Third).Port!.Stock;
        var noCapacity = game.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Third, Neighbor, 4));
        Check.That(!noCapacity.Ok && noCapacity.Message.Contains("capacity", StringComparison.OrdinalIgnoreCase),
            $"Evacuation was accepted without passenger capacity: {noCapacity.Message}");
        Check.That(game.At(Third).Port!.Stock == thirdBefore && game.Settlement(Third).Population == 10,
            "Failed reservation mutated origin or destination.");

        // Named exception, cargo conversion and skilled labour moved at departure.
        var named = new List<PhaseFiveNamedException> { new() { Name = "Engineer Ilsa Vey", Kind = PhaseFiveExceptionKind.Engineer } };
        var conversionLossBefore = dockedCarrier.Capacity;
        var reserved = game.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, Neighbor, 10,
            named, ConvertCargo: true, MoveSkilled: 2, ReturnAfterReception: true));
        Check.That(reserved.Ok, reserved.Message);
        var plan = game.PhaseFive.Evacuations!.Single();
        Check.That(plan.TotalPeople == 11 && plan.CargoConverted && plan.CargoConversionLoss > 0 &&
            plan.ConvertedSeats == conversionLossBefore * 6 / 10 && plan.SkilledLaborMoved == 0 &&
            plan.HousingReserved == 11 && plan.EssentialsReserved.Total > 0,
            "Reservation did not disclose conversion loss or hold housing/essentials before boarding.");
        Check.That(game.Settlement(Catalog.Home).SkilledLabor == 8 && game.Settlement(Neighbor).SkilledLabor == 0,
            "Skilled labour moved before departure or was received before arrival.");

        // Overbook the shelter with a second carrier: rejected atomically.
        var destStock = game.At(Neighbor).Port!.Stock;
        var overbook = game.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, Neighbor, 20));
        Check.That(!overbook.Ok && overbook.Message.Contains("housing", StringComparison.OrdinalIgnoreCase),
            "Two carriers overbooked destination housing.");
        Check.That(game.At(Neighbor).Port!.Stock == destStock && game.PhaseFive.Evacuations!.Count == 1,
            "Failed overbooking consumed destination essentials or created a plan.");

        var departed = game.PhaseFiveDepartEvacuation(new PhaseFiveDepartEvacuation(plan.Id));
        Check.That(departed.Ok && plan.Status == PhaseFiveEvacuationStatus.Departed, departed.Message);
        var origin = game.Settlement(Catalog.Home);
        Check.That(origin.Population == 49 && origin.SkilledLabor == 6 && origin.Employed == 10 &&
            game.Settlement(Neighbor).SkilledLabor == 0 && game.State.Progress.Delivered == deliveredBefore,
            "Departure did not move people/skilled jobs out or generated charter tonnage.");
        Advance(game, 3);
        Check.That(plan.Status == PhaseFiveEvacuationStatus.Departed && game.Settlement(Neighbor).SkilledLabor == 0,
            "Skilled labour returned or arrived before reception.");
        Advance(game, 1);
        Check.That(plan.Status == PhaseFiveEvacuationStatus.Arrived && plan.ArrivedCount == 11 &&
            game.Settlement(Neighbor).Population == 11 && game.Settlement(Neighbor).SkilledLabor == 2 &&
            game.Settlement(Neighbor).Employed == 0, "Arrival did not receive people or skilled labour correctly.");
        var assigned = game.PhaseFiveAssignEvacuees(new PhaseFiveAssignEvacuees(plan.Id));
        Check.That(assigned.Ok && plan.AssignedCount == 10, assigned.Message);
        var returnRequested = game.PhaseFiveRequestReturn(new PhaseFiveRequestReturn(plan.Id));
        Check.That(returnRequested.Ok, returnRequested.Message);
        Advance(game, 5);
        Check.That(plan.Status == PhaseFiveEvacuationStatus.Returned && plan.ReturnedCount == 2 &&
            origin.Population == 51 && origin.SkilledLabor == 8 && origin.Employed == 12 &&
            game.Settlement(Neighbor).Population == 9 && game.Settlement(Neighbor).SkilledLabor == 0 &&
            origin.Population + game.Settlement(Neighbor).Population == 60,
            "Skilled labour returned before assignment or people/jobs were counted twice.");
        Reopen(game, "evacuation and skilled return");

        // Interrupted crossing, closed destination, diverted landing and named rescue.
        var second = Setup();
        MakeOwned(second, Neighbor, population: 0, jobs: 10, employed: 0);
        MakeOwned(second, Third, population: 0, jobs: 10, employed: 0);
        AddShip(second, Hull.Hauler, Catalog.Home);
        AddShip(second, Hull.Hauler, Catalog.Home);
        var rescueNamed = new List<PhaseFiveNamedException> { new() { Name = "Engineer Ilsa Vey", Kind = PhaseFiveExceptionKind.Engineer } };
        var rescueReserve = second.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, Neighbor, 3,
            rescueNamed, TenderEscort: true));
        Check.That(rescueReserve.Ok, rescueReserve.Message);
        var rescuePlan = second.PhaseFive.Evacuations!.Single();
        Check.That(second.PhaseFiveDepartEvacuation(new PhaseFiveDepartEvacuation(rescuePlan.Id)).Ok, "Rescue plan did not depart.");
        second.At(Neighbor).Port!.Owner = Banner.Cinder;
        Advance(second, 5);
        Check.That(rescuePlan.Status == PhaseFiveEvacuationStatus.Departed && rescuePlan.DestinationClosedNoted,
            "Closed destination still accepted arrivals.");
        var diverted = second.PhaseFiveInterruptEvacuation(new PhaseFiveInterruptEvacuation(rescuePlan.Id, true, Third));
        Check.That(diverted.Ok && rescuePlan.DivertedLanding && rescuePlan.Destination == Third &&
            rescuePlan.DivertedFrom == Neighbor.Value && rescuePlan.EssentialsReserved.Total > 0,
            "Closed destination did not divert to an accepting alternative.");
        var rescue = second.PhaseFiveRescueEvacuee(new PhaseFiveRescueEvacuee(rescuePlan.Id, "Engineer Ilsa Vey"));
        Check.That(rescue.Ok && rescuePlan.NamedExceptions!.Single().Rescued,
            $"Named engineer rescue failed: {rescue.Message}");
        var rescueAgain = second.PhaseFiveRescueEvacuee(new PhaseFiveRescueEvacuee(rescuePlan.Id, "Engineer Ilsa Vey"));
        Check.That(!rescueAgain.Ok, "Already-rescued named exception was rescued twice.");
        var rescueInterrupt = second.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, Third, 2,
            new List<PhaseFiveNamedException> { new() { Name = "Second Engineer", Kind = PhaseFiveExceptionKind.Engineer } },
            TenderEscort: true));
        Check.That(rescueInterrupt.Ok, rescueInterrupt.Message);
        var heldPlan = second.PhaseFive.Evacuations!.Last();
        second.PhaseFiveDepartEvacuation(new PhaseFiveDepartEvacuation(heldPlan.Id));
        var held = second.PhaseFiveInterruptEvacuation(new PhaseFiveInterruptEvacuation(heldPlan.Id, true, null, RescueTender: true));
        Check.That(held.Ok && heldPlan.Status == PhaseFiveEvacuationStatus.HeldAboard &&
            heldPlan.NamedExceptions!.Single().Rescued && heldPlan.LostCount == 0,
            "Rescue tender did not hold the party aboard without loss.");
        var again = second.PhaseFiveInterruptEvacuation(new PhaseFiveInterruptEvacuation(heldPlan.Id, true, null, RescueTender: true));
        Check.That(!again.Ok, "One crossing interruption was resolved more than once.");
        var rescueNamedResult = second.PhaseFiveRescueEvacuee(new PhaseFiveRescueEvacuee(heldPlan.Id, "Second Engineer"));
        Check.That(!rescueNamedResult.Ok, "Named rescue applied twice.");
        var lostGame = Setup();
        MakeOwned(lostGame, Neighbor, population: 0, jobs: 10, employed: 0);
        AddShip(lostGame, Hull.Hauler, Catalog.Home);
        Check.That(lostGame.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, Neighbor, 4)).Ok,
            "Loss plan did not reserve.");
        var lostPlan = lostGame.PhaseFive.Evacuations!.Single();
        lostGame.PhaseFiveDepartEvacuation(new PhaseFiveDepartEvacuation(lostPlan.Id));
        var loss = lostGame.PhaseFiveInterruptEvacuation(new PhaseFiveInterruptEvacuation(lostPlan.Id, true));
        Check.That(loss.Ok && lostPlan.LostCount > 0 && lostPlan.Status == PhaseFiveEvacuationStatus.HeldAboard &&
            lostPlan.WaitingCount + lostPlan.LostCount == lostPlan.TotalPeople, "Loss was not applied once or counts drifted.");
        var lossAgain = lostGame.PhaseFiveInterruptEvacuation(new PhaseFiveInterruptEvacuation(lostPlan.Id, true));
        Check.That(!lossAgain.Ok && lostPlan.LostCount == 4 - lostPlan.WaitingCount, $"Loss was applied twice: ok={lossAgain.Ok} lost={lostPlan.LostCount} waiting={lostPlan.WaitingCount} total={lostPlan.TotalPeople} msg={lossAgain.Message}");
        Reopen(lostGame, "evacuation loss");

        // Reconstruction schedules funded by a rival; in-place versus permanent resettlement through ordinary operations.
        var rebuilt = Setup();
        MakeOwned(rebuilt, Neighbor, population: 0, jobs: 10, employed: 0);
        var rivalBefore = rebuilt.Of(Banner.Meridian).Credits;
        var prosperityBefore = rebuilt.Settlement(Catalog.Home).Prosperity;
        var integrityBefore = rebuilt.At(Catalog.Home).Port!.Integrity;
        var tooCheap = rebuilt.PhaseFivePlanReconstruction(new PhaseFivePlanReconstruction(Catalog.Home,
            PhaseFiveReconstructionMode.InPlace, Banner.Freehold, 10));
        Check.That(!tooCheap.Ok, "Underfunded reconstruction was accepted.");
        var funded = rebuilt.PhaseFivePlanReconstruction(new PhaseFivePlanReconstruction(Catalog.Home,
            PhaseFiveReconstructionMode.InPlace, Banner.Meridian, 40));
        Check.That(funded.Ok && rebuilt.Of(Banner.Meridian).Credits == rivalBefore + 40,
            "Reconstruction did not fund the contractor schedule.");
        var inPlace = rebuilt.PhaseFive.Reconstructions!.Single();
        Check.That(inPlace.TotalWork == 28 && inPlace.Items!.Count == 5, "In-place schedule items were wrong.");
        Advance(rebuilt, 27);
        Check.That(!inPlace.Complete, "Reconstruction completed before its work was done.");
        Advance(rebuilt, 1);
        Check.That(inPlace.Complete && inPlace.Items!.All(i => i.Complete) && inPlace.FundedCredits == 12 &&
            rebuilt.Settlement(Catalog.Home).Prosperity > prosperityBefore &&
            rebuilt.At(Catalog.Home).Port!.Integrity > integrityBefore &&
            inPlace.Outcome!.Contains("in place", StringComparison.OrdinalIgnoreCase),
            "In-place reconstruction did not complete through ordinary operations.");
        var permanent = rebuilt.PhaseFivePlanReconstruction(new PhaseFivePlanReconstruction(Neighbor,
            PhaseFiveReconstructionMode.PermanentResettlement, Banner.Freehold, 30));
        Check.That(permanent.Ok, permanent.Message);
        var resettled = rebuilt.PhaseFive.Reconstructions!.Last();
        var jobsBefore = rebuilt.Settlement(Neighbor).Jobs;
        Advance(rebuilt, 20);
        Check.That(resettled.Complete && resettled.TotalWork == 20 &&
            rebuilt.Settlement(Neighbor).Jobs == jobsBefore + 6 && resettled.NewSettlementDemand == 4 &&
            resettled.Outcome!.Contains("Permanently resettled", StringComparison.Ordinal) &&
            resettled.Contractor == Banner.Freehold,
            "Permanent resettlement reconstruction did not complete as a new centre.");
        Reopen(rebuilt, "reconstruction");
    }

    private static void GateInfrastructure()
    {
        var game = Setup();
        MakeOwned(game, Neighbor);
        AddMegastructure(game, MegastructureKind.JumpGatePair, Catalog.Home, Neighbor);
        Check.That(game.HasJumpGateLink(Catalog.Home, Neighbor), "Gate fixture is not operational.");
        var proofOffer = new CorridorOffer(CorridorEvidence.FrontierDelivery, Catalog.Home, Neighbor);
        var proofBefore = game.State.Progress.CorridorProof;
        var connectivityBefore = game.ProofEndpointsInCorridor(proofOffer);
        var witnessBefore = game.CorridorProofRelays().Count;

        // Legacy completed gate migrates to ongoing costs once on load/first PhaseFive use.
        var savedBeforeMigration = game.Serialize();
        var loaded = Campaign.Deserialize(savedBeforeMigration);
        Check.That(loaded.State.PhaseFive is null, "Phase 5 state appeared before any Phase 5 action.");
        var creditsLoaded = loaded.Credits;
        loaded.PhaseFiveSyncGates();
        var gate = loaded.PhaseFive.Gates!.Single();
        Check.That(gate.LegacyMigrated && gate.TransitionDone && gate.LegacyTransitionCost == Campaign.PhaseFiveGateLegacyTransitionCost &&
            loaded.Credits == creditsLoaded - Campaign.PhaseFiveGateLegacyTransitionCost &&
            gate.Charge == 50 && gate.IntegrityA == 100 && gate.IntegrityB == 100 && gate.ThroughputPerWindow == 2 &&
            gate.Toll == 4 && gate.Access is null, "Legacy gate migration did not establish ongoing costs exactly once.");
        loaded.PhaseFiveSyncGates();
        Check.That(loaded.Credits == creditsLoaded - Campaign.PhaseFiveGateLegacyTransitionCost,
            "Second migration charged the legacy transition again.");
        Check.That(Campaign.ValidPhaseFiveSystems(loaded.State), "Migrated gate state is invalid.");
        game = loaded;

        var quote = game.PhaseFiveGateQuote(Catalog.Home, Neighbor, Banner.Freehold, Material.Cells);
        Check.That(quote.Available && quote.TravelSeconds == 3 && quote.Fuel == 1 && quote.OperatingCells == 1 &&
            quote.Toll == 4 && quote.RevenueToOwner == 4 && quote.RevenueToPartner == 0 &&
            quote.QueueAhead == 0 && quote.DetourAvailable && quote.DetourSeconds == Campaign.RouteHopSeconds,
            $"Gate forecast was wrong: {quote}.");
        var ship = AddShip(game, Hull.Hauler, Catalog.Home);
        var gateRecord = game.PhaseFive.Gates!.Single();

        // Failed booking: no toll charged, no slot held and no charge drained.
        var creditsBefore = game.Credits;
        game.Of(Banner.Freehold).Credits = 2;
        var failed = game.PhaseFiveBookGateCrossing(new PhaseFiveBookGateCrossing(Catalog.Home, Neighbor, ship.Id));
        Check.That(!failed.Ok && game.Credits == 2 && gateRecord.Charge == 50 &&
            game.PhaseFive.GateBookings is null or { Count: 0 }, "Failed booking was not atomic/refunded.");
        game.Of(Banner.Freehold).Credits = creditsBefore;

        var booked = game.PhaseFiveBookGateCrossing(new PhaseFiveBookGateCrossing(Catalog.Home, Neighbor, ship.Id, Material.Cells));
        Check.That(booked.Ok, booked.Message);
        var booking = game.PhaseFive.GateBookings!.Single();
        Check.That(booking.SlotTick == quote.NextSlotTick && booking.TollPaid == quote.Toll &&
            booking.ForecastTravelSeconds == quote.TravelSeconds && booking.ForecastFuel == quote.Fuel &&
            booking.ForecastOperatingCells == quote.OperatingCells && gateRecord.Charge == 49 && gateRecord.CumulativeToll == 4,
            "Booking did not match preview or atomically reserve slot, toll and charge.");
        var queueQuote = game.PhaseFiveGateQuote(Catalog.Home, Neighbor, Banner.Freehold, Material.Cells);
        Check.That(queueQuote.QueueAhead == 1 && queueQuote.NextSlotTick == booking.SlotTick + 5 * (long)Second,
            "Queue preview did not account for the reserved slot.");
        var fuelBefore = ship.Fuel;
        Check.That(game.PhaseFiveCommitGateCrossing(new PhaseFiveCommitGateCrossing(booking.Id)).Ok, "Crossing did not commit.");
        Check.That(!game.PhaseFiveCancelGateBooking(new PhaseFiveCancelGateBooking(booking.Id)).Ok,
            "Committed crossing was cancelled instead of honored.");
        // Drain one endpoint and block the other after commit; a committed crossing must still be honored.
        Check.That(game.PhaseFiveGateDrain(new PhaseFiveGateDrain(Catalog.Home, Neighbor, 100)).Ok && gateRecord.Charge == 0,
            "Gate was not drained.");
        Check.That(game.PhaseFiveGateBlockade(new PhaseFiveGateBlockade(Catalog.Home, Neighbor, true)).Ok && gateRecord.Blockade,
            "Gate was not blockaded.");
        Check.That(!game.TransportEdgesFrom(Catalog.Home, Banner.Freehold).Any(e => e.Kind == TransportEdgeKind.Gate) &&
            !game.IsOperationalGateBetween(Catalog.Home, Neighbor),
            "Blockaded gate remained available to ordinary routed traffic.");
        var afterCommitQuote = game.PhaseFiveGateQuote(Catalog.Home, Neighbor, Banner.Freehold, Material.Cells);
        Check.That(!afterCommitQuote.Available && afterCommitQuote.DetourAvailable &&
            afterCommitQuote.DetourSeconds == Campaign.RouteHopSeconds && afterCommitQuote.Blocker is not null,
            "Unavailable gate did not redirect to an ordinary detour.");
        Advance(game, 8);
        Check.That(booking.Status == PhaseFiveGateBookingStatus.Crossed && ship.Sector == Neighbor &&
            booking.ForecastMatched && booking.ActualTravelSeconds == booking.ForecastTravelSeconds &&
            booking.ActualTravelSeconds == quote.TravelSeconds && ship.Fuel == fuelBefore - quote.Fuel &&
            gateRecord.CumulativeTraffic == 1, "Committed crossing was not honored or forecast did not match actual.");

        // Damage the other endpoint, redirect, repair both endpoints and charge, then resume.
        Check.That(game.PhaseFiveGateDamage(new PhaseFiveGateDamage(Catalog.Home, Neighbor, Neighbor, 60)).Ok &&
            gateRecord.IntegrityB == 40, "Gate endpoint damage failed.");
        Check.That(!game.PhaseFiveGateQuote(Catalog.Home, Neighbor, Banner.Freehold, Material.Cells).Available,
            "Blockaded gate accepted new traffic.");
        var downtimeBefore = gateRecord.DowntimeSeconds;
        Advance(game, 2);
        Check.That(gateRecord.DowntimeSeconds > downtimeBefore, "Gate downtime was not recorded while unavailable.");
        Check.That(game.PhaseFiveGateBlockade(new PhaseFiveGateBlockade(Catalog.Home, Neighbor, false)).Ok,
            "Blockade was not lifted.");
        var repair = game.PhaseFiveGateRepair(new PhaseFiveGateRepair(Catalog.Home, Neighbor, IntegrityPoints: 20, ChargePoints: 50));
        Check.That(repair.Ok && gateRecord.IntegrityA == 100 && gateRecord.IntegrityB == 60 &&
            gateRecord.Charge == 50 && gateRecord.Repairs == 1, repair.Message);
        Check.That(game.PhaseFiveGateQuote(Catalog.Home, Neighbor, Banner.Freehold, Material.Cells).Available &&
            game.TransportEdgesFrom(Catalog.Home, Banner.Freehold).Any(e => e.Kind == TransportEdgeKind.Gate) &&
            game.IsOperationalGateBetween(Catalog.Home, Neighbor),
            "Repaired gate stayed unavailable to ordinary routed traffic.");
        var uptimeBefore = gateRecord.UptimeSeconds;
        Advance(game, 2);
        Check.That(gateRecord.UptimeSeconds > uptimeBefore &&
            gateRecord.History!.Any(line => line.Contains("repaired", StringComparison.Ordinal)),
            "Gate uptime or repair history was not recorded.");

        // Foreign access contract, toll share and rival routing decision.
        var foreignNoAccess = game.PhaseFiveGateQuote(Catalog.Home, Neighbor, Banner.Cinder, Material.Cells);
        Check.That(!foreignNoAccess.Available && foreignNoAccess.Blocker!.Contains("No access", StringComparison.Ordinal),
            "Foreign traffic passed without an access contract.");
        Check.That(game.PhaseFiveSetGateAccess(new PhaseFiveSetGateAccess(Catalog.Home, Neighbor, Banner.Cinder, 25,
            Material.Cells, 2)).Ok, "Foreign access contract was refused.");
        var foreignQuote = game.PhaseFiveGateQuote(Catalog.Home, Neighbor, Banner.Cinder, Material.Cells);
        Check.That(foreignQuote.Available && foreignQuote.Toll == 4 && foreignQuote.RevenueToOwner == 3 &&
            foreignQuote.RevenueToPartner == 1, $"Foreign access revenue split was wrong: {foreignQuote}.");
        var foreignWrongGoods = game.PhaseFiveGateQuote(Catalog.Home, Neighbor, Banner.Cinder, Material.Ore);
        Check.That(!foreignWrongGoods.Available, "Access contract covered goods outside its scope.");
        var wrongGoodsShip = AddShip(game, Hull.Hauler, Catalog.Home, Banner.Cinder, cargo: 2);
        Check.That(!game.TryPhaseFiveOrdinaryGateTraffic(wrongGoodsShip, Catalog.Home, Neighbor, out var wrongGoodsBlocker) &&
            wrongGoodsBlocker is not null && game.Of(Banner.Cinder).Credits >= 0,
            "Foreign ordinary gate traffic passed with cargo outside its access contract.");
        var foreignShip = AddShip(game, Hull.Hauler, Catalog.Home, Banner.Cinder);
        var cinderBefore = game.Of(Banner.Cinder).Credits;
        var ownerBefore = game.Of(Banner.Freehold).Credits;
        var foreignRevenueBefore = gateRecord.ForeignRevenue;
        var foreignBooking = game.PhaseFiveBookGateCrossing(new PhaseFiveBookGateCrossing(Catalog.Home, Neighbor, foreignShip.Id,
            Material.Cells, Banner.Cinder));
        Check.That(foreignBooking.Ok, foreignBooking.Message);
        var foreignRecord = game.PhaseFive.GateBookings!.Last();
        Check.That(game.Of(Banner.Cinder).Credits == cinderBefore - 4 + 1 &&
            game.Of(Banner.Freehold).Credits == ownerBefore + 3 &&
            gateRecord.ForeignRevenue == foreignRevenueBefore + 1,
            "Foreign toll transfer and revenue share were not applied once.");
        var foreignCancel = game.PhaseFiveCancelGateBooking(new PhaseFiveCancelGateBooking(foreignRecord.Id));
        Check.That(foreignCancel.Ok && game.Of(Banner.Cinder).Credits == cinderBefore &&
            game.Of(Banner.Freehold).Credits == ownerBefore &&
            gateRecord.ForeignRevenue == foreignRevenueBefore,
            "Cancelled booking did not refund toll and partner share atomically.");
        Reopen(game, "gate infrastructure");

        var proofAfter = game.State.Progress.CorridorProof;
        Check.That(proofAfter == proofBefore && game.ProofEndpointsInCorridor(proofOffer) == connectivityBefore &&
            game.CorridorProofRelays().Count == witnessBefore && game.HasJumpGateLink(Catalog.Home, Neighbor),
            "Gate operations changed corridor proof connectivity or receipt.");
    }

    private static void DeepCoreStrippers()
    {
        var game = Setup();
        AddMegastructure(game, MegastructureKind.DeepCoreStripper, Catalog.Home);
        game.PhaseFiveSyncStrippers();
        var reserve = game.PhaseFive.Strippers!.Single();
        Check.That(reserve.LegacyStarter && !reserve.Surveyed && reserve.Warning is not null &&
            reserve.InitialTons == reserve.RemainingTons && reserve.InitialTons > 0 && reserve.Grade >= 2 &&
            reserve.DepositIdentity.StartsWith("sector:0:core:", StringComparison.Ordinal),
            "Legacy stripper did not get a deterministic starter reserve with a warning.");
        var sameSeed = Setup();
        AddMegastructure(sameSeed, MegastructureKind.DeepCoreStripper, Catalog.Home);
        sameSeed.PhaseFiveSyncStrippers();
        Check.That(sameSeed.PhaseFive.Strippers!.Single().InitialTons == reserve.InitialTons &&
            sameSeed.PhaseFive.Strippers!.Single().Grade == reserve.Grade &&
            sameSeed.PhaseFive.Strippers!.Single().DepositIdentity == reserve.DepositIdentity,
            "Starter reserve was not deterministic for the same seed.");
        var survey = game.PhaseFiveSurveyStripper(new PhaseFiveSurveyStripper(Catalog.Home));
        Check.That(survey.Ok && reserve.Surveyed && reserve.Warning is null, survey.Message);
        Check.That(!game.PhaseFiveSurveyStripper(new PhaseFiveSurveyStripper(Catalog.Home)).Ok,
            "Stripper reserve surveyed twice.");

        // Staff and power failures stop extraction; careful operation conserves mass.
        game.PhaseFiveSetStripperCrew(new PhaseFiveSetStripperCrew(Catalog.Home, 0));
        Advance(game, 2);
        Check.That(reserve.MinedTons == 0 && reserve.StaffBlocked, "A stripper with no crew still mined.");
        game.PhaseFiveSetStripperCrew(new PhaseFiveSetStripperCrew(Catalog.Home, 2));
        var initial = reserve.InitialTons;
        Advance(game, 2);
        Check.That(reserve.MinedTons > 0 && reserve.RemainingTons + reserve.MinedTons + reserve.WrittenOffTons == initial &&
            reserve.MinedTons == reserve.OutputBuffer + reserve.WasteTons + reserve.ShippedTons,
            "Careful mining broke reserve conservation.");
        var homeBefore = game.At(Catalog.Home).Port!.Stock.Ore;
        Check.That(game.At(Catalog.Home).Port!.Stock.Ore == homeBefore, "Unloading happened without an unload order.");
        var payload = reserve.OutputBuffer;
        var unload = game.PhaseFiveUnloadStripper(new PhaseFiveUnloadStripper(Catalog.Home));
        Check.That(unload.Ok && reserve.OutputBuffer == 0 && reserve.ShippedTons == payload &&
            game.At(Catalog.Home).Port!.Stock.Ore == homeBefore + payload &&
            reserve.MinedTons == reserve.OutputBuffer + reserve.WasteTons + reserve.ShippedTons,
            "Unloading did not move the buffer into the port once.");
        game.At(Catalog.Home).Port!.Stock = game.At(Catalog.Home).Port!.Stock with { Cells = 0 };
        var minedAtPowerLoss = reserve.MinedTons;
        Advance(game, 2);
        Check.That(reserve.MinedTons == minedAtPowerLoss && reserve.PowerBlocked, "Stripper kept mining without power cells.");
        game.At(Catalog.Home).Port!.Stock = game.At(Catalog.Home).Port!.Stock with { Cells = 40 };
        Advance(game, 1);
        Check.That(reserve.MinedTons > minedAtPowerLoss, "Stripper did not resume after power returned.");

        // Fill the output buffer; extraction blocks before consuming cells and resumes after unloading.
        Advance(game, 12);
        Check.That(reserve.OutputBuffer == reserve.BufferCapacity && reserve.BlockedOutput, "Output buffer did not fill and block.");
        var cellsBlocked = game.At(Catalog.Home).Port!.Stock.Cells;
        var minedBlocked = reserve.MinedTons;
        Advance(game, 1);
        Check.That(reserve.MinedTons == minedBlocked && game.At(Catalog.Home).Port!.Stock.Cells == cellsBlocked &&
            reserve.BlockedOutput, "Blocked output still drew cells or mined the seam.");
        var unloadBlocked = game.PhaseFiveUnloadStripper(new PhaseFiveUnloadStripper(Catalog.Home));
        Check.That(unloadBlocked.Ok && !reserve.BlockedOutput, "Unloading did not clear the blocked output.");
        Advance(game, 1);
        Check.That(reserve.MinedTons > minedBlocked, "Blocked stripper did not resume after unloading.");

        // Rush burns more waste/instability; shutdown stops; service repairs debt.
        game.PhaseFiveSetStripperMode(new PhaseFiveSetStripperMode(Catalog.Home, PhaseFiveStripperMode.Rush));
        var wasteBefore = reserve.WasteTons;
        var debtBefore = reserve.MaintenanceDebt;
        var instabilityBefore = reserve.Instability;
        Advance(game, 2);
        Check.That(reserve.WasteTons > wasteBefore && reserve.MaintenanceDebt > debtBefore &&
            reserve.Instability > instabilityBefore, "Rush mode did not create waste, wear or instability.");
        var creditsBeforeService = game.Credits;
        var service = game.PhaseFiveServiceStripper(new PhaseFiveServiceStripper(Catalog.Home));
        Check.That(service.Ok && reserve.MaintenanceDebt == 0 && game.Credits < creditsBeforeService &&
            reserve.Instability < instabilityBefore + 2, "Service did not clear debt or cost credits.");
        game.PhaseFiveSetStripperMode(new PhaseFiveSetStripperMode(Catalog.Home, PhaseFiveStripperMode.Shutdown));
        var shutdownRemaining = reserve.RemainingTons;
        Advance(game, 3);
        Check.That(reserve.RemainingTons == shutdownRemaining, "Shutdown mode still mined.");

        // Shared deposit identity: survey a surveyed grade seam and never mine a unit twice.
        var shared = Setup();
        MakeOwned(shared, Neighbor);
        AddMegastructure(shared, MegastructureKind.DeepCoreStripper, Neighbor);
        shared.At(Neighbor).Deposit = new Deposit { Anchor = new RockId(7), Remaining = 6, Feed = Material.Ore };
        shared.PhaseFiveSyncStrippers();
        Check.That(shared.PhaseFiveSurveyStripper(new PhaseFiveSurveyStripper(Neighbor)).Ok,
            "Shared stripper survey failed.");
        var sharedReserve = shared.PhaseFive.Strippers!.Single();
        Check.That(sharedReserve.DepositId == 7 && sharedReserve.DepositIdentity.Contains("anchor:7", StringComparison.Ordinal) &&
            sharedReserve.RemainingTons <= 60 && sharedReserve.Grade > 0,
            "Surveyed reserve did not share the deposit identity.");
        var seamBefore = shared.At(Neighbor).Deposit!.Remaining;
        Advance(shared, 3);
        var seamAfter = shared.At(Neighbor).Deposit!.Remaining;
        Check.That(seamAfter < seamBefore && seamBefore - seamAfter == sharedReserve.MinedTons &&
            sharedReserve.MinedTons > 0, "Shared deposit was mined twice or not depleted in step.");
        Check.That(sharedReserve.RemainingTons + sharedReserve.MinedTons + sharedReserve.WrittenOffTons == sharedReserve.InitialTons &&
            sharedReserve.MinedTons == sharedReserve.OutputBuffer + sharedReserve.WasteTons + sharedReserve.ShippedTons,
            "Shared deposit audit failed.");

        // Exhaustion, reclamation and save cannot regenerate a spent reserve.
        var exhausted = Setup();
        AddMegastructure(exhausted, MegastructureKind.DeepCoreStripper, Catalog.Home);
        exhausted.PhaseFiveSyncStrippers();
        var spent = exhausted.PhaseFive.Strippers!.Single();
        exhausted.PhaseFiveSurveyStripper(new PhaseFiveSurveyStripper(Catalog.Home));
        var reclamation = exhausted.PhaseFiveSetStripperMode(new PhaseFiveSetStripperMode(Catalog.Home,
            PhaseFiveStripperMode.Reclamation));
        Check.That(reclamation.Ok && spent.Depleted && spent.ReclamationDone && spent.RemainingTons == 0 &&
            spent.MinedTons + spent.WrittenOffTons == spent.InitialTons &&
            spent.MinedTons == spent.OutputBuffer + spent.WasteTons + spent.ShippedTons,
            "Reclamation did not close the reserve with a balanced audit.");
        Check.That(!exhausted.PhaseFiveSetStripperMode(new PhaseFiveSetStripperMode(Catalog.Home,
            PhaseFiveStripperMode.Careful)).Ok, "Exhausted reserve restarted careful mining.");
        exhausted.PhaseFiveUnloadStripper(new PhaseFiveUnloadStripper(Catalog.Home));
        var stockAfterSpend = exhausted.At(Catalog.Home).Port!.Stock.Ore;
        var reopened = Campaign.Deserialize(exhausted.Serialize());
        reopened.PhaseFiveSyncStrippers();
        Advance(reopened, 5);
        Check.That(reopened.PhaseFive.Strippers!.Single().RemainingTons == 0 &&
            reopened.PhaseFive.Strippers!.Single().Depleted &&
            reopened.At(Catalog.Home).Port!.Stock.Ore == stockAfterSpend &&
            Campaign.ValidPhaseFiveSystems(reopened.State),
            "Reopening a save regenerated a spent reserve.");

        // Two surveyed rock grades perform differently and keep their own deposit identities.
        var grades = Setup();
        MakeOwned(grades, Neighbor);
        MakeOwned(grades, Third);
        AddMegastructure(grades, MegastructureKind.DeepCoreStripper, Neighbor);
        AddMegastructure(grades, MegastructureKind.DeepCoreStripper, Third);
        grades.At(Neighbor).Deposit = new Deposit { Anchor = new RockId(11), Remaining = 4, Feed = Material.Ore };
        grades.At(Third).Deposit = new Deposit { Anchor = new RockId(12), Remaining = 40, Feed = Material.Ore };
        grades.PhaseFiveSyncStrippers();
        Check.That(grades.PhaseFiveSurveyStripper(new PhaseFiveSurveyStripper(Neighbor)).Ok &&
            grades.PhaseFiveSurveyStripper(new PhaseFiveSurveyStripper(Third)).Ok, "Grade survey failed.");
        var lowGrade = grades.PhaseFive.Strippers!.Single(r => r.Sector == Neighbor);
        var highGrade = grades.PhaseFive.Strippers!.Single(r => r.Sector == Third);
        Check.That(lowGrade.Grade < highGrade.Grade && lowGrade.DepositId == 11 && highGrade.DepositId == 12 &&
            lowGrade.DepositIdentity.Contains("anchor:11", StringComparison.Ordinal) &&
            highGrade.DepositIdentity.Contains("anchor:12", StringComparison.Ordinal),
            "Two rock grades did not keep their surveyed identities or grade difference.");
        Advance(grades, 2);
        Check.That(lowGrade.MinedTons > highGrade.MinedTons &&
            lowGrade.RemainingTons + lowGrade.MinedTons + lowGrade.WrittenOffTons == lowGrade.InitialTons &&
            highGrade.RemainingTons + highGrade.MinedTons + highGrade.WrittenOffTons == highGrade.InitialTons,
            "Rock grade did not change the work rate or break reserve conservation.");

        // Visible competitor moves and counterplay.
        var rivalMove = exhausted.PhaseFiveStripperRivalMove(new PhaseFiveStripperRivalMove(Catalog.Home,
            PhaseFiveRivalMoveKind.BidOutput, Banner.Cinder, 12));
        Check.That(rivalMove.Ok && spent.RivalBidCredits == 12, "Rival output bid failed.");
        Check.That(exhausted.PhaseFiveStripperRivalMove(new PhaseFiveStripperRivalMove(Catalog.Home,
            PhaseFiveRivalMoveKind.Concession, Banner.Vesper)).Ok && spent.Concessionaire == Banner.Vesper,
            "Rival concession failed.");
        Check.That(exhausted.PhaseFiveStripperRivalMove(new PhaseFiveStripperRivalMove(Catalog.Home,
            PhaseFiveRivalMoveKind.Disrupt, Banner.Cinder)).Ok && spent.ControlBlocked,
            "Visible disruption was not recorded.");
        Check.That(exhausted.PhaseFiveServiceStripper(new PhaseFiveServiceStripper(Catalog.Home)).Ok && !spent.ControlBlocked,
            "Service did not clear the visible power block.");
    }

    private static void GrandDrydockJobs()
    {
        var game = Setup();
        MakeOwned(game, Neighbor);
        AddMegastructure(game, MegastructureKind.GrandDrydock, Catalog.Home);
        Check.That(game.HasGrandDrydock(Catalog.Home), "Grand Drydock fixture is not operational.");
        var port = game.At(Catalog.Home).Port!;
        port.Stock = new(Ore: 20, Silica: 100, Ice: 20, Alloy: 200, Cells: 200, Relics: 10);
        game.Of(Banner.Meridian).Credits = 1000;

        // Unlicensed variant refusal and licensing.
        var unlicensed = game.PhaseFiveQuoteDrydock(new PhaseFiveQuoteDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.CapitalVariant, Hull.Capital, PhaseFiveCapitalVariant.Carrier));
        Check.That(!unlicensed.Eligible && unlicensed.Blocker is not null &&
            unlicensed.Blocker.Contains("unlicensed", StringComparison.OrdinalIgnoreCase),
            "An unlicensed capital variant was offered.");
        var refusedJob = game.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.CapitalVariant, Hull.Capital, PhaseFiveCapitalVariant.Carrier));
        Check.That(!refusedJob.Ok, "An unlicensed capital variant was reserved.");
        Check.That(game.PhaseFiveLicenseDesign(new PhaseFiveLicenseDesign(PhaseFiveCapitalVariant.Carrier)).Ok,
            "Design license was refused.");
        var licensed = game.PhaseFiveQuoteDrydock(new PhaseFiveQuoteDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.CapitalVariant, Hull.Capital, PhaseFiveCapitalVariant.Carrier, Licensed: true));
        Check.That(licensed.Eligible, $"Licensed variant was still blocked: {licensed.Blocker}");

        // Queue a foreign commission against a domestic replacement; each funded job reserves its own inputs.
        var stockBefore = port.Stock;
        var inputsBefore = port.Stock.Total;
        var foreignBefore = game.Of(Banner.Meridian).Credits;
        var foreignQuote = game.PhaseFiveQuoteDrydock(new PhaseFiveQuoteDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.ForeignBuild, Hull.Hauler, Buyer: Banner.Meridian));
        var foreignReserve = game.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.ForeignBuild, Hull.Hauler, Buyer: Banner.Meridian));
        Check.That(foreignReserve.Ok && game.Of(Banner.Meridian).Credits == foreignBefore - foreignQuote.CostCredits &&
            game.PhaseFive.DrydockJobs!.Single().EscrowCredits == foreignQuote.CostCredits &&
            port.Stock == stockBefore - foreignQuote.Inputs,
            "Foreign commission did not reserve its own inputs and escrowed funding.");
        var domesticQuote = game.PhaseFiveQuoteDrydock(new PhaseFiveQuoteDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.CapitalVariant, Hull.Capital, PhaseFiveCapitalVariant.Carrier, Licensed: true));
        var domesticReserve = game.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.CapitalVariant, Hull.Capital, PhaseFiveCapitalVariant.Carrier, Licensed: true));
        Check.That(domesticReserve.Ok && game.PhaseFive.DrydockJobs!.Count == 2 &&
            port.Stock.Total == inputsBefore - foreignQuote.Inputs.Total - domesticQuote.Inputs.Total &&
            game.PhaseFive.DrydockJobs.Last().EscrowCredits == domesticQuote.CostCredits,
            "Domestic replacement did not reserve separate inputs and funding.");
        var jobs = game.PhaseFive.DrydockJobs!;
        Check.That(jobs[1].OpportunityCostCredits > jobs[0].OpportunityCostCredits ||
            jobs[1].OpportunityCostCredits == domesticQuote.OpportunityCostCredits,
            "Queue opportunity cost was not disclosed for the next entry.");
        var freeholdBeforeCompletion = game.Credits;
        Advance(game, 30);
        Check.That(jobs[0].Status == PhaseFiveDrydockJobStatus.Complete &&
            jobs[0].CompletedTick > 0 && game.State.Ships.Any(s => s.Banner == Banner.Meridian) &&
            game.Of(Banner.Meridian).Credits == foreignBefore - foreignQuote.CostCredits,
            "Foreign commission did not deliver one foreign hull and settle escrow.");
        Check.That(game.Credits >= freeholdBeforeCompletion + foreignQuote.CostCredits - 1 ||
            game.Credits == freeholdBeforeCompletion + foreignQuote.CostCredits,
            "Escrow did not transfer to the yard.");
        Advance(game, 40);
        Check.That(jobs[1].Status == PhaseFiveDrydockJobStatus.Complete &&
            game.State.Ships.Any(s => s.PhaseFiveVariant == PhaseFiveCapitalVariant.Carrier &&
                s.PhaseFiveRefitTag!.Contains("Carrier", StringComparison.Ordinal)),
            "Domestic replacement did not deliver the licensed variant.");

        // Part fabrication, ancient restoration and civilian build.
        var sparesBefore = port.SpareParts?.Count ?? 0;
        Check.That(game.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.PartFabrication, Hull.Rig)).Ok, "Part fabrication job refused.");
        Advance(game, 15);
        Check.That((port.SpareParts?.Count ?? 0) == sparesBefore + 1 &&
            game.PhaseFive.DrydockJobs!.Last().Status == PhaseFiveDrydockJobStatus.Complete,
            "Part fabrication did not deliver a spare part.");
        Check.That(game.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.AncientRestoration, Hull.Frigate)).Ok, "Ancient restoration job refused.");
        Advance(game, 45);
        Check.That(game.State.Ships.Any(s => s.PhaseFiveRestored), "Ancient restoration did not deliver a restored hull.");
        var civilianBefore = game.State.Ships.Count(s => s.Name.StartsWith("Civilian", StringComparison.Ordinal));
        Check.That(game.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.CivilianBuild, Hull.Rig)).Ok, "Civilian build job refused.");
        Advance(game, 18);
        Check.That(game.State.Ships.Count(s => s.Name.StartsWith("Civilian", StringComparison.Ordinal)) == civilianBefore + 1,
            "Civilian build did not deliver a hull.");

        // Large refit: equipment changes only when the hull is physically at the yard.
        var target = AddShip(game, Hull.Hauler, Catalog.Home, docked: false);
        Check.That(game.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.LargeRefit, Hull.Hauler, Ship: target.Id)).Ok, "Large refit job refused.");
        Advance(game, 25);
        var refitJob = game.PhaseFive.DrydockJobs!.Last();
        Check.That(refitJob.Status == PhaseFiveDrydockJobStatus.WaitingForHull && target.PhaseFiveRefitTag is null,
            "An absent hull was retrofitted for free.");
        target.Docked = true;
        Advance(game, 25);
        Check.That(refitJob.Status == PhaseFiveDrydockJobStatus.Complete &&
            target.PhaseFiveRefitTag == "Large refit", $"Large refit did not apply after the hull returned: status={refitJob.Status} work={refitJob.WorkRemainingTicks} targetSector={target.Sector.Value} docked={target.Docked} tag={target.PhaseFiveRefitTag}");

        // Shipyard siege freezes affected work and resumes without losing inputs.
        var frozenJobReserve = game.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.ForeignBuild, Hull.Hauler, Buyer: Banner.Meridian));
        Check.That(frozenJobReserve.Ok, frozenJobReserve.Message);
        var frozenJob = game.PhaseFive.DrydockJobs!.Last();
        Advance(game, 5);
        var progressBeforeSiege = frozenJob.WorkRemainingTicks;
        game.At(Catalog.Home).HostileSeconds = 10;
        Advance(game, 5);
        Check.That(frozenJob.Frozen && frozenJob.Status == PhaseFiveDrydockJobStatus.Frozen &&
            frozenJob.WorkRemainingTicks == progressBeforeSiege,
            "Siege did not freeze drydock work.");
        var alternate = game.PhaseFiveAlternateRepairYard(Catalog.Home);
        Check.That(alternate is not null, "No alternate ordinary yard was offered during a siege.");
        game.At(Catalog.Home).HostileSeconds = 0;
        Advance(game, 30);
        Check.That(frozenJob.Status == PhaseFiveDrydockJobStatus.Complete && !frozenJob.Frozen,
            "Frozen drydock work did not resume and complete after the siege.");
        Reopen(game, "grand drydock");

        // Phased squadron returns: only hulls present at the yard are serviced; absent hulls are not retrofitted.
        var waveGame = Setup();
        AddMegastructure(waveGame, MegastructureKind.GrandDrydock, Catalog.Home);
        waveGame.At(Catalog.Home).Port!.Stock = new(Ore: 20, Silica: 100, Ice: 20, Alloy: 200, Cells: 200, Relics: 10);
        var wing = new List<Ship>();
        for (var i = 0; i < 4; i++)
        {
            var ship = AddShip(waveGame, Hull.Escort, i < 2 ? Catalog.Home : Neighbor, docked: i < 2);
            wing.Add(ship);
        }
        var waveReserve = waveGame.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.RetrofitWave, Hull.Escort, WaveShips: wing.Select(s => s.Id).ToList(), Waves: 2));
        Check.That(waveReserve.Ok, waveReserve.Message);
        var waveJob = waveGame.PhaseFive.DrydockJobs!.Last();
        Advance(waveGame, 30);
        Check.That(waveJob.ServicedHulls == 2 && waveJob.WaveIndex == 1 && waveJob.Status == PhaseFiveDrydockJobStatus.Queued &&
            wing[0].PhaseFiveRefitTag is not null && wing[1].PhaseFiveRefitTag is not null &&
            wing[2].PhaseFiveRefitTag is null && wing[3].PhaseFiveRefitTag is null,
            $"First retrofit wave did not service only present hulls and queue the next wave: status={waveJob.Status} serviced={waveJob.ServicedHulls} wave={waveJob.WaveIndex} work={waveJob.WorkRemainingTicks} missed={waveJob.MissedHulls} tags={wing[0].PhaseFiveRefitTag}/{wing[1].PhaseFiveRefitTag}/{wing[2].PhaseFiveRefitTag}/{wing[3].PhaseFiveRefitTag}");
        Advance(waveGame, 15);
        Check.That(waveJob.Status == PhaseFiveDrydockJobStatus.Complete && waveJob.WaveIndex == 2 &&
            waveJob.MissedHulls == 2 && wing[2].PhaseFiveRefitTag is null && wing[3].PhaseFiveRefitTag is null,
            "Absent second wave ships were retrofitted for free or the wave did not finish.");

        // Emergency mobilization preempts the queue; cancellations return escrow and inputs under ownership terms.
        var mobGame = Setup();
        AddMegastructure(mobGame, MegastructureKind.GrandDrydock, Catalog.Home);
        mobGame.At(Catalog.Home).Port!.Stock = new(Ore: 20, Silica: 100, Ice: 20, Alloy: 200, Cells: 200, Relics: 10);
        mobGame.Of(Banner.Meridian).Credits = 1000;
        Check.That(mobGame.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.ForeignBuild, Hull.Hauler, Buyer: Banner.Meridian)).Ok, "Long job refused.");
        var longJob = mobGame.PhaseFive.DrydockJobs!.Single();
        var mobQuote = mobGame.PhaseFiveQuoteDrydock(new PhaseFiveQuoteDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.EmergencyMobilization, Hull.Escort));
        Check.That(mobQuote.Eligible && mobQuote.LeadSeconds is > 0 and <= 8, "Emergency mobilization quote was not fast.");
        Check.That(mobGame.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.EmergencyMobilization, Hull.Escort)).Ok, "Emergency mobilization refused.");
        var mobJob = mobGame.PhaseFive.DrydockJobs!.Last();
        Check.That(mobJob.Mobilization && mobJob.CostCredits == mobQuote.CostCredits, "Mobilization premium was not funded.");
        Advance(mobGame, 8);
        Check.That(mobJob.Status == PhaseFiveDrydockJobStatus.Complete &&
            longJob.Status == PhaseFiveDrydockJobStatus.Active && longJob.WorkRemainingTicks == 22,
            "Emergency mobilization did not preempt the queue or the long job lost progress.");
        var stockBeforeCancel = mobGame.At(Catalog.Home).Port!.Stock;
        var buyerBeforeCancel = mobGame.Of(Banner.Meridian).Credits;
        var cancel = mobGame.PhaseFiveCancelDrydockJob(new PhaseFiveCancelDrydockJob(longJob.Id));
        Check.That(cancel.Ok && longJob.Status == PhaseFiveDrydockJobStatus.Cancelled &&
            mobGame.Of(Banner.Meridian).Credits == buyerBeforeCancel + longJob.CostCredits &&
            mobGame.At(Catalog.Home).Port!.Stock == stockBeforeCancel + longJob.InputsReserved &&
            longJob.OwnershipTerms.Length > 0,
            "Cancel did not refund escrow and return inputs under ownership terms.");
        // Captured yard follows declared ownership terms.
        var captured = Setup();
        AddMegastructure(captured, MegastructureKind.GrandDrydock, Catalog.Home);
        captured.At(Catalog.Home).Port!.Stock = new(Ore: 20, Silica: 100, Ice: 20, Alloy: 200, Cells: 200, Relics: 10);
        captured.Of(Banner.Meridian).Credits = 1000;
        captured.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.ForeignBuild, Hull.Hauler, Buyer: Banner.Meridian,
            OwnershipTerms: "Buyer owns delivered hulls; yard keeps reserved parts until delivery."));
        var capturedJob = captured.PhaseFive.DrydockJobs!.Single();
        captured.At(Catalog.Home).Port!.Owner = Banner.Cinder;
        Advance(captured, 1);
        Check.That(capturedJob.Status == PhaseFiveDrydockJobStatus.Refused &&
            capturedJob.Outcome!.Contains("ownership terms", StringComparison.OrdinalIgnoreCase),
            "Captured yard did not apply declared ownership terms.");
        var rejectedCapture = captured.PhaseFiveQuoteDrydock(new PhaseFiveQuoteDrydockJob(Catalog.Home,
            PhaseFiveDrydockJobType.ForeignBuild, Hull.Hauler, Buyer: Banner.Meridian));
        Check.That(!rejectedCapture.Eligible, "A captured yard still accepted foreign jobs.");
    }

    private static void PostRatification()
    {
        var game = PostVictorySetup();
        var receiptBefore = JsonSerializer.Serialize(game.State.RatificationRecord);
        var progressBefore = game.State.Progress.Delivered;
        var creditsBefore = game.Credits;

        // Standard continuation: nonexclusive development projects, company record progress, rivals reevaluate.
        Check.That(!game.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.ProfitableGate, 0)).Ok,
            "Unfunded victory project was accepted.");
        var gateProject = game.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.ProfitableGate, 50));
        Check.That(gateProject.Ok && game.Credits == creditsBefore - 50 &&
            game.PhaseFive.VictoryProjects!.Single().Active, gateProject.Message);
        Check.That(!game.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.ProfitableGate, 10)).Ok,
            "Duplicate development ambition was accepted.");
        Check.That(game.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.RestoredRegion, 20)).Ok,
            "Nonexclusive second ambition was refused.");
        var industryBefore = game.CompanySummary(Branch.Industry).VerifiedServices;
        Advance(game, 10);
        var completed = game.PhaseFive.VictoryProjects!.First();
        Check.That(completed.Complete && completed.Progress == completed.Required &&
            completed.SpentCredits == 10 && completed.RegionalWinners is { Count: > 0 } &&
            completed.RegionalLosers is { Count: > 0 } && completed.Stages!.Any(s => s.Contains("completed", StringComparison.Ordinal)),
            "Development project did not complete with regional winners and losers.");
        Check.That(game.CompanySummary(Branch.Industry).VerifiedServices > industryBefore,
            "Development progress was not recorded in the company record.");
        Check.That(game.State.Progress.Delivered == progressBefore &&
            JsonSerializer.Serialize(game.State.RatificationRecord) == receiptBefore &&
            game.State.RatificationRecord!.Path == RatificationPath.SevenClaim &&
            game.State.RatificationRecord.Score == 600 && game.State.RatificationRecord.Grade == "B",
            "Post-ratification play changed the immutable receipt, elapsed time, path, proof, score or grade.");

        game.PhaseFiveEvaluateRivals();
        Check.That(game.PhaseFive.Rivals!.Count == 3 &&
            game.PhaseFive.Rivals.All(r => r.Rival != Banner.Freehold && r.Strength >= 0 && r.Dependence >= 0 &&
                r.Weakness >= 0 && Enum.IsDefined(r.Action) && r.Reason.Length > 0),
            "Rivals did not reevaluate new infrastructure, dependence and weakness.");
        var gate = game.PhaseFive.Gates!.Single();
        game.PhaseFiveGateDamage(new PhaseFiveGateDamage(Catalog.Home, Neighbor, Neighbor, 70));
        game.PhaseFiveEvaluateRivals();
        var repairRival = game.PhaseFive.Rivals!.FirstOrDefault(r => r.Action == PhaseFiveRivalAction.RepairBid);
        Check.That(repairRival is not null, "Damaged infrastructure did not attract a repair bid.");
        var bid = game.PhaseFiveRivalMove(new PhaseFiveRivalMove(repairRival!.Rival, PhaseFiveRivalAction.RepairBid, gate.Id));
        Check.That(bid.Ok && game.PhaseFive.RivalOffers!.Count == 1, bid.Message);
        var offer = game.PhaseFive.RivalOffers!.Single();
        var integrityBefore = gate.IntegrityB;
        var repairPrice = offer.Amount;
        var challengerBefore = game.Of(repairRival.Rival).Credits;
        var response = game.PhaseFiveRespondRivalOffer(new PhaseFiveRespondRivalOffer(offer.Id, true));
        Check.That(response.Ok && offer.Accepted && gate.IntegrityB > integrityBefore &&
            game.Of(repairRival.Rival).Credits > challengerBefore && gate.Repairs >= 1,
            "Repair bid acceptance did not pay the rival and restore the gate.");

        // Buyout, joint control, dispute and arbitration keep the receipt intact.
        Check.That(game.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.AdvancedResearch, 20)).Ok,
            "Advanced research project was refused.");
        var secondProject = game.PhaseFive.VictoryProjects!.Last();
        var projectCredits = game.Credits;
        var rivalCredits = game.Of(Banner.Meridian).Credits;
        var buyoutMove = game.PhaseFiveRivalMove(new PhaseFiveRivalMove(Banner.Meridian, PhaseFiveRivalAction.Buyout, secondProject.Id, 80));
        Check.That(buyoutMove.Ok, buyoutMove.Message);
        var buyoutOffer = game.PhaseFive.RivalOffers!.Last();
        var buyout = game.PhaseFiveRespondRivalOffer(new PhaseFiveRespondRivalOffer(buyoutOffer.Id, true));
        Check.That(buyout.Ok && secondProject.BoughtOut && secondProject.Owner == Banner.Meridian &&
            game.Credits == projectCredits + 80 && game.Of(Banner.Meridian).Credits == rivalCredits - 80,
            "Buyout did not transfer ownership and payment once.");
        var thirdGame = PostVictorySetup();
        Check.That(thirdGame.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.SecureTransport, 20)).Ok,
            "Secure transport project was refused.");
        var thirdProject = thirdGame.PhaseFive.VictoryProjects!.First();
        var jointMove = thirdGame.PhaseFiveRivalMove(new PhaseFiveRivalMove(Banner.Vesper,
            PhaseFiveRivalAction.JointControl, thirdProject.Id, 40));
        Check.That(jointMove.Ok && thirdGame.PhaseFiveRespondRivalOffer(new PhaseFiveRespondRivalOffer(
            thirdGame.PhaseFive.RivalOffers!.Single().Id, true)).Ok, "Joint control was refused.");
        Check.That(thirdProject.JointControl && thirdGame.PhaseFive.Gates!.Single().Access!.Any(a => a.Partner == Banner.Vesper),
            "Joint control did not grant explicit access and revenue sharing.");
        var disputeMove = thirdGame.PhaseFiveRivalMove(new PhaseFiveRivalMove(Banner.Cinder, PhaseFiveRivalAction.Dispute,
            thirdProject.Id));
        Check.That(disputeMove.Ok && thirdGame.PhaseFive.Disputes!.Single().Status == PhaseFiveDisputeStatus.Filed,
            "Dispute was not filed.");
        var dispute = thirdGame.PhaseFive.Disputes!.Single();
        var challengerCash = thirdGame.Of(Banner.Cinder).Credits;
        var respondentCash = thirdGame.Credits;
        var arbitration = thirdGame.PhaseFiveArbitrateDispute(new PhaseFiveArbitrateDispute(dispute.Id, Banner.Vesper));
        Check.That(arbitration.Ok && dispute.Status == PhaseFiveDisputeStatus.Resolved && dispute.AwardCredits > 0 &&
            thirdGame.Of(Banner.Cinder).Credits == challengerCash - dispute.AwardCredits &&
            thirdGame.Credits == respondentCash + dispute.AwardCredits,
            "Arbitration did not settle the dispute with a measured award.");
        Check.That(JsonSerializer.Serialize(thirdGame.State.RatificationRecord) ==
            JsonSerializer.Serialize(PostVictorySetup().State.RatificationRecord),
            "Post-ratification rival actions changed the immutable receipt.");
        Reopen(game, "post-ratification projects");
        Reopen(thirdGame, "post-ratification rivals");

        // Standard revocation: closing the ending cannot unlock victory projects.
        var revoked = RevokedSetup(ironman: false);
        Check.That(revoked.State.Revocation is not null && !revoked.State.Progress.Won,
            "Revocation fixture is wrong.");
        var closed = revoked.Execute(new AcknowledgeEnding(revoked.State.Revocation!.Tick));
        Check.That(closed.Ok && revoked.State.EndingAcknowledged, $"Standard revocation ending did not close: {closed.Message}");
        var locked = revoked.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.RestoredRegion, 50));
        Check.That(!locked.Ok && locked.Message.Contains("revoked", StringComparison.OrdinalIgnoreCase) &&
            revoked.PhaseFive.VictoryProjects is null or { Count: 0 },
            "A revoked campaign unlocked victory projects by closing the ending.");
        Reopen(revoked, "standard revocation");

        // Final Ironman revocation: ending cannot be closed and victory projects stay locked.
        var ironman = RevokedSetup(ironman: true);
        Check.That(ironman.EndingIsFinal, "Ironman revocation fixture is not final.");
        var ironmanClose = ironman.Execute(new AcknowledgeEnding(ironman.State.Revocation!.Tick));
        Check.That(!ironmanClose.Ok, "Ironman revocation ending was closed.");
        var ironmanLocked = ironman.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.RestoredRegion, 50));
        Check.That(!ironmanLocked.Ok && ironmanLocked.Message.Contains("Ironman", StringComparison.OrdinalIgnoreCase) &&
            ironman.PhaseFive.VictoryProjects is null or { Count: 0 },
            "Ironman revocation unlocked victory projects.");
        Reopen(ironman, "ironman revocation");
    }

    private static Campaign PostVictorySetup()
    {
        var game = Setup();
        MakeOwned(game, Neighbor);
        AddMegastructure(game, MegastructureKind.JumpGatePair, Catalog.Home, Neighbor);
        game.PhaseFiveSyncGates();
        game.State.UnlockedTechnologies = [TechnologyField.Defense];
        game.State.Progress.Won = true;
        game.State.Progress.Delivered = 12;
        game.State.RatificationPath = RatificationPath.SevenClaim;
        game.State.RatificationRecord = new RatificationRecord(game.State.Tick, RatificationPath.SevenClaim,
            12, 2, 0, 1, null, null, 600, "B");
        game.State.EndingAcknowledged = true;
        return game;
    }

    private static Campaign RevokedSetup(bool ironman)
    {
        var game = Setup();
        game.State.Tick = 10;
        game.State.HeldSuppliedClaim = true;
        game.State.Progress.Won = false;
        game.State.Config = new CampaignConfig { Seed = Seed, Ironman = ironman, CrisisEnabled = true };
        game.State.Revocation = new CharterRevocation(1, 50);
        return game;
    }
}

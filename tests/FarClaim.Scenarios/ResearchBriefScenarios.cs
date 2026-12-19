using FarClaim.Core;

namespace FarClaim.Scenarios;

// Scenarios that exercise the research implementation briefs: whole-world
// economic accounting, narrow-lane departure slots, temporary fleet orders,
// unified freight planning, the production overlay and freight-flow history.
internal static class ResearchBriefScenarios
{
    public static void Run()
    {
        LedgerAuditConservesCredits();
        ProductionOverlaySummarisesStations();
        FreightFlowHistoryCountsOnlyDeliveredCargo();
        FreightPlanComparesSpotAndEscrow();
        TemporaryDeliveryRestoresStandingOrder();
        LaneSlotsCapNarrowLaneDepartures();
        ClaimSupplyGraceRetainsAndThenLosesClaim();
        RaiderFleetsSpawnTravelRaidAndFight();
        ExtendedChartMatrixAndEconomySoak();
        RemoteFirepowerHonoursHeatOverheatAndWear();
        SalvageDutyPlansFromAtlasPreview();
    }

    private static void SalvageDutyPlansFromAtlasPreview()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 4000;
        game.Local.Port!.Stock = new(Alloy: 40, Cells: 30);
        var wreck = new SectorId(5);
        game.State.Progress.VisitedMask |= 1 << wreck.Value;
        game.At(wreck).Flotsam.Add(new Flotsam
        {
            Material = Material.Alloy, Units = 6, Position = new(40, 0), TicksLeft = 600
        });
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        var order = new Order(Duty.Salvage, wreck, Catalog.Home);
        var preview = game.PreviewOrder(hauler.Id, order);
        Check.That(preview.Condition == RouteCondition.Ready && preview.Approach.Length > 0 &&
            preview.Transfer.Length > 0 && preview.AchievableTons == 6,
            $"Salvage preview failed: condition={preview.Condition}, approach={preview.Approach.Length}, " +
            $"transfer={preview.Transfer.Length}, achievable={preview.AchievableTons}.");
        Check.Give(game, new Assign(hauler.Id, order));
        Check.That(hauler.Order.Duty == Duty.Salvage, "The salvage order was not assigned to the crew hull.");
    }

    private static void RemoteFirepowerHonoursHeatOverheatAndWear()
    {
        var ship = new Ship
        {
            Id = new(1), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Gun check",
            Fit = Catalog.DefaultFit(Hull.Escort), Heat = 0f
        };
        var cool = Campaign.Firepower(ship);
        Check.That(cool > 0f, "The escort fixture has no abstract gun power.");
        ship.Heat = 100f;
        var hot = Campaign.Firepower(ship);
        Check.That(hot < cool, $"Remote firepower ignored high heat ({cool} → {hot}).");
        ship.Heat = 0f;
        ship.OverheatMask = (byte)(1 << (int)Slot.Gun);
        var overheated = Campaign.Firepower(ship);
        Check.That(overheated > cool * 1.4f, $"Remote firepower ignored active gun overheat ({cool} → {overheated}).");
        ship.OverheatMask = 0;
        ship.ModuleWear = new float[8];
        ship.ModuleWear[(int)Slot.Gun] = 100f;
        Check.That(Campaign.Firepower(ship) == 0f, "A burned-out gun still dealt remote firepower.");
    }

    private static void ExtendedChartMatrixAndEconomySoak()
    {
        foreach (var seed in new[] { 41702, 41703, 41704 })
        foreach (var size in new[] { 9, 12 })
        foreach (var rivals in new[] { 0, 3 })
        foreach (var security in new[] { 0, 1, 2 })
        foreach (var peaceful in new[] { false, true })
        {
            var config = Campaign.GenerateChart(seed, size, 1);
            config.RivalCount = rivals;
            config.SecurityRadius = security;
            config.PeacefulSandbox = peaceful;
            config.CrisisEnabled = !peaceful;
            config.Ironman = seed % 2 == 0;
            var chart = Campaign.NewConfigured(config);
            Check.That(chart.State.Sectors.Count(sector => chart.Charted(sector.Id)) == size,
                "Chart selection did not keep the requested sector count.");
            Check.That(chart.State.Ships.Any(ship => ship.Banner == Banner.Freehold) &&
                !chart.State.Ships.Any(ship => ship.Banner != Banner.Freehold && (int)ship.Banner > rivals),
                "Extended chart matrix kept inactive rival fleets.");
            var audit = chart.AuditEconomy();
            Check.That(audit.CreditsConserved && audit.LedgerValid,
                $"Extended chart {seed}/{size}/r{rivals}/s{security} failed its opening economy audit.");
        }

        foreach (var seed in new[] { 41702, 41703, 41704 })
        {
            var game = Campaign.NewConfigured(Campaign.GenerateChart(seed, 12, 0));
            Check.Park(game, Catalog.Home);
            for (var step = 0; step < 4; step++)
            {
                Check.Tick(game, 30 * Campaign.TicksPerSecond);
                var audit = game.AuditEconomy();
                Check.That(audit.CreditsConserved && audit.LedgerValid,
                    $"Economy soak seed {seed} drifted at {step * 30}s: {audit.Failure}");
            }
        }
    }

    private static void ClaimSupplyGraceRetainsAndThenLosesClaim()
    {
        var game = Campaign.New(41702);
        var sector = game.At(new SectorId(5));
        sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Stock = default };
        sector.Controller = Banner.Freehold;
        sector.ControlSeconds = Campaign.MaximumClaimStrength;
        sector.HostileSeconds = 0;
        Check.Tick(game, 30 * Campaign.TicksPerSecond);
        Check.That(sector.Controller == Banner.Freehold && sector.Jurisdiction.SupplyGraceSeconds > 0,
            "A starved relay did not retain its claim inside the supply grace window.");
        Check.Tick(game, 120 * Campaign.TicksPerSecond);
        Check.That(sector.Controller is null, "A starved relay kept its claim after the grace window and decay.");
    }

    private static void RaiderFleetsSpawnTravelRaidAndFight()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.State.Progress.Charters = 3;
        Check.Tick(game, 182 * Campaign.TicksPerSecond);
        Check.That(game.RaiderFleets.Count > 0, "A raider flotilla did not spawn after the corridor opened.");
        var fleet = game.RaiderFleets[0];
        var sectorId = new SectorId(5);
        fleet.Sector = fleet.Next = sectorId;
        fleet.TransitSeconds = 0;
        fleet.NextRaidTick = 0;
        fleet.NextMoveTick = game.State.Tick + 60 * Campaign.TicksPerSecond;
        game.State.Ships.RemoveAll(ship => ship.Banner == Banner.Freehold && ship.Id != game.State.Flagship && ship.Sector == sectorId);
        game.At(sectorId).Port = null;
        game.At(sectorId).Controller = null;

        var hauler = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Hauler, Name = "Raider Test Hauler",
            Sector = sectorId, Next = sectorId, Fit = Catalog.DefaultFit(Hull.Hauler), Position = new(140, 0),
            HitPoints = 190, Crew = 2, Cargo = new(Cells: 8), Order = new(Duty.Haul, Catalog.Home, new SectorId(1), Material.Cells)
        };
        game.State.Ships.Add(hauler);
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(hauler.Cargo.Cells < 8 && fleet.Loot > 0,
            $"A raider flotilla at an unprotected sector did not loot a loaded hull (cells={hauler.Cargo.Cells}, loot={fleet.Loot}).");

        // An undocked flagship in the same sector destroys a weakened flotilla.
        game.Flagship.Sector = game.Flagship.Next = sectorId;
        game.Flagship.Position = new(260, 0);
        game.Flagship.Docked = false;
        fleet.Hull = 5;
        fleet.NextRaidTick = 0;
        var defeated = game.State.Progress.Defeated;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.RaiderFleets.Count == 0 && game.State.Progress.Defeated > defeated,
            "An undocked flagship did not destroy a weakened raider flotilla in its sector.");
    }

    private static void LedgerAuditConservesCredits()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var port = game.Local.Port!;
        port.MarketStock = new(Ore: 12);
        Check.Give(game, new Exchange(Material.Ore, 4));
        Check.Tick(game, 30 * Campaign.TicksPerSecond);
        var audit = game.AuditEconomy();
        Check.That(audit.CreditsConserved,
            $"Whole-world credits drifted after a spot purchase: {audit.Failure}");
        Check.That(audit.LedgerValid, "Economy ledger shape validation failed.");
        Check.That(audit.LedgerEntries > 0, "Economy ledger recorded no entries for the spot purchase.");

        var reopened = Campaign.Deserialize(game.Serialize());
        var reaudit = reopened.AuditEconomy();
        Check.That(reaudit.CreditsConserved && reaudit.ExpectedCredits == audit.ExpectedCredits &&
            reaudit.WorldCredits == audit.WorldCredits, "Economy audit drifted across save and reload.");

        // Every escrow holder a command can deduct into must be in the world total.
        var held = Campaign.New(41705);
        var baseline = held.WorldCredits();
        held.State.Opportunities = [new SupplyOpportunity { HeldCredits = 7 }];
        held.State.P2Obligations = [new P2ReliefObligation { HeldCredits = 11 }];
        held.State.P2Templates = [new P2EdgeOpportunity { HeldCredits = 13 }];
        held.State.P2Procurements = [new P2ProcurementOrder { HeldCredits = 17 }];
        held.State.P2RepeatTranches = [new P2RepeatTranche { HeldCredits = 19 }];
        held.State.ForeignCommissions = [new ForeignCommission { HeldCredits = 23 }];
        held.State.RivalSiteClaims = [new RivalSiteClaim { HeldCredits = 29 }];
        held.State.PhaseFive = new PhaseFiveState
        {
            DrydockJobs = [new PhaseFiveDrydockJob { EscrowCredits = 31 }],
            Reconstructions =
            [
                new PhaseFiveReconstructionSchedule { Contractor = Banner.Freehold, FundedCredits = 37 },
                new PhaseFiveReconstructionSchedule { Contractor = Banner.Meridian, FundedCredits = 500 }
            ],
            VictoryProjects = [new PhaseFiveVictoryProject { FundedCredits = 41 }]
        };
        Check.That(held.WorldCredits() - baseline == 7 + 11 + 13 + 17 + 19 + 23 + 29 + 31 + 37 + 41,
            $"WorldCredits omitted an escrow holder: delta {held.WorldCredits() - baseline}.");
    }

    private static void ProductionOverlaySummarisesStations()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var overlay = game.BuildProductionOverlay(Material.Ore);
        Check.That(overlay.Commodity == Material.Ore && overlay.WindowSeconds == Campaign.ProductionWindowSeconds,
            "Production overlay returned the wrong commodity or window.");
        Check.That(overlay.Sectors.Any(row => row.Sector == Catalog.Home), "Production overlay omitted the home station.");
        Check.That(overlay.TotalOnHand == overlay.Sectors.Sum(row => row.OnHand) &&
            overlay.TotalDeficit == overlay.Sectors.Sum(row => row.Deficit) &&
            overlay.TotalSurplus == overlay.Sectors.Sum(row => row.Surplus),
            "Production overlay totals did not match its sector rows.");
        Check.That(overlay.Downstream.Count > 0, "Production overlay listed no downstream dependencies.");
    }

    private static void FreightFlowHistoryCountsOnlyDeliveredCargo()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        Check.That(game.LaneDeliveredTons(Catalog.Home, new SectorId(1)) == 0,
            "Freight-flow history was not empty on a fresh campaign.");
        Check.That(game.FindLane(Catalog.Home, new SectorId(1), Banner.Freehold, false, out _, out var hops) && hops > 0,
            "Home to Wake Crossing needs a legal route for the freight-flow fixture.");
        game.RecordLaneFreight(Catalog.Home, new SectorId(1), 6, Banner.Freehold);
        Check.That(game.LaneDeliveredTons(Catalog.Home, new SectorId(1)) == 6,
            "Delivered tonnage was not recorded on the lane.");
        Check.That(Campaign.LaneFlowBand(6) == 2 && Campaign.LaneFlowWidth(24) > Campaign.LaneFlowWidth(2),
            "Freight-flow width bands are not monotonic.");
    }

    private static void FreightPlanComparesSpotAndEscrow()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var supplier = Catalog.Home;
        var receiver = new SectorId(1);
        game.State.Progress.VisitedMask |= 1 << receiver.Value;
        var supplierPort = game.At(supplier).Port!;
        supplierPort.MarketStock = new(Cells: 20);
        game.At(receiver).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Exchange, Funds = 1000 };
        game.At(receiver).Controller = Banner.Freehold;
        var offer = game.QuoteFreight(Banner.Freehold, supplier, receiver, Material.Cells);
        Check.That(offer is not null, "The freight fixture did not post a funded offer.");
        var plan = game.QuoteFreightPlan(game.Flagship.Id, supplier, receiver, Material.Cells);
        Check.That(plan.Origin == supplier && plan.Destination == receiver && plan.Material == Material.Cells,
            "Freight plan did not keep its origin, destination and ware.");
        Check.That(plan.Contract.Available && plan.Contract.Units == offer!.Value.Units &&
            plan.Contract.Payout == offer.Value.Payout && plan.Contract.Net == offer.Value.Payout - offer.Value.Purchase,
            "Freight plan contract row did not match the funded offer.");
        Check.That(plan.Spot.Available && plan.Spot.Net == plan.Spot.Proceeds - plan.Spot.PurchaseCost,
            "Freight plan spot row did not reconcile its purchase and proceeds.");
    }

    private static void TemporaryDeliveryRestoresStandingOrder()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 4000;
        game.Local.Port!.Stock = new(Alloy: 40, Cells: 30);
        game.At(new SectorId(1)).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Shipyard, Funds = 500 };
        game.At(new SectorId(1)).Controller = Banner.Freehold;
        game.State.Progress.VisitedMask |= 1 << 1;
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        var standing = new Order(Duty.Patrol, Catalog.Home, Catalog.Home);
        Check.Give(game, new Assign(hauler.Id, standing));
        var oneOff = new Order(Duty.Haul, Catalog.Home, new SectorId(1), Material.Alloy, SettleAtExchange: false,
            Autonomy: new(OrderMode.DeliverOnce, 2));
        Check.Give(game, new Assign(hauler.Id, oneOff, Temporary: true));
        Check.That(hauler.SuspendedOrder == standing,
            "A temporary one-off order did not suspend the standing order.");
        Check.Tick(game, 40 * Campaign.TicksPerSecond);
        Check.That(hauler.SuspendedOrder is null && hauler.Order == standing &&
            game.At(new SectorId(1)).Port!.Stock.Alloy >= 2,
            $"A one-off delivery did not resume the standing order once settled (order {hauler.Order.Duty}, suspended {hauler.SuspendedOrder?.Duty}, delivered {game.At(new SectorId(1)).Port!.Stock.Alloy}).");
    }

    private static void LaneSlotsCapNarrowLaneDepartures()
    {
        var game = Campaign.New(41702);
        var tickets = new List<(string Name, bool Ok)>();
        for (var i = 0; i < 4; i++)
        {
            var ship = new Ship { Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Hauler, Name = $"Queue {i}" };
            tickets.Add((ship.Name, game.TryReserveLaneSlotForTest(ship, new SectorId(5), new SectorId(10), 0)));
        }
        Check.That(tickets.Count(ticket => ticket.Ok) == Campaign.NarrowLaneSlots,
            "A narrow lane did not cap departures at two per interval.");
        Check.That(tickets.Skip(Campaign.NarrowLaneSlots).All(ticket => !ticket.Ok),
            "Ships beyond the narrow-lane cap were granted departure slots.");
    }
}

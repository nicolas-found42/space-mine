using System.Linq;
using System.Numerics;
using FarClaim.Core;
using FarClaim.Scenarios;

internal static class PhaseFourCompletionScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private static readonly SectorId Neighbor = Catalog.Neighbors(Catalog.Home)[0];

    public static void PhaseFourCompletion()
    {
        LaborDemandAndTransport();
        BoundedDependence();
        TreatyClauses();
        JointInfrastructureAndCommissions();
        IndustrialIncidents();
        CompanyIdentityAndObligations();
    }

    private static Campaign Fresh(out Port home)
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 4000;
        game.State.Progress.VisitedMask |= 1 << Neighbor.Value;
        home = game.Local.Port!;
        home.Facilities |= Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard | Facilities.Refinery;
        home.Level = 3;
        home.Integrity = home.MaximumIntegrity;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 120, Alloy: 120, Ore: 30, Ice: 30);
        home.MarketStock = new(Ore: 12, Ice: 12, Cells: 12, Alloy: 8, Silica: 4, Relics: 2);
        home.Funds = 600;
        home.Processing.IndustrialWear = 0.1f;
        home.Processing.ThermalLoad = 0.2f;
        home.Processing.ThermalThrottled = false;
        Check.Tick(game, 6 * Second);
        game.StepPhaseFourSystems();
        return game;
    }

    private static void StepBy(Campaign game, long seconds)
    {
        game.State.Tick += seconds * Second;
        game.StepPhaseFourSystems();
    }

    private static void RoundTrip(Campaign game, string label)
    {
        Check.That(Campaign.ValidPhaseFourSystems(game.State), $"{label}: canary validation failed before save.");
        var copy = Campaign.Deserialize(game.Serialize());
        Check.That(Campaign.ValidPhaseFourSystems(copy.State) && copy.Digest() == game.Digest(),
            $"{label}: phase four state did not survive save and restore.");
    }

    private static void LaborDemandAndTransport()
    {
        var game = Fresh(out var home);
        var summary = game.PhaseFourLaborOf(Catalog.Home);
        Check.That(summary.Jobs > 0 && summary.Employed == 0 && summary.Unfilled == summary.Jobs &&
            summary.Housing > summary.Population && summary.ThroughputPercent is > 40 and < 100,
            $"Labor did not start from real unfilled jobs: {summary}.");
        var previous = summary.ThroughputPercent;
        for (var i = 0; i < 2; i++)
        {
            StepBy(game, 2);
            var next = game.PhaseFourSettlementThroughput(Catalog.Home);
            Check.That(next <= previous && previous - next <= Campaign.PhaseFourThroughputDeclinePerStep && next >= 40,
                $"Unfilled jobs did not reduce throughput gradually ({previous} -> {next}).");
            previous = next;
        }
        foreach (var occupation in Enum.GetValues<PhaseFourOccupation>())
            while (game.PhaseFourEmployWorker(Catalog.Home, occupation, 10).Ok) { }
        var filled = game.PhaseFourLaborOf(Catalog.Home);
        Check.That(filled.Employed == filled.Jobs && filled.Unfilled == 0 && filled.Employed > 20,
            $"Employment by occupation did not fill the real jobs: {filled}.");
        for (var i = 0; i < 22; i++) StepBy(game, 2);
        Check.That(game.PhaseFourSettlementThroughput(Catalog.Home) == 100,
            "Filled settlement did not recover gradually to full throughput.");
        Check.That(game.PhaseFourStationHistory(Catalog.Home).Any(entry => entry.Kind == "employment"),
            "Station development history did not record employment.");

        Check.Give(game, new RecruitOfficer("Civic Chief", OfficerRole.StationChief, OfficerTrait.Quartermaster));
        var chief = game.State.Governance!.Officers.Last();
        Check.Give(game, new AssignOfficer(chief.Id, null, Catalog.Home));
        home.MarketStock = new(Ore: 10, Cells: 6, Ice: 6);
        var spendBefore = game.At(Catalog.Home).CivilianSpend;
        var fundsBefore = home.Funds;
        var order = game.PhaseFourCivilianOrder(Catalog.Home, Material.Ore, 3);
        Check.That(order.Ok, $"Civilian order failed: {order.Message}");
        var stored = game.PhaseFourDemandOrders(Catalog.Home).Last();
        Check.That(stored.Stage == PhaseFourDemandStage.Filled && stored.FilledUnits == 3 && stored.CostPaid > 0 &&
            home.MarketStock.Ore == 7 && game.At(Catalog.Home).CivilianSpend == spendBefore - stored.CostPaid &&
            home.Funds == fundsBefore + stored.CostPaid,
            "Civilian purchases were not settled as conserved, funded orders.");
        Check.That(game.MemoriesOf(chief).Any(memory => memory.Kind == "Civilian Supply"),
            "Station chief did not remember the civilian supply outcome.");
        var ask = game.Market(Catalog.Home, Material.Ore).Ask;
        game.At(Catalog.Home).CivilianSpend = ask * 2;
        home.MarketStock = home.MarketStock.Add(Material.Ore, 5);
        var partial = game.PhaseFourCivilianOrder(Catalog.Home, Material.Ore, 5);
        Check.That(partial.Ok, $"Partially funded civilian order failed: {partial.Message}");
        var partialOrder = game.PhaseFourDemandOrders(Catalog.Home).Last();
        Check.That(partialOrder.Units <= 2 && partialOrder.FilledUnits <= 2 && home.MarketStock.Ore >= 10,
            "Civilian purchasing power did not cap the order size.");
        game.At(Catalog.Home).CivilianSpend = 0;
        var stockBeforeRefusal = home.MarketStock.Ore;
        var refused = game.PhaseFourCivilianOrder(Catalog.Home, Material.Ore, 2);
        Check.That(!refused.Ok && refused.Message.Contains("cannot fund", StringComparison.Ordinal) &&
            home.MarketStock.Ore == stockBeforeRefusal,
            "Civilian orders went through without purchasing power.");
        Check.That(game.PhaseFourStationHistory(Catalog.Home).Any(entry => entry.Kind == "civilian-order"),
            "Civilian order missing from station history.");

        var shipGame = Fresh(out var shipHome);
        var neighbour = Neighbor;
        var destination = shipGame.At(neighbour);
        destination.Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Relay, Level = 1, Integrity = 120,
            SupplySeconds = 16, Stock = new(Cells: 4), Funds = 100
        };
        destination.Controller = Banner.Freehold;
        Check.Tick(shipGame, 6 * Second);
        shipGame.StepPhaseFourSystems();
        Check.Give(shipGame, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = shipGame.State.Ships[^1];
        Check.Give(shipGame, new Recruit(hauler.Id, hauler.RequiredCrew));
        var originPopulation = shipGame.Settlement(Catalog.Home).Population;
        var destinationPopulation = shipGame.Settlement(neighbour).Population;
        Check.That(destinationPopulation > 0 && destinationPopulation + 2 <= shipGame.PhaseFourHousingCapacity(neighbour),
            "Destination settlement did not initialize housing capacity.");
        var originFunds = shipHome.Funds;
        var treasuryBefore = shipGame.Credits;
        var offer = shipGame.PhaseFourOfferTransport(Catalog.Home, neighbour, 2, true, PhaseFourOccupation.Laborer, 10);
        Check.That(offer.Ok, $"Migration offer failed: {offer.Message}");
        var offerId = shipGame.State.PhaseFourTransportOffers![^1].Id;
        Check.That(shipGame.PhaseFourReserveTransport(offerId, hauler.Id).Ok, "Transport reservation failed.");
        Check.That(!shipGame.PhaseFourReserveTransport(offerId, hauler.Id).Ok,
            "A transport offer accepted a second reservation.");
        hauler.Sector = neighbour;
        hauler.Next = neighbour;
        hauler.TransitSeconds = 0;
        var fuelBefore = hauler.Fuel;
        var deliver = shipGame.PhaseFourDeliverTransport(offerId);
        Check.That(deliver.Ok, $"Migration delivery failed: {deliver.Message}");
        Check.That(shipGame.Settlement(Catalog.Home).Population == originPopulation - 2 &&
            shipGame.Settlement(neighbour).Population == destinationPopulation + 2 && hauler.Fuel == fuelBefore - 1 &&
            shipHome.Funds == originFunds - 10 && shipGame.Credits == treasuryBefore + 10,
            "Migration did not move real residents, reserve fare and fuel together.");
        Check.That(shipGame.PhaseFourStationHistory(Catalog.Home).Any(entry => entry.Kind == "transport-out") &&
            shipGame.PhaseFourStationHistory(neighbour).Any(entry => entry.Kind == "transport-in"),
            "Transport events missing from station development history.");
        Check.That(shipGame.PhaseFourEmployWorker(Catalog.Home, PhaseFourOccupation.Laborer, 2).Ok,
            "Could not employ origin commuters.");
        var homePopulation = shipGame.Settlement(Catalog.Home).Population;
        var destinationPopulationAfterMigration = shipGame.Settlement(neighbour).Population;
        var homePortFunds = shipHome.Funds;
        var homeTreasury = shipGame.Credits;
        var commute = shipGame.PhaseFourOfferTransport(Catalog.Home, neighbour, 1, false, PhaseFourOccupation.Laborer, 5);
        Check.That(commute.Ok, $"Commute offer failed: {commute.Message}");
        var commuteId = shipGame.State.PhaseFourTransportOffers![^1].Id;
        hauler.Sector = Catalog.Home;
        hauler.Next = Catalog.Home;
        hauler.TransitSeconds = 0;
        hauler.Fuel = Math.Max(hauler.Fuel, 2);
        Check.That(shipGame.PhaseFourReserveTransport(commuteId, hauler.Id).Ok, "Commute reservation failed.");
        hauler.Sector = neighbour;
        hauler.Next = neighbour;
        var commuteFuel = hauler.Fuel;
        Check.That(shipGame.PhaseFourDeliverTransport(commuteId).Ok, "Commute delivery failed.");
        Check.That(shipGame.Settlement(Catalog.Home).Population == homePopulation &&
            shipGame.Settlement(neighbour).Population == destinationPopulationAfterMigration &&
            shipGame.PhaseFourLaborOf(neighbour).Commuters == 1 &&
            shipGame.PhaseFourLaborOf(Catalog.Home).Employed == 1 &&
            shipHome.Funds == homePortFunds - 5 && shipGame.Credits == homeTreasury + 5 && hauler.Fuel == commuteFuel - 1,
            "Commute did not swap one local job for one external commuter with fare and fuel.");

        var emptySector = shipGame.State.Sectors.First(sector => sector.Port is null &&
            sector.Id != Catalog.Home && sector.Id != neighbour).Id;
        var empty = shipGame.At(emptySector);
        empty.Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Exchange, Level = 1, Integrity = 100,
            SupplySeconds = 16, Stock = new(Ore: 1)
        };
        empty.Controller = Banner.Freehold;
        shipGame.Settlement(emptySector).Population = 25;
        shipGame.Settlement(emptySector).Employed = 7;
        StepBy(shipGame, 2);
        var emptySummary = shipGame.PhaseFourLaborOf(emptySector);
        Check.That(emptySummary.Population == 0 && emptySummary.Jobs == 0 && emptySummary.Housing == 0 &&
            shipGame.Settlement(emptySector).Population == 0,
            "Uninhabited relay kept phantom residents or jobs.");
        Check.That(!shipGame.PhaseFourOfferTransport(Catalog.Home, emptySector, 1, true).Ok,
            "Transport was offered to an uninhabited relay.");
        RoundTrip(shipGame, "4A");
    }

    private static void BoundedDependence()
    {
        var game = Fresh(out _);
        var yard = game.State.Sectors[8];
        Check.That(yard.Port is { Owner: Banner.Meridian }, "Meridian yard missing from the seeded chart.");
        var yardPort = yard.Port!;
        yard.HostileSeconds = 0;
        yardPort.Build = null;
        yardPort.Integrity = yardPort.MaximumIntegrity;
        yardPort.SupplySeconds = 16;
        yardPort.Stock = new(Ore: 80, Silica: 60, Ice: 60, Alloy: 90, Cells: 80);
        game.Of(Banner.Meridian).Credits = 2500;
        var dependence = game.State.Dependence ??= [];
        var row = dependence.Find(d => d.Buyer == Banner.Meridian && d.Seller == Banner.Freehold && d.Material == Material.Cells);
        if (row is null)
        {
            row = new DependenceRecord { Buyer = Banner.Meridian, Seller = Banner.Freehold, Material = Material.Cells };
            dependence.Add(row);
        }
        row.Shipments = 6;
        row.Tons = 90;
        row.LastTick = game.State.Tick;
        StepBy(game, 10);
        var report = game.PhaseFourDependenceReport(Banner.Meridian, Material.Cells);
        Check.That(report.WindowTons == 90 && report.SharePercent == 100 && report.LeveragePercent >= 45,
            $"Rolling dependence did not bound the seeded import: {report}.");
        Check.That(report.Alternatives >= 1 && report.ReplacementSeconds > 0 &&
            report.MinLeveragePercent <= report.LeveragePercent && report.LeveragePercent <= report.MaxLeveragePercent,
            $"Observed dependence range missing: {report}.");
        var entry = game.State.PhaseFourDependence!.Find(e => e.Buyer == Banner.Meridian && e.Material == Material.Cells);
        Check.That(entry is not null && entry.Action == PhaseFourDependenceAction.Protect && entry.AppliedActions == 1 &&
            entry.Reason is not null && entry.Reason.Contains("Battery", StringComparison.OrdinalIgnoreCase) &&
            entry.ConfidencePercent > 0,
            $"Rival did not react with a feasible protective action: {entry?.Action} {entry?.Reason}");
        Check.That(yardPort.Has(Facility.Battery) && game.Of(Banner.Meridian).Credits < 2500,
            "Rival protect action did not build a real battery from its finances.");
        Check.That(game.State.PhaseFourDependenceReactions!.Any(r => r.Action == PhaseFourDependenceAction.Protect && r.Applied),
            "Rival dependence reaction was not recorded.");

        var firstActionTick = game.State.Tick;
        foreach (var sector in game.State.Sectors)
        {
            if (sector.Port is not { } port || port.Owner != Banner.Meridian) continue;
            if (!port.Has(Facility.Battery)) port.Facilities |= Facilities.Battery;
            port.MarketStock = port.MarketStock.Add(Material.Cells, -port.MarketStock.Cells);
            port.Stock = port.Stock.Add(Material.Cells, -port.Stock.Cells);
        }
        game.Of(Banner.Meridian).Credits = 0;
        game.State.Tick = firstActionTick + 20 * Second;
        game.StepPhaseFourSystems();
        Check.That(entry!.Action == PhaseFourDependenceAction.Protect &&
            entry.Reason!.Contains("deferred", StringComparison.OrdinalIgnoreCase),
            $"Reversal was not rate limited: {entry.Action} / {entry.Reason}.");
        game.State.Tick = firstActionTick + 40 * Second;
        game.StepPhaseFourSystems();
        Check.That(entry.Action == PhaseFourDependenceAction.Protect, "Deferred reversal changed the action early.");
        game.State.Tick = firstActionTick + 60 * Second;
        var standingBeforeBargain = game.StandingWith(Banner.Meridian);
        game.StepPhaseFourSystems();
        Check.That(entry.Action == PhaseFourDependenceAction.Bargain && entry.PreviousAction == PhaseFourDependenceAction.Protect &&
            entry.Reason is not null && entry.Reason.Contains("Bargained", StringComparison.Ordinal) &&
            game.StandingWith(Banner.Meridian) == standingBeforeBargain + 3,
            $"Reversal did not apply after cooldown with a visible reason: {entry.Action} / {entry.Reason}.");
        Check.That(entry.MinLeveragePercent < entry.MaxLeveragePercent, "Observed dependence range did not widen.");

        var relation = game.State.Diplomacy.First(pair =>
            (pair.A == Banner.Freehold && pair.B == Banner.Meridian) || (pair.A == Banner.Meridian && pair.B == Banner.Freehold));
        relation.Status = Relation.War;
        var reversalTick = game.State.Tick;
        game.State.Tick = reversalTick + 60 * Second;
        game.StepPhaseFourSystems();
        Check.That(entry.Action == PhaseFourDependenceAction.None && entry.Reason is not null &&
            entry.Reason.Contains("No feasible response", StringComparison.Ordinal) &&
            entry.Reason.Contains("short of", StringComparison.Ordinal),
            $"Infeasible rival response did not expose its blocker: {entry.Action} / {entry.Reason}.");
        Check.That(game.State.PhaseFourDependenceReactions!.Last() is { Applied: false },
            "Infeasible response was recorded as applied.");

        var freeholdRow = dependence.Find(d => d.Buyer == Banner.Freehold && d.Seller == Banner.Meridian && d.Material == Material.Ice);
        if (freeholdRow is null)
        {
            freeholdRow = new DependenceRecord { Buyer = Banner.Freehold, Seller = Banner.Meridian, Material = Material.Ice };
            dependence.Add(freeholdRow);
        }
        freeholdRow.Shipments = 4;
        freeholdRow.Tons = 40;
        freeholdRow.LastTick = game.State.Tick;
        game.State.Tick = entry.LastActionTick + 10 * Second;
        game.StepPhaseFourSystems();
        var buyerReport = game.PhaseFourDependenceReport(Banner.Freehold, Material.Ice);
        Check.That(buyerReport.WindowTons >= 40 && buyerReport.SharePercent == 100 && buyerReport.Buyer == Banner.Freehold &&
            buyerReport.MinLeveragePercent <= buyerReport.MaxLeveragePercent && buyerReport.Action != PhaseFourDependenceAction.None,
            $"Freehold dependence query did not report bounded exposure: {buyerReport}.");
        RoundTrip(game, "4B");
    }

    private static void TreatyClauses()
    {
        var game = Fresh(out var home);
        var foreign = game.At(Neighbor);
        foreign.Port = new Port
        {
            Owner = Banner.Meridian, Facilities = Facilities.Depot | Facilities.Relay | Facilities.Exchange,
            Integrity = 170, Level = 1, SupplySeconds = 6, Funds = 500
        };
        foreign.Controller = Banner.Meridian;
        var relation = game.State.Diplomacy.First(pair =>
            (pair.A == Banner.Freehold && pair.B == Banner.Meridian) || (pair.A == Banner.Meridian && pair.B == Banner.Freehold));
        relation.Status = Relation.Neutral;
        relation.Standing = 10;

        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        void Deliver(Material material, int units)
        {
            hauler.Sector = Catalog.Home;
            hauler.Next = Neighbor;
            hauler.TransitSeconds = 1;
            hauler.Fuel = 12;
            hauler.Cargo = material == Material.Cells ? new(Cells: units) : new(Ore: units);
            game.State.LatestFreightId++;
            hauler.Freight = new(new FreightId(game.State.LatestFreightId),
                new FreightTerms(Catalog.Home, Neighbor, Banner.Freehold, Banner.Meridian, material, units, 12, 24, 43),
                (game.State.Tick / Second + 180) * Second, FreightPhase.Loaded);
            Check.Tick(game, Second);
        }
        Deliver(Material.Cells, 5);

        var invalid = game.PhaseFourPreviewTreaty(new PhaseFourTreatyProposal(Banner.Freehold, TreatyKind.TradeQuota, Material.Cells, 2, 10));
        Check.That(!invalid.Compatible && invalid.Blocker is not null, "Freehold counterparty proposal was accepted.");
        var witnessConflict = game.PhaseFourPreviewTreaty(new PhaseFourTreatyProposal(Banner.Meridian, TreatyKind.Embargo,
            Material.Cells, 0, 10, Witness: Banner.Meridian));
        Check.That(!witnessConflict.Compatible && witnessConflict.Blocker!.Contains("witness", StringComparison.OrdinalIgnoreCase),
            "Signatory witness was not rejected by preview.");

        var creditsBefore = game.Credits;
        var meridianBefore = game.Of(Banner.Meridian).Credits;
        var proposal = new PhaseFourTreatyProposal(Banner.Meridian, TreatyKind.TradeQuota, Material.Cells, 4, 60, 120,
            Banner.Vesper, 30, 50, 25, true, 40);
        var preview = game.PhaseFourPreviewTreaty(proposal);
        Check.That(preview.Compatible && preview.Fee == 60 && preview.DurationSeconds == 120,
            $"Comprehensive treaty preview refused: {preview.Blocker}");
        var signed = game.PhaseFourSignTreaty(proposal);
        Check.That(signed.Ok, signed.Message);
        var quota = game.State.PhaseFourTreaties![^1];
        Check.That(quota.Status == PhaseFourTreatyStatus.Active && quota.Delivered == 0 && quota.Witness == Banner.Vesper &&
            quota.CureSeconds == 30 && quota.PenaltyCredits == 50 && quota.ExitPenalty == 25 && quota.Funding == 40,
            "Treaty clauses were not stored on the record.");
        Check.That(game.Credits == creditsBefore - 100 && game.Of(Banner.Meridian).Credits == meridianBefore + 40,
            "Treaty fee or funding did not move real credits.");
        StepBy(game, 1);
        Check.That(quota.Delivered == 0, "Historic delivery satisfied the live quota requirement.");
        Deliver(Material.Cells, 5);
        StepBy(game, 1);
        Check.That(quota.Delivered == 4, $"Quota was not honored by new deliveries: {quota.Delivered}/{quota.Quota}.");

        var creditsBeforeReject = game.Credits;
        var duplicate = new PhaseFourTreatyProposal(Banner.Meridian, TreatyKind.TradeQuota, Material.Cells, 3, 20);
        var duplicatePreview = game.PhaseFourPreviewTreaty(duplicate);
        Check.That(!duplicatePreview.Compatible && duplicatePreview.Blocker!.Contains("matching", StringComparison.Ordinal),
            $"Duplicate proposal preview was not blocked: {duplicatePreview.Blocker}");
        Check.That(!game.PhaseFourSignTreaty(duplicate).Ok && game.Credits == creditsBeforeReject,
            "Incompatible treaty proposal charged the treasury.");
        var embargoConflict = game.PhaseFourPreviewTreaty(new PhaseFourTreatyProposal(Banner.Meridian, TreatyKind.Embargo, Material.Cells, 0, 20));
        Check.That(!embargoConflict.Compatible && embargoConflict.Conflicts.Contains("embargo", StringComparison.OrdinalIgnoreCase),
            "Embargo against an active trade pact was not previewed as incompatible.");
        game.State.Tick = Math.Max(game.State.Tick, quota.EndTick);
        game.StepPhaseFourSystems();
        Check.That(quota.Status == PhaseFourTreatyStatus.Expired && quota.Reason is not null &&
            quota.Reason.Contains("honored", StringComparison.Ordinal),
            $"Fulfilled treaty did not expire cleanly: {quota.Status} / {quota.Reason}.");

        Check.That(game.PhaseFourSignTreaty(new PhaseFourTreatyProposal(Banner.Meridian, TreatyKind.TradeQuota, Material.Ice, 5, 10,
            10, Banner.Vesper, 20, 30, 15, true, 0)).Ok, "Breach test treaty was refused.");
        var breached = game.State.PhaseFourTreaties![^1];
        game.State.Tick = breached.EndTick;
        game.StepPhaseFourSystems();
        Check.That(breached.Status == PhaseFourTreatyStatus.Breached && breached.CureUntilTick > game.State.Tick &&
            breached.Reason is not null && breached.Reason.Contains("Quota short", StringComparison.Ordinal),
            $"Short quota did not breach with a cure period: {breached.Status} / {breached.Reason}.");
        var creditsBeforeCure = game.Credits;
        game.Of(Banner.Freehold).Credits = 5;
        Check.That(!game.PhaseFourCureTreaty(breached.Id).Ok, "Cure succeeded without treasury funds.");
        game.Of(Banner.Freehold).Credits = creditsBeforeCure;
        var cured = game.PhaseFourCureTreaty(breached.Id);
        Check.That(cured.Ok && breached.Status == PhaseFourTreatyStatus.Active && breached.CureUsed &&
            breached.EndTick >= game.State.Tick + breached.CureSeconds * Second,
            $"Cure did not restore the treaty and extend its term: {cured.Message}");
        var creditsBeforeFail = game.Credits;
        var meridianBeforeFail = game.Of(Banner.Meridian).Credits;
        game.State.Tick = breached.EndTick + Second;
        game.StepPhaseFourSystems();
        Check.That(breached.Status == PhaseFourTreatyStatus.Failed && game.Credits == creditsBeforeFail - 30 &&
            game.Of(Banner.Meridian).Credits == meridianBeforeFail + 30 && breached.SurvivingCommitment is not null,
            $"Failed cure did not pay penalty and record surviving commitments: {breached.Status} / {breached.Reason}.");

        Check.That(game.PhaseFourSignTreaty(new PhaseFourTreatyProposal(Banner.Meridian, TreatyKind.TradeQuota, Material.Ore, 4, 10,
            10, Banner.Vesper, 30, 60, 10, true, 0)).Ok, "Mediation test treaty was refused.");
        var mediated = game.State.PhaseFourTreaties![^1];
        game.State.Tick = mediated.EndTick;
        game.StepPhaseFourSystems();
        Check.That(mediated.Status == PhaseFourTreatyStatus.Breached, "Mediation test treaty did not breach.");
        Check.That(game.PhaseFourMediationQuoteFor(mediated.Id, Banner.Meridian).Blocker is not null,
            "A signatory was allowed to mediate.");
        var mediation = game.PhaseFourMediationQuoteFor(mediated.Id, Banner.Vesper);
        Check.That(mediation.Credible && mediation.Blocker is null && mediation.Fee > 0,
            $"Credible mediator was refused: {mediation.Blocker}");
        var creditsBeforeMediation = game.Credits;
        var vesperBefore = game.Of(Banner.Vesper).Credits;
        var mediationResult = game.PhaseFourMediateTreaty(mediated.Id, Banner.Vesper);
        Check.That(mediationResult.Ok && mediated.Status == PhaseFourTreatyStatus.Active &&
            mediated.Mediator == Banner.Vesper && mediated.PenaltyCredits == 30 &&
            mediated.EndTick > game.State.Tick && game.Credits == creditsBeforeMediation - mediation.Fee &&
            game.Of(Banner.Vesper).Credits == vesperBefore + mediation.Fee,
            $"Mediation did not cure the breach with credible terms: {mediationResult.Message}");
        Check.That(game.PhaseFourMediationQuoteFor(mediated.Id, Banner.Vesper).Blocker is not null ||
            mediated.Delivered < mediated.Quota, "Mediation quote ignored closed tension.");

        Check.That(game.PhaseFourSignTreaty(new PhaseFourTreatyProposal(Banner.Meridian, TreatyKind.Access, null, 0, 10, 60,
            Banner.Vesper, 20, 0, 30, false, 0, true)).Ok, "Access treaty was refused.");
        var access = game.State.PhaseFourTreaties![^1];
        Check.That(!game.PhaseFourAccessAllowed(Banner.Vesper, Catalog.Home, out var deniedReason) &&
            deniedReason.Contains("Exclusive", StringComparison.Ordinal) &&
            game.PhaseFourAccessAllowed(Banner.Meridian, Catalog.Home),
            $"Exclusive access treaty did not gate the port: {deniedReason}");
        var exitQuote = game.PhaseFourExitTreatyQuote(access.Id);
        Check.That(exitQuote.Blocker is null && exitQuote.Cost >= 30, $"Access exit quote failed: {exitQuote.Blocker}");
        game.Of(Banner.Freehold).Credits = 0;
        Check.That(!game.PhaseFourExitTreaty(access.Id).Ok, "Treaty exit succeeded without exit funds.");
        game.Of(Banner.Freehold).Credits = 4000;
        Check.That(game.PhaseFourExitTreaty(access.Id).Ok && access.Status == PhaseFourTreatyStatus.Exited &&
            access.SurvivingCommitment is not null, "Treaty exit did not close with a surviving commitment.");
        Check.That(game.PhaseFourAccessAllowed(Banner.Vesper, Catalog.Home),
            "Exclusive access stayed closed after the treaty exited.");

        Check.That(game.PhaseFourSignTreaty(new PhaseFourTreatyProposal(Banner.Meridian, TreatyKind.Embargo, Material.Alloy, 0, 15, 60,
            Banner.Vesper, 20, 10, 20)).Ok, "Embargo treaty was refused.");
        var embargo = game.State.PhaseFourTreaties![^1];
        Check.That(game.IsCommercialRestricted(Banner.Freehold, Banner.Meridian, Material.Alloy) &&
            !game.IsCommercialRestricted(Banner.Freehold, Banner.Vesper, Material.Alloy),
            "Embargo was not enforced through existing commercial restriction.");
        Check.That(!game.PhaseFourAccessAllowed(Banner.Freehold, Neighbor, out var embargoReason) &&
            embargoReason.Contains("embargo", StringComparison.OrdinalIgnoreCase),
            $"Embargo did not close treaty access: {embargoReason}");
        Check.That(game.PhaseFourExitTreaty(embargo.Id).Ok &&
            !game.IsCommercialRestricted(Banner.Freehold, Banner.Meridian, Material.Alloy),
            "Embargo mirror stayed active after exit.");
        RoundTrip(game, "4C");
    }

    private static void JointInfrastructureAndCommissions()
    {
        var game = Fresh(out var home);
        var created = game.PhaseFourCreateJointProject(Catalog.Home, Facility.Battery, Banner.Freehold);
        Check.That(created.Ok, created.Message);
        var project = game.State.PhaseFourJointProjects![^1];
        var id = project.Id;
        Check.That(!game.PhaseFourCreateJointProject(Catalog.Home, Facility.Battery, Banner.Freehold).Ok,
            "Duplicate joint project was accepted.");
        Check.That(game.PhaseFourJoinJointProject(id, Banner.Meridian, 40, 40).Ok, "Partner could not join joint project.");
        Check.That(!game.PhaseFourJoinJointProject(id, Banner.Vesper, 80, 10).Ok,
            "Oversized partner shares were accepted.");
        var meridianYard = game.State.Sectors[8].Port!;
        Check.That(meridianYard.Owner == Banner.Meridian, "Meridian yard missing.");
        foreach (var sector in game.State.Sectors)
            if (sector.Id != new SectorId(8) && sector.Port is { Owner: Banner.Meridian } other)
                other.Stock = default;
        meridianYard.Stock = new(Alloy: 40, Cells: 40);
        game.Of(Banner.Meridian).Credits = 1000;
        game.Of(Banner.Freehold).Credits = 2000;
        var partnerMaterials = new Load(Alloy: project.TargetMaterials.Alloy / 2, Cells: project.TargetMaterials.Cells / 2);
        var partnerCredits = project.TargetCredits / 2;
        var sourceBefore = meridianYard.Stock;
        var targetStockBefore = home.Stock;
        var meridianCreditsBefore = game.Of(Banner.Meridian).Credits;
        Check.That(!game.PhaseFourContributeJointProject(id, Banner.Meridian, 99999, default).Ok,
            "Partner contributed credits it did not own.");
        var savedYardStock = meridianYard.Stock;
        meridianYard.Stock = default;
        Check.That(!game.PhaseFourContributeJointProject(id, Banner.Meridian, 0, new(Alloy: 4, Cells: 4)).Ok &&
            meridianYard.Stock == default, "Partner contributed materials it did not have.");
        meridianYard.Stock = savedYardStock;
        var partnerContribution = game.PhaseFourContributeJointProject(id, Banner.Meridian, partnerCredits, partnerMaterials);
        Check.That(partnerContribution.Ok, partnerContribution.Message);
        Check.That(meridianYard.Stock == sourceBefore - partnerMaterials && home.Stock == targetStockBefore + partnerMaterials &&
            game.Of(Banner.Meridian).Credits == meridianCreditsBefore - partnerCredits &&
            project.Status == PhaseFourJointStatus.Proposed && !home.Has(Facility.Battery),
            "Partner funding was not transferred from real depot and treasury.");
        var freeholdRemaining = new Load(
            Alloy: project.TargetMaterials.Alloy - partnerMaterials.Alloy,
            Cells: project.TargetMaterials.Cells - partnerMaterials.Cells);
        var remainder = game.PhaseFourContributeJointProject(id, Banner.Freehold,
            project.TargetCredits - partnerCredits, freeholdRemaining);
        Check.That(remainder.Ok, remainder.Message);
        Check.That(project.Status == PhaseFourJointStatus.Active && home.Has(Facility.Battery) &&
            game.PhaseFourJointAccessAllowed(id, Banner.Freehold) && game.PhaseFourJointAccessAllowed(id, Banner.Meridian) &&
            !game.PhaseFourJointAccessAllowed(id, Banner.Vesper),
            $"Joint asset did not activate with shares and access: {project.Status} {project.Blocker}");

        home.MarketStock = default;
        home.Funds = 500;
        game.Of(Banner.Freehold).Credits = 2000;
        game.Of(Banner.Meridian).Credits = 2000;
        var upkeep = project.UpkeepPerCycle;
        var revenue = project.RevenuePerCycle;
        var fundsBefore = home.Funds;
        var freeholdBefore = game.Credits;
        var meridianBefore = game.Of(Banner.Meridian).Credits;
        StepBy(game, 20);
        Check.That(project.Cycles == 1 && home.Funds == fundsBefore + upkeep - revenue,
            $"Joint upkeep and revenue did not use actual port funds: {project.Cycles} {home.Funds} vs {fundsBefore}.");
        Check.That(game.Credits - freeholdBefore + game.Of(Banner.Meridian).Credits - meridianBefore == revenue - upkeep,
            "Joint cycle did not conserve credits between port and contributors.");
        Check.That(project.Contributors.Sum(contributor => contributor.UpkeepPaid) == upkeep &&
            project.Contributors.Sum(contributor => contributor.RevenueReceived) == revenue,
            "Joint upkeep or revenue shares did not reconcile.");

        game.Of(Banner.Meridian).Credits = 0;
        StepBy(game, 20);
        Check.That(project.Status == PhaseFourJointStatus.Active &&
            project.Contributors.First(contributor => contributor.Banner == Banner.Meridian).UpkeepMissed == 1,
            "First missed upkeep did not record a warning.");
        game.Of(Banner.Meridian).Credits = 0;
        StepBy(game, 20);
        Check.That(project.Status == PhaseFourJointStatus.Defaulted && project.DefaultingBanner == Banner.Meridian &&
            !game.PhaseFourJointAccessAllowed(id, Banner.Meridian) && project.Blocker is not null &&
            project.Blocker.Contains("defaulted", StringComparison.Ordinal),
            $"Upkeep default did not suspend the joint asset: {project.Status} {project.Blocker}");
        Check.That(!game.PhaseFourCureJointDefault(id).Ok, "Default cure succeeded without contributor funds.");
        game.Of(Banner.Meridian).Credits = 300;
        var defaultCure = game.PhaseFourCureJointDefault(id);
        Check.That(defaultCure.Ok && project.Status == PhaseFourJointStatus.Active &&
            game.PhaseFourJointAccessAllowed(id, Banner.Meridian) &&
            project.Contributors.First(contributor => contributor.Banner == Banner.Meridian).UpkeepMissed == 0,
            $"Default cure did not restore access: {defaultCure.Message}");

        home.Owner = Banner.Vesper;
        StepBy(game, 20);
        Check.That(project.Status == PhaseFourJointStatus.Suspended && project.SuspendedByCapture &&
            !game.PhaseFourJointAccessAllowed(id, Banner.Freehold) && project.Blocker is not null &&
            project.Blocker.Contains("captured", StringComparison.OrdinalIgnoreCase),
            $"Capture did not suspend the joint asset: {project.Status} {project.Blocker}");
        var repairQuote = game.PhaseFourJointRepairQuote(id);
        Check.That(repairQuote.Cost > 0 && repairQuote.Blocker is null, "Capture did not expose repair cost.");
        game.Of(Banner.Freehold).Credits = 0;
        Check.That(!game.PhaseFourRepairJointProject(id).Ok, "Joint repair succeeded without controller funds.");
        game.Of(Banner.Freehold).Credits = 1000;
        home.Owner = Banner.Freehold;
        var repair = game.PhaseFourRepairJointProject(id);
        Check.That(repair.Ok && project.Status == PhaseFourJointStatus.Active && !project.SuspendedByCapture &&
            game.PhaseFourJointAccessAllowed(id, Banner.Freehold) && game.PhaseFourJointAccessAllowed(id, Banner.Meridian),
            $"Joint repair did not restore access: {repair.Message}");

        var buyoutQuote = game.PhaseFourJointBuyoutQuote(id);
        Check.That(buyoutQuote.Cost > 0 && buyoutQuote.Blocker is null, "Buyout quote failed.");
        game.Of(Banner.Freehold).Credits = 0;
        Check.That(!game.PhaseFourBuyoutJointProject(id, Banner.Freehold).Ok, "Buyout succeeded without funds.");
        game.Of(Banner.Freehold).Credits = 1000;
        var meridianBeforeBuyout = game.Of(Banner.Meridian).Credits;
        var buyout = game.PhaseFourBuyoutJointProject(id, Banner.Freehold);
        Check.That(buyout.Ok && project.Controller == Banner.Freehold &&
            project.Contributors.First(contributor => contributor.Banner == Banner.Freehold).RevenueSharePercent == 100 &&
            project.Contributors.First(contributor => contributor.Banner == Banner.Meridian).BoughtOut &&
            game.Of(Banner.Meridian).Credits == meridianBeforeBuyout + buyoutQuote.Cost &&
            !game.PhaseFourJointAccessAllowed(id, Banner.Meridian) && game.PhaseFourJointAccessAllowed(id, Banner.Freehold),
            $"Buyout did not consolidate shares and pay the partner: {buyout.Message}");
        Check.That(game.PhaseFourJointBuyoutQuote(id).Blocker is not null, "Buyout stayed available after consolidation.");

        var fleet = Fresh(out var yardHome);
        fleet.Of(Banner.Vesper).Credits = 2000;
        Check.That(!fleet.PhaseFourOrderLicensedCommission(Catalog.Home, Hull.Rig, Banner.Vesper).Ok,
            "Licensed commission path accepted a buyer with no licence.");
        Check.That((fleet.State.ForeignCommissions?.Count ?? 0) == 0 && fleet.Of(Banner.Vesper).Credits == 2000,
            "Rejected commission moved buyer escrow.");
        var creditsBeforeGrant = fleet.Credits;
        var grant = fleet.PhaseFourGrantLicense(Banner.Vesper, (int)Hull.Rig, false, 20, 120);
        Check.That(grant.Ok && fleet.Of(Banner.Vesper).Credits == 1980 && fleet.Credits == creditsBeforeGrant + 20,
            $"Licence did not move its fee: {grant.Message}");
        Check.That(fleet.PhaseFourLicenseStatus(Banner.Vesper) is { Licensed: true, HullTier: 0, EquipmentRights: false },
            "Licence status did not report tier and equipment rights.");
        fleet.Of(Banner.Cinder).Credits = 500;
        Check.That(fleet.PhaseFourGrantLicense(Banner.Cinder, (int)Hull.Capital, false, 10, 120).Ok, "Cinder licence failed.");
        var equipmentBlocker = fleet.PhaseFourCommissionBlockerFor(Catalog.Home, Hull.Capital, Banner.Cinder);
        Check.That(equipmentBlocker is not null && equipmentBlocker.Contains("Equipment rights", StringComparison.Ordinal),
            $"Equipment rights were not enforced: {equipmentBlocker}");
        Check.That(!fleet.PhaseFourOrderLicensedCommission(Catalog.Home, Hull.Frigate, Banner.Vesper).Ok,
            "Licence permitted a hull above its tier.");
        var ordered = fleet.PhaseFourOrderLicensedCommission(Catalog.Home, Hull.Rig, Banner.Vesper);
        Check.That(ordered.Ok, ordered.Message);
        var commission = fleet.State.ForeignCommissions!.Single();
        commission.ReadyTick = fleet.State.Tick + Second;
        fleet.At(Catalog.Home).HostileSeconds = 20;
        for (var i = 0; i < 4; i++)
        {
            fleet.State.Tick += Second;
            fleet.StepPhaseFourSystems();
            Check.Tick(fleet, Second);
        }
        Check.That(!commission.Delivered && commission.HeldCredits > 0, "Commission delivered during a siege.");
        var status = fleet.PhaseFourCommissionStatusOf(commission.Id);
        Check.That(status.Active && status.SiegeInterrupted && status.DelayedTicks >= 2 && status.Blocker is not null &&
            status.Blocker.Contains("siege", StringComparison.OrdinalIgnoreCase),
            $"Siege interruption was not exposed: {status}");
        fleet.At(Catalog.Home).HostileSeconds = 0;
        fleet.StepPhaseFourSystems();
        Check.Tick(fleet, 4 * Second);
        Check.That(commission.Delivered && commission.HeldCredits == 0 &&
            fleet.State.Ships.Any(ship => ship.Id == commission.DeliveredShip && ship.Banner == Banner.Vesper),
            "Commission did not resume and deliver after the siege.");
        fleet.State.Tick += 121 * Second;
        Check.That(!fleet.PhaseFourLicenseStatus(Banner.Vesper).Licensed, "Lapsed licence stayed active.");
        RoundTrip(game, "4D joint");
        RoundTrip(fleet, "4D commissions");
    }

    private static void IndustrialIncidents()
    {
        var game = Fresh(out var home);
        home.SupplySeconds = 18;
        home.Stock = new(Alloy: 120, Cells: 120, Ore: 30, Ice: 30);
        home.Funds = 600;
        home.Processing.IndustrialWear = 0.90f;
        home.Processing.ThermalLoad = 0.80f;
        home.Processing.ThermalThrottled = false;
        StepBy(game, 5);
        var risk = game.PhaseFourIncidentRiskAt(Catalog.Home);
        Check.That(risk.RiskPercent is >= 60 and < 90 && risk.Warning,
            $"Industrial risk was not in the warning band: {risk}");
        var warning = game.PhaseFourIncidentReport(Catalog.Home);
        Check.That(warning is { Stage: PhaseFourIncidentStage.Warning } && warning.Avoidable,
            $"Warning incident was not raised: {warning?.Stage}");
        var fundsBeforeMaintenance = home.Funds;
        var creditsBeforeMaintenance = game.Credits;
        var maintained = game.PhaseFourMaintainIndustry(Catalog.Home);
        Check.That(maintained.Ok && home.Funds == fundsBeforeMaintenance - 25 &&
            game.Credits == creditsBeforeMaintenance + 25,
            $"Maintenance did not spend actual station funds: {maintained.Message}");
        Check.That(game.PhaseFourIncidentReport(Catalog.Home) is { Stage: PhaseFourIncidentStage.Resolved } &&
            game.PhaseFourIncidentRiskAt(Catalog.Home).RiskPercent < 60,
            "Maintenance did not clear the warning and reduce risk.");
        home.Funds = 10;
        Check.That(!game.PhaseFourMaintainIndustry(Catalog.Home).Ok, "Maintenance ran without station funds.");
        home.Funds = 600;

        home.SupplySeconds = 0;
        home.Processing.IndustrialWear = 0.95f;
        home.Processing.ThermalLoad = 0.95f;
        home.Processing.ThermalThrottled = true;
        var alloyBefore = home.Stock.Alloy;
        StepBy(game, 5);
        var failure = game.PhaseFourIncidentReport(Catalog.Home);
        Check.That(failure is { Stage: PhaseFourIncidentStage.Downtime } && failure.Avoidable &&
            failure.RootCause is not null && home.Processing.IndustrialWear >= 0.99f,
            $"Avoidable failure did not trigger downtime: {failure?.Stage} risk {game.PhaseFourIncidentRiskAt(Catalog.Home)}");
        Check.That(game.PhaseFourWasteLedger(Catalog.Home).Count >= 1 && failure!.WastedUnits > 0 &&
            home.Stock.Alloy < alloyBefore,
            "Failure did not record real stock waste in the ledger.");
        var root = game.PhaseFourRootCauseReportFor(Catalog.Home);
        Check.That(root.RootCause.Length > 0 && root.Avoidable && root.Factors.Length > 0 && root.WastedUnits > 0,
            $"Root cause report incomplete: {root}");
        var repair = game.PhaseFourRepairIndustry(Catalog.Home);
        Check.That(repair.Ok && game.PhaseFourIncidentReport(Catalog.Home) is { Stage: PhaseFourIncidentStage.Rebuilt } &&
            game.PhaseFourIncidentRiskAt(Catalog.Home).RiskPercent < 60,
            $"Repair did not clear downtime and restore the station: {repair.Message}");

        home.SupplySeconds = 18;
        home.Processing.IndustrialWear = 0.90f;
        home.Processing.ThermalLoad = 0.80f;
        home.Processing.ThermalThrottled = false;
        StepBy(game, 5);
        var quarantine = game.PhaseFourQuarantineIndustry(Catalog.Home);
        Check.That(quarantine.Ok && game.PhaseFourIsQuarantined(Catalog.Home) &&
            game.PhaseFourIncidentReport(Catalog.Home) is { Stage: PhaseFourIncidentStage.Quarantined },
            $"Quarantine did not isolate the warning: {quarantine.Message}");
        Check.That(!game.PhaseFourMaintainIndustry(Catalog.Home).Ok, "Maintenance ran during quarantine.");
        StepBy(game, 100);
        Check.That(!game.PhaseFourIsQuarantined(Catalog.Home) &&
            game.PhaseFourIncidentsAt(Catalog.Home).Any(incident => incident.Stage == PhaseFourIncidentStage.Resolved),
            "Quarantine did not expire in bounded time.");
        Check.That(game.PhaseFourMaintainIndustry(Catalog.Home).Ok, "Maintenance could not clear the post-quarantine warning.");

        home.SupplySeconds = 0;
        home.Processing.IndustrialWear = 0.95f;
        home.Processing.ThermalLoad = 0.95f;
        home.Processing.ThermalThrottled = true;
        StepBy(game, 5);
        var down = game.PhaseFourIncidentReport(Catalog.Home);
        Check.That(down is { Stage: PhaseFourIncidentStage.Downtime }, "Second failure did not enter downtime.");
        StepBy(game, 65);
        var failed = game.PhaseFourIncidentReport(Catalog.Home);
        Check.That(failed is { Stage: PhaseFourIncidentStage.Failed } && failed.FacilityDisabled is not null,
            $"Unrepaired downtime did not escalate to Failed: {failed?.Stage}");
        home.Stock = home.Stock with { Alloy = 1 };
        var rebuildRejected = game.PhaseFourRebuildIndustry(Catalog.Home);
        Check.That(!rebuildRejected.Ok && rebuildRejected.Message.Contains("3 Alloy", StringComparison.Ordinal),
            $"Rebuild did not check real materials: {rebuildRejected.Message}");
        home.Stock = new(Alloy: 120, Cells: 120, Ore: 30, Ice: 30);
        var rebuild = game.PhaseFourRebuildIndustry(Catalog.Home);
        Check.That(rebuild.Ok && game.PhaseFourIncidentReport(Catalog.Home) is { Stage: PhaseFourIncidentStage.Rebuilt } &&
            home.Processing.IndustrialWear == 0f && !game.PhaseFourRebuildIndustry(Catalog.Home).Ok,
            $"Rebuild did not restore the failed facility: {rebuild.Message}");

        home.SupplySeconds = 0;
        home.Processing.IndustrialWear = 0.95f;
        home.Processing.ThermalLoad = 0.95f;
        home.Processing.ThermalThrottled = true;
        StepBy(game, 5);
        Check.That(game.PhaseFourIncidentReport(Catalog.Home) is { Stage: PhaseFourIncidentStage.Downtime },
            "Contractor failure did not enter downtime.");
        game.Of(Banner.Meridian).Credits = 500;
        var contractorShip = game.State.Ships.First(ship => ship.Banner == Banner.Meridian && ship.Alive);
        contractorShip.Sector = Catalog.Home;
        contractorShip.Next = Catalog.Home;
        contractorShip.TransitSeconds = 0;
        contractorShip.Fuel = 12;
        contractorShip.Crew = contractorShip.RequiredCrew;
        var decline = game.PhaseFourDeclineRepair(Catalog.Home);
        Check.That(decline.Ok, decline.Message);
        var creditsBeforeHire = game.Credits;
        var meridianBeforeHire = game.Of(Banner.Meridian).Credits;
        StepBy(game, 5);
        var hired = game.PhaseFourIncidentReport(Catalog.Home);
        Check.That(hired is { Stage: PhaseFourIncidentStage.UnderRepair } && hired.Contractor == "Meridian" &&
            game.Credits == creditsBeforeHire - hired.ContractFee &&
            game.Of(Banner.Meridian).Credits == meridianBeforeHire + hired.ContractFee,
            $"Rival contractor did not take the declined repair: {hired?.Stage} {hired?.Contractor} {game.PhaseFourContractorBlocker(Catalog.Home)}");
        StepBy(game, 10);
        Check.That(game.PhaseFourIncidentReport(Catalog.Home) is { Stage: PhaseFourIncidentStage.Rebuilt } &&
            game.PhaseFourIncidentRiskAt(Catalog.Home).RiskPercent < 60,
            "Contractor repair did not finish.");

        home.SupplySeconds = 0;
        home.Processing.IndustrialWear = 0.95f;
        home.Processing.ThermalLoad = 0.95f;
        home.Processing.ThermalThrottled = true;
        StepBy(game, 5);
        Check.That(game.PhaseFourIncidentReport(Catalog.Home) is { Stage: PhaseFourIncidentStage.Downtime },
            "Third failure did not enter downtime.");
        foreach (var banner in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper }) game.Of(banner).Credits = 0;
        Check.That(game.PhaseFourDeclineRepair(Catalog.Home).Ok, "Second decline failed.");
        StepBy(game, 5);
        var stuck = game.PhaseFourIncidentReport(Catalog.Home);
        var blocker = game.PhaseFourContractorBlocker(Catalog.Home);
        Check.That(stuck is { Stage: PhaseFourIncidentStage.Downtime } && stuck.Contractor is null &&
            blocker is not null && blocker.Contains("No rival contractor", StringComparison.Ordinal),
            $"Declined repair did not wait for a feasible rival: {stuck?.Stage} {blocker}");
        home.SupplySeconds = 18;
        RoundTrip(game, "4E");
    }

    private static void CompanyIdentityAndObligations()
    {
        var game = Fresh(out var home);
        game.Of(Banner.Freehold).Credits = 0;
        Check.That(!game.PhaseFourChooseSponsor(Banner.Meridian).Ok, "Sponsor chosen with no treasury.");
        game.Of(Banner.Freehold).Credits = 1000;
        var options = game.PhaseFourSponsorOptions();
        Check.That(options.Any(option => option.Sponsor == Banner.Meridian && option.Eligible && option.Fee == 150),
            "Sponsor options did not quote a feasible Meridian decision.");
        var meridianBefore = game.Of(Banner.Meridian).Credits;
        var sponsor = game.PhaseFourChooseSponsor(Banner.Meridian);
        var identity = game.PhaseFourIdentity();
        Check.That(sponsor.Ok && game.Of(Banner.Meridian).Credits == meridianBefore + 150 &&
            game.Credits == 850 && identity.SponsorChosen && identity.Sponsor == Banner.Meridian &&
            identity.Trust > 50 && identity.Influence > 10 && identity.BranchInfluence[(int)Branch.Industry] >= 8 &&
            game.State.PhaseFourDecisions!.Any(decision => decision.Kind == "sponsor"),
            $"Sponsor decision did not move funds and identity: {sponsor.Message}");
        Check.That(!game.PhaseFourChooseSponsor(Banner.Meridian).Ok, "Same sponsor was chosen twice.");
        var switchResult = game.PhaseFourChooseSponsor(Banner.Vesper);
        Check.That(switchResult.Ok && identity.Sponsor == Banner.Vesper && game.Credits == 750 &&
            game.State.PhaseFourDecisions!.Last().Detail.Contains("switched", StringComparison.OrdinalIgnoreCase),
            $"Sponsor switch was not recorded: {switchResult.Message}");

        var company = game.CompanyRecord;
        company.Branches[(int)Branch.Industry].VerifiedServices = 3;
        var quote = game.PhaseFourCredentialQuoteFor(Branch.Industry);
        Check.That(quote.Eligible && quote.Tier == 0 && quote.Cost == 80 && quote.RequiredServices == 1,
            $"Branch credential quote was wrong: {quote}");
        var securityQuote = game.PhaseFourCredentialQuoteFor(Branch.Security);
        Check.That(!securityQuote.Eligible && securityQuote.Blocker is not null &&
            securityQuote.Blocker.Contains("Needs 1", StringComparison.Ordinal),
            $"Credential quote ignored missing verified service: {securityQuote.Blocker}");
        Check.That(!game.PhaseFourCredentialQuoteFor(Branch.Passage).Eligible, "Passage was treated as a credential.");
        var credentialBefore = game.Credits;
        var credential = game.PhaseFourUpgradeBranchCredential(Branch.Industry);
        Check.That(credential.Ok && game.Credits == credentialBefore - 80 &&
            identity.CredentialTier[(int)Branch.Industry] == 1,
            $"Branch credential upgrade failed: {credential.Message}");
        var standing = game.PhaseFourBranchStandingOf(Branch.Industry);
        Check.That(standing.CredentialTier == 1 && standing.VerifiedServices == 3 &&
            standing.ReliabilityPercent is >= 0 and <= 100 && standing.Influence > 10 &&
            standing.Trust is >= 0 and <= 100 && standing.Sponsor == Banner.Vesper,
            $"Branch standing did not reflect credentials, reliability, influence and trust: {standing}");
        StepBy(game, 5);
        Check.That(identity.LastUpdatedTick > 0 && identity.ReliabilityPercent is >= 0 and <= 100 &&
            identity.Influence is >= 0 and <= 100 && identity.Trust is >= 0 and <= 100,
            "Company identity step did not maintain bounded standing values.");

        game.Of(Banner.Freehold).Credits = 1000;
        Check.Give(game, new ConfigureDelegation(DelegationScope.Purchases, 100, 50, false, true));
        var fundsBefore = home.Funds;
        var allowed = game.PhaseFourRequestDelegatedWork(Catalog.Home, 60, false, false, "Routine maintenance");
        Check.That(allowed.Ok && game.Credits == 940 && home.Funds == fundsBefore + 60 &&
            game.PhaseFourExceptionQueue().Count == 0,
            $"Delegated work inside policy did not run: {allowed.Message}");
        var overCap = game.PhaseFourRequestDelegatedWork(Catalog.Home, 200, false, false, "Over-cap refit");
        Check.That(!overCap.Ok && game.Credits == 940, "Over-cap work escaped the exception queue.");
        var queue = game.PhaseFourExceptionQueue();
        Check.That(queue.Count == 1 && queue[0].Kind == PhaseFourExceptionKind.DelegatedCap,
            $"Exception queue did not capture the policy breach: {queue.Count}");
        var approve = game.PhaseFourApproveException(queue[0].Id);
        Check.That(approve.Ok && game.Credits == 740 && home.Funds == fundsBefore + 260 &&
            game.PhaseFourExceptionQueue().Count == 0 && game.State.PhaseFourExceptions!.Last().Approved,
            $"Explicit approval did not execute the queued work: {approve.Message}");
        Check.That(!game.PhaseFourApproveException(queue[0].Id).Ok, "Closed exception was approved again.");

        var dangerBefore = game.Credits;
        var danger = game.PhaseFourRequestDelegatedWork(Catalog.Home, 40, false, true, "Dangerous welding");
        Check.That(!danger.Ok && game.Credits == dangerBefore, "Dangerous work ran without approval.");
        var dangerQueue = game.PhaseFourExceptionQueue();
        Check.That(dangerQueue.Count == 1 && dangerQueue[0].Kind == PhaseFourExceptionKind.DangerBlocked,
            "Dangerous work was not queued as a danger exception.");
        var reject = game.PhaseFourRejectException(dangerQueue[0].Id);
        Check.That(reject.Ok && game.Credits == dangerBefore && game.PhaseFourExceptionQueue().Count == 0,
            "Exception rejection spent treasury funds.");
        var exclusiveWork = game.PhaseFourRequestDelegatedWork(Catalog.Home, 20, true, false, "Exclusive refit");
        Check.That(!exclusiveWork.Ok && game.Credits == dangerBefore, "Exclusive work ran without explicit approval.");
        var exclusiveQueue = game.PhaseFourExceptionQueue();
        Check.That(exclusiveQueue.Count == 1 && exclusiveQueue[0].Kind == PhaseFourExceptionKind.DelegatedExclusive,
            "Exclusive work was not queued for approval.");
        var approveExclusive = game.PhaseFourApproveException(exclusiveQueue[0].Id);
        Check.That(approveExclusive.Ok && game.Credits == dangerBefore - 20 && game.PhaseFourExceptionQueue().Count == 0,
            $"Explicit approval did not run exclusively queued work: {approveExclusive.Message}");

        var obligationResult = game.PhaseFourDeclareExclusiveObligation(Branch.Industry, "Exclusive alloy delivery", Banner.Meridian, 120);
        Check.That(obligationResult.Ok, obligationResult.Message);
        var obligation = game.PhaseFourPendingObligations().Last();
        Check.That(!game.PhaseFourFulfillExclusiveObligation(obligation.Id).Ok, "Unapproved obligation was fulfilled.");
        var creditsBeforeBlocked = game.Credits;
        var blocked = game.PhaseFourRequestDelegatedWork(Catalog.Home, 25, false, false, "Work while exclusive obligation pends");
        Check.That(!blocked.Ok && game.Credits == creditsBeforeBlocked, "Delegated work bypassed an exclusive obligation.");
        var obligationQueue = game.PhaseFourExceptionQueue();
        Check.That(obligationQueue.Count == 1 && obligationQueue[0].Kind == PhaseFourExceptionKind.ExclusiveObligation &&
            obligationQueue[0].ObligationId == obligation.Id,
            "Exception did not reference the pending exclusive obligation.");
        Check.That(game.PhaseFourApproveException(obligationQueue[0].Id).Ok && game.Credits == creditsBeforeBlocked - 25,
            "Explicit exception approval did not clear the obligation hold for that job.");
        var approveObligation = game.PhaseFourApproveExclusiveObligation(obligation.Id);
        Check.That(approveObligation.Ok && obligation.Approved &&
            !game.PhaseFourApproveExclusiveObligation(obligation.Id).Ok,
            "Exclusive obligation approval was not explicit and one-shot.");
        var allowedAfterApproval = game.PhaseFourRequestDelegatedWork(Catalog.Home, 25, false, false, "Routine work after approval");
        Check.That(allowedAfterApproval.Ok && game.Credits == creditsBeforeBlocked - 50,
            "Delegated work stayed blocked after explicit obligation approval.");
        Check.That(game.PhaseFourFulfillExclusiveObligation(obligation.Id).Ok && obligation.Fulfilled &&
            !game.PhaseFourPendingObligations().Any(item => item.Id == obligation.Id),
            "Approved exclusive obligation could not be fulfilled.");

        StepBy(game, 5);
        var opportunities = game.State.Opportunities ??= [];
        var opportunityId = ++game.State.NextOpportunityId;
        var opportunity = new SupplyOpportunity
        {
            Id = opportunityId, CauseKey = "relay-cells:0", Episode = 1, Sector = Catalog.Home, Material = Material.Cells, Units = 4,
            RewardPerUnit = 18, Revision = 1, CreatedTick = game.State.Tick,
            DeadlineTick = game.State.Tick + 180L * Second, Status = OpportunityStatus.Open,
            Evidence = "PhaseFour test", Urgency = 40
        };
        opportunities.Add(opportunity);
        game.Of(Banner.Meridian).Credits = 300;
        var rivalShip = game.State.Ships.First(ship => ship.Banner == Banner.Meridian && ship.Alive);
        rivalShip.Sector = Catalog.Home;
        rivalShip.Next = Catalog.Home;
        rivalShip.TransitSeconds = 0;
        rivalShip.Fuel = 12;
        rivalShip.Crew = rivalShip.RequiredCrew;
        var sourcePort = game.State.Sectors[8].Port!;
        sourcePort.Stock = sourcePort.Stock.Add(Material.Cells, Math.Max(0, 10 - sourcePort.Stock.Cells));
        home.MarketStock = default;
        var rivalCellsBefore = game.State.Sectors.Where(sector => sector.Port is { Owner: Banner.Meridian })
            .Sum(sector => (long)sector.Port!.Stock.Cells + sector.Port.MarketStock.Cells);
        var homeMarketBefore = home.MarketStock.Cells;
        var ignored = game.PhaseFourIgnoreWork(opportunityId);
        Check.That(ignored.Ok && !game.PhaseFourIgnoreWork(opportunityId).Ok, "Ignored work was not registered once.");
        StepBy(game, 2);
        Check.That(opportunity.Status == OpportunityStatus.Open &&
            !game.PhaseFourIgnoredWorkStatus(opportunityId).CompletedByRival,
            "Rival completed ignored work inside its grace window.");
        StepBy(game, 6);
        var completion = game.PhaseFourIgnoredWorkStatus(opportunityId);
        Check.That(opportunity.Status == OpportunityStatus.Solved && opportunity.Solver == "Meridian" &&
            completion.CompletedByRival && completion.Rival == Banner.Meridian && completion.Reason is not null,
            $"Rival did not complete ignored work: {opportunity.Status} / {completion.Reason}");
        var rivalCellsAfter = game.State.Sectors.Where(sector => sector.Port is { Owner: Banner.Meridian })
            .Sum(sector => (long)sector.Port!.Stock.Cells + sector.Port.MarketStock.Cells);
        Check.That(home.MarketStock.Cells >= homeMarketBefore + 4 && rivalCellsAfter == rivalCellsBefore - 4,
            "Rival ignored-work delivery did not conserve real stock.");
        Check.That(game.Strategic.CommercialInfluence.GetValueOrDefault(Catalog.Home.Value) >= 4,
            "Rival completion did not change commercial influence.");

        var secondId = ++game.State.NextOpportunityId;
        var second = new SupplyOpportunity
        {
            Id = secondId, CauseKey = "relay-cells:0", Episode = 1, Sector = Catalog.Home, Material = Material.Cells, Units = 3,
            RewardPerUnit = 18, Revision = 1, CreatedTick = game.State.Tick,
            DeadlineTick = game.State.Tick + 180L * Second, Status = OpportunityStatus.Open,
            Evidence = "PhaseFour test second", Urgency = 30
        };
        opportunities.Add(second);
        foreach (var banner in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper }) game.Of(banner).Credits = 0;
        Check.That(game.PhaseFourIgnoreWork(secondId).Ok, "Second ignored work was refused.");
        StepBy(game, 6);
        var secondStatus = game.PhaseFourIgnoredWorkStatus(secondId);
        Check.That(second.Status == OpportunityStatus.Open && !secondStatus.CompletedByRival &&
            secondStatus.Reason is not null && secondStatus.Reason.Contains("No rival", StringComparison.Ordinal),
            $"Ignored work completed without a feasible rival: {second.Status} / {secondStatus.Reason}");
        RoundTrip(game, "4F");
    }
}

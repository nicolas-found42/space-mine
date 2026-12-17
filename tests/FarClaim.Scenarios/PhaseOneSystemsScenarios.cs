using System.Linq;
using System.Numerics;
using FarClaim.Core;
using FarClaim.Scenarios;

internal static class PhaseOneSystemsScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private static readonly SectorId Frontier = new(4);

    public static void SensorHubsUseful()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 5000;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Relay | Facilities.Exchange;
        home.SupplySeconds = 18;
        home.Integrity = home.MaximumIntegrity;
        home.Stock = new(Cells: 60, Relics: 3);
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        var chain = FindChain(game, 3);
        var hubId = chain[0];
        var midId = chain[1];
        var farId = chain[2];
        var hubSector = game.At(hubId);
        hubSector.Port = new()
        {
            Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Depot | Facilities.Exchange,
            Integrity = 170, Level = 2, SupplySeconds = 18, Stock = new(Cells: 10), Funds = 500
        };
        hubSector.Controller = Banner.Freehold;
        hubSector.Port.Specialization = HubSpecialization.Sensor;

        var telemetry = new RelayTelemetry();
        telemetry.Refresh(game);
        Check.That(telemetry.Read(midId).Live, "Normal relay chain did not cover the hub's neighbour.");
        Check.That(telemetry.Read(farId).Live && telemetry.Read(farId).RangeHops == 2 && telemetry.Read(farId).Confidence == 70,
            $"Connected sensor hub did not add one lower-confidence charted hop: {telemetry.Read(farId)}.");
        var farBefore = telemetry.Read(farId);
        var chainRestore = game.Serialize();
        var restored = Campaign.Deserialize(chainRestore);
        var restoredTelemetry = new RelayTelemetry();
        restoredTelemetry.Refresh(restored);
        Check.That(restoredTelemetry.Read(farId).Source == RelayObservation.Relay &&
            restoredTelemetry.Read(farId).Confidence == farBefore.Confidence,
            "Restoring the save lost the sensor hub's extended coverage.");

        hubSector.Port.SupplySeconds = 0; // break the chain between Home and the Sensor hub
        telemetry.Refresh(game);
        Check.That(telemetry.Read(midId).Source == RelayObservation.LastKnown,
            $"Breaking the chain did not convert coverage to dated last-known: {telemetry.Read(midId)}.");
        Check.That(telemetry.Read(farId).Source == RelayObservation.LastKnown,
            "Breaking the chain did not retain dated far coverage as last-known.");
        var neverId = game.State.Sectors.First(s => !chain.Contains(s.Id) && s.Id != Catalog.Home &&
            !game.Linked(Catalog.Home, s.Id) && telemetry.Read(s.Id).Source == RelayObservation.None).Id;
        Check.That(telemetry.Read(neverId).Source == RelayObservation.None, "Never-observed sector was not reported as a gap.");
        var scoutQuote = game.QuoteScoutDispatch(farId);
        var fuelBefore = game.Flagship.Fuel;
        var heatBefore = game.Flagship.Heat;
        Check.That(scoutQuote.Blocker is null, $"Scout dispatch blocked: {scoutQuote.Blocker}");
        Check.Give(game, new DispatchScout(farId));
        telemetry.Refresh(game);
        Check.That(game.Flagship.Fuel == fuelBefore - Campaign.ScoutFuelCost && game.Flagship.Heat > heatBefore &&
            telemetry.Read(farId).Source == RelayObservation.Scout && telemetry.Read(farId).Confidence == 78 &&
            telemetry.Read(farId).ObservedAt == game.State.Tick && !telemetry.Read(farId).Live,
            $"Scout did not refresh a dated one-time observation at fuel and exposure cost: {telemetry.Read(farId)}.");
        var saved = Campaign.Deserialize(game.Serialize());
        var savedTelemetry = new RelayTelemetry();
        savedTelemetry.Refresh(saved);
        Check.That(savedTelemetry.Read(farId).Source == RelayObservation.Scout &&
            saved.State.ScoutReports is { Count: > 0 }, "Scout report did not survive save and restore.");
        var description = game.DescribeReading(telemetry, farId);
        Check.That(description.Detail.Contains("scout", StringComparison.OrdinalIgnoreCase) &&
            description.Detail.Contains("confidence", StringComparison.OrdinalIgnoreCase),
            $"Coverage description lacks source/confidence: {description.Detail}");
        hubSector.Port.SupplySeconds = 18;
        Check.Give(game, new SetSensorFocus(hubId));
        telemetry.Refresh(game);
        Check.That(telemetry.Read(farId).Source == RelayObservation.Relay &&
            telemetry.Read(farId).RangeHops == 2 && telemetry.Read(farId).Confidence == 100,
            $"Focused sensor hub did not improve extended report quality: {telemetry.Read(farId)}.");
        Check.That(game.Network.Neighbors(hubId).SequenceEqual(restored.Network.Neighbors(hubId)),
            "Sensor observation changed lane adjacency.");

        // Kit source selection: never silently draws from an isolated port; blockage charges nothing.
        home.Processing.SensorKits = 0;
        var isolated = game.State.Sectors.First(s => s.Id != Catalog.Home && s.Id != hubId && s.Id != farId && s.Id != midId &&
            s.Port is null && game.Charted(s.Id));
        isolated.Port = new()
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 170,
            Level = 1, SupplySeconds = 0, Processing = new() { SensorKits = 1 }, Stock = new(Ore: 5)
        };
        isolated.Controller = Banner.Freehold;
        var blockedQuote = game.QuoteProbeSweep(farId, isolated.Id);
        Check.That(blockedQuote.Blocker is not null && blockedQuote.KitSource == isolated.Id &&
            blockedQuote.ManufacturingCost.Contains("Silica") && blockedQuote.ManufacturingCost.Contains("Cells"),
            "Blocked kit source did not explain its manufacturing cost and refusal.");
        var creditsBeforeBlock = game.Credits;
        var blocked = game.Execute(new LaunchScanProbe(farId, isolated.Id));
        Check.That(!blocked.Ok && game.Credits == creditsBeforeBlock && isolated.Port.Processing.SensorKits == 1,
            "Blocked kit shipment still charged or consumed stock.");
        var noKit = game.QuoteProbeSweep(farId);
        Check.That(noKit.KitSource is null && noKit.Price == game.ScanProbePrice && noKit.Kits == 0,
            "An isolated first port was silently selected as kit source.");
        home.Processing.SensorKits = 1;
        var good = game.QuoteProbeSweep(farId);
        Check.That(good.KitSource == Catalog.Home && good.Price == 0 && good.Kits == 1 &&
            good.ManufacturingCost.Contains("2 Silica") && good.DeliverySeconds >= 0,
            $"Good kit source quote incomplete: {good}.");
        Check.Give(game, new LaunchScanProbe(farId));
        Check.That(home.Processing.SensorKits == 0 && isolated.Port.Processing.SensorKits == 1,
            "Boosted sweep did not draw exactly one kit from the selected source.");
        Check.Tick(game, 10 * Second);
        Check.That(hubSector.Port.HubEvidence > 0, "Active sensor hub produced no company evidence.");
        _ = blockedQuote;
    }

    public static void PairedGatesTraffic()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.State.Progress.Won = true;
        game.Of(Banner.Freehold).Credits = 12000;
        var home = game.Local.Port!;
        home.Stock = new(Alloy: 120, Cells: 80);
        home.Funds = 0;
        home.SupplySeconds = 18;
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        var neighbor = game.Network.Neighbors(Catalog.Home).ToArray().First(id => game.Charted(id));
        var neighborSector = game.At(neighbor);
        neighborSector.Port = new()
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 170,
            Level = 2, SupplySeconds = 18, Stock = new(Cells: 20, Alloy: 10), Funds = 500
        };
        neighborSector.Controller = Banner.Freehold;
        var neighborPort = neighborSector.Port;
        var normalCost = game.RouteCost(Catalog.Home, neighbor, Banner.Freehold, false);
        Check.That(game.FindLane(Catalog.Home, neighbor, Banner.Freehold, false, out _, out var normalHops) &&
            !game.IsOperationalGateBetween(Catalog.Home, neighbor), "Unfinished gate already affected routing.");
        Check.Give(game, new AdvanceMegastructure(MegastructureKind.JumpGatePair, Catalog.Home, neighbor));
        Check.That(!game.IsOperationalGateBetween(Catalog.Home, neighbor), "Stage 1 completed a gate pair.");
        Check.Give(game, new AdvanceMegastructure(MegastructureKind.JumpGatePair, Catalog.Home, neighbor));
        Check.Give(game, new AdvanceMegastructure(MegastructureKind.JumpGatePair, Catalog.Home, neighbor));
        Check.That(game.IsOperationalGateBetween(Catalog.Home, neighbor), "Completed gate pair did not become operational.");
        Check.That(game.FindLane(Catalog.Home, neighbor, Banner.Freehold, false, out var first, out var hops) &&
            first == neighbor && hops == 1 && game.IsGateCrossing(Catalog.Home, neighbor, Banner.Freehold),
            "Automated route did not use the completed gate edge.");
        var gateCost = game.RouteCost(Catalog.Home, neighbor, Banner.Freehold, false);
        Check.That(gateCost < normalCost, $"Gate did not shorten weighted route cost: gate={gateCost}, normal={normalCost}.");
        Check.That(game.LaneStepCost(Catalog.Home, neighbor, Banner.Freehold) == normalCost,
            "Gate changed the ordinary lane cost.");
        game.RecordLaneFreight(Catalog.Home, neighbor, 5, Banner.Freehold);
        Check.That(game.GateDeliveredTons(Catalog.Home, neighbor) == 5 && game.LaneDeliveredTons(Catalog.Home, neighbor) == 0,
            "Gate flow was blended into the parallel lane's flow history.");

        // Preview matches actual fuel and arrival; save in transit preserves the load.
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        hauler.Sector = Catalog.Home;
        hauler.Next = Catalog.Home;
        hauler.TransitSeconds = 0;
        hauler.Fuel = 12;
        hauler.Cargo = new(Cells: 5);
        neighborSector.Port.Facilities |= Facilities.Exchange;
        home.Facilities |= Facilities.Exchange;
        Check.Give(game, new Assign(hauler.Id, new Order(Duty.Haul, Catalog.Home, neighbor, Material.Cells,
            Autonomy: new OrderAutonomy(OrderMode.DeliverOnce, 5)), false));
        var preview = game.PreviewOrder(hauler.Id, hauler.Order);
        Check.That(preview.Condition == RouteCondition.Ready && preview.NextHops == 1 && preview.MinArrivalSeconds > 0,
            $"Hauler order preview was not ready through the gate: {preview}.");
        Check.Tick(game, Second);
        Check.That(hauler.TransitSeconds == preview.MinArrivalSeconds && hauler.Fuel == 11,
            $"Gate transit did not match preview and fuel: transit={hauler.TransitSeconds}, preview={preview.MinArrivalSeconds}, fuel={hauler.Fuel}.");
        var mid = Campaign.Deserialize(game.Serialize());
        var midShip = mid.Find(hauler.Id)!;
        Check.That(midShip.Sector == Catalog.Home && midShip.Next == neighbor && midShip.TransitSeconds > 0 &&
            midShip.Fuel == 11 && midShip.Cargo.Cells == 5, "Save in gate transit lost location, fuel or load.");
        // Gate fails mid-hop: the committed crossing still completes exactly once.
        hauler.Order = Order.StandbyAt(neighbor);
        neighborPort.Owner = Banner.Cinder;
        Check.That(!game.IsOperationalGateBetween(Catalog.Home, neighbor), "Captured endpoint left the gate operational.");
        Check.Tick(game, 4 * Second);
        Check.That(hauler.Sector == neighbor && hauler.Cargo.Cells == 5 && midShip.Sector == Catalog.Home,
            "Committed gate crossing did not finish once or mid-hop save was rewritten.");
        Check.That(game.FindLane(neighbor, Catalog.Home, Banner.Freehold, false, out _, out _) &&
            !game.IsGateCrossing(neighbor, Catalog.Home, Banner.Freehold),
            "Route did not replan from arrival under changed access rules.");

        // Restore ownership, then test disabled endpoint and isolated claims unchanged.
        var neighborsBefore = game.Network.Neighbors(neighbor).ToArray().OrderBy(x => x.Value).ToArray();
        neighborPort.Owner = Banner.Freehold;
        neighborPort.SupplySeconds = 18;
        Check.That(game.IsOperationalGateBetween(Catalog.Home, neighbor), "Restored endpoint did not restore gate operation.");
        neighborPort.Integrity = 0;
        Check.That(!game.IsOperationalGateBetween(Catalog.Home, neighbor), "Disabled endpoint left the gate operational.");
        neighborPort.Integrity = 170;
        Check.That(game.IsOperationalGateBetween(Catalog.Home, neighbor), "Repaired endpoint did not restore the gate.");
        Check.That(game.Network.Neighbors(neighbor).ToArray().OrderBy(x => x.Value).SequenceEqual(neighborsBefore) &&
            Campaign.Connected(Catalog.Home, new SectorId(11)) == Campaign.New(41702).Network.Connected(Catalog.Home, new SectorId(11)),
            "Gate changed radio or territorial topology.");
        _ = normalHops;
    }

    public static void StandingOutsideFreight()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 12000;
        game.State.Progress.VisitedMask |= 1 << Frontier.Value;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Exchange | Facilities.Depot | Facilities.Relay;
        home.Level = 3;
        home.Integrity = home.MaximumIntegrity;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 80);
        home.Processing = new();
        var foreign = game.At(Frontier);
        foreign.Port = new()
        {
            Owner = Banner.Meridian, Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay,
            Integrity = 170, Level = 2, SupplySeconds = 4, Funds = 8000,
            MarketStock = new(Cells: 80), Stock = new(Cells: 2)
        };
        foreign.Controller = Banner.Meridian;
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        game.Flagship.Docked = false;
        game.Flagship.Cargo = default;
        var relation = FindRelation(game, Banner.Meridian)!;
        relation.Status = Relation.Neutral;
        relation.TradeVolume = 0;
        relation.ChangedAt = 0;
        relation.Standing = 0;
        var neutralTerms = game.QuoteStanding(Banner.Meridian);
        var neutralQuote = game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells);
        Check.That(neutralQuote is not null, $"Neutral standing produced no freight quote: {neutralTerms}.");
        var neutral = neutralQuote!.Value;
        Check.That(neutral.StandingBasis == 0 && neutral.BondBasis == 4 &&
            neutral.Collateral == neutral.Units * 4 && neutral.PreferenceBasis == 0,
            $"Neutral standing quote did not expose its unfactored basis: {neutralQuote}.");
        relation.Standing = 60;
        var favoredTerms = game.QuoteStanding(Banner.Meridian);
        var favoredQuote = game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells);
        Check.That(favoredQuote is not null, $"Favored standing produced no freight quote: {favoredTerms}.");
        var favored = favoredQuote!.Value;
        Check.That(favored.Collateral < neutral.Collateral &&
            favored.BondBasis == 3 && favored.StandingBasis == 60 &&
            favored.Purchase <= neutral.Purchase,
            $"Favored standing did not improve preference and collateral: neutral={neutralQuote}, favored={favoredQuote}.");
        Check.That(favoredTerms.SupplierPreferencePercent > 0 && neutralTerms.SupplierPreferencePercent == 0,
            "Standing terms did not report supplier preference.");
        // Council bond applies first, standing second, clamped to the minimum viable bond.
        game.State.Council = new FlagshipCouncilState { BondedFreight = true };
        var council = game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells);
        Check.That(council is { } withCouncil && withCouncil.Collateral == withCouncil.Units * 1 &&
            game.QuoteStanding(Banner.Meridian).CollateralPerUnit == 1,
            $"Council and standing bond order/cap was wrong: {council}.");
        game.State.Council = null;
        relation.Standing = 100;
        Check.That(game.QuoteStanding(Banner.Meridian).CollateralPerUnit == 2 &&
            game.QuoteStanding(Banner.Meridian).CollateralPerUnit >= Campaign.MinimumBondPerUnit,
            "Maximum standing dropped collateral below the minimum viable bond.");
        game.State.Council = new FlagshipCouncilState { BondedFreight = true };
        Check.That(game.QuoteStanding(Banner.Meridian).CollateralPerUnit == Campaign.MinimumBondPerUnit,
            "Council plus maximum standing did not clamp to the minimum viable bond.");
        game.State.Council = null;

        // Supplier preference changes a foreign supplier purchase quote and actual debit equally.
        foreign.Port.Stock = new(Cells: 80);
        foreign.Port.MarketStock = new(Cells: 80);
        foreign.Port.SupplySeconds = 4;
        home.Stock = new(Cells: 2);
        relation.Standing = 0;
        var neutralImport = game.QuoteFreight(Banner.Freehold, Frontier, Catalog.Home, Material.Cells);
        relation.Standing = 100;
        var importTerms = game.QuoteFreight(Banner.Freehold, Frontier, Catalog.Home, Material.Cells);
        Check.That(importTerms is { } importQuote && importQuote.PreferenceBasis > 0 &&
            neutralImport is { } neutralImportTerms && importQuote.Purchase < neutralImportTerms.Purchase,
            $"Supplier preference did not apply to import freight: neutral={neutralImport}, import={importTerms}.");
        var tax = game.TradeQuote(Frontier, Material.Cells, 4);
        Check.That(tax > 0 && game.State.Factions.First(f => f.Banner == Banner.Meridian).Credits >= 0,
            "Foreign supplier market quote broke after preference change.");

        // War overrides preference and tender eligibility; third faction stays independent.
        relation.Standing = 80;
        relation.Status = Relation.War;
        var warTerms = game.QuoteStanding(Banner.Meridian);
        Check.That(warTerms.AtWar && !warTerms.TenderEligible && warTerms.SupplierPreferencePercent == 0 &&
            game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells) is null,
            "War did not override standing preference and tender eligibility.");
        relation.Status = Relation.Neutral;
        relation.Standing = 0;
        var otherRelation = FindRelation(game, Banner.Vesper);
        var otherStanding = game.QuoteStanding(Banner.Vesper).Standing;
        Check.That(otherRelation is null || otherStanding == otherRelation.Standing,
            "Standing with one house leaked into an independent third faction.");

        // Embargo blocks freight but neutral market trades and a recovery action remain feasible.
        relation.Standing = Campaign.StandingEmbargo;
        Check.That(game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells) is null &&
            game.TradeQuote(Frontier, Material.Cells, 2) > 0, "Embargo removed all neutral trade.");
        var goodwill = game.QuoteGoodwillMission(Banner.Meridian);
        Check.That(goodwill.Blocker is null && goodwill.Gain > 0, $"Goodwill recovery unavailable under embargo: {goodwill.Blocker}");
        var creditsBefore = game.Credits;
        Check.Give(game, new SendGoodwillMission(Banner.Meridian));
        Check.That(relation.Standing > Campaign.StandingEmbargo && game.Credits < creditsBefore &&
            CouldRecover(game, relation.Standing),
            "Goodwill mission did not recover standing above the embargo threshold.");
        Check.That(game.QuoteStanding(Banner.Meridian).PreviousIncident.Length > 0 &&
            game.QuoteStanding(Banner.Meridian).NextOpportunity.Length > 0 &&
            game.StandingRecoveryAction(Banner.Meridian).Length > 0,
            "Embassy standing summary omitted incident, opportunity or recovery action.");

        // A restored signed contract keeps its accepted basis even if standing later changes.
        relation.Standing = 0;
        foreign.Port.Owner = Banner.Meridian;
        foreign.Port.Stock = new(Cells: 2);
        foreign.Port.MarketStock = new(Cells: 80);
        foreign.Port.SupplySeconds = 4;
        foreign.Port.Funds = 8000;
        home.Stock = new(Cells: 80);
        home.SupplySeconds = 18;
        game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells);
        var signedTerms = game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells);
        Check.That(signedTerms is not null, "No signed fixture quote available.");
        // Change standing before signing should change quote, not accepted terms.
        relation.Standing = 40;
        Check.That(game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells) != signedTerms,
            "Standing change did not alter the current quote.");
        relation.Standing = 0;
        var restored = Campaign.Deserialize(game.Serialize());
        Check.That(restored.QuoteStanding(Banner.Meridian).Standing == 0 &&
            restored.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells) == signedTerms,
            "Quote basis did not round-trip through save and restore.");
    }

    private static bool CouldRecover(Campaign game, int standing) => standing > Campaign.StandingEmbargo;

    public static void RelicsProductiveUse()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 2000;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Exchange | Facilities.Shipyard | Facilities.Depot | Facilities.Relay;
        home.Level = 3;
        home.Integrity = home.MaximumIntegrity;
        home.SupplySeconds = 18;
        home.Stock = new(Relics: 9, Alloy: 200, Cells: 200);
        home.Funds = 4000;
        home.Processing = new();
        game.Governance.OperationalData = 100;
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        game.Flagship.Docked = false;
        var hull = Hull.Frigate;
        Check.That(game.HullBlueprint(hull) is null, "Fixture already had a frigate blueprint.");
        var quote = game.QuoteRelicExperiment(Catalog.Home, hull);
        Check.That(quote.Blocker is null && quote.Relics == Campaign.RelicExperimentLot &&
            quote.ExchangeBid > 0 && quote.ProjectedSavings > 0 && quote.Seconds > 0,
            $"Relic experiment quote missing bid/savings/blocker detail: {quote}.");
        var overlay = game.BuildProductionOverlay(Material.Relics);
        Check.That(overlay.Downstream.Any(line => line.Contains("Experimental blueprint lab", StringComparison.Ordinal)) &&
            overlay.Downstream.Any(line => line.Contains("not production consumers", StringComparison.Ordinal)),
            "Production overlay did not distinguish actual relic consumers from collectible powers.");

        // Fork the same rare lot into sale and research.
        var fork = Campaign.Deserialize(game.Serialize());
        fork.Flagship.Docked = true;
        fork.Flagship.Sector = Catalog.Home;
        fork.Flagship.Cargo = fork.Flagship.Cargo.Add(Material.Relics, 3);
        fork.At(Catalog.Home).Port!.Stock = fork.At(Catalog.Home).Port!.Stock.Add(Material.Relics, -3);
        var cashBefore = fork.Credits;
        var sale = fork.Execute(new Exchange(Material.Relics, -3));
        Check.That(sale.Ok && fork.Credits > cashBefore && fork.ActiveRelicLab is null &&
            fork.HullBlueprint(hull) is null && fork.Flagship.Cargo.Relics == 0,
            "Sale fork did not earn cash only or accidentally created a blueprint.");

        var lab = Campaign.Deserialize(game.Serialize());
        var relicsBefore = lab.At(Catalog.Home).Port!.Stock.Relics;
        var creditsBefore = lab.Credits;
        var dataBefore = lab.Governance.OperationalData;
        Check.Give(lab, new StartRelicLab(Catalog.Home, hull));
        Check.That(lab.At(Catalog.Home).Port!.Stock.Relics == relicsBefore - Campaign.RelicExperimentLot &&
            lab.Credits == creditsBefore - Campaign.RelicExperimentFee &&
            lab.Governance.OperationalData == dataBefore - Campaign.RelicExperimentData &&
            lab.ActiveRelicLab is not null && lab.HullBlueprint(hull) is null,
            "Lab start did not reserve the lot, charge cash and data, or keep the blueprint uncompleted.");

        // Cancel returns only the unspent reserved input, not the research fee/data.
        Check.Give(lab, new CancelRelicLab(Catalog.Home));
        Check.That(lab.At(Catalog.Home).Port!.Stock.Relics == relicsBefore &&
            lab.Credits == creditsBefore - Campaign.RelicExperimentFee &&
            lab.Governance.OperationalData == dataBefore - Campaign.RelicExperimentData &&
            lab.HullBlueprint(hull) is null && lab.ActiveRelicLab is null,
            "Lab cancellation refunded spent research or failed to return the reserved lot.");

        // Complete once; save mid-run then finish exactly one run.
        var reloadedBefore = Campaign.Deserialize(lab.Serialize());
        Check.That(reloadedBefore.Credits == creditsBefore - Campaign.RelicExperimentFee &&
            reloadedBefore.Governance.OperationalData == dataBefore - Campaign.RelicExperimentData,
            "Cancelled lab spent state did not persist.");
        Check.Give(lab, new StartRelicLab(Catalog.Home, hull));
        var midRun = Campaign.Deserialize(lab.Serialize());
        Check.That(midRun.ActiveRelicLab is not null, "Active lab order did not survive save/restore.");
        Check.Tick(lab, (int)(Campaign.RelicExperimentTicks + 2 * Second));
        var bp = lab.HullBlueprint(hull);
        Check.That(bp is { IsOriginal: false, RunsRemaining: 1 } && lab.ActiveRelicLab is null,
            $"Lab completion did not grant exactly one experimental run: {bp?.RunsRemaining}.");
        var savedComplete = Campaign.Deserialize(lab.Serialize());
        Check.That(savedComplete.HullBlueprint(hull) is { RunsRemaining: 1 } && savedComplete.ActiveRelicLab is null,
            "Completed experimental run duplicated or disappeared after reload.");
        Check.Tick(savedComplete, 2 * Second);
        Check.That(savedComplete.HullBlueprint(hull) is { RunsRemaining: 1 }, "Completed lab emitted a duplicate run.");

        // Yard reservation, cancel restore and consumption exactly once.
        var yard = Campaign.Deserialize(savedComplete.Serialize());
        yard.Local.Port!.Build = null;
        yard.Of(Banner.Freehold).Credits = 0; // unfunded order can be cancelled
        yard.Local.Port.Funds = 0;
        Check.Give(yard, new QueueHull(hull, Catalog.Home));
        var project = yard.Local.Port.Build;
        Check.That(project is { Phase: YardPhase.AwaitingFunding } && yard.HullBlueprint(hull)!.RunsRemaining == 0,
            "Yard order did not reserve the experimental blueprint run.");
        Check.Give(yard, new CancelHull(Catalog.Home, project!.Id));
        Check.That(yard.Local.Port.Build is null && yard.HullBlueprint(hull)!.RunsRemaining == 1,
            "Unfunded yard cancellation did not return the reserved experimental run.");
        yard.Of(Banner.Freehold).Credits = 5000;
        yard.Local.Port.Funds = 5000;
        yard.Local.Port.Stock = new(Alloy: 200, Cells: 200);
        Check.Give(yard, new QueueHull(hull, Catalog.Home));
        Check.That(yard.Local.Port.Build is { } second && second.ReservedCopyRuns == 1 &&
            yard.HullBlueprint(hull)!.RunsRemaining == 0,
            "Second yard order did not consume the restored run.");
        Check.Tick(yard, 60 * Second);
        Check.That(yard.Local.Port.Build is null && yard.HullBlueprint(hull)!.RunsRemaining == 0 &&
            yard.Exploration.Relics.Count == 0,
            "Yard did not consume the run once or created a duplicate artifact.");
        var beforeExtra = Campaign.Deserialize(yard.Serialize());
        Check.That(beforeExtra.HullBlueprint(hull)!.RunsRemaining == 0, "Finished yard run was restored.");

        // Seed without early relic access stays unblocked and cannot start an experiment.
        var poor = Campaign.New(41703);
        Check.Park(poor, Catalog.Home);
        var poorQuote = poor.QuoteRelicExperiment(Catalog.Home, hull);
        Check.That(poorQuote.Blocker is not null, "A seed without a relic lot allowed the experimental run.");
        Check.That(ProductionOverlay.DependenciesFor(Material.Ore).Count > 0,
            "Unrelated material overlay dependencies regressed.");
    }

    private static SectorId[] FindChain(Campaign game, int length)
    {
        var parent = new Dictionary<SectorId, SectorId> { [Catalog.Home] = new(-1) };
        var depth = new Dictionary<SectorId, int> { [Catalog.Home] = 0 };
        var queue = new Queue<SectorId>();
        queue.Enqueue(Catalog.Home);
        SectorId? found = null;
        while (queue.Count > 0 && found is null)
        {
            var at = queue.Dequeue();
            foreach (var next in game.Network.Neighbors(at).ToArray().OrderBy(id => id.Value))
            {
                if (!game.Charted(next) || depth.ContainsKey(next)) continue;
                parent[next] = at;
                depth[next] = depth[at] + 1;
                if (depth[next] == length) { found = next; break; }
                queue.Enqueue(next);
            }
        }
        if (found is not { } target)
            throw new InvalidOperationException("Chart fixture lacks a charted three-hop chain from Home.");
        var path = new List<SectorId>();
        for (var at = target; at != Catalog.Home; at = parent[at]) path.Add(at);
        path.Reverse();
        return path.ToArray();
    }

    private static SectorId[] HubChainAny(SectorId[] chain) => chain;

    private static Relations? FindRelation(Campaign game, Banner banner) =>
        game.State.Diplomacy.Find(r => r.A == Banner.Freehold && r.B == banner || r.A == banner && r.B == Banner.Freehold);
}

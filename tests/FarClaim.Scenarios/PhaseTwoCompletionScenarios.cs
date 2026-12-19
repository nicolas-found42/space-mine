using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class PhaseTwoCompletionScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private static readonly SectorId Home = Catalog.Home;
    private static readonly SectorId Neighbor = Catalog.Neighbors(Catalog.Home)[0];
    private static readonly SectorId SecondNeighbor = Catalog.Neighbors(Catalog.Home)[1];

    public static void PhaseTwoCompletion()
    {
        ReliefAndEdgeLifecycle();
        TemplatesAndQualifications();
        RemainingDirectives();
        RepeatAgreements();
        ObservationReports();
        RouteRiskProtectionAndInsurance();
    }

    // ------------------------------------------------------------------ helpers

    private static void Tick(Campaign game, int seconds)
    {
        var target = game.State.Tick + seconds * Second;
        while (game.State.Tick < target)
        {
            game.Step();
            if (game.State.Tick % Second == 0) game.StepPhaseTwoSystems();
        }
    }

    private static void Advance(Campaign game, int seconds)
    {
        game.State.Tick += seconds * Second;
        game.StepPhaseTwoSystems();
    }

    private static void SetPort(Campaign game, SectorId sector, Banner owner, Facilities facilities, int integrity,
        int level, int supplySeconds, Load stock, Load market, int funds)
    {
        game.At(sector).Port = new Port
        {
            Owner = owner, Facilities = facilities, Integrity = integrity, Level = level,
            SupplySeconds = supplySeconds, Stock = stock, MarketStock = market, Funds = funds
        };
        game.At(sector).Controller = owner;
    }

    private static Ship AddShip(Campaign game, Banner banner, Hull hull, SectorId sector, int? crew = null)
    {
        var spec = Catalog.Ship(hull);
        var fit = Catalog.DefaultFit(hull);
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Banner = banner, Hull = hull,
            Name = $"{banner} {hull} {game.State.NextShip}", Sector = sector, Next = sector, Fit = fit,
            Position = Vector2.Zero, HitPoints = spec.HullPoints, Shield = Catalog.Part(fit.Shield).Rating,
            Crew = crew ?? spec.Crew, Fuel = 20, Order = Order.StandbyAt(sector)
        };
        game.State.Ships.Add(ship);
        return ship;
    }

    private static void AttachLoadedFreight(Campaign game, Ship ship, SectorId supplier, SectorId destination,
        Material material, int units, int purchase = 10, int payout = 20)
    {
        game.State.LatestFreightId++;
        var id = new FreightId(game.State.LatestFreightId);
        ship.Cargo = ship.Cargo.Add(material, units);
        ship.Freight = new FreightContract(id,
            new FreightTerms(supplier, destination, Banner.Freehold, Banner.Freehold, material, units, purchase, payout, 43),
            (game.State.Tick / Second + 600) * Second, FreightPhase.Loaded);
    }

    private static Campaign ReliefFixture(int seed = 41702)
    {
        var game = Campaign.Legacy(seed);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 5000;
        game.Governance.CharterAuthority = 100;
        var home = game.Local.Port!;
        home.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        home.Level = 3;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 80, Alloy: 60);
        home.MarketStock = new(Cells: 60);
        home.Funds = 500;
        SetPort(game, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay, 170, 1, 4,
            new(Cells: 0), default, 200);
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        return game;
    }

    private static P2ReliefObligation FindRelayObligation(out Campaign fixture)
    {
        var g = ReliefFixture();
        Tick(g, 5);
        var item = g.P2OpenObligations().FirstOrDefault(o => o.CauseKey.StartsWith("relay-cells", StringComparison.Ordinal));
        Check.That(item is not null, "Low relay stock did not create a Phase 2 relief obligation.");
        fixture = g;
        return item!;
    }

    private static Campaign TemplateBase(int seed = 41800)
    {
        var game = Campaign.Legacy(seed);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 5000;
        game.Governance.CharterAuthority = 100;
        var home = game.Local.Port!;
        home.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        home.Level = 3;
        home.SupplySeconds = 18;
        home.Stock = new(Ore: 80, Silica: 80, Ice: 80, Alloy: 80, Cells: 80);
        home.Funds = 1000;
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        return game;
    }

    private static Campaign TemplateFixture(P2TemplateKind kind, int seed = 41800)
    {
        var game = TemplateBase(seed);
        switch (kind)
        {
            case P2TemplateKind.RelayShortage:
                SetPort(game, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay, 170, 1, 4,
                    new(Cells: 0), default, 200);
                break;
            case P2TemplateKind.RivalReplacement:
                game.Of(Banner.Meridian).Losses = 2;
                break;
            case P2TemplateKind.LaneProtection:
                SetPort(game, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay, 170, 1, 8,
                    new(Cells: 0), default, 300);
                game.RecordRouteObservation(Home, Neighbor, "loss", 200);
                game.RecordRouteObservation(Home, Neighbor, "loss", 200);
                break;
            case P2TemplateKind.ProspectingConcession:
                // Every campaign already has a high-value deposit; no extra fixture is required.
                break;
            case P2TemplateKind.WarMediation:
                // Meridian and Cinder are at war in the seeded campaign.
                break;
            case P2TemplateKind.RefineryReconstruction:
                SetPort(game, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Refinery | Facilities.Relay,
                    40, 1, 8, new(Cells: 10), default, 300);
                break;
            case P2TemplateKind.RouteDevelopment:
                SetPort(game, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay | Facilities.Exchange,
                    170, 1, 8, new(Cells: 10), default, 300);
                break;
            case P2TemplateKind.SettlementRescue:
                SetPort(game, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay, 170, 1, 0,
                    new(Cells: 5), default, 100);
                game.Settlement(Neighbor).Population = 25;
                AddShip(game, Banner.Freehold, Hull.Hauler, Home);
                break;
        }
        game.P2RefreshTemplates();
        return game;
    }

    private static P2EdgeOpportunity TemplateOf(Campaign game, P2TemplateKind kind)
    {
        var item = game.P2Templates.FirstOrDefault(t => t.Template == kind);
        Check.That(item is not null, $"Template {kind} was not generated from its actual world incident.");
        return item!;
    }

    private static void BreakTemplateCondition(Campaign game, P2EdgeOpportunity item)
    {
        switch (item.Template)
        {
            case P2TemplateKind.RelayShortage:
                game.At(item.Sector).Port!.Facilities &= ~Facilities.Relay;
                break;
            case P2TemplateKind.RivalReplacement:
                if (item.Counterparty is { } rival) game.Of(rival).Losses = 0;
                break;
            case P2TemplateKind.LaneProtection:
                game.State.RouteObservations?.Clear();
                break;
            case P2TemplateKind.ProspectingConcession:
                foreach (var rock in game.At(item.Sector).Rocks) rock.Units = 0;
                game.At(item.Sector).Deposit = null;
                break;
            case P2TemplateKind.WarMediation:
                if (item.Counterparty is { } a && item.OtherBanner is { } b) SetRelation(game, a, b, Relation.Neutral);
                break;
            case P2TemplateKind.RefineryReconstruction:
                game.At(item.Sector).Port!.Facilities &= ~Facilities.Refinery;
                break;
            case P2TemplateKind.RouteDevelopment:
                game.At(item.Sector).Port = null;
                break;
            case P2TemplateKind.SettlementRescue:
                game.Settlement(item.Sector).Population = 0;
                break;
        }
    }

    private static void MakeTemplateImpossible(Campaign game, P2EdgeOpportunity item)
    {
        switch (item.Template)
        {
            case P2TemplateKind.RelayShortage:
                foreach (var sector in game.State.Sectors)
                    if (sector.Id != item.Sector && sector.Port is { } port)
                    {
                        port.Stock = port.Stock.Add(Material.Cells, -port.Stock.Cells);
                        port.MarketStock = port.MarketStock.Add(Material.Cells, -port.MarketStock.Cells);
                    }
                break;
            case P2TemplateKind.RivalReplacement:
                if (item.Counterparty is { } rival)
                    foreach (var sector in game.State.Sectors)
                        if (sector.Port is { Owner: var owner } port && owner == rival)
                            port.Facilities &= ~Facilities.Shipyard;
                break;
            case P2TemplateKind.LaneProtection:
                game.At(item.OtherSector).Port!.Owner = Banner.Cinder;
                break;
            case P2TemplateKind.ProspectingConcession:
                if (game.At(item.Sector).Port is null)
                    SetPort(game, item.Sector, Banner.Meridian, Facilities.Depot | Facilities.Relay, 170, 1, 8,
                        new(Cells: 10), default, 100);
                game.At(item.Sector).Port!.Owner = Banner.Meridian;
                game.At(item.Sector).Controller = Banner.Meridian;
                SetRelation(game, Banner.Freehold, Banner.Meridian, Relation.War);
                break;
            case P2TemplateKind.WarMediation:
                if (item.Counterparty is { } mediatorParty)
                    SetRelation(game, Banner.Freehold, mediatorParty, Relation.War);
                break;
            case P2TemplateKind.RefineryReconstruction:
                game.At(item.Sector).Port!.SupplySeconds = 0;
                break;
            case P2TemplateKind.RouteDevelopment:
                game.At(item.Sector).Port!.Owner = Banner.Meridian;
                game.At(item.Sector).Controller = Banner.Meridian;
                SetRelation(game, Banner.Freehold, Banner.Meridian, Relation.War);
                break;
            case P2TemplateKind.SettlementRescue:
                game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
                break;
        }
    }

    private static void SetRelation(Campaign game, Banner a, Banner b, Relation relation)
    {
        foreach (var entry in game.State.Diplomacy)
            if ((entry.A == a && entry.B == b) || (entry.A == b && entry.B == a))
            {
                entry.Status = relation;
                entry.ChangedAt = game.State.Tick;
                return;
            }
    }

    // ------------------------------------------------------------------ 2A

    private static void ReliefAndEdgeLifecycle()
    {
        var item = FindRelayObligation(out var game);
        var initialCredits = game.Credits;
        var home = game.Local.Port!;
        var destPort = game.At(Neighbor).Port!;
        var homeCells = home.Stock.Cells;
        var quote = game.P2QuoteObligation(item.Id);
        Check.That(quote.Blocker is null && quote.UnitsAvailable >= 5 && quote.Revision == item.Revision &&
            quote.Payer.Contains("Freehold", StringComparison.Ordinal) &&
            quote.CancellationRule.Contains("cancellation", StringComparison.OrdinalIgnoreCase) &&
            game.Credits == initialCredits && home.Stock.Cells == homeCells && destPort.Stock.Cells == 0,
            "Obligation quote was blocked or changed stock/credit before acceptance.");

        var carrierA = AddShip(game, Banner.Freehold, Hull.Hauler, Home);
        var carrierB = AddShip(game, Banner.Freehold, Hull.Hauler, Home);

        // Two carriers compete for one shortfall: reservations add up to exactly Units and pay once per tonne.
        var firstUnits = Math.Min(4, quote.UnitsAvailable);
        var freshA = game.P2QuoteObligation(item.Id);
        Check.That(game.P2AcceptObligation(item.Id, freshA.Revision, firstUnits, freshA.QuotedTick, carrierA.Id).Ok,
            "First carrier could not accept a fresh obligation quote.");
        Check.That(game.Credits == initialCredits - firstUnits * item.RewardPerUnit &&
            item.UnitsReserved == firstUnits && item.HeldCredits == firstUnits * item.RewardPerUnit,
            "Acceptance did not hold one payment per reserved tonne.");
        Check.That(!game.P2AcceptObligation(item.Id, freshA.Revision, 1, freshA.QuotedTick, carrierB.Id).Ok &&
            game.Credits == initialCredits - firstUnits * item.RewardPerUnit,
            "A stale quote displaced the accepted reservation or charged twice.");

        // A late quote cannot displace the winner or reserve more than the remaining shortfall.
        Tick(game, 11);
        Check.That(!game.P2AcceptObligation(item.Id, item.Revision, 1, freshA.QuotedTick, carrierB.Id).Ok,
            "A late quote was accepted eleven seconds after quoting.");
        var freshB = game.P2QuoteObligation(item.Id);
        var rest = freshB.UnitsAvailable;
        Check.That(rest > 0 && game.P2AcceptObligation(item.Id, freshB.Revision, rest, freshB.QuotedTick, carrierB.Id).Ok,
            "Second carrier could not take the remaining unreserved shortfall.");
        Check.That(item.UnitsReserved == item.Units && item.HeldCredits == item.Units * item.RewardPerUnit &&
            game.P2QuoteObligation(item.Id).UnitsAvailable == 0 &&
            !game.P2AcceptObligation(item.Id, item.Revision, 1, game.P2QuoteObligation(item.Id).QuotedTick, carrierA.Id).Ok,
            "Two carriers over-reserved or paid the single shortfall twice.");
        Check.That(item.UnitsReserved <= item.Units, "Reservations exceeded the shortfall.");

        // Verified delivery settles the accepted obligation exactly once.
        var deliverUnits = Math.Min(2, item.UnitsReserved);
        var beforeDeliverCredits = game.Credits;
        var beforeHeld = item.HeldCredits;
        var activeCarrier = AddShip(game, Banner.Freehold, Hull.Hauler, Neighbor);
        AttachLoadedFreight(game, activeCarrier, Home, Neighbor, Material.Cells, deliverUnits);
        Check.That(game.P2CompleteSafeManifestArrival(activeCarrier.Id).Ok,
            "Loaded carrier could not complete its verified arrival at the beneficiary.");
        game.StepPhaseTwoSystems();
        Check.That(item.UnitsFilled == deliverUnits && item.UnitsReserved == firstUnits + rest - deliverUnits &&
            item.HeldCredits == beforeHeld - deliverUnits * item.RewardPerUnit &&
            game.Credits == beforeDeliverCredits + deliverUnits * item.RewardPerUnit + 20,
            "A verified delivery did not settle one payment per delivered tonne exactly once.");

        // A guaranteed loaded load pays the agreed cancellation cost and releases the rest of the hold once.
        var reservedForGuarantee = item.UnitsReserved;
        Check.That(reservedForGuarantee > 0, "Fixture expected an accepted balance to guarantee.");
        carrierB.Cargo = carrierB.Cargo.Add(Material.Cells, reservedForGuarantee);
        Check.That(game.P2MarkGuaranteedLoaded(item.Id, carrierB.Id).Ok && item.Guaranteed && item.Loaded &&
            item.Status == P2ObligationStatus.Guaranteed, "Guaranteed loaded rule was not recorded.");
        var creditsBeforeChange = game.Credits;
        var heldBeforeChange = item.HeldCredits;
        var cargoBeforeChange = carrierB.Cargo.Cells;
        Check.That(game.P2SponsorChangeCourse(item.Id).Ok, "Sponsor could not change course on a guaranteed load.");
        Check.That(item.Status == P2ObligationStatus.Cancelled && item.ReleaseCause == P2ReleaseCause.SponsorChangedCourse &&
            item.HeldCredits == 0 && game.Credits == creditsBeforeChange + heldBeforeChange &&
            carrierB.Cargo.Cells == cargoBeforeChange && !game.P2SponsorChangeCourse(item.Id).Ok,
            "Guaranteed cancellation did not pay the rule once, keep cargo aboard or preserve credits.");

        // Charter Office distinguishes active obligations and exposes payer/why/time/alternatives/disruption/link.
        var item2 = FindRelayObligation(out var game2);
        var q2 = game2.P2QuoteObligation(item2.Id);
        Check.That(game2.P2AcceptObligation(item2.Id, q2.Revision, Math.Min(2, q2.UnitsAvailable), q2.QuotedTick).Ok,
            "Charter fixture acceptance failed.");
        var rows = game2.P2CharterOffice();
        var activeRow = rows.FirstOrDefault(r => r.Kind == "Active" && r.Id == item2.Id);
        Check.That(activeRow != default && activeRow.WhoPays.Contains("Freehold", StringComparison.Ordinal) &&
            activeRow.WhyNow.Length > 0 && activeRow.TimeRemainingSeconds >= 0 && activeRow.Alternatives.Length > 0 &&
            activeRow.Disruption.Contains("Hold", StringComparison.Ordinal) &&
            (activeRow.Link.StartsWith("obligation:", StringComparison.Ordinal) ||
                activeRow.Link.StartsWith("shipment:", StringComparison.Ordinal)),
            "Charter Office active obligation row did not distinguish payer, why, time, alternatives and disruption.");
        var charter = game2.P2CharterOffice();
        Check.That(charter.Where(r => r.Kind == "Active").Count() <= 4 &&
            charter.Where(r => r.Kind == "Active").All(r => r.WhoPays.Length > 0 && r.WhyNow.Length > 0 &&
                r.TimeRemainingSeconds >= 0 && r.Alternatives.Length > 0 && r.Disruption.Length > 0 && r.Link.Length > 0),
            "Charter Office active obligation rows were stacked or incomplete.");

        // Capture releases the hold exactly once and survives a save interruption.
        var item3 = FindRelayObligation(out var game3);
        var q3 = game3.P2QuoteObligation(item3.Id);
        Check.That(game3.P2AcceptObligation(item3.Id, q3.Revision, Math.Min(3, q3.UnitsAvailable), q3.QuotedTick).Ok,
            "Capture fixture acceptance failed.");
        var creditsAfterAccept3 = game3.Credits;
        var heldBeforeCapture3 = item3.HeldCredits;
        game3.At(Neighbor).Port!.Owner = Banner.Cinder;
        game3.StepPhaseTwoSystems();
        Check.That(item3.Status == P2ObligationStatus.Released && item3.ReleaseCause == P2ReleaseCause.Capture &&
            item3.HeldCredits == 0 && game3.Credits == creditsAfterAccept3 + heldBeforeCapture3,
            "Capture did not release the accepted hold exactly once.");
        var creditsAfterCapture = game3.Credits;
        game3.StepPhaseTwoSystems();
        Check.That(game3.Credits == creditsAfterCapture && item3.HeldCredits == 0, "Capture released the hold twice.");

        // Save interruption: restore in the middle of a hold and release once.
        var item4 = FindRelayObligation(out var game4);
        var q4 = game4.P2QuoteObligation(item4.Id);
        Check.That(game4.P2AcceptObligation(item4.Id, q4.Revision, Math.Min(2, q4.UnitsAvailable), q4.QuotedTick).Ok,
            "Save interruption fixture acceptance failed.");
        var saved = Campaign.Deserialize(game4.Serialize());
        var restoredItem = saved.P2FindObligation(item4.Id)!;
        Check.That(Campaign.ValidPhaseTwoSystems(saved.State) && restoredItem.Status == P2ObligationStatus.Accepted &&
            restoredItem.HeldCredits > 0, "Accepted obligation did not survive save and restore.");
        var heldBeforeRestoreCancel = restoredItem.HeldCredits;
        var creditsBeforeRestoreCancel = saved.Credits;
        var restoreCancel = saved.P2CancelObligation(item4.Id);
        Check.That(restoreCancel.Ok && saved.P2FindObligation(item4.Id) is { Status: P2ObligationStatus.Cancelled, HeldCredits: 0 } &&
            saved.Credits == creditsBeforeRestoreCancel + heldBeforeRestoreCancel,
            "Restored obligation could not release its hold once.");
        var afterRestoreCancel = saved.Credits;
        Check.That(!saved.P2CancelObligation(item4.Id).Ok && saved.Credits == afterRestoreCancel,
            "Cancelling a restored obligation released the hold twice.");

        // Damaged stock releases accepted holds once.
        var item5 = FindRelayObligation(out var game5);
        var q5 = game5.P2QuoteObligation(item5.Id);
        Check.That(game5.P2AcceptObligation(item5.Id, q5.Revision, Math.Min(2, q5.UnitsAvailable), q5.QuotedTick).Ok,
            "Damaged stock fixture acceptance failed.");
        game5.At(Neighbor).Port!.Stock = new(Cells: 6);
        var creditsBeforeDamage = game5.Credits;
        var heldBeforeDamage = item5.HeldCredits;
        Check.That(game5.P2ReportDamagedStock(Neighbor, Material.Cells, 2).Ok, "Damaged stock report failed.");
        Check.That(game5.At(Neighbor).Port!.Stock.Cells == 4 && item5.Status == P2ObligationStatus.Released &&
            item5.ReleaseCause == P2ReleaseCause.DamagedStock && item5.HeldCredits == 0 &&
            game5.Credits == creditsBeforeDamage + heldBeforeDamage,
            "Damaged stock did not refund the full held sponsor funds exactly once.");

        // Exact-deadline arrival settles before expiry at the same tick.
        var item6 = FindRelayObligation(out var game6);
        var q6 = game6.P2QuoteObligation(item6.Id);
        Check.That(game6.P2AcceptObligation(item6.Id, q6.Revision, 2, q6.QuotedTick).Ok, "Deadline fixture acceptance failed.");
        item6.DeadlineTick = game6.State.Tick + 2 * Second;
        Tick(game6, 2); // reaches the exact deadline tick and still stays accepted
        Check.That(item6.Status is P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed &&
            game6.State.Tick == item6.DeadlineTick, "Accepted load expired before its exact-deadline arrival.");
        var exactCarrier = AddShip(game6, Banner.Freehold, Hull.Hauler, Neighbor);
        AttachLoadedFreight(game6, exactCarrier, Home, Neighbor, Material.Cells, 2);
        var exactArrival = game6.P2CompleteSafeManifestArrival(exactCarrier.Id);
        Check.That(exactArrival.Ok, $"Exact-deadline delivery failed: {exactArrival.Message}");
        game6.StepPhaseTwoSystems();
        Check.That(item6.Status is P2ObligationStatus.Accepted or P2ObligationStatus.Filled &&
            item6.UnitsFilled == 2 && item6.UnitsReserved == 0 && item6.HeldCredits == 0,
            $"An exact-deadline arrival was not paid before expiry (status {item6.Status}, filled {item6.UnitsFilled}, held {item6.HeldCredits}).");

        // Rival capable carrier resolves an unaccepted obligation with real travel and cost.
        var rivalGame = ReliefFixture(41706);
        Tick(rivalGame, 5);
        var rivalItem = rivalGame.P2OpenObligations().First(o => o.CauseKey.StartsWith("relay-cells", StringComparison.Ordinal));
        var rivalCarrier = AddShip(rivalGame, Banner.Meridian, Hull.Hauler, SecondNeighbor);
        rivalGame.Local.Port!.MarketStock = new(Cells: 60);
        var rivalCredits = rivalGame.Of(Banner.Meridian).Credits;
        var marketBefore = rivalGame.Local.Port.MarketStock.Cells;
        var freeholdBeforeRival = rivalGame.Credits;
        var dispatch = rivalGame.P2DispatchRivalRelief(rivalItem.Id);
        Check.That(dispatch.Ok, $"Rival relief did not dispatch: {dispatch.Message}");
        var job = rivalGame.P2RivalJobs().Single();
        Check.That(job.Cost > 0 && rivalGame.Of(Banner.Meridian).Credits == rivalCredits - job.Cost &&
            rivalGame.Local.Port.MarketStock.Cells == marketBefore - job.Units && rivalCarrier.Cargo.Cells == job.Units,
            $"Rival relief did not charge real cost or reserve supplier stock: {dispatch.Message}");
        Check.That(!rivalGame.P2DispatchRivalRelief(rivalItem.Id).Ok, "Rival relief dispatched twice for one episode.");
        var travelSeconds = (int)Math.Ceiling(Math.Max(0, job.DeliveryTick - rivalGame.State.Tick) / (double)Second) + 2;
        Tick(rivalGame, Math.Max(6, travelSeconds));
        var carrierState = rivalGame.Find(rivalCarrier.Id) is { } cs ? $"{cs.Alive}/{cs.Cargo.Cells}/{cs.Sector}" : "missing";
        Check.That(job.Phase == P2RivalPhase.Done && rivalGame.At(Neighbor).Port!.Stock.Cells > 0 &&
            rivalItem.Status == P2ObligationStatus.Solved && rivalItem.Solver!.Contains("Meridian", StringComparison.Ordinal) &&
            rivalGame.Credits == freeholdBeforeRival,
            $"Rival relief did not arrive after real travel or solve the unaccepted opportunity (phase {job.Phase}, dest {rivalGame.At(Neighbor).Port!.Stock.Cells}, status {rivalItem.Status}, solver {rivalItem.Solver}, freehold {rivalGame.Credits}/{freeholdBeforeRival}, note {job.Note}, carrier {carrierState}).");

        // Quiet period and reopen threshold: no new offer for the same cause until time has passed.
        rivalGame.At(Neighbor).Port!.Stock = new(Cells: 0);
        rivalItem.ClosedTick = rivalGame.State.Tick;
        rivalItem.Status = P2ObligationStatus.Solved;
        rivalGame.State.P2LastReliefScanTick = 0;
        rivalGame.P2ScanReliefOffers();
        var countAfterSolve = rivalGame.State.P2Obligations!.Count(o => o.CauseKey.StartsWith("relay-cells", StringComparison.Ordinal));
        Tick(rivalGame, 31);
        Check.That(rivalGame.State.P2Obligations!.Count(o => o.CauseKey.StartsWith("relay-cells", StringComparison.Ordinal)) >
            countAfterSolve && rivalGame.State.P2Obligations!.Where(o => o.CauseKey.StartsWith("relay-cells", StringComparison.Ordinal))
                .Any(o => o.Episode > rivalItem.Episode),
            "Quiet period did not hold or renewed need did not reopen with a new episode.");
    }

    // ------------------------------------------------------------------ 2B

    private static void TemplatesAndQualifications()
    {
        foreach (var kind in Enum.GetValues<P2TemplateKind>())
        {
            var unmet = TemplateFixture(kind);
            var item = TemplateOf(unmet, kind);
            var quote = unmet.P2QuoteTemplate(item.Id);
            Check.That(item.Status == P2TemplateStatus.Unmet && quote.Eligible && quote.Blocker is null &&
                quote.Reasons.Contains("Eligible", StringComparison.Ordinal),
                $"{kind} did not present an eligible unmet opportunity: {quote.Blocker}");

            var creditsBeforeAccept = unmet.Of(item.Payer).Credits;
            var accept = unmet.P2AcceptTemplate(item.Id, item.Revision);
            Check.That(accept.Ok && item.Status == P2TemplateStatus.Active && item.HeldCredits == item.FundingRequired &&
                unmet.Of(item.Payer).Credits == creditsBeforeAccept - item.FundingRequired,
                $"{kind} did not become active with its funding held: {accept.Message}");
            var quoteActive = unmet.P2QuoteTemplate(item.Id);
            Check.That(!quoteActive.Eligible && quoteActive.Blocker is not null, $"{kind} active case remained eligible.");

            var rival = unmet.P2RivalResolveTemplate(item.Id);
            Check.That(rival.Ok && item.Status == P2TemplateStatus.Solved && item.HeldCredits == 0 &&
                unmet.Of(item.Payer).Credits == creditsBeforeAccept && item.Solver == "Rival",
                $"{kind} rival resolve did not solve and refund exactly: {rival.Message}");

            var obsolete = TemplateFixture(kind, 41801);
            var obsoleteItem = TemplateOf(obsolete, kind);
            BreakTemplateCondition(obsolete, obsoleteItem);
            obsolete.P2RefreshTemplates();
            Check.That(obsoleteItem.Status == P2TemplateStatus.Obsolete,
                $"{kind} obsolete case became {obsoleteItem.Status} instead of Obsolete.");

            var unfunded = TemplateFixture(kind, 41802);
            var unfundedItem = TemplateOf(unfunded, kind);
            unfunded.Of(unfundedItem.Payer).Credits = 0;
            unfunded.P2RefreshTemplates();
            Check.That(unfundedItem.Status == P2TemplateStatus.Unfunded &&
                unfunded.P2QuoteTemplate(unfundedItem.Id).Blocker is not null,
                $"{kind} unfunded case became {unfundedItem.Status}");

            var impossible = TemplateFixture(kind, 41803);
            var impossibleItem = TemplateOf(impossible, kind);
            MakeTemplateImpossible(impossible, impossibleItem);
            impossible.P2RefreshTemplates();
            Check.That(impossibleItem.Status == P2TemplateStatus.Impossible,
                $"{kind} impossible case became {impossibleItem.Status} ({impossibleItem.EligibilityBlocker}).");
        }

        // Actual completion of a template pays once; active work is not auto-paid.
        var solvedGame = TemplateFixture(P2TemplateKind.RelayShortage, 41804);
        var solvedItem = TemplateOf(solvedGame, P2TemplateKind.RelayShortage);
        Check.That(solvedGame.P2AcceptTemplate(solvedItem.Id, solvedItem.Revision).Ok, "Template solve fixture did not accept.");
        var held = solvedItem.HeldCredits;
        var creditsBeforeSettle = solvedGame.Credits;
        solvedGame.At(solvedItem.Sector).Port!.Stock = new(Cells: 20);
        var settle = solvedGame.P2SettleTemplate(solvedItem.Id);
        Check.That(settle.Ok && solvedItem.Status == P2TemplateStatus.Solved && solvedItem.HeldCredits == 0 &&
            solvedGame.Credits == creditsBeforeSettle + held,
            $"Completed template did not pay once: {settle.Message}");

        // Accepted work grants a branch privilege only while obligations are met; cure restores temporary duty.
        var qualGame = TemplateFixture(P2TemplateKind.RelayShortage, 41805);
        var qualItem = TemplateOf(qualGame, P2TemplateKind.RelayShortage);
        Check.That(qualGame.P2AcceptTemplate(qualItem.Id, qualItem.Revision).Ok &&
            qualGame.P2HasBranchQualification(Branch.Transit),
            "Accepted branch opportunity did not grant temporary qualification.");
        qualItem.DeadlineTick = qualGame.State.Tick - 1;
        qualGame.StepPhaseTwoSystems();
        var qual = qualGame.State.P2Qualifications?.Find(q => q.Branch == Branch.Transit);
        Check.That(qual is { Status: BranchPrivilegeStatus.Suspended } && !qualGame.P2HasBranchQualification(Branch.Transit),
            "Missed continuing obligation did not suspend the privilege.");
        var cure = qualGame.P2CureBranchQualification(Branch.Transit);
        Check.That(cure.Ok && qualGame.P2HasBranchQualification(Branch.Transit),
            $"Cure did not restore temporary duty: {cure.Message}");
        Check.That(qualGame.P2ExitBranchQualification(Branch.Transit).Ok && !qualGame.P2HasBranchQualification(Branch.Transit) &&
            qualGame.CompanySummary(Branch.Transit).VerifiedServices >= 0,
            "Orderly exit did not end privilege without touching the record.");

        // Ordinary freight receipts create a real Transit branch record and a premium offer.
        var branchGame = TemplateBase(41806);
        SetPort(branchGame, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 0), default, 200);
        var hauler = AddShip(branchGame, Banner.Freehold, Hull.Hauler, Neighbor);
        AttachLoadedFreight(branchGame, hauler, Home, Neighbor, Material.Cells, 3);
        Check.That(branchGame.P2CompleteSafeManifestArrival(hauler.Id).Ok &&
            branchGame.CompanySummary(Branch.Transit).VerifiedServices >= 1,
            "Real freight receipt did not create the Transit branch record.");
        var branchOffer = branchGame.P2QuoteBranchQualification(Branch.Transit);
        Check.That(branchOffer.Eligible && branchOffer.EligibilityReasons.Contains("verified", StringComparison.Ordinal) &&
            branchOffer.RefusalReasons.Length == 0, $"Qualification did not cite real evidence: {branchOffer.Blocker}");
        Check.That(branchGame.P2ClaimBranchQualification(Branch.Transit).Ok &&
            branchGame.P2HasBranchQualification(Branch.Transit), "Qualified branch privilege was not active.");
        Check.That(branchGame.P2DeclinePremiumOffer(Branch.Transit).Ok &&
            branchGame.CompanySummary(Branch.Transit).VerifiedServices >= 1 &&
            branchGame.P2QuotePremiumOffer(Branch.Transit).Declined,
            "Declining the premium offer confiscated the earned branch record.");
        Check.That(!branchGame.P2DeclineBranchQualification(Branch.Transit).Ok, "Active privilege was declined instead of exited.");
        Check.That(branchGame.P2ExitBranchQualification(Branch.Transit).Ok &&
            branchGame.CompanySummary(Branch.Transit).VerifiedServices >= 1,
            "Orderly exit removed the earned record.");
        var premium = branchGame.P2OfferPremiumTemplate(Branch.Transit);
        Check.That(premium.Ok, $"Premium branch offer failed: {premium.Message}");
        var premiumTemplate = branchGame.State.P2Templates?.FirstOrDefault(t => t.PrivilegeBranch == Branch.Transit);
        Check.That(premiumTemplate is not null, "Premium offer did not create or reuse a template opportunity.");
        var recordBeforeDecline = branchGame.CompanySummary(Branch.Transit).VerifiedServices;
        Check.That(branchGame.P2DeclineTemplate(premiumTemplate!.Id).Ok &&
            branchGame.CompanySummary(Branch.Transit).VerifiedServices == recordBeforeDecline,
            "Declining the premium template confiscated earned rewards.");
        var rivalResolve = branchGame.P2RivalResolveTemplate(premiumTemplate.Id);
        Check.That(rivalResolve.Ok && premiumTemplate.Status == P2TemplateStatus.Solved && premiumTemplate.Solver == "Rival" &&
            branchGame.CompanySummary(Branch.Transit).VerifiedServices == recordBeforeDecline,
            $"Rival did not resolve the declined condition or altered rewards: {rivalResolve.Message}");
    }

    // ------------------------------------------------------------------ 2C

    private static void RemainingDirectives()
    {
        // Emergency Overclock: finite work-rate, extra inputs, wear and loyalty, stopped yard no progress.
        var oc = TemplateBase(41900);
        var home = oc.Local.Port!;
        home.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        home.Level = 2;
        home.Stock = new(Ore: 80, Silica: 80, Ice: 80, Alloy: 80, Cells: 80);
        home.Funds = 5000;
        Check.That(oc.Execute(new Commission(Hull.Hauler, Catalog.Home)).Ok, "Overclock fixture could not queue a hull.");
        Check.That(home.Build is { Phase: YardPhase.Building }, "Queued hull did not enter building.");
        Check.Give(oc, new RecruitOfficer("Chief", OfficerRole.StationChief, OfficerTrait.ChiefMetallurgist));
        var chief = oc.Governance.Officers.Last();
        chief.AssignedSector = Catalog.Home;
        var loyaltyBefore = chief.Loyalty;
        var alloyBefore = home.Stock.Alloy;
        var cellsBefore = home.Stock.Cells;
        var authorityBefore = oc.Governance.CharterAuthority;
        oc.Governance.CharterAuthority = 100;
        authorityBefore = oc.Governance.CharterAuthority;
        var ocQuote = oc.P2QuoteOverclock(Catalog.Home);
        Check.That(ocQuote.Blocker is null && ocQuote.WorkPerSecond > 0 && ocQuote.Wear > 0 && ocQuote.LoyaltyPenalty > 0,
            $"Overclock quote blocked: {ocQuote.Blocker}");
        Check.That(oc.P2IssueOverclock(Catalog.Home).Ok, "Overclock issue failed.");
        Check.That(home.Stock.Alloy == alloyBefore - 2 && home.Stock.Cells == cellsBefore - 1 &&
            oc.Governance.CharterAuthority == authorityBefore - Campaign.DirectiveAuthorityCost &&
            chief.Loyalty == loyaltyBefore - ocQuote.LoyaltyPenalty,
            "Overclock did not consume extra inputs, authority and chief loyalty.");
        var workAtStart = home.Build!.Work;
        oc.StepPhaseTwoSystems();
        Check.That(home.Build.Work >= workAtStart + ocQuote.WorkPerSecond, "Overclock did not add finite work-rate progress.");
        var workAfterBonus = home.Build.Work;
        oc.At(Catalog.Home).HostileSeconds = 1;
        oc.StepPhaseTwoSystems();
        Check.That(home.Build.Work == workAfterBonus && oc.State.P2Overclocks!.Last().Note!.Contains("Stopped", StringComparison.Ordinal),
            "A stopped yard made overclock progress.");
        Check.That(oc.P2QuoteOverclock(Catalog.Home).Blocker!.Contains("stopped", StringComparison.OrdinalIgnoreCase),
            "Stopped yard still quoted an overclock.");
        oc.At(Catalog.Home).HostileSeconds = 0;
        oc.State.P2Overclocks!.Last().EndTick = oc.State.Tick;
        oc.StepPhaseTwoSystems();
        Check.That(!oc.State.P2Overclocks!.Last().Active, "Finite overclock run did not end.");
        var ocRestored = Campaign.Deserialize(oc.Serialize());
        Check.That(Campaign.ValidPhaseTwoSystems(ocRestored.State) && ocRestored.State.P2Overclocks!.Last().Wear == ocQuote.Wear,
            "Overclock state did not survive save and restore.");
        var noInput = TemplateBase(41901);
        noInput.Local.Port!.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        noInput.Local.Port!.Stock = new(Ore: 80, Silica: 80, Ice: 80, Alloy: 80, Cells: 80);
        noInput.Local.Port!.Funds = 5000;
        Check.That(noInput.Execute(new Commission(Hull.Hauler, Catalog.Home)).Ok &&
            noInput.Local.Port!.Build is { Phase: YardPhase.Building }, "No-input overclock fixture failed.");
        noInput.Local.Port!.Stock = default; // drain the extra inputs after the build has started
        noInput.Governance.CharterAuthority = 100;
        var authBeforeFail = noInput.Governance.CharterAuthority;
        Check.That(noInput.P2QuoteOverclock(Catalog.Home).Blocker!.Contains("2 Alloy", StringComparison.Ordinal) &&
            !noInput.P2IssueOverclock(Catalog.Home).Ok && noInput.Governance.CharterAuthority == authBeforeFail,
            "Failed overclock preflight spent authority or ignored missing inputs.");

        // Deep Scan Sweep: blocked chain refuses, paid/scout chain scans the target.
        var scan = TemplateBase(41902);
        scan.Of(Banner.Freehold).Credits = 0;
        scan.Governance.CharterAuthority = 100;
        foreach (var sector in scan.State.Sectors)
            if (sector.Port is { } p) p.Facilities &= ~Catalog.Flag(Facility.Relay);
        scan.State.ScoutReports?.Clear();
        var target = Neighbor;
        foreach (var rock in scan.At(target).Rocks) rock.Scanned = false;
        var scanQuote = scan.P2QuoteDeepScan(target);
        var authBeforeScan = scan.Governance.CharterAuthority;
        Check.That(scanQuote.Blocker is not null && scanQuote.Method == "blocked" &&
            !scan.P2IssueDeepScan(target).Ok && scan.Governance.CharterAuthority == authBeforeScan &&
            scan.At(target).Rocks.All(r => !r.Scanned) && (scan.State.Progress.SurveyMask & (1 << target.Value)) == 0,
            "A blocked Deep-Scan Sweep refreshed the target or spent authority.");
        scan.Of(Banner.Freehold).Credits = 500;
        var scanPaid = scan.P2QuoteDeepScan(target);
        Check.That(scanPaid.Blocker is null && scanPaid.Method is "probe" or "kit" &&
            scan.P2IssueDeepScan(target).Ok && scan.Governance.CharterAuthority < authBeforeScan &&
            scan.At(target).Rocks.All(r => r.Scanned) && (scan.State.Progress.SurveyMask & (1 << target.Value)) != 0,
            $"Paid Deep-Scan Sweep did not reveal seams: {scanPaid.Blocker}");
        var scout = TemplateBase(41903);
        scout.Governance.CharterAuthority = 100;
        foreach (var sector in scout.State.Sectors)
            if (sector.Port is { } sp) sp.Facilities &= ~Catalog.Flag(Facility.Relay);
        scout.State.ScoutReports ??= [];
        scout.State.ScoutReports.Add(new ScoutReport { Sector = Neighbor, Tick = scout.State.Tick, Confidence = 90, Method = "scout" });
        var scoutQuote = scout.P2QuoteDeepScan(Neighbor);
        Check.That(scoutQuote.Blocker is null && scoutQuote.Method == "scout" && scoutQuote.Cost == 0,
            $"Scout observation chain was not accepted: {scoutQuote.Blocker}");

        // Emergency Mobilization: partial accepted, military reprioritized, civilian displaced and restored,
        // signed foreign commitments preserved, recruitment priority.
        var mob = TemplateBase(41904);
        var homePort = mob.Local.Port!;
        homePort.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        homePort.Level = 2;
        homePort.Stock = new(Ore: 80, Silica: 80, Ice: 80, Alloy: 80, Cells: 80);
        homePort.Funds = 5000;
        Check.That(mob.Execute(new Commission(Hull.Escort, Catalog.Home)).Ok && homePort.Build is { Phase: YardPhase.Building },
            "Mobilization fixture could not queue a military hull.");
        SetPort(mob, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay | Facilities.Shipyard, 170, 1, 10,
            new(Alloy: 80, Cells: 80), default, 5000);
        Check.That(mob.Execute(new Commission(Hull.Hauler, Neighbor)).Ok && mob.At(Neighbor).Port!.Build is { Phase: YardPhase.Building },
            "Mobilization fixture could not queue a civilian hull.");
        SetPort(mob, SecondNeighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard,
            170, 2, 10, new(Alloy: 80, Cells: 80), default, 5000);
        Check.Give(mob, new OrderCommission(SecondNeighbor, Hull.Hauler, Banner.Meridian));
        Check.That(mob.Execute(new Commission(Hull.Escort, SecondNeighbor)).Ok &&
            mob.At(SecondNeighbor).Port!.Build is { Phase: YardPhase.Building },
            "Mobilization fixture could not queue the committed military hull.");
        var under = AddShip(mob, Banner.Freehold, Hull.Hauler, Catalog.Home, crew: 0);
        mob.Governance.CharterAuthority = 100;
        var mobQuote = mob.P2QuoteMobilization();
        Check.That(mobQuote.Eligible && mobQuote.Blocker is null && mobQuote.MilitarySectors.Contains(Catalog.Home.Value) &&
            mobQuote.RefusedSectors.Contains(SecondNeighbor.Value) && mobQuote.DisplacedCount >= 1 &&
            mobQuote.PreservedCommitment && mobQuote.DisplacedDescription!.Contains("Hauler", StringComparison.Ordinal),
            $"Mobilization quote incomplete: {mobQuote.Blocker}");
        var mobAuth = mob.Governance.CharterAuthority;
        var mobIssue = mob.P2IssueMobilization();
        Check.That(mobIssue.Ok && mob.Governance.CharterAuthority == mobAuth - Campaign.DirectiveAuthorityCost,
            $"Mobilization issue failed: {mobIssue.Message}");
        var displacedProject = mob.At(Neighbor).Port!.Build;
        Check.That(displacedProject is null, "Civilian work was not displaced by mobilization.");
        var militaryWork = homePort.Build!.Work;
        var crewBefore = under.Crew;
        mob.StepPhaseTwoSystems();
        Check.That(homePort.Build.Work >= militaryWork + 10 && under.Crew == crewBefore + 1 &&
            mob.At(SecondNeighbor).Port!.Build is not null && mob.At(Neighbor).Port!.Build is null,
            "Mobilization did not reprioritize military work, recruitment or preserve the signed commitment.");
        var run = mob.State.P2Mobilizations!.Last();
        var savedCivilianId = run.Displaced!.Single().ProjectId;
        run.EndTick = mob.State.Tick;
        mob.StepPhaseTwoSystems();
        var restoredBuild = mob.At(Neighbor).Port!.Build;
        Check.That(!run.Active && restoredBuild is not null &&
            restoredBuild.Id == savedCivilianId && restoredBuild.Hull == Hull.Hauler,
            "Mobilization did not restore displaced civilian work after the priority window.");
        var noMil = TemplateBase(41905);
        SetPort(noMil, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay | Facilities.Shipyard, 170, 1, 10,
            new(Alloy: 80, Cells: 80), default, 5000);
        Check.That(noMil.Execute(new Commission(Hull.Hauler, Neighbor)).Ok, "No-military fixture could not queue civilian work.");
        noMil.Governance.CharterAuthority = 100;
        var noMilAuth = noMil.Governance.CharterAuthority;
        Check.That(noMil.P2QuoteMobilization().Blocker!.Contains("No uncommitted military", StringComparison.Ordinal) &&
            !noMil.P2IssueMobilization().Ok && noMil.Governance.CharterAuthority == noMilAuth,
            "Failed mobilization did not reject or spent authority.");

        // Strategic Reserve Release: named amount/ports/time, draw and return unused balance.
        var reserve = TemplateBase(41906);
        var resHome = reserve.Local.Port!;
        resHome.Stock = new(Alloy: 20);
        SetPort(reserve, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Alloy: 0), default, 200);
        reserve.Governance.CharterAuthority = 100;
        var resAuth = reserve.Governance.CharterAuthority;
        var resQuote = reserve.P2QuoteReserveRelease(Catalog.Home, Material.Alloy, 10, 20);
        Check.That(resQuote.Blocker is null && resQuote.Units == 10 && resQuote.Seconds == 20,
            $"Reserve release quote blocked: {resQuote.Blocker}");
        Check.That(reserve.P2ReleaseStrategicReserve(Catalog.Home, Material.Alloy, 10, 20).Ok &&
            reserve.Governance.CharterAuthority == resAuth - Campaign.DirectiveAuthorityCost &&
            resHome.Stock.Alloy == 10, "Reserve release did not authorise the named amount or spend authority once.");
        var release = reserve.State.P2ReserveReleases!.Last();
        Check.That(release.EndTick - release.StartTick == 20L * Second &&
            reserve.P2DrawReserve(release.Id, Neighbor, 4).Ok && reserve.At(Neighbor).Port!.Stock.Alloy == 4 &&
            !reserve.P2DrawReserve(release.Id, Neighbor, 7).Ok && release.EndTick - reserve.State.Tick > 0,
            "Reserve draw exceeded the named authorised amount, window or failed to deliver stock.");
        release.EndTick = reserve.State.Tick; // close the limited-time window
        reserve.StepPhaseTwoSystems();
        Check.That(!release.Active && reserve.Local.Port!.Stock.Alloy == 16 &&
            reserve.At(Neighbor).Port!.Stock.Alloy == 4,
            $"Unused reserve did not return to its origin port (origin {reserve.Local.Port!.Stock.Alloy}).");
        Check.That(!reserve.P2DrawReserve(release.Id, Neighbor, 1).Ok, "Expired reserve window still allowed a draw.");
        var resBad = TemplateBase(41907);
        resBad.Local.Port!.Stock = new(Alloy: 2);
        resBad.Governance.CharterAuthority = 100;
        var resBadAuth = resBad.Governance.CharterAuthority;
        Check.That(resBad.P2QuoteReserveRelease(Catalog.Home, Material.Alloy, 10, 20).Blocker is not null &&
            !resBad.P2ReleaseStrategicReserve(Catalog.Home, Material.Alloy, 10, 20).Ok &&
            resBad.Governance.CharterAuthority == resBadAuth,
            "Insufficient reserve quote did not refuse or spent authority.");

        // Emergency Procurement: capped premium limit order against actual missing inputs, receipt then refund.
        var proc = TemplateBase(41908);
        var procHome = proc.Local.Port!;
        procHome.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        procHome.Level = 2;
        procHome.Stock = new(Ore: 80, Silica: 80, Ice: 80, Alloy: 0, Cells: 0);
        procHome.Funds = 5000;
        proc.Of(Banner.Freehold).Credits = 0;
        Check.That(proc.Execute(new Commission(Hull.Hauler, Catalog.Home)).Ok &&
            procHome.Build is { Phase: YardPhase.AwaitingFunding }, "Procurement fixture did not create missing inputs.");
        proc.Of(Banner.Freehold).Credits = 5000;
        proc.Governance.CharterAuthority = 100;
        var missing = proc.P2MissingInputs(Catalog.Home, Material.Alloy);
        Check.That(missing > 0, "Procurement fixture has no missing Alloy.");
        SetPort(proc, Neighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Alloy: 0), new(Alloy: 10), 200);
        var orderUnits = Math.Min(missing, 4);
        var procQuote = proc.P2QuoteProcurement(Catalog.Home, Material.Alloy, orderUnits, 50);
        Check.That(procQuote.Blocker is null && procQuote.Missing == missing && procQuote.HeldCredits == orderUnits * procQuote.LimitPrice,
            $"Procurement quote blocked: {procQuote.Blocker}");
        var destBefore = procHome.Stock.Alloy;
        var creditsBeforeProc = proc.Credits;
        var authBeforeProc = proc.Governance.CharterAuthority;
        Check.That(proc.P2PlaceProcurement(Catalog.Home, Material.Alloy, orderUnits, 50).Ok,
            "Procurement placement failed.");
        Check.That(procHome.Stock.Alloy == destBefore && proc.Credits == creditsBeforeProc - procQuote.HeldCredits &&
            proc.Governance.CharterAuthority == authBeforeProc - Campaign.DirectiveAuthorityCost,
            "Procurement changed destination stock before receipt or charged wrong funds.");
        var procOrder = proc.State.P2Procurements!.Last();
        proc.StepPhaseTwoSystems();
        Check.That(procOrder.UnitsFilled == orderUnits && procHome.Stock.Alloy == destBefore + orderUnits &&
            proc.At(Neighbor).Port!.MarketStock.Alloy == 10 - orderUnits && !procOrder.Active &&
            proc.Credits >= creditsBeforeProc - procOrder.Units * procOrder.LimitPrice,
            $"Procurement did not fill from actual supplier stock or refund unused hold (filled {procOrder.UnitsFilled}).");
        var procFail = TemplateBase(41909);
        var procFailHome = procFail.Local.Port!;
        procFailHome.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        procFailHome.Level = 2;
        procFailHome.Stock = new(Alloy: 0, Cells: 0);
        procFail.Of(Banner.Freehold).Credits = 0;
        Check.That(procFail.Execute(new Commission(Hull.Hauler, Catalog.Home)).Ok, "Unfunded procurement fixture failed.");
        procFail.Of(Banner.Freehold).Credits = 5000;
        procFail.Governance.CharterAuthority = 100;
        SetPort(procFail, Neighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Alloy: 0), new(Alloy: 10), 200);
        var failUnits = Math.Min(procFail.P2MissingInputs(Catalog.Home, Material.Alloy), 3);
        var failQuote = procFail.P2QuoteProcurement(Catalog.Home, Material.Alloy, failUnits, 0);
        Check.That(failQuote.Blocker is not null && failQuote.LimitPrice < failQuote.UnitPrice,
            "Procurement cap did not show the market ask above the limit.");
        var creditsBeforeUnfillable = procFail.Credits;
        Check.That(procFail.P2PlaceProcurement(Catalog.Home, Material.Alloy, failUnits, 0).Ok,
            "Unfillable capped procurement placement failed.");
        procFail.StepPhaseTwoSystems();
        var unfilled = procFail.State.P2Procurements!.Last();
        Check.That(unfilled.UnitsFilled == 0 && procFail.Local.Port!.Stock.Alloy == 0 &&
            procFail.At(Neighbor).Port!.MarketStock.Alloy == 10,
            "A capped procurement above its limit filled or changed stock.");
        Tick(procFail, Campaign.P2ProcurementSeconds + 1);
        Check.That(!unfilled.Active && unfilled.HeldCredits == 0 && procFail.Credits == creditsBeforeUnfillable,
            "Expired procurement did not refund its capped hold exactly once.");
        Check.That(procFail.P2QuoteProcurement(Catalog.Home, Material.Alloy, failUnits + 100, 50).Blocker is not null,
            "Procurement allowed ordering more than actual missing inputs.");

        // Civilian Evacuation: blocker without a Phase 5 passenger hook, then actual passengers and destination.
        var evac = TemplateBase(41910);
        SetPort(evac, Neighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 10), default, 300);
        evac.Settlement(Neighbor).Population = 30;
        var evacCarrier = AddShip(evac, Banner.Freehold, Hull.Hauler, Catalog.Home);
        evac.Governance.CharterAuthority = 100;
        var evacBlocked = evac.P2QuoteEvacuation(Neighbor, Catalog.Home);
        var evacAuth = evac.Governance.CharterAuthority;
        Check.That(evacBlocked.Blocker is not null && evacBlocked.Blocker.Contains("5C", StringComparison.Ordinal) &&
            !evac.P2IssueEvacuation(Neighbor, Catalog.Home).Ok && evac.Governance.CharterAuthority == evacAuth,
            "Civilian Evacuation did not require actual Phase 5 passengers or spent authority.");
        Check.That(evac.P2RegisterEvacuees(Neighbor, Catalog.Home, 10).Ok, "Phase 5 evacuation hook registration failed.");
        var evacQuote = evac.P2QuoteEvacuation(Neighbor, Catalog.Home);
        Check.That(evacQuote.Blocker is null && evacQuote.Passengers == 10 && evacQuote.Carrier == evacCarrier.Id &&
            evacQuote.Cost > 0, $"Evacuation quote blocked: {evacQuote.Blocker}");
        var evacCredits = evac.Credits;
        Check.That(evac.P2IssueEvacuation(Neighbor, Catalog.Home).Ok &&
            evac.Credits == evacCredits - evacQuote.Cost && evac.Settlement(Neighbor).Population == 30,
            "Evacuation did not charge wages or moved passengers before arrival.");
        var evacSaved = Campaign.Deserialize(evac.Serialize());
        Check.That(Campaign.ValidPhaseTwoSystems(evacSaved.State) && evacSaved.State.P2Evacuations!.Single().Active,
            "Evacuation run did not survive save and restore.");
        Advance(evac, Math.Max(3, evacQuote.EtaSeconds + 2));
        Check.That(evac.State.P2Evacuations!.Single().Completed && evac.Settlement(Neighbor).Population == 20 &&
            evac.Settlement(Catalog.Home).Population >= 10,
            "Evacuation did not move actual passengers after travel.");
        var evacFail = TemplateBase(41911);
        SetPort(evacFail, Neighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 10), default, 300);
        evacFail.Settlement(Neighbor).Population = 100;
        evacFail.Governance.CharterAuthority = 100;
        evacFail.Of(Banner.Freehold).Credits = 5000;
        Check.That(evacFail.P2RegisterEvacuees(Neighbor, Catalog.Home, 60).Ok, "No-carrier evacuation hook failed.");
        var noCarrier = evacFail.P2QuoteEvacuation(Neighbor, Catalog.Home);
        Check.That(noCarrier.Blocker is not null &&
            noCarrier.Blocker.Contains("No capable available carrier", StringComparison.Ordinal),
            "Evacuation accepted a booking with no capable carrier.");

        // Bounded one-use refuge relief: stranded only, explicit funding, sealed stock, no repeat farming.
        var refuge = TemplateBase(41912);
        refuge.Of(Banner.Freehold).Losses = 1;
        refuge.State.Progress.LastRecovery = new FlagshipRecovery(refuge.State.Tick, "Lost Finch",
            Catalog.Home, Catalog.Home, 0);
        refuge.Of(Banner.Freehold).Credits = 5;
        SetPort(refuge, Neighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 10), default, 300);
        var refugeAuth = refuge.Governance.CharterAuthority;
        var refugeCargo = refuge.Flagship.Cargo.Cells;
        var refugeCredits = refuge.Credits;
        var refugeQuote = refuge.P2QuoteRefugeRelief(Catalog.Home);
        Check.That(refugeQuote.Blocker is null && refugeQuote.Funding > 0 && refugeQuote.SealedUnits > 0,
            $"Refuge relief quote blocked: {refugeQuote.Blocker}");
        Check.That(refuge.P2ClaimRefugeRelief(Catalog.Home).Ok &&
            refuge.Governance.CharterAuthority == refugeAuth && refuge.Flagship.Cargo.Cells == refugeCargo &&
            !refuge.P2ClaimRefugeRelief(Catalog.Home).Ok,
            "Refuge relief charged authority, transferred free stock or allowed a second claim in the same episode.");
        var refugeSaved = Campaign.Deserialize(refuge.Serialize());
        Check.That(Campaign.ValidPhaseTwoSystems(refugeSaved.State) && refugeSaved.State.P2RefugeReliefs!.Single().Used &&
            !refugeSaved.P2ClaimRefugeRelief(Catalog.Home).Ok,
            "One-use refuge relief did not remain consumed after save and restore.");
        var refugeRelief = refuge.State.P2RefugeReliefs!.Last();
        Check.That(refugeRelief.CompleteTick - refugeRelief.CreatedTick == 15L * Second,
            "Refuge relief did not carry a bounded completion window.");
        refugeRelief.CompleteTick = refuge.State.Tick;
        refuge.StepPhaseTwoSystems();
        Check.That(refugeRelief.Completed && refuge.Credits == refugeCredits + refugeQuote.Funding &&
            refuge.Flagship.Cargo.Cells == refugeCargo && refuge.At(Neighbor).Port!.Stock.Cells == 10 + refugeQuote.SealedUnits,
            $"Refuge relief did not pay explicit funding and deliver sealed cargo only to the refuge depot (completed {refugeRelief.Completed}, credits {refuge.Credits}/{refugeCredits + refugeQuote.Funding}, stock {refuge.At(Neighbor).Port!.Stock.Cells}).");
        var revoked = TemplateBase(41913);
        revoked.Of(Banner.Freehold).Losses = 1;
        revoked.Of(Banner.Freehold).Credits = 5;
        revoked.State.Revocation = new CharterRevocation(Math.Max(0, revoked.State.Tick - 1), 0);
        Check.That(revoked.P2QuoteRefugeRelief(Catalog.Home).Blocker!.Contains("revoked", StringComparison.OrdinalIgnoreCase) &&
            !revoked.P2ClaimRefugeRelief(Catalog.Home).Ok,
            "Revoked charter still received refuge relief.");
        var noLoss = TemplateBase(41914);
        noLoss.Of(Banner.Freehold).Credits = 5;
        Check.That(noLoss.P2QuoteRefugeRelief(Catalog.Home).Blocker is not null, "Refuge relief offered without a loss episode.");
        Check.That(refuge.P2DirectiveLog().Any(d => d.Kind == P2DirectiveKind.BoundedRefuge),
            "Directive log lost the bounded refuge relief action.");
    }

    // ------------------------------------------------------------------ 2D

    private static Campaign RepeatFixture(int seed = 42000)
    {
        var game = TemplateBase(seed);
        var home = game.Local.Port!;
        home.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        home.Level = 3;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 80, Alloy: 60);
        home.Funds = 500;
        SetPort(game, Neighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 0), default, 300);
        SetPort(game, SecondNeighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 0), default, 300);
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        return game;
    }

    private static void RepeatAgreements()
    {
        var game = RepeatFixture();
        var home = game.Local.Port!;
        var dest = game.At(Neighbor).Port!;
        var stockBefore = home.Stock.Cells;
        var destBefore = dest.Stock.Cells;
        var quote = game.P2QuoteRepeatAgreement(Catalog.Home, Neighbor, Material.Cells, 2, 20, 3, 20, 0, 50, 10, 30);
        Check.That(quote.Blocker is null && quote.PricePerPeriod == 40 && quote.TotalCommitment == 120 &&
            quote.FutureExposure == 80 && quote.TerminationPenalty == 10 && !quote.FirstRefusal &&
            home.Stock.Cells == stockBefore && dest.Stock.Cells == destBefore &&
            game.Inventory(Neighbor, Material.Cells).PrivateInbound == 0,
            $"Repeat agreement quote changed stock or was incomplete: {quote.Blocker}");
        var creditsStart = game.Credits;
        Check.That(game.P2SignRepeatAgreement(Catalog.Home, Neighbor, Material.Cells, 2, 20, 3, 20, 0, 50, 10, 30, 80).Ok,
            "Repeat agreement signing failed.");
        var agreement = game.P2Agreements.Single();
        Check.That(agreement.Active && agreement.PeriodsScheduled == 1 && game.Credits == creditsStart - 40 &&
            game.P2Tranches.Single().Status == P2TrancheStatus.Booked && dest.Stock.Cells == 0 &&
            game.Inventory(Neighbor, Material.Cells).PrivateInbound == 0,
            "Repeat agreement did not book only the next tranche or changed real inbound inventory.");
        var cal = game.P2RepeatCalendar();
        Check.That(cal.Any(row => row.Contains("queued", StringComparison.Ordinal) && row.Contains("conflicts:", StringComparison.Ordinal)) &&
            cal.Any(row => row.Contains("tranche", StringComparison.Ordinal)), "Repeat calendar omitted queued exposure or tranche detail.");
        game.At(Neighbor).Port!.SupplySeconds = 4;
        game.RecordRouteObservation(Catalog.Home, Neighbor, "loss", 200);
        Check.That(game.P2RepeatCalendar().Any(row => row.Contains("relay burn", StringComparison.Ordinal) &&
            row.Contains("escort coverage needed", StringComparison.Ordinal)),
            "Repeat calendar did not flag relay burn and escort conflicts.");
        game.At(Neighbor).Port!.SupplySeconds = 8;

        // First period settles via one named shipment; the same shipment may not pay a second tranche.
        var tranche1 = game.P2Tranches.Single();
        Check.That(game.P2DeliverTrancheByShipment(tranche1.Id, "shipment-one").Ok &&
            tranche1.Status == P2TrancheStatus.Delivered && tranche1.UnitsFilled == 2 &&
            home.Stock.Cells == stockBefore - 2 && dest.Stock.Cells == 2 && home.Funds == 540,
            "First repeat tranche did not settle at the signed price.");
        Check.That(game.P2QuoteRepeatRenewal(agreement.Id).Deliveries == 1 && !game.P2QuoteRepeatRenewal(agreement.Id).FirstRefusal,
            "First refusal unlocked before two reliable deliveries.");

        // Second period becomes due, is interrupted, and resumes on a replacement carrier.
        Advance(game, 20);
        Check.That(game.P2Tranches.Count == 2 && agreement.PeriodsScheduled == 2,
            "Second repeat period did not book when due.");
        var tranche2 = game.P2Tranches.Last();
        var fundsBeforeDuplicate = home.Funds;
        var destBeforeDuplicate = dest.Stock.Cells;
        Check.That(!game.P2DeliverTrancheByShipment(tranche2.Id, "shipment-one").Ok &&
            home.Funds == fundsBeforeDuplicate && dest.Stock.Cells == destBeforeDuplicate,
            "One shipment paid a second tranche or moved stock twice.");
        var carrier1 = AddShip(game, Banner.Freehold, Hull.Hauler, Catalog.Home);
        Check.That(game.P2DispatchRepeatTranche(tranche2.Id, carrier1.Id).Ok &&
            tranche2.Status == P2TrancheStatus.Dispatched, "Second tranche could not be dispatched.");
        Check.That(game.P2InterruptLane(Catalog.Home, Neighbor).Ok &&
            tranche2.Status == P2TrancheStatus.Interrupted && tranche2.Interrupted &&
            game.P2FindAgreement(agreement.Id)!.Active,
            "Lane interruption did not pause the tranche or broke the parent agreement.");
        var carrier2 = AddShip(game, Banner.Freehold, Hull.Hauler, Catalog.Home);
        var fundsAfterSecond = home.Funds;
        var destAfterSecond = dest.Stock.Cells;
        Check.That(game.P2AssignReplacementCarrier(tranche2.Id, carrier2.Id).Ok &&
            tranche2.Status == P2TrancheStatus.Dispatched && tranche2.Carrier == carrier2.Id,
            "Replacement carrier could not resume the interrupted tranche.");
        Advance(game, 20);
        Check.That(tranche2.Status == P2TrancheStatus.Delivered && dest.Stock.Cells == destAfterSecond + 2 &&
            home.Funds == fundsAfterSecond + 40 &&
            game.P2QuoteRepeatRenewal(agreement.Id) is { FirstRefusal: true, Deliveries: 2 },
            "Replacement carrier did not settle the second period or first refusal did not unlock.");
        Check.That(game.P2QuoteRepeatRenewal(agreement.Id).Blocker is null, "Reliable supplier first refusal was blocked.");

        // Third period: budget blocks the queued order until the player raises it, then partial fill + substitute source.
        Advance(game, 20);
        Check.That(agreement.PeriodsScheduled == 2 && agreement.Note!.Contains("budget", StringComparison.OrdinalIgnoreCase),
            "Agreement queued a third tranche beyond its player budget.");
        Check.That(game.P2QueueRepeatTranche(agreement.Id).Message.Contains("budget", StringComparison.OrdinalIgnoreCase),
            "Manual queue bypassed the agreement budget.");
        Check.That(game.P2SetRepeatBudget(agreement.Id, 200).Ok &&
            game.P2QueueRepeatTranche(agreement.Id).Ok && agreement.PeriodsScheduled == 3,
            "Raising the budget did not queue the third tranche.");
        var tranche3 = game.P2Tranches.Last();
        game.Local.Port!.Stock = new(Cells: 1); // supplier shortage for a partial third fill
        Check.That(game.P2DispatchRepeatTranche(tranche3.Id, carrier2.Id).Ok, "Third tranche could not dispatch.");
        var destBeforeThirdSettlement = dest.Stock.Cells;
        Advance(game, 20);
        Check.That(tranche3.Status == P2TrancheStatus.PartiallyFilled && tranche3.UnitsFilled == 1 &&
            tranche3.HeldCredits == 20 && dest.Stock.Cells == destBeforeThirdSettlement + 1,
            $"Third tranche did not partially fill from short supplier stock ({tranche3.Status}, {tranche3.UnitsFilled}, held {tranche3.HeldCredits}, dest {dest.Stock.Cells}/{destBeforeThirdSettlement}).");
        Check.That(game.P2AssignSubstituteSource(tranche3.Id, SecondNeighbor).Ok &&
            tranche3.Supplier == SecondNeighbor && tranche3.Status == P2TrancheStatus.PartiallyFilled,
            "Substitute source did not preserve the signed price and partial balance.");
        game.At(SecondNeighbor).Port!.Stock = new(Cells: 5);
        var destBeforeRemainder = dest.Stock.Cells;
        Check.That(game.P2AssignReplacementCarrier(tranche3.Id, carrier1.Id).Ok, "Replacement carrier for substitute source failed.");
        Advance(game, 20);
        Check.That(tranche3.Status == P2TrancheStatus.Delivered && tranche3.UnitsFilled == 2 && tranche3.HeldCredits == 0 &&
            dest.Stock.Cells == destBeforeRemainder + 1 && game.At(SecondNeighbor).Port!.Stock.Cells == 4 &&
            game.At(SecondNeighbor).Port!.Funds == 320 && !agreement.Active,
            $"Substitute source/replacement carrier did not settle the remaining balance exactly ({tranche3.Status}, {tranche3.HeldCredits}).");

        // Termination settles penalty and remaining obligation exactly.
        var termGame = RepeatFixture(42001);
        Check.That(termGame.P2SignRepeatAgreement(Catalog.Home, Neighbor, Material.Cells, 2, 20, 4, 20, 0, 50, 10, 30, 160).Ok,
            "Termination fixture agreement failed.");
        var term = termGame.P2Agreements.Single();
        var termCredits = termGame.Credits;
        var supplierFundsBefore = termGame.Local.Port!.Funds;
        var termResult = termGame.P2TerminateRepeatAgreement(term.Id, "route risk");
        Check.That(termResult.Ok && !term.Active && termGame.Credits == termCredits + 40 - 10 &&
            termGame.Local.Port!.Funds == supplierFundsBefore + 10 && termGame.P2Tranches.Single().Status == P2TrancheStatus.Cancelled &&
            termGame.P2Tranches.Single().HeldCredits == 0 &&
            termResult.Message.Contains("future unbooked exposure is now 0", StringComparison.Ordinal),
            $"Termination did not settle signed penalty and remaining obligation exactly: {termResult.Message}");
        Check.That(!termGame.P2TerminateRepeatAgreement(term.Id).Ok, "Terminated agreement terminated twice.");

        // Declining a risky contract keeps the player's own frontier stock intact and refunds escrow.
        var declineGame = RepeatFixture(42002);
        var declHome = declineGame.Local.Port!;
        var declDest = declineGame.At(Neighbor).Port!;
        var declStock = declHome.Stock.Cells;
        var declDestStock = declDest.Stock.Cells;
        Check.That(declineGame.P2SignRepeatAgreement(Catalog.Home, Neighbor, Material.Cells, 2, 20, 3, 20, 0, 50, 10, 30, 80).Ok,
            "Decline fixture signing failed.");
        var declineCredits = declineGame.Credits;
        var declineAgreement = declineGame.P2Agreements.Single();
        Check.That(declineGame.P2DeclineRepeatAgreement(declineAgreement.Id).Ok && declineAgreement.Declined &&
            declineGame.Credits == declineCredits + 40 && declHome.Stock.Cells == declStock && declDest.Stock.Cells == declDestStock &&
            declineGame.P2Tranches.Single().Status == P2TrancheStatus.Cancelled,
            "Declining a repeat agreement consumed frontier stock, lost escrow or left a commitment.");

        var savedGame = RepeatFixture(42003);
        Check.That(savedGame.P2SignRepeatAgreement(Catalog.Home, Neighbor, Material.Cells, 2, 20, 3, 20, 0, 50, 10, 30, 80).Ok,
            "Save fixture signing failed.");
        var restored = Campaign.Deserialize(savedGame.Serialize());
        Check.That(Campaign.ValidPhaseTwoSystems(restored.State) && restored.P2Agreements.Single().Active &&
            restored.P2Tranches.Single().HeldCredits == 40 && restored.P2RepeatCalendar().Count >= 2,
            "Repeat agreement state did not survive save and restore.");
    }

    // ------------------------------------------------------------------ 2E

    private static void ObservationReports()
    {
        var game = TemplateBase(42100);
        var home = game.Local.Port!;
        home.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        home.Level = 3;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 80, Alloy: 60);
        home.Funds = 500;
        SetPort(game, Neighbor, Banner.Freehold, Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 0), default, 200);
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        var buyer = Banner.Meridian;
        var otherBuyer = Banner.Cinder;

        // Every report family can be published from real observations with observed vs inferred and freshness pricing.
        foreach (var kind in Enum.GetValues<P2ReportKind>())
        {
            var beforeCount = game.P2Reports.Count;
            var publish = game.P2PublishReport(kind, Catalog.Home, Material.Cells);
            Check.That(publish.Ok && game.P2Reports.Count == beforeCount + 1,
                $"Report family {kind} could not be published from local observations: {publish.Message}");
            var report = game.P2Reports[^1];
            Check.That(report.Kind == kind && report.Sector == Catalog.Home && report.ObservedValue.Length > 0 &&
                report.InferredValue.Length > 0 && report.Observed && report.Confidence > 0 && report.Version == 1 &&
                report.RightsBasis.Length > 0 && report.FreshnessTicks > 0 && report.PermittedBuyers.Contains((int)buyer),
                $"Report {kind} lost author/method/observed/inferred/rights/freshness fields.");
            var buyerBefore = game.Of(buyer).Credits;
            var saleQuote = game.P2QuoteReportSale(report.Id, buyer);
            Check.That(saleQuote.Blocker is null && saleQuote.Price > 0 && saleQuote.AgeSeconds == 0,
                $"Fresh report {kind} sale quote blocked: {saleQuote.Blocker}");
            Check.That(game.P2BuyerDecision(buyer, Catalog.Home, kind, report.Material).StartsWith("No verified lead", StringComparison.Ordinal),
                $"Buyer had a decision without buying {kind}.");
            Check.That(game.P2SellReport(report.Id, buyer).Ok &&
                game.Of(buyer).Credits == buyerBefore - saleQuote.Price &&
                report.SoldBuyers.Contains((int)buyer), $"Report {kind} did not pay the named buyer once.");
            Check.That(!game.P2SellReport(report.Id, buyer).Ok &&
                game.Of(buyer).Credits == buyerBefore - saleQuote.Price,
                $"Duplicate sale of {kind} moved credits.");
            var act = game.P2ActOnReport(report.Id, buyer);
            Check.That(act.Ok && act.Message.StartsWith("Act on verified report", StringComparison.Ordinal) &&
                game.P2BuyerDecision(buyer, Catalog.Home, kind, report.Material).StartsWith("Act on verified report", StringComparison.Ordinal),
                $"Buyer decision did not change after buying {kind}: {act.Message}");
            Check.That(!act.Message.Contains(Catalog.Sector(SecondNeighbor).Name, StringComparison.Ordinal),
                "Buyer decision disclosed unrelated hidden sector state.");
        }
        Check.That(game.P2Reports.All(r => !r.Exclusive) && game.P2Reports.Any(r => r.Inferred),
            "Report families did not distinguish observed versus inferred.");

        // Multiple nonexclusive buyers pay once each; duplicate version refused; resale refused.
        var multi = game.P2Reports.First(r => r.Kind == P2ReportKind.MilitaryRecon);
        var otherBefore = game.Of(otherBuyer).Credits;
        var quoteOther = game.P2QuoteReportSale(multi.Id, otherBuyer);
        Check.That(quoteOther.Blocker is null && quoteOther.Price > 0 && game.P2SellReport(multi.Id, otherBuyer).Ok &&
            game.Of(otherBuyer).Credits == otherBefore - quoteOther.Price && multi.SoldBuyers.Count == 2,
            "Nonexclusive report did not sell once to a second permitted buyer.");
        Check.That(game.P2PublishReport(P2ReportKind.MilitaryRecon, Catalog.Home, Material.Cells).Message.Contains("Duplicate version", StringComparison.Ordinal),
            "Duplicate unchanged report version was not refused.");

        // Exclusive rights refuse other buyers and resale.
        var exclusive = game.P2PublishReport(P2ReportKind.GeologicalDeposit, Catalog.Home, Material.Alloy, exclusive: true, buyer: buyer);
        Check.That(exclusive.Ok, $"Exclusive report publish failed: {exclusive.Message}");
        var excl = game.P2Reports[^1];
        Check.That(excl.ExclusiveBuyer == buyer && excl.PermittedBuyers.Count == 1 &&
            game.P2QuoteReportSale(excl.Id, otherBuyer).Blocker is not null &&
            game.P2SellReport(excl.Id, buyer).Ok && game.P2QuoteReportSale(excl.Id, otherBuyer).Blocker is not null,
            "Exclusive report was resold or another buyer was permitted.");

        // Age degrades price and staleness refuses sale.
        Advance(game, Campaign.P2ReportFreshnessSeconds + 5);
        var ageReport = game.P2PublishReport(P2ReportKind.CommercialShortage, Catalog.Home, Material.Alloy);
        Check.That(ageReport.Ok, "Age report publish failed.");
        var aged = game.P2Reports[^1];
        aged.Tick = game.State.Tick - 10 * Second;
        var agedQuote = game.P2QuoteReportSale(aged.Id, buyer);
        aged.Tick = game.State.Tick - (Campaign.P2ReportFreshnessSeconds + 5) * Second;
        var staleQuote = game.P2QuoteReportSale(aged.Id, buyer);
        Check.That(agedQuote.Price > 0 && staleQuote.Blocker!.Contains("stale", StringComparison.OrdinalIgnoreCase) &&
            !game.P2SellReport(aged.Id, buyer).Ok, "Stale report was still sellable.");

        // Authorization from site rights and treaties; disconnect refuses.
        var rights = TemplateBase(42101);
        SetPort(rights, Neighbor, Banner.Meridian, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 10), default, 200);
        rights.State.ScoutReports ??= [];
        rights.State.ScoutReports.Add(new ScoutReport { Sector = Neighbor, Tick = rights.State.Tick, Confidence = 90, Method = "scout" });
        var unauthorized = rights.P2PublishReport(P2ReportKind.CommercialShortage, Neighbor, Material.Cells);
        Check.That(!unauthorized.Ok && unauthorized.Message.Contains("authoriz", StringComparison.OrdinalIgnoreCase),
            "Foreign observation report was published without site rights or treaty.");
        rights.State.NextDiscoverySiteId = Math.Max(rights.State.NextDiscoverySiteId + 1, 5);
        var siteId = rights.State.NextDiscoverySiteId;
        (rights.State.DiscoverySites ??= []).Add(new DiscoverySite
        {
            Id = siteId, Generation = 1, Sector = Neighbor, Kind = DiscoveryKind.IceField,
            Status = DiscoveryStatus.Verified, Discoverer = Banner.Freehold, RightsOwner = Banner.Freehold,
            Remaining = 10, SeedUnits = 10, DiscoveredTick = rights.State.Tick,
            ExpiryTick = rights.State.Tick + 1000 * Second
        });
        var siteReport = rights.P2PublishReport(P2ReportKind.CommercialShortage, Neighbor, Material.Cells);
        Check.That(siteReport.Ok && rights.P2Reports[^1].RightsBasis.Contains("site rights", StringComparison.OrdinalIgnoreCase),
            $"Site rights did not authorize the report: {siteReport.Message}");
        Check.Give(rights, new SignTreaty(Banner.Meridian, TreatyKind.Access, null, 0, 10, null));
        rights.State.P2Reports!.RemoveAll(r => r.Sector == Neighbor); // isolate the treaty authorization path
        var treatyReport = rights.P2PublishReport(P2ReportKind.CommercialShortage, Neighbor, Material.Cells);
        Check.That(treatyReport.Ok && rights.P2Reports[^1].RightsBasis.Contains("Treaty", StringComparison.Ordinal),
            $"Treaty access did not authorize the report: {treatyReport.Message}");
        rights.Local.Port!.Facilities &= ~Facilities.Relay;
        rights.State.ScoutReports?.Clear();
        var disconnected = rights.P2PublishReport(P2ReportKind.MilitaryRecon, Neighbor, Material.Cells);
        Check.That(!disconnected.Ok, "Disconnected sensors still published an observation.");
        var soldReport = rights.P2Reports.Last(r => r.Sector == Neighbor);
        Check.That(rights.P2QuoteReportSale(soldReport.Id, buyer).Blocker is not null,
            "Disconnected observation chain still sold a stale report.");

        // Exhausted lead removes its value (exercise on a saved branch so the base state stays valid).
        var saved = Campaign.Deserialize(game.Serialize());
        var geo = saved.P2Reports.First(r => r.Kind == P2ReportKind.GeologicalDeposit && !r.Exclusive);
        geo.Tick = saved.State.Tick;
        geo.ObservedTick = saved.State.Tick;
        foreach (var rock in saved.At(Catalog.Home).Rocks) rock.Units = 0;
        saved.At(Catalog.Home).Deposit = null;
        Check.That(saved.P2BuyerDecision(buyer, Catalog.Home, P2ReportKind.GeologicalDeposit, geo.Material)
            .Contains("Lead invalid", StringComparison.Ordinal), "Exhausted deposit lead remained actionable.");

        Check.That(Campaign.ValidPhaseTwoSystems(saved.State) && saved.P2Reports.Count == game.P2Reports.Count &&
            saved.P2Reports.Any(r => r.SoldBuyers.Count > 0 && r.ActedBuyers?.Count > 0),
            $"Persisted saleable reports did not survive save and restore (valid {Campaign.ValidPhaseTwoSystems(saved.State)}, counts {saved.P2Reports.Count}/{game.P2Reports.Count}, sold {saved.P2Reports.Count(r => r.SoldBuyers.Count > 0)}, acted {saved.P2Reports.Count(r => r.ActedBuyers?.Count > 0)}, baseSold {game.P2Reports.Count(r => r.SoldBuyers.Count > 0)}, baseActed {game.P2Reports.Count(r => r.ActedBuyers?.Count > 0)}).");
    }

    // ------------------------------------------------------------------ 2F

    private static Campaign RiskFixture(int seed = 42200)
    {
        var game = TemplateBase(seed);
        var home = game.Local.Port!;
        home.Facilities = Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        home.Level = 3;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 80, Alloy: 60);
        home.Funds = 500;
        SetPort(game, Neighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 0, Alloy: 0), default, 300);
        SetPort(game, SecondNeighbor, Banner.Freehold, Facilities.Exchange | Facilities.Depot | Facilities.Relay, 170, 1, 8,
            new(Cells: 0, Alloy: 0), default, 300);
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        return game;
    }

    private static void RouteRiskProtectionAndInsurance()
    {
        var game = RiskFixture();
        var home = game.Local.Port!;
        var dest = game.At(Neighbor).Port!;

        // Protection pricing failure before demand, then funded demand and coverage pricing.
        var noDemand = game.P2QuoteProtection(Catalog.Home, Neighbor);
        Check.That(noDemand.Blocker is not null, "Protection posting was priced with no loss history.");
        Check.That(game.P2RecordLaneEvent(Catalog.Home, Neighbor, P2LaneCause.Theft, 120, false, "loss-one").Ok &&
            game.P2RecordLaneEvent(Catalog.Home, Neighbor, P2LaneCause.Theft, 120, false, "loss-two").Ok,
            "Lane theft observations were not recorded.");
        Check.That(!game.P2RecordLaneEvent(Catalog.Home, Neighbor, P2LaneCause.Theft, 120, false, "loss-two").Ok,
            "A self-generated duplicate lane loss with the same shipment key was accepted.");
        Check.That(game.P2LaneRisk(Catalog.Home, Neighbor) is { Samples: 2, Thefts: 2, LossPercent: 100, UncertaintyPercent: 100 } &&
            game.P2LaneDemand(Catalog.Home, Neighbor) == 6,
            "Theft cause path did not distinguish cause, sample size or uncertainty.");
        Check.That(game.State.EscortRequests?.Any(r => r.Source == Catalog.Home && r.Destination == Neighbor && r.Bounty > 0) == true,
            "Repeated losses did not create a funded escort request through route history.");
        var protection = game.P2QuoteProtection(Catalog.Home, Neighbor);
        Check.That(protection.Blocker is null && protection.Bounty > 0 && protection.CoveragePercent > 0 &&
            protection.Demand == 6, $"Protection posting quote incomplete: {protection.Blocker}");
        var homeFundsBefore = home.Funds;
        var destFundsBefore = dest.Funds;
        Check.That(game.P2FundProtection(Catalog.Home, Neighbor).Ok, "Protection posting could not be funded.");
        var posting = game.State.P2ProtectionPostings!.Last();
        Check.That(posting.Active && posting.Bounty == protection.Bounty && posting.CoveragePercent == protection.CoveragePercent &&
            home.Funds == homeFundsBefore - protection.Bounty && dest.Funds == destFundsBefore + protection.Bounty,
            "Funded protection did not escrow the bounty between ports.");
        Check.That(!game.P2FundProtection(Catalog.Home, Neighbor).Ok, "Two active postings funded the same lane twice.");

        // Insurance pricing uses realized losses, cargo value, escort coverage and risk; policy binds to manifest.
        var hauler = AddShip(game, Banner.Freehold, Hull.Hauler, Catalog.Home);
        AttachLoadedFreight(game, hauler, Catalog.Home, Neighbor, Material.Cells, 5);
        var cover = P2CoverCause.Theft | P2CoverCause.HullLoss | P2CoverCause.LateDelivery;
        var policyQuote = game.P2QuotePolicy(hauler.Id, 200, cover);
        Check.That(policyQuote.Blocker is null && policyQuote.Premium > 0 && policyQuote.Deductible >= 1 &&
            policyQuote.Ceiling == 200 && policyQuote.EscortCoveragePercent > 0 &&
            policyQuote.RouteLossPercent == 100 && policyQuote.MaximumCover <= 200,
            $"Policy quote incomplete: {policyQuote.Blocker}");
        var creditsBeforeBind = game.Credits;
        Check.That(game.P2BindPolicy(hauler.Id, 200, cover).Ok, "Policy could not bind to loaded manifest.");
        var policy = game.State.P2Policies!.Single();
        Check.That(policy.Active && policy.Cover == cover && policy.Premium == policyQuote.Premium &&
            policy.ManifestUnits == 5 && policy.ManifestMaterial == Material.Cells &&
            game.Credits == creditsBeforeBind - policyQuote.Premium && game.State.P2InsuranceReserve == policyQuote.Premium &&
            !game.P2BindPolicy(hauler.Id, 200, cover).Ok,
            "Policy did not hold the finite reserve, bind to the manifest or refuse a second active policy.");

        // Fulfilled protection pays once; demand decay after safe arrivals releases the posting.
        var fulfillment = game.P2FulfillProtection(posting.Id, game.Flagship.Id);
        Check.That(fulfillment.Ok && posting.Fulfilled && !posting.Active && posting.Carrier == game.Flagship.Id &&
            dest.Funds == destFundsBefore && Math.Abs(home.Funds - (homeFundsBefore - protection.Bounty)) == 0,
            $"Fulfilling protection did not pay the bounty once from escrow: {fulfillment.Message}");
        var safeGame = RiskFixture(42201);
        Check.That(safeGame.P2RecordLaneEvent(Catalog.Home, Neighbor, P2LaneCause.Theft, 100, false, "d1").Ok &&
            safeGame.P2RecordLaneEvent(Catalog.Home, Neighbor, P2LaneCause.Theft, 100, false, "d2").Ok &&
            safeGame.P2FundProtection(Catalog.Home, Neighbor).Ok, "Decay fixture failed.");
        var safePosting = safeGame.State.P2ProtectionPostings!.Last();
        var safeHomeFunds = safeGame.Local.Port!.Funds;
        Advance(safeGame, 1); // allow the decay window to advance
        Check.That(safeGame.P2RecordSafeArrival(Catalog.Home, Neighbor, "s1").Ok &&
            safeGame.P2RecordSafeArrival(Catalog.Home, Neighbor, "s2").Ok &&
            safeGame.P2RecordSafeArrival(Catalog.Home, Neighbor, "s3").Ok &&
            safeGame.P2LaneDemand(Catalog.Home, Neighbor) == 0 && !safePosting.Active &&
            safeGame.Local.Port!.Funds == safeHomeFunds + safePosting.Bounty,
            "Escort demand did not decay or refund after safe arrivals.");

        // Expected net comparison includes wages, tolls, premium and replacement exposure against a safer detour.
        var net = game.P2CompareLaneNet(Catalog.Home, Neighbor, 200, 120, SecondNeighbor);
        Check.That(net.Revenue == 120 && net.Wages == 40 && net.Tolls >= 10 && net.Premium > 0 &&
            net.ExpectedLoss > 0 && net.DetourDestination == SecondNeighbor && net.DetourNet > net.Net &&
            net.Recommendation.Contains("Safer detour", StringComparison.Ordinal),
            $"Lane net comparison did not price detour risk correctly: {net}");
        var noDetour = game.P2CompareLaneNet(Catalog.Home, Neighbor, 200, 120);
        Check.That(noDetour.DetourDestination is not null && noDetour.Recommendation.Length > 0,
            "Automatic safer detour was not evaluated.");

        // Fork a saved loaded shipment into safe arrival, theft, hull loss, voluntary disposal and later recovery.
        var fork = RiskFixture(42202);
        var forkHauler = AddShip(fork, Banner.Freehold, Hull.Hauler, Catalog.Home);
        AttachLoadedFreight(fork, forkHauler, Catalog.Home, Neighbor, Material.Cells, 5);
        Check.That(fork.P2BindPolicy(forkHauler.Id, 200, P2CoverCause.Theft | P2CoverCause.HullLoss).Ok,
            "Fork fixture policy bind failed.");
        var forkBytes = fork.Serialize();

        var safeBranch = Campaign.Deserialize(forkBytes);
        var safeShip = safeBranch.Find(forkHauler.Id)!;
        safeShip.Sector = Neighbor;
        safeShip.Next = Neighbor;
        safeShip.TransitSeconds = 0;
        var safeReserve = safeBranch.State.P2InsuranceReserve;
        Check.That(safeBranch.P2CompleteSafeManifestArrival(safeShip.Id).Ok &&
            safeBranch.State.P2Policies!.Single() is { Active: false, Claimed: false, Paid: 0 } &&
            safeBranch.State.P2InsuranceReserve == safeReserve &&
            safeBranch.At(Neighbor).Port!.Stock.Cells == 5,
            "Safe arrival branch claimed insurance or lost the delivered cargo.");

        var theftBranch = Campaign.Deserialize(forkBytes);
        var theftShip = theftBranch.Find(forkHauler.Id)!;
        var theftReserve = theftBranch.State.P2InsuranceReserve;
        var theftCredits = theftBranch.Credits;
        var theftResult = theftBranch.P2ReportLoss(theftShip.Id, P2CoverCause.Theft, 150, 20, "fork-theft");
        var theftPolicy = theftBranch.State.P2Policies!.Single();
        var expectedTheftPay = Math.Min(theftReserve, 150 - theftPolicy.Deductible - 20);
        Check.That(theftResult.Ok && theftPolicy.Claimed && theftPolicy.Paid == expectedTheftPay && theftPolicy.Paid > 0 &&
            theftBranch.Credits == theftCredits + theftPolicy.Paid &&
            theftBranch.State.P2InsuranceReserve == theftReserve - theftPolicy.Paid &&
            theftShip.Cargo.Cells == 0 && theftBranch.P2LaneEvents.Any(e => e.Cause == P2LaneCause.Theft && e.ShipmentKey == "fork-theft"),
            $"Theft branch did not pay once from finite reserve or account for stolen cargo: {theftResult.Message}");
        var reserveAfterTheft = theftBranch.State.P2InsuranceReserve;
        var creditsAfterTheft = theftBranch.Credits;
        Check.That(!theftBranch.P2ReportLoss(theftShip.Id, P2CoverCause.Theft, 150, 20, "fork-theft").Ok &&
            !theftBranch.P2ReportLoss(theftShip.Id, P2CoverCause.Theft, 150, 20, "fork-theft-second").Ok &&
            theftBranch.Credits == creditsAfterTheft && theftBranch.State.P2InsuranceReserve == reserveAfterTheft,
            "A duplicate or second loss paid twice.");
        var recovered = theftBranch.P2RecoverProperty(theftPolicy.Id, Math.Min(theftPolicy.Paid, 10));
        Check.That(recovered.Ok && theftPolicy.Recovered > 0 &&
            theftBranch.State.P2InsuranceReserve == reserveAfterTheft + theftPolicy.Recovered,
            "Later recovered property was not settled against the paid claim.");

        var hullBranch = Campaign.Deserialize(forkBytes);
        var hullShip = hullBranch.Find(forkHauler.Id)!;
        var hullReserve = hullBranch.State.P2InsuranceReserve;
        var hullResult = hullBranch.P2ReportLoss(hullShip.Id, P2CoverCause.HullLoss, 200, 0, "fork-hull");
        var hullPolicy = hullBranch.State.P2Policies!.Single();
        var expectedHullPay = Math.Min(hullReserve, 200 - hullPolicy.Deductible);
        Check.That(hullResult.Ok && hullPolicy.Claimed && hullPolicy.Paid == expectedHullPay &&
            hullShip.LastFreight is { Outcome: FreightOutcome.VesselLost } &&
            hullShip.Cargo.Cells == 0 && hullPolicy.SalvageRights!.Contains("salvage", StringComparison.OrdinalIgnoreCase),
            $"Hull loss branch did not pay the covered total loss once or record salvage rights: {hullResult.Message}");
        Check.That(!hullBranch.P2RecoverProperty(hullPolicy.Id, 0).Ok, "Zero recovery was accepted against a claim.");

        var disposalBranch = Campaign.Deserialize(forkBytes);
        var disposalShip = disposalBranch.Find(forkHauler.Id)!;
        var disposalReserve = disposalBranch.State.P2InsuranceReserve;
        var disposalCredits = disposalBranch.Credits;
        Check.That(disposalBranch.P2VoluntaryDisposal(disposalShip.Id).Ok &&
            disposalBranch.State.P2Policies!.Single() is { Active: false, Claimed: false, Paid: 0 } &&
            disposalBranch.State.P2InsuranceReserve == disposalReserve && disposalBranch.Credits == disposalCredits &&
            disposalShip.Cargo.Cells == 0 && disposalShip.LastFreight is { Outcome: FreightOutcome.Cancelled } &&
            disposalBranch.At(Catalog.Home).Flotsam.Any(f => f.Material == Material.Cells && f.Units == 5) &&
            disposalBranch.P2LaneEvents.Any(e => e.Cause == P2LaneCause.Disposed),
            "Voluntary disposal was treated as hull loss, paid a claim or failed to account debris.");

        // Uninsured ordinary freight remains available and is not forced into cover.
        var plain = RiskFixture(42203);
        var plainShip = AddShip(plain, Banner.Freehold, Hull.Hauler, Catalog.Home);
        AttachLoadedFreight(plain, plainShip, Catalog.Home, Neighbor, Material.Cells, 4);
        var plainCredits = plain.Credits;
        var plainReserve = plain.State.P2InsuranceReserve;
        var uninsured = plain.P2ReportLoss(plainShip.Id, P2CoverCause.Theft, 100, 0, "plain-loss");
        Check.That(uninsured.Ok && plain.State.P2Policies is null or { Count: 0 } &&
            plain.State.P2InsuranceReserve == plainReserve && plain.Credits == plainCredits &&
            plain.P2LaneEvents.Any(e => e.Cause == P2LaneCause.Theft),
            $"Uninsured ordinary freight was refused or paid without a policy: {uninsured.Message}");

        // Save/restore full risk state and validation.
        var savedRisk = Campaign.Deserialize(fork.Serialize());
        Check.That(Campaign.ValidPhaseTwoSystems(savedRisk.State) && savedRisk.State.P2Policies!.Single().Active &&
            savedRisk.State.P2InsuranceReserve == fork.State.P2InsuranceReserve,
            "Active policy, reserve and risk state did not survive save and restore.");
        var savedEvents = Campaign.Deserialize(theftBranch.Serialize());
        Check.That(Campaign.ValidPhaseTwoSystems(savedEvents.State) &&
            savedEvents.P2LaneEvents.Any(e => e.Cause == P2LaneCause.Theft && e.ShipmentKey == "fork-theft") &&
            savedEvents.State.P2Policies!.Single() is { Claimed: true, Paid: > 0 },
            "Theft lane events or claimed insurance state did not survive save and restore.");
    }
}

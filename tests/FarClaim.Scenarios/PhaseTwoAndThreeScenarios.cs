using System.Linq;
using FarClaim.Core;
using FarClaim.Scenarios;

internal static class PhaseTwoAndThreeScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private static readonly SectorId Neighbor = Catalog.Neighbors(Catalog.Home)[0];

    public static void OpportunitiesAndPrivileges()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 5000;
        game.State.Progress.VisitedMask |= 1 << Neighbor.Value;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Exchange | Facilities.Depot | Facilities.Relay;
        home.Level = 3;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 80, Alloy: 60);
        home.Funds = 500;
        var dest = game.At(Neighbor);
        dest.Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 170,
            Level = 1, SupplySeconds = 4, Stock = new(Cells: 0)
        };
        dest.Controller = Banner.Freehold;
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        Check.Tick(game, 5 * Second);
        var opportunity = game.OpenOpportunities().FirstOrDefault();
        Check.That(opportunity is not null && opportunity.Status == OpportunityStatus.Open && opportunity.Units >= 5,
            "Low relay cell stock did not generate a supply opportunity through SupplyForecast.");
        var id = opportunity!.Id;
        var quote = game.QuoteOpportunityResponse(id);
        Check.That(quote.Blocker is null && quote.Revision == opportunity.Revision && quote.UnitsAvailable >= 5 &&
            game.OpenOpportunities().Single(o => o.Id == id).HeldCredits == 0 &&
            game.FindOpportunity(id)!.UnitsReserved == 0 && game.State.Tick >= 0,
            "Opportunity quote was blocked or changed state before acceptance.");
        // The fixture injects starting stock, funds and credits directly after creation.
        game.State.EconomyOriginCredits = null;
        Check.That(game.AuditEconomy().CreditsConserved, "The rebased opportunity fixture did not open conserved.");
        var creditsBefore = game.Credits;
        var units = Math.Min(quote.UnitsAvailable, 6);
        Check.Give(game, new AcceptOpportunity(id, units, quote.Revision));
        var accepted = game.FindOpportunity(id)!;
        Check.That(game.Credits == creditsBefore - units * quote.RewardPerUnit &&
            accepted.Status == OpportunityStatus.Accepted &&
            accepted.UnitsReserved == units && accepted.HeldCredits == units * quote.RewardPerUnit,
            "Accepting the opportunity did not hold one payment per reserved tonne.");
        Check.That(game.AuditEconomy() is { CreditsConserved: true, LedgerValid: true } escrowAudit,
            $"Opportunity escrow drifted from whole-world credits: {game.AuditEconomy().Failure}");
        var stale = game.Execute(new AcceptOpportunity(id, 1, quote.Revision));
        Check.That(!stale.Ok && game.Credits == creditsBefore - units * quote.RewardPerUnit,
            "A stale quote displaced the accepted reservation or charged twice.");
        Check.Give(game, new CancelOpportunity(id));
        Check.That(game.Credits == creditsBefore && game.FindOpportunity(id) is { Status: OpportunityStatus.Cancelled } cancelled &&
            cancelled.HeldCredits == 0, "Cancelling the opportunity did not release its hold once.");
        Check.That(game.AuditEconomy().CreditsConserved, "Cancelling the opportunity lost or duplicated its escrow.");

        // Long campaigns can reach 56+ closed records. A scan that opens a new
        // supply opportunity must still keep the bounded 64-entry document valid.
        var retention = game.State.Opportunities!;
        while (retention.Count < 64)
        {
            var oldId = ++game.State.NextOpportunityId;
            retention.Add(new SupplyOpportunity
            {
                Id = oldId, CauseKey = $"relay-cells:{Catalog.Home.Value}", Episode = 1, Sector = Catalog.Home,
                Material = Material.Cells, Units = 1, RewardPerUnit = 18, Revision = 1, CreatedTick = 0,
                DeadlineTick = Second, ClosedTick = game.State.Tick, Status = OpportunityStatus.Cancelled,
                Evidence = "retention"
            });
        }
        Check.Tick(game, 5 * Second);
        var opportunitiesAfterCap = game.State.Opportunities!;
        var activeAfterCap = opportunitiesAfterCap.Count(item =>
            item.Status is OpportunityStatus.Open or OpportunityStatus.Accepted);
        Check.That(activeAfterCap > 0 && opportunitiesAfterCap.Count <= 64,
            "A supply-opportunity scan at the 64-entry cap grew past the saved document bound.");
        Campaign.Deserialize(game.Serialize());

        var solved = Campaign.New(41703);
        Check.Park(solved, Catalog.Home);
        solved.Of(Banner.Freehold).Credits = 4000;
        solved.State.Progress.VisitedMask |= 1 << Neighbor.Value;
        solved.Local.Port!.Facilities |= Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        solved.Local.Port.Level = 3;
        solved.Local.Port.SupplySeconds = 18;
        solved.Local.Port.Stock = new(Cells: 80, Alloy: 60);
        solved.Local.Port.Funds = 500;
        solved.At(Neighbor).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 170,
            Level = 1, SupplySeconds = 4
        };
        solved.At(Neighbor).Controller = Banner.Freehold;
        solved.State.Ships.RemoveAll(s => s.Id != solved.Flagship.Id);
        Check.Tick(solved, 5 * Second);
        var open = solved.OpenOpportunities().FirstOrDefault();
        Check.That(open is not null, "Second fixture did not create an opportunity.");
        Check.Give(solved, new AcceptOpportunity(open!.Id, Math.Min(5, solved.QuoteOpportunityResponse(open.Id).UnitsAvailable),
            solved.QuoteOpportunityResponse(open.Id).Revision));
        var deliveredId = open.Id;
        Check.Give(solved, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = solved.State.Ships[^1];
        Check.Give(solved, new Recruit(hauler.Id, hauler.RequiredCrew));
        var deliverUnits = Math.Min(5, solved.FindOpportunity(deliveredId)!.UnitsReserved);
        var reservedBefore = solved.FindOpportunity(deliveredId)!.UnitsReserved;
        var heldBefore = solved.FindOpportunity(deliveredId)!.HeldCredits;
        var rewardPerUnit = solved.FindOpportunity(deliveredId)!.RewardPerUnit;
        hauler.Sector = Catalog.Home;
        hauler.Next = Neighbor;
        hauler.TransitSeconds = 1;
        hauler.Fuel = 12;
        hauler.Cargo = new(Cells: deliverUnits);
        solved.State.LatestFreightId = Math.Max(solved.State.LatestFreightId, 1);
        hauler.Freight = new(new FreightId(solved.State.LatestFreightId),
            new FreightTerms(Catalog.Home, Neighbor, Banner.Freehold, Banner.Freehold, Material.Cells, deliverUnits,
                10, 20, 43), (solved.State.Tick / Second + 180) * Second, FreightPhase.Loaded);
        var carrierBefore = solved.Credits;
        Check.Tick(solved, Second);
        var after = solved.FindOpportunity(deliveredId)!;
        Check.That(after.UnitsFilled == deliverUnits && after.UnitsReserved == reservedBefore - deliverUnits &&
            after.HeldCredits == heldBefore - deliverUnits * rewardPerUnit &&
            solved.Credits >= carrierBefore + deliverUnits * rewardPerUnit,
            "Verified freight delivery did not settle the accepted opportunity exactly once.");

        // Branch privilege converts real branch receipts into an offer; declining keeps the record.
        var privilegeFixture = Campaign.Deserialize(solved.Serialize());
        var offer = privilegeFixture.QuoteBranchPrivilege(Branch.Transit);
        Check.That(offer.Eligible && offer.Blocker is null && privilegeFixture.CompanySummary(Branch.Transit).VerifiedServices >= 1,
            $"Completed freight receipts did not enable the Transit privilege offer: {offer.Blocker}");
        Check.Give(privilegeFixture, new DeclineBranchPrivilege(Branch.Transit));
        Check.That(privilegeFixture.CompanySummary(Branch.Transit).VerifiedServices >= 1 &&
            !privilegeFixture.HasActivePrivilege(Branch.Transit),
            "Declining a privilege confiscated the earned branch record or activated the privilege.");
        Check.Give(privilegeFixture, new ClaimBranchPrivilege(Branch.Transit));
        Check.That(privilegeFixture.HasActivePrivilege(Branch.Transit),
            "Accepted branch privilege was not active.");
        var restored = Campaign.Deserialize(privilegeFixture.Serialize());
        Check.That(restored.HasActivePrivilege(Branch.Transit), "Branch privilege did not survive save and restore.");
    }

    public static void AgreementsReportsAndInsurance()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 5000;
        game.State.Progress.VisitedMask |= 1 << Neighbor.Value;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Exchange | Facilities.Depot | Facilities.Relay;
        home.Level = 3;
        home.SupplySeconds = 18;
        home.Stock = new(Cells: 80);
        home.Funds = 500;
        var dest = game.At(Neighbor);
        dest.Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay | Facilities.Exchange,
            Integrity = 170, Level = 1, SupplySeconds = 4, Stock = new(Cells: 0), Funds = 500
        };
        dest.Controller = Banner.Freehold;
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);

        // A full history must be saveable immediately after a booking and
        // again on a scan tick, without evicting its funded obligation.
        var full = Campaign.Deserialize(game.Serialize());
        full.State.NextOpportunityId = 64;
        full.State.Opportunities = Enumerable.Range(1, 64).Select(id => new SupplyOpportunity
        {
            Id = id, CauseKey = $"old:{id}", Episode = 1, Sector = Neighbor, Material = Material.Cells,
            Units = 1, RewardPerUnit = 18, Revision = 1, Status = OpportunityStatus.Expired
        }).ToList();
        Check.Give(full, new SignAgreement(Catalog.Home, Neighbor, Material.Cells, 1, 250, 2, 20, 0));
        full = Campaign.Deserialize(full.Serialize());
        Check.That(full.State.Opportunities!.Count == 64 && full.FindOpportunity(65)?.HeldCredits == 250,
            "Booking at capacity lost the funded agreement or exceeded save limits.");
        Check.Tick(full, 5 * Second);
        full = Campaign.Deserialize(full.Serialize());
        Check.That(full.State.NextOpportunityId > 65 && full.State.Opportunities!.Count == 64 &&
            full.FindOpportunity(65)?.HeldCredits == 250, "Relay scan evicted an active agreement or failed to make room.");

        var agreementQuote = game.QuoteSupplyAgreement(Catalog.Home, Neighbor, Material.Cells, 2, 20, 3, 20, 0);
        Check.That(agreementQuote.Blocker is null && agreementQuote.PricePerPeriod == 40 &&
            agreementQuote.FutureExposure == 80, $"Agreement quote incomplete: {agreementQuote}.");
        Check.Give(game, new SignAgreement(Catalog.Home, Neighbor, Material.Cells, 2, 20, 3, 20, 0));
        var agreement = game.Agreements.Single();
        Check.That(agreement.PeriodsBooked == 1 && game.State.Opportunities!.Any(o => o.CauseKey.StartsWith("agreement:")) &&
            game.AgreementCalendar().Count == 1 &&
            game.Inventory(Neighbor, Material.Cells).PrivateInbound == 0,
            "Agreement booked funds or changed inbound inventory instead of keeping future exposure separate.");
        Check.Tick(game, 21 * Second);
        Check.That(agreement.PeriodsBooked == 2, "Second agreement period did not book when due.");
        game.Of(Banner.Freehold).Credits = 0;
        Check.Tick(game, 21 * Second);
        Check.That(agreement.Breached && !agreement.Active &&
            dest.Port.Funds > 500 && agreement.Note!.Contains("Breached", StringComparison.Ordinal),
            "Unfunded agreement tranche did not breach and settle its penalty.");
        var savedAgreement = Campaign.Deserialize(game.Serialize());
        Check.That(savedAgreement.Agreements.Single().Breached, "Agreement state did not survive save and restore.");

        // Observation reports: permitted buyers pay once each, exclusivity and staleness respected.
        var reports = Campaign.New(41704);
        Check.Park(reports, Catalog.Home);
        reports.Of(Banner.Freehold).Credits = 1000;
        Check.Give(reports, new PublishObservationReport(Catalog.Home, Material.Cells, false));
        var report = reports.State.TradeReports!.Single();
        Check.That(report.Confidence == 100 && report.Uncertainty == 0 && report.Method == "local" &&
            report.PermittedBuyers.Count >= 2, "Observation report lost source, method or permitted buyers.");
        var buyer = (Banner)report.PermittedBuyers[0];
        var buyerCredits = reports.State.Factions.First(f => f.Banner == buyer).Credits;
        var saleQuote = reports.QuoteReportSale(report.Id, buyer, out var canSell);
        Check.That(canSell && saleQuote.Price > 0, $"Report sale quote blocked: {saleQuote.Blocker}");
        Check.That(reports.BuyerDecision(buyer, Catalog.Home, Material.Cells).StartsWith("No verified lead", StringComparison.Ordinal),
            "Buyer without information already had a verified lead.");
        Check.Give(reports, new SellReport(report.Id, buyer));
        Check.That(!reports.QuoteReportSale(report.Id, buyer, out var resaleAllowed).Blocker!.Contains("stale", StringComparison.Ordinal) && !resaleAllowed &&
            reports.State.Factions.First(f => f.Banner == buyer).Credits == buyerCredits - saleQuote.Price,
            "Report sale did not pay once from the named buyer or allowed duplicate resale.");
        Check.That(!reports.Execute(new SellReport(report.Id, buyer)).Ok &&
            reports.State.Factions.First(f => f.Banner == buyer).Credits == buyerCredits - saleQuote.Price,
            "Duplicate report sale moved credits.");
        Check.Give(reports, new ActOnReport(report.Id, buyer));
        Check.That(reports.BuyerDecision(buyer, Catalog.Home, Material.Cells).StartsWith("Act on verified report", StringComparison.Ordinal),
            "Buyer with information did not change its decision.");
        Check.Give(reports, new PublishObservationReport(Catalog.Home, Material.Alloy, true, buyer));
        var exclusive = reports.State.TradeReports!.Last();
        var otherBuyer = Catalog.Banners.First(b => b != Banner.Freehold && b != buyer);
        Check.That(!reports.Execute(new SellReport(exclusive.Id, otherBuyer)).Ok, "Exclusive report was resold to another buyer.");
        Check.Tick(reports, 300 * Second);
        Check.That(!reports.Execute(new SellReport(report.Id, otherBuyer)).Ok, "Stale/disconnected observation was still sellable.");

        // Route risk, funded escort request and finite insurance reserve.
        var risk = Campaign.New(41705);
        Check.Park(risk, Catalog.Home);
        risk.Of(Banner.Freehold).Credits = 2000;
        risk.Local.Port!.Facilities |= Facilities.Shipyard;
        risk.Local.Port.Funds += 500;
        var neighbor = Catalog.Neighbors(Catalog.Home)[0];
        risk.At(neighbor).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 170,
            Level = 1, SupplySeconds = 8, Funds = 200
        };
        risk.At(neighbor).Controller = Banner.Freehold;
        risk.RecordRouteObservation(Catalog.Home, neighbor, "loss", 200);
        var firstRisk = risk.RouteRisk(Catalog.Home, neighbor);
        Check.That(firstRisk.Samples == 1 && firstRisk.UncertaintyPercent == 100 && firstRisk.Losses == 1,
            "New lane risk did not show small sample and uncertainty.");
        risk.RecordRouteObservation(Catalog.Home, neighbor, "loss", 200);
        var secondRisk = risk.RouteRisk(Catalog.Home, neighbor);
        Check.That(secondRisk.Losses == 2 && secondRisk.EscortRequested &&
            risk.State.EscortRequests!.Any(r => r.Source == Catalog.Home && r.Destination == neighbor && r.Bounty > 0),
            "Repeated losses did not create a funded escort request.");
        Check.Give(risk, new Commission(Hull.Hauler, Catalog.Home));
        var insured = risk.State.Ships[^1];
        Check.Give(risk, new Recruit(insured.Id, insured.RequiredCrew));
        risk.State.LatestFreightId = 1;
        insured.Freight = new(new FreightId(1),
            new FreightTerms(Catalog.Home, neighbor, Banner.Freehold, Banner.Freehold, Material.Cells, 5, 10, 20, 43),
            (risk.State.Tick / Second + 180) * Second, FreightPhase.Loaded);
        var quote = risk.QuoteInsurance(insured.Id, 200, InsuranceCause.HullLoss);
        Check.That(quote.Blocker is null && quote.Premium > 0 && quote.SampleSize >= 0 && quote.UncertaintyPercent >= 0,
            $"Insurance quote incomplete: {quote}.");
        Check.Give(risk, new BindInsurance(insured.Id, 200, InsuranceCause.HullLoss));
        Check.That(risk.State.InsurancePolicies!.Single().Active && risk.State.InsuranceReserve > 0,
            "Insurance policy did not collect a finite reserve premium.");
        var creditsBeforeClaim = risk.Credits;
        var terms = insured.Freight.Terms;
        insured.Freight = null;
        insured.LastFreight = new FreightReceipt(new(1), terms, FreightOutcome.VesselLost, risk.State.Tick);
        Check.Tick(risk, Second);
        var policy = risk.State.InsurancePolicies!.Single();
        Check.That(policy.Claimed && policy.Paid > 0 && risk.Credits == creditsBeforeClaim + policy.Paid,
            "Verified hull loss did not pay the policy once from the finite reserve.");
        var paid = policy.Paid;
        Check.Tick(risk, Second);
        Check.That(policy.Paid == paid && risk.Credits == creditsBeforeClaim + paid, "Duplicate loss paid twice.");
        Check.Give(risk, new RecoverInsuredProperty(insured.Id, Math.Min(paid, 10)));
        Check.That(policy.Recovered > 0 && risk.State.InsuranceReserve > 0,
            "Later recovered property was not settled against the claim.");
    }

    public static void SitesTechnologyArtifactsAndRescue()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 3000;
        game.AwardOperationalData(200);
        game.Local.Port!.Facilities |= Facilities.Exchange | Facilities.Depot | Facilities.Relay | Facilities.Shipyard;
        game.Local.Port.Level = 3;
        game.Local.Port.SupplySeconds = 18;
        game.Local.Port.Stock = new(Ore: 10, Cells: 40, Alloy: 40);
        game.State.Ships.RemoveAll(s => s.Id != game.Flagship.Id);
        Check.Give(game, new LaunchScanProbe(Catalog.Home));
        var site = game.DiscoverySites.First();
        var generation = site.Generation;
        Check.That(site.Status == DiscoveryStatus.Reported && site.Remaining == site.SeedUnits && site.Sector == Catalog.Home,
            "Probe did not create a stable reported discovery site.");
        var savedSite = Campaign.Deserialize(game.Serialize());
        Check.That(savedSite.DiscoverySites.Single().Generation == generation &&
            savedSite.DiscoverySites.Single().Id == site.Id, "Discovery site identity did not survive save and restore.");
        Check.Give(game, new VerifySite(site.Id));
        Check.That(site.Status == DiscoveryStatus.Verified, "Observation-range verification did not verify the site.");
        var action = site.Kind switch
        {
            DiscoveryKind.DerelictHulk => SiteAction.Strip,
            DiscoveryKind.VolatileVein => SiteAction.Careful,
            DiscoveryKind.PrecursorVault => SiteAction.Study,
            DiscoveryKind.SignalCache => SiteAction.Decode,
            DiscoveryKind.AbandonedStation => SiteAction.Dismantle,
            DiscoveryKind.IceField => SiteAction.Map,
            DiscoveryKind.NavigationBeacon => SiteAction.Survey,
            _ => SiteAction.Recover
        };
        Banner? buyer = action == SiteAction.Map ? Banner.Meridian : null;
        if (buyer is { } b && game.State.Factions.FirstOrDefault(f => f.Banner == b) is { } faction && faction.Credits < 500)
            game.State.Factions.First(f => f.Banner == b).Credits += 500;
        Check.Give(game, new ChooseSite(site.Id, action, buyer));
        Check.That(site.Status is DiscoveryStatus.Reserved or DiscoveryStatus.Exhausted or DiscoveryStatus.Transferred,
            "Site outcome was not claimed with a finite state.");
        var competingAction = site.Kind == DiscoveryKind.DerelictHulk ? SiteAction.Study :
            site.Kind == DiscoveryKind.VolatileVein ? SiteAction.Rush : SiteAction.Study;
        if (site.Status == DiscoveryStatus.Reserved)
        {
            Check.That(!game.Execute(new ChooseSite(site.Id, competingAction)).Ok,
                "Competing site choice claimed the same finite resource twice.");
            var cargoBefore = game.Flagship.Cargo.Total;
            var remainingBefore = site.Remaining;
            Check.Give(game, new WorkSite(site.Id));
            Check.That(site.Remaining == remainingBefore - 1, "Site work did not consume exactly one finite unit.");
            _ = cargoBefore;
            Check.Give(game, new AbandonSite(site.Id));
            Check.That(site.Status == DiscoveryStatus.Abandoned && site.Reserved == 0,
                "Abandoning a reserved site did not close it without granting the unspent balance.");
        }

        // Technology project: paid research consumes inputs, survives save, unlocks measurable bonus.
        var quote = game.QuoteTechnologyProject(TechnologyField.Extraction, Hull.Rig, Catalog.Home);
        Check.That(quote.Blocker is null && quote.Cost > 0 && quote.Data > 0, $"Technology quote blocked: {quote.Blocker}");
        Check.Give(game, new StartTechnology(TechnologyField.Extraction, Hull.Rig, Catalog.Home));
        var project = game.State.TechnologyProjects!.Single();
        var midTech = Campaign.Deserialize(game.Serialize());
        Check.That(midTech.State.TechnologyProjects!.Single().Active, "Technology progress did not survive save.");
        Check.Tick(game, (Campaign.TechnologySeconds + 2) * Second);
        Check.That(game.HasTechnology(TechnologyField.Extraction) && game.TechnologyBonus(TechnologyField.Extraction, 10) > 10 &&
            game.HullBlueprint(Hull.Rig) is { IsOriginal: false, RunsRemaining: >= 1 },
            "Completed technology did not unlock its measurable bonus or prototype run.");
        _ = project;

        // Artifact relocation: one active host, carried effect replaced, cooldown preserved.
        game.Exploration.Relics.Add(RelicKind.AegisMatrix);
        game.Exploration.RelicTriumphCooldownUntil = game.State.Tick + 1234;
        Check.Give(game, new RelocateArtifact(RelicKind.AegisMatrix, ArtifactHostKind.Port, Catalog.Home));
        Check.That(game.ArtifactHost(RelicKind.AegisMatrix) is { Host: ArtifactHostKind.Port } && !game.Exploration.Relics.Contains(RelicKind.AegisMatrix) &&
            game.Exploration.RelicTriumphCooldownUntil == game.State.Tick + 1234,
            "Artifact relocation duplicated custody, left the carried effect active or refreshed cooldown.");
        var savedArtifact = Campaign.Deserialize(game.Serialize());
        Check.That(savedArtifact.ArtifactHost(RelicKind.AegisMatrix) is { Host: ArtifactHostKind.Port } &&
            savedArtifact.Exploration.RelicTriumphCooldownUntil == game.Exploration.RelicTriumphCooldownUntil,
            "Installed artifact host did not survive save and restore.");
        Check.Give(game, new RelocateArtifact(RelicKind.AegisMatrix, ArtifactHostKind.Ship));
        Check.That(game.Exploration.Relics.Contains(RelicKind.AegisMatrix) && game.ArtifactHost(RelicKind.AegisMatrix) is null,
            "Returning an artifact to the ship left a duplicate host.");

        // Lost named officer: one last location and rescue window, recovery reinstates history.
        Check.Give(game, new RecruitOfficer("Lost Officer", OfficerRole.Captain, OfficerTrait.ConvoyRunner));
        var officer = game.Governance.Officers.Last();
        officer.Captive = true;
        officer.LostSector = Catalog.Home;
        officer.RescueUntilTick = game.State.Tick + Campaign.OfficerRescueTicks;
        Check.Give(game, new RecoverLostOfficer(officer.Id, OfficerRecovery.Pickup));
        Check.That(!officer.Captive && officer.AssignedShip is null && officer.LostSector is null,
            "Recovered officer did not return with a vacant slot and retained record.");
        var savedOfficer = Campaign.Deserialize(game.Serialize());
        Check.That(savedOfficer.FindOfficer(officer.Id) is { Captive: false } && savedOfficer.FindOfficer(officer.Id)!.RescueUntilTick == 0,
            "Officer recovery state did not survive save and restore.");
    }
}

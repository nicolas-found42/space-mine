using FarClaim.Core;
using FarClaim.Scenarios;
using System.Numerics;

internal static class PhaseThreeCompletionScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private static readonly SectorId Neighbor = Catalog.Neighbors(Catalog.Home)[0];
    private static readonly SectorId NeighborTwo = Catalog.Neighbors(Catalog.Home)[1];

    public static void PhaseThreeCompletion()
    {
        RivalExpeditionsAndDisputedRights();
        FactionLicensesAndRecoveredTechnology();
        HullRecoveryAndTow();
        SiteOutcomeExtensions();
        EvidenceProvenanceAndLabRelocation();
        ArtifactHostsAndCaptureClaims();
    }

    private static void Accept(ActionResult result, string label) =>
        Check.That(result.Ok, $"{label}: {result.Message}");

    private static void Reject(ActionResult result, string label) =>
        Check.That(!result.Ok, $"{label} unexpectedly succeeded: {result.Message}");

    private static void Give3(Campaign game, Command command)
    {
        var result = game.ExecutePhaseThree(command);
        Check.That(result.Ok, $"{command}: {result.Message}");
    }

    private static DiscoverySite AddSite(Campaign game, SectorId sector, DiscoveryKind kind, int units = 3,
        DiscoveryStatus status = DiscoveryStatus.Verified, int reserved = 0, SiteAction? action = null)
    {
        var list = game.State.DiscoverySites ??= [];
        var site = new DiscoverySite
        {
            Id = ++game.State.NextDiscoverySiteId, Generation = game.State.Seed * 17 + sector.Value,
            Sector = sector, Kind = kind, Status = status, Remaining = units, SeedUnits = units,
            Reserved = Math.Min(reserved, units), ReservedAction = action, Discoverer = Banner.Freehold,
            DiscoveredTick = game.State.Tick, ExpiryTick = game.State.Tick + 600L * Second
        };
        list.Add(site);
        return site;
    }

    private static void PlaceFlagship(Campaign game, SectorId sector)
    {
        var ship = game.Flagship;
        ship.Sector = sector;
        ship.Next = sector;
        ship.TransitSeconds = 0;
        ship.Docked = false;
        ship.Position = Vector2.UnitY * 105;
        ship.Velocity = Vector2.Zero;
    }

    private static Ship PrepareRivalShip(Campaign game, Banner banner, SectorId sector)
    {
        var ship = game.State.Ships.FirstOrDefault(s => s.Alive && s.Banner == banner && s.Id != game.State.Flagship);
        Check.That(ship is not null, $"No seeded rival ship for {banner}.");
        ship!.Sector = sector;
        ship.Next = sector;
        ship.TransitSeconds = 0;
        ship.Fuel = 12;
        ship.Crew = Math.Max(ship.Crew, ship.RequiredCrew);
        ship.Freight = null;
        ship.Shipment = null;
        ship.Withdrawal = null;
        ship.Status = "Available for expedition";
        return ship;
    }

    private static Ship BuildShip(Campaign game, Hull hull)
    {
        Check.Give(game, new Commission(hull, Catalog.Home));
        return game.State.Ships[^1];
    }

    private static void SetSlipway(Campaign game)
    {
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 6000;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Shipyard | Facilities.Refinery | Facilities.Relay | Facilities.Depot;
        home.Level = Math.Max(home.Level, 1);
        home.SupplySeconds = 18;
        home.Integrity = Math.Max(home.Integrity, 150);
        home.Stock = new(Ore: 10, Alloy: 80, Cells: 60);
        home.Funds = Math.Max(home.Funds, 1000);
    }

    // ----------------------------------------------------------------- 3D

    private static void RivalExpeditionsAndDisputedRights()
    {
        var game = Campaign.New(41702);
        SetSlipway(game);
        game.State.Exploration?.BannerIntel.AsSpan().Clear();
        var site = AddSite(game, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        PrepareRivalShip(game, Banner.Meridian, Catalog.Home);
        var quote = game.QuoteRivalExpedition(site.Id, Banner.Meridian, SiteAction.Strip, RivalClaimTerms.Exclusive);
        Check.That(quote.Blocker is null && quote.Ship is not null && quote.Cost > 0 && quote.TravelSeconds >= 8 &&
            quote.WorkSeconds > 0, $"Rival expedition quote failed: {quote.Blocker}");
        var meridianBefore = game.Of(Banner.Meridian).Credits;
        var merc = game.State.Factions.Sum(f => (long)f.Credits);
        Give3(game, new DeployRivalExpedition(site.Id, Banner.Meridian, SiteAction.Strip));
        var claim = game.RivalSiteClaims.Single();
        Check.That(claim.Id == 1 && claim.Status == RivalClaimStatus.Reserved && claim.Ship == quote.Ship &&
            claim.HeldCredits == quote.Cost && game.Of(Banner.Meridian).Credits == meridianBefore - quote.Cost &&
            game.State.Factions.Sum(f => (long)f.Credits) + game.RivalSiteClaims.Sum(c => (long)c.HeldCredits) == merc,
            "Rival deployment did not hold credits once with a real ship and stable ID.");
        Check.That(game.RivalExpeditionWarnings().Count == 0, "Unobserved rival plan leaked a warning at zero intel.");
        var midSave = Campaign.Deserialize(game.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(midSave.State) && midSave.RivalSiteClaims.Single().Id == claim.Id &&
            midSave.RivalSiteClaims.Single().HeldCredits == claim.HeldCredits,
            "Rival claim identity or escrow did not survive save and restore.");
        game.Exploration.BannerIntel[(int)Banner.Meridian] = 25;
        var warning = game.RivalExpeditionWarnings().Single();
        Check.That(warning.ClaimId == claim.Id && warning.Banner == Banner.Meridian && warning.Status == RivalClaimStatus.Reserved,
            "Observed rival plan did not surface a gated warning.");
        PrepareRivalShip(game, Banner.Cinder, Catalog.Home);
        Reject(game.DeployRivalExpedition(new DeployRivalExpedition(site.Id, Banner.Cinder, SiteAction.Strip)),
            "Second exclusive rival claim");
        Check.That(game.RivalSiteClaims.Count == 1, "A second exclusive claim was admitted on the same site.");
        game.State.Tick = claim.WorkDoneTick + 1;
        game.StepPhaseThreeSystems();
        Check.That(claim.Status == RivalClaimStatus.Returning && site.Status == DiscoveryStatus.Transferred &&
            site.RightsOwner == Banner.Meridian && claim.HeldCredits == 0 && !claim.Refunded,
            "Rival expedition did not travel, work and take one ownership after committed time.");
        game.State.Tick = claim.ReturnDoneTick + 1;
        game.StepPhaseThreeSystems();
        Check.That(claim.Status == RivalClaimStatus.Completed && game.Find(claim.Ship)!.Sector == claim.Home,
            "Rival ship did not return home with a completed claim.");
        Reject(game.Execute(new ChooseSite(site.Id, SiteAction.Study)), "Freehold claim on rival-owned site");
        Check.That(Campaign.ValidPhaseThreeSystems(game.State), "Rival claim invalidated phase-three state.");

        // Withdrawal refunds once; a second claimant wins after abandonment/withdrawal with a new stable ID.
        var withdrawGame = Campaign.New(41702);
        SetSlipway(withdrawGame);
        var site2 = AddSite(withdrawGame, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        var meridian = PrepareRivalShip(withdrawGame, Banner.Meridian, Catalog.Home);
        var startCredits = withdrawGame.Of(Banner.Meridian).Credits;
        Give3(withdrawGame, new DeployRivalExpedition(site2.Id, Banner.Meridian, SiteAction.Study));
        var first = withdrawGame.RivalSiteClaims.Single();
        Give3(withdrawGame, new WithdrawRivalSiteClaim(first.Id));
        Check.That(first.Status == RivalClaimStatus.Withdrawn && first.Refunded && first.HeldCredits == 0 &&
            withdrawGame.Of(Banner.Meridian).Credits == startCredits &&
            withdrawGame.Find(meridian.Id)!.Status == "Standing by",
            "Withdrawal did not refund exactly once and release the real ship.");
        var afterRefund = withdrawGame.Of(Banner.Meridian).Credits;
        withdrawGame.StepPhaseThreeSystems();
        Check.That(withdrawGame.Of(Banner.Meridian).Credits == afterRefund, "Withdrawn claim refunded twice.");
        PrepareRivalShip(withdrawGame, Banner.Cinder, Catalog.Home);
        Give3(withdrawGame, new DeployRivalExpedition(site2.Id, Banner.Cinder, SiteAction.Study));
        var second = withdrawGame.RivalSiteClaims.Last();
        Check.That(second.Id > first.Id && second.Banner == Banner.Cinder, "A second claimant did not receive a stable newer ID after withdrawal.");

        // Sale fork: unaffordable buyer rejected, capable buyer pays once; intercepted expedition refunds.
        var saleGame = Campaign.New(41702);
        SetSlipway(saleGame);
        var site3 = AddSite(saleGame, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        PrepareRivalShip(saleGame, Banner.Meridian, Catalog.Home);
        saleGame.Of(Banner.Meridian).Credits = 10;
        Check.That(saleGame.QuoteRivalExpedition(site3.Id, Banner.Meridian, SiteAction.Strip, RivalClaimTerms.Exclusive)
                .Blocker?.Contains("cannot fund", StringComparison.OrdinalIgnoreCase) == true,
            "Unaffordable rival bid did not report its funding blocker.");
        saleGame.Of(Banner.Meridian).Credits = 120;
        Give3(saleGame, new DeployRivalExpedition(site3.Id, Banner.Meridian, SiteAction.Strip));
        var saleClaim = saleGame.RivalSiteClaims.Single();
        var salePrice = 45 + site3.Remaining * 12;
        Reject(saleGame.RespondRivalSiteClaim(new RespondRivalSiteClaim(saleClaim.Id, RivalSiteResponse.SellExclusive)),
            "Unaffordable exclusive sale");
        Check.That(site3.Status != DiscoveryStatus.Transferred && site3.RightsOwner is null,
            "Failed sale transferred ownership.");
        saleGame.Of(Banner.Meridian).Credits = salePrice + 20;
        var homeBefore = saleGame.Credits;
        Give3(saleGame, new RespondRivalSiteClaim(saleClaim.Id, RivalSiteResponse.SellExclusive));
        Check.That(site3.RightsOwner == Banner.Meridian && site3.Status == DiscoveryStatus.Transferred &&
            saleGame.Credits == homeBefore + salePrice && saleClaim.Status == RivalClaimStatus.Completed,
            "Capable exclusive sale did not transfer one owner or pay once.");

        var interceptGame = Campaign.New(41702);
        SetSlipway(interceptGame);
        var site4 = AddSite(interceptGame, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        PrepareRivalShip(interceptGame, Banner.Meridian, Catalog.Home);
        Give3(interceptGame, new DeployRivalExpedition(site4.Id, Banner.Meridian, SiteAction.Strip));
        var intercepted = interceptGame.RivalSiteClaims.Single();
        var factionBeforeLoss = interceptGame.Of(Banner.Meridian).Credits;
        interceptGame.Find(intercepted.Ship)!.HitPoints = 0;
        interceptGame.State.Tick = intercepted.TravelStartTick + 1;
        interceptGame.StepPhaseThreeSystems();
        Check.That(intercepted.Status == RivalClaimStatus.Failed && intercepted.Refunded &&
            interceptGame.Of(Banner.Meridian).Credits == factionBeforeLoss + intercepted.Price &&
            site4.RightsOwner is null,
            "Intercepted expedition did not fail, refund once and leave the site unowned.");

        var arbGame = Campaign.New(41702);
        SetSlipway(arbGame);
        var site5 = AddSite(arbGame, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        PrepareRivalShip(arbGame, Banner.Meridian, Catalog.Home);
        arbGame.Of(Banner.Meridian).Credits = 500;
        Give3(arbGame, new DeployRivalExpedition(site5.Id, Banner.Meridian, SiteAction.Strip));
        var arbClaim = arbGame.RivalSiteClaims.Single();
        Reject(arbGame.RespondRivalSiteClaim(new RespondRivalSiteClaim(arbClaim.Id, RivalSiteResponse.Arbitration)),
            "Arbitration without treaty");
        Check.Give(arbGame, new SignTreaty(Banner.Meridian, TreatyKind.Access, null, 0, 0));
        var relationBefore = arbGame.Between(Banner.Freehold, Banner.Meridian);
        var arbCreditsBefore = arbGame.Of(Banner.Meridian).Credits;
        Give3(arbGame, new RespondRivalSiteClaim(arbClaim.Id, RivalSiteResponse.Arbitration));
        Check.That(arbClaim.Status == RivalClaimStatus.Arbitrated && arbClaim.Refunded &&
            arbGame.Of(Banner.Meridian).Credits == arbCreditsBefore + arbClaim.Price &&
            site5.RightsOwner == Banner.Freehold && arbGame.Between(Banner.Freehold, Banner.Meridian) == relationBefore &&
            relationBefore != Relation.War,
            "Treaty arbitration did not preserve one owner, refund escrow and prevent hostility.");

        var jointGame = Campaign.New(41702);
        SetSlipway(jointGame);
        var site6 = AddSite(jointGame, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        PrepareRivalShip(jointGame, Banner.Meridian, Catalog.Home);
        Give3(jointGame, new DeployRivalExpedition(site6.Id, Banner.Meridian, SiteAction.Strip));
        var jointClaim = jointGame.RivalSiteClaims.Single();
        Give3(jointGame, new RespondRivalSiteClaim(jointClaim.Id, RivalSiteResponse.Join));
        Check.That(jointClaim.Terms == RivalClaimTerms.Joint && jointClaim.JointApproved &&
            site6.RightsOwner == Banner.Freehold, "Joint excavation did not keep one Freehold owner with consent.");
        jointGame.State.Tick = jointClaim.WorkDoneTick + 1;
        jointGame.StepPhaseThreeSystems();
        Check.That(jointClaim.Status == RivalClaimStatus.Returning && site6.Status != DiscoveryStatus.Transferred &&
            site6.Remaining == 2 && site6.RightsOwner == Banner.Freehold,
            "Joint excavation did not share finite yield under one owner.");

        var concessionGame = Campaign.New(41702);
        SetSlipway(concessionGame);
        var site7 = AddSite(concessionGame, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        PrepareRivalShip(concessionGame, Banner.Meridian, Catalog.Home);
        Give3(concessionGame, new DeployRivalExpedition(site7.Id, Banner.Meridian, SiteAction.Strip));
        var concessionClaim = concessionGame.RivalSiteClaims.Single();
        Give3(concessionGame, new RespondRivalSiteClaim(concessionClaim.Id, RivalSiteResponse.Concession));
        Check.That(concessionClaim.Terms == RivalClaimTerms.Concession && site7.RightsOwner == Banner.Meridian &&
            concessionClaim.ConcessionEndTick > concessionGame.State.Tick,
            "Concession did not grant time-limited rights with an end date.");
        concessionGame.State.Tick = concessionClaim.WorkDoneTick + 1;
        concessionGame.StepPhaseThreeSystems();
        concessionGame.State.Tick = concessionClaim.ReturnDoneTick + 1;
        concessionGame.StepPhaseThreeSystems();
        Check.That(concessionClaim.Status == RivalClaimStatus.Completed && site7.RightsOwner == Banner.Meridian,
            "Concession claim did not complete while its term ran.");
        concessionGame.State.Tick = concessionClaim.ConcessionEndTick + 1;
        concessionGame.StepPhaseThreeSystems();
        Check.That(concessionClaim.ConcessionExpired && site7.RightsOwner is null,
            "Expired concession did not return rights to the prior owner.");

        var contestGame = Campaign.New(41702);
        SetSlipway(contestGame);
        var site8 = AddSite(contestGame, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        Check.Give(contestGame, new ChooseSite(site8.Id, SiteAction.Strip));
        Check.That(site8.Status == DiscoveryStatus.Reserved && site8.Reserved == 3, "Freehold site reservation fixture failed.");
        PrepareRivalShip(contestGame, Banner.Meridian, Catalog.Home);
        Give3(contestGame, new DeployRivalExpedition(site8.Id, Banner.Meridian, SiteAction.Strip));
        var contestClaim = contestGame.RivalSiteClaims.Single();
        Give3(contestGame, new RespondRivalSiteClaim(contestClaim.Id, RivalSiteResponse.Contest));
        contestGame.State.Tick = contestClaim.WorkDoneTick + 1;
        contestGame.StepPhaseThreeSystems();
        Check.That(contestClaim.Status == RivalClaimStatus.Failed && contestClaim.Refunded &&
            site8.Status == DiscoveryStatus.Reserved && site8.RightsOwner is null,
            "Committed-work contest did not award the reservation to Freehold or refund the loser once.");
        Check.Give(contestGame, new AbandonSite(site8.Id));
        Check.That(site8.Status == DiscoveryStatus.Abandoned && site8.Remaining > 0,
            "Abandoning a partially stripped site closed its unspent balance.");
        var nextClaimGame = contestGame;
        var abandonedClaim = new DeployRivalExpedition(site8.Id, Banner.Meridian, SiteAction.Strip);
        Give3(nextClaimGame, abandonedClaim);
        var secondClaim = nextClaimGame.RivalSiteClaims.Last();
        Check.That(secondClaim.Id > contestClaim.Id && secondClaim.Status == RivalClaimStatus.Reserved,
            "A second claimant could not reserve an abandoned site with a stable new ID.");
        nextClaimGame.State.Tick = secondClaim.WorkDoneTick + 1;
        nextClaimGame.StepPhaseThreeSystems();
        Check.That(secondClaim.Status == RivalClaimStatus.Returning && site8.RightsOwner == Banner.Meridian &&
            site8.Status == DiscoveryStatus.Transferred,
            "A second claimant did not win one ownership after abandonment.");

        var withdrawReservationGame = Campaign.New(41702);
        SetSlipway(withdrawReservationGame);
        var site9 = AddSite(withdrawReservationGame, Catalog.Home, DiscoveryKind.DerelictHulk, 3);
        Check.Give(withdrawReservationGame, new ChooseSite(site9.Id, SiteAction.Strip));
        PrepareRivalShip(withdrawReservationGame, Banner.Meridian, Catalog.Home);
        Give3(withdrawReservationGame, new DeployRivalExpedition(site9.Id, Banner.Meridian, SiteAction.Strip));
        var lateClaim = withdrawReservationGame.RivalSiteClaims.Single();
        Give3(withdrawReservationGame, new RespondRivalSiteClaim(lateClaim.Id, RivalSiteResponse.Withdraw));
        Check.That(site9.Status == DiscoveryStatus.Verified && site9.ReservedAction is null,
            "Freehold withdrawal did not clear the competing reservation.");
        withdrawReservationGame.State.Tick = lateClaim.WorkDoneTick + 1;
        withdrawReservationGame.StepPhaseThreeSystems();
        Check.That(site9.RightsOwner == Banner.Meridian && site9.Status == DiscoveryStatus.Transferred,
            "Rival claim did not take ownership after the Freehold withdrawal.");
        Check.That(Campaign.ValidPhaseThreeSystems(withdrawReservationGame.State), "Rival dispute fixtures failed validation.");
    }

    // ----------------------------------------------------------------- 3G

    private static void FactionLicensesAndRecoveredTechnology()
    {
        var meridian = Campaign.FactionTechnologyEmphasisFor(Banner.Meridian);
        var cinder = Campaign.FactionTechnologyEmphasisFor(Banner.Cinder);
        var vesper = Campaign.FactionTechnologyEmphasisFor(Banner.Vesper);
        Check.That(meridian.Doctrine == "Hauling and fabrication" && cinder.Doctrine == "Weapons and armour" &&
            vesper.Doctrine == "Surveys and navigation" && meridian.FocusHull == Hull.Hauler &&
            cinder.FocusHull == Hull.Escort && vesper.FocusHull == Hull.Rig &&
            meridian.FocusModule != cinder.FocusModule && cinder.FocusModule != vesper.FocusModule &&
            meridian.TradeOff != cinder.TradeOff && cinder.TradeOff != vesper.TradeOff &&
            meridian.DomesticSubstitute != vesper.DomesticSubstitute,
            "Faction technology emphases are not distinct.");

        var game = Campaign.New(41702);
        SetSlipway(game);
        Check.That(game.HullProductionRightsBlocker(Hull.Hauler) is not null,
            "A hull without a blueprint or license reported a production right.");
        var quote = game.QuoteTechnologyLicense(Banner.Meridian, LicenseAsset.Hull, Hull.Hauler, default, 2, 600);
        Check.That(quote.Blocker is null && quote.Fee > 0 && quote.DiscountPercent == 25 && quote.ListFee > quote.Fee,
            $"Meridian hull license quote failed: {quote.Blocker}");
        Reject(game.OrderLicensedProduction(new OrderLicensedProduction(1, LicenseAsset.Hull, Hull.Hauler, default, Catalog.Home)),
            "Licensed order without a license");
        game.Of(Banner.Freehold).Credits = 5;
        Reject(game.PurchaseTechnologyLicense(new PurchaseTechnologyLicense(Banner.Meridian, LicenseAsset.Hull, Hull.Hauler, default, 2, 600)),
            "Unaffordable license purchase");
        game.Of(Banner.Freehold).Credits = 3000;
        Give3(game, new PurchaseTechnologyLicense(Banner.Meridian, LicenseAsset.Hull, Hull.Hauler, default, 2, 600));
        var license = game.TechnologyLicenses.Single();
        Check.That(license.Licensor == Banner.Meridian && license.Asset == LicenseAsset.Hull && license.Hull == Hull.Hauler &&
            license.InitialRuns == 2 && license.RunsRemaining == 2 && license.EndTick >= game.State.Tick + 600L * Second - 1 &&
            license.Origin == TechnologyLicenseOrigin.Purchased && game.HullProductionRightsBlocker(Hull.Hauler) is null,
            "Purchased license did not store scope, runs and end date or unlock production rights.");
        Check.That(!game.LicenseProductionAuthorized(license.Id, LicenseAsset.Module, default, Module.Smelter),
            "A hull license incorrectly authorized a module.");
        var savedLicense = Campaign.Deserialize(game.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(savedLicense.State) &&
            savedLicense.TechnologyLicenses.Single().Id == license.Id &&
            savedLicense.IsTechnologyLicenseActive(savedLicense.TechnologyLicenses.Single()),
            "License did not survive save and restore.");
        game.Of(Banner.Freehold).Credits = 3000;
        game.Local.Port!.Stock = new(Alloy: 80, Cells: 60);
        game.Local.Port.Funds = 1000;
        Give3(game, new OrderLicensedProduction(license.Id, LicenseAsset.Hull, Hull.Hauler, default, Catalog.Home));
        var order = game.LicensedProductionOrders.Single();
        Check.That(game.Local.Port.Build is { } build && build.Hull == Hull.Hauler && build.Buyer == Banner.Freehold &&
            license.RunsRemaining == 1 && order.Funded && game.IsFundedOrderHonored(order.Id),
            "Licensed hull order did not consume a run or fund a real yard project.");
        Give3(game, new RevokeTechnologyLicense(license.Id));
        Check.That(license.Revoked && !game.LicenseProductionAuthorized(license.Id, LicenseAsset.Hull, Hull.Hauler, default) &&
            game.LicenseProductionBlocker(license.Id, LicenseAsset.Hull, Hull.Hauler, default)!.Contains("revoked", StringComparison.OrdinalIgnoreCase),
            "Revoked license still authorized a new batch.");
        Check.That(game.IsFundedOrderHonored(order.Id), "Revocation cancelled an already funded order.");
        game.CompleteQueuedHullForSetup(Catalog.Home);
        Check.That(game.Local.Port.Build is null, "Already funded licensed hull did not finish after revocation.");
        Reject(game.OrderLicensedProduction(new OrderLicensedProduction(license.Id, LicenseAsset.Hull, Hull.Hauler, default, Catalog.Home)),
            "New batch on revoked license");

        // Module license and production, then revocation.
        var moduleGame = Campaign.New(41703);
        SetSlipway(moduleGame);
        var moduleQuote = moduleGame.QuoteTechnologyLicense(Banner.Cinder, LicenseAsset.Module, default, Module.Coilgun, 2, 300);
        Check.That(moduleQuote.Blocker is null && moduleQuote.DiscountPercent == 25,
            $"Cinder module license quote failed: {moduleQuote.Blocker}");
        moduleGame.Of(Banner.Freehold).Credits = 3000;
        Give3(moduleGame, new PurchaseTechnologyLicense(Banner.Cinder, LicenseAsset.Module, default, Module.Coilgun, 2, 300));
        var moduleLicense = moduleGame.TechnologyLicenses.Single();
        Give3(moduleGame, new OrderLicensedProduction(moduleLicense.Id, LicenseAsset.Module, default, Module.Coilgun, Catalog.Home));
        Check.That(moduleGame.SpareCount(Catalog.Home, Module.Coilgun) == 1 && moduleLicense.RunsRemaining == 1 &&
            moduleGame.LicensedProductionOrders.Last().Delivered,
            "Licensed module production did not add a real yard spare or consume a run.");
        Give3(moduleGame, new RevokeTechnologyLicense(moduleLicense.Id));
        Reject(moduleGame.OrderLicensedProduction(new OrderLicensedProduction(moduleLicense.Id, LicenseAsset.Module, default, Module.Coilgun, Catalog.Home)),
            "New module batch on revoked license");

        var expiryGame = Campaign.New(41713);
        SetSlipway(expiryGame);
        expiryGame.Of(Banner.Freehold).Credits = 3000;
        Give3(expiryGame, new PurchaseTechnologyLicense(Banner.Meridian, LicenseAsset.Hull, Hull.Hauler, default, 1, 30));
        var expiring = expiryGame.TechnologyLicenses.Single();
        expiryGame.State.Tick += 31 * Second;
        Check.That(!expiryGame.LicenseProductionAuthorized(expiring.Id, LicenseAsset.Hull, Hull.Hauler, default) &&
            expiryGame.HullProductionRightsBlocker(Hull.Hauler) is not null,
            "Expired license still authorized a new hull batch.");
        Reject(expiryGame.OrderLicensedProduction(new OrderLicensedProduction(expiring.Id, LicenseAsset.Hull, Hull.Hauler, default, Catalog.Home)),
            "Rebuild after license expiry");

        // Absent house and invalid catalog item refusal.
        var absentGame = Campaign.New(41704);
        absentGame.State.Config = new CampaignConfig { Seed = absentGame.State.Seed, RivalCount = 1 };
        Check.That(absentGame.QuoteTechnologyLicense(Banner.Vesper, LicenseAsset.Hull, Hull.Rig, default, 1, 120).Blocker is not null,
            "An absent faction issued a license.");
        Check.That(absentGame.QuoteTechnologyLicense(Banner.Meridian, LicenseAsset.Module, default, (Module)999, 1, 120).Blocker is not null,
            "An invalid module was accepted for a license.");
        absentGame.State.Config = null;

        // Recovered sample paths: reverse engineering, sale and installation all consume once.
        var sampleGame = Campaign.New(41705);
        SetSlipway(sampleGame);
        sampleGame.AwardOperationalData(200);
        sampleGame.Of(Banner.Cinder).Credits = 1000;
        var register = sampleGame.RegisterRecoveredSample(new RegisterRecoveredSample(
            LicenseAsset.Hull, Hull.Escort, default, Banner.Cinder, true, "derelict escort site 7", 7, 2));
        Accept(register, "Register recovered hull sample");
        var sample = sampleGame.RecoveredSamples.Single();
        Reject(sampleGame.RegisterRecoveredSample(new RegisterRecoveredSample(
                LicenseAsset.Hull, Hull.Escort, default, Banner.Cinder, true, "derelict escort site 7", 7, 2)),
            "Duplicate recovered sample");
        var cinderStandingBefore = sampleGame.StandingWith(Banner.Cinder);
        var sampleCreditsBefore = sampleGame.Credits;
        var reverseQuote = sampleGame.QuoteReverseEngineerSample(sample.Id, Catalog.Home);
        Check.That(reverseQuote.Blocker is null && reverseQuote.Cost > 0 && reverseQuote.Data > 0,
            $"Reverse engineering quote blocked: {reverseQuote.Blocker}");
        var legalEscortQuote = sampleGame.QuoteTechnologyLicense(Banner.Cinder, LicenseAsset.Hull, Hull.Escort, default, 1, 600);
        Check.That(legalEscortQuote.Blocker is null && reverseQuote.Cost < legalEscortQuote.Fee,
            "Recovered sample path did not contrast with the legal license cost and lead terms.");
        Give3(sampleGame, new ReverseEngineerSample(sample.Id, Catalog.Home));
        Check.That(sample.Consumed && sample.ConsumedBy!.StartsWith("reverse:", StringComparison.Ordinal) &&
            sampleGame.Credits == sampleCreditsBefore - reverseQuote.Cost &&
            sampleGame.StandingWith(Banner.Cinder) == cinderStandingBefore - 6 &&
            sampleGame.HullBlueprint(Hull.Escort) is { IsOriginal: false, RunsRemaining: >= 1 } &&
            sampleGame.TechnologyLicenses.Any(l => l.Origin == TechnologyLicenseOrigin.RecoveredSample && l.Hull == Hull.Escort) &&
            sampleGame.HullProductionRightsBlocker(Hull.Escort) is null,
            "Reverse engineering did not consume the sample once, grant production rights or record the stolen-tech grievance.");
        Reject(sampleGame.ReverseEngineerSample(new ReverseEngineerSample(sample.Id, Catalog.Home)),
            "Duplicate reverse engineering");
        Reject(sampleGame.SellRecoveredSample(new SellRecoveredSample(sample.Id, Banner.Meridian)),
            "Sale of already consumed sample");
        var recoveredLicense = sampleGame.TechnologyLicenses.Last(l => l.Origin == TechnologyLicenseOrigin.RecoveredSample);
        sampleGame.Of(Banner.Freehold).Credits = 3000;
        Give3(sampleGame, new OrderLicensedProduction(
            recoveredLicense.Id, LicenseAsset.Hull, Hull.Escort, default, Catalog.Home));
        Check.That(sampleGame.Local.Port!.Build is { } recoveredBuild && recoveredBuild.Hull == Hull.Escort &&
            recoveredLicense.RunsRemaining == 0 && sampleGame.IsFundedOrderHonored(sampleGame.LicensedProductionOrders.Last().Id),
            "Recovered sample license did not produce the same proposed hull through the yard.");

        var sellSample = sampleGame.RegisterRecoveredSample(new RegisterRecoveredSample(
            LicenseAsset.Module, default, Module.ArcLance, Banner.Cinder, false, "wreck arc lance 8", 8, 1));
        Accept(sellSample, "Register recovered module sample for sale");
        var sellItem = sampleGame.RecoveredSamples.Last();
        sampleGame.Of(Banner.Meridian).Credits = Math.Max(1000, sellItem.Value);
        var saleCreditsBefore = sampleGame.Credits;
        Give3(sampleGame, new SellRecoveredSample(sellItem.Id, Banner.Meridian));
        Check.That(sellItem.Consumed && sellItem.ConsumedBy!.StartsWith("sale:", StringComparison.Ordinal) &&
            sampleGame.Credits == saleCreditsBefore + sellItem.Value,
            "Sample sale did not pay once and consume the sample.");
        Reject(sampleGame.ReverseEngineerSample(new ReverseEngineerSample(sellItem.Id, Catalog.Home)),
            "Reverse engineering a sold sample");

        var installSample = sampleGame.RegisterRecoveredSample(new RegisterRecoveredSample(
            LicenseAsset.Module, default, Module.ArcLance, Banner.Cinder, false, "wreck arc lance 9", 9, 1));
        Accept(installSample, "Register recovered module sample for installation");
        var installItem = sampleGame.RecoveredSamples.Last();
        var yardShip = sampleGame.State.Ships.First(s => s.Banner == Banner.Freehold && s.Sector == Catalog.Home);
        yardShip.Docked = true;
        var install = sampleGame.InstallRecoveredSample(new InstallRecoveredSample(installItem.Id, yardShip.Id));
        Accept(install, "Install recovered module");
        Check.That(installItem.Consumed && yardShip.Fit.Gun == Module.ArcLance &&
            installItem.ConsumedBy!.StartsWith("install:", StringComparison.Ordinal),
            "Recovered module installation did not consume the sample exactly once.");
        Reject(sampleGame.InstallRecoveredSample(new InstallRecoveredSample(installItem.Id, yardShip.Id)),
            "Duplicate recovered module installation");
        var savedSampleGame = Campaign.Deserialize(sampleGame.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(savedSampleGame.State) &&
            savedSampleGame.RecoveredSamples.Count == 3 && savedSampleGame.RecoveredSamples.All(s => s.Consumed),
            "Consumed sample provenance did not survive save and restore.");
    }

    // ----------------------------------------------------------------- 3C

    private static (Campaign Game, Ship Tow, Ship Wreck) RecoveryFixture(int seed, bool withUpgrade = false)
    {
        var game = Campaign.New(seed);
        SetSlipway(game);
        var tow = BuildShip(game, Hull.Hauler);
        tow.Crew = tow.RequiredCrew;
        tow.Fuel = 12;
        tow.TransitSeconds = 0;
        tow.Sector = Catalog.Home;
        tow.Next = Catalog.Home;
        var wreck = BuildShip(game, withUpgrade ? Hull.Escort : Hull.Miner);
        wreck.Sector = Catalog.Home;
        wreck.Next = Catalog.Home;
        wreck.HitPoints = 1f;
        wreck.Crew = 0;
        wreck.TransitSeconds = 0;
        wreck.Status = "Wrecked hull";
        if (withUpgrade) wreck.Fit = wreck.Fit.With(Slot.Gun, Module.ArcLance);
        game.Local.Port!.Stock = new(Alloy: 80, Cells: 60);
        return (game, tow, wreck);
    }

    private static void HullRecoveryAndTow()
    {
        var (game, tow, wreck) = RecoveryFixture(41702);
        wreck.Banner = Banner.Cinder; // title must reconcile to Freehold once complete.
        Check.That(!game.IsHullServiceable(wreck.Id), "A damaged wreck was serviceable before recovery.");
        Reject(game.ReserveHullRecovery(new ReserveHullRecovery(game.Flagship.Id, Catalog.Home)),
            "Recovery of a functioning flagship");
        var quote = game.QuoteHullRecovery(wreck.Id, Catalog.Home);
        Check.That(quote.Blocker is null && quote.TowShip == tow.Id && quote.Parts.Alloy > 0 &&
            quote.Crew == Campaign.HullRecoveryCrew && quote.RecoveryValue > 0 && quote.TravelSeconds >= 8 && quote.RepairSeconds > 0,
            $"Hull recovery quote failed: {quote.Blocker}");
        var stockBefore = game.Local.Port!.Stock;
        var creditsBefore = game.Credits;
        var hullCountBefore = game.State.Ships.Count;
        Give3(game, new ReserveHullRecovery(wreck.Id, Catalog.Home, tow.Id));
        var order = game.HullRecoveryOrders.Single();
        Check.That(order.Status == HullRecoveryStatus.Reserved && order.TowShip == tow.Id &&
            order.CrewReserved == Campaign.HullRecoveryCrew && game.Local.Port.Stock == stockBefore - quote.Parts &&
            game.Credits == creditsBefore - quote.Fee && wreck.Crew == 0 && !game.IsHullServiceable(wreck.Id),
            "Hull recovery did not reserve tow, crew, parts, alloy and slipway or keep the hull unserviceable.");
        Reject(game.ReserveHullRecovery(new ReserveHullRecovery(wreck.Id, Catalog.Home, tow.Id)),
            "Duplicate hull recovery reservation");
        var mid = Campaign.Deserialize(game.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(mid.State) && mid.HullRecoveryOrders.Single().Id == order.Id &&
            mid.HullRecoveryOrders.Single().Status == HullRecoveryStatus.Reserved,
            "Hull recovery reservation did not survive save and restore.");
        game.State.Tick = order.RepairReadyTick + 1;
        game.StepPhaseThreeSystems();
        Check.That(order.Status == HullRecoveryStatus.Repaired && wreck.Sector == Catalog.Home && wreck.Crew == 0 &&
            !game.IsHullServiceable(wreck.Id) && game.HullRecoveryBlocker(wreck.Id)!.Contains("crew", StringComparison.OrdinalIgnoreCase),
            "Recovered hull did not arrive, repair and still require a crew.");
        wreck.Crew = wreck.RequiredCrew;
        var titleFactsBefore = game.State.Facts?.Recent.Count(f => f.Key!.Contains(":title:", StringComparison.Ordinal)) ?? 0;
        game.State.Tick = order.RepairReadyTick + 2;
        game.StepPhaseThreeSystems();
        Check.That(order.Status == HullRecoveryStatus.Completed && order.TitleTransferred && wreck.Banner == Banner.Freehold &&
            game.IsHullServiceable(wreck.Id) && wreck.HitPoints > 0 && wreck.HitPoints <= wreck.MaximumHull &&
            order.TowReleased && game.Find(tow.Id)!.Status == "Tow returned",
            "Recovered hull did not complete with crew, title reconciliation and serviceability.");
        var factsAfter = game.State.Facts?.Recent.Count(f => f.Key!.Contains(":title:", StringComparison.Ordinal)) ?? 0;
        game.State.Tick = order.RepairReadyTick + 3;
        game.StepPhaseThreeSystems();
        Check.That((game.State.Facts?.Recent.Count(f => f.Key!.Contains(":title:", StringComparison.Ordinal)) ?? 0) == factsAfter &&
            factsAfter == titleFactsBefore + 1, "Title reconciliation was duplicated or skipped.");
        Check.That(WorldShipCount(game) == hullCountBefore && Campaign.ValidPhaseThreeSystems(game.State),
            "Recovery duplicated a hull or invalidated phase-three state.");

        // Cancel refunds reserved parts once and releases the tow.
        var (cancelGame, cancelTow, cancelWreck) = RecoveryFixture(41703);
        var cancelStock = cancelGame.Local.Port!.Stock;
        Give3(cancelGame, new ReserveHullRecovery(cancelWreck.Id, Catalog.Home, cancelTow.Id));
        var cancelOrder = cancelGame.HullRecoveryOrders.Single();
        Accept(cancelGame.CancelHullRecovery(new CancelHullRecovery(cancelOrder.Id)), "Cancel hull recovery");
        Check.That(cancelOrder.Status == HullRecoveryStatus.Cancelled && cancelOrder.PartsRefunded &&
            cancelGame.Local.Port.Stock == cancelStock && cancelGame.Find(cancelTow.Id)!.Status == "Standing by",
            "Cancel did not return reserved parts once or release the tow.");
        Reject(cancelGame.CancelHullRecovery(new CancelHullRecovery(cancelOrder.Id)), "Duplicate recovery cancellation");

        // Stripping an upgrade reduces recovery value and stores the part once.
        var (stripGame, stripTow, stripWreck) = RecoveryFixture(41704, withUpgrade: true);
        var stripQuote = stripGame.QuoteHullRecovery(stripWreck.Id, Catalog.Home);
        Give3(stripGame, new ReserveHullRecovery(stripWreck.Id, Catalog.Home, stripTow.Id));
        var stripOrder = stripGame.HullRecoveryOrders.Single();
        Check.That(stripGame.SpareCount(Catalog.Home, Module.ArcLance) == 0, "Upgrade already present in spares.");
        Accept(stripGame.StripDamagedHull(stripOrder.Id, Slot.Gun), "Strip damaged hull component");
        Check.That(stripGame.SpareCount(Catalog.Home, Module.ArcLance) == 1 &&
            stripWreck.Fit.Gun == Catalog.DefaultFit(Hull.Escort).Gun &&
            stripOrder.RecoveryValue == stripQuote.RecoveryValue - 35 && stripOrder.StrippedValue == 35,
            "Stripping did not store the part once or reduce recovery value.");
        Reject(stripGame.StripDamagedHull(stripOrder.Id, Slot.Gun), "Duplicate component strip");
        Reject(stripGame.StripDamagedHull(stripOrder.Id, Slot.Beam), "Stripping a standard component");

        // Insured wreck loses recovery value and reconciles once against the existing claim.
        var (insuredGame, insuredTow, insuredWreck) = RecoveryFixture(41705);
        insuredGame.Of(Banner.Freehold).Credits = 6000;
        var plainQuote = insuredGame.QuoteHullRecovery(insuredWreck.Id, Catalog.Home);
        var policy = new InsurancePolicy
        {
            Id = 1, Ship = insuredWreck.Id, Freight = new FreightId(1), Beneficiary = Banner.Freehold,
            DeclaredValue = 300, Premium = 30, Deductible = 30, Cause = InsuranceCause.HullLoss,
            BoundTick = insuredGame.State.Tick, Active = false, Claimed = true, Paid = 180
        };
        insuredGame.State.NextPolicyId = 1;
        insuredGame.State.InsurancePolicies = [policy];
        var insuredQuote = insuredGame.QuoteHullRecovery(insuredWreck.Id, Catalog.Home);
        Check.That(insuredQuote.Insured && insuredQuote.RecoveryValue < plainQuote.RecoveryValue,
            "Insured wreck did not lose recovery value.");
        Give3(insuredGame, new ReserveHullRecovery(insuredWreck.Id, Catalog.Home, insuredTow.Id));
        var insuredOrder = insuredGame.HullRecoveryOrders.Single();
        insuredGame.State.Tick = insuredOrder.RepairReadyTick + 1;
        insuredGame.StepPhaseThreeSystems();
        insuredWreck.Crew = insuredWreck.RequiredCrew;
        insuredGame.State.Tick = insuredOrder.RepairReadyTick + 2;
        insuredGame.StepPhaseThreeSystems();
        Check.That(insuredOrder.Status == HullRecoveryStatus.Completed && insuredOrder.InsuranceReconciled &&
            policy.Recovered > 0 && policy.Recovered <= policy.Paid,
            "Insured hull recovery did not reconcile against the paid claim once.");
        var recoveredAfter = policy.Recovered;
        insuredGame.State.Tick = insuredOrder.RepairReadyTick + 2;
        insuredGame.StepPhaseThreeSystems();
        Check.That(policy.Recovered == recoveredAfter, "Insurance reconciliation repeated and clawed back twice.");
        Check.That(Campaign.ValidPhaseThreeSystems(insuredGame.State), "Insured hull recovery failed validation.");
    }

    private static int WorldShipCount(Campaign game) => game.State.Ships.Count;

    // ----------------------------------------------------------------- 3B

    private static void SiteOutcomeExtensions()
    {
        // Restore station requires ordinary relay qualification and cannot be repeated.
        var stationGame = Campaign.New(41702);
        SetSlipway(stationGame);
        PlaceFlagship(stationGame, Neighbor);
        AtStationSector(stationGame, Neighbor);
        var restoreSite = AddSite(stationGame, Neighbor, DiscoveryKind.AbandonedStation, 3);
        Check.That(stationGame.At(Neighbor).Port is null, "Station fixture sector already has a port.");
        Accept(stationGame.RestoreStationAtSite(restoreSite.Id), "Restore abandoned station");
        var restoredPort = stationGame.At(Neighbor).Port!;
        Check.That(restoredPort.Owner == Banner.Freehold && restoredPort.Has(Facility.Relay) &&
            stationGame.At(Neighbor).Controller is null && restoreSite.Status == DiscoveryStatus.Exhausted,
            "Restored station created a relay but did not defer sector control to ordinary qualification.");
        Reject(stationGame.RestoreStationAtSite(restoreSite.Id), "Restoring consumed station structure");
        Reject(stationGame.DismantleStationAtSite(restoreSite.Id), "Dismantling an already consumed station");
        Check.That(!stationGame.SiteLabQualified(Neighbor), "Unrefitted station reported a qualified lab.");

        // Refit lab on an owned supplied station.
        var labGame = Campaign.New(41703);
        SetSlipway(labGame);
        PlaceFlagship(labGame, Catalog.Home);
        var labSite = AddSite(labGame, Catalog.Home, DiscoveryKind.AbandonedStation, 3);
        Accept(labGame.RefitSiteAsLab(labSite.Id), "Refit station as lab");
        Check.That(labGame.SiteLabQualified(Catalog.Home) && labGame.SiteLabs.Single().Qualified &&
            labSite.Status == DiscoveryStatus.Exhausted,
            "Lab refit did not record ownership/supply qualification.");
        Reject(labGame.RefitSiteAsLab(labSite.Id), "Refitting a closed lab site");

        // Dismantle yields finite stock once and cannot be restored afterwards.
        var dismantleGame = Campaign.New(41704);
        SetSlipway(dismantleGame);
        PlaceFlagship(dismantleGame, Neighbor);
        var dismantleSite = AddSite(dismantleGame, Neighbor, DiscoveryKind.AbandonedStation, 3);
        var cargoBefore = dismantleGame.Flagship.Cargo.Total;
        Accept(dismantleGame.DismantleStationAtSite(dismantleSite.Id), "Dismantle abandoned station");
        Check.That(dismantleGame.Flagship.Cargo.Total > cargoBefore && dismantleSite.Status == DiscoveryStatus.Exhausted &&
            dismantleSite.Remaining == 0, "Dismantle did not yield finite stock and close the structure.");
        Reject(dismantleGame.DismantleStationAtSite(dismantleSite.Id), "Duplicate station dismantle");
        Reject(dismantleGame.RestoreStationAtSite(dismantleSite.Id), "Restoring a dismantled station");

        // Beacon shortcut is transport-only, requires surveyed access and never creates a gate or control.
        var beaconGame = Campaign.New(41705);
        SetSlipway(beaconGame);
        PlaceFlagship(beaconGame, NeighborTwo);
        var beaconSite = AddSite(beaconGame, NeighborTwo, DiscoveryKind.NavigationBeacon, 3);
        Check.That(!beaconGame.HasBeaconShortcut(Catalog.Home, NeighborTwo), "Beacon shortcut existed before survey.");
        Accept(beaconGame.SurveyBeaconSite(beaconSite.Id), "Survey beacon");
        Check.That(beaconGame.HasBeaconShortcut(Catalog.Home, NeighborTwo) &&
            beaconGame.HasBeaconShortcut(NeighborTwo, Catalog.Home) &&
            beaconGame.TryGetBeaconShortcut(Catalog.Home, NeighborTwo, out var travel, out var fuel) &&
            travel == Campaign.BeaconShortcutSeconds && fuel == Campaign.BeaconShortcutFuel &&
            beaconGame.IsLaneSurveyed(Catalog.Home, NeighborTwo) &&
            !beaconGame.IsOperationalGateBetween(Catalog.Home, NeighborTwo) &&
            !beaconGame.IsGateCrossing(Catalog.Home, NeighborTwo, Banner.Freehold) &&
            beaconGame.At(NeighborTwo).Controller is null &&
            beaconGame.State.Endgame?.Megastructures.Any(m => m.Kind == MegastructureKind.JumpGatePair) != true &&
            beaconGame.PhaseThreeTransportEdgesFrom(Catalog.Home, Banner.Freehold)
                .Any(edge => edge.Kind == TransportEdgeKind.Gate && edge.To == NeighborTwo),
            "Beacon did not expose a transport-only surveyed shortcut or leaked territory/gate access.");
        Reject(beaconGame.SurveyBeaconSite(beaconSite.Id), "Duplicate beacon survey");
        var savedBeaconGame = Campaign.Deserialize(beaconGame.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(savedBeaconGame.State) &&
            savedBeaconGame.HasBeaconShortcut(Catalog.Home, NeighborTwo) && savedBeaconGame.BeaconShortcuts.Count == 1 &&
            savedBeaconGame.IsLaneSurveyed(Catalog.Home, NeighborTwo),
            "Beacon shortcut or surveyed access did not survive save and restore.");

        var licenseBeacon = Campaign.New(41706);
        SetSlipway(licenseBeacon);
        PlaceFlagship(licenseBeacon, NeighborTwo);
        var beaconLicenseSite = AddSite(licenseBeacon, NeighborTwo, DiscoveryKind.NavigationBeacon, 3);
        licenseBeacon.Of(Banner.Meridian).Credits = 500;
        Accept(licenseBeacon.LicenseBeaconSite(beaconLicenseSite.Id, Banner.Meridian), "License beacon chart");
        Check.That(beaconLicenseSite.RightsOwner == Banner.Meridian && beaconLicenseSite.Status == DiscoveryStatus.Transferred &&
            beaconLicenseSite.Reserved == 0, "Beacon chart license did not transfer one owner.");
        Reject(licenseBeacon.LicenseBeaconSite(beaconLicenseSite.Id, Banner.Cinder), "Duplicate beacon chart license");

        // Ice outpost delivery into a named refinery, finite and once.
        var iceGame = Campaign.New(41707);
        SetSlipway(iceGame);
        PlaceFlagship(iceGame, Neighbor);
        var iceSite = AddSite(iceGame, Neighbor, DiscoveryKind.IceField, 4);
        var refinery = iceGame.At(Catalog.Home).Port!;
        refinery.Facilities |= Facilities.Refinery;
        refinery.Stock = new(Ore: 10, Alloy: 40, Cells: 40, Ice: 2);
        Accept(iceGame.EstablishIceOutpost(iceSite.Id), "Establish ice outpost");
        var iceBefore = refinery.Stock.Ice;
        Accept(iceGame.DeliverIceToOutpost(iceSite.Id, Catalog.Home), "Deliver ice to refinery");
        Check.That(refinery.Stock.Ice == iceBefore + 4 && iceSite.Remaining == 0 &&
            iceSite.Status == DiscoveryStatus.Exhausted && iceGame.State.IceOutpostDeliveries!.Single().Units == 4,
            "Ice outpost delivery did not change the named refinery stock once or exhaust the finite field.");
        Reject(iceGame.DeliverIceToOutpost(iceSite.Id, Catalog.Home), "Duplicate ice outpost delivery");

        // Volatile vein failure damages nearby ships and creates timed recovery work.
        var volatileGame = Campaign.New(41708);
        SetSlipway(volatileGame);
        PlaceFlagship(volatileGame, Neighbor);
        var volatileSite = AddSite(volatileGame, Neighbor, DiscoveryKind.VolatileVein, 3,
            DiscoveryStatus.Reserved, reserved: 2, action: SiteAction.Rush);
        var hpBefore = volatileGame.Flagship.HitPoints;
        Accept(volatileGame.TriggerVolatileSurge(volatileSite.Id), "Trigger volatile surge");
        Check.That(volatileGame.Flagship.HitPoints < hpBefore && volatileGame.VolatileRecoveryPending(volatileSite.Id),
            "Volatile failure did not damage nearby equipment or create recovery work.");
        Reject(volatileGame.TriggerVolatileSurge(volatileSite.Id), "Duplicate volatile surge while recovery pending");
        Reject(volatileGame.RecoverVolatileSite(volatileSite.Id), "Volatile recovery before work completes");
        var recovery = volatileGame.VolatileRecoveryAt(volatileSite.Id)!;
        volatileGame.State.Tick = recovery.ReadyTick + 1;
        Accept(volatileGame.RecoverVolatileSite(volatileSite.Id), "Recover volatile vein");
        Check.That(!volatileGame.VolatileRecoveryPending(volatileSite.Id) && volatileSite.ActiveProject == 0,
            "Volatile recovery did not clear recovery work.");

        // Distress survivors status, cargo exposure, full hold and escort/evade returns.
        var distressGame = Campaign.New(41709);
        SetSlipway(distressGame);
        PlaceFlagship(distressGame, Neighbor);
        var distressSite = AddSite(distressGame, Neighbor, DiscoveryKind.DistressSignal, 3,
            DiscoveryStatus.Reserved, reserved: 3, action: SiteAction.Recover);
        var meridianStanding = distressGame.StandingWith(Banner.Meridian);
        var cellsBefore = distressGame.Flagship.Cargo.Cells;
        Accept(distressGame.ResolveDistressSite(distressSite.Id, SiteAction.Scout), "Scout distress signal");
        var survivors = distressGame.DistressSurvivorsAt(distressSite.Id)!;
        Check.That(survivors.Status == DistressSurvivorStatus.Scouted && survivors.Survivors == 3 &&
            survivors.CargoExposed == Campaign.DistressExposedCargo && survivors.PirateExposure,
            "Distress scout did not report survivors, cargo exposure and pirate exposure.");
        Accept(distressGame.ResolveDistressSite(distressSite.Id, SiteAction.Recover), "Recover distress survivors");
        Check.That(survivors.Status == DistressSurvivorStatus.Recovered && survivors.CargoRecovered == Campaign.DistressExposedCargo &&
            distressGame.Flagship.Cargo.Cells == cellsBefore + Campaign.DistressExposedCargo &&
            distressGame.StandingWith(Banner.Meridian) == meridianStanding + 2 &&
            distressSite.Status == DiscoveryStatus.Exhausted,
            "Distress recovery did not return survivors and exposed cargo or raise sponsor trust.");
        Reject(distressGame.ResolveDistressSite(distressSite.Id, SiteAction.Recover), "Duplicate distress resolution");

        var fullHoldGame = Campaign.New(41710);
        SetSlipway(fullHoldGame);
        PlaceFlagship(fullHoldGame, Neighbor);
        var fullSite = AddSite(fullHoldGame, Neighbor, DiscoveryKind.DistressSignal, 3,
            DiscoveryStatus.Reserved, reserved: 3, action: SiteAction.Recover);
        Accept(fullHoldGame.ResolveDistressSite(fullSite.Id, SiteAction.Scout), "Scout distress signal with full hold");
        fullHoldGame.Flagship.Cargo = new Load(Ice: fullHoldGame.Flagship.Capacity);
        Accept(fullHoldGame.ResolveDistressSite(fullSite.Id, SiteAction.Recover), "Recover distress with full hold");
        var fullRecord = fullHoldGame.DistressSurvivorsAt(fullSite.Id)!;
        Check.That(fullRecord.Status == DistressSurvivorStatus.Recovered && fullRecord.CargoRecovered == 0 &&
            fullHoldGame.Flagship.Cargo.Total <= fullHoldGame.Flagship.Capacity,
            "Full hold fabricated cargo during distress recovery.");

        var escortGame = Campaign.New(41711);
        SetSlipway(escortGame);
        PlaceFlagship(escortGame, Neighbor);
        var escortSite = AddSite(escortGame, Neighbor, DiscoveryKind.DistressSignal, 3,
            DiscoveryStatus.Reserved, reserved: 3, action: SiteAction.Escort);
        Accept(escortGame.ResolveDistressSite(escortSite.Id, SiteAction.Scout), "Scout distress for escort");
        var escortStanding = escortGame.StandingWith(Banner.Meridian);
        Accept(escortGame.ResolveDistressSite(escortSite.Id, SiteAction.Escort), "Escort distress survivors");
        var escortRecord = escortGame.DistressSurvivorsAt(escortSite.Id)!;
        Check.That(escortRecord.Status == DistressSurvivorStatus.Escorted && escortRecord.CargoRecovered == 0 &&
            escortGame.StandingWith(Banner.Meridian) == escortStanding + 3,
            "Distress escort did not reflect escort status, no returned cargo and sponsor trust.");

        var evadeGame = Campaign.New(41712);
        SetSlipway(evadeGame);
        PlaceFlagship(evadeGame, Neighbor);
        var evadeSite = AddSite(evadeGame, Neighbor, DiscoveryKind.DistressSignal, 3,
            DiscoveryStatus.Reserved, reserved: 3, action: SiteAction.Evade);
        var cinderStanding = evadeGame.StandingWith(Banner.Cinder);
        Accept(evadeGame.ResolveDistressSite(evadeSite.Id, SiteAction.Scout), "Scout distress then evade");
        Accept(evadeGame.ResolveDistressSite(evadeSite.Id, SiteAction.Evade), "Evade distress ambush");
        var evadeRecord = evadeGame.DistressSurvivorsAt(evadeSite.Id)!;
        Check.That(evadeRecord.Status == DistressSurvivorStatus.Evaded && !evadeRecord.PirateExposure &&
            evadeRecord.CargoRecovered == 0 && evadeSite.Status == DiscoveryStatus.Abandoned &&
            evadeGame.StandingWith(Banner.Cinder) == cinderStanding + 1 &&
            Campaign.ValidPhaseThreeSystems(evadeGame.State),
            "Distress evasion did not clear exposure, return nothing or adjust Cinder standing.");
        var savedDistressGame = Campaign.Deserialize(distressGame.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(savedDistressGame.State) &&
            savedDistressGame.DistressSurvivorsAt(distressSite.Id) is { Status: DistressSurvivorStatus.Recovered, CargoRecovered: 3 } &&
            savedDistressGame.FindSite(distressSite.Id) is { Status: DiscoveryStatus.Exhausted },
            "Distress survivor status and exposed cargo outcome did not survive save and restore.");
    }

    private static void AtStationSector(Campaign game, SectorId sector)
    {
        Check.That(game.At(sector).Port is null, $"Station fixture sector {sector.Value} already has a port.");
    }

    // ----------------------------------------------------------------- 3E

    private static void EvidenceProvenanceAndLabRelocation()
    {
        var game = Campaign.New(41702);
        SetSlipway(game);
        game.AwardOperationalData(300);
        var neighborPort = game.At(Neighbor).Port;
        Check.That(neighborPort is null, "Lab destination fixture sector already has a port.");
        game.At(Neighbor).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 170, Level = 1,
            SupplySeconds = 12, Stock = new(Cells: 10)
        };
        game.At(Neighbor).Controller = Banner.Freehold;

        var recorded = game.RecordTechnologyEvidence(new RecordTechnologyEvidence(
            TechnologyField.Extraction, "fracture-core:site42", Catalog.Home, 42, 2, 2));
        Accept(recorded, "Record technology evidence");
        var evidence = game.TechnologyEvidenceRecords.Single();
        Check.That(evidence.Provenance == "fracture-core:site42" && evidence.SourceSiteId == 42 &&
            evidence.SourceGeneration == 2 && evidence.Units == 2 && !evidence.Consumed,
            "Evidence provenance or source identity was lost.");
        Reject(game.RecordTechnologyEvidence(new RecordTechnologyEvidence(
                TechnologyField.Extraction, "fracture-core:site42", Catalog.Home, 42, 2, 2)),
            "Duplicate evidence provenance");
        Reject(game.StartTechnologyWithEvidence(new StartTechnologyWithEvidence(
                TechnologyField.Sensors, Hull.Rig, Catalog.Home, evidence.Id)),
            "Starting research with mismatched evidence field");
        var creditsBefore = game.Credits;
        var dataBefore = game.Governance.OperationalData;
        Give3(game, new StartTechnologyWithEvidence(TechnologyField.Extraction, Hull.Rig, Catalog.Home, evidence.Id));
        Check.That(evidence.Consumed && evidence.ConsumedBy!.StartsWith("project:", StringComparison.Ordinal) &&
            game.Credits < creditsBefore && game.Governance.OperationalData == dataBefore - 30 &&
            game.State.TechnologyProjects!.Last() is { Active: true, Lab: var lab } && lab == Catalog.Home &&
            game.State.TechnologyEvidenceUses!.Single().EvidenceId == evidence.Id,
            "Evidence-backed research did not consume evidence once or record project provenance.");
        Reject(game.StartTechnologyWithEvidence(new StartTechnologyWithEvidence(
                TechnologyField.Extraction, Hull.Rig, Catalog.Home, evidence.Id)),
            "Reusing consumed evidence");
        var savedDuringResearch = Campaign.Deserialize(game.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(savedDuringResearch.State) &&
            savedDuringResearch.TechnologyEvidenceRecords.Single().Consumed &&
            savedDuringResearch.State.TechnologyProjects!.Last().Active &&
            savedDuringResearch.State.TechnologyProjects!.Last().Lab == Catalog.Home,
            "Active research or evidence provenance did not survive save and restore.");

        var unconsumed = game.RecordTechnologyEvidence(new RecordTechnologyEvidence(
            TechnologyField.Sensors, "wreck-sample:77", Catalog.Home, 77, 5, 1));
        Accept(unconsumed, "Record unconsumed evidence");
        var pendingEvidence = game.TechnologyEvidenceRecords.Last();
        var consumedEvidenceSector = evidence.Sector;
        var consumedEvidenceProvenance = evidence.Provenance;
        Reject(game.RelocateLabWork(new RelocateLabWork(Catalog.Home, Neighbor)),
            "Relocating from a still operational laboratory");
        game.Local.Port!.Owner = Banner.Cinder; // lab loss
        Check.That(!game.IsLabOperational(Catalog.Home), "Lost lab still reported operational.");
        Give3(game, new RelocateLabWork(Catalog.Home, Neighbor));
        var project = game.State.TechnologyProjects!.Last();
        Check.That(project.Active && project.Lab == Neighbor && project.ReadyTick >= game.State.Tick + Campaign.LabRelocationDelayTicks &&
            pendingEvidence.Sector == Neighbor && !pendingEvidence.Consumed &&
            evidence.Sector == consumedEvidenceSector && evidence.Provenance == consumedEvidenceProvenance,
            "Lab relocation did not move active project and unconsumed evidence while keeping consumed provenance.");
        var afterRelocation = Campaign.Deserialize(game.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(afterRelocation.State) &&
            afterRelocation.State.TechnologyProjects!.Last().Lab == Neighbor &&
            afterRelocation.TechnologyEvidenceRecords.First(e => e.Id == pendingEvidence.Id).Sector == Neighbor &&
            afterRelocation.TechnologyEvidenceRecords.First(e => e.Id == evidence.Id).Sector == consumedEvidenceSector,
            "Relocated lab and evidence provenance did not survive save and restore.");
        game.State.Tick = project.ReadyTick + 1;
        game.StepDiscoverySystems();
        Check.That(project.Complete && game.HasTechnology(TechnologyField.Extraction) &&
            game.HullBlueprint(Hull.Rig) is { IsOriginal: false, RunsRemaining: >= 1 },
            "Relocated research did not finish or grant its prototype run.");
        var duplicateConsume = game.ConsumeTechnologyEvidence(pendingEvidence.Id, "sold");
        Accept(duplicateConsume, "Consume unconsumed evidence once");
        Reject(game.ConsumeTechnologyEvidence(pendingEvidence.Id, "resold"), "Reusing consumed evidence");

        var cancelGame = Campaign.New(41714);
        SetSlipway(cancelGame);
        cancelGame.AwardOperationalData(100);
        var cancelEvidence = cancelGame.RecordTechnologyEvidence(new RecordTechnologyEvidence(
            TechnologyField.Sensors, "scout-log:5", Catalog.Home, 5, 1, 1));
        Accept(cancelEvidence, "Record evidence for canceled run");
        var evidenceForRun = cancelGame.TechnologyEvidenceRecords.Single();
        Give3(cancelGame, new StartTechnologyWithEvidence(TechnologyField.Sensors, Hull.Rig, Catalog.Home, evidenceForRun.Id));
        var canceledProject = cancelGame.State.TechnologyProjects!.Last();
        Check.Give(cancelGame, new CancelTechnology(canceledProject.Id));
        Check.That(!canceledProject.Active && evidenceForRun.Consumed &&
            cancelGame.HasTechnology(TechnologyField.Sensors) == false,
            "Canceled evidence run refunded consumed evidence or unlocked technology early.");
        cancelGame.State.Tick = canceledProject.ReadyTick + 1;
        cancelGame.StepDiscoverySystems();
        Check.That(!cancelGame.HasTechnology(TechnologyField.Sensors) && !canceledProject.Complete,
            "A canceled technology run completed later.");
    }

    // ----------------------------------------------------------------- 3F

    private static void ArtifactHostsAndCaptureClaims()
    {
        var game = Campaign.New(41702);
        SetSlipway(game);
        Check.Park(game, Catalog.Home);
        game.Exploration.Relics.Add(RelicKind.FluxCondenser);
        game.Exploration.RelicTriumphCooldownUntil = game.State.Tick + 12345;
        var carried = game.ArtifactHostEffectFor(RelicKind.FluxCondenser);
        Check.That(carried.Host == ArtifactHostKind.Ship && carried.Carried && carried.Active && carried.SupplyBonus == 0,
            "Carried artifact effect was not active on the ship.");
        Check.Give(game, new RelocateArtifact(RelicKind.FluxCondenser, ArtifactHostKind.Port, Catalog.Home));
        var portEffect = game.ArtifactHostEffectFor(RelicKind.FluxCondenser);
        Check.That(portEffect.Host == ArtifactHostKind.Port && !portEffect.Carried && portEffect.Active &&
            portEffect.SupplyBonus == 3 && game.ArtifactRelaySupplyBonus(Catalog.Home) == 3 &&
            !game.Exploration.Relics.Contains(RelicKind.FluxCondenser) &&
            game.Exploration.RelicTriumphCooldownUntil == game.State.Tick + 12345,
            "Port host did not replace the carried effect, keep cooldown and apply its supply bonus.");
        var homePort = game.Local.Port!;
        homePort.SupplySeconds = 5;
        game.State.Tick += Second;
        game.StepPhaseThreeSystems();
        Check.That(homePort.SupplySeconds == 6, "Port-hosted Flux Condenser did not apply its station effect.");
        Check.Give(game, new RelocateArtifact(RelicKind.FluxCondenser, ArtifactHostKind.Relay, Catalog.Home));
        Check.That(game.ArtifactHostEffectFor(RelicKind.FluxCondenser).SupplyBonus == 6 &&
            game.ArtifactRelaySupplyBonus(Catalog.Home) == 6,
            "Relay host did not apply the stronger capacitor endurance bonus.");
        Check.Give(game, new RelocateArtifact(RelicKind.FluxCondenser, ArtifactHostKind.Lab, Catalog.Home));
        var labEffect = game.ArtifactHostEffectFor(RelicKind.FluxCondenser);
        Check.That(labEffect.Host == ArtifactHostKind.Lab && labEffect.LabResearchUnlocked &&
            labEffect.SupplyBonus == 0 && game.ArtifactLabResearchUnlocked(RelicKind.FluxCondenser) &&
            game.ArtifactRelaySupplyBonus(Catalog.Home) == 0,
            "Lab host did not unlock its research path while turning off the operational effect.");
        homePort.SupplySeconds = 5;
        game.State.Tick += Second;
        game.StepPhaseThreeSystems();
        Check.That(homePort.SupplySeconds == 5, "Lab host kept fabricating relay supply.");

        // Family queries stay distinct and lab paths only unlock on a lab host.
        foreach (var relic in new[] { RelicKind.PreCollapseBeacon, RelicKind.AegisMatrix, RelicKind.DeepCoreLens })
        {
            game.Exploration.Relics.Add(relic);
            Check.That(game.ArtifactHostEffectFor(relic) is { Active: true, Carried: true, Host: ArtifactHostKind.Ship } carriedEffect &&
                !carriedEffect.LabResearchUnlocked && carriedEffect.Passive.Length > 0,
                $"{relic} family did not report a distinct carried host effect.");
            Check.Give(game, new RelocateArtifact(relic, ArtifactHostKind.Lab, Catalog.Home));
            Check.That(game.ArtifactHostEffectFor(relic).LabResearchUnlocked &&
                game.ArtifactLabResearchUnlocked(relic) &&
                game.ArtifactHostEffectFor(relic).Passive.Contains("research", StringComparison.OrdinalIgnoreCase),
                $"{relic} lab host did not unlock its research path.");
        }

        // Capture claim on a lost host: one custody record, no duplicate, recoverable once.
        var fluxClaimPlacement = game.ArtifactHost(RelicKind.FluxCondenser)!;
        Check.That(fluxClaimPlacement.Host == ArtifactHostKind.Lab, "Flux host fixture lost.");
        game.State.Tick += Second;
        game.Local.Port!.Owner = Banner.Cinder; // host captured
        game.Local.Controller = Banner.Cinder;
        game.StepPhaseThreeSystems();
        var claim = game.ArtifactRecoveryClaims.Single(c => c.Relic == RelicKind.FluxCondenser);
        Check.That(claim.Status == ArtifactRecoveryStatus.Open && game.ArtifactHost(RelicKind.FluxCondenser) is null &&
            !game.Exploration.Relics.Contains(RelicKind.FluxCondenser) && claim.Host == ArtifactHostKind.Lab,
            "Lost artifact host did not create one recovery claim without duplication.");
        var claimCount = game.ArtifactRecoveryClaims.Count;
        game.StepPhaseThreeSystems();
        Check.That(game.ArtifactRecoveryClaims.Count == claimCount, "Lost host created a duplicate artifact claim.");
        var cooldownBeforeClaim = game.Exploration.RelicTriumphCooldownUntil;
        var factsBefore = game.RecentFacts.Count;
        game.State.Tick += Second;
        game.StepPhaseThreeSystems();
        Reject(game.RecoverArtifactClaim(claim.Id), "Artifact recovery in a captured sector");
        game.Local.Port.Owner = Banner.Freehold; // Freehold restores the host port.
        game.Local.Controller = Banner.Freehold;
        game.Local.Port.SupplySeconds = 12;
        game.Local.Port.Integrity = 150;
        Check.That(game.RecentFacts.Count == factsBefore,
            "Artifact upkeep fabricated settled facts.");
        Accept(game.RecoverArtifactClaim(claim.Id), "Recover artifact claim");
        Check.That(claim.Status == ArtifactRecoveryStatus.Recovered && claim.RecoveredSector == Catalog.Home &&
            game.Exploration.Relics.Count(r => r == RelicKind.FluxCondenser) == 1 &&
            game.ArtifactHost(RelicKind.FluxCondenser) is null &&
            game.Exploration.RelicTriumphCooldownUntil == cooldownBeforeClaim &&
            game.State.Progress.CorridorProof is null,
            "Artifact recovery duplicated custody, refreshed the shared cooldown or fabricated a delivery proof.");
        Reject(game.RecoverArtifactClaim(claim.Id), "Duplicate artifact claim recovery");
        var saved = Campaign.Deserialize(game.Serialize());
        Check.That(Campaign.ValidPhaseThreeSystems(saved.State) &&
            saved.ArtifactRecoveryClaims.Any(c => c.Id == claim.Id && c.Status == ArtifactRecoveryStatus.Recovered) &&
            saved.Exploration.Relics.Contains(RelicKind.FluxCondenser),
            "Artifact claim and custody did not survive save and restore.");
    }
}

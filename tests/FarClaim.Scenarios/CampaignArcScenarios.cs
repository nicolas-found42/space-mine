using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class CampaignArcScenarios
{
    // Seven supplied claims, a filed corridor proof and a hold one second short of ratification.
    internal static Campaign NearlyRatified()
    {
        var game = CareerProgressionScenarios.Corridor(7, crises: false);
        game.State.Progress.Delivered = 250;
        game.State.Progress.Captures = 1;
        var offer = game.QuoteCorridorProof(CorridorEvidence.ReserveEndurance)
            ?? throw new InvalidOperationException("No corridor proof offered.");
        Check.Give(game, new PledgeCorridor(offer.Mode, offer.First, offer.Second));
        game.At(offer.First).Port!.SupplySeconds = game.At(offer.Second).Port!.SupplySeconds = 1;
        game.State.Progress.CampaignHolds = game.QuoteRatification(game.State.RatificationPath).HoldSeconds - 1;
        return game;
    }

    public static void Ending()
    {
        var game = NearlyRatified();
        Check.That(game.PendingEnding is null && !game.Execute(new AcknowledgeEnding(0)).Ok,
            "An ending was pending or closable before ratification.");
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.Progress.Won && game.State.RatificationRecord is { } record && game.PendingEnding == record.Tick,
            "Ratification did not open the ending.");
        var at = game.PendingEnding!.Value;
        Check.That(!game.Execute(new AcknowledgeEnding(at - 1)).Ok && game.PendingEnding == at,
            "A stale tick closed the ending.");

        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.PendingEnding == at, "The unseen ending was lost across a save.");
        Check.Give(reopened, new AcknowledgeEnding(at));
        Check.That(reopened.PendingEnding is null && reopened.State.EndingAcknowledged &&
            !reopened.Execute(new AcknowledgeEnding(at)).Ok, "Closing the ending did not stick or could repeat.");
        var tick = reopened.State.Tick;
        Check.Tick(reopened, 5 * Campaign.TicksPerSecond);
        Check.That(reopened.State.Tick == tick + 5 * Campaign.TicksPerSecond && reopened.PendingEnding is null &&
            Campaign.Deserialize(reopened.Serialize()).State.EndingAcknowledged,
            "The campaign did not keep running after the ending, or the closed ending reopened.");

        var forged = Campaign.Legacy();
        forged.State.EndingAcknowledged = true;
        var rejected = false;
        try { Campaign.Deserialize(forged.Serialize()); }
        catch (InvalidDataException) { rejected = true; }
        Check.That(rejected, "A save that closed an ending it never reached was accepted.");
    }

    public static void Score()
    {
        var fast = NearlyRatified();
        var slow = NearlyRatified();
        slow.State.Tick += 6 * 3600 * Campaign.TicksPerSecond;
        var costly = NearlyRatified();
        costly.Of(Banner.Freehold).Losses = 4;
        foreach (var game in new[] { fast, slow, costly }) Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(fast.State.RatificationRecord is { Score: > 0 and <= 1000, Grade: { } grade } record &&
            grade == Campaign.RatificationGrade(record.Score), "Ratification did not record a bounded score and matching grade.");
        var best = fast.State.RatificationRecord!;
        Check.That(slow.State.RatificationRecord!.Score < best.Score && slow.State.RatificationRecord.Tick > best.Tick,
            "A six-hour slower ratification did not score lower.");
        Check.That(costly.State.RatificationRecord!.Score == best.Score - 40,
            $"Four hull losses cost {best.Score - costly.State.RatificationRecord.Score} points instead of 40.");
        Check.That(Campaign.RatificationGrade(850) == "S" && Campaign.RatificationGrade(849) == "A" &&
            Campaign.RatificationGrade(399) == "D", "Grade thresholds moved.");
        Check.That(Campaign.Deserialize(fast.Serialize()).State.RatificationRecord == best, "The score changed across a save.");

        static bool Loads(Campaign game)
        {
            try { Campaign.Deserialize(game.Serialize()); return true; }
            catch (InvalidDataException) { return false; }
        }
        fast.State.RatificationRecord = best with { Grade = best.Grade == "S" ? "A" : "S" };
        Check.That(!Loads(fast), "A save whose grade disagrees with its score was accepted.");
        fast.State.RatificationRecord = best with { Score = 1001, Grade = "S" };
        Check.That(!Loads(fast), "A save with an out-of-range score was accepted.");
        fast.State.RatificationRecord = best with { Score = 0, Grade = null };
        Check.That(Loads(fast), "A ratification filed before scoring no longer loads.");
    }

    static bool Loads(Campaign game)
    {
        try { Campaign.Deserialize(game.Serialize()); return true; }
        catch (InvalidDataException) { return false; }
    }

    static bool Logged(Campaign game, string start) =>
        game.State.Log.Any(entry => entry.Text.StartsWith(start, StringComparison.Ordinal));

    // Two supplied claims, then every relay pulled so the Freehold holds none, and a balance under the floor.
    static Campaign Insolvent(bool ironman = false)
    {
        var game = CareerProgressionScenarios.Corridor(2, crises: false);
        if (ironman) game.State.Config!.Ironman = true;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.HeldSuppliedClaim && game.State.InsolventSince == 0, "Supplied claims were not recorded.");
        foreach (var sector in game.State.Sectors.Where(s => s.Port is { Owner: Banner.Freehold }))
            sector.Port!.Facilities &= ~Facilities.Relay;
        game.Of(Banner.Freehold).Credits = 40;
        return game;
    }

    public static void Revocation()
    {
        var opening = Campaign.Legacy();
        opening.Of(Banner.Freehold).Credits = 0;
        foreach (var sector in opening.State.Sectors.Where(s => s.Port is not null)) sector.Port!.Facilities &= ~Facilities.Relay;
        Check.Tick(opening, (Campaign.RevocationGraceSeconds + 30) * Campaign.TicksPerSecond);
        Check.That(!opening.State.HeldSuppliedClaim && opening.State.Revocation is null && opening.State.InsolventSince == 0,
            "A broke opening that never held a supplied claim was put under review.");

        var game = Insolvent();
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.InsolventSince > 0 && game.RevocationSecondsLeft is > 290 and <= 300 &&
            Logged(game, "Charter review: no supplied claim"), "Insolvency without claims did not open a warned review.");
        Check.Tick(game, 60 * Campaign.TicksPerSecond);
        game.Of(Banner.Freehold).Credits = Campaign.RevocationCreditFloor;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.InsolventSince == 0 && game.RevocationSecondsLeft is null && Logged(game, "Charter review closed"),
            "Reaching the credit floor did not close the review.");

        game.Of(Banner.Freehold).Credits = 10;
        Check.Tick(game, (Campaign.RevocationGraceSeconds - 100) * Campaign.TicksPerSecond);
        Check.That(game.State.Revocation is null && Logged(game, "Charter review: 120 s until revocation"),
            "The two-minute warning did not arrive before revocation.");
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.RevocationSecondsLeft == game.RevocationSecondsLeft, "The review clock changed across a save.");
        Check.Tick(game, 110 * Campaign.TicksPerSecond);
        Check.That(game.State.Revocation is { } revoked && revoked.Credits == 10 && game.PendingEnding == revoked.Tick &&
            Logged(game, "Charter review: 30 s") && Logged(game, "The registry revoked"),
            "A sustained insolvency did not revoke the charter after its warnings.");
        game.State.Progress.Delivered = 400;
        game.State.Progress.CampaignHolds = 179;
        Check.Tick(game, 2 * Campaign.TicksPerSecond);
        Check.That(!game.State.Progress.Won && game.State.RatificationRecord is null, "A revoked charter could still ratify.");
        var at = game.PendingEnding!.Value;
        var standard = Campaign.Deserialize(game.Serialize());
        Check.Give(standard, new AcknowledgeEnding(at));
        Check.That(standard.PendingEnding is null && Loads(standard), "A standard revocation could not be closed to fly on.");

        var ironman = Insolvent(ironman: true);
        Check.Tick(ironman, (Campaign.RevocationGraceSeconds + 2) * Campaign.TicksPerSecond);
        Check.That(ironman.State.Revocation is not null && ironman.EndingIsFinal, "The Ironman campaign was not revoked.");
        var final = ironman.PendingEnding!.Value;
        Check.That(!ironman.Execute(new AcknowledgeEnding(final)).Ok && Campaign.Deserialize(ironman.Serialize()).PendingEnding == final,
            "An Ironman revocation could be closed or did not survive a save.");
        ironman.State.EndingAcknowledged = true;
        Check.That(!Loads(ironman), "A save that closed an Ironman revocation was accepted.");

        var recovered = Insolvent();
        Check.Tick(recovered, 200 * Campaign.TicksPerSecond);
        foreach (var sector in recovered.State.Sectors.Where(s => s.Port is { Owner: Banner.Freehold }))
        {
            sector.Port!.Facilities |= Facilities.Relay;
            sector.Port.SupplySeconds = 20;
            sector.Controller = Banner.Freehold;
            sector.ControlSeconds = Campaign.MaximumClaimStrength;
        }
        Check.Tick(recovered, 3 * Campaign.TicksPerSecond);
        Check.That(recovered.State.InsolventSince == 0 && recovered.State.Revocation is null,
            "Restoring a supplied claim did not close the review.");
    }

    public static void Relief()
    {
        var steady = Campaign.Legacy();
        steady.Of(Banner.Freehold).Credits = 10;
        Check.Tick(steady, 5 * Campaign.TicksPerSecond);
        Check.That(steady.State.Relief is null, "Relief was posted before any hull was lost.");

        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Losses = 1;
        game.Of(Banner.Freehold).Credits = Campaign.ReliefCreditFloor;
        Check.Tick(game, 3 * Campaign.TicksPerSecond);
        Check.That(game.State.Relief is null, "Relief was posted at the credit floor.");
        game.Of(Banner.Freehold).Credits = 12;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.Relief is { Phase: ReliefPhase.Posted } relief && relief.Refuge == Catalog.Home &&
            relief.Pay == Campaign.ReliefPay(game.FindLane(relief.Refuge, relief.Destination, Banner.Freehold, false, out _, out var hops) ? hops : 0) &&
            hops is >= 1 and <= 2 && Logged(game, "Registry relief: dock at"), "A ruined Freehold was not offered a relief haul at its refuge.");
        var posted = game.State.Relief!;
        var origin = game.AuditEconomy();

        Check.That(!game.Execute(new AcceptRelief(posted.Posted + 1)).Ok, "A stale relief posting was accepted.");
        Check.Park(game, posted.Destination);
        Check.That(!game.Execute(new AcceptRelief(posted.Posted)).Ok, "Relief crates loaded away from the refuge berth.");
        Check.Park(game, posted.Refuge);
        var hold = game.Flagship.Cargo;
        Check.Give(game, new AcceptRelief(posted.Posted));
        Check.That(game.State.Relief is { Phase: ReliefPhase.Loaded } && game.Flagship.Cargo == hold && game.Credits == 12,
            "Accepting relief changed the hold or balance instead of sealing the crates aboard.");
        Check.That(!game.Execute(new AcceptRelief(posted.Posted)).Ok, "The relief haul was accepted twice.");

        var reissued = Campaign.Deserialize(game.Serialize());
        reissued.State.Progress.LastRecovery = new(reissued.State.Tick, "Wren", posted.Destination, posted.Refuge, 0);
        Check.Tick(reissued, Campaign.TicksPerSecond);
        Check.That(reissued.State.Relief is { Phase: ReliefPhase.Posted, Loaded: 0 } && Logged(reissued, "Relief crates lost"),
            "Losing the flagship with relief aboard did not reissue the crates.");

        Check.Park(game, posted.Destination);
        Check.Tick(game, Campaign.TicksPerSecond);
        var audit = game.AuditEconomy();
        Check.That(game.State.Relief is { Phase: ReliefPhase.Paid } && game.Credits == 12 + posted.Pay &&
            audit.WorldCredits - audit.ExpectedCredits == origin.WorldCredits - origin.ExpectedCredits &&
            audit.CreditsSourced - origin.CreditsSourced == posted.Pay,
            $"Delivering relief did not pay once from the registry: {game.Credits} cr, {audit.Failure}.");
        game.Of(Banner.Freehold).Credits = 0;
        Check.Tick(game, 3 * Campaign.TicksPerSecond);
        Check.That(game.State.Relief is { Phase: ReliefPhase.Paid } paid && paid.Posted == posted.Posted && game.Credits == 0,
            "A second ruin posted or paid another relief haul.");
        var loaded = Campaign.Deserialize(game.Serialize());
        Check.That(loaded.State.Relief == game.State.Relief, "The paid relief record did not survive a save.");
        game.State.Relief = posted with { Pay = Campaign.MaximumReliefPay + 1 };
        Check.That(!Loads(game), "A save with an out-of-range relief payout was accepted.");
    }

    // A funded neutral cells request two lanes out, with the flagship docked at the supplier.
    static (Campaign Game, FreightTerms Terms) FreightFixture(bool relaxed)
    {
        var game = Campaign.NewConfigured(new CampaignConfig { RelaxedDeadlines = relaxed });
        Check.Park(game, Catalog.Home);
        var target = new SectorId(4);
        game.At(target).Port = new Port { Owner = Banner.Vesper, Funds = 1200, Facilities = Facilities.Relay,
            Integrity = 160, Stock = new(Cells: 10) };
        game.Local.Port!.MarketStock = new(Cells: 15);
        game.State.Progress.VisitedMask |= 1 << target.Value;
        game.Of(Banner.Freehold).Credits = 4000;
        var terms = game.QuoteFreight(Banner.Freehold, Catalog.Home, target, Material.Cells) ??
            throw new InvalidOperationException("No funded freight fixture.");
        return (game, terms);
    }

    public static void RelaxedDeadlines()
    {
        var (standard, normal) = FreightFixture(false);
        var (relaxed, eased) = FreightFixture(true);
        Check.That(!standard.RelaxedDeadlines && relaxed.RelaxedDeadlines && relaxed.State.Config!.RelaxedDeadlines,
            "The launch option did not reach the campaign.");
        Check.That(eased.Seconds == normal.Seconds * Campaign.RelaxedDeadlinePercent / 100 &&
            eased with { Seconds = normal.Seconds } == normal,
            $"Relaxed deadlines changed more than the delivery window: {normal} vs {eased}.");
        Check.Give(standard, new SignFreight(standard.Flagship.Id, normal));
        Check.Give(relaxed, new SignFreight(relaxed.Flagship.Id, eased));
        var tick = standard.State.Tick;
        Check.That(standard.Flagship.Freight!.Deadline - tick == normal.Seconds * (long)Campaign.TicksPerSecond &&
            relaxed.Flagship.Freight!.Deadline - relaxed.State.Tick == eased.Seconds * (long)Campaign.TicksPerSecond,
            "A signed contract did not carry its quoted delivery window.");
        Check.That(standard.FreightPickupSeconds(2) == 34 && relaxed.FreightPickupSeconds(2) == 51,
            "The pickup allowance did not scale with relaxed deadlines.");
        var reopened = Campaign.Deserialize(relaxed.Serialize());
        Check.That(reopened.RelaxedDeadlines && reopened.Flagship.Freight!.Deadline == relaxed.Flagship.Freight!.Deadline,
            "Relaxed deadlines did not survive a save.");
        Check.That(!System.Text.Encoding.UTF8.GetString(standard.Serialize()).Contains("RelaxedDeadlines", StringComparison.Ordinal),
            "Standard saves now write the relaxed deadline option.");
    }

    public static void Standing()
    {
        var fresh = Campaign.Legacy();
        Check.That(fresh.State.Diplomacy.All(pair => pair.Standing == 0) &&
            !System.Text.Encoding.UTF8.GetString(fresh.Serialize()).Contains("\"Standing\"", StringComparison.Ordinal),
            "A new campaign started with standing or wrote it to the save.");

        var (game, neutral) = FreightFixture(false);
        var vesper = game.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == Banner.Vesper);
        vesper.Standing = 50;
        var favoured = game.QuoteFreight(Banner.Freehold, Catalog.Home, neutral.Destination, Material.Cells)!.Value;
        Check.That(favoured.Payout == neutral.Payout + Campaign.StandingFreightPremium(neutral.Units, 50) &&
            favoured.Payout > neutral.Payout && favoured.StandingBasis == 50 &&
            favoured.Collateral < neutral.Collateral &&
            favoured with { Payout = neutral.Payout, StandingBasis = 0, BondBasis = neutral.BondBasis, Collateral = neutral.Collateral } == neutral,
            $"Good standing did not raise the freight payout and improve the bond basis: {neutral.Payout} -> {favoured.Payout}.");
        Check.Give(game, new SignFreight(game.Flagship.Id, favoured));
        var id = game.Flagship.Freight!.Id;
        Check.Give(game, new LoadFreight(id));
        Check.Park(game, neutral.Destination);
        Check.Give(game, new DeliverFreight(id));
        Check.That(game.StandingWith(Banner.Vesper) == 50 + Campaign.StandingPerDelivery,
            "A delivery to a rival depot did not raise its standing.");
        Check.That(Campaign.Deserialize(game.Serialize()).StandingWith(Banner.Vesper) == 54, "Standing did not survive a save.");

        var (shunned, terms) = FreightFixture(false);
        var pair = shunned.State.Diplomacy.Single(item => item.A == Banner.Freehold && item.B == Banner.Vesper);
        pair.Standing = Campaign.StandingEmbargo + 1;
        var poor = shunned.QuoteFreight(Banner.Freehold, Catalog.Home, terms.Destination, Material.Cells);
        Check.That(poor is { } low && low.Payout < terms.Payout, "Poor standing did not cut the freight payout.");
        Check.Give(shunned, new SetRelation(Banner.Vesper, Relation.War));
        Check.That(shunned.StandingWith(Banner.Vesper) == Campaign.StandingEmbargo + 1 + Campaign.StandingPerWar &&
            shunned.State.Log.Any(entry => entry.Text.Contains("closed its freight office", StringComparison.Ordinal)),
            "Declaring war did not lower standing into an embargo with a notice.");
        pair.Status = Relation.Neutral;
        Check.That(shunned.QuoteFreight(Banner.Freehold, Catalog.Home, terms.Destination, Material.Cells) is null,
            "An embargoed house still posted a freight request.");

        var treaty = Campaign.Legacy();
        var meridian = treaty.State.Diplomacy.Single(item => item.A == Banner.Freehold && item.B == Banner.Meridian);
        meridian.Status = Relation.Neutral;
        treaty.Of(Banner.Freehold).Credits = 50_000;
        Check.Give(treaty, new SetRelation(Banner.Meridian, Relation.Trade));
        Check.That(treaty.StandingWith(Banner.Meridian) == Campaign.StandingPerTreaty, "A treaty did not raise standing.");
        for (var i = 0; i < 20; i++) meridian.Standing = Math.Clamp(meridian.Standing + 15, -100, 100);
        Check.That(meridian.Standing == Campaign.MaximumStanding, "Standing was not capped.");
        meridian.Standing = 101;
        Check.That(!Loads(treaty), "A save with standing above 100 was accepted.");
        meridian.Standing = 0;
        treaty.State.Diplomacy.First(item => item.A != Banner.Freehold && item.B != Banner.Freehold).Standing = 5;
        Check.That(!Loads(treaty), "A save with standing between two rival houses was accepted.");
    }

    public static void QuickFiling()
    {
        var game = Campaign.Legacy();
        game.State.Progress.Earned = 0b111;
        var offers = game.QuoteCharterRewards(0);
        var cash = offers.Single(offer => offer.Kind == CharterRewardKind.Cash);
        var grant = game.QuoteCharterRewards(1).Single(offer => offer.Kind != CharterRewardKind.Cash);
        var before = game.Credits;
        var money = Check.Money(game);
        Check.Give(game, new ClaimContract());
        var claims = game.State.CharterRewards!.Claims;
        Check.That(game.CharterRewardSettled(0) && game.Credits == before + cash.Cash && Check.Money(game) == money &&
            claims.Count == 1 && claims[0] is { Award: 0, Kind: CharterRewardKind.Cash } record && record.Cash == cash.Cash,
            "Quick filing did not settle the earliest award as a recorded cash choice.");

        Check.Give(game, new ClaimContract(grant.Kind));
        Check.That(game.CharterRewardSettled(1) && game.Credits == before + cash.Cash && claims.Count == 2 &&
            claims[1].Award == 1 && claims[1].Kind == grant.Kind,
            $"Quick filing with {grant.Kind} did not settle the earliest award offering that grant.");
        Check.That(!game.Execute(new ClaimContract((CharterRewardKind)99)).Ok && !game.CharterRewardSettled(2),
            "An unknown grant kind settled a charter.");
        var replay = Campaign.Deserialize(game.Serialize());
        Check.That(replay.State.CharterRewards!.Claims.Count == 2, "Quick-filed claims did not survive a save.");
        Check.Give(game, new ClaimContract());
        Check.That(!game.Execute(new ClaimContract()).Ok && claims.Count == 3, "Quick filing paid an award twice.");
    }

    public static void SensorKits()
    {
        var game = Campaign.Legacy();
        var home = game.At(Catalog.Home).Port!;
        home.Facilities |= Facilities.Refinery;
        home.Stock = home.Stock with { Silica = 1 };
        Check.Tick(game, 40 * Campaign.TicksPerSecond);
        Check.That(home.Processing.SensorKits == 0 && game.SensorKitsStocked == 0,
            "The refinery assembled a sensor kit without two Silica.");

        home.Stock = home.Stock with { Silica = 40, Cells = 40 };
        var audit = game.AuditEconomy();
        Check.Tick(game, 61 * Campaign.TicksPerSecond);
        var kits = home.Processing.SensorKits;
        var after = game.AuditEconomy();
        Check.That(kits == 2 && game.SensorKitsStocked == 2,
            $"A level-I Freehold refinery made {kits} sensor kits in 61 s instead of 2.");
        Check.That(after.WorldCredits - after.ExpectedCredits == audit.WorldCredits - audit.ExpectedCredits,
            "Assembling sensor kits moved credits.");

        var credits = game.Credits;
        var target = game.State.Sectors.First(sector => sector.Id != Catalog.Home && game.Charted(sector.Id)).Id;
        var launched = game.Execute(new LaunchScanProbe(target));
        Check.That(launched.Ok && launched.Message.Contains("Sensor kit", StringComparison.Ordinal) &&
            game.Credits == credits && home.Processing.SensorKits == kits - 1,
            $"A stocked sensor kit did not pay for the scan probe: {launched.Message}");

        var restored = Campaign.Deserialize(game.Serialize());
        Check.That(restored.State.Sectors[Catalog.Home.Value].Port!.Processing.SensorKits == kits - 1,
            "Sensor kits did not survive a save.");

        home.Processing.SensorKits = Catalog.SensorKitCap;
        Check.Tick(game, 40 * Campaign.TicksPerSecond);
        Check.That(home.Processing.SensorKits == Catalog.SensorKitCap, "The refinery stocked kits past the cap.");

        home.Processing.SensorKits = 0;
        home.Stock = home.Stock with { Silica = 0 };
        game.Of(Banner.Freehold).Credits = 10;
        Check.That(!game.Execute(new LaunchScanProbe(target)).Ok && game.Credits == 10,
            "A scan probe launched with no kit and no credits.");

        var rival = game.State.Sectors.First(sector => sector.Port is { Owner: not Banner.Freehold }).Port!;
        rival.Facilities |= Facilities.Refinery;
        rival.Stock = rival.Stock with { Silica = 40, Cells = 40 };
        Check.Tick(game, 61 * Campaign.TicksPerSecond);
        Check.That(rival.Processing.SensorKits == 0, "A rival refinery assembled Freehold sensor kits.");
        home.Processing.SensorKits = Catalog.SensorKitCap + 1;
        Check.That(!SaveRoundTrips(game), "A save with more sensor kits than the cap passed validation.");
        home.Processing.SensorKits = 0;
        Check.World(game);
    }

    private static bool SaveRoundTrips(Campaign game)
    {
        try { Campaign.Deserialize(game.Serialize()); return true; }
        catch (InvalidDataException) { return false; }
    }

    public static void IndustrialHub()
    {
        static (Campaign Game, Port Home) Refinery(HubSpecialization spec)
        {
            var game = Campaign.Legacy();
            var home = game.At(Catalog.Home).Port!;
            home.Facilities |= Facilities.Refinery;
            home.Specialization = spec;
            home.Stock = home.Stock with { Ore = 60, Silica = 40, Cells = 40 };
            return (game, home);
        }

        var (plain, plainHome) = Refinery(HubSpecialization.None);
        var (hub, hubHome) = Refinery(HubSpecialization.Industrial);
        Check.Tick(plain, 47 * Campaign.TicksPerSecond);
        Check.Tick(hub, 47 * Campaign.TicksPerSecond);
        Check.That(plainHome.Processing.SensorKits == 1 && hubHome.Processing.SensorKits == 2,
            $"A 30 s kit batch took {plainHome.Processing.SensorKits} kits plain and {hubHome.Processing.SensorKits} " +
            "at an Industrial hub in 47 s; the hub should cut it to 22.5 s.");
        Check.That(hubHome.Stock.Alloy > plainHome.Stock.Alloy,
            $"The Industrial hub smelted {hubHome.Stock.Alloy} alloy against {plainHome.Stock.Alloy} without it.");

        var (cut, cutHome) = Refinery(HubSpecialization.Industrial);
        cutHome.Facilities &= ~Facilities.Relay;
        Check.Tick(cut, 47 * Campaign.TicksPerSecond);
        Check.That(cutHome.Processing.SensorKits == 1, "The Industrial hub cut batch time without relay supply.");
        Check.World(hub);
    }

    public static void TollRefining()
    {
        var game = Campaign.Legacy();
        var meridian = game.State.Sectors.First(sector => sector.Port is { Owner: Banner.Meridian } port &&
            port.Has(Facility.Refinery)).Id;
        var ship = game.Flagship;
        Check.Park(game, Catalog.Home);
        game.At(Catalog.Home).Port!.Facilities |= Facilities.Refinery;
        ship.Cargo = new(Ore: 25);
        Check.That(game.QuoteTollRefining(Catalog.Home).Blocker == "FREEHOLD REFINERIES USE DEPOT ORE",
            "The Freehold was offered a toll at its own port.");

        Check.Park(game, meridian);
        game.Of(Banner.Freehold).Credits = 20;
        var poor = game.QuoteTollRefining(meridian);
        Check.That(poor is { Ore: 20, Alloy: 10, Toll: 30, Seconds: 20, Blocker: "NEED 30 CR" } &&
            !game.Execute(new TollRefine(meridian)).Ok && ship.Cargo.Ore == 25,
            $"A toll ran without the fee: {poor}.");

        game.Of(Banner.Freehold).Credits = 500;
        var port = game.At(meridian).Port!;
        var funds = port.Funds;
        var audit = game.AuditEconomy();
        Check.Give(game, new TollRefine(meridian));
        Check.That(ship.Cargo.Ore == 5 && game.Credits == 470 && port.Funds == funds + 30 &&
            game.State.TollBatch is { Ore: 20, Alloy: 10, Toll: 30 },
            "The toll refinery did not take 20 t ore and 30 cr into a pending batch.");
        Check.That(!game.Execute(new TollRefine(meridian)).Ok, "A second toll batch started while the first was in the furnace.");
        var after = game.AuditEconomy();
        Check.That(after.WorldCredits - after.ExpectedCredits == audit.WorldCredits - audit.ExpectedCredits,
            "Paying the toll broke credit conservation.");

        var restored = Campaign.Deserialize(game.Serialize());
        Check.That(restored.State.TollBatch == game.State.TollBatch, "The toll batch did not survive a save.");

        Check.Tick(game, 10 * Campaign.TicksPerSecond);
        Check.That(ship.Cargo.Alloy == 0 && game.State.TollBatch is not null && game.TollSecondsLeft is > 0 and <= 10,
            "The toll alloy arrived before the batch time.");
        ship.Docked = false;
        Check.Tick(game, 12 * Campaign.TicksPerSecond);
        Check.That(ship.Cargo.Alloy == 0 && game.State.TollBatch is not null,
            "Toll alloy reached an undocked flagship.");
        ship.Docked = true;
        Check.Tick(game, 2 * Campaign.TicksPerSecond);
        Check.That(ship.Cargo.Alloy == 10 && game.State.TollBatch is null,
            $"The docked flagship did not collect 10 t alloy (has {ship.Cargo.Alloy} t).");

        ship.Cargo = new(Ore: 3);
        Check.That(game.QuoteTollRefining(meridian) is { Ore: 2, Alloy: 1, Toll: 3, Blocker: null },
            "An odd ore load did not round down to whole batches.");
        game.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == Banner.Meridian).Status = Relation.War;
        Check.That(game.QuoteTollRefining(meridian).Blocker == "REFUSED AT WAR", "A refinery at war took a toll.");

        game.State.TollBatch = new(meridian, 20, 10, 31, game.State.Tick);
        Check.That(!Loads(game), "A toll batch with a forged fee passed save validation.");
        game.State.TollBatch = null;
        Check.World(game);

        static bool Loads(Campaign game)
        {
            try { Campaign.Deserialize(game.Serialize()); return true; }
            catch (InvalidDataException) { return false; }
        }
    }

    public static void CrewQuote()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        ship.Hull = Hull.Capital;
        ship.Crew = 0;
        game.Of(Banner.Freehold).Credits = 5000;
        var quote = game.QuoteCrewHire(Catalog.Home, ship.RequiredCrew);
        Check.That(quote.Count == 6 && quote.Pool == 8 && quote.Rested == 8 && quote.Cost > 6 * 37,
            $"A rested level-I yard quoted {quote} for a capital complement.");

        var before = game.Credits;
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.That(before - game.Credits == quote.Cost,
            $"The yard quoted {quote.Cost} cr for six crew but charged {before - game.Credits} cr.");
        var drained = game.QuoteCrewHire(Catalog.Home, 6);
        Check.That(drained.Rested == 2 && drained.Cost > quote.Cost,
            $"Hiring six hands left {drained.Rested} rested at {drained.Cost} cr for six more.");

        Check.Tick(game, 600 * Campaign.TicksPerSecond);
        var rested = game.QuoteCrewHire(Catalog.Home, 6);
        Check.That(rested.Rested >= 7 && rested.Cost < drained.Cost, $"The labor pool did not recover: {rested}.");
        Check.That(game.QuoteCrewHire(new SectorId(-1), 2) == default && game.QuoteCrewHire(Catalog.Home, 0) == default,
            "An invalid crew quote returned terms.");
    }

    public static void SpareParts()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 3000;
        var home = game.At(Catalog.Home).Port!;
        var ship = game.Flagship;
        var first = game.QuoteRefit(ship, Module.Torch);
        Check.That(!first.FromSpares && !first.ToSpares && first.NetCost < Catalog.Part(Module.Torch).Price,
            "A standard-issue Vernier went to the spare pool instead of trading in.");
        Check.Give(game, new Equip(ship.Id, Module.Torch));
        Check.That(home.SpareParts is null, "The yard stored a standard-issue part.");

        var before = game.Credits;
        var upgrade = game.QuoteRefit(ship, Module.VectorDrive);
        Check.That(upgrade is { FromSpares: false, ToSpares: true } && upgrade.NetCost == Catalog.Part(Module.VectorDrive).Price,
            $"Storing the torch should forgo its trade-in: {upgrade}.");
        Check.Give(game, new Equip(ship.Id, Module.VectorDrive));
        Check.That(before - game.Credits == upgrade.NetCost && game.SpareCount(Catalog.Home, Module.Torch) == 1,
            "The removed torch did not reach the yard's spare pool.");

        before = game.Credits;
        var back = game.QuoteRefit(ship, Module.Torch);
        var result = game.Execute(new Equip(ship.Id, Module.Torch));
        Check.That(back is { FromSpares: true, ToSpares: true, NetCost: 0 } && result.Ok && game.Credits == before &&
            ship.Fit.Drive == Module.Torch && game.SpareCount(Catalog.Home, Module.Torch) == 0 &&
            game.SpareCount(Catalog.Home, Module.VectorDrive) == 1 && result.Message.Contains("yard spares", StringComparison.Ordinal),
            $"The stored torch was not drawn before buying: {back} / {result.Message}");

        var restored = Campaign.Deserialize(game.Serialize());
        Check.That(restored.SpareCount(Catalog.Home, Module.VectorDrive) == 1, "The spare pool did not survive a save.");

        Check.Give(game, new UndoRefit(ship.Id));
        Check.That(ship.Fit.Drive == Module.VectorDrive && game.Credits == before &&
            game.SpareCount(Catalog.Home, Module.Torch) == 1 && game.SpareCount(Catalog.Home, Module.VectorDrive) == 0,
            "Undoing a spare-pool refit did not put both parts back.");

        var meridian = game.State.Sectors.First(sector => sector.Port is { Owner: Banner.Meridian } port &&
            port.Has(Facility.Shipyard)).Id;
        Check.Park(game, meridian);
        var foreign = game.QuoteRefit(ship, Module.Torch);
        Check.That(!foreign.FromSpares && !foreign.ToSpares && game.SpareCount(meridian, Module.Torch) == 0,
            "A foreign yard used the Freehold spare pool.");

        home.SpareParts = Enumerable.Repeat(Module.Torch, Campaign.SparePartsCap + 1).ToList();
        Check.That(!Loads(game), "A spare pool over the cap passed save validation.");
        home.SpareParts = [Module.Torch];
        Check.World(game);

        static bool Loads(Campaign game)
        {
            try { Campaign.Deserialize(game.Serialize()); return true; }
            catch (InvalidDataException) { return false; }
        }
    }

    public static void RenewingDeposits()
    {
        var game = Campaign.Legacy();
        var stripped = game.State.Sectors.Where(sector => game.Charted(sector.Id) &&
            game.BeltDepletion(sector.Id) >= Campaign.SeamRenewalDepletion).Select(sector => sector.Id.Value).ToList();
        Check.That(stripped.Count == 0, $"Fresh belts already read as stripped: {string.Join(", ", stripped)}.");

        // A long-mined belt: the field is full of one-ton fragments, so drift cannot refill it.
        var home = game.At(Catalog.Home);
        foreach (var rock in home.Rocks)
        {
            rock.Units = 1;
            rock.TraceRemaining = 0;
            rock.Priority = false;
        }
        for (var index = 0; home.Rocks.Count < 38; index++)
            home.Rocks.Add(new Rock { Id = new(game.State.NextRock++), Position = new(-900 - index * 30, -600 + index * 25),
                Radius = 14, Grade = 1, Material = Material.Ore, Units = 1 });
        var healthy = game.State.Sectors.First(sector => sector.Id != Catalog.Home && game.Charted(sector.Id) &&
            game.BeltDepletion(sector.Id) < 0.3f);
        var origin = game.AuditEconomy();

        Check.Tick(game, 100 * Campaign.TicksPerSecond);
        Check.That(home.DepletedSeconds == 100, $"The stripped belt counted {home.DepletedSeconds} s instead of 100.");
        var restored = Campaign.Deserialize(game.Serialize());
        Check.That(restored.At(Catalog.Home).DepletedSeconds == 100, "The depletion clock did not survive a save.");

        Check.Tick(game, (Campaign.SeamRenewalSeconds - 101) * Campaign.TicksPerSecond);
        Check.That(home.DepletedSeconds == Campaign.SeamRenewalSeconds - 1 &&
            game.State.EconomyLedger?.Any(entry => entry.Kind == EconomyEntryKind.SeamRenewal) != true,
            "The belt renewed before it had stayed stripped long enough.");

        Check.Tick(game, Campaign.TicksPerSecond);
        var ore = Catalog.Sector(Catalog.Home).Ore;
        var entry = game.State.EconomyLedger?.LastOrDefault(item => item.Kind == EconomyEntryKind.SeamRenewal);
        Check.That(entry is { From: EconomyAccount.Natural, To: EconomyAccount.Belt, Units: Campaign.RenewedSeamUnits } &&
            entry.Material == ore && entry.Sector == Catalog.Home,
            $"The renewed seam was not recorded as a natural resource source: {entry}.");
        var seam = home.Rocks.Last();
        Check.That(home.Rocks.Count == 38 && seam is { Scanned: true, Grade: Campaign.RenewedSeamGrade } && seam.Material == ore &&
            seam.Units == Campaign.RenewedSeamUnits + 1 && home.DepletedSeconds == 0,
            "The renewed seam did not replace a spent fragment within the rock cap.");
        Check.That(game.State.Log.Any(radio => radio.Kind == NoticeKind.Scan && radio.Text.Contains("renewed", StringComparison.Ordinal)),
            "The renewal raised no Scan notice.");
        Check.That(healthy.DepletedSeconds == 0 && game.State.EconomyLedger!.Count(item => item.Kind == EconomyEntryKind.SeamRenewal) == 1,
            "A healthy belt also counted toward renewal.");

        var audit = game.AuditEconomy();
        Check.That(audit.LedgerValid && audit.WorldCredits - audit.ExpectedCredits == origin.WorldCredits - origin.ExpectedCredits,
            $"Seam renewal disturbed the economy audit: {audit.Failure}");
        Check.That(Campaign.Deserialize(game.Serialize()).At(Catalog.Home).Rocks.Count == 38, "The renewed belt did not reload.");

        home.DepletedSeconds = Campaign.SeamRenewalSeconds + 1;
        Check.That(!Loads(game), "A depletion clock past the renewal threshold passed save validation.");
        home.DepletedSeconds = 0;
        Check.World(game);

        static bool Loads(Campaign game)
        {
            try { Campaign.Deserialize(game.Serialize()); return true; }
            catch (InvalidDataException) { return false; }
        }
    }
}


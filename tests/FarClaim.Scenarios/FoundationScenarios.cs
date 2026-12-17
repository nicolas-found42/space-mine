using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FarClaim.Core;
using FarClaim.Scenarios;

internal static class FoundationScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private static readonly SectorId Frontier = new(4);

    public static void ObservationFactsAndSaveV12()
    {
        ObserverConsumesNeitherRngNorState();
        TwoDeliveriesInOneSecondEmitStableFacts();
        SaveV12MigratesAndRejectsForgery();
    }

    public static void CharterRewardUsability()
    {
        AllAwardsQuoteCompatibleRoles();
        SlipwaysChiefIncreasesActualRefineryOutput();
        NonCashGrantChargesNothingAndSettlesOnce();
        HubLicenseSelectsAnEligiblePort();
        CappedBlueprintAndRecruitMismatchAreExplained();
        LegacyMismatchReassignsExplicitlyAndFree();
    }

    private static void ObserverConsumesNeitherRngNorState()
    {
        var plain = DeliveryFixture(1);
        var observed = DeliveryFixture(1);
        var observer = new RecordingObserver();
        observed.SetObserver(observer);
        Check.That(plain.Execute(new SetAutoResumeWithdrawals(true)).Ok &&
            observed.Execute(new SetAutoResumeWithdrawals(true)).Ok,
            "Observer fixture command was rejected.");
        for (var tick = 0; tick < 2 * Second; tick++)
        {
            Check.Tick(plain, 1);
            Check.Tick(observed, 1);
        }
        Check.That(plain.Digest() == observed.Digest(),
            $"Observation changed simulation state: {Campaign.FirstDivergentField(plain, observed)}.");
        Check.That(observer.Entries.Count > 0 &&
            observer.Entries.Any(e => e.Stage == "economy" && e.Phase == "start") &&
            observer.Entries.Any(e => e.Stage == "economy" && e.Phase == "end") &&
            observer.Entries.Any(e => e.Stage == "extension-stage" && e.Phase == "governance") &&
            observer.Entries.Any(e => e.Stage == "command") &&
            observer.Entries.Any(e => e.Stage == "fact" && e.Phase == nameof(SettlementFactKind.FreightDelivered) && e.Before.Length > 0 && e.After.Length > 0),
            $"Observer did not record tick, stage, actor/target, before and after values ({observer.Entries.Count} entries).");
        Check.That(observed.RecentFacts.Any(f => f.Kind == SettlementFactKind.FreightDelivered &&
            f.Quantity == 5 && f.Cost == 20 && f.Ship is not null && f.Origin == Catalog.Home && f.Destination == Frontier),
            "Freight delivery did not emit a typed settled fact.");

        var difference = Campaign.Deserialize(observed.Serialize());
        difference.Find(observed.RecentFacts[0].Ship ?? observed.State.Ships[^1].Id)!.Cargo =
            difference.Find(observed.State.Ships[^1].Id)!.Cargo.Add(Material.Alloy, 1);
        var report = Campaign.FirstDivergentField(observed, difference);
        Check.That(report.Contains("Ships", StringComparison.Ordinal) || report.Contains("Cargo", StringComparison.Ordinal),
            $"First divergent field did not name the changed entity: {report}.");
    }

    private static void TwoDeliveriesInOneSecondEmitStableFacts()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var home = game.Local.Port!;
        home.Stock = new(Alloy: 20);
        game.Of(Banner.Freehold).Credits = 4000;
        var destination = game.At(Frontier);
        destination.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Depot, Integrity = 170, Funds = 200 };
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var first = game.State.Ships[^1];
        Check.Give(game, new Recruit(first.Id, first.RequiredCrew));
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var second = game.State.Ships[^1];
        Check.Give(game, new Recruit(second.Id, second.RequiredCrew));
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id && ship.Id != first.Id && ship.Id != second.Id);
        game.State.LatestFreightId = 2;
        LoadCarrier(game, first, new FreightId(1), 5, 20);
        LoadCarrier(game, second, new FreightId(2), 5, 20);
        var creditsBeforeTick = game.Credits;
        Check.Tick(game, Second - 1);
        var before = game.RecentFacts.Count;
        Check.Tick(game, 1);
        var deliveries = game.RecentFacts.Where(f => f.Kind == SettlementFactKind.FreightDelivered).ToArray();
        Check.That(deliveries.Length == 2 && deliveries[0].Id < deliveries[1].Id &&
            deliveries.All(f => f.Quantity == 5 && f.Cost == 20) &&
            destination.Port.Stock.Cells == 10 && game.Credits == creditsBeforeTick + 40,
            $"Two same-tick deliveries did not emit ordered facts once each: count={deliveries.Length}, cells={destination.Port.Stock.Cells}, credits={game.Credits - creditsBeforeTick}.");
        Check.That(game.RecentFacts.Count >= before && game.HasFactKey("freight:1:delivered") && game.HasFactKey("freight:2:delivered"),
            "Delivery fact keys were not persisted.");
        var duplicate = game.Execute(new DeliverFreight(new FreightId(1)));
        Check.That(!duplicate.Ok && game.RecentFacts.Count(f => f.Key == "freight:1:delivered") == 1,
            "A repeated terminal delivery emitted or paid twice.");
        var restored = Campaign.Deserialize(game.Serialize());
        Check.That(restored.Digest() == game.Digest() && restored.RecentFacts.Count == game.RecentFacts.Count &&
            restored.HasFactKey("freight:1:delivered"), "Settled facts did not survive a save round trip.");
    }

    private static void SaveV12MigratesAndRejectsForgery()
    {
        var game = DeliveryFixture(1);
        Check.Tick(game, Second);
        var json = JsonNode.Parse(game.Serialize())!.AsObject();
        Check.That(json["Version"]!.GetValue<int>() == 12, "Save envelope did not advance to version 12.");
        var v11 = json.DeepClone().AsObject();
        v11["Version"] = 11;
        var migrated = Campaign.Deserialize(JsonSerializer.SerializeToUtf8Bytes(v11));
        Check.That(migrated.Digest() == game.Digest(), "v11 migration changed migrated semantics or digest.");
        var future = json.DeepClone().AsObject();
        future["Version"] = 13;
        var rejected = false;
        try { Campaign.Deserialize(JsonSerializer.SerializeToUtf8Bytes(future)); }
        catch (NewerCampaignSaveException) { rejected = true; }
        Check.That(rejected, "A newer save version was accepted.");

        var forged = json.DeepClone().AsObject();
        forged["State"]!["Facts"]!["Recent"]![0]!["Id"] = 999;
        var forgedRejected = false;
        try { Campaign.Deserialize(JsonSerializer.SerializeToUtf8Bytes(forged)); }
        catch (InvalidDataException) { forgedRejected = true; }
        Check.That(forgedRejected, "A forged fact identity above NextFactId was accepted.");

        var duplicateKey = json.DeepClone().AsObject();
        var facts = duplicateKey["State"]!["Facts"]!["Recent"]!.AsArray();
        if (facts.Count > 1)
        {
            facts[1]!["Key"] = facts[0]!["Key"]!.GetValue<string>();
            var duplicateRejected = false;
            try { Campaign.Deserialize(JsonSerializer.SerializeToUtf8Bytes(duplicateKey)); }
            catch (InvalidDataException) { duplicateRejected = true; }
            Check.That(duplicateRejected, "A duplicate settled-fact key was accepted.");
        }
    }

    private static void AllAwardsQuoteCompatibleRoles()
    {
        var game = Campaign.New(41702);
        game.State.Progress.Earned = (1UL << Campaign.Charters.Count) - 1;
        game.State.Progress.Settled = 0;
        var officerOffers = 0;
        for (var award = 0; award < Campaign.Charters.Count; award++)
        {
            var offers = game.QuoteCharterRewards(award);
            Check.That(offers.Count == 2, $"Award {award} did not quote both cash and tangible choices.");
            foreach (var offer in offers)
            {
                if (offer.Kind != CharterRewardKind.Officer) continue;
                officerOffers++;
                Check.That(offer.Label.Contains("assign to", StringComparison.Ordinal) &&
                    offer.Label.Contains("Named officer", StringComparison.Ordinal),
                    $"Officer quote did not name the assignment and benefit: {offer.Label}");
                if (Campaign.Charters[award].Branch == Branch.Industry)
                    Check.That(offer.Label.Contains("Station Chief", StringComparison.Ordinal) &&
                        offer.Label.Contains("ChiefMetallurgist", StringComparison.Ordinal) &&
                        offer.Label.Contains("refinery", StringComparison.Ordinal),
                        $"Industry officer award {award} was not paired with a Station Chief refinery post: {offer.Label}");
            }
        }
        Check.That(officerOffers > 0 && Campaign.Charters.Count == 23,
            $"Expected all 23 charter awards and officer offers, observed {officerOffers}.");
        foreach (OfficerTrait trait in Enum.GetValues<OfficerTrait>())
        {
            var role = OfficerAssignmentRules.PreferredRole(trait);
            Check.That(OfficerAssignmentRules.TraitWorksInRole(trait, role) &&
                OfficerAssignmentRules.Benefit(trait, role).Length > 0,
                $"{trait} has no effective preferred role or benefit.");
        }
    }

    private static Campaign RefineryFixture()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Refinery;
        home.Level = 3;
        home.Integrity = home.MaximumIntegrity;
        home.Stock = new(Ore: 160, Ice: 160, Cells: 40, Alloy: 10);
        home.SupplySeconds = 15;
        game.State.Progress.Earned |= 1UL << 14; // Slipways (Industry officer award)
        return game;
    }

    private static void SlipwaysChiefIncreasesActualRefineryOutput()
    {
        var plain = RefineryFixture();
        var staffed = RefineryFixture();
        var result = staffed.Execute(new ChooseCharterReward(14, CharterRewardKind.Officer));
        Check.That(result.Ok, $"Could not file Slipways officer reward: {result.Message}");
        var chief = staffed.Governance.Officers.Single();
        Check.That(chief is { Role: OfficerRole.StationChief, Trait: OfficerTrait.ChiefMetallurgist },
            $"Slipways granted the wrong role/trait pair: {chief.Role} {chief.Trait}.");
        Check.That(staffed.Execute(new AssignOfficer(chief.Id, Sector: Catalog.Home)).Ok,
            "Station Chief could not be posted to the Home refinery.");
        Check.Tick(plain, 47 * Second);
        Check.Tick(staffed, 47 * Second);
        var plainAlloy = plain.At(Catalog.Home).Port!.Stock.Alloy;
        var staffedAlloy = staffed.At(Catalog.Home).Port!.Stock.Alloy;
        Check.That(staffedAlloy > plainAlloy,
            $"The corrected chief did not raise complete-batch refinery output ({staffedAlloy} vs {plainAlloy}).");
        Check.That(staffed.RecentFacts.Count(f => f.Kind == SettlementFactKind.RefineryBatch) >
            plain.RecentFacts.Count(f => f.Kind == SettlementFactKind.RefineryBatch),
            "Refinery batches were not emitted as settled facts.");
        Check.World(staffed);
    }

    private static void NonCashGrantChargesNothingAndSettlesOnce()
    {
        var game = RefineryFixture();
        game.Of(Banner.Freehold).Credits = 500;
        var credits = game.Credits;
        var funds = game.At(Catalog.Home).Port!.Funds;
        Check.That(game.Execute(new ChooseCharterReward(14, CharterRewardKind.Officer)).Ok,
            "Officer charter grant failed.");
        Check.That(game.Credits == credits && game.At(Catalog.Home).Port!.Funds == funds,
            "A noncash charter grant charged credits or port funds.");
        var claim = game.State.CharterRewards!.Claims.Single();
        var officer = game.Governance.Officers.Single();
        Check.That(claim is { Kind: CharterRewardKind.Officer, OfficerId: { } id } &&
            id == officer.Id && claim.GrantedRole == OfficerRole.StationChief &&
            claim.GrantedTrait == OfficerTrait.ChiefMetallurgist,
            "Officer grant provenance was not recorded.");
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.Digest() == game.Digest() &&
            reopened.Governance.Officers.Count == 1 &&
            reopened.QuoteCharterRewards(14)[0].Blocker is not null,
            "Officer grant did not survive reload or remained claimable.");
        var repeat = reopened.Execute(new ChooseCharterReward(14, CharterRewardKind.Officer));
        Check.That(!repeat.Ok && reopened.Governance.Officers.Count == 1,
            "A charter officer grant was issued twice.");
    }

    private static void HubLicenseSelectsAnEligiblePort()
    {
        static Campaign HubFixture()
        {
            var game = Campaign.New(41702);
            Check.Park(game, Catalog.Home);
            var home = game.At(Catalog.Home).Port!;
            home.Facilities |= Facilities.Relay;
            home.Specialization = HubSpecialization.None;
            var neighbor = Catalog.Neighbors(Catalog.Home)[0];
            game.At(neighbor).Port = new Port
            {
                Owner = Banner.Freehold, Facilities = Facilities.Relay, Integrity = 170, Level = 1
            };
            game.State.Progress.Earned |= 1UL << 13; // Warehouse network (Industry hub license)
            return game;
        }

        var chosen = HubFixture();
        var neighbor = Catalog.Neighbors(Catalog.Home)[0];
        Check.That(chosen.EligibleHubSectors().Contains(Catalog.Home) && chosen.EligibleHubSectors().Contains(neighbor),
            "Eligible hub list omitted an unspecialized Relay port.");
        var quote = chosen.QuoteCharterRewards(13, neighbor).Single(offer => offer.Kind == CharterRewardKind.HubLicense);
        Check.That(quote.Blocker is null && quote.Label.Contains(Catalog.Sector(neighbor).Name, StringComparison.Ordinal),
            $"Selected hub quote did not name the chosen port: {quote.Label} / {quote.Blocker}");
        Check.That(chosen.Execute(new ChooseCharterReward(13, CharterRewardKind.HubLicense, -1, neighbor)).Ok,
            "Hub license with selected port failed.");
        Check.That(chosen.At(neighbor).Port!.Specialization == HubSpecialization.Industrial &&
            chosen.At(Catalog.Home).Port!.Specialization == HubSpecialization.None &&
            chosen.State.CharterRewards!.Claims.Single().HubSector == neighbor,
            "Hub license was applied to the wrong port or lost its selection.");

        var defaulted = HubFixture();
        Check.That(defaulted.Execute(new ChooseCharterReward(13, CharterRewardKind.HubLicense)).Ok &&
            defaulted.At(Catalog.Home).Port!.Specialization == HubSpecialization.Industrial,
            "Hub license without a selection did not preserve the prior default port.");

        var unavailable = Campaign.New(41702);
        unavailable.State.Progress.Earned |= 1UL << 13;
        unavailable.At(Catalog.Home).Port!.Specialization = HubSpecialization.Industrial;
        var offers = unavailable.QuoteCharterRewards(13);
        Check.That(offers.Any(o => o.Kind == CharterRewardKind.Cash && o.Blocker is null) &&
            offers.Single(o => o.Kind == CharterRewardKind.HubLicense).Blocker is not null &&
            !unavailable.Execute(new ChooseCharterReward(13, CharterRewardKind.HubLicense)).Ok,
            "An unavailable hub grant did not explain itself or retain the cash choice.");
    }

    private static void CappedBlueprintAndRecruitMismatchAreExplained()
    {
        var game = Campaign.New(41702);
        game.State.Progress.Earned |= 1UL << 1; // Weight in the hold (Hauler blueprint)
        game.Exploration.Blueprints.Add(new BlueprintRecord
        {
            Hull = Hull.Hauler, IsOriginal = true, MaterialEfficiency = 10, TimeEfficiency = 20
        });
        var offers = game.QuoteCharterRewards(1);
        Check.That(offers.Single(o => o.Kind == CharterRewardKind.Blueprint).Blocker is { } block &&
            block.Contains("maximum efficiency", StringComparison.Ordinal) &&
            offers.Any(o => o.Kind == CharterRewardKind.Cash && o.Blocker is null) &&
            !game.Execute(new ChooseCharterReward(1, CharterRewardKind.Blueprint)).Ok,
            "A capped blueprint grant did not explain itself or preserve the cash choice.");

        var mismatch = game.Execute(new RecruitOfficer("Bad Pair", OfficerRole.Captain, OfficerTrait.ChiefMetallurgist));
        Check.That(!mismatch.Ok && mismatch.Message.Contains("Station Chief", StringComparison.Ordinal) &&
            game.Governance.Officers.Count == 0, "Recruiting a mismatched officer was accepted without an explanation.");
    }

    private static void LegacyMismatchReassignsExplicitlyAndFree()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 600;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Refinery;
        home.Stock = home.Stock with { Ore = 100, Ice = 100, Cells = 30 };
        var gov = game.Governance;
        gov.NextOfficerId = 1;
        var legacy = new Officer
        {
            Id = new OfficerId(1), Name = "Legacy Chief", Role = OfficerRole.Captain,
            Trait = OfficerTrait.ChiefMetallurgist, Level = 3, Loyalty = 67, Xp = 140,
            AssignedShip = game.Flagship.Id
        };
        gov.Officers.Add(legacy);
        var preview = game.PreviewOfficerReassignment(legacy.Id);
        Check.That(preview.Blocker == "" && preview.ProposedRole == OfficerRole.StationChief &&
            preview.VacatedShip == game.Flagship.Id && preview.Benefit.Contains("refinery", StringComparison.Ordinal),
            $"Legacy reassignment preview omitted the vacated post or benefit: {preview}");
        var credits = game.Credits;
        Check.That(game.Execute(new ReassignLegacyOfficer(legacy.Id)).Ok &&
            legacy is { Role: OfficerRole.StationChief, Level: 3, Loyalty: 67, Xp: 140 } &&
            legacy.AssignedShip is null && game.Credits == credits,
            "Legacy reassignment was not free or lost identity/history.");
        Check.That(!game.Execute(new ReassignLegacyOfficer(legacy.Id)).Ok &&
            game.PreviewOfficerReassignment(legacy.Id).Blocker.Length > 0,
            "A compatible officer was reassigned again.");
        Check.That(game.Execute(new AssignOfficer(legacy.Id, Sector: Catalog.Home)).Ok &&
            game.OfficerRefineryMultiplier(Catalog.Home) > 1.18f,
            "Reassigned legacy chief did not apply at an eligible refinery.");
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.Digest() == game.Digest(), "Legacy reassignment did not survive reload.");
    }

    private static Campaign DeliveryFixture(int freightId)
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        game.Of(Banner.Freehold).Credits = 5000;
        var destination = game.At(Frontier);
        destination.Port = new()
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot, Integrity = 170, Funds = 200, Stock = default
        };
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var carrier = game.State.Ships[^1];
        Check.Give(game, new Recruit(carrier.Id, carrier.RequiredCrew));
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id && ship.Id != carrier.Id);
        LoadCarrier(game, carrier, new FreightId(freightId), 5, 20);
        return game;
    }

    private static void LoadCarrier(Campaign game, Ship carrier, FreightId id, int units, int payout)
    {
        carrier.Sector = Catalog.Home;
        carrier.Next = Frontier;
        carrier.TransitSeconds = 1;
        carrier.Fuel = 20;
        carrier.Cargo = new(Cells: units);
        carrier.Freight = new FreightContract(id,
            new FreightTerms(Catalog.Home, Frontier, Banner.Freehold, Banner.Freehold, Material.Cells, units, 10, payout, 43),
            3 * Second, FreightPhase.Loaded);
        game.State.LatestFreightId = Math.Max(game.State.LatestFreightId, id.Value);
    }

    private sealed class RecordingObserver : ICampaignObserver
    {
        public List<CampaignObservation> Entries { get; } = [];
        public void Observe(CampaignObservation observation) => Entries.Add(observation);
    }
}

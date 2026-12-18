using System.Numerics;
using FarClaim.Core;
using FarClaim.Scenarios;

internal static class CareerSystemsScenarios
{
    private const int Second = Campaign.TicksPerSecond;
    private static readonly SectorId Frontier = new(4);

    public static void OfficerWorkingHistories()
    {
        WorkingCreditFollowsRealWorkAndSurvivesReload();
        IdleOfficerEarnsNothingAndReassignmentStopsCredit();
        ShipLossReleasesCaptainAndRecordsMemory();
        MentoringAndPaidRecovery();
        ConflictingAssignmentsDoNotCloneDuties();
    }

    public static void QualificationsAndPremiumWork()
    {
        QualifyingTripsUnlockPremiumFreightAndKeepBasicRoute();
        BoardingBuildsMilitaryCredential();
        RepairBuildsEngineeringCredential();
        SurveyBuildsSurveyCredential();
        SpecializedPostingRequiresCertifiedCaptain();
    }

    public static void CharterEvidenceAndCompanyRecord()
    {
        IdleOrdersAndDisconnectedHubDoNotEarnCharters();
        RealFreightRefineryAndOfficerWorkEarnAlternatives();
        CoreDepotRetainsAlternatePath();
        SettledLegacySaveKeepsAwards();
    }

    private static Campaign EconomyFixture(out Ship hauler)
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 12000;
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Refinery | Facilities.Exchange | Facilities.Relay | Facilities.Shipyard;
        home.Level = 3;
        home.Integrity = home.MaximumIntegrity;
        home.SupplySeconds = 18;
        home.Stock = new(Ore: 160, Ice: 160, Cells: 60, Alloy: 60);
        game.At(Frontier).Port = new()
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 170, Level = 2,
            Funds = 2000, Stock = new(Cells: 2), SupplySeconds = 4
        };
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        var carrierId = hauler.Id;
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id && ship.Id != carrierId);
        return game;
    }

    private static Officer Recruit(Campaign game, string name, OfficerRole role, OfficerTrait trait)
    {
        Check.Give(game, new RecruitOfficer(name, role, trait));
        return game.Governance.Officers[^1];
    }

    private static void DeliverFreightOnce(Campaign game, Ship hauler, int id)
    {
        game.State.LatestFreightId = Math.Max(game.State.LatestFreightId, id);
        hauler.Sector = Catalog.Home;
        hauler.Next = Frontier;
        hauler.TransitSeconds = 1;
        hauler.Fuel = 20;
        hauler.Cargo = new(Cells: 5);
        hauler.Freight = new(new FreightId(id),
            new FreightTerms(Catalog.Home, Frontier, Banner.Freehold, Banner.Freehold, Material.Cells, 5, 10, 20, 43),
            (game.State.Tick / Second + 180) * Second, FreightPhase.Loaded);
        Check.Tick(game, Second);
    }

    private static void WorkingCreditFollowsRealWorkAndSurvivesReload()
    {
        var game = EconomyFixture(out var hauler);
        var captain = Recruit(game, "Active Captain", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: hauler.Id));
        DeliverFreightOnce(game, hauler, 1);
        Check.That(captain.Service!.Total > 0 && captain.Service.Freight > 0 && captain.Xp > 0 &&
            MemoriesOf(captain).Any(m => m.Kind == "Delivery"),
            $"Verified freight work did not credit the responsible captain: service={captain.Service?.Total}, xp={captain.Xp}.");
        var xp = captain.Xp;
        var service = captain.Service!.Freight;
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.Digest() == game.Digest() &&
            reopened.FindOfficer(captain.Id) is { Xp: var rxp } && rxp == xp &&
            reopened.FindOfficer(captain.Id)!.Service!.Freight == service,
            "Officer work history did not survive reload.");
        DeliverFreightOnce(reopened, reopened.Find(hauler.Id)!, 2);
        Check.That(game.Digest() != reopened.Digest(), "Second delivery produced no new officer progress.");
    }

    private static void IdleOfficerEarnsNothingAndReassignmentStopsCredit()
    {
        var idle = EconomyFixture(out var idleShip);
        var idleCaptain = Recruit(idle, "Idle Captain", OfficerRole.Captain, OfficerTrait.PrecisionCutter);
        Check.Give(idle, new AssignOfficer(idleCaptain.Id, Ship: idleShip.Id));
        Check.Tick(idle, 30 * Second);
        Check.That(idleCaptain.Xp == 0 && (idleCaptain.Service?.Total ?? 0) == 0,
            $"Safe idling earned officer progress: xp={idleCaptain.Xp}.");

        var game = EconomyFixture(out var hauler);
        var captain = Recruit(game, "Posted Captain", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: hauler.Id));
        DeliverFreightOnce(game, hauler, 1);
        var before = captain.Service!.Freight;
        Check.That(before > 0, "Delivery did not credit posted captain.");
        Check.Give(game, new AssignOfficer(captain.Id));
        DeliverFreightOnce(game, hauler, 2);
        Check.That(captain.Service.Freight == before && captain.AssignedShip is null,
            "Reassignment continued crediting an officer no longer responsible.");
    }

    private static void ShipLossReleasesCaptainAndRecordsMemory()
    {
        var game = EconomyFixture(out var hauler);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        var captain = Recruit(game, "Doomed Captain", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: hauler.Id));
        hauler.Sector = Catalog.Home;
        hauler.Next = Catalog.Home;
        hauler.TransitSeconds = 0;
        hauler.Position = game.Flagship.Position + new Vector2(170, 0);
        hauler.Velocity = default;
        var hostile = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Cinder, Hull = Hull.Escort, Name = "Raider",
            Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Escort),
            Position = hauler.Position + new Vector2(80, 0), Heading = 0, HitPoints = 100, Shield = 0, Crew = 1,
            Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(hostile);
        game.State.Shots.Add(new Projectile
        {
            Owner = hostile.Id, Banner = hostile.Banner, Position = hauler.Position - new Vector2(40, 0),
            Damage = 500, TicksLeft = 30, Velocity = new(6000, 0)
        });
        var loyalty = captain.Loyalty;
        for (var tick = 0; tick < 30 && hauler.Alive; tick++) game.Step();
        Check.That(!hauler.Alive && captain.AssignedShip is null && captain.Loyalty < loyalty &&
            MemoriesOf(captain).Any(m => m.Kind == "Ship lost"),
            $"Ship loss did not release the captain slot or record the loss: alive={hauler.Alive}, ship={captain.AssignedShip}, loyalty={captain.Loyalty}, hp={hauler.HitPoints}, shots={game.State.Shots.Count}, war={game.Between(Banner.Cinder, Banner.Freehold)}.");
    }

    private static void MentoringAndPaidRecovery()
    {
        var game = EconomyFixture(out _);
        var senior = Recruit(game, "Senior Mentor", OfficerRole.Captain, OfficerTrait.GunneryChief);
        senior.Level = 2; // Injected prerequisite: a promoted captain.
        var junior = Recruit(game, "Junior Chief", OfficerRole.StationChief, OfficerTrait.ChiefMetallurgist);
        Check.Give(game, new AssignOfficer(senior.Id, Ship: game.Flagship.Id));
        Check.Give(game, new AssignOfficer(junior.Id, Sector: Catalog.Home));
        Check.Tick(game, 10 * Second);
        Check.That(senior.Service!.Training > 0 && junior.Memories!.Any(m => m.Kind == "Mentored"),
            $"Mentoring did not credit the senior officer or record the junior's memory: training={senior.Service.Training}.");
        junior.Loyalty = 40;
        Check.Give(game, new RewardOfficer(junior.Id, 400));
        Check.That(junior.Loyalty >= 60 && junior.LastLoyaltyReason == "Bonus paid" &&
            junior.LastLoyaltyChangeTick == game.State.Tick,
            "Paid recovery did not record the loyalty change.");
    }

    private static void ConflictingAssignmentsDoNotCloneDuties()
    {
        var game = EconomyFixture(out var hauler);
        var first = Recruit(game, "First Captain", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        var second = Recruit(game, "Second Captain", OfficerRole.Captain, OfficerTrait.GunneryChief);
        Check.Give(game, new AssignOfficer(first.Id, Ship: hauler.Id));
        Check.Give(game, new AssignOfficer(second.Id, Ship: hauler.Id));
        Check.That(first.AssignedShip is null && second.AssignedShip == hauler.Id &&
            first.Memories!.Any(m => m.Kind == "Reassignment" && m.LoyaltyDelta < 0),
            "Conflicting captain assignments cloned the post or lost the displacement memory.");
        Check.That(game.PreviewCaptainTransfer(second, game.Flagship).Contains("departure", StringComparison.OrdinalIgnoreCase) &&
            game.PreviewCaptainTransfer(second, game.Flagship).Contains("Destination", StringComparison.OrdinalIgnoreCase),
            "Transfer preview did not describe both ends.");
    }

    private static void QualifyingTripsUnlockPremiumFreightAndKeepBasicRoute()
    {
        var game = EconomyFixture(out var hauler);
        game.State.Progress.VisitedMask |= 1 << Frontier.Value;
        game.Local.Port!.MarketStock = new(Cells: 80, Alloy: 20, Ore: 40, Ice: 40);
        var captain = Recruit(game, "Novice Freighter", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: hauler.Id));
        var ordinary = game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells);
        var premium = game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells, CaptainCertificate.Freight);
        Check.That(ordinary is not null && premium is not null && premium.Value.RequiredCertificate == CaptainCertificate.Freight &&
            premium.Value.Payout > ordinary.Value.Payout && premium.Value.Collateral <= ordinary.Value.Collateral,
            $"Premium freight quote did not improve terms or require a certificate: ordinary={ordinary}, premium={premium}.");
        var blocked = game.Execute(new SignFreight(hauler.Id, premium!.Value));
        Check.That(!blocked.Ok && blocked.Message.Contains("Freight-certified", StringComparison.Ordinal),
            $"Uncertified novice accepted a premium load: {blocked.Message}");
        for (var i = 1; i <= Campaign.CaptainCertificationDeliveries; i++)
            DeliverFreightOnce(game, hauler, i);
        Check.That(Campaign.CertifiedFor(captain, CaptainCertificate.Freight),
            $"Three verified freight trips did not certify the captain: {captain.QualifyingDeliveries}.");
        game.At(Frontier).Port!.Stock = new(Cells: 2);
        game.At(Frontier).Port!.SupplySeconds = 4;
        var basic = game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells);
        Check.That(basic is not null && basic.Value.RequiredCertificate is null &&
            game.FreightCarrierBlocker(hauler, basic.Value) is null,
            "Basic freight was no longer available after opting into certification.");
        var premiumNow = game.QuoteFreight(Banner.Freehold, Catalog.Home, Frontier, Material.Cells, CaptainCertificate.Freight);
        Check.That(premiumNow is not null, "Premium freight disappeared after the qualifying trips.");
        Check.Give(game, new SignFreight(hauler.Id, premiumNow!.Value));
        Check.That(hauler.Freight is { Terms.RequiredCertificate: CaptainCertificate.Freight },
            "Certified captain could not sign the premium load.");
    }

    private static void BoardingBuildsMilitaryCredential()
    {
        var game = EconomyFixture(out _);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        var captain = Recruit(game, "Boarding Captain", OfficerRole.Captain, OfficerTrait.GunneryChief);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: game.Flagship.Id));
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id);
        game.Flagship.Docked = false;
        game.Local.Rocks.Clear();
        game.Flagship.Crew = 5;
        game.Flagship.Position = new Vector2(0, 600);
        for (var round = 0; round < Campaign.CaptainCertificationDeliveries; round++)
        {
            game.Flagship.Docked = false;
            game.Flagship.Crew = 5;
            game.Flagship.Position = new Vector2(0, 600);
            game.Flagship.Velocity = default;
            game.Flagship.HitPoints = game.Flagship.MaximumHull;
            game.Flagship.Shield = game.Flagship.MaximumShield;
            var target = new Ship
            {
                Id = new(game.State.NextShip++), Name = $"Prize {round + 1}", Banner = Banner.Cinder, Hull = Hull.Rig,
                Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Rig),
                Position = game.Flagship.Position + new Vector2(100, 0), Heading = 0, HitPoints = 60,
                Shield = 0, Crew = 1, Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
            };
            target.Fault = Subsystem.Gun;
            target.FaultTicks = 400;
            game.State.Ships.Add(target);
            var board = game.Execute(new BoardShip(target.Id));
            Check.That(board.Ok,
                $"Boarding round {round + 1} refused: {board.Message}; crew={game.Flagship.Crew}, docked={game.Flagship.Docked}, " +
                $"dist={Vector2.Distance(game.Flagship.Position, target.Position):F0}, fault={target.FaultTicks}, " +
                $"hostile={game.Between(game.Flagship.Banner, target.Banner)}, boarding={game.State.Boarding}.");
            for (var tick = 0; tick < Campaign.BoardingTicks + 2; tick++)
            {
                // Keep the flagship in boarding range while the target drifts off station.
                game.Flagship.Position = target.Position - new Vector2(100, 0);
                game.Flagship.Velocity = default;
                game.Flagship.Docked = false;
                game.Flagship.Crew = 5;
                game.Step();
            }
            Check.That(target.Banner == Banner.Freehold,
                $"Boarding round {round + 1} did not capture the prize: boarding={game.State.Boarding}, " +
                $"dist={Vector2.Distance(game.Flagship.Position, target.Position):F0}, sector={game.Flagship.Sector}/{target.Sector}, " +
                $"fault={target.FaultTicks}, crew={game.Flagship.Crew}, docked={game.Flagship.Docked}, hp={game.Flagship.HitPoints}, " +
                $"targetHp={target.HitPoints}, targetVelocity={target.Velocity}.");
            game.State.Ships.RemoveAll(ship => ship.Id == target.Id);
        }
        Check.That(Campaign.CertifiedFor(captain, CaptainCertificate.Military),
            $"Boarding captures did not build a Military credential: {captain.QualifyingDeliveries}.");
    }

    private static void RepairBuildsEngineeringCredential()
    {
        var game = EconomyFixture(out var hauler);
        hauler.Sector = Catalog.Home;
        hauler.Next = Catalog.Home;
        hauler.TransitSeconds = 0;
        var captain = Recruit(game, "Yard Captain", OfficerRole.Captain, OfficerTrait.PrecisionCutter);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: hauler.Id));
        for (var round = 0; round < Campaign.CaptainCertificationDeliveries; round++)
        {
            hauler.HitPoints = hauler.MaximumHull * 0.5f;
            Check.Tick(game, 1);
            Check.Give(game, new Repair(hauler.Id));
        }
        Check.That(Campaign.CertifiedFor(captain, CaptainCertificate.Engineering),
            $"Completed repairs did not build an Engineering credential: {captain.QualifyingDeliveries}.");
    }

    private static void SurveyBuildsSurveyCredential()
    {
        var game = EconomyFixture(out _);
        var captain = Recruit(game, "Survey Captain", OfficerRole.Captain, OfficerTrait.PrecisionCutter);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: game.Flagship.Id));
        var exp = game.Exploration;
        for (var round = 0; round < Campaign.CaptainCertificationDeliveries; round++)
        {
            var anomaly = new SectorAnomaly
            {
                Id = ++exp.NextAnomalyId, Sector = Catalog.Home, Kind = AnomalyKind.SignalCache, StagesTotal = 1
            };
            exp.Anomalies.Add(anomaly);
            Check.Tick(game, 1);
            Check.Give(game, new ResolveAnomaly(anomaly.Id, AnomalyChoice.ExtractData));
        }
        Check.That(Campaign.CertifiedFor(captain, CaptainCertificate.Survey),
            $"Verified observations did not build a Survey credential: {captain.QualifyingDeliveries}.");
    }

    private static void SpecializedPostingRequiresCertifiedCaptain()
    {
        var game = EconomyFixture(out var hauler);
        game.State.Progress.Delivered = 18;
        hauler.Deliveries = 1;
        hauler.Sector = Catalog.Home;
        hauler.Next = Catalog.Home;
        hauler.TransitSeconds = 0;
        hauler.Cargo = default;
        var keeper = Recruit(game, "Packet Captain", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(game, new AssignOfficer(keeper.Id, Ship: hauler.Id));
        var baseOffer = game.QuotePosting(hauler.Id, PostingDuty.PacketCarrier);
        Check.That(baseOffer is not null, "Packet Carrier posting was not offered.");
        var specialized = game.QuoteSpecializedPosting(hauler.Id, PostingDuty.PacketCarrier, CaptainCertificate.Freight);
        Check.That(specialized is null, "Specialized posting should require the captain's actual certificate, not just the quote.");
        keeper.QualifyingDeliveries = new CaptainDeliveryRecord(0, Campaign.CaptainCertificationDeliveries, 0);
        specialized = game.QuoteSpecializedPosting(hauler.Id, PostingDuty.PacketCarrier, CaptainCertificate.Freight);
        Check.That(specialized is not null && specialized.Value.RequiredCertificate == CaptainCertificate.Freight,
            "Certified captain was not offered the specialized posting.");
        Check.Give(game, new TakePosting(hauler.Id, specialized!.Value));
        Check.That(hauler.Posting is { Offer.RequiredCertificate: CaptainCertificate.Freight } &&
            hauler.Posting.Until > game.State.Tick,
            "Specialized posting did not start with its required certificate and term.");
    }

    private static void IdleOrdersAndDisconnectedHubDoNotEarnCharters()
    {
        var game = EconomyFixture(out var hauler);
        game.State.Progress.Earned = 1UL << 8; // Hand off the line prerequisite
        Check.Give(game, new Assign(hauler.Id, new(Duty.Haul, Catalog.Home, Frontier, Material.Cells, StockTarget: 12)));
        hauler.Crew = 0;
        Check.Tick(game, 10 * Second);
        Check.That((game.State.Progress.Earned & (1UL << 9)) == 0,
            "An idle placed route earned Reliable freight without a filled delivery.");

        var hub = EconomyFixture(out _);
        hub.State.Progress.Earned = 1UL << 12; // First furnace prerequisite
        hub.At(Catalog.Home).Port!.Specialization = HubSpecialization.Industrial;
        hub.At(Catalog.Home).Port!.Facilities &= ~Facilities.Relay;
        hub.At(Catalog.Home).Port!.SupplySeconds = 0;
        Check.Tick(hub, 10 * Second);
        Check.That((hub.State.Progress.Earned & (1UL << 13)) == 0,
            "A disconnected idle hub specialization earned Warehouse network without influencing work.");

        var officer = EconomyFixture(out var idleShip);
        officer.State.Progress.Charters = 1;
        officer.State.Progress.Earned = 1UL << 4;
        var idleCaptain = Recruit(officer, "Idle Officer", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(officer, new AssignOfficer(idleCaptain.Id, Ship: idleShip.Id));
        Check.Tick(officer, 10 * Second);
        Check.That((officer.State.Progress.Earned & (1UL << 16)) == 0,
            "An assigned but idle officer earned Under your colors without a verified result.");
    }

    private static void RealFreightRefineryAndOfficerWorkEarnAlternatives()
    {
        var game = EconomyFixture(out var hauler);
        game.State.Progress.Earned = 1UL << 8;
        var captain = Recruit(game, "Working Captain", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: hauler.Id));
        DeliverFreightOnce(game, hauler, 1);
        Check.That((game.State.Progress.Earned & (1UL << 9)) != 0 &&
            game.CompanySummary(Branch.Transit).VerifiedServices > 0 &&
            game.CompanySummary(Branch.Transit).LastExample is { } example && example.Contains("FreightDelivered", StringComparison.Ordinal),
            "Verified freight delivery did not earn Reliable freight or record the company's Transit example.");
        Check.That(game.CompanySummary(Branch.Transit).VerifiedServices == 1 &&
            game.CompanySummary(Branch.Prospect).VerifiedServices == 0 &&
            game.CompanySummary(Branch.Security).VerifiedServices == 0,
            "Verified freight delivery credited the wrong company branch or leaked into an unrelated one.");

        var hub = EconomyFixture(out _);
        hub.State.Progress.Earned = 1UL << 12;
        hub.Local.Port!.Specialization = HubSpecialization.Industrial;
        Check.Tick(hub, 60 * Second);
        Check.That(hub.At(Catalog.Home).Port!.HubEvidence > 0 &&
            (hub.State.Progress.Earned & (1UL << 13)) != 0 &&
            hub.CompanySummary(Branch.Industry).VerifiedServices > 0,
            "A supplied industrial hub did not influence a real batch or record its evidence.");

        var officer = EconomyFixture(out var workingShip);
        officer.State.Progress.Charters = 1;
        officer.State.Progress.Earned = 1UL << 4;
        var working = Recruit(officer, "Result Officer", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(officer, new AssignOfficer(working.Id, Ship: workingShip.Id));
        DeliverFreightOnce(officer, workingShip, 1);
        Check.Tick(officer, 1);
        Check.That((officer.State.Progress.Earned & (1UL << 16)) != 0,
            "An assigned officer with a verified result did not earn Under your colors.");
    }

    private static void CoreDepotRetainsAlternatePath()
    {
        var game = EconomyFixture(out _);
        var home = game.Local.Port!;
        home.Facilities |= Facilities.Depot;
        Check.Give(game, new DesignateCoreDepot(Catalog.Home, true));
        game.State.Progress.Earned = 1UL << 12;
        Check.Tick(game, Second);
        Check.That((game.State.Progress.Earned & (1UL << 13)) != 0,
            "The Core Depot alternate path no longer earns Warehouse network.");
    }

    private static void SettledLegacySaveKeepsAwards()
    {
        var game = EconomyFixture(out var hauler);
        var captain = Recruit(game, "Legacy Captain", OfficerRole.Captain, OfficerTrait.ConvoyRunner);
        Check.Give(game, new AssignOfficer(captain.Id, Ship: hauler.Id));
        DeliverFreightOnce(game, hauler, 1);
        game.State.Progress.Earned |= 1UL << 9;
        Check.Give(game, new ChooseCharterReward(9, CharterRewardKind.Blueprint));
        Check.That(game.CharterRewardSettled(9), "Charter 9 did not settle for its blueprint grant.");
        var json = System.Text.Json.Nodes.JsonNode.Parse(game.Serialize())!.AsObject();
        json["Version"] = 11;
        var migrated = Campaign.Deserialize(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(json));
        Check.That(migrated.CharterRewardSettled(9) && migrated.CompanySummary(Branch.Transit).VerifiedServices > 0 &&
            migrated.FindOfficer(captain.Id) is { Service.Freight: > 0 },
            "Migrating a v11 save lost a settled award, company record or officer history.");
    }

    private static IReadOnlyList<OfficerMemory> MemoriesOf(Officer officer) =>
        officer.Memories is { } list ? list : Array.Empty<OfficerMemory>();
}

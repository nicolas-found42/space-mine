using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class DiplomacyScenarios
{
    public static void Run()
    {
        FoundingReservation();
        FoundingCancellation();
        Embassy();
        RivalEscalation();
        BondedPassageAndWarAim();
        Raids();
        WarrantsAndBreach();
        RelayDetour();
    }

    internal static (Campaign Game, Sector Yard, Ship Founder) FoundingFixture(int availableCredits)
    {
        var game = Campaign.Legacy();
        var yard = game.State.Sectors.Single(sector => sector.Port is { Owner: Banner.Meridian } port && port.Has(Facility.Shipyard));
        var founder = game.State.Ships.Where(ship => ship.Banner == Banner.Meridian && ship.Hull is Hull.Hauler or Hull.Miner)
            .OrderByDescending(ship => ship.Capacity).First();
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id && ship.Id != founder.Id);
        founder.Sector = yard.Id;
        founder.Next = yard.Id;
        founder.Cargo = default;
        founder.Fuel = 12;
        founder.Order = new(Duty.Standby, yard.Id, yard.Id);
        yard.Port!.Stock = new(Alloy: 45, Cells: 45);
        game.Of(Banner.Meridian).Credits = Catalog.Station(Facility.Relay).Price + 120 + availableCredits;
        game.State.Tick = 40 * Campaign.TicksPerSecond - 1;
        return (game, yard, founder);
    }

    private static void FoundingReservation()
    {
        var (underfunded, _, idle) = FoundingFixture(-1);
        Check.Tick(underfunded, 1);
        Check.That(underfunded.AssessFounding(Banner.Meridian) is { Project: null, Blocker: not null } && idle.Order.Duty != Duty.Found,
            "A founding project spent the rival's upkeep reserve.");

        var (game, yard, founder) = FoundingFixture(0);
        var money = Check.Money(game);
        Check.Tick(game, 1);
        var readiness = game.AssessFounding(Banner.Meridian);
        var reserved = readiness.Project ?? throw new InvalidOperationException($"Exact affordability failed to reserve a project: {readiness.Blocker}.");
        Check.That(reserved is { Phase: FoundingPhase.Reserved } &&
            reserved.HeldCredits == Catalog.Station(Facility.Relay).Price && founder.Cargo == reserved.Kit &&
            game.At(reserved.Site).Port is null && Check.Money(game) == money,
            "The reservation must hold credits and physical materials without building or changing total money.");

        var saved = Campaign.Deserialize(game.Serialize());
        var completed = false;
        for (var i = 0; i < 80; i++)
        {
            Check.Tick(game, Campaign.TicksPerSecond);
            Check.Tick(saved, Campaign.TicksPerSecond);
            if (reserved.Phase == FoundingPhase.Commissioning)
            {
                completed = true;
                Check.That(game.At(reserved.Site).Controller != Banner.Meridian && reserved.HeldCredits == 0 &&
                    reserved.SpentCredits == Catalog.Station(Facility.Relay).Price &&
                    reserved.SpentMaterials == Catalog.Station(Facility.Relay).Cost,
                    "Installation completed without a distinct spend and pre-claim phase.");
            }
            if (reserved.Phase == FoundingPhase.Claimed) break;
        }
        Check.That(completed && reserved.Phase == FoundingPhase.Claimed &&
            game.At(reserved.Site).Controller == Banner.Meridian && game.Digest() == saved.Digest(),
            $"The rival claim at {reserved.Site} did not complete through the supplied hold with replay parity.");
        Check.That(yard.Port is not null && Check.Money(game) == money, "Founding created or lost money.");
    }

    private static void FoundingCancellation()
    {
        var (game, _, founder) = FoundingFixture(0);
        Check.Tick(game, 1);
        var project = game.AssessFounding(Banner.Meridian).Project ?? throw new InvalidOperationException("No reserved project.");
        var money = Check.Money(game);
        var rivalBefore = game.Of(Banner.Meridian).Credits;
        var deliveredBefore = founder.TonsDelivered;
        game.At(project.Site).Port = new Port { Owner = Banner.Freehold };
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(project is { Phase: FoundingPhase.Cancelled, HeldCredits: 0, SpentCredits: 0 } &&
            game.Of(Banner.Meridian).Credits == rivalBefore + Catalog.Station(Facility.Relay).Price &&
            game.At(project.Site).Port?.Owner == Banner.Freehold && founder.Order.Duty != Duty.Found && Check.Money(game) == money,
            $"Occupied site cancellation diverged: phase {project.Phase}, held {project.HeldCredits}, spent {project.SpentCredits}, " +
            $"rival credits {rivalBefore} → {game.Of(Banner.Meridian).Credits}, ship duty {founder.Order.Duty}, " +
            $"owner {game.At(project.Site).Port?.Owner}, money {money} → {Check.Money(game)}.");
        game.State.Config = new CampaignConfig
        {
            Seed = game.State.Seed,
            DeadspaceSectors = game.State.Sectors.Where(sector => sector.Port is null).Select(sector => sector.Id.Value).ToList()
        };
        Check.Tick(game, 25 * Campaign.TicksPerSecond);
        Check.That(founder.TonsDelivered - deliveredBefore >= project.Kit.Total && founder.Cargo.Alloy == 0 &&
            founder.Cargo.Cells == 0 && Check.Money(game) == money,
            "A surviving founder did not return the physical kit to its yard after cancellation.");

    }

    private static void Embassy()
    {
        var game = Campaign.Legacy();
        game.Of(Banner.Freehold).Credits = 6000;
        const Banner rival = Banner.Meridian;
        var sector = game.State.Sectors.First(site => site.Port?.Owner == rival);
        Check.That(game.RivalIntelligence(rival).ActiveHulls is null, "The embassy exposed unsurveyed fleet intelligence.");
        Check.Give(game, new LaunchScanProbe(sector.Id));
        Check.Give(game, new LaunchScanProbe(sector.Id));
        Check.That(game.RivalIntelligence(rival) is { Intel: 50, ActiveHulls: > 0, Treasury: null },
            "Two probes should unlock fleet counts while treasury remains unverified.");
        Check.Give(game, new SetRelation(rival, Relation.War));
        Check.Tick(game, 5 * Campaign.TicksPerSecond);
        Check.That(game.RivalIntelligence(rival).Exhaustion > 0, "War did not accumulate exhaustion.");
        game.Strategic.WarExhaustion[(int)rival] = 100;
        Check.Give(game, new EnforceStatusQuo(rival));
        Check.That(game.QuotePosture(rival, Relation.War).Blocker is not null, "Status quo failed to lock the truce.");

        game.Strategic.CommercialInfluence[sector.Id.Value] = 100;
        var oldIntegrity = sector.Port!.Integrity;
        Check.Give(game, new TriggerCommercialFlip(sector.Id));
        Check.That(sector.Port is { Owner: Banner.Freehold } && sector.Port.Integrity == oldIntegrity &&
            sector.Controller is null && sector.Port.FrameOrigin == rival,
            "Commercial acquisition should preserve the hull and leave relay control to the shared hold.");
    }

    private static void RivalEscalation()
    {
        var game = Campaign.Legacy();
        game.State.Config = new CampaignConfig { Seed = 41702, RivalAggression = 2f };
        var yard = game.State.Sectors.First(sector => sector.Port?.Owner == Banner.Cinder);
        Ship AddEscort(Banner banner)
        {
            var ship = new Ship
            {
                Id = new(game.State.NextShip++), Banner = banner, Hull = Hull.Escort, Name = "Border fixture",
                Sector = yard.Id, Next = yard.Id, Fit = Catalog.Standard, Fuel = 12,
                Crew = Catalog.Ship(Hull.Escort).Crew, Order = Order.StandbyAt(yard.Id)
            };
            ship.HitPoints = ship.MaximumHull;
            ship.Shield = ship.MaximumShield;
            game.State.Ships.Add(ship);
            return ship;
        }
        AddEscort(Banner.Cinder);
        var intruder = AddEscort(Banner.Freehold);
        AddEscort(Banner.Freehold);
        AddEscort(Banner.Freehold);
        game.State.Tick = 188 * Campaign.TicksPerSecond - 1;
        Check.Tick(game, 1);
        Check.That(game.RivalIntelligence(Banner.Cinder).WarWarningSeconds is > 0 &&
            game.Between(Banner.Freehold, Banner.Cinder) == Relation.Neutral,
            "The rival skipped its warning or ignored sustained armed intrusion.");
        var backup = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 36 * Campaign.TicksPerSecond);
        Check.Tick(backup, 36 * Campaign.TicksPerSecond);
        Check.That(game.Between(Banner.Freehold, Banner.Cinder) == Relation.Neutral && game.Digest() == backup.Digest(),
            "The rival declared war before the deadline or the warning diverged after a reload.");
        Check.Tick(game, 12 * Campaign.TicksPerSecond);
        Check.That(game.Between(Banner.Freehold, Banner.Cinder) == Relation.War && intruder.Alive,
            "The rival did not enforce its ultimatum when the Freehold ships remained.");
    }

    private static void BondedPassageAndWarAim()
    {
        var game = Campaign.Legacy();
        game.Of(Banner.Freehold).Credits = 300;
        var neutral = game.State.Sectors.First(site => site.Port is { Owner: Banner.Vesper } && site.Id != Catalog.Home);
        var source = Catalog.Neighbors(neutral.Id)[0];
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Hauler, Name = "Bond fixture",
            Sector = source, Next = neutral.Id, TransitSeconds = 2, Fit = Catalog.Standard, Fuel = 12,
            Crew = Catalog.Ship(Hull.Hauler).Crew, Cargo = new Load(Alloy: 20),
            Order = new(Duty.Haul, source, neutral.Id, Material.Relics), Voyage = Voyage.InLane
        };
        ship.HitPoints = ship.MaximumHull;
        ship.Shield = ship.MaximumShield;
        game.State.Ships.Add(ship);
        var total = Check.Money(game);
        var marketFunds = neutral.Port!.Funds + neutral.CivilianSpend;
        Check.Give(game, new CharterBondedPassage(ship.Id, neutral.Id));
        Check.That(game.Credits == 300 - Campaign.PassageBondCredits && Check.Money(game) == total,
            "The neutral port did not hold the quoted bond.");
        Check.That(!game.Execute(new CharterBondedPassage(ship.Id, neutral.Id)).Ok,
            "A second bond was accepted against the already pledged cargo.");
        var restored = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 2 * Campaign.TicksPerSecond);
        Check.Tick(restored, 2 * Campaign.TicksPerSecond);
        Check.That(game.GetPassageBond(ship.Id) is null && game.Credits == 300 - Campaign.PassageServiceFee &&
            neutral.Port.Funds + neutral.CivilianSpend == marketFunds + Campaign.PassageServiceFee &&
            game.Digest() == restored.Digest() && Check.Money(game) == total,
            $"Bonded arrival mismatch: sector {ship.Sector}, expected {neutral.Id}, bond {game.GetPassageBond(ship.Id)}, " +
            $"credits {game.Credits}, port balance {marketFunds} → {neutral.Port.Funds + neutral.CivilianSpend}, economy {total} → {Check.Money(game)}, " +
            $"reload parity {game.Digest() == restored.Digest()}.");

        var relay = game.State.Sectors.First(site => site.Port is { Owner: Banner.Vesper } port && port.Has(Facility.Relay));
        relay.Controller = null;
        relay.ControlSeconds = 0;
        relay.Port!.SupplySeconds = 0;
        relay.Port.Stock = default;
        game.State.Ships.RemoveAll(candidate => candidate.Banner == Banner.Vesper);
        Check.Give(game, new SetRelation(Banner.Vesper, Relation.War));
        var objective = new SetBorderAim(Banner.Vesper, relay.Id, BorderAimKind.RelayOffline);
        Check.Give(game, objective);
        Check.That(!game.Execute(new SettleBorderAim(Banner.Vesper)).Ok, "An unfulfilled war aim already settled.");
        var beforeWithdrawal = game.StandingWith(Banner.Vesper);
        var timed = Campaign.Deserialize(game.Serialize());
        var timedAim = timed.GetBorderAim(Banner.Vesper)!;
        Check.That(timedAim == game.GetBorderAim(Banner.Vesper), "The objective changed across save.");
        // The last second alone cannot satisfy a 20-second shutdown.
        timed.State.Tick = timedAim.StartedAt + (BorderAim.WindowSeconds - 1) * Campaign.TicksPerSecond;
        Check.Tick(timed, Campaign.TicksPerSecond);
        Check.That(timed.GetBorderAim(Banner.Vesper) == null &&
            timed.StandingWith(Banner.Vesper) == beforeWithdrawal - BorderAim.FailurePenalty &&
            timed.Between(Banner.Freehold, Banner.Vesper) == Relation.War, "Expired aim did not cost standing and keep the war open.");
        Check.Give(game, new WithdrawBorderAim(Banner.Vesper));
        Check.That(game.StandingWith(Banner.Vesper) == beforeWithdrawal - BorderAim.WithdrawalPenalty,
            "Withdrawal cost differed from the diplomacy panel.");
        Check.That(game.GetBorderAim(Banner.Vesper) is null && game.Between(Banner.Freehold, Banner.Vesper) == Relation.War,
            "Withdrawing the objective incorrectly settled the war.");
        Check.Give(game, objective);
        Check.Tick(game, 20 * Campaign.TicksPerSecond);
        Check.That(game.GetBorderAim(Banner.Vesper) is { Complete: true },
            $"The disabled relay did not satisfy the war aim: progress {game.GetBorderAim(Banner.Vesper)?.Progress}, " +
            $"integrity {relay.Port.Integrity}, supplied {relay.Port.SupplySeconds}, depot cells {relay.Port.Stock.Cells}.");
        Check.Give(game, new SettleBorderAim(Banner.Vesper));
        Check.That(game.Between(Banner.Freehold, Banner.Vesper) == Relation.Neutral &&
            game.QuotePosture(Banner.Vesper, Relation.War).Blocker is not null,
            "A fulfilled war objective failed to enforce the truce.");
    }

    private static void WarrantsAndBreach()
    {
        var game = Campaign.Legacy();
        game.Of(Banner.Freehold).Credits = 600;
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id);
        var target = game.State.Sectors.First(sector => sector.Port is { Owner: Banner.Meridian } port && port.Has(Facility.Shipyard));
        var other = game.State.Sectors.First(sector => sector.Id != target.Id && sector.Port?.Owner == Banner.Meridian);
        var port = target.Port!;
        var originalController = target.Controller;
        var originalOwner = port.Owner;
        var price = Campaign.ClaimWarrantCost;
        var portBefore = port.Funds;
        var money = Check.Money(game);
        var terms = game.QuoteClaimWarrant(target.Id);
        Check.That(terms.Blocker is null && terms.Fee == price && terms.PreparationSeconds > 0 &&
            terms.WindowSeconds > 0 && terms.SiegeBonusPercent > 0, "The warrant did not advertise the full filing terms.");
        Check.Give(game, new FileClaimWarrant(target.Id));
        Check.That(game.Credits == 600 - price && port.Funds == portBefore + price && Check.Money(game) == money &&
            target.Controller == originalController && port.Owner == originalOwner && game.Between(Banner.Freehold, originalOwner) == Relation.Trade,
            "Filing did not settle its cost or incorrectly changed ownership or diplomatic posture.");
        Check.That(!game.Execute(new FileClaimWarrant(target.Id)).Ok && game.Credits == 600 - price,
            "Filing a duplicate charged the fee twice.");
        var settled = Campaign.Deserialize(game.Serialize());
        Check.That(settled.GetClaimWarrant(target.Id) == game.GetClaimWarrant(target.Id), "Filed notice changed across a reload.");

        Check.Give(game, new SetRelation(originalOwner, Relation.War));
        port.Stock = default;
        port.Facilities &= ~(Facilities.Battery | Facilities.Refinery);
        var attacker = AddShip(game, Hull.Capital, new(Duty.Assault, target.Id, target.Id), "Siege fixture");
        var convoy = AddShip(game, Hull.Hauler, new(Duty.Haul, other.Id, other.Id, Material.Alloy), "Convoy fixture");
        convoy.Cargo = new(Alloy: 5);
        AddShip(game, Hull.Escort, new(Duty.Patrol, target.Id, target.Id), "Screen fixture");
        var baseline = Campaign.Deserialize(game.Serialize());
        Check.Give(baseline, new WithdrawClaimWarrant(target.Id));
        Check.That(baseline.GetClaimWarrant(target.Id) is null && baseline.Credits == game.Credits &&
            baseline.Between(Banner.Freehold, originalOwner) == Relation.War, "Withdrawal did not clear only the warrant.");

        Check.Tick(game, 3 * Campaign.TicksPerSecond);
        Check.Tick(baseline, 3 * Campaign.TicksPerSecond);
        Check.That(port.Integrity == baseline.At(target.Id).Port!.Integrity && game.GetClaimBreach(target.Id) is
            { ConvoyName: "Convoy fixture", ScreenName: "Screen fixture" },
            "The warrant affected combat before notice elapsed or the convoy interruption lacked a screen report.");
        Check.That(game.State.Log.Count(entry => entry.Text.StartsWith("Convoy fixture: Trade route blocked", StringComparison.Ordinal)) == 1,
            "The same trade breach was reported more than once.");

        var continued = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.Tick(continued, Campaign.TicksPerSecond);
        Check.That(game.Digest() == continued.Digest(), "A reload duplicated the active trade-interruption event.");
        port.Integrity = baseline.At(target.Id).Port!.Integrity = 175;
        var due = game.GetClaimWarrant(target.Id)!.ReadyAt;
        game.State.Tick = baseline.State.Tick = due - 1;
        attacker.Assault = new(target.Id, originalOwner, due);
        baseline.Find(attacker.Id)!.Assault = attacker.Assault;
        Check.Tick(game, 1);
        Check.Tick(baseline, 1);
        Check.That(port.Integrity < baseline.At(target.Id).Port!.Integrity && port.Owner == originalOwner,
            "An active warrant did not improve the same supported strike, or bypassed physical capture.");

        port.Integrity = 1;
        Check.Tick(game, 3 * Campaign.TicksPerSecond);
        Check.That(port.Owner == Banner.Freehold && target.Controller is null && port.SupplySeconds == 0 &&
            game.GetClaimWarrant(target.Id) is null, "Physical capture must close the warrant and leave the relay hold outstanding.");
        port.Stock = new(Cells: 8);
        Check.Tick(game, 50 * Campaign.TicksPerSecond);
        Check.That(target.Controller == Banner.Freehold && game.Supplied(target.Id), "A captured warrant port did not follow ordinary relay claim rules.");

        Ship AddShip(Campaign campaign, Hull hull, Order order, string name)
        {
            var ship = new Ship
            {
                Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = hull, Name = name,
                Sector = target.Id, Next = target.Id, Fuel = 12, Fit = Catalog.Standard, Crew = Catalog.Ship(hull).Crew,
                Order = order
            };
            ship.HitPoints = ship.MaximumHull;
            ship.Shield = ship.MaximumShield;
            campaign.State.Ships.Add(ship);
            return ship;
        }
    }

    private static void RelayDetour()
    {
        var game = Campaign.Legacy();
        var home = Catalog.Home;
        var relay = Catalog.Neighbors(home).ToArray().First(hop =>
            Catalog.Neighbors(hop).ToArray().Any(site => site != home && !Campaign.Connected(home, site)));
        var market = Catalog.Neighbors(relay).ToArray().First(site => site != home && !Campaign.Connected(home, site));
        var target = game.At(market);
        target.Port = new()
        {
            Owner = Banner.Vesper, Facilities = Facilities.Exchange, Funds = 5000, MarketStock = new(Ore: 4)
        };
        target.Controller = Banner.Vesper;
        game.At(home).Port!.SupplySeconds = 18;
        game.At(relay).Port = null;

        var receiver = new RelayTelemetry();
        var digest = game.Digest();
        receiver.Refresh(game);
        Check.That(receiver.Read(home).Source == RelayObservation.Local && receiver.Read(market).Source == RelayObservation.None &&
            receiver.Market(market, Material.Ore).Quote == default && game.Digest() == digest,
            "The distant exchange leaked an unobserved quote or refresh mutated the campaign.");

        game.At(relay).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, SupplySeconds = 18 };
        receiver.Refresh(game);
        var fresh = receiver.Market(market, Material.Ore);
        var flight = game.PlotFlight(market);
        Check.That(fresh is { Reading.Source: RelayObservation.Relay, Open: true, Stock: 4 } &&
            fresh.Quote == game.Market(market, Material.Ore) && flight is not null,
            "A connected powered relay did not provide the live adjacent exchange quote.");

        var carrier = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Hauler, Name = "Relay quote fixture",
            Sector = relay, Next = relay, Fit = Catalog.Standard, Fuel = 12, Crew = Catalog.Ship(Hull.Hauler).Crew,
            Cargo = new(Ore: 5), Order = new(Duty.Haul, relay, home, Material.Ore)
        };
        carrier.HitPoints = carrier.MaximumHull;
        carrier.Shield = carrier.MaximumShield;
        game.State.Ships.Add(carrier);
        Check.That(game.FindAlternateBuyer(carrier.Id, carrier.Order, site => site == market && receiver.IsLive(site)) is { } offer &&
            offer.Units > 0 && offer.Net > 0, "A live supported buyer could not be recommended for the loaded convoy.");

        game.At(relay).Port!.SupplySeconds = 0;
        target.Port.MarketStock = new(Ore: 90);
        game.State.Tick += Campaign.TicksPerSecond;
        receiver.Refresh(game);
        var stale = receiver.Market(market, Material.Ore);
        Check.That(stale is { Reading.Source: RelayObservation.LastKnown, Stock: 4 } &&
            stale.Reading.ObservedAt == fresh.Reading.ObservedAt && stale.Quote == fresh.Quote &&
            stale.Quote != game.Market(market, Material.Ore) && game.PlotFlight(market) == flight &&
            game.FindAlternateBuyer(carrier.Id, carrier.Order, site => site == market && receiver.IsLive(site)) is null,
            "A disconnected exchange leaked its changed quote, remained a live recommendation, or blocked flight.");

        target.HostileSeconds = 10;
        receiver.Refresh(game);
        Check.That(!receiver.Read(market).Contested, "Hidden conflict leaked into the last-known lane report.");
        var reopened = Campaign.Deserialize(game.Serialize());
        receiver.Refresh(reopened);
        Check.That(receiver.Read(market).Source == RelayObservation.None, "A fresh console reused another campaign's snapshots.");
        game.At(relay).Port!.SupplySeconds = 18;
        receiver.Refresh(game);
        Check.That(receiver.Read(market) is { Source: RelayObservation.Relay, Contested: true } &&
            receiver.Market(market, Material.Ore).Stock == 90, "Restoring relay coverage failed to refresh the lane and quote.");
    }

    private static void Raids()
    {
        var game = Campaign.Legacy();
        var site = game.State.Sectors.First(sector => sector.Port is null &&
            game.GetSecurityTier(sector.Id) != SecurityTier.CharteredCore);
        var victim = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Hauler, Name = "Raid fixture",
            Sector = site.Id, Next = site.Id, Fit = Catalog.Standard, Fuel = 0, Crew = Catalog.Ship(Hull.Hauler).Crew,
            Cargo = new Load(Alloy: 22), Order = new(Duty.Haul, site.Id, site.Id, Material.Alloy)
        };
        victim.HitPoints = victim.MaximumHull;
        victim.Shield = victim.MaximumShield;
        game.State.Ships.Add(victim);
        game.Strategic.RaiderHeat[site.Id.Value] = 75;
        var initialShield = victim.Shield;
        Check.Tick(game, 2 * Campaign.TicksPerSecond);
        Check.That(game.AssessLaneRaid(site.Id) is { WarningSeconds: > 0 } && victim.Shield == initialShield,
            "Raiders should publish a warning before damaging a valuable freighter.");
        Check.Tick(game, 8 * Campaign.TicksPerSecond);
        Check.That(game.AssessLaneRaid(site.Id).WarningSeconds is null && victim.Shield < initialShield,
            "A warned, unescorted freighter did not receive the committed strike.");
    }
}

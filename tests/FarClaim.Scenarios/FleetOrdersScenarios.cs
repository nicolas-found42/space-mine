using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class FleetOrdersScenarios
{
    private static Ship Hostile(Campaign game, string name, Vector2 position, Banner banner = Banner.Meridian)
    {
        var home = game.Flagship.Sector;
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Name = name, Banner = banner,
            Sector = home, Next = home, Hull = Hull.Escort, Fit = Catalog.DefaultFit(Hull.Escort),
            Position = position, Crew = 3, Order = new(Duty.Patrol, home, home)
        };
        ship.HitPoints = ship.MaximumHull;
        ship.Shield = ship.MaximumShield;
        game.State.Ships.Add(ship);
        return ship;
    }

    private static (Campaign Game, Ship[] Wing) WingFixture()
    {
        var game = Campaign.Legacy();
        game.Local.Rocks.Clear();
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 6500;
        game.Local.Port!.Stock = new(Alloy: 54, Cells: 50);
        var pilot = game.Flagship;
        var wing = new Ship[2];
        for (var i = 0; i < wing.Length; i++)
        {
            Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
            var member = wing[i] = game.State.Ships[^1];
            Check.Give(game, new Recruit(member.Id, member.RequiredCrew));
            Check.Give(game, new Assign(member.Id, new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: pilot.Id)));
            member.Position = new(700, i == 0 ? 80 : -80);
        }
        Check.Give(game, new Dock());
        pilot.Position = new(750, 0);
        pilot.Heading = 0;
        pilot.Velocity = default;
        return (game, wing);
    }

    private static float Nearest(Ship[] wing, Ship target) =>
        wing.Min(member => Vector2.Distance(member.Position, target.Position));

    public static void WingQuickOrders()
    {
        var empty = Campaign.Legacy();
        Check.That(!empty.Execute(new OrderWing(WingOrder.Regroup)).Ok, "A wing order was accepted without a wing.");

        var (game, wing) = WingFixture();
        var pilot = game.Flagship;
        Check.That(game.ActiveWingOrder == WingOrder.Cover, "A new wing did not start on Cover.");
        Check.That(!game.Execute(new OrderWing(WingOrder.Attack)).Ok, "Attack accepted with no hostile in the sector.");
        Check.Give(game, new SetRelation(Banner.Meridian, Relation.War));
        var near = Hostile(game, "Near raider", new(1150, 60));
        var far = Hostile(game, "Far raider", new(-700, 1150));
        Check.That(!game.Execute(new OrderWing(WingOrder.Attack, pilot.Id)).Ok, "The wing accepted its own flagship as a target.");

        // Attack with no named target picks the contact ahead of the nose.
        Check.Give(game, new OrderWing(WingOrder.Attack));
        Check.That(game.WingAttackTarget?.Id == near.Id, "Attack did not pick the hostile ahead of the flagship.");

        // A named target overrides the escorts' own choice of the nearer raider.
        var control = Campaign.Deserialize(game.Serialize());
        Check.Give(control, new OrderWing(WingOrder.Cover));
        Check.Give(game, new OrderWing(WingOrder.Attack, far.Id));
        var resumed = Campaign.Deserialize(game.Serialize());
        Check.That(resumed.WingAttackTarget?.Id == far.Id, "The wing order was lost on save.");
        var startFar = Nearest(wing, far);
        Check.Tick(game, 240);
        Check.Tick(control, 240);
        Check.Tick(resumed, 240);
        Check.That(game.Digest() == resumed.Digest(), "A resumed attack order diverged from uninterrupted play.");
        var controlWing = wing.Select(member => control.Find(member.Id)!).ToArray();
        Check.That(Nearest(wing, far) < startFar - 300 && Nearest(controlWing, control.Find(far.Id)!) > Nearest(wing, far) + 200,
            $"Attack did not send the wing at the named raider ({Nearest(wing, far):0} vs cover {Nearest(controlWing, control.Find(far.Id)!):0}).");
        Check.That(game.ActiveWingOrder == WingOrder.Attack && pilot.Alive, "The attack order dropped while its target lived.");

        // When the target leaves, the wing reverts to Cover.
        far.Sector = far.Next = Catalog.Neighbors(Catalog.Home)[0];
        Check.Tick(game, Campaign.TicksPerSecond + 1);
        Check.That(game.ActiveWingOrder == WingOrder.Cover && game.State.WingCommand is null,
            "The wing kept attacking a target that left the sector.");

        // Regroup breaks off and closes on the flagship, then reverts to Cover.
        near.Position = new(-1300, 200);
        near.Velocity = default;
        foreach (var member in wing)
        {
            member.Position = near.Position + new Vector2(260, member == wing[0] ? 60 : -60);
            member.Velocity = default;
        }
        pilot.Position = new(900, 0);
        pilot.Velocity = default;
        Check.Give(game, new OrderWing(WingOrder.Regroup));
        var regrouped = false;
        for (var i = 0; i < 20 * Campaign.TicksPerSecond && !regrouped; i += 30)
        {
            Check.Tick(game, 30);
            regrouped = game.ActiveWingOrder == WingOrder.Cover;
        }
        Check.That(regrouped && wing.All(member => Vector2.Distance(member.Position, pilot.Position) < 430),
            "Regroup did not bring the wing back to the flagship.");

        // Hold keeps station at the ordered point and does not chase.
        near.Position = new(-1500, -900);
        near.Velocity = default;
        Check.Give(game, new OrderWing(WingOrder.Hold));
        var anchor = game.State.WingCommand!.Anchor;
        pilot.Position = new(-200, 900);
        Check.Tick(game, 6 * Campaign.TicksPerSecond);
        Check.That(game.ActiveWingOrder == WingOrder.Hold &&
            wing.All(member => Vector2.Distance(member.Position, anchor) < 260),
            $"Hold drifted from its anchor ({string.Join(", ", wing.Select(member => Vector2.Distance(member.Position, anchor).ToString("0")))}).");
        Check.Give(game, new OrderWing(WingOrder.Cover));
        Check.That(game.State.WingCommand is null, "Cover did not clear the quick order.");

        // Tampered saves are rejected.
        game.State.WingCommand = new(WingOrder.Attack, Catalog.Home);
        var rejected = false;
        try { Campaign.Deserialize(game.Serialize()); }
        catch (InvalidDataException) { rejected = true; }
        Check.That(rejected, "An attack order without a target loaded.");
        game.State.WingCommand = null;

        // Losing every escort clears the order.
        Check.Give(game, new OrderWing(WingOrder.Hold));
        foreach (var member in wing) member.HitPoints = 0;
        Check.Tick(game, Campaign.TicksPerSecond + 1);
        Check.That(game.State.WingCommand is null, "A wing order outlived the wing.");
        Check.World(game);
    }

    private static (Campaign Game, Ship[] Hunters) HunterFixture(int count)
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        game.State.NextRaiderSpawnTick = 100_000;
        game.Of(Banner.Freehold).Credits = 9000;
        game.Local.Port!.Stock = new(Alloy: 80, Cells: 60);
        var hunters = new Ship[count];
        for (var i = 0; i < count; i++)
        {
            Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
            var ship = hunters[i] = game.State.Ships[^1];
            Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
            Check.Give(game, new Assign(ship.Id, new(Duty.Patrol, Catalog.Home, Catalog.Home)));
        }
        return (game, hunters);
    }

    private static SectorId SectorAtHops(Campaign game, int hops, SectorId? except = null)
    {
        for (var i = 0; i < Catalog.SectorCount; i++)
        {
            var id = new SectorId(i);
            if (id != except && game.At(id).Port is null && game.GetSecurityTier(id) != SecurityTier.CharteredCore &&
                game.FindLane(Catalog.Home, id, Banner.Freehold, true, out _, out var distance) && distance == hops)
                return id;
        }
        throw new InvalidOperationException($"No portless sector {hops} hops from home.");
    }

    private static RaiderFleet Flotilla(Campaign game, SectorId at, int hull)
    {
        var fleet = new RaiderFleet
        {
            Id = ++game.State.NextRaiderFleetId, Sector = at, Next = at, Hull = hull, MaximumHull = 60,
            Target = at, NextMoveTick = 100_000, SpawnedTick = game.State.Tick / Campaign.TicksPerSecond
        };
        (game.State.RaiderFleets ??= []).Add(fleet);
        return fleet;
    }

    public static void HuntNamedRaiderFlotilla()
    {
        var (game, hunters) = HunterFixture(1);
        var hunter = hunters[0];
        var lair = SectorAtHops(game, 2);
        var fleet = Flotilla(game, lair, 14);
        var standing = hunter.Order;

        Check.That(!game.Execute(new HuntRaiderFleet(fleet.Id + 5, Ship: hunter.Id)).Ok, "A hunt for an unknown flotilla was accepted.");
        Check.That(!game.Execute(new HuntRaiderFleet(fleet.Id, Ship: game.State.Flagship)).Ok, "The flagship was sent on a hunt.");
        Check.That(!game.Execute(new HuntRaiderFleet(fleet.Id)).Ok, "A hunt with no hunter was accepted.");
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        Check.That(!game.Execute(new HuntRaiderFleet(fleet.Id, Ship: hauler.Id)).Ok, "An unarmed hauler was sent on a hunt.");
        Check.That(Campaign.RaiderFleetLabel(fleet).Contains($"flotilla {fleet.Id}"), "The flotilla has no name to hunt by.");

        var control = Campaign.Deserialize(game.Serialize());
        Check.Give(game, new HuntRaiderFleet(fleet.Id, Ship: hunter.Id));
        Check.That(hunter.Hunt?.Fleet == fleet.Id && hunter.Order == new Order(Duty.Patrol, lair, lair) &&
            hunter.SuspendedOrder == standing, "The hunt did not pin a patrol on the flotilla and suspend the standing order.");
        Check.That(game.RaiderHunters(fleet.Id).Single() == hunter, "The Fleet view cannot list the flotilla's hunters.");

        // The flotilla moves on: the hunter's patrol follows it.
        var moved = SectorAtHops(game, 3, lair);
        fleet.Sector = fleet.Next = moved;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(hunter.Hunt?.Sector == moved && hunter.Order.Destination == moved,
            "The hunter did not follow the flotilla to its new stop.");
        var resumed = Campaign.Deserialize(game.Serialize());
        Check.That(resumed.Find(hunter.Id)!.Hunt == hunter.Hunt, "The hunt was lost on save.");

        var controlFleet = control.RaiderFleets.Single();
        controlFleet.Sector = controlFleet.Next = moved;
        var defeated = game.State.Progress.Defeated;
        for (var second = 0; second < 240 && game.RaiderFleets.Count > 0; second++)
        {
            Check.Tick(game, Campaign.TicksPerSecond);
            Check.Tick(resumed, Campaign.TicksPerSecond);
        }
        Check.That(game.Digest() == resumed.Digest(), "A resumed hunt diverged from uninterrupted play.");
        Check.That(game.RaiderFleets.Count == 0 && game.State.Progress.Defeated > defeated,
            $"The hunter did not catch and destroy the flotilla (status {hunter.Status}).");
        Check.That(hunter.Hunt is null && hunter.Order == standing && hunter.SuspendedOrder is null,
            "The hunter did not resume its standing order after the flotilla was destroyed.");
        Check.Tick(control, (int)(game.State.Tick - control.State.Tick));
        Check.That(control.RaiderFleets is [{ Hull: 14 }], "The flotilla was hurt without a hunt; the hunt order made no difference.");

        // A squadron hunt sends every crewed armed member; a new order ends it.
        var (squadGame, wing) = HunterFixture(2);
        var target = Flotilla(squadGame, SectorAtHops(squadGame, 2), 60);
        Check.Give(squadGame, new CreateSquadron("Hunters", Catalog.Home, wing[0].Order, Hull.Escort, 2));
        var squad = squadGame.State.Squadrons![0];
        foreach (var member in wing) Check.Give(squadGame, new AssignToSquadron(squad.Id, member.Id));
        Check.Give(squadGame, new HuntRaiderFleet(target.Id, Squadron: squad.Id));
        Check.That(wing.All(member => member.Hunt?.Fleet == target.Id), "The squadron hunt left a member behind.");
        Check.Give(squadGame, new Assign(wing[1].Id, new(Duty.Patrol, Catalog.Home, Catalog.Home, Material.Ice)));
        Check.Tick(squadGame, Campaign.TicksPerSecond);
        Check.That(wing[1].Hunt is null && wing[0].Hunt is not null, "Reassigning a hunter did not end only its hunt.");

        // A withdrawing hunter keeps its retained hunt until it can act on it.
        Check.Give(squadGame, new Withdraw(wing[0].Id, Catalog.Home));
        squadGame.State.RaiderFleets = null;
        Check.Tick(squadGame, Campaign.TicksPerSecond);
        Check.That(wing[0].Hunt is not null && wing[0].Withdrawal is not null,
            "A withdrawing hunter dropped its retained order when the flotilla vanished.");

        // Tampered saves are rejected.
        squadGame.Flagship.Hunt = new(target.Id, Catalog.Home);
        var rejected = false;
        try { Campaign.Deserialize(squadGame.Serialize()); }
        catch (InvalidDataException) { rejected = true; }
        Check.That(rejected, "A flagship hunt loaded from a save.");
        squadGame.Flagship.Hunt = null;
        Check.World(game);
        Check.World(squadGame);
    }

    private static (Campaign Game, Ship Escort, Ship Hauler, SectorId Depot) EscortPostingFixture()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        game.State.NextRaiderSpawnTick = 100_000;
        game.State.Progress.Delivered = 18;
        var depot = new SectorId(1);
        game.At(depot).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Funds = 1500, SupplySeconds = 18 };
        game.Of(Banner.Freehold).Credits = 9000;
        game.Local.Port!.Stock = new(Alloy: 80, Cells: 60);
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        Check.Give(game, new Assign(hauler.Id, new(Duty.Haul, Catalog.Home, depot, Material.Cells)));
        hauler.Deliveries = 1;
        Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
        var escort = game.State.Ships[^1];
        Check.Give(game, new Recruit(escort.Id, escort.RequiredCrew));
        Check.Give(game, new Assign(escort.Id, new(Duty.Patrol, Catalog.Home, Catalog.Home)));
        return (game, escort, hauler, depot);
    }

    public static void EscortPosting()
    {
        var (game, escort, hauler, depot) = EscortPostingFixture();
        var reassigned = Campaign.Deserialize(game.Serialize());
        Check.That(reassigned.State.Progress.WatchPosted, "An accepted patrol left no career record.");
        reassigned.State.Progress.WatchPosted = false; // Save predating the watch marker.
        Check.Give(reassigned, new Assign(escort.Id, new(Duty.Standby, Catalog.Home, Catalog.Home)));
        Check.That(Campaign.Deserialize(reassigned.Serialize()).State.Progress.WatchPosted,
            "Replacing an existing patrol erased the completed watch lesson.");
        var standing = escort.Order;
        Check.That(game.QuotePosting(hauler.Id, PostingDuty.Escort) is null, "An unarmed hauler was offered an escort posting.");
        var offer = game.QuotePosting(escort.Id, PostingDuty.Escort) ??
            throw new InvalidOperationException("No escort posting for an unescorted hauler.");
        Check.That(offer.Ward == hauler.Id && offer.Depot == depot && offer.Source == Catalog.Home &&
            offer.SamplePay == Campaign.EscortPostingPay, "The escort posting named the wrong ward, route or fee.");

        Check.Give(game, new TakePosting(escort.Id, offer));
        Check.That(escort.Order is { Duty: Duty.Escort } order && order.Ward == hauler.Id && escort.Posting?.Retained == standing,
            "The escort posting did not run a named-ward escort order and retain the standing order.");
        Check.That(!game.Execute(new Assign(escort.Id, standing)).Ok, "An escort on a posting accepted a new standing order.");
        Check.That(game.QuotePosting(escort.Id, PostingDuty.Escort) is null, "A posted escort was quoted a second posting.");
        var resumed = Campaign.Deserialize(game.Serialize());
        Check.That(resumed.Find(escort.Id)!.Posting == escort.Posting, "The escort posting was lost on save.");

        var margin = escort.LifetimeMargin;
        var shielded = false;
        for (var second = 0; second < 140 && escort.Posting is not null; second++)
        {
            Check.Tick(game, Campaign.TicksPerSecond);
            Check.Tick(resumed, Campaign.TicksPerSecond);
            shielded |= game.AssessWard(escort).Condition is WardCondition.Ready or WardCondition.Recovering;
        }
        Check.That(shielded, "The posted escort never covered its ward.");
        Check.That(game.Digest() == resumed.Digest(), "A resumed escort posting diverged from uninterrupted play.");
        Check.That(escort.LastPosting is { Duty: PostingDuty.Escort, Outcome: PostingOutcome.Completed } &&
            escort.Order == standing && escort.LifetimeMargin == margin + Campaign.EscortPostingPay &&
            game.HasCompletedCrewPosting(PostingDuty.Escort),
            $"The escort term did not pay once and restore the standing order ({escort.Status}).");
        Check.That(Campaign.Deserialize(game.Serialize()).HasCompletedCrewPosting(PostingDuty.Escort),
            "A completed escort posting did not survive a save.");

        // Losing the ward ends the posting and restores the standing order.
        var (lost, guard, ward, _) = EscortPostingFixture();
        Check.Give(lost, new TakePosting(guard.Id, lost.QuotePosting(guard.Id, PostingDuty.Escort)!.Value));
        var kept = guard.Posting!.Retained;
        ward.HitPoints = 0;
        Check.Tick(lost, Campaign.TicksPerSecond);
        Check.That(guard.Posting is null && guard.LastPosting?.Outcome == PostingOutcome.SiteLost && guard.Order == kept,
            "A posting whose ward was lost did not close and restore the standing order.");

        // Tampered saves are rejected.
        var (tampered, posted, _, _) = EscortPostingFixture();
        Check.Give(tampered, new TakePosting(posted.Id, tampered.QuotePosting(posted.Id, PostingDuty.Escort)!.Value));
        posted.Posting = posted.Posting! with { Retained = null };
        var rejected = false;
        try { Campaign.Deserialize(tampered.Serialize()); }
        catch (InvalidDataException) { rejected = true; }
        Check.That(rejected, "An escort posting without its retained order loaded.");
        Check.World(game);
        Check.World(lost);
    }

    public static void PostingChoiceOfTwo()
    {
        var (game, escort, hauler, depot) = EscortPostingFixture();
        var single = game.PostingChoices(escort.Id);
        Check.That(single.Count == 1 && single[0] == game.QuotePosting(escort.Id, PostingDuty.Escort),
            "One open posting was not offered alone, or differed from the duty quote.");

        // A second unescorted hauler bound for another relay depot makes a second offer.
        var farDepot = new SectorId(2);
        game.At(farDepot).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Funds = 1500, SupplySeconds = 18 };
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var second = game.State.Ships[^1];
        Check.Give(game, new Recruit(second.Id, second.RequiredCrew));
        Check.Give(game, new Assign(second.Id, new(Duty.Haul, Catalog.Home, farDepot, Material.Cells)));
        second.Cargo = new(Cells: 6);
        var offers = game.PostingChoices(escort.Id);
        Check.That(offers.Count == Campaign.PostingChoiceCount && offers[0].Ward == second.Id && offers[1].Ward == hauler.Id &&
            offers[0].Depot != offers[1].Depot, "The two offers were not the loaded ward first and the other depot second.");
        Check.That(Campaign.Deserialize(game.Serialize()).PostingChoices(escort.Id).SequenceEqual(offers),
            "The posting choices changed across a save.");

        // Either card can be taken; the lower-ranked one is a real choice.
        Check.Give(game, new TakePosting(escort.Id, offers[1]));
        Check.That(escort.Posting?.Offer == offers[1] && escort.Order.Ward == hauler.Id, "The second offer could not be accepted.");

        // A ward already escorted is not offered again, and a stale offer is refused.
        Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
        var other = game.State.Ships[^1];
        Check.Give(game, new Recruit(other.Id, other.RequiredCrew));
        var remaining = game.PostingChoices(other.Id);
        Check.That(remaining.Count == 1 && remaining[0].Ward == second.Id, "An escorted ward was offered a second escort.");
        Check.That(!game.Execute(new TakePosting(other.Id, offers[1] with { })).Ok, "A stale posting offer was accepted.");
        Check.That(game.PostingChoices(game.State.Flagship).Count == 0, "The flagship was offered a posting.");
        Check.World(game);
    }

    public static void CloneSquadronQueuesReinforcements()
    {
        var (game, wing) = HunterFixture(1);
        var patrol = wing[0].Order;
        Check.Give(game, new CreateSquadron("Needle Guard", Catalog.Home, patrol, Hull.Escort, 2));
        var source = game.State.Squadrons![0];
        Check.Give(game, new AssignToSquadron(source.Id, wing[0].Id));
        source.Crest = Enum.GetValues<Insignia>().Last();
        source.Replacements = new() { [Hull.Escort] = Catalog.DefaultFit(Hull.Escort) };
        Check.That(!game.Execute(new CloneSquadron(new(99))).Ok, "An unknown squadron was cloned.");

        var credits = game.Credits;
        Check.Give(game, new CloneSquadron(source.Id));
        var clone = game.State.Squadrons[^1];
        Check.That(clone.Id != source.Id && clone.Name == "Needle Guard II" && clone.HomeYard == source.HomeYard &&
            clone.StandingOrder == patrol && clone.Crest == source.Crest && clone.Members.Count == 0 &&
            clone.TargetHulls.SequenceEqual(source.TargetHulls) && clone.Replacements!.SequenceEqual(source.Replacements),
            "The clone did not copy the squadron's composition, order and designs without its members.");
        Check.That(!ReferenceEquals(clone.TargetHulls, source.TargetHulls) && !ReferenceEquals(clone.Replacements, source.Replacements),
            "The clone shares its composition with the source.");
        Check.That(game.SquadronQueuedCount(clone.Id) > 0 && game.Credits < credits,
            "Cloning did not queue a paid reinforcement hull for the new squadron.");
        clone.TargetHulls[Hull.Escort] = 5;
        Check.That(source.TargetHulls[Hull.Escort] == 2, "Changing the clone changed the source.");
        clone.TargetHulls[Hull.Escort] = 2;

        // A second clone gets a distinct name; save and load keep both.
        game.Local.Port!.Build = null;
        Check.Give(game, new CloneSquadron(source.Id));
        Check.That(game.State.Squadrons.Count == 3 && game.State.Squadrons[^1].Name != clone.Name,
            "A second clone reused the first clone's name.");
        var resumed = Campaign.Deserialize(game.Serialize());
        Check.That(resumed.State.Squadrons!.Select(squad => squad.Name).SequenceEqual(game.State.Squadrons.Select(squad => squad.Name)),
            "The cloned squadrons were lost on save.");

        // A built hull joins the clone and takes its standing order.
        var (built, hulls) = HunterFixture(0);
        Check.Give(built, new CreateSquadron("Long Watch", Catalog.Home, new(Duty.Patrol, Catalog.Home, Catalog.Home), Hull.Escort, 1));
        Check.Give(built, new CloneSquadron(built.State.Squadrons![0].Id));
        var copy = built.State.Squadrons[^1];
        for (var second = 0; second < 600 && copy.Members.Count == 0; second++)
            Check.Tick(built, Campaign.TicksPerSecond);
        Check.That(copy.Members.Count == 1 && built.Find(copy.Members[0])?.Order.Duty == Duty.Patrol,
            "The clone's queued hull did not join it with the copied standing order.");

        // A clone needs the home yard to still be an owned shipyard.
        game.Local.Port!.Owner = Banner.Meridian;
        Check.That(!game.Execute(new CloneSquadron(source.Id)).Ok, "A squadron was cloned after losing its home yard.");
        Check.World(built);
    }

    private static Campaign WreckFixture(bool tow, int credits = 3000)
    {
        var game = Campaign.Legacy();
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        if (tow) Check.Give(game, new SetFlagshipTow(true));
        game.Of(Banner.Freehold).Credits = credits;
        var ship = game.Flagship;
        var enemy = game.State.Ships.First(item => item.Banner == Banner.Cinder);
        ship.ModuleWear = new float[8];
        ship.ModuleWear[(int)Slot.Drive] = 40;
        ship.Sector = ship.Next = new(1);
        ship.Position = new(350, 0);
        ship.Velocity = default;
        ship.Docked = false;
        ship.Cargo = new(Alloy: 9, Cells: 5);
        ship.HitPoints = 4;
        ship.Shield = 0;
        game.State.Shots.Add(new() { Owner = enemy.Id, Banner = enemy.Banner, Position = ship.Position - new Vector2(53, 0),
            Damage = 30, TicksLeft = 30, Velocity = new(5500, 0) });
        return game;
    }

    private static void Wreck(Campaign game)
    {
        for (var tick = 0; tick < 20 && game.Flagship.Sector != Catalog.Home; tick++) Check.Tick(game, 1);
    }

    public static void FlagshipTowKeepsFitAndCargo()
    {
        Check.That(!Campaign.Legacy().State.FlagshipTow && !System.Text.Encoding.UTF8.GetString(Campaign.Legacy().Serialize()).Contains("FlagshipTow"),
            "The flagship tow was on, or saved, by default.");

        // Default: the loaner rescue still replaces the wrecked flagship.
        var control = WreckFixture(tow: false);
        var name = control.Flagship.Name;
        Wreck(control);
        Check.That(control.State.Progress.LastRecovery is { } rescue && rescue.LostShip == name &&
            control.Flagship is { Name: "Rescue Wren", Hull: Hull.Rig, ModuleWear: null },
            "Without the tow the flagship was not replaced by the loaner.");

        // Tow: the wrecked flagship reaches the nearest owned yard with its fit, wear and cargo.
        var game = WreckFixture(tow: true);
        var ship = game.Flagship;
        var (hull, fit, crew) = (ship.Hull, ship.Fit, ship.Crew);
        var quote = game.QuoteFlagshipTow() ?? throw new InvalidOperationException("No tow quote with an owned yard in reach.");
        Check.That(quote.Yard == Catalog.Home && quote.Fee == Campaign.FlagshipTowBaseFee + Campaign.FlagshipTowHopFee * quote.Hops &&
            quote.Hops > 0, "The tow quote did not price the hops to the nearest owned yard.");
        var credits = game.Credits;
        Wreck(game);
        Check.That(game.State.Progress.LastRecovery is null && game.Flagship == ship && ship.Name == name && ship.Hull == hull &&
            ship.Fit == fit && ship.Crew == crew && ship.ModuleWear?[(int)Slot.Drive] == 40 && ship.Cargo == new Load(Alloy: 9, Cells: 5),
            "The tow did not keep the flagship's hull, fit, wear, crew and cargo.");
        Check.That(ship.Sector == Catalog.Home && ship.Docked && ship.TransitSeconds == 0 && ship.Alive &&
            ship.HitPoints == (int)MathF.Ceiling(ship.MaximumHull * .1f) && game.Credits == credits - quote.Fee,
            "The tow did not dock the flagship at the yard, on a tenth of its hull, for the quoted fee.");
        Check.That(!game.State.Sectors.SelectMany(sector => sector.Flotsam).Any(item => item.Material == Material.Alloy && item.Units > 0 &&
            game.At(new(1)).Flotsam.Contains(item)), "The towed flagship still spilled its cargo.");
        Check.Tick(game, Campaign.TicksPerSecond * 3);
        Check.That(ship.Sector == Catalog.Home && ship.HitPoints == (int)MathF.Ceiling(ship.MaximumHull * .1f) &&
            game.FlagshipTowedTick >= 0 && game.State.Telemetry.FlagshipHullLossRate == 0 &&
            !game.State.Log.Any(notice => notice.Tick >= game.FlagshipTowedTick && notice.Text.Contains("hull breach", StringComparison.Ordinal)),
            "The towed flagship kept losing hull or raised a hull breach alarm at the yard.");
        var resumed = Campaign.Deserialize(game.Serialize());
        Check.That(resumed.State.FlagshipTow && resumed.Flagship.Cargo == ship.Cargo && resumed.Flagship.HitPoints == ship.HitPoints,
            "The tow setting or the towed flagship changed across a save.");
        Check.Give(game, new Repair(ship.Id));
        Check.That(ship.HitPoints == ship.MaximumHull, "The towed flagship could not be repaired at the yard.");
        Check.World(game);

        // Fallbacks: an unpaid fee or no reachable owned yard still brings the loaner.
        var broke = WreckFixture(tow: true, credits: Campaign.FlagshipTowBaseFee - 1);
        Wreck(broke);
        Check.That(broke.State.Progress.LastRecovery is not null && broke.Flagship.Name == "Rescue Wren",
            "An unpaid tow fee did not fall back to the loaner.");
        var stranded = WreckFixture(tow: true);
        foreach (var sector in stranded.State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Shipyard)) port.Integrity = 0;
        Check.That(stranded.QuoteFlagshipTow() is null, "A wrecked yard was quoted for the tow.");
        var strandedCredits = stranded.Credits;
        Wreck(stranded);
        Check.That(stranded.State.Progress.LastRecovery is not null && stranded.Flagship.Name == "Rescue Wren" &&
            stranded.Credits == strandedCredits, "With no owned yard the tow charged a fee or skipped the loaner.");
        Check.Give(game, new SetFlagshipTow(false));
        Check.That(!game.State.FlagshipTow, "The flagship tow could not be turned off.");
    }

    private static (Campaign Game, Ship Miner, Rock High, Rock Low) MiningPickFixture(MiningPick pick)
    {
        var game = Campaign.Legacy();
        game.Of(Banner.Freehold).Credits = 4000;
        var rocks = game.Local.Rocks.Where(rock => rock.Material == Material.Ore).Take(2).ToArray();
        var (high, low) = (rocks[0], rocks[1]);
        (high.Grade, high.Units, low.Grade, low.Units) = (3, 40, 1, 30);
        game.Local.Rocks.RemoveAll(rock => rock.Material == Material.Ore && rock != high && rock != low);
        Check.Give(game, new Commission(Hull.Miner, Catalog.Home));
        var miner = game.State.Ships[^1];
        Check.Give(game, new Recruit(miner.Id, miner.RequiredCrew));
        Check.Give(game, new Assign(miner.Id, new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ore, Pick: pick)));
        return (game, miner, high, low);
    }

    public static void MinerPickBulkLeavesHighGradeIntact()
    {
        // Default: the existing high-grade choice cuts the grade 3 rock.
        var (grade, gradeMiner, gradeHigh, gradeLow) = MiningPickFixture(MiningPick.Grade);
        for (var second = 0; second < 120 && gradeMiner.Cargo.Total == 0; second++) Check.Tick(grade, Campaign.TicksPerSecond);
        Check.That(gradeMiner.Cargo.Ore > 0 && gradeHigh.Units < 40 && gradeLow.Units == 30,
            "The default pick did not cut the high-grade rock.");

        // Bulk: the crew cuts the low-grade rock and leaves the high-grade rock whole.
        var (bulk, bulkMiner, bulkHigh, bulkLow) = MiningPickFixture(MiningPick.Bulk);
        for (var second = 0; second < 120 && bulkMiner.Cargo.Total == 0; second++) Check.Tick(bulk, Campaign.TicksPerSecond);
        Check.That(bulkMiner.Order.Pick == MiningPick.Bulk && bulkMiner.Cargo.Ore > 0 && bulkLow.Units < 30 &&
            bulkHigh.Units == 40 && bulkHigh.Body is null, "The bulk pick did not leave the high-grade rock intact.");
        Check.That(gradeMiner.Cargo.Ore == bulkMiner.Cargo.Ore, "The pick changed the crew's cut size, not just the rock.");

        // A marked priority rock still wins over the pick.
        bulkHigh.Priority = true;
        var before = bulkHigh.Units;
        var cargo = bulkMiner.Cargo.Ore;
        for (var second = 0; second < 120 && bulkMiner.Cargo.Ore == cargo; second++) Check.Tick(bulk, Campaign.TicksPerSecond);
        Check.That(bulkHigh.Units < before && bulkMiner.Cargo.Ore > cargo, "A priority marker was ignored by the bulk pick.");
        bulkHigh.Priority = false;

        // The pick is saved only when set, and a tampered value is refused.
        var text = System.Text.Encoding.UTF8.GetString(grade.Serialize());
        Check.That(!text.Contains("\"Pick\"", StringComparison.Ordinal) &&
            System.Text.Encoding.UTF8.GetString(bulk.Serialize()).Contains("\"Pick\"", StringComparison.Ordinal),
            "The mining pick was written for a default order, or lost for a bulk order.");
        Check.That(Campaign.Deserialize(bulk.Serialize()).Find(bulkMiner.Id)?.Order.Pick == MiningPick.Bulk,
            "The bulk pick changed across a save.");
        Check.That(!new Order(Duty.Mine, Catalog.Home, Catalog.Home, Pick: (MiningPick)7).ValidateShape().Ok,
            "An unknown mining pick passed the order shape check.");
        bulkMiner.Order = bulkMiner.Order with { Pick = (MiningPick)7 };
        try
        {
            Campaign.Deserialize(bulk.Serialize());
            throw new InvalidOperationException("A save with an unknown mining pick loaded.");
        }
        catch (InvalidDataException) { }
        bulkMiner.Order = bulkMiner.Order with { Pick = MiningPick.Bulk };

        // Only the ordered material is considered: with no low-grade ore left, bulk falls back to the high-grade rock.
        bulkLow.Material = Material.Silica;
        var high = bulkHigh.Units;
        cargo = bulkMiner.Cargo.Total;
        bulkMiner.Cargo = default;
        for (var second = 0; second < 120 && bulkMiner.Cargo.Total == 0; second++) Check.Tick(bulk, Campaign.TicksPerSecond);
        Check.That(bulkHigh.Units < high, "Bulk did not fall back to the only rock of the ordered material.");
        Check.World(bulk);
    }

    private static (Campaign Game, Ship Hauler, Port Home, Port Refinery, SectorId At) RefineFixture()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        game.State.NextRaiderSpawnTick = 100_000;
        var at = new SectorId(1);
        var refinery = game.At(at).Port = new()
        {
            Owner = Banner.Freehold, Facilities = Facilities.Refinery | Facilities.Depot, Funds = 1500, SupplySeconds = 18,
            Stock = new(Alloy: 12)
        };
        game.Of(Banner.Freehold).Credits = 9000;
        var home = game.Local.Port!;
        home.Stock = new(Ore: 60, Alloy: 40, Cells: 60);
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        return (game, hauler, home, refinery, at);
    }

    public static void RefineAndReturnHaul()
    {
        var (game, hauler, home, refinery, at) = RefineFixture();
        var order = new Order(Duty.Haul, Catalog.Home, at, Material.Ore, Refine: true);

        // Refine and return needs ore or ice, a repeating depot order, an owned refinery and a haul duty.
        Check.That(!game.Execute(new Assign(hauler.Id, order with { Material = Material.Alloy })).Ok,
            "A refine order accepted a refined product as its raw material.");
        Check.That(!game.Execute(new Assign(hauler.Id, order with { StockTarget = 30 })).Ok,
            "A refine order accepted a stock target.");
        Check.That(!game.Execute(new Assign(hauler.Id, order with { SettleAtExchange = true })).Ok,
            "A refine order accepted exchange settlement.");
        Check.That(!game.Execute(new Assign(hauler.Id, order with { Duty = Duty.Mine })).Ok,
            "A mining order accepted the refine flag.");
        Check.That(!game.Execute(new Assign(hauler.Id, order with { Destination = new SectorId(2) })).Ok,
            "A refine order accepted a destination without an owned refinery.");
        refinery.Facilities = Facilities.Depot;
        Check.That(!game.Execute(new Assign(hauler.Id, order)).Ok, "A refine order accepted a port with no refinery.");
        refinery.Facilities = Facilities.Refinery | Facilities.Depot;
        Check.That(!game.Execute(new CreateSquadron("Smelters", Catalog.Home, order with { Material = Material.Cells },
            Hull.Hauler, 1)).Ok, "A squadron accepted a refine order for a refined product.");

        Check.Give(game, new Assign(hauler.Id, order));
        var loaded = 0;
        for (var second = 0; second < 240 && loaded == 0; second++)
        {
            Check.Tick(game, Campaign.TicksPerSecond);
            loaded = hauler.Cargo.Ore;
        }
        Check.That(loaded >= 2 && loaded % 2 == 0 && hauler.RefineClaim is { Product: Material.Alloy } claim &&
            claim.Tons == loaded / 2 && claim.Refinery == at, $"The refine run did not load ore and claim half of it ({loaded}).");

        // The claim survives a save while the ore is in transit.
        var copy = Campaign.Deserialize(game.Serialize());
        Check.That(copy.Find(hauler.Id) is { Order.Refine: true, RefineClaim: { } saved } && saved == hauler.RefineClaim,
            "The refine order or its claim changed across a save.");

        // The crew carries the ore in, waits for the furnace and takes back only its own alloy.
        var picked = 0;
        for (var second = 0; second < 900 && picked == 0; second++)
        {
            Check.Tick(game, Campaign.TicksPerSecond);
            picked = hauler.Cargo.Alloy;
        }
        Check.That(picked == loaded / 2 && hauler.Sector == at,
            $"The crew did not take refined alloy back from the refinery (picked {picked}, owed {loaded / 2}).");
        Check.That(refinery.Stock.Alloy >= 12, "The crew took alloy it did not feed into the refinery.");
        var delivered = hauler.TonsDelivered;
        for (var second = 0; second < 240 && hauler.Cargo.Alloy > 0; second++) Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(hauler.Cargo.Alloy == 0 && hauler.TonsDelivered == delivered + picked && hauler.Sector == Catalog.Home &&
            hauler.Status.Contains("Hull alloy", StringComparison.Ordinal),
            $"The refined alloy did not come back to the origin depot ({hauler.Cargo}, {hauler.TonsDelivered - delivered}/{picked} t, " +
            $"{hauler.Sector}, {hauler.Status}).");

        // Only set fields are saved: a plain haul writes neither the flag nor a claim.
        var plain = RefineFixture();
        Check.Give(plain.Game, new Assign(plain.Hauler.Id, order with { Refine = false }));
        var plainText = System.Text.Encoding.UTF8.GetString(plain.Game.Serialize());
        Check.That(!plainText.Contains("\"Refine\"", StringComparison.Ordinal) && !plainText.Contains("RefineClaim", StringComparison.Ordinal),
            "A plain haul order wrote the refine fields.");

        // Tampered claims and orders are refused on load.
        hauler.RefineClaim = new(at, Material.Alloy, 0);
        RefuseLoad(game, "A save with an empty refine claim loaded.");
        hauler.RefineClaim = new(at, Material.Ore, 4);
        RefuseLoad(game, "A save with a raw refine claim loaded.");
        hauler.RefineClaim = null;
        var real = hauler.Order;
        hauler.Order = real with { Duty = Duty.Mine };
        RefuseLoad(game, "A save with a refining mining order loaded.");
        hauler.Order = real;

        // A refinery with nothing to smelt and nothing made releases the claim instead of stalling.
        hauler.Cargo = default;
        hauler.Shipment = null;
        hauler.RefineClaim = new(at, Material.Alloy, 9);
        refinery.Stock = default;
        home.Stock = new(Alloy: 40, Cells: 60);
        for (var second = 0; second < 240 && hauler.RefineClaim is not null; second++) Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(hauler.RefineClaim is null && hauler.Status.Contains("claim released", StringComparison.Ordinal),
            $"An idle refinery kept the crew waiting on its claim ({hauler.Status}).");

        // Changing to a plain haul drops any open claim.
        hauler.RefineClaim = new(at, Material.Alloy, 5);
        Check.Give(game, new Assign(hauler.Id, order with { Refine = false }));
        Check.Tick(game, Campaign.TicksPerSecond * 2);
        Check.That(hauler.RefineClaim is null, "A claim outlived the refine order that made it.");
        Check.World(game);
    }

    private static void RefuseLoad(Campaign game, string message)
    {
        try
        {
            Campaign.Deserialize(game.Serialize());
            throw new InvalidOperationException(message);
        }
        catch (InvalidDataException) { }
    }

    private static SectorId FirstHop(Campaign game, int from, int to, bool dangerous, out int hops)
    {
        Check.That(game.FindLane(new(from), new(to), Banner.Freehold, dangerous, out var first, out hops),
            $"No route from {from} to {to}.");
        return first;
    }

    public static void WeightedRoutesAvoidQueuesTollsAndThreat()
    {
        var game = Campaign.Legacy();
        game.State.NextRaiderSpawnTick = 100_000;
        foreach (var sector in game.State.Sectors) sector.HostileSeconds = 0;

        // With no queue, toll or threat, the cheapest route is a fewest-hops route, lower sector id first.
        Check.That(FirstHop(game, 10, 7, false, out var hops) == new SectorId(5) && hops == 2 &&
            FirstHop(game, 4, 3, false, out var tollHops) == new SectorId(1) && tollHops == 2 &&
            FirstHop(game, 4, 7, true, out var threatHops) == new SectorId(6) && threatHops == 2,
            "An open map did not keep the fewest-hops route and its stable tie-break.");
        Check.That(game.RouteCost(new(4), new(3), Banner.Freehold, false) == 2 * Campaign.RouteHopSeconds,
            "An open two-hop route did not cost two lane crossings.");

        // A full narrow-lane window moves the departure onto the equally short open lane.
        var interval = game.State.Tick / Campaign.TicksPerSecond / Campaign.LaneSlotIntervalSeconds;
        game.State.LaneSlots = new() { [Campaign.LaneKey(new(5), new(10))] = new() { Interval = interval, Used = Campaign.NarrowLaneSlots } };
        Check.That(game.LaneQueueDelaySeconds(new(10), new(5)) == Campaign.LaneSlotIntervalSeconds &&
            FirstHop(game, 10, 7, false, out hops) == new SectorId(11) && hops == 2,
            "A queued narrow lane did not send the route over the open lane.");
        // Ships already queued on the other lane make it the slower one again.
        for (var i = 0; i < 4; i++)
            game.State.Ships.Add(new Ship
            {
                Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Hauler, Name = $"Queue {i}",
                Sector = new(10), Next = new(10), HitPoints = 1, LaneWaitSeconds = 1 + i, LaneWaitKey = Campaign.LaneKey(new(10), new(11))
            });
        Check.Tick(game, 1);
        Check.That(game.LaneQueueDelaySeconds(new(10), new(11)) == 2 * Campaign.LaneSlotIntervalSeconds &&
            FirstHop(game, 10, 7, false, out hops) == new SectorId(5),
            "Queued ships did not count toward the narrow-lane delay.");
        game.State.Ships.RemoveAll(ship => ship.Name.StartsWith("Queue ", StringComparison.Ordinal));
        game.State.LaneSlots = null;
        Check.Tick(game, 1);

        // A Meridian tariff on one crossing moves a Freehold route to the untaxed path of the same length.
        game.State.CorridorCrises = new()
        {
            HasActive = true, ActiveKind = CorridorCrisisKind.MeridianTariffSqueeze, DeadlineTick = long.MaxValue,
            TargetSectorA = 1, TargetSectorB = 3
        };
        Check.That(game.MeridianTransitDuty(new(1), new(3)) > 0 && FirstHop(game, 4, 3, false, out tollHops) == new SectorId(6) &&
            tollHops == 2, "A tariffed crossing did not move the route to the untaxed lane.");
        game.State.CorridorCrises = null;

        // A hostile sector on a dangerous route is worth a longer detour; hops follow the chosen path.
        game.At(new(6)).HostileSeconds = 30;
        Check.That(FirstHop(game, 4, 7, true, out threatHops) == new SectorId(8) && threatHops == 3,
            $"A dangerous route crossed live hostiles instead of the three-hop detour ({threatHops} hops).");
        Check.That(game.RouteCost(new(4), new(7), Banner.Freehold, true) == 3 * Campaign.RouteHopSeconds,
            "The detour cost did not match its three crossings.");
        // A route that must end in the hostile sector still reaches it.
        Check.That(FirstHop(game, 4, 6, true, out hops) == new SectorId(6) && hops == 1,
            "A dangerous route could not enter its hostile destination.");
        // Safe routes still refuse hostile sectors outright.
        Check.That(!game.FindLane(new(4), new(6), Banner.Freehold, false, out _, out _),
            "A safe route entered a hostile sector.");
        Check.World(game);
    }

    public static void RouteRecordsTrackDeliveriesLossesAndMargin()
    {
        Check.That(!System.Text.Encoding.UTF8.GetString(Campaign.Legacy().Serialize()).Contains("RouteRecords", StringComparison.Ordinal),
            "A new campaign wrote route records.");
        var (game, hauler, home, depot, at) = RefineFixture();
        depot.Facilities = Facilities.Depot;
        home.Stock = new(Ore: 60, Alloy: 40, Cells: hauler.Capacity + 32);
        Check.Give(game, new Assign(hauler.Id, new(Duty.Haul, Catalog.Home, at, Material.Cells)));
        for (var second = 0; second < 600 && hauler.Deliveries < 2; second++) Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.RouteRecordOf(Catalog.Home, at) is { Deliveries: 2, Losses: 0, Margin: 0 } record &&
            record.Tons == hauler.TonsDelivered && record.Tons > 0 && game.RouteRecordOf(at, Catalog.Home) is null,
            "Two depot deliveries were not recorded on their route.");

        // Exchange settlement adds the sale margin to the same route.
        depot.Facilities = Facilities.Depot | Facilities.Exchange;
        home.Stock = home.Stock.Add(Material.Cells, 40);
        Check.Give(game, new Assign(hauler.Id, new(Duty.Haul, Catalog.Home, at, Material.Cells, SettleAtExchange: true)));
        for (var second = 0; second < 600 && hauler.Deliveries < 3; second++) Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.RouteRecordOf(Catalog.Home, at) is { Deliveries: 3, Margin: > 0 } sold && sold.Margin == hauler.LifetimeMargin,
            $"An exchange sale did not add its margin to the route ({game.RouteRecordOf(Catalog.Home, at)?.Margin} vs {hauler.LifetimeMargin}, " +
            $"{hauler.Deliveries} deliveries, {hauler.Status}).");
        Check.Give(game, new Assign(hauler.Id, Order.StandbyAt(Catalog.Home)));

        // A hull lost with a booked shipment counts as a lost run on that route.
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        var enemy = game.State.Ships.First(item => item.Banner == Banner.Cinder);
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var victim = game.State.Ships[^1];
        victim.Sector = victim.Next = game.Flagship.Sector;
        victim.Position = new(350, 0);
        victim.Velocity = default;
        victim.Order = Order.StandbyAt(victim.Sector);
        victim.Cargo = new(Cells: 7);
        victim.Shipment = new Shipment(Catalog.Home, at, Banner.Freehold, Material.Cells, 7, 0, 0, game.State.Tick / Campaign.TicksPerSecond, false);
        victim.HitPoints = 4;
        victim.Shield = 0;
        game.State.Shots.Add(new() { Owner = enemy.Id, Banner = enemy.Banner, Position = victim.Position - new Vector2(53, 0),
            Damage = 30, TicksLeft = 30, Velocity = new(5500, 0) });
        for (var tick = 0; tick < 20 && victim.Alive; tick++) Check.Tick(game, 1);
        Check.That(!victim.Alive && game.RouteRecordOf(Catalog.Home, at) is { Deliveries: 3, Losses: 1, LostTons: 7, LossPercent: 25 },
            $"A lost shipment was not recorded as a lost run ({game.RouteRecordOf(Catalog.Home, at)?.Losses}).");
        Check.That(game.RouteRecordsAt(at) is [{ Source.Value: 0 }] && game.RouteRecordsAt(new SectorId(5)).Count == 0,
            "Route records were not listed for the sectors they touch.");

        // The record survives a save; tampered records are refused.
        var copy = Campaign.Deserialize(game.Serialize());
        Check.That(copy.RouteRecordOf(Catalog.Home, at) is { Deliveries: 3, Losses: 1, LostTons: 7 } saved &&
            saved.Tons == game.RouteRecordOf(Catalog.Home, at)!.Tons && saved.Margin == hauler.LifetimeMargin, "The route record changed across a save.");
        var records = game.State.RouteRecords!;
        records.Add(new RouteRecord { Source = Catalog.Home, Destination = at, Deliveries = 1 });
        RefuseLoad(game, "A save with a duplicate route record loaded.");
        records.RemoveAt(records.Count - 1);
        records[0].Losses = -1;
        RefuseLoad(game, "A save with a negative route loss count loaded.");
        records[0].Losses = 1;
        records.Add(new RouteRecord { Source = at, Destination = at });
        RefuseLoad(game, "A save with a route to itself loaded.");
        records.RemoveAt(records.Count - 1);
        Check.World(game);
    }
}

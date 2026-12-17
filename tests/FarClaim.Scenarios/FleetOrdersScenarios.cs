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
        var game = Campaign.New();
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
        var empty = Campaign.New();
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
}

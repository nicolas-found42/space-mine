using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

// Combat simulation depth from research note 39: AI boost, gimbals, point defence, subsystem hits, hull
// contact and physical port-battery rounds.
internal static class CombatSimulationScenarios
{
    // A docked flagship at Home, no rocks, every other ship removed and Cinder at war with Freehold.
    private static Campaign Arena()
    {
        var game = Campaign.New();
        Check.Park(game, Catalog.Home);
        game.Local.Rocks.Clear();
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        return game;
    }

    private static Ship Spawn(Campaign game, Banner banner, Hull hull, Vector2 position, Duty duty, float heading = 0)
    {
        var spec = Catalog.Ship(hull);
        var fit = Catalog.DefaultFit(hull);
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Name = $"{banner} {hull} {game.State.NextShip}", Banner = banner, Hull = hull,
            Sector = Catalog.Home, Next = Catalog.Home, Fit = fit, Position = position, Heading = heading,
            HitPoints = spec.HullPoints, Shield = Catalog.Part(fit.Shield).Rating, Crew = spec.Crew,
            Order = new(duty, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(ship);
        return ship;
    }

    public static void PursuitBoost()
    {
        // Pursuit: a Patrol escort far outside its scattergun reach of a Freehold frigate.
        (Campaign Game, Ship Hunter) Chase(bool shields)
        {
            var game = Arena();
            var hunter = Spawn(game, Banner.Cinder, Hull.Escort, new(-560, 600), Duty.Patrol);
            Spawn(game, Banner.Freehold, Hull.Frigate, new(140, 600), Duty.Standby, MathF.PI);
            if (!shields)
            {
                hunter.Shield = 0;
                hunter.ShieldDelay = 100 * Campaign.TicksPerSecond;
            }
            return (game, hunter);
        }
        var (game, hunter) = Chase(true);
        var (dry, dryHunter) = Chase(false);
        var boosted = 0;
        var shield = hunter.Shield;
        Campaign? reopened = null;
        for (var tick = 0; tick < 45; tick++)
        {
            if (tick == 20) reopened = Campaign.Deserialize(game.Serialize());
            game.Step();
            dry.Step();
            reopened?.Step();
            if (hunter.DriveOutput.Boosting) boosted++;
            Check.That(!dryHunter.DriveOutput.Boosting, "An AI hull boosted on an empty shield.");
            game.ClearSignals();
            dry.ClearSignals();
            reopened?.ClearSignals();
        }
        var closed = hunter.Position.X + 560;
        var dryClosed = dryHunter.Position.X + 560;
        Console.WriteLine($"  pursuit boost: {boosted} ticks, closed {closed:0} u vs {dryClosed:0} u unboosted, " +
            $"shield {shield:0}->{hunter.Shield:0}, heat {hunter.Heat:0} vs {dryHunter.Heat:0}");
        Check.That(boosted > 20 && closed > dryClosed * 1.25f && hunter.Shield < shield && hunter.Heat > dryHunter.Heat,
            "A pursuing AI hull did not pay shields and heat to boost into gun range.");
        Check.That(hunter.Shield >= hunter.MaximumShield * .5f - 1, "A pursuer spent the shield it needs for the fight.");
        Check.That(reopened!.Digest() == game.Digest(), "AI boost diverged after reopening the campaign mid-chase.");

        // Escape: a mining hauler inside its own sensor reach but outside the hunter's gun reach runs at boost.
        var flight = Arena();
        var prey = Spawn(flight, Banner.Freehold, Hull.Hauler, new(40, 600), Duty.Mine, MathF.PI);
        Spawn(flight, Banner.Cinder, Hull.Escort, new(460, 600), Duty.Patrol, MathF.PI);
        var preyShield = prey.Shield;
        var escaped = 0;
        for (var tick = 0; tick < 60; tick++)
        {
            flight.Step();
            if (prey.DriveOutput.Boosting) escaped++;
            flight.ClearSignals();
        }
        Console.WriteLine($"  escape boost: {escaped} ticks, shield {preyShield:0}->{prey.Shield:0}");
        Check.That(escaped > 10 && prey.Shield < preyShield, "A fleeing AI hauler never boosted away from its pursuer.");
    }
}

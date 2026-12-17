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

    private static float Degrees(float radians) => radians * 180f / MathF.PI;

    // The angle a bolt was launched along, with the 0.4x inherited hull velocity taken back out.
    private static float LaunchAngle(Projectile shot, Ship owner) =>
        Campaign.Angle(shot.Velocity - owner.Velocity * .4f);

    public static void GimballedGuns()
    {
        (Campaign Game, Ship Player) Range()
        {
            var game = Arena();
            var player = game.Flagship;
            player.Docked = false;
            player.Fit = player.Fit with { Gun = Module.Coilgun };
            player.Position = new(0, 600);
            player.Velocity = default;
            player.Heading = 0;
            player.Heat = 0;
            player.FireCooldown = 0;
            return (game, player);
        }
        var fire = new FlightInput(0, 0, false, false, false, true);
        float FirstShot(Campaign game, Ship owner)
        {
            var shot = game.State.Shots.First(shot => shot.Owner == owner.Id);
            return LaunchAngle(shot, owner);
        }

        // Inside the 4 degree coilgun cone the bolt leaves along the lead, not the bow.
        var (inside, player) = Range();
        var target = Spawn(inside, Banner.Cinder, Hull.Frigate, new(400, 621), Duty.Standby, MathF.PI);
        var bearing = Campaign.Angle(target.Position - player.Position);
        Check.That(inside.AssessGimbal(player)?.Target == target.Id, "A hostile 3 degrees off the bow was not locked.");
        inside.Step(fire);
        var launched = FirstShot(inside, player);
        Console.WriteLine($"  gimbal: target {Degrees(bearing):0.0} deg off the bow, bolt left at {Degrees(launched):0.0} deg");
        Check.That(MathF.Abs(launched - bearing) < .6f * MathF.PI / 180f, "The gimbal did not swing the bolt onto the target.");

        // Outside the cone the gun stays bow-fixed.
        var (outside, wide) = Range();
        Spawn(outside, Banner.Cinder, Hull.Frigate, new(400, 600 + 400 * MathF.Tan(10f * MathF.PI / 180f)), Duty.Standby, MathF.PI);
        Check.That(outside.AssessGimbal(wide) is null, "A hostile 10 degrees off the bow was locked by a 4 degree mount.");
        outside.Step(fire);
        Check.That(MathF.Abs(FirstShot(outside, wide)) < .2f * MathF.PI / 180f, "A bolt left off the bow without a lock.");

        // A crossing target 5 degrees off the bow, outside the cone, is still locked because its lead point is
        // inside it; the bolt goes ahead of its current bearing and connects.
        var (crossing, gunner) = Range();
        var runner = Spawn(crossing, Banner.Cinder, Hull.Frigate, new(380, 565), Duty.Standby, MathF.PI / 2);
        runner.Velocity = new(0, 60);
        var crossingBearing = Campaign.Angle(runner.Position - gunner.Position);
        var lead = crossing.AssessGimbal(gunner);
        Check.That(lead is { } held && held.Target == runner.Id && Campaign.Angle(held.Lead - gunner.Position) > crossingBearing,
            "The lock on a crossing target did not lead it.");
        var before = runner.Shield + runner.HitPoints;
        crossing.Step(fire);
        var crossingShot = FirstShot(crossing, gunner);
        for (var tick = 0; tick < 50 && runner.Shield + runner.HitPoints == before; tick++)
        {
            crossing.ClearSignals();
            crossing.Step();
        }
        Console.WriteLine($"  gimbal lead: bearing {Degrees(crossingBearing):0.0} deg, bolt {Degrees(crossingShot):0.0} deg, " +
            $"target {before:0}->{runner.Shield + runner.HitPoints:0}");
        Check.That(crossingShot > crossingBearing + .3f * MathF.PI / 180f, "The bolt was not laid ahead of a crossing target.");
        Check.That(runner.Shield + runner.HitPoints < before, "The leading bolt missed a crossing frigate.");

        // A docked flagship holds no lock.
        var (docked, berthed) = Range();
        Spawn(docked, Banner.Cinder, Hull.Frigate, new(400, 621), Duty.Standby, MathF.PI);
        berthed.Docked = true;
        Check.That(docked.AssessGimbal(berthed) is null, "A docked flagship reported a gimbal lock.");

        // AI mounts use the same cone: an escort whose nose is 3.5 degrees off opens fire on the lead at once.
        var duel = Arena();
        var escort = Spawn(duel, Banner.Cinder, Hull.Escort, new(0, 900), Duty.Patrol);
        escort.Fit = escort.Fit with { Gun = Module.Coilgun };
        var mark = Spawn(duel, Banner.Freehold, Hull.Frigate, new(300, 900 + 300 * MathF.Tan(3.5f * MathF.PI / 180f)), Duty.Standby, MathF.PI);
        var aiBearing = Campaign.Angle(mark.Position - escort.Position);
        var fired = -1;
        var noseError = 0f;
        for (var tick = 0; tick < 6 && fired < 0; tick++)
        {
            noseError = MathF.Abs(escort.Heading - aiBearing);
            duel.Step();
            if (duel.State.Shots.Any(shot => shot.Owner == escort.Id)) fired = tick;
            duel.ClearSignals();
        }
        Check.That(fired >= 0, "An AI escort with the lead inside its gimbal cone held fire.");
        var aiShot = FirstShot(duel, escort);
        Console.WriteLine($"  AI gimbal: fired on tick {fired} with nose {Degrees(noseError):0.0} deg off, " +
            $"bolt {Degrees(MathF.Abs(aiShot - aiBearing)):0.0} deg off the bearing");
        Check.That(noseError > 1.5f * MathF.PI / 180f && MathF.Abs(aiShot - aiBearing) < .8f * MathF.PI / 180f,
            "The AI gimbal did not lay the bolt onto the target ahead of the nose.");
    }

    public static void PointDefence()
    {
        // A stationary flagship takes one hostile coilgun bolt every 30 ticks from 420 u out, with and without
        // the flak rig. 30 ticks outlasts the 24-tick recharge, so every bolt meets a ready rig.
        (Campaign Game, Ship Player) Range(bool rig)
        {
            var game = Arena();
            var player = game.Flagship;
            player.Docked = false;
            player.Position = new(0, 600);
            player.Velocity = default;
            player.Heat = 0;
            if (rig) player.Fit = player.Fit with { Rigs = new(RigKit.PointDefence, RigKit.Empty) };
            return (game, player);
        }
        void Volley(Campaign game, Ship player, Banner banner)
        {
            // Impacts knock the hull about and wear it down; re-centre and patch it so every bolt is a clean shot.
            player.Position = new(0, 600);
            player.Velocity = default;
            player.HitPoints = Catalog.Ship(player.Hull).HullPoints;
            var from = player.Position + new Vector2(-420, 30);
            game.State.Shots.Add(new()
            {
                Owner = new(9000), Emitter = Module.Coilgun, Banner = banner, Position = from,
                Velocity = Vector2.Normalize(player.Position - from) * 670, Damage = 9, TicksLeft = 54
            });
        }
        (int Struck, int Downed, float Heat, string? Digest, string? Reopened) Run(bool rig, Banner banner = Banner.Cinder)
        {
            var (game, player) = Range(rig);
            Campaign? reopened = null;
            var struck = 0;
            var downed = 0;
            var peakHeat = 0f;
            for (var tick = 0; tick < 30 * 24 + 40; tick++)
            {
                if (tick % 30 == 0 && tick < 30 * 24)
                {
                    Volley(game, player, banner);
                    if (reopened is not null) Volley(reopened, reopened.Flagship, banner);
                }
                if (tick == 30 * 12 + 15) reopened = Campaign.Deserialize(game.Serialize());
                game.Step();
                reopened?.Step();
                struck += game.Signals.Count(signal => signal.Kind == NoticeKind.Hit && signal.Subject == player.Id);
                downed += game.Signals.Count(signal => signal.Kind == NoticeKind.Hit && signal.Impact == ImpactOutcome.Scrape &&
                    signal.Subject is null);
                peakHeat = MathF.Max(peakHeat, player.Heat);
                game.ClearSignals();
                reopened?.ClearSignals();
            }
            return (struck, downed, peakHeat, game.Digest(), reopened?.Digest());
        }
        var bare = Run(false);
        var guarded = Run(true);
        var friendly = Run(true, Banner.Freehold);
        Console.WriteLine($"  point defence: {guarded.Downed}/24 bolts downed, {guarded.Struck} struck vs {bare.Struck} bare, " +
            $"peak heat {guarded.Heat:0} vs {bare.Heat:0}");
        Check.That(bare.Struck == 24 && bare.Downed == 0, "The unguarded range did not deliver every bolt.");
        Check.That(guarded.Downed is >= 4 and <= 17 && guarded.Struck == 24 - guarded.Downed,
            "Point defence did not thin the volley on its deterministic roll.");
        Check.That(guarded.Heat > bare.Heat, "Flak bursts cost no heat.");
        Check.That(friendly.Downed == 0, "Point defence fired on a friendly bolt.");
        Check.That(guarded.Reopened == guarded.Digest, "Point defence diverged after reopening the campaign.");

        // Docked hulls do not fire, and the saved recharge is range checked.
        var (dock, berthed) = Range(true);
        berthed.Docked = true;
        Volley(dock, berthed, Banner.Cinder);
        Check.Tick(dock, 20);
        Check.That(dock.Flak.Count == 0, "A docked hull fired its point defence.");
        var (stored, held) = Range(true);
        held.PointDefenceCooldown = Campaign.PointDefenceRecharge;
        Check.That(Campaign.Deserialize(stored.Serialize()).Flagship.PointDefenceCooldown == Campaign.PointDefenceRecharge,
            "The point defence recharge was not saved.");
        held.PointDefenceCooldown = Campaign.PointDefenceRecharge + 1;
        var rejected = false;
        try { Campaign.Deserialize(stored.Serialize()); }
        catch (InvalidDataException) { rejected = true; }
        Check.That(rejected, "A point defence recharge beyond its range was accepted.");
    }
}

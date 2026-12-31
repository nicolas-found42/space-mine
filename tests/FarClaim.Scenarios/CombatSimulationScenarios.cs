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
        var game = Campaign.New(41702);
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

    public static void SpecialistTargets()
    {
        foreach (var hull in new[] { Hull.Surveyor, Hull.Dredger, Hull.Lighter })
        {
            var game = Arena();
            var hunter = Spawn(game, Banner.Cinder, Hull.Escort, new(-240, 600), Duty.Patrol);
            var target = Spawn(game, Banner.Freehold, hull, new(0, 600), Duty.Standby, MathF.PI);
            Check.Tick(game, 12);
            Check.That(hunter.CachedTargetId == target.Id.Value, $"Scattergun failed to acquire {hull}.");
        }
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

        // A manual bearing overrides automatic lead but cannot exceed the installed mount.
        var (manual, pilot) = Range();
        Spawn(manual, Banner.Cinder, Hull.Frigate, new(400, 621), Duty.Standby, MathF.PI);
        manual.Step(fire with { WeaponBearing = -MathF.PI / 2 });
        var limit = Catalog.Gimbal(Module.Coilgun);
        Check.That(MathF.Abs(FirstShot(manual, pilot) + limit) < .001f && pilot.Heading == 0,
            "Manual gun control turned the ship, followed the auto lock or exceeded the gun arc.");
        Check.That(Campaign.ManualGunOffset(pilot, Module.ArcLance, 1) == Catalog.Gimbal(Module.ArcLance) &&
            Campaign.ManualGunOffset(pilot, Module.Coilgun, .01f) == .01f,
            "Independent mount limits or fine gun input changed.");
        Console.WriteLine("  manual gimbal: clipped to the coilgun arc without turning the hull.");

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
            player.Wear = null;
            player.Severed = 0;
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

    public static void SubsystemDamage()
    {
        Ship Undock(Campaign game)
        {
            var player = game.Flagship;
            player.Docked = false;
            player.Position = new(0, 600);
            player.Velocity = default;
            player.Heading = 0;
            player.Heat = 0;
            return player;
        }

        // Heavy unshielded hits roll for a fault; light ones never do.
        (int Hits, Subsystem Fault, bool Lasting, string? Notice) Pound(int damage, float hull)
        {
            var game = Arena();
            var player = Undock(game);
            for (var hit = 1; hit <= 30; hit++)
            {
                player.Position = new(0, 600);
                player.Velocity = default;
                player.Shield = 0;
                player.ShieldDelay = 1000;
                player.HitPoints = player.MaximumHull * hull;
                game.State.Shots.Add(new()
                {
                    Owner = new(9000), Emitter = Module.Coilgun, Banner = Banner.Cinder, Position = new(-120, 600),
                    Velocity = new(670, 0), Damage = damage, TicksLeft = 54
                });
                Check.Tick(game, 12);
                if (player.Fault != Subsystem.None)
                    return (hit, player.Fault, player.FaultLasting, game.State.Log.Count > 0 ? game.State.Log[0].Text : null);
            }
            return (0, Subsystem.None, false, null);
        }
        var light = Pound(4, .9f);
        var heavy = Pound(14, .9f);
        var critical = Pound(14, .3f);
        Console.WriteLine($"  subsystem: heavy hit #{heavy.Hits} took the {heavy.Fault} offline; critical hit #{critical.Hits} " +
            $"left the {critical.Fault} {(critical.Lasting ? "degraded" : "sound")}; notice '{heavy.Notice}'");
        Check.That(light.Hits == 0, "A light hit knocked a subsystem offline.");
        Check.That(heavy.Hits > 0 && !heavy.Lasting && heavy.Notice?.Contains("knocked offline") == true,
            "Heavy hull hits never knocked a subsystem offline with a notice.");
        Check.That(critical.Hits > 0 && critical.Lasting && critical.Notice?.Contains("repaired at a port") == true,
            "A hit below 35% hull did not leave the subsystem degraded until a port repair.");

        // Each subsystem's effect, against an otherwise identical sound hull.
        Campaign Faulted(Subsystem system, int ticks, bool lasting = false)
        {
            var game = Arena();
            var player = Undock(game);
            player.Fault = system;
            player.FaultTicks = ticks;
            player.FaultLasting = lasting;
            return game;
        }
        var thrust = new FlightInput(0, 1, false, false, false, false);
        var sound = Faulted(Subsystem.None, 0);
        var lame = Faulted(Subsystem.Drive, 300);
        Check.Tick(sound, 60, thrust);
        Check.Tick(lame, 60, thrust);
        Check.That(lame.Flagship.Velocity.Length() < sound.Flagship.Velocity.Length() * .5f,
            "An offline drive still delivered full thrust.");
        var noBoost = Faulted(Subsystem.Drive, 300);
        noBoost.Step(thrust with { Boost = true });
        Check.That(!noBoost.Flagship.DriveOutput.Boosting, "An offline drive still boosted.");

        var fire = new FlightInput(0, 0, false, false, false, true);
        var jammed = Faulted(Subsystem.Gun, 300);
        Check.Tick(jammed, 30, fire);
        Check.That(jammed.State.Shots.Count == 0, "An offline gun mount still fired.");
        var worn = Faulted(Subsystem.Gun, 0, lasting: true);
        var clean = Faulted(Subsystem.None, 0);
        worn.Step(fire);
        clean.Step(fire);
        Check.That(worn.State.Shots.Count > 0 && worn.Flagship.FireCooldown > clean.Flagship.FireCooldown,
            "A degraded gun mount did not fire more slowly.");

        var dark = Faulted(Subsystem.Shield, 300);
        var lit = Faulted(Subsystem.None, 0);
        foreach (var game in new[] { dark, lit })
        {
            game.Flagship.Shield = 0;
            game.Flagship.ShieldDelay = 0;
            Check.Tick(game, 60);
        }
        Check.That(dark.Flagship.Shield == 0 && lit.Flagship.Shield > 0, "An offline shield emitter still recharged.");

        var blind = Faulted(Subsystem.Sensors, 300);
        Spawn(blind, Banner.Cinder, Hull.Frigate, new(400, 600), Duty.Standby, MathF.PI);
        Check.That(blind.AssessGimbal(blind.Flagship) is null, "Blind sensors still held a gimbal lock.");

        // A sound outage clears when it runs out; a lasting one stays degraded, survives a save, and a port clears it.
        var brief = Faulted(Subsystem.Drive, 30);
        Check.Tick(brief, 30);
        Check.That(brief.Flagship.Fault == Subsystem.None, "A short outage outlived its timer.");
        var scarred = Faulted(Subsystem.Shield, 30, lasting: true);
        Check.Tick(scarred, 30);
        var reopened = Campaign.Deserialize(scarred.Serialize());
        var kept = reopened.Flagship;
        Check.That(kept is { Fault: Subsystem.Shield, FaultTicks: 0, FaultLasting: true } &&
            Campaign.SubsystemOutput(kept, Subsystem.Shield) is > .7f and < .8f, "A degraded subsystem did not survive a save.");
        Check.Park(reopened, Catalog.Home);
        Check.That(reopened.QuoteRepair(kept).Blocker is null, "A degraded subsystem could not be quoted for repair.");
        Check.Give(reopened, new Repair(kept.Id));
        Check.That(kept.Fault == Subsystem.None && !kept.FaultLasting, "A port repair left the subsystem degraded.");
        var corrupt = Faulted(Subsystem.None, 0);
        corrupt.Flagship.FaultTicks = 40;
        var rejected = false;
        try { Campaign.Deserialize(corrupt.Serialize()); }
        catch (InvalidDataException) { rejected = true; }
        Check.That(rejected, "A fault timer with no subsystem was accepted.");
    }

    public static void NeutralTraffic()
    {
        var game = Campaign.New(41702);
        var pilot = game.Flagship;
        game.Local.Rocks.Clear();
        pilot.Position = new(-300, 200);
        pilot.Heading = 0;
        var hauler = Spawn(game, Banner.Cinder, Hull.Hauler, new(-254, 200), Duty.Standby, MathF.PI);
        Check.That(game.Between(pilot.Banner, hauler.Banner) == Relation.Neutral, "Expected neutral traffic.");
        pilot.Velocity = new(150, 0);
        Check.Tick(game, 2);
        Check.That(pilot.Position.X < hauler.Position.X, "Hull ordering reversed during contact.");
        Check.That(pilot.Velocity.X < 90 && hauler.Velocity.X > 20, "The flagship passed through a neutral hauler.");

        pilot.Position = new(-400, 200);
        pilot.Velocity = hauler.Velocity = default;
        pilot.Heading = 0;
        var shield = hauler.Shield;
        var hull = hauler.HitPoints;
        Check.Tick(game, 1, new(Fire: true, Turn: 0, Thrust: 0, Brake: false, Scan: false, Mine: false));
        Check.That(game.State.Shots.Count == 1, "The flagship did not fire.");
        var impact = false;
        Check.Tick(game, 18, observe: signal => impact |= signal is { Kind: NoticeKind.Hit, Impact: ImpactOutcome.Scrape } &&
            signal.Subject == hauler.Id && signal.Source == pilot.Id);
        Check.That(game.State.Shots.Count == 0 && impact, "The flagship round passed through a neutral hauler without an impact.");
        Check.That(hauler.Shield == shield && hauler.HitPoints == hull &&
            game.Between(pilot.Banner, hauler.Banner) == Relation.Neutral, "A stray round damaged neutral traffic or started a war.");
    }

    public static void HullContact()
    {
        (Campaign Game, Ship Player, Ship Other) Meet(Banner banner, Vector2 offset, Vector2 velocity)
        {
            var game = Arena();
            var player = game.Flagship;
            player.Docked = false;
            player.Position = new(0, 600);
            player.Velocity = velocity;
            player.Heading = 0;
            var other = Spawn(game, banner, Hull.Frigate, player.Position + offset, Duty.Standby, MathF.PI);
            // Hold the frigate's guns so only contact touches either hull.
            other.FireCooldown = 120;
            return (game, player, other);
        }
        float Health(Ship ship) => ship.HitPoints + ship.Shield;

        // A 150 u/s ram into a hostile frigate bounces both hulls and scrapes both.
        var (ram, rammer, struck) = Meet(Banner.Cinder, new(40, 0), new(150, 0));
        var (rammerHealth, struckHealth) = (Health(rammer), Health(struck));
        var scrapes = 0;
        Check.Tick(ram, 2, observe: signal => scrapes += signal.Kind == NoticeKind.Hit && signal.Impact == ImpactOutcome.Scrape ? 1 : 0);
        Console.WriteLine($"  hull contact: rammer {rammer.Velocity.X:0} u/s after, frigate {struck.Velocity.X:0} u/s, " +
            $"health {rammerHealth:0}->{Health(rammer):0} and {struckHealth:0}->{Health(struck):0}");
        Check.That(rammer.Velocity.X < 60 && struck.Velocity.X > 20, "A ram did not bounce the two hulls.");
        Check.That(Health(rammer) < rammerHealth && Health(struck) < struckHealth && scrapes >= 2,
            "A fast ram did not scrape both hulls.");

        // Reopening mid-contact replays the same bounce.
        var (replay, _, _) = Meet(Banner.Cinder, new(40, 0), new(150, 0));
        replay.Step();
        var reopened = Campaign.Deserialize(replay.Serialize());
        replay.Step();
        reopened.Step();
        Check.That(reopened.Digest() == replay.Digest(), "Hull contact diverged after reopening.");

        // A slow overlap springs apart without damage.
        var (drift, drifter, neighbour) = Meet(Banner.Cinder, new(25, 0), default);
        var neighbourHealth = Health(neighbour);
        var drifterHealth = Health(drifter);
        Check.Tick(drift, 30);
        Check.That(Vector2.Distance(drifter.Position, neighbour.Position) > 35 &&
            Health(drifter) == drifterHealth && Health(neighbour) == neighbourHealth,
            "A slow overlap did not part softly.");

        var (bump, slow, traffic) = Meet(Banner.Cinder, new(40, 0), new(40, 0));
        var before = Health(slow) + Health(traffic);
        var feedback = 0;
        Check.Tick(bump, 4, observe: signal =>
        {
            if (signal.Subject == slow.Id && signal.Impact == ImpactOutcome.Scrape) feedback++;
        });
        Check.That(feedback == 1 && Health(slow) + Health(traffic) == before, "A gentle bump needs one cue and no damage.");

        // The flagship's own traffic gives way to it without either hull taking damage, and a berthed hull is
        // never shoved.
        var (wing, lead, wingmate) = Meet(Banner.Freehold, new(25, 0), default);
        var wingmateHealth = Health(wingmate);
        Check.Tick(wing, 10);
        Check.That(lead.Velocity == Vector2.Zero, "A same-banner hull shoved the flagship.");
        Check.That(Vector2.Distance(lead.Position, wingmate.Position) > 30 && Health(wingmate) == wingmateHealth,
            "The flagship's own wingmate did not give way softly.");
        var (berth, docked, visitor) = Meet(Banner.Cinder, new(25, 0), default);
        docked.Docked = true;
        Check.Tick(berth, 10);
        Check.That(docked.Velocity == Vector2.Zero, "A docked flagship was shoved by contact.");
    }

    public static void BatteryBolts()
    {
        // A Cinder escort assaults the flagship's home port while its battery holds cells.
        var game = Arena();
        var port = game.Local.Port!;
        port.Facilities |= Facilities.Battery;
        port.Stock = port.Stock.Add(Material.Cells, 30);
        var raider = Spawn(game, Banner.Cinder, Hull.Escort, new(740, 330), Duty.Assault, MathF.PI);
        var instantHits = 0;
        Projectile? bolt = null;
        for (var tick = 0; tick < 6 * Campaign.TicksPerSecond && bolt is null; tick++)
        {
            Check.Tick(game, 1, observe: signal => instantHits += signal.Kind == NoticeKind.Hit && signal.Subject == raider.Id ? 1 : 0);
            bolt = game.State.Shots.FirstOrDefault(Campaign.IsPortFire);
        }
        Check.That(bolt is not null && bolt.Banner == Banner.Freehold && instantHits == 0 &&
            bolt.Position.Length() is > Campaign.BerthRadius - 1 and < Campaign.BerthRadius + 15,
            "The local battery struck instantly instead of firing a bolt from the berth edge.");

        // From the launch tick, fly the raider by hand: once holding course, once jinking across the bolt's path.
        (bool Struck, int Ticks) Fly(Campaign run, float jink)
        {
            var target = run.Find(raider.Id)!;
            var (start, course) = (target.Position, target.Velocity);
            var swerve = jink * Vector2.Normalize(new(-course.Y, course.X));
            var struck = false;
            var ticks = 0;
            while (run.State.Shots.Any(Campaign.IsPortFire) && ticks < Campaign.BatteryBoltTicks + 2)
            {
                ticks++;
                Check.Tick(run, 1, observe: signal => struck |= signal.Kind == NoticeKind.Hit && signal.Subject == raider.Id);
                target.Velocity = course + swerve;
                target.Position = start + (course + swerve) * ticks * Campaign.StepTime;
            }
            return (struck, ticks);
        }
        var held = Fly(Campaign.Deserialize(game.Serialize()), 0);
        var jinked = Fly(Campaign.Deserialize(game.Serialize()), 220);
        Console.WriteLine($"  battery: bolt launched at {raider.Position.Length():0} u, raider {raider.Velocity.Length():0} u/s; " +
            $"held course {(held.Struck ? "struck" : "missed")} after {held.Ticks} ticks, " +
            $"jinked {(jinked.Struck ? "struck" : "missed")} after {jinked.Ticks} ticks");
        Check.That(held.Struck, "A battery bolt missed a raider holding its course.");
        Check.That(!jinked.Struck && jinked.Ticks > held.Ticks, "A battery bolt still struck a raider that jinked off its lead.");

        // A bolt in flight survives a save and reopens to the same tick; the hit carries no ship as its source.
        var replay = Campaign.Deserialize(game.Serialize());
        var sources = new List<ShipId?>();
        Check.Tick(game, 30, observe: signal => { if (signal.Kind == NoticeKind.Hit && signal.Subject == raider.Id) sources.Add(signal.Source); });
        Check.Tick(replay, 30);
        Check.That(game.Digest() == replay.Digest(), "A battery bolt in flight diverged after reopening.");
        Check.That(sources.Count > 0 && sources.All(source => source is null), "A battery hit named a ship as its source.");
    }
}

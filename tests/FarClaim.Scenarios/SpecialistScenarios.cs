using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static partial class FractureScenarios
{
    public static void Specialists()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 6000;
        var ship = game.Flagship;
        Check.Give(game, new Equip(ship.Id, Module.FluxCore));
        var start = ship.Fit;
        var money = game.Credits;
        Check.That((int)Module.Fractionator == 20, "Legacy module indices changed.");
        foreach (var slot in new[] { Slot.Beam, Slot.Gun })
        {
            var modules = Catalog.ModulesForSlot(slot);
            Check.That(modules.Length == 6, "Missing fitting choices.");
            foreach (var module in modules[3..])
            {
                var offer = game.QuoteRefit(ship, module);
                Check.That(offer.Blocker == null && offer.Plan.At(slot) == module && offer.NetCost > 0,
                    $"Invalid quote for {module}.");
                Check.Give(game, new Equip(ship.Id, module));
                var restored = Campaign.Deserialize(game.Serialize());
                Check.That(restored.Flagship.Fit == offer.Plan && restored.Credits == money - offer.NetCost,
                    $"Failed to restore {module}.");
                if (slot == Slot.Beam)
                {
                    var trial = Campaign.Trial(ship.Hull, ship.Fit, new(145, TrialCut.Bulk, false, false));
                    Check.That(trial.Mined > 0 && trial.Collected + trial.Loose == trial.Mined,
                        $"{module} could not complete a trial.");
                }
                Check.Give(game, new UndoRefit(ship.Id));
                Check.That(ship.Fit == start && game.Credits == money, "Refit did not reverse cleanly.");
            }
        }
    }

    private static Campaign Equipped(Module part)
    {
        var game = Belt();
        game.Flagship.Fit = game.Flagship.Fit with { Core = Module.FluxCore };
        game.Flagship.Fit = game.Flagship.Fit.With(Catalog.Part(part).Slot, part);
        return game;
    }

    public static void Fork()
    {
        var game = Equipped(Module.ForkCutter);
        var rocks = game.Local.Rocks;
        rocks.Clear();
        for (var i = 0; i < 2; i++)
            rocks.Add(new Rock
            {
                Position = new(600 + 20 * i, i == 0 ? -10 : 10), Grade = 2, Units = 12,
                Id = new(i + 1), Radius = 8, Scanned = true
            });
        var near = rocks[0];
        var far = rocks[1];
        Check.That(game.AimedRock() == near, "Did not identify the nearest off-center face.");
        var input = new FlightInput { Mine = true };
        var hits = new HashSet<float>();
        Check.Tick(game, 6, input, s =>
        {
            if (s.Kind == NoticeKind.Beam && s.Emitter == Module.ForkCutter && s.Beam == BeamOutcome.RockCut)
                hits.Add(s.From.Y);
        });
        Check.That(hits.SetEquals([-10, 10]) && near.Body?.Scars.Count == 1 && far.Body?.Scars.Count == 1,
            "Fork did not independently contact both pieces.");
        for (var i = 0; i < 100 && (near.Units == 12 || far.Units == 12); i++) game.Step(input);
        Check.That(near.Units == 10 && far.Units == 10 && Total(game) == 24, "Twin cut duplicated or missed ore.");
        var centered = Equipped(Module.ForkCutter);
        Cut(centered, new() { Assay = true });
        Check.That(centered.State.Progress.Assayed == 1 && centered.State.Progress.HandMined == 3,
            "Precision was doubled by the fork.");
        Check.That(centered.Signals.Where(s => s.Kind == NoticeKind.Beam).All(s =>
            s.Lane == BeamLane.Center && s.Beam == BeamOutcome.PrecisionCut), "Assay advertised twin cuts.");
        Check.That(centered.Signals.Any(s => s.Kind == NoticeKind.Break && s.Emitter == Module.ForkCutter &&
            s.Source == centered.Flagship.Id), "The released piece had no cutter break cue.");

        var glancing = Equipped(Module.ForkCutter);
        glancing.Local.Rocks.Clear();
        glancing.Local.Rocks.Add(new Rock
        {
            Position = new(600, -10), Grade = 2, Units = 12, Id = new(1), Radius = 8, Scanned = true
        });
        glancing.Step(input);
        var rays = glancing.Signals.Where(s => s.Kind == NoticeKind.Beam).ToArray();
        Check.That(rays.Length == 2 && rays.All(s => s.Source == glancing.Flagship.Id && s.From.Y == s.To.Y) &&
            rays[0] is { Lane: BeamLane.Port, Beam: BeamOutcome.RockCut } &&
            rays[1] is { Lane: BeamLane.Starboard, Beam: BeamOutcome.OpenRay } && rays[0].To.X < rays[1].To.X,
            "A fork miss was presented as a second cut, or the rays lost their independent contact distances.");
    }

    public static void Recovery()
    {
        foreach (var input in new[] { new FlightInput { Mine = true }, new FlightInput { Assay = true } })
        {
            var vein = Equipped(Module.VeinSieve);
            Cut(vein, input);
            Check.That(vein.State.Progress.Assayed == 2 && vein.State.Progress.HandMined == 3 &&
                vein.Local.Rocks.Sum(r => r.TraceRemaining) == 0 && Total(vein) == 20, "Trace yield exceeded the deposit.");
            Check.Tick(vein, 90, input);
            Check.That(vein.State.Progress.Assayed == 2 && vein.State.Progress.HandMined >= 7 && Total(vein) == 20,
                "Depleted sieve failed to return to ordinary mining.");
        }
        var game = Equipped(Module.HaulBeam);
        var sample = new Flotsam { Position = new(705, 0), Units = 2, TicksLeft = 600 };
        game.Local.Flotsam.Add(sample);
        var pull = new FlightInput { Mine = true };
        var blockedBeams = new List<Signal>();
        Check.Tick(game, 4, pull, s => { if (s.Kind == NoticeKind.Beam) blockedBeams.Add(s); });
        Check.That(sample.Velocity == default && game.Local.Rocks[0].Body?.Scars.Count == 1, "Pulled through a solid.");
        Check.That(blockedBeams.Count > 0 && blockedBeams.All(s => s.Beam == BeamOutcome.RockCut),
            "The haul ray presented a pull behind a solid face.");
        game.Local.Rocks[0].Position = new(762, 0);
        Check.That(game.AimedRock() == null, "Haul beam advertised the rock behind the cargo.");
        var haul = new List<Signal>();
        Check.Tick(game, 8, pull, haul.Add);
        Check.That(sample.Velocity.X < 0 && game.Flagship.Cargo.Total == 0, "Haul beam skipped the approach.");
        Check.That(haul.Any(s => s.Kind == NoticeKind.Beam && s.Beam == BeamOutcome.CargoPull && s.To.X < 705) &&
            haul.All(s => s.Kind != NoticeKind.Collect), "A pull resembled a cut or reported premature intake.");
        var restricted = Campaign.Deserialize(game.Serialize());
        restricted.Flagship.Fit = restricted.Flagship.Fit with
        {
            CargoGear = new() { Reserve = Partition.Exclusive, Priority = Material.Ice }
        };
        var restrictedCollection = false;
        Check.Tick(restricted, 210, pull, s => restrictedCollection |= s.Kind == NoticeKind.Collect);
        Check.That(restricted.Flagship.Cargo.Total == 0 && restricted.Local.Flotsam.Single().Units == 2,
            "Haul beam bypassed the hold reservation.");
        Check.That(!restrictedCollection, "Rejected cargo triggered the collection cue.");
        var saved = Campaign.Deserialize(game.Serialize());
        for (var i = 0; i < 210 && game.Flagship.Cargo.Total == 0; i++)
        {
            game.Step(pull);
            saved.Step(pull);
        }
        Check.That(game.Flagship.Cargo.Total == 2 && game.Local.Flotsam.Count == 0 &&
            saved.Digest() == game.Digest(), "Reeled cargo failed to reach the intake across reload.");
        Check.That(game.Signals.Count(s => s.Kind == NoticeKind.Collect) == 1, "Accepted cargo lacked one collection cue.");
        Check.That(game.AimedRock() == game.Local.Rocks.Single(), "Beam did not reacquire the seam.");
        Cut(game, pull);
        Check.That(Total(game) == 22 && game.State.Progress.HandMined == 4, "Haul beam failed to resume cutting.");
    }

    public static void Prism()
    {
        var game = Equipped(Module.PrismDriver);
        game.Local.Rocks.Clear();
        game.Step(new() { Fire = true });
        var damage = game.State.Shots.Single().Damage;
        Check.Tick(game, 10);
        Check.That(game.State.Shots.Count == 1, "Prism opened early.");
        var saved = Campaign.Deserialize(game.Serialize());
        game.Step();
        saved.Step();
        var shots = game.State.Shots;
        Check.That(shots.Count == 3 && shots.Sum(s => s.Damage) == damage && shots.All(s => s.TicksLeft == 48) &&
            shots.Any(s => s.Velocity.Y > 0) && shots.Any(s => s.Velocity.Y < 0) &&
            saved.Digest() == game.Digest(), "Split changed damage, direction or timing after reload.");
        Check.Tick(game, 47);
        Check.That(shots.Count == 3, "Prism split twice or lost a branch.");
        game.Step();
        Check.That(shots.Count == 0, "Split extended lifetime.");
        var blocked = Equipped(Module.PrismDriver);
        blocked.Local.Rocks[0].Position = new(534, 0);
        blocked.Step(new() { Fire = true });
        Check.Tick(blocked, 14);
        Check.That(blocked.State.Shots.Count == 0 && blocked.Local.Rocks[0].Units < 20 && Total(blocked) == 20,
            "Intercepted prism still divided.");
    }

    private static (Campaign Game, Ship Other) Encounter(Module module, float shield)
    {
        var game = Equipped(module);
        Check.Park(game, Catalog.Home);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        var ship = game.Flagship;
        ship.Docked = false;
        ship.Position = new(440, 0);
        ship.Heading = 0;
        ship.Shield = 2;
        ship.ShieldDelay = 150;
        var other = new Ship
        {
            Id = new(game.State.NextShip++), Name = "Visitor", Banner = Banner.Cinder, Hull = Hull.Rig,
            Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.Standard, Position = new(520, 0),
            HitPoints = 90, Shield = shield, ShieldDelay = 150, FireCooldown = 150, Crew = 1,
            Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(other);
        return (game, other);
    }

    public static void Stasis()
    {
        var game = Equipped(Module.StasisOrb);
        var rock = game.Local.Rocks.Single();
        rock.Body = RockBody.Whole(rock);
        rock.Body.Velocity = new(30, 0);
        rock.Body.Spin = 1;
        game.Step(new() { Fire = true });
        var saved = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 23);
        Check.Tick(saved, 23);
        Check.That(rock.Body.Velocity.X is > 6 and < 8 && rock.Body.Spin is > .2f and < .25f &&
            rock.Units == 20 && game.Digest() == saved.Digest(), "Stasis chipped the rock or failed to slow it.");
        var loose = Equipped(Module.StasisOrb);
        loose.Local.Rocks.Clear();
        var sample = new Flotsam { Position = new(640, 0), Velocity = new(40, 0), Units = 2, TicksLeft = 600 };
        loose.Local.Flotsam.Add(sample);
        var drifting = Campaign.Deserialize(loose.Serialize());
        Check.Tick(drifting, 31);
        loose.Step(new() { Fire = true });
        Check.Tick(loose, 30);
        Check.That(Math.Abs(sample.Velocity.X / drifting.Local.Flotsam.Single().Velocity.X - .24f) < .001f && sample.Units == 2, "Stasis missed loose cargo.");
        var (traffic, other) = Encounter(Module.StasisOrb, 20);
        other.Velocity = new(60, 0);
        traffic.Step(new() { Fire = true });
        // Sample at contact, before the pilot can accelerate again.
        for (var i = 0; i < 15 && other.Shield == 20; i++) traffic.Step();
        Check.That(other.Shield < 20 && other.Velocity.Length() < 30, "Stasis did not slow the ship.");
    }

    public static void Leech()
    {
        foreach (var shield in new[] { 0, 5, 20 })
        {
            var (game, other) = Encounter(Module.ShieldLeech, shield);
            var ship = game.Flagship;
            if (shield == 20) ship.Shield = ship.MaximumShield - 1;
            var before = ship.Shield;
            game.Step(new() { Fire = true });
            Check.Tick(game, 7);
            Check.That(other.Shield < shield || other.HitPoints < 90, "Leech never made contact.");
            Check.That(ship.Shield == Math.Min(ship.MaximumShield, before + (shield - other.Shield) * .5f),
                "Leech gained shield from hull damage or exceeded its limit.");
        }
    }
}

using FarClaim.Core;
using System.Numerics;
using System.Text.Json.Nodes;

namespace FarClaim.Scenarios;

internal static partial class FractureScenarios
{
    private static Campaign Belt(int units = 20, int radius = 30)
    {
        var game = Campaign.New(41702);
        var ship = game.Flagship;
        ship.Position = new(440, 0);
        ship.Heading = 0;
        ship.Velocity = default;
        game.Local.Rocks.Clear();
        game.Local.Rocks.Add(new Rock
        {
            Position = new(600, 0), Grade = 2, Units = units, Id = new(1),
            Radius = radius, Scanned = true, TraceRemaining = 2
        });
        return game;
    }

    private static int Total(Campaign c) => c.Local.Rocks.Sum(r => r.Units) + c.Local.Flotsam.Sum(f => f.Units)
        + c.Flagship.Cargo.Total + c.State.Progress.Residue;

    // The beam has removed material from the face, whether or not a ton is free yet.
    // Spoil holds the cells bored out since the last whole-ton chip.
    private static bool Bored(Rock rock) => rock.Body != null && rock.Spoil > 0;

    // Step until the beam has freed exactly this many whole tons, one tick at a time.
    private static void Mined(Campaign game, FlightInput input, int tons)
    {
        for (int i = 0; i < 600 && game.State.Progress.HandMined < tons; i++)
        {
            // A narrow bore lets the beam pass through; keep it on the remaining face.
            var face = game.Local.Rocks.MaxBy(r => r.Units);
            game.Step(face == null ? input : input with { Aim = face.Shape.AimPoint(face.Position, game.Flagship.Position) });
        }
        Check.That(game.State.Progress.HandMined >= tons && game.State.Progress.HandMined <= tons + 1,
            $"Mined {game.State.Progress.HandMined} t, expected {tons}.");
    }

    private static void Cut(Campaign game, FlightInput input)
    {
        for (int i = 0; i < 100 && game.Local.Flotsam.Count == 0; i++) game.Step(input);
        Check.That(game.Local.Flotsam.Count > 0, "No solid separated.");
    }

    public static void Faces()
    {
        var game = Belt();
        var rock = game.Local.Rocks[0];
        var whole = RockBody.Whole(rock);
        var input = new FlightInput { Mine = true, Brake = true };
        Check.Tick(game, 4, input);
        var body = rock.Shape;
        game.Step(input);
        var first = game.Signals.Last(s => s.Kind == NoticeKind.Beam);
        var row = (int)body.Grid(first.To - rock.Position).Y;
        var edge = BitOperations.TrailingZeroCount(body.Rows[row]);
        var expected = rock.Position.X + (edge - body.Center.X) * body.Pitch;
        Check.That(Math.Abs(first.To.X - expected) < .2f, "Missed the surface.");
        // The beam removes the cells it reaches, before a whole ton is free, and
        // only on the face it touches: every bored cell lies on the near side.
        bool[] Removed()
        {
            var gone = new bool[RockBody.Size * RockBody.Size];
            for (var y = 0; y < RockBody.Size; y++)
            for (var x = 0; x < RockBody.Size; x++)
                gone[y * RockBody.Size + x] = whole.Solid(x, y) && !rock.Shape.Solid(x, y);
            return gone;
        }
        var near = Removed();
        Check.That(near.Any(g => g) && rock.Units == 20 && rock.Spoil > 0 && game.Local.Flotsam.Count == 0 &&
            near.Select((g, id) => (g, id)).Where(c => c.g).All(c => c.id % RockBody.Size < whole.Center.X),
            "The beam did not bore the face it touched.");
        game.Flagship.Position = new(600, -160);
        game.Flagship.Heading = MathF.PI / 2;
        Check.Tick(game, 6, input);
        var both = Removed();
        Check.That(rock.Units >= 19 && near.Select((g, id) => !g || both[id]).All(kept => kept) &&
            both.Select((g, id) => (g, id)).Any(c => c.g && c.id / RockBody.Size < whole.Center.Y - 4),
            "The second face did not start its own bore, or the first channel closed.");
        var saved = Campaign.Deserialize(game.Serialize());
        Cut(game, input);
        Cut(saved, input);
        var piece = game.Local.Flotsam.First();
        var bored = Removed();
        var chipInBore = true;
        for (var y = 0; y < RockBody.Size; y++)
        for (var x = 0; x < RockBody.Size; x++)
            if (piece.Body!.Solid(x, y)) chipInBore &= bored[y * RockBody.Size + x];
        Check.That(rock.Body!.Velocity.Y > 0 && piece.Velocity.Y < 0 && piece.Body != null && chipInBore &&
            rock.Units < 20 && Total(game) == 20, "The freed chip lost material or failed to recoil.");
        Check.That(game.Digest() == saved.Digest(), "Mid-cut reload changed which cells broke.");
        var again = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 90);
        Check.Tick(again, 90);
        Check.That(game.Digest() == again.Digest(), "Free piece did not resume.");
        var old = Belt().Serialize();
        var legacy = JsonNode.Parse(old)!;
        legacy["Version"] = 8;
        Check.That(Campaign.Deserialize(System.Text.Encoding.UTF8.GetBytes(legacy.ToJsonString())).AimedRock() != null,
            "Pre-fracture save did not open.");
        var invalid = JsonNode.Parse(game.Serialize())!;
        invalid["State"]!["Sectors"]![game.Local.Id.Value]!["Rocks"]![0]!["Body"]!["Rows"] = new JsonArray(0);
        try { Campaign.Deserialize(System.Text.Encoding.UTF8.GetBytes(invalid.ToJsonString())); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Accepted an invalid cell field.");
    }

    public static void MomentArm()
    {
        var initial = Belt().Serialize();
        var idle = Campaign.Deserialize(initial);
        Check.Tick(idle, 120);
        Check.That(idle.Local.Rocks.Single().Body == null && idle.Local.Flotsam.Count == 0,
            "The untouched control broke apart.");

        RockBody Strike(int height)
        {
            var game = Campaign.Deserialize(initial);
            game.Flagship.Position += new Vector2(0, height);
            game.Step(new() { Fire = true });
            Check.Tick(game, 20);
            Check.That(Total(game) == 20 && game.Local.Flotsam.Count > 0, "Impact did not liberate ore.");
            return game.Local.Rocks[0].Body!;
        }
        var above = Strike(-12);
        var below = Strike(12);
        Check.That(above.Spin > 0 && below.Spin < 0 && above.Center.Y > below.Center.Y &&
            !above.Rows.SequenceEqual(below.Rows), "Offset strikes failed to reverse the torque and shift the crater.");
    }

    public static void Split()
    {
        var game = Belt(16);
        game.Flagship.Fit = game.Flagship.Fit with { Beam = Module.DeepBeam, Core = Module.FluxCore };
        var original = RockBody.Whole(game.Local.Rocks[0]);
        var rocks = game.Local.Rocks;
        // A needle beam drives a narrow channel straight through. The rock splits
        // only once that channel severs it, and the beam then passes between.
        for (var i = 0; i < 100 && rocks.Count < 2; i++) game.Step(new() { Mine = true });
        Check.That(rocks.Count == 2 && rocks[0].Id != rocks[1].Id && rocks.All(r => r.Body != null && r.Units > 1) &&
            Total(game) == 16 && game.AimedRock() == null, $"Bore did not open a passage. {rocks.Count} bodies.");
        var channel = 0;
        for (var y = 0; y < RockBody.Size; y++)
        {
            var a = rocks[0].Body!.Rows[y];
            var b = rocks[1].Body!.Rows[y];
            var gone = original.Rows[y] & ~(a | b);
            Check.That((a & b) == 0 && ((a | b) & ~original.Rows[y]) == 0, "Duplicate or invented cell.");
            channel += BitOperations.PopCount(gone);
            for (var x = 0; x < RockBody.Size; x++)
                if ((gone & (1u << x)) != 0)
                    Check.That(Math.Abs(y + .5f - original.Center.Y) < 2.5f, "The bore wandered off the beam line.");
        }
        Check.That(channel is > 0 and < RockBody.Size * 2, $"The channel removed {channel} cells instead of a narrow bore.");
        var distance = Vector2.Distance(rocks[0].Position, rocks[1].Position);
        Check.Tick(game, 15);
        Check.That(Vector2.Distance(rocks[0].Position, rocks[1].Position) > distance, "Separated bodies remained fixed.");
        game.Flagship.Heading = MathF.Atan2(rocks[1].Position.Y, rocks[1].Position.X - game.Flagship.Position.X);
        Check.That(game.AimedRock() == rocks[1], "Could not retarget the broken piece.");
        Check.That(game.Digest() == Campaign.Deserialize(game.Serialize()).Digest(), "Daughter ID did not persist.");
    }

    public static void Contacts()
    {
        var game = Belt();
        var rock = game.Local.Rocks[0];
        game.Flagship.Position = new(555, 0);
        game.Flagship.Cargo = new(Ore: 15);
        game.Flagship.Velocity = new(330, 0);
        for (var t = 0; t < 8 && rock.Body == null; t++) game.Step();
        Check.That(rock.Body is { Velocity.X: > 0 } && rock.Units < 20 && Total(game) == 35 &&
            game.Flagship.Shield < game.Flagship.MaximumShield, "Ship and ore did not exchange an impact.");

        // Fly inside a U-shaped remnant. The nearest wall is left of the pilot,
        // while the rock's centre of mass lies below and to the right.
        game = Belt();
        rock = game.Local.Rocks[0];
        var wall = rock.Body = new RockBody
        {
            Pitch = 2.4f, Source = rock.Id.Value,
            Rows = Enumerable.Range(0, RockBody.Size).Select(y =>
                y >= 22 ? (1u << RockBody.Size) - 1 : 7u | (7u << 22)).ToArray()
        };
        game.Flagship.Cargo = new(Ore: game.Flagship.Capacity);
        var initial = Total(game);
        game.Flagship.Position = rock.Position + wall.Offset(new(9, 6.5f));
        game.Flagship.Velocity = new(-330, 0);
        game.Step();
        Check.That(game.Local.Flotsam.Any(f => f.Body?.Solid(2, 6) == true) && Total(game) == initial,
            $"Inside collision missed the contact cell. {rock.Units} t remain, {game.Local.Flotsam.Count} chips, velocity {game.Flagship.Velocity}.");

        game = Belt();
        var a = game.Local.Rocks[0];
        a.Body = RockBody.Whole(a);
        a.Body.Velocity = new(86, 0);
        var b = new Rock { Id = new(2), Grade = 2, Position = new(670, 12), Radius = 30, Units = 20 };
        game.Local.Rocks.Add(b);
        Check.Tick(game, 18);
        Check.That(b.Body is { Velocity.X: > 0 } && Math.Abs(b.Body.Velocity.X + a.Body.Velocity.X - 86) < .01f,
            "Body pair failed to transfer momentum.");
    }

    public static void Cover()
    {
        foreach (var gun in new[] { Module.Coilgun, Module.ArcLance, Module.Scattergun })
        {
            var game = Belt();
            game.Flagship.Fit = game.Flagship.Fit with { Gun = gun, Core = Module.FluxCore };
            game.Flagship.Position += new Vector2(0, 9);
            game.Step(new() { Fire = true });
            Check.That(game.State.Shots.Count == (gun == Module.Scattergun ? 3 : 1) &&
                game.State.Shots.All(p => p.Emitter == gun), "In-flight impact profile not captured.");
            var copy = Campaign.Deserialize(game.Serialize());
            Check.Tick(game, 20);
            Check.Tick(copy, 20);
            var rock = game.Local.Rocks[0];
            Check.That(game.Digest() == copy.Digest() && rock.Body is { Velocity.X: > 0 } && rock.Body.Spin != 0 &&
                rock.Units < 20 && Total(game) == 20 && game.State.Progress.HandMined == 0,
                $"No physical reaction for {gun}.");
        }
        var sweep = Belt();
        sweep.State.Shots.Add(new Projectile
        {
            Owner = sweep.Flagship.Id, Banner = Banner.Freehold, Position = new(490, 0),
            Velocity = new(13000, 0), Damage = 24, TicksLeft = 3
        });
        sweep.Step();
        Check.That(sweep.State.Shots.Count == 0 && sweep.Local.Rocks[0].Units < 20, "Fast shot tunneled through ore.");
        sweep = Belt();
        var cargo = new Flotsam { Position = new(550, 0), Units = 2, TicksLeft = 600 };
        sweep.Local.Flotsam.Add(cargo);
        sweep.Flagship.Fit = sweep.Flagship.Fit with { Tune = new() { Collector = Tractor.Heavy } };
        sweep.Step(new() { Fire = true });
        Check.Tick(sweep, 10);
        Check.That(cargo.Velocity.X > 0 && sweep.Local.Rocks[0].Body == null, "Nearest cargo was ignored.");
    }

    public static void Tools()
    {
        var shapes = new HashSet<string>();
        foreach (var module in new[] { Module.StarterBeam, Module.SplitBeam, Module.DeepBeam })
        {
            var game = Belt();
            game.Flagship.Fit = game.Flagship.Fit with { Beam = module, Core = Module.FluxCore };
            Cut(game, new() { Mine = true });
            Check.That(shapes.Add(string.Join(",", game.Local.Flotsam[0].Body!.Rows)) && Total(game) == 20,
                "Tool changed only timing.");
        }
        var clear = Belt(16, 19);
        clear.Flagship.Position = new(545, 0);
        var sample = new Flotsam { Position = new(647, 0), Units = 1, TicksLeft = 600 };
        clear.Local.Flotsam.Add(sample);
        clear.Step();
        Check.That(sample.Velocity == default, "Tractor crossed a solid seam.");
        clear.Flagship.Fit = clear.Flagship.Fit with { Beam = Module.DeepBeam, Core = Module.FluxCore };
        for (int i = 0; i < 75 && clear.Local.Rocks.Count == 1; i++) clear.Step(new() { Mine = true });
        Check.Tick(clear, 3);
        Check.That(sample.Velocity.X < 0 && Total(clear) == 17, "Opened channel still blocked the tractor.");
    }

    public static void Anchor()
    {
        static Campaign FromAnchor(Campaign game, bool move)
        {
            if (move)
            {
                game.Flagship.Position = new(600, -160);
                game.Flagship.Heading = MathF.PI / 2;
            }
            for (var i = 0; i < 230 && game.State.Progress.CoresSplit == 0; i++)
                game.Step(new() { Pulse = true, Brake = true });
            Check.That(game.State.Progress.CoresSplit == 1 && Total(game) == 20 &&
                game.Local.Rocks.All(r => r.AnchorCell == null), "Pulse left a stale notch or lost material.");
            return game;
        }
        var game = Belt();
        for (var i = 0; i < 220 && game.Local.Rocks[0].NotchTicks < Campaign.SplitTicks / 2; i++)
            game.Step(new() { Pulse = true, Brake = true });
        Check.That(game.Local.Rocks[0].AnchorCell != null, "No physical anchor retained.");
        var same = FromAnchor(Campaign.Deserialize(game.Serialize()), false);
        var shifted = FromAnchor(game, true);
        var cap = same.Local.Flotsam.First(f => f.Body != null).Body!;
        var fault = shifted.Local.Flotsam.First(f => f.Body != null).Body!;
        Check.That(!cap.Rows.SequenceEqual(fault.Rows), "A second entry point repeated the original cut.");
    }

    public static void CutterInterlocks()
    {
        foreach (var input in new FlightInput[] { new() { Mine = true }, new() { Strip = true }, new() { Assay = true } })
        {
            var game = Belt();
            var ship = game.Flagship;
            ship.Cargo = new(Ore: ship.Capacity);
            Check.That(game.AimedRock() != null, "Full cargo should not hide a target.");
            game.Step(input);
            Check.That(ship.Heat == 0 && game.Local.Rocks[0].Body == null &&
                !game.Signals.Any(s => s.Kind == NoticeKind.Beam), "A full hold still powered the cutter.");
            ship.Cargo = new(Ore: ship.Capacity - 1);
            game.Step(input);
            Check.That(game.Signals.Any(s => s.Kind == NoticeKind.Beam) && game.Local.Rocks[0].Fracture > 0,
                "The cutter did not rearm with spare capacity.");
        }

        var bank = Belt(radius: 42);
        var pilot = bank.Flagship;
        pilot.Hull = Hull.Dredger;
        pilot.Fit = Catalog.DefaultFit(pilot.Hull);
        pilot.Crew = pilot.RequiredCrew;
        var seam = bank.Local.Rocks[0];
        Check.That(bank.CutterAim() == (seam, 3, 3) && bank.CutterAim(true) == (seam, 1, 1),
            "Dredger lock failed to switch from parallel to centered.");
        bank.Local.Flotsam.Add(new() { Position = new(520, 0), Units = 3, TicksLeft = 600 });
        bank.Step(new() { Mine = true });
        Check.That(bank.Signals.Count(s => s.Beam == BeamOutcome.RockCut) == 3,
            "Returning chips masked a focused lane.");
        pilot.Fit = pilot.Fit with { Beam = Module.HaulBeam };
        bank.ClearSignals();
        Check.That(bank.AimedRock() == null && bank.AimedRock(true) == seam,
            "Haul did not distinguish loose cargo from an assay target.");
        bank.Step(new() { Mine = true });
        Check.That(bank.Signals.Single(s => s.Kind == NoticeKind.Beam).Beam == BeamOutcome.CargoPull,
            "Haul contact disagreed with sight.");
        bank.ClearSignals();
        bank.Step(new() { Assay = true });
        Check.That(bank.Signals.Single(s => s.Kind == NoticeKind.Beam).Beam == BeamOutcome.PrecisionCut,
            "Centered assay did not reach the trace seam.");
    }

    public static void Interception()
    {
        var game = Belt();
        var ship = game.Flagship;
        var other = new Ship
        {
            Id = new(game.State.NextShip++), Name = "Surveyor", Banner = Banner.Freehold, Hull = Hull.Rig,
            Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.Standard, Position = new(520, 0),
            HitPoints = 90, Shield = 20, Crew = 1, Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(other);
        var baseline = Campaign.Deserialize(game.Serialize());
        Check.That(game.AimedRock() == null, "Cutter sight passed through traffic.");
        game.Step(new() { Mine = true });
        baseline.Step();
        var control = baseline.Find(other.Id)!;
        Check.That(other.Velocity.X > control.Velocity.X && other.Heat > control.Heat && game.Local.Rocks[0].Body == null,
            "Cutter missed the hull or heated the rock behind it.");
        var blockedRay = game.Signals.Single(s => s.Kind == NoticeKind.Beam);
        Check.That(blockedRay.Beam == BeamOutcome.HullStop && blockedRay.To.X < other.Position.X,
            "A hull stop was presented as mining or passed through the blocker.");
        game.ClearSignals();
        game.State.Ships.Remove(other);
        var chunk = new Flotsam { Position = new(653, 0), Units = 4, TicksLeft = 600 };
        game.Local.Flotsam.Add(chunk);
        game.Step(new() { Mine = true });
        Check.That(chunk.Velocity.X == 0, "A cutter moved cargo behind cover.");
        Check.That(game.Signals.Single(s => s.Kind == NoticeKind.Beam).Beam == BeamOutcome.RockCut,
            "The cutter reported loose cargo when the face intercepted it.");
        game.ClearSignals();
        game.Local.Rocks.Clear();
        game.Step(new() { Mine = true });
        Check.That(chunk.Velocity.X > 0, "Unfocused cutter failed to move loose cargo.");
        Check.That(game.Signals.Single(s => s.Kind == NoticeKind.Beam).Beam == BeamOutcome.CargoPush,
            "The unfocused cutter misidentified the displaced cargo.");
        Check.That(ship.Cargo.Total == 0, "Out-of-range collection.");
    }

    public static void Shapes()
    {
        var game = Campaign.New(41702);
        var shapes = new HashSet<string>();
        foreach (var rock in game.Local.Rocks)
        {
            var body = rock.Shape;
            Check.That(body.Extent <= rock.Radius + .001f && body.Count > 0 && body.Count < 489 &&
                body.Rows.SequenceEqual(RockBody.Whole(rock).Rows), "Unstable shape or invalid placement radius.");
            shapes.Add(string.Join(",", body.Rows));
            rock.Body = body;
        }
        Check.That(shapes.Count == game.Local.Rocks.Count, "Repeated silhouette in the opening belt.");
        Check.That(game.Digest() == Campaign.Deserialize(game.Serialize()).Digest(), "Intact body reload failed.");

        // A change in centroid or measured radius cannot move the existing cloud
        // instantaneously. Track the same six one-ton withdrawals on different ice.
        foreach (var id in new[] { 1, 3, 6, 11, 16, 22, 27, 31 })
        {
            var run = Belt(18);
            var ice = run.Local.Rocks.Single();
            ice.Id = new(id);
            ice.Material = Material.Ice;
            run.Flagship.Position = run.CloudFix(ice).Position;
            for (int tick = 0; tick < 360; tick++)
            {
                var fix = run.CloudFix(ice);
                run.Step(run.Guide(new() { Skim = true }, fix, Maneuver.Approach, 0));
                var error = Vector2.Distance(fix.Position + fix.Velocity * Campaign.StepTime, run.VaporCenter(ice));
                Check.That(error < .05f, $"Skim target jumped by {error} at tick {tick} on {id}.");
                if (tick == 182)
                {
                    run = Campaign.Deserialize(run.Serialize());
                    ice = run.Local.Rocks.Single(r => r.Id.Value == id);
                }
            }
            Check.That(run.State.Progress.Condensed == 6 && run.MotionAt(run.CloudFix(ice), 0).Distance < 5 &&
                Total(run) == 18, $"Failed to track or account for ice {id}.");
        }
    }

    public static void FlyThrough()
    {
        var pilot = new OutcropFlight();
        var game = pilot.Game;
        var total = pilot.Parent.Units;
        var clearance = float.PositiveInfinity;
        var between = false;
        Campaign? resumed = null;
        int[] preview = [];
        var balances = new Dictionary<RockId, int>();
        for (var tick = 0; tick < 1800; tick++)
        {
            var input = pilot.Input(tick);
            var previous = game.State.Progress.HandMined;
            if (pilot.Parent.NotchTicks == Campaign.SplitTicks - 1)
                preview = game.ResonanceTrace(pilot.Parent).ToArray();
            var target = input.Mine ? game.AimedRock() : null;
            var before = target?.Units;
            game.Step(input);
            resumed?.Step(input);
            game.ClearSignals();
            resumed?.ClearSignals();
            if (pilot.Split != 0 && game.State.Progress.HandMined > previous)
            {
                Check.That(target != null && target == pilot.Parts[pilot.Mined] && target.Units < before &&
                    pilot.Parts.All(r => r == target || r.Units == balances[r.Id]),
                    "An independent cut depleted the wrong remnant.");
                balances[target!.Id] = target.Units;
            }
            pilot.Observe(tick, previous);
            if (pilot.Split == 0) continue;
            if (tick == pilot.Split)
            {
                // The cohesion field (note 28) decides where the outcrop yields; seed 41731
                // now separates three remnants instead of four. Each must still be cut on its own.
                Check.That(pilot.Parts.Length >= 3 && pilot.Parts.Select(r => r.Id).Distinct().Count() == pilot.Parts.Length &&
                    pilot.Parts.All(r => r.Units > 0) && game.Local.Flotsam.Count(f => f.Body != null) > 1,
                    "Resonance failed to free independent bodies and chips.");
                balances = pilot.Parts.ToDictionary(r => r.Id, r => r.Units);
                Check.That(preview.Length > 0 && preview.All(id => game.Local.Flotsam.Count(f =>
                    f.Body?.Solid(id % RockBody.Size, id / RockBody.Size) == true) == 1),
                    "Visible fracture diverged from the cells that came free.");
                resumed = Campaign.Deserialize(game.Serialize());
            }
            var remaining = game.Local.Rocks.Where(r => r.Body?.Source == pilot.Parent.Id.Value).Sum(r => r.Units);
            Check.That(remaining + game.State.Progress.HandMined == total, "Resonator duplicated or lost ore.");
            if (tick - pilot.Split > 360) continue;
            var ship = game.Flagship;
            var pos = ship.Position - pilot.Origin;
            if (Math.Abs(pos.X) < 5 && Math.Abs(pos.Y) < 5)
                between = pilot.Parts.Any(r => r.Position.Y < ship.Position.Y) && pilot.Parts.Any(r => r.Position.Y > ship.Position.Y);
            foreach (var part in pilot.Parts)
            {
                var body = part.Shape;
                var grid = body.Grid(ship.Position - part.Position);
                for (int y = 0; y < RockBody.Size; y++)
                for (int x = 0; x < RockBody.Size; x++)
                {
                    if (!body.Solid(x, y)) continue;
                    var corner = new Vector2(x, y);
                    var d = Vector2.Distance(grid, Vector2.Clamp(grid, corner, corner + Vector2.One));
                    clearance = Math.Min(clearance, body.Pitch * d);
                }
            }
        }
        Check.That(between && clearance > 12 && game.Flagship.Position.X > pilot.Origin.X + 92 &&
            pilot.Mined == pilot.Parts.Length && game.Digest() == resumed?.Digest(), "Passage, remnant mining or reload diverged.");
        Console.WriteLine($"  {total} t outcrop, {pilot.Mined} independent cuts, minimum hull clearance {clearance - 12:F1} u.");
    }

    public static void Stress()
    {
        // Fire through a crowded belt, then run with a full hold so every fragment
        // must stay in the world. Repeatedly reload a second copy through the cuts.
        var game = Belt();
        var sector = game.Local;
        game.Flagship.Cargo = new(Ore: game.Flagship.Capacity);
        for (var i = 1; i < 38; i++)
            sector.Rocks.Add(new Rock
            {
                Id = new(game.State.NextRock++), Position = new(600 + i % 6 * 88, i / 6 * 92), Radius = 32, Grade = 2,
                Units = 16, Scanned = true, Material = (Material)(i % 3)
            });
        var expected = Total(game);
        for (var i = 0; i < 148; i++)
            game.State.Shots.Add(new Projectile
            {
                Owner = game.Flagship.Id, Banner = Banner.Freehold, Position = new(480, i % 7 * 92 + i % 17 - 8),
                Velocity = new(1000 + i, 0), Damage = 22, TicksLeft = 48, Emitter = (Module)((int)Module.Coilgun + i % 3)
            });
        var copy = Campaign.Deserialize(game.Serialize());
        for (int tick = 0; tick < 105; tick++)
        {
            game.Step();
            copy.Step();
            game.ClearSignals();
            copy.ClearSignals();
            if (tick % 13 == 0) copy = Campaign.Deserialize(copy.Serialize());
            Check.That(Total(game) == expected && sector.Rocks.Count <= 38 && sector.Flotsam.Count <= 190,
                $"Crowded belt lost mass or exceeded capacity at {tick}.");
        }
        Check.That(game.Digest() == copy.Digest() && sector.Flotsam.Count > 10 &&
            sector.Rocks.All(r => float.IsFinite(r.Position.X + r.Position.Y)), "Impact replay diverged.");
    }
}

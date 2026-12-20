using System.Numerics;
using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class MiningOperationsScenarios
{
    public static void Run()
    {
        Compression();
        SurfaceBin();
        IndustrialFlight();
        RotatingDrift();
        RoundedDriftClearance();
        ThinFaceSweep();
        BeamClearance();
        OpenPocket();
        FragmentAssays();
    }

    private static void Compression()
    {
        var game = Campaign.Legacy();
        game.Flagship.Docked = false;
        game.Flagship.Cargo = new(Ore: 6, Ice: 6, Silica: 6);
        var payload = game.Flagship.Payload;
        foreach (var feed in new[] { Material.Ore, Material.Ice, Material.Silica })
            Check.Give(game, new PressOre(feed));
        game = Campaign.Deserialize(game.Serialize());
        Check.That(game.Flagship.Packed == new Load(Ore: 4, Ice: 4, Silica: 4) &&
            game.Flagship.Payload == payload, "Compression did not persist three pallets with unchanged mass.");
        Check.Give(game, new PressOre(Material.Ice, Unpack: true));
        Check.That(game.Flagship.Packed == new Load(Ore: 4, Silica: 4) && game.Flagship.Cargo.Ice == 6 &&
            game.Flagship.Payload == payload, "Unpacking disturbed other pallets or lost cargo.");
    }

    private static void SurfaceBin()
    {
        var game = Campaign.Legacy();
        var at = Catalog.Home;
        game.Of(Banner.Freehold).Credits = 1000;
        Check.Give(game, new InstallMoonDrill(at));
        Check.Give(game, new SetDrillSurfaceMode(at, true));
        var ore = Catalog.Sector(at).Ore;
        var depot = game.Local.Port!.Stock[ore];
        for (var cycle = 1; cycle <= 5; cycle++)
        {
            game.State.Tick = cycle * 5 * Campaign.TicksPerSecond;
            game.StepStrategicDiplomacyAndMarkets();
        }
        Check.That(game.Local.DrillSurfaceStock == Campaign.DrillBinCapacity && game.Local.Port!.Stock[ore] == depot,
            "Surface production overflowed or leaked into the depot.");
        game = Campaign.Deserialize(game.Serialize());
        var pickup = new CollectDrillStock(at);
        game.Flagship.Position = new(1300, 0);
        Check.That(!game.Execute(pickup).Ok, "Surface collection ignored approach distance.");
        game.Flagship.Docked = false;
        game.Flagship.Position = Campaign.DrillWellhead(at);
        game.Flagship.Velocity = Vector2.Zero;
        game.Flagship.Cargo = new(Ore: game.Flagship.Capacity - 3);
        Check.Give(game, pickup);
        Check.That(game.Flagship.Cargo.Total == game.Flagship.Capacity &&
            game.Local.DrillSurfaceStock == Campaign.DrillBinCapacity - 3, "Partial pickup did not conserve the bin.");
        Check.Give(game, new SetDrillSurfaceMode(at, false));
        game.State.Tick += 5 * Campaign.TicksPerSecond;
        game.StepStrategicDiplomacyAndMarkets();
        Check.That(game.Local.Port!.Stock[ore] == depot + 3 &&
            game.Local.DrillSurfaceStock == Campaign.DrillBinCapacity - 3, "Restoring depot feed drained the existing bin.");
    }

    private static void IndustrialFlight()
    {
        var game = Campaign.Legacy();
        game.Local.Rocks.Clear();
        var ship = game.Flagship;
        ship.Docked = false;
        ship.Position = new(105, 0);
        ship.Velocity = Vector2.Zero;
        var freight = new Flotsam
        {
            Material = Material.Ore, Units = 8, Position = ship.Position + new Vector2(-60, 0), TicksLeft = 300
        };
        game.Local.Flotsam.Add(freight);
        var turn = new FlightInput { Turn = 1 };
        var normal = Campaign.Deserialize(game.Serialize());
        Check.Give(game, new ToggleStowedTools());
        Check.That(!game.Execute(new ToggleStowedTools()).Ok && !game.Execute(new ToggleTowAnchor()).Ok,
            "Stowing allowed immediate deployment or a tow anchor.");
        Check.Tick(game, 15, turn);
        Check.Tick(normal, 15, turn);
        Check.That(ship.TurnSpeed > normal.Flagship.TurnSpeed, "Stowed equipment did not improve turn authority.");
        Check.Tick(game, 75);
        Check.Give(game, new ToggleStowedTools());
        ship.Velocity = Vector2.Zero;
        ship.Position = new(105, 0);
        freight.Position = new(45, 0);
        Check.Give(game, new ToggleTowAnchor());
        game = Campaign.Deserialize(game.Serialize());
        Check.That(game.TowedCargo is { Units: 8 }, "Tow state was lost across a save.");
        var depot = game.Local.Port!.Stock.Ore;
        var delivered = game.State.Progress.Delivered;
        Check.Give(game, new Dock());
        Check.That(game.TowedCargo == null && game.Local.Port.Stock.Ore == depot + 8 &&
            game.State.Progress.Delivered == delivered + 8, "Docking failed to account for the external payload.");
    }

    private static void RotatingDrift()
    {
        var game = Campaign.Legacy();
        var rock = game.Local.Rocks[0];
        game.Local.Rocks.Clear();
        game.Local.Rocks.Add(rock);
        rock.Position = new(650, 0);
        var rows = new uint[RockBody.Size];
        rows[12] = (1u << 23) - 1;
        var body = rock.Body = new() { Rows = rows, Pitch = 4, Source = rock.Id.Value };
        game.Flagship.Docked = false;
        game.Flagship.Position = rock.Position + new Vector2(-10, 38);
        game.Flagship.Velocity = new(10, 0);
        Check.That(game.PredictDrift().Contact == null, "Unspun chipped rock blocked a clear drift.");
        body.Spin = 1.4f;
        Check.That(game.PredictDrift().Contact == rock.Id, "Rotating rock swept the course without a warning.");
    }

    private static void ThinFaceSweep()
    {
        var game = Campaign.Legacy();
        var rock = game.Local.Rocks[0];
        game.Local.Rocks.Clear();
        game.Local.Rocks.Add(rock);
        rock.Position = new(650, 0);
        var rows = new uint[RockBody.Size];
        for (var y = 5; y < 20; y++) rows[y] = 1u << 12;
        rock.Body = new() { Rows = rows, Pitch = 1, Source = rock.Id.Value };
        game.Flagship.Position = new(200, 0);
        var cargo = new Flotsam
        {
            Material = Material.Ore, Units = 2, Position = new(635, 0), Velocity = new(1800, 0), TicksLeft = 60
        };
        game.Local.Flotsam.Add(cargo);
        game.Step();
        Check.That(cargo.Position.X < rock.Position.X && cargo.Velocity.X < 0 && cargo.Units == 2,
            "Fast cargo tunneled through a thin face.");
    }

    private static void RoundedDriftClearance()
    {
        var game = Campaign.Legacy();
        var rock = game.Local.Rocks[0];
        game.Local.Rocks.Clear();
        game.Local.Rocks.Add(rock);
        rock.Position = new(650, 0);
        var rows = new uint[RockBody.Size];
        rows[12] = 1u << 12;
        rock.Body = new() { Rows = rows, Pitch = 10, Source = rock.Id.Value };
        game.Flagship.Docked = false;
        game.Flagship.Position = rock.Position + new Vector2(-16, 16);
        game.Flagship.Velocity = new(0, 10);
        Check.That(game.PredictDrift().Contact == null, "The square around a rock corner produced a false hull warning.");
        game.Flagship.Velocity = new(10, -10);
        var track = game.PredictDrift();
        Check.That(track.Contact == rock.Id && track.ImpactIn is > .24f and < .27f,
            "The circular hull prediction missed the actual corner intersection.");
    }

    private static void BeamClearance()
    {
        var game = Campaign.Legacy();
        var rocks = game.Local.Rocks.Take(3).ToArray();
        game.Local.Rocks.Clear();
        game.Local.Rocks.AddRange(rocks);
        for (var i = 0; i < 2; i++)
        {
            var bank = rocks[i];
            var rows = new uint[RockBody.Size];
            rows[11] = rows[12] = (1u << 23) - 1;
            bank.Position = new(600, i == 0 ? -14.5f : 14.5f);
            bank.Body = new() { Rows = rows, Pitch = 4, Source = bank.Id.Value };
        }
        var target = rocks[2];
        target.Position = new(710, 0);
        var ship = game.Flagship;
        ship.Docked = false;
        ship.Heading = 0;
        ship.Position = new(485, 0);
        ship.Velocity = new(90, 0);
        Check.That(game.AimedRock() == target, "An open slit blocked the beam through to the rear target.");
        Check.That(game.PredictDrift().Contact is { } contact && rocks[..2].Any(bank => bank.Id == contact),
            "A slit narrower than the deployed hull reported clear.");
        Check.Give(game, new ToggleStowedTools());
        Check.That(game.PredictDrift().Contact == target.Id,
            "Folded equipment did not clear the narrow slit to the rear target.");
        Check.Tick(game, 100);
        Check.That(ship.Position.X > 615, "The folded ship failed to fly through the slit.");
    }

    private static void OpenPocket()
    {
        var game = Campaign.Legacy();
        var rock = game.Local.Rocks[0];
        game.Local.Rocks.Clear();
        game.Local.Rocks.Add(rock);
        rock.Position = new(600, 0);
        rock.Units = 20;
        rock.Scanned = true;
        var rim = ((1u << 17) - 1) << 4;
        var rows = new uint[RockBody.Size];
        rows[4] = rows[20] = rim;
        for (var y = 5; y < 20; y++) rows[y] = (1u << 4) | (1u << 20);
        rock.Body = new() { Rows = rows, Pitch = 4, Source = rock.Id.Value };
        var ship = game.Flagship;
        ship.Docked = false;
        ship.Heading = 0;
        ship.Position = new(440, 0);
        ship.Velocity = Vector2.Zero;
        ship.Fit = ship.Fit with { Beam = Module.DeepBeam, Core = Module.FluxCore };
        bool FacedPocket()
        {
            var body = rock.Shape;
            var pocket = rock.Position + body.Offset(new(12.5f, 12.5f));
            var axis = Vector2.Normalize(pocket - ship.Position);
            return body.Cast(ship.Position - rock.Position, axis, Vector2.Distance(ship.Position, pocket), out _, out _);
        }
        Check.That(FacedPocket(), "The closed pocket already admitted a ray.");
        // A needle beam bores straight through the near wall. It opens the pocket
        // without first having to free tons of the rim around the contact.
        for (var tick = 0; tick < 100 && FacedPocket(); tick++)
            game.Step(new() { Mine = true, Brake = true });
        Check.That(!FacedPocket() && game.Local.Rocks.Where(r => r.Body?.Source == rock.Id.Value).Sum(r => r.Units) >= 18,
            "A directed cut did not open the pocket's front face.");
    }

    private static void FragmentAssays()
    {
        var game = Campaign.Legacy();
        game.Local.Rocks.Clear();
        game.Local.Rocks.Add(new()
        {
            Id = new(1), Position = new(600, 0), Radius = 30, Grade = 2, Units = 16, Scanned = true, TraceRemaining = 2
        });
        var ship = game.Flagship;
        ship.Docked = false;
        ship.Heading = 0;
        ship.Position = new(440, 0);
        ship.Velocity = Vector2.Zero;
        ship.Fit = ship.Fit with { Beam = Module.DeepBeam, Core = Module.FluxCore };
        for (var tick = 0; tick < 100 && game.State.Progress.HandMined == 0; tick++)
            game.Step(new() { Mine = true, Brake = true });

        game = Campaign.Deserialize(game.Serialize());
        var remnants = game.Local.Rocks.OrderBy(r => r.Id.Value).ToArray();
        Check.That(remnants.Length == 2 && remnants.All(r => r.Scanned && r.TraceRemaining == 1),
            "The independently surveyed daughters did not retain their trace after reload.");
        ship = game.Flagship;
        var first = remnants[0];
        var second = remnants[1];
        ship.Position = first.Position + Vector2.UnitY * MathF.CopySign(80, first.Position.Y - second.Position.Y);
        ship.Velocity = first.Body!.Velocity;
        ship.Heading = Campaign.Angle(first.Body.AimPoint(first.Position, ship.Position) - ship.Position);
        for (var tick = 0; tick < 100 && game.State.Progress.Assayed == 0; tick++)
        {
            var point = first.Shape.AimPoint(first.Position, ship.Position);
            game.Step(new() { Aim = point, Brake = true, Assay = game.AimedRock() == first });
        }
        Check.That(first.TraceRemaining == 0 && second.TraceRemaining == 1 && game.State.Progress.Assayed == 1,
            "Assaying the first remnant consumed trace from another body.");
    }
}

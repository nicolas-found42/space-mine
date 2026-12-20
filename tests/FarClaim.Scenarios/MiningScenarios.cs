using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class MiningScenarios
{
    public static void DepotRoom()
    {
        var game = Campaign.Legacy();
        var port = game.Local.Port!;
        var sector = Catalog.Home;
        game.Of(Banner.Freehold).Credits = 1000;
        Check.Give(game, new InstallMoonDrill(sector));
        game.State.Tick = 5 * Campaign.TicksPerSecond;
        game.State.Tender = new(game.Flagship.Id, sector, LaunchBay.Pod, Material.Ice, 12, default, 0, 600);
        port.Stock = new(Ore: port.WarehouseCapacity - 13);
        game.StepStrategicDiplomacyAndMarkets();
        Check.That(game.AvailableCapacity(sector, false) == 0 && port.Stock.Total == port.WarehouseCapacity - 12,
            "Moon drill must fill the last free ton without stealing inbound space.");
        game.State.Progress.Won = true;
        game.Endgame.Megastructures.Add(new() { Sector = sector, Kind = MegastructureKind.DeepCoreStripper, Stage = 3 });
        game.StepEndgameCrisisAndMegastructures();
        Check.World(game);
        game.State.Tender = null;
        game.StepEndgameCrisisAndMegastructures();
        Check.That(port.Stock.Total == port.WarehouseCapacity && port.Stock.Ice == 4, "Unblocked core batch failed.");
    }

    private static Campaign Face(int grade = 2)
    {
        var game = Campaign.Legacy();
        var ship = game.Flagship;
        ship.Position = new(600, 0);
        ship.Heading = 0;
        ship.Velocity = default;
        var rock = game.Local.Rocks[0];
        game.Local.Rocks.Clear();
        rock.Position = new(750, 0);
        rock.Grade = grade;
        rock.Scanned = true;
        rock.TraceRemaining = 2;
        game.Local.Rocks.Add(rock);
        return game;
    }

    public static void Core()
    {
        var pulse = new FlightInput { Pulse = true, Brake = true };
        var strip = new FlightInput { Strip = true };
        Check.That(!pulse.IsIdle() && !strip.IsIdle(), "Mining controls reported idle.");
        for (var grade = 1; grade <= 4; grade++)
        {
            var game = Face(grade);
            var rock = game.Local.Rocks.Single();
            var tons = Campaign.CoreYield(rock);
            for (var i = 0; i < 300 && rock.NotchTicks < 50; i++) game.Step(pulse);
            Check.That(rock.NotchTicks == 50 && rock.Units == 20, "First anchor skipped or consumed the core.");
            var resume = Campaign.Deserialize(game.Serialize());
            Check.Tick(resume, 40, pulse);
            Check.Tick(game, 40, pulse);
            // The cohesion field can leave a one-ton island beside the remnant; count every remnant.
            Check.That(game.Digest() == resume.Digest() && game.Local.Rocks.Sum(r => r.Units) == 20 - tons && rock.Radius < 30 &&
                game.State.Progress.CoresSplit == 1 && game.State.Progress.Assayed == 2 &&
                game.Local.Flotsam.Sum(x => x.Units) + game.Flagship.Cargo.Total == tons, "Core split diverged or leaked mass.");
            // Track each moving remnant rather than holding the cutter on the original centre.
            for (var tick = 0; tick < 900 && game.Local.Rocks.Count > 0; tick++)
                game.Step(new() { Mine = true, Aim = game.Local.Rocks[0].Shape.AimPoint(game.Local.Rocks[0].Position, game.Flagship.Position) });
            Check.That(game.Local.Rocks.Count == 0 && game.State.Progress.HandMined == 20, "Core remnant could not be recovered.");
        }
        var hot = Face(4);
        Check.Tick(hot, 145, pulse with { Brake = false });
        Check.That(hot.State.Progress.Residue == 4 && hot.Local.Rocks.Single().Units == 16 &&
            hot.State.Progress.HandMined == 0, "Overcharge did not vent exactly once.");
        // A strip head wastes three tons of every ten it lifts from the face.
        var sweep = Face();
        int Left() => sweep.Local.Rocks.Sum(r => r.Units);
        for (var tick = 0; tick < 600 && Left() > 10; tick++)
        {
            var face = sweep.Local.Rocks.MaxBy(r => r.Units)!;
            sweep.Step(strip with { Aim = face.Shape.AimPoint(face.Position, sweep.Flagship.Position) });
        }
        Check.That(sweep.State.Progress.Residue == 3 && sweep.State.Progress.HandMined + sweep.State.Progress.Residue == 20 - Left() &&
            Left() is <= 10 and >= 8, $"Strip cut failed to account for tailings. {sweep.State.Progress.Residue} residue, {sweep.State.Progress.HandMined} mined, {Left()} left.");
        var blind = Face();
        blind.Local.Rocks.Single().Scanned = false;
        Check.Tick(blind, 360, pulse);
        Check.That(blind.State.PulseTarget == null && blind.Local.Rocks.Single().Units == 20, "Pulsed a hidden face.");
    }

    public static void Lifts()
    {
        foreach (var deep in new[] { false, true })
        {
            var game = Campaign.Legacy();
            var at = Catalog.Home;
            game.Of(Banner.Freehold).Credits = 3000;
            var port = game.Local.Port!;
            Check.That(!game.Execute(new StartLift(at, deep)).Ok, "Lift worked without a drill.");
            Check.Give(game, new InstallMoonDrill(at));
            var stock = port.Stock;
            Check.Give(game, new StartLift(at, deep));
            var lift = game.Local.Lift!;
            Check.That(!game.Execute(new StartLift(at, deep)).Ok && port.Stock == stock - MoonLift.Cost(deep) &&
                !game.Execute(new OpenLift(at)).Ok, "Lift charged twice or opened early.");
            Check.Tick(game, lift.Seconds * Campaign.TicksPerSecond - 1);
            var late = Campaign.Deserialize(game.Serialize());
            Check.That(!game.Execute(new OpenLift(at)).Ok, "Lift opened one tick early.");
            game.Step();
            Check.Give(game, new OpenLift(at));
            var cluster = game.Local.Rocks.Where(r => r.Lunar).ToArray();
            Check.That(cluster.Length == lift.Pieces && cluster.Sum(r => r.Units) == lift.Tons &&
                !game.Execute(new OpenLift(at)).Ok && game.Local.Rocks.Count <= 38, "Bad cluster or repeated lift.");
            Check.World(game);
            var restored = Campaign.Deserialize(game.Serialize());
            Check.That(restored.Digest() == game.Digest(), "Cluster changed on load.");
            late.State.Tick = lift.Deadline - 1;
            var depot = late.Local.Port!;
            depot.Stock = new(Ore: depot.WarehouseCapacity);
            late.Step();
            Check.That(late.Local.Lift != null && !late.Execute(new OpenLift(at)).Ok, "Late recovery overflowed or reopened.");
            depot.Stock = default;
            Check.Tick(late, 60);
            Check.That(depot.Stock.Ore == lift.Tons / 3 && late.State.Progress.Residue == lift.Tons - depot.Stock.Ore &&
                late.Local.Lift == null, "Late recovery lost escrow.");
        }

        var crew = Face(1);
        crew.Of(Banner.Freehold).Credits = 2000;
        var first = crew.Local.Rocks.Single();
        var second = Campaign.Legacy().Local.Rocks[1];
        second.Grade = 4;
        crew.Local.Rocks.Add(second);
        Check.That(!crew.Execute(new MarkSeam(Catalog.Home, second.Id)).Ok, "Marked an unknown rock.");
        Check.Give(crew, new MarkSeam(Catalog.Home, first.Id));
        Check.Give(crew, new Commission(Hull.Miner, Catalog.Home));
        var miner = crew.State.Ships[^1];
        Check.Give(crew, new Recruit(miner.Id, miner.RequiredCrew));
        Check.Give(crew, new Assign(miner.Id, new(Duty.Mine, Catalog.Home, Catalog.Home)));
        Check.Tick(crew, 60);
        Check.That(first.Units < 20 && second.Units == 20 && miner.Cargo.Ore == 20 - first.Units, "Probe failed to steer crew.");
        Check.Give(crew, new MarkSeam(Catalog.Home, first.Id));
        Check.Tick(crew, 60);
        Check.That(second.Units < 20, "Recalled probe still controlled the crew.");
    }

    public static void Taps()
    {
        foreach (var preserve in new[] { false, true })
        {
            var game = Face();
            var sector = game.Local;
            var rock = sector.Rocks.Single();
            var port = sector.Port!;
            game.State.Seed = 4;
            var at = sector.Id;
            WorkDeposit Order(TapAction action) => new(at, rock.Id, action);
            Check.That(!game.Execute(Order(TapAction.Survey)).Ok, "Survey skipped marking.");
            Check.Give(game, new MarkSeam(at, rock.Id));
            Check.Give(game, Order(TapAction.Survey));
            var site = sector.Deposit!;
            Check.That(site.Nest && site.Remaining == 24 && !game.Execute(Order(TapAction.Rush)).Ok,
                "Drilled through a live nest.");
            var data = game.Governance.OperationalData;
            Check.Give(game, Order(preserve ? TapAction.Preserve : TapAction.Clear));
            Check.That(game.Governance.OperationalData - data == (preserve ? 25 : 0) &&
                !game.Execute(Order(TapAction.Preserve)).Ok, "Data reward duplicated.");
            Check.Give(game, Order(preserve ? TapAction.Careful : TapAction.Rush));
            port.Stock = new(Cells: 0);
            Check.Tick(game, 480);
            Check.That(site.Stored == 0, "Unpowered tap ran.");
            port.Stock = new(Cells: 32);
            var resume = Campaign.Deserialize(game.Serialize());
            Check.Tick(game, 1500);
            Check.Tick(resume, 1500);
            Check.That(site.Stored == 12 && resume.Digest() == game.Digest(), "Bin overflow or nondeterministic restart.");
            port.Owner = Banner.Meridian;
            Check.That(!game.Execute(Order(TapAction.Collect)).Ok, "Foreign depot received output.");
            port.Owner = Banner.Freehold;
            port.Stock = new(Ore: port.WarehouseCapacity - 2);
            Check.Give(game, Order(TapAction.Collect));
            Check.That(site.Stored == 10 && !game.Execute(Order(TapAction.Collect)).Ok, "Drain exceeded depot room.");
            port.Stock = new(Cells: 32);
            Check.Give(game, Order(TapAction.Collect));
            Check.Tick(game, 1200);
            var recovered = site.Stored + 12;
            Check.Give(game, Order(TapAction.Collect));
            Check.That(sector.Deposit == null && !game.Execute(Order(TapAction.Survey)).Ok &&
                recovered + game.State.Progress.Residue + (preserve ? 6 : 0) == 24, "Finite deposit replenished or leaked.");
            Check.World(game);
        }
    }

    public static void Press()
    {
        var game = Face();
        var ship = game.Flagship;
        ship.Cargo = new(Ore: 10, Ice: 4);
        var control = Campaign.Deserialize(game.Serialize());
        var pack = new PressOre(Material.Ore);
        Check.Give(game, pack);
        Check.That(ship.Packed.Ore == 4 && ship.Payload == 14 && !game.Execute(pack).Ok, "Sealed the same rail twice.");
        control.Flagship.Heat = ship.Heat;
        var thrust = new FlightInput { Thrust = 1 };
        Check.Tick(game, 10, thrust);
        Check.Tick(control, 10, thrust);
        Check.That(ship.Velocity == control.Flagship.Velocity, "Pressing ore changed the flight mass.");
        game = Campaign.Deserialize(game.Serialize());
        ship = game.Flagship;
        Check.Park(game, Catalog.Home);
        ship.Cargo = new(Ore: ship.Capacity);
        var release = pack with { Unpack = true };
        Check.That(!game.Execute(release).Ok && ship.Packed.Ore == 4, "Opened seal into a full hold.");
        Check.Give(game, new TradeHold());
        Check.That(ship.Packed.Ore == 4 && game.State.Progress.Sold > 0 && game.State.Progress.Sold + ship.Cargo.Ore == ship.Capacity, "Sold the sealed pallet.");
        Check.Give(game, release);
        Check.That(ship.Cargo.Ore == ship.Capacity - game.State.Progress.Sold + 4 && ship.Packed.Total == 0 && !game.Execute(release).Ok, "Unpacked twice.");
        game.Of(Banner.Freehold).Credits = 1800;
        Check.Give(game, new Commission(Hull.Miner, Catalog.Home));
        var miner = game.State.Ships[^1];
        Check.Give(game, new Recruit(miner.Id, miner.RequiredCrew));
        Check.Give(game, new Assign(miner.Id, new(Duty.Mine, Catalog.Home, Catalog.Home)));
        Check.Give(game, new Dock());
        ship.Cargo = new(Ice: 10);
        Check.Give(game, new PressOre(Material.Ice));
        Check.That(ship.Packed.Ice == 8 && ship.Cargo.Ice == 2, "Local working miner did not extend the press.");
        ship.Fuel = 23;
        Check.That(!game.Execute(new ReclaimIce()).Ok && ship.Cargo.Ice == 2, "Overfilled the tank.");
        ship.Fuel = 22;
        Check.Give(game, new ReclaimIce());
        Check.That(ship.Fuel == 24 && ship.Cargo.Ice == 0 && ship.Packed.Ice == 8, "Fuel draw ignored seal.");
        ship.Fit = ship.Fit with { Plant = Module.Fractionator };
        ship.Cargo = new(Ice: 2);
        ship.Fuel = 20;
        ship.Heat = 83;
        Check.That(game.IceFuelBlocker() != null && !game.Execute(new ReclaimIce()).Ok && ship.Cargo.Ice == 2,
            "The fractionator bypassed its heat guard.");
        ship.Heat = 82;
        Check.Give(game, new ReclaimIce());
        Check.That(ship.Fuel == 24 && ship.Cargo.Ice == 0 && ship.Heat == 100, "Wrong fractionator fuel yield or heat.");
        ship.Packed = new(Ore: 9, Ice: 1);
        try { Campaign.Deserialize(game.Serialize()); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Accepted a malformed pallet.");
    }

    public static void Vapor()
    {
        var game = Face();
        var rock = game.Local.Rocks.Single();
        var ship = game.Flagship;
        rock.Material = Material.Ice;
        var bulk = new FlightInput { Mine = true };
        ship.Position = game.VaporCenter(rock);
        ship.Heading = MathF.Atan2(ship.Position.Y - rock.Position.Y, ship.Position.X - rock.Position.X);
        rock.Scanned = false;
        game.Step(bulk);
        Check.That(rock.CondenseTicks == 0, "Bulk skimmed an unsurveyed cloud.");
        rock.Scanned = true;
        ship.Cargo = new(Ore: ship.Capacity);
        game.Step(bulk);
        ship.Cargo = default;
        ship.Heat = 80;
        game.Step(bulk);
        ship.Heat = 0;
        ship.Velocity = new(100, 0);
        game.Step(bulk);
        ship.Velocity = default;
        Check.That(rock.CondenseTicks == 0, "Bulk bypassed the hold, heat or speed limits.");
        Check.Tick(game, 60, bulk);
        Check.That(ship.Cargo.Ice == 1 && rock.Units == 19 && game.State.Progress.Condensed == 1,
            "Normal mining should collect vapor when aimed away from solid material.");
        ship.Heading = MathF.Atan2(rock.Position.Y - ship.Position.Y, rock.Position.X - ship.Position.X);
        Check.That(game.AimedRock() == rock, "Cloud fixture lost the solid target.");
        game.Step(bulk);
        Check.That(rock.CondenseTicks == 0, "Vapor stole a solid cutter hit.");
        game.Step(new FlightInput { Skim = true });
        Check.That(rock.CondenseTicks == 1, "Explicit skim must override solid aim.");

        game = Face();
        ship = game.Flagship;
        rock = game.Local.Rocks.Single();
        rock.Material = Material.Ice;
        var scoop = new FlightInput { Skim = true };
        Check.That(!scoop.IsIdle(), "Scoop key ignored.");
        ship.Position = game.VaporCenter(rock);
        ship.Heat = 95;
        Check.Tick(game, 30, scoop);
        Check.That(rock.CondenseTicks == 0, "Hot condenser admitted vapor.");
        ship.Heat = 0;
        ship.Cargo = new(Ore: ship.Capacity);
        Check.Tick(game, 30, scoop);
        Check.That(rock.CondenseTicks == 0, "Full hold admitted vapor.");
        ship.Cargo = default;
        ship.Velocity = new(100, 0);
        game.Step(scoop);
        Check.That(rock.CondenseTicks == 0, "Skimmed above speed limit.");
        ship.Velocity = default;
        Check.Tick(game, 59, scoop);
        var resume = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 1, scoop);
        Check.Tick(resume, 1, scoop);
        Check.That(ship.Cargo.Ice == 1 && rock.Units == 19 && game.Digest() == resume.Digest(), "Condensation lost mass on resume.");
        var log = resume.State.Progress;
        Check.That(log.Condensed == 1 && log.HandMined == 0 && log.DroneMined == 0 && log.Collected == ship.Cargo.Ice,
            "Scoop credited the same ice to multiple extraction methods.");
        ship.Position = new(400, 0);
        Check.Tick(game, 60, scoop);
        Check.That(ship.Cargo.Ice == 1, "Scoop reached outside the cloud.");
    }

    public static void Drone()
    {
        var game = Face();
        var ship = game.Flagship;
        var rock = game.Local.Rocks.Single();
        var launch = new LaunchCutter();
        Check.That(!game.Execute(launch).Ok, "An empty bay launched a cutter.");
        ship.Fit = ship.Fit with { CargoGear = new() { Bay = LaunchBay.Collector } };
        Check.Give(game, new MarkSeam(Catalog.Home, rock.Id));
        ship.Heading = MathF.PI;
        var fuel = ship.Fuel;
        Check.Give(game, launch);
        var duration = game.State.Tender!.Duration;
        Check.That(ship.Fuel == fuel - 2 && rock.Units == 20 && !game.Execute(new LaunchTender()).Ok,
            "Outbound cutter charged incorrectly or double-booked its bay.");
        var depleted = Campaign.Deserialize(game.Serialize());
        depleted.Local.Rocks.Clear();
        Check.Tick(depleted, duration);
        Check.That(depleted.State.Tender == null && depleted.State.Progress.DroneMined == 0, "Cutter mined a vanished rock.");
        rock.Units = 3;
        Check.Tick(game, duration);
        Check.That(game.State.Tender is { Units: 3, Target: null } && ship.Cargo.Total == 0 &&
            game.Local.Rocks.Count == 0, "Cutter missed partial depletion.");
        var full = Campaign.Deserialize(game.Serialize());
        full.Flagship.Cargo = new(Silica: ship.Capacity);
        Check.Tick(full, duration);
        Check.That(full.Local.Flotsam.Sum(f => f.Units) == 3, "Full hold erased the returning load.");
        Check.Tick(game, duration + 1);
        Check.That(ship.Cargo.Ore == 3 && game.State.Progress.DroneMined == 3 && game.State.Tender == null,
            "Cutter settlement duplicated or lost cargo.");
    }

    public static void Bench()
    {
        var game = Campaign.Legacy();
        var ship = game.Flagship;
        var start = game.Digest();
        foreach (var grade in Enumerable.Range(1, 4))
        {
            var setup = new TrialConditions(100, TrialCut.Bulk, false, false, Grade: grade);
            TrialResult Run(TrialCut cut) => Campaign.Trial(ship.Hull, ship.Fit, setup with { Cut = cut });
            var bulk = Run(TrialCut.Bulk);
            var strip = Run(TrialCut.Strip);
            var pulse = Run(TrialCut.Pulse);
            Check.That(strip.Mined > bulk.Mined && strip.Residue > 0 && pulse.Residue == 0 && pulse.Trace == 4 &&
                bulk.Trace == 0 && pulse.Mined == pulse.Collected + pulse.Loose && strip.Mined == strip.Collected + strip.Loose &&
                pulse == Run(TrialCut.Pulse) && game.Digest() == start, $"Trial accounting failed at grade {grade}.");
        }
    }

    public static void MiningRoute()
    {
        const int seed = 41702;
        var pilot = new Pilot(seed);
        var game = pilot.Game;
        var at = Catalog.Home;
        var face = game.Local.Rocks[0];
        var pulse = new FlightInput { Aim = face.Position, Brake = true, Pulse = true };
        pilot.Tick(60, pulse with { Scan = true, Pulse = false });
        pilot.Command(new MarkSeam(at, face.Id));
        pilot.Command(new WorkDeposit(at, face.Id, TapAction.Survey));
        if (game.Local.Deposit!.Nest) pilot.Command(new WorkDeposit(at, face.Id, TapAction.Preserve));
        pilot.Command(new WorkDeposit(at, face.Id, TapAction.Careful));
        var approach = face.Position - pilot.Ship.Position;
        var standoff = approach.LengthSquared() > 1f ? Vector2.Normalize(approach) : Vector2.UnitX;
        pilot.FlyTo(face.Position - standoff * (face.Radius + 95), 16);
        pilot.Tick(170, pulse);
        pilot.ConfirmResume(170, pulse, "first core split");
        Check.That(game.State.Progress.CoresSplit == 1, "Starter cutter could not split its first surveyed face.");
        // The strip head bores a channel and can sever the remnant. Re-aim at the
        // nearest remaining piece of this face between passes.
        var daughters = game.State.NextRock;
        for (var pass = 0; pass < 16; pass++)
        {
            var piece = game.Local.Rocks.Where(r => r == face || r.Id.Value >= daughters)
                .OrderBy(r => Vector2.DistanceSquared(r.Position, pilot.Ship.Position)).FirstOrDefault();
            if (piece == null) break;
            pilot.Tick(10, new() { Strip = true, Aim = piece.Shape.AimPoint(piece.Position, pilot.Ship.Position), Brake = true });
        }
        pilot.FlyTo(game.Local.Flotsam.First().Position, 25);
        pilot.Tick(180, new() { Brake = true });
        Check.That(pilot.Ship.Cargo.Ore == 19 && game.State.Progress.Residue == 1,
            $"Opening extraction left {pilot.Ship.Cargo.Ore} ore, {game.State.Progress.Residue} residue, {face.Units} uncut.");
        pilot.Command(new WorkDeposit(at, face.Id, TapAction.Collect));
        pilot.Command(new PressOre(Material.Ore));
        pilot.Dock();
        pilot.Command(new TradeHold());
        pilot.Command(new PressOre(Material.Ore, Unpack: true));
        pilot.Command(new TradeHold());
        pilot.Command(new InstallMoonDrill(at));
        pilot.Command(new StartLift(at, false));
        pilot.ConfirmResume(24 * Campaign.TicksPerSecond, context: "lunar lift with live tap");
        pilot.Command(new OpenLift(at));
        var moon = game.Local.Rocks.First(r => r.Lunar);
        pilot.Command(new MarkSeam(at, moon.Id));
        Check.That(game.State.Progress.Sold == 19 && game.Local.Deposit is { Stored: 12 } && moon.Priority,
            "First sale did not progress to a cluster and a full bin.");
        Check.World(game);

        var path = Path.Combine(Path.GetTempPath(), $"mining-{Guid.NewGuid():N}");
        try
        {
            pilot.Write(path);
            var replay = ReplayRecording.Read(Path.Combine(path, "campaign.replay.json"));
            var second = Campaign.New(replay.Seed);
            foreach (var segment in replay.Segments)
            {
                foreach (var command in segment.Commands) Check.Give(second, command);
                Check.Tick(second, segment.Ticks, segment.Input);
            }
            Check.That(second.Digest() == replay.FinalDigest, "Serialized mining route diverged.");
            Console.WriteLine($"    {game.State.Tick} ticks · sold {game.State.Progress.Sold} t · {game.Credits} cr · {game.Local.Rocks.Count(r => r.Lunar)} lunar seams");
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    }
}

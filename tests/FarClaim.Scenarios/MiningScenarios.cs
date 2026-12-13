using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class MiningScenarios
{
    public static void DepotRoom()
    {
        var game = Campaign.New();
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
        game.Endgame.Megastructures.Add(new() { Sector = sector, Kind = MegastructureKind.DeepCoreStripper, Stage = 3 });
        game.StepEndgameCrisisAndMegastructures();
        Check.World(game);
        game.State.Tender = null;
        game.StepEndgameCrisisAndMegastructures();
        Check.That(port.Stock.Total == port.WarehouseCapacity && port.Stock.Ice == 4, "Unblocked core batch failed.");
    }

    private static Campaign Face(int grade = 2)
    {
        var game = Campaign.New();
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
            Check.That(game.Digest() == resume.Digest() && rock.Units == 20 - tons && rock.Radius < 30 &&
                game.State.Progress.CoresSplit == 1 && game.State.Progress.Assayed == 2 &&
                game.Local.Flotsam.Sum(x => x.Units) + game.Flagship.Cargo.Total == tons, "Core split diverged or leaked mass.");
            Check.Tick(game, 180, new() { Mine = true });
            Check.That(game.Local.Rocks.Count == 0 && game.State.Progress.HandMined == 20, "Core remnant could not be recovered.");
        }
        var hot = Face(4);
        Check.Tick(hot, 145, pulse with { Brake = false });
        Check.That(hot.State.Progress.Residue == 4 && hot.Local.Rocks.Single().Units == 16 &&
            hot.State.Progress.HandMined == 0, "Overcharge did not vent exactly once.");
        var sweep = Face();
        Check.Tick(sweep, 40, strip);
        Check.That(sweep.State.Progress.Residue == 3 && sweep.State.Progress.HandMined == 7 &&
            sweep.Local.Rocks.Single().Units == 10, "Strip cut failed to account for tailings.");
        var blind = Face();
        blind.Local.Rocks.Single().Scanned = false;
        Check.Tick(blind, 360, pulse);
        Check.That(blind.State.PulseTarget == null && blind.Local.Rocks.Single().Units == 20, "Pulsed a hidden face.");
    }
}

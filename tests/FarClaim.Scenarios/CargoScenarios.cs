using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class CargoScenarios
{
    private static Campaign Fixture(CargoSystems gear)
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        game.Of(Banner.Freehold).Credits = 1000;
        var start = game.Credits;
        var fit = ship.Fit with { CargoGear = gear };
        Check.Give(game, new InstallDesign(Catalog.Home, ship.Hull, fit, [ship.Id]));
        Check.That(game.Credits == start - gear.Price() && Catalog.Mass(ship.Hull, fit) - Catalog.Mass(ship.Hull, Catalog.Standard) == gear.Mass() &&
            Catalog.Draw(fit) - Catalog.Draw(Catalog.Standard) == gear.Draw(), "Bay price, mass or power drifted.");
        Check.Give(game, new Dock());
        game.Local.Rocks.Clear();
        game.Local.Flotsam.Clear();
        return game;
    }

    private static void Scatter(Campaign game, Material material, int units, int distance) =>
        game.Local.Flotsam.Add(new Flotsam { Position = game.Flagship.Position + Vector2.UnitX * distance,
            Units = units, Material = material, TicksLeft = 3600 });

    public static void Trials()
    {
        var stock = Catalog.Standard with { Core = Module.FluxCore, Beam = Module.DeepBeam };
        var pod = stock with { CargoGear = new() { Bay = LaunchBay.Pod, Priority = Material.Ice } };
        var cut = new TrialConditions(100, false, false, false, Material.Ice, 1, true);
        var run = Campaign.Trial(Hull.Rig, pod, cut);
        Check.That(run.Delivered == 12 && run.FuelUsed == 2 && run.Mined == run.Delivered + run.Loose + run.Collected &&
            run == Campaign.Trial(Hull.Rig, pod, cut), "Pod trial leaked material or diverged.");
        var ore = Campaign.Trial(Hull.Rig, pod, cut with { Feed = Material.Ore });
        Check.That(ore.Delivered == 0 && ore.FuelUsed == 0 &&
            ore.Loose == Campaign.Trial(Hull.Rig, stock, cut with { Feed = Material.Ore }).Loose, "Pod bypassed priority.");
        var far = cut with { Distance = 350 };
        var collector = stock with { CargoGear = new() { Bay = LaunchBay.Collector } };
        var near = cut with { Distance = 180 };
        var crowded = Campaign.Trial(Hull.Rig, collector, near);
        Check.That(crowded.Collected == 20 && crowded.FuelUsed == 2 && crowded.Mined == crowded.Loose + crowded.Collected,
            "Late collector return exceeded a full hold or lost debris.");
        var haul = Campaign.Trial(Hull.Rig, collector, far);
        Check.That(haul.FuelUsed == 2 && haul.Collected > Campaign.Trial(Hull.Rig, stock, far).Collected &&
            haul.Loose + haul.Collected == haul.Mined, "Collector trial did not return its load.");
        Check.That(Campaign.Trial(Hull.Rig, pod, cut with { Grade = 4 }).Mined < run.Mined, "Seam grade had no effect.");
    }

    public static void Intake()
    {
        foreach (var gate in new[] { Baffle.Fines, Baffle.Bulk })
        {
            var game = Fixture(new() { Gate = gate });
            Scatter(game, Material.Ore, 1, 32);
            Scatter(game, Material.Ice, 4, 32);
            game.Step();
            Check.That(game.Flagship.Cargo == (gate == Baffle.Fines ? new Load(Ore: 1) : new Load(Ice: 4)) &&
                game.Local.Flotsam.Single().Units + game.Flagship.Cargo.Total == 5, "Baffle failed to sort feed by size.");
        }
        var gear = new CargoSystems { Reserve = Partition.Half, Priority = Material.Ice, Search = SearchPlan.Veteran };
        var sim = Fixture(gear);
        Scatter(sim, Material.Ore, 20, 5);
        sim.Step();
        Check.That(sim.Flagship.Cargo.Ore == 10 && sim.Local.Flotsam.Single().Units == 10, "Partition admitted bulk.");
        Scatter(sim, Material.Ice, 12, 5);
        sim.Step();
        Check.That(sim.Flagship.Cargo == new Load(Ore: 10, Ice: 10) && gear.SearchHops(2) == 2 && gear.SearchHops(3) == 4,
            "Priority intake or route qualification failed.");
        Check.That(Campaign.Deserialize(sim.Serialize()).Flagship.Fit.CargoGear == gear &&
            Campaign.DesignBlocker(Hull.Rig, Catalog.Standard with { CargoGear = gear with { Bay = (LaunchBay)90 } }) != null,
            "Invalid bay accepted or cargo plan lost.");
    }

    public static void Tenders()
    {
        var witness = Fixture(new() { Bay = LaunchBay.Pod, Priority = Material.Cells });
        witness.Flagship.Cargo = new(Cells: 2);
        witness.State.Progress.CorridorProof = new(new(CorridorEvidence.FrontierDelivery, Catalog.Home, new(1)), witness.Flagship.Id, 2);
        Check.That(!witness.Execute(new LaunchTender()).Ok && witness.Flagship.Cargo.Cells == 2, "Pod took witnessed cells.");
        var game = Fixture(new() { Bay = LaunchBay.Pod });
        var ship = game.Flagship;
        var free = game.AvailableCapacity(Catalog.Home, false);
        ship.Cargo = new(Ore: 17);
        ship.Fuel = 5;
        Check.That(!game.Execute(new LaunchTender()).Ok && ship.Cargo.Ore == 17 && ship.Fuel == 5, "Invaded fuel reserve.");
        ship.Fuel = 8;
        Check.Give(game, new LaunchTender());
        Check.That(!game.Execute(new LaunchTender()).Ok && ship.Fuel == 6 && ship.Cargo.Ore == 5 &&
            game.AvailableCapacity(Catalog.Home, false) == free - 12, "Pod failed to reserve once.");
        var bytes = game.Serialize();
        var delivery = Campaign.Deserialize(bytes);
        var control = Campaign.Deserialize(bytes);
        var duration = control.State.Tender!.Duration;
        control.State.Tender = null;
        Check.Tick(control, duration);
        Check.Tick(delivery, duration);
        Check.That(delivery.Local.Port!.Stock.Ore == control.Local.Port!.Stock.Ore + 12 &&
            delivery.State.Tender == null && delivery.Flagship.TonsDelivered == 12, "Pod settlement failed.");
        delivery = Campaign.Deserialize(delivery.Serialize());
        delivery.Step();
        Check.That(delivery.Flagship.TonsDelivered == 12, "Settled a pod twice.");
        var lost = Campaign.Deserialize(bytes);
        lost.State.Tender = lost.State.Tender! with { Duration = 1 };
        lost.Local.Port!.Owner = Banner.Meridian;
        lost.Step();
        Check.That(lost.Local.Flotsam.Sum(f => f.Units) == 12 && lost.Flagship.TonsDelivered == 0, "Lost cargo at closed depot.");

        var collector = Fixture(new() { Bay = LaunchBay.Collector, Fuel = TankReserve.Lean });
        Scatter(collector, Material.Ore, 10, 400);
        Check.That(!collector.Execute(new LaunchTender()).Ok, "Lean collector exceeded its range.");
        Scatter(collector, Material.Ice, 6, 250);
        var fuel = collector.Flagship.Fuel;
        Check.Give(collector, new LaunchTender());
        collector = Campaign.Deserialize(collector.Serialize());
        Check.Tick(collector, collector.State.Tender!.Duration);
        Check.That(collector.Flagship.Cargo.Ice == 4 && collector.Local.Flotsam.Sum(f => f.Units) == 12 &&
            collector.Flagship.Fuel == fuel - 1, "Collector lost material or fuel.");
        Check.Give(collector, new LaunchTender());
        collector.Flagship.Cargo = new(Ore: 20);
        Check.Tick(collector, collector.State.Tender!.Duration);
        Check.That(collector.Flagship.Cargo.Total == 20 && collector.Local.Flotsam.Sum(f => f.Units) == 12, "Collector overfilled the ship.");
    }
}

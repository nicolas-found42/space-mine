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
}

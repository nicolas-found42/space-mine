using System.Numerics;

namespace FarClaim.Core;

public static class SimulationLoad
{
    public static Campaign Create(int seed = 41702)
    {
        var game = Campaign.New(seed);
        game.State.Ships.RemoveAll(ship => ship.Id != game.State.Flagship);
        game.Flagship.Position = new(30, 580);
        for (var i = 0; i < 249; i++)
        {
            var position = new Vector2((i % 19 - 9) * 72, (i / 19 - 6) * 69 + 480);
            var banner = i % 2 == 0 ? Banner.Cinder : Banner.Vesper;
            var hull = i % 4 == 0 ? Hull.Frigate : i % 7 == 0 ? Hull.Capital : Hull.Escort;
            Add(game, hull, banner, Catalog.Home, position, new(Duty.Patrol, Catalog.Home, Catalog.Home), i);
        }
        for (var i = 1; i < Catalog.SectorCount; i++)
        {
            var sector = game.At(new(i));
            sector.Controller = Banner.Freehold;
            sector.ControlSeconds = Campaign.MaximumClaimStrength;
            sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Exchange | Facilities.Refinery | Facilities.Relay,
                Level = 2, Funds = 2600, Stock = i % 2 == 0 ? new(Ore: 17, Ice: 66, Cells: 80) : new(Ore: 20, Ice: 29, Cells: 9),
                MarketStock = new(Ore: 10, Ice: 6, Cells: 10), SupplySeconds = 16 };
        }
        var routes = game.Network.Lanes.Where(lane => lane.A != Catalog.Home && lane.B != Catalog.Home).ToArray();
        for (var i = 0; i < 60; i++)
        {
            var lane = routes[i % routes.Length];
            var source = lane.A.Value % 2 == 0 ? lane.A : lane.B;
            var destination = source == lane.A ? lane.B : lane.A;
            Add(game, Hull.Hauler, Banner.Freehold, source, default,
                new(Duty.Haul, source, destination, i % 4 == 0 ? Material.Ice : Material.Cells, StockTarget: 46), i + 250);
        }
        for (var i = 0; i < 10; i++)
        {
            var at = new SectorId(9 + i % 2);
            var banner = i / 2 % 2 == 0 ? Banner.Cinder : Banner.Vesper;
            Add(game, Hull.Escort, banner, at, new(380, i * 45), new(Duty.Patrol, at, at), i + 310);
        }
        return game;
    }

    private static void Add(Campaign game, Hull hull, Banner banner, SectorId at, Vector2 position, Order order, int index)
    {
        var catalog = Catalog.Ship(hull);
        var fit = Catalog.DefaultFit(hull);
        game.State.Ships.Add(new() { Id = new(game.State.NextShip++), Name = $"Practice contact {index}", Hull = hull,
            Banner = banner, Sector = at, Next = at, Position = position, Heading = index * .7f, Order = order,
            Fit = fit, Crew = catalog.Crew, HitPoints = catalog.HullPoints, Shield = Catalog.Part(fit.Shield).Rating });
    }
}

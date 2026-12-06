namespace FarClaim.Core;

public sealed partial class Campaign
{
    private void RunRivals(long clock)
    {
        foreach (var banner in Catalog.Banners)
        {
            if (banner == Banner.Freehold) continue;
            if (clock % 24 != (int)banner * 8 % 24) continue;
            var faction = Of(banner);
            var yard = RivalYard(banner);
            if (yard is null) continue;
            var (home, port) = yard.Value;
            var owned = 0;
            var miners = 0;
            var guards = 0;
            var transport = 0;
            var founders = 0;
            foreach (var ship in State.Ships)
            {
                if (!ship.Alive || ship.Banner != banner) continue;
                owned++;
                if (ship.Order.Duty == Duty.Mine) miners++;
                if (ship.Order.Duty is Duty.Assault or Duty.Patrol or Duty.Escort) guards++;
                if (ship.Order.Duty == Duty.Haul) transport++;
                if (ship.Order.Duty == Duty.Found) founders++;
            }
            if (clock > 34 && founders == 0 && faction.Credits > 650 && port.Stock.Covers(new(Alloy: 20, Cells: 14)))
                QueueFounding(banner, home, port);

            if (owned < 13 && faction.Credits > 760)
            {
                var type = miners < 2 ? Hull.Miner : transport < 2 ? Hull.Hauler :
                    guards < 3 ? Hull.Escort : faction.Credits > 2400 && port.Level >= 2 ? Hull.Frigate : Hull.Miner;
                if (BuyShip(banner, type, home).Ok)
                {
                    var ship = State.Ships[^1];
                    ship.Order = type switch
                    {
                        Hull.Hauler => SellRoute(banner, home) ?? new(Duty.Mine, home, home, Material.Ice),
                        Hull.Escort or Hull.Frigate => RivalGuard(banner, home),
                        _ => ExtractRoute(banner, home, port)
                    };
                }
            }

            if (port.Level < 2 && faction.Credits >= 1800 && port.Stock.Covers(new(Alloy: 23, Cells: 16)))
                ExpandPort(port);
            if (!port.Has(Facility.Battery) && faction.Credits >= 1600 && port.Stock.Covers(new(Alloy: 16, Cells: 10)))
                Build(banner, home, Facility.Battery);

            foreach (var ship in State.Ships)
            {
                if (!ship.Alive || ship.Banner != banner || ship.TransitSeconds != 0 || ship.Cargo.Total > 0 ||
                    ship.Shipment is not null || ship.Order.Duty == Duty.Found) continue;
                if (ship.Sector == home && ship.Fuel == 0 && port.Stock.Cells > 0)
                {
                    port.Stock = port.Stock.Add(Material.Cells, -1);
                    ship.Fuel = 12;
                }
                if (ship.Hull == Hull.Hauler && SellRoute(banner, home) is { } trade) ship.Order = trade;
                else if (ship.Hull is Hull.Escort or Hull.Frigate && (ship.Order.Source == ship.Sector || ship.Voyage == Voyage.Waiting))
                    ship.Order = RivalGuard(banner, home);
                else if (ship.Order.Duty == Duty.Mine && ship.Sector == home)
                    ship.Order = ExtractRoute(banner, home, port);
            }

            if (clock % 48 == (int)banner * 8 && port.Stock.Alloy > 3)
            {
                foreach (var ship in sectorFleets[home.Value])
                {
                    if (ship.Banner != banner || ship.HitPoints >= ship.MaximumHull * 0.88f || faction.Credits < 35) continue;
                    var parts = Math.Min(3, port.Stock.Alloy);
                    port.Stock = port.Stock.Add(Material.Alloy, -parts);
                    faction.Credits -= 35;
                    port.Funds += 35;
                    ship.HitPoints = Math.Min(ship.MaximumHull, ship.HitPoints + parts * 19);
                    break;
                }
            }
        }
    }

    private (SectorId, Port)? RivalYard(Banner banner)
    {
        foreach (var sector in State.Sectors)
            if (sector.Port is { } port && port.Owner == banner && port.Has(Facility.Shipyard))
                return (sector.Id, port);
        return null;
    }

    private void QueueFounding(Banner banner, SectorId home, Port port)
    {
        Sector? target = null;
        var score = int.MinValue;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not null || sector.HostileSeconds > 0 ||
                !FindLane(home, sector.Id, banner, false, out _, out var hops) || hops > 3) continue;
            var spec = Catalog.Sector(sector.Id);
            var value = 30 - hops * 8 + (banner switch
            {
                Banner.Meridian when spec.Ore == Material.Ore => 9,
                Banner.Cinder when spec.Trace == Material.Relics => 8,
                Banner.Vesper when spec.Ore == Material.Ice => 15,
                _ => 0
            });
            if (value <= score) continue;
            target = sector;
            score = value;
        }
        if (target is null) return;
        foreach (var ship in State.Ships)
            if (ship.Order.Duty == Duty.Found && ship.Order.Source == target.Id)
                return;
        var founder = State.Ships.Find(ship => ship.Alive && ship.Banner == banner && ship.Sector == home && ship.TransitSeconds == 0 &&
            ship.Cargo.Total == 0 && ship.Shipment is null && ship.Hull is Hull.Hauler or Hull.Miner && ship.Order.Duty != Duty.Found);
        if (founder is null) return;
        var kit = Catalog.Station(Facility.Relay).Cost + new Load(Cells: 3);
        if (!port.Stock.Covers(kit) || founder.Capacity < kit.Total) return;
        port.Stock -= kit;
        founder.Cargo = kit;
        founder.Order = new(Duty.Found, target.Id, home);
        founder.Status = "Carrying a frontier construction kit";
    }

    private Order ExtractRoute(Banner banner, SectorId home, Port port)
    {
        var material = port.Stock.Ice < 24 || port.Stock.Cells < 13 ? Material.Ice :
            port.Stock.Ore < 43 || port.Stock.Alloy < 23 ? Material.Ore :
            port.Stock.Silica < 25 ? Material.Silica : Material.Relics;
        var selected = home;
        var best = -10000;
        foreach (var sector in State.Sectors)
        {
            if (!FindLane(home, sector.Id, banner, false, out _, out var hops) || hops > 3) continue;
            var tons = 0;
            foreach (var rock in sector.Rocks)
                if (rock.Material == material) tons += rock.Units;
            var value = Math.Min(130, tons) - 38 * hops - (sector.Controller is not null && sector.Controller != banner ? 7 : 0);
            if (value <= best) continue;
            best = value;
            selected = sector.Id;
        }
        return new(Duty.Mine, selected, home, material);
    }

    private Order? SellRoute(Banner banner, SectorId home)
    {
        var origin = At(home).Port!;
        Order? best = null;
        var value = 0;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { } target || target.Owner == banner || !target.Has(Facility.Exchange) ||
                !Accessible(banner, sector.Id) || !FindLane(home, sector.Id, banner, false, out _, out var hops) ||
                hops > 4 || AvailableCapacity(sector.Id, market: true) < 5 || FreeFunds(sector.Id) < 120) continue;
            foreach (var material in Catalog.Materials)
            {
                var stock = origin.Stock[material];
                if (stock < (material is Material.Alloy or Material.Cells ? 32 : 24)) continue;
                var bid = Market(sector.Id, material).Bid;
                var score = bid * Math.Min(12, MarketIntake(sector.Id, material)) - hops * 34 - target.MarketStock[material] * 2;
                if (score <= value) continue;
                value = score;
                best = new(Duty.Haul, home, sector.Id, material);
            }
        }
        return best;
    }

    private Order RivalGuard(Banner banner, SectorId home)
    {
        var target = home;
        var value = 0;
        var duty = Duty.Patrol;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { } port || port.Owner == banner || !Hostile(banner, port.Owner) ||
                !FindLane(home, sector.Id, banner, true, out _, out var hops) || hops > 4) continue;
            var score = 85 - hops * (banner == Banner.Cinder ? 10 : 18) + (port.Has(Facility.Battery) ? -35 : 9) +
                (port.Has(Facility.Shipyard) ? 18 : 0);
            if (score <= value) continue;
            value = score;
            target = sector.Id;
            duty = Duty.Assault;
        }
        return new(duty, target, home);
    }
}

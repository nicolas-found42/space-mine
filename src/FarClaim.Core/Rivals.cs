namespace FarClaim.Core;

public sealed partial class Campaign
{
    private void RunRivals(long clock)
    {
        if (State.RivalPlannerTick == State.Tick) return;
        State.RivalPlannerTick = State.Tick;
        foreach (var banner in Catalog.Banners)
        {
            if (banner == Banner.Freehold) continue;
            if (clock % 12 != (int)banner * 4 % 12) continue;
            if (clock > 180) ManageRivalWithdrawals(banner);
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
            var relay = Catalog.Station(Facility.Relay);
            var friction = BorderFriction(banner);
            if (clock > 34 && faction.Credits >= relay.Price &&
                QueueFounding(banner, home, port, relay.Cost + new Load(Cells: 3)))
                founders++;
            if (clock > 180 && faction.Credits >= 1300)
            {
                var carrier = State.Ships.Find(ship => ship is { Alive: true, Hull: Hull.Hauler, Voyage: Voyage.Waiting,
                    TransitSeconds: 0, Freight: null, Shipment: null, Withdrawal: null } &&
                    ship.Banner == banner && ship.Sector == home && ship.Cargo.Total == 0 && ship.Order.Duty != Duty.Found);
                if (carrier is not null && ListFreight(banner, home).FirstOrDefault(offer => offer.Receiver == banner &&
                    (offer.Material == Material.Alloy || At(offer.Destination).Port?.SupplySeconds <= 2)) is { Units: > 0 } offer)
                    SignFreightContract(banner, carrier.Id, offer);
            }
            var available = faction.Credits - (founders == 0 ? 0 : relay.Price);

            if (owned < 13 && available > 760 - (int)Math.Min(180f, friction * 12f) && port.Build is null && At(home).HostileSeconds == 0)
            {
                var type = miners < 2 ? Hull.Miner : transport < 2 ? Hull.Hauler :
                    guards < 3 ? Hull.Escort : faction.Credits > 2400 && port.Level >= 2 ? Hull.Frigate : Hull.Miner;
                var spec = Catalog.Ship(type);
                if (available >= spec.Price && port.Stock.Covers(spec.Materials)) QueueYardHull(banner, type, home);
            }

            available = faction.Credits - (founders == 0 ? 0 : relay.Price);
            if (port.Level < 2 && available >= 1800 && port.Stock.Covers(new(Alloy: 23, Cells: 16)))
                ExpandPort(port);
            available = faction.Credits - (founders == 0 ? 0 : relay.Price);
            if (!port.Has(Facility.Battery) && available >= 1600 && port.Stock.Covers(new(Alloy: 16, Cells: 10)))
                Build(banner, home, Facility.Battery);

            foreach (var ship in State.Ships)
            {
                if (!ship.Alive || ship.Banner != banner || ship.TransitSeconds != 0 || ship.Cargo.Total > 0 ||
                    ship.Shipment is not null || ship.Freight is not null || ship.Withdrawal is not null || ship.Order.Duty == Duty.Found) continue;
                if (ship.Sector == home && ship.Fuel == 0 && port.Stock.Cells > 0)
                {
                    port.Stock = port.Stock.Add(Material.Cells, -1);
                    ship.Fuel = 12;
                }
                if (ship.Hull == Hull.Hauler && SellRoute(banner, home) is { } trade) SetStandingOrder(ship, trade);
                else if (ship.Hull is Hull.Escort or Hull.Frigate && (ship.Order.Source == ship.Sector || ship.Voyage == Voyage.Waiting))
                    SetStandingOrder(ship, RivalGuard(ship, home));
                else if (ship.Order.Duty == Duty.Mine && ship.Sector == home)
                    SetStandingOrder(ship, ExtractRoute(banner, home, port));
            }

            if (clock % 48 == (int)banner * 8 && port.Stock.Alloy > 3)
            {
                foreach (var ship in sectorFleets[home.Value])
                {
                    if (ship.Banner != banner || ship.Withdrawal is not null || ship.HitPoints >= ship.MaximumHull * 0.88f || faction.Credits < 35) continue;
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

    private Order RivalHullOrder(Ship ship, SectorId home, Port port) => ship.Hull switch
    {
        Hull.Hauler => SellRoute(ship.Banner, home) ?? new(Duty.Mine, home, home, Material.Ice),
        Hull.Escort or Hull.Frigate => RivalGuard(ship, home),
        _ => ExtractRoute(ship.Banner, home, port)
    };

    private (SectorId, Port)? RivalYard(Banner banner)
    {
        foreach (var sector in State.Sectors)
            if (sector.Port is { } port && port.Owner == banner && port.Has(Facility.Shipyard))
                return (sector.Id, port);
        return null;
    }

    private bool QueueFounding(Banner banner, SectorId home, Port port, Load kit)
    {
        // Keep working stock at the yard for repairs and the next relay recharge.
        if (!port.Stock.Covers(kit + new Load(Alloy: 8, Cells: 3))) return false;
        var founder = State.Ships.Find(ship => ship.Alive && ship.Banner == banner && ship.Sector == home &&
            ship.TransitSeconds == 0 && ship.Cargo.Total == 0 && ship.Shipment is null && ship.Freight is null && ship.Fuel > 0 &&
            ship.Capacity >= kit.Total && ship.Hull is Hull.Hauler or Hull.Miner && ship.Order.Duty != Duty.Found);
        if (founder is null) return false;
        Span<bool> reserved = stackalloc bool[Catalog.SectorCount];
        reserved.Clear();
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Order.Duty == Duty.Found)
                reserved[ship.Order.Source.Value] = true;

        Sector? target = null;
        var score = int.MinValue;
        var friction = BorderFriction(banner);
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not null || sector.HostileSeconds > 0 || reserved[sector.Id.Value] ||
                !FindLane(home, sector.Id, banner, false, out _, out var hops) || hops > founder.Fuel) continue;
            var spec = Catalog.Sector(sector.Id);
            var value = 30 - hops * 8 + (banner switch
            {
                Banner.Meridian when spec.Ore == Material.Ore => 9,
                Banner.Cinder when spec.Trace == Material.Relics => 8,
                Banner.Vesper when spec.Ore == Material.Ice => 15,
                _ => 0
            });
            // Rivals contest neutral anchors pressed against Freehold claims, especially when border friction is high.
            if (sector.Controller == Banner.Freehold) value += 12;
            foreach (var neighbor in Catalog.Neighbors(sector.Id))
            {
                if (!Valid(neighbor)) continue;
                var other = At(neighbor);
                if (other.Controller == Banner.Freehold || other.Port?.Owner == Banner.Freehold)
                {
                    value += 6;
                    break;
                }
            }
            if (friction >= 3f) value += 4;
            if (value <= score) continue;
            target = sector;
            score = value;
        }
        if (target is null) return false;
        port.Stock -= kit;
        founder.Cargo = kit;
        SetStandingOrder(founder, new(Duty.Found, target.Id, home));
        founder.Status = "Carrying a frontier construction kit";
        return true;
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

    private Order RivalGuard(Ship guard, SectorId home)
    {
        var banner = guard.Banner;
        // Leave a screen at the yard once the faction can field a second armed hull.
        var first = guard.Id;
        var armed = 0;
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != banner || ship.Hull is not (Hull.Escort or Hull.Frigate)) continue;
            armed++;
            if (ship.Id.Value < first.Value) first = ship.Id;
        }
        if (armed > 1 && first == guard.Id) return new(Duty.Patrol, home, home);

        var target = home;
        var value = 0;
        var duty = Duty.Patrol;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { } port || port.Owner == banner || !Hostile(banner, port.Owner) ||
                !FindLane(home, sector.Id, banner, true, out _, out var hops) || hops > 4) continue;
            var score = 85 - hops * (banner == Banner.Cinder ? 10 : 18) + (port.Has(Facility.Battery) ? -35 : 9) +
                (port.Has(Facility.Shipyard) ? 18 : 0) + (int)Math.Min(20f, BorderFriction(banner) * 2f);
            if (score <= value) continue;
            value = score;
            target = sector.Id;
            duty = Duty.Assault;
        }
        return new(duty, target, home);
    }
}

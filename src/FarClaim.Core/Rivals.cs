namespace FarClaim.Core;

public sealed partial class Campaign
{
    private static bool AvailableRivalShip(Ship ship, Banner banner) =>
        ship.Alive && ship.Banner == banner && ship.TransitSeconds == 0 &&
        ship.Shipment is null && ship.Freight is null && ship.Withdrawal is null;

    private void RunRivals(long clock)
    {
        if (State.RivalPlannerTick == State.Tick) return;
        State.RivalPlannerTick = State.Tick;
        foreach (var banner in Catalog.Banners)
        {
            if (banner == Banner.Freehold || (int)banner > (State.Config?.RivalCount ?? 3)) continue;
            if (clock % 12 != (int)banner * 4 % 12) continue;
            if (clock > 180) ManageRivalWithdrawals(banner);
            ReviewRivalWar(banner, clock);
            var faction = Of(banner);
            var yard = RivalYard(banner);
            if (yard is null) continue;
            var (home, port) = yard.Value;
            var owned = 0;
            var miners = 0;
            var guards = 0;
            var transport = 0;
            var (drills, holds, guns, scouts) = (0, 0, 0, 0);
            foreach (var ship in State.Ships)
            {
                if (!ship.Alive || ship.Banner != banner) continue;
                owned++;
                switch (ship.Hull)
                {
                    case Hull.Hauler or Hull.Lighter: holds++; break;
                    case Hull.Escort or Hull.Frigate or Hull.Capital: guns++; break;
                    case Hull.Surveyor: scouts++; break;
                    default: drills++; break;
                }
                if (ship.Order.Duty == Duty.Mine) miners++;
                if (ship.Order.Duty is Duty.Assault or Duty.Patrol or Duty.Escort) guards++;
                if (ship.Order.Duty == Duty.Haul) transport++;
            }
            var relay = Catalog.Station(Facility.Relay);
            var friction = BorderFriction(banner);
            if (clock > 34)
                QueueFounding(banner, home, port, relay.Cost + new Load(Cells: 3));
            if (clock > 180 && faction.Credits >= 1300)
            {
                var carrier = State.Ships.Find(ship => AvailableRivalShip(ship, banner) &&
                    ship.Hull is Hull.Hauler or Hull.Lighter && ship.Voyage == Voyage.Waiting && ship.Sector == home &&
                    ship.Cargo.Total == 0 && ship.Order.Duty != Duty.Found);
                if (carrier is not null && ListFreight(banner, home).FirstOrDefault(offer => offer.Receiver == banner &&
                    (offer.Material == Material.Alloy || At(offer.Destination).Port?.SupplySeconds <= 2)) is { Units: > 0 } offer)
                    SignFreightContract(banner, carrier.Id, offer);
            }
            var available = faction.Credits;

            if (owned < 13 && available > 760 - (int)Math.Min(180f, friction * 12f) && port.Build is null && At(home).HostileSeconds == 0)
            {
                var type = faction.Profile?.Purchase(drills, holds, guns, scouts, port.Level) ??
                    (miners < 2 ? Hull.Miner : transport < 2 ? Hull.Hauler :
                    guards < 3 ? Hull.Escort : faction.Credits > 2400 && port.Level >= 2 ? Hull.Frigate : Hull.Miner);
                var preferred = Catalog.Ship(type);
                if (available < preferred.Price || !port.Stock.Covers(preferred.Materials))
                    type = type switch
                    {
                        Hull.Lighter => Hull.Hauler,
                        Hull.Frigate or Hull.Capital => Hull.Escort,
                        Hull.Dredger => Hull.Miner,
                        Hull.Miner when faction.Profile != null => Hull.Rig,
                        _ => type
                    };
                var spec = Catalog.Ship(type);
                if (available >= spec.Price && port.Stock.Covers(spec.Materials)) QueueYardHull(banner, type, home);
            }

            available = faction.Credits;
            if (port.Level < 2 && available >= 1800 && port.Stock.Covers(new(Alloy: 23, Cells: 16)) ||
                port.Level == 2 && faction.Profile != null && guns >= 4 &&
                available >= UpgradePrice(2) + Catalog.Ship(Hull.Capital).Price &&
                port.Stock.Covers(UpgradeCost(2) + Catalog.Ship(Hull.Capital).Materials))
                ExpandPort(home, port);
            available = faction.Credits;
            if (!port.Has(Facility.Battery) && available >= 1600 && port.Stock.Covers(new(Alloy: 16, Cells: 10)))
                Build(banner, home, Facility.Battery);

            foreach (var ship in State.Ships)
            {
                if (!AvailableRivalShip(ship, banner) || ship.Cargo.Total > 0 || ship.Order.Duty == Duty.Found) continue;
                if (ship.Sector == home && ship.Fuel == 0 && port.Stock.Cells > 0)
                {
                    port.Stock = port.Stock.Add(Material.Cells, -1);
                    ship.Fuel = 12;
                }
                if (ship.Hull is Hull.Hauler or Hull.Lighter && SellRoute(banner, home) is { } trade) SetStandingOrder(ship, trade);
                else if (ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital &&
                    (ship.Order.Duty != Duty.Assault || !Hostile(banner, At(ship.Order.Source).Port?.Owner ?? banner)) &&
                    (ship.Order.Source == ship.Sector || ship.Voyage == Voyage.Waiting))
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
                    RecordEconomy(EconomyEntryKind.FactionActivity, home, banner, EconomyAccount.Faction,
                        EconomyAccount.Exchange, 35);
                    RecordEconomy(EconomyEntryKind.FactionActivity, home, banner, EconomyAccount.Depot,
                        EconomyAccount.Consumed, material: Material.Alloy, units: parts);
                    ship.HitPoints = Math.Min(ship.MaximumHull, ship.HitPoints + parts * 19);
                    break;
                }
            }
        }
    }

    private Order RivalHullOrder(Ship ship, SectorId home, Port port) => ship.Hull switch
    {
        Hull.Hauler or Hull.Lighter => SellRoute(ship.Banner, home) ?? new(Duty.Mine, home, home, Material.Ice),
        Hull.Escort or Hull.Frigate or Hull.Capital => RivalGuard(ship, home),
        Hull.Surveyor => new(Duty.Patrol, home, home),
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
        var previous = Strategic.FoundingProjects.Find(project => project.Banner == banner);
        if (previous is { Phase: FoundingPhase.Reserved or FoundingPhase.Commissioning } or { ReturningKit: true }) return false;
        if (State.Ships.Any(ship => ship.Alive && ship.Banner == banner && ship.Order.Duty == Duty.Found)) return false;
        var price = Catalog.Station(Facility.Relay).Price;
        var faction = Of(banner);
        if (faction.Credits < price + RivalFoundingCreditReserve(banner) ||
            !port.Stock.Covers(kit + RivalFoundingReserve(banner)))
        {
            DeferFounding(banner, "Yard cannot fund a kit while preserving working reserves");
            return false;
        }
        var founder = State.Ships.Where(ship => AvailableRivalShip(ship, banner) && ship.Sector == home &&
            ship.Cargo.Total == 0 && ship.Fuel > 0 && ship.Posting is null && ship.Crew >= ship.RequiredCrew &&
            ship.Capacity >= kit.Total && ship.Hull is Hull.Hauler or Hull.Miner or Hull.Lighter or Hull.Dredger)
            .OrderByDescending(ship => ship.Fuel).ThenBy(ship => ship.Id.Value).FirstOrDefault();
        if (founder is null)
        {
            DeferFounding(banner, "No ready founder at the yard");
            return false;
        }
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
            if (sector.Port is not null || sector.HostileSeconds > 0 || !Charted(sector.Id) || IsDeadspace(sector.Id) || reserved[sector.Id.Value] ||
                !FindLane(home, sector.Id, banner, false, out _, out var hops) || hops > founder.Fuel) continue;
            var spec = Spec(sector.Id);
            var value = 30 - hops * 8 + (banner switch
            {
                Banner.Meridian when spec.Ore == Material.Ore => 9,
                Banner.Cinder when spec.Trace == Material.Relics => 8,
                Banner.Vesper when spec.Ore == Material.Ice => 15,
                _ => 0
            });
            var shortage = spec.Ore == Material.Ice ? Math.Max(0, 24 - port.Stock.Ice) :
                Math.Max(0, 43 - port.Stock.Ore);
            value += shortage / 4;
            // Favor neutral anchors where the rival can extend its current frontier.
            if (sector.Controller == Banner.Freehold) value += 12;
            foreach (var neighbor in Network.Neighbors(sector.Id))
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
            if (value < score || value == score && target is not null && target.Id.Value < sector.Id.Value) continue;
            target = sector;
            score = value;
        }
        if (target is null)
        {
            DeferFounding(banner, "No unoccupied anchor within founder range");
            return false;
        }
        port.Stock -= kit;
        foreach (var material in Catalog.Materials)
            if (kit[material] > 0) RecordStockFlow(port, material, StockPool.Depot, -kit[material]);
        faction.Credits -= price;
        founder.Cargo = kit;
        RecordEconomy(EconomyEntryKind.FactionActivity, home, banner, EconomyAccount.Faction,
            EconomyAccount.Escrow, price);
        foreach (var material in Catalog.Materials)
            if (kit[material] > 0)
                RecordEconomy(EconomyEntryKind.FactionActivity, home, banner, EconomyAccount.Depot,
                    EconomyAccount.Vessel, material: material, units: kit[material], ship: founder.Id);
        if (previous is not null) Strategic.FoundingProjects.Remove(previous);
        Strategic.FoundingProjects.Add(new()
        {
            Id = ++Strategic.NextFoundingProject, Banner = banner, Yard = home, Site = target.Id,
            Founder = founder.Id, Kit = kit, HeldCredits = price, ChangedAt = State.Tick,
            Blocker = "Founder is en route"
        });
        Strategic.FoundingDecisions.Remove(banner);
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
            if (!ship.Alive || ship.Banner != banner || ship.Hull is not (Hull.Escort or Hull.Frigate or Hull.Capital)) continue;
            armed++;
            if (ship.Id.Value < first.Value) first = ship.Id;
        }
        if (armed > 1 && first == guard.Id) return new(Duty.Patrol, home, home);

        if (State.Strategic is { ClaimWarrants.Count: > 0 } strategy)
        {
            ClaimWarrant? closest = null;
            var nearest = int.MaxValue;
            foreach (var warrant in strategy.ClaimWarrants.Values)
            {
                if (warrant.Respondent != banner || warrant.ExpiresAt <= State.Tick ||
                    !FindLane(guard.Sector, warrant.Sector, banner, true, out _, out var hops) || hops > guard.Fuel ||
                    hops > nearest || hops == nearest && closest is not null && warrant.Sector.Value >= closest.Sector.Value) continue;
                closest = warrant;
                nearest = hops;
            }
            if (closest is not null) return new(Duty.Patrol, closest.Sector, closest.Sector);
        }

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

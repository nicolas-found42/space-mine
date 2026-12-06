using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    public static Load UpgradeCost(int level) => new(Alloy: level * 9, Cells: level * 4);
    public static int UpgradePrice(int level) => 480 * level;

    private ActionResult BuildPlayer(SectorId at, Facility facility)
    {
        if (!Valid(at) || !Enum.IsDefined(facility)) return ActionResult.Reject("Select a facility and sector.");
        var ship = Flagship;
        var port = At(at).Port;
        if (port is null && (ship.Sector != at || ship.Position.LengthSquared() > 450 * 450 ||
                            ship.Velocity.LengthSquared() > 110 * 110))
            return ActionResult.Reject("Carry the kit into the sector. Brake near the orbital anchor.");
        if (port is { Owner: not Banner.Freehold })
            return ActionResult.Reject("The foreign station contests this anchor.");
        var result = Build(Banner.Freehold, at, facility, ship.Sector == at && (port is null || ship.Docked) ? ship : null);
        if (result.Ok)
        {
            State.Progress.FacilityMask |= 1 << (int)facility;
            if (port is null) State.Progress.FieldPorts++;
        }
        return result;
    }

    private ActionResult Build(Banner owner, SectorId at, Facility facility, Ship? carrier = null)
    {
        var sector = At(at);
        var port = sector.Port;
        var spec = Catalog.Station(facility);
        if (port is not null && (port.Owner != owner || port.Has(facility)))
            return ActionResult.Reject("The facility is already present or the port belongs to another banner.");
        var treasury = Of(owner);
        var warehouse = port?.Stock ?? default;
        var hold = carrier?.Cargo ?? default;
        if (treasury.Credits < spec.Price || !(warehouse + hold).Covers(spec.Cost))
            return ActionResult.Reject($"Needs {spec.Cost.Alloy} alloy, {spec.Cost.Cells} cells and {spec.Price} cr here.");
        foreach (var material in Catalog.Materials)
        {
            var fromStock = Math.Min(warehouse[material], spec.Cost[material]);
            warehouse = warehouse.Add(material, -fromStock);
            hold = hold.Add(material, fromStock - spec.Cost[material]);
        }
        if (carrier is not null) carrier.Cargo = hold;
        treasury.Credits -= spec.Price;
        if (port is null)
        {
            port = new() { Owner = owner, Funds = spec.Price, Stock = warehouse };
            sector.Port = port;
            sector.ControlSeconds = 0;
        }
        else
        {
            port.Stock = warehouse;
            port.Funds += spec.Price;
        }
        var damage = port.MaximumIntegrity - port.Integrity;
        port.Facilities |= Catalog.Flag(facility);
        port.Integrity = port.MaximumIntegrity - damage;
        return ActionResult.Accept($"{spec.Name} online at {Catalog.Sector(at).Name}.");
    }

    private ActionResult UpgradePort(SectorId id)
    {
        if (!Valid(id) || At(id).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Select a Freehold station.");
        var result = ExpandPort(port);
        if (result.Ok) State.Progress.PortUpgrades++;
        return result;
    }

    private ActionResult ExpandPort(Port port)
    {
        if (port.Level >= 3) return ActionResult.Reject("Station is level III.");
        var cost = UpgradeCost(port.Level);
        var price = UpgradePrice(port.Level);
        var account = Of(port.Owner);
        if (!port.Stock.Covers(cost) || account.Credits < price)
            return ActionResult.Reject($"Expansion needs {cost.Alloy} alloy, {cost.Cells} cells and {price} cr.");
        account.Credits -= price;
        port.Funds += price;
        port.Stock -= cost;
        port.Level++;
        port.Integrity += 50;
        return ActionResult.Accept($"Station expanded to level {port.Level}.");
    }

    private void OperatePort(Sector sector, long clock)
    {
        if (sector.Port is not { } port) return;
        if (port.Has(Facility.Refinery) && (clock + sector.Id.Value) % 4 == 0)
        {
            for (var i = 0; i < port.Level; i++)
            {
                Refine(port, Material.Ore, 2, Material.Alloy);
                Refine(port, Material.Ice, 2, Material.Cells);
            }
        }
        if (port.Has(Facility.Exchange) && clock % 6 == sector.Id.Value % 6)
        {
            // Local merchants list a small amount of industrial surplus each market cycle.
            foreach (var material in Catalog.Materials)
            {
                var reserve = material is Material.Alloy or Material.Cells ? 30 : 33;
                var room = MarketIntake(sector.Id, material);
                var listing = Math.Min(Math.Min(3 + port.Level, room), Math.Max(0, port.Stock[material] - reserve));
                if (listing == 0 || port.MarketStock[material] >= 23) continue;
                port.Stock = port.Stock.Add(material, -listing);
                port.MarketStock = port.MarketStock.Add(material, listing);
            }
            ConsumeCivilian(sector, port, Material.Ore, 2 + port.Level);
            ConsumeCivilian(sector, port, Material.Silica, 1 + port.Level);
            ConsumeCivilian(sector, port, Material.Ice, 1 + port.Level);
            ConsumeCivilian(sector, port, Material.Relics, 1);
            if (clock % 12 == sector.Id.Value % 12) ConsumeCivilian(sector, port, Material.Alloy, port.Level);
        }
        if (clock % 9 == sector.Id.Value % 9 && port.Integrity < port.MaximumIntegrity && port.Stock.Alloy > 0)
        {
            port.Stock = port.Stock.Add(Material.Alloy, -1);
            port.Integrity = Math.Min(port.MaximumIntegrity, port.Integrity + 20);
        }
        if (port.Has(Facility.Shipyard) && clock % 20 == 0 && port.Stock.Cells > 3 && port.Stock.Silica > 1)
        {
            port.Stock = port.Stock.Add(Material.Cells, -1).Add(Material.Silica, -1);
            port.MaintenancePaid++;
        }
    }

    private void Refine(Port port, Material raw, int quantity, Material product)
    {
        if (port.Stock[raw] < quantity || port.Stock[product] >= 105 + port.Level * 20) return;
        port.Stock = port.Stock.Add(raw, -quantity).Add(product, 1);
        port.IndustrialCycles++;
        if (port.Owner == Banner.Freehold) State.Progress.Smelted++;
    }

    private static void ConsumeCivilian(Sector sector, Port port, Material material, int rate)
    {
        var quantity = Math.Min(port.MarketStock[material], rate);
        if (quantity == 0 || sector.CivilianSpend == 0) return;
        var value = Math.Min(sector.CivilianSpend, Cost(port, material, quantity, false));
        sector.CivilianSpend -= value;
        port.Funds += value;
        port.MarketStock = port.MarketStock.Add(material, -quantity);
    }

    public bool Supplied(SectorId id) => At(id).Port is { SupplySeconds: > 0, Integrity: > 0 } port && port.Has(Facility.Relay);

    private void ResolveClaim(Sector sector, long clock)
    {
        if (sector.Port is not { } port || !port.Has(Facility.Relay))
        {
            sector.Controller = null;
            sector.ControlSeconds = 0;
            return;
        }
        if (port.SupplySeconds > 0) port.SupplySeconds--;
        if (clock % 16 == sector.Id.Value % 16 && port.Stock.Cells > 0)
        {
            port.Stock = port.Stock.Add(Material.Cells, -1);
            port.SupplySeconds = 18;
        }
        // Starter relays retain a short commissioning reserve.
        if (clock < 16 && sector.Controller == port.Owner)
            port.SupplySeconds = Math.Max(4, port.SupplySeconds);
        var contested = sector.HostileSeconds > 0;
        sector.ControlSeconds = Math.Clamp(sector.ControlSeconds + (port.SupplySeconds > 0 && !contested ? 1 : -1), 0, 22);
        if (sector.ControlSeconds == 0) sector.Controller = null;
        if (sector.ControlSeconds < 16 || sector.Controller == port.Owner) return;
        sector.Controller = port.Owner;
        if (port.Owner == Banner.Freehold)
        {
            State.Progress.Charters++;
            Report($"Relay recognizes the Freehold claim at {Catalog.Sector(sector.Id).Name}.", NoticeKind.Claim);
            if (sector.Id == Flagship.Sector) Emit(NoticeKind.Claim, Vector2.Zero, default, port.Owner);
        }
        else Of(port.Owner).Expansion++;
    }
}

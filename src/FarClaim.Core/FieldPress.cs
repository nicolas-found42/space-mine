namespace FarClaim.Core;

public sealed record PressOre(Material Feed, bool Unpack = false) : Command;
public sealed record ReclaimIce : Command;

public sealed partial class Campaign
{
    public int PressLimit()
    {
        var pilot = Flagship;
        if (pilot.Docked || pilot.Fit.Plant != null || State.Ships.Any(s => s.Alive && s.Id != pilot.Id &&
            s.Banner == Banner.Freehold && s.Sector == pilot.Sector && s.TransitSeconds == 0 &&
            s.Order.Duty == Duty.Mine && s.Crew >= s.RequiredCrew && s.Withdrawal == null)) return 8;
        return 4;
    }

    public int PressableTons(Material feed) => feed is Material.Ore or Material.Silica or Material.Ice
        ? Math.Min(UncommittedCargo(Flagship, feed), Math.Max(0, PressLimit() - Flagship.Packed[feed]))
        : 0;

    private ActionResult UsePress(PressOre cmd)
    {
        var ship = Flagship;
        if (cmd.Feed is not (Material.Ore or Material.Silica or Material.Ice) || !ship.Alive)
            return ActionResult.Reject("Press ferric ore, silica or ice.");
        if (cmd.Unpack)
        {
            var packed = ship.Packed[cmd.Feed];
            if (packed == 0) return ActionResult.Reject("Select a sealed pallet.");
            var free = ship.Capacity - ship.Cargo.Total;
            if (free < packed) return ActionResult.Reject($"Free {packed - free} t in the hold first.");
            ship.Cargo = ship.Cargo.Add(cmd.Feed, packed);
            ship.Packed = ship.Packed.Add(cmd.Feed, -packed);
            return ActionResult.Accept($"Unpacked {packed} t {MaterialName(cmd.Feed)} into the hold.");
        }
        if (ship.Shipment != null) return ActionResult.Reject("Settle the active shipment first.");
        if (ship.Heat > 88) return ActionResult.Reject("Cool below 89% to run the press.");
        if (ship.Packed[cmd.Feed] >= PressLimit()) return ActionResult.Reject("This material's pallet is full.");
        var amount = PressableTons(cmd.Feed);
        if (amount == 0) return ActionResult.Reject($"No loose {MaterialName(cmd.Feed)} aboard.");
        ship.Packed = ship.Packed.Add(cmd.Feed, amount);
        ship.Cargo = ship.Cargo.Add(cmd.Feed, -amount);
        ship.Heat += 12;
        return ActionResult.Accept($"Compressed {amount} t {MaterialName(cmd.Feed)} onto the outer rail. Unpack before sale.");
    }

    public int IceFuelYield => Flagship.Fit.Plant == Module.Fractionator ? 4 : 2;

    public string? IceFuelBlocker()
    {
        var ship = Flagship;
        if (!ship.Alive || ship.Shipment != null || UncommittedCargo(ship, Material.Ice) < 2)
            return "Requires 2 t loose ice.";
        if (ship.Fuel > 24 - IceFuelYield) return $"Make room for {IceFuelYield} fuel first.";
        return ship.Heat > 82 ? "Cool to 82% to reclaim ice." : null;
    }

    private ActionResult RecoverFuel()
    {
        if (IceFuelBlocker() is { } reason) return ActionResult.Reject(reason);
        var ship = Flagship;
        var fuel = IceFuelYield;
        ship.Cargo = ship.Cargo.Add(Material.Ice, -2);
        ship.Fuel += fuel;
        ship.Heat += 18;
        return ActionResult.Accept($"Reclaimed {fuel} fuel from 2 t ice.");
    }
}

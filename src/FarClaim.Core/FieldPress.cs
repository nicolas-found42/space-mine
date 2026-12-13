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

    private ActionResult UsePress(PressOre cmd)
    {
        var ship = Flagship;
        if (cmd.Feed is not (Material.Ore or Material.Silica or Material.Ice) || !ship.Alive)
            return ActionResult.Reject("Press ferric ore, silica or ice.");
        if (cmd.Unpack)
        {
            if (ship.Packed[cmd.Feed] == 0) return ActionResult.Reject("Select the sealed pallet.");
            var free = ship.Capacity - ship.Cargo.Total;
            if (free < ship.Packed.Total) return ActionResult.Reject($"Free {ship.Packed.Total - free} t in the hold first.");
            ship.Cargo += ship.Packed;
            ship.Packed = default;
            return ActionResult.Accept("Seal released. Cargo ready for trade.");
        }
        if (ship.Packed.Total != 0) return ActionResult.Reject("Unpack the existing pallet first.");
        if (ship.Shipment != null) return ActionResult.Reject("Settle the active shipment first.");
        if (ship.Heat > 88) return ActionResult.Reject("Cool below 89% to run the press.");
        var amount = Math.Min(UncommittedCargo(ship, cmd.Feed), PressLimit());
        if (amount == 0) return ActionResult.Reject($"No loose {MaterialName(cmd.Feed)} aboard.");
        ship.Packed = ship.Packed.Add(cmd.Feed, amount);
        ship.Cargo = ship.Cargo.Add(cmd.Feed, -amount);
        ship.Heat += 12;
        return ActionResult.Accept($"Sealed {amount} t on the outer rail. Unpack in Mining (V) before sale.");
    }

    private ActionResult RecoverFuel()
    {
        var ship = Flagship;
        if (!ship.Alive || ship.Shipment != null || UncommittedCargo(ship, Material.Ice) < 2)
            return ActionResult.Reject("Requires 2 t loose ice.");
        var fuel = ship.Fit.Plant == Module.Fractionator ? 4 : 2;
        if (ship.Fuel > 24 - fuel) return ActionResult.Reject($"Make room for {fuel} fuel first.");
        if (ship.Heat > 82) return ActionResult.Reject("Cool to 82% to reclaim ice.");
        ship.Cargo = ship.Cargo.Add(Material.Ice, -2);
        ship.Fuel += fuel;
        ship.Heat += 18;
        return ActionResult.Accept($"Reclaimed {fuel} fuel from 2 t ice.");
    }
}

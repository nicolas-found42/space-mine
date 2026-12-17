namespace FarClaim.Core;

public sealed record DeleteDesign(FitDoctrineId Id) : Command;
public sealed record RenameShip(ShipId Ship, string Name) : Command;
public sealed record InstallDesign(SectorId Yard, Hull Hull, Fitting Fit, ShipId[] Ships) : Command;
public sealed record BuildDesign(SectorId Yard, Hull Hull, Fitting Fit, int Quantity) : Command;
public readonly record struct DesignQuote(int ChangedShips, int NetCost, string? Blocker);

public sealed partial class Campaign
{
    private ActionResult RemoveDesign(FitDoctrineId id)
    {
        if (FindDoctrine(id) is not { } design) return ActionResult.Reject("Design not found.");
        State.FitDoctrines!.Remove(design);
        return ActionResult.Accept($"Removed {design.Name} from the design register.");
    }

    private ActionResult RegisterName(RenameShip cmd)
    {
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a Freehold vessel.");
        var name = cmd.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 22 || name.Any(c => c is < ' ' or > '~'))
            return ActionResult.Reject("Enter a ship name of 1 to 22 printable characters.");
        ship.Name = name;
        return ActionResult.Accept($"FC-{ship.Id.Value:000} registered as {name}.");
    }

    public ShipId[] YardGroup(SectorId yard, Hull hull) => State.Ships
        .Where(s => s is { Alive: true, Banner: Banner.Freehold } && s.Sector == yard && s.Hull == hull && CanServiceAtYard(s))
        .Select(s => s.Id).ToArray();

    public DesignQuote QuoteDesign(InstallDesign order)
    {
        if (WorkshopBlocker(order.Hull, order.Fit) is { } reason) return new(0, 0, reason);
        if (!Valid(order.Yard) || At(order.Yard).Port is not { } port ||
            order.Ships is not { Length: > 0 } || order.Ships.Length > MaximumShips)
            return new(0, 0, "Select ships at a service yard.");
        var seen = new HashSet<ShipId>();
        var changed = 0;
        var net = 0;
        foreach (var id in order.Ships)
        {
            if (!seen.Add(id) || Find(id) is not { Alive: true, Banner: Banner.Freehold } ship ||
                ship.Sector != order.Yard || ship.Hull != order.Hull || !CanServiceAtYard(ship))
                return new(0, 0, "Bring matching Freehold hulls to this yard. Dock the flagship.");
            if (ship.Fit == order.Fit) continue;
            if (ship.Cargo.Total > Catalog.CargoCapacity(ship.Hull, order.Fit))
                return new(0, 0, $"Unload {ship.Name} before reducing hold capacity.");
            changed++;
            net += DesignDelta(ship.Fit, order.Fit).NetCost;
        }
        string? blocker = changed == 0 ? "Design already installed." :
            net > Credits ? $"Short by {net - Credits:N0} cr." :
            net < 0 && FreeFunds(order.Yard) < -net ? "Yard cannot cover the refund." :
            (long)port.Funds + net > int.MaxValue || (long)Credits - net > int.MaxValue ? "Treasury limit reached." : null;
        return new(changed, net, blocker);
    }

    private ActionResult Install(InstallDesign order)
    {
        var quote = QuoteDesign(order);
        if (quote.Blocker is { } reason) return ActionResult.Reject(reason);
        Of(Banner.Freehold).Credits -= quote.NetCost;
        At(order.Yard).Port!.Funds += quote.NetCost;
        RecordEconomy(EconomyEntryKind.Refit, order.Yard, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, quote.NetCost);
        foreach (var id in order.Ships)
        {
            var ship = Find(id)!;
            if (ship.Fit == order.Fit) continue;
            var delta = DesignDelta(ship.Fit, order.Fit);
            RecordRefitUndo(id, order.Yard, ship.Fit, delta.NetCost);
            ship.Fit = order.Fit;
            ship.Shield = Math.Min(ship.Shield, ship.MaximumShield);
            State.Progress.Refit += delta.ChangedSlots;
        }
        return ActionResult.Accept($"Refitted {quote.ChangedShips} ship(s) · balance change {-quote.NetCost:+#,0;-#,0;0} cr.");
    }

    public static int DesignPrice(Hull hull, Fitting fit) =>
        Catalog.Ship(hull).Price + Math.Max(0, DesignDelta(Catalog.DefaultFit(hull), fit).NetCost);

    private ActionResult OrderDesign(BuildDesign order)
    {
        if (WorkshopBlocker(order.Hull, order.Fit) is { } reason) return ActionResult.Reject(reason);
        if (order.Quantity is < 1 or > 10) return ActionResult.Reject("Choose 1 to 10 ships.");
        return QueueYardHull(Banner.Freehold, order.Hull, order.Yard, design: order.Fit, copies: order.Quantity);
    }
}

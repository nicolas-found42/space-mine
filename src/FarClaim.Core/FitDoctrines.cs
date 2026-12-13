namespace FarClaim.Core;

public readonly record struct FitDoctrineId(int Value)
{
    public int CompareTo(FitDoctrineId other) => Value.CompareTo(other.Value);
}

public sealed class FitDoctrine
{
    private string name = "";
    public FitDoctrineId Id { get; set; }
    public string Name { get => name; set => name = value ?? ""; }
    public Hull Hull { get; set; }
    public Fitting Fit { get; set; }
}

public sealed record RefitUndoEntry(ShipId Ship, SectorId Yard, Fitting PreviousFit, int NetCost, long AtTick);

public sealed record GhostFitPreview(
    Hull Hull,
    Fitting CurrentFit,
    Fitting ProposedFit,
    ShipPerformanceProfile CurrentProfile,
    ShipPerformanceProfile ProposedProfile,
    int NetCost,
    int ChangedSlots,
    string? Blocker);

public sealed partial class Campaign
{
    public FitDoctrine? FindDoctrine(FitDoctrineId id)
    {
        if (State.FitDoctrines is null) return null;
        foreach (var d in State.FitDoctrines)
            if (d.Id == id) return d;
        return null;
    }

    public GhostFitPreview SimulateHullFit(Hull hull, Fitting proposed, SectorId? at = null)
    {
        var current = Catalog.DefaultFit(hull);
        var biome = at is { } sid && Valid(sid) ? Catalog.Sector(sid).Biome : Biome.Veil;
        var curProfile = Catalog.EvaluateShip(hull, current, 0, biome);
        var propProfile = Catalog.EvaluateShip(hull, proposed, 0, biome);
        var (netCost, changed) = ComputeFitDeltaCost(current, proposed, 100);
        string? blocker = !propProfile.Audit.IsFlightCapable
            ? "Proposed fit exceeds power capacity or misses core/drive."
            : null;
        return new(hull, current, proposed, curProfile, propProfile, netCost, changed, blocker);
    }

    public GhostFitPreview SimulateFit(ShipId shipId, Fitting proposed)
    {
        if (Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
            return SimulateHullFit(Hull.Rig, proposed);

        var biome = Valid(ship.Sector) ? Catalog.Sector(ship.Sector).Biome : Biome.Veil;
        var curProfile = Catalog.EvaluateShip(ship.Hull, ship.Fit, ship.Cargo.Total, biome);
        var propProfile = Catalog.EvaluateShip(ship.Hull, proposed, ship.Cargo.Total, biome);
        var (netCost, changed) = ComputeFitDeltaCost(ship.Fit, proposed, 100);

        string? blocker = null;
        if (proposed.Plant is not null && Catalog.Ship(ship.Hull).Slots < 8)
            blocker = "This hull has no processing slot.";
        else if (Catalog.Draw(proposed) > Catalog.Part(proposed.Core).Rating)
            blocker = "Fit a higher-output core first.";
        else if (ship.Cargo.Total > Catalog.Ship(ship.Hull).Cargo + Catalog.Part(proposed.Hold).Rating)
            blocker = "Unload cargo before reducing hold capacity.";
        else if (netCost > 0 && Credits < netCost)
            blocker = $"Doctrine refit needs {netCost:N0} cr (have {Credits:N0} cr).";

        return new(ship.Hull, ship.Fit, proposed, curProfile, propProfile, netCost, changed, blocker);
    }

    public bool CanUndoRefit(ShipId shipId) =>
        State.RefitUndo is { } list && list.Exists(e => e.Ship == shipId && Find(shipId) is { Alive: true, Banner: Banner.Freehold } s && s.Sector == e.Yard && CanServiceAtYard(s));

    private static (int NetCost, int ChangedSlots) ComputeFitDeltaCost(Fitting current, Fitting proposed, int tradeInPercent)
    {
        var net = 0;
        var changed = 0;
        foreach (var slot in Enum.GetValues<Slot>())
        {
            var cur = current.At(slot);
            var next = proposed.At(slot);
            if (cur == next) continue;
            changed++;
            var addPrice = next is { } n ? Catalog.Part(n).Price : 0;
            var refund = cur is { } c ? Catalog.Part(c).Price * tradeInPercent / 100 : 0;
            net += addPrice - refund;
        }
        return (net, changed);
    }

    private void RecordRefitUndo(ShipId ship, SectorId yard, Fitting previousFit, int netCost)
    {
        State.RefitUndo ??= [];
        State.RefitUndo.RemoveAll(e => e.Ship == ship);
        State.RefitUndo.Add(new(ship, yard, previousFit, netCost, State.Tick));
    }

    public static string? DesignBlocker(Hull hull, Fitting fit)
    {
        if (!Enum.IsDefined(hull)) return "Choose a valid hull.";
        if (fit.TryFindMisfit(out var slot)) return $"Invalid component in {slot}.";
        if (fit.Plant is not null && !Catalog.Ship(hull).SupportsSlot(Slot.Plant))
            return "This hull has no processing slot.";
        return Catalog.Draw(fit) > Catalog.CoreCapacity(fit) ? "Fit a higher-output core." : null;
    }

    private ActionResult SaveDoctrineTemplate(SaveFitDoctrine cmd)
    {
        var trimmed = (cmd.Name ?? "").Trim();
        if (trimmed.Length == 0 || trimmed.Length > 32)
            return ActionResult.Reject("Doctrine name must be 1 to 32 characters.");
        if (DesignBlocker(cmd.Hull, cmd.Fit) is { } reason) return ActionResult.Reject(reason);
        if (State.NextFitDoctrineId == int.MaxValue) return ActionResult.Reject("Design register full.");

        State.FitDoctrines ??= [];
        var id = new FitDoctrineId(++State.NextFitDoctrineId);
        State.FitDoctrines.Add(new FitDoctrine { Id = id, Name = trimmed, Hull = cmd.Hull, Fit = cmd.Fit });
        return ActionResult.Accept($"Saved fit doctrine '{trimmed}' for {Catalog.Ship(cmd.Hull).Name}.");
    }

    private ActionResult ApplyDoctrineTemplate(ApplyFitDoctrine cmd)
    {
        var doctrine = FindDoctrine(cmd.Doctrine);
        if (doctrine is null) return ActionResult.Reject("Fit doctrine not found.");
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a Freehold ship for doctrine refit.");
        if (ship.Hull != doctrine.Hull)
            return ActionResult.Reject($"Doctrine '{doctrine.Name}' is for {Catalog.Ship(doctrine.Hull).Name} hulls.");
        if (!CanServiceAtYard(ship))
            return ActionResult.Reject("Bring the Freehold ship to an available service yard.");

        if (DesignBlocker(ship.Hull, doctrine.Fit) is { } reason) return ActionResult.Reject(reason);
        var preview = SimulateFit(ship.Id, doctrine.Fit);
        if (preview.ChangedSlots == 0)
            return ActionResult.Reject($"{ship.Name} already matches doctrine '{doctrine.Name}'.");
        if (preview.Blocker is { } blocker)
            return ActionResult.Reject(blocker);

        var port = At(ship.Sector).Port!;
        var cost = preview.NetCost;
        if (cost < 0 && FreeFunds(ship.Sector) < -cost)
            return ActionResult.Reject($"Shipyard lacks {-cost:N0} cr free funds for 100% swap refund.");
        if ((long)port.Funds + cost > int.MaxValue)
            return ActionResult.Reject("Shipyard treasury limit reached.");

        var previous = ship.Fit;
        Of(Banner.Freehold).Credits -= cost;
        port.Funds += cost;
        ship.Fit = doctrine.Fit;
        ship.Shield = Math.Min(ship.Shield, ship.MaximumShield);
        State.Progress.Refit += preview.ChangedSlots;
        RecordRefitUndo(ship.Id, ship.Sector, previous, cost);

        return cost >= 0
            ? ActionResult.Accept($"Applied doctrine '{doctrine.Name}' ({preview.ChangedSlots} slot(s), {cost:N0} cr, 100% swap trade-in).")
            : ActionResult.Accept($"Applied doctrine '{doctrine.Name}' ({preview.ChangedSlots} slot(s), refunded {-cost:N0} cr).");
    }

    private ActionResult UndoShipRefit(UndoRefit cmd)
    {
        if (State.RefitUndo is null)
            return ActionResult.Reject("No recent refit to undo.");
        var idx = State.RefitUndo.FindIndex(e => e.Ship == cmd.Ship);
        if (idx < 0)
            return ActionResult.Reject("No recent refit recorded for that ship.");
        var entry = State.RefitUndo[idx];
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship || ship.Sector != entry.Yard || !CanServiceAtYard(ship))
            return ActionResult.Reject("Keep the ship docked at the same shipyard to undo its last refit.");

        var port = At(ship.Sector).Port!;
        if (DesignBlocker(ship.Hull, entry.PreviousFit) is { } reason) return ActionResult.Reject(reason);
        if (ship.Cargo.Total > Catalog.CargoCapacity(ship.Hull, entry.PreviousFit))
            return ActionResult.Reject("Unload cargo before restoring the previous hold.");
        if ((long)Credits + entry.NetCost > int.MaxValue || (long)port.Funds - entry.NetCost > int.MaxValue)
            return ActionResult.Reject("Refund exceeds treasury capacity.");
        if (entry.NetCost > 0 && FreeFunds(ship.Sector) < entry.NetCost)
            return ActionResult.Reject("Shipyard lacks funds to refund the previous refit.");
        if (entry.NetCost < 0 && Credits < -entry.NetCost)
            return ActionResult.Reject("Insufficient credits to reverse the previous trade-in refund.");

        Of(Banner.Freehold).Credits += entry.NetCost;
        port.Funds -= entry.NetCost;
        ship.Fit = entry.PreviousFit;
        ship.Shield = Math.Min(ship.Shield, ship.MaximumShield);
        State.RefitUndo.RemoveAt(idx);
        return ActionResult.Accept($"Undid last refit on {ship.Name} (100% reversed).");
    }
}

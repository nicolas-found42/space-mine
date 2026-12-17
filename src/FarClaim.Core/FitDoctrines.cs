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
    public DesignTag Tag { get; set; }
    public PartSet Parts { get; set; }
}

// Drawn/Stored record the yard spare pool's side of the refit so an undo can put the parts back.
public sealed record RefitUndoEntry(ShipId Ship, SectorId Yard, Fitting PreviousFit, int NetCost, long AtTick,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Module? Drawn = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Module? Stored = null);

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
        if (!Enum.IsDefined(hull)) throw new ArgumentOutOfRangeException(nameof(hull));
        var current = Catalog.DefaultFit(hull);
        var biome = at is { } sid && Valid(sid) ? Catalog.Sector(sid).Biome : Biome.Veil;
        var curProfile = Catalog.EvaluateShip(hull, current, 0, biome);
        if (!proposed.IsCoherent() || !proposed.Frame.Valid())
            return new(hull, current, proposed, curProfile, curProfile, 0, 0, DesignBlocker(hull, proposed));
        var propProfile = Catalog.EvaluateShip(hull, proposed, 0, biome);
        var (netCost, changed) = DesignDelta(current, proposed);
        var blocker = WorkshopBlocker(hull, proposed);
        return new(hull, current, proposed, curProfile, propProfile, netCost, changed, blocker);
    }

    public GhostFitPreview SimulateFit(ShipId shipId, Fitting proposed)
    {
        if (Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
            return SimulateHullFit(Hull.Rig, proposed) with { Blocker = "Select a living Freehold ship." };

        var biome = Valid(ship.Sector) ? Catalog.Sector(ship.Sector).Biome : Biome.Veil;
        var cargo = ship.Cargo.Total + ship.Packed.Total;
        var curProfile = Catalog.EvaluateShip(ship.Hull, ship.Fit, cargo, biome);
        if (!proposed.IsCoherent() || !proposed.Frame.Valid())
            return new(ship.Hull, ship.Fit, proposed, curProfile, curProfile, 0, 0, DesignBlocker(ship.Hull, proposed));
        var propProfile = Catalog.EvaluateShip(ship.Hull, proposed, cargo, biome);
        var (netCost, changed) = DesignDelta(ship.Fit, proposed);

        var blocker = QuoteDesign(new(ship.Sector, ship.Hull, proposed, [ship.Id])).Blocker;

        return new(ship.Hull, ship.Fit, proposed, curProfile, propProfile, netCost, changed, blocker);
    }

    public bool CanUndoRefit(ShipId shipId) =>
        State.RefitUndo is { } list && list.Exists(e => e.Ship == shipId && Find(shipId) is { Alive: true, Banner: Banner.Freehold } s && s.Sector == e.Yard && CanServiceAtYard(s));

    public static (int NetCost, int ChangedSlots) DesignDelta(Fitting current, Fitting proposed)
    {
        var net = proposed.AddedPrice() - current.AddedPrice();
        foreach (var slot in Catalog.Slots)
        {
            var cur = current.At(slot);
            var next = proposed.At(slot);
            if (cur == next) continue;
            var addPrice = next is { } n ? Catalog.Part(n).Price : 0;
            var refund = cur is { } c ? Catalog.Part(c).Price : 0;
            net += addPrice - refund;
        }
        return (net, current.CountDifferences(proposed));
    }

    private void RecordRefitUndo(ShipId ship, SectorId yard, Fitting previousFit, int netCost,
        Module? drawn = null, Module? stored = null)
    {
        State.RefitUndo ??= [];
        State.RefitUndo.RemoveAll(e => e.Ship == ship);
        State.RefitUndo.Add(new(ship, yard, previousFit, netCost, State.Tick, drawn, stored));
    }

    public static string? DesignBlocker(Hull hull, Fitting fit)
    {
        if (!Enum.IsDefined(hull)) return "Choose a valid hull.";
        if (fit.Frame.LayoutBlocker(hull, fit.HasPlant()) is { } layoutIssue) return layoutIssue;
        if (!fit.Frame.Valid()) return "Unknown frame material.";
        if (!fit.CargoGear.Valid()) return "Unknown cargo settings.";
        if (!fit.Rigs.Valid()) return "Choose different kits for the two utility mounts.";
        if (fit.Rigs.Calibration() > RigPair.Limit(hull)) return "Reduce rig calibration for this hull.";
        if (!fit.CrewPlan.Valid()) return "Unknown crew settings.";
        if (!fit.Paintwork.Valid()) return "Unknown hull finish.";
        if (!fit.Tune.Valid()) return "Unknown tuning setting.";
        if (fit.Plant is null && fit.Tune.Plant != Processing.Manual) return "Fit a processing plant first.";
        if (fit.TryFindMisfit(out var slot)) return $"Invalid component in {slot}.";
        if (fit.Plant is not null && !Catalog.Ship(hull).SupportsSlot(Slot.Plant))
            return "This hull has no processing slot.";
        return Catalog.Draw(fit) > Catalog.CoreCapacity(fit) ? "Fit a higher-output core." : null;
    }

    private ActionResult SaveDoctrineTemplate(SaveFitDoctrine cmd)
    {
        var trimmed = (cmd.Name ?? "").Trim();
        if (!Blueprint.ValidName(trimmed) || !Enum.IsDefined(cmd.Tag))
            return ActionResult.Reject("Doctrine name must be 1 to 32 characters.");
        if (DesignBlocker(cmd.Hull, cmd.Fit) is { } reason) return ActionResult.Reject(reason);
        if (State.NextFitDoctrineId == int.MaxValue) return ActionResult.Reject("Design register full.");

        State.FitDoctrines ??= [];
        var id = new FitDoctrineId(++State.NextFitDoctrineId);
        State.FitDoctrines.Add(new FitDoctrine { Id = id, Name = trimmed, Hull = cmd.Hull, Fit = cmd.Fit, Tag = cmd.Tag, Parts = cmd.Parts });
        return ActionResult.Accept($"Saved fit doctrine '{trimmed}' for {Catalog.Ship(cmd.Hull).Name}.");
    }

    private ActionResult ApplyDoctrineTemplate(ApplyFitDoctrine cmd)
    {
        var doctrine = FindDoctrine(cmd.Doctrine);
        if (doctrine is null) return ActionResult.Reject("Fit doctrine not found.");
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a Freehold ship for doctrine refit.");
        if (doctrine.Parts != default)
            return Install(new(ship.Sector, ship.Hull, doctrine.Parts.Overlay(ship.Fit, doctrine.Fit), [ship.Id]));
        if (ship.Hull != doctrine.Hull)
            return ActionResult.Reject($"Doctrine '{doctrine.Name}' is for {Catalog.Ship(doctrine.Hull).Name} hulls.");
        return Install(new(ship.Sector, ship.Hull, doctrine.Fit, [ship.Id]));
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
        if (entry.Drawn is not null || entry.Stored is not null)
        {
            if (!KeepsSpares(port) || entry.Stored is { } stored && port.SpareParts?.Contains(stored) != true)
                return ActionResult.Reject("The stored part has left the yard's spare pool.");
            if ((port.SpareParts?.Count ?? 0) - (entry.Stored is null ? 0 : 1) + (entry.Drawn is null ? 0 : 1) > SparePartsCap)
                return ActionResult.Reject("The yard's spare pool is full.");
            MoveSpares(port, entry.Stored, entry.Drawn);
        }

        Of(Banner.Freehold).Credits += entry.NetCost;
        port.Funds -= entry.NetCost;
        RecordEconomy(EconomyEntryKind.Refit, ship.Sector, Banner.Freehold, EconomyAccount.Exchange,
            EconomyAccount.Faction, entry.NetCost, ship: ship.Id);
        ship.Fit = entry.PreviousFit;
        ship.Shield = Math.Min(ship.Shield, ship.MaximumShield);
        State.RefitUndo.RemoveAt(idx);
        return ActionResult.Accept($"Undid last refit on {ship.Name} (100% reversed).");
    }
}

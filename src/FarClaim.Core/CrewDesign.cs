namespace FarClaim.Core;

public enum FuelPolicy { Standard, FollowHelm, Conserve, TopOff }
public enum ReturnLoad { Standard, Half, Full }
public readonly record struct CrewPlan(FuelPolicy Fuel, ReturnLoad Dispatch)
{
    public bool Valid() => Enum.IsDefined(Fuel) && Enum.IsDefined(Dispatch);
}

public sealed record SetCrest(SquadronId Squadron, Insignia Crest) : Command;
public sealed record SetReplacement(SquadronId Squadron, Hull Hull, Fitting? Design) : Command;
public sealed record PaintYard(SectorId Yard, Livery Colors, ShipId[] Ships) : Command;

public sealed partial class Campaign
{
    public Insignia WingCrest(ShipId ship)
    {
        if (State.Squadrons is { } wings)
            foreach (var wing in wings)
                if (wing.Crest != Insignia.None && wing.Members.Contains(ship)) return wing.Crest;
        return Insignia.None;
    }

    private ActionResult ChangeCrest(SetCrest cmd)
    {
        if (FindSquadron(cmd.Squadron) is not { } wing || !Enum.IsDefined(cmd.Crest))
            return ActionResult.Reject("Select a wing and a valid crest.");
        wing.Crest = cmd.Crest;
        return ActionResult.Accept($"{wing.Name} · wing emblem {cmd.Crest}");
    }

    public int RefuelAt(Ship ship)
    {
        var policy = ship.Fit.CrewPlan.Fuel;
        if (policy == FuelPolicy.FollowHelm && ship.Banner == Banner.Freehold)
            policy = Flagship.Fit.CrewPlan.Fuel;
        return policy switch { FuelPolicy.Conserve => 3, FuelPolicy.TopOff => 12, _ => 10 };
    }

    public static int DispatchAt(Ship ship) => ship.Fit.CrewPlan.Dispatch switch
    {
        ReturnLoad.Full => ship.Capacity,
        ReturnLoad.Half => ship.Capacity / 2,
        _ => Math.Max(7, ship.Capacity * 3 / 4)
    };

    private ActionResult SetSquadronDesign(SetReplacement cmd)
    {
        if (FindSquadron(cmd.Squadron) is not { } squad || !squad.TargetHulls.ContainsKey(cmd.Hull))
            return ActionResult.Reject("Select a squadron using this hull.");
        if (cmd.Design is { } design)
        {
            if (WorkshopBlocker(cmd.Hull, design) is { } reason) return ActionResult.Reject(reason);
            squad.Replacements ??= [];
            squad.Replacements[cmd.Hull] = design;
        }
        else squad.Replacements?.Remove(cmd.Hull);
        return ActionResult.Accept($"{squad.Name} will use the {(cmd.Design is null ? "factory" : "custom")} pattern for future reinforcements.");
    }

    private ActionResult PaintShips(PaintYard cmd)
    {
        if (!Valid(cmd.Yard) || cmd.Ships is not { Length: > 0 } || cmd.Ships.Length > MaximumShips || !cmd.Colors.Valid())
            return ActionResult.Reject("Select a yard and a valid palette.");
        var group = new HashSet<ShipId>();
        foreach (var id in cmd.Ships)
            if (!group.Add(id) || Find(id) is not { Alive: true, Banner: Banner.Freehold } ship ||
                ship.Sector != cmd.Yard || !CanServiceAtYard(ship))
                return ActionResult.Reject("Keep the selected fleet at the service yard.");
        var painted = 0;
        foreach (var id in cmd.Ships)
        {
            var ship = Find(id)!;
            var look = ship.Fit.Paintwork with { Hull = cmd.Colors.Hull, Trim = cmd.Colors.Trim, Trail = cmd.Colors.Trail };
            if (look == ship.Fit.Paintwork) continue;
            RecordRefitUndo(id, cmd.Yard, ship.Fit, 0);
            ship.Fit = ship.Fit with { Paintwork = look };
            painted++;
        }
        return painted == 0 ? ActionResult.Reject("All ships already wear these colors.") :
            ActionResult.Accept($"Applied the palette to {painted} ship(s). Undo per vessel.");
    }
}

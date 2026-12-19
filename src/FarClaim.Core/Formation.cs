using System.Numerics;

namespace FarClaim.Core;

public enum WingShape { Loose, Column, Line, Hold }
public enum Departure { Standard, Together, Ready }
public readonly record struct WingPlan(WingShape Shape, bool Wide, Vector2 Anchor = default)
{
    public int Spacing => Wide ? 160 : 100;
}
public readonly record struct WingStatus(int Ready, int Closing, int Blocked, string? Reason)
{
    public int Total => Ready + Closing + Blocked;
}

public sealed record FormWing(WingShape Shape, bool Wide) : Command;

public sealed partial class Campaign
{
    private bool WingMember(Ship ship) => ship.Alive && ship.Banner == Banner.Freehold &&
        ship.Order.Duty == Duty.Escort && ship.Order.Ward == State.Flagship;

    private string? WingBlocker(Ship ship) => !CanEscort(ship) ? "crew or withdrawal" :
        ship.Fuel <= 0 ? "needs fuel" : ship.Docked ? "berthed" :
        ship.TransitSeconds > 0 || ship.Sector != Flagship.Sector ? "outside sector" :
        Vector2.DistanceSquared(ship.Position, Flagship.Position) > WardRange * WardRange ? "closing" : null;

    public WingStatus WingReadiness()
    {
        int ready = 0, waiting = 0, blocked = 0;
        string? reason = null;
        foreach (var ship in State.Ships)
        {
            if (!WingMember(ship)) continue;
            var issue = WingBlocker(ship);
            if (issue == null) { ready++; continue; }
            if (issue == "closing") waiting++;
            else blocked++;
            reason ??= $"{ship.Name} {issue}";
        }
        return new(ready, waiting, blocked, reason);
    }

    private ActionResult SetWing(FormWing command)
    {
        if (!Enum.IsDefined(command.Shape)) return ActionResult.Reject("Unknown formation.");
        if (!State.Ships.Any(WingMember)) return ActionResult.Reject("Assign an escort to the flagship in Fleet first.");
        State.Wing = new(command.Shape, command.Wide, command.Shape == WingShape.Hold ? Flagship.Position : default);
        return ActionResult.Accept($"Escort formation · {command.Shape} · {State.Wing.Spacing} u");
    }

    private static Vector2 WingOffset(WingPlan plan, Vector2 axis, int slot)
    {
        var side = new Vector2(-axis.Y, axis.X);
        var row = slot / 6;
        var place = slot % 6;
        var across = (place / 2 + 1) * (place % 2 == 0 ? 1 : -1);
        return plan.Shape == WingShape.Column
            ? (side * (row == 0 ? 0 : (row + 1) / 2 * (row % 2 == 0 ? 1 : -1)) - axis * (place + 1)) * plan.Spacing
            : (side * across - axis * row) * plan.Spacing;
    }

    private Vector2 WingGoal(Ship escort, Ship ward)
    {
        var plan = State.Wing;
        var slot = 0;
        foreach (var other in State.Ships)
            if (other.Id.Value < escort.Id.Value && WingMember(other) && other.Sector == escort.Sector && other.TransitSeconds == 0)
                slot++;
        var axis = ward.Velocity.LengthSquared() > 25 ? Vector2.Normalize(ward.Velocity) : Unit(ward.Heading);
        var point = plan.Shape == WingShape.Hold ? plan.Anchor : ward.Position + ward.Velocity * .45f;
        point += WingOffset(plan, plan.Shape == WingShape.Hold ? Vector2.UnitX : axis, slot);
        return point.LengthSquared() > (Radius - 200) * (Radius - 200) ? Vector2.Normalize(point) * (Radius - 200) : point;
    }

    private ActionResult? PlanDeparture(Departure departure, SectorId destination, out List<(Ship Ship, Vector2 Point)>? arrivals)
    {
        arrivals = null;
        if (departure == Departure.Standard) return null;
        if (!Enum.IsDefined(departure)) return ActionResult.Reject("Unknown departure.");
        var status = WingReadiness();
        if (status.Total == 0) return ActionResult.Reject("No escorts assigned to the flagship.");
        if (status.Ready == 0 || departure == Departure.Together && status.Ready != status.Total)
            return ActionResult.Reject($"Wing {status.Ready}/{status.Total} ready · {status.Reason}.");
        var center = GatePosition(destination, Flagship.Sector) * .93f;
        var axis = -Vector2.Normalize(center);
        var slots = new List<(Ship Ship, Vector2 Point)>(status.Ready);
        var sector = At(destination);
        foreach (var escort in State.Ships.Where(WingMember).OrderBy(s => s.Id.Value))
        {
            if (WingBlocker(escort) != null) continue;
            var offset = State.Wing.Shape is WingShape.Loose or WingShape.Hold ? escort.Position - Flagship.Position :
                WingOffset(State.Wing, axis, slots.Count);
            var point = center + offset;
            var gap = ShipRadius(escort) + MaximumShipRadius + 6;
            bool Clear(Vector2 p) => p.Length() <= Radius - ShipRadius(escort) && Vector2.Distance(p, center) >= gap &&
                !sector.Rocks.Any(r => Vector2.Distance(r.Position, p) < r.Bounds + ShipRadius(escort) + 6) &&
                !State.Ships.Any(s => s.Alive && s.Sector == destination && s.TransitSeconds == 0 && Vector2.Distance(s.Position, p) < gap) &&
                !slots.Any(s => Vector2.Distance(s.Point, p) < gap);
            for (var i = 0; i < 96 && !Clear(point); i++)
                point = center + Unit(i * MathF.Tau / 12) * ((i / 12 + 1) * State.Wing.Spacing);
            if (!Clear(point)) return ActionResult.Reject("Arrival crowded · use an ordinary jump.");
            slots.Add((escort, point));
        }
        arrivals = slots;
        return null;
    }
}

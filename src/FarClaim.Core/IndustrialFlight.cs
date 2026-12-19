using System.Numerics;

namespace FarClaim.Core;

public sealed record ToggleTowAnchor : Command;
public sealed record ToggleStowedTools : Command;

public sealed partial class Campaign
{
    public const int TowCaptureRange = 150;
    private const int TowReleaseRange = 245;
    private const int EquipmentChangeDelay = 90;

    public Flotsam? TowedCargo => Local.Flotsam.Find(static item => item.Towed);

    private float ManeuveringMass(Ship ship) =>
        FlightDynamics.Mass(ship) + Math.Min(150, (TowedCargo?.Units ?? 0) * 3f);

    // The circle every hull without a modular layout has always used against rock.
    public static float RockCircle(Ship ship) => ship.ToolsStowed ? 10 : 12;

    // Entrance clearance a cut must leave for this hull; a modular hull's comes from its occupied cells.
    public static float PilotClearance(Ship ship) => HullFootprint.Clearance(ship, RockCircle(ship));

    // Bounding radius of the rock-contact footprint.
    public static float PilotReach(Ship ship) => HullFootprint.Bounds(ship, RockCircle(ship));

    private ActionResult SwitchStowedTools()
    {
        var ship = Flagship;
        if (ship.Docked || !ship.Alive) return ActionResult.Reject("Change flight configuration in open space.");
        if ((ship.ToolsStowed || ship.ToolsChangeTick != 0) && State.Tick - ship.ToolsChangeTick < EquipmentChangeDelay)
            return ActionResult.Reject("Wait for the equipment latch.");
        if (TowedCargo != null) return ActionResult.Reject("Release the tow anchor before stowing equipment.");
        ship.ToolsStowed = !ship.ToolsStowed;
        ship.ToolsChangeTick = State.Tick;
        ClearPulse();
        return ActionResult.Accept(ship.ToolsStowed
            ? "Tools stowed. Lighter steering. Cutters, vapor scoop and tractor offline."
            : "Tools deployed. Cutters, vapor scoop and tractor ready.");
    }

    private ActionResult SwitchTowAnchor()
    {
        var ship = Flagship;
        if (TowedCargo is { } attached)
        {
            attached.Towed = false;
            return ActionResult.Accept("Tow released.");
        }
        if (ship.Docked || !ship.Alive || ship.ToolsStowed) return ActionResult.Reject("Deploy the tools in open space.");
        Flotsam? nearest = null;
        var limit = (float)TowCaptureRange * TowCaptureRange;
        foreach (var item in Local.Flotsam)
        {
            var distance = Vector2.DistanceSquared(ship.Position, item.Position);
            if (item.Units <= 0 || distance > limit || CargoLineBlocked(ship, item, distance)) continue;
            nearest = item;
            limit = distance;
        }
        if (nearest == null) return ActionResult.Reject($"No clear tow target within {TowCaptureRange} u.");
        nearest.Towed = true;
        ship.TravelTicks = 0;
        return ActionResult.Accept($"Tow secured · {nearest.Units} t {MaterialName(nearest.Material)}. Dock at a Freehold depot to offload.");
    }

    private bool CargoLineBlocked(Ship ship, Flotsam item, float distanceSquared) =>
        distanceSquared > 1 && CastRocksActive(Local, ship.Position,
            Vector2.Normalize(item.Position - ship.Position), MathF.Sqrt(distanceSquared)) != null;

    private bool UpdateTow(Ship ship, Flotsam item)
    {
        var distance = Vector2.DistanceSquared(ship.Position, item.Position);
        if (ship.Docked || distance > TowReleaseRange * TowReleaseRange || CargoLineBlocked(ship, item, distance))
        {
            item.Towed = false;
            Report("Tow released · anchor out of range or line obstructed.", NoticeKind.Alert);
            return false;
        }
        var target = ship.Position - Unit(ship.Heading) * 60;
        var pull = (target - item.Position) * 6 + (ship.Velocity - item.Velocity) * 5;
        var limit = 270f / MathF.Sqrt(item.Units);
        if (pull.LengthSquared() > limit * limit) pull = Vector2.Normalize(pull) * limit;
        item.Velocity += pull * StepTime;
        item.TicksLeft = Math.Max(item.TicksLeft, TicksPerSecond);
        return true;
    }

    private string? OffloadTow(Ship ship)
    {
        if (TowedCargo is not { } item) return null;
        var port = Local.Port;
        if (port is not { Owner: Banner.Freehold }) return "Release the tow or use a Freehold berth.";
        var distance = Vector2.DistanceSquared(ship.Position, item.Position);
        if (distance > TowCaptureRange * TowCaptureRange || CargoLineBlocked(ship, item, distance))
            return "Bring the tow within 150 u and clear the line before docking.";
        if (AvailableCapacity(ship.Sector, false) < item.Units) return $"Clear {item.Units} t of depot room or release the tow.";
        port.Stock = port.Stock.Add(item.Material, item.Units);
        RecordStockFlow(port, item.Material, StockPool.Depot, item.Units);
        State.Progress.Delivered += item.Units;
        ship.TonsDelivered += item.Units;
        Local.Flotsam.Remove(item);
        flotsamGridDirty = true;
        return null;
    }
}

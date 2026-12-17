using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Research note 39: quick orders for the flagship's wing, issued from the
// cockpit without opening a deck.
public enum WingOrder { Cover, Attack, Regroup, Hold }

// The active quick order. A null command on the campaign means Cover, the
// escorts' ordinary behaviour.
public sealed record WingCommand(WingOrder Order, SectorId Sector, ShipId? Target = null, Vector2 Anchor = default,
    long IssuedAt = 0);

public sealed record OrderWing(WingOrder Order, ShipId? Target = null) : FleetOrderCommand
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Order) ? ActionResult.Reject("Unknown wing order.")
        : Target is { Value: <= 0 } ? ActionResult.Reject("Unknown wing target.")
        : WellFormed;
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WingCommand? WingCommand { get; set; }
}

public sealed partial class Campaign
{
    private const int RegroupTimeoutSeconds = 45;
    private const float RegroupRange = WardRange * .7f;

    public WingOrder ActiveWingOrder => State.WingCommand?.Order ?? WingOrder.Cover;

    public Ship? WingAttackTarget =>
        State.WingCommand is { Order: WingOrder.Attack, Target: { } id } ? Find(id) : null;

    private bool ValidWingTarget(Ship target, SectorId sector) =>
        target.Alive && target.Banner != Banner.Freehold && target.Sector == sector && target.TransitSeconds == 0 &&
        Between(Banner.Freehold, target.Banner) == Relation.War;

    // The focus target first; otherwise the nearest hostile, with contacts
    // ahead of the flagship's nose weighted closer than those behind it.
    public Ship? PickWingTarget()
    {
        var flagship = Flagship;
        if (GetFocusTarget(flagship.Sector) is { } focus && Find(focus) is { } focused && ValidWingTarget(focused, flagship.Sector))
            return focused;
        Ship? best = null;
        var bestScore = float.PositiveInfinity;
        var nose = Unit(flagship.Heading);
        foreach (var ship in State.Ships)
        {
            if (!ValidWingTarget(ship, flagship.Sector)) continue;
            var delta = ship.Position - flagship.Position;
            var score = delta.LengthSquared() * (Vector2.Dot(delta, nose) >= 0 ? 1f : 2.25f);
            if (score < bestScore || score == bestScore && best is not null && ship.Id.Value < best.Id.Value)
            {
                bestScore = score;
                best = ship;
            }
        }
        return best;
    }

    private ActionResult IssueWingOrder(OrderWing command)
    {
        if (!State.Ships.Any(WingMember)) return ActionResult.Reject("Assign an escort to the flagship in Fleet first.");
        var flagship = Flagship;
        if (command.Order != WingOrder.Cover && flagship.TransitSeconds > 0)
            return ActionResult.Reject("Wing orders wait until the flagship leaves the lane.");
        switch (command.Order)
        {
            case WingOrder.Attack:
                var target = command.Target is { } id ? Find(id) : PickWingTarget();
                if (target is null)
                    return ActionResult.Reject(command.Target is null ? "No hostile contact for the wing to attack." : "Wing target lost.");
                if (!ValidWingTarget(target, flagship.Sector))
                    return ActionResult.Reject($"{target.Name} is not a hostile contact in this sector.");
                State.WingCommand = new(WingOrder.Attack, flagship.Sector, target.Id, default, State.Tick);
                return ActionResult.Accept($"Wing order · attack {target.Name}.");
            case WingOrder.Regroup:
                State.WingCommand = new(WingOrder.Regroup, flagship.Sector, null, default, State.Tick);
                return ActionResult.Accept("Wing order · break off and regroup on the flagship.");
            case WingOrder.Hold:
                State.WingCommand = new(WingOrder.Hold, flagship.Sector, null, flagship.Position, State.Tick);
                return ActionResult.Accept("Wing order · hold this position.");
            default:
                State.WingCommand = null;
                return ActionResult.Accept("Wing order · cover the flagship.");
        }
    }

    private WingCommand? WingCommandFor(Ship ship) =>
        State.WingCommand is { } command && command.Sector == ship.Sector && WingMember(ship) ? command : null;

    // Tactical override, called once per wing member per tick after ordinary
    // target selection. Attack forces the ordered target, Regroup holds fire
    // and Hold only answers contacts already inside weapon range.
    private Ship? ApplyWingOrder(Ship ship, Ship? enemy, float fireRange)
    {
        if (WingCommandFor(ship) is not { } command) return enemy;
        return command.Order switch
        {
            WingOrder.Attack => WingAttackTarget is { } target && ValidWingTarget(target, ship.Sector) ? target : enemy,
            WingOrder.Regroup => null,
            WingOrder.Hold => enemy is not null &&
                Vector2.DistanceSquared(enemy.Position, ship.Position) <= fireRange * fireRange ? enemy : null,
            _ => enemy
        };
    }

    // Station for Regroup and Hold; null leaves the ordinary escort goal.
    private Vector2? WingOrderGoal(Ship ship, Ship flagship)
    {
        if (WingCommandFor(ship) is not { Order: WingOrder.Regroup or WingOrder.Hold } command) return null;
        var slot = 0;
        foreach (var other in State.Ships)
            if (other.Id.Value < ship.Id.Value && WingMember(other) && other.Sector == ship.Sector && other.TransitSeconds == 0)
                slot++;
        Vector2 point;
        if (command.Order == WingOrder.Hold)
            point = command.Anchor + WingOffset(new(WingShape.Hold, State.Wing.Wide), Vector2.UnitX, slot);
        else
        {
            var plan = State.Wing.Shape is WingShape.Loose or WingShape.Hold ? new WingPlan(WingShape.Line, State.Wing.Wide) : State.Wing;
            var axis = flagship.Velocity.LengthSquared() > 25 ? Vector2.Normalize(flagship.Velocity) : Unit(flagship.Heading);
            point = flagship.Position + flagship.Velocity * .45f + WingOffset(plan, axis, slot);
        }
        return point.LengthSquared() > (Radius - 200) * (Radius - 200) ? Vector2.Normalize(point) * (Radius - 200) : point;
    }

    // A holding escort keeps station while it shoots instead of orbiting out.
    private Vector2 WingHoldVelocity(Ship ship, Ship flagship, Vector2 desired, float maxSpeed)
    {
        if (WingCommandFor(ship) is not { Order: WingOrder.Hold } || WingOrderGoal(ship, flagship) is not { } station)
            return desired;
        var toStation = station - ship.Position;
        var distance = toStation.Length();
        return distance < 4 ? Vector2.Zero : toStation / distance * (maxSpeed * Math.Clamp(distance / 90f, .2f, 1f));
    }

    private void StepWingOrder()
    {
        if (State.WingCommand is not { } command) return;
        var flagship = Flagship;
        if (!flagship.Alive || command.Sector != flagship.Sector || !State.Ships.Any(WingMember))
        {
            State.WingCommand = null;
            return;
        }
        switch (command.Order)
        {
            case WingOrder.Attack when WingAttackTarget is not { } target || !ValidWingTarget(target, command.Sector):
                State.WingCommand = null;
                Report("Wing target down or gone · covering the flagship.");
                break;
            case WingOrder.Regroup:
                var gathered = State.Ships.Where(ship => WingMember(ship) && ship.Sector == flagship.Sector && ship.TransitSeconds == 0 && !ship.Docked)
                    .All(ship => Vector2.DistanceSquared(ship.Position, flagship.Position) <= RegroupRange * RegroupRange);
                if (gathered || State.Tick - command.IssuedAt >= RegroupTimeoutSeconds * TicksPerSecond)
                {
                    State.WingCommand = null;
                    Report(gathered ? "Wing regrouped · covering the flagship." : "Wing regroup timed out · covering the flagship.");
                }
                break;
        }
    }

    private static void ValidateWingOrder(CampaignState state)
    {
        if (state.WingCommand is not { } command) return;
        if (!Enum.IsDefined(command.Order) || command.Order == WingOrder.Cover || !Valid(command.Sector) ||
            command.IssuedAt < 0 || command.IssuedAt > state.Tick || !Finite(command.Anchor) ||
            command.Anchor.LengthSquared() > Radius * Radius ||
            (command.Order == WingOrder.Attack) != command.Target is not null ||
            command.Target is { } target && (target.Value <= 0 || target.Value >= state.NextShip))
            throw new InvalidDataException("Invalid wing order.");
    }
}

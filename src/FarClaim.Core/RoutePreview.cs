namespace FarClaim.Core;

public enum RouteCondition { Ready, WaitingForLane, WaitingForFuel, MissingPort, MissingCrew, Invalid }

public readonly record struct OrderRoutePreview(
    SectorId Start, SectorId Target, SectorId[] Approach, SectorId[] Transfer,
    SectorId? CommittedHop, int Fuel, int NextHops, RouteCondition Condition)
{
    public bool CanTransmit => Condition is not (RouteCondition.Invalid or RouteCondition.MissingCrew);
}

public sealed partial class Campaign
{
    public OrderRoutePreview PreviewOrder(ShipId id, Order order)
    {
        var ship = Find(id);
        if (ship is not { Alive: true, Banner: Banner.Freehold } || id == State.Flagship ||
            !Valid(order.Source) || !Valid(order.Destination) || !Enum.IsDefined(order.Material) ||
            order.Duty is not (Duty.Haul or Duty.Mine or Duty.Patrol or Duty.Escort or Duty.Assault) ||
            order.Duty == Duty.Haul && order.Source == order.Destination)
            return new(default, default, [], [], null, 0, 0, RouteCondition.Invalid);

        var dangerous = order.Duty is Duty.Patrol or Duty.Escort or Duty.Assault;
        SectorId? committed = ship.TransitSeconds > 0 ? ship.Next : null;
        var start = committed ?? ship.Sector;
        var target = order.Duty switch
        {
            Duty.Haul when ship.Cargo[order.Material] > 0 => order.Destination,
            Duty.Mine when ship.Cargo.Total >= Math.Max(7, ship.Capacity * 3 / 4) => order.Destination,
            Duty.Patrol or Duty.Escort when order == ship.Order && ship.OutboundWatch => order.Destination,
            _ => order.Source
        };

        var hasApproach = TryPlanLane(start, target, ship.Banner, dangerous, out var approach);
        var hasTransfer = TryPlanLane(order.Source, order.Destination, ship.Banner, dangerous, out var transfer);
        var destination = At(order.Destination).Port;
        var deliveryMissing = destination is null || !Accessible(ship.Banner, order.Destination) ||
            (destination.Owner != ship.Banner || order.SettleAtExchange) && !destination.Has(Facility.Exchange);
        var missingPorts = order.Duty == Duty.Haul &&
            (At(order.Source).Port is null || !Accessible(ship.Banner, order.Source) || deliveryMissing) ||
            order.Duty == Duty.Mine && deliveryMissing;
        var waitingAtOrigin = start == target && target == order.Source && target != order.Destination &&
            order.Duty is Duty.Haul or Duty.Mine or Duty.Patrol or Duty.Escort;
        var fuelNeeded = waitingAtOrigin ? transfer.Length : approach.Length;
        var condition = ship.Crew < ship.RequiredCrew ? RouteCondition.MissingCrew :
            missingPorts ? RouteCondition.MissingPort :
            !hasApproach || !hasTransfer ? RouteCondition.WaitingForLane :
            fuelNeeded > ship.Fuel ? RouteCondition.WaitingForFuel : RouteCondition.Ready;
        return new(start, target, approach, transfer, committed, ship.Fuel, fuelNeeded, condition);
    }

    private bool TryPlanLane(SectorId from, SectorId target, Banner banner, bool dangerous, out SectorId[] path)
    {
        Span<SectorId> buffer = stackalloc SectorId[Catalog.SectorCount];
        var found = FindLane(from, target, banner, dangerous, buffer, out _, out var hops);
        path = found ? buffer[..hops].ToArray() : [];
        return found;
    }
}

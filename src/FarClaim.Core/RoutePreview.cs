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
    public OrderRoutePreview PreviewOrder(ShipId id, Order order) => PreviewOrder(id, order, null);

    private OrderRoutePreview PreviewOrder(ShipId id, Order order, ProposedPosture? proposal)
    {
        var ship = Find(id);
        if (ship is not { Alive: true, Banner: Banner.Freehold } || id == State.Flagship ||
            !Valid(order.Source) || !Valid(order.Destination) || !order.ValidateShape().Ok ||
            order.Autonomy.Mode == OrderMode.DeliverOnce && order.Autonomy.Tons > ship.Capacity ||
            order.Duty is not (Duty.Haul or Duty.Mine or Duty.Patrol or Duty.Escort or Duty.Assault) ||
            order.Duty == Duty.Haul && order.Source == order.Destination)
            return new(default, default, [], [], null, 0, 0, RouteCondition.Invalid);

        var dangerous = order.Duty is Duty.Patrol or Duty.Escort or Duty.Assault;
        SectorId? committed = ship.TransitSeconds > 0 ? ship.Next : null;
        var start = committed ?? ship.Sector;
        if (order.Ward is { } wardId)
        {
            if (order.Duty != Duty.Escort || Find(wardId) is not { } ward || !CanEscortWard(ship, ward))
                return new(start, start, [], [], committed, ship.Fuel, 0, RouteCondition.Invalid);
            var rendezvous = ward.TransitSeconds > 0 ? ward.Next : ward.Sector;
            var reachable = TryPlanLane(start, rendezvous, ship.Banner, true, out var rendezvousPath, proposal);
            var status = !reachable ? RouteCondition.WaitingForLane : rendezvousPath.Length > ship.Fuel
                ? RouteCondition.WaitingForFuel : RouteCondition.Ready;
            return new(start, rendezvous, rendezvousPath, [], committed, ship.Fuel, rendezvousPath.Length, status);
        }
        if (order.Autonomy.Mode == OrderMode.MineUntilFull && ship.Cargo.Total >= ship.Capacity)
            return new(start, start, [], [], committed, ship.Fuel, 0, RouteCondition.Ready);
        var target = order.Duty switch
        {
            Duty.Haul when ship.Cargo[order.Material] > 0 && (order.Autonomy.Mode != OrderMode.DeliverOnce ||
                ship.Cargo[order.Material] >= order.Autonomy.Tons) => order.Destination,
            Duty.Mine when order.Autonomy.Mode != OrderMode.MineUntilFull &&
                ship.Cargo.Total >= Math.Max(7, ship.Capacity * 3 / 4) => order.Destination,
            Duty.Patrol or Duty.Escort when order == ship.Order && ship.OutboundWatch => order.Destination,
            _ => order.Source
        };

        var hasApproach = TryPlanLane(start, target, ship.Banner, dangerous, out var approach, proposal);
        SectorId[] transfer = [];
        var holdsInBelt = order.Autonomy.Mode == OrderMode.MineUntilFull;
        var hasTransfer = holdsInBelt || TryPlanLane(order.Source, order.Destination, ship.Banner, dangerous, out transfer, proposal);
        var destination = At(order.Destination).Port;
        var deliveryMissing = destination is null || RelationFor(ship.Banner, destination.Owner, proposal) == Relation.War ||
            (destination.Owner != ship.Banner || order.SettleAtExchange) && !destination.Has(Facility.Exchange);
        var missingPorts = order.Duty == Duty.Haul &&
            (At(order.Source).Port is not { } origin || RelationFor(ship.Banner, origin.Owner, proposal) == Relation.War ||
                order.Autonomy.Mode == OrderMode.SellAboveReserve && origin.Owner != ship.Banner || deliveryMissing) ||
            order.Duty == Duty.Mine && !holdsInBelt && deliveryMissing;
        var waitingAtOrigin = start == target && target == order.Source && target != order.Destination &&
            order.Duty is Duty.Haul or Duty.Mine or Duty.Patrol or Duty.Escort;
        var fuelNeeded = waitingAtOrigin ? transfer.Length : approach.Length;
        var condition = ship.Crew < ship.RequiredCrew ? RouteCondition.MissingCrew :
            missingPorts ? RouteCondition.MissingPort :
            !hasApproach || !hasTransfer ? RouteCondition.WaitingForLane :
            fuelNeeded > ship.Fuel ? RouteCondition.WaitingForFuel : RouteCondition.Ready;
        return new(start, target, approach, transfer, committed, ship.Fuel, fuelNeeded, condition);
    }

    private bool TryPlanLane(SectorId from, SectorId target, Banner banner, bool dangerous, out SectorId[] path,
        ProposedPosture? proposal)
    {
        Span<SectorId> buffer = stackalloc SectorId[Catalog.SectorCount];
        var found = FindLane(from, target, banner, dangerous, buffer, out _, out var hops, proposal);
        path = found ? buffer[..hops].ToArray() : [];
        return found;
    }
}

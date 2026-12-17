namespace FarClaim.Core;

public enum RouteCondition { Ready, WaitingForLane, WaitingForFuel, MissingPort, MissingCrew, Invalid }

public readonly record struct OrderRoutePreview(
    SectorId Start, SectorId Target, SectorId[] Approach, SectorId[] Transfer,
    SectorId? CommittedHop, int Fuel, int NextHops, RouteCondition Condition,
    int CompetingCommitments = 0, int AchievableTons = 0, int MinArrivalSeconds = -1,
    int MaxArrivalSeconds = -1, int FuelShortfall = 0, int ReplacementCells = 0)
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
            order.Duty is not (Duty.Haul or Duty.Mine or Duty.Salvage or Duty.Patrol or Duty.Escort or Duty.Assault) ||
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
            return Enrich(new(start, rendezvous, rendezvousPath, [], committed, ship.Fuel, rendezvousPath.Length, status), ship, order);
        }
        if (order.Autonomy.Mode == OrderMode.MineUntilFull && ship.Cargo.Total >= ship.Capacity)
            return Enrich(new(start, start, [], [], committed, ship.Fuel, 0, RouteCondition.Ready), ship, order);
        var target = order.Duty switch
        {
            Duty.Haul when ship.Cargo[order.Material] > 0 && (order.Autonomy.Mode != OrderMode.DeliverOnce ||
                ship.Cargo[order.Material] >= order.Autonomy.Tons) => order.Destination,
            Duty.Mine when order.Autonomy.Mode != OrderMode.MineUntilFull &&
                ship.Cargo.Total >= Math.Max(7, ship.Capacity * 3 / 4) => order.Destination,
            Duty.Salvage when ship.Cargo.Total >= ship.Capacity * 2 / 3 => order.Destination,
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
            order.Duty == Duty.Mine && !holdsInBelt && deliveryMissing ||
            order.Duty == Duty.Salvage && deliveryMissing;
        var waitingAtOrigin = start == target && target == order.Source && target != order.Destination &&
            order.Duty is Duty.Haul or Duty.Mine or Duty.Salvage or Duty.Patrol or Duty.Escort;
        var fuelNeeded = waitingAtOrigin ? transfer.Length : approach.Length;
        var condition = ship.Crew < ship.RequiredCrew ? RouteCondition.MissingCrew :
            missingPorts ? RouteCondition.MissingPort :
            !hasApproach || !hasTransfer ? RouteCondition.WaitingForLane :
            fuelNeeded > ship.Fuel ? RouteCondition.WaitingForFuel : RouteCondition.Ready;
        return Enrich(new(start, target, approach, transfer, committed, ship.Fuel, fuelNeeded, condition), ship, order);
    }

    // Completes the order preview with the shared read model used by both the Fleet
    // and Atlas editors: competing commitments, achievable quantity, bounded arrival
    // estimates and the fuel/replacement consequence of a short tank.
    private OrderRoutePreview Enrich(OrderRoutePreview preview, Ship ship, Order order)
    {
        if (preview.Condition == RouteCondition.Invalid) return preview;
        var competing = 0;
        foreach (var other in State.Ships)
        {
            if (!other.Alive || other.Banner != ship.Banner || other.Id == ship.Id) continue;
            if (other.Shipment is { } booked && booked.Destination == order.Destination && booked.Material == order.Material)
            {
                competing++;
                continue;
            }
            if (order.Duty is Duty.Haul or Duty.Mine && other.Order.Duty == order.Duty &&
                other.Order.Source == order.Source && other.Order.Destination == order.Destination &&
                other.Order.Material == order.Material)
                competing++;
        }
        var achievable = 0;
        if (order.Duty == Duty.Haul)
        {
            var origin = At(order.Source).Port;
            var supply = origin is not null && Accessible(ship.Banner, order.Source)
                ? HaulOriginStock(ship.Banner, origin, order) : 0;
            var room = At(order.Destination).Port is { } buyer && Accessible(ship.Banner, order.Destination)
                ? Receiving(ship, order, order.Destination, order.Material, buyer) : 0;
            var holdRoom = Math.Max(0, ship.Capacity - ship.Cargo.Total);
            achievable = ship.Cargo[order.Material] + Math.Min(holdRoom, Math.Min(supply, room));
        }
        else if (order.Duty == Duty.Mine)
        {
            var holdRoom = Math.Max(0, ship.Capacity - ship.Cargo.Total);
            var belt = At(order.Source).Rocks.Where(rock => rock.Material == order.Material).Sum(rock => rock.Units);
            achievable = Math.Min(holdRoom, belt);
        }
        else if (order.Duty == Duty.Salvage)
        {
            var holdRoom = Math.Max(0, ship.Capacity - ship.Cargo.Total);
            var drift = At(order.Source).Flotsam.Where(static item => !item.Towed).Sum(static item => item.Units);
            achievable = Math.Min(holdRoom, drift);
        }
        else achievable = 0;
        var shortfall = Math.Max(0, preview.NextHops - preview.Fuel);
        var perCell = Valid(order.Source) ? Math.Max(1, FuelHopsPerCell(ship, order.Source)) : 12;
        var cells = shortfall == 0 ? 0 : (shortfall + perCell - 1) / perCell;
        var min = -1;
        var max = -1;
        if (preview.Condition == RouteCondition.Ready)
        {
            var routePath = preview.Approach.Length > 0 ? preview.Approach :
                preview.Target == preview.Start && preview.Transfer.Length > 0 ? preview.Transfer : preview.Approach;
            min = PathTravelSeconds(ship, preview.Start, routePath);
            max = min + (order.Duty is Duty.Haul or Duty.Mine ? 12 : 6);
        }
        return preview with
        {
            CompetingCommitments = competing, AchievableTons = achievable, MinArrivalSeconds = min,
            MaxArrivalSeconds = max, FuelShortfall = shortfall, ReplacementCells = cells
        };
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

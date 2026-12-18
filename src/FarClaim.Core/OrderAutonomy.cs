using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum OrderMode { Recurring, DeliverOnce, SellAboveReserve, MineUntilFull }

public readonly record struct OrderAutonomy(OrderMode Mode, int Tons)
{
    public const int MaximumTons = 250;

    public bool ValidFor(Order order) => Mode switch
    {
        OrderMode.Recurring => Tons == 0,
        OrderMode.DeliverOnce => order.Duty == Duty.Haul && order.StockTarget == 0 && Tons is > 0 and <= MaximumTons,
        OrderMode.SellAboveReserve => order.Duty == Duty.Haul && order.StockTarget == 0 &&
            order.SettleAtExchange && Tons is >= 0 and <= MaximumTons,
        OrderMode.MineUntilFull => order.Duty == Duty.Mine && !order.SettleAtExchange && Tons == 0,
        _ => false
    };
}

public sealed record OneOffDeliveryReceipt(SectorId Source, SectorId Destination, Material Material, int Units, int Payout, long At);

public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OneOffDeliveryReceipt? LastOneOffDelivery { get; set; }
}

public readonly record struct AutonomyPreview(int Aboard, int Supply, int Receiving, int Achievable, int Hops,
    int? TravelSeconds, string? Blocker, int CompetingCommitments = 0, int MinArrivalSeconds = -1,
    int MaxArrivalSeconds = -1, int FuelShortfall = 0, int ReplacementCells = 0);

public sealed partial class Campaign
{
    public static bool ExpectedAutonomyWait(Ship ship) => ship.Order.Autonomy.Mode switch
    {
        OrderMode.MineUntilFull => ship.Cargo.Total >= ship.Capacity && ship.Shipment is null && ship.Withdrawal is null,
        OrderMode.SellAboveReserve => ship.Voyage == Voyage.Waiting && ship.Status.StartsWith("Origin stock ", StringComparison.Ordinal),
        _ => false
    };

    public AutonomyPreview PreviewAutonomy(Ship ship, Order order)
    {
        if (!Valid(order.Source) || !Valid(order.Destination) || !order.Autonomy.ValidFor(order))
            return new(0, 0, 0, 0, 0, null, "Invalid autonomy order.");
        var preview = PreviewOrder(ship.Id, order);
        var hops = preview.Approach.Length + (preview.Target == order.Source ? preview.Transfer.Length : 0);
        int? seconds = preview.Condition == RouteCondition.Ready ? hops * LaneTravelSeconds(ship) : null;
        if (order.Autonomy.Mode == OrderMode.MineUntilFull)
        {
            var room = Math.Max(0, ship.Capacity - ship.Cargo.Total);
            var belt = At(order.Source).Rocks.Where(rock => rock.Material == order.Material).Sum(rock => rock.Units);
            return AutonomyResult(ship.Cargo[order.Material], belt, 0, Math.Min(room, belt), hops, seconds,
                room == 0 ? "Hold already full" : belt == 0 ? "No matching seam at the selected belt" : null, preview);
        }

        var aboard = ship.Cargo[order.Material];
        if (At(order.Destination).Port is not { } buyer || !Accessible(ship.Banner, order.Destination))
            return AutonomyResult(aboard, 0, 0, 0, hops, seconds, "Destination port unavailable", preview);
        if (order.Autonomy.Mode == OrderMode.SellAboveReserve && At(order.Source).Port?.Owner != ship.Banner)
            return AutonomyResult(aboard, 0, 0, 0, hops, seconds, "Sell above reserve needs an owned origin depot", preview);
        var origin = At(order.Source).Port;
        var supply = origin is not null && Accessible(ship.Banner, order.Source)
            ? HaulOriginStock(ship.Banner, origin, order) : 0;
        var receiving = Receiving(ship, order, order.Destination, order.Material, buyer);
        var loadable = aboard + Math.Min(Math.Max(0, ship.Capacity - ship.Cargo.Total), supply);
        var obtainable = Math.Min(loadable, receiving);
        var once = order.Autonomy.Mode == OrderMode.DeliverOnce;
        var required = order.Autonomy.Tons;
        var blocker = AutonomyBlocker(once, required, ship.Capacity, obtainable, preview.Condition);
        return AutonomyResult(aboard, supply, receiving, once ? Math.Min(obtainable, required) : obtainable,
            hops, seconds, blocker, preview);
    }

    private static string? AutonomyBlocker(bool once, int required, int capacity, int obtainable, RouteCondition condition)
    {
        if (once)
        {
            if (required > capacity) return "Requested quantity exceeds this hull's capacity";
            if (obtainable < required) return $"Can reserve {obtainable} of {required} t now";
        }
        if (obtainable == 0) return "Awaiting surplus stock or buyer intake";
        if (condition == RouteCondition.WaitingForLane) return "Waiting for a safe lane";
        if (condition == RouteCondition.WaitingForFuel) return "Waiting for fuel";
        return null;
    }

    private static AutonomyPreview AutonomyResult(int aboard, int supply, int receiving, int achievable, int hops,
        int? seconds, string? blocker, OrderRoutePreview preview) =>
        new(aboard, supply, receiving, achievable, hops, seconds, blocker, preview.CompetingCommitments,
            preview.MinArrivalSeconds, preview.MaxArrivalSeconds, preview.FuelShortfall, preview.ReplacementCells);

    private static int HaulSourceFloor(Banner banner, Port source, Order order)
    {
        if (source.Owner != banner) return 0;
        var material = order.Material;
        var defaultFloor = material is Material.Alloy or Material.Cells ? 10 : 4;
        var hasPolicy = source.Processing.SupplyPriority.HasValue;
        var policyFloor = hasPolicy
            ? source.Stock[material] - DepotSpendable(source, material, PortSupplyPriority.Market) : 0;
        if (order.Autonomy.Mode == OrderMode.SellAboveReserve)
            return Math.Max(order.Autonomy.Tons, policyFloor);
        return hasPolicy ? policyFloor : defaultFloor;
    }

    private static int HaulOriginStock(Banner banner, Port source, Order order) =>
        Math.Max(0, (source.Owner == banner ? source.Stock[order.Material] : source.MarketStock[order.Material]) -
            HaulSourceFloor(banner, source, order));
}

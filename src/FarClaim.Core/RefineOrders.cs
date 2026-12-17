using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Research note 19 (ship customization) left processing manual because a
// recurring depot-refinery chain needed cargo custody rules. A refine-and-return
// haul order is that chain for one crew: it carries raw ore or ice from an owned
// depot to an owned refinery, then brings the product back. Custody is the
// claim: the crew only takes back up to half the raw tonnage it fed in, which is
// the refinery's 2:1 yield, and only product made after it arrived: the stock
// already there when it unloaded is the baseline it leaves alone.
public sealed record RefineClaim(SectorId Refinery, Material Product, int Tons,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int? Baseline = null);

public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RefineClaim? RefineClaim { get; set; }
}

public sealed partial class Campaign
{
    public const int MaximumRefineClaim = 1000;

    public static Material? RefineProduct(Material raw) => raw switch
    {
        Material.Ore => Material.Alloy,
        Material.Ice => Material.Cells,
        _ => null
    };

    // Shape rules that hold for any refine order, whoever issues it.
    internal static string? RefineShapeBlocker(Order order) =>
        !order.Refine ? null
        : order.Duty != Duty.Haul ? "Only a haul order can refine and return."
        : RefineProduct(order.Material) is null ? "Refine and return carries ore or ice."
        : order.Source == order.Destination ? "Refine and return needs a depot and a different refinery."
        : order.SettleAtExchange || order.StockTarget != 0 || order.Autonomy.Mode != OrderMode.Recurring
            ? "Refine and return is a repeating depot order without a stock target."
            : null;

    // Port rules, checked when the order is given and each time it runs.
    public string? RefineRouteBlocker(Banner banner, Order order)
    {
        if (RefineShapeBlocker(order) is { } shape) return shape;
        if (!order.Refine) return null;
        if (At(order.Source).Port is not { Integrity: > 0 } depot || depot.Owner != banner)
            return "Refine and return starts at an owned depot.";
        if (At(order.Destination).Port is not { Integrity: > 0 } refinery || refinery.Owner != banner ||
            !refinery.Has(Facility.Refinery))
            return "Refine and return needs an owned, working refinery.";
        return null;
    }

    private void RefineOrder(Ship ship, long clock)
    {
        var order = ship.Order;
        var from = order.Source;
        var to = order.Destination;
        var raw = order.Material;
        if (RefineRouteBlocker(ship.Banner, order) is { } blocker)
        {
            Wait(ship, blocker);
            return;
        }
        var product = RefineProduct(raw)!.Value;
        var depot = At(from).Port!;
        var refinery = At(to).Port!;
        if (!FindLane(from, to, ship.Banner, false, out _, out _))
        {
            Wait(ship, "No safe lane · escort or reroute");
            return;
        }
        if (ship.RefineClaim is { } stale && (stale.Refinery != to || stale.Product != product))
            ship.RefineClaim = null;

        // Product aboard goes home, raw aboard goes to the furnace.
        if (ship.Cargo[product] > 0)
        {
            var units = Math.Min(ship.Cargo[product], Receiving(ship, from, product, depot));
            if (Book(ship, ship.Sector, from, product, units, 0, clock)) Carry(ship, ship.Shipment!, clock);
            else Wait(ship, $"{Catalog.Sector(from).Name} cannot take {MaterialName(product)}");
            return;
        }
        if (ship.Cargo[raw] > 0)
        {
            var units = Math.Min(ship.Cargo[raw], Receiving(ship, to, raw, refinery));
            if (Book(ship, ship.Sector, to, raw, units, 0, clock)) Carry(ship, ship.Shipment!, clock);
            else Wait(ship, $"{Catalog.Sector(to).Name} cannot take {MaterialName(raw)}");
            return;
        }

        if (ship.RefineClaim is { Tons: > 0 } claim)
        {
            if (!Move(ship, to)) return;
            // Stock used elsewhere lowers the baseline, so the crew is not
            // left waiting for product to refill someone else's share.
            var stock = refinery.Stock[product];
            var baseline = Math.Min(claim.Baseline ?? stock, stock);
            if (claim.Baseline != baseline) ship.RefineClaim = claim = claim with { Baseline = baseline };
            var batch = Math.Min(claim.Tons, Math.Min(ship.Capacity - ship.Cargo.Total, Receiving(ship, from, product, depot)));
            var ready = Math.Min(batch, stock - baseline);
            var smelting = DepotSpendable(refinery, raw, PortSupplyPriority.Industry) >= 2 && stock < ProductCap(refinery);
            // Wait for the whole batch while the furnace still has feed.
            if (ready < batch && smelting)
            {
                Wait(ship, $"Refining · {Math.Max(0, ready)}/{batch} t {MaterialName(product)} ready at {Catalog.Sector(to).Name}");
                return;
            }
            if (ready <= 0)
            {
                // A refinery with nothing left to smelt, or a full product store,
                // cannot settle the claim; release it so the run does not stall.
                if (batch > 0)
                {
                    ship.RefineClaim = null;
                    Wait(ship, $"Refinery idle · {claim.Tons} t {MaterialName(product)} claim released");
                }
                else Wait(ship, $"{Catalog.Sector(from).Name} cannot take {MaterialName(product)}");
                return;
            }
            if (!Book(ship, to, from, product, ready, 0, clock))
            {
                Wait(ship, $"{Catalog.Sector(from).Name} cannot take {MaterialName(product)}");
                return;
            }
            refinery.Stock = refinery.Stock.Add(product, -ready);
            RecordStockFlow(refinery, product, StockPool.Depot, -ready);
            ship.Cargo = ship.Cargo.Add(product, ready);
            ship.TripWagesPaid = false;
            TrackProofPickup(ship, to, product, ready);
            ship.RefineClaim = claim.Tons > ready ? claim with { Tons = claim.Tons - ready } : null;
            Carry(ship, ship.Shipment!, clock);
            return;
        }

        if (!Move(ship, from)) return;
        var room = ship.Capacity - ship.Cargo.Total;
        var available = Math.Max(0, depot.Stock[raw] - HaulSourceFloor(ship.Banner, depot, order));
        var amount = Math.Min(Math.Min(room, available), Receiving(ship, to, raw, refinery));
        amount -= amount % 2;
        if (amount < 2)
        {
            Wait(ship, room < 2 ? $"Hold full · {ship.Cargo.Total}/{ship.Capacity} t" :
                available < 2 ? $"Depot {MaterialName(raw)} {depot.Stock[raw]} t · refine run needs 2 t" :
                DeliveryBlocker(ship, to, raw, refinery));
            return;
        }
        if (!Book(ship, from, to, raw, amount, 0, clock))
        {
            Wait(ship, "Refinery cannot reserve space");
            return;
        }
        depot.Stock = depot.Stock.Add(raw, -amount);
        RecordStockFlow(depot, raw, StockPool.Depot, -amount);
        ship.Cargo = ship.Cargo.Add(raw, amount);
        ship.TripWagesPaid = false;
        TrackProofPickup(ship, from, raw, amount);
        ship.RefineClaim = new(to, product, Math.Min(MaximumRefineClaim, amount / 2));
        Carry(ship, ship.Shipment!, clock);
    }

    // A claim belongs to the refine order that made it; drop it once neither
    // the order nor a suspended copy of it refines at that port.
    private void StepRefineClaims()
    {
        foreach (var ship in State.Ships)
        {
            if (ship.RefineClaim is not { } claim) continue;
            if (!ship.Alive || !Owns(ship.Order, claim) && (ship.SuspendedOrder is not { } suspended || !Owns(suspended, claim)))
                ship.RefineClaim = null;
        }

        static bool Owns(Order order, RefineClaim claim) =>
            order.Refine && order.Destination == claim.Refinery && RefineProduct(order.Material) == claim.Product;
    }

    private static void ValidateRefineOrders(CampaignState state)
    {
        foreach (var ship in state.Ships)
        {
            if (RefineShapeBlocker(ship.Order) is not null ||
                ship.SuspendedOrder is { } suspended && RefineShapeBlocker(suspended) is not null ||
                ship.UnpaidOrder is { } unpaid && RefineShapeBlocker(unpaid) is not null ||
                ship.Posting?.Retained is { } retained && RefineShapeBlocker(retained) is not null)
                throw new InvalidDataException("Save has an invalid refine order.");
            if (ship.RefineClaim is { } claim && (!Valid(claim.Refinery) ||
                claim.Product is not (Material.Alloy or Material.Cells) || claim.Tons is < 1 or > MaximumRefineClaim || claim.Baseline is < 0 or > 100_000))
                throw new InvalidDataException("Save has an invalid refine claim.");
        }
        foreach (var squad in state.Squadrons ?? [])
            if (squad is not null && RefineShapeBlocker(squad.StandingOrder) is not null)
                throw new InvalidDataException("Save has an invalid refine order.");
    }
}

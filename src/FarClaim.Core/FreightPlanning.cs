namespace FarClaim.Core;

// Side-by-side planning for a haul route: a speculative spot run buys physical
// market stock and takes the current bid, while an escrowed freight contract
// locks a buyer payout and deadline before departure. Both rows use the same
// origin, destination, ware and hull so the player can compare them directly.
public readonly record struct SpotFreightPlan(bool Available, string? Blocker, int Units, int PurchaseCost,
    int Proceeds, int Net, int Hops, int EtaSeconds);

public readonly record struct EscrowedFreightPlan(bool Available, string? Blocker, int Units, int Purchase,
    int Payout, int Net, int Collateral, int Hops, int DeadlineSeconds, int EtaSeconds, bool OnTime);

public readonly record struct FreightPlan(SectorId Origin, SectorId Destination, Material Material,
    SpotFreightPlan Spot, EscrowedFreightPlan Contract)
{
    public bool AnyAvailable => Spot.Available || Contract.Available;
}

public sealed partial class Campaign
{
    public FreightPlan QuoteFreightPlan(ShipId shipId, SectorId origin, SectorId destination, Material material)
    {
        var ship = Find(shipId);
        if (ship is not { Alive: true, Banner: Banner.Freehold } || !Valid(origin) || !Valid(destination) ||
            origin == destination || !Enum.IsDefined(material))
            return default;
        var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        var hasPickup = FindLane(start, origin, ship.Banner, false, out _, out var pickup);
        var hasDelivery = FindLane(origin, destination, ship.Banner, false, out _, out var delivery);
        var travel = Math.Max(1, LaneTravelSeconds(ship));

        var spot = new SpotFreightPlan(false, null, 0, 0, 0, 0, 0, -1);
        if (At(origin).Port is not { } source || source.MarketStock[material] <= 0)
            spot = spot with { Blocker = "Origin has no market stock to buy" };
        else if (At(destination).Port is not { } buyerPort || !buyerPort.Has(Facility.Exchange))
            spot = spot with { Blocker = "Destination needs an Exchange" };
        else if (!hasDelivery)
            spot = spot with { Blocker = "No legal lane to the destination" };
        else
        {
            var desired = Math.Min(ship.Capacity, Math.Min(12, source.MarketStock[material]));
            var quote = QuoteBuyer(destination, material, desired);
            if (quote.ExecutableUnits <= 0)
                spot = spot with
                {
                    Blocker = quote.Status == BuyerStatus.Unfunded ? "Buyer cannot fund the load" :
                        quote.Status == BuyerStatus.CapacityCommitted ? "Buyer intake is fully committed" :
                        quote.Status == BuyerStatus.NoExchange ? "Destination needs an Exchange" : "Buyer will not take any lot"
                };
            else
            {
                var purchase = TradeQuote(origin, material, quote.ExecutableUnits);
                var eta = (hasPickup ? pickup : 0) * travel + delivery * travel;
                spot = new SpotFreightPlan(true, null, quote.ExecutableUnits, purchase, quote.ExecutableValue,
                    quote.ExecutableValue - purchase, delivery, eta);
            }
        }

        var contract = new EscrowedFreightPlan(false, null, 0, 0, 0, 0, 0, 0, -1, -1, false);
        if (QuoteFreight(ship.Banner, origin, destination, material) is not { } terms)
            contract = contract with { Blocker = "No funded freight offer at this destination" };
        else
        {
            var eta = (hasPickup ? pickup : 0) * travel + delivery * travel;
            var net = terms.Payout - terms.Purchase;
            contract = new EscrowedFreightPlan(true, null, terms.Units, terms.Purchase, terms.Payout, net,
                terms.Collateral, delivery, terms.Seconds, eta, eta <= terms.Seconds + (hasPickup ? FreightPickupSeconds(pickup) : 0));
        }
        return new FreightPlan(origin, destination, material, spot, contract);
    }
}

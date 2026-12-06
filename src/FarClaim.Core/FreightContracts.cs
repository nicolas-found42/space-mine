namespace FarClaim.Core;

public readonly record struct FreightId(int Value);
public enum FreightPhase { AwaitingPickup, Loaded }
public enum FreightOutcome { Delivered, Cancelled, Expired, AccessLost, VesselLost }
public readonly record struct FreightTerms(SectorId Supplier, SectorId Destination, Banner OriginOwner, Banner Receiver,
    Material Material, int Units, int Purchase, int Payout, int Seconds);
public sealed record FreightContract(FreightId Id, FreightTerms Terms, long Deadline, FreightPhase Phase = FreightPhase.AwaitingPickup);
public sealed record FreightReceipt(FreightId Id, FreightTerms Terms, FreightOutcome Outcome, long At);

public sealed partial class Campaign
{
    public FreightTerms? QuoteFreight(Banner carrier, SectorId source, SectorId destination, Material material)
    {
        if (!Enum.IsDefined(carrier) || material is not (Material.Alloy or Material.Cells) || source == destination ||
            !Valid(source) || !Valid(destination) || At(source).Port is not { } supplier || At(destination).Port is not { } receiver ||
            !supplier.Has(Facility.Exchange) || !Accessible(carrier, source) || !Accessible(carrier, destination) ||
            !FindLane(source, destination, carrier, false, out _, out var hops) || hops > 4) return null;
        if (carrier == Banner.Freehold && (State.Progress.VisitedMask & (1 << destination.Value)) == 0) return null;
        if (State.Ships.Any(ship => ship.Freight is { } job && (job.Terms.Destination == destination ||
            job.Phase == FreightPhase.AwaitingPickup && job.Terms.Supplier == source))) return null;

        var desire = material == Material.Alloy && receiver.Build is { Phase: YardPhase.AwaitingFunding } project ?
            project.Materials.Alloy - receiver.Stock.Alloy : material == Material.Cells && receiver.Has(Facility.Relay) ?
            (receiver.SupplySeconds <= 4 ? 17 : 12) - receiver.Stock.Cells : 0;
        desire -= Inventory(destination, material).PrivateInbound;
        var units = Math.Min(12, Math.Min(desire, Math.Min(supplier.MarketStock[material], AvailableCapacity(destination, false))));
        if (units < 5) return null;
        var purchase = MarketCost(source, supplier, material, units, true, carrier);
        var payout = purchase + units * (7 + hops * 3);
        if (payout > FreeFunds(destination) || (long)supplier.Funds + purchase > int.MaxValue) return null;
        return new(source, destination, supplier.Owner, receiver.Owner, material, units, purchase, payout, 26 + hops * 17);
    }

    public IEnumerable<FreightTerms> ListFreight(Banner carrier, SectorId supplier)
    {
        foreach (var sector in State.Sectors)
        {
            if (QuoteFreight(carrier, supplier, sector.Id, Material.Cells) is { } cells) yield return cells;
            if (QuoteFreight(carrier, supplier, sector.Id, Material.Alloy) is { } alloy) yield return alloy;
        }
    }

    private ActionResult SignFreightContract(Banner carrier, ShipId shipId, FreightTerms terms)
    {
        var ship = Find(shipId);
        if (ship is not { Alive: true } || ship.Banner != carrier) return ActionResult.Reject("Select a living faction carrier.");
        if (QuoteFreight(carrier, terms.Supplier, terms.Destination, terms.Material) is not { } current || current != terms)
            return ActionResult.Reject("The freight offer changed. Review its stock, access and funding.");
        if (FreightCarrierBlocker(ship, terms) is { } blocker) return ActionResult.Reject(blocker);
        var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        FindLane(start, terms.Supplier, carrier, false, out _, out var pickup);

        var supplier = At(terms.Supplier).Port!;
        var receiver = At(terms.Destination).Port!;
        supplier.MarketStock = supplier.MarketStock.Add(terms.Material, -terms.Units);
        receiver.Funds -= terms.Payout;
        Of(carrier).Credits -= terms.Purchase;
        ship.Freight = new(new(++State.LatestFreightId), terms,
            (State.Tick / TicksPerSecond + terms.Seconds + pickup * 17L + ship.TransitSeconds) * TicksPerSecond);
        return ActionResult.Accept($"Reserved {terms.Units} t for {ship.Name}. Payment {terms.Payout:N0} cr on delivery.");
    }

    public string? FreightCarrierBlocker(Ship ship, FreightTerms terms)
    {
        if (ship.Freight is not null || ship.Shipment is not null || ship.Posting is not null || ship.Withdrawal is not null)
            return "This ship already has a freight, service or withdrawal commitment.";
        if (ship.Id == State.Flagship)
        {
            if (!ship.Docked || ship.Sector != terms.Supplier) return "Dock the flagship at the supplier to sign the lot.";
        }
        else if (ship.Crew < ship.RequiredCrew) return "Recruit the crew to operate this carrier.";
        if (ship.Cargo.Total > ship.Capacity - terms.Units) return $"The reserved lot needs {terms.Units} t of free hold space.";
        if (Of(ship.Banner).Credits < terms.Purchase) return $"The pickup needs {terms.Purchase:N0} cr available.";
        if (State.LatestFreightId == int.MaxValue) return "The freight registry is full.";

        var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        if (!FindLane(start, terms.Supplier, ship.Banner, false, out _, out var pickup) ||
            !FindLane(terms.Supplier, terms.Destination, ship.Banner, false, out _, out var delivery))
            return "The carrier needs an open route through both ports.";
        var hops = pickup + delivery;
        if (ship.Id != State.Flagship && hops > ship.Fuel)
            return $"Route needs {hops} fuel {(hops == 1 ? "hop" : "hops")}. Carrier has {ship.Fuel}.";
        return null;
    }

    private ActionResult CancelFreightContract(ShipId shipId, FreightId id)
    {
        if (Find(shipId) is not { Alive: true, Banner: Banner.Freehold, Freight: { } job } ship || job.Id != id)
            return ActionResult.Reject("Select an active freight commitment.");
        ReleaseFreight(ship, job, FreightOutcome.Cancelled);
        return ActionResult.Accept(job.Phase == FreightPhase.Loaded ? "Contract cancelled. Cargo remains aboard." : "Pickup and payment released.");
    }

    private bool FreightOpen(Ship ship, FreightContract job) =>
        At(job.Terms.Destination).Port?.Owner == job.Terms.Receiver && Accessible(ship.Banner, job.Terms.Destination) &&
        (job.Phase == FreightPhase.Loaded ||
         At(job.Terms.Supplier).Port?.Owner == job.Terms.OriginOwner && Accessible(ship.Banner, job.Terms.Supplier));

    private void ExpireFreight(Ship ship)
    {
        if (ship.Freight is not { } job) return;
        if (State.Tick >= job.Deadline) ReleaseFreight(ship, job, FreightOutcome.Expired);
        else if (!FreightOpen(ship, job)) ReleaseFreight(ship, job, FreightOutcome.AccessLost);
    }

    private ActionResult TransferFreight(Ship ship, FreightId id, bool delivering)
    {
        ExpireFreight(ship);
        if (ship.Freight is not { } job || job.Id != id || (job.Phase == FreightPhase.Loaded) != delivering)
            return ActionResult.Reject("The selected freight is no longer waiting for that transfer.");
        var terms = job.Terms;
        var at = delivering ? terms.Destination : terms.Supplier;
        if (ship.Sector != at || ship.TransitSeconds != 0 || ship.Id == State.Flagship && !ship.Docked || At(at).Port is not { } port)
            return ActionResult.Reject($"Reach the berth at {Catalog.Sector(at).Name} to transfer the lot.");
        if (!delivering)
        {
            if (ship.Cargo.Total > ship.Capacity - terms.Units || (long)port.Funds + terms.Purchase > int.MaxValue)
                return ActionResult.Reject("Pickup needs free cargo room and supplier treasury capacity.");
            port.Funds += terms.Purchase;
            ship.Cargo = ship.Cargo.Add(terms.Material, terms.Units);
            TrackProofPickup(ship, terms.Supplier, terms.Material, terms.Units);
            RecordStockFlow(port, terms.Material, StockPool.Exchange, -terms.Units);
            ship.Freight = job with { Phase = FreightPhase.Loaded };
            return ActionResult.Accept($"Loaded {terms.Units} t for {Catalog.Sector(terms.Destination).Name}.");
        }

        if (ship.Cargo[terms.Material] < terms.Units || port.WarehouseCapacity - port.Stock.Total < terms.Units ||
            (long)Of(ship.Banner).Credits + terms.Payout > int.MaxValue)
            return ActionResult.Reject("Delivery needs the contracted cargo, reserved depot room and room for payment.");
        ship.Cargo = ship.Cargo.Add(terms.Material, -terms.Units);
        port.Stock = port.Stock.Add(terms.Material, terms.Units);
        TrackProofDischarge(ship, at, terms.Material, terms.Units, intoDepot: true);
        RecordStockFlow(port, terms.Material, StockPool.Depot, terms.Units);
        Of(ship.Banner).Credits += terms.Payout;
        Of(ship.Banner).Shipped += terms.Units;
        ship.Deliveries++;
        ship.TonsDelivered += terms.Units;
        ship.LifetimeMargin += terms.Payout - terms.Purchase;
        if (ship.Banner == Banner.Freehold) { State.Progress.Delivered += terms.Units; State.Progress.HaulDeliveries++; }
        ship.Freight = null;
        ship.LastFreight = new(id, terms, FreightOutcome.Delivered, State.Tick);
        return ActionResult.Accept($"Delivered {terms.Units} t. Payment {terms.Payout:N0} cr received.");
    }

    private void ReleaseFreight(Ship ship, FreightContract job, FreightOutcome reason)
    {
        var terms = job.Terms;
        var source = At(terms.Supplier).Port;
        var receiver = At(terms.Destination).Port;
        if (job.Phase == FreightPhase.AwaitingPickup)
        {
            if (source is not null) source.MarketStock = source.MarketStock.Add(terms.Material, terms.Units);
            else AddDebris(At(terms.Supplier), default, default, terms.Material, terms.Units);
            Of(ship.Banner).Credits = checked(Of(ship.Banner).Credits + terms.Purchase);
        }
        if (receiver is not null) receiver.Funds = checked(receiver.Funds + terms.Payout);
        else Of(terms.Receiver).Credits = checked(Of(terms.Receiver).Credits + terms.Payout);
        ship.Freight = null;
        ship.LastFreight = new(job.Id, terms, reason, State.Tick);
        if (ship.Banner == Banner.Freehold) Report($"{ship.Name} freight {reason.ToString().ToLowerInvariant()}.", NoticeKind.Info);
    }

    private void RunFreight(Ship ship, FreightContract job)
    {
        var loaded = job.Phase == FreightPhase.Loaded;
        var target = loaded ? job.Terms.Destination : job.Terms.Supplier;
        if (!Move(ship, target)) return;
        var result = TransferFreight(ship, job.Id, loaded);
        ship.Status = result.Message;
        ship.Voyage = result.Ok ? loaded ? Voyage.Delivering : Voyage.Working : Voyage.Waiting;
    }

    private static int UncommittedCargo(Ship ship, Material material) => Math.Max(0,
        ship.Cargo[material] - (ship.Freight is { Phase: FreightPhase.Loaded } job && job.Terms.Material == material ? job.Terms.Units : 0));

    private int FreightHeldAt(SectorId at, bool exchange, Material? material = null)
    {
        if (State.LatestFreightId == 0) return 0;
        var units = 0;
        foreach (var ship in State.Ships)
        {
            if (ship.Freight is not { } job || material is { } ware && ware != job.Terms.Material) continue;
            if (exchange ? job.Phase == FreightPhase.AwaitingPickup && job.Terms.Supplier == at : job.Terms.Destination == at)
                units += job.Terms.Units;
        }
        return units;
    }

    private static bool ValidFreightTerms(FreightTerms terms) => Valid(terms.Supplier) && Valid(terms.Destination) &&
        terms.Supplier != terms.Destination && Enum.IsDefined(terms.OriginOwner) && Enum.IsDefined(terms.Receiver) &&
        terms.Material is Material.Alloy or Material.Cells && terms.Units is >= 5 and <= 12 && terms.Purchase > 0 &&
        terms.Payout > terms.Purchase && terms.Seconds is >= 26 and <= 94;

    private int? FreightArrival(Ship ship, FreightContract job)
    {
        var from = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        var hops = 0;
        if (job.Phase == FreightPhase.AwaitingPickup)
        {
            if (!FindLane(from, job.Terms.Supplier, ship.Banner, false, out _, out hops)) return null;
            from = job.Terms.Supplier;
        }
        if (!FindLane(from, job.Terms.Destination, ship.Banner, false, out _, out var remaining) ||
            hops + remaining > ship.Fuel) return null;
        var seconds = ship.TransitSeconds + (hops + remaining) * LaneTravelSeconds(ship) + 1;
        return State.Tick + (long)seconds * TicksPerSecond < job.Deadline ? seconds : null;
    }
}

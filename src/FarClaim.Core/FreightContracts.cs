namespace FarClaim.Core;

public readonly record struct FreightId(int Value);
public enum FreightPhase { AwaitingPickup, Loaded }
public enum FreightOutcome { Delivered, Cancelled, Expired, AccessLost, VesselLost }
public readonly record struct FreightTerms(SectorId Supplier, SectorId Destination, Banner OriginOwner, Banner Receiver,
    Material Material, int Units, int Purchase, int Payout, int Seconds, int Collateral = 0, ShipId? RelievesShip = null,
    CaptainCertificate? RequiredCertificate = null, int StandingBasis = 0, int PreferenceBasis = 0, int BondBasis = 0);
public sealed record FreightContract(FreightId Id, FreightTerms Terms, long Deadline, FreightPhase Phase = FreightPhase.AwaitingPickup);
public sealed record FreightReceipt(FreightId Id, FreightTerms Terms, FreightOutcome Outcome, long At);

public sealed partial class Campaign
{
    private static readonly Material[] FreightMaterials = [Material.Cells, Material.Alloy, Material.Ore, Material.Ice];

    private static bool IsFreightMaterial(Material material) =>
        material is Material.Alloy or Material.Cells or Material.Ore or Material.Ice;

    private static int FreightDesire(Port receiver, Material material)
    {
        if (material == Material.Alloy && receiver.Build is { Phase: YardPhase.AwaitingFunding } project)
            return project.Materials.Alloy - project.StagedInputs.Alloy - receiver.Stock.Alloy;
        if (material == Material.Cells && receiver.Has(Facility.Relay))
            return (receiver.SupplySeconds <= 4 ? 17 : 12) - receiver.Stock.Cells;
        if (material is (Material.Ore or Material.Ice) && receiver.Has(Facility.Refinery) && receiver.Stock[material] < 2)
            return 8 - receiver.Stock[material];
        return 0;
    }

    public FreightTerms? QuoteFreight(Banner carrier, SectorId source, SectorId destination, Material material,
        CaptainCertificate? requirement = null)
    {
        if (!Enum.IsDefined(carrier) || !IsFreightMaterial(material) || source == destination ||
            requirement is { } required && !Enum.IsDefined(required) ||
            !Valid(source) || !Valid(destination) || At(source).Port is not { } supplier || At(destination).Port is not { } receiver ||
            carrier == Banner.Freehold && IsCommercialRestricted(Banner.Freehold, receiver.Owner, material) ||
            !supplier.Has(Facility.Exchange) || !Accessible(carrier, source) || !Accessible(carrier, destination) ||
            !FindLane(source, destination, carrier, false, out _, out var hops) || hops > 4) return null;
        if (requirement is not null && carrier != Banner.Freehold) return null;
        if (carrier == Banner.Freehold && (State.Progress.VisitedMask & (1 << destination.Value)) == 0) return null;
        if (State.Ships.Any(ship => ship.Freight is { } job && (job.Terms.Destination == destination ||
            job.Phase == FreightPhase.AwaitingPickup && job.Terms.Supplier == source))) return null;

        var desire = FreightDesire(receiver, material);
        desire -= Inventory(destination, material).PrivateInbound;
        var units = Math.Min(12, Math.Min(desire, Math.Min(supplier.MarketStock[material], AvailableCapacity(destination, false))));
        if (units < 2) return null;
        var relief = carrier == Banner.Freehold && receiver.Owner == Banner.Freehold
            ? BlockedSupplyRoute(source, destination, material) : null;
        if (units < 5 && relief is null && requirement is null) return null;
        var standing = carrier == Banner.Freehold
            ? QuoteStanding(receiver.Owner)
            : new StandingTerms(receiver.Owner, 0, "Neutral", false, Between(carrier, receiver.Owner) == Relation.War,
                true, 0, 4, MinimumBondPerUnit, 0, "None", "");
        if (carrier == Banner.Freehold && (standing.Embargoed || !standing.TenderEligible)) return null;
        var purchase = MarketCost(source, supplier, material, units, true, carrier);
        var premium = requirement is null ? 0 : Math.Max(30, units * 6);
        var payout = purchase + units * (7 + hops * 3) +
            (carrier == Banner.Freehold ? standing.FreightPremium(units) : 0) + premium;
        if (payout > FreeFunds(destination) || (long)supplier.Funds + purchase > int.MaxValue) return null;
        var collateral = carrier != receiver.Owner && Between(carrier, receiver.Owner) == Relation.Neutral
            ? standing.FreightBond(units)
            : 0;
        if (requirement is not null && collateral > 0) collateral = Math.Max(1, collateral / 2);
        var privilegeBonus = carrier == Banner.Freehold && HasActivePrivilege(Branch.Transit) ? units * 2 : 0;
        var supplierBasis = carrier == Banner.Freehold && supplier.Owner != carrier
            ? QuoteStanding(supplier.Owner).SupplierPreferencePercent : 0;
        payout += privilegeBonus;
        return new(source, destination, supplier.Owner, receiver.Owner, material, units, purchase, payout,
            FreightDeliverySeconds(hops), collateral, relief?.Id, requirement,
            standing.Standing, supplierBasis, standing.StandingBondPerUnit);
    }

    public IEnumerable<FreightTerms> ListSpecializedFreight(Banner carrier, SectorId supplier, CaptainCertificate requirement)
    {
        foreach (var sector in State.Sectors)
        {
            foreach (var material in Catalog.Materials)
                if (QuoteFreight(carrier, supplier, sector.Id, material, requirement) is { } offer)
                    yield return offer;
        }
    }

    public IEnumerable<FreightTerms> ListFreight(Banner carrier, SectorId supplier)
    {
        foreach (var sector in State.Sectors)
        {
            foreach (var material in FreightMaterials)
                if (QuoteFreight(carrier, supplier, sector.Id, material) is { } offer)
                    yield return offer;
        }
    }

    // Reverse the ordinary freight office lookup at a distressed destination.
    // The same quote, reservation, pickup and delivery commands settle the lot.
    public IEnumerable<FreightTerms> ListBreachFreight(SectorId destination)
    {
        foreach (var supplier in State.Sectors)
        {
            if ((State.Progress.VisitedMask & (1 << supplier.Id.Value)) == 0) continue;
            foreach (var material in Catalog.Materials)
                if (QuoteFreight(Banner.Freehold, supplier.Id, destination, material) is { RelievesShip: not null } offer)
                    yield return offer;
        }
    }

    private Ship? BlockedSupplyRoute(SectorId replacementSupplier, SectorId destination, Material material)
    {
        foreach (var ship in State.Ships)
        {
            var order = ship.Order;
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == State.Flagship ||
                order.Duty != Duty.Haul || order.Source == replacementSupplier ||
                order.Destination != destination || order.Material != material || order.SettleAtExchange ||
                ship.Crew < ship.RequiredCrew || ship.Freight is not null || ship.Shipment is not null ||
                ship.TransitSeconds > 0) continue;

            var route = PreviewOrder(ship.Id, order);
            if (route.Condition is RouteCondition.MissingPort or RouteCondition.WaitingForLane or RouteCondition.WaitingForFuel)
                return ship;
            if (ship.Cargo[material] > 0 || At(order.Source).Port is not { } supplier) continue;
            var available = supplier.Owner == ship.Banner
                ? supplier.Processing.SupplyPriority.HasValue
                    ? DepotSpendable(supplier, material, PortSupplyPriority.Market)
                    : supplier.Stock[material] - (material is Material.Alloy or Material.Cells ? 10 : 4)
                : supplier.MarketStock[material];
            if (available <= 0) return ship;
        }
        return null;
    }

    private static SectorId FreightStart(Ship ship) => ship.TransitSeconds > 0 ? ship.Next : ship.Sector;

    private bool FindFreightRoute(Ship ship, FreightTerms terms, FreightPhase phase, out int pickup, out int delivery)
    {
        var from = FreightStart(ship);
        pickup = 0;
        if (phase == FreightPhase.AwaitingPickup)
        {
            if (!FindLane(from, terms.Supplier, ship.Banner, false, out _, out pickup))
            {
                delivery = 0;
                return false;
            }
            from = terms.Supplier;
        }
        return FindLane(from, terms.Destination, ship.Banner, false, out _, out delivery);
    }

    public int? FreightDeliveryEstimate(Ship ship, FreightTerms terms)
    {
        if (!FindFreightRoute(ship, terms, FreightPhase.AwaitingPickup, out var pickup, out var delivery)) return null;
        if (ship.Id == Flagship.Id) return (pickup + delivery) * 17 + 1;
        return pickup + delivery > ship.Fuel ? null :
            ship.TransitSeconds + (pickup + delivery) * LaneTravelSeconds(ship) + 1;
    }

    private ActionResult SignFreightContract(Banner carrier, ShipId shipId, FreightTerms terms)
    {
        var ship = Find(shipId);
        if (ship is not { Alive: true } || ship.Banner != carrier) return ActionResult.Reject("Select a living faction carrier.");
        if (QuoteFreight(carrier, terms.Supplier, terms.Destination, terms.Material, terms.RequiredCertificate) is not { } current || current != terms)
            return ActionResult.Reject("The freight offer changed. Review its stock, access and funding.");
        if (FreightCarrierBlocker(ship, terms) is { } blocker) return ActionResult.Reject(blocker);
        var start = FreightStart(ship);
        FindLane(start, terms.Supplier, carrier, false, out _, out var pickup);

        var supplier = At(terms.Supplier).Port!;
        var receiver = At(terms.Destination).Port!;
        supplier.MarketStock = supplier.MarketStock.Add(terms.Material, -terms.Units);
        receiver.Funds -= terms.Payout;
        Of(carrier).Credits -= terms.Purchase + terms.Collateral;
        ship.Freight = new(new(++State.LatestFreightId), terms,
            (State.Tick / TicksPerSecond + terms.Seconds + (long)FreightPickupSeconds(pickup) + ship.TransitSeconds) * TicksPerSecond);
        var id = ship.Freight.Id;
        RecordEconomy(EconomyEntryKind.FreightReservation, terms.Supplier, carrier, EconomyAccount.Exchange,
            EconomyAccount.Escrow, material: terms.Material, units: terms.Units, ship: ship.Id, freight: id);
        RecordEconomy(EconomyEntryKind.FreightReservation, terms.Supplier, carrier, EconomyAccount.Faction,
            EconomyAccount.Escrow, terms.Purchase + terms.Collateral, ship: ship.Id, freight: id);
        RecordEconomy(EconomyEntryKind.FreightReservation, terms.Destination, carrier, EconomyAccount.Exchange,
            EconomyAccount.Escrow, terms.Payout, ship: ship.Id, freight: id);
        return ActionResult.Accept($"Reserved {terms.Units} t for {ship.Name}. Payment {terms.Payout:N0} cr on delivery.");
    }

    public string? FreightCarrierBlocker(Ship ship, FreightTerms terms)
    {
        if (terms.RequiredCertificate is { } required && !CertifiedFor(CaptainOf(ship), required))
            return $"{ship.Name} needs a {CertificateLabel(required)}-certified captain for this load.";
        if (ship.Freight is not null || ship.Shipment is not null || ship.Posting is not null || ship.Withdrawal is not null)
            return "This ship already has a freight, service or withdrawal commitment.";
        if (ship.Id == State.Flagship)
        {
            if (!ship.Docked || ship.Sector != terms.Supplier) return "Dock the flagship at the supplier to sign the lot.";
        }
        else if (ship.Crew < ship.RequiredCrew) return "Recruit the crew to operate this carrier.";
        if (ship.Cargo.Total > ship.Capacity - terms.Units) return $"The reserved lot needs {terms.Units} t of free hold space.";
        var deposit = (long)terms.Purchase + terms.Collateral;
        if (Of(ship.Banner).Credits < deposit)
            return $"Signing needs {deposit:N0} cr including {terms.Collateral:N0} cr refundable collateral.";
        if (State.LatestFreightId == int.MaxValue) return "The freight registry is full.";

        if (!FindFreightRoute(ship, terms, FreightPhase.AwaitingPickup, out var pickup, out var delivery))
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
            RecordEconomy(EconomyEntryKind.FreightPickup, at, ship.Banner, EconomyAccount.Escrow,
                EconomyAccount.Exchange, terms.Purchase, ship: ship.Id, freight: id);
            RecordEconomy(EconomyEntryKind.FreightPickup, at, ship.Banner, EconomyAccount.Escrow, EconomyAccount.Vessel,
                material: terms.Material, units: terms.Units, ship: ship.Id, freight: id);
            return ActionResult.Accept($"Loaded {terms.Units} t for {Catalog.Sector(terms.Destination).Name}.");
        }

        if (ship.Cargo[terms.Material] < terms.Units || port.WarehouseCapacity - port.Stock.Total < terms.Units ||
            (long)Of(ship.Banner).Credits + terms.Payout + terms.Collateral > int.MaxValue)
            return ActionResult.Reject("Delivery needs the contracted cargo, reserved depot room and room for payment.");
        ship.Cargo = ship.Cargo.Add(terms.Material, -terms.Units);
        port.Stock = port.Stock.Add(terms.Material, terms.Units);
        RecordLaneFreight(terms.Supplier, terms.Destination, terms.Units, ship.Banner);
        RecordRouteDelivery(ship, terms.Supplier, terms.Destination, terms.Units, terms.Payout);
        TrackProofDischarge(ship, at, terms.Material, terms.Units, intoDepot: true);
        RecordStockFlow(port, terms.Material, StockPool.Depot, terms.Units);
        Of(ship.Banner).Credits += terms.Payout + terms.Collateral;
        RecordEconomy(EconomyEntryKind.FreightDelivery, at, ship.Banner, EconomyAccount.Escrow,
            EconomyAccount.Faction, terms.Payout + terms.Collateral, ship: ship.Id, freight: id);
        RecordEconomy(EconomyEntryKind.FreightDelivery, at, ship.Banner, EconomyAccount.Vessel, EconomyAccount.Depot,
            material: terms.Material, units: terms.Units, ship: ship.Id, freight: id);
        Of(ship.Banner).Shipped += terms.Units;
        ship.Deliveries++;
        CreditCaptainDelivery(ship, Duty.Haul, terms.Destination, terms.Units);
        CreditOfficerTask(ship, OfficerTask.Freight, $"freight:{id.Value}",
            terms.Units, $"Completed funded freight to {Catalog.Sector(terms.Destination).Name}");
        ship.TonsDelivered += terms.Units;
        ship.LifetimeMargin += terms.Payout - terms.Purchase;
        if (ship.Banner == Banner.Freehold) { State.Progress.Delivered += terms.Units; State.Progress.HaulDeliveries++; }
        if (ship.Banner == Banner.Freehold) AdjustStanding(terms.Receiver, StandingPerDelivery, "Freight delivery");
        ship.Freight = null;
        RecordCareerFreightDelivery(ship);
        RecordFirstAutonomousDelivery(ship, at);
        ship.LastFreight = new(id, terms, FreightOutcome.Delivered, State.Tick);
        EmitFact(SettlementFactKind.FreightDelivered, $"freight:{id.Value}", $"freight:{id.Value}:delivered",
            actor: ship.Id.Value.ToString(), receiver: at.Value.ToString(), beneficiary: ship.Banner,
            quantity: terms.Units, cost: terms.Payout, ship: ship.Id, origin: terms.Supplier,
            destination: terms.Destination, material: terms.Material,
            detail: $"purchase={terms.Purchase};collateral={terms.Collateral};outcome=Delivered");
        return ActionResult.Accept($"Delivered {terms.Units} t. Payment {terms.Payout:N0} cr received.");
    }

    private void ReleaseFreight(Ship ship, FreightContract job, FreightOutcome reason)
    {
        var terms = job.Terms;
        var source = At(terms.Supplier).Port;
        var receiver = At(terms.Destination).Port;
        var forfeited = job.Phase == FreightPhase.Loaded && reason is
            (FreightOutcome.Cancelled or FreightOutcome.Expired or FreightOutcome.VesselLost) ? terms.Collateral : 0;
        var carrierRefund = terms.Collateral - forfeited;
        if (job.Phase == FreightPhase.AwaitingPickup)
        {
            if (source is not null) source.MarketStock = source.MarketStock.Add(terms.Material, terms.Units);
            else AddDebris(At(terms.Supplier), default, default, terms.Material, terms.Units);
            carrierRefund += terms.Purchase;
            RecordEconomy(EconomyEntryKind.FreightRelease, terms.Supplier, ship.Banner, EconomyAccount.Escrow,
                source is null ? EconomyAccount.Debris : EconomyAccount.Exchange, material: terms.Material,
                units: terms.Units, ship: ship.Id, freight: job.Id);
        }
        Of(ship.Banner).Credits = checked(Of(ship.Banner).Credits + carrierRefund);
        var receiverRefund = terms.Payout + forfeited;
        if (receiver is not null) receiver.Funds = checked(receiver.Funds + receiverRefund);
        else Of(terms.Receiver).Credits = checked(Of(terms.Receiver).Credits + receiverRefund);
        ship.LifetimeMargin -= forfeited;
        RecordEconomy(EconomyEntryKind.FreightRelease, terms.Supplier, ship.Banner, EconomyAccount.Escrow,
            EconomyAccount.Faction, carrierRefund, ship: ship.Id, freight: job.Id);
        RecordEconomy(EconomyEntryKind.FreightRelease, terms.Destination, ship.Banner, EconomyAccount.Escrow,
            receiver is null ? EconomyAccount.Faction : EconomyAccount.Exchange, receiverRefund, ship: ship.Id, freight: job.Id);
        ship.Freight = null;
        if (reason is FreightOutcome.Expired or FreightOutcome.AccessLost or FreightOutcome.Cancelled &&
            job.Phase == FreightPhase.Loaded)
            RecordRouteObservation(terms.Supplier, terms.Destination,
                reason == FreightOutcome.Expired ? "late" : "blocked", terms.Units * 20);
        ship.LastFreight = new(job.Id, terms, reason, State.Tick);
        EmitFact(SettlementFactKind.FreightClosed, $"freight:{job.Id.Value}", $"freight:{job.Id.Value}:{reason}",
            actor: ship.Id.Value.ToString(), receiver: terms.Destination.Value.ToString(), beneficiary: ship.Banner,
            quantity: reason == FreightOutcome.Delivered ? 0 : terms.Units, cost: forfeited, ship: ship.Id,
            origin: terms.Supplier, destination: terms.Destination, material: terms.Material,
            detail: $"outcome={reason};phase={(job.Phase == FreightPhase.Loaded ? "Loaded" : "AwaitingPickup")}");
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
        IsFreightMaterial(terms.Material) &&
        terms.Units >= (terms.RelievesShip is null && terms.RequiredCertificate is null ? 5 : 2) && terms.Units <= 12 &&
        (terms.RelievesShip is not { } relieves || relieves.Value > 0) &&
        (terms.RequiredCertificate is not { } certificate || Enum.IsDefined(certificate)) &&
        terms.Purchase > 0 && terms.Payout > terms.Purchase && terms.Seconds is >= 26 and <= 94 &&
        terms.Collateral >= 0 && terms.Collateral <= terms.Units * 6 && (long)terms.Payout + terms.Collateral <= int.MaxValue &&
        terms.StandingBasis is >= -MaximumStanding and <= MaximumStanding &&
        terms.PreferenceBasis is >= -20 and <= 20 && terms.BondBasis is >= 0 and <= MaximumBondPerUnit;

    private int? FreightArrival(Ship ship, FreightContract job)
    {
        if (!FindFreightRoute(ship, job.Terms, job.Phase, out var hops, out var remaining) ||
            hops + remaining > ship.Fuel) return null;
        var seconds = ship.TransitSeconds + (hops + remaining) * LaneTravelSeconds(ship) + 1;
        return State.Tick + (long)seconds * TicksPerSecond < job.Deadline ? seconds : null;
    }
}

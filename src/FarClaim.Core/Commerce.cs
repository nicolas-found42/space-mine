using System;
using System.Collections.Generic;
using System.Numerics;

namespace FarClaim.Core;

public readonly record struct StockPosition(int OnHand, int Private, int PublicInbound, int PrivateInbound, int Capacity, int ReservedFunds,
    int PaidEscrow = 0)
{
    public int Inbound => PublicInbound + PrivateInbound;
}
public readonly record struct Quote(int Bid, int Ask);
// FromSpares: the yard installs a stored part at no charge. ToSpares: the removed part goes to the yard's pool, not a trade-in.
public readonly record struct RefitOffer(Fitting Plan, int NetCost, string? Blocker, bool FromSpares = false, bool ToSpares = false);
public readonly record struct RepairOffer(int Price, int Alloy, string? Blocker, int WearCost = 0);
public enum BuyerStatus { NoExchange, Closed, CapacityCommitted, Unfunded, Open }
public readonly record struct BuyerQuote(int Bid, int Intake, int RivalInbound, Banner? LeadingRival,
    int ExecutableUnits, int ExecutableValue, BuyerStatus Status);
public readonly record struct BuyerAlternative(SectorId Destination, int Units, int Revenue, int Cost, int Hops, int? HopChange)
{
    public int Net => Revenue - Cost;
}

public sealed partial class Campaign
{
    private const int MaxOrderUnits = 1000;
    private const double FlowHalfLifeSeconds = 90.0;
    private const double LaborHalfLifeSeconds = 120.0;
    private const int BaseCrewWage = 37;
    private const double BaseRepairRate = 1.1;

    public StockPosition Inventory(SectorId sector, Material material)
    {
        if (!Valid(sector) || !Enum.IsDefined(material) || At(sector).Port is not { } port)
            return default;

        var publicInbound = 0;
        var privateInbound = State.Tender is { Bay: LaunchBay.Pod } pod && pod.Sector == sector &&
            pod.Material == material && port.Owner == Banner.Freehold ? pod.Units : 0;
        var funds = 0;
        var escrow = 0;
        foreach (var ship in State.Ships)
        {
            if (ship.Freight is { } contract && contract.Terms.Destination == sector)
            {
                if (contract.Terms.Material == material) privateInbound += contract.Terms.Units;
                escrow += contract.Terms.Payout;
            }
            if (!ship.Alive || ship.Shipment is not { } shipment || shipment.Destination != sector ||
                shipment.Receiver != port.Owner) continue;
            if (shipment.Material == material)
            {
                if (shipment.Sale) publicInbound += shipment.Units;
                else privateInbound += shipment.Units;
            }
            funds += shipment.Payout;
        }

        return new(port.MarketStock[material], port.Stock[material], publicInbound, privateInbound, port.Capacity, funds, escrow);
    }

    public Quote Market(SectorId sector, Material material) => Market(sector, material, null, 0);

    private Quote Market(SectorId sector, Material material, Relation? proposed, int standingBonus = 0)
    {
        if (!Valid(sector) || !Enum.IsDefined(material) || At(sector).Port is not { } port)
            return default;

        var ctx = BuildContext(sector, port, material, Banner.Freehold, proposed, standingBonus);
        var bid = MarginalPrice(ctx, ctx.Stock, ctx.Occupied, ctx.FreeFunds, ctx.Flow, buy: false);
        var ask = MarginalPrice(ctx, ctx.Stock, ctx.Occupied, ctx.FreeFunds, ctx.Flow, buy: true);
        return new(bid, ask);
    }

    public const int AssayIntakeTarget = 4;
    public const int MaximumAssayPremiumPercent = 24;

    private static bool HasAssayOffice(SectorId sector, Port port) =>
        port.Has(Facility.Exchange) && (sector == Catalog.Home || port.Level >= 2);

    public int OpenAssayIntake(SectorId at) =>
        Valid(at) && At(at).Port is { Integrity: > 0 } port && HasAssayOffice(at, port) &&
        Accessible(Banner.Freehold, at) && FreeFunds(at) > 0
            ? Math.Min(MarketIntake(at, Material.Relics),
                Math.Max(0, AssayIntakeTarget - port.MarketStock.Relics - Inventory(at, Material.Relics).PublicInbound))
            : 0;

    public int TradeQuote(SectorId sector, Material material, int amount)
    {
        if (!Valid(sector) || !Enum.IsDefined(material) || amount is 0 or < -MaxOrderUnits or > MaxOrderUnits ||
            At(sector).Port is not { } port)
            return 0;

        return MarketCost(sector, port, material, Math.Abs(amount), amount > 0, Banner.Freehold);
    }

    public BuyerQuote QuoteBuyer(SectorId sector, Material material, int requested)
    {
        if (!Valid(sector) || !Enum.IsDefined(material) || At(sector).Port is not { } port || !port.Has(Facility.Exchange))
            return default;
        var context = BuildContext(sector, port, material, Banner.Freehold);
        var bid = MarginalPrice(context, context.Stock, context.Occupied, context.FreeFunds, context.Flow, buy: false);
        var intake = MarketIntake(sector, material);
        Span<int> rivalLoads = stackalloc int[4];
        rivalLoads.Clear();
        foreach (var ship in State.Ships)
        {
            if (ship.Alive && ship.Banner != Banner.Freehold && ship.Shipment is { Sale: true } load &&
                load.Destination == sector && load.Receiver == port.Owner && load.Material == material)
                rivalLoads[(int)ship.Banner] += load.Units;
        }

        var inbound = 0;
        Banner? largest = null;
        var largestLoad = 0;
        foreach (var banner in Catalog.Banners)
        {
            var units = rivalLoads[(int)banner];
            inbound += units;
            if (units <= largestLoad) continue;
            largestLoad = units;
            largest = banner;
        }
        var status = !Accessible(Banner.Freehold, sector) ? BuyerStatus.Closed :
            intake == 0 ? BuyerStatus.CapacityCommitted : BuyerStatus.Open;
        var quantity = status == BuyerStatus.Open ? FundedSaleUnits(context, Math.Clamp(requested, 0, Math.Min(intake, MaxOrderUnits))) : 0;
        if (status == BuyerStatus.Open && requested > 0 && quantity == 0) status = BuyerStatus.Unfunded;
        var value = quantity == 0 ? 0 : (int)EvaluateOrder(context, quantity, buy: false).TotalValue;
        return new(bid, intake, inbound, largest, quantity, value, status);
    }

    private static int FundedSaleUnits(in PricingContext context, int limit)
    {
        var lower = 0;
        while (lower < limit)
        {
            var middle = lower + (limit - lower + 1) / 2;
            if (EvaluateOrder(context, middle, buy: false).TotalValue <= context.FreeFunds) lower = middle;
            else limit = middle - 1;
        }
        return lower;
    }

    public BuyerAlternative? FindAlternateBuyer(ShipId id, Order order) => FindAlternateBuyer(id, order, null);

    public BuyerAlternative? FindAlternateBuyer(ShipId id, Order order, Func<SectorId, bool>? observable)
    {
        if (Find(id) is not { Alive: true, Banner: Banner.Freehold } ship || order.Duty != Duty.Haul ||
            !Valid(order.Source) || !Valid(order.Destination) || !Enum.IsDefined(order.Material)) return null;

        var material = order.Material;
        var loaded = ship.Cargo[material] > 0;
        var start = loaded ? ship.TransitSeconds > 0 ? ship.Next : ship.Sector : order.Source;
        var source = At(order.Source).Port;
        if (!loaded && (source is null || !Accessible(ship.Banner, order.Source))) return null;
        var units = loaded ? ship.Cargo[material] : Math.Min(ship.Capacity - ship.Cargo.Total,
            (source!.Owner == ship.Banner ? source.Stock : source.MarketStock)[material]);
        var buys = !loaded && source!.Owner != ship.Banner;
        if (units <= 0 || buys && !source!.Has(Facility.Exchange)) return null;

        BuyerAlternative? best = null;
        var hasCurrentPath = FindLane(start, order.Destination, ship.Banner, false, out _, out var currentHops);
        foreach (var sector in State.Sectors)
        {
            if (sector.Id == order.Destination || sector.Id == order.Source || observable?.Invoke(sector.Id) == false ||
                !FindLane(start, sector.Id, ship.Banner, false, out _, out var hops)) continue;
            var quote = QuoteBuyer(sector.Id, material, units);
            if (quote.ExecutableUnits == 0) continue;
            var cost = buys ? TradeQuote(order.Source, material, quote.ExecutableUnits) : 0;
            if (cost > Credits) continue;
            var candidate = new BuyerAlternative(sector.Id, quote.ExecutableUnits, quote.ExecutableValue,
                cost, hops, hasCurrentPath ? hops - currentHops : null);
            if (best is null || candidate.Net > best.Value.Net ||
                candidate.Net == best.Value.Net && hops < best.Value.Hops) best = candidate;
        }
        return best;
    }

    private int MarketCost(SectorId sector, Port port, Material material, int units, bool buy, Banner trader)
    {
        var ctx = BuildContext(sector, port, material, trader);
        var evaluation = EvaluateOrder(ctx, units, buy);
        return (int)Math.Min(evaluation.TotalValue, int.MaxValue);
    }

    private static int Cost(Port port, Material material, int units, bool buy)
    {
        if (units <= 0) return 0;
        var ctx = BuildStaticContext(port, material, port.MarketStock[material]);
        var eval = EvaluateOrder(ctx, units, buy);
        return eval.TotalValue > int.MaxValue ? int.MaxValue : (int)eval.TotalValue;
    }

    private PricingContext BuildContext(SectorId sector, Port port, Material material, Banner trader, Relation? proposed = null, int standingBonus = 0)
    {
        var inboundMaterial = Inventory(sector, material).PublicInbound;
        var totalInbound = ReservedCapacity(sector, market: true);
        var freeFunds = FreeFunds(sector);
        var relation = proposed ?? Between(trader, port.Owner);
        var isDomestic = trader == port.Owner;
        var standingPercent = 0;
        if (trader == Banner.Freehold && !isDomestic && relation != Relation.War)
        {
            var standing = QuoteStanding(port.Owner).Standing + (proposed is null ? 0 : standingBonus);
            standingPercent = Math.Clamp(standing / 10, -10, 10);
        }
        var flow = PeekDecayedFlow(sector, material);
        var chainMultiplier = ValueChainMultiplier(port, material);
        var target = TargetStock(port, material);
        var depth = MarketDepth(port, target);

        return new PricingContext(
            Basis: Math.Max(1, Catalog.BasePrice(material)),
            Material: material,
            Level: Math.Max(1, port.Level),
            Stock: Math.Max(0, port.MarketStock[material]),
            InboundMaterial: Math.Max(0, inboundMaterial),
            Capacity: Math.Max(1, port.MarketCapacity),
            Occupied: Math.Max(0, port.MarketStock.Total + totalInbound),
            FreeFunds: Math.Max(0, freeFunds),
            Target: target,
            Depth: depth,
            Flow: flow,
            ChainMultiplier: chainMultiplier,
            Relation: relation,
            IsDomestic: isDomestic,
            AssayOffice: material == Material.Relics && HasAssayOffice(sector, port),
            StandingPreferencePercent: standingPercent);
    }

    private static PricingContext BuildStaticContext(Port port, Material material, int stock)
    {
        var target = TargetStock(port, material);
        return new PricingContext(
            Basis: Math.Max(1, Catalog.BasePrice(material)),
            Material: material,
            Level: Math.Max(1, port.Level),
            Stock: Math.Max(0, stock),
            InboundMaterial: 0,
            Capacity: Math.Max(1, port.MarketCapacity),
            Occupied: Math.Max(0, port.MarketStock.Total),
            FreeFunds: Math.Max(0, port.Funds),
            Target: target,
            Depth: MarketDepth(port, target),
            Flow: 0.0,
            ChainMultiplier: ValueChainMultiplier(port, material),
            Relation: Relation.Neutral,
            IsDomestic: false,
            AssayOffice: false);
    }

    private static TradeEvaluation EvaluateOrder(in PricingContext ctx, int units, bool buy,
        int? limitPrice = null, int budget = int.MaxValue)
    {
        var stock = ctx.Stock;
        var occupied = ctx.Occupied;
        long freeFunds = ctx.FreeFunds;
        var flow = ctx.Flow;
        var flowStep = 1.0 / ctx.Depth;
        long total = 0;

        // Integrate unit-by-unit over marginal state transitions so order splitting
        // produces the exact same total as a single bulk order.
        var filled = 0;
        for (; filled < units; filled++)
        {
            var unitPrice = MarginalPrice(ctx, stock, occupied, freeFunds, flow, buy);
            if (limitPrice is { } limit && ((buy ? unitPrice > limit : unitPrice < limit) || total + unitPrice > budget))
                break;
            total += unitPrice;

            if (buy)
            {
                stock = Math.Max(0, stock - 1);
                occupied = Math.Max(0, occupied - 1);
                freeFunds += unitPrice;
                flow = Math.Clamp(flow + flowStep, -1.0, 1.0);
            }
            else
            {
                stock++;
                occupied++;
                freeFunds = Math.Max(0, freeFunds - unitPrice);
                flow = Math.Clamp(flow - flowStep, -1.0, 1.0);
            }
        }

        return new TradeEvaluation(total, flow, filled);
    }

    private static int MarginalPrice(in PricingContext ctx, int stock, int occupied, long freeFunds, double flow, bool buy)
    {
        var flowStep = 1.0 / ctx.Depth;

        // Evaluate supply, storage utilization, and order flow at the transition midpoint
        // (buy: s -> s - 1 at s - 0.5; sell: s - 1 -> s at s - 0.5). Because buying and
        // immediately selling back traverse identical midpoints in reverse, round-trip
        // arbitrage is mathematically impossible for any curve steepness.
        var midStock = Math.Max(0.0, stock + (buy ? -0.5 : 0.5)) + ctx.InboundMaterial * 0.5;
        var midOccupied = Math.Max(0.0, occupied + (buy ? -0.5 : 0.5));
        var midFlow = Math.Clamp(flow + (buy ? 0.5 : -0.5) * flowStep, -1.0, 1.0);

        var scarcity = ScarcityMultiplier(ctx.Material, midStock, ctx.Target);
        var flowImpact = 1.0 + midFlow * 0.22;
        // Apply the premium to the common midpoint. A buy and an immediate
        // resale traverse the same assay-depth tiers with the ordinary spread.
        var assayPremium = ctx.AssayOffice
            ? MaximumAssayPremiumPercent / 100.0 * Math.Clamp(1.0 - midStock / AssayIntakeTarget, 0.0, 1.0)
            : 0.0;
        var mid = ctx.Basis * scarcity * ctx.ChainMultiplier * flowImpact * (1.0 + assayPremium);

        // Port storage congestion depresses bids steeply when berths near capacity,
        // while keeping ask relief bounded well inside the bid-ask spread.
        var utilization = Math.Clamp(midOccupied / ctx.Capacity, 0.0, 1.5);
        var congestionFactor = utilization > 0.75 ? Math.Min(1.0, (utilization - 0.75) / 0.25) : 0.0;

        // Working-capital stress rations cash on buys from traders (lower bids).
        // Par funds scale with basis so single-unit fund deltas cannot invert the spread.
        var parFunds = 800.0 + ctx.Level * 650.0 + ctx.Basis * 6.0;
        var midFunds = Math.Max(0.0, freeFunds + (buy ? 0.5 : -0.5) * ctx.Basis);
        var liquidityRatio = Math.Clamp(midFunds / parFunds, 0.0, 2.0);
        var cashCrunch = liquidityRatio < 0.5 ? (0.5 - liquidityRatio) / 0.5 : 0.0;
        var cashFlush = liquidityRatio > 1.25 ? Math.Min(1.0, (liquidityRatio - 1.25) / 0.75) : 0.0;

        var halfSpreadRate = SpreadRate(ctx.Level, ctx.Relation, ctx.IsDomestic, Math.Abs(midFlow));
        var minHalfSpread = Math.Max(1.0, ctx.Basis / 18.0);
        var halfSpread = Math.Max(minHalfSpread, mid * halfSpreadRate);

        double rawBid = mid * (1.0 - congestionFactor * 0.15 - cashCrunch * 0.14 + cashFlush * 0.02) - halfSpread;
        double rawAsk = mid * (1.0 - congestionFactor * 0.02 - cashCrunch * 0.02 + cashFlush * 0.02) + halfSpread;
        if (buy && ctx.StandingPreferencePercent != 0)
            rawAsk *= 1.0 - ctx.StandingPreferencePercent / 100.0;

        var bid = Math.Max(1, (int)Math.Floor(rawBid + 0.5));
        var ask = Math.Max(bid + 2, (int)Math.Ceiling(rawAsk));
        return buy ? ask : bid;
    }

    private static double TargetStock(Port port, Material material)
    {
        var level = Math.Max(1, port.Level);
        var baseTarget = material switch
        {
            Material.Ore => 36.0,
            Material.Ice => 34.0,
            Material.Alloy => 42.0,
            Material.Cells => 42.0,
            Material.Relics => 14.0,
            _ => 30.0
        };

        var target = baseTarget + level * (material == Material.Relics ? 3.0 : 6.0);

        if (port.Has(Facility.Shipyard))
        {
            target += material switch
            {
                Material.Alloy => 12.0,
                Material.Cells => 8.0,
                Material.Ore => 6.0,
                _ => 0.0
            };

            // A shipyard low on private construction reserves pulls harder on local industrial markets.
            if (material is Material.Alloy or Material.Cells && port.Stock[material] < 16)
                target *= 1.0 + (16 - port.Stock[material]) / 16.0 * 0.15;
        }

        // Keep per-commodity target realistic relative to the port's physical warehouse capacity.
        var capacityCap = Math.Max(10.0, port.MarketQuota * 0.92);
        return Math.Min(target, capacityCap);
    }

    private static double MarketDepth(Port port, double target)
    {
        var level = Math.Max(1, port.Level);
        return Math.Max(8.0, target * (0.8 + level * 0.25));
    }

    private static double ScarcityMultiplier(Material material, double effectiveStock, double target)
    {
        var (maxPremium, maxDiscount) = material switch
        {
            Material.Relics => (1.10, 0.35),
            Material.Alloy or Material.Cells => (0.95, 0.45),
            Material.Ore or Material.Ice => (0.80, 0.50),
            _ => (0.85, 0.45)
        };

        var ratio = Math.Max(0.0, effectiveStock / Math.Max(1.0, target));
        if (ratio < 1.0)
        {
            // Convex scarcity curve: mild near equilibrium, sharp surge approaching stockout.
            var deficit = 1.0 - ratio;
            return 1.0 + maxPremium * (0.55 * deficit + 0.45 * deficit * deficit);
        }

        // Asymptotic glut curve: diminishing marginal value without ever collapsing to zero.
        var excess = ratio - 1.0;
        return 1.0 - maxDiscount * (excess / (excess + 1.15));
    }

    private static double ValueChainMultiplier(Port port, Material material)
    {
        // Couple raw feedstocks and refined industrial outputs (2 Ore -> 1 Alloy at a refinery, 2 Ice -> 1 Cells).
        if (material == Material.Ore)
        {
            var alloyRatio = port.MarketStock[Material.Alloy] / Math.Max(1.0, TargetStock(port, Material.Alloy));
            if (alloyRatio < 0.75) return 1.0 + (0.75 - alloyRatio) / 0.75 * 0.12;
            if (alloyRatio > 1.50) return 1.0 - Math.Min(0.06, (alloyRatio - 1.50) * 0.04);
            return 1.0;
        }

        if (material == Material.Ice)
        {
            var cellsRatio = port.MarketStock[Material.Cells] / Math.Max(1.0, TargetStock(port, Material.Cells));
            if (cellsRatio < 0.75) return 1.0 + (0.75 - cellsRatio) / 0.75 * 0.12;
            if (cellsRatio > 1.50) return 1.0 - Math.Min(0.06, (cellsRatio - 1.50) * 0.04);
            return 1.0;
        }

        if (material == Material.Alloy)
        {
            var oreRatio = port.MarketStock[Material.Ore] / Math.Max(1.0, TargetStock(port, Material.Ore));
            if (oreRatio < 0.50) return 1.0 + (0.50 - oreRatio) / 0.50 * 0.10;
            if (oreRatio > 1.50) return 1.0 - Math.Min(0.08, (oreRatio - 1.50) * 0.05);
            return 1.0;
        }

        if (material == Material.Cells)
        {
            var iceRatio = port.MarketStock[Material.Ice] / Math.Max(1.0, TargetStock(port, Material.Ice));
            if (iceRatio < 0.50) return 1.0 + (0.50 - iceRatio) / 0.50 * 0.10;
            if (iceRatio > 1.50) return 1.0 - Math.Min(0.08, (iceRatio - 1.50) * 0.05);
            return 1.0;
        }

        return 1.0;
    }

    private static double SpreadRate(int level, Relation relation, bool isDomestic, double flowMagnitude)
    {
        var rate = 0.08;
        rate += level switch
        {
            <= 1 => 0.015,
            2 => 0.0,
            _ => -0.015
        };

        if (isDomestic)
            rate -= 0.02;
        else if (relation == Relation.Trade)
            rate -= 0.015;
        else
            rate += 0.02;

        // Volatility widening during heavy one-sided order flow.
        rate += Math.Min(1.0, flowMagnitude) * 0.03;
        return Math.Clamp(rate, 0.045, 0.18);
    }

    private double DecayValue(double value, long anchorTick, double halfLifeSeconds)
    {
        if (Math.Abs(value) < 1e-6) return 0.0;
        var elapsedTicks = Math.Max(0L, (long)State.Tick - anchorTick);
        if (elapsedTicks == 0) return value;
        var tps = Math.Max(1.0, (double)TicksPerSecond);
        var elapsedSeconds = elapsedTicks / tps;
        var decayed = value * Math.Pow(0.5, elapsedSeconds / halfLifeSeconds);
        return Math.Abs(decayed) < 1e-4 ? 0.0 : decayed;
    }

    private double PeekDecayedFlow(SectorId sector, Material material)
    {
        return At(sector).TradePressure.TryGetValue(material, out var entry)
            ? Math.Clamp(DecayValue(entry.Pressure, entry.Tick, FlowHalfLifeSeconds), -1, 1)
            : 0;
    }

    private void SetFlow(SectorId sector, Material material, double pressure) =>
        At(sector).TradePressure[material] = new(Math.Clamp(pressure, -1, 1), State.Tick);

    private void PulseFlow(SectorId sector, Material material, double delta)
    {
        if (Math.Abs(delta) >= 1e-5) SetFlow(sector, material, PeekDecayedFlow(sector, material) + delta);
    }

    private static double LaborPool(Port port) => 4.0 + Math.Max(1, port.Level) * 4.0;

    // Marginal wage schedule: baseline 37 cr/crew at rest, scaling up as rapid
    // recruitment drains the local port's labor pool (immune to split-hiring).
    private static int MarginalCrewWage(double pressure, double laborPool, int index)
    {
        var marginalPressure = pressure + index / laborPool;
        var multiplier = 1.0 + Math.Min(0.55, marginalPressure * 0.45);
        return Math.Max(BaseCrewWage, (int)Math.Round(BaseCrewWage * multiplier));
    }

    // What recruiting a full complement here costs right now, and how many rested hands the port still has before
    // the wage schedule saturates. Hiring past the rested hands is allowed at the higher marginal wage.
    public CrewHireQuote QuoteCrewHire(SectorId at, int count)
    {
        if (!Valid(at) || At(at).Port is not { } port || count <= 0) return default;
        var laborPool = LaborPool(port);
        var pressure = PeekDecayedLaborPressure(at);
        long cost = 0;
        for (var i = 0; i < count; i++) cost += MarginalCrewWage(pressure, laborPool, i);
        var rested = (int)Math.Max(0, Math.Floor(laborPool * (1 - Math.Min(1, pressure)) + 1e-9));
        return new(count, (int)Math.Min(int.MaxValue, cost), (int)laborPool, rested);
    }

    private double PeekDecayedLaborPressure(SectorId sector)
    {
        var entry = At(sector).LaborPressure;
        return Math.Clamp(DecayValue(entry.Pressure, entry.Tick, LaborHalfLifeSeconds), 0, 2);
    }

    private void AddLaborPressure(SectorId sector, double delta)
    {
        if (delta > 0) At(sector).LaborPressure = new(Math.Clamp(PeekDecayedLaborPressure(sector) + delta, 0, 2), State.Tick);
    }

    private void RecordBilateralTrade(Banner actor, Banner counterparty, int value)
    {
        if (actor == counterparty || value <= 0) return;
        foreach (var pair in State.Diplomacy)
        {
            if (pair.A != actor || pair.B != counterparty)
                if (pair.B != actor || pair.A != counterparty) continue;
            pair.TradeVolume = Math.Min(100_000L, pair.TradeVolume + value);
            return;
        }
    }

    public int ReservedCapacity(SectorId at, bool market)
    {
        if (!Valid(at) || At(at).Port is not { } port) return 0;
        var total = 0;
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Shipment is { } item && item.Destination == at && item.Receiver == port.Owner &&
                item.Sale == market)
                total += item.Units;
        if (!market && State.Tender is { Bay: LaunchBay.Pod } pod && pod.Sector == at && port.Owner == Banner.Freehold)
            total += pod.Units;
        if (!market && port.Build is { Phase: YardPhase.AwaitingFunding } project) total += project.StagedInputs.Total;
        return total + FreightHeldAt(at, market);
    }

    public int AvailableCapacity(SectorId at, bool market)
    {
        if (!Valid(at) || At(at).Port is not { } port) return 0;
        var room = market ? port.MarketCapacity - port.MarketStock.Total : port.WarehouseCapacity - port.Stock.Total;
        return Math.Max(0, room - ReservedCapacity(at, market));
    }

    public int MarketIntake(SectorId at, Material material)
    {
        if (!Valid(at) || At(at).Port is not { } port) return 0;

        // Level-I exchanges gate relic demand at 4 t until upgraded or covered by a
        // Freehold trade treaty with the owning banner. Freehold-owned level-I
        // exchanges keep the gate so early home-market relic dumping is throttled.
        var relicGate = material == Material.Relics && port.Level < 2 &&
            (port.Owner == Banner.Freehold || Between(Banner.Freehold, port.Owner) != Relation.Trade);
        var quota = relicGate ? Math.Min(port.MarketQuota, LevelOneRelicQuota) : port.MarketQuota;
        return Math.Min(AvailableCapacity(at, market: true),
            Math.Max(0, quota - port.MarketStock[material] - Inventory(at, material).PublicInbound - FreightHeldAt(at, true, material)));
    }

    private int ReservedFunds(SectorId at)
    {
        if (!Valid(at) || At(at).Port is not { } port) return 0;
        var owner = port.Owner;
        var reserved = 0;
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Shipment is { } item && item.Destination == at && item.Receiver == owner)
                reserved += item.Payout;
        return reserved;
    }

    private int FreeFunds(SectorId at) => Valid(at) && At(at).Port is { } port
        ? Math.Max(0, port.Funds - ReservedFunds(at))
        : 0;

    private ActionResult ExchangeAt(Ship ship, SectorId at, Material material, int amount, int purchaseDiscount = 0)
    {
        if (!Valid(at) || !Enum.IsDefined(material) || amount is 0 or < -MaxOrderUnits or > MaxOrderUnits)
            return ActionResult.Reject("Choose a commodity and a valid quantity.");
        if (!ship.Alive || ship.Sector != at || At(at).Port is not { } port ||
            !port.Has(Facility.Exchange) || Hostile(ship.Banner, port.Owner))
            return ActionResult.Reject("An accessible exchange is required.");

        var faction = Of(ship.Banner);
        var buying = amount > 0;
        var units = Math.Abs(amount);
        var ctx = BuildContext(at, port, material, ship.Banner);
        var eval = EvaluateOrder(ctx, units, buying);
        if (eval.TotalValue <= 0 || eval.TotalValue > int.MaxValue)
            return ActionResult.Reject("Order value is outside supported exchange limits.");

        var value = (int)Math.Max(1, eval.TotalValue - (buying ? purchaseDiscount : 0));

        // Validate all physical and financial invariants atomically before any mutation.
        if (buying)
        {
            var available = port.MarketStock[material];
            if (available < units)
                return ActionResult.Reject($"Exchange only has {available} t {MaterialName(material)} on hand.");
            var freeHold = Math.Max(0, ship.Capacity - ship.Cargo.Total);
            if (freeHold < units)
                return ActionResult.Reject($"Hold needs {units} t free ({freeHold} t available).");
            if (faction.Credits < value)
                return ActionResult.Reject($"Purchase needs {value:N0} cr (have {faction.Credits:N0} cr).");
            if ((long)port.Funds + value > int.MaxValue)
                return ActionResult.Reject("Exchange treasury limit reached.");
        }
        else
        {
            var onBoard = UncommittedCargo(ship, material);
            if (onBoard < units)
                return ActionResult.Reject($"Hold only carries {onBoard} t {MaterialName(material)}.");
            var freeRoom = MarketIntake(at, material);
            if (freeRoom < units)
                return ActionResult.Reject($"Exchange only has {freeRoom} t free storage.");
            var freeFunds = FreeFunds(at);
            if (freeFunds < value)
                return ActionResult.Reject($"Exchange only has {freeFunds:N0} cr free funds (needs {value:N0} cr).");
            if ((long)faction.Credits + value > int.MaxValue)
                return ActionResult.Reject("Faction treasury limit reached.");
        }

        // Closed-loop settlement: credits and cargo are strictly conserved between actor and port.
        var debit = buying ? value : -value;
        faction.Credits -= debit;
        port.Funds += debit;
        ship.Cargo = ship.Cargo.Add(material, amount);
        port.MarketStock = port.MarketStock.Add(material, -amount);
        RecordStockFlow(port, material, StockPool.Exchange, -amount);
        port.MarketVolume += units;
        RecordEconomy(EconomyEntryKind.SpotTrade, at, ship.Banner, EconomyAccount.Faction, EconomyAccount.Exchange,
            debit, ship: ship.Id);
        RecordEconomy(EconomyEntryKind.SpotTrade, at, ship.Banner,
            buying ? EconomyAccount.Exchange : EconomyAccount.Vessel, buying ? EconomyAccount.Vessel : EconomyAccount.Exchange,
            material: material, units: units, ship: ship.Id);

        SetFlow(at, material, eval.FinalFlow);
        RecordBilateralTrade(ship.Banner, port.Owner, value);
        if (buying) TrackProofPickup(ship, at, material, units);
        else TrackProofDischarge(ship, at, material, units, intoDepot: false);

        if (ship.Banner == Banner.Freehold && !buying)
        {
            State.Progress.Sold += units;
            if (material == Material.Relics) State.Progress.RelicsSold += units;
        }

        return ActionResult.Accept($"{(buying ? "Bought" : "Sold")} {units} t {MaterialName(material)} / {value:N0} cr.");
    }

    private ActionResult ManualTrade(Material material, int amount)
    {
        if (!Flagship.Docked) return ActionResult.Reject("Dock to use the exchange.");
        var result = ExchangeAt(Flagship, Flagship.Sector, material, amount);
        if (result.Ok) Emit(NoticeKind.Trade, default, default, Flagship.Banner);
        return result;
    }

    private ActionResult SellCargo()
    {
        var ship = Flagship;
        if (!ship.Docked || Local.Port is not { } port || !port.Has(Facility.Exchange) || !Accessible(ship.Banner, ship.Sector))
            return ActionResult.Reject("Dock at an exchange to sell cargo.");

        var candidates = new List<(Material Material, int Bid)>();
        foreach (var material in Catalog.Materials)
        {
            if (UncommittedCargo(ship, material) <= 0) continue;
            candidates.Add((material, Market(ship.Sector, material).Bid));
        }

        if (candidates.Count == 0)
            return ActionResult.Reject("Cargo hold is empty.");

        // Liquidate highest unit-value commodities first when exchange room or funds are scarce.
        candidates.Sort((a, b) =>
        {
            var cmp = b.Bid.CompareTo(a.Bid);
            return cmp != 0 ? cmp : ((int)a.Material).CompareTo((int)b.Material);
        });

        var sold = 0;
        var before = Credits;
        var spaceLimited = false;
        var fundsLimited = false;

        foreach (var (material, _) in candidates)
        {
            while (UncommittedCargo(ship, material) > 0)
            {
                var room = MarketIntake(ship.Sector, material);
                if (room <= 0)
                {
                    spaceLimited = true;
                    break;
                }

                var funds = FreeFunds(ship.Sector);
                if (funds <= 0)
                {
                    fundsLimited = true;
                    break;
                }

                var cap = Math.Min(UncommittedCargo(ship, material), Math.Min(room, MaxOrderUnits));
                var ctx = BuildContext(ship.Sector, port, material, ship.Banner);

                // Binary search maximum sellable units within current exchange free funds.
                var lo = FundedSaleUnits(ctx, cap);

                if (lo <= 0)
                {
                    fundsLimited = true;
                    break;
                }

                if (!ExchangeAt(ship, ship.Sector, material, -lo).Ok)
                    break;

                sold += lo;
            }
        }

        if (sold == 0)
        {
            if (spaceLimited && !fundsLimited)
                return ActionResult.Reject("No cargo sold; exchange storage is full.");
            if (fundsLimited && !spaceLimited)
                return ActionResult.Reject("No cargo sold; exchange lacks free funds.");
            return ActionResult.Reject("No cargo sold. Check the hold and the exchange.");
        }

        Emit(NoticeKind.Trade, default, default, ship.Banner);
        var earned = Credits - before;
        if (ship.Cargo.Total > 0)
        {
            if (spaceLimited)
                return ActionResult.Accept($"Sold {sold} t for {earned:N0} cr (exchange storage full).");
            if (fundsLimited)
                return ActionResult.Accept($"Sold {sold} t for {earned:N0} cr (exchange funds exhausted).");
        }

        return ActionResult.Accept($"Sold {sold} t for {earned:N0} cr.");
    }

    private ActionResult Transfer(Material material, int amount)
    {
        var ship = Flagship;
        if (!Enum.IsDefined(material) || amount is 0 or < -MaxOrderUnits or > MaxOrderUnits)
            return ActionResult.Reject("Choose a commodity and a valid quantity.");
        if (!ship.Alive || !ship.Docked || Local.Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Dock at a Freehold warehouse.");

        if (amount > 0)
        {
            var available = DepotSpendable(port, material, PortSupplyPriority.Market);
            if (available < amount)
                return ActionResult.Reject($"Warehouse has {available} t {MaterialName(material)} available after depot reserves.");
            var freeHold = Math.Max(0, ship.Capacity - ship.Cargo.Total);
            if (freeHold < amount)
                return ActionResult.Reject($"Hold needs {amount} t free ({freeHold} t available).");
        }
        else
        {
            var deposit = -amount;
            var available = UncommittedCargo(ship, material);
            if (available < deposit)
                return ActionResult.Reject($"Hold has {available} t {MaterialName(material)} available to move.");
            var freeRoom = AvailableCapacity(ship.Sector, market: false);
            if (freeRoom < deposit)
                return ActionResult.Reject($"Warehouse only has {freeRoom} t free space.");
        }

        ship.Cargo = ship.Cargo.Add(material, amount);
        port.Stock = port.Stock.Add(material, -amount);
        if (amount > 0) TrackProofPickup(ship, ship.Sector, material, amount);
        else TrackProofDischarge(ship, ship.Sector, material, -amount, intoDepot: true);
        RecordStockFlow(port, material, StockPool.Depot, -amount);
        RecordEconomy(EconomyEntryKind.DepotTransfer, ship.Sector, ship.Banner,
            amount > 0 ? EconomyAccount.Depot : EconomyAccount.Vessel, amount > 0 ? EconomyAccount.Vessel : EconomyAccount.Depot,
            material: material, units: Math.Abs(amount), ship: ship.Id);
        return ActionResult.Accept($"{(amount > 0 ? "Withdrew" : "Deposited")} {Math.Abs(amount)} t {MaterialName(material)}.");
    }

    private ActionResult RunPlant(Material material)
    {
        var ship = Flagship;
        if (!ship.Alive || !Enum.IsDefined(material))
            return ActionResult.Reject("Select a valid feedstock to process.");

        var required = ship.Fit.Plant switch
        {
            Module.Smelter => Material.Ore,
            Module.Fractionator => Material.Ice,
            _ => (Material?)null
        };
        if (required != material)
            return ActionResult.Reject("Fit the appropriate processing unit.");
        if (PowerShed(ship, Slot.Plant))
            return ActionResult.Reject("The plant is shut down by a brownout. Cool the core or raise its power priority.");

        var batches = ship.Fit.Tune.Plant == Processing.Batch ? 2 : 1;
        var amount = (material == Material.Ore ? 3 : 2) * batches;
        var availableFeedstock = UncommittedCargo(ship, material);
        if (availableFeedstock < amount)
            return ActionResult.Reject($"Needs {amount} t {MaterialName(material)} feedstock (have {availableFeedstock} t available).");
        var heat = ship.Fit.Tune.Plant switch { Processing.Cold => 7, Processing.Batch => 30, _ => 13 };
        if (ship.Heat > Math.Min(82, 100 - heat))
            return ActionResult.Reject($"Processing plant too hot ({ship.Heat:0}/{Math.Min(82, 100 - heat)} max).");

        var product = material == Material.Ore ? Material.Alloy : Material.Cells;
        ship.Cargo = ship.Cargo.Add(material, -amount).Add(product, batches);
        ship.Heat += heat;
        State.Progress.Smelted += batches;
        RecordEconomy(EconomyEntryKind.FeedstockConsumed, ship.Sector, ship.Banner, EconomyAccount.Vessel,
            EconomyAccount.Industry, material: material, units: amount, ship: ship.Id);
        RecordEconomy(EconomyEntryKind.ProductMade, ship.Sector, ship.Banner, EconomyAccount.Industry,
            EconomyAccount.Vessel, material: product, units: batches, ship: ship.Id);
        return ActionResult.Accept($"Onboard plant produced {batches} t {MaterialName(product)}.");
    }

    public bool CanServiceAtYard(Ship ship) => ship.TransitSeconds == 0 && IsRepairYard(ship.Sector, ship.Banner) &&
        (ship.Id != State.Flagship || ship.Docked);

    public RefitOffer QuoteRefit(Ship ship, Module module) => QuoteRefit(ship, module, Credits, 0);

    private RefitOffer QuoteRefit(Ship ship, Module module, int available, int discount)
    {
        if (!DomainGuard.IsDefined(module)) return new(ship.Fit, 0, "Select a valid component.");
        if (!Valid(ship.Sector)) return new(ship.Fit, 0, "Select a ship in a valid sector.");
        var part = Catalog.Part(module);
        var old = ship.Fit.At(part.Slot);
        if (old == module) return new(ship.Fit, 0, "That component is installed.");

        var fitting = ship.Fit.With(part.Slot, module);
        var salvagePercent = At(ship.Sector).Port?.Level switch
        {
            >= 3 => 35,
            2 => 30,
            _ => 25
        };
        var (fromSpares, toSpares) = ship.Banner == Banner.Freehold ? SparePlan(ship.Sector, old, module) : (false, false);
        var credit = old is { } prior && !toSpares ? Catalog.Part(prior).Price * salvagePercent / 100 : 0;
        var cost = fromSpares ? -credit : part.Price - credit - discount;
        if (ship is not { Banner: Banner.Freehold, Alive: true } || !CanServiceAtYard(ship))
            return new(fitting, cost, "Bring the Freehold ship to an available service yard.");
        if (part.Slot == Slot.Plant && Catalog.Ship(ship.Hull).Slots < 8)
            return new(fitting, cost, "This hull has no processing slot.");
        if (fitting.Frame.LayoutBlocker(ship.Hull, fitting.HasPlant()) is { } layoutIssue)
            return new(fitting, cost, layoutIssue);
        if (Catalog.Draw(fitting) > Catalog.Part(fitting.Core).Rating)
            return new(fitting, cost, "Fit a higher-output core first.");
        if (ship.Cargo.Total > Catalog.Ship(ship.Hull).Cargo + Catalog.Part(fitting.Hold).Rating)
            return new(fitting, cost, "Unload cargo before reducing hold capacity.");
        if (cost > 0 && available < cost)
            return new(fitting, cost, $"Refit needs {cost:N0} cr after trade-in (have {available:N0} cr).");
        if (cost < 0 && FreeFunds(ship.Sector) < -cost)
            return new(fitting, cost, $"Shipyard lacks {-cost:N0} cr free funds for trade-in refund.");
        return new(fitting, cost, null, fromSpares, toSpares);
    }

    private ActionResult FitModule(ShipId id, Module module, int discount = 0)
    {
        if (Find(id) is not { Banner: Banner.Freehold, Alive: true } ship)
            return ActionResult.Reject("Select a Freehold ship for refit.");
        var offer = QuoteRefit(ship, module, Credits, discount);
        if (offer.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var port = At(ship.Sector).Port!;
        var spec = Catalog.Part(module);
        var cost = offer.NetCost;
        if ((long)port.Funds + cost > int.MaxValue) return ActionResult.Reject("Shipyard treasury limit reached.");
        var previousFit = ship.Fit;
        Of(ship.Banner).Credits -= cost;
        port.Funds += cost;
        RecordEconomy(EconomyEntryKind.Refit, ship.Sector, ship.Banner, EconomyAccount.Faction, EconomyAccount.Exchange, cost, ship: ship.Id);
        ship.Fit = offer.Plan;
        ship.Shield = Math.Min(ship.Shield, ship.MaximumShield);
        State.Progress.Refit++;
        var drawn = offer.FromSpares ? module : (Module?)null;
        var stored = offer.ToSpares ? previousFit.At(spec.Slot) : null;
        if (drawn is not null || stored is not null) MoveSpares(port, drawn, stored);
        RecordRefitUndo(ship.Id, ship.Sector, previousFit, cost, drawn, stored);

        // Module fabrication creates localized demand ripples in industrial components.
        var pulse = Math.Min(0.18, spec.Price / 2500.0);
        PulseFlow(ship.Sector, Material.Cells, pulse);
        PulseFlow(ship.Sector, Material.Alloy, pulse * 0.65);

        var spares = (drawn is null ? "" : " from yard spares") +
            (stored is { } kept ? $"; {Catalog.Part(kept).Name} stored as a spare" : "");
        return cost >= 0
            ? ActionResult.Accept($"Installed {spec.Name}{spares} / {cost:N0} cr.")
            : ActionResult.Accept($"Installed {spec.Name}{spares} / refunded {-cost:N0} cr.");
    }

    private ActionResult Hire(ShipId id, int count)
    {
        if (Find(id) is not { Banner: Banner.Freehold, Alive: true } ship || !CanServiceAtYard(ship))
            return ActionResult.Reject("Bring the ship to an available shipyard to recruit.");
        if (count < 1)
            return ActionResult.Reject("Choose at least 1 crew member to recruit.");

        var needed = ship.RequiredCrew - ship.Crew;
        if (needed <= 0)
            return ActionResult.Reject("Crew complement is full.");

        count = Math.Min(count, needed);
        var port = At(ship.Sector).Port!;
        var laborPool = LaborPool(port);
        var pressure = PeekDecayedLaborPressure(ship.Sector);

        long totalCost = 0;
        var affordable = 0;
        for (var i = 0; i < count; i++)
        {
            totalCost += MarginalCrewWage(pressure, laborPool, i);
            if (totalCost <= Credits) affordable = i + 1;
        }

        if (totalCost > int.MaxValue || Credits < totalCost)
        {
            var hint = affordable > 0 ? $" (can afford {affordable})" : string.Empty;
            return ActionResult.Reject($"Recruitment of {count} crew needs {totalCost:N0} cr{hint}.");
        }

        var cost = (int)totalCost;
        if ((long)port.Funds + cost > int.MaxValue) return ActionResult.Reject("The yard treasury is full.");
        Of(ship.Banner).Credits -= cost;
        port.Funds += cost;
        RecordEconomy(EconomyEntryKind.CrewRecruitment, ship.Sector, ship.Banner, EconomyAccount.Faction, EconomyAccount.Exchange,
            cost, ship: ship.Id);
        port.Hired += count;
        ship.Crew += count;
        State.Progress.CrewHired += count;
        AddLaborPressure(ship.Sector, count / laborPool);
        if (ship.Crew == ship.RequiredCrew && ship.Voyage == Voyage.Waiting && ship.Status == CrewShortfall)
        {
            ship.Voyage = Voyage.Idle;
            ship.Status = "Crew ready";
        }

        return ActionResult.Accept($"{ship.Name} signed {count} crew / {cost:N0} cr.");
    }

    private ActionResult RepairShip(Repair repair)
    {
        if (Find(repair.Ship) is not { Banner: Banner.Freehold, Alive: true } ship)
            return ActionResult.Reject("Select a living Freehold ship for repairs.");

        return RepairVessel(ship, repair.ExpectedCost, repair.ExpectedAlloy);
    }

    public RepairOffer QuoteRepair(Ship ship)
    {
        if (!CanServiceAtYard(ship)) return new(0, 0, "Return to an available service yard.");
        var damage = (double)(ship.MaximumHull - ship.HitPoints);
        // A subsystem left degraded by a heavy hit is refitted with the hull at a flat yard fee.
        var wearCost = ModuleOverhaulCost(ship) + (ship.FaultLasting ? FaultRepairCost : 0) + SectionRepairCost(ship);
        if (damage <= 0.0 && wearCost <= 0)
            return new(0, 0, "Hull is already sound.");

        var port = At(ship.Sector).Port!;
        var alloyTarget = TargetStock(port, Material.Alloy);
        var localAlloy = port.MarketStock[Material.Alloy] + port.Stock[Material.Alloy];
        var alloyRatio = localAlloy / Math.Max(1.0, alloyTarget);

        // Shipyard repair pricing reflects yard efficiency and local Alloy availability.
        var yardFactor = port.Level switch
        {
            >= 3 => 0.90,
            2 => 0.95,
            _ => 1.00
        };
        var materialFactor = alloyRatio < 0.40
            ? 1.0 + (0.40 - alloyRatio) / 0.40 * 0.18
            : alloyRatio > 1.0
                ? 1.0 - Math.Min(0.05, (alloyRatio - 1.0) * 0.05)
                : 1.0;

        var hullPrice = damage > 0.0
            ? (int)Math.Clamp(Math.Ceiling(damage * BaseRepairRate * yardFactor * materialFactor), 1.0, int.MaxValue)
            : 0;
        var price = (int)Math.Clamp((long)hullPrice + wearCost, 1L, int.MaxValue);
        var parts = damage > 0.0 && (ship.Withdrawal is not null || port.Owner != ship.Banner)
            ? (int)Math.Ceiling(damage / 38) : 0;
        var blocker = Of(ship.Banner).Credits < price ? $"Repairs need {price:N0} cr." : port.Stock.Alloy < parts ?
            port.Owner == ship.Banner ? $"Deposit {parts - port.Stock.Alloy} t more alloy at the yard." : "The host yard is short of repair alloy." :
            (long)port.Funds + price > int.MaxValue ?
            "The yard treasury is full." : null;
        return new(price, parts, blocker, wearCost);
    }

    private ActionResult RepairVessel(Ship ship, int? expectedCost = null, int? expectedAlloy = null)
    {
        var quote = QuoteRepair(ship);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (expectedCost is { } credits && quote.Price != credits || expectedAlloy is { } alloy && quote.Alloy != alloy)
            return ActionResult.Reject("Repair terms changed. Review the current quote.");
        var port = At(ship.Sector).Port!;
        var damage = (double)(ship.MaximumHull - ship.HitPoints);
        Of(ship.Banner).Credits -= quote.Price;
        port.Funds += quote.Price;
        port.Stock = port.Stock.Add(Material.Alloy, -quote.Alloy);
        RecordStockFlow(port, Material.Alloy, StockPool.Depot, -quote.Alloy);
        RecordEconomy(EconomyEntryKind.VesselRepair, ship.Sector, ship.Banner, EconomyAccount.Faction, EconomyAccount.Exchange,
            quote.Price, ship: ship.Id);
        RecordEconomy(EconomyEntryKind.VesselRepair, ship.Sector, ship.Banner, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Alloy, units: quote.Alloy, ship: ship.Id);
        ship.HitPoints = ship.MaximumHull;
        if (ship.ModuleWear is { } wear) Array.Clear(wear);
        ClearFault(ship);
        RestoreSections(ship);
        if (ship.Banner == Banner.Freehold)
        {
            State.Progress.Repairs++;
            CreditOfficerTask(ship, OfficerTask.Repair, $"repair:{ship.Id.Value}:{State.Tick}",
                1, $"Repaired {ship.Name} at {Spec(ship.Sector).Name}");
            CreditStationChiefTask(ship.Sector, OfficerTask.Repair, $"yard-repair:{ship.Id.Value}:{State.Tick}",
                1, $"Repaired {ship.Name}");
            if (CaptainOf(ship) is { } repairCaptain)
                RecordCaptainQualification(repairCaptain, CaptainCertificate.Engineering, ship.Id, ship.Sector, 1,
                    $"repair:{ship.Id.Value}:{State.Tick}");
        }

        // Major hull repairs pull modestly on local Alloy demand.
        PulseFlow(ship.Sector, Material.Alloy, Math.Min(0.20, damage / 400.0));

        return ActionResult.Accept($"{ship.Name} repaired / {quote.Price:N0} cr.");
    }

    private ActionResult ChangeFlagship(ShipId id)
    {
        var old = Flagship;
        if (old.Packed.Total > 0) return ActionResult.Reject("Unpack the sealed pallet in Mining (V) before changing ships.");
        if (!old.Docked || id == old.Id || Find(id) is not { Banner: Banner.Freehold, Alive: true } next ||
            next.Sector != old.Sector || next.TransitSeconds != 0 || next.Crew < next.RequiredCrew || next.Shipment is not null ||
            next.Freight is not null || next.Withdrawal is not null || next.Posting is not null)
            return ActionResult.Reject("Dock with a fully crewed, uncommitted Freehold ship in the same sector.");

        old.Docked = false;
        old.Order = new(Duty.Standby, old.Sector, old.Sector);
        old.Status = "Standing by";
        next.Order = new(Duty.Standby, next.Sector, next.Sector);
        next.Voyage = Voyage.Idle;
        next.Docked = true;
        StepPower(next, 0);
        next.Position = old.Position;
        next.Velocity = default;
        next.Status = "Flagship";
        State.Wing = default;
        Flagship.TravelTicks = 0;
        State.Flagship = id;
        return ActionResult.Accept($"Flight controls transferred to {next.Name}.");
    }

    private ActionResult ChangeRelation(SetRelation command)
    {
        var (banner, status, acceptedFee) = command;
        var terms = QuotePosture(banner, status);
        if (terms.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (acceptedFee is { } accepted && accepted != terms.Fee)
            return ActionResult.Reject("The envoy fee changed. Review the new terms.");
        var pair = State.Diplomacy.Find(item => item.A == Banner.Freehold && item.B == banner)!;
        var price = terms.Fee;

        Of(Banner.Freehold).Credits -= price;
        Of(banner).Credits += price;
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Faction, price);
        pair.Status = status;
        pair.ChangedAt = State.Tick;

        if (status == Relation.Trade)
        {
            State.Progress.Treaties++;
            AdjustStanding(banner, StandingPerTreaty, "Trade treaty");
        }
        else if (status == Relation.War)
        {
            AdjustStanding(banner, StandingPerWar, "Declaration of war");
            pair.TradeVolume = 0;
            if (State.LatestFreightId != 0)
                foreach (var ship in State.Ships) ExpireFreight(ship);
        }

        if (Flagship.Docked && !Accessible(Banner.Freehold, Flagship.Sector))
        {
            Flagship.Docked = false;
            Flagship.Position = Vector2.UnitY * (BerthRadius + 20);
        }

        return ActionResult.Accept($"{Catalog.Faction(banner).Name} / {status}.");
    }

    private readonly record struct PricingContext(
        int Basis,
        Material Material,
        int Level,
        int Stock,
        int InboundMaterial,
        int Capacity,
        int Occupied,
        int FreeFunds,
        double Target,
        double Depth,
        double Flow,
        double ChainMultiplier,
        Relation Relation,
        bool IsDomestic,
        bool AssayOffice,
        int StandingPreferencePercent = 0);

    private readonly record struct TradeEvaluation(long TotalValue, double FinalFlow, int FilledUnits);

}

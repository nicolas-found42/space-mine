namespace FarClaim.Core;

public enum StockPool { Depot, Exchange }
public enum SupplyCondition { Unavailable, Observing, Stable, Shortfall, Delayed }

public readonly record struct SupplyForecast(
    int Stock, int Protected, int Inbound, int Delivered, int Consumed,
    int? ArrivalSeconds, int? DepletionSeconds, int Shortfall, SupplyCondition Condition, int YardDemand);

public readonly record struct StockSample(
    long Bucket, Load DepotDelivered, Load DepotConsumed, Load ExchangeDelivered, Load ExchangeConsumed);

public sealed partial class Campaign
{
    private const int StockBucketSeconds = 5;
    private const int StockBucketCount = 12;

    private void RecordDepotUse(Port port, Load materials)
    {
        foreach (var material in Catalog.Materials)
            RecordStockFlow(port, material, StockPool.Depot, -materials[material]);
    }

    private static int ExchangeReserve(Port port, Material material, bool underFire)
    {
        if (port.Processing.SupplyPriority.HasValue)
            return PolicyReserve(port, material, PortSupplyPriority.Market);
        var yard = port.Has(Facility.Shipyard) ? 4 : 0;
        var war = underFire ? 10 : 0;
        var reserve = material switch
        {
            Material.Alloy => 30 + Math.Min(12, (Math.Max(0, port.MaximumIntegrity - port.Integrity) + 19) / 20) + war,
            Material.Cells => 30 + (port.Has(Facility.Relay) && port.SupplySeconds < 10 ? 6 : 0) + yard + war,
            Material.Silica => 33 + yard,
            _ => 33
        };
        return port.Build is { Phase: YardPhase.AwaitingFunding } build ? Math.Max(reserve, build.Materials[material] - build.StagedInputs[material]) : reserve;
    }

    private void RecordStockFlow(Port port, Material material, StockPool pool, int amount)
    {
        if (amount == 0) return;
        if (pool == StockPool.Depot && material == Material.Cells && amount < 0) TrackProofDepotUse(port);
        var history = port.Processing.StockHistory;
        var bucket = State.Tick / TicksPerSecond / StockBucketSeconds;
        if (history.Count == 0 || history[^1].Bucket != bucket)
        {
            if (history.Count == StockBucketCount) history.RemoveAt(0);
            history.Add(new(bucket, default, default, default, default));
        }
        var sample = history[^1];
        history[^1] = (pool, amount > 0) switch
        {
            (StockPool.Depot, true) => sample with { DepotDelivered = sample.DepotDelivered.Add(material, amount) },
            (StockPool.Depot, false) => sample with { DepotConsumed = sample.DepotConsumed.Add(material, -amount) },
            (StockPool.Exchange, true) => sample with { ExchangeDelivered = sample.ExchangeDelivered.Add(material, amount) },
            _ => sample with { ExchangeConsumed = sample.ExchangeConsumed.Add(material, -amount) }
        };
    }

    public SupplyForecast ForecastSupply(SectorId destination, Material material, StockPool pool)
    {
        if (!Valid(destination) || !Enum.IsDefined(material) || !Enum.IsDefined(pool) ||
            At(destination).Port is not { } port)
            return default;

        var sector = At(destination);
        var exchange = pool == StockPool.Exchange;
        var current = (exchange ? port.MarketStock : port.Stock)[material];
        var protectedStock = exchange ? 0 : Math.Min(current, port.Processing.SupplyPriority is { } selected
            ? PolicyReserve(port, material, selected == PortSupplyPriority.Market ? PortSupplyPriority.Industry : PortSupplyPriority.Market)
            : ExchangeReserve(port, material, sector.HostileSeconds > 0));
        var seconds = State.Tick / TicksPerSecond;
        var oldest = seconds / StockBucketSeconds - StockBucketCount + 1;
        var delivered = 0;
        var consumed = 0;
        foreach (var sample in port.Processing.StockHistory)
        {
            if (sample.Bucket < oldest) continue;
            delivered = (int)Math.Min(int.MaxValue, (long)delivered + (exchange ? sample.ExchangeDelivered : sample.DepotDelivered)[material]);
            consumed = (int)Math.Min(int.MaxValue, (long)consumed + (exchange ? sample.ExchangeConsumed : sample.DepotConsumed)[material]);
        }

        var inbound = 0;
        int? arrival = null;
        foreach (var ship in State.Ships)
        {
            if (!exchange && ship.Alive && ship.Freight is { } job && job.Terms.Destination == destination &&
                job.Terms.Material == material && State.Tick < job.Deadline && FreightOpen(ship, job))
            {
                inbound += job.Terms.Units;
                if (ship.Id != State.Flagship && FreightArrival(ship, job) is { } estimate &&
                    (arrival is null || estimate < arrival)) arrival = estimate;
            }
            if (!ship.Alive || ship.Shipment is not { } item || item.Destination != destination ||
                item.Receiver != port.Owner || item.Material != material || item.Sale != exchange ||
                Hostile(ship.Banner, port.Owner) || ship.Cargo[material] < item.Units ||
                seconds - item.BookedAt > ShipmentExpirySeconds) continue;
            inbound += item.Units;
            var from = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
            if (!FindLane(from, destination, ship.Banner, false, out _, out var hops) || hops > ship.Fuel) continue;
            var eta = Math.Max(1, ship.TransitSeconds + hops * LaneTravelSeconds(ship));
            if (seconds + eta - item.BookedAt > ShipmentExpirySeconds) continue;
            if (arrival is null || eta < arrival) arrival = eta;
        }

        var window = Math.Clamp(seconds, 1, StockBucketSeconds * StockBucketCount);
        var relayCharge = !exchange && material == Material.Cells && port.Has(Facility.Relay) ? port.SupplySeconds : 0;
        int? depletion = consumed > 0 ? (int)Math.Ceiling((double)current * window / consumed) + relayCharge
            : current == 0 && relayCharge > 0 ? relayCharge : null;
        var demandSeconds = Math.Max(0, (arrival ?? 15) - relayCharge);
        var projected = (int)Math.Min(int.MaxValue, Math.Ceiling((double)consumed * demandSeconds / window));
        var need = !exchange && port.Build is { Phase: YardPhase.AwaitingFunding } project ? project.Materials[material] - project.StagedInputs[material] : 0;
        var shortfall = (int)Math.Max(0, Math.Min(int.MaxValue, (long)projected + need - current));
        var condition = shortfall > 0 ? SupplyCondition.Shortfall
            : inbound > 0 && arrival is null ? SupplyCondition.Delayed
            : consumed == 0 ? SupplyCondition.Observing : SupplyCondition.Stable;
        return new(current, protectedStock, inbound, delivered, consumed, arrival, depletion, shortfall, condition, need);
    }

    private static bool ValidStockHistory(List<StockSample>? history, long tick)
    {
        if (history is null || history.Count > StockBucketCount) return false;
        long previous = -1;
        foreach (var sample in history)
        {
            if (sample.Bucket <= previous || sample.Bucket > tick / TicksPerSecond / StockBucketSeconds ||
                !sample.DepotDelivered.Covers(default) || !sample.DepotConsumed.Covers(default) ||
                !sample.ExchangeDelivered.Covers(default) || !sample.ExchangeConsumed.Covers(default)) return false;
            previous = sample.Bucket;
        }
        return true;
    }
}

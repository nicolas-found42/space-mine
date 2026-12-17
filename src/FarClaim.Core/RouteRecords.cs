using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Research note 01: one delivery proves a route; repeat deliveries, loss rate
// and margin tell the player which route deserves investment. Each Freehold
// route (origin, destination) keeps a running record of completed deliveries,
// tons, margin and shipments lost with their hull.
public sealed class RouteRecord
{
    public SectorId Source { get; set; }
    public SectorId Destination { get; set; }
    public int Deliveries { get; set; }
    public int Tons { get; set; }
    public long Margin { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Losses { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LostTons { get; set; }

    [JsonIgnore]
    public int Runs => Deliveries + Losses;

    // Lost shipments per hundred runs, rounded down.
    [JsonIgnore]
    public int LossPercent => Runs == 0 ? 0 : (int)(100L * Losses / Runs);
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RouteRecord>? RouteRecords { get; set; }
}

public sealed partial class Campaign
{
    private const int RouteRecordCap = 1_000_000_000;

    private RouteRecord? RouteRecordFor(SectorId source, SectorId destination, bool create)
    {
        if (source == destination || !Valid(source) || !Valid(destination)) return null;
        foreach (var record in State.RouteRecords ?? [])
            if (record.Source == source && record.Destination == destination) return record;
        if (!create) return null;
        var added = new RouteRecord { Source = source, Destination = destination };
        (State.RouteRecords ??= []).Add(added);
        return added;
    }

    private void RecordRouteDelivery(Ship ship, SectorId source, SectorId destination, int tons, long margin)
    {
        if (ship.Banner != Banner.Freehold || tons <= 0 || RouteRecordFor(source, destination, true) is not { } record) return;
        record.Deliveries = Math.Min(RouteRecordCap, record.Deliveries + 1);
        record.Tons = Math.Min(RouteRecordCap, record.Tons + tons);
        record.Margin = Math.Clamp(record.Margin + margin, -RouteRecordCap * 1000L, RouteRecordCap * 1000L);
        RecordRouteObservation(source, destination, "safe", (int)Math.Clamp(margin, 0, 100000));
    }

    // A Freehold hull destroyed while carrying a booked shipment or contract.
    private void RecordRouteLoss(Ship ship)
    {
        if (ship.Banner != Banner.Freehold) return;
        var (source, destination, tons) = ship.Shipment is { } shipment ? (shipment.Origin, shipment.Destination, shipment.Units)
            : ship.Freight is { } freight ? (freight.Terms.Supplier, freight.Terms.Destination, freight.Terms.Units)
            : (default(SectorId), default(SectorId), 0);
        if (tons <= 0 || RouteRecordFor(source, destination, true) is not { } record) return;
        record.Losses = Math.Min(RouteRecordCap, record.Losses + 1);
        record.LostTons = Math.Min(RouteRecordCap, record.LostTons + tons);
        RecordRouteObservation(source, destination, "loss", tons * 20);
    }

    public RouteRecord? RouteRecordOf(SectorId source, SectorId destination) => RouteRecordFor(source, destination, false);

    // Routes that start or end at a sector, most runs first, then by sector ids.
    public IReadOnlyList<RouteRecord> RouteRecordsAt(SectorId sector) =>
        (State.RouteRecords ?? []).Where(record => record.Source == sector || record.Destination == sector)
            .OrderByDescending(record => record.Runs).ThenBy(record => record.Source.Value)
            .ThenBy(record => record.Destination.Value).ToList();

    private static void ValidateRouteRecords(CampaignState state)
    {
        if (state.RouteRecords is not { } records) return;
        if (records.Count > Catalog.SectorCount * Catalog.SectorCount)
            throw new InvalidDataException("Save has too many route records.");
        var seen = new HashSet<(int, int)>();
        foreach (var record in records)
            if (record is null || !Valid(record.Source) || !Valid(record.Destination) || record.Source == record.Destination ||
                !seen.Add((record.Source.Value, record.Destination.Value)) ||
                record.Deliveries is < 0 or > RouteRecordCap || record.Tons is < 0 or > RouteRecordCap ||
                record.Losses is < 0 or > RouteRecordCap || record.LostTons is < 0 or > RouteRecordCap ||
                record.Margin is < -RouteRecordCap * 1000L or > RouteRecordCap * 1000L)
                throw new InvalidDataException("Save has an invalid route record.");
    }
}

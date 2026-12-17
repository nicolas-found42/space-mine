using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Silica's refined use: a Freehold refinery assembles sensor kits that launch scan probes without a credit charge.
public sealed partial class PortProcessing
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SensorKits { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float SensorWork { get; set; }
}

public sealed partial class Campaign
{
    public int SensorKitsStocked => State.Sectors.Sum(sector =>
        sector.Port is { Owner: Banner.Freehold, Integrity: > 0 } port ? port.Processing.SensorKits : 0);

    public bool CanLaunchScanProbe => SensorKitsStocked > 0 || Credits >= ScanProbePrice;

    private bool IndustrialHubActive(SectorId at, Port port, bool relayOnline, bool underFire) =>
        relayOnline && !underFire && port.Specialization == HubSpecialization.Industrial && !IsCorridorContested(at);

    private void OperateSensorLine(SectorId at, Port port, PortProcessing state, int level, bool relayOnline, bool underFire, int dt)
    {
        if (port.Owner != Banner.Freehold || !port.Has(Facility.Refinery) || port.Integrity <= 0 || underFire ||
            state.SensorKits >= Catalog.SensorKitCap ||
            DepotSpendable(port, Material.Silica, PortSupplyPriority.Industry) < Catalog.SensorKitSilica ||
            DepotSpendable(port, Material.Cells, PortSupplyPriority.Industry) < Catalog.SensorKitCells)
        {
            state.SensorWork = Math.Min(state.SensorWork, 0.5f);
            return;
        }

        var rate = level * UpkeepOutputFactor(port, state, Facility.Refinery) / Catalog.SensorKitSeconds;
        if (IndustrialHubActive(at, port, relayOnline, underFire)) rate /= Catalog.IndustrialHubBatchTime;
        state.SensorWork = Math.Min(2f, state.SensorWork + rate * dt);
        if (state.SensorWork < 1f) return;
        state.SensorWork -= 1f;
        port.Stock = port.Stock.Add(Material.Silica, -Catalog.SensorKitSilica).Add(Material.Cells, -Catalog.SensorKitCells);
        RecordStockFlow(port, Material.Silica, StockPool.Depot, -Catalog.SensorKitSilica);
        RecordStockFlow(port, Material.Cells, StockPool.Depot, -Catalog.SensorKitCells);
        RecordEconomy(EconomyEntryKind.FeedstockConsumed, at, port.Owner, EconomyAccount.Depot, EconomyAccount.Industry,
            material: Material.Silica, units: Catalog.SensorKitSilica);
        RecordEconomy(EconomyEntryKind.FeedstockConsumed, at, port.Owner, EconomyAccount.Depot, EconomyAccount.Industry,
            material: Material.Cells, units: Catalog.SensorKitCells);
        state.SensorKits++;
        port.IndustrialCycles++;
        state.LastRefinedAt = State.Tick;
    }

    // The earliest Freehold port holding a kit supplies the probe.
    private Sector? SensorKitSource() => State.Sectors.FirstOrDefault(sector =>
        sector.Port is { Owner: Banner.Freehold, Integrity: > 0, Processing.SensorKits: > 0 });

    private static bool ValidSensorKits(CampaignState state) => state.Sectors.All(sector =>
        sector.Port?.Processing is not { } processing ||
        processing.SensorKits is >= 0 and <= Catalog.SensorKitCap &&
        float.IsFinite(processing.SensorWork) && processing.SensorWork is >= 0f and <= 2f);
}

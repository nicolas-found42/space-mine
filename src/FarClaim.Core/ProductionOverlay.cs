namespace FarClaim.Core;

// Commodity-filtered production overlay for the Atlas. Each row summarises one
// station's holdings, trailing 60-second receipts/consumption, throughput and
// its position against the pricing target stock. Global downstream dependencies
// name the industries that consume the selected commodity and the outputs it
// feeds, so a shortage can be traced to the sectors and jobs it affects.
public sealed record ProductionOverlayRow(SectorId Sector, Banner? Owner, bool HasExchange, bool HasRefinery,
    bool HasShipyard, bool HasRelay, int OnHand, int Target, int Deficit, int Surplus, int DeliveredPerMinute,
    int ConsumedPerMinute, int ThroughputPerMinute, int NetPerMinute, string Status, string Dependency);

public sealed record ProductionOverlay(Material Commodity, int WindowSeconds, IReadOnlyList<ProductionOverlayRow> Sectors,
    int TotalOnHand, int TotalSurplus, int TotalDeficit, int TotalThroughputPerMinute, IReadOnlyList<string> Downstream)
{
    public int TotalNetPerMinute => Sectors.Sum(row => row.NetPerMinute);

    public static IReadOnlyList<string> DependenciesFor(Material material) => material switch
    {
        Material.Ore => ["Refinery → Alloy", "Smelters and yard upkeep", "Facility construction"],
        Material.Ice => ["Refinery → Cells", "Fractionators", "Civilian demand"],
        Material.Silica => ["Refinery maintainers", "Yard overhaul upkeep", "Civilian demand"],
        Material.Alloy => ["Hull construction and refit", "Facility builds and hub licences", "Repair and yard upkeep"],
        Material.Cells => ["Relay charge and batteries", "Hull construction and fuel reserve", "Civilian demand"],
        Material.Relics => ["Exchange assay premium", "Experimental blueprint lab → one blueprint run (actual consumer)", "Civilian demand · RelicKind powers are collectibles, not production consumers"],
        _ => []
    };

    public static string SectorDependency(Port port, Material material)
    {
        var parts = new List<string>();
        if (port.Has(Facility.Refinery))
            parts.Add(material switch
            {
                Material.Ore => "REFINES ORE → ALLOY",
                Material.Ice => "REFINES FUEL ICE → CELLS",
                Material.Alloy or Material.Cells => "REFINERY OUTPUT",
                _ => "REFINERY STOCK"
            });
        if (port.Has(Facility.Shipyard)) parts.Add("SHIPYARD USES ALLOY+CELLS");
        if (port.Has(Facility.Relay)) parts.Add(material == Material.Cells ? "RELAY BURNS CELLS" : "RELAY DEPOT");
        if (port.Has(Facility.Battery) && material == Material.Cells) parts.Add("BATTERY CELL RESERVE");
        if (port.Has(Facility.Exchange)) parts.Add("EXCHANGE DEMAND");
        return parts.Count == 0 ? $"NO {material} RECIPE" : string.Join(" · ", parts);
    }
}

public sealed partial class Campaign
{
    public const int ProductionWindowSeconds = 60;

    public ProductionOverlay BuildProductionOverlay(Material commodity)
    {
        if (!Enum.IsDefined(commodity)) commodity = Material.Ore;
        var rows = new List<ProductionOverlayRow>();
        var totalOnHand = 0;
        var totalSurplus = 0;
        var totalDeficit = 0;
        var totalThroughput = 0;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { } port) continue;
            var delivered = 0;
            var consumed = 0;
            foreach (var sample in port.Processing.StockHistory)
            {
                delivered += sample.DepotDelivered[commodity] + sample.ExchangeDelivered[commodity];
                consumed += sample.DepotConsumed[commodity] + sample.ExchangeConsumed[commodity];
            }
            var onHand = port.Stock[commodity] + port.MarketStock[commodity];
            var target = Math.Max(1, (int)Math.Round(TargetStock(port, commodity)));
            var deficit = Math.Max(0, target - onHand);
            var surplus = Math.Max(0, onHand - target);
            var net = delivered - consumed;
            var throughput = delivered + consumed;
            var status = deficit > 0 && net < 0 ? "DEFICIT · IMPORTING" :
                surplus > 0 && net > 0 ? "SURPLUS · EXPORTING" :
                deficit > 0 ? "DEFICIT" : surplus > 0 ? "SURPLUS" : "BALANCED";
            if (!Accessible(Banner.Freehold, sector.Id)) status = "ACCESS CLOSED";
            rows.Add(new ProductionOverlayRow(sector.Id, port.Owner, port.Has(Facility.Exchange), port.Has(Facility.Refinery),
                port.Has(Facility.Shipyard), port.Has(Facility.Relay), onHand, target, deficit, surplus, delivered,
                consumed, throughput, net, status, ProductionOverlay.SectorDependency(port, commodity)));
            totalOnHand += onHand;
            totalSurplus += surplus;
            totalDeficit += deficit;
            totalThroughput += throughput;
        }
        return new ProductionOverlay(commodity, ProductionWindowSeconds, rows, totalOnHand, totalSurplus, totalDeficit,
            totalThroughput, ProductionOverlay.DependenciesFor(commodity));
    }
}

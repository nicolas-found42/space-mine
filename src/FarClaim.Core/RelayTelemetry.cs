namespace FarClaim.Core;

public enum RelayObservation { None, LastKnown, Local, Relay, Scout }
public readonly record struct RelayReading(RelayObservation Source, long? ObservedAt, bool Contested,
    int Confidence = 100, int RangeHops = 0, SectorId? Origin = null)
{
    public bool Live => Source is RelayObservation.Local or RelayObservation.Relay;
    public bool Observed => Source != RelayObservation.None;
}

public readonly record struct RelayMarketBulletin(RelayReading Reading, Quote Quote, int Stock, int Inbound, bool Exchange, bool Open);

/// <summary>Read-only Atlas telemetry. A new console or restored campaign starts with an empty receiver cache.</summary>
public sealed class RelayTelemetry
{
    private readonly RelayReading[] sectors = new RelayReading[Catalog.SectorCount];
    private readonly RelayMarketBulletin[,] markets = new RelayMarketBulletin[Catalog.SectorCount, Catalog.Materials.Length];
    private Campaign? campaign;
    private long seenTick = -1;

    public void Refresh(Campaign current)
    {
        if (!ReferenceEquals(campaign, current) || current.State.Tick < seenTick)
        {
            Array.Clear(sectors);
            Array.Clear(markets);
            campaign = current;
            seenTick = -1;
        }

        Span<RelayObservation> coverage = stackalloc RelayObservation[Catalog.SectorCount];
        Span<int> confidence = stackalloc int[Catalog.SectorCount];
        Span<int> rangeHops = stackalloc int[Catalog.SectorCount];
        Span<int> origin = stackalloc int[Catalog.SectorCount];
        Span<bool> reached = stackalloc bool[Catalog.SectorCount];
        Span<SectorId> queue = stackalloc SectorId[Catalog.SectorCount];
        coverage.Clear();
        confidence.Clear();
        rangeHops.Clear();
        reached.Clear();
        origin.Fill(-1);
        var head = 0;
        var tail = 0;
        var home = Catalog.Home;
        if (CanRepeat(current, home))
        {
            queue[tail++] = home;
            reached[home.Value] = true;
        }
        while (head < tail)
        {
            var relay = queue[head++];
            if (coverage[relay.Value] == RelayObservation.None)
            {
                coverage[relay.Value] = RelayObservation.Relay;
                confidence[relay.Value] = 100;
                rangeHops[relay.Value] = relay == home ? 0 : 1;
                origin[relay.Value] = relay.Value;
            }
            var sensorHub = current.IsActiveSensorHub(relay);
            var focused = sensorHub && current.State.SensorFocusSector == relay;
            foreach (var neighbor in current.Network.Neighbors(relay))
            {
                if (!current.Charted(neighbor)) continue;
                if (coverage[neighbor.Value] == RelayObservation.None)
                {
                    coverage[neighbor.Value] = RelayObservation.Relay;
                    confidence[neighbor.Value] = 100;
                    rangeHops[neighbor.Value] = 1;
                    origin[neighbor.Value] = relay.Value;
                }
                if (sensorHub)
                {
                    // A connected uncontested Sensor hub observes one further charted hop. The extra
                    // hop is an observation only: it never makes two relays contiguous for a claim.
                    foreach (var far in current.Network.Neighbors(neighbor))
                    {
                        if (!current.Charted(far) || far == relay) continue;
                        if (coverage[far.Value] != RelayObservation.None) continue;
                        coverage[far.Value] = RelayObservation.Relay;
                        confidence[far.Value] = focused ? 100 : 70;
                        rangeHops[far.Value] = 2;
                        origin[far.Value] = relay.Value;
                    }
                }
                if (reached[neighbor.Value] || !CanRepeat(current, neighbor)) continue;
                reached[neighbor.Value] = true;
                queue[tail++] = neighbor;
            }
        }

        var tick = current.State.Tick;
        foreach (var report in current.State.ScoutReports ?? [])
        {
            if (report is null || tick - report.Tick > Campaign.ScoutLifetimeTicks) continue;
            if (coverage[report.Sector.Value] == RelayObservation.None)
            {
                coverage[report.Sector.Value] = RelayObservation.Scout;
                confidence[report.Sector.Value] = report.Confidence;
                rangeHops[report.Sector.Value] = 1;
                origin[report.Sector.Value] = report.Sector.Value;
            }
        }

        coverage[current.Flagship.Sector.Value] = RelayObservation.Local;
        confidence[current.Flagship.Sector.Value] = 100;
        rangeHops[current.Flagship.Sector.Value] = 0;
        origin[current.Flagship.Sector.Value] = current.Flagship.Sector.Value;
        foreach (var sector in current.State.Sectors)
        {
            var index = sector.Id.Value;
            var old = sectors[index];
            if (coverage[index] == RelayObservation.None)
            {
                if (old.ObservedAt is not null) sectors[index] = old with { Source = RelayObservation.LastKnown };
                continue;
            }

            var reading = new RelayReading(coverage[index], tick, sector.HostileSeconds > 0 && coverage[index] != RelayObservation.Scout,
                confidence[index], rangeHops[index], origin[index] >= 0 ? new SectorId(origin[index]) : null);
            sectors[index] = reading;
            if (seenTick == tick && old == reading) continue;
            foreach (var material in Catalog.Materials)
                markets[index, (int)material] = Sample(current, sector, material, reading);
        }
        seenTick = tick;
    }

    public RelayReading Read(SectorId sector) => Campaign.Valid(sector) ? sectors[sector.Value] : default;
    public bool IsLive(SectorId sector) => Read(sector).Live;

    public RelayMarketBulletin Market(SectorId sector, Material material)
    {
        if (!Campaign.Valid(sector) || !Enum.IsDefined(material)) return default;
        var reading = Read(sector);
        if (reading.Live && campaign is { } current)
            return markets[sector.Value, (int)material] = Sample(current, current.At(sector), material, reading);
        return markets[sector.Value, (int)material] with { Reading = reading };
    }

    private static bool CanRepeat(Campaign campaign, SectorId sector) => campaign.Charted(sector) &&
        campaign.At(sector).Port is { Owner: Banner.Freehold } && campaign.HasUncontestedSupply(sector);

    private static RelayMarketBulletin Sample(Campaign campaign, Sector sector, Material material, RelayReading reading)
    {
        if (sector.Port is not { } port || !port.Has(Facility.Exchange)) return new(reading, default, 0, 0, false, false);
        var open = campaign.Accessible(Banner.Freehold, sector.Id);
        if (!open) return new(reading, default, 0, 0, true, false);
        var stock = campaign.Inventory(sector.Id, material);
        return new(reading, campaign.Market(sector.Id, material), stock.OnHand, stock.PublicInbound, true, true);
    }
}

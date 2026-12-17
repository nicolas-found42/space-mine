namespace FarClaim.Core;

public enum RelayObservation { None, LastKnown, Local, Relay }
public readonly record struct RelayReading(RelayObservation Source, long? ObservedAt, bool Contested)
{
    public bool Live => Source is RelayObservation.Local or RelayObservation.Relay;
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
        Span<bool> reached = stackalloc bool[Catalog.SectorCount];
        Span<SectorId> queue = stackalloc SectorId[Catalog.SectorCount];
        coverage.Clear();
        reached.Clear();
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
            coverage[relay.Value] = RelayObservation.Relay;
            foreach (var neighbor in current.Network.Neighbors(relay))
            {
                if (!current.Charted(neighbor)) continue;
                coverage[neighbor.Value] = RelayObservation.Relay;
                if (reached[neighbor.Value] || !CanRepeat(current, neighbor)) continue;
                reached[neighbor.Value] = true;
                queue[tail++] = neighbor;
            }
        }

        coverage[current.Flagship.Sector.Value] = RelayObservation.Local;
        var tick = current.State.Tick;
        foreach (var sector in current.State.Sectors)
        {
            var index = sector.Id.Value;
            var old = sectors[index];
            if (coverage[index] == RelayObservation.None)
            {
                if (old.ObservedAt is not null) sectors[index] = old with { Source = RelayObservation.LastKnown };
                continue;
            }

            var reading = new RelayReading(coverage[index], tick, sector.HostileSeconds > 0);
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

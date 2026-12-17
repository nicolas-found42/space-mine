using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Extended sensor-hub coverage, scout reports and focused hub quality. Nothing here changes
// radio or territorial adjacency; it only describes what the Atlas can observe and with what confidence.
public sealed class ScoutReport
{
    public SectorId Sector { get; set; }
    public long Tick { get; set; }
    public int Confidence { get; set; }
    public string Method { get; set; } = "scout";
}

public readonly record struct ProbeSweepQuote(
    SectorId Target,
    SectorId? KitSource,
    int Price,
    int Kits,
    string ManufacturingCost,
    int DeliverySeconds,
    SectorId? AlternateSource,
    string? Blocker);

public readonly record struct ScoutQuote(int FuelCost, int HeatExposure, long DurationSeconds, string? Blocker);
public readonly record struct SensorCoverageRow(SectorId Sector, RelayObservation Source, long? ObservedAt, bool Contested,
    int Confidence, int RangeHops, SectorId? Origin, string Detail);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ScoutReport>? ScoutReports { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SectorId? SensorFocusSector { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long LastSensorHubEvidenceTick { get; set; }
}

public sealed partial class Campaign
{
    public const long ScoutLifetimeTicks = 120L * TicksPerSecond;
    public const int ScoutFuelCost = 1;
    public const int ScoutHeatExposure = 10;
    public const int MaximumScoutReports = 12;

    public bool IsActiveSensorHub(SectorId sector) =>
        Valid(sector) && At(sector) is var place &&
        place.Port is { Owner: Banner.Freehold, Specialization: HubSpecialization.Sensor } port &&
        port.Has(Facility.Relay) && port.SupplySeconds > 0 && port.Integrity > 0 &&
        place.HostileSeconds == 0 && !IsCorridorContested(sector);

    public bool TryGetScoutReport(SectorId sector, out ScoutReport report)
    {
        report = null!;
        if (State.ScoutReports is not { Count: > 0 } reports) return false;
        ScoutReport? latest = null;
        foreach (var item in reports)
            if (item is { } candidate && candidate.Sector == sector &&
                State.Tick - candidate.Tick <= ScoutLifetimeTicks &&
                (latest is null || candidate.Tick >= latest.Tick))
                latest = candidate;
        if (latest is null) return false;
        report = latest;
        return true;
    }

    public ScoutQuote QuoteScoutDispatch(SectorId target)
    {
        if (!Valid(target) || !Charted(target))
            return new(ScoutFuelCost, ScoutHeatExposure, ScoutLifetimeTicks / TicksPerSecond, "Select a charted sector to scout.");
        if (target == Flagship.Sector)
            return new(ScoutFuelCost, ScoutHeatExposure, ScoutLifetimeTicks / TicksPerSecond,
                "The flagship already provides local observation here.");
        if (Flagship.Fuel < ScoutFuelCost)
            return new(ScoutFuelCost, ScoutHeatExposure, ScoutLifetimeTicks / TicksPerSecond,
                $"A scout sortie needs {ScoutFuelCost} fuel.");
        return new(ScoutFuelCost, ScoutHeatExposure, ScoutLifetimeTicks / TicksPerSecond, null);
    }

    private ActionResult RunScoutDispatch(DispatchScout cmd)
    {
        var quote = QuoteScoutDispatch(cmd.Sector);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        Flagship.Fuel -= quote.FuelCost;
        Flagship.Heat = Math.Min(100f, Flagship.Heat + quote.HeatExposure);
        var reports = State.ScoutReports ??= [];
        reports.RemoveAll(item => item is null || item.Sector == cmd.Sector || State.Tick - item.Tick > ScoutLifetimeTicks);
        if (reports.Count >= MaximumScoutReports) reports.RemoveAt(0);
        var report = new ScoutReport
        {
            Sector = cmd.Sector, Tick = State.Tick, Confidence = 78, Method = "scout"
        };
        reports.Add(report);
        EmitFact(SettlementFactKind.SurveyObserved, $"scout:{cmd.Sector.Value}",
            $"scout:{cmd.Sector.Value}:{State.Tick}", actor: Flagship.Id.Value.ToString(),
            receiver: cmd.Sector.Value.ToString(), quantity: 1, origin: Flagship.Sector, destination: cmd.Sector,
            detail: $"method=scout;confidence={report.Confidence};fuel={quote.FuelCost};heat={quote.HeatExposure}");
        return ActionResult.Accept($"Scout sortie refreshed {Catalog.Sector(cmd.Sector).Name} " +
            $"({report.Confidence}% confidence, {quote.DurationSeconds}s window); fuel -{quote.FuelCost}, heat +{quote.HeatExposure}.");
    }

    private ActionResult SetSensorHubFocus(SetSensorFocus cmd)
    {
        if (cmd.Sector is not { } sector)
        {
            State.SensorFocusSector = null;
            return ActionResult.Accept("Sensor hub focus cleared; connected hubs cover one extra charted hop.");
        }
        if (!IsActiveSensorHub(sector))
            return ActionResult.Reject("Select a connected, uncontested Freehold Sensor hub.");
        State.SensorFocusSector = sector;
        return ActionResult.Accept($"{Catalog.Sector(sector).Name} Sensor hub focused: higher-quality reports for its range.");
    }

    public ProbeSweepQuote QuoteProbeSweep(SectorId target, SectorId? requestedSource = null)
    {
        const string manufacture = "2 Silica + 1 Cells per sensor kit";
        if (!Valid(target) || !Charted(target))
            return new(target, null, 0, 0, manufacture, 0, null, "Select a charted sector to probe.");
        if (requestedSource is { } explicitSource)
        {
            if (!KitSourceEligible(explicitSource, target, out var explicitBlocker))
                return new(target, explicitSource, 0, 0, manufacture, 0, AlternateKitSource(target, explicitSource),
                    explicitBlocker);
            var alt = AlternateKitSource(target, explicitSource);
            var seconds = KitDeliverySeconds(explicitSource, target);
            return new(target, explicitSource, 0, 1, manufacture, seconds, alt, null);
        }
        var source = FirstKitSource(target);
        if (source is { } kitPort)
        {
            var alt = AlternateKitSource(target, kitPort);
            return new(target, kitPort, 0, 1, manufacture, KitDeliverySeconds(kitPort, target), alt, null);
        }
        if (Credits >= ScanProbePrice)
            return new(target, null, ScanProbePrice, 0, manufacture, 0, null, null);
        return new(target, null, ScanProbePrice, 0, manufacture, 0, null,
            $"Probe launch requires {ScanProbePrice} cr or a reachable refined sensor kit.");
    }

    private bool KitSourceEligible(SectorId source, SectorId target, out string? blocker)
    {
        blocker = null;
        if (!Valid(source) || At(source).Port is not { Owner: Banner.Freehold } port)
        {
            blocker = "The selected sensor kit source is not an owned Freehold port.";
            return false;
        }
        if (port.Integrity <= 0 || port.Processing.SensorKits <= 0)
        {
            blocker = $"{Catalog.Sector(source).Name} holds no usable sensor kit.";
            return false;
        }
        if (source != target && (!FindLane(source, target, Banner.Freehold, false, out _, out _) || !HasUncontestedSupply(source)))
        {
            blocker = $"{Catalog.Sector(source).Name} cannot deliver a kit to {Catalog.Sector(target).Name}; pick an alternate source or pay {ScanProbePrice} cr.";
            return false;
        }
        return true;
    }

    private SectorId? FirstKitSource(SectorId target)
    {
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold, Processing.SensorKits: > 0 }) continue;
            if (KitSourceEligible(sector.Id, target, out _)) return sector.Id;
        }
        return null;
    }

    private SectorId? AlternateKitSource(SectorId target, SectorId exclude)
    {
        foreach (var sector in State.Sectors)
        {
            if (sector.Id == exclude || sector.Port is not { Owner: Banner.Freehold, Processing.SensorKits: > 0 }) continue;
            if (KitSourceEligible(sector.Id, target, out _)) return sector.Id;
        }
        return null;
    }

    private int KitDeliverySeconds(SectorId source, SectorId target)
    {
        if (source == target) return 0;
        return FindLane(source, target, Banner.Freehold, false, out _, out var hops) ? hops * RouteHopSeconds : 0;
    }

    public SensorCoverageRow DescribeReading(RelayTelemetry telemetry, SectorId sector)
    {
        var reading = telemetry.Read(sector);
        var age = reading.ObservedAt is { } observed ? Math.Max(0, (State.Tick - observed) / TicksPerSecond) : (long?)null;
        var detail = reading.Source switch
        {
            RelayObservation.Local => "local live observation",
            RelayObservation.Relay => reading.RangeHops > 1
                ? $"sensor hub {Catalog.Sector(reading.Origin ?? sector).Name}: {reading.RangeHops}-hop live coverage, {reading.Confidence}% confidence"
                : $"relay chain live coverage, {reading.Confidence}% confidence",
            RelayObservation.Scout => $"scout report, age {age}s, {reading.Confidence}% confidence (one-time observation)",
            RelayObservation.LastKnown => $"last known, age {age}s (no current relay coverage)",
            _ => "never observed (no relay coverage or scout report)"
        };
        return new(sector, reading.Source, reading.ObservedAt, reading.Contested, reading.Confidence,
            reading.RangeHops, reading.Origin, detail);
    }

    internal void StepSensorHubEvidence()
    {
        if (State.Tick < State.LastSensorHubEvidenceTick + 5 * TicksPerSecond) return;
        foreach (var sector in State.Sectors)
        {
            if (!IsActiveSensorHub(sector.Id)) continue;
            var extra = false;
            foreach (var neighbor in Network.Neighbors(sector.Id))
            {
                if (!Charted(neighbor)) continue;
                foreach (var far in Network.Neighbors(neighbor))
                    if (far != sector.Id && Charted(far) && far != Catalog.Home && !Linked(Catalog.Home, far))
                    {
                        extra = true;
                        break;
                    }
                if (extra) break;
            }
            if (!extra) continue;
            var port = At(sector.Id).Port!;
            port.HubEvidence = Math.Min(100000, port.HubEvidence + 1);
            ConsumeSettlementFactForBranch(Branch.Industry, 1, $"Sensor hub observation {Catalog.Sector(sector.Id).Name}");
        }
        State.LastSensorHubEvidenceTick = State.Tick;
    }

    internal static bool ValidSensorNetwork(CampaignState state)
    {
        if (state.SensorFocusSector is { } focus && (focus.Value < 0 || focus.Value >= state.Sectors.Count)) return false;
        if (state.LastSensorHubEvidenceTick < 0 || state.LastSensorHubEvidenceTick > state.Tick) return false;
        if (state.ScoutReports is { } reports)
        {
            if (reports.Count > MaximumScoutReports) return false;
            foreach (var report in reports)
                if (report is null || report.Sector.Value < 0 || report.Sector.Value >= state.Sectors.Count ||
                    report.Tick < 0 || report.Tick > state.Tick || report.Confidence is < 0 or > 100 ||
                    string.IsNullOrWhiteSpace(report.Method) || report.Method.Length > 24)
                    return false;
        }
        return true;
    }
}

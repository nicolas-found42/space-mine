namespace FarClaim.Core;

public enum AnomalyKind { DerelictHulk, VolatileVein, PrecursorVault, SignalCache }
public enum AnomalyChoice { SalvageMaterials, ExtractData, StabilizeRelic }
public enum RelicKind { FluxCondenser, PreCollapseBeacon, AegisMatrix, DeepCoreLens }
public enum IntelTier { None, Low, Medium, High, Full }

public sealed class SectorAnomaly
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public AnomalyKind Kind { get; set; }
    public int StagesTotal { get; set; } = 1;
    public int StagesDone { get; set; }
    public bool Resolved { get; set; }
}

public sealed class BlueprintRecord
{
    public Hull Hull { get; set; }
    public bool IsOriginal { get; set; }
    public int RunsRemaining { get; set; } = -1;
    public int MaterialEfficiency { get; set; }
    public int TimeEfficiency { get; set; }
}

public sealed class ExplorationState
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SectorId? VaneSource { get; set; }
    public int NextAnomalyId { get; set; }
    public List<SectorAnomaly> Anomalies { get; set; } = [];
    public List<BlueprintRecord> Blueprints { get; set; } = [];
    public List<RelicKind> Relics { get; set; } = [];
    public long RelicTriumphCooldownUntil { get; set; }
    public int[] BannerIntel { get; set; } = new int[4];
}

public sealed partial class Campaign
{
    public const int ProbeCostCredits = 45;
    public const int BlueprintResearchCredits = 150;
    public const int BlueprintResearchData = 50;
    public const long RelicTriumphCooldownTicks = 120L * TicksPerSecond;

    public ExplorationState Exploration => State.Exploration ??= new();

    public bool HasRelic(RelicKind kind) => State.Exploration?.Relics.Contains(kind) == true;

    public int GetBannerIntel(Banner banner) =>
        State.Exploration is { BannerIntel: { Length: >= 4 } arr } && (uint)banner < 4u ? arr[(int)banner] : 0;

    public IntelTier GetIntelTier(Banner banner) => GetBannerIntel(banner) switch
    {
        >= 80 => IntelTier.Full,
        >= 60 => IntelTier.High,
        >= 40 => IntelTier.Medium,
        >= 20 => IntelTier.Low,
        _ => IntelTier.None
    };

    public (float MaterialScale, float WorkScale) BlueprintEfficiencyFor(Hull hull)
    {
        if (State.Exploration is null) return (1f, 1f);
        foreach (var bp in State.Exploration.Blueprints)
        {
            if (bp.Hull != hull) continue;
            var matScale = 1f - Math.Clamp(bp.MaterialEfficiency, 0, 10) * 0.02f;
            var workScale = 1f - Math.Clamp(bp.TimeEfficiency, 0, 20) * 0.02f;
            return (matScale, workScale);
        }
        return (1f, 1f);
    }

    private ActionResult LaunchProbeSweep(LaunchScanProbe cmd)
    {
        if (!Valid(cmd.Sector))
            return ActionResult.Reject("Select a valid sector to probe.");
        if (Credits < ProbeCostCredits)
            return ActionResult.Reject($"Probe launch requires {ProbeCostCredits} cr.");

        Of(Banner.Freehold).Credits -= ProbeCostCredits;
        var exp = Exploration;

        // Boost intel on whichever foreign banner controls or holds a port in this sector.
        var sec = At(cmd.Sector);
        var foreign = sec.Port?.Owner ?? sec.Controller;
        if (foreign is { } b && b != Banner.Freehold && (uint)b < 4u)
            exp.BannerIntel[(int)b] = Math.Min(100, exp.BannerIntel[(int)b] + 25);

        // Reveal a deterministic anomaly if none exists yet for this sector.
        var existing = exp.Anomalies.Find(a => a.Sector == cmd.Sector && !a.Resolved);
        if (existing is not null)
            return ActionResult.Accept($"Probe updated telemetry in {Catalog.Sector(cmd.Sector).Name} (existing {existing.Kind} signal tracked).");

        var kind = (AnomalyKind)((cmd.Sector.Value + State.Seed) & 3);
        var stages = kind == AnomalyKind.PrecursorVault ? 3 : 1;
        var anomaly = new SectorAnomaly
        {
            Id = ++exp.NextAnomalyId,
            Sector = cmd.Sector,
            Kind = kind,
            StagesTotal = stages
        };
        exp.Anomalies.Add(anomaly);
        return ActionResult.Accept($"Scan probe triangulated {kind} ({stages}-stage site) in {Catalog.Sector(cmd.Sector).Name}.");
    }

    private ActionResult WorkAnomaly(ResolveAnomaly cmd)
    {
        var exp = Exploration;
        var anomaly = exp.Anomalies.Find(a => a.Id == cmd.AnomalyId);
        if (anomaly is null || anomaly.Resolved)
            return ActionResult.Reject("Select an active unresolved anomaly.");

        var hasShip = State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold && s.Sector == anomaly.Sector);
        if (!hasShip)
            return ActionResult.Reject($"Move a Freehold ship into {Catalog.Sector(anomaly.Sector).Name} to work this site.");

        anomaly.StagesDone++;
        if (anomaly.StagesDone < anomaly.StagesTotal)
            return ActionResult.Accept($"Excavation stage {anomaly.StagesDone}/{anomaly.StagesTotal} complete at {Catalog.Sector(anomaly.Sector).Name}.");

        anomaly.Resolved = true;
        switch (cmd.Choice)
        {
            case AnomalyChoice.SalvageMaterials:
                exp.VaneSource ??= anomaly.Sector;
                var hull = (Hull)((anomaly.Id % 4) + 1);
                GrantBlueprint(hull, isOriginal: false, runs: 3);
                if (At(anomaly.Sector).Port is { Owner: Banner.Freehold } p)
                    p.Stock = p.Stock + new Load(Alloy: 8, Relics: 2);
                else
                    Of(Banner.Freehold).Credits += 240;
                return ActionResult.Accept($"Salvaged {anomaly.Kind}: recovered {Catalog.Ship(hull).Name} BPC (3 runs) + salvaged vanes.");

            case AnomalyChoice.ExtractData:
                AwardOperationalData(120);
                return ActionResult.Accept($"Extracted 120 Operational Data from {anomaly.Kind}.");

            case AnomalyChoice.StabilizeRelic:
                var relic = (RelicKind)(anomaly.Id % 4);
                if (!exp.Relics.Contains(relic))
                    exp.Relics.Add(relic);
                return ActionResult.Accept($"Stabilized collectible Relic: {relic}!");

            default:
                return ActionResult.Reject("Unknown anomaly resolution choice.");
        }
    }

    public void GrantBlueprint(Hull hull, bool isOriginal, int runs = -1)
    {
        var exp = Exploration;
        var existing = exp.Blueprints.Find(b => b.Hull == hull);
        if (existing is not null)
        {
            if (isOriginal) { existing.IsOriginal = true; existing.RunsRemaining = -1; }
            else if (!existing.IsOriginal && runs > 0) existing.RunsRemaining += runs;
            return;
        }
        exp.Blueprints.Add(new BlueprintRecord
        {
            Hull = hull,
            IsOriginal = isOriginal,
            RunsRemaining = isOriginal ? -1 : Math.Max(1, runs)
        });
    }

    private ActionResult AdvanceBlueprintResearch(ResearchBlueprint cmd)
    {
        var exp = Exploration;
        var bp = exp.Blueprints.Find(b => b.Hull == cmd.Hull);
        if (bp is null)
        {
            bp = new BlueprintRecord { Hull = cmd.Hull, IsOriginal = true, RunsRemaining = -1 };
            exp.Blueprints.Add(bp);
        }
        if (!bp.IsOriginal)
            return ActionResult.Reject("Only Blueprint Originals (BPO) can be researched for ME/TE.");
        if (cmd.MaterialEfficiency && bp.MaterialEfficiency >= 10)
            return ActionResult.Reject("Blueprint Material Efficiency is already at max (10).");
        if (!cmd.MaterialEfficiency && bp.TimeEfficiency >= 20)
            return ActionResult.Reject("Blueprint Time Efficiency is already at max (20).");
        if (Credits < BlueprintResearchCredits)
            return ActionResult.Reject($"Blueprint research needs {BlueprintResearchCredits} cr.");
        if (Governance.OperationalData < BlueprintResearchData)
            return ActionResult.Reject($"Blueprint research needs {BlueprintResearchData} Operational Data.");

        Of(Banner.Freehold).Credits -= BlueprintResearchCredits;
        Governance.OperationalData -= BlueprintResearchData;
        if (cmd.MaterialEfficiency) bp.MaterialEfficiency++;
        else bp.TimeEfficiency = Math.Min(20, bp.TimeEfficiency + 2);
        return ActionResult.Accept($"{Catalog.Ship(cmd.Hull).Name} BPO researched to ME {bp.MaterialEfficiency} / TE {bp.TimeEfficiency}.");
    }

    private ActionResult TriggerRelicTriumph(ActivateRelicTriumph cmd)
    {
        var exp = Exploration;
        if (!exp.Relics.Contains(cmd.Relic))
            return ActionResult.Reject($"Relic {cmd.Relic} has not been recovered yet.");
        if (State.Tick < exp.RelicTriumphCooldownUntil)
            return ActionResult.Reject("Relic Triumph is on shared cooldown.");

        exp.RelicTriumphCooldownUntil = State.Tick + RelicTriumphCooldownTicks;
        switch (cmd.Relic)
        {
            case RelicKind.FluxCondenser:
                foreach (var sector in State.Sectors)
                    if (sector.Port is { Owner: Banner.Freehold } p && p.Has(Facility.Relay))
                        p.SupplySeconds += 15;
                return ActionResult.Accept("Relic Triumph (Flux Condenser): +15s supply charged across all Freehold relays.");

            case RelicKind.PreCollapseBeacon:
                Governance.CharterAuthority = Math.Min(200, Governance.CharterAuthority + 25);
                AwardOperationalData(100);
                return ActionResult.Accept("Relic Triumph (Pre-Collapse Beacon): +25 Charter Authority and +100 Operational Data.");

            case RelicKind.AegisMatrix:
                foreach (var s in State.Ships)
                    if (s.Alive && s.Banner == Banner.Freehold) s.Shield = s.MaximumShield;
                return ActionResult.Accept("Relic Triumph (Aegis Matrix): all Freehold shields restored to 100%.");

            case RelicKind.DeepCoreLens:
                foreach (var sector in State.Sectors)
                    foreach (var rock in sector.Rocks) rock.Scanned = true;
                return ActionResult.Accept("Relic Triumph (Deep-Core Lens): all sector belts surveyed.");

            default:
                return ActionResult.Reject("Unknown relic.");
        }
    }
}

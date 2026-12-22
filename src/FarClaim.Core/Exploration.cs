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
    public const int BlueprintInventionCredits = 450;
    public const int BlueprintInventionData = 150;
    public const int CopyMaterialEfficiency = 5;
    public const int CopyTimeEfficiency = 4;
    public const long RelicTriumphCooldownTicks = 120L * TicksPerSecond;

    public ExplorationState Exploration => State.Exploration ??= new();

    public bool HasRelic(RelicKind kind) => OwnsRelic(kind);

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

    public int ScanProbePrice => ActiveCarriedRelic(RelicKind.DeepCoreLens) ? 30 : ProbeCostCredits;

    private void MaintainRelics()
    {
        if (State.Exploration is null && State.ArtifactPlacements is null) return;
        if (ActiveCarriedRelic(RelicKind.FluxCondenser)) Flagship.Heat = Math.Max(0, Flagship.Heat - 1);
        if (ActiveCarriedRelic(RelicKind.AegisMatrix))
            foreach (var ship in State.Ships)
                if (ship.Banner == Banner.Freehold && ship.Alive && ship.Shield > 0 && ship.Shield < ship.MaximumShield)
                    ship.Shield = Math.Min(ship.MaximumShield, ship.Shield + .5f);
    }

    private ActionResult LaunchProbeSweep(LaunchScanProbe cmd)
    {
        var quote = QuoteProbeSweep(cmd.Sector, cmd.KitSource);
        if (quote.Blocker is { } blocker)
            return ActionResult.Reject(blocker);

        if (quote.KitSource is { } kitSector && quote.Kits > 0)
        {
            var kitPort = At(kitSector).Port!;
            kitPort.Processing.SensorKits -= quote.Kits;
        }
        else
        {
            Of(Banner.Freehold).Credits -= quote.Price;
            PayCivic(EconomyEntryKind.Services, cmd.Sector, Banner.Freehold, EconomyAccount.Faction, quote.Price);
        }
        var exp = Exploration;
        EnsureDiscoverySite(cmd.Sector);
        var supplied = quote.KitSource is { } source
            ? $" Sensor kit from {Spec(source).Name} ({quote.ManufacturingCost}, {quote.DeliverySeconds}s route)."
            : "";

        // Boost intel on whichever foreign banner controls or holds a port in this sector.
        var sec = At(cmd.Sector);
        var foreign = sec.Port?.Owner ?? sec.Controller;
        if (foreign is { } b && b != Banner.Freehold && (uint)b < 4u)
            exp.BannerIntel[(int)b] = Math.Min(100, exp.BannerIntel[(int)b] + (HasRelic(RelicKind.PreCollapseBeacon) ? 35 : 25));

        // Reveal a deterministic anomaly if none exists yet for this sector.
        var existing = exp.Anomalies.Find(a => a.Sector == cmd.Sector && !a.Resolved);
        if (existing is not null)
            return ActionResult.Accept($"Probe updated telemetry in {Spec(cmd.Sector).Name} (existing {existing.Kind} signal tracked).{supplied}");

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
        EmitFact(SettlementFactKind.SurveyObserved, $"anomaly:{anomaly.Id}", $"anomaly:{anomaly.Id}:lead",
            actor: "probe", receiver: cmd.Sector.Value.ToString(), quantity: 1, origin: cmd.Sector,
            destination: cmd.Sector, detail: $"kind={kind};stages={stages}");
        return ActionResult.Accept($"Scan probe found a {Words(kind).ToLowerInvariant()} in {Spec(cmd.Sector).Name}, {stages} stage{(stages == 1 ? "" : "s")} to work.{supplied}");
    }

    private ActionResult WorkAnomaly(ResolveAnomaly cmd)
    {
        var exp = Exploration;
        var anomaly = exp.Anomalies.Find(a => a.Id == cmd.AnomalyId);
        if (anomaly is null || anomaly.Resolved || !Enum.IsDefined(cmd.Choice))
            return ActionResult.Reject("Select an active unresolved anomaly.");

        var hasShip = State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold && s.Sector == anomaly.Sector);
        if (!hasShip)
            return ActionResult.Reject($"Move a Freehold ship into {Spec(anomaly.Sector).Name} to work this site.");

        anomaly.StagesDone++;
        if (anomaly.StagesDone < anomaly.StagesTotal)
            return ActionResult.Accept($"Excavation stage {anomaly.StagesDone}/{anomaly.StagesTotal} complete at {Spec(anomaly.Sector).Name}.");

        anomaly.Resolved = true;
        EmitFact(SettlementFactKind.DiscoveryVerified, $"anomaly:{anomaly.Id}", $"anomaly:{anomaly.Id}:resolved",
            actor: "Freehold", receiver: anomaly.Sector.Value.ToString(), quantity: 1,
            origin: anomaly.Sector, destination: anomaly.Sector,
            detail: $"choice={cmd.Choice};kind={anomaly.Kind}");
        var observer = State.Ships
            .Where(ship => ship.Alive && ship.Banner == Banner.Freehold && ship.Sector == anomaly.Sector && CaptainOf(ship) is not null)
            .OrderBy(ship => ship.Id.Value)
            .FirstOrDefault();
        if (observer is not null && CaptainOf(observer) is { } surveyCaptain)
            RecordCaptainQualification(surveyCaptain, CaptainCertificate.Survey, observer.Id, anomaly.Sector, 1,
                $"anomaly:{anomaly.Id}:resolved");
        switch (cmd.Choice)
        {
            case AnomalyChoice.SalvageMaterials:
                RecordFirstCareerSalvage(anomaly.Sector);
                exp.VaneSource ??= anomaly.Sector;
                var hull = (Hull)((anomaly.Id % 4) + 1);
                GrantBlueprint(hull, isOriginal: false, runs: 3);
                if (At(anomaly.Sector).Port is { Owner: Banner.Freehold } p)
                {
                    var room = AvailableCapacity(anomaly.Sector, market: false);
                    var recovered = Math.Clamp(room, 0, 10);
                    p.Stock += new Load(Alloy: Math.Max(0, recovered - 2), Relics: Math.Min(recovered, 2));
                    Of(Banner.Freehold).Credits += (10 - recovered) * 24;
                    RecordEconomy(EconomyEntryKind.Salvage, anomaly.Sector, Banner.Freehold, EconomyAccount.Natural,
                        EconomyAccount.Depot, material: Material.Alloy, units: Math.Max(0, recovered - 2));
                    RecordEconomy(EconomyEntryKind.Salvage, anomaly.Sector, Banner.Freehold, EconomyAccount.Natural,
                        EconomyAccount.Depot, material: Material.Relics, units: Math.Min(recovered, 2));
                    RecordEconomy(EconomyEntryKind.Salvage, anomaly.Sector, Banner.Freehold, EconomyAccount.Natural,
                        EconomyAccount.Faction, (10 - recovered) * 24);
                }
                else
                {
                    Of(Banner.Freehold).Credits += 240;
                    RecordEconomy(EconomyEntryKind.Salvage, anomaly.Sector, Banner.Freehold, EconomyAccount.Natural,
                        EconomyAccount.Faction, 240);
                }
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

    public BlueprintRecord? HullBlueprint(Hull hull) => State.Exploration?.Blueprints.Find(bp => bp.Hull == hull);

    public string? BlueprintResearchBlocker(Hull hull, bool materialEfficiency)
    {
        if (!Enum.IsDefined(hull)) return "Choose a valid hull.";
        var blueprint = HullBlueprint(hull);
        if (blueprint is { IsOriginal: false })
            return "Only original blueprints can be researched.";
        if (materialEfficiency && blueprint is { MaterialEfficiency: >= 10 })
            return "Material efficiency is already at its limit.";
        if (!materialEfficiency && blueprint is { TimeEfficiency: >= 20 })
            return "Time efficiency is already at its limit.";
        if (Credits < BlueprintResearchCredits)
            return $"Research needs {BlueprintResearchCredits} cr.";
        return (State.Governance?.OperationalData ?? 0) < BlueprintResearchData
            ? $"Research needs {BlueprintResearchData} Operational Data." : null;
    }

    private ActionResult AdvanceBlueprintResearch(ResearchBlueprint cmd)
    {
        if (BlueprintResearchBlocker(cmd.Hull, cmd.MaterialEfficiency) is { } issue)
            return ActionResult.Reject(issue);
        if (HullBlueprint(cmd.Hull) is not { } bp)
        {
            bp = new BlueprintRecord { Hull = cmd.Hull, IsOriginal = true, RunsRemaining = -1 };
            Exploration.Blueprints.Add(bp);
        }

        Of(Banner.Freehold).Credits -= BlueprintResearchCredits;
        PayCivic(EconomyEntryKind.Services, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, BlueprintResearchCredits);
        Governance.OperationalData -= BlueprintResearchData;
        if (cmd.MaterialEfficiency) bp.MaterialEfficiency++;
        else bp.TimeEfficiency = Math.Min(20, bp.TimeEfficiency + 2);
        return ActionResult.Accept($"{Catalog.Ship(cmd.Hull).Name} blueprint researched to material {bp.MaterialEfficiency} and time {bp.TimeEfficiency}.");
    }

    public string? BlueprintInventionBlocker(Hull hull)
    {
        if (HullBlueprint(hull) is not { IsOriginal: false, RunsRemaining: > 0 })
            return "A recovered copy with an available run is required.";
        if (Credits < BlueprintInventionCredits ||
            (State.Governance?.OperationalData ?? 0) < BlueprintInventionData)
            return $"Invention needs {BlueprintInventionCredits} cr and {BlueprintInventionData} Operational Data.";
        return null;
    }

    private ActionResult InventHullBlueprint(DevelopBlueprint cmd)
    {
        if (BlueprintInventionBlocker(cmd.Hull) is { } issue) return ActionResult.Reject(issue);
        Of(Banner.Freehold).Credits -= BlueprintInventionCredits;
        PayCivic(EconomyEntryKind.Services, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, BlueprintInventionCredits);
        Governance.OperationalData -= BlueprintInventionData;
        var blueprint = HullBlueprint(cmd.Hull)!;
        blueprint.IsOriginal = true;
        blueprint.RunsRemaining = -1;
        blueprint.MaterialEfficiency = CopyMaterialEfficiency;
        blueprint.TimeEfficiency = CopyTimeEfficiency;
        return ActionResult.Accept($"{Catalog.Ship(cmd.Hull).Name} original developed from recovered plans.");
    }

    private ActionResult TriggerRelicTriumph(ActivateRelicTriumph cmd)
    {
        var exp = Exploration;
        if (!OwnsRelic(cmd.Relic))
            return ActionResult.Reject($"Relic {cmd.Relic} has not been recovered yet.");
        if (State.Tick < exp.RelicTriumphCooldownUntil)
            return ActionResult.Reject("Relic Triumph is on shared cooldown.");

        exp.RelicTriumphCooldownUntil = State.Tick + RelicTriumphCooldownTicks;
        switch (cmd.Relic)
        {
            case RelicKind.FluxCondenser:
                foreach (var sector in State.Sectors)
                    if (sector.Port is { Owner: Banner.Freehold } p && p.Has(Facility.Relay))
                        p.SupplySeconds = Math.Min(20, p.SupplySeconds + 15);
                return ActionResult.Accept("Relic Triumph (Flux Condenser): up to 15s supply charged across all Freehold relays.");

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

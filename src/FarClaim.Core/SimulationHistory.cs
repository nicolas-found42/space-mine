namespace FarClaim.Core;

public sealed partial class PortProcessing
{
    public List<StockSample> StockHistory { get; set; } = [];
    public long LastOperateClock = long.MinValue;
    public long LastClaimClock = long.MinValue;
    public long LastRefinedAt = -1;
    public float ThermalLoad;
    public bool ThermalThrottled;
    public float IndustrialWear;
    public float AlloyWork;
    public float CellsWork;
    public float RepairWork;
    public float MaintenanceWork;
    public float ExchangeWork;
    public int ExchangeCycles;
    public float DrydockReadiness;
    public int RelayRechargeCooldown;
    public float RelayCapacitorLeak;
}

public sealed class SectorJurisdiction
{
    public float CivicConfidence = 0.80f;
    public float ControlAccumulator;
    public float JammingPressure;
    public Banner? LastPortOwner;
    // Seconds a completed claim has gone without relay supply while retaining
    // eligibility during the grace period, and seconds it has been the sole
    // uncontested operating claimant of its sector.
    public int SupplyGraceSeconds;
    public int SoleHoldSeconds;
}

public sealed class RatificationHistory
{
    public bool Initialized;
    public ulong LastObservedEarned;
    public ulong LastObservedSettled;
    public bool LastObservedWon;
    public int ExpectedCampaignHolds = -1;
    public ulong DeferredNoticeMask;
    public uint AnnouncedBranchMask;
    public uint MilestoneMask;
    public double StabilityBuffer;
    public int ErosionStreak;
    public int LastDisruptionCode;
    public int LastDiagnosticTick;
    public int EvaluationTick;
}

public sealed class CampaignTelemetry
{
    public bool Initialized;
    public ShipId Flagship;
    public SectorId FlagshipSector;
    public double FlagshipShieldRatio = 1.0;
    public double FlagshipHullRatio = 1.0;
    public bool ShieldBroken;
    public bool HullWarning;
    public bool CriticalHullWarning;
    public long LastShieldAlert = long.MinValue / 4;
    public long LastHullAlert = long.MinValue / 4;
    public double FlagshipHullLossRate;
    public bool HullTrendWarning;
    public bool CriticalHullTrendWarning;
    public long LastCriticalHullAlert = long.MinValue / 4;
    public string? LastReportText;
    public NoticeKind LastReportKind;
    public long LastReportTick;
    public int LastReportRepeats;
    public Radio LastReportEntry;

    public SectorTelemetry[] Sectors = new SectorTelemetry[Catalog.SectorCount];
    public TrackedVessel[] Vessels = new TrackedVessel[Campaign.MaximumShips];
    public int VesselCount;
    public int FleetSweep;
    public Relation[] Diplomacy = new Relation[Catalog.Banners.Length * Catalog.Banners.Length];
}

public struct SectorTelemetry
{
    public Banner? Controller;
    public Banner? PortOwner;
    public bool HasPort;
    public bool SupplyCriticalLatched;
    public long LastSupplyAlertTick;
    public int PeakRocks;
}

public struct TrackedVessel
{
    public ShipId Id;
    public SectorId Sector;
    public double LastHp;
    public double MaxHp;
    public long LastDistressTick;
    public int LastSeenGeneration;
    public string Name;
    public double LossRate;
}

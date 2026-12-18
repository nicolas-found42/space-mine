using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Phase 4 completion systems. Every public type and member carries the PhaseFour prefix so the
// new state stays disjoint from the earlier institution records and cannot collide on save.
public enum PhaseFourOccupation { Laborer, Technician, Artisan, Engineer }
public enum PhaseFourDemandStage { Open, Filled, Cancelled }
public enum PhaseFourDependenceAction { None, Diversify, Stockpile, Protect, Bargain, ContestedExpansion }
public enum PhaseFourTreatyStatus { Proposed, Active, Breached, Cured, Exited, Expired, Failed }
public enum PhaseFourJointStatus { Proposed, Active, Suspended, Defaulted, BoughtOut }
public enum PhaseFourIncidentKind { Overload, WearFailure, WasteSpill, EnergyShortage, FeedstockShortage }
public enum PhaseFourIncidentStage { Warning, Active, Downtime, UnderRepair, Quarantined, Failed, Rebuilt, Resolved }
public enum PhaseFourExceptionKind { DelegatedCap, DelegatedExclusive, ExclusiveObligation, DangerBlocked, NoPolicy }

public sealed class PhaseFourLaborRecord
{
    public SectorId Sector { get; set; }
    public int[] Jobs { get; set; } = new int[4];
    public int[] Employed { get; set; } = new int[4];
    public int[] CommutersByOccupation { get; set; } = new int[4];
    public int Housing { get; set; }
    public int ThroughputPercent { get; set; } = 100;
    public int TargetThroughputPercent { get; set; } = 100;
    public long LastTick { get; set; }
}

public sealed class PhaseFourDemandOrder
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int FilledUnits { get; set; }
    public int ReservedCredits { get; set; }
    public int CostPaid { get; set; }
    public long CreatedTick { get; set; }
    public long ExpiryTick { get; set; }
    public long ClosedTick { get; set; }
    public PhaseFourDemandStage Stage { get; set; }
}

public sealed class PhaseFourTransportOffer
{
    public int Id { get; set; }
    public SectorId Origin { get; set; }
    public SectorId Destination { get; set; }
    public int Workers { get; set; }
    public bool Migration { get; set; }
    public PhaseFourOccupation Occupation { get; set; }
    public int ReserveCredits { get; set; }
    public bool Active { get; set; } = true;
    public bool Delivered { get; set; }
    public ShipId? ReservedShip { get; set; }
    public long CreatedTick { get; set; }
    public long ReservedTick { get; set; }
    public long ExpiryTick { get; set; }
    public long ClosedTick { get; set; }
}

public sealed class PhaseFourStationHistoryEntry
{
    public SectorId Sector { get; set; }
    public long Tick { get; set; }
    public string Kind { get; set; } = "";
    public string Detail { get; set; } = "";
    public int Population { get; set; }
    public int ThroughputPercent { get; set; }
}

public readonly record struct PhaseFourLaborSummary(SectorId Sector, int Jobs, int Employed, int Commuters, int Unfilled,
    int Housing, int Population, int ThroughputPercent, string Blocker);

// ---- 4B bounded rolling dependence ----------------------------------------------------------

public sealed class PhaseFourDependenceBucket
{
    public long Tick { get; set; }
    public int Tons { get; set; }
    public int Shipments { get; set; }
}

public sealed class PhaseFourDependenceEntry
{
    public Banner Buyer { get; set; }
    public Banner Seller { get; set; }
    public Material Material { get; set; }
    public int LastTotalTons { get; set; }
    public int LastTotalShipments { get; set; }
    public List<PhaseFourDependenceBucket> Buckets { get; set; } = [];
    public int WindowTons { get; set; }
    public int WindowShipments { get; set; }
    public int SharePercent { get; set; }
    public int LeveragePercent { get; set; }
    public int MinLeveragePercent { get; set; }
    public int MaxLeveragePercent { get; set; }
    public int ConfidencePercent { get; set; }
    public int ReserveTons { get; set; }
    public int LocalProduction { get; set; }
    public int Alternatives { get; set; }
    public int ReplacementSeconds { get; set; }
    public int Samples { get; set; }
    public long LastObservedTick { get; set; }
    public long LastActionTick { get; set; }
    public long LastReversalTick { get; set; }
    public PhaseFourDependenceAction Action { get; set; }
    public PhaseFourDependenceAction PreviousAction { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Reason { get; set; }
    public int AppliedActions { get; set; }
}

public sealed class PhaseFourDependenceReaction
{
    public Banner Buyer { get; set; }
    public Material Material { get; set; }
    public PhaseFourDependenceAction Action { get; set; }
    public PhaseFourDependenceAction Previous { get; set; }
    public long Tick { get; set; }
    public bool Applied { get; set; }
    public string Reason { get; set; } = "";
}

public readonly record struct PhaseFourDependenceSummary(Banner Buyer, Banner Seller, Material Material,
    int WindowTons, int WindowShipments, int SharePercent, int LeveragePercent, int MinLeveragePercent,
    int MaxLeveragePercent, int ConfidencePercent, int ReserveTons, int LocalProduction, int Alternatives,
    int ReplacementSeconds, PhaseFourDependenceAction Action, string Reason);

// ---- 4C treaty clauses ----------------------------------------------------------------------

public sealed record PhaseFourTreatyProposal(Banner Counterparty, TreatyKind Kind, Material? Material, int Quota,
    int Fee, int DurationSeconds = 180, Banner? Witness = null, int CureSeconds = 60, int PenaltyCredits = 0,
    int ExitPenalty = 0, bool SurvivingPenalty = true, int Funding = 0, bool ExclusiveAccess = true);

public readonly record struct PhaseFourTreatyPreview(bool Compatible, int Fee, int DurationSeconds, string? Blocker,
    string Conflicts);

public sealed class PhaseFourTreatyRecord
{
    public int Id { get; set; }
    public Banner Counterparty { get; set; }
    public TreatyKind Kind { get; set; }
    public Material? Material { get; set; }
    public int Quota { get; set; }
    public int Delivered { get; set; }
    public int Fee { get; set; }
    public int Funding { get; set; }
    public long StartTick { get; set; }
    public long EndTick { get; set; }
    public long CureUntilTick { get; set; }
    public long BreachTick { get; set; }
    public long ClosedTick { get; set; }
    public Banner? Witness { get; set; }
    public int CureSeconds { get; set; }
    public int PenaltyCredits { get; set; }
    public int ExitPenalty { get; set; }
    public bool SurvivingPenalty { get; set; }
    public bool ExclusiveAccess { get; set; } = true;
    public bool CureUsed { get; set; }
    public PhaseFourTreatyStatus Status { get; set; }
    public long BaselineFactId { get; set; }
    public long LastFactId { get; set; }
    public Banner? Mediator { get; set; }
    public int MediationFee { get; set; }
    public int MirroredTreatyId { get; set; }
    public int Revision { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Reason { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SurvivingCommitment { get; set; }
}

public readonly record struct PhaseFourMediationQuote(int Fee, bool Credible, string? Blocker);
public readonly record struct PhaseFourExitQuote(int Cost, string? Blocker, string SurvivingCommitment);

// ---- 4D joint infrastructure and licensed commissions ---------------------------------------

public sealed class PhaseFourJointContributor
{
    public Banner Banner { get; set; }
    public int AccessSharePercent { get; set; }
    public int RevenueSharePercent { get; set; }
    public int ContributedCredits { get; set; }
    public int ContributedMaterials { get; set; }
    public int UpkeepPaid { get; set; }
    public int UpkeepMissed { get; set; }
    public int RevenueReceived { get; set; }
    public bool Defaulted { get; set; }
    public bool BoughtOut { get; set; }
}

public sealed class PhaseFourJointProject
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public Facility Facility { get; set; }
    public Banner Controller { get; set; }
    public List<PhaseFourJointContributor> Contributors { get; set; } = [];
    public int TargetCredits { get; set; }
    public Load TargetMaterials { get; set; }
    public int FundedCredits { get; set; }
    public Load FundedMaterials { get; set; }
    public PhaseFourJointStatus Status { get; set; }
    public int UpkeepPerCycle { get; set; }
    public int RevenuePerCycle { get; set; }
    public int Cycles { get; set; }
    public long CreatedTick { get; set; }
    public long LastCycleTick { get; set; }
    public long SuspendedTick { get; set; }
    public long LastRepairTick { get; set; }
    public int RepairSeconds { get; set; }
    public bool SuspendedByCapture { get; set; }
    public Banner? DefaultingBanner { get; set; }
    public Banner? BoughtOutBy { get; set; }
    public int Revision { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Blocker { get; set; }
}

public readonly record struct PhaseFourJointSummary(int Id, SectorId Sector, Facility Facility, Banner Controller,
    PhaseFourJointStatus Status, int FundedCredits, int TargetCredits, int Cycles, bool AccessOpen, bool SuspendedByCapture,
    int RepairSeconds, int DefaultingBanner, string? Blocker);

public sealed class PhaseFourLicenseRecord
{
    public int Id { get; set; }
    public Banner Holder { get; set; }
    public int HullTier { get; set; }
    public bool EquipmentRights { get; set; }
    public int Fee { get; set; }
    public long GrantedTick { get; set; }
    public long ExpiresTick { get; set; }
    public bool Revoked { get; set; }
}

public readonly record struct PhaseFourCommissionStatus(int Id, Banner Buyer, Hull Hull, SectorId Yard, bool Active,
    string? Blocker, int DelayedTicks, bool SiegeInterrupted);

public sealed class PhaseFourCommissionDelay
{
    public int CommissionId { get; set; }
    public int DelayedTicks { get; set; }
    public long LastTick { get; set; }
    public bool SiegeInterrupted { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Reason { get; set; }
}

// ---- 4E industrial incidents ----------------------------------------------------------------

public sealed class PhaseFourIncident
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public Facility Facility { get; set; }
    public PhaseFourIncidentKind Kind { get; set; }
    public PhaseFourIncidentStage Stage { get; set; }
    public int RiskPercent { get; set; }
    public int Severity { get; set; }
    public long WarningTick { get; set; }
    public long StartedTick { get; set; }
    public long ClosedTick { get; set; }
    public long DowntimeUntilTick { get; set; }
    public long UnderRepairUntilTick { get; set; }
    public int RepairSeconds { get; set; }
    public Material? WastedMaterial { get; set; }
    public int WastedUnits { get; set; }
    public int WastedCredits { get; set; }
    public bool Avoidable { get; set; }
    public bool DeclinedRepair { get; set; }
    public bool Rebuilt { get; set; }
    public int RebuildCount { get; set; }
    public int SeverityAfterRebuild { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RootCause { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Contractor { get; set; }
    public int ContractFee { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? FacilityDisabled { get; set; }
}

public sealed class PhaseFourSectorIndustry
{
    public SectorId Sector { get; set; }
    public int RiskPercent { get; set; }
    public PhaseFourIncidentKind RiskKind { get; set; }
    public bool WarningRaised { get; set; }
    public long LastScanTick { get; set; }
    public int Overload { get; set; }
    public int WasteTotal { get; set; }
    public long DowntimeUntilTick { get; set; }
    public int DowntimeCount { get; set; }
    public int MaintenanceCount { get; set; }
    public int RepairCount { get; set; }
    public int RebuildCount { get; set; }
    public bool Quarantined { get; set; }
    public long QuarantineUntilTick { get; set; }
    public int DeclinedRepairs { get; set; }
    public int ContractorJobs { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ContractorBlocker { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RootCause { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DisabledFacility { get; set; }
}

public sealed class PhaseFourWasteEntry
{
    public SectorId Sector { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int Credits { get; set; }
    public long Tick { get; set; }
    public PhaseFourIncidentKind Cause { get; set; }
    public bool Reclaimed { get; set; }
}

public readonly record struct PhaseFourIncidentRisk(int RiskPercent, PhaseFourIncidentKind Kind, bool Warning,
    bool Avoidable, int Overload, string Factors);

public readonly record struct PhaseFourRootCauseReport(SectorId Sector, PhaseFourIncidentKind Kind, string RootCause,
    bool Avoidable, int RiskPercent, int DowntimeSeconds, int WastedUnits, int WastedCredits, string Factors);

// ---- 4F company identity, exceptions and ignored work ---------------------------------------

public sealed class PhaseFourException
{
    public int Id { get; set; }
    public PhaseFourExceptionKind Kind { get; set; }
    public DelegationScope Scope { get; set; }
    public SectorId Sector { get; set; }
    public int Cost { get; set; }
    public bool Exclusive { get; set; }
    public bool Dangerous { get; set; }
    public int ObligationId { get; set; }
    public string Description { get; set; } = "";
    public string Reason { get; set; } = "";
    public long CreatedTick { get; set; }
    public long ResolvedTick { get; set; }
    public bool Resolved { get; set; }
    public bool Approved { get; set; }
}

public sealed class PhaseFourExclusiveObligation
{
    public int Id { get; set; }
    public Branch Branch { get; set; }
    public Banner Partner { get; set; }
    public string Description { get; set; } = "";
    public bool RequiresApproval { get; set; } = true;
    public bool Approved { get; set; }
    public bool Fulfilled { get; set; }
    public bool Breached { get; set; }
    public long CreatedTick { get; set; }
    public long ExpiresTick { get; set; }
    public long ClosedTick { get; set; }
}

public sealed class PhaseFourDecisionRecord
{
    public long Tick { get; set; }
    public string Kind { get; set; } = "";
    public Branch Branch { get; set; }
    public Banner Sponsor { get; set; }
    public int Cost { get; set; }
    public string Detail { get; set; } = "";
}

public sealed class PhaseFourCompanyIdentity
{
    public Banner Sponsor { get; set; }
    public bool SponsorChosen { get; set; }
    public int Trust { get; set; } = 50;
    public int Influence { get; set; } = 10;
    public int ReliabilityPercent { get; set; } = 50;
    public int[] CredentialTier { get; set; } = new int[6];
    public int[] BranchReliability { get; set; } = new int[6];
    public int[] BranchInfluence { get; set; } = new int[6];
    public int[] BranchTrust { get; set; } = new int[6];
    public int[] BranchFailures { get; set; } = new int[6];
    public long LastUpdatedTick { get; set; }
}

public readonly record struct PhaseFourSponsorOption(Banner Sponsor, int Fee, int TrustGain, int InfluenceGain,
    bool Eligible, string? Blocker);

public readonly record struct PhaseFourCredentialQuote(Branch Branch, bool Eligible, int Tier, int Cost, int RequiredServices,
    string? Blocker);

public readonly record struct PhaseFourBranchStandingInfo(Branch Branch, int CredentialTier, int ReliabilityPercent,
    int Influence, int Trust, Banner Sponsor, int VerifiedServices, int Failures, string? Blocker);

public sealed class PhaseFourIgnoreWorkRecord
{
    public int OpportunityId { get; set; }
    public long IgnoredTick { get; set; }
    public bool CompletedByRival { get; set; }
    public long CompletedTick { get; set; }
    public Banner? Rival { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Reason { get; set; }
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourLaborRecord>? PhaseFourLabor { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFourLastLaborTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourDemandOrder>? PhaseFourDemandOrders { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFourNextDemandId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFourLastDemandTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourTransportOffer>? PhaseFourTransportOffers { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFourNextTransportId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourStationHistoryEntry>? PhaseFourStationHistory { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourDependenceEntry>? PhaseFourDependence { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFourLastDependenceTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourDependenceReaction>? PhaseFourDependenceReactions { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourTreatyRecord>? PhaseFourTreaties { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFourNextTreatyId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFourLastTreatyTick { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourJointProject>? PhaseFourJointProjects { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFourNextJointProjectId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFourLastJointTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourLicenseRecord>? PhaseFourLicenses { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFourNextLicenseId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourCommissionDelay>? PhaseFourCommissionDelays { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFourLastCommissionTick { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourSectorIndustry>? PhaseFourIndustry { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourIncident>? PhaseFourIncidents { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourWasteEntry>? PhaseFourWaste { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFourNextIncidentId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFourLastIncidentTick { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PhaseFourCompanyIdentity? PhaseFourCompany { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourException>? PhaseFourExceptions { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourExclusiveObligation>? PhaseFourObligations { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourDecisionRecord>? PhaseFourDecisions { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFourIgnoreWorkRecord>? PhaseFourIgnoredWork { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFourNextExceptionId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFourNextObligationId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFourLastCompanyTick { get; set; }
}

public sealed partial class Campaign
{
    public const long PhaseFourLaborIntervalTicks = 2L * TicksPerSecond;
    public const long PhaseFourDemandIntervalTicks = 5L * TicksPerSecond;
    public const long PhaseFourDependenceIntervalTicks = 10L * TicksPerSecond;
    public const long PhaseFourDependenceWindowTicks = 240L * TicksPerSecond;
    public const long PhaseFourDependenceActionIntervalTicks = 20L * TicksPerSecond;
    public const long PhaseFourDependenceReversalCooldownTicks = 60L * TicksPerSecond;
    public const long PhaseFourTreatyIntervalTicks = 1L * TicksPerSecond;
    public const long PhaseFourJointIntervalTicks = 20L * TicksPerSecond;
    public const long PhaseFourCommissionIntervalTicks = 1L * TicksPerSecond;
    public const long PhaseFourIncidentIntervalTicks = 5L * TicksPerSecond;
    public const long PhaseFourCompanyIntervalTicks = 5L * TicksPerSecond;
    public const long PhaseFourRivalIgnoreWindowTicks = 5L * TicksPerSecond;
    public const int PhaseFourThroughputDeclinePerStep = 8;
    public const int PhaseFourThroughputRecoveryPerStep = 4;

    private static int[] PhaseFourArray(int[]? values, int length)
    {
        if (values is not null && values.Length == length) return values;
        var fresh = new int[length];
        if (values is not null) Array.Copy(values, fresh, Math.Min(values.Length, length));
        return fresh;
    }

    private static string PhaseFourTrim(string? value, int length)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.Length <= length ? value : value[..length];
    }

    private static void PhaseFourNormalizeLabor(PhaseFourLaborRecord record)
    {
        record.Jobs = PhaseFourArray(record.Jobs, 4);
        record.Employed = PhaseFourArray(record.Employed, 4);
        record.CommutersByOccupation = PhaseFourArray(record.CommutersByOccupation, 4);
        for (var i = 0; i < 4; i++)
        {
            record.Jobs[i] = Math.Max(0, record.Jobs[i]);
            record.Employed[i] = Math.Max(0, record.Employed[i]);
            record.CommutersByOccupation[i] = Math.Max(0, record.CommutersByOccupation[i]);
        }
        record.Housing = Math.Max(0, record.Housing);
        record.ThroughputPercent = Math.Clamp(record.ThroughputPercent, 0, 100);
        record.TargetThroughputPercent = Math.Clamp(record.TargetThroughputPercent, 0, 100);
    }

    private bool PhaseFourInhabited(SectorId sector) =>
        Valid(sector) && At(sector).Port is { Owner: Banner.Freehold } port && port.Level >= 1 && port.Has(Facility.Relay);

    private static int[] PhaseFourJobsFor(Port port)
    {
        var jobs = new int[4];
        jobs[(int)PhaseFourOccupation.Laborer] = 4 + (port.Has(Facility.Depot) ? 4 : 0) + (port.Has(Facility.Exchange) ? 2 : 0);
        jobs[(int)PhaseFourOccupation.Technician] = port.Has(Facility.Refinery) ? 8 : 0;
        jobs[(int)PhaseFourOccupation.Artisan] = port.Has(Facility.Shipyard) ? 10 : 0;
        jobs[(int)PhaseFourOccupation.Engineer] = (port.Has(Facility.Exchange) ? 4 : 0) +
            (port.Has(Facility.Relay) ? 2 : 0) + (port.Has(Facility.Depot) ? 2 : 0);
        return jobs;
    }

    private void PhaseFourMemory(SectorId sector, string kind, string summary, int loyalty, string sourceId)
    {
        if (!Valid(sector)) return;
        if (StationChiefAt(sector) is { } chief)
            RecordOfficerMemory(chief, PhaseFourTrim(kind, 24), PhaseFourTrim(summary, 96), loyalty, PhaseFourTrim(sourceId, 80));
    }

    private void PhaseFourLogStation(SectorId sector, string kind, string detail)
    {
        if (!Valid(sector)) return;
        var list = State.PhaseFourStationHistory ??= [];
        var labor = State.PhaseFourLabor?.Find(l => l.Sector == sector);
        var population = State.Settlements?.Find(s => s.Sector == sector)?.Population ?? 0;
        list.Add(new PhaseFourStationHistoryEntry
        {
            Sector = sector, Tick = State.Tick, Kind = PhaseFourTrim(kind, 24), Detail = PhaseFourTrim(detail, 120),
            Population = population, ThroughputPercent = labor?.ThroughputPercent ?? 0
        });
        while (list.Count > 256) list.RemoveAt(0);
    }

    public int PhaseFourHousingCapacity(SectorId sector)
    {
        if (!PhaseFourInhabited(sector)) return 0;
        var port = At(sector).Port!;
        return 24 + port.Level * 20 + (port.Has(Facility.Depot) ? 6 : 0);
    }

    public PhaseFourLaborRecord PhaseFourLaborAt(SectorId sector)
    {
        var list = State.PhaseFourLabor ??= [];
        var found = list.Find(l => l.Sector == sector);
        if (found is not null)
        {
            PhaseFourNormalizeLabor(found);
            return found;
        }
        found = new PhaseFourLaborRecord { Sector = sector, ThroughputPercent = 100, TargetThroughputPercent = 100 };
        PhaseFourNormalizeLabor(found);
        list.Add(found);
        return found;
    }

    public PhaseFourLaborSummary PhaseFourLaborOf(SectorId sector)
    {
        if (!PhaseFourInhabited(sector))
            return new(sector, 0, 0, 0, 0, 0, 0, 0, "Uninhabited or foreign relay");
        var port = At(sector).Port!;
        var record = PhaseFourLaborAt(sector);
        var jobs = PhaseFourJobsFor(port);
        var jobsTotal = jobs.Sum();
        var employed = 0;
        var commuters = 0;
        for (var i = 0; i < 4; i++)
        {
            employed += Math.Min(record.Employed[i], jobs[i]);
            commuters += Math.Min(record.CommutersByOccupation[i], Math.Max(0, jobs[i] - record.Employed[i]));
        }
        var unfilled = Math.Max(0, jobsTotal - employed - commuters);
        var settlement = Settlement(sector);
        var housing = PhaseFourHousingCapacity(sector);
        var population = Math.Min(settlement.Population, housing);
        var blocker = !Supplied(sector) ? "Relay supply interrupted" : unfilled > 0 ? $"{unfilled} unfilled jobs" : "Stable";
        return new(sector, jobsTotal, employed, commuters, unfilled, housing, population, record.ThroughputPercent, blocker);
    }

    public int PhaseFourSettlementThroughput(SectorId sector) => PhaseFourLaborOf(sector).ThroughputPercent;

    public ActionResult PhaseFourEmployWorker(SectorId sector, PhaseFourOccupation occupation, int workers)
    {
        if (!Enum.IsDefined(occupation)) return ActionResult.Reject("Choose a valid occupation.");
        if (!PhaseFourInhabited(sector) || !Supplied(sector) ||
            At(sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Employ at a supplied, inhabited Freehold settlement.");
        if (workers is < 1 or > 20) return ActionResult.Reject("Choose 1–20 workers.");
        var record = PhaseFourLaborAt(sector);
        var settlement = Settlement(sector);
        var housing = PhaseFourHousingCapacity(sector);
        if (settlement.Population <= 0) settlement.Population = Math.Min(housing, 20 + port.Level * 16);
        if (settlement.Population > housing) settlement.Population = housing;
        var jobs = PhaseFourJobsFor(port);
        var idx = (int)occupation;
        var openings = Math.Max(0, jobs[idx] - record.Employed[idx]);
        var residents = Math.Max(0, settlement.Population - record.Employed.Sum());
        var hire = Math.Min(workers, Math.Min(openings, residents));
        if (hire <= 0)
            return ActionResult.Reject(openings <= 0
                ? $"No {occupation} vacancies at {Catalog.Sector(sector).Name}."
                : $"No free residents for {occupation} work at {Catalog.Sector(sector).Name} ({settlement.Population} residents, {record.Employed.Sum()} employed).");
        var wage = hire * SettlementWagePerWorker;
        if (port.Funds < wage)
            return ActionResult.Reject($"Employer port needs {wage} cr for wages (has {port.Funds} cr).");
        port.Funds -= wage;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + wage);
        RecordEconomy(EconomyEntryKind.CrewPay, sector, Banner.Freehold, EconomyAccount.Exchange, EconomyAccount.Faction, wage);
        record.Employed[idx] += hire;
        settlement.Jobs = Math.Max(settlement.Jobs, jobs.Sum());
        settlement.Employed = Math.Min(settlement.Population, Math.Min(settlement.Jobs, record.Employed.Sum()));
        settlement.WagesPaid = Math.Min(int.MaxValue, settlement.WagesPaid + wage);
        settlement.RecentCauses.Add($"Employed {hire} {occupation} ({wage} cr wages)");
        if (settlement.RecentCauses.Count > 8) settlement.RecentCauses.RemoveAt(0);
        PhaseFourLogStation(sector, "employment", $"{hire} {occupation} hired; {wage} cr wages");
        PhaseFourMemory(sector, "Civilian Employment", $"Employed {hire} {occupation} at {Catalog.Sector(sector).Name}", 1,
            $"pf:employ:{sector.Value}:{occupation}:{State.Tick}");
        return ActionResult.Accept($"Employed {hire} {occupation} at {Catalog.Sector(sector).Name}; wages {wage} cr paid from port balance.");
    }

    private void PhaseFourSyncSettlementTotals(SectorId sector)
    {
        if (!PhaseFourInhabited(sector)) return;
        var port = At(sector).Port!;
        var record = PhaseFourLaborAt(sector);
        var settlement = Settlement(sector);
        var jobs = PhaseFourJobsFor(port);
        record.Jobs = jobs;
        for (var i = 0; i < 4; i++)
        {
            record.Employed[i] = Math.Clamp(record.Employed[i], 0, jobs[i]);
            record.CommutersByOccupation[i] = Math.Clamp(record.CommutersByOccupation[i], 0, Math.Max(0, jobs[i] - record.Employed[i]));
        }
        settlement.Jobs = jobs.Sum();
        settlement.Employed = Math.Min(settlement.Population, Math.Min(settlement.Jobs, record.Employed.Sum()));
        settlement.SkilledLabor = Math.Min(settlement.Population, Math.Max(settlement.SkilledLabor, settlement.Employed));
    }

    private int PhaseFourReservedOrders(SectorId sector)
    {
        if (State.PhaseFourDemandOrders is not { } orders) return 0;
        var total = 0;
        foreach (var order in orders)
            if (order.Stage == PhaseFourDemandStage.Open && order.Sector == sector)
                total += Math.Max(0, order.ReservedCredits);
        return total;
    }

    private static Material[] PhaseFourDemandMaterials(Port port)
    {
        var list = new List<Material> { Material.Ore, Material.Ice };
        if (port.Has(Facility.Relay)) list.Add(Material.Cells);
        if (port.Has(Facility.Shipyard) || port.Has(Facility.Depot)) list.Add(Material.Alloy);
        return list.ToArray();
    }

    private void PhaseFourFillDemandOrder(PhaseFourDemandOrder order, Sector sectorState, Port port)
    {
        if (order.Stage != PhaseFourDemandStage.Open) return;
        var material = order.Material;
        var remaining = Math.Max(0, order.Units - order.FilledUnits);
        var stock = Math.Max(0, port.MarketStock[material]);
        var attempt = Math.Min(remaining, stock);
        while (attempt > 0)
        {
            var cost = Cost(port, material, attempt, false);
            if (cost > 0 && cost <= order.ReservedCredits && cost <= sectorState.CivilianSpend &&
                (long)port.Funds + cost <= int.MaxValue) break;
            attempt--;
        }
        if (attempt <= 0) return;
        var price = Cost(port, material, attempt, false);
        sectorState.CivilianSpend -= price;
        port.Funds = SafeAdd(port.Funds, price);
        port.MarketStock = port.MarketStock.Add(material, -attempt);
        RecordStockFlow(port, material, StockPool.Exchange, -attempt);
        RecordEconomy(EconomyEntryKind.CivilianDemand, order.Sector, port.Owner, EconomyAccount.Civilian,
            EconomyAccount.Exchange, price);
        RecordEconomy(EconomyEntryKind.CivilianDemand, order.Sector, port.Owner, EconomyAccount.Exchange,
            EconomyAccount.Consumed, material: material, units: attempt);
        order.FilledUnits += attempt;
        order.ReservedCredits = Math.Max(0, order.ReservedCredits - price);
        order.CostPaid += price;
        if (order.FilledUnits >= order.Units)
        {
            order.Stage = PhaseFourDemandStage.Filled;
            order.ClosedTick = State.Tick;
        }
        PhaseFourLogStation(order.Sector, "civilian-order", $"Filled {attempt} t {material} for {price} cr");
        PhaseFourMemory(order.Sector, "Civilian Supply", $"Civilians bought {attempt} t {material} at {Catalog.Sector(order.Sector).Name}", 1,
            $"pf:demand:{order.Id}:{order.FilledUnits}");
    }

    public ActionResult PhaseFourCivilianOrder(SectorId sector, Material material, int units)
    {
        if (!Enum.IsDefined(material)) return ActionResult.Reject("Choose a valid material.");
        if (!PhaseFourInhabited(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Civilian demand requires an inhabited Freehold settlement.");
        if (units is < 1 or > 12) return ActionResult.Reject("Choose 1–12 tonnes.");
        var sectorState = At(sector);
        var ask = Market(sector, material).Ask;
        var room = Math.Max(0, sectorState.CivilianSpend - PhaseFourReservedOrders(sector));
        var affordable = Math.Min(units, room / Math.Max(1, ask));
        if (affordable <= 0)
            return ActionResult.Reject($"Civilian fund at {Catalog.Sector(sector).Name} cannot fund any {MaterialName(material)} " +
                $"(balance {sectorState.CivilianSpend} cr, reserved {PhaseFourReservedOrders(sector)} cr).");
        var order = new PhaseFourDemandOrder
        {
            Id = ++State.PhaseFourNextDemandId, Sector = sector, Material = material, Units = affordable,
            ReservedCredits = affordable * Math.Max(1, ask), CreatedTick = State.Tick,
            ExpiryTick = State.Tick + 90L * TicksPerSecond, Stage = PhaseFourDemandStage.Open
        };
        (State.PhaseFourDemandOrders ??= []).Add(order);
        PhaseFourFillDemandOrder(order, sectorState, port);
        return order.FilledUnits > 0
            ? ActionResult.Accept($"Civilian order {order.Id} filled {order.FilledUnits}/{order.Units} t {MaterialName(material)} for {order.CostPaid} cr.")
            : ActionResult.Reject($"Civilian order {order.Id} queued; no {MaterialName(material)} stock is available at {Catalog.Sector(sector).Name}.");
    }

    public IReadOnlyList<PhaseFourDemandOrder> PhaseFourDemandOrders(SectorId sector) =>
        (State.PhaseFourDemandOrders ?? []).Where(o => o.Sector == sector)
            .OrderBy(o => o.CreatedTick).ThenBy(o => o.Id).ToList();

    private void StepPhaseFourDemand()
    {
        if (State.PhaseFourLastDemandTick > 0 && State.Tick < State.PhaseFourLastDemandTick + PhaseFourDemandIntervalTicks) return;
        State.PhaseFourLastDemandTick = State.Tick;
        var orders = State.PhaseFourDemandOrders ??= [];
        foreach (var order in orders)
        {
            if (order.Stage != PhaseFourDemandStage.Open) continue;
            if (Valid(order.Sector) && At(order.Sector).Port is { Owner: Banner.Freehold } port &&
                port.Level >= 1 && port.Has(Facility.Relay))
                PhaseFourFillDemandOrder(order, At(order.Sector), port);
            if (order.Stage == PhaseFourDemandStage.Open && State.Tick >= order.ExpiryTick)
            {
                order.Stage = PhaseFourDemandStage.Cancelled;
                order.ClosedTick = State.Tick;
                var unmet = Math.Max(0, order.Units - order.FilledUnits);
                PhaseFourMemory(order.Sector, "Civilian Shortage", $"{unmet} t {order.Material} unmet at {Catalog.Sector(order.Sector).Name}", -1,
                    $"pf:demand:{order.Id}:expired");
                PhaseFourLogStation(order.Sector, "demand-expired", $"{unmet} t {order.Material} unfilled");
            }
        }
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold } port || port.Level < 1 || !port.Has(Facility.Relay)) continue;
            var settlement = Settlement(sector.Id);
            if (settlement.Population <= 0) continue;
            var perMaterial = Math.Clamp(settlement.Population / 35, 1, 5);
            foreach (var material in PhaseFourDemandMaterials(port))
            {
                if (orders.Any(o => o.Sector == sector.Id && o.Material == material && o.Stage == PhaseFourDemandStage.Open)) continue;
                if (orders.Count >= 192) break;
                var ask = Market(sector.Id, material).Ask;
                var room = Math.Max(0, sector.CivilianSpend - PhaseFourReservedOrders(sector.Id));
                var affordable = Math.Min(perMaterial, room / Math.Max(1, ask));
                if (affordable <= 0) continue;
                if (port.MarketStock[material] <= 0 && Inventory(sector.Id, material).Inbound <= 0) continue;
                var order = new PhaseFourDemandOrder
                {
                    Id = ++State.PhaseFourNextDemandId, Sector = sector.Id, Material = material, Units = affordable,
                    ReservedCredits = affordable * Math.Max(1, ask), CreatedTick = State.Tick,
                    ExpiryTick = State.Tick + 90L * TicksPerSecond, Stage = PhaseFourDemandStage.Open
                };
                orders.Add(order);
                PhaseFourFillDemandOrder(order, sector, port);
            }
        }
        if (orders.Count > 128)
            orders.RemoveAll(o => o.Stage != PhaseFourDemandStage.Open && State.Tick - o.ClosedTick > 60L * TicksPerSecond);
        while (orders.Count > 256) orders.RemoveAt(0);
    }

    private int PhaseFourPendingWorkers(SectorId origin, SectorId destination, bool matchDestination)
    {
        var offers = State.PhaseFourTransportOffers;
        if (offers is null) return 0;
        var total = 0;
        foreach (var offer in offers)
        {
            if (!offer.Active) continue;
            if (matchDestination ? offer.Destination == destination : offer.Origin == origin) total += offer.Workers;
        }
        return total;
    }

    public ActionResult PhaseFourOfferTransport(SectorId origin, SectorId destination, int workers, bool migration,
        PhaseFourOccupation occupation = PhaseFourOccupation.Laborer, int reserveCredits = 0)
    {
        if (!Enum.IsDefined(occupation)) return ActionResult.Reject("Choose a valid occupation.");
        if (workers is < 1 or > 20) return ActionResult.Reject("Choose 1–20 workers.");
        if (reserveCredits is < 0 or > 500) return ActionResult.Reject("Reserve 0–500 cr for transport.");
        if (origin == destination) return ActionResult.Reject("Choose two different settlements.");
        if (!PhaseFourInhabited(origin) || !PhaseFourInhabited(destination) || !Supplied(origin) || !Supplied(destination))
            return ActionResult.Reject("Both endpoints must be supplied, inhabited Freehold relays.");
        if (!FindLane(origin, destination, Banner.Freehold, false, out _, out var hops) || hops > 5)
            return ActionResult.Reject("The settlements have no connected lane within five hops.");
        var originSettlement = Settlement(origin);
        var destinationSettlement = Settlement(destination);
        var originRecord = PhaseFourLaborAt(origin);
        var destinationRecord = PhaseFourLaborAt(destination);
        var pendingOut = PhaseFourPendingWorkers(origin, destination, matchDestination: false);
        var pendingIn = PhaseFourPendingWorkers(origin, destination, matchDestination: true);
        if (originSettlement.Population - pendingOut < workers)
            return ActionResult.Reject($"Origin has only {Math.Max(0, originSettlement.Population - pendingOut)} unreserved residents.");
        var idx = (int)occupation;
        if (migration)
        {
            var housing = PhaseFourHousingCapacity(destination);
            if (destinationSettlement.Population + pendingIn + workers > housing)
                return ActionResult.Reject($"Destination housing is full ({destinationSettlement.Population}/{housing}).");
        }
        else
        {
            var jobs = PhaseFourJobsFor(At(destination).Port!);
            var promisedCommute = 0;
            if (State.PhaseFourTransportOffers is { } offers)
                foreach (var offer in offers)
                    if (offer.Active && offer.Destination == destination && !offer.Migration && offer.Occupation == occupation)
                        promisedCommute += offer.Workers;
            var openings = Math.Max(0, jobs[idx] - destinationRecord.Employed[idx] - destinationRecord.CommutersByOccupation[idx] - promisedCommute);
            if (openings < workers)
                return ActionResult.Reject($"Destination has {openings} unfilled {occupation} posts for commuters.");
            var promisedOut = 0;
            if (State.PhaseFourTransportOffers is { } outgoing)
                foreach (var offer in outgoing)
                    if (offer.Active && offer.Origin == origin && !offer.Migration && offer.Occupation == occupation)
                        promisedOut += offer.Workers;
            if (originRecord.Employed[idx] - promisedOut < workers)
                return ActionResult.Reject($"Origin has only {Math.Max(0, originRecord.Employed[idx] - promisedOut)} employed {occupation} to commute.");
        }
        var port = At(origin).Port!;
        var pendingReserve = 0;
        if (State.PhaseFourTransportOffers is { } reserves)
            foreach (var offer in reserves)
                if (offer.Active && offer.Origin == origin) pendingReserve += offer.ReserveCredits;
        if (reserveCredits > 0 && port.Funds - pendingReserve < reserveCredits)
            return ActionResult.Reject($"Origin port cannot reserve {reserveCredits} cr for transport (free {Math.Max(0, port.Funds - pendingReserve)} cr).");
        var created = new PhaseFourTransportOffer
        {
            Id = ++State.PhaseFourNextTransportId, Origin = origin, Destination = destination, Workers = workers,
            Migration = migration, Occupation = occupation, ReserveCredits = reserveCredits, Active = true,
            CreatedTick = State.Tick, ExpiryTick = State.Tick + 120L * TicksPerSecond
        };
        (State.PhaseFourTransportOffers ??= []).Add(created);
        return ActionResult.Accept($"Transport offer {created.Id}: {workers} {occupation} workers {(migration ? "migrating" : "commuting")} " +
            $"from {Catalog.Sector(origin).Name} to {Catalog.Sector(destination).Name}; reserve {reserveCredits} cr. Reserve a crewed ship.");
    }

    public ActionResult PhaseFourReserveTransport(int offerId, ShipId shipId)
    {
        var offer = State.PhaseFourTransportOffers?.Find(o => o.Id == offerId);
        if (offer is null || !offer.Active || offer.ReservedShip is not null)
            return ActionResult.Reject("Select a pending transport offer.");
        if (State.Tick >= offer.ExpiryTick)
        {
            offer.Active = false;
            offer.ClosedTick = State.Tick;
            return ActionResult.Reject("Transport offer expired.");
        }
        if (!PhaseFourInhabited(offer.Origin) || !PhaseFourInhabited(offer.Destination))
        {
            offer.Active = false;
            offer.ClosedTick = State.Tick;
            return ActionResult.Reject("An endpoint is no longer an inhabited relay.");
        }
        if (Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Reserve a crewed Freehold transport ship.");
        if (ship.Id == State.Flagship) return ActionResult.Reject("Reserve a crewed transport ship, not the flagship.");
        if (ship.TransitSeconds != 0 || ship.Sector != offer.Origin)
            return ActionResult.Reject($"The transport must be at {Catalog.Sector(offer.Origin).Name}.");
        if (ship.Crew < ship.RequiredCrew) return ActionResult.Reject("Crew the transport before reserving it.");
        if (ship.Capacity - ship.Cargo.Total < offer.Workers)
            return ActionResult.Reject($"Transport hold needs {offer.Workers} t free.");
        if (!FindLane(offer.Origin, offer.Destination, Banner.Freehold, false, out _, out var hops) || hops > ship.Fuel)
            return ActionResult.Reject("Transport lacks fuel or a lane to the destination.");
        if ((State.PhaseFourTransportOffers ?? []).Any(o => o.Active && o.Id != offer.Id && o.ReservedShip == ship.Id))
            return ActionResult.Reject("That ship already has a transport reservation.");
        offer.ReservedShip = shipId;
        offer.ReservedTick = State.Tick;
        return ActionResult.Accept($"{ship.Name} reserved for transport offer {offer.Id} ({offer.Workers} workers to {Catalog.Sector(offer.Destination).Name}).");
    }

    public ActionResult PhaseFourDeliverTransport(int offerId)
    {
        var offer = State.PhaseFourTransportOffers?.Find(o => o.Id == offerId);
        if (offer is null || !offer.Active || offer.ReservedShip is not { } shipId)
            return ActionResult.Reject("Select a reserved transport offer.");
        if (State.Tick >= offer.ExpiryTick)
        {
            offer.Active = false;
            offer.ClosedTick = State.Tick;
            return ActionResult.Reject("Transport offer expired before delivery.");
        }
        if (Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("The reserved transport is no longer available.");
        if (ship.TransitSeconds != 0 || ship.Sector != offer.Destination)
            return ActionResult.Reject($"Bring the reserved transport to {Catalog.Sector(offer.Destination).Name} to land the workers.");
        if (ship.Crew < ship.RequiredCrew) return ActionResult.Reject("The transport crew is incomplete.");
        if (ship.Capacity - ship.Cargo.Total < offer.Workers)
            return ActionResult.Reject("The transport hold no longer has room for the workers.");
        if (ship.Fuel < 1) return ActionResult.Reject("The transport has no fuel for the run.");
        if (!PhaseFourInhabited(offer.Origin) || !PhaseFourInhabited(offer.Destination))
            return ActionResult.Reject("Both endpoints must remain inhabited Freehold relays.");
        var originPort = At(offer.Origin).Port!;
        if (offer.ReserveCredits > originPort.Funds)
            return ActionResult.Reject($"Origin port cannot fund the {offer.ReserveCredits} cr transport reserve.");
        var originSettlement = Settlement(offer.Origin);
        var destinationSettlement = Settlement(offer.Destination);
        var originRecord = PhaseFourLaborAt(offer.Origin);
        var destinationRecord = PhaseFourLaborAt(offer.Destination);
        var idx = (int)offer.Occupation;
        if (offer.Migration)
        {
            if (originSettlement.Population < offer.Workers)
                return ActionResult.Reject("Origin no longer has the residents to move.");
            if (destinationSettlement.Population + offer.Workers > PhaseFourHousingCapacity(offer.Destination))
                return ActionResult.Reject("Destination housing is now full.");
            originSettlement.Population -= offer.Workers;
            destinationSettlement.Population += offer.Workers;
            var remaining = originRecord.Employed.Sum();
            for (var i = 3; i >= 0 && remaining > originSettlement.Population; i--)
            {
                var trim = Math.Min(originRecord.Employed[i], remaining - originSettlement.Population);
                originRecord.Employed[i] -= trim;
                remaining -= trim;
            }
        }
        else
        {
            if (originRecord.Employed[idx] < offer.Workers)
                return ActionResult.Reject($"Origin no longer has {offer.Workers} employed {offer.Occupation} to commute.");
            var jobs = PhaseFourJobsFor(At(offer.Destination).Port!);
            var openings = Math.Max(0, jobs[idx] - destinationRecord.Employed[idx] - destinationRecord.CommutersByOccupation[idx]);
            if (openings < offer.Workers) return ActionResult.Reject("Destination no longer has the unfilled posts for these commuters.");
            originRecord.Employed[idx] -= offer.Workers;
            destinationRecord.CommutersByOccupation[idx] += offer.Workers;
        }
        ship.Fuel -= 1;
        if (offer.ReserveCredits > 0)
        {
            var fare = offer.ReserveCredits;
            originPort.Funds -= fare;
            Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + fare);
            RecordEconomy(EconomyEntryKind.Services, offer.Origin, Banner.Freehold, EconomyAccount.Exchange, EconomyAccount.Faction, fare);
        }
        offer.Active = false;
        offer.Delivered = true;
        offer.ClosedTick = State.Tick;
        PhaseFourSyncSettlementTotals(offer.Origin);
        PhaseFourSyncSettlementTotals(offer.Destination);
        var label = offer.Migration ? "migrated" : "commute";
        PhaseFourLogStation(offer.Origin, "transport-out", $"{offer.Workers} {offer.Occupation} workers {label} to {Catalog.Sector(offer.Destination).Name}");
        PhaseFourLogStation(offer.Destination, "transport-in", $"{offer.Workers} {offer.Occupation} workers {label} from {Catalog.Sector(offer.Origin).Name}");
        PhaseFourMemory(offer.Destination, "Civilian Labor", $"{offer.Workers} {offer.Occupation} workers arrived from {Catalog.Sector(offer.Origin).Name}", 1,
            $"pf:transport:{offer.Id}:dest");
        PhaseFourMemory(offer.Origin, "Civilian Labor", $"{offer.Workers} {offer.Occupation} workers left for {Catalog.Sector(offer.Destination).Name}",
            offer.Migration ? -1 : 0, $"pf:transport:{offer.Id}:origin");
        EmitFact(SettlementFactKind.PersonnelChanged, $"transport:{offer.Id}", $"pf:transport:{offer.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: offer.Destination.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: offer.Workers, cost: offer.ReserveCredits, ship: ship.Id, origin: offer.Origin, destination: offer.Destination,
            detail: $"kind={(offer.Migration ? "migration" : "commute")};occupation={offer.Occupation};workers={offer.Workers}");
        return ActionResult.Accept($"{offer.Workers} {offer.Occupation} workers {label} from {Catalog.Sector(offer.Origin).Name} " +
            $"to {Catalog.Sector(offer.Destination).Name}; fare {offer.ReserveCredits} cr; {ship.Name} spent 1 fuel.");
    }

    public ActionResult PhaseFourCancelTransport(int offerId)
    {
        var offer = State.PhaseFourTransportOffers?.Find(o => o.Id == offerId);
        if (offer is null || !offer.Active) return ActionResult.Reject("Select an active transport offer.");
        offer.Active = false;
        offer.ClosedTick = State.Tick;
        return ActionResult.Accept($"Transport offer {offer.Id} cancelled; reserved seats released.");
    }

    private void PhaseFourExpireTransport()
    {
        if (State.PhaseFourTransportOffers is not { } offers) return;
        foreach (var offer in offers)
        {
            if (!offer.Active) continue;
            if (State.Tick < offer.ExpiryTick && PhaseFourInhabited(offer.Origin) && PhaseFourInhabited(offer.Destination)) continue;
            offer.Active = false;
            offer.ClosedTick = State.Tick;
        }
    }

    public IReadOnlyList<PhaseFourStationHistoryEntry> PhaseFourStationHistory(SectorId sector) =>
        (State.PhaseFourStationHistory ?? []).Where(e => e.Sector == sector)
            .OrderBy(e => e.Tick).ThenBy(e => e.Kind, StringComparer.Ordinal).ToList();

    private void PhaseFourClearUninhabited(SectorId sector)
    {
        if (State.Settlements?.Find(s => s.Sector == sector) is { } existing)
        {
            existing.Population = 0;
            existing.Jobs = 0;
            existing.Employed = 0;
            existing.SkilledLabor = 0;
            existing.EssentialCover = 0;
        }
        if (State.PhaseFourLabor?.Find(l => l.Sector == sector) is { } labor)
        {
            labor.Jobs = new int[4];
            labor.Employed = new int[4];
            labor.CommutersByOccupation = new int[4];
            labor.Housing = 0;
            labor.ThroughputPercent = 0;
            labor.TargetThroughputPercent = 0;
            labor.LastTick = State.Tick;
        }
    }

    private void StepPhaseFourLabor()
    {
        if (State.PhaseFourLastLaborTick > 0 && State.Tick < State.PhaseFourLastLaborTick + PhaseFourLaborIntervalTicks) return;
        State.PhaseFourLastLaborTick = State.Tick;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold } port)
            {
                PhaseFourClearUninhabited(sector.Id);
                continue;
            }
            var inhabited = port.Level >= 1 && port.Has(Facility.Relay);
            if (!inhabited)
            {
                PhaseFourClearUninhabited(sector.Id);
                continue;
            }
            var record = PhaseFourLaborAt(sector.Id);
            var settlement = Settlement(sector.Id);
            var housing = PhaseFourHousingCapacity(sector.Id);
            record.Housing = housing;
            if (settlement.Population == 0) settlement.Population = Math.Min(housing, 20 + port.Level * 16);
            if (settlement.Population > housing) settlement.Population = housing;
            var jobs = PhaseFourJobsFor(port);
            record.Jobs = jobs;
            for (var i = 0; i < 4; i++)
            {
                record.Employed[i] = Math.Clamp(record.Employed[i], 0, jobs[i]);
                record.CommutersByOccupation[i] = Math.Clamp(record.CommutersByOccupation[i], 0, Math.Max(0, jobs[i] - record.Employed[i]));
            }
            var total = record.Employed.Sum();
            for (var i = 3; i >= 0 && total > settlement.Population; i--)
            {
                var trim = Math.Min(record.Employed[i], total - settlement.Population);
                record.Employed[i] -= trim;
                total -= trim;
            }
            for (var i = 0; i < 4; i++)
                record.CommutersByOccupation[i] = Math.Min(record.CommutersByOccupation[i], Math.Max(0, jobs[i] - record.Employed[i]));
            settlement.Jobs = jobs.Sum();
            settlement.Employed = Math.Min(settlement.Population, Math.Min(settlement.Jobs, total));
            settlement.SkilledLabor = Math.Min(settlement.Population, Math.Max(settlement.SkilledLabor, settlement.Employed));
            var filled = total + record.CommutersByOccupation.Sum();
            var unfilled = Math.Max(0, settlement.Jobs - filled);
            var target = Math.Clamp(100 - Math.Min(60, unfilled * 7) - (Supplied(sector.Id) ? 0 : 20), 0, 100);
            record.TargetThroughputPercent = target;
            if (record.ThroughputPercent < target)
                record.ThroughputPercent = Math.Min(target, record.ThroughputPercent + PhaseFourThroughputRecoveryPerStep);
            else if (record.ThroughputPercent > target)
                record.ThroughputPercent = Math.Max(target, record.ThroughputPercent - PhaseFourThroughputDeclinePerStep);
            record.LastTick = State.Tick;
            if (!Supplied(sector.Id))
                PhaseFourMemory(sector.Id, "Civilian Shortage", $"Essential supply interrupted at {Catalog.Sector(sector.Id).Name}", -1,
                    $"pf:supply:{sector.Id.Value}:{State.Tick}");
        }
        PhaseFourExpireTransport();
    }

    // ---- 4B bounded rolling dependence -------------------------------------------------------

    private PhaseFourDependenceEntry PhaseFourDependenceEntryFor(Banner buyer, Banner seller, Material material)
    {
        var list = State.PhaseFourDependence ??= [];
        var entry = list.Find(e => e.Buyer == buyer && e.Seller == seller && e.Material == material);
        if (entry is null)
        {
            entry = new PhaseFourDependenceEntry { Buyer = buyer, Seller = seller, Material = material };
            list.Add(entry);
        }
        entry.Buckets ??= [];
        return entry;
    }

    private int PhaseFourReserveTons(Banner buyer, Material material)
    {
        var total = 0;
        foreach (var sector in State.Sectors)
            if (sector.Port is { } port && port.Owner == buyer)
                total += Math.Max(0, port.Stock[material]);
        return Math.Min(60, total);
    }

    private int PhaseFourLocalProduction(Banner buyer, Material material)
    {
        if (material is not (Material.Alloy or Material.Cells)) return 0;
        var lines = 0;
        foreach (var sector in State.Sectors)
            if (sector.Port is { } port && port.Owner == buyer && port.Has(Facility.Refinery) && port.Integrity > 0)
                lines += 2;
        return Math.Min(20, lines);
    }

    private SectorId? PhaseFourBuyerHome(Banner buyer)
    {
        SectorId? first = null;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { } port || port.Owner != buyer) continue;
            if (port.Has(Facility.Shipyard)) return sector.Id;
            first ??= sector.Id;
        }
        return first;
    }

    private int PhaseFourAlternatives(Banner buyer, Banner seller, Material material, out int replacementSeconds)
    {
        replacementSeconds = 999;
        var home = PhaseFourBuyerHome(buyer);
        if (home is null) return 0;
        var suppliers = new HashSet<Banner>();
        var bestHops = int.MaxValue;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { } port || port.Owner == buyer || port.Owner == seller) continue;
            if (Between(buyer, port.Owner) == Relation.War) continue;
            if (port.Stock[material] + port.MarketStock[material] <= 0) continue;
            if (!FindLane(home.Value, sector.Id, buyer, false, out _, out var hops) || hops > 5) continue;
            suppliers.Add(port.Owner);
            if (hops < bestHops) bestHops = hops;
        }
        if (bestHops != int.MaxValue) replacementSeconds = bestHops * 20;
        return suppliers.Count;
    }

    private PhaseFourDependenceAction[] PhaseFourResponseCandidates(int leverage)
    {
        if (leverage >= 75)
            return [PhaseFourDependenceAction.ContestedExpansion, PhaseFourDependenceAction.Protect,
                PhaseFourDependenceAction.Diversify, PhaseFourDependenceAction.Stockpile, PhaseFourDependenceAction.Bargain];
        if (leverage >= 45)
            return [PhaseFourDependenceAction.Protect, PhaseFourDependenceAction.Diversify,
                PhaseFourDependenceAction.Stockpile, PhaseFourDependenceAction.Bargain];
        if (leverage >= 25)
            return [PhaseFourDependenceAction.Diversify, PhaseFourDependenceAction.Stockpile, PhaseFourDependenceAction.Bargain];
        if (leverage >= 15)
            return [PhaseFourDependenceAction.Stockpile, PhaseFourDependenceAction.Bargain];
        return [];
    }

    private bool PhaseFourApplyRivalAction(PhaseFourDependenceEntry entry, PhaseFourDependenceAction action, out string reason)
    {
        reason = "";
        var buyer = entry.Buyer;
        var material = entry.Material;
        var faction = Of(buyer);
        switch (action)
        {
            case PhaseFourDependenceAction.Diversify:
            {
                var yard = State.Sectors.FirstOrDefault(s => s.Port is { } p && p.Owner == buyer &&
                    p.Has(Facility.Shipyard) && p.Build is null && s.HostileSeconds == 0);
                if (yard is null) { reason = "no free yard"; return false; }
                var spec = Catalog.Ship(Hull.Hauler);
                if (faction.Credits < spec.Price) { reason = $"treasury {faction.Credits} cr is short of {spec.Price} cr"; return false; }
                if (!yard.Port!.Stock.Covers(spec.Materials)) { reason = "yard materials are short"; return false; }
                var result = QueueYardHull(buyer, Hull.Hauler, yard.Id);
                if (!result.Ok) { reason = result.Message; return false; }
                reason = $"Queued an alternative hauler at {Catalog.Sector(yard.Id).Name} for {spec.Price} cr";
                return true;
            }
            case PhaseFourDependenceAction.Stockpile:
            {
                var chosen = State.Sectors.Where(s => s.Port is { } p && p.Owner == buyer &&
                        p.MarketStock[material] > 0 && AvailableCapacity(s.Id, false) > 0)
                    .OrderByDescending(s => s.Port!.MarketStock[material]).ThenBy(s => s.Id.Value).FirstOrDefault();
                if (chosen is null) { reason = "no public stock to move into reserve"; return false; }
                var port = chosen.Port!;
                var quantity = Math.Min(4, Math.Min(port.MarketStock[material], AvailableCapacity(chosen.Id, false)));
                if (quantity <= 0) { reason = "depot reserve is full"; return false; }
                port.MarketStock = port.MarketStock.Add(material, -quantity);
                port.Stock = port.Stock.Add(material, quantity);
                RecordStockFlow(port, material, StockPool.Exchange, -quantity);
                RecordStockFlow(port, material, StockPool.Depot, quantity);
                RecordEconomy(EconomyEntryKind.DepotTransfer, chosen.Id, buyer, EconomyAccount.Exchange, EconomyAccount.Depot,
                    material: material, units: quantity);
                reason = $"Moved {quantity} t {material} from its exchange into protected depot reserve at {Catalog.Sector(chosen.Id).Name}";
                return true;
            }
            case PhaseFourDependenceAction.Protect:
            {
                var chosen = State.Sectors.Where(s => s.Port is { } p && p.Owner == buyer && !p.Has(Facility.Battery) &&
                        p.Integrity > 0 && s.HostileSeconds == 0 && !IsCorridorContested(s.Id))
                    .OrderByDescending(s => s.Port!.Has(Facility.Shipyard)).ThenBy(s => s.Id.Value).FirstOrDefault();
                if (chosen is null) { reason = "every owned port already has a battery"; return false; }
                var port = chosen.Port!;
                var cell = Catalog.Station(Facility.Battery);
                var price = FacilityBuildPrice(chosen.Id, Facility.Battery);
                if (faction.Credits < price) { reason = $"treasury {faction.Credits} cr is short of {price} cr"; return false; }
                if (!port.Stock.Covers(cell.Cost)) { reason = "depot materials are short"; return false; }
                var result = Build(buyer, chosen.Id, Facility.Battery);
                if (!result.Ok) { reason = result.Message; return false; }
                reason = $"Built a protective battery at {Catalog.Sector(chosen.Id).Name} for {price} cr";
                return true;
            }
            case PhaseFourDependenceAction.Bargain:
            {
                if (Between(Banner.Freehold, buyer) == Relation.War) { reason = "at war with Freehold; no bargaining channel"; return false; }
                if (StandingWith(buyer) >= MaximumStanding) { reason = "standing is already at maximum"; return false; }
                AdjustStanding(buyer, 3, "Bargained supply terms");
                reason = $"Bargained terms with Freehold; standing now {StandingWith(buyer):+0;-0;0}";
                return true;
            }
            case PhaseFourDependenceAction.ContestedExpansion:
            {
                var home = PhaseFourBuyerHome(buyer);
                if (home is null) { reason = "no owned yard"; return false; }
                var homeSector = At(home.Value);
                if (homeSector.Port is not { } homePort) { reason = "no owned port"; return false; }
                var kit = Catalog.Station(Facility.Relay).Cost + new Load(Cells: 3);
                if (!QueueFounding(buyer, home.Value, homePort, kit))
                {
                    reason = "founding infeasible (treasury, kit, founder or route)";
                    return false;
                }
                reason = $"Queued a competing frontier anchor from {Catalog.Sector(home.Value).Name}";
                return true;
            }
            default:
                reason = "no response chosen";
                return false;
        }
    }

    private void PhaseFourRecordDependenceReaction(PhaseFourDependenceEntry entry, PhaseFourDependenceAction requested,
        PhaseFourDependenceAction previous, bool applied, string reason)
    {
        var list = State.PhaseFourDependenceReactions ??= [];
        list.Add(new PhaseFourDependenceReaction
        {
            Buyer = entry.Buyer, Material = entry.Material, Action = requested, Previous = previous,
            Tick = State.Tick, Applied = applied, Reason = PhaseFourTrim(reason, 160)
        });
        while (list.Count > 64) list.RemoveAt(0);
    }

    private void PhaseFourReactToDependence(PhaseFourDependenceEntry entry)
    {
        if (entry.LastActionTick > 0 && State.Tick < entry.LastActionTick + PhaseFourDependenceActionIntervalTicks) return;
        var failures = new List<string>();
        var candidates = PhaseFourResponseCandidates(entry.LeveragePercent);
        foreach (var candidate in candidates)
        {
            if (PhaseFourApplyRivalAction(entry, candidate, out var appliedReason))
            {
                PhaseFourCommitDependenceAction(entry, candidate, appliedReason, applied: true);
                return;
            }
            failures.Add($"{candidate}: {appliedReason}");
        }
        var summary = candidates.Length == 0
            ? $"Bounded exposure {entry.LeveragePercent}% is below the response threshold."
            : "No feasible response (" + string.Join("; ", failures) + ")";
        PhaseFourCommitDependenceAction(entry, PhaseFourDependenceAction.None, summary, applied: false);
    }

    private void PhaseFourCommitDependenceAction(PhaseFourDependenceEntry entry, PhaseFourDependenceAction next,
        string reason, bool applied)
    {
        var previous = entry.Action;
        if (next != previous && previous != PhaseFourDependenceAction.None &&
            State.Tick < entry.LastReversalTick + PhaseFourDependenceReversalCooldownTicks)
        {
            var remaining = (int)Math.Ceiling((entry.LastReversalTick + PhaseFourDependenceReversalCooldownTicks - State.Tick) / (double)TicksPerSecond);
            var deferred = $"Reversal to {next} deferred by cooldown ({remaining}s); keeping {previous}.";
            entry.Reason = deferred;
            PhaseFourRecordDependenceReaction(entry, next, previous, false, deferred);
            return;
        }
        if (next != previous)
        {
            entry.PreviousAction = previous;
            entry.LastReversalTick = State.Tick;
        }
        entry.Action = next;
        entry.LastActionTick = State.Tick;
        entry.Reason = PhaseFourTrim(reason, 200);
        if (applied) entry.AppliedActions++;
        PhaseFourRecordDependenceReaction(entry, next, previous, applied, reason);
    }

    private void StepPhaseFourDependence()
    {
        if (State.PhaseFourLastDependenceTick > 0 &&
            State.Tick < State.PhaseFourLastDependenceTick + PhaseFourDependenceIntervalTicks) return;
        State.PhaseFourLastDependenceTick = State.Tick;
        var cutoff = State.Tick - PhaseFourDependenceWindowTicks;
        foreach (var row in State.Dependence ?? [])
        {
            if (row is null) continue;
            var entry = PhaseFourDependenceEntryFor(row.Buyer, row.Seller, row.Material);
            var deltaTons = Math.Max(0, row.Tons - entry.LastTotalTons);
            var deltaShipments = Math.Max(0, row.Shipments - entry.LastTotalShipments);
            entry.LastTotalTons = row.Tons;
            entry.LastTotalShipments = row.Shipments;
            if (deltaTons > 0 || deltaShipments > 0)
                entry.Buckets.Add(new PhaseFourDependenceBucket { Tick = State.Tick, Tons = deltaTons, Shipments = deltaShipments });
            entry.Buckets.RemoveAll(b => b.Tick < cutoff);
            entry.WindowTons = entry.Buckets.Sum(b => b.Tons);
            entry.WindowShipments = entry.Buckets.Sum(b => b.Shipments);
        }
        var entries = State.PhaseFourDependence ?? [];
        foreach (var entry in entries)
        {
            entry.Buckets.RemoveAll(b => b.Tick < cutoff);
            entry.WindowTons = entry.Buckets.Sum(b => b.Tons);
            entry.WindowShipments = entry.Buckets.Sum(b => b.Shipments);
        }
        var groups = entries.Where(e => e.WindowTons > 0)
            .GroupBy(e => (e.Buyer, e.Material))
            .OrderBy(g => g.Key.Buyer).ThenBy(g => g.Key.Material).ToList();
        foreach (var group in groups)
        {
            var total = group.Sum(e => e.WindowTons);
            if (total <= 0) continue;
            foreach (var entry in group)
            {
                var share = entry.WindowTons * 100 / Math.Max(1, total);
                var reserves = PhaseFourReserveTons(entry.Buyer, entry.Material);
                var local = PhaseFourLocalProduction(entry.Buyer, entry.Material);
                var alternatives = PhaseFourAlternatives(entry.Buyer, entry.Seller, entry.Material, out var replacementSeconds);
                var leverage = Math.Clamp(share - Math.Min(25, reserves / 4) - Math.Min(25, local * 5) -
                    Math.Min(30, alternatives * 10), 0, 100);
                entry.SharePercent = share;
                entry.LeveragePercent = leverage;
                entry.ReserveTons = reserves;
                entry.LocalProduction = local;
                entry.Alternatives = alternatives;
                entry.ReplacementSeconds = replacementSeconds;
                entry.ConfidencePercent = Math.Clamp(Math.Min(100, entry.WindowShipments * 15 + entry.Samples * 5), 0, 100);
                if (entry.Samples == 0)
                {
                    entry.MinLeveragePercent = leverage;
                    entry.MaxLeveragePercent = leverage;
                }
                entry.MinLeveragePercent = Math.Min(entry.MinLeveragePercent, leverage);
                entry.MaxLeveragePercent = Math.Max(entry.MaxLeveragePercent, leverage);
                entry.Samples = Math.Min(1000, entry.Samples + 1);
                entry.LastObservedTick = State.Tick;
                if (entry.Buyer != Banner.Freehold)
                    PhaseFourReactToDependence(entry);
            }
        }
    }

    public PhaseFourDependenceSummary PhaseFourDependenceReport(Banner buyer, Material material)
    {
        var entries = (State.PhaseFourDependence ?? []).Where(e => e.Buyer == buyer && e.Material == material && e.WindowTons > 0)
            .OrderByDescending(e => e.WindowTons).ThenBy(e => e.Seller).ToList();
        if (entries.Count == 0)
            return new(buyer, Banner.Freehold, material, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 999,
                PhaseFourDependenceAction.None, "No settled trade observed in the rolling window.");
        var top = entries[0];
        var total = entries.Sum(e => e.WindowTons);
        var share = top.WindowTons * 100 / Math.Max(1, total);
        var action = top.Action != PhaseFourDependenceAction.None ? top.Action :
            top.LeveragePercent >= 45 ? PhaseFourDependenceAction.Diversify :
            top.LeveragePercent >= 25 ? PhaseFourDependenceAction.Stockpile : PhaseFourDependenceAction.None;
        var reason = top.Reason ?? (top.ConfidencePercent < 40
            ? "Tiny sample: gather more settled imports before acting."
            : top.LeveragePercent >= 45 ? "High bounded dependence: diversify supply, stockpile or negotiate access."
            : top.LeveragePercent >= 25 ? "Moderate dependence: stockpile reserves and maintain alternatives."
            : "Bounded exposure below response threshold.");
        return new(buyer, top.Seller, material, top.WindowTons, top.WindowShipments, share, top.LeveragePercent,
            top.MinLeveragePercent, top.MaxLeveragePercent, top.ConfidencePercent, top.ReserveTons,
            top.LocalProduction, top.Alternatives, top.ReplacementSeconds, action, reason);
    }

    // ---- 4C comprehensive treaty clauses -----------------------------------------------------

    private List<PhaseFourTreatyRecord> PhaseFourTreatyList() => State.PhaseFourTreaties ??= [];

    public PhaseFourTreatyRecord? PhaseFourTreaty(int id) => State.PhaseFourTreaties?.Find(t => t.Id == id);

    private int PhaseFourMirrorEmbargo(PhaseFourTreatyRecord treaty, Material material)
    {
        var legacy = new TreatyRecord
        {
            Id = ++State.NextTreatyId, Counterparty = treaty.Counterparty, Kind = TreatyKind.Embargo,
            Material = material, Quota = 0, Fee = 0, StartTick = treaty.StartTick, EndTick = treaty.EndTick,
            Active = true, Witness = treaty.Witness, Note = $"phase4 mirror of treaty {treaty.Id}"
        };
        (State.Treaties ??= []).Add(legacy);
        return legacy.Id;
    }

    private void PhaseFourCloseLegacyMirror(PhaseFourTreatyRecord treaty)
    {
        if (treaty.MirroredTreatyId <= 0) return;
        if (State.Treaties?.Find(t => t.Id == treaty.MirroredTreatyId) is { } legacy)
        {
            legacy.Active = false;
            legacy.Note = $"phase4 treaty {treaty.Id} {treaty.Status.ToString().ToLowerInvariant()}";
        }
        treaty.MirroredTreatyId = 0;
    }

    public PhaseFourTreatyPreview PhaseFourPreviewTreaty(PhaseFourTreatyProposal proposal)
    {
        var conflicts = new List<string>();
        string? blocker = null;
        if (!Enum.IsDefined(proposal.Kind) || !Enum.IsDefined(proposal.Counterparty) || proposal.Counterparty == Banner.Freehold)
            return new(false, 0, proposal.DurationSeconds, "Choose a foreign house and a valid treaty kind.", "");
        if (proposal.Material is { } mat && !Enum.IsDefined(mat))
            return new(false, proposal.Fee, proposal.DurationSeconds, "Choose a valid treaty material.", "");
        if (proposal.Kind is TreatyKind.Embargo or TreatyKind.TradeQuota && proposal.Material is null)
            block(ref blocker, $"{proposal.Kind} needs a named material.");
        if (proposal.Kind == TreatyKind.TradeQuota && proposal.Quota < 1)
            block(ref blocker, "A trade quota needs at least 1 tonne.");
        if (proposal.Kind != TreatyKind.TradeQuota && proposal.Quota != 0)
            block(ref blocker, $"{proposal.Kind} proposals take quota 0.");
        if (proposal.Quota < 0 || proposal.Quota > 500) block(ref blocker, "Quota must be between 0 and 500.");
        if (proposal.Fee is < 0 or > 10000) block(ref blocker, "Fee must be between 0 and 10000 cr.");
        if (proposal.Funding is < 0 or > 5000) block(ref blocker, "Funding must be between 0 and 5000 cr.");
        if (proposal.DurationSeconds is < 10 or > 600) block(ref blocker, "Duration must be 10–600 s.");
        if (proposal.CureSeconds is < 10 or > 300) block(ref blocker, "Cure period must be 10–300 s.");
        if (proposal.PenaltyCredits is < 0 or > 5000) block(ref blocker, "Penalty must be 0–5000 cr.");
        if (proposal.ExitPenalty is < 0 or > 5000) block(ref blocker, "Exit penalty must be 0–5000 cr.");
        if (proposal.Witness is { } witness && (witness == Banner.Freehold || witness == proposal.Counterparty || !Enum.IsDefined(witness)))
            block(ref blocker, "A witness must be a different foreign house.");
        if (Between(Banner.Freehold, proposal.Counterparty) == Relation.War)
            block(ref blocker, "Cannot sign treaties while at war.");
        if (StandingWith(proposal.Counterparty) <= StandingEmbargo)
            block(ref blocker, "Counterparty is under embargo; recover standing first.");
        if (proposal.Witness is { } w2 && (Between(Banner.Freehold, w2) == Relation.War ||
            Between(w2, proposal.Counterparty) == Relation.War || StandingWith(w2) <= StandingEmbargo))
            block(ref blocker, "Witness is at war with a party or under embargo.");

        foreach (var existing in PhaseFourTreatyList())
        {
            if (existing.Status is PhaseFourTreatyStatus.Breached or PhaseFourTreatyStatus.Active &&
                State.Tick < existing.EndTick)
            {
                if (existing.Counterparty == proposal.Counterparty && existing.Kind == proposal.Kind &&
                    existing.Material == proposal.Material)
                    conflicts.Add($"matching {existing.Kind} treaty {existing.Id} is already active");
                if (proposal.Kind == TreatyKind.Embargo &&
                    existing.Kind is TreatyKind.TradeQuota or TreatyKind.JointProject or TreatyKind.Access &&
                    (existing.Material is null || proposal.Material is null || existing.Material == proposal.Material))
                    conflicts.Add($"embargo conflicts with active {existing.Kind} treaty {existing.Id}");
                if (proposal.Kind is TreatyKind.TradeQuota or TreatyKind.JointProject or TreatyKind.Access &&
                    existing.Kind == TreatyKind.Embargo &&
                    (existing.Material is null || proposal.Material is null || existing.Material == proposal.Material))
                    conflicts.Add($"{proposal.Kind} conflicts with active embargo treaty {existing.Id}");
                if (proposal.Kind == TreatyKind.Access && existing.Kind == TreatyKind.Access)
                    conflicts.Add($"an access treaty {existing.Id} is already active with this house");
            }
        }
        foreach (var legacy in State.Treaties ?? [])
        {
            if (!legacy.Active || legacy.Breached || State.Tick >= legacy.EndTick || legacy.Counterparty != proposal.Counterparty) continue;
            if (legacy.Kind == proposal.Kind && legacy.Material == proposal.Material)
                conflicts.Add($"legacy {legacy.Kind} treaty {legacy.Id} is already active");
            if (proposal.Kind == TreatyKind.Embargo && legacy.Kind != TreatyKind.Embargo &&
                (legacy.Material is null || proposal.Material is null || legacy.Material == proposal.Material))
                conflicts.Add($"embargo conflicts with legacy {legacy.Kind} treaty {legacy.Id}");
        }
        if (blocker is null && conflicts.Count > 0) blocker = "Incompatible with existing agreements: " + string.Join("; ", conflicts) + ".";
        return new(blocker is null, proposal.Fee, proposal.DurationSeconds, blocker,
            conflicts.Count == 0 ? "None" : string.Join("; ", conflicts));

        static void block(ref string? current, string message) => current ??= message;
    }

    public ActionResult PhaseFourSignTreaty(PhaseFourTreatyProposal proposal)
    {
        var preview = PhaseFourPreviewTreaty(proposal);
        if (!preview.Compatible || preview.Blocker is { } blocker)
            return ActionResult.Reject(preview.Blocker ?? "Proposal is incompatible with active agreements.");
        var upfront = proposal.Fee + proposal.Funding;
        if (Credits < upfront)
            return ActionResult.Reject($"Treaty needs {upfront:N0} cr upfront (fee {proposal.Fee:N0}, funding {proposal.Funding:N0}); have {Credits:N0} cr.");
        var freehold = Of(Banner.Freehold);
        if (proposal.Fee > 0)
        {
            freehold.Credits -= proposal.Fee;
            PayCivic(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, proposal.Fee);
        }
        if (proposal.Funding > 0)
        {
            freehold.Credits -= proposal.Funding;
            var partner = Of(proposal.Counterparty);
            partner.Credits = checked(partner.Credits + proposal.Funding);
            RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
                EconomyAccount.Faction, proposal.Funding);
        }
        var baseline = State.Facts?.NextFactId ?? 0;
        var treaty = new PhaseFourTreatyRecord
        {
            Id = ++State.PhaseFourNextTreatyId, Counterparty = proposal.Counterparty, Kind = proposal.Kind,
            Material = proposal.Material, Quota = proposal.Quota, Fee = proposal.Fee, Funding = proposal.Funding,
            StartTick = State.Tick, EndTick = State.Tick + proposal.DurationSeconds * PhaseFourTicksPerSecond,
            Witness = proposal.Witness, CureSeconds = proposal.CureSeconds, PenaltyCredits = proposal.PenaltyCredits,
            ExitPenalty = proposal.ExitPenalty, SurvivingPenalty = proposal.SurvivingPenalty,
            ExclusiveAccess = proposal.ExclusiveAccess, Status = PhaseFourTreatyStatus.Active,
            BaselineFactId = baseline, LastFactId = baseline, Revision = 1,
            Reason = $"Signed for {proposal.DurationSeconds}s; cure {proposal.CureSeconds}s; penalty {proposal.PenaltyCredits} cr; exit {proposal.ExitPenalty} cr."
        };
        if (proposal.Kind == TreatyKind.Embargo && proposal.Material is { } embargoed)
            treaty.MirroredTreatyId = PhaseFourMirrorEmbargo(treaty, embargoed);
        PhaseFourTreatyList().Add(treaty);
        EmitFact(SettlementFactKind.AgreementChanged, $"p4treaty:{treaty.Id}", $"p4treaty:{treaty.Id}:signed:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: Banner.Freehold,
            quantity: treaty.Quota, cost: upfront,
            detail: PhaseFourTrim($"kind={treaty.Kind};material={treaty.Material};witness={treaty.Witness};cure={treaty.CureSeconds};penalty={treaty.PenaltyCredits};exit={treaty.ExitPenalty};funding={treaty.Funding}", 240));
        if (treaty.Kind == TreatyKind.Access)
            EmitFact(SettlementFactKind.AccessChanged, $"p4treaty:{treaty.Id}", $"p4access:{treaty.Id}:open:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: Banner.Freehold,
                detail: $"exclusive={treaty.ExclusiveAccess};open=true");
        PhaseFourMemory(Catalog.Home, "Agreement", $"Treaty {treaty.Id} ({treaty.Kind}) signed with {Catalog.Faction(treaty.Counterparty).Name}", 1,
            $"pf:treaty:{treaty.Id}:signed");
        return ActionResult.Accept($"Phase 4 treaty {treaty.Id} signed with {Catalog.Faction(treaty.Counterparty).Name}: {treaty.Kind}, " +
            $"quota {treaty.Quota}, duration {proposal.DurationSeconds}s, cure {treaty.CureSeconds}s, penalty {treaty.PenaltyCredits} cr, " +
            $"exit {treaty.ExitPenalty} cr, witness {treaty.Witness?.ToString() ?? "none"}, funding {treaty.Funding} cr.");
    }

    private static long PhaseFourTicksPerSecond => TicksPerSecond;

    private void PhaseFourConsumeTreatyDeliveries(PhaseFourTreatyRecord treaty)
    {
        if (treaty.Kind != TreatyKind.TradeQuota || treaty.Material is not { } material || treaty.Quota <= 0) return;
        if (State.Facts is not { } facts) return;
        foreach (var fact in facts.Recent.OrderBy(f => f.Id))
        {
            if (fact.Id <= treaty.BaselineFactId || fact.Id <= treaty.LastFactId) continue;
            if (fact.Kind != SettlementFactKind.FreightDelivered || fact.Material != material ||
                fact.Beneficiary != Banner.Freehold || fact.Quantity <= 0) continue;
            if (fact.Tick < treaty.StartTick) continue;
            if (fact.Destination is not { } destination || !Valid(destination) || At(destination).Port?.Owner != treaty.Counterparty) continue;
            if (treaty.Delivered >= treaty.Quota) { treaty.LastFactId = fact.Id; continue; }
            var take = Math.Min(fact.Quantity, treaty.Quota - treaty.Delivered);
            treaty.Delivered += take;
            treaty.LastFactId = fact.Id;
            treaty.Revision++;
            if (treaty.Delivered >= treaty.Quota)
            {
                treaty.Reason = $"Quota honored by new deliveries ({treaty.Delivered}/{treaty.Quota} t {material}).";
                break;
            }
        }
    }

    private static int PhaseFourCureCost(PhaseFourTreatyRecord treaty)
    {
        var shortfall = treaty.Kind == TreatyKind.TradeQuota ? Math.Max(0, treaty.Quota - treaty.Delivered) : 0;
        return 20 + shortfall * 4;
    }

    private static int PhaseFourExitCost(PhaseFourTreatyRecord treaty)
    {
        var shortfall = treaty.Kind == TreatyKind.TradeQuota ? Math.Max(0, treaty.Quota - treaty.Delivered) : 0;
        return treaty.ExitPenalty + shortfall * 2;
    }

    private void PhaseFourBeginTreatyBreach(PhaseFourTreatyRecord treaty, string reason)
    {
        treaty.Status = PhaseFourTreatyStatus.Breached;
        treaty.BreachTick = State.Tick;
        treaty.CureUntilTick = State.Tick + (treaty.CureUsed ? 0 : treaty.CureSeconds) * PhaseFourTicksPerSecond;
        treaty.Reason = PhaseFourTrim(reason + (treaty.CureUsed
            ? "; no cure remaining."
            : $"; cure within {treaty.CureSeconds}s ({PhaseFourCureCost(treaty)} cr) or mediate/exit."), 200);
        treaty.Revision++;
        Report($"{Catalog.Faction(treaty.Counterparty).Name}: treaty {treaty.Id} breached ({reason}). Cure in {treaty.CureSeconds}s.", NoticeKind.Alert);
        EmitFact(SettlementFactKind.AgreementChanged, $"p4treaty:{treaty.Id}", $"p4treaty:{treaty.Id}:breach:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: treaty.Counterparty,
            quantity: Math.Max(0, treaty.Quota - treaty.Delivered), detail: PhaseFourTrim($"kind={treaty.Kind};cure={treaty.CureSeconds};reason={reason}", 220));
    }

    private void PhaseFourFailTreaty(PhaseFourTreatyRecord treaty)
    {
        treaty.Status = PhaseFourTreatyStatus.Failed;
        treaty.ClosedTick = State.Tick;
        var owed = Math.Max(0, treaty.PenaltyCredits);
        var paid = Math.Min(owed, Math.Max(0, Credits));
        if (paid > 0)
        {
            Of(Banner.Freehold).Credits -= paid;
            var partner = Of(treaty.Counterparty);
            partner.Credits = checked(partner.Credits + paid);
            RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
                EconomyAccount.Faction, paid);
        }
        var remaining = owed - paid;
        if (remaining > 0) AdjustStanding(treaty.Counterparty, -8, "Treaty penalty shortfall");
        var shortfall = treaty.Kind == TreatyKind.TradeQuota ? Math.Max(0, treaty.Quota - treaty.Delivered) : 0;
        treaty.SurvivingCommitment = remaining > 0
            ? $"Surviving penalty {remaining} cr owed to {Catalog.Faction(treaty.Counterparty).Name}"
            : treaty.SurvivingPenalty && shortfall > 0
                ? $"Surviving quota shortfall {shortfall} t {treaty.Material} owed to {Catalog.Faction(treaty.Counterparty).Name}"
                : null;
        treaty.Reason = PhaseFourTrim($"Quota breach failed after cure: {treaty.Delivered}/{treaty.Quota} t {treaty.Material}; " +
            $"penalty {paid} cr paid" + (remaining > 0 ? $", {remaining} cr surviving" : "") + ".", 200);
        treaty.Revision++;
        PhaseFourCloseLegacyMirror(treaty);
        PhaseFourMemory(Catalog.Home, "Agreement", $"Treaty {treaty.Id} failed; {treaty.Reason}", -2, $"pf:treaty:{treaty.Id}:failed");
        EmitFact(SettlementFactKind.AgreementChanged, $"p4treaty:{treaty.Id}", $"p4treaty:{treaty.Id}:failed:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: treaty.Counterparty,
            quantity: shortfall, cost: paid, detail: PhaseFourTrim($"kind={treaty.Kind};remaining={remaining};surviving={treaty.SurvivingCommitment}", 240));
        EmitFact(SettlementFactKind.AgreementChanged, $"p4treaty:{treaty.Id}", $"p4treaty:{treaty.Id}:closed:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: treaty.Counterparty,
            detail: "status=Failed");
        Report($"Treaty {treaty.Id} failed; penalty {paid} cr paid to {Catalog.Faction(treaty.Counterparty).Name}.", NoticeKind.Alert);
    }

    public ActionResult PhaseFourCureTreaty(int treatyId)
    {
        if (PhaseFourTreaty(treatyId) is not { } treaty) return ActionResult.Reject("Select a treaty.");
        if (treaty.Status != PhaseFourTreatyStatus.Breached)
            return ActionResult.Reject("Only a breached treaty can be cured.");
        if (treaty.CureUsed) return ActionResult.Reject("The cure period was already used; mediate or exit instead.");
        if (State.Tick >= treaty.CureUntilTick && treaty.CureUntilTick > 0)
            return ActionResult.Reject("The cure period has expired.");
        var cost = PhaseFourCureCost(treaty);
        if (Credits < cost) return ActionResult.Reject($"Cure needs {cost:N0} cr; have {Credits:N0} cr.");
        Of(Banner.Freehold).Credits -= cost;
        var partner = Of(treaty.Counterparty);
        partner.Credits = checked(partner.Credits + cost);
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Faction, cost);
        treaty.Status = PhaseFourTreatyStatus.Active;
        treaty.CureUsed = true;
        treaty.BreachTick = 0;
        treaty.EndTick = Math.Max(treaty.EndTick, State.Tick + treaty.CureSeconds * PhaseFourTicksPerSecond);
        treaty.Reason = $"Cured: paid {cost} cr; term extended to {treaty.CureSeconds}s for shortfall delivery.";
        treaty.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"p4treaty:{treaty.Id}", $"p4treaty:{treaty.Id}:cured:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: Banner.Freehold,
            cost: cost, detail: "cured=true");
        return ActionResult.Accept($"Treaty {treaty.Id} cured for {cost} cr; term extended {treaty.CureSeconds}s.");
    }

    public PhaseFourExitQuote PhaseFourExitTreatyQuote(int treatyId)
    {
        if (PhaseFourTreaty(treatyId) is not { } treaty)
            return new(0, "Select a treaty.", "");
        if (treaty.Status is not (PhaseFourTreatyStatus.Active or PhaseFourTreatyStatus.Breached))
            return new(0, "Treaty is already closed.", "");
        var shortfall = treaty.Kind == TreatyKind.TradeQuota ? Math.Max(0, treaty.Quota - treaty.Delivered) : 0;
        var surviving = shortfall > 0
            ? $"Surviving quota shortfall {shortfall} t {treaty.Material} owed to {Catalog.Faction(treaty.Counterparty).Name}"
            : treaty.Kind == TreatyKind.JointProject
                ? "Surviving joint project obligations remain with the named controller"
                : "No surviving delivery obligation";
        return new(PhaseFourExitCost(treaty), null, surviving);
    }

    public ActionResult PhaseFourExitTreaty(int treatyId)
    {
        if (PhaseFourTreaty(treatyId) is not { } treaty) return ActionResult.Reject("Select a treaty.");
        var quote = PhaseFourExitTreatyQuote(treatyId);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (Credits < quote.Cost) return ActionResult.Reject($"Exit needs {quote.Cost:N0} cr; have {Credits:N0} cr.");
        if (quote.Cost > 0)
        {
            Of(Banner.Freehold).Credits -= quote.Cost;
            var partner = Of(treaty.Counterparty);
            partner.Credits = checked(partner.Credits + quote.Cost);
            RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
                EconomyAccount.Faction, quote.Cost);
        }
        treaty.Status = PhaseFourTreatyStatus.Exited;
        treaty.ClosedTick = State.Tick;
        treaty.SurvivingCommitment = quote.SurvivingCommitment;
        treaty.Reason = $"Exited early; paid {quote.Cost} cr exit fee. {quote.SurvivingCommitment}.";
        treaty.Revision++;
        PhaseFourCloseLegacyMirror(treaty);
        if (treaty.Kind == TreatyKind.Access)
            EmitFact(SettlementFactKind.AccessChanged, $"p4treaty:{treaty.Id}", $"p4access:{treaty.Id}:closed:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: Banner.Freehold,
                detail: "open=false;exited=true");
        EmitFact(SettlementFactKind.AgreementChanged, $"p4treaty:{treaty.Id}", $"p4treaty:{treaty.Id}:exited:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: treaty.Counterparty,
            quantity: treaty.Kind == TreatyKind.TradeQuota ? Math.Max(0, treaty.Quota - treaty.Delivered) : 0,
            cost: quote.Cost, detail: PhaseFourTrim($"surviving={quote.SurvivingCommitment}", 220));
        return ActionResult.Accept($"Treaty {treaty.Id} exited for {quote.Cost} cr. {quote.SurvivingCommitment}.");
    }

    public PhaseFourMediationQuote PhaseFourMediationQuoteFor(int treatyId, Banner mediator)
    {
        if (PhaseFourTreaty(treatyId) is not { } treaty)
            return new(0, false, "Select a treaty.");
        if (treaty.Status is not (PhaseFourTreatyStatus.Active or PhaseFourTreatyStatus.Breached))
            return new(0, false, "Only an active or breached treaty can be mediated.");
        if (mediator == Banner.Freehold || !Enum.IsDefined(mediator) || mediator == treaty.Counterparty)
            return new(0, false, "Choose a foreign mediator who is not a signatory.");
        if (Between(Banner.Freehold, mediator) == Relation.War || Between(mediator, treaty.Counterparty) == Relation.War)
            return new(0, false, "The mediator is at war with a signatory.");
        if (StandingWith(mediator) <= StandingEmbargo)
            return new(0, false, "The mediator is under embargo.");
        var shortfall = treaty.Kind == TreatyKind.TradeQuota ? Math.Max(0, treaty.Quota - treaty.Delivered) : 0;
        var midTerm = State.Tick - treaty.StartTick >= Math.Max(1, (treaty.EndTick - treaty.StartTick) / 2);
        var credible = treaty.Status == PhaseFourTreatyStatus.Breached ||
            (treaty.Kind == TreatyKind.TradeQuota && shortfall > 0 && midTerm);
        if (!credible)
            return new(0, false, "No credible tension: the treaty is not breached and any quota shortfall is not yet at mid-term.");
        var fee = 30 + shortfall * 3 + (treaty.Status == PhaseFourTreatyStatus.Breached ? 20 : 0);
        if (Credits < fee)
            return new(fee, true, $"Mediation fee is {fee:N0} cr; have {Credits:N0} cr.");
        return new(fee, true, null);
    }

    public ActionResult PhaseFourMediateTreaty(int treatyId, Banner mediator)
    {
        if (PhaseFourTreaty(treatyId) is not { } treaty) return ActionResult.Reject("Select a treaty.");
        var quote = PhaseFourMediationQuoteFor(treatyId, mediator);
        if (quote.Blocker is { } blocker || !quote.Credible)
            return ActionResult.Reject(quote.Blocker ?? "No credible tension exists for mediation.");
        Of(Banner.Freehold).Credits -= quote.Fee;
        var mediatorFaction = Of(mediator);
        mediatorFaction.Credits = checked(mediatorFaction.Credits + quote.Fee);
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Faction, quote.Fee);
        treaty.Mediator = mediator;
        treaty.Witness ??= mediator;
        treaty.MediationFee = quote.Fee;
        if (treaty.Status == PhaseFourTreatyStatus.Breached)
        {
            treaty.Status = PhaseFourTreatyStatus.Active;
            treaty.BreachTick = 0;
            treaty.CureUsed = false;
            treaty.EndTick = Math.Max(treaty.EndTick, State.Tick + treaty.CureSeconds * PhaseFourTicksPerSecond);
            treaty.PenaltyCredits = Math.Max(0, treaty.PenaltyCredits / 2);
            treaty.Reason = $"Mediation by {Catalog.Faction(mediator).Name}: breach cured, term extended {treaty.CureSeconds}s, " +
                $"penalty reduced to {treaty.PenaltyCredits} cr.";
        }
        else
        {
            treaty.EndTick = Math.Max(treaty.EndTick, State.Tick + 30L * PhaseFourTicksPerSecond);
            treaty.Reason = $"Mediation by {Catalog.Faction(mediator).Name}: quota shortfall reviewed, term extended.";
        }
        treaty.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"p4treaty:{treaty.Id}", $"p4treaty:{treaty.Id}:mediated:{State.Tick}",
            actor: mediator.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: Banner.Freehold,
            cost: quote.Fee, detail: PhaseFourTrim($"mediator={mediator};status={treaty.Status};penalty={treaty.PenaltyCredits}", 220));
        PhaseFourMemory(Catalog.Home, "Agreement", $"Treaty {treaty.Id} mediated by {Catalog.Faction(mediator).Name}", 1,
            $"pf:treaty:{treaty.Id}:mediated");
        return ActionResult.Accept($"Treaty {treaty.Id} mediated by {Catalog.Faction(mediator).Name} for {quote.Fee} cr. {treaty.Reason}");
    }

    public string? PhaseFourSurvivingCommitments(int treatyId) => PhaseFourTreaty(treatyId)?.SurvivingCommitment;

    private bool PhaseFourEmbargoedBetween(Banner actor, Banner counterparty)
    {
        foreach (var treaty in PhaseFourTreatyList())
        {
            if (treaty.Kind != TreatyKind.Embargo || treaty.Status is not (PhaseFourTreatyStatus.Active or PhaseFourTreatyStatus.Breached) ||
                State.Tick >= treaty.EndTick) continue;
            if ((treaty.Counterparty == actor || treaty.Counterparty == counterparty) &&
                (actor == Banner.Freehold || counterparty == Banner.Freehold)) return true;
        }
        foreach (var legacy in State.Treaties ?? [])
        {
            if (!legacy.Active || legacy.Breached || legacy.Kind != TreatyKind.Embargo || State.Tick >= legacy.EndTick) continue;
            if ((legacy.Counterparty == actor && counterparty == Banner.Freehold) ||
                (legacy.Counterparty == counterparty && actor == Banner.Freehold)) return true;
        }
        return false;
    }

    private bool PhaseFourActiveAccessTreaty(Banner actor, Banner owner)
    {
        if (actor == owner) return true;
        if (actor != Banner.Freehold && owner != Banner.Freehold) return false;
        var partner = actor == Banner.Freehold ? owner : actor;
        foreach (var treaty in PhaseFourTreatyList())
            if (treaty.Kind == TreatyKind.Access && treaty.Status == PhaseFourTreatyStatus.Active &&
                treaty.Counterparty == partner && State.Tick < treaty.EndTick) return true;
        return false;
    }

    public bool PhaseFourAccessAllowed(Banner actor, SectorId sector) => PhaseFourAccessAllowed(actor, sector, out _);

    public bool PhaseFourAccessAllowed(Banner actor, SectorId sector, out string reason)
    {
        if (!Enum.IsDefined(actor) || !Valid(sector) || At(sector).Port is not { } port)
        {
            reason = "No port at that sector.";
            return false;
        }
        if (actor == port.Owner)
        {
            reason = "Owner access.";
            return true;
        }
        if (Between(actor, port.Owner) == Relation.War)
        {
            reason = "At war with the port owner.";
            return false;
        }
        if (PhaseFourEmbargoedBetween(actor, port.Owner))
        {
            reason = "An active embargo bars commercial access.";
            return false;
        }
        if (port.Owner == Banner.Freehold)
        {
            var exclusivePartner = PhaseFourTreatyList()
                .Where(t => t.Kind == TreatyKind.Access && t.Status == PhaseFourTreatyStatus.Active &&
                    t.ExclusiveAccess && State.Tick < t.EndTick)
                .OrderBy(t => t.Id).Select(t => (Banner?)t.Counterparty).FirstOrDefault();
            if (exclusivePartner is { } partner && actor != partner)
            {
                reason = $"Exclusive access is reserved to {Catalog.Faction(partner).Name}.";
                return false;
            }
            reason = "Public Freehold port access.";
            return true;
        }
        if (PhaseFourActiveAccessTreaty(actor, port.Owner))
        {
            reason = "Access treaty grants entry.";
            return true;
        }
        if (Accessible(actor, sector))
        {
            reason = "Open diplomatic access.";
            return true;
        }
        reason = "No access treaty and no open diplomatic access.";
        return false;
    }

    private void StepPhaseFourTreaties()
    {
        if (State.PhaseFourLastTreatyTick > 0 && State.Tick < State.PhaseFourLastTreatyTick + PhaseFourTreatyIntervalTicks) return;
        State.PhaseFourLastTreatyTick = State.Tick;
        if (State.PhaseFourTreaties is not { Count: > 0 } treaties) return;
        foreach (var treaty in treaties.ToList())
        {
            if (treaty.Status == PhaseFourTreatyStatus.Active)
            {
                PhaseFourConsumeTreatyDeliveries(treaty);
                if (State.Tick >= treaty.EndTick)
                {
                    if (treaty.Kind == TreatyKind.TradeQuota && treaty.Delivered < treaty.Quota)
                    {
                        PhaseFourBeginTreatyBreach(treaty, $"Quota short at term end: {treaty.Delivered}/{treaty.Quota} t {treaty.Material}");
                    }
                    else
                    {
                        treaty.Status = PhaseFourTreatyStatus.Expired;
                        treaty.ClosedTick = State.Tick;
                        treaty.Reason = treaty.Kind == TreatyKind.TradeQuota
                            ? $"Term ended; quota honored {treaty.Delivered}/{treaty.Quota} t {treaty.Material}."
                            : $"Term ended; {treaty.Kind} closed in good standing.";
                        treaty.Revision++;
                        PhaseFourCloseLegacyMirror(treaty);
                        if (treaty.Kind == TreatyKind.Access)
                        {
                            EmitFact(SettlementFactKind.AccessChanged, $"p4treaty:{treaty.Id}", $"p4access:{treaty.Id}:closed:{State.Tick}",
                                actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: Banner.Freehold,
                                detail: "open=false;expired=true");
                        }
                        EmitFact(SettlementFactKind.AgreementChanged, $"p4treaty:{treaty.Id}", $"p4treaty:{treaty.Id}:expired:{State.Tick}",
                            actor: Banner.Freehold.ToString(), receiver: treaty.Counterparty.ToString(), beneficiary: Banner.Freehold,
                            quantity: treaty.Delivered, detail: PhaseFourTrim($"kind={treaty.Kind};status=Expired", 200));
                    }
                }
            }
            if (treaty.Status == PhaseFourTreatyStatus.Breached && State.Tick >= treaty.CureUntilTick)
                PhaseFourFailTreaty(treaty);
        }
    }

    // ---- 4D joint infrastructure and licensed commissions ------------------------------------

    public PhaseFourJointProject? PhaseFourJointProject(int id) => State.PhaseFourJointProjects?.Find(p => p.Id == id);

    private List<PhaseFourJointProject> PhaseFourJointList() => State.PhaseFourJointProjects ??= [];

    public ActionResult PhaseFourCreateJointProject(SectorId sector, Facility facility, Banner controller)
    {
        if (!Valid(sector) || !Enum.IsDefined(facility) || !Enum.IsDefined(controller))
            return ActionResult.Reject("Choose a facility, valid sector and controller.");
        if (IsDeadspace(sector)) return ActionResult.Reject("Deadspace cannot hold shared infrastructure.");
        if (At(sector).Port is not { } port || port.Owner != controller)
            return ActionResult.Reject("Shared infrastructure needs an existing port owned by the controller.");
        if (port.Has(facility)) return ActionResult.Reject($"{Catalog.Station(facility).Name} is already online at {Catalog.Sector(sector).Name}.");
        if (port.Integrity <= 0) return ActionResult.Reject("Station hull is disabled; repair before sharing infrastructure.");
        if ((State.PhaseFourJointProjects ?? []).Any(p => p.Sector == sector && p.Facility == facility &&
            p.Status is PhaseFourJointStatus.Proposed or PhaseFourJointStatus.Active or PhaseFourJointStatus.Suspended or PhaseFourJointStatus.Defaulted))
            return ActionResult.Reject("A joint project for that facility is already underway.");
        var spec = Catalog.Station(facility);
        var price = FacilityBuildPrice(sector, facility);
        if (price <= 0) return ActionResult.Reject("Facility has no valid build price.");
        var project = new PhaseFourJointProject
        {
            Id = ++State.PhaseFourNextJointProjectId, Sector = sector, Facility = facility, Controller = controller,
            TargetCredits = price, TargetMaterials = spec.Cost, Status = PhaseFourJointStatus.Proposed,
            CreatedTick = State.Tick, UpkeepPerCycle = 4 + Math.Max(1, port.Level) * 2,
            RevenuePerCycle = 12 + Math.Max(1, port.Level) * 4, Revision = 1,
            Contributors = [new PhaseFourJointContributor { Banner = controller, AccessSharePercent = 100, RevenueSharePercent = 100 }]
        };
        PhaseFourJointList().Add(project);
        EmitFact(SettlementFactKind.ProjectChanged, $"joint:{project.Id}", $"joint:{project.Id}:created:{State.Tick}",
            actor: controller.ToString(), receiver: sector.Value.ToString(), beneficiary: controller,
            cost: 0, detail: PhaseFourTrim($"facility={facility};target={price};mode=joint", 200));
        return ActionResult.Accept($"Joint project {project.Id}: {spec.Name} at {Catalog.Sector(sector).Name}, controller {Catalog.Faction(controller).Name}; " +
            $"target {price} cr and {spec.Cost.Describe()}. Partners may join and contribute real funds and materials.");
    }

    public ActionResult PhaseFourJoinJointProject(int projectId, Banner partner, int accessShare, int revenueShare)
    {
        if (PhaseFourJointProject(projectId) is not { } project) return ActionResult.Reject("Select a joint project.");
        if (project.Status != PhaseFourJointStatus.Proposed) return ActionResult.Reject("Funding has closed; partnership is fixed.");
        if (!Enum.IsDefined(partner) || partner == project.Controller) return ActionResult.Reject("Choose a different foreign or domestic partner.");
        if (project.Contributors.Any(c => c.Banner == partner)) return ActionResult.Reject("That partner has already joined.");
        if (accessShare is < 1 or > 99 || revenueShare is < 1 or > 99)
            return ActionResult.Reject("Partner shares must be 1–99%.");
        var otherAccess = project.Contributors.Where(c => c.Banner != project.Controller).Sum(c => c.AccessSharePercent) + accessShare;
        var otherRevenue = project.Contributors.Where(c => c.Banner != project.Controller).Sum(c => c.RevenueSharePercent) + revenueShare;
        if (otherAccess > 99 || otherRevenue > 99)
            return ActionResult.Reject("Shares would leave the controller with less than 1%.");
        var controllerRow = project.Contributors.Find(c => c.Banner == project.Controller);
        if (controllerRow is null) return ActionResult.Reject("The joint project has no controller share.");
        project.Contributors.Add(new PhaseFourJointContributor { Banner = partner, AccessSharePercent = accessShare, RevenueSharePercent = revenueShare });
        controllerRow.AccessSharePercent = 100 - otherAccess;
        controllerRow.RevenueSharePercent = 100 - otherRevenue;
        project.Revision++;
        return ActionResult.Accept($"Partner {Catalog.Faction(partner).Name} joined joint project {project.Id}: access {accessShare}%, revenue {revenueShare}%; " +
            $"controller holds {controllerRow.AccessSharePercent}% / {controllerRow.RevenueSharePercent}%.");
    }

    public ActionResult PhaseFourContributeJointProject(int projectId, Banner contributor, int credits, Load materials)
    {
        if (PhaseFourJointProject(projectId) is not { } project) return ActionResult.Reject("Select a joint project.");
        if (project.Status != PhaseFourJointStatus.Proposed)
            return ActionResult.Reject("Funding is closed; the project is " + project.Status + ".");
        if (!Enum.IsDefined(contributor)) return ActionResult.Reject("Choose a valid contributor.");
        var row = project.Contributors.Find(c => c.Banner == contributor);
        if (row is null) return ActionResult.Reject("Join the joint project before contributing.");
        if (credits < 0 || !materials.IsNonNegative()) return ActionResult.Reject("Contribute non-negative credits and materials.");
        if (credits == 0 && materials.IsEmpty()) return ActionResult.Reject("Contribute credits or materials.");
        var faction = Of(contributor);
        if (credits > faction.Credits)
            return ActionResult.Reject($"{Catalog.Faction(contributor).Name} has only {faction.Credits:N0} cr.");
        var neededCredits = Math.Max(0, project.TargetCredits - project.FundedCredits);
        var takeCredits = Math.Min(credits, neededCredits);
        var materialShortfall = Load.Max(default, project.TargetMaterials - project.FundedMaterials);
        var accepted = Load.Min(materials, materialShortfall);
        if (takeCredits == 0 && accepted.IsEmpty())
            return ActionResult.Reject("The joint project is already fully funded.");
        if (accepted.Total > 0)
        {
            var targetPort = At(project.Sector).Port;
            if (targetPort is null || targetPort.Owner != project.Controller)
                return ActionResult.Reject("Controller no longer owns the target port.");
            if (targetPort.WarehouseCapacity - targetPort.Stock.Total < accepted.Total)
                return ActionResult.Reject($"Target depot has only {targetPort.WarehouseCapacity - targetPort.Stock.Total} t free for transferred materials.");
            Port? sourcePort = null;
            SectorId sourceSector = project.Sector;
            if (contributor == project.Controller)
            {
                sourcePort = targetPort;
            }
            else
            {
                SectorId? best = null;
                var bestHops = int.MaxValue;
                foreach (var sector in State.Sectors)
                {
                    if (sector.Port is not { } candidate || candidate.Owner != contributor || !candidate.Stock.Covers(accepted)) continue;
                    if (!FindLane(sector.Id, project.Sector, contributor, false, out _, out var hops) || hops > 4) continue;
                    if (hops >= bestHops) continue;
                    best = sector.Id;
                    bestHops = hops;
                }
                if (best is null)
                    return ActionResult.Reject($"No {Catalog.Faction(contributor).Name} depot holds {accepted.Describe()} with a lane here.");
                sourceSector = best.Value;
                sourcePort = At(sourceSector).Port;
            }
            if (sourcePort is null || !sourcePort.Stock.Covers(accepted))
                return ActionResult.Reject($"{Catalog.Faction(contributor).Name} depot lacks {accepted.Describe()}.");
            sourcePort.Stock -= accepted;
            if (sourceSector != project.Sector) targetPort.Stock += accepted;
            foreach (var material in Catalog.Materials)
            {
                var units = accepted[material];
                if (units <= 0) continue;
                RecordStockFlow(sourcePort, material, StockPool.Depot, -units);
                if (sourceSector != project.Sector)
                {
                    RecordStockFlow(targetPort, material, StockPool.Depot, units);
                    RecordEconomy(EconomyEntryKind.DepotTransfer, project.Sector, contributor, EconomyAccount.Depot,
                        EconomyAccount.Depot, material: material, units: units);
                }
            }
            project.FundedMaterials += accepted;
            row.ContributedMaterials += accepted.Total;
        }
        if (takeCredits > 0)
        {
            faction.Credits -= takeCredits;
            var controller = Of(project.Controller);
            controller.Credits = checked(controller.Credits + takeCredits);
            RecordEconomy(EconomyEntryKind.FactionActivity, project.Sector, contributor, EconomyAccount.Faction,
                EconomyAccount.Faction, takeCredits);
            project.FundedCredits += takeCredits;
            row.ContributedCredits += takeCredits;
        }
        project.Revision++;
        if (project.FundedCredits >= project.TargetCredits && project.FundedMaterials.Covers(project.TargetMaterials))
            PhaseFourTryActivateJoint(project);
        return ActionResult.Accept($"Joint project {project.Id}: contributed {takeCredits:N0} cr and {accepted.Describe()}; " +
            $"funded {project.FundedCredits}/{project.TargetCredits} cr; status {project.Status}.");
    }

    private void PhaseFourTryActivateJoint(PhaseFourJointProject project)
    {
        if (!Valid(project.Sector) || At(project.Sector).Port is not { } port || port.Owner != project.Controller)
        {
            project.Blocker = "Controller no longer owns the port.";
            return;
        }
        if (port.Has(project.Facility)) { project.Blocker = "Facility is already online."; return; }
        if (port.Integrity <= 0) { project.Blocker = "Station hull is disabled."; return; }
        if (Of(project.Controller).Credits < project.TargetCredits) { project.Blocker = "Controller cannot fund the build."; return; }
        if (!port.Stock.Covers(project.TargetMaterials)) { project.Blocker = "Depot lacks the transferred materials."; return; }
        var result = Build(project.Controller, project.Sector, project.Facility);
        if (!result.Ok) { project.Blocker = result.Message; return; }
        project.Status = PhaseFourJointStatus.Active;
        project.LastCycleTick = State.Tick;
        project.Blocker = null;
        project.Revision++;
        EmitFact(SettlementFactKind.ProjectChanged, $"joint:{project.Id}", $"joint:{project.Id}:active:{State.Tick}",
            actor: project.Controller.ToString(), receiver: project.Sector.Value.ToString(), beneficiary: project.Controller,
            cost: project.TargetCredits, origin: project.Sector, destination: project.Sector,
            detail: PhaseFourTrim($"facility={project.Facility};shares={string.Join("/", project.Contributors.Select(c => $"{c.Banner}:{c.RevenueSharePercent}"))}", 220));
        Report($"Joint {Catalog.Station(project.Facility).Name} online at {Catalog.Sector(project.Sector).Name}; access shares exposed.", NoticeKind.Info);
    }

    public PhaseFourJointSummary PhaseFourJointProjectView(int projectId)
    {
        if (PhaseFourJointProject(projectId) is not { } project)
            return new(projectId, default, default, default, default, 0, 0, 0, false, false, 0, 0, "Select a joint project.");
        var accessOpen = project.Status == PhaseFourJointStatus.Active && Valid(project.Sector) &&
            At(project.Sector).Port is { } port && port.Owner == project.Controller && port.Has(project.Facility);
        return new(project.Id, project.Sector, project.Facility, project.Controller, project.Status,
            project.FundedCredits, project.TargetCredits, project.Cycles, accessOpen, project.SuspendedByCapture,
            project.RepairSeconds, (int)(project.DefaultingBanner ?? Banner.Freehold), project.Blocker);
    }

    public bool PhaseFourJointAccessAllowed(int projectId, Banner banner)
    {
        if (PhaseFourJointProject(projectId) is not { } project) return false;
        if (project.Status != PhaseFourJointStatus.Active || project.SuspendedByCapture) return false;
        if (!Valid(project.Sector) || At(project.Sector).Port is not { } port || port.Owner != project.Controller ||
            !port.Has(project.Facility)) return false;
        var contributor = project.Contributors.Find(c => c.Banner == banner);
        return contributor is { Defaulted: false, BoughtOut: false } && contributor.AccessSharePercent > 0;
    }

    private static int PhaseFourJointRepairCost(PhaseFourJointProject project) =>
        Math.Max(20, 20 + project.RepairSeconds + 5 * project.Contributors.Count(c => c.AccessSharePercent > 0));

    public (int Cost, string? Blocker) PhaseFourJointRepairQuote(int projectId)
    {
        if (PhaseFourJointProject(projectId) is not { } project)
            return (0, "Select a joint project.");
        if (project.Status == PhaseFourJointStatus.Defaulted)
            return (PhaseFourJointRepairCost(project), "Cure the upkeep default before repair.");
        if (project.Status != PhaseFourJointStatus.Suspended)
            return (0, "Joint project is not suspended.");
        return (PhaseFourJointRepairCost(project), null);
    }

    public ActionResult PhaseFourRepairJointProject(int projectId)
    {
        if (PhaseFourJointProject(projectId) is not { } project) return ActionResult.Reject("Select a joint project.");
        if (project.Status == PhaseFourJointStatus.Defaulted)
            return ActionResult.Reject("Cure the upkeep default before repair.");
        if (project.Status != PhaseFourJointStatus.Suspended)
            return ActionResult.Reject("Joint project is not suspended.");
        var cost = PhaseFourJointRepairCost(project);
        var controller = Of(project.Controller);
        if (controller.Credits < cost)
            return ActionResult.Reject($"{Catalog.Faction(project.Controller).Name} needs {cost:N0} cr to repair the joint asset.");
        controller.Credits -= cost;
        if (Valid(project.Sector) && At(project.Sector).Port is { } port && port.Owner == project.Controller)
        {
            port.Funds = SafeAdd(port.Funds, cost);
            RecordEconomy(EconomyEntryKind.Construction, project.Sector, project.Controller, EconomyAccount.Faction,
                EconomyAccount.Exchange, cost);
        }
        else
        {
            RecordEconomy(EconomyEntryKind.Construction, Catalog.Home, project.Controller, EconomyAccount.Faction,
                EconomyAccount.Consumed, cost);
        }
        project.Status = PhaseFourJointStatus.Active;
        project.SuspendedByCapture = false;
        project.RepairSeconds = 0;
        project.LastRepairTick = State.Tick;
        project.Blocker = null;
        project.LastCycleTick = State.Tick;
        project.Revision++;
        EmitFact(SettlementFactKind.ProjectChanged, $"joint:{project.Id}", $"joint:{project.Id}:repaired:{State.Tick}",
            actor: project.Controller.ToString(), receiver: project.Sector.Value.ToString(), beneficiary: project.Controller,
            cost: cost, detail: "repaired=true;access=restored");
        return ActionResult.Accept($"Joint project {project.Id} repaired for {cost:N0} cr; access shares restored at {Catalog.Sector(project.Sector).Name}.");
    }

    public ActionResult PhaseFourCureJointDefault(int projectId)
    {
        if (PhaseFourJointProject(projectId) is not { } project) return ActionResult.Reject("Select a joint project.");
        if (project.Status != PhaseFourJointStatus.Defaulted)
            return ActionResult.Reject("Joint project has no active upkeep default.");
        var defaulting = project.Contributors.Find(c => c.Banner == project.DefaultingBanner && c.Defaulted);
        if (defaulting is null) return ActionResult.Reject("No defaulting contributor was recorded.");
        var owed = project.UpkeepPerCycle * Math.Max(1, defaulting.UpkeepMissed) + 20;
        var faction = Of(defaulting.Banner);
        if (faction.Credits < owed)
            return ActionResult.Reject($"{Catalog.Faction(defaulting.Banner).Name} needs {owed:N0} cr to cure the default.");
        faction.Credits -= owed;
        if (Valid(project.Sector) && At(project.Sector).Port is { } port && port.Owner == project.Controller)
        {
            port.Funds = SafeAdd(port.Funds, owed);
            RecordEconomy(EconomyEntryKind.StationUpkeep, project.Sector, defaulting.Banner, EconomyAccount.Faction,
                EconomyAccount.Exchange, owed);
        }
        else
        {
            RecordEconomy(EconomyEntryKind.StationUpkeep, Catalog.Home, defaulting.Banner, EconomyAccount.Faction,
                EconomyAccount.Consumed, owed);
        }
        defaulting.Defaulted = false;
        defaulting.UpkeepMissed = 0;
        project.Status = PhaseFourJointStatus.Active;
        project.DefaultingBanner = null;
        project.Blocker = null;
        project.LastCycleTick = State.Tick;
        project.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"joint:{project.Id}", $"joint:{project.Id}:cured:{State.Tick}",
            actor: defaulting.Banner.ToString(), receiver: project.Sector.Value.ToString(), beneficiary: project.Controller,
            cost: owed, detail: "default=cured");
        return ActionResult.Accept($"Joint project {project.Id} default cured for {owed:N0} cr; shares and access restored.");
    }

    private static int PhaseFourJointBuyoutCost(PhaseFourJointProject project)
    {
        var partners = project.Contributors.Where(c => c.Banner != project.Controller && !c.BoughtOut &&
            (c.AccessSharePercent > 0 || c.RevenueSharePercent > 0)).ToList();
        return Math.Max(20, 30 + partners.Sum(c => Math.Max(10, c.ContributedCredits + c.ContributedMaterials * 5)));
    }

    public (int Cost, string? Blocker) PhaseFourJointBuyoutQuote(int projectId)
    {
        if (PhaseFourJointProject(projectId) is not { } project)
            return (0, "Select a joint project.");
        if (project.Status is PhaseFourJointStatus.Proposed or PhaseFourJointStatus.BoughtOut)
            return (0, "Only a funded joint project can be bought out.");
        var remaining = project.Contributors.Count(c => c.Banner != project.Controller && !c.BoughtOut &&
            (c.AccessSharePercent > 0 || c.RevenueSharePercent > 0));
        if (remaining == 0) return (0, "No partner shares remain to buy out.");
        return (PhaseFourJointBuyoutCost(project), null);
    }

    public ActionResult PhaseFourBuyoutJointProject(int projectId, Banner buyer)
    {
        if (PhaseFourJointProject(projectId) is not { } project) return ActionResult.Reject("Select a joint project.");
        if (!Enum.IsDefined(buyer)) return ActionResult.Reject("Choose a valid buyer banner.");
        var quote = PhaseFourJointBuyoutQuote(projectId);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var buyerRow = project.Contributors.Find(c => c.Banner == buyer);
        if (buyerRow is null && buyer != project.Controller)
            return ActionResult.Reject("Only the controller or a contributor can buy out partners.");
        var faction = Of(buyer);
        if (faction.Credits < quote.Cost)
            return ActionResult.Reject($"{Catalog.Faction(buyer).Name} needs {quote.Cost:N0} cr for the buyout; has {faction.Credits:N0} cr.");
        var partners = project.Contributors.Where(c => c.Banner != buyer && !c.BoughtOut &&
            (c.AccessSharePercent > 0 || c.RevenueSharePercent > 0)).ToList();
        if (partners.Count == 0) return ActionResult.Reject("No partner shares remain to buy out.");
        var weights = partners.Select(c => Math.Max(1, c.ContributedCredits + c.ContributedMaterials * 5)).ToList();
        var totalWeight = weights.Sum();
        faction.Credits -= quote.Cost;
        var remaining = quote.Cost;
        for (var i = 0; i < partners.Count; i++)
        {
            var partner = partners[i];
            var cut = i == partners.Count - 1 ? remaining : quote.Cost * weights[i] / Math.Max(1, totalWeight);
            cut = Math.Min(cut, remaining);
            remaining -= cut;
            var partnerFaction = Of(partner.Banner);
            partnerFaction.Credits = checked(partnerFaction.Credits + cut);
            RecordEconomy(EconomyEntryKind.FactionActivity, project.Sector, buyer, EconomyAccount.Faction,
                EconomyAccount.Faction, cut);
            partner.BoughtOut = true;
            partner.AccessSharePercent = 0;
            partner.RevenueSharePercent = 0;
            partner.Defaulted = false;
        }
        if (buyerRow is null)
        {
            buyerRow = new PhaseFourJointContributor { Banner = buyer };
            project.Contributors.Add(buyerRow);
        }
        buyerRow.BoughtOut = false;
        buyerRow.Defaulted = false;
        buyerRow.AccessSharePercent = 100;
        buyerRow.RevenueSharePercent = 100;
        project.Controller = buyer;
        project.Status = PhaseFourJointStatus.Active;
        project.BoughtOutBy = buyer;
        project.SuspendedByCapture = false;
        project.DefaultingBanner = null;
        project.Blocker = null;
        project.LastCycleTick = State.Tick;
        project.Revision++;
        EmitFact(SettlementFactKind.OwnershipChanged, $"joint:{project.Id}", $"joint:{project.Id}:buyout:{State.Tick}",
            actor: buyer.ToString(), receiver: project.Sector.Value.ToString(), beneficiary: buyer,
            cost: quote.Cost, detail: PhaseFourTrim($"controller={buyer};shares=100;partners={partners.Count}", 200));
        return ActionResult.Accept($"Joint project {project.Id} bought out by {Catalog.Faction(buyer).Name} for {quote.Cost:N0} cr; " +
            $"partners paid {quote.Cost - remaining} cr and all shares consolidated.");
    }

    private void StepPhaseFourJointProjects()
    {
        if (State.PhaseFourLastJointTick > 0 && State.Tick < State.PhaseFourLastJointTick + PhaseFourJointIntervalTicks) return;
        State.PhaseFourLastJointTick = State.Tick;
        if (State.PhaseFourJointProjects is not { Count: > 0 } projects) return;
        foreach (var project in projects)
        {
            if (project.Status is PhaseFourJointStatus.Proposed or PhaseFourJointStatus.BoughtOut) continue;
            if (!Valid(project.Sector) || At(project.Sector).Port is not { } port)
            {
                if (project.Status != PhaseFourJointStatus.Suspended)
                {
                    project.Status = PhaseFourJointStatus.Suspended;
                    project.SuspendedTick = State.Tick;
                    project.RepairSeconds = 20;
                    project.Blocker = "Port is gone; joint asset suspended.";
                    project.Revision++;
                }
                continue;
            }
            if (port.Owner != project.Controller)
            {
                if (project.Status != PhaseFourJointStatus.Suspended || !project.SuspendedByCapture)
                {
                    project.Status = PhaseFourJointStatus.Suspended;
                    project.SuspendedByCapture = true;
                    project.SuspendedTick = State.Tick;
                    project.RepairSeconds = 20 + 5 * Math.Min(3, project.Contributors.Count);
                    project.Blocker = $"Port captured by {Catalog.Faction(port.Owner).Name}; joint asset suspended. " +
                        $"Repair {PhaseFourJointRepairCost(project)} cr to restore access.";
                    project.Revision++;
                    EmitFact(SettlementFactKind.AgreementChanged, $"joint:{project.Id}", $"joint:{project.Id}:captured:{State.Tick}",
                        actor: port.Owner.ToString(), receiver: project.Sector.Value.ToString(), beneficiary: project.Controller,
                        detail: PhaseFourTrim($"suspended=true;repair={PhaseFourJointRepairCost(project)};captor={port.Owner}", 200));
                    PhaseFourMemory(project.Sector, "Joint Capture", $"Joint asset at {Catalog.Sector(project.Sector).Name} suspended by capture", -1,
                        $"pf:joint:{project.Id}:capture");
                    Report($"Joint asset at {Catalog.Sector(project.Sector).Name} suspended by capture; access closed until repaired.", NoticeKind.Alert);
                }
                continue;
            }
            if (project.Status != PhaseFourJointStatus.Active) continue;
            if (State.Tick < project.LastCycleTick + PhaseFourJointIntervalTicks) continue;
            project.LastCycleTick = State.Tick;
            project.Cycles++;
            project.Revision++;
            var shares = project.Contributors.Where(c => !c.BoughtOut && c.RevenueSharePercent > 0 && !c.Defaulted).ToList();
            if (shares.Count == 0)
            {
                project.Status = PhaseFourJointStatus.Suspended;
                project.Blocker = "No active contributors remain.";
                continue;
            }
            var baseShares = shares.Select(c => project.UpkeepPerCycle * c.RevenueSharePercent / 100).ToList();
            var remainder = project.UpkeepPerCycle - baseShares.Sum();
            if (remainder > 0)
            {
                var controllerIndex = shares.FindIndex(c => c.Banner == project.Controller);
                if (controllerIndex >= 0) baseShares[controllerIndex] += remainder;
                else baseShares[0] += remainder;
            }
            for (var i = 0; i < shares.Count; i++)
            {
                var contributor = shares[i];
                var due = baseShares[i];
                if (due <= 0) continue;
                var faction = Of(contributor.Banner);
                if (faction.Credits >= due)
                {
                    faction.Credits -= due;
                    port.Funds = SafeAdd(port.Funds, due);
                    contributor.UpkeepPaid += due;
                    contributor.UpkeepMissed = 0;
                    RecordEconomy(EconomyEntryKind.StationUpkeep, project.Sector, contributor.Banner, EconomyAccount.Faction,
                        EconomyAccount.Exchange, due);
                }
                else
                {
                    contributor.UpkeepMissed++;
                    project.Blocker = $"{Catalog.Faction(contributor.Banner).Name} missed joint upkeep ({faction.Credits}/{due} cr).";
                    if (contributor.UpkeepMissed >= 2 && !contributor.Defaulted)
                    {
                        contributor.Defaulted = true;
                        project.Status = PhaseFourJointStatus.Defaulted;
                        project.DefaultingBanner = contributor.Banner;
                        project.SuspendedTick = State.Tick;
                        project.Blocker = $"{Catalog.Faction(contributor.Banner).Name} defaulted on joint upkeep; asset suspended. " +
                            "Cure the default or transfer the share.";
                        project.Revision++;
                        EmitFact(SettlementFactKind.AgreementChanged, $"joint:{project.Id}", $"joint:{project.Id}:default:{contributor.Banner}:{State.Tick}",
                            actor: contributor.Banner.ToString(), receiver: project.Sector.Value.ToString(), beneficiary: project.Controller,
                            cost: due, detail: "default=true;asset=suspended");
                        Report($"Joint project {project.Id} defaulted by {Catalog.Faction(contributor.Banner).Name}; asset suspended.", NoticeKind.Alert);
                        break;
                    }
                }
            }
            if (project.Status != PhaseFourJointStatus.Active) continue;
            var revenue = Math.Min(project.RevenuePerCycle, port.Funds);
            if (revenue <= 0) continue;
            var activeShares = project.Contributors.Where(c => !c.BoughtOut && c.RevenueSharePercent > 0 && !c.Defaulted).ToList();
            if (activeShares.Count == 0) continue;
            port.Funds -= revenue;
            var totalPercent = activeShares.Sum(c => c.RevenueSharePercent);
            var left = revenue;
            for (var i = 0; i < activeShares.Count; i++)
            {
                var contributor = activeShares[i];
                var cut = i == activeShares.Count - 1
                    ? left
                    : Math.Min(left, revenue * contributor.RevenueSharePercent / Math.Max(1, totalPercent));
                left -= cut;
                contributor.RevenueReceived += cut;
                var faction = Of(contributor.Banner);
                faction.Credits = checked(faction.Credits + cut);
                RecordEconomy(EconomyEntryKind.FactionActivity, project.Sector, contributor.Banner, EconomyAccount.Exchange,
                    EconomyAccount.Faction, cut);
            }
        }
    }

    public ActionResult PhaseFourGrantLicense(Banner holder, int hullTier, bool equipmentRights, int fee, int durationSeconds)
    {
        if (holder == Banner.Freehold || !Enum.IsDefined(holder))
            return ActionResult.Reject("Choose a foreign house for a shipbuilding licence.");
        if (hullTier < 0 || hullTier > (int)Hull.Capital)
            return ActionResult.Reject("Choose a hull tier between Rig and Capital.");
        if (durationSeconds is < 30 or > 600) return ActionResult.Reject("Licence duration must be 30–600 s.");
        if (fee is < 0 or > 10000) return ActionResult.Reject("Licence fee must be 0–10000 cr.");
        var licenses = State.PhaseFourLicenses ??= [];
        if (licenses.Any(l => l.Holder == holder && !l.Revoked && State.Tick < l.ExpiresTick))
            return ActionResult.Reject($"{Catalog.Faction(holder).Name} already holds an active licence.");
        var faction = Of(holder);
        if (faction.Credits < fee)
            return ActionResult.Reject($"{Catalog.Faction(holder).Name} needs {fee:N0} cr for a licence; has {faction.Credits:N0} cr.");
        faction.Credits -= fee;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + fee);
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, holder, EconomyAccount.Faction, EconomyAccount.Faction, fee);
        var record = new PhaseFourLicenseRecord
        {
            Id = ++State.PhaseFourNextLicenseId, Holder = holder, HullTier = hullTier, EquipmentRights = equipmentRights,
            Fee = fee, GrantedTick = State.Tick, ExpiresTick = State.Tick + durationSeconds * PhaseFourTicksPerSecond
        };
        licenses.Add(record);
        EmitFact(SettlementFactKind.AgreementChanged, $"license:{record.Id}", $"pf:license:{record.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: holder.ToString(), beneficiary: holder, cost: fee,
            detail: PhaseFourTrim($"tier={(Hull)hullTier};equipment={equipmentRights};duration={durationSeconds}s", 200));
        return ActionResult.Accept($"Licence {record.Id}: {Catalog.Faction(holder).Name} may order hulls up to {(Hull)hullTier}, " +
            $"equipment rights {(equipmentRights ? "granted" : "withheld")}, {fee} cr, {durationSeconds}s.");
    }

    public (bool Licensed, int HullTier, bool EquipmentRights, string? Blocker) PhaseFourLicenseStatus(Banner holder)
    {
        if (holder == Banner.Freehold) return (true, (int)Hull.Capital, true, null);
        var record = (State.PhaseFourLicenses ?? [])
            .Where(l => l.Holder == holder && !l.Revoked && State.Tick < l.ExpiresTick)
            .OrderByDescending(l => l.ExpiresTick).ThenBy(l => l.Id).FirstOrDefault();
        return record is null
            ? (false, -1, false, $"{Catalog.Faction(holder).Name} has no active shipbuilding licence.")
            : (true, record.HullTier, record.EquipmentRights, null);
    }

    public string? PhaseFourCommissionBlockerFor(SectorId yard, Hull hull, Banner buyer)
    {
        if (!Valid(yard) || !Enum.IsDefined(hull) || !Enum.IsDefined(buyer) || buyer == Banner.Freehold)
            return "Choose a foreign buyer, valid hull and contribute a yard.";
        if (At(yard).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !port.Has(Facility.Shipyard))
            return "Foreign commissions need a supplied, working owned shipyard.";
        if (!Supplied(yard)) return "Yard relay supply is interrupted.";
        if (At(yard).HostileSeconds > 0 || IsCorridorContested(yard))
            return "Yard is under siege or contested; deliveries are interrupted.";
        if (PhaseFourIsQuarantined(yard)) return "Yard is under industrial quarantine.";
        var license = PhaseFourLicenseStatus(buyer);
        if (!license.Licensed) return license.Blocker;
        if ((int)hull > license.HullTier)
            return $"Licence covers hulls up to {(Hull)Math.Max(0, license.HullTier)}; {hull} is restricted.";
        if (hull is Hull.Frigate or Hull.Capital && !license.EquipmentRights)
            return $"Equipment rights for {hull} hulls were not granted to {Catalog.Faction(buyer).Name}.";
        return null;
    }

    public ActionResult PhaseFourOrderLicensedCommission(SectorId yard, Hull hull, Banner buyer)
    {
        if (PhaseFourCommissionBlockerFor(yard, hull, buyer) is { } blocker)
            return ActionResult.Reject(blocker);
        var quote = QuoteForeignCommission(yard, hull, buyer);
        if (quote.Blocker is { } quoteBlocker) return ActionResult.Reject(quoteBlocker);
        return OrderForeignCommissionAction(new OrderCommission(yard, hull, buyer));
    }

    public PhaseFourCommissionStatus PhaseFourCommissionStatusOf(int commissionId)
    {
        var record = State.ForeignCommissions?.Find(c => c.Id == commissionId);
        if (record is null)
            return new(commissionId, default, default, default, false, "Select a commission.", 0, false);
        var delay = State.PhaseFourCommissionDelays?.Find(d => d.CommissionId == commissionId);
        var active = !record.Delivered && !record.Cancelled;
        var blocker = active ? PhaseFourCommissionBlockerFor(record.Yard, record.Hull, record.Buyer) : null;
        return new(record.Id, record.Buyer, record.Hull, record.Yard, active, blocker, delay?.DelayedTicks ?? 0,
            delay?.SiegeInterrupted ?? false);
    }

    private void StepPhaseFourCommissions()
    {
        if (State.PhaseFourLastCommissionTick > 0 &&
            State.Tick < State.PhaseFourLastCommissionTick + PhaseFourCommissionIntervalTicks) return;
        State.PhaseFourLastCommissionTick = State.Tick;
        if (State.ForeignCommissions is not { Count: > 0 } commissions) return;
        var delays = State.PhaseFourCommissionDelays ??= [];
        foreach (var record in commissions)
        {
            if (record.Delivered || record.Cancelled) continue;
            var blocker = PhaseFourCommissionBlockerFor(record.Yard, record.Hull, record.Buyer);
            if (blocker is null) continue;
            var delay = delays.Find(d => d.CommissionId == record.Id);
            if (delay is null)
            {
                delay = new PhaseFourCommissionDelay { CommissionId = record.Id };
                delays.Add(delay);
            }
            delay.DelayedTicks++;
            delay.LastTick = State.Tick;
            delay.Reason = blocker;
            delay.SiegeInterrupted = Valid(record.Yard) && (At(record.Yard).HostileSeconds > 0 || IsCorridorContested(record.Yard) ||
                At(record.Yard).Port is not { Owner: Banner.Freehold });
            var push = State.Tick + 2L * PhaseFourTicksPerSecond;
            if (record.ReadyTick < push) record.ReadyTick = push;
            if (delay.DelayedTicks == 1)
            {
                EmitFact(SettlementFactKind.AgreementChanged, $"commission:{record.Id}", $"commission:{record.Id}:delayed:{State.Tick}",
                    actor: Banner.Freehold.ToString(), receiver: record.Yard.Value.ToString(), beneficiary: record.Buyer,
                    detail: PhaseFourTrim($"interrupted={delay.SiegeInterrupted};reason={blocker}", 220));
                Report($"Foreign commission {record.Id} interrupted at {Catalog.Sector(record.Yard).Name}: {blocker}", NoticeKind.Alert);
            }
        }
        while (delays.Count > 64) delays.RemoveAt(0);
    }

    // ---- 4E industrial overload, wear, waste, energy and shortage incidents ------------------

    private PhaseFourSectorIndustry PhaseFourIndustryRecord(SectorId sector)
    {
        var list = State.PhaseFourIndustry ??= [];
        var found = list.Find(r => r.Sector == sector);
        if (found is not null) return found;
        found = new PhaseFourSectorIndustry { Sector = sector };
        list.Add(found);
        return found;
    }

    public bool PhaseFourIsQuarantined(SectorId sector) =>
        Valid(sector) && State.PhaseFourIndustry?.Find(r => r.Sector == sector) is { Quarantined: true } record &&
        State.Tick < record.QuarantineUntilTick;

    public PhaseFourIncidentRisk PhaseFourIncidentRiskAt(SectorId sector)
    {
        if (!PhaseFourInhabited(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return new(0, PhaseFourIncidentKind.Overload, false, false, 0, "No inhabited Freehold industry.");
        var record = PhaseFourIndustryRecord(sector);
        if (record.Quarantined && State.Tick < record.QuarantineUntilTick)
            return new(Math.Min(record.RiskPercent, 30), record.RiskKind, false, true, record.Overload,
                "Quarantine isolate active; risk contained.");
        var facilities = (port.Has(Facility.Refinery) ? 1 : 0) + (port.Has(Facility.Shipyard) ? 1 : 0) +
            (port.Has(Facility.Depot) ? 1 : 0) + (port.Has(Facility.Exchange) ? 1 : 0);
        var capacity = 1 + Math.Max(1, port.Level) * 2;
        var overload = Math.Clamp(Math.Max(0, facilities - capacity) * 15, 0, 30);
        var wear = Math.Clamp(port.Processing.IndustrialWear, 0f, 1f);
        var thermal = Math.Clamp(port.Processing.ThermalLoad, 0f, 1f);
        var wearPoints = (int)MathF.Round(wear * 45f);
        var thermalPoints = (int)MathF.Round(thermal * 25f) + (port.Processing.ThermalThrottled ? 10 : 0);
        var energyPoints = port.Has(Facility.Relay) && port.SupplySeconds <= 0 ? 25 :
            port.Has(Facility.Relay) && port.SupplySeconds <= 4 ? 10 : 0;
        var feedstockPoints = 0;
        if (port.Has(Facility.Refinery) && port.Stock.Ore < 2 && port.Stock.Ice < 2) feedstockPoints += 15;
        if (port.Build is not null && port.Stock.Alloy <= 0) feedstockPoints += 15;
        var underFire = At(sector).HostileSeconds > 0 || IsCorridorContested(sector) ? 15 : 0;
        var fill = port.WarehouseCapacity > 0 ? port.Stock.Total * 100 / port.WarehouseCapacity : 0;
        var wastePoints = fill >= 90 ? 10 : 0;
        var risk = Math.Clamp(wearPoints + thermalPoints + overload + energyPoints + feedstockPoints + underFire + wastePoints, 0, 100);
        var highest = Math.Max(wearPoints, Math.Max(thermalPoints, Math.Max(overload, Math.Max(energyPoints, feedstockPoints))));
        var kind = energyPoints > 0 && energyPoints >= highest ? PhaseFourIncidentKind.EnergyShortage
            : feedstockPoints > 0 && feedstockPoints >= highest ? PhaseFourIncidentKind.FeedstockShortage
            : wear >= 0.7f || wearPoints >= Math.Max(thermalPoints, overload) ? PhaseFourIncidentKind.WearFailure
            : overload >= 15 ? PhaseFourIncidentKind.Overload
            : wastePoints > 0 ? PhaseFourIncidentKind.WasteSpill
            : PhaseFourIncidentKind.Overload;
        var factors = new List<string>();
        if (wearPoints > 0) factors.Add($"wear {wearPoints}%");
        if (thermalPoints > 0) factors.Add($"thermal {thermalPoints}%");
        if (overload > 0) factors.Add($"overload {overload}%");
        if (energyPoints > 0) factors.Add($"energy {energyPoints}%");
        if (feedstockPoints > 0) factors.Add($"feedstock {feedstockPoints}%");
        if (underFire > 0) factors.Add("hostile fire 15%");
        if (wastePoints > 0) factors.Add("warehouse congestion 10%");
        if (factors.Count == 0) factors.Add("nominal");
        var avoidable = underFire == 0 || wearPoints + thermalPoints + overload + energyPoints + feedstockPoints > underFire;
        return new(risk, kind, risk >= 60, avoidable, overload, string.Join(", ", factors));
    }

    private PhaseFourIncident? PhaseFourOpenIncident(SectorId sector) =>
        State.PhaseFourIncidents?.LastOrDefault(i => i.Sector == sector &&
            i.Stage is PhaseFourIncidentStage.Warning or PhaseFourIncidentStage.Active or PhaseFourIncidentStage.Downtime or
                PhaseFourIncidentStage.UnderRepair or PhaseFourIncidentStage.Quarantined or PhaseFourIncidentStage.Failed);

    public PhaseFourIncident? PhaseFourIncidentReport(SectorId sector) =>
        State.PhaseFourIncidents?.LastOrDefault(i => i.Sector == sector);

    public IReadOnlyList<PhaseFourIncident> PhaseFourIncidentsAt(SectorId sector) =>
        (State.PhaseFourIncidents ?? []).Where(i => i.Sector == sector).OrderBy(i => i.Id).ToList();

    private static Facility PhaseFourAffectedFacility(Port port) =>
        port.Has(Facility.Refinery) ? Facility.Refinery :
        port.Has(Facility.Shipyard) ? Facility.Shipyard :
        port.Has(Facility.Depot) ? Facility.Depot : Facility.Exchange;

    private PhaseFourIncident PhaseFourNewIncident(SectorId sector, Port port, PhaseFourIncidentRisk risk)
    {
        var incident = new PhaseFourIncident
        {
            Id = ++State.PhaseFourNextIncidentId, Sector = sector, Facility = PhaseFourAffectedFacility(port),
            Kind = risk.Kind, Stage = PhaseFourIncidentStage.Warning, RiskPercent = risk.RiskPercent,
            Severity = risk.RiskPercent, WarningTick = State.Tick, Avoidable = risk.Avoidable,
            RootCause = PhaseFourTrim($"Risk {risk.RiskPercent}% ({risk.Factors})", 240)
        };
        (State.PhaseFourIncidents ??= []).Add(incident);
        while (State.PhaseFourIncidents!.Count > 64) State.PhaseFourIncidents.RemoveAt(0);
        return incident;
    }

    private void PhaseFourTriggerFailure(SectorId sector, Port port, PhaseFourSectorIndustry record,
        PhaseFourIncident incident, PhaseFourIncidentRisk risk)
    {
        if (incident.Stage is PhaseFourIncidentStage.Downtime or PhaseFourIncidentStage.UnderRepair or
            PhaseFourIncidentStage.Failed or PhaseFourIncidentStage.Rebuilt or PhaseFourIncidentStage.Resolved) return;
        incident.Stage = PhaseFourIncidentStage.Downtime;
        incident.StartedTick = State.Tick;
        incident.RiskPercent = risk.RiskPercent;
        incident.Severity = risk.RiskPercent;
        incident.Avoidable = risk.Avoidable || incident.WarningTick > 0;
        incident.Kind = risk.Kind;
        incident.Facility = PhaseFourAffectedFacility(port);
        incident.RootCause = PhaseFourTrim($"Risk {risk.RiskPercent}% ({risk.Factors}); warned at tick {incident.WarningTick}.", 240);
        incident.RepairSeconds = 30;
        incident.DowntimeUntilTick = State.Tick + 30L * PhaseFourTicksPerSecond;
        port.Processing.IndustrialWear = 1f;
        port.Processing.ThermalLoad = Math.Max(port.Processing.ThermalLoad, 0.92f);
        port.Processing.ThermalThrottled = true;
        port.Processing.DrydockReadiness = 0f;
        var material = risk.Kind switch
        {
            PhaseFourIncidentKind.WasteSpill => Material.Cells,
            PhaseFourIncidentKind.EnergyShortage => Material.Cells,
            PhaseFourIncidentKind.FeedstockShortage => Material.Ore,
            PhaseFourIncidentKind.Overload => Material.Alloy,
            _ => Material.Alloy
        };
        var lost = Math.Min(2, Math.Max(0, port.Stock[material]));
        var wasteCredits = 0;
        if (lost > 0)
        {
            port.Stock = port.Stock.Add(material, -lost);
            RecordStockFlow(port, material, StockPool.Depot, -lost);
            RecordEconomy(EconomyEntryKind.Destruction, sector, Banner.Freehold, EconomyAccount.Depot,
                EconomyAccount.Consumed, material: material, units: lost);
            wasteCredits = lost * Math.Max(1, Catalog.BasePrice(material));
            var entries = State.PhaseFourWaste ??= [];
            entries.Add(new PhaseFourWasteEntry
            {
                Sector = sector, Material = material, Units = lost, Credits = wasteCredits, Tick = State.Tick, Cause = risk.Kind
            });
            while (entries.Count > 256) entries.RemoveAt(0);
            record.WasteTotal += lost;
            incident.WastedMaterial = material;
            incident.WastedUnits += lost;
            incident.WastedCredits += wasteCredits;
        }
        record.DowntimeUntilTick = incident.DowntimeUntilTick;
        record.DowntimeCount++;
        record.WarningRaised = true;
        record.RootCause = incident.RootCause;
        record.DisabledFacility = incident.Facility.ToString();
        PhaseFourLogStation(sector, "incident-failure", $"{risk.Kind} at {incident.Facility}; downtime {incident.RepairSeconds}s; lost {lost} t");
        EmitFact(SettlementFactKind.ProjectChanged, $"pf-incident:{incident.Id}", $"pf:incident:{incident.Id}:downtime:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: incident.WastedUnits, cost: incident.WastedCredits, material: incident.WastedMaterial,
            origin: sector, destination: sector, detail: PhaseFourTrim($"kind={risk.Kind};facility={incident.Facility};downtime={incident.RepairSeconds};avoidable={incident.Avoidable}", 220));
        PhaseFourMemory(sector, "Industrial Failure", $"Failure at {Catalog.Sector(sector).Name}: {risk.Kind} at {incident.Facility}", -2,
            $"pf:incident:{incident.Id}");
        Report($"Industrial failure at {Catalog.Sector(sector).Name} ({risk.Kind}, {incident.Facility}): downtime {incident.RepairSeconds}s. " +
            $"Root cause: {incident.RootCause}", NoticeKind.Alert);
    }

    private bool PhaseFourShipCanReach(Ship ship, SectorId sector, Banner banner)
    {
        if (ship.Sector == sector) return true;
        return FindLane(ship.Sector, sector, banner, false, out _, out var hops) && hops <= ship.Fuel;
    }

    private void PhaseFourStepContractor(SectorId sector, Port port, PhaseFourSectorIndustry record)
    {
        var incidents = State.PhaseFourIncidents;
        if (incidents is null) return;
        var incident = incidents.LastOrDefault(i => i.Sector == sector &&
            i.Stage is PhaseFourIncidentStage.UnderRepair or PhaseFourIncidentStage.Downtime or PhaseFourIncidentStage.Failed);
        if (incident is null) return;
        if (incident.Stage == PhaseFourIncidentStage.UnderRepair && State.Tick >= incident.UnderRepairUntilTick)
        {
            port.Processing.IndustrialWear = Math.Max(0f, port.Processing.IndustrialWear - 0.55f);
            port.Processing.ThermalLoad = Math.Min(port.Processing.ThermalLoad, 0.30f);
            if (port.Processing.ThermalLoad <= 0.70f) port.Processing.ThermalThrottled = false;
            port.Processing.DrydockReadiness = Math.Max(port.Processing.DrydockReadiness, 0.45f);
            incident.Stage = PhaseFourIncidentStage.Rebuilt;
            incident.Rebuilt = true;
            incident.ClosedTick = State.Tick;
            incident.DeclinedRepair = false;
            record.DowntimeUntilTick = 0;
            record.WarningRaised = false;
            record.ContractorJobs++;
            record.DisabledFacility = null;
            PhaseFourLogStation(sector, "contractor-repair", $"{incident.Contractor ?? "Contractor"} completed repair of {incident.Facility}");
            EmitFact(SettlementFactKind.RepairCompleted, $"pf-contractor:{incident.Id}", $"pf:incident:{incident.Id}:contractor-done:{State.Tick}",
                actor: incident.Contractor ?? Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
                cost: incident.ContractFee, detail: PhaseFourTrim($"facility={incident.Facility};contractor={incident.Contractor}", 200));
            Report($"Contractor {incident.Contractor ?? "rival"} restored {Catalog.Sector(sector).Name} industry.", NoticeKind.Info);
            return;
        }
        if (!incident.DeclinedRepair || incident.Contractor is not null ||
            incident.Stage is not (PhaseFourIncidentStage.Downtime or PhaseFourIncidentStage.Failed)) return;
        var fee = 55 + Math.Max(0, incident.Severity) / 2;
        if (Credits < fee)
        {
            record.ContractorBlocker = $"Freehold treasury cannot fund the {fee} cr contractor fee.";
            return;
        }
        foreach (var banner in Catalog.Banners)
        {
            if (banner == Banner.Freehold || !Enum.IsDefined(banner)) continue;
            if (Between(Banner.Freehold, banner) == Relation.War) continue;
            if (!Accessible(banner, sector) || !PhaseFourAccessAllowed(banner, sector)) continue;
            var faction = Of(banner);
            if (faction.Credits < fee) continue;
            var ship = State.Ships.FirstOrDefault(s => s.Alive && s.Banner == banner && s.Fuel > 0 && PhaseFourShipCanReach(s, sector, banner));
            if (ship is null) continue;
            Of(Banner.Freehold).Credits -= fee;
            faction.Credits = checked(faction.Credits + fee);
            RecordEconomy(EconomyEntryKind.Services, Catalog.Home, banner, EconomyAccount.Faction, EconomyAccount.Faction, fee);
            incident.Contractor = banner.ToString();
            incident.ContractFee = fee;
            incident.Stage = PhaseFourIncidentStage.UnderRepair;
            incident.UnderRepairUntilTick = State.Tick + 10L * PhaseFourTicksPerSecond;
            incident.RepairSeconds = 10;
            incident.RootCause = PhaseFourTrim(incident.RootCause, 240);
            record.ContractorJobs++;
            record.ContractorBlocker = null;
            PhaseFourLogStation(sector, "contractor-take", $"{Catalog.Faction(banner).Name} took the declined repair for {fee} cr with {ship.Name}");
            EmitFact(SettlementFactKind.AgreementChanged, $"pf-contractor:{incident.Id}", $"pf:incident:{incident.Id}:contractor-take:{banner}:{State.Tick}",
                actor: banner.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
                cost: fee, ship: ship.Id, detail: PhaseFourTrim($"facility={incident.Facility};contractor={banner};fee={fee}", 200));
            Report($"Rival contractor {Catalog.Faction(banner).Name} took the declined repair at {Catalog.Sector(sector).Name} for {fee} cr.", NoticeKind.Info);
            return;
        }
        record.ContractorBlocker = "No rival contractor had feasible finances, fleet and access.";
    }

    private void StepPhaseFourIncidents()
    {
        if (State.PhaseFourLastIncidentTick > 0 && State.Tick < State.PhaseFourLastIncidentTick + PhaseFourIncidentIntervalTicks) return;
        State.PhaseFourLastIncidentTick = State.Tick;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold } port || port.Level < 1 || !port.Has(Facility.Relay)) continue;
            var record = PhaseFourIndustryRecord(sector.Id);
            if (record.Quarantined && State.Tick >= record.QuarantineUntilTick)
            {
                record.Quarantined = false;
                record.QuarantineUntilTick = 0;
                if (PhaseFourOpenIncident(sector.Id) is { Stage: PhaseFourIncidentStage.Quarantined } quarantined)
                {
                    quarantined.Stage = PhaseFourIncidentStage.Resolved;
                    quarantined.ClosedTick = State.Tick;
                }
                PhaseFourLogStation(sector.Id, "quarantine-lifted", "Quarantine period ended");
            }
            PhaseFourStepContractor(sector.Id, port, record);
            if (State.PhaseFourIncidents is { } all)
            {
                var down = all.LastOrDefault(i => i.Sector == sector.Id && i.Stage == PhaseFourIncidentStage.Downtime &&
                    State.Tick >= i.DowntimeUntilTick + 30L * PhaseFourTicksPerSecond);
                if (down is not null)
                {
                    down.Stage = PhaseFourIncidentStage.Failed;
                    down.FacilityDisabled = down.Facility.ToString();
                    record.DisabledFacility = down.FacilityDisabled;
                    record.DowntimeUntilTick = 0;
                    PhaseFourLogStation(sector.Id, "incident-failed", $"{down.Kind} at {down.Facility} passed downtime without repair");
                    EmitFact(SettlementFactKind.ProjectChanged, $"pf-incident:{down.Id}", $"pf:incident:{down.Id}:failed:{State.Tick}",
                        actor: Banner.Freehold.ToString(), receiver: sector.Id.Value.ToString(), beneficiary: Banner.Freehold,
                        detail: PhaseFourTrim($"kind={down.Kind};facility={down.Facility};stage=Failed", 200));
                    Report($"Industrial incident {down.Id} at {Catalog.Sector(sector.Id).Name} is now Failed; rebuild {down.Facility} to recover.", NoticeKind.Alert);
                }
            }
            var risk = PhaseFourIncidentRiskAt(sector.Id);
            record.RiskPercent = risk.RiskPercent;
            record.RiskKind = risk.Kind;
            record.Overload = risk.Overload;
            record.LastScanTick = State.Tick;
            var open = PhaseFourOpenIncident(sector.Id);
            if (record.Quarantined) continue;
            if (open is { Stage: PhaseFourIncidentStage.Downtime or PhaseFourIncidentStage.UnderRepair or
                PhaseFourIncidentStage.Failed or PhaseFourIncidentStage.Quarantined }) continue;
            if (risk.RiskPercent >= 60 && open is null)
            {
                var created = PhaseFourNewIncident(sector.Id, port, risk);
                record.WarningRaised = true;
                record.RootCause = created.RootCause;
                PhaseFourLogStation(sector.Id, "incident-warning", $"{risk.Kind} risk {risk.RiskPercent}%");
                EmitFact(SettlementFactKind.ProjectChanged, $"pf-incident:{created.Id}", $"pf:incident:{created.Id}:warning:{State.Tick}",
                    actor: Banner.Freehold.ToString(), receiver: sector.Id.Value.ToString(), beneficiary: Banner.Freehold,
                    detail: PhaseFourTrim($"kind={risk.Kind};risk={risk.RiskPercent};avoidable={risk.Avoidable}", 200));
                Report($"Industrial warning at {Catalog.Sector(sector.Id).Name}: {risk.Kind} risk {risk.RiskPercent}% ({risk.Factors}). " +
                    "Maintain, quarantine or repair to avoid failure.", NoticeKind.Alert);
                open = created;
            }
            else if (open is { Stage: PhaseFourIncidentStage.Warning } warning)
            {
                warning.RiskPercent = risk.RiskPercent;
                if (risk.RiskPercent < 40)
                {
                    warning.Stage = PhaseFourIncidentStage.Resolved;
                    warning.ClosedTick = State.Tick;
                    record.WarningRaised = false;
                    PhaseFourLogStation(sector.Id, "incident-cleared", $"{warning.Kind} risk fell to {risk.RiskPercent}%");
                }
            }
            var shouldFail = risk.RiskPercent >= 90 ||
                (open is { Stage: PhaseFourIncidentStage.Warning } stale && risk.RiskPercent >= 70 &&
                 State.Tick >= stale.WarningTick + 30L * PhaseFourTicksPerSecond);
            if (shouldFail)
            {
                var failure = open ?? PhaseFourNewIncident(sector.Id, port, risk);
                PhaseFourTriggerFailure(sector.Id, port, record, failure, risk);
            }
        }
    }

    public ActionResult PhaseFourMaintainIndustry(SectorId sector)
    {
        if (!PhaseFourInhabited(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Maintain industry at an inhabited Freehold settlement.");
        if (!port.Has(Facility.Refinery) && !port.Has(Facility.Shipyard) && !port.Has(Facility.Depot))
            return ActionResult.Reject("No industrial facility to maintain at this station.");
        var record = PhaseFourIndustryRecord(sector);
        if (record.Quarantined) return ActionResult.Reject("Release the industrial quarantine before maintenance.");
        if (port.Funds < 25) return ActionResult.Reject($"Station needs 25 cr for maintenance (has {port.Funds} cr).");
        if (DepotSpendable(port, Material.Alloy, PortSupplyPriority.Survival) < 1)
            return ActionResult.Reject("Depot needs 1 Alloy for maintenance.");
        port.Funds -= 25;
        port.Stock = port.Stock.Add(Material.Alloy, -1);
        RecordStockFlow(port, Material.Alloy, StockPool.Depot, -1);
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + 25);
        RecordEconomy(EconomyEntryKind.StationUpkeep, sector, Banner.Freehold, EconomyAccount.Exchange, EconomyAccount.Faction, 25);
        RecordEconomy(EconomyEntryKind.StationUpkeep, sector, Banner.Freehold, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Alloy, units: 1);
        port.Processing.IndustrialWear = Math.Max(0f, port.Processing.IndustrialWear - 0.35f);
        port.Processing.ThermalLoad = Math.Max(0f, port.Processing.ThermalLoad - 0.25f);
        if (port.Processing.ThermalLoad <= 0.70f) port.Processing.ThermalThrottled = false;
        port.Processing.DrydockReadiness = Math.Max(port.Processing.DrydockReadiness, 0.45f);
        record.MaintenanceCount++;
        if (PhaseFourOpenIncident(sector) is { Stage: PhaseFourIncidentStage.Warning } warning)
        {
            warning.Stage = PhaseFourIncidentStage.Resolved;
            warning.ClosedTick = State.Tick;
            record.WarningRaised = false;
        }
        var risk = PhaseFourIncidentRiskAt(sector);
        record.RiskPercent = risk.RiskPercent;
        record.RiskKind = risk.Kind;
        PhaseFourLogStation(sector, "maintenance", $"Maintenance 25 cr + 1 Alloy; risk {risk.RiskPercent}%");
        PhaseFourMemory(sector, "Industrial Maintenance", $"Maintained industry at {Catalog.Sector(sector).Name}; risk {risk.RiskPercent}%", 1,
            $"pf:maintain:{sector.Value}:{State.Tick}");
        return ActionResult.Accept($"Maintained industry at {Catalog.Sector(sector).Name}: 25 cr + 1 Alloy; risk is now {risk.RiskPercent}% ({risk.Factors}).");
    }

    public ActionResult PhaseFourQuarantineIndustry(SectorId sector)
    {
        if (!PhaseFourInhabited(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Quarantine an inhabited Freehold settlement.");
        var record = PhaseFourIndustryRecord(sector);
        if (record.Quarantined) return ActionResult.Reject("Industry is already quarantined.");
        var risk = PhaseFourIncidentRiskAt(sector);
        var open = PhaseFourOpenIncident(sector);
        if (risk.RiskPercent < 30 && open is null)
            return ActionResult.Reject("No industrial hazard needs quarantine.");
        if (port.Funds < 15) return ActionResult.Reject($"Quarantine needs 15 cr (has {port.Funds} cr).");
        port.Funds -= 15;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + 15);
        RecordEconomy(EconomyEntryKind.Services, sector, Banner.Freehold, EconomyAccount.Exchange, EconomyAccount.Faction, 15);
        record.Quarantined = true;
        record.QuarantineUntilTick = State.Tick + 90L * PhaseFourTicksPerSecond;
        record.WarningRaised = false;
        if (open is { Stage: PhaseFourIncidentStage.Warning or PhaseFourIncidentStage.Active } isolate)
            isolate.Stage = PhaseFourIncidentStage.Quarantined;
        PhaseFourLogStation(sector, "quarantine", $"Quarantine paid 15 cr; isolate until tick {record.QuarantineUntilTick}");
        EmitFact(SettlementFactKind.ProjectChanged, $"pf-quarantine:{sector.Value}", $"pf:quarantine:{sector.Value}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
            cost: 15, detail: PhaseFourTrim($"quarantined=true;risk={risk.RiskPercent};factors={risk.Factors}", 200));
        return ActionResult.Accept($"Industry quarantined at {Catalog.Sector(sector).Name} for 90s; incident risk contained while isolated.");
    }

    public ActionResult PhaseFourReleaseQuarantine(SectorId sector)
    {
        if (!Valid(sector) || State.PhaseFourIndustry?.Find(r => r.Sector == sector) is not { Quarantined: true } record)
            return ActionResult.Reject("Industry is not quarantined.");
        record.Quarantined = false;
        record.QuarantineUntilTick = 0;
        if (PhaseFourOpenIncident(sector) is { Stage: PhaseFourIncidentStage.Quarantined } isolate)
        {
            isolate.Stage = PhaseFourIncidentStage.Resolved;
            isolate.ClosedTick = State.Tick;
        }
        PhaseFourLogStation(sector, "quarantine-lifted", "Quarantine released early");
        return ActionResult.Accept($"Quarantine released at {Catalog.Sector(sector).Name}; normal monitoring resumes.");
    }

    public ActionResult PhaseFourRepairIndustry(SectorId sector)
    {
        if (!PhaseFourInhabited(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Repair industry at an inhabited Freehold settlement.");
        var record = PhaseFourIndustryRecord(sector);
        var incident = PhaseFourOpenIncident(sector);
        if (incident is null || incident.Stage is not (PhaseFourIncidentStage.Downtime or PhaseFourIncidentStage.UnderRepair))
            return ActionResult.Reject("No downtime incident is waiting for repair.");
        if (incident.Contractor is not null)
            return ActionResult.Reject("A rival contractor is already repairing this incident.");
        if (Credits < 60) return ActionResult.Reject($"Repair needs 60 cr; have {Credits:N0} cr.");
        if (DepotSpendable(port, Material.Alloy, PortSupplyPriority.Industry) < 2)
            return ActionResult.Reject("Depot needs 2 Alloy for repairs.");
        Of(Banner.Freehold).Credits -= 60;
        port.Funds = SafeAdd(port.Funds, 60);
        RecordEconomy(EconomyEntryKind.Construction, sector, Banner.Freehold, EconomyAccount.Faction, EconomyAccount.Exchange, 60);
        port.Stock = port.Stock.Add(Material.Alloy, -2);
        RecordStockFlow(port, Material.Alloy, StockPool.Depot, -2);
        RecordEconomy(EconomyEntryKind.Construction, sector, Banner.Freehold, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Alloy, units: 2);
        port.Processing.IndustrialWear = Math.Max(0f, port.Processing.IndustrialWear - 0.55f);
        port.Processing.ThermalLoad = Math.Min(port.Processing.ThermalLoad, 0.30f);
        if (port.Processing.ThermalLoad <= 0.70f) port.Processing.ThermalThrottled = false;
        port.Processing.DrydockReadiness = Math.Max(port.Processing.DrydockReadiness, 0.60f);
        incident.Stage = PhaseFourIncidentStage.Rebuilt;
        incident.Rebuilt = true;
        incident.DeclinedRepair = false;
        incident.ClosedTick = State.Tick;
        record.RepairCount++;
        record.DowntimeUntilTick = 0;
        record.WarningRaised = false;
        record.DisabledFacility = null;
        PhaseFourLogStation(sector, "repair", $"Repair 60 cr + 2 Alloy fixed {incident.Facility}");
        EmitFact(SettlementFactKind.RepairCompleted, $"pf-repair:{incident.Id}", $"pf:incident:{incident.Id}:repaired:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold, cost: 60,
            detail: PhaseFourTrim($"facility={incident.Facility};kind={incident.Kind}", 200));
        PhaseFourMemory(sector, "Industrial Repair", $"Repaired {incident.Facility} at {Catalog.Sector(sector).Name}", 1,
            $"pf:repair:{incident.Id}");
        return ActionResult.Accept($"Repaired {incident.Facility} at {Catalog.Sector(sector).Name} for 60 cr + 2 Alloy; downtime cleared.");
    }

    public ActionResult PhaseFourRebuildIndustry(SectorId sector)
    {
        if (!PhaseFourInhabited(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Rebuild industry at an inhabited Freehold settlement.");
        var record = PhaseFourIndustryRecord(sector);
        var incident = PhaseFourOpenIncident(sector);
        if (incident is null || incident.Stage != PhaseFourIncidentStage.Failed)
            return ActionResult.Reject("No failed facility is waiting for a rebuild.");
        if (Credits < 120) return ActionResult.Reject($"Rebuild needs 120 cr; have {Credits:N0} cr.");
        if (DepotSpendable(port, Material.Alloy, PortSupplyPriority.Industry) < 3 ||
            DepotSpendable(port, Material.Cells, PortSupplyPriority.Industry) < 2)
            return ActionResult.Reject("Rebuild needs 3 Alloy and 2 Cells in the depot.");
        Of(Banner.Freehold).Credits -= 120;
        port.Funds = SafeAdd(port.Funds, 120);
        RecordEconomy(EconomyEntryKind.Construction, sector, Banner.Freehold, EconomyAccount.Faction, EconomyAccount.Exchange, 120);
        port.Stock = port.Stock.Add(Material.Alloy, -3).Add(Material.Cells, -2);
        RecordStockFlow(port, Material.Alloy, StockPool.Depot, -3);
        RecordStockFlow(port, Material.Cells, StockPool.Depot, -2);
        RecordEconomy(EconomyEntryKind.Construction, sector, Banner.Freehold, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Alloy, units: 3);
        RecordEconomy(EconomyEntryKind.Construction, sector, Banner.Freehold, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Cells, units: 2);
        port.Processing.IndustrialWear = 0f;
        port.Processing.ThermalLoad = 0.15f;
        port.Processing.ThermalThrottled = false;
        port.Processing.DrydockReadiness = Math.Max(port.Processing.DrydockReadiness, 0.75f);
        if (port.MaximumIntegrity > 0)
            port.Integrity = Math.Min(port.MaximumIntegrity, Math.Max(1, port.Integrity) + 20);
        incident.Stage = PhaseFourIncidentStage.Rebuilt;
        incident.Rebuilt = true;
        incident.RebuildCount++;
        incident.ClosedTick = State.Tick;
        incident.DeclinedRepair = false;
        incident.FacilityDisabled = null;
        record.RebuildCount++;
        record.RepairCount++;
        record.DowntimeUntilTick = 0;
        record.WarningRaised = false;
        record.DisabledFacility = null;
        record.RootCause = null;
        PhaseFourLogStation(sector, "rebuild", $"Rebuilt {incident.Facility} for 120 cr + 3 Alloy + 2 Cells");
        EmitFact(SettlementFactKind.ProjectChanged, $"pf-rebuild:{incident.Id}", $"pf:incident:{incident.Id}:rebuilt:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold, cost: 120,
            detail: PhaseFourTrim($"facility={incident.Facility};rebuild=true;kind={incident.Kind}", 200));
        PhaseFourMemory(sector, "Industrial Rebuild", $"Rebuilt {incident.Facility} at {Catalog.Sector(sector).Name}", 2,
            $"pf:rebuild:{incident.Id}");
        return ActionResult.Accept($"Rebuilt {incident.Facility} at {Catalog.Sector(sector).Name} for 120 cr, 3 Alloy and 2 Cells; " +
            "wear reset and dock readiness restored.");
    }

    public ActionResult PhaseFourDeclineRepair(SectorId sector)
    {
        if (!Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold })
            return ActionResult.Reject("Decline repairs only at a Freehold station.");
        var incident = PhaseFourOpenIncident(sector);
        if (incident is null || incident.Stage is not (PhaseFourIncidentStage.Downtime or PhaseFourIncidentStage.Failed))
            return ActionResult.Reject("No downtime or failed incident is available to decline.");
        if (incident.DeclinedRepair) return ActionResult.Reject("Repair was already declined for this incident.");
        incident.DeclinedRepair = true;
        var record = PhaseFourIndustryRecord(sector);
        record.DeclinedRepairs++;
        PhaseFourLogStation(sector, "repair-declined", $"Declined repair of {incident.Facility}; rival contractor may take it");
        EmitFact(SettlementFactKind.AgreementChanged, $"pf-decline:{incident.Id}", $"pf:incident:{incident.Id}:declined:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
            detail: PhaseFourTrim($"facility={incident.Facility};declined=true", 200));
        return ActionResult.Accept($"Declined repair of {incident.Facility} at {Catalog.Sector(sector).Name}; rivals with feasible finances, fleet and access may take the contract.");
    }

    public IReadOnlyList<PhaseFourWasteEntry> PhaseFourWasteLedger(SectorId sector) =>
        (State.PhaseFourWaste ?? []).Where(w => w.Sector == sector).OrderBy(w => w.Tick).ToList();

    public string? PhaseFourContractorBlocker(SectorId sector) =>
        State.PhaseFourIndustry?.Find(r => r.Sector == sector)?.ContractorBlocker;

    public PhaseFourRootCauseReport PhaseFourRootCauseReportFor(SectorId sector)
    {
        var risk = PhaseFourIncidentRiskAt(sector);
        var incident = PhaseFourIncidentReport(sector);
        var record = State.PhaseFourIndustry?.Find(r => r.Sector == sector);
        if (incident is null)
            return new(sector, risk.Kind, record?.RootCause ?? risk.Factors, risk.Avoidable, risk.RiskPercent, 0, 0, 0, risk.Factors);
        return new(sector, incident.Kind, incident.RootCause ?? risk.Factors, incident.Avoidable, incident.RiskPercent,
            incident.RepairSeconds, incident.WastedUnits, incident.WastedCredits, risk.Factors);
    }

    // ---- 4F company identity, sponsor decisions, exceptions and ignored work ------------------

    public PhaseFourCompanyIdentity PhaseFourIdentity()
    {
        var identity = State.PhaseFourCompany ??= new PhaseFourCompanyIdentity();
        identity.CredentialTier = PhaseFourArray(identity.CredentialTier, 6);
        identity.BranchReliability = PhaseFourArray(identity.BranchReliability, 6);
        identity.BranchInfluence = PhaseFourArray(identity.BranchInfluence, 6);
        identity.BranchTrust = PhaseFourArray(identity.BranchTrust, 6);
        identity.BranchFailures = PhaseFourArray(identity.BranchFailures, 6);
        identity.Trust = Math.Clamp(identity.Trust, 0, 100);
        identity.Influence = Math.Clamp(identity.Influence, 0, 100);
        identity.ReliabilityPercent = Math.Clamp(identity.ReliabilityPercent, 0, 100);
        for (var i = 0; i < 6; i++)
        {
            identity.CredentialTier[i] = Math.Clamp(identity.CredentialTier[i], 0, 3);
            identity.BranchReliability[i] = Math.Clamp(identity.BranchReliability[i], 0, 100);
            identity.BranchInfluence[i] = Math.Clamp(identity.BranchInfluence[i], 0, 100);
            identity.BranchTrust[i] = Math.Clamp(identity.BranchTrust[i], 0, 100);
            identity.BranchFailures[i] = Math.Max(0, identity.BranchFailures[i]);
        }
        return identity;
    }

    public static int PhaseFourSponsorFee(Banner sponsor) => sponsor switch
    {
        Banner.Meridian => 150,
        Banner.Cinder => 120,
        Banner.Vesper => 100,
        _ => 0
    };

    private static int PhaseFourSponsorTrustGain(Banner sponsor) => sponsor switch
    {
        Banner.Meridian => 8,
        Banner.Cinder => 5,
        Banner.Vesper => 6,
        _ => 0
    };

    private static int PhaseFourSponsorInfluenceGain(Banner sponsor) => sponsor switch
    {
        Banner.Meridian => 10,
        Banner.Cinder => 8,
        Banner.Vesper => 9,
        _ => 0
    };

    private static Branch PhaseFourSponsorBranch(Banner sponsor) => sponsor switch
    {
        Banner.Meridian => Branch.Industry,
        Banner.Cinder => Branch.Security,
        Banner.Vesper => Branch.Prospect,
        _ => Branch.Passage
    };

    public IReadOnlyList<PhaseFourSponsorOption> PhaseFourSponsorOptions()
    {
        var identity = PhaseFourIdentity();
        var list = new List<PhaseFourSponsorOption>();
        foreach (var sponsor in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper })
        {
            var fee = PhaseFourSponsorFee(sponsor);
            string? blocker = null;
            if (identity.SponsorChosen && identity.Sponsor == sponsor) blocker = $"{Catalog.Faction(sponsor).Name} is already the sponsor.";
            else if (Between(Banner.Freehold, sponsor) == Relation.War) blocker = "At war with this house.";
            else if (StandingWith(sponsor) <= StandingEmbargo) blocker = "This house is under embargo.";
            else if (Credits < fee) blocker = $"Sponsor decision needs {fee:N0} cr; have {Credits:N0} cr.";
            list.Add(new PhaseFourSponsorOption(sponsor, fee, PhaseFourSponsorTrustGain(sponsor),
                PhaseFourSponsorInfluenceGain(sponsor), blocker is null, blocker));
        }
        return list;
    }

    private void PhaseFourRecordDecision(string kind, Branch branch, Banner sponsor, int cost, string detail)
    {
        var list = State.PhaseFourDecisions ??= [];
        list.Add(new PhaseFourDecisionRecord
        {
            Tick = State.Tick, Kind = PhaseFourTrim(kind, 32), Branch = branch,
            Sponsor = Enum.IsDefined(sponsor) ? sponsor : Banner.Freehold, Cost = Math.Max(0, cost),
            Detail = PhaseFourTrim(detail, 160)
        });
        while (list.Count > 64) list.RemoveAt(0);
    }

    public ActionResult PhaseFourChooseSponsor(Banner sponsor)
    {
        if (sponsor == Banner.Freehold || !Enum.IsDefined(sponsor))
            return ActionResult.Reject("Choose a foreign sponsor house.");
        var identity = PhaseFourIdentity();
        if (identity.SponsorChosen && identity.Sponsor == sponsor)
            return ActionResult.Reject($"{Catalog.Faction(sponsor).Name} is already the company sponsor.");
        var option = PhaseFourSponsorOptions().FirstOrDefault(o => o.Sponsor == sponsor);
        if (!option.Eligible) return ActionResult.Reject(option.Blocker ?? "Sponsor option is unavailable.");
        if (Credits < option.Fee)
            return ActionResult.Reject($"Sponsor decision needs {option.Fee:N0} cr; have {Credits:N0} cr.");
        Of(Banner.Freehold).Credits -= option.Fee;
        var sponsorFaction = Of(sponsor);
        sponsorFaction.Credits = checked(sponsorFaction.Credits + option.Fee);
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Faction, option.Fee);
        var previous = identity.SponsorChosen ? identity.Sponsor : (Banner?)null;
        identity.Sponsor = sponsor;
        identity.SponsorChosen = true;
        identity.Trust = Math.Clamp(identity.Trust + option.TrustGain, 0, 100);
        identity.Influence = Math.Clamp(identity.Influence + option.InfluenceGain, 0, 100);
        var branch = PhaseFourSponsorBranch(sponsor);
        var idx = (int)branch;
        identity.BranchInfluence[idx] = Math.Clamp(identity.BranchInfluence[idx] + 8, 0, 100);
        identity.BranchTrust[idx] = Math.Clamp(identity.BranchTrust[idx] + 5, 0, 100);
        PhaseFourRecordDecision("sponsor", branch, sponsor, option.Fee,
            previous is null ? $"Sponsor set to {Catalog.Faction(sponsor).Name}" : $"Sponsor switched from {Catalog.Faction(previous.Value).Name} to {Catalog.Faction(sponsor).Name}");
        EmitFact(SettlementFactKind.AgreementChanged, $"sponsor:{sponsor}", $"pf:sponsor:{sponsor}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sponsor.ToString(), beneficiary: Banner.Freehold,
            cost: option.Fee, detail: PhaseFourTrim($"sponsor={sponsor};previous={previous};branch={branch};trust={identity.Trust};influence={identity.Influence}", 200));
        return ActionResult.Accept($"Company sponsor set to {Catalog.Faction(sponsor).Name} for {option.Fee} cr: " +
            $"trust {identity.Trust}, influence {identity.Influence}, {branch} branch credentials strengthened.");
    }

    public PhaseFourCredentialQuote PhaseFourCredentialQuoteFor(Branch branch)
    {
        if (!Enum.IsDefined(branch)) return new(branch, false, 0, 0, 1, "Choose a valid branch.");
        var identity = PhaseFourIdentity();
        var idx = (int)branch;
        var tier = Math.Clamp(identity.CredentialTier[idx], 0, 3);
        var summary = CompanySummary(branch);
        var required = tier + 1;
        string? blocker = null;
        if (branch == Branch.Passage) blocker = "Passage is guidance, not a credentialed branch.";
        else if (tier >= 3) blocker = "Credential is already at tier III.";
        else if (summary.VerifiedServices < required)
            blocker = $"Needs {required} verified {branch} service(s); record shows {summary.VerifiedServices}.";
        var cost = 80 * required;
        if (blocker is null && Credits < cost)
            blocker = $"Credential upgrade needs {cost:N0} cr; have {Credits:N0} cr.";
        return new(branch, blocker is null, tier, cost, required, blocker);
    }

    public ActionResult PhaseFourUpgradeBranchCredential(Branch branch)
    {
        var quote = PhaseFourCredentialQuoteFor(branch);
        if (!quote.Eligible) return ActionResult.Reject(quote.Blocker ?? "Credential is unavailable.");
        Of(Banner.Freehold).Credits -= quote.Cost;
        PayCivic(EconomyEntryKind.Services, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, quote.Cost);
        var identity = PhaseFourIdentity();
        var idx = (int)branch;
        identity.CredentialTier[idx] = Math.Min(3, quote.Tier + 1);
        identity.BranchInfluence[idx] = Math.Clamp(identity.BranchInfluence[idx] + 8, 0, 100);
        identity.BranchTrust[idx] = Math.Clamp(identity.BranchTrust[idx] + 5, 0, 100);
        PhaseFourRecordDecision("branch-credential", branch, identity.SponsorChosen ? identity.Sponsor : Banner.Freehold,
            quote.Cost, $"{branch} credential advanced to tier {identity.CredentialTier[idx]}");
        EmitFact(SettlementFactKind.AgreementChanged, $"credential:{branch}", $"pf:credential:{branch}:{identity.CredentialTier[idx]}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: branch.ToString(), beneficiary: Banner.Freehold, cost: quote.Cost,
            detail: PhaseFourTrim($"branch={branch};tier={identity.CredentialTier[idx]};services={quote.RequiredServices}", 200));
        return ActionResult.Accept($"{branch} credential advanced to tier {identity.CredentialTier[idx]} for {quote.Cost} cr; " +
            "branch influence and trust raised.");
    }

    public PhaseFourBranchStandingInfo PhaseFourBranchStandingOf(Branch branch)
    {
        if (!Enum.IsDefined(branch)) return new(branch, 0, 0, 0, 0, Banner.Freehold, 0, 0, "Choose a valid branch.");
        var identity = PhaseFourIdentity();
        var idx = (int)branch;
        var summary = CompanySummary(branch);
        var failures = Math.Max(0, identity.BranchFailures[idx]);
        var reliability = Math.Clamp(45 + summary.VerifiedServices * 3 + identity.BranchTrust[idx] / 4 - failures * 10, 0, 100);
        var influence = Math.Clamp(10 + Math.Clamp(identity.CredentialTier[idx], 0, 3) * 12 + identity.BranchInfluence[idx] +
            (identity.SponsorChosen && PhaseFourSponsorBranch(identity.Sponsor) == branch ? 10 : 0), 0, 100);
        var sponsorBonus = identity.SponsorChosen ? Math.Clamp(StandingWith(identity.Sponsor) / 4, -10, 15) : 0;
        var trust = Math.Clamp(50 + summary.VerifiedServices + identity.BranchTrust[idx] / 2 - failures * 6 + sponsorBonus, 0, 100);
        var blocker = PhaseFourCredentialQuoteFor(branch).Blocker;
        return new(branch, Math.Clamp(identity.CredentialTier[idx], 0, 3), reliability, influence, trust,
            identity.SponsorChosen ? identity.Sponsor : Banner.Freehold, summary.VerifiedServices, failures, blocker);
    }

    private ActionResult PhaseFourExecuteDelegatedWork(SectorId sector, int cost, out string message)
    {
        message = "";
        if (!Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
        {
            message = "Delegated work needs a Freehold port.";
            return ActionResult.Reject(message);
        }
        if (creditsOverflow(port.Funds, cost))
        {
            message = "Station treasury is full.";
            return ActionResult.Reject(message);
        }
        if (Credits < cost)
        {
            message = $"Treasury cannot fund {cost:N0} cr.";
            return ActionResult.Reject(message);
        }
        Of(Banner.Freehold).Credits -= cost;
        port.Funds += cost;
        RecordEconomy(EconomyEntryKind.Services, sector, Banner.Freehold, EconomyAccount.Faction, EconomyAccount.Exchange, cost);
        port.Processing.IndustrialWear = Math.Max(0f, port.Processing.IndustrialWear - 0.12f);
        port.Processing.ThermalLoad = Math.Max(0f, port.Processing.ThermalLoad - 0.08f);
        if (port.Processing.ThermalLoad <= 0.70f) port.Processing.ThermalThrottled = false;
        if (PhaseFourOpenIncident(sector) is { Stage: PhaseFourIncidentStage.Warning } warning)
        {
            warning.Stage = PhaseFourIncidentStage.Resolved;
            warning.ClosedTick = State.Tick;
            PhaseFourIndustryRecord(sector).WarningRaised = false;
        }
        PhaseFourLogStation(sector, "delegated-work", $"Paid {cost} cr; wear and temperature reduced");
        message = $"Delegated work at {Catalog.Sector(sector).Name} completed for {cost:N0} cr from treasury.";
        return ActionResult.Accept(message);

        static bool creditsOverflow(int funds, int value) => (long)funds + value > int.MaxValue;
    }

    public ActionResult PhaseFourRequestDelegatedWork(SectorId sector, int cost, bool exclusive, bool dangerous, string description)
    {
        if (!PhaseFourInhabited(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Delegated work needs an inhabited Freehold settlement.");
        if (cost is < 1 or > 5000) return ActionResult.Reject("Work cost must be 1–5000 cr.");
        var policy = State.Delegations?.Find(p => p.Scope == DelegationScope.Purchases);
        var pending = (State.PhaseFourObligations ?? []).FirstOrDefault(o => !o.Fulfilled && !o.Breached &&
            o.RequiresApproval && !o.Approved && State.Tick < o.ExpiresTick);
        string? reason = null;
        PhaseFourExceptionKind kind = default;
        if (exclusive)
        {
            reason = "Exclusive obligation requires explicit approval.";
            kind = PhaseFourExceptionKind.DelegatedExclusive;
        }
        else if (pending is not null)
        {
            reason = $"Exclusive obligation {pending.Id} ({pending.Description}) awaits explicit approval.";
            kind = PhaseFourExceptionKind.ExclusiveObligation;
        }
        else if (policy is null)
        {
            reason = "No Purchases delegation policy is configured; explicit approval required.";
            kind = PhaseFourExceptionKind.NoPolicy;
        }
        else if (dangerous && !policy.AllowDanger)
        {
            reason = "Dangerous work is blocked by delegation policy.";
            kind = PhaseFourExceptionKind.DangerBlocked;
        }
        else if (cost > policy.SpendingCap)
        {
            reason = $"Cost {cost} cr exceeds the {policy.SpendingCap} cr delegation cap.";
            kind = PhaseFourExceptionKind.DelegatedCap;
        }
        else if (Credits - cost < policy.ProtectedReserve)
        {
            reason = $"Protected reserve of {policy.ProtectedReserve} cr would be breached.";
            kind = PhaseFourExceptionKind.DelegatedCap;
        }
        if (reason is null)
        {
            var result = PhaseFourExecuteDelegatedWork(sector, cost, out _);
            if (result.Ok)
                PhaseFourRecordDecision("delegated-work", Branch.Industry, PhaseFourIdentity().SponsorChosen ? PhaseFourIdentity().Sponsor : Banner.Freehold,
                    cost, description);
            return result;
        }
        var exceptions = State.PhaseFourExceptions ??= [];
        var exception = new PhaseFourException
        {
            Id = ++State.PhaseFourNextExceptionId, Kind = kind, Scope = DelegationScope.Purchases, Sector = sector,
            Cost = cost, Exclusive = exclusive, Dangerous = dangerous, ObligationId = pending?.Id ?? 0,
            Description = PhaseFourTrim(description, 80), Reason = PhaseFourTrim(reason + " Queued for explicit approval.", 160),
            CreatedTick = State.Tick
        };
        exceptions.Add(exception);
        while (exceptions.Count > 64) exceptions.RemoveAt(0);
        PhaseFourLogStation(sector, "exception-queued", $"Exception {exception.Id}: {exception.Reason}");
        return ActionResult.Reject($"Exception {exception.Id} queued: {exception.Reason}");
    }

    public IReadOnlyList<PhaseFourException> PhaseFourExceptionQueue() =>
        (State.PhaseFourExceptions ?? []).Where(e => !e.Resolved).OrderBy(e => e.Id).ToList();

    public ActionResult PhaseFourApproveException(int id)
    {
        if (State.PhaseFourExceptions?.Find(e => e.Id == id) is not { } exception)
            return ActionResult.Reject("Select an exception.");
        if (exception.Resolved) return ActionResult.Reject("Exception is already closed.");
        if (Credits < exception.Cost)
            return ActionResult.Reject($"Treasury cannot fund the approved {exception.Cost:N0} cr exception.");
        var result = PhaseFourExecuteDelegatedWork(exception.Sector, exception.Cost, out var message);
        if (!result.Ok) return result;
        exception.Resolved = true;
        exception.Approved = true;
        exception.ResolvedTick = State.Tick;
        var identity = PhaseFourIdentity();
        PhaseFourRecordDecision("exception-approved", Branch.Industry,
            identity.SponsorChosen ? identity.Sponsor : Banner.Freehold, exception.Cost, exception.Description);
        identity.Trust = Math.Clamp(identity.Trust + 1, 0, 100);
        EmitFact(SettlementFactKind.AgreementChanged, $"exception:{exception.Id}", $"pf:exception:{exception.Id}:approved:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: exception.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            cost: exception.Cost, detail: PhaseFourTrim($"kind={exception.Kind};approved=true;{exception.Description}", 200));
        return ActionResult.Accept($"Approved exception {id}: {message}");
    }

    public ActionResult PhaseFourRejectException(int id)
    {
        if (State.PhaseFourExceptions?.Find(e => e.Id == id) is not { } exception)
            return ActionResult.Reject("Select an exception.");
        if (exception.Resolved) return ActionResult.Reject("Exception is already closed.");
        exception.Resolved = true;
        exception.Approved = false;
        exception.ResolvedTick = State.Tick;
        var identity = PhaseFourIdentity();
        var branch = exception.ObligationId > 0
            ? (State.PhaseFourObligations?.Find(o => o.Id == exception.ObligationId)?.Branch ?? Branch.Industry)
            : Branch.Diplomacy;
        var idx = (int)branch;
        identity.BranchTrust[idx] = Math.Max(0, identity.BranchTrust[idx] - 2);
        PhaseFourRecordDecision("exception-rejected", branch,
            identity.SponsorChosen ? identity.Sponsor : Banner.Freehold, 0, exception.Description);
        return ActionResult.Accept($"Rejected exception {id}; no treasury funds were spent.");
    }

    public ActionResult PhaseFourDeclareExclusiveObligation(Branch branch, string description, Banner partner = Banner.Freehold, int termSeconds = 120)
    {
        if (!Enum.IsDefined(branch) || !Enum.IsDefined(partner))
            return ActionResult.Reject("Choose a valid branch and partner.");
        if (termSeconds is < 10 or > 600) return ActionResult.Reject("Exclusive obligation term must be 10–600 s.");
        var obligations = State.PhaseFourObligations ??= [];
        var obligation = new PhaseFourExclusiveObligation
        {
            Id = ++State.PhaseFourNextObligationId, Branch = branch, Partner = partner,
            Description = PhaseFourTrim(string.IsNullOrWhiteSpace(description) ? "Exclusive obligation" : description, 80),
            RequiresApproval = true, CreatedTick = State.Tick, ExpiresTick = State.Tick + termSeconds * PhaseFourTicksPerSecond
        };
        obligations.Add(obligation);
        while (obligations.Count > 32) obligations.RemoveAt(0);
        var identity = PhaseFourIdentity();
        PhaseFourRecordDecision("exclusive-obligation", branch, partner, 0, obligation.Description);
        EmitFact(SettlementFactKind.AgreementChanged, $"obligation:{obligation.Id}", $"pf:obligation:{obligation.Id}:declared:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: partner.ToString(), beneficiary: Banner.Freehold,
            detail: PhaseFourTrim($"branch={branch};approval=required;term={termSeconds}s", 200));
        return ActionResult.Accept($"Exclusive obligation {obligation.Id} declared ({branch}): {obligation.Description} " +
            $"with {Catalog.Faction(partner).Name}; explicit approval is required before related delegated work.");
    }

    public ActionResult PhaseFourApproveExclusiveObligation(int id)
    {
        if (State.PhaseFourObligations?.Find(o => o.Id == id) is not { } obligation)
            return ActionResult.Reject("Select an exclusive obligation.");
        if (obligation.Fulfilled || obligation.Breached) return ActionResult.Reject("Obligation is already closed.");
        if (obligation.Approved) return ActionResult.Reject("Obligation is already explicitly approved.");
        obligation.Approved = true;
        var identity = PhaseFourIdentity();
        PhaseFourRecordDecision("exclusive-approved", obligation.Branch,
            identity.SponsorChosen ? identity.Sponsor : Banner.Freehold, 0, obligation.Description);
        EmitFact(SettlementFactKind.AgreementChanged, $"obligation:{obligation.Id}", $"pf:obligation:{obligation.Id}:approved:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: obligation.Partner.ToString(), beneficiary: Banner.Freehold,
            detail: PhaseFourTrim($"branch={obligation.Branch};approved=true", 200));
        return ActionResult.Accept($"Exclusive obligation {id} explicitly approved; related delegated work may now run.");
    }

    public ActionResult PhaseFourFulfillExclusiveObligation(int id)
    {
        if (State.PhaseFourObligations?.Find(o => o.Id == id) is not { } obligation)
            return ActionResult.Reject("Select an exclusive obligation.");
        if (obligation.Fulfilled || obligation.Breached) return ActionResult.Reject("Obligation is already closed.");
        if (!obligation.Approved) return ActionResult.Reject("Explicit approval is required before fulfilment.");
        obligation.Fulfilled = true;
        obligation.ClosedTick = State.Tick;
        var identity = PhaseFourIdentity();
        var idx = (int)obligation.Branch;
        identity.BranchTrust[idx] = Math.Clamp(identity.BranchTrust[idx] + 4, 0, 100);
        identity.Trust = Math.Clamp(identity.Trust + 2, 0, 100);
        PhaseFourRecordDecision("exclusive-fulfilled", obligation.Branch,
            identity.SponsorChosen ? identity.Sponsor : Banner.Freehold, 0, obligation.Description);
        EmitFact(SettlementFactKind.AgreementChanged, $"obligation:{obligation.Id}", $"pf:obligation:{obligation.Id}:fulfilled:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: obligation.Partner.ToString(), beneficiary: obligation.Partner,
            detail: PhaseFourTrim($"branch={obligation.Branch};fulfilled=true", 200));
        return ActionResult.Accept($"Exclusive obligation {id} fulfilled; branch trust and company trust raised.");
    }

    public IReadOnlyList<PhaseFourExclusiveObligation> PhaseFourPendingObligations() =>
        (State.PhaseFourObligations ?? []).Where(o => !o.Fulfilled && !o.Breached).OrderBy(o => o.Id).ToList();

    public ActionResult PhaseFourIgnoreWork(int opportunityId)
    {
        if (FindOpportunity(opportunityId) is not { } item)
            return ActionResult.Reject("Select an active supply opportunity.");
        if (item.Status is not (OpportunityStatus.Open or OpportunityStatus.Accepted))
            return ActionResult.Reject("Only an open or accepted opportunity can be ignored.");
        var ignored = State.PhaseFourIgnoredWork ??= [];
        if (ignored.Any(r => r.OpportunityId == opportunityId))
            return ActionResult.Reject("That work is already marked ignored.");
        ignored.Add(new PhaseFourIgnoreWorkRecord { OpportunityId = opportunityId, IgnoredTick = State.Tick });
        while (ignored.Count > 64) ignored.RemoveAt(0);
        return ActionResult.Accept($"Ignored supply work {opportunityId}; a rival may complete it after " +
            $"{PhaseFourRivalIgnoreWindowTicks / PhaseFourTicksPerSecond}s.");
    }

    public PhaseFourIgnoreWorkRecord PhaseFourIgnoredWorkStatus(int opportunityId) =>
        State.PhaseFourIgnoredWork?.Find(r => r.OpportunityId == opportunityId) ??
        new PhaseFourIgnoreWorkRecord { OpportunityId = opportunityId, Reason = "Work has not been ignored." };

    private bool PhaseFourTryRivalCompletion(PhaseFourIgnoreWorkRecord record, SupplyOpportunity item,
        PhaseFourCompanyIdentity identity, out string reason)
    {
        reason = "";
        var destinationPort = At(item.Sector).Port;
        if (destinationPort is null || !Valid(item.Sector))
        {
            reason = "Destination port is gone.";
            return false;
        }
        var marketRoom = destinationPort.MarketCapacity - destinationPort.MarketStock.Total;
        var stockRoom = destinationPort.WarehouseCapacity - destinationPort.Stock.Total;
        var useMarket = marketRoom >= item.Units;
        if (!useMarket && stockRoom < item.Units)
        {
            reason = "Destination storage is full.";
            return false;
        }
        foreach (var banner in Catalog.Banners)
        {
            if (banner == Banner.Freehold || !Enum.IsDefined(banner)) continue;
            if (Between(Banner.Freehold, banner) == Relation.War) continue;
            if (!Accessible(banner, item.Sector) || !PhaseFourAccessAllowed(banner, item.Sector)) continue;
            var faction = Of(banner);
            if (faction.Credits < 40) continue;
            var ship = State.Ships.FirstOrDefault(s => s.Alive && s.Banner == banner && s.Fuel > 0 &&
                PhaseFourShipCanReach(s, item.Sector, banner));
            if (ship is null) continue;
            var source = State.Sectors.Where(s => s.Port is { } p && p.Owner == banner &&
                    p.Stock[item.Material] + p.MarketStock[item.Material] >= item.Units)
                .OrderBy(s => s.Id.Value).FirstOrDefault();
            if (source is null) continue;
            var sourcePort = source.Port!;
            var fromStock = Math.Min(item.Units, Math.Max(0, sourcePort.Stock[item.Material]));
            var fromMarket = item.Units - fromStock;
            if (fromStock > 0)
            {
                sourcePort.Stock = sourcePort.Stock.Add(item.Material, -fromStock);
                RecordStockFlow(sourcePort, item.Material, StockPool.Depot, -fromStock);
            }
            if (fromMarket > 0)
            {
                sourcePort.MarketStock = sourcePort.MarketStock.Add(item.Material, -fromMarket);
                RecordStockFlow(sourcePort, item.Material, StockPool.Exchange, -fromMarket);
            }
            if (useMarket)
            {
                destinationPort.MarketStock = destinationPort.MarketStock.Add(item.Material, item.Units);
                RecordStockFlow(destinationPort, item.Material, StockPool.Exchange, item.Units);
                RecordEconomy(EconomyEntryKind.SpotTrade, item.Sector, banner, EconomyAccount.Depot,
                    EconomyAccount.Exchange, material: item.Material, units: item.Units);
            }
            else
            {
                destinationPort.Stock = destinationPort.Stock.Add(item.Material, item.Units);
                RecordStockFlow(destinationPort, item.Material, StockPool.Depot, item.Units);
                RecordEconomy(EconomyEntryKind.SpotTrade, item.Sector, banner, EconomyAccount.Depot,
                    EconomyAccount.Depot, material: item.Material, units: item.Units);
            }
            item.Status = OpportunityStatus.Solved;
            item.Solver = banner.ToString();
            item.ClosedTick = State.Tick;
            item.Revision++;
            if (item.HeldCredits > 0) ReleaseOpportunityHold(item, "SolvedByRival");
            var strategy = Strategic;
            strategy.CommercialInfluence[item.Sector.Value] = Math.Min(100,
                strategy.CommercialInfluence.GetValueOrDefault(item.Sector.Value) + item.Units * 3);
            record.CompletedByRival = true;
            record.CompletedTick = State.Tick;
            record.Rival = banner;
            reason = $"Solved by {Catalog.Faction(banner).Name} from {Catalog.Sector(source.Id).Name} with {ship.Name}.";
            record.Reason = reason;
            identity.Trust = Math.Clamp(identity.Trust - 3, 0, 100);
            identity.BranchTrust[(int)Branch.Transit] = Math.Max(0, identity.BranchTrust[(int)Branch.Transit] - 5);
            identity.BranchFailures[(int)Branch.Transit] = Math.Min(10000, identity.BranchFailures[(int)Branch.Transit] + 1);
            PhaseFourRecordDecision("ignored-work", Branch.Transit, banner, 0, reason);
            PhaseFourLogStation(item.Sector, "ignored-work-rival", reason);
            EmitFact(SettlementFactKind.AgreementChanged, $"opportunity:{item.Id}",
                $"opportunity:{item.Id}:rival:{banner}:{State.Tick}", actor: banner.ToString(),
                receiver: item.Sector.Value.ToString(), beneficiary: banner, quantity: item.Units,
                origin: source.Id, destination: item.Sector, material: item.Material,
                detail: PhaseFourTrim($"ignored=true;solver={banner};ship={ship.Id.Value}", 200));
            Report($"Rival {Catalog.Faction(banner).Name} completed ignored supply work at {Catalog.Sector(item.Sector).Name} " +
                $"({item.Units} t {item.Material}).", NoticeKind.Alert);
            return true;
        }
        reason = "No rival had feasible finances, fleet and access.";
        return false;
    }

    private void StepPhaseFourCompany()
    {
        if (State.PhaseFourLastCompanyTick > 0 && State.Tick < State.PhaseFourLastCompanyTick + PhaseFourCompanyIntervalTicks) return;
        State.PhaseFourLastCompanyTick = State.Tick;
        var identity = PhaseFourIdentity();
        if (State.PhaseFourObligations is { } obligations)
        {
            foreach (var obligation in obligations)
            {
                if (obligation.Fulfilled || obligation.Breached || State.Tick < obligation.ExpiresTick) continue;
                obligation.Breached = true;
                obligation.ClosedTick = State.Tick;
                var idx = (int)obligation.Branch;
                identity.BranchFailures[idx] = Math.Min(10000, identity.BranchFailures[idx] + 1);
                identity.BranchTrust[idx] = Math.Max(0, identity.BranchTrust[idx] - 5);
                PhaseFourRecordDecision("obligation-lapsed", obligation.Branch,
                    identity.SponsorChosen ? identity.Sponsor : Banner.Freehold, 0,
                    $"Exclusive obligation {obligation.Id} lapsed without fulfilment.");
                EmitFact(SettlementFactKind.AgreementChanged, $"obligation:{obligation.Id}",
                    $"pf:obligation:{obligation.Id}:lapsed:{State.Tick}", actor: Banner.Freehold.ToString(),
                    receiver: obligation.Partner.ToString(), beneficiary: obligation.Partner,
                    detail: PhaseFourTrim($"branch={obligation.Branch};approved={obligation.Approved};breached=true", 200));
                Report($"Exclusive obligation {obligation.Id} lapsed without fulfilment.", NoticeKind.Alert);
            }
        }
        var reliabilityTotal = 0;
        var influenceTotal = 0;
        for (var i = 0; i < 6; i++)
        {
            var branch = (Branch)i;
            var standing = PhaseFourBranchStandingOf(branch);
            identity.BranchReliability[i] = standing.ReliabilityPercent;
            reliabilityTotal += standing.ReliabilityPercent;
            influenceTotal += standing.Influence;
        }
        identity.ReliabilityPercent = reliabilityTotal / 6;
        identity.Influence = Math.Clamp((identity.Influence + influenceTotal / 6) / 2, 0, 100);
        identity.Trust = Math.Clamp(identity.Trust, 0, 100);
        identity.LastUpdatedTick = State.Tick;
        if (State.PhaseFourIgnoredWork is not { } ignored) return;
        foreach (var record in ignored)
        {
            if (record.CompletedByRival) continue;
            var item = FindOpportunity(record.OpportunityId);
            if (item is null || item.Status is not (OpportunityStatus.Open or OpportunityStatus.Accepted))
            {
                record.Reason ??= "Opportunity is no longer open.";
                continue;
            }
            if (State.Tick < record.IgnoredTick + PhaseFourRivalIgnoreWindowTicks) continue;
            if (PhaseFourTryRivalCompletion(record, item, identity, out var reason)) continue;
            record.Reason = reason;
        }
    }

    public void StepPhaseFourSystems()
    {
        StepPhaseFourLabor();
        StepPhaseFourDemand();
        StepPhaseFourDependence();
        StepPhaseFourTreaties();
        StepPhaseFourJointProjects();
        StepPhaseFourCommissions();
        StepPhaseFourIncidents();
        StepPhaseFourCompany();
    }

    public static bool ValidPhaseFourSystems(CampaignState state)
    {
        if (state is null) return false;
        var tick = state.Tick;
        if (tick < 0) return false;
        if (state.PhaseFourLastLaborTick < 0 || state.PhaseFourLastLaborTick > tick ||
            state.PhaseFourLastDemandTick < 0 || state.PhaseFourLastDemandTick > tick ||
            state.PhaseFourLastDependenceTick < 0 || state.PhaseFourLastDependenceTick > tick ||
            state.PhaseFourLastTreatyTick < 0 || state.PhaseFourLastTreatyTick > tick ||
            state.PhaseFourLastJointTick < 0 || state.PhaseFourLastJointTick > tick ||
            state.PhaseFourLastCommissionTick < 0 || state.PhaseFourLastCommissionTick > tick ||
            state.PhaseFourLastIncidentTick < 0 || state.PhaseFourLastIncidentTick > tick ||
            state.PhaseFourLastCompanyTick < 0 || state.PhaseFourLastCompanyTick > tick ||
            state.PhaseFourNextDemandId < 0 || state.PhaseFourNextTransportId < 0 ||
            state.PhaseFourNextTreatyId < 0 || state.PhaseFourNextJointProjectId < 0 ||
            state.PhaseFourNextLicenseId < 0 || state.PhaseFourNextIncidentId < 0 ||
            state.PhaseFourNextExceptionId < 0 || state.PhaseFourNextObligationId < 0) return false;

        if (state.PhaseFourLabor is { } labor)
        {
            if (labor.Count > Catalog.SectorCount) return false;
            var sectors = new HashSet<int>();
            foreach (var record in labor)
            {
                if (record is null || !Valid(record.Sector) || !sectors.Add(record.Sector.Value)) return false;
                if (record.Jobs is not { Length: 4 } jobs || record.Employed is not { Length: 4 } employed ||
                    record.CommutersByOccupation is not { Length: 4 } commuters) return false;
                for (var i = 0; i < 4; i++)
                    if (jobs[i] < 0 || employed[i] < 0 || commuters[i] < 0 || employed[i] > 10000 || commuters[i] > 10000) return false;
                if (record.Housing is < 0 or > 10000 || record.ThroughputPercent is < 0 or > 100 ||
                    record.TargetThroughputPercent is < 0 or > 100 || record.LastTick < 0 || record.LastTick > tick) return false;
            }
        }
        if (state.PhaseFourDemandOrders is { } orders)
        {
            if (orders.Count > 256) return false;
            var ids = new HashSet<int>();
            foreach (var order in orders)
            {
                if (order is null || order.Id <= 0 || order.Id > state.PhaseFourNextDemandId || !ids.Add(order.Id) ||
                    !Valid(order.Sector) || !Enum.IsDefined(order.Material) || order.Units is < 1 or > 100 ||
                    order.FilledUnits < 0 || order.FilledUnits > order.Units || order.ReservedCredits is < 0 or > 10000 ||
                    order.CostPaid < 0 || order.CreatedTick < 0 || order.CreatedTick > tick || order.ExpiryTick < order.CreatedTick ||
                    order.ClosedTick < 0 || order.ClosedTick > tick || !Enum.IsDefined(order.Stage)) return false;
            }
        }
        if (state.PhaseFourTransportOffers is { } offers)
        {
            if (offers.Count > 64) return false;
            var ids = new HashSet<int>();
            foreach (var offer in offers)
            {
                if (offer is null || offer.Id <= 0 || offer.Id > state.PhaseFourNextTransportId || !ids.Add(offer.Id) ||
                    !Valid(offer.Origin) || !Valid(offer.Destination) || offer.Origin == offer.Destination ||
                    offer.Workers is < 1 or > 20 || !Enum.IsDefined(offer.Occupation) || offer.ReserveCredits is < 0 or > 500 ||
                    offer.CreatedTick < 0 || offer.CreatedTick > tick || offer.ExpiryTick < offer.CreatedTick ||
                    offer.ReservedTick < 0 || offer.ReservedTick > tick || offer.ClosedTick < 0 || offer.ClosedTick > tick ||
                    offer.ReservedShip is { Value: <= 0 } ship || offer.ReservedShip is { } reservedId && reservedId.Value >= state.NextShip)
                    return false;
            }
        }
        if (state.PhaseFourStationHistory is { } history)
        {
            if (history.Count > 256) return false;
            foreach (var entry in history)
                if (entry is null || !Valid(entry.Sector) || entry.Tick < 0 || entry.Tick > tick ||
                    entry.Kind.Length > 24 || entry.Detail.Length > 120 || entry.Population < 0 ||
                    entry.ThroughputPercent is < 0 or > 100) return false;
        }
        if (state.PhaseFourDependence is { } dependence)
        {
            if (dependence.Count > 512) return false;
            foreach (var entry in dependence)
            {
                if (entry is null || !Enum.IsDefined(entry.Buyer) || !Enum.IsDefined(entry.Seller) || !Enum.IsDefined(entry.Material) ||
                    entry.Buckets is null || entry.Buckets.Count > 256) return false;
                foreach (var bucket in entry.Buckets)
                    if (bucket is null || bucket.Tick < 0 || bucket.Tick > tick || bucket.Tons < 0 || bucket.Shipments < 0) return false;
                if (entry.LastTotalTons < 0 || entry.LastTotalShipments < 0 || entry.WindowTons < 0 || entry.WindowShipments < 0 ||
                    entry.SharePercent is < 0 or > 100 || entry.LeveragePercent is < 0 or > 100 ||
                    entry.MinLeveragePercent is < 0 or > 100 || entry.MaxLeveragePercent is < 0 or > 100 ||
                    entry.ConfidencePercent is < 0 or > 100 || entry.ReserveTons < 0 || entry.LocalProduction < 0 ||
                    entry.Alternatives < 0 || entry.ReplacementSeconds < 0 || entry.Samples < 0 ||
                    entry.LastObservedTick < 0 || entry.LastObservedTick > tick || entry.LastActionTick < 0 ||
                    entry.LastActionTick > tick || entry.LastReversalTick < 0 || entry.LastReversalTick > tick ||
                    !Enum.IsDefined(entry.Action) || !Enum.IsDefined(entry.PreviousAction) ||
                    entry.Reason is { Length: > 200 } || entry.AppliedActions < 0) return false;
            }
        }
        if (state.PhaseFourDependenceReactions is { } reactions)
        {
            if (reactions.Count > 64) return false;
            foreach (var reaction in reactions)
                if (reaction is null || !Enum.IsDefined(reaction.Buyer) || !Enum.IsDefined(reaction.Material) ||
                    !Enum.IsDefined(reaction.Action) || !Enum.IsDefined(reaction.Previous) ||
                    reaction.Tick < 0 || reaction.Tick > tick || reaction.Reason.Length > 160) return false;
        }
        if (state.PhaseFourTreaties is { } treaties)
        {
            if (treaties.Count > 32) return false;
            var ids = new HashSet<int>();
            var nextFact = state.Facts?.NextFactId ?? 0;
            foreach (var treaty in treaties)
            {
                if (treaty is null || treaty.Id <= 0 || treaty.Id > state.PhaseFourNextTreatyId || !ids.Add(treaty.Id) ||
                    treaty.Counterparty == Banner.Freehold || !Enum.IsDefined(treaty.Counterparty) || !Enum.IsDefined(treaty.Kind) ||
                    treaty.Material is { } material && !Enum.IsDefined(material) ||
                    treaty.Quota is < 0 or > 500 || treaty.Delivered < 0 || treaty.Delivered > Math.Max(treaty.Quota, 0) ||
                    treaty.Fee < 0 || treaty.Funding < 0 || treaty.PenaltyCredits < 0 || treaty.ExitPenalty < 0 ||
                    treaty.CureSeconds is < 10 or > 300 || treaty.StartTick < 0 || treaty.StartTick > tick ||
                    treaty.EndTick < treaty.StartTick || treaty.CureUntilTick < 0 || treaty.BreachTick < 0 ||
                    treaty.BreachTick > tick || treaty.ClosedTick < 0 || treaty.ClosedTick > tick ||
                    treaty.Witness is { } witness && (witness == Banner.Freehold || witness == treaty.Counterparty || !Enum.IsDefined(witness)) ||
                    !Enum.IsDefined(treaty.Status) || treaty.BaselineFactId < 0 || treaty.LastFactId < treaty.BaselineFactId ||
                    treaty.LastFactId > nextFact || treaty.Revision < 1 || treaty.MediationFee < 0 ||
                    treaty.MirroredTreatyId < 0 || treaty.MirroredTreatyId > state.NextTreatyId ||
                    treaty.Mediator is { } mediator && (mediator == Banner.Freehold || mediator == treaty.Counterparty || !Enum.IsDefined(mediator)) ||
                    treaty.Reason is { Length: > 200 } || treaty.SurvivingCommitment is { Length: > 200 }) return false;
            }
        }
        if (state.PhaseFourJointProjects is { } projects)
        {
            if (projects.Count > 16) return false;
            var ids = new HashSet<int>();
            foreach (var project in projects)
            {
                if (project is null || project.Id <= 0 || project.Id > state.PhaseFourNextJointProjectId || !ids.Add(project.Id) ||
                    !Valid(project.Sector) || !Enum.IsDefined(project.Facility) || !Enum.IsDefined(project.Controller) ||
                    !Enum.IsDefined(project.Status) || project.Contributors is not { Count: >= 1 and <= 8 } ||
                    project.TargetCredits <= 0 || !project.TargetMaterials.IsNonNegative() || project.FundedCredits < 0 ||
                    project.FundedCredits > project.TargetCredits || !project.FundedMaterials.IsNonNegative() ||
                    !project.TargetMaterials.Covers(project.FundedMaterials) || project.UpkeepPerCycle < 0 ||
                    project.RevenuePerCycle < 0 || project.Cycles < 0 || project.CreatedTick < 0 || project.CreatedTick > tick ||
                    project.LastCycleTick < 0 || project.LastCycleTick > tick || project.SuspendedTick < 0 ||
                    project.SuspendedTick > tick || project.LastRepairTick < 0 || project.LastRepairTick > tick ||
                    project.RepairSeconds is < 0 or > 600 || project.Revision < 1 || project.Blocker is { Length: > 220 } ||
                    project.DefaultingBanner is { } defaulting && !Enum.IsDefined(defaulting) ||
                    project.BoughtOutBy is { } boughtOut && !Enum.IsDefined(boughtOut)) return false;
                var banners = new HashSet<Banner>();
                var access = 0;
                var revenue = 0;
                foreach (var contributor in project.Contributors)
                {
                    if (contributor is null || !Enum.IsDefined(contributor.Banner) || !banners.Add(contributor.Banner) ||
                        contributor.AccessSharePercent is < 0 or > 100 || contributor.RevenueSharePercent is < 0 or > 100 ||
                        contributor.ContributedCredits < 0 || contributor.ContributedMaterials < 0 ||
                        contributor.UpkeepPaid < 0 || contributor.UpkeepMissed is < 0 or > 10000 ||
                        contributor.RevenueReceived < 0) return false;
                    access += contributor.AccessSharePercent;
                    revenue += contributor.RevenueSharePercent;
                }
                if (access != 100 || revenue != 100) return false;
            }
        }
        if (state.PhaseFourLicenses is { } licenses)
        {
            if (licenses.Count > 32) return false;
            var ids = new HashSet<int>();
            foreach (var license in licenses)
                if (license is null || license.Id <= 0 || license.Id > state.PhaseFourNextLicenseId || !ids.Add(license.Id) ||
                    license.Holder == Banner.Freehold || !Enum.IsDefined(license.Holder) || license.HullTier is < 0 or > 5 ||
                    license.Fee is < 0 or > 10000 || license.GrantedTick < 0 || license.GrantedTick > tick ||
                    license.ExpiresTick < license.GrantedTick) return false;
        }
        if (state.PhaseFourCommissionDelays is { } delays)
        {
            if (delays.Count > 64) return false;
            foreach (var delay in delays)
                if (delay is null || delay.CommissionId <= 0 || delay.CommissionId > state.NextCommissionId ||
                    delay.DelayedTicks < 0 || delay.LastTick < 0 || delay.LastTick > tick ||
                    delay.Reason is { Length: > 240 }) return false;
        }
        if (state.PhaseFourIndustry is { } industry)
        {
            if (industry.Count > Catalog.SectorCount) return false;
            var sectors = new HashSet<int>();
            foreach (var record in industry)
                if (record is null || !Valid(record.Sector) || !sectors.Add(record.Sector.Value) ||
                    record.RiskPercent is < 0 or > 100 || !Enum.IsDefined(record.RiskKind) ||
                    record.LastScanTick < 0 || record.LastScanTick > tick || record.Overload is < 0 or > 30 ||
                    record.WasteTotal < 0 || record.DowntimeUntilTick < 0 || record.DowntimeCount < 0 ||
                    record.MaintenanceCount < 0 || record.RepairCount < 0 || record.RebuildCount < 0 ||
                    record.QuarantineUntilTick < 0 || record.DeclinedRepairs < 0 || record.ContractorJobs < 0 ||
                    record.RootCause is { Length: > 240 } || record.DisabledFacility is { Length: > 40 } ||
                    record.ContractorBlocker is { Length: > 200 }) return false;
        }
        if (state.PhaseFourIncidents is { } incidents)
        {
            if (incidents.Count > 64) return false;
            var ids = new HashSet<int>();
            foreach (var incident in incidents)
                if (incident is null || incident.Id <= 0 || incident.Id > state.PhaseFourNextIncidentId || !ids.Add(incident.Id) ||
                    !Valid(incident.Sector) || !Enum.IsDefined(incident.Facility) || !Enum.IsDefined(incident.Kind) ||
                    !Enum.IsDefined(incident.Stage) || incident.RiskPercent is < 0 or > 100 || incident.Severity is < 0 or > 100 ||
                    incident.WarningTick < 0 || incident.WarningTick > tick || incident.StartedTick < 0 || incident.StartedTick > tick ||
                    incident.ClosedTick < 0 || incident.ClosedTick > tick || incident.DowntimeUntilTick < 0 ||
                    incident.UnderRepairUntilTick < 0 || incident.UnderRepairUntilTick > tick + 10L * Campaign.TicksPerSecond ||
                    incident.RepairSeconds is < 0 or > 600 || incident.WastedUnits < 0 || incident.WastedCredits < 0 ||
                    incident.WastedMaterial is { } wasted && !Enum.IsDefined(wasted) || incident.RebuildCount < 0 ||
                    incident.ContractFee < 0 || incident.RootCause is { Length: > 240 } ||
                    incident.Contractor is { Length: > 40 } || incident.FacilityDisabled is { Length: > 40 }) return false;
        }
        if (state.PhaseFourWaste is { } waste)
        {
            if (waste.Count > 256) return false;
            foreach (var entry in waste)
                if (entry is null || !Valid(entry.Sector) || !Enum.IsDefined(entry.Material) || entry.Units < 0 ||
                    entry.Credits < 0 || entry.Tick < 0 || entry.Tick > tick || !Enum.IsDefined(entry.Cause)) return false;
        }
        if (state.PhaseFourCompany is { } identity)
        {
            if (identity.CredentialTier is not { Length: 6 } tiers || identity.BranchReliability is not { Length: 6 } reliability ||
                identity.BranchInfluence is not { Length: 6 } influence || identity.BranchTrust is not { Length: 6 } trust ||
                identity.BranchFailures is not { Length: 6 } failures) return false;
            for (var i = 0; i < 6; i++)
                if (tiers[i] is < 0 or > 3 || reliability[i] is < 0 or > 100 || influence[i] is < 0 or > 100 ||
                    trust[i] is < 0 or > 100 || failures[i] < 0 || failures[i] > 10000) return false;
            if (identity.Trust is < 0 or > 100 || identity.Influence is < 0 or > 100 ||
                identity.ReliabilityPercent is < 0 or > 100 || !Enum.IsDefined(identity.Sponsor) ||
                identity.LastUpdatedTick < 0 || identity.LastUpdatedTick > tick) return false;
        }
        if (state.PhaseFourExceptions is { } exceptions)
        {
            if (exceptions.Count > 64) return false;
            var ids = new HashSet<int>();
            foreach (var exception in exceptions)
                if (exception is null || exception.Id <= 0 || exception.Id > state.PhaseFourNextExceptionId || !ids.Add(exception.Id) ||
                    !Enum.IsDefined(exception.Kind) || !Enum.IsDefined(exception.Scope) || !Valid(exception.Sector) ||
                    exception.Cost is < 0 or > 5000 || exception.Description.Length > 80 || exception.Reason.Length > 200 ||
                    exception.CreatedTick < 0 || exception.CreatedTick > tick || exception.ResolvedTick < 0 ||
                    exception.ResolvedTick > tick || exception.Resolved && exception.ResolvedTick == 0 ||
                    exception.Approved && !exception.Resolved || exception.ObligationId < 0) return false;
        }
        if (state.PhaseFourObligations is { } obligations)
        {
            if (obligations.Count > 32) return false;
            var ids = new HashSet<int>();
            foreach (var obligation in obligations)
                if (obligation is null || obligation.Id <= 0 || obligation.Id > state.PhaseFourNextObligationId || !ids.Add(obligation.Id) ||
                    !Enum.IsDefined(obligation.Branch) || !Enum.IsDefined(obligation.Partner) ||
                    obligation.Description.Length > 80 || obligation.CreatedTick < 0 || obligation.CreatedTick > tick ||
                    obligation.ExpiresTick < obligation.CreatedTick || obligation.ClosedTick < 0 || obligation.ClosedTick > tick) return false;
        }
        if (state.PhaseFourDecisions is { } decisions)
        {
            if (decisions.Count > 64) return false;
            foreach (var decision in decisions)
                if (decision is null || decision.Tick < 0 || decision.Tick > tick || decision.Kind.Length > 32 ||
                    !Enum.IsDefined(decision.Branch) || !Enum.IsDefined(decision.Sponsor) ||
                    decision.Cost < 0 || decision.Detail.Length > 160) return false;
        }
        if (state.PhaseFourIgnoredWork is { } ignored)
        {
            if (ignored.Count > 64) return false;
            foreach (var record in ignored)
                if (record is null || record.OpportunityId <= 0 || record.OpportunityId > state.NextOpportunityId ||
                    record.IgnoredTick < 0 || record.IgnoredTick > tick || record.CompletedTick < 0 ||
                    record.CompletedTick > tick || record.CompletedByRival &&
                    (record.Rival is not { } rival || rival == Banner.Freehold || !Enum.IsDefined(rival) || record.CompletedTick < record.IgnoredTick) ||
                    record.Reason is { Length: > 200 }) return false;
        }
        return true;
    }
}

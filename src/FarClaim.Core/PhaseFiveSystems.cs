using System.Linq;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Phase 5 keeps its own record so existing Phase 1-4 save shapes stay byte-identical until a
// Phase 5 command is used. Everything in this file is additive; no existing file is edited.

public enum PhaseFiveIncidentStatus { Warning, Active, Contained, Resolved, Expired, HandedOff }
public enum PhaseFiveIncidentCause { RaiderPressure, FluxFront, CommodityDepletion, LaborDispute, ContaminatedFuel, PoliticalDispute, Displacement, IndustrialHazard, CorridorHandoff }
public enum PhaseFiveIncidentVector { LaneNeighbors, LocalOnly }
public enum PhaseFiveEmergencyOption
{
    RogueHuntNest, RogueEscortVital, RogueIntercept, RogueFortify, RogueRecoverAlien,
    FluxReroute, FluxShutdown, FluxReinforceGrids, FluxShieldShips, FluxOvercharge,
    ShortageRation, ShortageImport, ShortageReleaseReserve, ShortageDevelopAlternative,
    StrikeNegotiate, StrikePay, StrikeImproveSafety, StrikeAutomate, StrikeReplaceManagement,
    FuelQuarantine, FuelInspect, FuelTrace, FuelPurify,
    EmbargoNegotiate, EmbargoArbitrate, EmbargoRetaliate, EmbargoSourceElsewhere,
    RefugeeEscort, RefugeeShelter, RefugeeResettle,
    AccidentRescue, AccidentInvestigate, AccidentRepair, AccidentRebuildElsewhere
}
public enum PhaseFiveEvacuationStatus { Reserved, Boarding, Departed, HeldAboard, Arrived, Resettled, Returned, Cancelled }
public enum PhaseFivePassengerPriority { Passengers, Equipment, Inventory }
public enum PhaseFiveExceptionKind { Engineer, Medical, Child, Elder, Official }
public enum PhaseFiveReconstructionMode { InPlace, PermanentResettlement }
public enum PhaseFiveGateBookingStatus { Booked, Crossed, Cancelled, Refunded, Expired }
public enum PhaseFiveStripperMode { Shutdown, Careful, Rush, Reclamation }
public enum PhaseFiveRivalMoveKind { BidOutput, Concession, ContestAccess, Disrupt }
public enum PhaseFiveDrydockJobType { CapitalVariant, AncientRestoration, PartFabrication, ForeignBuild, CivilianBuild, LargeRefit, RetrofitWave, EmergencyMobilization }
public enum PhaseFiveCapitalVariant { Standard, DeepSurvey, Carrier, Bastion }
public enum PhaseFiveDrydockJobStatus { Queued, Active, Frozen, WaitingForHull, Complete, Cancelled, Refused }
public enum PhaseFiveRivalAction { DefendProject, RepairBid, Buyout, JointControl, Dispute, Arbitration }
public enum PhaseFiveDisputeStatus { Filed, Resolved, Withdrawn }

public sealed class PhaseFiveIncident
{
    public int Id { get; set; }
    public CrisisKind Kind { get; set; }
    public PhaseFiveIncidentCause Cause { get; set; }
    public PhaseFiveIncidentStatus Status { get; set; }
    public SectorId Epicenter { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<int>? AffectedSectors { get; set; }
    public PhaseFiveIncidentVector Vector { get; set; }
    public long StartedTick { get; set; }
    public long WarningUntilTick { get; set; }
    public long EndTick { get; set; }
    public long LastSpreadTick { get; set; }
    public long LastDrainTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Stage { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int MaxSectors { get; set; } = 4;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int SpreadIntervalTicks { get; set; } = 20 * Campaign.TicksPerSecond;
    public SituationApproach Approach { get; set; }
    public int CommittedWork { get; set; }
    public int Liability { get; set; }
    public int Budget { get; set; }
    public int RecoverableLosses { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? ContainmentEvidence { get; set; }
    public string EndCondition { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool HandedOff { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SourceKey { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool HasSourceDrain { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int RivalResponse { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int ApproachChanges { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? ResolvedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool ResolvedByContainment { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Aftermath { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LossRecovered { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PhaseFiveEmergencyState? Emergency { get; set; }
    [JsonIgnore] public string StableId => $"P5I-{Id}";
}

public sealed class PhaseFiveEmergencyState
{
    public int Progress { get; set; }
    public int RequiredProgress { get; set; } = 30;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Option { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? CompletedOptions { get; set; }
    public long AlternativeReadyTick { get; set; }
    public long EffectUntilTick { get; set; }
    public long EscortUntilTick { get; set; }
    public long AttackNextTick { get; set; }
    public long RepairReadyTick { get; set; }
    public long InvestigatedTick { get; set; }
    public long PurifyReadyTick { get; set; }
    public int SupplyRestoredTons { get; set; }
    public int LostTons { get; set; }
    public int LostRevenue { get; set; }
    public int Casualties { get; set; }
    public int DisabledCapacity { get; set; }
    public int Backlog { get; set; }
    public int ExposedTons { get; set; }
    public int WreckageTons { get; set; }
    public int PreAccidentIntegrity { get; set; }
    public int RestrictedLots { get; set; }
    public int PurifiedLots { get; set; }
    public int DisplacedTotal { get; set; }
    public int RefugeeWaiting { get; set; }
    public int RefugeeInTransit { get; set; }
    public int RefugeeArrived { get; set; }
    public int RefugeeLost { get; set; }
    public int RefugeeResettled { get; set; }
    public int RebuiltSector { get; set; } = -1;
    public Banner? Partner { get; set; }
    public Material? Material { get; set; }
    public int TargetAmount { get; set; } = 5;
    public int StrikeWorkers { get; set; }
    public int ReducedEmployed { get; set; }
    public bool ProductionStopped { get; set; }
    public bool SourceDestroyed { get; set; }
    public bool SalvageSeeded { get; set; }
    public bool WagePaid { get; set; }
    public bool SafetyImproved { get; set; }
    public bool Automated { get; set; }
    public bool ReplacedManagement { get; set; }
    public bool WaiverActive { get; set; }
    public bool CleanSupply { get; set; }
    public bool Repaired { get; set; }
    public bool Investigated { get; set; }
    public bool Rescued { get; set; }
    public bool Purified { get; set; }
    public bool Reinforced { get; set; }
    public bool Rerouted { get; set; }
    public bool Shutdown { get; set; }
    public bool Retaliated { get; set; }
    public bool Resettled { get; set; }
}

public sealed class PhaseFiveCooldown
{
    public CrisisKind Kind { get; set; }
    public SectorId Sector { get; set; }
    public long UntilTick { get; set; }
}

public sealed class PhaseFiveFluxFront
{
    public SectorId Sector { get; set; }
    public long WarnTick { get; set; }
    public long ActiveTick { get; set; }
    public int ActiveIncidentId { get; set; }
}

public sealed class PhaseFiveShortageSignal
{
    public SectorId Sector { get; set; }
    public Material Material { get; set; }
}

public sealed class PhaseFiveLaborGrievance
{
    public SectorId Sector { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Cause { get; set; }
}

public sealed class PhaseFiveDisplacementSignal
{
    public SectorId Sector { get; set; }
    public int People { get; set; }
}

public sealed class PhaseFiveResearchSeed
{
    public CrisisKind Kind { get; set; }
    public TechnologyField Field { get; set; }
    public SectorId Sector { get; set; }
    public long SeededTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; set; }
}

public sealed class PhaseFiveFuelLot
{
    public int Id { get; set; }
    public string Batch { get; set; } = "";
    public SectorId Sector { get; set; }
    public int Units { get; set; }
    public Banner Supplier { get; set; }
    public bool Contaminated { get; set; }
    public bool Traced { get; set; }
    public bool Quarantined { get; set; }
    public bool Purified { get; set; }
    public bool Inspected { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<int>? Downstream { get; set; }
}

public sealed class PhaseFiveReserve
{
    public SectorId Sector { get; set; }
    public Material Material { get; set; }
    public int Tons { get; set; }
}

public sealed class PhaseFiveEmbargoWaiver
{
    public Banner Partner { get; set; }
    public Material Material { get; set; }
    public long UntilTick { get; set; }
    public bool Binding { get; set; }
}

public sealed class PhaseFiveEmergencyLog
{
    public int IncidentId { get; set; }
    public CrisisKind Kind { get; set; }
    public string Outcome { get; set; } = "";
    public long Tick { get; set; }
}

public sealed class PhaseFiveNamedException
{
    public string Name { get; set; } = "";
    public PhaseFiveExceptionKind Kind { get; set; }
    public bool Rescued { get; set; }
    public bool Lost { get; set; }
}

public sealed class PhaseFiveEvacuationPlan
{
    public int Id { get; set; }
    public SectorId Origin { get; set; }
    public SectorId Destination { get; set; }
    public int Passengers { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveNamedException>? NamedExceptions { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<int>? CarrierIds { get; set; }
    public int ReservedCapacity { get; set; }
    public int HousingReserved { get; set; }
    public Load EssentialsReserved { get; set; }
    public bool CargoConverted { get; set; }
    public int CargoConversionLoss { get; set; }
    public int ConvertedSeats { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ConvertedShipId { get; set; }
    public int RequestedSkilled { get; set; }
    public int SkilledLaborMoved { get; set; }
    public int DepartedCount { get; set; }
    public int ArrivedCount { get; set; }
    public int LostCount { get; set; }
    public int WaitingCount { get; set; }
    public int AssignedCount { get; set; }
    public int ResettledCount { get; set; }
    public int ReturnedCount { get; set; }
    public PhaseFiveEvacuationStatus Status { get; set; }
    public PhaseFivePassengerPriority Priority { get; set; }
    public long ReservedTick { get; set; }
    public long DepartTick { get; set; }
    public long ArrivalTick { get; set; }
    public long ReturnReadyTick { get; set; }
    public bool TenderEscort { get; set; }
    public bool ProtectedCorridor { get; set; }
    public bool NeutralRefuge { get; set; }
    public bool DivertedLanding { get; set; }
    public bool Interrupted { get; set; }
    public long InterruptResolvedTick { get; set; }
    public int DivertedFrom { get; set; } = -1;
    public bool DestinationClosedNoted { get; set; }
    public bool ReturnAfterReception { get; set; }
    public bool ReturnRequested { get; set; }
    public int RefugeeIncidentId { get; set; }
    public int OriginRemainingPopulation { get; set; }
    public int OriginAbandonedAssets { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Log { get; set; }
    [JsonIgnore] public int TotalPeople => Passengers + (NamedExceptions?.Count ?? 0);
}

public sealed class PhaseFiveReconstructionItem
{
    public string Kind { get; set; } = "";
    public int RequiredWork { get; set; }
    public int CompletedWork { get; set; }
    public int CreditsAllocated { get; set; }
    public bool Complete { get; set; }
}

public sealed class PhaseFiveReconstructionSchedule
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public PhaseFiveReconstructionMode Mode { get; set; }
    public Banner Contractor { get; set; }
    public int FundedCredits { get; set; }
    public int TotalWork { get; set; }
    public int CompletedWork { get; set; }
    public bool Complete { get; set; }
    public long CreatedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveReconstructionItem>? Items { get; set; }
    public int AbandonedAssets { get; set; }
    public int LostOutput { get; set; }
    public int NewSettlementDemand { get; set; }
    public int HousingCapacityAdded { get; set; }
    public string Relationship { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Outcome { get; set; }
}

public sealed class PhaseFiveGateAccess
{
    public Banner Partner { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Covered { get; set; }
    public int TollSharePercent { get; set; }
    public int Quota { get; set; }
    public int Used { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class PhaseFiveGateRecord
{
    public int Id { get; set; }
    public SectorId A { get; set; }
    public SectorId B { get; set; }
    public int Charge { get; set; } = 50;
    public int IntegrityA { get; set; } = 100;
    public int IntegrityB { get; set; } = 100;
    public int ThroughputPerWindow { get; set; } = 2;
    public int WindowSeconds { get; set; } = 10;
    public int Toll { get; set; } = 4;
    public bool Blockade { get; set; }
    public long LastSlotTick { get; set; }
    public long LastUpkeepTick { get; set; }
    public long UptimeSeconds { get; set; }
    public long DowntimeSeconds { get; set; }
    public int Repairs { get; set; }
    public int CumulativeToll { get; set; }
    public int CumulativeTraffic { get; set; }
    public int ForeignRevenue { get; set; }
    public int OwnerRevenue { get; set; }
    public int LegacyTransitionCost { get; set; }
    public bool LegacyMigrated { get; set; }
    public bool TransitionDone { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveGateAccess>? Access { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? History { get; set; }
}

public sealed class PhaseFiveGateBooking
{
    public int Id { get; set; }
    public int GateId { get; set; }
    public ShipId Ship { get; set; }
    public SectorId From { get; set; }
    public SectorId To { get; set; }
    public Banner Payer { get; set; }
    public int TollPaid { get; set; }
    public int ForecastTravelSeconds { get; set; }
    public int ForecastFuel { get; set; }
    public int ForecastOperatingCells { get; set; }
    public int ActualTravelSeconds { get; set; }
    public int ActualFuel { get; set; }
    public bool ForecastMatched { get; set; }
    public bool Committed { get; set; }
    public long BookedTick { get; set; }
    public long SlotTick { get; set; }
    public long CompletedTick { get; set; }
    public PhaseFiveGateBookingStatus Status { get; set; }
}

public sealed class PhaseFiveStripperReserve
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public int DepositId { get; set; }
    public string DepositIdentity { get; set; } = "";
    public int Grade { get; set; }
    public int InitialTons { get; set; }
    public int RemainingTons { get; set; }
    public int WorkRate { get; set; } = 2;
    public int OperatingCrew { get; set; }
    public int CellDrawPerCycle { get; set; } = 1;
    public int MaintenanceDebt { get; set; }
    public int WasteTons { get; set; }
    public int Instability { get; set; }
    public int OutputBuffer { get; set; }
    public int BufferCapacity { get; set; } = 8;
    public int MinedTons { get; set; }
    public int WrittenOffTons { get; set; }
    public int ShippedTons { get; set; }
    public int Wear { get; set; }
    public int InstabilityBlockedCycles { get; set; }
    public PhaseFiveStripperMode Mode { get; set; }
    public bool Surveyed { get; set; }
    public bool LegacyStarter { get; set; }
    public bool Depleted { get; set; }
    public bool ReclamationDone { get; set; }
    public bool BlockedOutput { get; set; }
    public bool PowerBlocked { get; set; }
    public bool StaffBlocked { get; set; }
    public long LastServiceTick { get; set; }
    public long LastCycleTick { get; set; }
    public int RivalBidCredits { get; set; }
    public Banner? Concessionaire { get; set; }
    public bool AccessContested { get; set; }
    public bool ControlBlocked { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Log { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Warning { get; set; }
}

public sealed class PhaseFiveDrydockJob
{
    public int Id { get; set; }
    public SectorId Yard { get; set; }
    public PhaseFiveDrydockJobType JobType { get; set; }
    public Hull Hull { get; set; }
    public PhaseFiveCapitalVariant Variant { get; set; }
    public Banner Buyer { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ShipId? TargetShip { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<ShipId>? WaveShips { get; set; }
    public int Waves { get; set; } = 1;
    public int WaveIndex { get; set; }
    public int WaveWorkRemaining { get; set; }
    public int WorkRemainingTicks { get; set; }
    public int EscrowCredits { get; set; }
    public int CostCredits { get; set; }
    public Load InputsReserved { get; set; }
    public int LeadSeconds { get; set; }
    public int ServicedHulls { get; set; }
    public int MissedHulls { get; set; }
    public bool Frozen { get; set; }
    public bool Mobilization { get; set; }
    public bool LicenseRefused { get; set; }
    public bool WaitingForHull { get; set; }
    public PhaseFiveDrydockJobStatus Status { get; set; }
    public long ReservedTick { get; set; }
    public long StartedTick { get; set; }
    public long CompletedTick { get; set; }
    public int OpportunityCostCredits { get; set; }
    public string OwnershipTerms { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Outcome { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Log { get; set; }
}

public sealed record PhaseFiveDrydockQuote(bool Eligible, int CostCredits, Load Inputs, int LeadSeconds,
    int OpportunityCostCredits, string? Blocker, string VariantNote);

public sealed class PhaseFiveVictoryProject
{
    public int Id { get; set; }
    public AmbitionKind Kind { get; set; }
    public string Name { get; set; } = "";
    public bool Active { get; set; }
    public bool Complete { get; set; }
    public int Progress { get; set; }
    public int Required { get; set; } = 10;
    public int FundedCredits { get; set; }
    public int SpentCredits { get; set; }
    public long SelectedTick { get; set; }
    public long CompletedTick { get; set; }
    public string Sponsor { get; set; } = "";
    public Banner? Owner { get; set; }
    public bool BoughtOut { get; set; }
    public bool JointControl { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Blocker { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Stages { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? RegionalWinners { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? RegionalLosers { get; set; }
}

public sealed class PhaseFiveRivalAssessment
{
    public Banner Rival { get; set; }
    public int Strength { get; set; }
    public int Dependence { get; set; }
    public int Weakness { get; set; }
    public PhaseFiveRivalAction Action { get; set; }
    public string Reason { get; set; } = "";
    public long EvaluatedTick { get; set; }
}

public sealed class PhaseFiveRivalOffer
{
    public int Id { get; set; }
    public Banner Rival { get; set; }
    public PhaseFiveRivalAction Action { get; set; }
    public int ProjectId { get; set; }
    public int Amount { get; set; }
    public bool Open { get; set; } = true;
    public bool Accepted { get; set; }
    public long CreatedTick { get; set; }
}

public sealed class PhaseFiveDispute
{
    public int Id { get; set; }
    public Banner Challenger { get; set; }
    public Banner Respondent { get; set; }
    public int ProjectId { get; set; }
    public int GateId { get; set; }
    public string Claim { get; set; } = "";
    public PhaseFiveDisputeStatus Status { get; set; }
    public int AwardCredits { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Banner? Arbitrator { get; set; }
    public long FiledTick { get; set; }
    public long ResolvedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Outcome { get; set; }
}

public sealed class PhaseFiveState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveIncident>? Incidents { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveCooldown>? Cooldowns { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveFluxFront>? FluxFronts { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveShortageSignal>? ShortageSignals { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveLaborGrievance>? LaborGrievances { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveDisplacementSignal>? Displacements { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveResearchSeed>? ResearchSeeds { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveFuelLot>? FuelLots { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveReserve>? Reserves { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveEmbargoWaiver>? Waivers { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveEmergencyLog>? EmergencyLog { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? HandoffKeys { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveEvacuationPlan>? Evacuations { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveReconstructionSchedule>? Reconstructions { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveGateRecord>? Gates { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveGateBooking>? GateBookings { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveStripperReserve>? Strippers { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveDrydockJob>? DrydockJobs { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveVictoryProject>? VictoryProjects { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveRivalAssessment>? Rivals { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveRivalOffer>? RivalOffers { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveDispute>? Disputes { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PhaseFiveCapitalVariant>? Licenses { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Log { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long LastStepTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long LastRivalEvalTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextIncidentId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextFuelLotId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextEvacuationId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextReconstructionId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextGateId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextGateBookingId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextStripperId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextDrydockJobId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextProjectId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextOfferId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextDisputeId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int EquipmentWear { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long SensorDegradeUntil { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long LastLegacyGateSyncTick { get; set; }
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PhaseFiveState? PhaseFive { get; set; }
}

public sealed partial class Port
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PhaseFiveRiskLevel { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PhaseFiveRiskSinceTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? PhaseFiveWorkHistory { get; set; }
}

public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public PhaseFiveCapitalVariant PhaseFiveVariant { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PhaseFiveRefitTag { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool PhaseFiveRestored { get; set; }
}

// Command records. They derive from Command like every other order but are executed through the
// explicit PhaseFive methods below, so no existing dispatch table needs an edit.
public sealed record PhaseFiveStartIncident(CrisisKind Kind, SectorId Sector, bool Immediate = false,
    Material? Material = null, Banner? Partner = null, int Amount = 0) : Command;
public sealed record PhaseFiveSetIncidentApproach(int IncidentId, SituationApproach Approach) : Command;
public sealed record PhaseFiveCommitIncidentBudget(int IncidentId, int Credits) : Command;
public sealed record PhaseFivePurgeIncidentSector(int IncidentId, SectorId Sector) : Command;
public sealed record PhaseFiveRecoverIncidentLosses(int IncidentId) : Command;
public sealed record PhaseFiveWarnFluxFront(SectorId Sector, int WarningSeconds = 15) : Command;
public sealed record PhaseFiveReportShortage(SectorId Sector, Material Material) : Command;
public sealed record PhaseFiveReportLaborGrievance(SectorId Sector, string? Cause = null) : Command;
public sealed record PhaseFiveReportDisplacement(SectorId Sector, int People) : Command;
public sealed record PhaseFiveEmergencyAction(int IncidentId, PhaseFiveEmergencyOption Option,
    int Amount = 0, int LotId = 0, Material? Material = null, Banner? Partner = null, SectorId? Sector = null) : Command;
public sealed record PhaseFiveRegisterFuelLot(SectorId Sector, int Units, Banner Supplier, string Batch = "") : Command;
public sealed record PhaseFiveContaminateFuelLot(int LotId, List<int>? DownstreamLotIds = null, Banner? Supplier = null) : Command;
public sealed record PhaseFiveTraceFuelLot(int LotId) : Command;
public sealed record PhaseFiveAddReserve(SectorId Sector, Material Material, int Tons) : Command;
public sealed record PhaseFiveRecordIndustrialRisk(SectorId Sector, int Level, string? Note = null) : Command;

public sealed record PhaseFiveReserveEvacuation(SectorId Origin, SectorId Destination, int Passengers,
    List<PhaseFiveNamedException>? NamedExceptions = null, bool ConvertCargo = false, bool NeutralRefuge = false,
    bool ProtectedCorridor = false, bool TenderEscort = false, int MoveSkilled = 0,
    PhaseFivePassengerPriority Priority = PhaseFivePassengerPriority.Passengers, bool ReturnAfterReception = false) : Command;
public sealed record PhaseFiveDepartEvacuation(int PlanId) : Command;
public sealed record PhaseFiveInterruptEvacuation(int PlanId, bool DestinationClosed, SectorId? DivertTo = null, bool RescueTender = false) : Command;
public sealed record PhaseFiveRescueEvacuee(int PlanId, string Name) : Command;
public sealed record PhaseFiveAssignEvacuees(int PlanId) : Command;
public sealed record PhaseFiveRequestReturn(int PlanId, SectorId? ReturnTo = null) : Command;
public sealed record PhaseFiveCompleteResettlement(int PlanId) : Command;
public sealed record PhaseFivePlanReconstruction(SectorId Sector, PhaseFiveReconstructionMode Mode, Banner Contractor, int FundedCredits) : Command;

public sealed record PhaseFiveBookGateCrossing(SectorId From, SectorId To, ShipId Ship, Material? Cargo = null, Banner? Payer = null) : Command;
public sealed record PhaseFiveCommitGateCrossing(int BookingId) : Command;
public sealed record PhaseFiveCancelGateBooking(int BookingId) : Command;
public sealed record PhaseFiveGateDamage(SectorId From, SectorId To, SectorId Endpoint, int Amount) : Command;
public sealed record PhaseFiveGateDrain(SectorId From, SectorId To, int Amount) : Command;
public sealed record PhaseFiveGateBlockade(SectorId From, SectorId To, bool Blockade) : Command;
public sealed record PhaseFiveGateRepair(SectorId From, SectorId To, int IntegrityPoints = 0, int ChargePoints = 0) : Command;
public sealed record PhaseFiveSetGateAccess(SectorId From, SectorId To, Banner Partner, int TollSharePercent, Material? Covered = null, int Quota = 0) : Command;

public sealed record PhaseFiveSurveyStripper(SectorId Sector) : Command;
public sealed record PhaseFiveSetStripperMode(SectorId Sector, PhaseFiveStripperMode Mode) : Command;
public sealed record PhaseFiveSetStripperCrew(SectorId Sector, int Crew) : Command;
public sealed record PhaseFiveServiceStripper(SectorId Sector) : Command;
public sealed record PhaseFiveUnloadStripper(SectorId Sector, int? Amount = null) : Command;
public sealed record PhaseFiveStripperRivalMove(SectorId Sector, PhaseFiveRivalMoveKind Move, Banner Rival, int Amount = 0) : Command;

public sealed record PhaseFiveQuoteDrydockJob(SectorId Yard, PhaseFiveDrydockJobType JobType, Hull Hull = Hull.Capital,
    PhaseFiveCapitalVariant Variant = PhaseFiveCapitalVariant.Standard, Banner? Buyer = null, ShipId? Ship = null,
    List<ShipId>? WaveShips = null, int Waves = 1, bool Licensed = false) : Command;
public sealed record PhaseFiveReserveDrydockJob(SectorId Yard, PhaseFiveDrydockJobType JobType, Hull Hull = Hull.Capital,
    PhaseFiveCapitalVariant Variant = PhaseFiveCapitalVariant.Standard, Banner? Buyer = null, ShipId? Ship = null,
    List<ShipId>? WaveShips = null, int Waves = 1, bool Licensed = false, bool Mobilization = false,
    string OwnershipTerms = "Yard holds custody of inputs and half-built hulls until delivery; buyer owns delivered hulls and parts.") : Command;
public sealed record PhaseFiveLicenseDesign(PhaseFiveCapitalVariant Variant) : Command;
public sealed record PhaseFiveCancelDrydockJob(int JobId) : Command;

public sealed record PhaseFiveSelectVictoryProject(AmbitionKind Kind, int Fund) : Command;
public sealed record PhaseFiveRivalMove(Banner Rival, PhaseFiveRivalAction Action, int ProjectId = 0, int Amount = 0, int DisputeId = 0) : Command;
public sealed record PhaseFiveRespondRivalOffer(int OfferId, bool Accept) : Command;
public sealed record PhaseFiveArbitrateDispute(int DisputeId, Banner Arbitrator) : Command;

public readonly record struct PhaseFiveEmergencyRecipe(CrisisKind Kind, string Trigger, string PhysicalEffect,
    string Alternatives, string ResolutionTest, string Aftermath);
public readonly record struct PhaseFiveIncidentForecast(int IncidentId, int Stage, int AffectedCount,
    int NextSpreadSector, int ProjectedLossCredits, int BudgetLeft, string Vector, string EndCondition);
public readonly record struct PhaseFiveEvacuationSummary(int PlanId, PhaseFiveEvacuationStatus Status, int Total,
    int Departed, int Waiting, int Arrived, int Lost, int Resettled, int Returned, int RemainingAtOrigin,
    int EmptyCapacity, string DestinationState);
public readonly record struct PhaseFiveGateQuote(bool Available, int TravelSeconds, int Fuel, int OperatingCells,
    int Toll, int RevenueToOwner, int RevenueToPartner, int QueueAhead, long NextSlotTick, int DetourSeconds,
    bool DetourAvailable, string? Blocker);
public readonly record struct PhaseFiveRefugeeReconciliation(int Displaced, int Waiting, int InTransit,
    int Arrived, int Lost, int Resettled, bool Balanced);
public readonly record struct PhaseFiveFluxClassification(int Exposed, int Sheltered, int Retrofitted);

public sealed partial class Campaign
{
    public const int PhaseFiveMaxActiveIncidents = 2;
    public const int PhaseFiveIncidentCooldownTicks = 30 * TicksPerSecond;
    public const int PhaseFiveGateMaxIntegrity = 100;
    public const int PhaseFiveGateMaxCharge = 100;
    public const int PhaseFiveGateLegacyTransitionCost = 12;
    public const int PhaseFiveGateQueueMaxWaitTicks = 20 * TicksPerSecond;
    public const int PhaseFiveRefugeeTravelTicks = 8 * TicksPerSecond;

    public PhaseFiveState PhaseFive
    {
        get
        {
            var state = State.PhaseFive;
            if (state is null)
            {
                state = new PhaseFiveState { LastStepTick = State.Tick };
                State.PhaseFive = state;
            }
            return state;
        }
    }

    private bool PhaseFivePeaceful => State.Config is { PeacefulSandbox: true } or { CrisisEnabled: false };
    private List<PhaseFiveIncident> PhaseFiveIncidentList => PhaseFive.Incidents ??= [];
    private List<PhaseFiveCooldown> PhaseFiveCooldownList => PhaseFive.Cooldowns ??= [];
    private List<PhaseFiveFluxFront> PhaseFiveFluxFrontList => PhaseFive.FluxFronts ??= [];
    private List<PhaseFiveEmergencyLog> PhaseFiveEmergencyLogList => PhaseFive.EmergencyLog ??= [];
    private List<PhaseFiveFuelLot> PhaseFiveFuelLotList => PhaseFive.FuelLots ??= [];
    private List<PhaseFiveReserve> PhaseFiveReserveList => PhaseFive.Reserves ??= [];
    private List<PhaseFiveEmbargoWaiver> PhaseFiveWaiverList => PhaseFive.Waivers ??= [];
    private List<PhaseFiveResearchSeed> PhaseFiveResearchSeedList => PhaseFive.ResearchSeeds ??= [];
    private List<PhaseFiveEvacuationPlan> PhaseFiveEvacuationList => PhaseFive.Evacuations ??= [];
    private List<PhaseFiveReconstructionSchedule> PhaseFiveReconstructionList => PhaseFive.Reconstructions ??= [];
    private List<PhaseFiveGateRecord> PhaseFiveGateList => PhaseFive.Gates ??= [];
    private List<PhaseFiveGateBooking> PhaseFiveGateBookingList => PhaseFive.GateBookings ??= [];
    private List<PhaseFiveStripperReserve> PhaseFiveStripperList => PhaseFive.Strippers ??= [];
    private List<PhaseFiveDrydockJob> PhaseFiveDrydockJobList => PhaseFive.DrydockJobs ??= [];
    private List<PhaseFiveVictoryProject> PhaseFiveVictoryProjectList => PhaseFive.VictoryProjects ??= [];
    private List<PhaseFiveRivalAssessment> PhaseFiveRivalList => PhaseFive.Rivals ??= [];
    private List<PhaseFiveRivalOffer> PhaseFiveRivalOfferList => PhaseFive.RivalOffers ??= [];
    private List<PhaseFiveDispute> PhaseFiveDisputeList => PhaseFive.Disputes ??= [];
    private List<PhaseFiveCapitalVariant> PhaseFiveLicenseList => PhaseFive.Licenses ??= [];
    private List<string> PhaseFiveLogList => PhaseFive.Log ??= [];

    private void PhaseFiveLog(string text)
    {
        var log = PhaseFiveLogList;
        log.Add($"t{State.Tick}/s{State.Tick / TicksPerSecond}: {text}");
        if (log.Count > 128) log.RemoveAt(0);
    }

    private static readonly PhaseFiveEmergencyRecipe[] PhaseFiveRecipeTable =
    [
        new(CrisisKind.RogueSwarm, "Escalating raider pressure on vulnerable approaches",
            "Tracked raider groups and nests spawn along lane approaches; undefended branches lose real cargo.",
            "Hunt nest, escort vital loads, intercept, fortify or recover alien components.",
            "Destroying the nest source stops attacks; salvage seeds research once.",
            "Reduced raider attacks; salvage claimed once."),
        new(CrisisKind.FluxStorm, "Warned storm front crossing a defended lane",
            "Sensors and navigation degrade, ships take thermal stress, local production is interrupted.",
            "Reroute, shut down, reinforce grids, shield ships or overcharge.",
            "Compare exposed, sheltered and retrofitted hulls; sensor age, heat, wear and missed work recover.",
            "Storm dissipates; sensor age clears, wear remains measured."),
        new(CrisisKind.CommodityShortage, "Sustained unmet demand with idle yards or mills",
            "Market depth thins, prices rise and yards or refineries idle for lack of useful supply.",
            "Ration, import from a real partner, release reserves or develop an alternative source.",
            "Only restored useful supply clears the shortage; an empty contract or circular trade fails.",
            "Yards resume once supply lands; backlog is measured."),
        new(CrisisKind.LaborStrike, "Unresolved pay or safety failures at a workplace",
            "Specific workplaces lose staffed hours; backlogs grow while workers refuse the floor.",
            "Negotiate, pay real wages, improve safety, automate or replace management.",
            "Verify wage transfers, staffing, backlogs and loyalty under settlement or refusal.",
            "Staffing returns under the settled terms; loyalty records the outcome."),
        new(CrisisKind.FuelContamination, "Damaged supplier batch entering fuel distribution",
            "Affected batches and downstream consumers are marked; only traced contaminated lots are restricted.",
            "Trace manifests, quarantine, inspect or develop purification.",
            "Only traced lots are restricted; clean alternatives keep working; purification consumes time and inputs.",
            "Restrictions lift only for purified or quarantined lots."),
        new(CrisisKind.PoliticalEmbargo, "Actual political dispute with a named partner",
            "Named partner restricts covered goods and access; both factions lose revenue or pay more.",
            "Negotiate a waiver, arbitrate, retaliate commercially or source elsewhere.",
            "Both sides show lost revenue or higher cost; a negotiated waiver affects only covered goods.",
            "Covered trade resumes or an alternative supplier is recorded."),
        new(CrisisKind.RefugeeEmergency, "Displacement leaves residents needing transport and shelter",
            "People need transport, housing, essential supplies and employment.",
            "Organize escorts, shelter, evacuation and resettlement.",
            "Reconcile departed, waiting, arrived, lost and resettled people; an empty transport has no benefit.",
            "Residents are resettled or reconstructed under a funded schedule."),
        new(CrisisKind.IndustrialAccident, "Ignored hazard risk at an operating port",
            "Damaged capacity shuts down, casualties, wreckage and cleanup costs appear.",
            "Rescue, investigate, repair or rebuild elsewhere.",
            "Trace the source to work history; no production while disabled; measured recovery after repairs.",
            "Capacity returns only after funded repair or relocation.")
    ];

    public static IReadOnlyList<PhaseFiveEmergencyRecipe> PhaseFiveEmergencyRecipes => PhaseFiveRecipeTable;

    private static PhaseFiveEmergencyRecipe PhaseFiveRecipe(CrisisKind kind) =>
        PhaseFiveRecipeTable.First(recipe => recipe.Kind == kind);

    private static PhaseFiveIncidentCause PhaseFiveCause(CrisisKind kind) => kind switch
    {
        CrisisKind.RogueSwarm => PhaseFiveIncidentCause.RaiderPressure,
        CrisisKind.FluxStorm => PhaseFiveIncidentCause.FluxFront,
        CrisisKind.CommodityShortage => PhaseFiveIncidentCause.CommodityDepletion,
        CrisisKind.LaborStrike => PhaseFiveIncidentCause.LaborDispute,
        CrisisKind.FuelContamination => PhaseFiveIncidentCause.ContaminatedFuel,
        CrisisKind.PoliticalEmbargo => PhaseFiveIncidentCause.PoliticalDispute,
        CrisisKind.RefugeeEmergency => PhaseFiveIncidentCause.Displacement,
        CrisisKind.IndustrialAccident => PhaseFiveIncidentCause.IndustrialHazard,
        _ => PhaseFiveIncidentCause.CorridorHandoff
    };

    private static int PhaseFiveWarningSeconds(CrisisKind kind) => kind switch
    {
        CrisisKind.RogueSwarm => 20,
        CrisisKind.FluxStorm => 15,
        _ => 10
    };

    private static int PhaseFiveEndSeconds(CrisisKind kind) => kind switch
    {
        CrisisKind.RogueSwarm => 180,
        CrisisKind.FluxStorm => 60,
        CrisisKind.IndustrialAccident => 150,
        _ => 120
    };

    private bool PhaseFiveOptionAllowed(CrisisKind kind, PhaseFiveEmergencyOption option) => (kind, option) switch
    {
        (CrisisKind.RogueSwarm, PhaseFiveEmergencyOption.RogueHuntNest or PhaseFiveEmergencyOption.RogueEscortVital or
            PhaseFiveEmergencyOption.RogueIntercept or PhaseFiveEmergencyOption.RogueFortify or PhaseFiveEmergencyOption.RogueRecoverAlien) => true,
        (CrisisKind.FluxStorm, PhaseFiveEmergencyOption.FluxReroute or PhaseFiveEmergencyOption.FluxShutdown or
            PhaseFiveEmergencyOption.FluxReinforceGrids or PhaseFiveEmergencyOption.FluxShieldShips or PhaseFiveEmergencyOption.FluxOvercharge) => true,
        (CrisisKind.CommodityShortage, PhaseFiveEmergencyOption.ShortageRation or PhaseFiveEmergencyOption.ShortageImport or
            PhaseFiveEmergencyOption.ShortageReleaseReserve or PhaseFiveEmergencyOption.ShortageDevelopAlternative) => true,
        (CrisisKind.LaborStrike, PhaseFiveEmergencyOption.StrikeNegotiate or PhaseFiveEmergencyOption.StrikePay or
            PhaseFiveEmergencyOption.StrikeImproveSafety or PhaseFiveEmergencyOption.StrikeAutomate or PhaseFiveEmergencyOption.StrikeReplaceManagement) => true,
        (CrisisKind.FuelContamination, PhaseFiveEmergencyOption.FuelQuarantine or PhaseFiveEmergencyOption.FuelInspect or
            PhaseFiveEmergencyOption.FuelTrace or PhaseFiveEmergencyOption.FuelPurify) => true,
        (CrisisKind.PoliticalEmbargo, PhaseFiveEmergencyOption.EmbargoNegotiate or PhaseFiveEmergencyOption.EmbargoArbitrate or
            PhaseFiveEmergencyOption.EmbargoRetaliate or PhaseFiveEmergencyOption.EmbargoSourceElsewhere) => true,
        (CrisisKind.RefugeeEmergency, PhaseFiveEmergencyOption.RefugeeEscort or PhaseFiveEmergencyOption.RefugeeShelter or
            PhaseFiveEmergencyOption.RefugeeResettle) => true,
        (CrisisKind.IndustrialAccident, PhaseFiveEmergencyOption.AccidentRescue or PhaseFiveEmergencyOption.AccidentInvestigate or
            PhaseFiveEmergencyOption.AccidentRepair or PhaseFiveEmergencyOption.AccidentRebuildElsewhere) => true,
        _ => false
    };

    private bool PhaseFiveHasCombatShip(SectorId sector)
    {
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Banner == Banner.Freehold && ship.Sector == sector && ship.TransitSeconds == 0 &&
                ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital) return true;
        return false;
    }

    private bool PhaseFiveHasCombatShipInIncident(PhaseFiveIncident incident)
    {
        foreach (var id in incident.AffectedSectors ?? [])
            if (PhaseFiveHasCombatShip(new SectorId(id))) return true;
        return false;
    }

    private void PhaseFiveAddEvidence(PhaseFiveIncident incident, string evidence)
    {
        var list = incident.ContainmentEvidence ??= [];
        list.Add(evidence);
        if (list.Count > 32) list.RemoveAt(0);
    }

    private bool PhaseFiveCooldownActive(CrisisKind kind, SectorId sector, long tick)
    {
        var list = PhaseFiveCooldownList;
        for (var i = list.Count - 1; i >= 0; i--)
            if (list[i].UntilTick <= tick) list.RemoveAt(i);
        return list.Any(c => c.Kind == kind && c.Sector == sector);
    }

    private PhaseFiveIncident PhaseFiveCreateIncident(CrisisKind kind, SectorId sector, bool immediate,
        PhaseFiveIncidentCause cause, bool frontierHandoff, string? sourceKey, Material? material, Banner? partner, int amount)
    {
        var state = PhaseFive;
        var incident = new PhaseFiveIncident
        {
            Id = ++state.NextIncidentId,
            Kind = kind,
            Cause = cause,
            Status = immediate ? PhaseFiveIncidentStatus.Active : PhaseFiveIncidentStatus.Warning,
            Epicenter = sector,
            AffectedSectors = [sector.Value],
            Vector = kind is CrisisKind.LaborStrike or CrisisKind.IndustrialAccident or CrisisKind.FuelContamination
                ? PhaseFiveIncidentVector.LocalOnly : PhaseFiveIncidentVector.LaneNeighbors,
            StartedTick = State.Tick,
            WarningUntilTick = immediate ? State.Tick : State.Tick + PhaseFiveWarningSeconds(kind) * (long)TicksPerSecond,
            EndTick = State.Tick + PhaseFiveEndSeconds(kind) * (long)TicksPerSecond,
            LastSpreadTick = State.Tick,
            Stage = 1,
            MaxSectors = kind is CrisisKind.RogueSwarm or CrisisKind.FluxStorm ? 4 : 2,
            SpreadIntervalTicks = 20 * TicksPerSecond,
            Approach = SituationApproach.Contain,
            EndCondition = PhaseFiveRecipe(kind).ResolutionTest,
            HandedOff = frontierHandoff,
            SourceKey = sourceKey,
            Emergency = new PhaseFiveEmergencyState
            {
                Material = material, Partner = partner, TargetAmount = amount > 0 ? amount : 5,
                AttackNextTick = State.Tick + 10 * TicksPerSecond,
            }
        };
        if (kind == CrisisKind.CommodityShortage) incident.Emergency.Material ??= Material.Ore;
        if (kind == CrisisKind.FuelContamination) incident.Emergency.Material ??= Material.Cells;
        if (kind == CrisisKind.PoliticalEmbargo)
        {
            incident.Emergency.Partner = partner is { } p && p != Banner.Freehold ? p : Banner.Meridian;
            incident.Emergency.Material ??= Material.Cells;
        }
        PhaseFiveAddEvidence(incident, $"{incident.StableId} opened: cause={cause}; vector={incident.Vector}; warning until t{incident.WarningUntilTick}");
        PhaseFiveIncidentList.Add(incident);
        return incident;
    }

    public ActionResult PhaseFiveStartIncident(PhaseFiveStartIncident cmd)
    {
        if (PhaseFivePeaceful) return ActionResult.Reject("Crises are disabled for this campaign.");
        if (cmd.Kind == CrisisKind.None || !Enum.IsDefined(cmd.Kind))
            return ActionResult.Reject("Select an active emergency kind.");
        if (!Valid(cmd.Sector) || !Charted(cmd.Sector))
            return ActionResult.Reject("Select a charted epicenter sector.");
        if (PhaseFiveIncidentList.Count(i => (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) >= PhaseFiveMaxActiveIncidents)
            return ActionResult.Reject($"At most {PhaseFiveMaxActiveIncidents} incidents may be active at once.");
        if (PhaseFiveCooldownActive(cmd.Kind, cmd.Sector, State.Tick))
            return ActionResult.Reject("That emergency is in its local recovery cooldown.");

        var precondition = PhaseFiveTriggerPrecondition(cmd.Kind, cmd.Sector, cmd.Amount);
        if (precondition is not null) return ActionResult.Reject(precondition);

        var material = cmd.Material;
        var partner = cmd.Partner;
        if (cmd.Kind == CrisisKind.RefugeeEmergency)
        {
            var pop = State.Settlements?.Find(s => s.Sector == cmd.Sector)?.Population ?? 0;
            if (pop <= 0) return ActionResult.Reject("No displaced residents at that sector.");
            if (PhaseFiveEvacuationCapacity(cmd.Sector) <= 0)
                return ActionResult.Reject("Refugee emergency needs evacuation capacity (5C) before it can be answered.");
        }
        if (cmd.Kind == CrisisKind.FuelContamination && !PhaseFiveFuelLotList.Any(l => l.Contaminated && l.Traced))
            return ActionResult.Reject("Fuel contamination needs a traced contaminated lot.");
        if (cmd.Kind == CrisisKind.IndustrialAccident)
        {
            var port = At(cmd.Sector).Port;
            if (port is null || port.PhaseFiveRiskLevel < 1)
                return ActionResult.Reject("No recorded work-history hazard risk at that port.");
        }
        if (cmd.Kind == CrisisKind.CommodityShortage && cmd.Material is null && cmd.Amount == 0)
            material = Material.Ore;
        if (cmd.Kind == CrisisKind.PoliticalEmbargo && cmd.Partner is null)
            partner = Banner.Meridian;

        var incident = PhaseFiveCreateIncident(cmd.Kind, cmd.Sector, cmd.Immediate, PhaseFiveCause(cmd.Kind),
            frontierHandoff: false, sourceKey: null, material, partner, cmd.Amount);
        if (cmd.Kind == CrisisKind.LaborStrike) PhaseFiveApplyStrikeStart(incident);
        if (cmd.Kind == CrisisKind.IndustrialAccident) PhaseFiveApplyAccidentStart(incident);
        if (cmd.Kind == CrisisKind.RefugeeEmergency) PhaseFiveApplyRefugeeStart(incident, cmd.Sector, cmd.Amount);
        if (cmd.Kind == CrisisKind.FuelContamination) incident.Emergency!.RestrictedLots = PhaseFiveFuelLotList.Count(l => PhaseFiveIsLotRestricted(l.Id));

        Report($"EMERGENCY WARNING: {cmd.Kind} at {Catalog.Sector(cmd.Sector).Name} — {PhaseFiveRecipe(cmd.Kind).Trigger}. " +
            $"{(incident.Status == PhaseFiveIncidentStatus.Warning ? "Warns before it bites." : "Active now.")}", NoticeKind.Alert);
        PhaseFiveLog($"{incident.StableId} started {cmd.Kind} at {cmd.Sector.Value}");
        return ActionResult.Accept($"{incident.StableId} {cmd.Kind} opened at {Catalog.Sector(cmd.Sector).Name}; " +
            $"{incident.EndCondition} Ends by t{incident.EndTick}.");
    }

    private string? PhaseFiveTriggerPrecondition(CrisisKind kind, SectorId sector, int amount) => kind switch
    {
        CrisisKind.RogueSwarm when !PhaseFiveHasCombatShip(sector) && GetSectorRaiderHeat(sector) < 20f
            => "Rogue swarm needs raider pressure or a vulnerable approach at that sector.",
        CrisisKind.FluxStorm when !PhaseFiveFluxFrontList.Any(f => f.Sector == sector)
            => "Flux storm needs a warned front at that sector.",
        CrisisKind.CommodityShortage when At(sector).Port is null || At(sector).Port is { Owner: not Banner.Freehold }
            => "Commodity shortage needs an owned yard or mill.",
        CrisisKind.LaborStrike when (State.Settlements?.Find(s => s.Sector == sector)?.Employed ?? 0) <= 0
            => "Labor strike needs a staffed workplace with unresolved grievance.",
        CrisisKind.PoliticalEmbargo when !Enum.IsDefined(Banner.Meridian)
            => "Political embargo needs a named partner.",
        CrisisKind.RefugeeEmergency => null,
        CrisisKind.IndustrialAccident => null,
        _ => null
    };

    private void PhaseFiveApplyStrikeStart(PhaseFiveIncident incident)
    {
        var settlement = Settlement(incident.Epicenter);
        incident.Emergency ??= new();
        if (incident.Emergency.StrikeWorkers > 0) return;
        var workers = Math.Min(4, settlement.Employed);
        incident.Emergency.StrikeWorkers = workers;
        incident.Emergency.ReducedEmployed = workers;
        settlement.Employed = Math.Max(0, settlement.Employed - workers);
    }

    private void PhaseFiveApplyAccidentStart(PhaseFiveIncident incident)
    {
        var sector = At(incident.Epicenter);
        var port = sector.Port;
        if (port is null) return;
        incident.Emergency ??= new();
        if (incident.Emergency.PreAccidentIntegrity > 0) return;
        var risk = Math.Max(1, port.PhaseFiveRiskLevel);
        incident.Emergency.DisabledCapacity = port.Level;
        incident.Emergency.ProductionStopped = true;
        incident.Emergency.Casualties = 1 + risk / 2;
        incident.Emergency.WreckageTons = 3 + risk;
        incident.Emergency.PreAccidentIntegrity = port.Integrity;
        port.Integrity = Math.Max(1, port.Integrity - Math.Min(port.Integrity - 1, 15 + risk * 5));
        PhaseFiveAddEvidence(incident, $"Trace source: work history risk={risk} logged at t{port.PhaseFiveRiskSinceTick}");
    }

    private void PhaseFiveApplyRefugeeStart(PhaseFiveIncident incident, SectorId sector, int amount)
    {
        var pop = State.Settlements?.Find(s => s.Sector == sector)?.Population ?? 0;
        incident.Emergency ??= new();
        if (incident.Emergency.DisplacedTotal > 0) return;
        incident.Emergency.DisplacedTotal = Math.Min(pop, amount > 0 ? amount : Math.Min(6, Math.Max(1, pop / 6)));
        incident.Emergency.RefugeeWaiting = incident.Emergency.DisplacedTotal;
        incident.Emergency.TargetAmount = Math.Min(incident.Emergency.DisplacedTotal, 4);
    }

    public ActionResult PhaseFiveSetIncidentApproach(PhaseFiveSetIncidentApproach cmd)
    {
        if (!Enum.IsDefined(cmd.Approach)) return ActionResult.Reject("Choose a valid incident approach.");
        var incident = PhaseFiveIncidentList.Find(i => i.Id == cmd.IncidentId);
        if (incident is null || incident.Status is not (PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active))
            return ActionResult.Reject("Select an open incident.");
        var blocker = cmd.Approach switch
        {
            SituationApproach.Contain when !PhaseFiveHasCombatShipInIncident(incident) =>
                "Contain needs a Freehold combat patrol at an affected sector.",
            SituationApproach.Overcharge when !PhaseFiveIncidentList.Any() ||
                !(incident.AffectedSectors ?? []).Any(id => At(new SectorId(id)).Port is { Owner: Banner.Freehold, Stock.Cells: >= 2 }) =>
                "Overcharge needs at least 2 Cells at an affected port.",
            SituationApproach.Evacuate when !PhaseFiveHasEvacuationPlan(incident) && !(incident.AffectedSectors ?? [])
                .Any(id => PhaseFiveEvacuationCapacity(new SectorId(id)) > 0) =>
                "Evacuate needs reserved evacuation capacity from 5C.",
            _ => null
        };
        if (blocker is not null) return ActionResult.Reject(blocker);
        var previous = incident.Approach;
        incident.Approach = cmd.Approach;
        incident.ApproachChanges++;
        PhaseFiveAddEvidence(incident, $"Approach {previous}→{cmd.Approach} at t{State.Tick}; committed work {incident.CommittedWork} and liability {incident.Liability} preserved");
        PhaseFiveLog($"{incident.StableId} approach {previous}->{cmd.Approach}");
        return ActionResult.Accept($"{incident.StableId} switched to {cmd.Approach}; committed work {incident.CommittedWork} and " +
            $"liability {incident.Liability} cr preserved.");
    }

    private bool PhaseFiveHasEvacuationPlan(PhaseFiveIncident incident)
    {
        var sectors = incident.AffectedSectors ?? [];
        return PhaseFiveEvacuationList.Any(p => sectors.Contains(p.Origin.Value) &&
            p.Status is PhaseFiveEvacuationStatus.Reserved or PhaseFiveEvacuationStatus.Boarding or
                PhaseFiveEvacuationStatus.Departed or PhaseFiveEvacuationStatus.HeldAboard or PhaseFiveEvacuationStatus.Arrived);
    }

    public ActionResult PhaseFiveCommitIncidentBudget(PhaseFiveCommitIncidentBudget cmd)
    {
        var incident = PhaseFiveIncidentList.Find(i => i.Id == cmd.IncidentId);
        if (incident is null || incident.Status is not (PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active))
            return ActionResult.Reject("Select an open incident.");
        if (cmd.Credits is < 1 or > 2000) return ActionResult.Reject("Commit 1–2000 cr to the response budget.");
        if (Credits < cmd.Credits) return ActionResult.Reject("Treasury cannot fund that response budget.");
        Of(Banner.Freehold).Credits -= cmd.Credits;
        incident.Budget += cmd.Credits;
        incident.Liability += cmd.Credits;
        PhaseFiveAddEvidence(incident, $"Committed {cmd.Credits} cr response budget at t{State.Tick}");
        return ActionResult.Accept($"{incident.StableId} response budget {incident.Budget} cr; liability {incident.Liability} cr preserved.");
    }

    public ActionResult PhaseFivePurgeIncidentSector(PhaseFivePurgeIncidentSector cmd)
    {
        var incident = PhaseFiveIncidentList.Find(i => i.Id == cmd.IncidentId);
        if (incident is null || incident.Status is not (PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active))
            return ActionResult.Reject("Select an open incident.");
        if (!Valid(cmd.Sector) || incident.AffectedSectors?.Contains(cmd.Sector.Value) != true)
            return ActionResult.Reject("That sector is not affected by this incident.");
        if (!PhaseFiveHasCombatShip(cmd.Sector))
            return ActionResult.Reject($"Deploy a Freehold combat patrol at {Catalog.Sector(cmd.Sector).Name} to purge the incident.");
        var affected = incident.AffectedSectors ?? [];
        affected.Remove(cmd.Sector.Value);
        PhaseFiveAddEvidence(incident, $"Purged {Catalog.Sector(cmd.Sector).Name} at t{State.Tick}");
        if (affected.Count == 0)
        {
            PhaseFiveResolveIncident(incident, true, "All affected sectors purged.");
            return ActionResult.Accept($"Purged {Catalog.Sector(cmd.Sector).Name}; {incident.StableId} contained and closed.");
        }
        return ActionResult.Accept($"Purged {Catalog.Sector(cmd.Sector).Name}; {affected.Count} sector(s) remain.");
    }

    public ActionResult PhaseFiveRecoverIncidentLosses(PhaseFiveRecoverIncidentLosses cmd)
    {
        var incident = PhaseFiveIncidentList.Find(i => i.Id == cmd.IncidentId);
        if (incident is null) return ActionResult.Reject("Select an incident.");
        if (incident.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)
            return ActionResult.Reject("Recover losses only after the incident ends.");
        if (incident.LossRecovered || incident.RecoverableLosses <= 0)
            return ActionResult.Reject("No recoverable loss remains on that incident.");
        var recovered = Math.Max(1, incident.RecoverableLosses / 2);
        incident.RecoverableLosses -= recovered;
        incident.LossRecovered = true;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + recovered);
        PhaseFiveAddEvidence(incident, $"Salvage recovered {recovered} cr at t{State.Tick}");
        return ActionResult.Accept($"Recovered {recovered} cr of salvage from {incident.StableId}; remaining loss {incident.RecoverableLosses} cr.");
    }

    private void PhaseFiveResolveIncident(PhaseFiveIncident incident, bool contained, string aftermath)
    {
        if (incident.Status is PhaseFiveIncidentStatus.Resolved or PhaseFiveIncidentStatus.Expired) return;
        incident.Status = contained ? PhaseFiveIncidentStatus.Resolved : PhaseFiveIncidentStatus.Expired;
        incident.ResolvedTick = State.Tick;
        incident.ResolvedByContainment = contained;
        incident.Aftermath = aftermath;
        if (incident.Budget > 0)
        {
            Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + incident.Budget);
            PhaseFiveAddEvidence(incident, $"Returned {incident.Budget} cr unspent response budget at t{State.Tick}");
            incident.Budget = 0;
        }
        PhaseFiveAddEvidence(incident, $"Ended at t{State.Tick}: {(contained ? "contained" : "expired")} — {aftermath}");
        PhaseFiveCooldownList.Add(new PhaseFiveCooldown { Kind = incident.Kind, Sector = incident.Epicenter, UntilTick = State.Tick + PhaseFiveIncidentCooldownTicks });
        PhaseFiveEmergencyLogList.Add(new PhaseFiveEmergencyLog { IncidentId = incident.Id, Kind = incident.Kind, Outcome = contained ? "Contained" : "Expired", Tick = State.Tick });
        Report($"EMERGENCY {(contained ? "CONTAINED" : "EXPIRED")}: {incident.Kind} at {Catalog.Sector(incident.Epicenter).Name} — {aftermath}",
            contained ? NoticeKind.Claim : NoticeKind.Alert);
        PhaseFiveLog($"{incident.StableId} {(contained ? "resolved" : "expired")}: {aftermath}");
    }

    public ActionResult PhaseFiveSyncFrontierHandoff()
    {
        var eg = State.Endgame;
        if (eg is null || eg.Crisis == CrisisKind.None || eg.CrisisDefeated)
            return ActionResult.Reject("No frontier crisis to hand off.");
        var first = eg.AffectedSectors is { Count: > 0 } ? eg.AffectedSectors[0] : Catalog.Home.Value;
        var key = $"frontier:{eg.Crisis}:{first}";
        var keys = PhaseFive.HandoffKeys ??= [];
        if (keys.Contains(key) || PhaseFiveIncidentList.Any(i => i.SourceKey == key))
            return ActionResult.Reject("That frontier crisis already handed off once.");
        if (PhaseFiveIncidentList.Count(i => (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) >= PhaseFiveMaxActiveIncidents)
            return ActionResult.Reject("Active incident capacity is full; the handoff waits.");
        if (PhaseFiveCooldownActive(eg.Crisis, new SectorId(first), State.Tick))
            return ActionResult.Reject("That emergency is in its local recovery cooldown.");
        keys.Add(key);
        var incident = PhaseFiveCreateIncident(eg.Crisis, new SectorId(first), immediate: true,
            PhaseFiveIncidentCause.CorridorHandoff, frontierHandoff: true, sourceKey: key, null, null, 0);
        incident.HasSourceDrain = true;
        (incident.ContainmentEvidence ??= []).Add("Frontier incident handed off; corridor/endgame owns the single supply drain.");
        Report($"HANDOFF: {eg.Crisis} frontier incident {incident.StableId} linked to one source drain.", NoticeKind.Alert);
        return ActionResult.Accept($"{incident.StableId} received the single {eg.Crisis} handoff; no duplicate drain will run.");
    }

    private PhaseFiveIncidentForecast PhaseFiveForecastOf(PhaseFiveIncident incident)
    {
        var affected = incident.AffectedSectors ?? [];
        var next = -1;
        if (incident.Vector == PhaseFiveIncidentVector.LaneNeighbors && affected.Count > 0 && affected.Count < incident.MaxSectors)
        {
            foreach (var id in affected)
            {
                foreach (var neighbor in Network.Neighbors(new SectorId(id)))
                {
                    if (!Charted(neighbor) || affected.Contains(neighbor.Value)) continue;
                    next = neighbor.Value;
                    break;
                }
                if (next >= 0) break;
            }
        }
        var remainingTicks = Math.Max(0, incident.EndTick - State.Tick);
        var projected = (int)Math.Min(100, remainingTicks / TicksPerSecond) * (2 + incident.Stage);
        return new(incident.Id, incident.Stage, affected.Count, next, projected, incident.Budget,
            incident.Vector.ToString(), incident.EndCondition);
    }

    public PhaseFiveIncidentForecast PhaseFiveForecast(int incidentId)
    {
        var incident = PhaseFiveIncidentList.Find(i => i.Id == incidentId);
        return incident is null ? default : PhaseFiveForecastOf(incident);
    }

    public ActionResult PhaseFiveWarnFluxFront(PhaseFiveWarnFluxFront cmd)
    {
        if (PhaseFivePeaceful) return ActionResult.Reject("Crises are disabled for this campaign.");
        if (!Valid(cmd.Sector) || !Charted(cmd.Sector)) return ActionResult.Reject("Select a charted sector for the front.");
        if (cmd.WarningSeconds is < 5 or > 120) return ActionResult.Reject("Warn 5–120 seconds ahead.");
        var list = PhaseFiveFluxFrontList;
        if (list.Any(f => f.Sector == cmd.Sector && f.ActiveIncidentId == 0))
            return ActionResult.Reject("That front is already warned.");
        list.Add(new PhaseFiveFluxFront
        {
            Sector = cmd.Sector, WarnTick = State.Tick,
            ActiveTick = State.Tick + cmd.WarningSeconds * (long)TicksPerSecond
        });
        Report($"FLUX FRONT WARNED: {Catalog.Sector(cmd.Sector).Name} in {cmd.WarningSeconds}s. Reroute, shelter or retrofit before it crosses.",
            NoticeKind.Alert);
        return ActionResult.Accept($"Flux front warned at {Catalog.Sector(cmd.Sector).Name}; {cmd.WarningSeconds}s advance visibility.");
    }

    public ActionResult PhaseFiveReportShortage(PhaseFiveReportShortage cmd)
    {
        if (PhaseFivePeaceful) return ActionResult.Reject("Crises are disabled for this campaign.");
        if (!Valid(cmd.Sector) || !Enum.IsDefined(cmd.Material)) return ActionResult.Reject("Select a sector and material.");
        (PhaseFive.ShortageSignals ??= []).Add(new PhaseFiveShortageSignal { Sector = cmd.Sector, Material = cmd.Material });
        return ActionResult.Accept($"Recorded unmet demand for {cmd.Material} at {Catalog.Sector(cmd.Sector).Name}.");
    }

    public ActionResult PhaseFiveReportLaborGrievance(PhaseFiveReportLaborGrievance cmd)
    {
        if (PhaseFivePeaceful) return ActionResult.Reject("Crises are disabled for this campaign.");
        if (!Valid(cmd.Sector)) return ActionResult.Reject("Select a workplace sector.");
        (PhaseFive.LaborGrievances ??= []).Add(new PhaseFiveLaborGrievance { Sector = cmd.Sector, Cause = cmd.Cause });
        return ActionResult.Accept($"Recorded unresolved grievance at {Catalog.Sector(cmd.Sector).Name}.");
    }

    public ActionResult PhaseFiveReportDisplacement(PhaseFiveReportDisplacement cmd)
    {
        if (PhaseFivePeaceful) return ActionResult.Reject("Crises are disabled for this campaign.");
        if (!Valid(cmd.Sector) || cmd.People < 1) return ActionResult.Reject("Select a sector and displaced people count.");
        (PhaseFive.Displacements ??= []).Add(new PhaseFiveDisplacementSignal { Sector = cmd.Sector, People = cmd.People });
        return ActionResult.Accept($"Recorded {cmd.People} displaced residents at {Catalog.Sector(cmd.Sector).Name}.");
    }

    public ActionResult PhaseFiveRegisterFuelLot(PhaseFiveRegisterFuelLot cmd)
    {
        if (!Valid(cmd.Sector) || cmd.Units <= 0 || !Enum.IsDefined(cmd.Supplier))
            return ActionResult.Reject("Register a valid fuel lot with units and supplier.");
        var state = PhaseFive;
        var lot = new PhaseFiveFuelLot
        {
            Id = ++state.NextFuelLotId, Sector = cmd.Sector, Units = cmd.Units, Supplier = cmd.Supplier,
            Batch = string.IsNullOrWhiteSpace(cmd.Batch) ? $"LOT-{state.NextFuelLotId}" : cmd.Batch
        };
        PhaseFiveFuelLotList.Add(lot);
        return ActionResult.Accept($"Registered fuel lot {lot.Id} ({lot.Batch}) {lot.Units} t from {Catalog.Faction(lot.Supplier).Name}.");
    }

    public ActionResult PhaseFiveContaminateFuelLot(PhaseFiveContaminateFuelLot cmd)
    {
        var lot = PhaseFiveFuelLotList.Find(l => l.Id == cmd.LotId);
        if (lot is null) return ActionResult.Reject("Select a fuel lot.");
        if (lot.Purified) return ActionResult.Reject("That lot is already purified.");
        lot.Contaminated = true;
        if (cmd.Supplier is { } supplier) lot.Supplier = supplier;
        if (cmd.DownstreamLotIds is { Count: > 0 })
        {
            lot.Downstream ??= [];
            foreach (var id in cmd.DownstreamLotIds)
            {
                if (!lot.Downstream.Contains(id)) lot.Downstream.Add(id);
                var downstream = PhaseFiveFuelLotList.Find(l => l.Id == id);
                if (downstream is not null) downstream.Contaminated = true;
            }
        }
        PhaseFiveLog($"Fuel lot {lot.Id} contaminated; traced={lot.Traced}");
        return ActionResult.Accept($"Lot {lot.Id} ({lot.Batch}) contaminated by damaged supplier {Catalog.Faction(lot.Supplier).Name}; only traced lots will be restricted.");
    }

    public ActionResult PhaseFiveTraceFuelLot(PhaseFiveTraceFuelLot cmd)
    {
        var lot = PhaseFiveFuelLotList.Find(l => l.Id == cmd.LotId);
        if (lot is null) return ActionResult.Reject("Select a fuel lot.");
        lot.Traced = true;
        var traced = 1;
        if (lot.Downstream is { } downstream)
            foreach (var id in downstream)
            {
                var consumer = PhaseFiveFuelLotList.Find(l => l.Id == id);
                if (consumer is null) continue;
                consumer.Traced = true;
                traced++;
            }
        return ActionResult.Accept($"Traced lot {lot.Id} and {traced - 1} downstream consumer(s); restricted {traced} contaminated lot(s) only.");
    }

    public bool PhaseFiveIsLotRestricted(int lotId)
    {
        var lot = PhaseFiveFuelLotList.Find(l => l.Id == lotId);
        return lot is { Contaminated: true, Traced: true, Purified: false, Quarantined: false };
    }

    public bool PhaseFiveCanUseFuelLot(int lotId)
    {
        var lot = PhaseFiveFuelLotList.Find(l => l.Id == lotId);
        return lot is not null && !lot.Quarantined && (lot.Purified || !PhaseFiveIsLotRestricted(lotId));
    }

    public ActionResult PhaseFiveAddReserve(PhaseFiveAddReserve cmd)
    {
        if (!Valid(cmd.Sector) || !Enum.IsDefined(cmd.Material) || cmd.Tons <= 0)
            return ActionResult.Reject("Add a positive reserve tons and valid material.");
        var list = PhaseFiveReserveList;
        var reserve = list.Find(r => r.Sector == cmd.Sector && r.Material == cmd.Material);
        if (reserve is null) { reserve = new PhaseFiveReserve { Sector = cmd.Sector, Material = cmd.Material }; list.Add(reserve); }
        reserve.Tons += cmd.Tons;
        return ActionResult.Accept($"Reserve at {Catalog.Sector(cmd.Sector).Name}: {reserve.Tons} t {cmd.Material}.");
    }

    public ActionResult PhaseFiveRecordIndustrialRisk(PhaseFiveRecordIndustrialRisk cmd)
    {
        if (!Valid(cmd.Sector) || At(cmd.Sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Record risk at an owned port.");
        if (cmd.Level is < 1 or > 5) return ActionResult.Reject("Risk level is 1–5.");
        port.PhaseFiveRiskLevel += cmd.Level;
        port.PhaseFiveRiskSinceTick = State.Tick;
        var history = port.PhaseFiveWorkHistory ??= [];
        history.Add($"t{State.Tick}: risk+{cmd.Level} {(string.IsNullOrWhiteSpace(cmd.Note) ? "ignored hazard" : cmd.Note)}");
        if (history.Count > 16) history.RemoveAt(0);
        return ActionResult.Accept($"Recorded hazard risk {port.PhaseFiveRiskLevel} at {Catalog.Sector(cmd.Sector).Name}; source is in work history.");
    }

    // ----- 5B emergency actions -----

    public ActionResult PhaseFiveEmergencyAction(PhaseFiveEmergencyAction cmd)
    {
        if (!Enum.IsDefined(cmd.Option)) return ActionResult.Reject("Choose an emergency response.");
        var incident = PhaseFiveIncidentList.Find(i => i.Id == cmd.IncidentId);
        if (incident is null) return ActionResult.Reject("Select an open emergency.");
        if (incident.Status is not (PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active))
            return ActionResult.Reject("That emergency is already closed.");
        if (!PhaseFiveOptionAllowed(incident.Kind, cmd.Option))
            return ActionResult.Reject($"{cmd.Option} is not a valid response to {incident.Kind}.");
        if (incident.Status == PhaseFiveIncidentStatus.Warning) incident.WarningUntilTick = State.Tick;
        incident.Emergency ??= new();
        var result = incident.Kind switch
        {
            CrisisKind.RogueSwarm => PhaseFiveRogueAction(incident, cmd),
            CrisisKind.FluxStorm => PhaseFiveFluxAction(incident, cmd),
            CrisisKind.CommodityShortage => PhaseFiveShortageAction(incident, cmd),
            CrisisKind.LaborStrike => PhaseFiveStrikeAction(incident, cmd),
            CrisisKind.FuelContamination => PhaseFiveFuelAction(incident, cmd),
            CrisisKind.PoliticalEmbargo => PhaseFiveEmbargoAction(incident, cmd),
            CrisisKind.RefugeeEmergency => PhaseFiveRefugeeAction(incident, cmd),
            CrisisKind.IndustrialAccident => PhaseFiveAccidentAction(incident, cmd),
            _ => ActionResult.Reject("Unknown emergency.")
        };
        if (result.Ok)
        {
            incident.Emergency.Option = cmd.Option.ToString();
            var completed = incident.Emergency.CompletedOptions ??= [];
            if (!completed.Contains(cmd.Option.ToString())) completed.Add(cmd.Option.ToString());
            PhaseFiveAddEvidence(incident, $"{cmd.Option} at t{State.Tick}: {result.Message}");
            PhaseFiveResolveEmergencyIfDone(incident, State.Tick);
        }
        return result;
    }

    private ActionResult PhaseFiveRogueAction(PhaseFiveIncident incident, PhaseFiveEmergencyAction cmd)
    {
        var emergency = incident.Emergency!;
        var sector = incident.Epicenter;
        switch (cmd.Option)
        {
            case PhaseFiveEmergencyOption.RogueHuntNest:
                if (!PhaseFiveHasCombatShipInIncident(incident))
                    return ActionResult.Reject("Hunt the nest with a combat patrol at an affected sector.");
                emergency.Progress += 40;
                emergency.SourceDestroyed = true;
                emergency.AttackNextTick = long.MaxValue;
                PhaseFiveAddEvidence(incident, $"Nest destroyed at {Catalog.Sector(sector).Name}; attacks stop.");
                if (emergency.Progress >= emergency.RequiredProgress)
                    PhaseFiveResolveIncident(incident, true, "Raider nest destroyed; attacks collapse and salvage remains.");
                return ActionResult.Accept("Nest destroyed; raider source removed and attacks stop.");
            case PhaseFiveEmergencyOption.RogueEscortVital:
                if (creditsCheck(10) is { } escortBlocker) return ActionResult.Reject(escortBlocker);
                if (!State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold && (incident.AffectedSectors ?? []).Contains(s.Sector.Value)))
                    return ActionResult.Reject("Escort vital loads with a Freehold ship in an affected sector.");
                Of(Banner.Freehold).Credits -= 10;
                emergency.EscortUntilTick = State.Tick + 30 * (long)TicksPerSecond;
                emergency.Progress += 20;
                return ActionResult.Accept("Vital loads escorted for 30s; undefended branches would otherwise lose cargo.");
            case PhaseFiveEmergencyOption.RogueIntercept:
                if (!PhaseFiveHasCombatShipInIncident(incident))
                    return ActionResult.Reject("Intercept with a combat patrol at an affected sector.");
                emergency.Progress += 25;
                return ActionResult.Accept("Raider group intercepted; pressure reduced.");
            case PhaseFiveEmergencyOption.RogueFortify:
            {
                var port = incident.AffectedSectors?.Select(id => At(new SectorId(id)).Port)
                    .FirstOrDefault(p => p is { Owner: Banner.Freehold, Stock.Alloy: >= 4 });
                if (port is null) return ActionResult.Reject("Fortify needs a Freehold port with 4 Alloy in an affected sector.");
                port.Stock = port.Stock.Add(Material.Alloy, -4);
                emergency.EffectUntilTick = State.Tick + 40 * (long)TicksPerSecond;
                emergency.Progress += 20;
                return ActionResult.Accept("Fortified approach with 4 Alloy; attacks repelled for 40s.");
            }
            case PhaseFiveEmergencyOption.RogueRecoverAlien:
                if (emergency.SalvageSeeded) return ActionResult.Reject("Alien salvage research is already seeded once.");
                if (!emergency.SourceDestroyed && !PhaseFiveHasCombatShipInIncident(incident))
                    return ActionResult.Reject("Recover alien components only after a nest fight or with a patrol.");
                emergency.SalvageSeeded = true;
                emergency.Progress += 10;
                PhaseFiveResearchSeedList.Add(new PhaseFiveResearchSeed
                {
                    Kind = CrisisKind.RogueSwarm, Field = TechnologyField.Defense, Sector = sector,
                    SeededTick = State.Tick, Note = "Alien components recovered from a raider nest (seeded once)."
                });
                return ActionResult.Accept("Recovered alien components seeded Defense research once.");
            default:
                return ActionResult.Reject("Unsupported rogue swarm response.");
        }

        string? creditsCheck(int cost) => Credits < cost ? $"Treasury needs {cost} cr." : null;
    }

    private ActionResult PhaseFiveFluxAction(PhaseFiveIncident incident, PhaseFiveEmergencyAction cmd)
    {
        var emergency = incident.Emergency!;
        var affected = incident.AffectedSectors ?? [];
        switch (cmd.Option)
        {
            case PhaseFiveEmergencyOption.FluxReroute:
            {
                var safe = -1;
                foreach (var id in affected)
                    foreach (var neighbor in Network.Neighbors(new SectorId(id)))
                        if (Charted(neighbor) && !affected.Contains(neighbor.Value)) { safe = neighbor.Value; break; }
                if (safe < 0) return ActionResult.Reject("No safe neighbouring sector to reroute into.");
                var moved = 0;
                foreach (var ship in State.Ships)
                    if (ship.Alive && ship.Banner == Banner.Freehold && affected.Contains(ship.Sector.Value) && !ship.Docked)
                    {
                        ship.Sector = new SectorId(safe); ship.Next = ship.Sector; moved++;
                    }
                emergency.Rerouted = true;
                emergency.Progress += 25;
                emergency.ExposedTons = Math.Max(0, emergency.ExposedTons - moved);
                PhaseFiveAddEvidence(incident, $"Rerouted {moved} exposed hull(s) to {Catalog.Sector(new SectorId(safe)).Name}");
                return ActionResult.Accept($"Rerouted {moved} exposed ship(s) to {Catalog.Sector(new SectorId(safe)).Name}.");
            }
            case PhaseFiveEmergencyOption.FluxShutdown:
                if (emergency.Shutdown) return ActionResult.Reject("Local production is already shut down for this storm.");
                emergency.Shutdown = true;
                emergency.ProductionStopped = true;
                emergency.Progress += 15;
                return ActionResult.Accept("Local production shut down; equipment protected while output is sacrificed.");
            case PhaseFiveEmergencyOption.FluxReinforceGrids:
            {
                var port = affected.Select(id => At(new SectorId(id)).Port)
                    .FirstOrDefault(p => p is { Owner: Banner.Freehold, Stock.Alloy: >= 2, Stock.Cells: >= 1 });
                if (port is null) return ActionResult.Reject("Reinforce grids needs an affected Freehold port with 2 Alloy and 1 Cell.");
                port.Stock = port.Stock.Add(Material.Alloy, -2).Add(Material.Cells, -1);
                emergency.Reinforced = true;
                emergency.Progress += 25;
                return ActionResult.Accept("Reinforced the local grid with 2 Alloy and 1 Cell; thermal stress reduced.");
            }
            case PhaseFiveEmergencyOption.FluxShieldShips:
            {
                var shielded = State.Ships.Where(s => s.Alive && s.Banner == Banner.Freehold &&
                    affected.Contains(s.Sector.Value) && s.Fit.Shield == Module.Bulwark).ToArray();
                if (shielded.Length == 0) return ActionResult.Reject("Shield ships needs a retrofitted shield hull in the affected sector.");
                foreach (var ship in shielded) ship.Shield = Math.Min(ship.MaximumShield, ship.Shield + 15);
                emergency.Progress += 20;
                PhaseFiveAddEvidence(incident, $"Shielded {shielded.Length} retrofitted hull(s)");
                return ActionResult.Accept($"Shielded {shielded.Length} retrofitted ship(s) against the storm front.");
            }
            case PhaseFiveEmergencyOption.FluxOvercharge:
            {
                var port = affected.Select(id => At(new SectorId(id)).Port)
                    .FirstOrDefault(p => p is { Owner: Banner.Freehold, Stock.Cells: >= 2 });
                if (port is null) return ActionResult.Reject("Overcharge needs an affected Freehold port with 2 Cells.");
                port.Stock = port.Stock.Add(Material.Cells, -2);
                PhaseFive.EquipmentWear += 5;
                emergency.Progress += 35;
                return ActionResult.Accept("Overcharged the grid with 2 Cells; output held and equipment wear +5.");
            }
            default:
                return ActionResult.Reject("Unsupported flux storm response.");
        }
    }

    private ActionResult PhaseFiveShortageAction(PhaseFiveIncident incident, PhaseFiveEmergencyAction cmd)
    {
        var emergency = incident.Emergency!;
        var material = cmd.Material ?? emergency.Material ?? Material.Ore;
        emergency.Material = material;
        var sector = cmd.Sector ?? incident.Epicenter;
        if (!Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Shortage response needs an affected owned port.");
        switch (cmd.Option)
        {
            case PhaseFiveEmergencyOption.ShortageRation:
                emergency.Progress += 10;
                return ActionResult.Accept($"Rationed {material}; consumption falls but idle yards remain without useful supply.");
            case PhaseFiveEmergencyOption.ShortageImport:
            {
                var partner = cmd.Partner ?? emergency.Partner;
                if (partner is not { } seller || seller == Banner.Freehold || !Enum.IsDefined(seller))
                    return ActionResult.Reject("Circular trade supplies nothing: name a real foreign seller.");
                var units = cmd.Amount > 0 ? cmd.Amount : emergency.TargetAmount;
                if (units <= 0) return ActionResult.Reject("An empty contract supplies nothing.");
                var cost = units * 6;
                if (Credits < cost) return ActionResult.Reject($"Import needs {cost} cr.");
                Of(Banner.Freehold).Credits -= cost;
                Of(seller).Credits = checked(Of(seller).Credits + cost);
                port.Stock = port.Stock.Add(material, units);
                emergency.Progress += 20;
                emergency.SupplyRestoredTons += units;
                emergency.Partner = seller;
                PhaseFiveAddEvidence(incident, $"Imported {units} t {material} from {Catalog.Faction(seller).Name} for {cost} cr");
                return ActionResult.Accept($"Imported {units} t {material} from {Catalog.Faction(seller).Name}; real supply landed.");
            }
            case PhaseFiveEmergencyOption.ShortageReleaseReserve:
            {
                var units = cmd.Amount > 0 ? cmd.Amount : emergency.TargetAmount;
                if (units <= 0) return ActionResult.Reject("An empty release supplies nothing.");
                var reserve = PhaseFiveReserveList.Find(r => r.Sector == sector && r.Material == material);
                if (reserve is null || reserve.Tons < units)
                    return ActionResult.Reject($"No {units} t {material} reserve at {Catalog.Sector(sector).Name}.");
                reserve.Tons -= units;
                port.Stock = port.Stock.Add(material, units);
                emergency.Progress += 25;
                emergency.SupplyRestoredTons += units;
                PhaseFiveAddEvidence(incident, $"Released {units} t {material} from reserve");
                return ActionResult.Accept($"Released {units} t {material} from reserve into {Catalog.Sector(sector).Name}.");
            }
            case PhaseFiveEmergencyOption.ShortageDevelopAlternative:
                if (emergency.AlternativeReadyTick > 0)
                    return ActionResult.Reject("Alternative source is already under development.");
                if (cmd.Amount <= 0) return ActionResult.Reject("An empty alternative contract supplies nothing.");
                if (Credits < 25) return ActionResult.Reject("Alternative source development needs 25 cr.");
                Of(Banner.Freehold).Credits -= 25;
                emergency.AlternativeReadyTick = State.Tick + 15 * (long)TicksPerSecond;
                emergency.TargetAmount = Math.Max(emergency.TargetAmount, cmd.Amount);
                emergency.Progress += 5;
                directEvidence($"Alternative source development started; ready at t{emergency.AlternativeReadyTick}");
                return ActionResult.Accept("Alternative supply development funded with 25 cr; it takes 15s to yield useful supply.");
            default:
                return ActionResult.Reject("Unsupported commodity shortage response.");
        }

        void directEvidence(string text) => PhaseFiveAddEvidence(incident, text);
    }

    private ActionResult PhaseFiveStrikeAction(PhaseFiveIncident incident, PhaseFiveEmergencyAction cmd)
    {
        var emergency = incident.Emergency!;
        var settlement = Settlement(incident.Epicenter);
        var port = At(incident.Epicenter).Port;
        if (port is null) return ActionResult.Reject("Strike workplace has no port.");
        var owed = emergency.StrikeWorkers * SettlementWagePerWorker;
        switch (cmd.Option)
        {
            case PhaseFiveEmergencyOption.StrikeNegotiate:
            {
                var offer = cmd.Amount > 0 ? cmd.Amount : owed;
                if (port.Funds < offer)
                    return ActionResult.Reject($"Workers refuse: the workplace holds {port.Funds} cr, short of the {offer} cr offer.");
                port.Funds -= offer;
                Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + offer);
                settlement.WagesPaid = Math.Min(int.MaxValue, settlement.WagesPaid + offer);
                emergency.WagePaid = offer >= owed;
                emergency.Progress += offer >= owed ? 25 : 12;
                directEvidence($"Negotiated {offer} cr real transfer to workers");
                return ActionResult.Accept($"Negotiated with workers: {offer} cr paid from port funds.");
            }
            case PhaseFiveEmergencyOption.StrikePay:
                if (emergency.WagePaid) return ActionResult.Reject("Wages are already settled.");
                if (port.Funds < owed)
                    return ActionResult.Reject($"Workplace needs {owed} cr for full wages; workers refuse partial terms.");
                port.Funds -= owed;
                Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + owed);
                settlement.WagesPaid = Math.Min(int.MaxValue, settlement.WagesPaid + owed);
                emergency.WagePaid = true;
                emergency.Progress += 30;
                directEvidence($"Paid {owed} cr real wages");
                return ActionResult.Accept($"Paid {owed} cr wages to {emergency.StrikeWorkers} striking worker(s).");
            case PhaseFiveEmergencyOption.StrikeImproveSafety:
                if (port.Funds < 12 || port.Stock.Alloy < 2)
                    return ActionResult.Reject("Safety improvement needs 12 cr and 2 Alloy.");
                port.Funds -= 12;
                port.Stock = port.Stock.Add(Material.Alloy, -2);
                emergency.SafetyImproved = true;
                emergency.Progress += 25;
                directEvidence("Safety works funded (12 cr, 2 Alloy)");
                return ActionResult.Accept("Improved workplace safety with 12 cr and 2 Alloy.");
            case PhaseFiveEmergencyOption.StrikeAutomate:
                if (port.Stock.Cells < 2) return ActionResult.Reject("Automation needs 2 Cells.");
                port.Stock = port.Stock.Add(Material.Cells, -2);
                emergency.Automated = true;
                emergency.Progress += 20;
                directEvidence("Workplace automated with 2 Cells");
                return ActionResult.Accept("Automated one staffed post with 2 Cells.");
            case PhaseFiveEmergencyOption.StrikeReplaceManagement:
                if (port.Funds < 6) return ActionResult.Reject("Replacing management needs 6 cr.");
                port.Funds -= 6;
                emergency.ReplacedManagement = true;
                emergency.Progress += 15;
                settlement.Prosperity = Math.Max(0, settlement.Prosperity - 5);
                directEvidence("Management replaced (6 cr, loyalty -5)");
                return ActionResult.Accept("Replaced management for 6 cr; loyalty fell by 5.");
            default:
                return ActionResult.Reject("Unsupported labor strike response.");
        }

        void directEvidence(string text) => PhaseFiveAddEvidence(incident, text);
    }

    private ActionResult PhaseFiveFuelAction(PhaseFiveIncident incident, PhaseFiveEmergencyAction cmd)
    {
        var emergency = incident.Emergency!;
        var lot = cmd.LotId is > 0 ? PhaseFiveFuelLotList.Find(l => l.Id == cmd.LotId) : null;
        switch (cmd.Option)
        {
            case PhaseFiveEmergencyOption.FuelQuarantine:
                if (lot is null) return ActionResult.Reject("Select a contaminated lot to quarantine.");
                if (!lot.Contaminated) return ActionResult.Reject("That lot is clean and needs no quarantine.");
                lot.Traced = true;
                lot.Quarantined = true;
                emergency.RestrictedLots = PhaseFiveFuelLotList.Count(l => PhaseFiveIsLotRestricted(l.Id));
                emergency.Progress += 15;
                PhaseFiveAddEvidence(incident, $"Quarantined lot {lot.Id}");
                return ActionResult.Accept($"Quarantined lot {lot.Id} ({lot.Batch}); clean alternative lots remain usable.");
            case PhaseFiveEmergencyOption.FuelInspect:
                if (lot is null) return ActionResult.Reject("Select a lot to inspect.");
                lot.Inspected = true;
                lot.Traced = true;
                emergency.RestrictedLots = PhaseFiveFuelLotList.Count(l => PhaseFiveIsLotRestricted(l.Id));
                emergency.Progress += 10;
                PhaseFiveAddEvidence(incident, $"Inspected lot {lot.Id}");
                return ActionResult.Accept($"Inspected lot {lot.Id}; trace {lot.Traced} and restriction {PhaseFiveIsLotRestricted(lot.Id)}.");
            case PhaseFiveEmergencyOption.FuelTrace:
                if (lot is null) return ActionResult.Reject("Select a lot to trace.");
                PhaseFiveTraceFuelLot(new PhaseFiveTraceFuelLot(lot.Id));
                emergency.RestrictedLots = PhaseFiveFuelLotList.Count(l => PhaseFiveIsLotRestricted(l.Id));
                emergency.Progress += 15;
                PhaseFiveAddEvidence(incident, $"Traced lot {lot.Id} and downstream consumers");
                return ActionResult.Accept($"Traced lot {lot.Id}; only traced contaminated lots are restricted.");
            case PhaseFiveEmergencyOption.FuelPurify:
            {
                if (lot is null) return ActionResult.Reject("Select a contaminated lot to purify.");
                if (!lot.Contaminated) return ActionResult.Reject("That lot is already clean.");
                if (lot.Purified) return ActionResult.Reject("That lot is already purified.");
                if (emergency.PurifyReadyTick > 0 && cmd.LotId == cmd.LotId)
                {
                    // A purification batch is already running; only one at a time.
                    return ActionResult.Reject("Purification is already consuming time and inputs at this incident.");
                }
                var port = At(lot.Sector).Port;
                if (port is not { Owner: Banner.Freehold } || port.Stock.Ice < 1 || port.Stock.Cells < 1)
                    return ActionResult.Reject("Purification needs an owned port with 1 Ice and 1 Cell.");
                port.Stock = port.Stock.Add(Material.Ice, -1).Add(Material.Cells, -1);
                emergency.PurifyReadyTick = State.Tick + 20 * (long)TicksPerSecond;
                emergency.EffectUntilTick = lot.Id;
                emergency.Progress += 5;
                PhaseFiveAddEvidence(incident, $"Purification started for lot {lot.Id} (1 Ice, 1 Cell); ready at t{emergency.PurifyReadyTick}");
                return ActionResult.Accept($"Purification started for lot {lot.Id}; consumes 1 Ice, 1 Cell and 20s.");
            }
            default:
                return ActionResult.Reject("Unsupported fuel contamination response.");
        }
    }

    private ActionResult PhaseFiveEmbargoAction(PhaseFiveIncident incident, PhaseFiveEmergencyAction cmd)
    {
        var emergency = incident.Emergency!;
        var partner = cmd.Partner ?? emergency.Partner ?? Banner.Meridian;
        if (partner == Banner.Freehold || !Enum.IsDefined(partner))
            return ActionResult.Reject("Embargo needs a named foreign partner.");
        var material = cmd.Material ?? emergency.Material ?? Material.Cells;
        emergency.Partner = partner;
        emergency.Material = material;
        switch (cmd.Option)
        {
            case PhaseFiveEmergencyOption.EmbargoNegotiate:
            {
                var fee = cmd.Amount > 0 ? cmd.Amount : 30;
                if (Credits < fee) return ActionResult.Reject($"Negotiation needs {fee} cr.");
                Of(Banner.Freehold).Credits -= fee;
                Of(partner).Credits = checked(Of(partner).Credits + fee);
                PhaseFiveWaiverList.Add(new PhaseFiveEmbargoWaiver
                {
                    Partner = partner, Material = material, UntilTick = State.Tick + 60 * (long)TicksPerSecond, Binding = false
                });
                emergency.WaiverActive = true;
                emergency.Progress += 30;
                PhaseFiveAddEvidence(incident, $"Negotiated {fee} cr waiver covering only {material} with {Catalog.Faction(partner).Name}");
                return ActionResult.Accept($"Negotiated waiver for {material} only with {Catalog.Faction(partner).Name}; other goods stay restricted.");
            }
            case PhaseFiveEmergencyOption.EmbargoArbitrate:
            {
                var fee = cmd.Amount > 0 ? cmd.Amount : 20;
                if (StandingWith(partner) <= StandingEmbargo)
                    return ActionResult.Reject("Partner refuses arbitration under embargo standing.");
                if (Credits < fee) return ActionResult.Reject($"Arbitration needs {fee} cr.");
                Of(Banner.Freehold).Credits -= fee;
                Of(partner).Credits = checked(Of(partner).Credits + fee);
                PhaseFiveWaiverList.Add(new PhaseFiveEmbargoWaiver
                {
                    Partner = partner, Material = material, UntilTick = State.Tick + 120 * (long)TicksPerSecond, Binding = true
                });
                emergency.WaiverActive = true;
                emergency.Progress += 35;
                PhaseFiveAddEvidence(incident, $"Binding arbitration award ({fee} cr) covering {material}");
                return ActionResult.Accept($"Arbitrated binding access for {material} with {Catalog.Faction(partner).Name}.");
            }
            case PhaseFiveEmergencyOption.EmbargoRetaliate:
                if (emergency.Retaliated) return ActionResult.Reject("Commercial retaliation is already in force.");
                if (Credits < 10) return ActionResult.Reject("Retaliation needs 10 cr.");
                Of(Banner.Freehold).Credits -= 10;
                Of(partner).Credits = Math.Max(0, Of(partner).Credits - 5);
                emergency.Retaliated = true;
                emergency.LostRevenue += 5;
                emergency.Progress += 20;
                PhaseFiveAddEvidence(incident, "Retaliated commercially; both sides saw higher costs");
                return ActionResult.Accept("Retaliated commercially: 10 cr cost to Freehold, 5 cr lost by partner; no waiver.");
            case PhaseFiveEmergencyOption.EmbargoSourceElsewhere:
            {
                var units = cmd.Amount > 0 ? cmd.Amount : emergency.TargetAmount;
                if (units <= 0) return ActionResult.Reject("An empty alternative supply supplies nothing.");
                var source = State.Sectors.FirstOrDefault(s => s.Id != incident.Epicenter &&
                    s.Port is { Owner: { } owner } p && owner != partner && owner != Banner.Freehold && p.Integrity > 0 &&
                    p.Stock[material] >= units);
                if (source?.Port is null)
                    return ActionResult.Reject($"No alternative source holds {units} t {material} outside {Catalog.Faction(partner).Name}.");
                source.Port.Stock = source.Port.Stock.Add(material, -units);
                if (At(incident.Epicenter).Port is { } dest) dest.Stock = dest.Stock.Add(material, units);
                emergency.CleanSupply = true;
                emergency.SupplyRestoredTons += units;
                emergency.Progress += 30;
                PhaseFiveAddEvidence(incident, $"Sourced {units} t {material} elsewhere from {Catalog.Sector(source.Id).Name}");
                return ActionResult.Accept($"Sourced {units} t {material} from {Catalog.Sector(source.Id).Name} instead of {Catalog.Faction(partner).Name}.");
            }
            default:
                return ActionResult.Reject("Unsupported embargo response.");
        }
    }

    private ActionResult PhaseFiveRefugeeAction(PhaseFiveIncident incident, PhaseFiveEmergencyAction cmd)
    {
        var emergency = incident.Emergency!;
        PhaseFiveSyncRefugees(incident);
        switch (cmd.Option)
        {
            case PhaseFiveEmergencyOption.RefugeeEscort:
                if (!PhaseFiveHasCombatShip(incident.Epicenter))
                    return ActionResult.Reject("Refugee escort needs a combat hull at the departure sector.");
                emergency.EscortUntilTick = State.Tick + 40 * (long)TicksPerSecond;
                emergency.Progress += 10;
                PhaseFiveAddEvidence(incident, "Escort organized for the evacuation corridor");
                return ActionResult.Accept("Refugee evacuation escorted for 40s.");
            case PhaseFiveEmergencyOption.RefugeeShelter:
            {
                var destinations = PhaseFiveEvacuationList.Where(p => p.RefugeeIncidentId == incident.Id &&
                    p.Status is PhaseFiveEvacuationStatus.Reserved or PhaseFiveEvacuationStatus.Departed or PhaseFiveEvacuationStatus.Arrived).ToArray();
                if (destinations.Length == 0)
                    return ActionResult.Reject("Shelter needs a 5C evacuation reservation from this origin first.");
                foreach (var plan in destinations)
                {
                    if (plan.HousingReserved < 1) return ActionResult.Reject("Destination housing was not reserved before boarding.");
                    if (plan.EssentialsReserved.Total < 1) return ActionResult.Reject("Destination essentials were not reserved before boarding.");
                }
                emergency.EffectUntilTick = State.Tick + 60 * (long)TicksPerSecond;
                emergency.Progress += 10;
                PhaseFiveAddEvidence(incident, "Shelter and essentials verified at reserved destinations");
                return ActionResult.Accept("Shelter, housing and essentials verified for reserved destinations.");
            }
            case PhaseFiveEmergencyOption.RefugeeResettle:
            {
                if (emergency.RefugeeArrived <= 0)
                    return ActionResult.Reject("No benefit for empty transports: resettle only arrived people.");
                var plan = PhaseFiveEvacuationList.FirstOrDefault(p => p.RefugeeIncidentId == incident.Id && p.ArrivedCount > p.ResettledCount);
                if (plan is null) return ActionResult.Reject("No arrived people await resettlement.");
                var settlement = Settlement(plan.Destination);
                var jobs = Math.Max(0, settlement.Jobs - settlement.Employed);
                if (jobs <= 0) return ActionResult.Reject("Destination has no open jobs for resettlement.");
                var assign = Math.Min(jobs, Math.Min(plan.ArrivedCount - plan.ResettledCount, plan.ArrivedCount - plan.AssignedCount));
                if (assign <= 0) return ActionResult.Reject("No arrived people can be assigned to jobs.");
                settlement.Employed = Math.Min(settlement.Jobs, settlement.Employed + assign);
                plan.AssignedCount += assign;
                plan.ResettledCount += assign;
                emergency.Progress += 15;
                PhaseFiveSyncRefugees(incident);
                PhaseFiveAddEvidence(incident, $"Resettled {assign} arrived person(s) into {Catalog.Sector(plan.Destination).Name} jobs");
                return ActionResult.Accept($"Resettled {assign} arrived refugee(s) into {Catalog.Sector(plan.Destination).Name} employment.");
            }
            default:
                return ActionResult.Reject("Unsupported refugee response.");
        }
    }

    private ActionResult PhaseFiveAccidentAction(PhaseFiveIncident incident, PhaseFiveEmergencyAction cmd)
    {
        var emergency = incident.Emergency!;
        var port = At(incident.Epicenter).Port;
        if (port is null) return ActionResult.Reject("Accident sector has no port.");
        switch (cmd.Option)
        {
            case PhaseFiveEmergencyOption.AccidentRescue:
                if (emergency.Rescued) return ActionResult.Reject("Rescue teams already cleared the casualties.");
                if (Credits < 15) return ActionResult.Reject("Rescue operations need 15 cr.");
                Of(Banner.Freehold).Credits -= 15;
                emergency.Casualties = Math.Max(0, emergency.Casualties - 1);
                emergency.Rescued = true;
                emergency.Progress += 15;
                PhaseFiveAddEvidence(incident, $"Rescue funded (15 cr); casualties now {emergency.Casualties}");
                return ActionResult.Accept($"Rescue teams funded with 15 cr; casualties reduced to {emergency.Casualties}.");
            case PhaseFiveEmergencyOption.AccidentInvestigate:
                if (emergency.Investigated) return ActionResult.Reject("The accident source is already investigated.");
                emergency.Investigated = true;
                emergency.InvestigatedTick = State.Tick;
                emergency.Progress += 10;
                var history = port.PhaseFiveWorkHistory is { Count: > 0 } entries ? string.Join("; ", entries.TakeLast(2)) : "no prior history";
                PhaseFiveAddEvidence(incident, $"Investigated source trace: {history}");
                return ActionResult.Accept($"Investigated accident source from work history: {history}");
            case PhaseFiveEmergencyOption.AccidentRepair:
            {
                if (emergency.RepairReadyTick > 0) return ActionResult.Reject("Repair work is already underway.");
                if (port.Stock.Alloy < 6 || port.Stock.Cells < 3)
                    return ActionResult.Reject("Repair needs 6 Alloy and 3 Cells at the damaged port.");
                port.Stock = port.Stock.Add(Material.Alloy, -6).Add(Material.Cells, -3);
                emergency.RepairReadyTick = State.Tick + 15 * (long)TicksPerSecond;
                emergency.Progress += 5;
                PhaseFiveAddEvidence(incident, $"Repair funded with 6 Alloy, 3 Cells; work ready at t{emergency.RepairReadyTick}");
                return ActionResult.Accept("Repair started; consumes 6 Alloy and 3 Cells and 15s of work.");
            }
            case PhaseFiveEmergencyOption.AccidentRebuildElsewhere:
            {
                if (cmd.Sector is not { } target || target == incident.Epicenter || !Valid(target) ||
                    At(target).Port is not { Owner: Banner.Freehold, Integrity: > 0 } other || !other.Has(Facility.Shipyard) && !other.Has(Facility.Refinery))
                    return ActionResult.Reject("Rebuild elsewhere needs another owned industrial port.");
                emergency.RebuiltSector = target.Value;
                emergency.ProductionStopped = false;
                emergency.Progress += 30;
                PhaseFiveAddEvidence(incident, $"Capacity rebuilt at {Catalog.Sector(target).Name}");
                if (emergency.Progress >= emergency.RequiredProgress)
                    PhaseFiveResolveIncident(incident, true, $"Capacity rebuilt at {Catalog.Sector(target).Name}; original berth remains damaged.");
                return ActionResult.Accept($"Rebuilt disabled capacity at {Catalog.Sector(target).Name}.");
            }
            default:
                return ActionResult.Reject("Unsupported industrial accident response.");
        }
    }

    private void PhaseFiveSyncRefugees(PhaseFiveIncident incident)
    {
        var emergency = incident.Emergency;
        if (emergency is null || incident.Kind != CrisisKind.RefugeeEmergency) return;
        var linked = PhaseFiveEvacuationList.Where(p => p.RefugeeIncidentId == incident.Id).ToArray();
        var allocated = linked.Sum(p => p.TotalPeople);
        var waiting = Math.Max(0, emergency.DisplacedTotal - allocated);
        var inTransit = 0;
        var arrived = 0;
        var lost = 0;
        var resettled = 0;
        foreach (var plan in linked)
        {
            switch (plan.Status)
            {
                case PhaseFiveEvacuationStatus.Reserved:
                case PhaseFiveEvacuationStatus.Boarding:
                    waiting += plan.WaitingCount;
                    break;
                case PhaseFiveEvacuationStatus.Departed:
                case PhaseFiveEvacuationStatus.HeldAboard:
                    inTransit += plan.WaitingCount;
                    arrived += plan.ArrivedCount;
                    lost += plan.LostCount;
                    resettled += plan.ResettledCount;
                    break;
                case PhaseFiveEvacuationStatus.Arrived:
                case PhaseFiveEvacuationStatus.Resettled:
                case PhaseFiveEvacuationStatus.Returned:
                    arrived += plan.ArrivedCount;
                    lost += plan.LostCount;
                    resettled += plan.ResettledCount;
                    break;
                case PhaseFiveEvacuationStatus.Cancelled:
                    lost += plan.LostCount;
                    break;
            }
        }
        emergency.RefugeeWaiting = waiting;
        emergency.RefugeeInTransit = inTransit;
        emergency.RefugeeArrived = arrived;
        emergency.RefugeeLost = lost;
        emergency.RefugeeResettled = resettled;
    }

    public PhaseFiveRefugeeReconciliation PhaseFiveRefugeeReconciliation(int incidentId)
    {
        var incident = PhaseFiveIncidentList.Find(i => i.Id == incidentId);
        if (incident?.Emergency is not { } emergency) return default;
        PhaseFiveSyncRefugees(incident);
        var total = emergency.RefugeeWaiting + emergency.RefugeeInTransit + emergency.RefugeeArrived + emergency.RefugeeLost;
        return new(emergency.DisplacedTotal, emergency.RefugeeWaiting, emergency.RefugeeInTransit,
            emergency.RefugeeArrived, emergency.RefugeeLost, emergency.RefugeeResettled, total == emergency.DisplacedTotal);
    }

    public int PhaseFiveRefugeeBenefit(int incidentId)
    {
        var incident = PhaseFiveIncidentList.Find(i => i.Id == incidentId);
        if (incident is null) return 0;
        PhaseFiveSyncRefugees(incident);
        return incident.Emergency is { RefugeeArrived: > 0 } emergency ? emergency.RefugeeArrived * 10 : 0;
    }

    private void PhaseFiveResolveEmergencyIfDone(PhaseFiveIncident incident, long tick)
    {
        var emergency = incident.Emergency;
        if (emergency is null || incident.Status is not (PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) return;
        var done = incident.Kind switch
        {
            CrisisKind.RogueSwarm => emergency.SourceDestroyed && emergency.Progress >= emergency.RequiredProgress,
            CrisisKind.FluxStorm => emergency.Progress >= emergency.RequiredProgress,
            CrisisKind.CommodityShortage => emergency.SupplyRestoredTons >= emergency.TargetAmount && emergency.Progress >= emergency.RequiredProgress,
            CrisisKind.LaborStrike => emergency.Progress >= 25 && (emergency.WagePaid || emergency.SafetyImproved) &&
                (emergency.WagePaid || emergency.Automated || emergency.ReplacedManagement || emergency.SafetyImproved),
            CrisisKind.FuelContamination => PhaseFiveFuelLotsClean(),
            CrisisKind.PoliticalEmbargo => (emergency.CleanSupply || emergency.WaiverActive &&
                PhaseFiveWaiverList.Any(w => w.Partner == emergency.Partner && w.Material == emergency.Material && w.Binding && w.UntilTick > tick)) &&
                emergency.Progress >= emergency.RequiredProgress,
            CrisisKind.RefugeeEmergency => emergency.RefugeeArrived >= emergency.TargetAmount && emergency.RefugeeWaiting == 0 &&
                emergency.RefugeeInTransit == 0 && emergency.RefugeeResettled >= emergency.TargetAmount,
            CrisisKind.IndustrialAccident => emergency.Progress >= emergency.RequiredProgress &&
                (emergency.Repaired || emergency.RebuiltSector >= 0),
            _ => false
        };
        if (!done) return;
        if (incident.Kind == CrisisKind.LaborStrike)
        {
            var workplace = Settlement(incident.Epicenter);
            var restore = Math.Max(0, emergency.ReducedEmployed - (emergency.Automated ? 1 : 0) - (emergency.ReplacedManagement ? 2 : 0));
            workplace.Employed = Math.Min(workplace.Population, Math.Min(workplace.Jobs, workplace.Employed + restore));
            emergency.ReducedEmployed = 0;
        }
        var aftermath = incident.Kind switch
        {
            CrisisKind.RogueSwarm => $"Raider attacks reduced; nests cleared; salvage seeded={emergency.SalvageSeeded}.",
            CrisisKind.FluxStorm => $"Storm front passed; sensor age clears; wear {PhaseFive.EquipmentWear} remains measured.",
            CrisisKind.CommodityShortage => $"{emergency.Material} supply restored ({emergency.SupplyRestoredTons} t); yards can resume.",
            CrisisKind.LaborStrike => $"Workplace settled: wages {(emergency.WagePaid ? "paid" : "not paid")}, safety {emergency.SafetyImproved}, backlog {emergency.Backlog}.",
            CrisisKind.FuelContamination => $"Contaminated lots purified or quarantined; clean alternatives stayed available.",
            CrisisKind.PoliticalEmbargo => $"Covered trade restored via {(emergency.WaiverActive ? "waiver" : "alternative source")}; both sides recorded lost revenue {emergency.LostRevenue}.",
            CrisisKind.RefugeeEmergency => $"Displaced people reconciled: arrived {emergency.RefugeeArrived}, lost {emergency.RefugeeLost}, resettled {emergency.RefugeeResettled}.",
            CrisisKind.IndustrialAccident => $"Capacity recovered: repaired={emergency.Repaired}, rebuilt at {(emergency.RebuiltSector >= 0 ? Catalog.Sector(new SectorId(emergency.RebuiltSector)).Name : "origin")}, casualties {emergency.Casualties}.",
            _ => "Resolved."
        };
        PhaseFiveResolveIncident(incident, true, aftermath);
    }

    private bool PhaseFiveFuelLotsClean()
    {
        foreach (var lot in PhaseFiveFuelLotList)
            if (lot.Contaminated && !lot.Quarantined && !lot.Purified) return false;
        return PhaseFiveFuelLotList.Any(l => l.Contaminated);
    }

    private void PhaseFiveStepIncidentSecond(PhaseFiveIncident incident, long tick)
    {
        if (incident.Status is PhaseFiveIncidentStatus.Resolved or PhaseFiveIncidentStatus.Expired) return;
        if (tick >= incident.EndTick)
        {
            if (incident.Kind == CrisisKind.IndustrialAccident)
            {
                incident.Status = PhaseFiveIncidentStatus.Expired;
                incident.ResolvedTick = tick;
                incident.ResolvedByContainment = false;
                incident.Aftermath = "Ignored accident left permanent capacity loss and casualties.";
                incident.Emergency ??= new();
                incident.Aftermath += $" Disabled capacity {incident.Emergency.DisabledCapacity}, casualties {incident.Emergency.Casualties}.";
                PhaseFiveAddEvidence(incident, $"Expired at t{tick}: {incident.Aftermath}");
                PhaseFiveCooldownList.Add(new PhaseFiveCooldown { Kind = incident.Kind, Sector = incident.Epicenter, UntilTick = tick + PhaseFiveIncidentCooldownTicks });
                PhaseFiveEmergencyLogList.Add(new PhaseFiveEmergencyLog { IncidentId = incident.Id, Kind = incident.Kind, Outcome = "Expired", Tick = tick });
                Report($"EMERGENCY EXPIRED: {incident.Kind} at {Catalog.Sector(incident.Epicenter).Name} — {incident.Aftermath}", NoticeKind.Alert);
                return;
            }
            var aftermath = incident.Kind switch
            {
                CrisisKind.RogueSwarm => $"Unchecked swarm lost {incident.Emergency?.LostTons ?? 0} t cargo and kept raiding.",
                CrisisKind.FluxStorm => "Storm passed unchecked; sensors and output suffered missed work.",
                CrisisKind.CommodityShortage => $"Shortage persisted; idle yards backlog {incident.Emergency?.Backlog ?? 0}.",
                CrisisKind.LaborStrike => $"Strike hardened; backlog {incident.Emergency?.Backlog ?? 0} and loyalty fell.",
                CrisisKind.FuelContamination => "Untraced contamination persisted in distribution.",
                CrisisKind.PoliticalEmbargo => "Embargo persisted; both sides kept losing revenue.",
                CrisisKind.RefugeeEmergency => "Displaced residents remained waiting or lost without resettlement.",
                _ => "Incident expired without containment."
            };
            PhaseFiveResolveIncident(incident, false, aftermath);
            if (incident.Kind == CrisisKind.PoliticalEmbargo && incident.Emergency is not null) incident.Emergency.WaiverActive = false;
            return;
        }
        if (incident.Status == PhaseFiveIncidentStatus.Warning)
        {
            if (tick < incident.WarningUntilTick) return;
            incident.Status = PhaseFiveIncidentStatus.Active;
            if (incident.Kind == CrisisKind.IndustrialAccident) PhaseFiveApplyAccidentStart(incident);
            PhaseFiveAddEvidence(incident, $"Warning elapsed at t{tick}; incident active");
            Report($"EMERGENCY ACTIVE: {incident.Kind} at {Catalog.Sector(incident.Epicenter).Name}.", NoticeKind.Alert);
        }

        // Advance emergency timers.
        var emergency = incident.Emergency ??= new();
        if (emergency.AlternativeReadyTick > 0 && tick >= emergency.AlternativeReadyTick && incident.Kind == CrisisKind.CommodityShortage)
        {
            var units = Math.Max(1, emergency.TargetAmount);
            var sector = incident.Epicenter;
            if (At(sector).Port is { Owner: Banner.Freehold } port)
            {
                var material = emergency.Material ?? Material.Ore;
                port.Stock = port.Stock.Add(material, units);
                emergency.SupplyRestoredTons += units;
                emergency.Progress += 25;
                emergency.AlternativeReadyTick = 0;
                PhaseFiveAddEvidence(incident, $"Alternative source delivered {units} t {material}");
            }
        }
        if (emergency.PurifyReadyTick > 0 && tick >= emergency.PurifyReadyTick && incident.Kind == CrisisKind.FuelContamination)
        {
            var lot = PhaseFiveFuelLotList.Find(l => l.Id == (int)emergency.EffectUntilTick);
            if (lot is { Contaminated: true })
            {
                lot.Purified = true;
                lot.Quarantined = false;
                lot.Traced = true;
                lot.Inspected = true;
                emergency.PurifiedLots++;
                emergency.RestrictedLots = PhaseFiveFuelLotList.Count(l => PhaseFiveIsLotRestricted(l.Id));
                emergency.Progress += 30;
                PhaseFiveAddEvidence(incident, $"Lot {lot.Id} purified; restriction lifted");
            }
            emergency.PurifyReadyTick = 0;
        }
        if (emergency.RepairReadyTick > 0 && tick >= emergency.RepairReadyTick && incident.Kind == CrisisKind.IndustrialAccident)
        {
            if (At(incident.Epicenter).Port is { } port)
            {
                port.Integrity = Math.Min(port.MaximumIntegrity, Math.Max(port.Integrity, emergency.PreAccidentIntegrity));
                emergency.Repaired = true;
                emergency.DisabledCapacity = 0;
                emergency.ProductionStopped = false;
                emergency.Progress += 35;
                PhaseFiveAddEvidence(incident, $"Repair work completed at t{tick}; integrity restored to {port.Integrity}");
            }
            emergency.RepairReadyTick = 0;
        }

        // Spread only along the documented vector.
        var affected = incident.AffectedSectors ?? [];
        if (incident.Vector == PhaseFiveIncidentVector.LaneNeighbors && affected.Count < incident.MaxSectors &&
            tick >= incident.LastSpreadTick + incident.SpreadIntervalTicks)
        {
            incident.LastSpreadTick = tick;
            foreach (var id in affected.ToArray())
            {
                foreach (var neighbor in Network.Neighbors(new SectorId(id)))
                {
                    if (!Charted(neighbor) || affected.Contains(neighbor.Value)) continue;
                    affected.Add(neighbor.Value);
                    incident.Stage = Math.Min(4, incident.Stage + 1);
                    PhaseFiveAddEvidence(incident, $"Spread along lane vector to {Catalog.Sector(neighbor).Name} at t{tick}");
                    Report($"{incident.Kind} spread to {Catalog.Sector(neighbor).Name}!", NoticeKind.Alert);
                    goto SpreadDone;
                }
            }
            SpreadDone: ;
        }

        // Approach effects once per second.
        if (tick <= incident.LastDrainTick) goto EmergencyEffects;
        incident.LastDrainTick = tick;
        if (incident.Approach == SituationApproach.Contain)
        {
            incident.CommittedWork += PhaseFiveHasCombatShipInIncident(incident) ? 2 : 1;
            if (!incident.HasSourceDrain && !PhaseFiveHasCombatShipInIncident(incident))
                PhaseFiveDrainSupply(incident, tick, 1);
            if (PhaseFiveHasCombatShipInIncident(incident))
                PhaseFiveAddEvidence(incident, $"Screened affected sectors at t{tick}");
        }
        else if (incident.Approach == SituationApproach.Overcharge)
        {
            var powered = false;
            foreach (var id in affected)
            {
                if (At(new SectorId(id)).Port is { Owner: Banner.Freehold, Stock.Cells: >= 1 } port)
                {
                    port.Stock = port.Stock.Add(Material.Cells, -1);
                    powered = true;
                }
            }
            if (powered)
            {
                incident.CommittedWork += 2;
                PhaseFive.EquipmentWear += 1;
            }
            else
            {
                if (!incident.HasSourceDrain) PhaseFiveDrainSupply(incident, tick, 1);
                PhaseFiveAddEvidence(incident, $"Overcharge starved of cells at t{tick}");
            }
        }
        else
        {
            incident.CommittedWork += 1;
            if (!incident.HasSourceDrain) PhaseFiveDrainSupply(incident, tick, 2);
            if (PhaseFiveHasEvacuationPlan(incident)) PhaseFiveAddEvidence(incident, $"Evacuation protecting people at t{tick}");
            else incident.CommittedWork = Math.Max(0, incident.CommittedWork - 1);
        }

        if (incident.Budget > 0)
        {
            incident.Budget = Math.Max(0, incident.Budget - 1);
            incident.CommittedWork += 1;
        }
        if (incident.CommittedWork >= emergency.RequiredProgress && incident.Status == PhaseFiveIncidentStatus.Active &&
            incident.Kind == CrisisKind.FluxStorm)
        {
            PhaseFiveResolveIncident(incident, true, $"{incident.Kind} contained with {incident.CommittedWork} committed work.");
            return;
        }

    EmergencyEffects:
        PhaseFiveEmergencyStep(incident, tick);
        PhaseFiveResolveEmergencyIfDone(incident, tick);
    }

    private void PhaseFiveDrainSupply(PhaseFiveIncident incident, long tick, int amount)
    {
        foreach (var id in incident.AffectedSectors ?? [])
        {
            var port = At(new SectorId(id)).Port;
            if (port is not null && port.SupplySeconds > 0)
                port.SupplySeconds = Math.Max(0, port.SupplySeconds - amount);
        }
    }

    private void PhaseFiveEmergencyStep(PhaseFiveIncident incident, long tick)
    {
        var emergency = incident.Emergency;
        if (emergency is null) return;
        switch (incident.Kind)
        {
            case CrisisKind.RogueSwarm:
                if (!emergency.SourceDestroyed && tick >= emergency.AttackNextTick && tick > incident.StartedTick)
                {
                    emergency.AttackNextTick = tick + 10 * (long)TicksPerSecond;
                    var protectedNow = tick <= emergency.EscortUntilTick || tick <= emergency.EffectUntilTick ||
                        PhaseFiveHasCombatShipInIncident(incident);
                    if (!protectedNow)
                    {
                        var port = (incident.AffectedSectors ?? []).Select(id => At(new SectorId(id)).Port)
                            .FirstOrDefault(p => p is { Owner: Banner.Freehold, Stock.Total: > 0 });
                        if (port is not null)
                        {
                            var material = port.Stock.Ore > 0 ? Material.Ore : port.Stock.Ice > 0 ? Material.Ice :
                                port.Stock.Cells > 0 ? Material.Cells : Material.Alloy;
                            var lost = Math.Min(3, port.Stock[material]);
                            if (lost > 0)
                            {
                                port.Stock = port.Stock.Add(material, -lost);
                                emergency.LostTons += lost;
                                incident.RecoverableLosses += lost * 5;
                                PhaseFiveAddEvidence(incident, $"Undefended branch lost {lost} t {material} at t{tick}");
                            }
                        }
                    }
                }
                break;
            case CrisisKind.FluxStorm:
                PhaseFive.SensorDegradeUntil = Math.Max(PhaseFive.SensorDegradeUntil, tick + 10 * (long)TicksPerSecond);
                var affectedFlux = incident.AffectedSectors ?? [];
                var exposed = 0;
                foreach (var ship in State.Ships)
                {
                    if (!ship.Alive || ship.Banner != Banner.Freehold || !affectedFlux.Contains(ship.Sector.Value)) continue;
                    var kind = PhaseFiveFluxClassOf(ship);
                    if (kind == PhaseFiveFluxClass.Exposed)
                    {
                        exposed++;
                        ship.Heat = Math.Min(100, ship.Heat + (emergency.Shutdown ? 1 : 2));
                        PhaseFive.EquipmentWear += 1;
                    }
                    else if (kind == PhaseFiveFluxClass.Retrofitted) ship.Heat = Math.Min(100, ship.Heat + 1);
                }
                emergency.ExposedTons += exposed;
                foreach (var id in affectedFlux)
                {
                    var port = At(new SectorId(id)).Port;
                    if (port is not null && !emergency.Shutdown && port.SupplySeconds > 0)
                        port.SupplySeconds = Math.Max(0, port.SupplySeconds - 1);
                }
                break;
            case CrisisKind.CommodityShortage:
                if (tick % (5 * TicksPerSecond) == 0) emergency.Backlog += 1;
                break;
            case CrisisKind.LaborStrike:
                if (tick % (5 * TicksPerSecond) == 0) emergency.Backlog += 1;
                break;
            case CrisisKind.PoliticalEmbargo:
                if (tick > incident.StartedTick)
                {
                    emergency.LostRevenue += 2;
                    Of(Banner.Freehold).Credits = Math.Max(0, Of(Banner.Freehold).Credits - 1);
                    if (emergency.Partner is { } partner && partner != Banner.Freehold && Enum.IsDefined(partner))
                        Of(partner).Credits = Math.Max(0, Of(partner).Credits - 1);
                }
                break;
            case CrisisKind.RefugeeEmergency:
                PhaseFiveSyncRefugees(incident);
                break;
            case CrisisKind.IndustrialAccident:
                if (emergency.DisabledCapacity > 0 && emergency.RebuiltSector < 0 && tick % (5 * TicksPerSecond) == 0)
                    emergency.Backlog += 1;
                break;
        }
    }

    private enum PhaseFiveFluxClass { Exposed, Sheltered, Retrofitted }
    private PhaseFiveFluxClass PhaseFiveFluxClassOf(Ship ship)
    {
        var port = At(ship.Sector).Port;
        if (ship.Docked && port is { Owner: Banner.Freehold, Integrity: > 0 } && port.Has(Facility.Battery))
            return PhaseFiveFluxClass.Sheltered;
        if (ship.Fit.Shield == Module.Bulwark) return PhaseFiveFluxClass.Retrofitted;
        return PhaseFiveFluxClass.Exposed;
    }

    public PhaseFiveFluxClassification PhaseFiveFluxClassification(int incidentId)
    {
        var incident = PhaseFiveIncidentList.Find(i => i.Id == incidentId);
        if (incident is null) return default;
        int exposed = 0, sheltered = 0, retrofitted = 0;
        var affected = incident.AffectedSectors ?? [];
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || !affected.Contains(ship.Sector.Value)) continue;
            switch (PhaseFiveFluxClassOf(ship))
            {
                case PhaseFiveFluxClass.Exposed: exposed++; break;
                case PhaseFiveFluxClass.Sheltered: sheltered++; break;
                default: retrofitted++; break;
            }
        }
        return new(exposed, sheltered, retrofitted);
    }

    private void PhaseFiveAutoTriggers(PhaseFiveState state, long tick)
    {
        if (PhaseFivePeaceful) return;

        // Warned flux fronts cross after their warning window.
        if (state.FluxFronts is { Count: > 0 } fronts)
        {
            foreach (var front in fronts)
            {
                if (front.ActiveIncidentId != 0 || tick < front.ActiveTick) continue;
                if (PhaseFiveIncidentList.Count(i => (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) >= PhaseFiveMaxActiveIncidents) continue;
                if (PhaseFiveCooldownActive(CrisisKind.FluxStorm, front.Sector, tick)) continue;
                var incident = PhaseFiveCreateIncident(CrisisKind.FluxStorm, front.Sector, immediate: false,
                    PhaseFiveIncidentCause.FluxFront, frontierHandoff: false, sourceKey: null, null, null, 0);
                front.ActiveIncidentId = incident.Id;
                Report($"FLUX STORM crossing {Catalog.Sector(front.Sector).Name}; warned front is now live.", NoticeKind.Alert);
            }
        }

        if (state.ShortageSignals is { Count: > 0 } shortages)
            foreach (var signal in shortages.ToArray())
            {
                if (PhaseFiveIncidentList.Count(i => (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) >= PhaseFiveMaxActiveIncidents) break;
                if (!Valid(signal.Sector) || !Charted(signal.Sector) || At(signal.Sector).Port is not { Owner: Banner.Freehold } ||
                    PhaseFiveCooldownActive(CrisisKind.CommodityShortage, signal.Sector, tick)) continue;
                var port = At(signal.Sector).Port!;
                if (port.Stock[signal.Material] + port.MarketStock[signal.Material] > 2) { shortages.Remove(signal); continue; }
                var incident = PhaseFiveCreateIncident(CrisisKind.CommodityShortage, signal.Sector, immediate: false,
                    PhaseFiveIncidentCause.CommodityDepletion, false, null, signal.Material, null, 5);
                shortages.Remove(signal);
                Report($"COMMODITY SHORTAGE: {signal.Material} at {Catalog.Sector(signal.Sector).Name} — {incident.StableId}.", NoticeKind.Alert);
            }

        if (state.LaborGrievances is { Count: > 0 } grievances)
            foreach (var grievance in grievances.ToArray())
            {
                if (PhaseFiveIncidentList.Count(i => (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) >= PhaseFiveMaxActiveIncidents) break;
                if (!Valid(grievance.Sector) || (State.Settlements?.Find(s => s.Sector == grievance.Sector)?.Employed ?? 0) <= 0 ||
                    PhaseFiveCooldownActive(CrisisKind.LaborStrike, grievance.Sector, tick)) continue;
                var incident = PhaseFiveCreateIncident(CrisisKind.LaborStrike, grievance.Sector, immediate: false,
                    PhaseFiveIncidentCause.LaborDispute, false, null, null, null, 0);
                PhaseFiveApplyStrikeStart(incident);
                grievances.Remove(grievance);
                Report($"LABOR STRIKE: staffed hours lost at {Catalog.Sector(grievance.Sector).Name} — {incident.StableId}.", NoticeKind.Alert);
            }

        if (state.Displacements is { Count: > 0 } displacements)
            foreach (var signal in displacements.ToArray())
            {
                if (PhaseFiveIncidentList.Count(i => (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) >= PhaseFiveMaxActiveIncidents) break;
                if (!Valid(signal.Sector) || !Charted(signal.Sector) ||
                    (State.Settlements?.Find(s => s.Sector == signal.Sector)?.Population ?? 0) <= 0 ||
                    PhaseFiveEvacuationCapacity(signal.Sector) <= 0 ||
                    PhaseFiveCooldownActive(CrisisKind.RefugeeEmergency, signal.Sector, tick)) continue;
                var incident = PhaseFiveCreateIncident(CrisisKind.RefugeeEmergency, signal.Sector, immediate: false,
                    PhaseFiveIncidentCause.Displacement, false, null, null, null, signal.People);
                PhaseFiveApplyRefugeeStart(incident, signal.Sector, signal.People);
                displacements.Remove(signal);
                Report($"REFUGEE EMERGENCY: displaced residents at {Catalog.Sector(signal.Sector).Name} — {incident.StableId}.", NoticeKind.Alert);
            }

        // Ignored hazard risks become accidents after a grace window.
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold, PhaseFiveRiskLevel: >= 3 } port) continue;
            if (tick - port.PhaseFiveRiskSinceTick < 30 * (long)TicksPerSecond) continue;
            if (PhaseFiveIncidentList.Any(i => i.Kind == CrisisKind.IndustrialAccident && i.Epicenter == sector.Id &&
                i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) continue;
            if (PhaseFiveCooldownActive(CrisisKind.IndustrialAccident, sector.Id, tick)) continue;
            if (PhaseFiveIncidentList.Count(i => (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) >= PhaseFiveMaxActiveIncidents) break;
            var incident = PhaseFiveCreateIncident(CrisisKind.IndustrialAccident, sector.Id, immediate: true,
                PhaseFiveIncidentCause.IndustrialHazard, false, null, null, null, 0);
            PhaseFiveApplyAccidentStart(incident);
            Report($"INDUSTRIAL ACCIDENT: ignored risk at {Catalog.Sector(sector.Id).Name} — {incident.StableId}.", NoticeKind.Alert);
        }

        // A traced contaminated lot raises a fuel emergency with warning visibility.
        if (PhaseFiveFuelLotList.Any(l => l.Contaminated && l.Traced && !l.Purified && !l.Quarantined) &&
            !PhaseFiveIncidentList.Any(i => i.Kind == CrisisKind.FuelContamination && i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active))
        {
            var lot = PhaseFiveFuelLotList.First(l => l.Contaminated && l.Traced && !l.Purified && !l.Quarantined);
            if (!PhaseFiveCooldownActive(CrisisKind.FuelContamination, lot.Sector, tick) &&
                PhaseFiveIncidentList.Count(i => i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active) < PhaseFiveMaxActiveIncidents)
            {
                var incident = PhaseFiveCreateIncident(CrisisKind.FuelContamination, lot.Sector, immediate: false,
                    PhaseFiveIncidentCause.ContaminatedFuel, false, null, Material.Cells, null, 0);
                incident.Emergency!.RestrictedLots = PhaseFiveFuelLotList.Count(l => PhaseFiveIsLotRestricted(l.Id));
                Report($"FUEL CONTAMINATION: traced lot {lot.Id} restricted at {Catalog.Sector(lot.Sector).Name}.", NoticeKind.Alert);
            }
        }

        // Rogue swarm from real raider heat.
        foreach (var sector in State.Sectors)
        {
            if (GetSectorRaiderHeat(sector.Id) < 60f) continue;
            if (PhaseFiveIncidentList.Any(i => i.Kind == CrisisKind.RogueSwarm && i.Epicenter == sector.Id &&
                i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) continue;
            if (PhaseFiveCooldownActive(CrisisKind.RogueSwarm, sector.Id, tick)) continue;
            if (PhaseFiveIncidentList.Count(i => (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) >= PhaseFiveMaxActiveIncidents) break;
            var incident = PhaseFiveCreateIncident(CrisisKind.RogueSwarm, sector.Id, immediate: false,
                PhaseFiveIncidentCause.RaiderPressure, false, null, null, null, 0);
            Report($"ROGUE SWARM: raider pressure at {Catalog.Sector(sector.Id).Name} — {incident.StableId}.", NoticeKind.Alert);
        }
    }

    public bool PhaseFiveIsEmbargoRestricted(Banner actor, Banner counterparty, Material material)
    {
        if (actor == counterparty) return false;
        foreach (var incident in PhaseFiveIncidentList)
        {
            if (incident.Kind != CrisisKind.PoliticalEmbargo || incident.Status is not (PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) continue;
            if (incident.Emergency is not { } emergency) continue;
            if (emergency.Partner != counterparty && emergency.Partner != actor) continue;
            var waived = PhaseFiveWaiverList.Any(w => w.Partner == counterparty && w.Material == material && w.UntilTick > State.Tick);
            if (!waived) return true;
        }
        return false;
    }

    public bool PhaseFiveIsProductionBlocked(SectorId sector)
    {
        if (!Valid(sector)) return false;
        foreach (var incident in PhaseFiveIncidentList)
        {
            if (incident.Epicenter != sector || incident.Status is not (PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active)) continue;
            if (incident.Emergency is { } emergency && emergency.ProductionStopped) return true;
            if (incident.Kind == CrisisKind.CommodityShortage && (incident.Emergency?.SupplyRestoredTons ?? 0) < (incident.Emergency?.TargetAmount ?? 5)) return true;
        }
        return false;
    }

    // ----- 5C evacuation -----

    public int PhaseFiveEvacuationCapacity(SectorId sector)
    {
        if (!Valid(sector)) return 0;
        var total = 0;
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Banner == Banner.Freehold && ship.Sector == sector && ship.TransitSeconds == 0)
                total += Math.Max(0, ship.Capacity - ship.Payload);
        foreach (var plan in PhaseFiveEvacuationList)
            if ((plan.Status is PhaseFiveEvacuationStatus.Reserved or PhaseFiveEvacuationStatus.Boarding) && plan.Origin == sector)
                total = Math.Max(0, total - plan.ReservedCapacity);
        return total;
    }

    public int PhaseFiveHousingCapacity(SectorId sector)
    {
        if (!Valid(sector) || At(sector).Port is not { Integrity: > 0 } port) return 0;
        var capacity = 8 + port.Level * 6 + (port.Has(Facility.Depot) ? 6 : 0) + (port.Has(Facility.Relay) ? 2 : 0);
        foreach (var schedule in PhaseFiveReconstructionList)
            if (schedule.Sector == sector && schedule.Complete) capacity += schedule.HousingCapacityAdded;
        var population = State.Settlements?.Find(s => s.Sector == sector)?.Population ?? 0;
        var reserved = 0;
        foreach (var plan in PhaseFiveEvacuationList)
            if (plan.Destination == sector && (plan.Status is PhaseFiveEvacuationStatus.Reserved or PhaseFiveEvacuationStatus.Boarding or PhaseFiveEvacuationStatus.Departed or PhaseFiveEvacuationStatus.HeldAboard))
                reserved += plan.HousingReserved;
        return Math.Max(0, capacity - population - reserved);
    }

    private static Load PhaseFiveEvacEssentials(int people) =>
        new(Cells: Math.Max(1, (people + 3) / 4), Ice: Math.Max(1, (people + 1) / 2));

    private bool PhaseFiveAcceptingDestination(SectorId sector, bool neutralRefuge)
    {
        if (!Valid(sector) || !Charted(sector) || At(sector).Port is not { Integrity: > 0 } port) return false;
        if (port.Owner == Banner.Freehold) return port.Has(Facility.Relay);
        return neutralRefuge && Between(Banner.Freehold, port.Owner) != Relation.War;
    }

    public ActionResult PhaseFiveReserveEvacuation(PhaseFiveReserveEvacuation cmd)
    {
        if (cmd.Origin == cmd.Destination || !Valid(cmd.Origin) || !Valid(cmd.Destination))
            return ActionResult.Reject("Choose distinct origin and destination sectors.");
        if (!Charted(cmd.Origin) || !Charted(cmd.Destination))
            return ActionResult.Reject("Evacuation needs charted sectors.");
        if (At(cmd.Origin).Port is not { Owner: Banner.Freehold, Integrity: > 0 })
            return ActionResult.Reject("Evacuation origin must be an owned Freehold port.");
        if (!PhaseFiveAcceptingDestination(cmd.Destination, cmd.NeutralRefuge))
            return ActionResult.Reject("Destination is closed, at war or lacks a neutral refuge agreement.");
        var named = cmd.NamedExceptions ?? [];
        var total = cmd.Passengers + named.Count;
        if (total is < 1 or > 200) return ActionResult.Reject("Reserve 1–200 people.");
        if (cmd.Passengers < 0) return ActionResult.Reject("Passenger count cannot be negative.");
        if (named.Any(e => string.IsNullOrWhiteSpace(e.Name) || e.Name.Length > 48))
            return ActionResult.Reject("Named exceptions need a short name.");
        if (named.Select(e => e.Name).Distinct(StringComparer.Ordinal).Count() != named.Count)
            return ActionResult.Reject("Named exceptions must be unique people.");

        var settlement = Settlement(cmd.Origin);
        var alreadyReserved = PhaseFiveEvacuationList.Where(p => p.Origin == cmd.Origin &&
            (p.Status is PhaseFiveEvacuationStatus.Reserved or PhaseFiveEvacuationStatus.Boarding)).Sum(p => p.TotalPeople);
        var availableResidents = settlement.Population - alreadyReserved;
        if (total > availableResidents)
            return ActionResult.Reject($"Reserve no more residents than remain at origin ({availableResidents} available).");
        if (cmd.MoveSkilled > total || cmd.MoveSkilled < 0)
            return ActionResult.Reject("Skilled movers must be between 0 and the party size.");
        if (cmd.MoveSkilled > settlement.SkilledLabor)
            return ActionResult.Reject($"Only {settlement.SkilledLabor} skilled workers remain at origin.");

        // Capacity reservation over real ships at the berth.
        var candidates = State.Ships.Where(s => s.Alive && s.Banner == Banner.Freehold && s.Sector == cmd.Origin &&
            s.TransitSeconds == 0).OrderBy(s => s.Id.Value).ToList();
        var usedShips = PhaseFiveEvacuationList.Where(p => p.Status is PhaseFiveEvacuationStatus.Reserved or PhaseFiveEvacuationStatus.Boarding)
            .SelectMany(p => p.CarrierIds ?? []).ToHashSet();
        var freeShips = candidates.Where(s => !usedShips.Contains(s.Id.Value)).ToList();
        var spare = freeShips.Sum(s => Math.Max(0, s.Capacity - s.Payload));
        var convertedSeats = 0;
        var conversionLoss = 0;
        Ship? conversionShip = null;
        if (cmd.ConvertCargo)
        {
            conversionShip = freeShips.Where(s => s.Docked && s.Cargo.Total == 0 && s.Packed.Total == 0)
                .OrderByDescending(s => s.Capacity).FirstOrDefault();
            if (conversionShip is null)
                return ActionResult.Reject("Cargo conversion needs a docked empty carrier at the origin berth.");
            spare -= Math.Max(0, conversionShip.Capacity - conversionShip.Payload);
            convertedSeats = conversionShip.Capacity * 6 / 10;
            conversionLoss = conversionShip.Capacity - convertedSeats;
            spare += convertedSeats;
        }
        if (total > spare)
            return ActionResult.Reject($"Not enough passenger capacity: need {total}, have {Math.Max(0, spare)} at origin.");
        var chosen = new List<int>();
        var seats = convertedSeats;
        if (conversionShip is not null) chosen.Add(conversionShip.Id.Value);
        foreach (var ship in freeShips.Where(s => s.Id != conversionShip?.Id))
        {
            if (seats >= total) break;
            chosen.Add(ship.Id.Value);
            seats += Math.Max(0, ship.Capacity - ship.Payload);
        }

        // Housing and destination essentials are reserved before boarding.
        var housing = PhaseFiveHousingCapacity(cmd.Destination);
        if (total > housing)
            return ActionResult.Reject($"Destination housing insufficient: need {total}, available {housing}.");
        var destPort = At(cmd.Destination).Port!;
        var essentials = PhaseFiveEvacEssentials(total);
        if (!destPort.Stock.Covers(essentials))
            return ActionResult.Reject($"Destination lacks essentials: needs {essentials.Describe()}.");
        destPort.Stock -= essentials;

        var state = PhaseFive;
        var incident = PhaseFiveIncidentList.FirstOrDefault(i => i.Kind == CrisisKind.RefugeeEmergency &&
            i.Epicenter == cmd.Origin && i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active);
        var plan = new PhaseFiveEvacuationPlan
        {
            Id = ++state.NextEvacuationId,
            Origin = cmd.Origin,
            Destination = cmd.Destination,
            Passengers = cmd.Passengers,
            NamedExceptions = named.Select(e => new PhaseFiveNamedException { Name = e.Name, Kind = e.Kind }).ToList(),
            CarrierIds = chosen,
            ReservedCapacity = total,
            HousingReserved = total,
            EssentialsReserved = essentials,
            CargoConverted = cmd.ConvertCargo,
            CargoConversionLoss = conversionLoss,
            ConvertedSeats = convertedSeats,
            ConvertedShipId = conversionShip?.Id.Value,
            RequestedSkilled = cmd.MoveSkilled,
            WaitingCount = total,
            Status = PhaseFiveEvacuationStatus.Reserved,
            Priority = cmd.Priority,
            ReservedTick = State.Tick,
            TenderEscort = cmd.TenderEscort,
            ProtectedCorridor = cmd.ProtectedCorridor,
            NeutralRefuge = cmd.NeutralRefuge,
            ReturnAfterReception = cmd.ReturnAfterReception,
            RefugeeIncidentId = incident?.Id ?? 0
        };
        PhaseFiveEvacuationList.Add(plan);
        if (incident is not null) PhaseFiveSyncRefugees(incident);
        PhaseFiveLog($"Evac plan {plan.Id} reserved {total} people {cmd.Origin.Value}->{cmd.Destination.Value}; conversion loss {conversionLoss} t");
        return ActionResult.Accept($"Evac plan {plan.Id}: {total} people reserved across {chosen.Count} carrier(s); housing {total} and " +
            $"essentials {essentials.Describe()} held at {Catalog.Sector(cmd.Destination).Name}; cargo conversion loss {conversionLoss} t disclosed.");
    }

    public ActionResult PhaseFiveDepartEvacuation(PhaseFiveDepartEvacuation cmd)
    {
        var plan = PhaseFiveEvacuationList.Find(p => p.Id == cmd.PlanId);
        if (plan is null) return ActionResult.Reject("Select an evacuation plan.");
        if (plan.Status != PhaseFiveEvacuationStatus.Reserved)
            return ActionResult.Reject("Only a reserved evacuation plan can depart.");
        var total = plan.TotalPeople;
        var settlement = Settlement(plan.Origin);
        if (settlement.Population < total)
            return ActionResult.Reject("Residents remaining at origin fell below the reserved party; re-plan before boarding.");
        foreach (var id in plan.CarrierIds ?? [])
        {
            var ship = Find(new ShipId(id));
            if (ship is null || !ship.Alive || ship.Sector != plan.Origin || ship.TransitSeconds != 0)
                return ActionResult.Reject("A reserved carrier is no longer available at origin; release and rebook capacity.");
        }
        if (plan.RequestedSkilled > settlement.SkilledLabor)
            return ActionResult.Reject("Not enough skilled workers remain at origin to move.");

        settlement.Population = Math.Max(0, settlement.Population - total);
        plan.DepartedCount = total;
        plan.WaitingCount = total;
        plan.OriginRemainingPopulation = settlement.Population;
        plan.OriginAbandonedAssets = At(plan.Origin).Port?.Stock.Total ?? 0;
        if (plan.RequestedSkilled > 0)
        {
            var skilled = Math.Min(plan.RequestedSkilled, settlement.SkilledLabor);
            settlement.SkilledLabor = Math.Max(0, settlement.SkilledLabor - skilled);
            settlement.Employed = Math.Max(0, settlement.Employed - skilled);
            plan.SkilledLaborMoved = skilled;
        }
        plan.DepartTick = State.Tick;
        var travel = PhaseFiveTravelSeconds(plan.Origin, plan.Destination, plan.TenderEscort, plan.ProtectedCorridor);
        plan.ArrivalTick = State.Tick + travel * (long)TicksPerSecond;
        plan.Status = PhaseFiveEvacuationStatus.Departed;
        (plan.Log ??= []).Add($"Departed t{State.Tick} with {total}; arrival t{plan.ArrivalTick}; skilled moved {plan.SkilledLaborMoved}; " +
            $"charter tonnage unchanged ({State.Progress.Delivered})");
        PhaseFiveLog($"Evac plan {plan.Id} departed with {total} people; arrival t{plan.ArrivalTick}");
        return ActionResult.Accept($"Plan {plan.Id} departed with {total} people; skilled labour {plan.SkilledLaborMoved} left productive capacity; " +
            $"arrival in {travel}s; no charter tonnage was generated.");
    }

    private int PhaseFiveTravelSeconds(SectorId origin, SectorId destination, bool tender, bool corridor)
    {
        var hops = Math.Max(1, Network.HopDistance(origin, destination));
        var seconds = hops * 4;
        if (tender) seconds -= 1;
        if (corridor) seconds -= 1;
        return Math.Max(2, seconds);
    }

    public ActionResult PhaseFiveInterruptEvacuation(PhaseFiveInterruptEvacuation cmd)
    {
        var plan = PhaseFiveEvacuationList.Find(p => p.Id == cmd.PlanId);
        if (plan is null) return ActionResult.Reject("Select an evacuation plan.");
        if (plan.Status is not (PhaseFiveEvacuationStatus.Departed or PhaseFiveEvacuationStatus.HeldAboard))
            return ActionResult.Reject("Only a crossing in progress can be interrupted.");
        if (plan.Interrupted)
            return ActionResult.Reject("This crossing interruption was already resolved once.");
        plan.Interrupted = true;
        plan.InterruptResolvedTick = State.Tick;

        if (cmd.DivertTo is { } alternative)
        {
            if (alternative == plan.Destination || !PhaseFiveAcceptingDestination(alternative, plan.NeutralRefuge))
                return ActionResult.Reject("Diverted landing needs a reachable accepting alternative.");
            if (PhaseFiveHousingCapacity(alternative) < plan.WaitingCount)
                return ActionResult.Reject("Alternative destination lacks housing for the diverted landing.");
            var altPort = At(alternative).Port!;
            var needs = PhaseFiveEvacEssentials(plan.WaitingCount);
            if (!altPort.Stock.Covers(needs))
                return ActionResult.Reject("Alternative destination lacks essentials for the diverted landing.");
            if (At(plan.Destination).Port is { } oldPort) oldPort.Stock += plan.EssentialsReserved;
            altPort.Stock -= needs;
            plan.EssentialsReserved = needs;
            plan.DivertedFrom = plan.Destination.Value;
            plan.Destination = alternative;
            plan.DivertedLanding = true;
            plan.Status = PhaseFiveEvacuationStatus.Departed;
            plan.ArrivalTick = State.Tick + PhaseFiveTravelSeconds(plan.Origin, alternative, plan.TenderEscort, plan.ProtectedCorridor) * (long)TicksPerSecond;
            (plan.Log ??= []).Add($"Diverted from {Catalog.Sector(new SectorId(plan.DivertedFrom)).Name} to {Catalog.Sector(alternative).Name} at t{State.Tick}");
            return ActionResult.Accept($"Plan {plan.Id} diverted to {Catalog.Sector(alternative).Name}; essentials and housing re-held.");
        }

        plan.Status = PhaseFiveEvacuationStatus.HeldAboard;
        if (cmd.RescueTender || plan.TenderEscort || plan.ProtectedCorridor)
        {
            var exception = plan.NamedExceptions?.FirstOrDefault(e => !e.Rescued && !e.Lost);
            if (exception is not null) exception.Rescued = true;
            if (plan.LostCount > 0 && exception is not null)
            {
                plan.LostCount = Math.Max(0, plan.LostCount - 1);
                plan.WaitingCount = Math.Min(plan.TotalPeople, plan.WaitingCount + 1);
            }
            (plan.Log ??= []).Add($"Rescue tender covered the interruption at t{State.Tick}; held aboard");
            PhaseFiveLog($"Evac plan {plan.Id} held aboard under rescue cover");
            return ActionResult.Accept($"Plan {plan.Id} held aboard; rescue tender protected named exceptions; no loss applied.");
        }
        var lost = Math.Min(plan.WaitingCount, Math.Max(1, plan.TotalPeople / 4));
        plan.LostCount += lost;
        plan.WaitingCount = Math.Max(0, plan.WaitingCount - lost);
        var victim = plan.NamedExceptions?.FirstOrDefault(e => !e.Rescued && !e.Lost);
        if (victim is not null) victim.Lost = true;
        (plan.Log ??= []).Add($"Interruption without rescue at t{State.Tick}; lost {lost}");
        PhaseFiveLog($"Evac plan {plan.Id} lost {lost} people once");
        return ActionResult.Accept($"Plan {plan.Id} interrupted: {lost} people lost (applied once); {plan.WaitingCount} remain aboard.");
    }

    public ActionResult PhaseFiveRescueEvacuee(PhaseFiveRescueEvacuee cmd)
    {
        var plan = PhaseFiveEvacuationList.Find(p => p.Id == cmd.PlanId);
        if (plan is null) return ActionResult.Reject("Select an evacuation plan.");
        if (plan.Status is not (PhaseFiveEvacuationStatus.Departed or PhaseFiveEvacuationStatus.HeldAboard))
            return ActionResult.Reject("Rescue applies to a party still in transit or held aboard.");
        if (!plan.TenderEscort && !plan.ProtectedCorridor)
            return ActionResult.Reject("Named rescue needs a rescue tender or protected corridor.");
        var exception = plan.NamedExceptions?.Find(e => string.Equals(e.Name, cmd.Name, StringComparison.Ordinal));
        if (exception is null) return ActionResult.Reject("No named exception matches that person.");
        if (exception.Rescued) return ActionResult.Reject("That named exception is already rescued.");
        if (exception.Lost)
            return ActionResult.Reject("That person was already lost; rescue applies once before loss.");
        exception.Rescued = true;
        (plan.Log ??= []).Add($"Rescued named exception {exception.Name} at t{State.Tick}");
        return ActionResult.Accept($"Rescued {exception.Name} under rescue cover; counted once in the arriving party.");
    }

    public ActionResult PhaseFiveAssignEvacuees(PhaseFiveAssignEvacuees cmd)
    {
        var plan = PhaseFiveEvacuationList.Find(p => p.Id == cmd.PlanId);
        if (plan is null) return ActionResult.Reject("Select an evacuation plan.");
        if (plan.Status is not (PhaseFiveEvacuationStatus.Arrived or PhaseFiveEvacuationStatus.Resettled))
            return ActionResult.Reject("Assign evacuees only after reception at the destination.");
        var settlement = Settlement(plan.Destination);
        var jobs = Math.Max(0, settlement.Jobs - settlement.Employed);
        var assignable = Math.Max(0, plan.ArrivedCount - plan.AssignedCount);
        var assign = Math.Min(jobs, assignable);
        if (assign <= 0) return ActionResult.Reject("No open jobs or unassigned arrivals at the destination.");
        settlement.Employed = Math.Min(settlement.Jobs, settlement.Employed + assign);
        plan.AssignedCount += assign;
        (plan.Log ??= []).Add($"Assigned {assign} arrivals into destination jobs at t{State.Tick}");
        var incident = PhaseFiveIncidentList.Find(i => i.Id == plan.RefugeeIncidentId);
        if (incident is not null) PhaseFiveSyncRefugees(incident);
        return ActionResult.Accept($"Assigned {assign} received evacuee(s) to {Catalog.Sector(plan.Destination).Name} jobs.");
    }

    public ActionResult PhaseFiveRequestReturn(PhaseFiveRequestReturn cmd)
    {
        var plan = PhaseFiveEvacuationList.Find(p => p.Id == cmd.PlanId);
        if (plan is null) return ActionResult.Reject("Select an evacuation plan.");
        if (plan.Status != PhaseFiveEvacuationStatus.Arrived)
            return ActionResult.Reject("Return skilled labour only after reception at the destination.");
        if (!plan.ReturnAfterReception) return ActionResult.Reject("This plan did not reserve a return after reception.");
        if (plan.SkilledLaborMoved <= 0) return ActionResult.Reject("No skilled labour travelled with this plan.");
        if (plan.AssignedCount < plan.SkilledLaborMoved)
            return ActionResult.Reject("Assign the skilled arrivals to destination work before returning them.");
        var returnTo = cmd.ReturnTo ?? plan.Origin;
        if (!Valid(returnTo) || returnTo == plan.Destination) return ActionResult.Reject("Choose a valid return sector.");
        plan.ReturnRequested = true;
        plan.ReturnReadyTick = State.Tick + 5 * (long)TicksPerSecond;
        plan.Origin = returnTo;
        (plan.Log ??= []).Add($"Return authorized to {Catalog.Sector(returnTo).Name} at t{State.Tick}");
        return ActionResult.Accept($"Return of {plan.SkilledLaborMoved} skilled worker(s) to {Catalog.Sector(returnTo).Name} authorized after reception and assignment.");
    }

    public ActionResult PhaseFiveCompleteResettlement(PhaseFiveCompleteResettlement cmd)
    {
        var plan = PhaseFiveEvacuationList.Find(p => p.Id == cmd.PlanId);
        if (plan is null) return ActionResult.Reject("Select an evacuation plan.");
        if (plan.Status != PhaseFiveEvacuationStatus.Arrived)
            return ActionResult.Reject("Only an arrived party can be resettled.");
        plan.ResettledCount = plan.ArrivedCount;
        plan.Status = PhaseFiveEvacuationStatus.Resettled;
        (plan.Log ??= []).Add($"{plan.ResettledCount} people resettled permanently at {Catalog.Sector(plan.Destination).Name}");
        var incident = PhaseFiveIncidentList.Find(i => i.Id == plan.RefugeeIncidentId);
        if (incident is not null) PhaseFiveSyncRefugees(incident);
        return ActionResult.Accept($"Plan {plan.Id}: {plan.ResettledCount} people permanently resettled at {Catalog.Sector(plan.Destination).Name}; " +
            $"origin abandoned assets recorded ({plan.OriginAbandonedAssets} t).");
    }

    public PhaseFiveEvacuationSummary PhaseFiveEvacuationSummary(int planId)
    {
        var plan = PhaseFiveEvacuationList.Find(p => p.Id == planId);
        if (plan is null) return default;
        var destPort = Valid(plan.Destination) ? At(plan.Destination).Port : null;
        var destState = destPort is null ? "closed" : !PhaseFiveAcceptingDestination(plan.Destination, plan.NeutralRefuge) ? "refusing" :
            plan.DivertedLanding ? "diverted" : "accepting";
        return new(plan.Id, plan.Status, plan.TotalPeople, plan.DepartedCount, plan.WaitingCount, plan.ArrivedCount,
            plan.LostCount, plan.ResettledCount, plan.ReturnedCount, plan.OriginRemainingPopulation,
            PhaseFiveEvacuationCapacity(plan.Origin), destState);
    }

    public ActionResult PhaseFivePlanReconstruction(PhaseFivePlanReconstruction cmd)
    {
        if (!Valid(cmd.Sector) || !Enum.IsDefined(cmd.Mode) || !Enum.IsDefined(cmd.Contractor))
            return ActionResult.Reject("Choose a valid sector, reconstruction mode and contractor.");
        if (At(cmd.Sector).Port is not { Integrity: > 0 })
            return ActionResult.Reject("Reconstruction needs a standing port.");
        if (cmd.Contractor != Banner.Freehold && cmd.Contractor != Banner.Meridian && cmd.Contractor != Banner.Cinder && cmd.Contractor != Banner.Vesper)
            return ActionResult.Reject("Choose a real contractor.");
        var required = cmd.Mode == PhaseFiveReconstructionMode.InPlace ? 40 : 30;
        if (cmd.FundedCredits < required)
            return ActionResult.Reject($"{cmd.Mode} reconstruction needs at least {required} cr funded.");
        if (Credits < cmd.FundedCredits) return ActionResult.Reject("Treasury cannot fund that reconstruction schedule.");
        var items = cmd.Mode == PhaseFiveReconstructionMode.InPlace
            ? new[] { ("Housing", 6), ("Power", 4), ("Repair", 6), ("WorkforceReturn", 4), ("Production", 8) }
            : new[] { ("Housing", 6), ("Power", 4), ("WorkforceReturn", 4), ("Production", 6) };
        Of(Banner.Freehold).Credits -= cmd.FundedCredits;
        if (cmd.Contractor != Banner.Freehold) Of(cmd.Contractor).Credits = checked(Of(cmd.Contractor).Credits + cmd.FundedCredits);
        var schedule = new PhaseFiveReconstructionSchedule
        {
            Id = ++PhaseFive.NextReconstructionId,
            Sector = cmd.Sector,
            Mode = cmd.Mode,
            Contractor = cmd.Contractor,
            FundedCredits = cmd.FundedCredits,
            TotalWork = items.Sum(i => i.Item2),
            CreatedTick = State.Tick,
            Items = items.Select(i => new PhaseFiveReconstructionItem { Kind = i.Item1, RequiredWork = i.Item2 }).ToList(),
            AbandonedAssets = At(cmd.Sector).Port?.Stock.Total ?? 0,
            LostOutput = (State.Settlements?.Find(s => s.Sector == cmd.Sector)?.Population ?? 0) / 10,
            Relationship = cmd.Contractor == Banner.Freehold ? "Own crews kept the contract." : $"{Catalog.Faction(cmd.Contractor).Name} won the reconstruction contract."
        };
        PhaseFiveReconstructionList.Add(schedule);
        PhaseFiveLog($"Reconstruction {schedule.Id} funded {cmd.FundedCredits} cr at {cmd.Sector.Value} ({cmd.Mode}, {cmd.Contractor})");
        return ActionResult.Accept($"Reconstruction {schedule.Id}: {cmd.Mode} at {Catalog.Sector(cmd.Sector).Name}, {cmd.FundedCredits} cr funded, " +
            $"{schedule.TotalWork} work units, contractor {Catalog.Faction(cmd.Contractor).Name}.");
    }

    private void PhaseFiveStepEvacuationSecond(PhaseFiveEvacuationPlan plan, long tick)
    {
        if (plan.Status == PhaseFiveEvacuationStatus.Departed)
        {
            if (!PhaseFiveAcceptingDestination(plan.Destination, plan.NeutralRefuge))
            {
                if (!plan.DestinationClosedNoted)
                {
                    plan.DestinationClosedNoted = true;
                    (plan.Log ??= []).Add($"Destination {Catalog.Sector(plan.Destination).Name} closed at t{tick}; party holds for diversion or rescue.");
                }
                return;
            }
            if (tick < plan.ArrivalTick) return;
            // Arrive with everyone still aboard; losses were already removed from WaitingCount.
            var arrived = plan.WaitingCount;
            plan.ArrivedCount = arrived;
            plan.WaitingCount = 0;
            plan.Status = PhaseFiveEvacuationStatus.Arrived;
            var dest = Settlement(plan.Destination);
            dest.Population += arrived;
            if (plan.SkilledLaborMoved > 0) dest.SkilledLabor = Math.Min(dest.Population, dest.SkilledLabor + plan.SkilledLaborMoved);
            (plan.Log ??= []).Add($"Arrived at {Catalog.Sector(plan.Destination).Name} t{tick} with {arrived}; skilled received {plan.SkilledLaborMoved}");
            PhaseFiveLog($"Evac plan {plan.Id} arrived with {arrived} people at {plan.Destination.Value}");
            var incident = PhaseFiveIncidentList.Find(i => i.Id == plan.RefugeeIncidentId);
            if (incident is not null) PhaseFiveSyncRefugees(incident);
        }
        else if (plan.Status == PhaseFiveEvacuationStatus.HeldAboard && PhaseFiveAcceptingDestination(plan.Destination, plan.NeutralRefuge) &&
            tick >= plan.ArrivalTick)
        {
            plan.ArrivalTick = tick;
            plan.Status = PhaseFiveEvacuationStatus.Departed;
        }
        else if (plan.Status == PhaseFiveEvacuationStatus.Arrived && plan.ReturnRequested && plan.ReturnedCount == 0 &&
            plan.SkilledLaborMoved > 0 && plan.AssignedCount >= plan.SkilledLaborMoved && tick >= plan.ReturnReadyTick)
        {
            var dest = Settlement(plan.Destination);
            var origin = Settlement(plan.Origin);
            var back = Math.Min(plan.SkilledLaborMoved, Math.Min(dest.SkilledLabor, dest.Population));
            if (back <= 0) return;
            dest.Population = Math.Max(0, dest.Population - back);
            dest.SkilledLabor = Math.Max(0, dest.SkilledLabor - back);
            dest.Employed = Math.Max(0, dest.Employed - Math.Min(back, dest.Employed));
            origin.Population += back;
            origin.SkilledLabor = Math.Min(origin.Population, origin.SkilledLabor + back);
            origin.Employed = Math.Min(origin.Jobs, origin.Employed + back);
            plan.ReturnedCount = back;
            if (plan.ReturnedCount >= plan.SkilledLaborMoved) plan.Status = PhaseFiveEvacuationStatus.Returned;
            (plan.Log ??= []).Add($"Returned {back} skilled worker(s) to {Catalog.Sector(plan.Origin).Name} at t{tick} after reception and assignment");
        }
    }

    private void PhaseFiveStepReconstructionSecond(PhaseFiveReconstructionSchedule schedule, long tick)
    {
        if (schedule.Complete || schedule.Items is not { Count: > 0 } items) return;
        if (schedule.FundedCredits <= 0) return;
        foreach (var item in items)
        {
            if (item.Complete) continue;
            if (schedule.FundedCredits <= 0) break;
            item.CompletedWork++;
            schedule.CompletedWork++;
            schedule.FundedCredits--;
            item.CreditsAllocated++;
            if (item.CompletedWork >= item.RequiredWork) item.Complete = true;
            break;
        }
        if (items.All(i => i.Complete))
        {
            schedule.Complete = true;
            schedule.Outcome = schedule.Mode == PhaseFiveReconstructionMode.InPlace ?
                "Reconstructed in place: housing, power, repair, workforce return and production resumed." :
                "Permanently resettled: origin assets abandoned, destination became the new centre.";
            var sector = At(schedule.Sector);
            if (sector.Port is { } port)
            {
                if (schedule.Mode == PhaseFiveReconstructionMode.InPlace)
                {
                    port.Integrity = Math.Min(port.MaximumIntegrity, port.Integrity + 20);
                    schedule.HousingCapacityAdded = 12;
                }
                else schedule.HousingCapacityAdded = 8;
            }
            var settlement = Settlement(schedule.Sector);
            settlement.Prosperity = Math.Min(100, settlement.Prosperity + (schedule.Mode == PhaseFiveReconstructionMode.InPlace ? 8 : 4));
            settlement.EssentialCover = Math.Min(100, settlement.EssentialCover + 20);
            if (schedule.Mode == PhaseFiveReconstructionMode.PermanentResettlement)
            {
                settlement.Jobs += 6;
                schedule.NewSettlementDemand = 4;
            }
            else schedule.NewSettlementDemand = 2;
            EmitFact(SettlementFactKind.ProjectChanged, $"p5-rebuild:{schedule.Id}", $"p5-rebuild:{schedule.Id}:done:{tick}",
                actor: Banner.Freehold.ToString(), receiver: schedule.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                cost: schedule.TotalWork, detail: $"mode={schedule.Mode};contractor={schedule.Contractor};work={schedule.TotalWork}");
            Report($"RECONSTRUCTION COMPLETE: {Catalog.Sector(schedule.Sector).Name} — {schedule.Outcome}", NoticeKind.Claim);
            PhaseFiveLog($"Reconstruction {schedule.Id} complete at {schedule.Sector.Value}");
        }
    }

    // ----- 5D gates -----

    private static (SectorId A, SectorId B) PhaseFiveCanonicalPair(SectorId a, SectorId b) =>
        a.Value <= b.Value ? (a, b) : (b, a);

    private PhaseFiveGateRecord? PhaseFiveGateRecordFor(SectorId a, SectorId b, bool create)
    {
        var (first, second) = PhaseFiveCanonicalPair(a, b);
        var list = PhaseFiveGateList;
        var record = list.Find(g => (g.A == first && g.B == second) || (g.A == second && g.B == first));
        if (record is not null || !create) return record;
        if (!IsOperationalGateBetween(first, second) && State.Endgame?.Megastructures.Any(p =>
            p is { Kind: MegastructureKind.JumpGatePair, Complete: true, LinkedSector: { } linked } &&
            (p.Sector == first && linked == second || p.Sector == second && linked == first)) != true) return null;
        record = new PhaseFiveGateRecord
        {
            Id = ++PhaseFive.NextGateId,
            A = first, B = second,
            Charge = 50,
            IntegrityA = 100,
            IntegrityB = 100,
            LastSlotTick = State.Tick,
            LastUpkeepTick = State.Tick,
            LegacyMigrated = true
        };
        list.Add(record);
        PhaseFiveGateTransition(record);
        return record;
    }

    private void PhaseFiveGateTransition(PhaseFiveGateRecord gate)
    {
        if (gate.TransitionDone) return;
        gate.TransitionDone = true;
        var cost = PhaseFiveGateLegacyTransitionCost;
        var paid = 0;
        if (Credits >= cost) { Of(Banner.Freehold).Credits -= cost; paid = cost; }
        gate.LegacyTransitionCost = paid;
        gate.LastUpkeepTick = State.Tick;
        (gate.History ??= []).Add($"t{State.Tick}: legacy gate migrated to ongoing costs (transition {paid} cr; upkeep 1 Cell every 60s per endpoint)");
        PhaseFiveLog($"Gate {gate.A.Value}-{gate.B.Value} legacy migration cost {paid} cr");
    }

    public int PhaseFiveSyncGates()
    {
        if (State.Endgame is not { Megastructures: { Count: > 0 } projects }) return 0;
        foreach (var project in projects)
        {
            if (project is not { Kind: MegastructureKind.JumpGatePair, Complete: true, LinkedSector: { } linked }) continue;
            PhaseFiveGateRecordFor(project.Sector, linked, create: true);
        }
        PhaseFive.LastLegacyGateSyncTick = State.Tick;
        return PhaseFiveGateList.Count;
    }

    private bool PhaseFiveGateOperational(PhaseFiveGateRecord gate) =>
        IsOperationalGateBetween(gate.A, gate.B) && gate.IntegrityA > 0 && gate.IntegrityB > 0 && gate.Charge > 0 && !gate.Blockade;

    private bool PhaseFiveGateAccessAllowed(PhaseFiveGateRecord gate, Banner actor, Material? cargo)
    {
        if (actor == Banner.Freehold) return true;
        if (gate.Access is not { Count: > 0 } access) return false;
        foreach (var contract in access)
            if (contract.Active && contract.Partner == actor && (contract.Covered is null || contract.Covered == cargo) &&
                (contract.Quota == 0 || contract.Used < contract.Quota)) return true;
        return false;
    }

    private int PhaseFiveGatePartnerShare(PhaseFiveGateRecord gate, Banner actor)
    {
        if (actor == Banner.Freehold || gate.Access is not { Count: > 0 } access) return 0;
        var contract = access.Find(c => c.Active && c.Partner == actor);
        return contract?.TollSharePercent ?? 0;
    }

    private long PhaseFiveGateNextSlot(PhaseFiveGateRecord gate, long tick)
    {
        var spacing = Math.Max(1, gate.WindowSeconds * (long)TicksPerSecond / Math.Max(1, gate.ThroughputPerWindow));
        var next = Math.Max(tick, gate.LastSlotTick + spacing);
        return next;
    }

    private int PhaseFiveGateQueueAhead(PhaseFiveGateRecord gate, long tick) =>
        PhaseFiveGateBookingList.Count(b => b.GateId == gate.Id && b.Status == PhaseFiveGateBookingStatus.Booked &&
            b.SlotTick >= tick);

    public PhaseFiveGateQuote PhaseFiveGateQuote(SectorId from, SectorId to, Banner actor = Banner.Freehold, Material? cargo = null)
    {
        if (from == to || !Valid(from) || !Valid(to))
            return new(false, 0, 0, 0, 0, 0, 0, 0, 0, 0, false, "Choose two distinct sectors.");
        var gate = PhaseFiveGateRecordFor(from, to, create: true);
        var detourAvailable = Network.HopDistance(from, to) >= 1;
        var detourSeconds = detourAvailable ? Math.Max(1, Network.HopDistance(from, to)) * RouteHopSeconds : 0;
        if (gate is null)
            return new(false, 0, 0, 0, 0, 0, 0, 0, 0, detourSeconds, detourAvailable, "No completed Jump Gate Pair links those sectors.");
        var queue = PhaseFiveGateQueueAhead(gate, State.Tick);
        var nextSlot = PhaseFiveGateNextSlot(gate, State.Tick);
        var queueFull = nextSlot > State.Tick + PhaseFiveGateQueueMaxWaitTicks;
        var operational = PhaseFiveGateOperational(gate);
        var access = PhaseFiveGateAccessAllowed(gate, actor, cargo);
        var blocker = !operational ? (gate.Blockade ? "Gate is blockaded." : gate.Charge <= 0 ? "Gate is drained of charge." :
                gate.IntegrityA <= 0 || gate.IntegrityB <= 0 ? "A gate endpoint is damaged." : "Gate endpoint ports are not both owned intact Freehold ports.") :
            !access ? $"No access contract for {Catalog.Faction(actor).Name} on those goods." :
            queueFull ? "Gate queue is full; use the ordinary detour." : null;
        var share = PhaseFiveGatePartnerShare(gate, actor) * gate.Toll / 100;
        return new(blocker is null, GateTravelSeconds, GateHopFuel, 1, gate.Toll, gate.Toll - share, share,
            queue, nextSlot, detourSeconds, detourAvailable, blocker);
    }

    public ActionResult PhaseFiveBookGateCrossing(PhaseFiveBookGateCrossing cmd)
    {
        if (cmd.From == cmd.To || !Valid(cmd.From) || !Valid(cmd.To)) return ActionResult.Reject("Choose two distinct gate endpoints.");
        var ship = Find(cmd.Ship);
        if (ship is null || !ship.Alive) return ActionResult.Reject("Select a live ship for the crossing.");
        if (ship.Sector != cmd.From || ship.TransitSeconds != 0)
            return ActionResult.Reject("Ship must be at the departure endpoint and not in transit.");
        var gate = PhaseFiveGateRecordFor(cmd.From, cmd.To, create: true);
        if (gate is null) return ActionResult.Reject("No completed Jump Gate Pair links those sectors.");
        var actor = cmd.Payer ?? ship.Banner;
        if (!Enum.IsDefined(actor))
            return ActionResult.Reject("Choose a valid payer.");
        var quote = PhaseFiveGateQuote(cmd.From, cmd.To, actor, cmd.Cargo);
        if (!quote.Available) return ActionResult.Reject($"Gate booking refused: {quote.Blocker} No toll charged and no slot held.");
        if (Of(actor).Credits < quote.Toll)
            return ActionResult.Reject($"Payer needs {quote.Toll} cr toll; booking refused atomically, no slot held.");
        if (gate.Charge < quote.OperatingCells)
            return ActionResult.Reject("Gate charge insufficient; booking refused atomically.");
        var slot = PhaseFiveGateNextSlot(gate, State.Tick);
        if (slot > State.Tick + PhaseFiveGateQueueMaxWaitTicks)
            return ActionResult.Reject("Gate queue is full; booking refused atomically, no slot held.");
        // All checks passed; apply slot, charge and toll together.
        Of(actor).Credits -= quote.Toll;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + quote.RevenueToOwner);
        if (quote.RevenueToPartner > 0 && actor != Banner.Freehold && phaseFiveGatePartner(gate, actor) is { } partner)
            Of(partner).Credits = checked(Of(partner).Credits + quote.RevenueToPartner);
        else if (quote.RevenueToPartner > 0) Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + quote.RevenueToPartner);
        gate.OwnerRevenue += quote.RevenueToOwner;
        gate.ForeignRevenue += quote.RevenueToPartner;
        gate.CumulativeToll += quote.Toll;
        gate.Charge -= quote.OperatingCells;
        gate.LastSlotTick = slot;
        if (actor != Banner.Freehold && gate.Access is { } contracts)
        {
            var contract = contracts.Find(c => c.Active && c.Partner == actor);
            if (contract is not null) contract.Used++;
        }
        var booking = new PhaseFiveGateBooking
        {
            Id = ++PhaseFive.NextGateBookingId,
            GateId = gate.Id,
            Ship = ship.Id,
            From = cmd.From,
            To = cmd.To,
            Payer = actor,
            TollPaid = quote.Toll,
            ForecastTravelSeconds = quote.TravelSeconds,
            ForecastFuel = quote.Fuel,
            ForecastOperatingCells = quote.OperatingCells,
            BookedTick = State.Tick,
            SlotTick = slot,
            Status = PhaseFiveGateBookingStatus.Booked
        };
        PhaseFiveGateBookingList.Add(booking);
        (gate.History ??= []).Add($"t{State.Tick}: booking {booking.Id} ship {ship.Id.Value} slot t{slot} toll {quote.Toll}");
        return ActionResult.Accept($"Booking {booking.Id}: slot t{slot}, toll {quote.Toll} cr and {quote.OperatingCells} cell reserved atomically; " +
            $"forecast {quote.TravelSeconds}s / {quote.Fuel} fuel.");
    }

    private static Banner? phaseFiveGatePartner(PhaseFiveGateRecord gate, Banner actor) =>
        gate.Access?.Find(c => c.Active && c.Partner == actor)?.Partner;

    public ActionResult PhaseFiveCommitGateCrossing(PhaseFiveCommitGateCrossing cmd)
    {
        var booking = PhaseFiveGateBookingList.Find(b => b.Id == cmd.BookingId);
        if (booking is null) return ActionResult.Reject("Select a gate booking.");
        if (booking.Status != PhaseFiveGateBookingStatus.Booked) return ActionResult.Reject("Booking is no longer open.");
        if (State.Tick > booking.SlotTick + 10 * (long)TicksPerSecond) return ActionResult.Reject("The reserved slot has expired.");
        booking.Committed = true;
        return ActionResult.Accept($"Booking {booking.Id} committed; the crossing is honored even if the gate is later drained, damaged or blockaded.");
    }

    public ActionResult PhaseFiveCancelGateBooking(PhaseFiveCancelGateBooking cmd)
    {
        var booking = PhaseFiveGateBookingList.Find(b => b.Id == cmd.BookingId);
        if (booking is null) return ActionResult.Reject("Select a gate booking.");
        if (booking.Status != PhaseFiveGateBookingStatus.Booked) return ActionResult.Reject("Booking is already closed.");
        if (booking.Committed) return ActionResult.Reject("Committed crossings cannot be cancelled; they are honored.");
        booking.Status = PhaseFiveGateBookingStatus.Cancelled;
        var gate = PhaseFiveGateList.Find(g => g.Id == booking.GateId);
        if (gate is not null)
        {
            gate.Charge = Math.Min(PhaseFiveGateMaxCharge, gate.Charge + booking.ForecastOperatingCells);
            if (gate.LastSlotTick == booking.SlotTick)
            {
                var earlier = PhaseFiveGateBookingList.Where(b => b.Id != booking.Id && b.Status == PhaseFiveGateBookingStatus.Booked)
                    .Select(b => b.SlotTick).DefaultIfEmpty(State.Tick).Max();
                gate.LastSlotTick = earlier;
            }
            (gate.History ??= []).Add($"t{State.Tick}: booking {booking.Id} cancelled; toll refunded and slot released");
        }
        Of(booking.Payer).Credits = checked(Of(booking.Payer).Credits + booking.TollPaid);
        if (gate is not null)
        {
            var share = gate.Access?.Find(c => c.Active && c.Partner == booking.Payer)?.TollSharePercent ?? 0;
            var partnerShare = share * booking.TollPaid / 100;
            Of(Banner.Freehold).Credits = Math.Max(0, Of(Banner.Freehold).Credits - (booking.TollPaid - partnerShare));
            if (partnerShare > 0 && gate.Access?.Find(c => c.Active && c.Partner == booking.Payer) is { } contract &&
                Of(contract.Partner).Credits >= partnerShare)
                Of(contract.Partner).Credits -= partnerShare;
            gate.CumulativeToll = Math.Max(0, gate.CumulativeToll - booking.TollPaid);
            if (partnerShare > 0) gate.ForeignRevenue = Math.Max(0, gate.ForeignRevenue - partnerShare);
            gate.OwnerRevenue = Math.Max(0, gate.OwnerRevenue - (booking.TollPaid - partnerShare));
        }
        return ActionResult.Accept($"Booking {booking.Id} cancelled; {booking.TollPaid} cr toll refunded to {Catalog.Faction(booking.Payer).Name} and slot released.");
    }

    private void PhaseFiveStepGatesSecond(long tick)
    {
        foreach (var gate in PhaseFiveGateList)
        {
            // Legacy completed gates get their ongoing cost transition once.
            if (!gate.LegacyMigrated && IsOperationalGateBetween(gate.A, gate.B))
            {
                gate.LegacyMigrated = true;
                PhaseFiveGateTransition(gate);
            }
            if (PhaseFiveGateOperational(gate)) gate.UptimeSeconds++;
            else gate.DowntimeSeconds++;
            if (tick >= gate.LastUpkeepTick + 60 * (long)TicksPerSecond)
            {
                gate.LastUpkeepTick = tick;
                var paid = 0;
                foreach (var id in new[] { gate.A, gate.B })
                    if (At(id).Port is { Owner: Banner.Freehold, Stock.Cells: >= 1 } port)
                    {
                        port.Stock = port.Stock.Add(Material.Cells, -1);
                        paid++;
                    }
                if (paid < 2 && Credits >= 2)
                {
                    Of(Banner.Freehold).Credits = Math.Max(0, Of(Banner.Freehold).Credits - 2);
                    paid++;
                }
                (gate.History ??= []).Add($"t{tick}: ongoing upkeep paid ({paid} endpoints)");
            }
        }
        foreach (var booking in PhaseFiveGateBookingList)
        {
            if (booking.Status != PhaseFiveGateBookingStatus.Booked) continue;
            if (!booking.Committed)
            {
                if (tick > booking.SlotTick + 10 * (long)TicksPerSecond)
                {
                    PhaseFiveCancelGateBooking(new PhaseFiveCancelGateBooking(booking.Id));
                }
                continue;
            }
            if (tick < booking.SlotTick) continue;
            var endTick = booking.SlotTick + booking.ForecastTravelSeconds * (long)TicksPerSecond;
            if (tick < endTick) continue;
            var gate = PhaseFiveGateList.Find(g => g.Id == booking.GateId);
            var ship = Find(booking.Ship);
            if (gate is not null)
            {
                gate.CumulativeTraffic++;
                if (ship is { Alive: true })
                {
                    ship.Sector = booking.To;
                    ship.Next = booking.To;
                    ship.TransitSeconds = 0;
                    ship.Fuel = Math.Max(0, ship.Fuel - booking.ForecastFuel);
                    var actual = (int)Math.Max(0, (tick - booking.SlotTick) / TicksPerSecond);
                    booking.ActualTravelSeconds = actual;
                    booking.ActualFuel = booking.ForecastFuel;
                    booking.ForecastMatched = actual == booking.ForecastTravelSeconds;
                    (gate.History ??= []).Add($"t{tick}: booking {booking.Id} crossed to {booking.To.Value}; forecast {booking.ForecastTravelSeconds}s actual {actual}s");
                }
                else booking.ForecastMatched = false;
            }
            booking.Status = PhaseFiveGateBookingStatus.Crossed;
            booking.CompletedTick = tick;
            PhaseFiveLog($"Gate booking {booking.Id} crossed at t{tick}; matched={booking.ForecastMatched}");
        }
    }

    public ActionResult PhaseFiveGateDamage(PhaseFiveGateDamage cmd)
    {
        var gate = PhaseFiveGateRecordFor(cmd.From, cmd.To, create: true);
        if (gate is null) return ActionResult.Reject("Select an existing gate pair.");
        if (cmd.Amount is < 1 or > 100) return ActionResult.Reject("Damage 1–100 points.");
        if (cmd.Endpoint != gate.A && cmd.Endpoint != gate.B) return ActionResult.Reject("Endpoint must be one end of the gate pair.");
        if (cmd.Endpoint == gate.A) gate.IntegrityA = Math.Max(0, gate.IntegrityA - cmd.Amount);
        else gate.IntegrityB = Math.Max(0, gate.IntegrityB - cmd.Amount);
        (gate.History ??= []).Add($"t{State.Tick}: endpoint {cmd.Endpoint.Value} damaged by {cmd.Amount} (A={gate.IntegrityA}, B={gate.IntegrityB})");
        return ActionResult.Accept($"Gate {gate.A.Value}-{gate.B.Value}: endpoint {Catalog.Sector(cmd.Endpoint).Name} damaged; integrity A={gate.IntegrityA}, B={gate.IntegrityB}.");
    }

    public ActionResult PhaseFiveGateDrain(PhaseFiveGateDrain cmd)
    {
        var gate = PhaseFiveGateRecordFor(cmd.From, cmd.To, create: true);
        if (gate is null) return ActionResult.Reject("Select an existing gate pair.");
        if (cmd.Amount is < 1 or > 100) return ActionResult.Reject("Drain 1–100 charge.");
        gate.Charge = Math.Max(0, gate.Charge - cmd.Amount);
        (gate.History ??= []).Add($"t{State.Tick}: charge drained by {cmd.Amount} → {gate.Charge}");
        return ActionResult.Accept($"Gate {gate.A.Value}-{gate.B.Value} drained to {gate.Charge} charge.");
    }

    public ActionResult PhaseFiveGateBlockade(PhaseFiveGateBlockade cmd)
    {
        var gate = PhaseFiveGateRecordFor(cmd.From, cmd.To, create: true);
        if (gate is null) return ActionResult.Reject("Select an existing gate pair.");
        gate.Blockade = cmd.Blockade;
        (gate.History ??= []).Add($"t{State.Tick}: blockade {(cmd.Blockade ? "imposed" : "lifted")}");
        return ActionResult.Accept($"Gate {gate.A.Value}-{gate.B.Value} blockade {(cmd.Blockade ? "imposed" : "lifted")}; committed crossings stay honored.");
    }

    public ActionResult PhaseFiveGateRepair(PhaseFiveGateRepair cmd)
    {
        var gate = PhaseFiveGateRecordFor(cmd.From, cmd.To, create: true);
        if (gate is null) return ActionResult.Reject("Select an existing gate pair.");
        if (cmd.IntegrityPoints < 0 || cmd.ChargePoints < 0 || cmd.IntegrityPoints + cmd.ChargePoints <= 0)
            return ActionResult.Reject("Choose positive repair points.");
        var costCredits = cmd.IntegrityPoints * 2 + cmd.ChargePoints;
        var costAlloy = cmd.IntegrityPoints;
        var costCells = cmd.ChargePoints;
        var port = At(gate.A).Port;
        if (Credits < costCredits) return ActionResult.Reject($"Gate repair needs {costCredits} cr.");
        if (port is null || port.Stock.Alloy < costAlloy || port.Stock.Cells < costCells)
            return ActionResult.Reject($"Gate repair needs {costAlloy} Alloy and {costCells} Cells at {Catalog.Sector(gate.A).Name}.");
        Of(Banner.Freehold).Credits -= costCredits;
        port.Stock = port.Stock.Add(Material.Alloy, -costAlloy).Add(Material.Cells, -costCells);
        gate.IntegrityA = Math.Min(PhaseFiveGateMaxIntegrity, gate.IntegrityA + cmd.IntegrityPoints);
        gate.IntegrityB = Math.Min(PhaseFiveGateMaxIntegrity, gate.IntegrityB + cmd.IntegrityPoints);
        gate.Charge = Math.Min(PhaseFiveGateMaxCharge, gate.Charge + cmd.ChargePoints);
        gate.Repairs++;
        (gate.History ??= []).Add($"t{State.Tick}: repaired {cmd.IntegrityPoints} integrity / {cmd.ChargePoints} charge for {costCredits} cr, {costAlloy} Alloy, {costCells} Cells");
        return ActionResult.Accept($"Gate repaired: integrity A={gate.IntegrityA}, B={gate.IntegrityB}, charge={gate.Charge}; repairs {gate.Repairs}.");
    }

    public ActionResult PhaseFiveSetGateAccess(PhaseFiveSetGateAccess cmd)
    {
        var gate = PhaseFiveGateRecordFor(cmd.From, cmd.To, create: true);
        if (gate is null) return ActionResult.Reject("Select an existing gate pair.");
        if (cmd.Partner == Banner.Freehold || !Enum.IsDefined(cmd.Partner))
            return ActionResult.Reject("Access contracts are for foreign houses.");
        if (cmd.TollSharePercent is < 0 or > 100) return ActionResult.Reject("Toll share is 0–100 percent.");
        if (cmd.Quota < 0) return ActionResult.Reject("Quota cannot be negative.");
        var access = gate.Access ??= [];
        var contract = access.Find(c => c.Partner == cmd.Partner && c.Covered == cmd.Covered);
        if (contract is null)
        {
            contract = new PhaseFiveGateAccess { Partner = cmd.Partner, Covered = cmd.Covered };
            access.Add(contract);
        }
        contract.TollSharePercent = cmd.TollSharePercent;
        contract.Quota = cmd.Quota;
        contract.Active = true;
        if (cmd.Quota > 0) contract.Used = 0;
        (gate.History ??= []).Add($"t{State.Tick}: access {cmd.Partner} share {cmd.TollSharePercent}% covered {cmd.Covered?.ToString() ?? "all"}");
        return ActionResult.Accept($"Gate access for {Catalog.Faction(cmd.Partner).Name}: {cmd.TollSharePercent}% toll share, " +
            $"covered {(cmd.Covered?.ToString() ?? "all goods")}, quota {cmd.Quota}.");
    }

    // ----- 5E Deep Core Strippers -----

    private static int PhaseFiveStripperStarterTons(SectorId sector, int seed) => 60 + Math.Abs((sector.Value * 13 + seed) % 40);
    private static int PhaseFiveStripperStarterGrade(SectorId sector, int seed) => 2 + Math.Abs((sector.Value + seed) % 4);

    private PhaseFiveStripperReserve? PhaseFiveStripperFor(SectorId sector) =>
        PhaseFiveStripperList.Find(r => r.Sector == sector);

    private bool PhaseFiveHasStripperMegastructure(SectorId sector) =>
        MegastructureAt(MegastructureKind.DeepCoreStripper, sector) is { Complete: true };

    public int PhaseFiveSyncStrippers()
    {
        if (State.Endgame is not { Megastructures: { Count: > 0 } projects }) return 0;
        foreach (var project in projects)
        {
            if (project is not { Kind: MegastructureKind.DeepCoreStripper, Complete: true }) continue;
            if (PhaseFiveStripperFor(project.Sector) is not null) continue;
            PhaseFiveStripperList.Add(PhaseFiveStarterReserve(project.Sector));
        }
        return PhaseFiveStripperList.Count;
    }

    private PhaseFiveStripperReserve PhaseFiveStarterReserve(SectorId sector)
    {
        var seed = State.Seed;
        var deposit = At(sector).Deposit;
        var tons = deposit is not null ? Math.Max(20, deposit.Remaining * 10 + 20) : PhaseFiveStripperStarterTons(sector, seed);
        var grade = deposit is not null ? Math.Clamp(2 + deposit.Remaining / 8, 1, 8) : PhaseFiveStripperStarterGrade(sector, seed);
        var reserve = new PhaseFiveStripperReserve
        {
            Id = ++PhaseFive.NextStripperId,
            Sector = sector,
            DepositId = deposit?.Anchor.Value ?? 0,
            DepositIdentity = deposit is not null ? $"sector:{sector.Value}:anchor:{deposit.Anchor.Value}" : $"sector:{sector.Value}:core:{seed}",
            Grade = grade,
            InitialTons = tons,
            RemainingTons = tons,
            WorkRate = 2,
            OperatingCrew = 2,
            CellDrawPerCycle = 1,
            Mode = PhaseFiveStripperMode.Careful,
            Surveyed = false,
            LegacyStarter = true,
            LastServiceTick = State.Tick,
            LastCycleTick = State.Tick,
            Warning = "Legacy stripper running on a deterministic starter reserve; survey for exact grade and tonnage."
        };
        return reserve;
    }

    public ActionResult PhaseFiveSurveyStripper(PhaseFiveSurveyStripper cmd)
    {
        if (!Valid(cmd.Sector) || !PhaseFiveHasStripperMegastructure(cmd.Sector))
            return ActionResult.Reject("Survey requires a completed Deep Core Stripper at that sector.");
        var reserve = PhaseFiveStripperFor(cmd.Sector);
        if (reserve is not null && reserve.Surveyed)
            return ActionResult.Reject("That stripper reserve is already surveyed.");
        if (reserve is null)
        {
            reserve = PhaseFiveStarterReserve(cmd.Sector);
            reserve.LegacyStarter = true;
            PhaseFiveStripperList.Add(reserve);
        }
        reserve.Surveyed = true;
        reserve.Warning = null;
        var deposit = At(cmd.Sector).Deposit;
        if (deposit is not null)
        {
            reserve.DepositId = deposit.Anchor.Value;
            reserve.DepositIdentity = $"sector:{cmd.Sector.Value}:anchor:{deposit.Anchor.Value}";
            reserve.RemainingTons = Math.Min(reserve.RemainingTons, Math.Max(0, deposit.Remaining * 10));
            reserve.InitialTons = reserve.RemainingTons + reserve.MinedTons + reserve.WrittenOffTons;
        }
        (reserve.Log ??= []).Add($"t{State.Tick}: surveyed; grade {reserve.Grade}, remaining {reserve.RemainingTons} t, identity {reserve.DepositIdentity}");
        return ActionResult.Accept($"Surveyed stripper at {Catalog.Sector(cmd.Sector).Name}: grade {reserve.Grade}, {reserve.RemainingTons} t finite reserve " +
            $"sharing deposit identity {reserve.DepositIdentity}.");
    }

    public ActionResult PhaseFiveSetStripperMode(PhaseFiveSetStripperMode cmd)
    {
        var reserve = PhaseFiveStripperFor(cmd.Sector);
        if (reserve is null) return ActionResult.Reject("No stripper reserve at that sector; survey or complete a Deep Core Stripper first.");
        if (!Enum.IsDefined(cmd.Mode)) return ActionResult.Reject("Choose a valid stripper mode.");
        if (reserve.Depleted && cmd.Mode is PhaseFiveStripperMode.Careful or PhaseFiveStripperMode.Rush)
            return ActionResult.Reject("The reserve is exhausted; only reclamation or shutdown is possible.");
        if (cmd.Mode is PhaseFiveStripperMode.Careful or PhaseFiveStripperMode.Rush && reserve.OperatingCrew <= 0)
            return ActionResult.Reject("Assign operating crew before running the stripper.");
        if (cmd.Mode == PhaseFiveStripperMode.Reclamation)
        {
            if (reserve.ReclamationDone) return ActionResult.Reject("Reclamation is already complete.");
            var take = reserve.RemainingTons;
            var room = Math.Max(0, reserve.BufferCapacity - reserve.OutputBuffer);
            var output = Math.Min(take / 2, room);
            var waste = take - output;
            reserve.RemainingTons = 0;
            reserve.MinedTons += take;
            reserve.WasteTons += waste;
            reserve.OutputBuffer += output;
            reserve.Depleted = true;
            reserve.ReclamationDone = true;
            reserve.Mode = PhaseFiveStripperMode.Reclamation;
            reserve.BlockedOutput = false;
            (reserve.Log ??= []).Add($"t{State.Tick}: reclaimed {take} t at half yield ({output} t recovered, {waste} t waste); reserve closed");
            return ActionResult.Accept($"Reclaimed stripper at {Catalog.Sector(cmd.Sector).Name}: {output} t recovered from {take} t remaining, {waste} t waste recorded.");
        }
        reserve.Mode = cmd.Mode;
        (reserve.Log ??= []).Add($"t{State.Tick}: mode {cmd.Mode}");
        return ActionResult.Accept($"Stripper at {Catalog.Sector(cmd.Sector).Name} set to {cmd.Mode}.");
    }

    public ActionResult PhaseFiveSetStripperCrew(PhaseFiveSetStripperCrew cmd)
    {
        var reserve = PhaseFiveStripperFor(cmd.Sector);
        if (reserve is null) return ActionResult.Reject("No stripper reserve at that sector.");
        if (cmd.Crew is < 0 or > 8) return ActionResult.Reject("Operating crew is 0–8.");
        reserve.OperatingCrew = cmd.Crew;
        if (cmd.Crew == 0) reserve.StaffBlocked = true;
        else if (reserve.StaffBlocked) reserve.StaffBlocked = false;
        (reserve.Log ??= []).Add($"t{State.Tick}: crew {cmd.Crew}");
        return ActionResult.Accept($"Stripper at {Catalog.Sector(cmd.Sector).Name}: operating crew {cmd.Crew}.");
    }

    public ActionResult PhaseFiveServiceStripper(PhaseFiveServiceStripper cmd)
    {
        var reserve = PhaseFiveStripperFor(cmd.Sector);
        if (reserve is null) return ActionResult.Reject("No stripper reserve at that sector.");
        var debt = reserve.MaintenanceDebt;
        var costCr = debt * 2 + 4;
        if (Credits < costCr) return ActionResult.Reject($"Service needs {costCr} cr.");
        Of(Banner.Freehold).Credits -= costCr;
        reserve.MaintenanceDebt = 0;
        reserve.Instability = Math.Max(0, reserve.Instability - 6);
        reserve.Wear = Math.Max(0, reserve.Wear - 4);
        reserve.InstabilityBlockedCycles = 0;
        reserve.LastServiceTick = State.Tick;
        reserve.PowerBlocked = false;
        reserve.ControlBlocked = false;
        (reserve.Log ??= []).Add($"t{State.Tick}: serviced for {costCr} cr");
        return ActionResult.Accept($"Serviced stripper at {Catalog.Sector(cmd.Sector).Name} for {costCr} cr; debt cleared, instability {reserve.Instability}.");
    }

    public ActionResult PhaseFiveUnloadStripper(PhaseFiveUnloadStripper cmd)
    {
        var reserve = PhaseFiveStripperFor(cmd.Sector);
        if (reserve is null) return ActionResult.Reject("No stripper reserve at that sector.");
        if (reserve.OutputBuffer <= 0) return ActionResult.Reject("Output buffer is empty.");
        if (At(cmd.Sector).Port is not { Owner: Banner.Freehold } port) return ActionResult.Reject("Stripper port is not owned Freehold.");
        var requested = cmd.Amount is > 0 ? Math.Min(cmd.Amount.Value, reserve.OutputBuffer) : reserve.OutputBuffer;
        var room = AvailableCapacity(cmd.Sector, false);
        var moved = Math.Min(requested, room);
        if (moved <= 0) return ActionResult.Reject("No warehouse room; blocked output stays in the stripper buffer.");
        port.Stock = port.Stock.Add(Material.Ore, moved);
        reserve.OutputBuffer -= moved;
        reserve.ShippedTons += moved;
        reserve.BlockedOutput = false;
        (reserve.Log ??= []).Add($"t{State.Tick}: unloaded {moved} t Ore to port; buffer {reserve.OutputBuffer}");
        return ActionResult.Accept($"Unloaded {moved} t Ore from stripper buffer to {Catalog.Sector(cmd.Sector).Name}; buffer {reserve.OutputBuffer} t.");
    }

    public ActionResult PhaseFiveStripperRivalMove(PhaseFiveStripperRivalMove cmd)
    {
        var reserve = PhaseFiveStripperFor(cmd.Sector);
        if (reserve is null) return ActionResult.Reject("No stripper reserve at that sector.");
        if (cmd.Rival == Banner.Freehold || !Enum.IsDefined(cmd.Rival)) return ActionResult.Reject("Choose a foreign rival.");
        if (!Enum.IsDefined(cmd.Move)) return ActionResult.Reject("Choose a rival move.");
        switch (cmd.Move)
        {
            case PhaseFiveRivalMoveKind.BidOutput:
                reserve.RivalBidCredits = Math.Max(1, cmd.Amount);
                (reserve.Log ??= []).Add($"t{State.Tick}: {Catalog.Faction(cmd.Rival).Name} bid {reserve.RivalBidCredits} cr/t for output");
                return ActionResult.Accept($"{Catalog.Faction(cmd.Rival).Name} bid {reserve.RivalBidCredits} cr/t for stripper output.");
            case PhaseFiveRivalMoveKind.Concession:
                if (reserve.Concessionaire is not null) return ActionResult.Reject("A concession is already active at that stripper.");
                reserve.Concessionaire = cmd.Rival;
                (reserve.Log ??= []).Add($"t{State.Tick}: concession to {Catalog.Faction(cmd.Rival).Name}");
                return ActionResult.Accept($"Granted {Catalog.Faction(cmd.Rival).Name} a concession at {Catalog.Sector(cmd.Sector).Name}.");
            case PhaseFiveRivalMoveKind.ContestAccess:
                reserve.AccessContested = true;
                (reserve.Log ??= []).Add($"t{State.Tick}: access contested by {Catalog.Faction(cmd.Rival).Name}");
                return ActionResult.Accept($"{Catalog.Faction(cmd.Rival).Name} contested access; service can clear the block.");
            default:
                reserve.PowerBlocked = true;
                reserve.ControlBlocked = true;
                (reserve.Log ??= []).Add($"t{State.Tick}: visible disruption by {Catalog.Faction(cmd.Rival).Name}; cells blocked until serviced");
                return ActionResult.Accept($"{Catalog.Faction(cmd.Rival).Name} disrupted power visibly; counterplay is to service the stripper.");
        }
    }

    private void PhaseFiveStepStrippersSecond(long tick)
    {
        foreach (var reserve in PhaseFiveStripperList)
        {
            if (reserve.Mode is PhaseFiveStripperMode.Shutdown or PhaseFiveStripperMode.Reclamation) continue;
            if (!PhaseFiveHasStripperMegastructure(reserve.Sector)) continue;
            if (reserve.Depleted || reserve.RemainingTons <= 0)
            {
                reserve.Depleted = true;
                reserve.Mode = PhaseFiveStripperMode.Shutdown;
                continue;
            }
            if (tick <= reserve.LastCycleTick) continue;
            reserve.LastCycleTick = tick;
            if (reserve.OperatingCrew <= 0)
            {
                reserve.StaffBlocked = true;
                continue;
            }
            reserve.StaffBlocked = false;
            if (reserve.Instability >= 10)
            {
                reserve.InstabilityBlockedCycles++;
                continue;
            }
            if (reserve.AccessContested)
            {
                reserve.AccessContested = false;
                continue;
            }
            var port = At(reserve.Sector).Port;
            if (port is not { Owner: Banner.Freehold }) continue;
            var rate = reserve.Mode == PhaseFiveStripperMode.Rush ? reserve.WorkRate * 2 : Math.Max(1, reserve.WorkRate - reserve.Grade / 4);
            var room = reserve.BufferCapacity - reserve.OutputBuffer;
            if (room <= 0)
            {
                reserve.BlockedOutput = true;
                continue;
            }
            var cellsNeeded = reserve.Mode == PhaseFiveStripperMode.Rush ? reserve.CellDrawPerCycle * 2 : reserve.CellDrawPerCycle;
            port = At(reserve.Sector).Port;
            if (port is { Owner: Banner.Freehold })
            {
                if (reserve.ControlBlocked || port.Stock.Cells < cellsNeeded)
                {
                    reserve.PowerBlocked = true;
                    continue;
                }
                reserve.PowerBlocked = false;
                port.Stock = port.Stock.Add(Material.Cells, -cellsNeeded);
            }
            var take = Math.Min(rate, Math.Min(reserve.RemainingTons, room));
            if (take <= 0) { reserve.BlockedOutput = true; continue; }
            var deposit = At(reserve.Sector).Deposit;
            if (reserve.DepositId > 0 && deposit is not null)
            {
                // A shared deposit identity is mined once: every unit taken also consumes from the shared seam.
                var sharedTake = Math.Min(take, deposit.Remaining);
                if (sharedTake <= 0)
                {
                    reserve.WrittenOffTons += reserve.RemainingTons;
                    reserve.RemainingTons = 0;
                    reserve.Depleted = true;
                    reserve.Mode = PhaseFiveStripperMode.Shutdown;
                    continue;
                }
                deposit.Remaining -= sharedTake;
                if (sharedTake < take)
                {
                    reserve.WrittenOffTons += reserve.RemainingTons - sharedTake;
                    reserve.RemainingTons = sharedTake;
                }
                take = sharedTake;
            }
            var waste = reserve.Mode == PhaseFiveStripperMode.Rush ? take / 3 : reserve.WasteTons > 0 && take >= 8 ? 1 : 0;
            var output = take - waste;
            reserve.RemainingTons -= take;
            reserve.MinedTons += take;
            reserve.WasteTons += waste;
            reserve.OutputBuffer += output;
            reserve.BlockedOutput = false;
            reserve.Wear += reserve.Mode == PhaseFiveStripperMode.Rush ? 2 : 1;
            reserve.MaintenanceDebt += reserve.Mode == PhaseFiveStripperMode.Rush ? 2 : 1;
            if (reserve.Mode == PhaseFiveStripperMode.Rush) reserve.Instability += 1;
            if (tick - reserve.LastServiceTick > 60 * (long)TicksPerSecond) reserve.Instability = Math.Min(10, reserve.Instability + 1);
            if (reserve.RemainingTons > 0 && reserve.DepositId > 0 && At(reserve.Sector).Deposit is { Remaining: <= 0 })
            {
                // Shared seam ran out under this reserve: write off the unrecoverable remainder.
                reserve.WrittenOffTons += reserve.RemainingTons;
                reserve.RemainingTons = 0;
            }
            if (reserve.RemainingTons <= 0)
            {
                reserve.RemainingTons = 0;
                reserve.Depleted = true;
                if (reserve.Mode is not (PhaseFiveStripperMode.Reclamation or PhaseFiveStripperMode.Shutdown))
                {
                    reserve.Mode = PhaseFiveStripperMode.Shutdown;
                    (reserve.Log ??= []).Add($"t{tick}: exhausted; {reserve.InitialTons} t initial, {reserve.MinedTons} mined, {reserve.WasteTons} waste, {reserve.OutputBuffer} buffered");
                }
            }
            if (reserve.OutputBuffer >= reserve.BufferCapacity) reserve.BlockedOutput = true;
        }
    }

    // ----- 5F Grand Drydock -----

    private bool PhaseFiveYardSieged(SectorId yard) =>
        At(yard).HostileSeconds > 0 || AssessSiege(yard).Threats > 0;

    private static (bool Licensed, PhaseFiveCapitalVariant Variant) PhaseFiveLicenseCheck(Campaign campaign, bool requested) =>
        (requested, PhaseFiveCapitalVariant.Standard);

    private bool PhaseFiveVariantLicensed(PhaseFiveCapitalVariant variant, bool licensed) =>
        variant == PhaseFiveCapitalVariant.Standard || licensed || PhaseFiveLicenseList.Contains(variant);

    private static readonly Dictionary<(PhaseFiveDrydockJobType, Hull), (int Credits, Load Inputs, int Lead, int Work)> PhaseFiveDrydockTable = new()
    {
        [(PhaseFiveDrydockJobType.CapitalVariant, Hull.Capital)] = (180, new(Alloy: 40, Cells: 20, Silica: 10), 40, 40),
        [(PhaseFiveDrydockJobType.AncientRestoration, Hull.Frigate)] = (140, new(Alloy: 20, Cells: 12, Relics: 2), 45, 45),
        [(PhaseFiveDrydockJobType.PartFabrication, Hull.Rig)] = (70, new(Alloy: 12, Cells: 4), 15, 15),
        [(PhaseFiveDrydockJobType.ForeignBuild, Hull.Hauler)] = (120, new(Alloy: 22, Cells: 10), 30, 30),
        [(PhaseFiveDrydockJobType.CivilianBuild, Hull.Rig)] = (60, new(Alloy: 10, Cells: 5), 18, 18),
        [(PhaseFiveDrydockJobType.LargeRefit, Hull.Capital)] = (110, new(Alloy: 18, Cells: 8), 25, 25),
        [(PhaseFiveDrydockJobType.RetrofitWave, Hull.Escort)] = (150, new(Alloy: 24, Cells: 12), 30, 30),
        [(PhaseFiveDrydockJobType.EmergencyMobilization, Hull.Escort)] = (130, new(Alloy: 16, Cells: 10), 8, 8)
    };

    public PhaseFiveDrydockQuote PhaseFiveQuoteDrydock(PhaseFiveQuoteDrydockJob cmd)
    {
        var spec = PhaseFiveDrydockSpec(cmd.JobType, cmd.Hull);
        var cost = spec.Credits;
        var inputs = spec.Inputs;
        var lead = spec.Lead;
        var variantNote = cmd.Variant == PhaseFiveCapitalVariant.Standard ? "standard fit" : $"{cmd.Variant} capital variant";
        if (cmd.JobType == PhaseFiveDrydockJobType.EmergencyMobilization)
        {
            cost = cost * 3 / 2;
            lead = Math.Max(4, lead / 3);
            variantNote += "; emergency mobilization premium";
        }
        var opportunity = PhaseFiveDrydockOpportunityCost(cmd.Yard, cmd.JobType, spec.Credits);
        string? blocker = null;
        if (!Valid(cmd.Yard) || !HasGrandDrydock(cmd.Yard))
            blocker = "Grand Drydock job requires a completed Grand Drydock at a supplied owned shipyard.";
        else if (!Enum.IsDefined(cmd.JobType) || !Enum.IsDefined(cmd.Hull) || !Enum.IsDefined(cmd.Variant))
            blocker = "Choose a valid drydock job, hull and variant.";
        else if (cmd.JobType is PhaseFiveDrydockJobType.CapitalVariant && cmd.Variant != PhaseFiveCapitalVariant.Standard &&
            !PhaseFiveVariantLicensed(cmd.Variant, cmd.Licensed))
            blocker = $"{cmd.Variant} is an unlicensed design; buy a license or choose the standard fit.";
        else if (cmd.JobType == PhaseFiveDrydockJobType.RetrofitWave && (cmd.WaveShips is not { Count: > 0 } || cmd.Waves < 1))
            blocker = "Retrofit wave needs named ships and at least one wave.";
        else if (cmd.JobType == PhaseFiveDrydockJobType.LargeRefit && cmd.Ship is null)
            blocker = "Large refit needs a target ship.";
        else if (cmd.JobType == PhaseFiveDrydockJobType.ForeignBuild)
        {
            var buyer = cmd.Buyer ?? Banner.Meridian;
            if (buyer == Banner.Freehold) blocker = "Foreign build needs a foreign buyer.";
            else if (Between(Banner.Freehold, buyer) == Relation.War) blocker = "Foreign buyer is at war.";
        }
        else if (cmd.JobType == PhaseFiveDrydockJobType.AncientRestoration &&
            !(State.DiscoverySites?.Any(s => s.Kind is DiscoveryKind.DerelictHulk or DiscoveryKind.AbandonedStation) ?? false) &&
            (At(cmd.Yard).Port?.Stock.Relics ?? 0) < inputs.Relics)
            blocker = "Ancient restoration needs a surveyed derelict or 2 Relics in the yard.";
        else if (cmd.JobType == PhaseFiveDrydockJobType.PartFabrication && !KeepsSpares(At(cmd.Yard).Port))
            blocker = "Part fabrication needs a Freehold shipyard with spare-part storage.";
        else if (PhaseFiveYardSieged(cmd.Yard))
            blocker = "Yard is under siege; work freezes. Use an alternate ordinary yard for essential repairs.";
        return new(blocker is null, cost, inputs, lead, opportunity, blocker, variantNote);
    }

    private static (int Credits, Load Inputs, int Lead, int Work) PhaseFiveDrydockSpec(PhaseFiveDrydockJobType type, Hull hull)
    {
        if (PhaseFiveDrydockTable.TryGetValue((type, hull), out var spec)) return spec;
        return type switch
        {
            PhaseFiveDrydockJobType.EmergencyMobilization => (130, new(Alloy: 16, Cells: 10), 8, 8),
            PhaseFiveDrydockJobType.RetrofitWave => (150, new(Alloy: 24, Cells: 12), 30, 30),
            PhaseFiveDrydockJobType.LargeRefit => (110, new(Alloy: 18, Cells: 8), 25, 25),
            PhaseFiveDrydockJobType.PartFabrication => (70, new(Alloy: 12, Cells: 4), 15, 15),
            PhaseFiveDrydockJobType.CivilianBuild => (60, new(Alloy: 10, Cells: 5), 18, 18),
            PhaseFiveDrydockJobType.ForeignBuild => (120, new(Alloy: 22, Cells: 10), 30, 30),
            PhaseFiveDrydockJobType.AncientRestoration => (140, new(Alloy: 20, Cells: 12, Relics: 2), 45, 45),
            _ => (180, new(Alloy: 40, Cells: 20, Silica: 10), 40, 40)
        };
    }

    private int PhaseFiveDrydockOpportunityCost(SectorId yard, PhaseFiveDrydockJobType next, int nextCost)
    {
        var queued = PhaseFiveDrydockJobList.Where(j => j.Yard == yard &&
            j.Status is PhaseFiveDrydockJobStatus.Queued or PhaseFiveDrydockJobStatus.Active or PhaseFiveDrydockJobStatus.Frozen or PhaseFiveDrydockJobStatus.WaitingForHull).Sum(j => j.WorkRemainingTicks);
        return queued > 0 ? nextCost + queued : nextCost;
    }

    public ActionResult PhaseFiveReserveDrydockJob(PhaseFiveReserveDrydockJob cmd)
    {
        var quoteCmd = new PhaseFiveQuoteDrydockJob(cmd.Yard, cmd.JobType, cmd.Hull, cmd.Variant, cmd.Buyer, cmd.Ship,
            cmd.WaveShips, cmd.Waves, cmd.Licensed);
        var quote = PhaseFiveQuoteDrydock(quoteCmd);
        if (!quote.Eligible) return ActionResult.Reject(quote.Blocker ?? "Drydock job refused.");
        var buyer = cmd.Buyer ?? Banner.Freehold;
        var payer = cmd.JobType == PhaseFiveDrydockJobType.ForeignBuild ? buyer : Banner.Freehold;
        var mobilization = cmd.Mobilization || cmd.JobType == PhaseFiveDrydockJobType.EmergencyMobilization;
        var cost = mobilization && cmd.JobType != PhaseFiveDrydockJobType.EmergencyMobilization ? quote.CostCredits * 3 / 2 : quote.CostCredits;
        if (Of(payer).Credits < cost)
            return ActionResult.Reject($"{Catalog.Faction(payer).Name} cannot fund {cost} cr drydock job.");
        var port = At(cmd.Yard).Port!;
        if (!port.Stock.Covers(quote.Inputs))
            return ActionResult.Reject($"Yard lacks reserved inputs: needs {quote.Inputs.Describe()}.");
        if (State.Ships.Count >= MaximumShips && cmd.JobType is not (PhaseFiveDrydockJobType.PartFabrication or PhaseFiveDrydockJobType.LargeRefit or PhaseFiveDrydockJobType.RetrofitWave))
            return ActionResult.Reject("Fleet is at its hull limit; complete or cancel another build first.");
        // Funded reservation: inputs and escrow leave their owner atomically.
        Of(payer).Credits -= cost;
        port.Stock -= quote.Inputs;
        var state = PhaseFive;
        var job = new PhaseFiveDrydockJob
        {
            Id = ++state.NextDrydockJobId,
            Yard = cmd.Yard,
            JobType = cmd.JobType,
            Hull = cmd.Hull,
            Variant = cmd.Variant,
            Buyer = buyer,
            TargetShip = cmd.Ship,
            WaveShips = cmd.WaveShips?.ToList(),
            Waves = Math.Max(1, cmd.Waves),
            WorkRemainingTicks = quote.LeadSeconds,
            EscrowCredits = cost,
            CostCredits = cost,
            InputsReserved = quote.Inputs,
            LeadSeconds = quote.LeadSeconds,
            Status = PhaseFiveDrydockJobStatus.Queued,
            ReservedTick = State.Tick,
            Mobilization = mobilization,
            OpportunityCostCredits = quote.OpportunityCostCredits,
            OwnershipTerms = string.IsNullOrWhiteSpace(cmd.OwnershipTerms) ? "Yard holds custody until delivery." : cmd.OwnershipTerms
        };
        PhaseFiveDrydockJobList.Add(job);
        PhaseFiveLog($"Drydock job {job.Id} reserved at {cmd.Yard.Value}: {cmd.JobType} {cmd.Variant}, {cost} cr escrow, inputs {quote.Inputs.Describe()}");
        return ActionResult.Accept($"Drydock job {job.Id}: {cmd.JobType} {cmd.Hull} {cmd.Variant}, {cost} cr funded in escrow, inputs {quote.Inputs.Describe()} " +
            $"reserved; lead {quote.LeadSeconds}s; next queue opportunity cost {quote.OpportunityCostCredits} cr.");
    }

    public ActionResult PhaseFiveLicenseDesign(PhaseFiveLicenseDesign cmd)
    {
        if (!Enum.IsDefined(cmd.Variant) || cmd.Variant == PhaseFiveCapitalVariant.Standard)
            return ActionResult.Reject("Choose a non-standard capital variant to license.");
        if (PhaseFiveLicenseList.Contains(cmd.Variant)) return ActionResult.Reject("That design is already licensed.");
        const int cost = 60;
        if (Credits < cost) return ActionResult.Reject($"License needs {cost} cr.");
        Of(Banner.Freehold).Credits -= cost;
        PhaseFiveLicenseList.Add(cmd.Variant);
        return ActionResult.Accept($"Licensed {cmd.Variant} capital variant for {cost} cr.");
    }

    public ActionResult PhaseFiveCancelDrydockJob(PhaseFiveCancelDrydockJob cmd)
    {
        var job = PhaseFiveDrydockJobList.Find(j => j.Id == cmd.JobId);
        if (job is null) return ActionResult.Reject("Select a drydock job.");
        if (job.Status is PhaseFiveDrydockJobStatus.Complete or PhaseFiveDrydockJobStatus.Cancelled or PhaseFiveDrydockJobStatus.Refused)
            return ActionResult.Reject("Job is already closed.");
        job.Status = PhaseFiveDrydockJobStatus.Cancelled;
        if (job.EscrowCredits > 0)
        {
            Of(job.Buyer).Credits = checked(Of(job.Buyer).Credits + job.EscrowCredits);
            job.EscrowCredits = 0;
        }
        if (At(job.Yard).Port is { Owner: Banner.Freehold } port)
            port.Stock += job.InputsReserved;
        (job.Log ??= []).Add($"t{State.Tick}: cancelled; escrow refunded and inputs returned to yard under terms: {job.OwnershipTerms}");
        return ActionResult.Accept($"Drydock job {job.Id} cancelled; escrow refunded and inputs returned under ownership terms.");
    }

    public SectorId? PhaseFiveAlternateRepairYard(SectorId yard)
    {
        if (!Valid(yard)) return null;
        var primary = At(yard);
        foreach (var sector in State.Sectors)
        {
            if (sector.Id == yard) continue;
            if (sector.Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !port.Has(Facility.Shipyard)) continue;
            if (PhaseFiveYardSieged(sector.Id)) continue;
            if (!Supplied(sector.Id)) continue;
            if (primary.HostileSeconds > 0 || primary.Port?.Integrity <= 0 || !HasGrandDrydock(yard)) return sector.Id;
            var primaryLoad = PhaseFiveDrydockJobList.Count(j => j.Yard == yard && j.Status is PhaseFiveDrydockJobStatus.Queued or PhaseFiveDrydockJobStatus.Active);
            var otherLoad = PhaseFiveDrydockJobList.Count(j => j.Yard == sector.Id && j.Status is PhaseFiveDrydockJobStatus.Queued or PhaseFiveDrydockJobStatus.Active);
            if (otherLoad < primaryLoad) return sector.Id;
        }
        return null;
    }

    private bool PhaseFiveShipAtYard(ShipId? id, SectorId yard)
    {
        if (id is not { } shipId) return false;
        var ship = Find(shipId);
        return ship is { Alive: true } && ship.Sector == yard && ship.Docked;
    }

    private void PhaseFiveStepDrydockSecond(PhaseFiveDrydockJob job, long tick)
    {
        if (job.Status is PhaseFiveDrydockJobStatus.Complete or PhaseFiveDrydockJobStatus.Cancelled or PhaseFiveDrydockJobStatus.Refused) return;
        if (At(job.Yard).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port)
        {
            job.Status = PhaseFiveDrydockJobStatus.Refused;
            job.Outcome = "Yard changed owner: half-built hull and reserved parts follow declared ownership terms.";
            (job.Log ??= []).Add($"t{tick}: yard lost; {job.Outcome}");
            return;
        }
        if (PhaseFiveYardSieged(job.Yard))
        {
            job.Frozen = true;
            job.Status = PhaseFiveDrydockJobStatus.Frozen;
            return;
        }
        if (job.Status == PhaseFiveDrydockJobStatus.Frozen) job.Status = PhaseFiveDrydockJobStatus.Queued;
        job.Frozen = false;

        // Queue: only the front job (plus mobilizations) works.
        var active = PhaseFiveDrydockJobList.Where(j => j.Yard == job.Yard &&
            j.Status is PhaseFiveDrydockJobStatus.Active or PhaseFiveDrydockJobStatus.WaitingForHull).ToList();
        var earlier = PhaseFiveDrydockJobList.Where(j => j.Yard == job.Yard && j.Id < job.Id &&
            j.Status is PhaseFiveDrydockJobStatus.Queued && !j.Frozen).OrderBy(j => j.Id).FirstOrDefault();
        if (job.Status == PhaseFiveDrydockJobStatus.Queued && !job.Mobilization && earlier is not null) return;
        if (job.Status == PhaseFiveDrydockJobStatus.Queued && active.Count > 0 && !job.Mobilization) return;
        if (job.Status == PhaseFiveDrydockJobStatus.Queued)
        {
            job.Status = PhaseFiveDrydockJobStatus.Active;
            job.StartedTick = tick;
        }
        if (job.Status is not (PhaseFiveDrydockJobStatus.Active or PhaseFiveDrydockJobStatus.WaitingForHull)) return;

        if (job.JobType is PhaseFiveDrydockJobType.LargeRefit or PhaseFiveDrydockJobType.RetrofitWave)
        {
            // Equipment changes apply only to physically serviced hulls.
            if (job.JobType == PhaseFiveDrydockJobType.LargeRefit && !PhaseFiveShipAtYard(job.TargetShip, job.Yard))
            {
                job.WaitingForHull = true;
                job.Status = PhaseFiveDrydockJobStatus.WaitingForHull;
                return;
            }
            job.WaitingForHull = false;
            job.Status = PhaseFiveDrydockJobStatus.Active;
        }

        if (job.WorkRemainingTicks > 0) job.WorkRemainingTicks--;
        if (job.WorkRemainingTicks > 0) return;

        PhaseFiveCompleteDrydockJob(job, port, tick);
    }

    private void PhaseFiveCompleteDrydockJob(PhaseFiveDrydockJob job, Port port, long tick)
    {
        switch (job.JobType)
        {
            case PhaseFiveDrydockJobType.LargeRefit:
                if (!PhaseFiveShipAtYard(job.TargetShip, job.Yard))
                {
                    job.WaitingForHull = true;
                    job.Status = PhaseFiveDrydockJobStatus.WaitingForHull;
                    return;
                }
                ApplyRefit(Find(job.TargetShip!.Value)!, job);
                break;
            case PhaseFiveDrydockJobType.RetrofitWave:
            {
                var count = job.WaveShips?.Count ?? 0;
                var perWave = Math.Max(1, count / Math.Max(1, job.Waves));
                var wave = (job.WaveShips ?? []).Skip(job.WaveIndex * perWave).Take(perWave).ToArray();
                foreach (var id in wave)
                {
                    var ship = Find(id);
                    if (ship is { Alive: true } && PhaseFiveShipAtYard(id, job.Yard))
                    {
                        ApplyRefit(ship, job);
                    }
                    else
                    {
                        job.MissedHulls++;
                        (job.Log ??= []).Add($"t{tick}: wave {job.WaveIndex} skipped absent ship {id.Value}; no free retrofit");
                    }
                }
                job.WaveIndex++;
                if (job.WaveIndex < job.Waves)
                {
                    // Phased return: next wave starts after a gap so defences stay staffed.
                    job.WorkRemainingTicks = Math.Max(5, job.LeadSeconds / Math.Max(1, job.Waves));
                    job.Status = PhaseFiveDrydockJobStatus.Queued;
                    (job.Log ??= []).Add($"t{tick}: wave {job.WaveIndex - 1} complete; next wave queues after {job.WorkRemainingTicks}s");
                    return;
                }
                break;
            }
            case PhaseFiveDrydockJobType.AncientRestoration:
            {
                var ship = PhaseFiveSpawnShip(job.Yard, job.Buyer, Hull.Frigate, $"Restored {Catalog.Sector(job.Yard).Name} Frigate");
                ship.PhaseFiveRestored = true;
                ship.PhaseFiveRefitTag = "Ancient restoration";
                break;
            }
            case PhaseFiveDrydockJobType.PartFabrication:
            {
                if (KeepsSpares(port))
                {
                    var spares = port.SpareParts ??= [];
                    if (spares.Count < SparePartsCap) spares.Add(Module.ExpandedRack);
                }
                if (job.Outcome is null) job.Outcome = "Fabricated advanced hold parts delivered to yard spares.";
                break;
            }
            case PhaseFiveDrydockJobType.ForeignBuild:
                PhaseFiveSpawnShip(job.Yard, job.Buyer, job.Hull, $"{Catalog.Faction(job.Buyer).ShortName} {Catalog.Ship(job.Hull).Name}");
                break;
            case PhaseFiveDrydockJobType.CivilianBuild:
                PhaseFiveSpawnShip(job.Yard, Banner.Freehold, job.Hull, $"Civilian {Catalog.Ship(job.Hull).Name}");
                break;
            case PhaseFiveDrydockJobType.CapitalVariant:
            case PhaseFiveDrydockJobType.EmergencyMobilization:
            {
                var ship = PhaseFiveSpawnShip(job.Yard, job.Buyer, job.Hull, $"{job.Variant} {Catalog.Ship(job.Hull).Name}");
                ship.PhaseFiveVariant = job.Variant;
                ship.PhaseFiveRefitTag = job.Variant == PhaseFiveCapitalVariant.Standard ? "Standard capital" : $"{job.Variant} variant";
                break;
            }
        }
        job.Status = PhaseFiveDrydockJobStatus.Complete;
        job.CompletedTick = tick;
        if (job.EscrowCredits > 0)
        {
            Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + job.EscrowCredits);
            job.EscrowCredits = 0;
        }
        job.Outcome ??= $"{job.JobType} delivered under ownership terms: {job.OwnershipTerms}";
        Report($"DRYDOCK JOB COMPLETE: {job.JobType} {job.Hull} {job.Variant} at {Catalog.Sector(job.Yard).Name}", NoticeKind.Claim);
        PhaseFiveLog($"Drydock job {job.Id} complete at {job.Yard.Value}; serviced={job.ServicedHulls}; missed={job.MissedHulls}");
    }

    private void ApplyRefit(Ship ship, PhaseFiveDrydockJob job)
    {
        if (job.JobType == PhaseFiveDrydockJobType.LargeRefit)
        {
            ship.Fit = Catalog.DefaultFit(ship.Hull);
            ship.PhaseFiveRefitTag = "Large refit";
        }
        else ship.PhaseFiveRefitTag = $"Retrofit wave {job.WaveIndex}";
        job.ServicedHulls++;
    }

    private Ship PhaseFiveSpawnShip(SectorId sector, Banner banner, Hull hull, string name)
    {
        var spec = Catalog.Ship(hull);
        var ship = new Ship
        {
            Id = new ShipId(State.NextShip++),
            Banner = banner,
            Hull = hull,
            Name = name,
            Sector = sector,
            Next = sector,
            Fit = Catalog.DefaultFit(hull),
            Position = new System.Numerics.Vector2(120, 0),
            Heading = 0,
            HitPoints = Math.Max(1, spec.HullPoints),
            Shield = 0,
            Crew = spec.Crew,
            Order = Order.StandbyAt(sector)
        };
        State.Ships.Add(ship);
        return ship;
    }

    // ----- 5G post-ratification -----

    private static string PhaseFiveProjectName(AmbitionKind kind) => kind switch
    {
        AmbitionKind.ProfitableGate => "Profitable Open Gate",
        AmbitionKind.RestoredRegion => "Restored Frontier Region",
        AmbitionKind.AdvancedResearch => "Advanced Research Industry",
        AmbitionKind.SecureTransport => "Secure Transport Network",
        AmbitionKind.DiversifiedSettlement => "Diversified Settlement Economy",
        _ => kind.ToString()
    };

    private bool PhaseFiveVictoryLocked(out string reason)
    {
        if (State.Revocation is not null && State.Config?.Ironman == true)
        {
            reason = "Ironman revocation is final: victory projects stay locked.";
            return true;
        }
        if (State.Revocation is not null)
        {
            reason = "Charter revoked: closing the ending cannot unlock victory projects.";
            return true;
        }
        if (!State.Progress.Won)
        {
            reason = "Victory projects unlock only after ratification.";
            return true;
        }
        reason = "";
        return false;
    }

    private string? PhaseFiveProjectWorldBlocker(AmbitionKind kind)
    {
        return kind switch
        {
            AmbitionKind.ProfitableGate => State.Endgame?.Megastructures.Any(m => m is { Kind: MegastructureKind.JumpGatePair, Complete: true }) == true
                ? null : "No completed gate pair exists to make profitable.",
            AmbitionKind.RestoredRegion => State.Settlements?.Any(s => s.Population > 0) == true
                ? null : "No inhabited settlement remains to restore.",
            AmbitionKind.AdvancedResearch => (State.UnlockedTechnologies?.Count ?? 0) > 0 || (State.TechnologyProjects?.Any(p => p.Complete) ?? false)
                ? null : "No research base or completed technology exists.",
            AmbitionKind.SecureTransport => State.Endgame?.Megastructures.Any(m => m is { Kind: MegastructureKind.JumpGatePair, Complete: true }) == true ||
                (State.Progress.CorridorProof is not null) ? null : "No transport proof or operational gate exists.",
            AmbitionKind.DiversifiedSettlement => (State.Dependence?.Count ?? 0) > 0 || (State.Settlements?.Count(s => s.Population > 0) ?? 0) >= 2
                ? null : "Settlement economy is not diversified enough.",
            _ => "Choose a valid development ambition."
        };
    }

    public ActionResult PhaseFiveSelectVictoryProject(PhaseFiveSelectVictoryProject cmd)
    {
        if (PhaseFiveVictoryLocked(out var locked)) return ActionResult.Reject(locked);
        if (!Enum.IsDefined(cmd.Kind)) return ActionResult.Reject("Choose a valid development ambition.");
        if (PhaseFiveVictoryProjectList.Any(p => p.Kind == cmd.Kind && p.Active))
            return ActionResult.Reject("That development ambition is already running (nonexclusive, one of each kind).");
        if (cmd.Fund is < 1 or > 5000) return ActionResult.Reject("Fund 1–5000 cr for the project.");
        var blocker = PhaseFiveProjectWorldBlocker(cmd.Kind);
        if (blocker is not null) return ActionResult.Reject(blocker);
        if (Credits < cmd.Fund) return ActionResult.Reject("Treasury cannot fund that development project.");
        Of(Banner.Freehold).Credits -= cmd.Fund;
        var state = PhaseFive;
        var project = new PhaseFiveVictoryProject
        {
            Id = ++state.NextProjectId,
            Kind = cmd.Kind,
            Name = PhaseFiveProjectName(cmd.Kind),
            Active = true,
            Required = 10,
            FundedCredits = cmd.Fund,
            SelectedTick = State.Tick,
            Sponsor = State.Progress.Won ? $"Post-ratification {State.RatificationPath}" : "Open Sector",
            Owner = Banner.Freehold,
            Stages = [$"t{State.Tick}: sponsored with {cmd.Fund} cr from remaining world conditions"]
        };
        PhaseFiveVictoryProjectList.Add(project);
        PhaseFiveLog($"Victory project {project.Id} {project.Kind} sponsored with {cmd.Fund} cr");
        return ActionResult.Accept($"Development project {project.Id} ({project.Name}) sponsored with {cmd.Fund} cr; " +
            $"free play remains available and the ratification receipt stays untouched.");
    }

    private void PhaseFiveStepProjectsSecond(long tick)
    {
        foreach (var project in PhaseFiveVictoryProjectList)
        {
            if (!project.Active || project.Complete) continue;
            if (project.FundedCredits <= 0)
            {
                project.Blocker = "Funding exhausted; sponsor more or accept stalled progress.";
                continue;
            }
            project.FundedCredits--;
            project.SpentCredits++;
            project.Progress = Math.Min(project.Required, project.Progress + 1);
            if (project.Progress >= project.Required)
            {
                project.Complete = true;
                project.Active = false;
                project.CompletedTick = tick;
                project.Blocker = null;
                var winners = new List<string>();
                var losers = new List<string>();
                var sectors = State.Sectors.OrderByDescending(s => s.Port?.Funds ?? 0).ThenBy(s => s.Id.Value).ToList();
                if (sectors.Count > 0) winners.Add(Catalog.Sector(sectors[0].Id).Name);
                if (sectors.Count > 1) losers.Add(Catalog.Sector(sectors[^1].Id).Name);
                project.RegionalWinners = winners;
                project.RegionalLosers = losers;
                (project.Stages ??= []).Add($"t{tick}: completed via ordinary operations; winners={string.Join(',', winners)} losers={string.Join(',', losers)}");
                EmitFact(SettlementFactKind.ProjectChanged, $"p5-project:{project.Id}", $"p5-project:{project.Id}:done:{tick}",
                    actor: Banner.Freehold.ToString(), receiver: Catalog.Home.Value.ToString(), beneficiary: Banner.Freehold,
                    quantity: project.Progress, cost: project.SpentCredits, detail: $"ambition={project.Kind};challenge={project.Name}");
                Report($"DEVELOPMENT COMPLETE: {project.Name} — regional winners {string.Join(',', winners)}; losers {string.Join(',', losers)}.",
                    NoticeKind.Claim);
            }
        }
        if (tick >= PhaseFive.LastRivalEvalTick + 30 * (long)TicksPerSecond)
        {
            PhaseFive.LastRivalEvalTick = tick;
            PhaseFiveEvaluateRivals(tick);
        }
    }

    public void PhaseFiveEvaluateRivals(long tick = 0)
    {
        if (tick == 0) tick = State.Tick;
        foreach (var banner in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper })
        {
            var faction = Of(banner);
            var ports = State.Sectors.Count(s => s.Port is { } p && p.Owner == banner && p.Integrity > 0);
            var fleets = State.Ships.Count(s => s.Alive && s.Banner == banner);
            var strength = Math.Max(0, faction.Credits / 100 + ports * 20 + fleets * 5);
            var dependence = State.Dependence?.Where(d => d.Seller == banner || d.Buyer == banner).Sum(d => d.Tons) ?? 0;
            var weakness = Math.Max(0, 100 - strength) + (faction.Credits < 100 ? 30 : 0);
            PhaseFiveRivalAction action;
            string reason;
            var exposedProject = PhaseFiveVictoryProjectList.FirstOrDefault(p => p.Active && !p.Complete);
            var damagedGate = PhaseFiveGateList.FirstOrDefault(g => g.IntegrityA < 60 || g.IntegrityB < 60 || g.Charge < 10);
            if (damagedGate is not null && faction.Credits >= 40) { action = PhaseFiveRivalAction.RepairBid; reason = "Damaged gate invites a repair bid."; }
            else if (exposedProject is not null && faction.Credits >= exposedProject.SpentCredits + 80) { action = PhaseFiveRivalAction.Buyout; reason = "Profitable project looks buyable."; }
            else if (dependence >= 20 && weakness > 50) { action = PhaseFiveRivalAction.JointControl; reason = "Dependence and weakness drive a joint-control offer."; }
            else if (dependence >= 10 && PhaseFiveVictoryProjectList.Any(p => p.Complete)) { action = PhaseFiveRivalAction.Dispute; reason = "Dependence and completed projects invite a dispute."; }
            else if (exposedProject is not null) { action = PhaseFiveRivalAction.DefendProject; reason = "Rival defends its own stake against new infrastructure."; }
            else { action = PhaseFiveRivalAction.Arbitration; reason = "Quiet competition through arbitration."; }
            var assessment = PhaseFiveRivalList.Find(r => r.Rival == banner);
            if (assessment is null) { assessment = new PhaseFiveRivalAssessment { Rival = banner }; PhaseFiveRivalList.Add(assessment); }
            assessment.Strength = strength;
            assessment.Dependence = dependence;
            assessment.Weakness = weakness;
            assessment.Action = action;
            assessment.Reason = reason;
            assessment.EvaluatedTick = tick;
        }
    }

    public ActionResult PhaseFiveRivalMove(PhaseFiveRivalMove cmd)
    {
        if (cmd.Rival == Banner.Freehold || !Enum.IsDefined(cmd.Rival)) return ActionResult.Reject("Choose a foreign rival.");
        if (!Enum.IsDefined(cmd.Action)) return ActionResult.Reject("Choose a valid rival action.");
        if (PhaseFiveVictoryLocked(out var locked) && cmd.Action != PhaseFiveRivalAction.RepairBid &&
            cmd.Action != PhaseFiveRivalAction.DefendProject)
            return ActionResult.Reject(locked);
        var state = PhaseFive;
        switch (cmd.Action)
        {
            case PhaseFiveRivalAction.DefendProject:
                return ActionResult.Accept($"{Catalog.Faction(cmd.Rival).Name} fortifies its present position; peaceful competition continues.");
            case PhaseFiveRivalAction.RepairBid:
            {
                var gate = PhaseFiveGateList.Find(g => g.Id == cmd.ProjectId) ?? PhaseFiveGateList.FirstOrDefault(g => g.IntegrityA < 60 || g.IntegrityB < 60 || g.Charge < 10);
                if (gate is null) return ActionResult.Reject("No damaged gate needs a repair bid.");
                var offer = new PhaseFiveRivalOffer
                {
                    Id = ++state.NextOfferId, Rival = cmd.Rival, Action = cmd.Action, ProjectId = gate.Id,
                    Amount = cmd.Amount > 0 ? cmd.Amount : 40, CreatedTick = State.Tick
                };
                PhaseFiveRivalOfferList.Add(offer);
                return ActionResult.Accept($"Offer {offer.Id}: {Catalog.Faction(cmd.Rival).Name} bids {offer.Amount} cr to repair gate {gate.A.Value}-{gate.B.Value}.");
            }
            case PhaseFiveRivalAction.Buyout:
            case PhaseFiveRivalAction.JointControl:
            {
                var project = PhaseFiveVictoryProjectList.Find(p => p.Id == cmd.ProjectId);
                if (project is null) return ActionResult.Reject("Select an active project for the rival offer.");
                var offer = new PhaseFiveRivalOffer
                {
                    Id = ++state.NextOfferId, Rival = cmd.Rival, Action = cmd.Action, ProjectId = project.Id,
                    Amount = cmd.Amount > 0 ? cmd.Amount : Math.Max(20, project.SpentCredits), CreatedTick = State.Tick
                };
                PhaseFiveRivalOfferList.Add(offer);
                return ActionResult.Accept($"Offer {offer.Id}: {Catalog.Faction(cmd.Rival).Name} proposes {cmd.Action} of {project.Name} for {offer.Amount} cr.");
            }
            case PhaseFiveRivalAction.Dispute:
            {
                var project = PhaseFiveVictoryProjectList.Find(p => p.Id == cmd.ProjectId);
                if (project is null) return ActionResult.Reject("Select a project in dispute.");
                var dispute = new PhaseFiveDispute
                {
                    Id = ++state.NextDisputeId, Challenger = cmd.Rival, Respondent = Banner.Freehold, ProjectId = project.Id,
                    Claim = $"Claim over {project.Name} access and dependence", Status = PhaseFiveDisputeStatus.Filed,
                    FiledTick = State.Tick
                };
                PhaseFiveDisputeList.Add(dispute);
                return ActionResult.Accept($"Dispute {dispute.Id} filed by {Catalog.Faction(cmd.Rival).Name} over {project.Name}; arbitration available.");
            }
            case PhaseFiveRivalAction.Arbitration:
                if (cmd.DisputeId <= 0) return ActionResult.Reject("Select a filed dispute to arbitrate.");
                return PhaseFiveArbitrateDispute(new PhaseFiveArbitrateDispute(cmd.DisputeId, cmd.Rival));
            default:
                return ActionResult.Reject("Unsupported rival action.");
        }
    }

    public ActionResult PhaseFiveRespondRivalOffer(PhaseFiveRespondRivalOffer cmd)
    {
        var offer = PhaseFiveRivalOfferList.Find(o => o.Id == cmd.OfferId);
        if (offer is null) return ActionResult.Reject("Select a rival offer.");
        if (!offer.Open) return ActionResult.Reject("That offer is already closed.");
        if (!cmd.Accept)
        {
            offer.Open = false;
            return ActionResult.Accept($"Offer {offer.Id} declined; {Catalog.Faction(offer.Rival).Name} may bid again later.");
        }
        if (PhaseFiveVictoryLocked(out var locked)) return ActionResult.Reject(locked);
        offer.Open = false;
        offer.Accepted = true;
        switch (offer.Action)
        {
            case PhaseFiveRivalAction.RepairBid:
            {
                var gate = PhaseFiveGateList.Find(g => g.Id == offer.ProjectId);
                if (gate is null) return ActionResult.Reject("Gate no longer exists.");
                if (Credits < offer.Amount) return ActionResult.Reject($"Repair bid settlement needs {offer.Amount} cr.");
                Of(Banner.Freehold).Credits -= offer.Amount;
                Of(offer.Rival).Credits = checked(Of(offer.Rival).Credits + offer.Amount);
                var points = Math.Min(40, 100 - Math.Min(gate.IntegrityA, gate.IntegrityB));
                if (points <= 0) points = 10;
                gate.IntegrityA = Math.Min(PhaseFiveGateMaxIntegrity, gate.IntegrityA + points);
                gate.IntegrityB = Math.Min(PhaseFiveGateMaxIntegrity, gate.IntegrityB + points);
                gate.Charge = Math.Min(PhaseFiveGateMaxCharge, gate.Charge + 10);
                gate.Repairs++;
                (gate.History ??= []).Add($"t{State.Tick}: repair bid {offer.Id} by {Catalog.Faction(offer.Rival).Name} settled for {offer.Amount} cr");
                return ActionResult.Accept($"Repair bid accepted: {Catalog.Faction(offer.Rival).Name} restored gate for {offer.Amount} cr.");
            }
            case PhaseFiveRivalAction.Buyout:
            {
                var project = PhaseFiveVictoryProjectList.Find(p => p.Id == offer.ProjectId);
                if (project is null) return ActionResult.Reject("Project no longer exists.");
                if (project.Complete || !project.Active) return ActionResult.Reject("Only an active project can be bought out.");
                if (Of(offer.Rival).Credits < offer.Amount) return ActionResult.Reject("Rival cannot fund the buyout.");
                Of(offer.Rival).Credits -= offer.Amount;
                Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + offer.Amount);
                project.Owner = offer.Rival;
                project.BoughtOut = true;
                project.Sponsor = $"{Catalog.Faction(offer.Rival).Name} buyout";
                (project.Stages ??= []).Add($"t{State.Tick}: bought out by {Catalog.Faction(offer.Rival).Name} for {offer.Amount} cr");
                return ActionResult.Accept($"Buyout accepted: {project.Name} passed to {Catalog.Faction(offer.Rival).Name} for {offer.Amount} cr.");
            }
            case PhaseFiveRivalAction.JointControl:
            {
                var project = PhaseFiveVictoryProjectList.Find(p => p.Id == offer.ProjectId);
                if (project is null) return ActionResult.Reject("Project no longer exists.");
                if (Of(offer.Rival).Credits < offer.Amount) return ActionResult.Reject("Rival cannot fund the joint-control stake.");
                Of(offer.Rival).Credits -= offer.Amount;
                Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + offer.Amount);
                project.JointControl = true;
                (project.Stages ??= []).Add($"t{State.Tick}: joint control with {Catalog.Faction(offer.Rival).Name} for {offer.Amount} cr");
                if (PhaseFiveGateList.FirstOrDefault() is { } gate)
                {
                    var access = gate.Access ??= [];
                    if (access.Find(c => c.Partner == offer.Rival) is null)
                        access.Add(new PhaseFiveGateAccess { Partner = offer.Rival, TollSharePercent = 25, Active = true });
                }
                return ActionResult.Accept($"Joint control accepted with {Catalog.Faction(offer.Rival).Name} for {offer.Amount} cr; gate access share added.");
            }
            default:
                return ActionResult.Reject("Offer type needs no acceptance action.");
        }
    }

    public ActionResult PhaseFiveArbitrateDispute(PhaseFiveArbitrateDispute cmd)
    {
        var dispute = PhaseFiveDisputeList.Find(d => d.Id == cmd.DisputeId);
        if (dispute is null) return ActionResult.Reject("Select a dispute.");
        if (dispute.Status != PhaseFiveDisputeStatus.Filed) return ActionResult.Reject("Dispute is already resolved.");
        if (!Enum.IsDefined(cmd.Arbitrator) || cmd.Arbitrator == dispute.Challenger && cmd.Arbitrator != Banner.Freehold)
            return ActionResult.Reject("Choose a neutral arbitrator (Freehold or the other house).");
        var award = Math.Min(60, 15 + dispute.Id * 5);
        if (Of(dispute.Challenger).Credits < award) award = Math.Max(0, Of(dispute.Challenger).Credits);
        Of(dispute.Challenger).Credits -= award;
        Of(dispute.Respondent).Credits = checked(Of(dispute.Respondent).Credits + award);
        dispute.Status = PhaseFiveDisputeStatus.Resolved;
        dispute.Arbitrator = cmd.Arbitrator;
        dispute.AwardCredits = award;
        dispute.ResolvedTick = State.Tick;
        dispute.Outcome = $"{Catalog.Faction(cmd.Arbitrator).Name} awarded {award} cr to {Catalog.Faction(dispute.Respondent).Name}.";
        return ActionResult.Accept($"Dispute {dispute.Id} arbitrated: {dispute.Outcome}");
    }

    // ----- Step and validation -----

    public void StepPhaseFiveSystems()
    {
        var state = PhaseFive;
        if (State.TacticalPaused)
        {
            state.LastStepTick = State.Tick;
            return;
        }
        var last = state.LastStepTick;
        if (State.Tick <= last) { state.LastStepTick = State.Tick; return; }
        var firstSecond = last / TicksPerSecond + 1;
        var lastSecond = State.Tick / TicksPerSecond;
        for (var sec = firstSecond; sec <= lastSecond; sec++)
        {
            var tick = sec * (long)TicksPerSecond;
            PhaseFiveSyncStrippers();
            PhaseFiveAutoTriggers(state, tick);
            foreach (var incident in PhaseFiveIncidentList.ToArray())
                PhaseFiveStepIncidentSecond(incident, tick);
            foreach (var plan in PhaseFiveEvacuationList.ToArray())
                PhaseFiveStepEvacuationSecond(plan, tick);
            foreach (var schedule in PhaseFiveReconstructionList.ToArray())
                PhaseFiveStepReconstructionSecond(schedule, tick);
            PhaseFiveStepGatesSecond(tick);
            PhaseFiveStepStrippersSecond(tick);
            foreach (var job in PhaseFiveDrydockJobList.ToArray())
                PhaseFiveStepDrydockSecond(job, tick);
            PhaseFiveStepProjectsSecond(tick);
        }
        state.LastStepTick = State.Tick;
    }

    public static bool ValidPhaseFiveSystems(CampaignState state)
    {
        if (state.PhaseFive is not { } s) return true;
        if (s.LastStepTick < 0 || s.LastStepTick > state.Tick) return false;
        if (s.Incidents is { } incidents)
        {
            if (incidents.Count > 32) return false;
            foreach (var i in incidents)
            {
                if (i is null || i.Id <= 0 || i.Id > s.NextIncidentId || !Enum.IsDefined(i.Kind) || !Enum.IsDefined(i.Status) ||
                    !Enum.IsDefined(i.Cause) || !Enum.IsDefined(i.Approach) || !Valid(i.Epicenter) || i.Liability < 0 ||
                    i.Budget < 0 || i.CommittedWork < 0 || i.RecoverableLosses < 0 || i.StartedTick < 0 || i.StartedTick > state.Tick ||
                    i.EndTick < i.StartedTick) return false;
                if (i.AffectedSectors is { } affected)
                {
                    if (affected.Distinct().Count() != affected.Count) return false;
                    if (i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active &&
                        (affected.Count == 0 || !affected.Contains(i.Epicenter.Value))) return false;
                    foreach (var sectorId in affected) if (!Valid(new SectorId(sectorId))) return false;
                }
            }
        }
        if (s.Cooldowns is { } cooldowns && cooldowns.Any(c => c is null || !Enum.IsDefined(c.Kind) || !Valid(c.Sector) || c.UntilTick < 0)) return false;
        if (s.FluxFronts is { } fronts && fronts.Any(f => f is null || !Valid(f.Sector) || f.ActiveTick < f.WarnTick)) return false;
        if (s.FuelLots is { } lots && lots.Any(l => l is null || l.Id <= 0 || l.Id > s.NextFuelLotId || l.Units <= 0 || !Enum.IsDefined(l.Supplier) || !Valid(l.Sector))) return false;
        if (s.Reserves is { } reserves && reserves.Any(r => r is null || !Enum.IsDefined(r.Material) || r.Tons < 0 || !Valid(r.Sector))) return false;
        if (s.Evacuations is { } plans)
        {
            if (plans.Count > 64) return false;
            foreach (var p in plans)
            {
                if (p is null || p.Id <= 0 || p.Id > s.NextEvacuationId || !Valid(p.Origin) || !Valid(p.Destination) ||
                    p.Passengers < 0 || p.ReservedCapacity < 0 || p.HousingReserved < 0 || p.WaitingCount < 0 ||
                    p.ArrivedCount < 0 || p.LostCount < 0 || p.ResettledCount < 0 || p.ReturnedCount < 0 || p.ArrivedCount > p.TotalPeople ||
                    p.LostCount > p.TotalPeople || p.ResettledCount > p.ArrivedCount || p.NamedExceptions is { } named && named.Any(n => n is null || string.IsNullOrWhiteSpace(n.Name))) return false;
            }
        }
        if (s.Reconstructions is { } schedules && schedules.Any(r => r is null || r.Id <= 0 || r.Id > s.NextReconstructionId || !Valid(r.Sector) ||
            r.FundedCredits < 0 || r.TotalWork < 0 || r.CompletedWork < 0 || r.CompletedWork > r.TotalWork || !Enum.IsDefined(r.Mode) || !Enum.IsDefined(r.Contractor))) return false;
        if (s.Gates is { } gates && gates.Any(g => g is null || g.Id <= 0 || g.Id > s.NextGateId || !Valid(g.A) || !Valid(g.B) || g.A == g.B ||
            g.Charge is < 0 or > PhaseFiveGateMaxCharge || g.IntegrityA is < 0 or > PhaseFiveGateMaxIntegrity || g.IntegrityB is < 0 or > PhaseFiveGateMaxIntegrity ||
            g.ThroughputPerWindow < 1 || g.WindowSeconds < 1 || g.Toll < 0 || g.UptimeSeconds < 0 || g.DowntimeSeconds < 0)) return false;
        if (s.GateBookings is { } bookings && bookings.Any(b => b is null || b.Id <= 0 || b.Id > s.NextGateBookingId || !Valid(b.From) || !Valid(b.To) ||
            b.From == b.To || b.TollPaid < 0 || b.ForecastTravelSeconds <= 0 || !Enum.IsDefined(b.Status))) return false;
        if (s.Strippers is { } strippers && strippers.Any(r => r is null || r.Id <= 0 || r.Id > s.NextStripperId || !Valid(r.Sector) ||
            r.InitialTons < 0 || r.RemainingTons < 0 || r.RemainingTons > r.InitialTons || r.MinedTons < 0 || r.WasteTons < 0 ||
            r.ShippedTons < 0 || r.OutputBuffer < 0 || r.OutputBuffer > r.BufferCapacity || r.MaintenanceDebt < 0 || r.Instability < 0 ||
            r.OperatingCrew is < 0 or > 8 || r.MinedTons != r.ShippedTons + r.OutputBuffer + r.WasteTons || r.WrittenOffTons < 0 || r.InitialTons != r.RemainingTons + r.MinedTons + r.WrittenOffTons)) return false;
        if (s.DrydockJobs is { } jobs && jobs.Any(j => j is null || j.Id <= 0 || j.Id > s.NextDrydockJobId || !Valid(j.Yard) ||
            j.EscrowCredits < 0 || j.WorkRemainingTicks < 0 || j.Waves < 1 || !Enum.IsDefined(j.JobType) || !Enum.IsDefined(j.Status) ||
            !j.InputsReserved.IsNonNegative())) return false;
        if (s.VictoryProjects is { } projects && projects.Any(p => p is null || p.Id <= 0 || p.Id > s.NextProjectId || !Enum.IsDefined(p.Kind) ||
            p.Progress < 0 || p.Progress > p.Required || p.FundedCredits < 0 || p.SpentCredits < 0)) return false;
        if (s.Rivals is { } rivals && rivals.Any(r => r is null || !Enum.IsDefined(r.Rival) || r.Rival == Banner.Freehold || !Enum.IsDefined(r.Action))) return false;
        if (s.RivalOffers is { } offers && offers.Any(o => o is null || o.Id <= 0 || o.Id > s.NextOfferId || !Enum.IsDefined(o.Rival) || !Enum.IsDefined(o.Action))) return false;
        if (s.Disputes is { } disputes && disputes.Any(d => d is null || d.Id <= 0 || d.Id > s.NextDisputeId || !Enum.IsDefined(d.Challenger) ||
            !Enum.IsDefined(d.Status) || d.AwardCredits < 0)) return false;
        return true;
    }
}

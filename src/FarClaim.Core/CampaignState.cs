using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed partial class CampaignState
{
    private List<Sector> sectors = [];
    private List<Ship> ships = [];
    private List<Relations> diplomacy = [];
    private List<Faction> factions = [];
    private List<Radio> log = [];
    private List<Projectile> shots = [];
    private Ledger progress = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DataPack { get; set; }
    public int Seed { get; set; }
    public uint Random { get; set; }
    public long Tick { get; set; }
    public int NextShip { get; set; } = 1;
    public int NextRock { get; set; } = 1;
    public int NextYardProject { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int LatestFreightId { get; set; }
    public ShipId Flagship { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public WingPlan Wing { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TenderTrip? Tender { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RockId? PulseTarget { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float PulseEnergy { get; set; }
    public List<Sector> Sectors { get => sectors; set => sectors = value ?? []; }
    public List<Ship> Ships { get => ships; set => ships = value ?? []; }
    public List<Relations> Diplomacy { get => diplomacy; set => diplomacy = value ?? []; }
    public List<Faction> Factions { get => factions; set => factions = value ?? []; }
    public List<Radio> Log { get => log; set => log = value ?? []; }
    public List<Projectile> Shots { get => shots; set => shots = value ?? []; }
    public Ledger Progress { get => progress; set => progress = value ?? new(); }
    public CampaignTelemetry Telemetry { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NextSquadronId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SquadronTemplate>? Squadrons { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoResumeWithdrawals { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NextFitDoctrineId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<FitDoctrine>? FitDoctrines { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RefitUndoEntry>? RefitUndo { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int, ShipId>? SectorFocusTargets { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TacticalPaused { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DirectionalScan { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CompanyGovernance? Governance { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ExplorationState? Exploration { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StrategicDiplomacyState? Strategic { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EndgameState? Endgame { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CampaignConfig? Config { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<TacticalBookmark>? Bookmarks { get; set; }
}

public sealed record FlagshipRecovery(long At, string LostShip, SectorId LostAt, SectorId Refuge, int CargoAboard, bool Acknowledged = false);

public sealed class Ledger
{
    public SectorMask SurveyMask { get; set; }
    public SectorMask VisitedMask { get; set; } = 1;
    public int Collected { get; set; }
    public int Surveyed { get; set; }
    public int DroneMined { get; set; }
    public int Condensed { get; set; }
    public int CoresSplit { get; set; }
    public int Residue { get; set; }
    public int HandMined { get; set; }
    public int Assayed { get; set; }
    public int Sold { get; set; }
    public int RelicsSold { get; set; }
    public int Smelted { get; set; }
    public int CrewHired { get; set; }
    public int HaulDeliveries { get; set; }
    public int TradeProfit { get; set; }
    public int Repairs { get; set; }
    public int Treaties { get; set; }
    public int RaidsWon { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool WatchPosted { get; set; }
    public int Captures { get; set; }
    public int FacilityMask { get; set; }
    public int FieldPorts { get; set; }
    public int PortUpgrades { get; set; }
    public int LargestHull { get; set; }
    public ulong Earned { get; set; }
    public ulong Settled { get; set; }
    public int Refit { get; set; }
    public int Commissioned { get; set; }
    public int Delivered { get; set; }
    public int Charters { get; set; }
    public int Defeated { get; set; }
    public int CampaignHolds { get; set; }
    public bool Won { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FlagshipRecovery? LastRecovery { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequiresCorridorProof { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public CorridorProof? CorridorProof { get; set; }
    public RatificationHistory Ratification { get; set; } = new();
}

public sealed class Faction
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FactionProfile? Profile { get; set; }
    public Banner Banner { get; set; }
    public int Credits { get; set; }
    public int Expansion { get; set; }
    public int Losses { get; set; }
    public int Shipped { get; set; }
    public long FleetSpend { get; set; }
    public int DockyardStarts { get; set; }
}

public sealed partial class Relations
{
    public Banner A { get; set; }
    public Banner B { get; set; }
    public Relation Status { get; set; }
    public long ChangedAt { get; set; }
    public long TradeVolume { get; set; }
}

public sealed partial class Sector
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DrillSurfaceMode { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DrillSurfaceStock { get; set; }

    private List<Rock> rocks = [];
    private List<Flotsam> flotsam = [];
    private Dictionary<Material, MarketPressure> tradePressure = [];

    public SectorId Id { get; set; }
    public Banner? Controller { get; set; }
    public Port? Port { get; set; }
    public List<Rock> Rocks { get => rocks; set => rocks = value ?? []; }
    public List<Flotsam> Flotsam { get => flotsam; set => flotsam = value ?? []; }
    public int ControlSeconds { get; set; }
    public int HostileSeconds { get; set; }
    public int CivilianSpend { get; set; }
    public long LastBattle { get; set; } = -10000;
    public Dictionary<Material, MarketPressure> TradePressure { get => tradePressure; set => tradePressure = value ?? []; }
    public MarketPressure LaborPressure { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Deposit? Deposit { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MoonLift? Lift { get; set; }
    public long DriftedTons { get; set; }
    public SectorJurisdiction Jurisdiction { get; set; } = new();
}

public sealed partial class Port
{
    // Levels; an arithmetic guard only, chosen so that Tier * 110 stays far inside int range.
    private const int MaximumTier = 1_000_000;

    public Banner Owner { get; set; }
    public Banner? FrameOrigin { get; set; }
    public YardProject? Build { get; set; }
    public ShipId? LastLaunchedHull { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public BatteryPolicy BatteryPolicy { get; set; }
    public Facilities Facilities { get; set; }
    public int Level { get; set; } = 1;
    public int Integrity { get; set; } = 220;
    public Load Stock { get; set; }
    public Load MarketStock { get; set; }
    public int Occupied => Stock.Total + MarketStock.Total;
    public int Funds { get; set; }
    public int SupplySeconds { get; set; }
    public int IndustrialCycles { get; set; }
    public int MaintenancePaid { get; set; }
    public int MarketVolume { get; set; }
    public int Hired { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int HubEvidence { get; set; }
    public PortProcessing Processing { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HubSpecialization Specialization { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsCoreDepot { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReinforcementArmed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ReinforcedSeconds { get; set; }
    public int Capacity => 365 + Tier * 110 + (Has(Facility.Depot) ? 400 : 0);
    public int MarketCapacity => 147 + Tier * 32 + (Has(Facility.Depot) ? 110 : 0);
    public int MarketQuota => 20 + Tier * 6 + (Has(Facility.Depot) ? 15 : 0);
    public int WarehouseCapacity => Capacity - MarketCapacity;
    public int MaximumIntegrity => 170 + Tier * 50 + (Has(Facility.Battery) ? 160 : 0);
    public bool Has(Facility facility) => (Facilities & Catalog.Flag(facility)) != 0;

    // Level as the size formulas read it: equal to Level across the whole playable range.
    private int Tier => Math.Clamp(Level, 0, MaximumTier);
}

public sealed class Rock
{
    private Vector2 position;
    private float fracture;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RockBody? Body { get; set; }
    public RockId Id { get; set; }
    public Vector2 Position { get => position; set => position = CampaignStateGuard.Finite(value, position); }
    public int Radius { get; set; }
    [JsonIgnore] public float Bounds => Body?.Extent ?? Radius;
    private RockBody? shell;
    private int shellRadius;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Vector2 VaporOffset { get; set; }
    [JsonIgnore] public RockBody Shape
    {
        get
        {
            if (Body != null) return Body;
            if (shell == null || shell.Source != Id.Value || shellRadius != Radius)
            {
                shell = RockBody.Whole(this);
                shellRadius = Radius;
            }
            return shell;
        }
    }
    public Material Material { get; set; }
    public int Grade { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CondenseTicks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NotchTicks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AnchorCell { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Priority { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Bored { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Lunar { get; set; }
    public int TraceRemaining { get; set; }
    public int Units { get; set; }
    public float Fracture { get => fracture; set => fracture = CampaignStateGuard.Finite(value, fracture); }
    public bool Scanned { get; set; }
    // Cells already bored out of the body but not yet released as a whole-ton chip.
    // The shape keeps those cells, in the body's material frame, so the chip can
    // carry the material actually lifted from the channel.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Spoil { get => spoil; set => spoil = CampaignStateGuard.Finite(value, spoil); }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint[]? SpoilShape { get; set; }
    private float spoil;
}

public sealed class Flotsam
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Towed { get; set; }

    private RockBody? body;
    private float hitRadius = 5f;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RockBody? Body { get => body; set { body = value; hitRadius = value?.Extent ?? 5f; } }
    [JsonIgnore]
    internal float HitRadius => hitRadius;

    private Vector2 position;
    private Vector2 velocity;

    public Vector2 Position { get => position; set => position = CampaignStateGuard.Finite(value, position); }
    public Vector2 Velocity { get => velocity; set => velocity = CampaignStateGuard.Finite(value, velocity); }
    internal ref Vector2 PositionRef => ref position;
    internal ref Vector2 VelocityRef => ref velocity;
    public Material Material { get; set; }
    public int Units { get; set; }
    public int TicksLeft { get; set; }
}

public sealed partial class Ship
{
    internal Ship? CachedTarget;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CachedTargetId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CachedFriendlyNearby { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CachedHostileNearby { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long CachedTargetTick { get; set; }
    private int addedCoolingStat;
    private int coreHeatStat;
    private float shieldRechargeScale;
    private bool hasAuxiliaryGun;
    private bool hasPointDefenceRig;
    private HeatGuard shedGuard;
    private HullLayout cachedLayout;
    private bool shapedLayout;
    private float layoutHalfBeam;
    private float layoutReach;

    public Ship() => CacheFitStats();

    private void CacheFitStats()
    {
        ref readonly var f = ref fit;
        addedCoolingStat = f.AddedCooling();
        coreHeatStat = Catalog.Part(f.Core).Heat;
        shieldRechargeScale = f.Tune.Recharge() * f.Rigs.Recharge();
        hasAuxiliaryGun = f.Frame.AuxiliaryGun.HasValue;
        hasPointDefenceRig = f.Rigs.Has(RigKit.PointDefence);
        shedGuard = f.Tune.Shed;
        cachedLayout = f.Frame.Layout;
        shapedLayout = cachedLayout.Custom && cachedLayout.Valid();
        layoutHalfBeam = shapedLayout ? HullFootprint.HalfBeam(cachedLayout) : 0f;
        layoutReach = shapedLayout ? HullFootprint.Reach(cachedLayout) : 0f;
    }

    internal HullLayout CachedLayout => cachedLayout;
    internal bool HasShapedLayout => shapedLayout;
    internal float LayoutHalfBeam => layoutHalfBeam;
    internal float LayoutReach => layoutReach;

    internal int AddedCoolingStat => addedCoolingStat;
    internal int CoreHeatStat => coreHeatStat;
    internal float ShieldRechargeScale => shieldRechargeScale;
    internal bool HasAuxiliaryGun => hasAuxiliaryGun;
    internal bool HasPointDefenceRig => hasPointDefenceRig;
    internal HeatGuard ShedGuard => shedGuard;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ToolsStowed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long ToolsChangeTick { get; set; }

    private string name = "";
    private Vector2 position;
    private Vector2 velocity;
    private float heading;
    private float headingSin;
    private float headingCos = 1f;
    private float turnSpeed;
    private float heat;
    private float hitPoints;
    private float shield;
    private string status = "Standing by";

    public ShipId Id { get; set; }
    public Banner Banner { get; set; }
    private Hull hull;
    private int dryMass = -1;
    private int maxHull = -1;
    private int maxShield = -1;
    private int capacity = -1;
    private int requiredCrew = -1;
    public Hull Hull { get => hull; set { hull = value; dryMass = maxHull = maxShield = capacity = requiredCrew = -1; } }
    public string Name { get => name; set => name = value ?? ""; }
    public SectorId Sector { get; set; }
    private Fitting fit;
    public Fitting Fit { get => fit; set { fit = value; dryMass = maxShield = capacity = -1; CacheFitStats(); } }
    internal ref readonly Fitting FitRef => ref fit;
    internal int DryMass
    {
        get
        {
            if (dryMass < 0) dryMass = Catalog.Mass(hull, fit);
            return dryMass;
        }
    }
    public Vector2 Position { get => position; set => position = CampaignStateGuard.Finite(value, position); }
    public Vector2 Velocity { get => velocity; set => velocity = CampaignStateGuard.Finite(value, velocity); }
    public float Heading
    {
        get => heading;
        set
        {
            var next = CampaignStateGuard.Finite(value, heading);
            if (next == heading) return;
            heading = next;
            var (sin, cos) = Campaign.FastSinCos(next);
            headingSin = sin;
            headingCos = cos;
        }
    }
    internal Vector2 Forward => new(headingCos, headingSin);
    internal ref Vector2 PositionRef => ref position;
    internal ref Vector2 VelocityRef => ref velocity;
    internal ref float HeatRef => ref heat;
    internal ref float ShieldRef => ref shield;
    [System.Text.Json.Serialization.JsonIgnore]
    public DriveSample DriveOutput { get; internal set; }
    public float TurnSpeed { get => turnSpeed; set => turnSpeed = CampaignStateGuard.Finite(value, turnSpeed); }
    public float Heat { get => heat; set => heat = CampaignStateGuard.Saturated(value, heat); }
    public float HitPoints { get => hitPoints; set => hitPoints = CampaignStateGuard.Saturated(value, hitPoints); }
    public float Shield { get => shield; set => shield = CampaignStateGuard.Saturated(value, shield); }
    public int Fuel { get; set; } = 23;
    public int Crew { get; set; }
    private Load cargo;
    private Load packed;
    private int payloadCache = -1;
    public Load Cargo { get => cargo; set { cargo = value; payloadCache = -1; } }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Load Packed { get => packed; set { packed = value; payloadCache = -1; } }
    public int Payload => payloadCache >= 0 ? payloadCache : payloadCache = cargo.Total + packed.Total;
    public bool Docked { get; set; }
    public int FireCooldown { get; set; }
    public int ScanCooldown { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int TravelTicks { get; set; }
    public int JumpCooldown { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DashCooldown { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int VentTicks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PointDefenceCooldown { get; set; }
    // Subsystem knocked out by a heavy hit: offline while FaultTicks runs, then degraded if FaultLasting.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Subsystem Fault { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FaultTicks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FaultLasting { get; set; }
    public int ShieldDelay { get; set; }
    public int ActiveTicks { get; set; }
    public Order Order { get; set; }
    // A standing order temporarily suspended by a one-off delivery or priority assignment.
    // It is restored automatically when the temporary order completes.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Order? SuspendedOrder { get; set; }
    public SectorId? ProspectingSector { get; set; }
    public Voyage Voyage { get; set; }
    public SectorId Next { get; set; }
    public int WatchSeconds { get; set; }
    public bool OutboundWatch { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public long WardReadyTick { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public AssaultCommitment? Assault { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public Withdrawal? Withdrawal { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public CrewPosting? Posting { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public PostingResult? LastPosting { get; set; }
    public int TransitSeconds { get; set; }
    public Shipment? Shipment { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public FreightContract? Freight { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public FreightReceipt? LastFreight { get; set; }
    public int Deliveries { get; set; }
    public int TonsDelivered { get; set; }
    public int LifetimeMargin { get; set; }
    public string Status { get => status; set => status = value ?? "Standing by"; }
    public int Capacity => capacity >= 0 ? capacity : capacity = SectionCapacity(Catalog.Ship(hull).Cargo + Catalog.Part(fit.Hold).Rating);
    public int MaximumHull => maxHull >= 0 ? maxHull : maxHull = Catalog.Ship(hull).HullPoints;
    public int MaximumShield => maxShield >= 0 ? maxShield : maxShield = Catalog.Part(fit.Shield).Rating;
    public int RequiredCrew => requiredCrew >= 0 ? requiredCrew : requiredCrew = Catalog.Ship(hull).Crew;
    public bool Alive => HitPoints > 0;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public byte OverheatMask { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float[]? ModuleWear { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RepairPaste { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public TargetingDoctrine Doctrine { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public FleetRole Role { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DroneMode Drones { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float EwarSlowRemaining { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float EwarJamRemaining { get; set; }
}

public sealed class Projectile
{
    public Module Emitter { get; set; } = Module.Coilgun;
    private Vector2 position;
    private Vector2 velocity;

    public ShipId Owner { get; set; }
    public Banner Banner { get; set; }
    public Vector2 Position { get => position; set => position = CampaignStateGuard.Finite(value, position); }
    public Vector2 Velocity { get => velocity; set => velocity = CampaignStateGuard.Finite(value, velocity); }
    internal ref Vector2 PositionRef => ref position;
    internal ref Vector2 VelocityRef => ref velocity;
    public int Damage { get; set; }
    public int TicksLeft { get; set; }
}

public sealed record Shipment(SectorId Origin, SectorId Destination, Banner Receiver, Material Material, int Units,
    int BuyCost, int Payout, long BookedAt, bool Sale = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RecordSoloRun { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FuelHops { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int WaitingSeconds { get; init; }
}

public readonly record struct MarketPressure(double Pressure, long Tick)
{
    public double Pressure { get; init; } = double.IsFinite(Pressure) ? Pressure : 0.0;
}

// Write filters shared by the model above; file-local so no other file can collide with or depend on them.
file static class CampaignStateGuard
{
    // Keeps the previous value when the new one is NaN or infinite.
    public static float Finite(float value, float previous) => float.IsFinite(value) ? value : previous;

    // Keeps the previous value when either component of the new one is NaN or infinite.
    public static Vector2 Finite(Vector2 value, Vector2 previous) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) ? value : previous;

    // Keeps the previous value on NaN; clamps infinities to the largest finite magnitude so their sign still acts.
    public static float Saturated(float value, float previous) =>
        float.IsNaN(value) ? previous : Math.Clamp(value, -float.MaxValue, float.MaxValue);
}

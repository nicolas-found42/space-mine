using System.Numerics;

namespace FarClaim.Core;

public sealed class CampaignState
{
    public int Seed { get; set; }
    public uint Random { get; set; }
    public long Tick { get; set; }
    public int NextShip { get; set; } = 1;
    public int NextRock { get; set; } = 1;
    public ShipId Flagship { get; set; }
    public List<Sector> Sectors { get; set; } = [];
    public List<Ship> Ships { get; set; } = [];
    public List<Relations> Diplomacy { get; set; } = [];
    public List<Faction> Factions { get; set; } = [];
    public List<Radio> Log { get; set; } = [];
    public List<Projectile> Shots { get; set; } = [];
    public Ledger Progress { get; set; } = new();
    public CampaignTelemetry Telemetry { get; set; } = new();
}

public sealed class Ledger
{
    public int SurveyMask { get; set; }
    public int VisitedMask { get; set; } = 1;
    public int Collected { get; set; }
    public int Surveyed { get; set; }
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
    public RatificationHistory Ratification { get; set; } = new();
}

public sealed class Faction
{
    public Banner Banner { get; set; }
    public int Credits { get; set; }
    public int Expansion { get; set; }
    public int Losses { get; set; }
    public int Shipped { get; set; }
    public long FleetSpend { get; set; }
    public int DockyardStarts { get; set; }
}

public sealed class Relations
{
    public Banner A { get; set; }
    public Banner B { get; set; }
    public Relation Status { get; set; }
    public long ChangedAt { get; set; }
    public long TradeVolume { get; set; }
}

public sealed class Sector
{
    public SectorId Id { get; set; }
    public Banner? Controller { get; set; }
    public Port? Port { get; set; }
    public List<Rock> Rocks { get; set; } = [];
    public List<Flotsam> Flotsam { get; set; } = [];
    public int ControlSeconds { get; set; }
    public int HostileSeconds { get; set; }
    public int CivilianSpend { get; set; }
    public long LastBattle { get; set; } = -10000;
    public Dictionary<Material, MarketPressure> TradePressure { get; set; } = [];
    public MarketPressure LaborPressure { get; set; }
    public long DriftedTons { get; set; }
    public SectorJurisdiction Jurisdiction { get; set; } = new();
}

public sealed class Port
{
    public Banner Owner { get; set; }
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
    public PortProcessing Processing { get; set; } = new();
    public int Capacity => 365 + Level * 110 + (Has(Facility.Depot) ? 400 : 0);
    public int MarketCapacity => 147 + Level * 32 + (Has(Facility.Depot) ? 110 : 0);
    public int MarketQuota => 20 + Level * 6 + (Has(Facility.Depot) ? 15 : 0);
    public int WarehouseCapacity => Capacity - MarketCapacity;
    public int MaximumIntegrity => 170 + Level * 50 + (Has(Facility.Battery) ? 160 : 0);
    public bool Has(Facility facility) => (Facilities & Catalog.Flag(facility)) != 0;
}

public sealed class Rock
{
    public RockId Id { get; set; }
    public Vector2 Position { get; set; }
    public int Radius { get; set; }
    public Material Material { get; set; }
    public int Grade { get; set; }
    public int TraceRemaining { get; set; }
    public int Units { get; set; }
    public float Fracture { get; set; }
    public bool Scanned { get; set; }
}

public sealed class Flotsam
{
    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int TicksLeft { get; set; }
}

public sealed class Ship
{
    public ShipId Id { get; set; }
    public Banner Banner { get; set; }
    public Hull Hull { get; set; }
    public string Name { get; set; } = "";
    public SectorId Sector { get; set; }
    public Fitting Fit { get; set; }
    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public float Heading { get; set; }
    public float TurnSpeed { get; set; }
    public float Heat { get; set; }
    public float HitPoints { get; set; }
    public float Shield { get; set; }
    public int Fuel { get; set; } = 23;
    public int Crew { get; set; }
    public Load Cargo { get; set; }
    public bool Docked { get; set; }
    public int FireCooldown { get; set; }
    public int ScanCooldown { get; set; }
    public int JumpCooldown { get; set; }
    public int ShieldDelay { get; set; }
    public int ActiveTicks { get; set; }
    public Order Order { get; set; }
    public SectorId? ProspectingSector { get; set; }
    public Voyage Voyage { get; set; }
    public SectorId Next { get; set; }
    public int WatchSeconds { get; set; }
    public bool OutboundWatch { get; set; }
    public int TransitSeconds { get; set; }
    public Shipment? Shipment { get; set; }
    public int Deliveries { get; set; }
    public int TonsDelivered { get; set; }
    public int LifetimeMargin { get; set; }
    public string Status { get; set; } = "Standing by";
    public int Capacity => Catalog.Ship(Hull).Cargo + Catalog.Part(Fit.Hold).Rating;
    public int MaximumHull => Catalog.Ship(Hull).HullPoints;
    public int MaximumShield => Catalog.Part(Fit.Shield).Rating;
    public int RequiredCrew => Catalog.Ship(Hull).Crew;
    public bool Alive => HitPoints > 0;
}

public sealed class Projectile
{
    public ShipId Owner { get; set; }
    public Banner Banner { get; set; }
    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public int Damage { get; set; }
    public int TicksLeft { get; set; }
}

public sealed record Shipment(SectorId Origin, SectorId Destination, Banner Receiver, Material Material, int Units,
    int BuyCost, int Payout, long BookedAt, bool Sale = false);

public readonly record struct MarketPressure(double Pressure, long Tick);

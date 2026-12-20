// Campaign.cs: campaign core (world seeding, belt generation, command dispatch, signals, log, alert telemetry).
// Shallow before: (1) belt depletion read a transient per-sector peak rock count, so one save gave different drift
//   rocks after a reload; (2) grade and ice odds were rolled for one orbit, then the rock was placed anywhere in its
//   band; (3) frontier richness used a fixed 5-hop scale and the primary-ore share stepped at 35% depletion; (4) hull
//   alerts were bare threshold crossings, lost for good if they landed inside the cooldown; (5) Between() scanned
//   the diplomacy list on every hostility test; (6) one repeated message could flush the 10-line log.
// Now: depletion d = 1 - clamp(sum(rock.Units) / 775 t, 0, 1) from saved rocks only; primary share = 57 + round(7d /
//   (d + 0.35)) %; frontier = hops / farthest hop count from home; a rock is placed within +/-90 units of the orbit
//   it was rolled for. Hull loss rate r is an exponentially weighted mean (3 s window; 5 s for remote ships sampled
//   at 1 Hz) and time to loss = hull / r. Alerts fire on the old thresholds or when time to loss <= 8 s (warning) or
//   3 s (critical); remote distress also fires at <= 15 s. Each alert states hull %, loss %/s and seconds left.
//   Between() remembers each banner pair's list slot and re-validates it on every read.
// Constants: CampaignCoreTuning, each with unit and assumption. RNG draw sites and their order are unchanged.
// Behaviour changes: rock positions (and, through placement retries, later draws) differ for a given seed; drift
//   rock grade and material odds follow belt tonnage instead of rock count; outer-sector grade lift rescales with
//   map depth; hull, distress and supply alerts carry numbers; trend alerts are new; a threshold alert blocked by
//   the cooldown fires once it clears; critical alerts no longer wait on the warning cooldown; an identical message
//   within 2 s folds into the newest log line as "(xN)".
using System.Numerics;
using System.Runtime.CompilerServices;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    public const int TicksPerSecond = 60;
    public const float StepTime = 1f / TicksPerSecond;
    public const int Radius = 2200;
    public const int BerthRadius = 146;
    public const int JumpRadius = 182;
    public const int MaximumShips = 320;
    private const int MaximumRocks = 38;
    private const int MaximumDebris = 190;

    private const int MaxSignals = 180;
    private const int InfoSignalQuota = 144;
    private const int MaxLogEntries = 10;
    private const float GateMargin = 135f;
    private const float MaxPlayableEnvelope = Radius * 1.5f;
    private const float GoldenAngle = 2.3999632f;

    // Hysteresis bands prevent warning oscillation under grazing fire or marginal port supply.
    private const double ShieldBreakArmThreshold = 0.15;
    private const double ShieldBreakTriggerThreshold = 0.01;
    private const double ShieldBreakRearmThreshold = 0.35;
    private const double HullWarnTriggerThreshold = 0.35;
    private const double HullWarnRearmThreshold = 0.55;
    private const double HullCriticalTriggerThreshold = 0.15;
    private const double HullCriticalRearmThreshold = 0.30;
    private const double PortSupplyCriticalSeconds = 4.0;


    private const long FlagshipAlertCooldownTicks = 3 * TicksPerSecond;
    private const long RemoteDistressCooldownTicks = 25 * TicksPerSecond;
    private const long PortSupplyCooldownTicks = 30 * TicksPerSecond;

    private readonly List<Signal> signals = new(96);
    private readonly List<Ship> active = new(96);
    private readonly SensorGrid grid = new();
    private readonly ShipGrid boltGrid = new();

    // O(1) self-healing ship index kept coherent with sibling partial mutations.
    private readonly Dictionary<ShipId, int> shipIndices = new(64);
    private int indexedShipCount = -1;
    private int indexedNextShip = -1;
    private ShipId indexedFirstShip;
    private ShipId indexedLastShip;
    private int flagshipIndex = -1;

    // Parallel signal metadata enables priority eviction without inspecting unseen Signal properties.
    private readonly byte[] signalPriority = new byte[MaxSignals];
    private readonly Vector2[] signalFrom = new Vector2[MaxSignals];
    private readonly Vector2[] signalTo = new Vector2[MaxSignals];
    private int trackedSignalCount;
    private int infoSignalCount;

    private CampaignTelemetry Telemetry => State.Telemetry;
    private static readonly Vector2 FlagshipSpawnPosition = new(45f, 172f);
    private readonly int[] campaignCoreRelationSlots = new int[Catalog.Banners.Length * Catalog.Banners.Length];

    private static class CampaignCoreTuning
    {
        // Rocks; the population seeded per sector at campaign start, taken as an unmined belt.
        public const int NominalBeltRocks = 31;

        // Tons; mean of the tonnage model in AddRock at median radius and grade.
        public const float NominalRockTons = 25f;

        // Tons; what an unmined belt holds. Depletion is the share of this that is missing.
        public const float NominalBeltTons = NominalBeltRocks * NominalRockTons;

        // Percentage points; asymptotic shift toward a sector's primary ore in a fully stripped belt.
        public const float PrimaryBiasMaxPercent = 7f;

        // Depletion fraction at which half the primary shift applies (the former step threshold).
        public const float PrimaryBiasHalfDepletion = 0.35f;

        // World units; about three rock radii. A rock sits this close to the orbit its grade and ice odds used.
        public const float OrbitAnnulusHalfWidth = 90f;

        // Seconds; averaging window for flagship hull loss, long enough to span several weapon cycles.
        public const double FlagshipLossWindowSeconds = 3.0;

        // Seconds; averaging window for remote ships, which are sampled once per second.
        public const double RemoteLossWindowSeconds = 5.0;

        // Per tick and per sweep blend factors derived from the windows above: 1 - exp(-dt / window).
        public static readonly double FlagshipLossBlend = 1.0 - Math.Exp(-StepTime / FlagshipLossWindowSeconds);
        public static readonly double RemoteLossBlend = 1.0 - Math.Exp(-1.0 / RemoteLossWindowSeconds);

        // Hull fraction per second; below this a ship is treated as no longer under fire.
        public const double QuietLossRate = 0.002;

        // Hull fraction per second; estimates below this are snapped to zero so the average cannot go denormal.
        public const double NegligibleLossRate = 0.00001;

        // Seconds of projected hull life at which the flagship warning and critical trend alerts fire.
        public const double HullWarnLeadSeconds = 8.0;
        public const double HullCriticalLeadSeconds = 3.0;

        // Seconds of projected hull life at which a remote ship calls distress; longer, since help must jump in.
        public const double RemoteDistressLeadSeconds = 15.0;

        // Hull fraction; a trend alert this close above a threshold also counts as that threshold's alert.
        // Must stay below both rearm gaps (0.15 critical, 0.20 warning) so a merged latch cannot rearm at once.
        public const double TrendMergeBand = 0.10;

        // Ticks; an identical message inside this window refreshes the newest log line instead of adding one.
        public const long DuplicateReportWindowTicks = 2 * TicksPerSecond;
    }

    public CampaignState State { get; }

    public Ship Flagship
    {
        get
        {
            var ships = State.Ships;
            var target = State.Flagship;
            var idx = flagshipIndex;
            if ((uint)idx < (uint)ships.Count && ships[idx].Id == target)
                return ships[idx];
            var found = Find(target) ?? throw new InvalidOperationException("Campaign has no flagship.");
            if (shipIndices.TryGetValue(target, out idx))
                flagshipIndex = idx;
            return found;
        }
    }

    public IReadOnlyList<Signal> Signals => signals;
    public Sector Local => At(Flagship.Sector);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Sector At(SectorId id) => State.Sectors[id.Value];

    public Ship? Find(ShipId id)
    {
        var ships = State.Ships;
        var count = ships.Count;
        if (count == 0) return null;

        if (shipIndices.TryGetValue(id, out var idx))
        {
            if ((uint)idx < (uint)count && ships[idx].Id == id)
                return ships[idx];
            // Entry existed but shifted or was removed; rebuild index once.
            RebuildShipIndex();
            return shipIndices.TryGetValue(id, out idx) && (uint)idx < (uint)count && ships[idx].Id == id
                ? ships[idx]
                : null;
        }

        if (indexedShipCount == count
            && indexedNextShip == State.NextShip
            && ships[0].Id == indexedFirstShip
            && ships[count - 1].Id == indexedLastShip)
            return null;

        RebuildShipIndex();
        return shipIndices.TryGetValue(id, out idx) && (uint)idx < (uint)count && ships[idx].Id == id
            ? ships[idx]
            : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Faction Of(Banner banner) => State.Factions[(int)banner];

    public int Credits => Of(Banner.Freehold).Credits;

    public static string MaterialName(Material material) => material switch
    {
        Material.Ore => "Ferric ore", Material.Silica => "Silica", Material.Ice => "Process ice",
        Material.Alloy => "Hull alloy", Material.Cells => "Flux cells", Material.Relics => "Relics",
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    private Campaign(CampaignState state) => State = state;

    public static Campaign New() => New(Random.Shared.Next());

    public static Campaign New(int seed) => NewConfigured(GenerateChart(seed, Catalog.SectorCount, 0));

    internal static Campaign Legacy(int seed = 41702)
    {
        var game = new Campaign(new()
        {
            Seed = seed,
            Random = MixSeed(seed)
        });
        game.Populate();
        return game;
    }

    // Seeds belts, ports and fleets. The lane network must already be set: rocks keep clear of its gates.
    private void Populate()
    {
        var game = this;
        game.State.DataPack = Catalog.ActivePack?.Fingerprint;
        game.State.Progress.RequiresCorridorProof = true;
        foreach (var banner in Catalog.Banners)
            game.State.Factions.Add(new() { Banner = banner, Credits = banner == Banner.Freehold ? 265 : 3500 });
        if (State.Config != null) FactionProfile.Deal(State.Factions, State.Seed);
        for (var a = 0; a < Catalog.Banners.Length; a++)
        for (var b = a + 1; b < Catalog.Banners.Length; b++)
        {
            var status = (a, b) switch { (0, 1) or (1, 3) => Relation.Trade, (1, 2) or (2, 3) => Relation.War, _ => Relation.Neutral };
            game.State.Diplomacy.Add(new() { A = (Banner)a, B = (Banner)b, Status = status });
        }

        for (var i = 0; i < Catalog.SectorCount; i++)
        {
            var sector = new Sector { Id = new(i), CivilianSpend = i == 0 ? 76000 : 30000 };
            game.State.Sectors.Add(sector);
            for (var n = 0; n < CampaignCoreTuning.NominalBeltRocks; n++)
                game.AddRock(sector, generated: false);
        }

        game.Establish(new(0), Banner.Freehold, Facilities.Exchange | Facilities.Shipyard | Facilities.Relay,
            new(Ore: 20, Silica: 24, Ice: 16, Alloy: 26, Cells: 30), 10000);
        game.Establish(new(8), Banner.Meridian, Facilities.Exchange | Facilities.Shipyard | Facilities.Refinery | Facilities.Relay,
            new(Ore: 52, Silica: 45, Ice: 51, Alloy: 68, Cells: 49, Relics: 6), 5000);
        game.Establish(new(5), Banner.Cinder, Facilities.Exchange | Facilities.Shipyard | Facilities.Refinery | Facilities.Relay,
            new(Ore: 50, Silica: 16, Ice: 35, Alloy: 64, Cells: 50, Relics: 3), 5000);
        game.Establish(new(9), Banner.Vesper, Facilities.Exchange | Facilities.Shipyard | Facilities.Refinery | Facilities.Relay,
            new(Ore: 27, Silica: 30, Ice: 55, Alloy: 59, Cells: 55, Relics: 25), 5000);
        game.Establish(new(4), Banner.Meridian, Facilities.Exchange | Facilities.Depot | Facilities.Relay,
            new(Ore: 18, Silica: 52, Ice: 20, Alloy: 17, Cells: 26, Relics: 11), 4700);
        game.EstablishFrontierPorts();
        var flagship = game.NewShip(Banner.Freehold, Hull.Rig, Catalog.Home, "Tin Finch");
        game.State.Flagship = flagship.Id;
        flagship.Position = FlagshipSpawnPosition;
        flagship.Status = "Flagship";
        var starter = game.At(Catalog.Home);
        for (var i = 0; i < 3; i++)
        {
            var rock = starter.Rocks[i];
            rock.Material = i == 2 ? Material.Ice : Material.Ore;
            rock.Units = 20;
            rock.Radius = StarterRadius(i);
            rock.Grade = i == 2 ? 3 : 2;
            rock.TraceRemaining = i == 2 ? 3 : 0;
            rock.Position = game.StarterBeltPlacement(starter, i, rock.Radius);
        }
        var traced = starter.Rocks[2];
        var fractured = RockBody.Whole(traced);
        // Gentle outward drift keeps the demo boulder clear of its two neighbours.
        fractured.Velocity = Unit(-32f * (MathF.Tau / 360f)) * 0.8f;
        var hardness = Hardness(traced);
        var cells = RockBody.Cells(fractured.Rows).ToArray();
        var axis = new Vector2(0.94f, -0.34f);
        var chosenScars = new HashSet<int>();
        for (var step = 0; step < 5; step++)
        {
            var target = fractured.Center + axis * ((step - 2) * 2.6f);
            var cell = cells.MinBy(id => Vector2.DistanceSquared(RockBody.Cell(id), target));
            if (!chosenScars.Add(cell)) continue;
            fractured.Scars.Add(new RockBody.Scar(cell, hardness * (0.28f + step * 0.145f)));
        }
        traced.Body = fractured;
        traced.Fracture = fractured.Scars.Count == 0 ? 0f : fractured.Scars.Max(scar => scar.Work);
        foreach (var sector in game.State.Sectors) game.GrowOutcrop(sector);
        game.SeedFleet(Banner.Meridian, new(8), new(4), new(6));
        game.SeedFleet(Banner.Cinder, new(5), new(7), new(3));
        game.SeedFleet(Banner.Vesper, new(9), new(11), new(7));
        game.InitializeTelemetry();
        game.State.EconomyOriginCredits = game.WorldCredits();
        game.Report("Wake Check-Out: survey the three starter rocks (Q), then cut, tractor and berth at the Exchange.", NoticeKind.Info);
    }

    private static readonly Vector2 StarterBeltDrift = new(-4f, 3f);
    private static readonly Vector2 StarterDriftVelocity = new(-3.2f, 2.4f);

    private static Vector2 StarterBeltPosition(int index)
    {
        var (degrees, range) = index switch
        {
            0 => (-58f, 665f),
            1 => (-45f, 745f),
            _ => (-32f, 815f)
        };
        return Unit(degrees * (MathF.Tau / 360f)) * range;
    }

    private static int StarterRadius(int index) => 30 + index * 3;

    // Choose a clear berth on the 650-900 u introductory arc without disturbing the seeded belt.
    private Vector2 StarterBeltPlacement(Sector sector, int index, int radius)
    {
        var preferredAngle = index switch { 0 => -58f, 1 => -45f, _ => -32f };
        var preferredRange = index switch { 0 => 665f, 1 => 745f, _ => 815f };
        var gates = Network.GatesOf(sector.Id);
        for (var step = 0; step < 36; step++)
        {
            var offset = ((step & 1) == 0 ? 1 : -1) * ((step + 1) / 2) * 3f;
            var range = preferredRange + ((step / 6) % 3 - 1) * 24f;
            var angle = (preferredAngle + offset) * (MathF.Tau / 360f);
            var candidate = Unit(angle) * range;
            var clear = Vector2.Distance(candidate, FlagshipSpawnPosition) > radius + 110f &&
                Vector2.Distance(candidate, Vector2.Zero) > BerthRadius + radius + 190f;
            for (var g = 0; g < gates.Length && clear; g++)
                if (Vector2.Distance(candidate, gates[g]) < JumpRadius + radius + 60f) clear = false;
            for (var i = 0; i < 3 && clear; i++)
            {
                if (i == index) continue;
                if (i < index) clear = Vector2.Distance(candidate, sector.Rocks[i].Position) > radius + sector.Rocks[i].Radius + 150f;
            }
            for (var i = 3; i < sector.Rocks.Count && clear; i++)
                if (Vector2.Distance(candidate, sector.Rocks[i].Position) < radius + sector.Rocks[i].Bounds + 70f) clear = false;
            if (clear) return candidate;
        }
        return StarterBeltPosition(index) + StarterBeltDrift * ((index - 1) * 3.5f);
    }

    private void SeedFleet(Banner banner, SectorId home, SectorId mine, SectorId patrol)
    {
        if (!Valid(home)) return;
        var mineTarget = Valid(mine) ? mine : home;
        var patrolTarget = Valid(patrol) ? patrol : home;

        var miner = NewShip(banner, Hull.Miner, home);
        miner.Order = new(Duty.Mine, mineTarget, home);
        var hauler = NewShip(banner, Hull.Hauler, home);
        hauler.Order = new(Duty.Haul, home, home, Material.Cells);
        var escort = NewShip(banner, Hull.Escort, home);
        escort.Order = new(Duty.Patrol, patrolTarget, home);
        // Assign the fourth crew to its outer port without increasing the starting fleet.
        var outpost = State.Sectors.Skip(12).FirstOrDefault(s => s.Port?.Owner == banner);
        var station = outpost?.Id ?? home;
        var utility = Of(banner).Profile?.Tender ?? Hull.Rig;
        var spare = NewShip(banner, utility, station);
        spare.Order = utility switch
        {
            Hull.Escort => new(Duty.Patrol, station, station),
            Hull.Lighter => new(Duty.Haul, home, station, Material.Cells),
            Hull.Surveyor => new(Duty.Patrol, station, station),
            _ => new(Duty.Mine, station, station)
        };
    }

    private void EstablishFrontierPorts()
    {
        if (State.Config is not { } chart ||
            Catalog.SectorCount - chart.Uncharted.Count - chart.DeadspaceSectors.Count < 24) return;

        // Leave the scripted sectors and the first two jumps clear. Recompute spacing
        // after each port so even irregular charts get separate commercial districts.
        var sites = State.Sectors.Skip(12).Where(s => Charted(s.Id) &&
            !chart.DeadspaceSectors.Contains(s.Id.Value) && Network.HopDistance(Catalog.Home, s.Id) > 2).ToList();
        Place(Banner.Meridian);
        Place(Banner.Cinder);
        Place(Banner.Vesper);

        void Place(Banner owner)
        {
            var ports = State.Sectors.Where(s => s.Port != null).ToArray();
            var site = sites.MaxBy(s => ports.Min(p => Network.HopDistance(p.Id, s.Id)));
            if (site == null) return;
            sites.Remove(site);
            Establish(site.Id, owner, Facilities.Exchange | Facilities.Relay | Of(owner).Profile!.Outpost,
                new(Ore: 24, Silica: 12, Ice: 18, Alloy: 12, Cells: 32), 3200);
        }
    }

    private void Establish(SectorId id, Banner banner, Facilities facilities, Load stock, int funds)
    {
        var sector = At(id);
        sector.Controller = banner;
        sector.Port = new()
        {
            Owner = banner,
            Facilities = facilities,
            SupplySeconds = 16,
            Stock = stock.Add(Material.Cells, -1),
            MarketStock = new(Ore: 8, Silica: 8, Ice: 8, Alloy: 8, Cells: 8, Relics: 4),
            Funds = Math.Max(0, funds)
        };
        sector.ControlSeconds = 18;
    }

    private Ship NewShip(Banner banner, Hull hull, SectorId id, string? name = null)
    {
        var fit = Catalog.DefaultFit(hull);
        var serial = State.NextShip++;
        var spec = Catalog.Ship(hull);
        var position = FindStagingPosition(id, hull, serial);
        var ship = new Ship
        {
            Id = new(serial), Banner = banner, Hull = hull, Sector = id, Next = id, Fit = fit,
            Name = name ?? $"{spec.Name.Split(' ')[0]} {serial:00}",
            Crew = banner == Banner.Freehold && serial != 1 ? 0 : spec.Crew,
            HitPoints = spec.HullPoints, Shield = Catalog.Part(fit.Shield).Rating,
            Position = position,
            Order = new(Duty.Standby, id, id)
        };
        var ships = State.Ships;
        var wasSynced = indexedShipCount == ships.Count && indexedNextShip == serial;
        ships.Add(ship);
        var newIndex = ships.Count - 1;
        shipIndices[ship.Id] = newIndex;
        if (wasSynced)
        {
            indexedShipCount = ships.Count;
            indexedNextShip = State.NextShip;
            if (newIndex == 0) indexedFirstShip = ship.Id;
            indexedLastShip = ship.Id;
        }
        return ship;
    }

    // Select an existing vein with room on all sides, after placing the
    // introductory seams. This leaves the map's random stream unchanged.
    private void GrowOutcrop(Sector sector)
    {
        const int radius = 92;
        foreach (var candidate in sector.Rocks.AsEnumerable().Reverse())
        {
            if (candidate.Units < 30 || candidate.Position.Length() < 850 ||
                candidate.Position.Length() > Radius - radius - 90) continue;
            if (Network.GatesOf(sector.Id).Any(g =>
                Vector2.Distance(g, candidate.Position) < JumpRadius + radius + 90)) continue;
            if (sector.Rocks.Any(other => other != candidate &&
                Vector2.Distance(other.Position, candidate.Position) < radius + other.Radius + 95)) continue;
            candidate.Radius = radius;
            candidate.Units = (int)MathF.Round(candidate.Units * 1.5f);
            return;
        }
    }

    private void AddRock(Sector sector, bool generated)
    {
        rockGridDirty = true;
        if (generated && sector.Rocks.Count >= MaximumRocks)
            return;

        var spec = Spec(sector.Id);
        var id = State.NextRock++;

        // Frontier depth enriches outer-sector veins; it is the share of the farthest lane distance from home.
        var hops = Network.HopDistance(Catalog.Home, sector.Id);
        var frontier = hops > 0 ? Math.Clamp(hops / (float)Network.HomeEccentricity, 0f, 1f) : 0f;

        // Depletion is the missing share of an unmined belt's tonnage, read from saved rocks so a reload cannot alter it.
        var sectorIdx = sector.Id.Value;
        var depletion = generated ? CampaignCoreBeltDepletion(sector) : 0f;

        // Select orbital band: drifted bodies arrive along the outer rim; initial belts stratify into 3 rings.
        float minBandRadius;
        float maxBandRadius;
        if (generated)
        {
            minBandRadius = Radius * 0.65f;
            maxBandRadius = Radius - 145f;
        }
        else
        {
            var bandRoll = Range(100);
            if (bandRoll < 28)
            {
                minBandRadius = 415f;
                maxBandRadius = 920f;
            }
            else if (bandRoll < 72)
            {
                minBandRadius = 920f;
                maxBandRadius = 1580f;
            }
            else
            {
                minBandRadius = 1580f;
                maxBandRadius = Radius - 135f;
            }
        }

        // Sample candidate orbital radius with area-weighted density (r = sqrt(lerp(rMin^2, rMax^2, u))).
        var rMinSq = minBandRadius * minBandRadius;
        var rMaxSq = maxBandRadius * maxBandRadius;
        var radialSample = MathF.Sqrt(rMinSq + NextUnitFloat() * (rMaxSq - rMinSq));
        var altitude = Math.Clamp((radialSample - 415f) / (Radius - 550f), 0f, 1f);

        // Skewed geological grade curve lifted by orbital altitude and frontier depth (risk/reward gradient).
        var gradeLift = (int)(altitude * 10f + frontier * 8f - (generated ? depletion * 6f : 0f));
        var gradeRoll = Math.Clamp(Range(100) + gradeLift, 0, 99);
        var grade = gradeRoll switch
        {
            < 33 => 1,
            < 68 => 2,
            < 90 => 3,
            _ => 4
        };

        // Frost-line material gradient: ice prevalence rises smoothly toward the cold outer rim.
        var iceChance = (int)(4f + altitude * 14f);
        // Stripped belts drift toward the sector's primary ore along a saturating curve instead of a step.
        var primaryBias = CampaignCoreTuning.PrimaryBiasMaxPercent * depletion
            / (depletion + CampaignCoreTuning.PrimaryBiasHalfDepletion);
        var primaryChance = 57 + (int)MathF.Round(primaryBias);
        var traceChance = 28;
        var matRoll = Range(100);
        Material kind;
        if (matRoll < primaryChance)
            kind = spec.Ore;
        else if (matRoll < primaryChance + traceChance)
            kind = spec.Trace;
        else if (matRoll < 100 - iceChance)
            kind = Material.Ore;
        else
            kind = Material.Ice;

        // Couple visual radius and mineral tonnage physically via cross-section, density, and grade.
        var baseRadius = 14 + Range(22) + (grade - 1) * 2 + (kind == Material.Ice ? 2 : 0);
        var radius = Math.Clamp(baseRadius, 14, 43);

        var sizeNorm = Math.Clamp((radius - 12f) / 31f, 0.05f, 1f);
        var densityFactor = kind switch
        {
            Material.Ice => 0.88f,
            Material.Silica => 0.96f,
            Material.Relics => 1.12f,
            _ => 1.04f
        };
        var volumeFactor = MathF.Pow(sizeNorm, 1.32f);
        var gradeMultiplier = 1f + 0.24f * (grade - 1);
        var jitter = 0.88f + NextUnitFloat() * 0.24f;
        var rawUnits = (11f + 22f * volumeFactor) * densityFactor * gradeMultiplier * jitter;
        var units = Math.Clamp((int)MathF.Round(rawUnits), 12, 48);
        if (generated && State.Config is { } config)
            units = Math.Max(1, (int)MathF.Round(units * config.AsteroidRichness));

        var traceRemaining = 0;
        if (kind != spec.Trace)
        {
            if (grade >= 3)
                traceRemaining = Math.Clamp((grade - 1) + (radius >= 34 ? 1 : 0), 1, 4);
            else if (grade == 2 && radius >= 35 && Range(100) < 35)
                traceRemaining = 1;
        }

        // Place the rock on the orbit it was rolled for, so its altitude visibly predicts grade and ice odds.
        var orbitMin = Math.Max(minBandRadius, radialSample - CampaignCoreTuning.OrbitAnnulusHalfWidth);
        var orbitMax = Math.Min(maxBandRadius, radialSample + CampaignCoreTuning.OrbitAnnulusHalfWidth);
        var position = FindRockPosition(sector, radius, orbitMin, orbitMax, generated);
        var rock = new Rock
        {
            Id = new(id),
            Position = position,
            Radius = radius,
            Grade = grade,
            TraceRemaining = traceRemaining,
            Material = kind,
            Units = units
        };

        if (generated)
            sector.DriftedTons += rock.Units;
        sector.Rocks.Add(rock);

        if ((uint)sectorIdx < (uint)Telemetry.Sectors.Length && sector.Rocks.Count > Telemetry.Sectors[sectorIdx].PeakRocks)
            Telemetry.Sectors[sectorIdx].PeakRocks = sector.Rocks.Count;

        // Emit a subtle rim-ward sensor cue when a rich rogue asteroid drifts into the player's current sector.
        if (generated && State.Tick > 0 && grade >= 3 && Find(State.Flagship) is { } flagship && flagship.Sector == sector.Id)
        {
            var dir = SafeNormalize(position);
            Emit(NoticeKind.Info, dir * (Radius - 40f), position, Banner.Freehold, kind);
        }
    }

    private int Range(int exclusiveMaximum)
    {
        if (exclusiveMaximum <= 1) return 0;
        var x = NextRandomUInt();
        // Division-free unbiased range mapping (Lemire's fast reduction).
        return (int)(((ulong)x * (ulong)(uint)exclusiveMaximum) >> 32);
    }

    public static Vector2 Gate(SectorId from, SectorId to) => Gate(from, to, null);

    internal static Vector2 Gate(SectorId from, SectorId to, SectorSpec[]? specs)
    {
        if ((uint)from.Value >= Catalog.SectorCount || (uint)to.Value >= Catalog.SectorCount)
            return new(Radius - GateMargin, 0f);
        var delta = specs is null ? Catalog.Sector(to).Map - Catalog.Sector(from).Map
            : specs[to.Value].Map - specs[from.Value].Map;
        var lenSq = delta.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq <= 1e-8f)
            return new(Radius - GateMargin, 0f);
        return delta * ((Radius - GateMargin) / MathF.Sqrt(lenSq));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static (float Sin, float Cos) FastSinCos(float angle)
    {
        if (!float.IsFinite(angle)) return (0f, 1f);
        var quadrant = (int)MathF.Round(angle * 0.6366197723675814f);
        var r = angle - quadrant * 1.5707963267948966f;
        var r2 = r * r;
        var sine = r * (1f + r2 * (-0.16666667f + r2 * (0.008333334f + r2 * (-0.0001984127f + r2 * 2.7557319e-6f))));
        var cosine = 1f + r2 * (-0.5f + r2 * (0.041666668f + r2 * (-0.0013888889f + r2 * 2.4801587e-5f)));
        return (quadrant & 3) switch
        {
            0 => (sine, cosine),
            1 => (cosine, -sine),
            2 => (-sine, -cosine),
            _ => (-cosine, sine)
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector2 Unit(float angle)
    {
        if (!float.IsFinite(angle)) return Vector2.UnitX;
        var (sin, cos) = FastSinCos(angle);
        return new(cos, sin);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Angle(Vector2 direction)
    {
        var x = direction.X;
        var y = direction.Y;
        if (!float.IsFinite(x) || !float.IsFinite(y)) return 0f;
        var ax = MathF.Abs(x);
        var ay = MathF.Abs(y);
        if (ax * ax + ay * ay <= 1e-12f) return 0f;
        var swapped = ay > ax;
        if (swapped) (ax, ay) = (ay, ax);
        var z = ay / ax;
        var s = z * z;
        var r = z * (0.9999771f + s * (-0.3326214f + s * (0.1935344f +
            s * (-0.1164160f + s * (0.05263916f - s * 0.01171684f)))));
        if (swapped) r = 1.5707963267948966f - r;
        if (x < 0f) r = 3.1415926535897932f - r;
        return y < 0f ? -r : r;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Wrap(float angle)
    {
        if (!float.IsFinite(angle)) return 0f;
        if (angle >= -MathF.PI && angle <= MathF.PI) return angle;
        if (angle > MathF.PI && angle < 3f * MathF.PI) return angle - MathF.Tau;
        if (angle < -MathF.PI && angle > -3f * MathF.PI) return angle + MathF.Tau;
        return MathF.IEEERemainder(angle, MathF.Tau);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Valid(SectorId id) => id.Value is >= 0 and < Catalog.SectorCount;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    // The classic chart's lanes; campaign code asks Linked, which follows a generated chart too.
    public static bool Connected(SectorId a, SectorId b) => LaneNetwork.Classic.Connected(a, b);

    public Relation Between(Banner a, Banner b)
    {
        if (a == b) return Relation.Trade;
        var diplomacy = State.Diplomacy;

        // Fast path: the remembered list slot for this pair, trusted only if it still holds this pair.
        var bannerCount = Catalog.Banners.Length;
        var ia = (int)a;
        var ib = (int)b;
        var slotKnown = (uint)ia < (uint)bannerCount && (uint)ib < (uint)bannerCount;
        if (slotKnown)
        {
            var slot = campaignCoreRelationSlots[ia * bannerCount + ib];
            if ((uint)slot < (uint)diplomacy.Count)
            {
                var remembered = diplomacy[slot];
                if ((remembered.A == a && remembered.B == b) || (remembered.A == b && remembered.B == a))
                    return remembered.Status;
            }
        }

        for (var i = 0; i < diplomacy.Count; i++)
        {
            var relation = diplomacy[i];
            if ((relation.A == a && relation.B == b) || (relation.A == b && relation.B == a))
            {
                if (slotKnown)
                {
                    campaignCoreRelationSlots[ia * bannerCount + ib] = i;
                    campaignCoreRelationSlots[ib * bannerCount + ia] = i;
                }
                return relation.Status;
            }
        }
        return Relation.Neutral;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Hostile(Banner a, Banner b) => Between(a, b) == Relation.War;

    public bool Accessible(Banner banner, SectorId id) =>
        Valid(id) && id.Value < State.Sectors.Count && At(id).Port is { } port && !Hostile(banner, port.Owner);

    private void Report(string text, NoticeKind kind = NoticeKind.Info)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var log = State.Log;
        var tick = State.Tick;

        // An immediate repeat refreshes the newest line with a count, so one spammed message cannot flush the log.
        var age = tick - Telemetry.LastReportTick;
        if (log.Count > 0
            && Telemetry.LastReportText is { } lastText
            && kind == Telemetry.LastReportKind
            && age >= 0 && age <= CampaignCoreTuning.DuplicateReportWindowTicks
            && string.Equals(lastText, text, StringComparison.Ordinal)
            && EqualityComparer<Radio>.Default.Equals(log[0], Telemetry.LastReportEntry))
        {
            var repeats = Telemetry.LastReportRepeats < int.MaxValue ? Telemetry.LastReportRepeats + 1 : int.MaxValue;
            Radio folded = new($"{text} (x{repeats})", kind, tick);
            log[0] = folded;
            Telemetry.LastReportEntry = folded;
            Telemetry.LastReportRepeats = repeats;
            Telemetry.LastReportTick = tick;
            return;
        }

        Radio entry = new(text, kind, tick);
        log.Insert(0, entry);
        while (log.Count > MaxLogEntries)
            log.RemoveAt(log.Count - 1);
        Telemetry.LastReportText = text;
        Telemetry.LastReportKind = kind;
        Telemetry.LastReportTick = tick;
        Telemetry.LastReportRepeats = 1;
        Telemetry.LastReportEntry = entry;
    }

    private void Emit(NoticeKind kind, Vector2 from, Vector2 to, Banner banner, Material material = Material.Ore,
        ShipId? source = null, ImpactOutcome impact = ImpactOutcome.None, ShipId? subject = null, Module? emitter = null,
        float? scanHeading = null, BeamOutcome beam = BeamOutcome.OpenRay, BeamLane lane = BeamLane.Center, bool auxiliary = false, byte sections = 0)
    {
        if (!CampaignCoreIsFinite(from) || !CampaignCoreIsFinite(to)) return;

        var count = signals.Count;
        if (count == 0)
        {
            trackedSignalCount = 0;
            infoSignalCount = 0;
        }

        var isAlert = kind == NoticeKind.Alert || kind == NoticeKind.Hit &&
            subject == Flagship.Id && impact is ImpactOutcome.ShieldBreak or ImpactOutcome.Hull;
        var synced = trackedSignalCount == count;

        // Under heavy traffic, coalesce near-identical signals to preserve visual clarity and headroom.
        if (source is null && subject is null && synced && count >= 112)
        {
            var priorityTag = isAlert ? (byte)1 : (byte)0;
            var checkStart = Math.Max(0, count - 24);
            for (var i = count - 1; i >= checkStart; i--)
            {
                if (signalPriority[i] == priorityTag
                    && Vector2.DistanceSquared(signalFrom[i], from) <= 64f
                    && Vector2.DistanceSquared(signalTo[i], to) <= 64f)
                    return;
            }
        }
        if (count < MaxSignals && !isAlert && count >= InfoSignalQuota) return;

        var signal = new Signal(kind, from, to, banner, material)
        {
            Source = source, Subject = subject, Impact = impact, Emitter = emitter, ScanHeading = scanHeading,
            Beam = beam, Lane = lane, Auxiliary = auxiliary, Sections = sections
        };
        if (count < MaxSignals)
        {
            // Reserve top slots for critical Alerts so routine traffic cannot drown out hazards.
            signals.Add(signal);
            if (synced)
            {
                signalPriority[count] = isAlert ? (byte)1 : (byte)0;
                signalFrom[count] = from;
                signalTo[count] = to;
                trackedSignalCount = count + 1;
                if (!isAlert) infoSignalCount++;
            }
            return;
        }

        // Buffer full: allow critical Alerts to evict the oldest routine Info signal in-place.
        if (isAlert && synced && infoSignalCount > 0)
        {
            for (var i = 0; i < MaxSignals; i++)
            {
                if (signalPriority[i] != 0) continue;
                signals[i] = signal;
                signalPriority[i] = 1;
                signalFrom[i] = from;
                signalTo[i] = to;
                infoSignalCount--;
                return;
            }
        }
    }

    public void Step(FlightInput input = default)
    {
        EnsureTelemetryInitialized();
        ObserveStepStart();
        if (State.TacticalPaused) return;
        State.Tick++;
        var ship = Flagship;
        SanitizeShipPosition(ship);
        if (MoveRocks(At(ship.Sector))) rockGridDirty = true;
        Fly(ship, input);
        StepShipOverheat(ship, StepTime);
        StepPower(ship, StepTime);
        SanitizeShipPosition(ship);

        var sector = At(ship.Sector);
        StepBoarding();
        UpdateTactical(sector, ship);
        UpdateDebris(sector, ship);
        StepTender();
        SanitizeActiveSectorPositions(sector);
        UpdateFlagshipTelemetry(ship, sector);

        if (State.Tick % TicksPerSecond == 0)
        {
            StepExtensions();
            UpdateEconomy();
            AdvanceCharters();
            UpdateMacroTelemetry();
        }
        TrimEconomyLedger();
    }

    public void ClearSignals()
    {
        signals.Clear();
        trackedSignalCount = 0;
        infoSignalCount = 0;
    }

    public ActionResult Execute(Command command)
    {
        EnsureTelemetryInitialized();
        if (ValidateCommand(command) is { } rejection)
        {
            Report(rejection.Message, command is Dock or Jump ? NoticeKind.Info : NoticeKind.Alert);
            return rejection;
        }

        var prevFlagship = State.Flagship;
        var prevRelation = command is SetRelation policyCheck ? Between(Banner.Freehold, policyCheck.Banner) : Relation.Neutral;
        var beforeCredits = Credits;

        var result = command switch
        {
            Dock => ToggleDock(),
            Jump jump => TryJump(jump.Destination, jump.Departure),
            FormWing form => SetWing(form),
            Exchange trade => ManualTrade(trade.Material, trade.Amount),
            Store store => Transfer(store.Material, store.Amount),
            TradeHold => SellCargo(),
            ClaimContract claim => claim.Choice == CharterRewardKind.Cash ? SettleCharter() : SettleEarliestCharterGrant(claim.Choice),
            FileRatification => SettleCharter(finalOnly: true),
            FileCharter filing => SettleWakeAward(filing),
            Equip equip => FitModule(equip.Ship, equip.Module),
            Commission commission => QueueYardHull(Banner.Freehold, commission.Hull, commission.At),
            QueueHull build => QueueYardHull(Banner.Freehold, build.Hull, build.At),
            CancelHull cancel => CancelYardHull(Banner.Freehold, cancel.At, cancel.Project),
            Assign assign => OrderShip(assign.Ship, assign.Order, assign.Temporary),
            Recruit recruit => Hire(recruit.Ship, recruit.Count),
            Construct construct => BuildPlayer(construct.At, construct.Facility),
            Upgrade upgrade => UpgradePort(upgrade.At),
            SwitchFlagship change => ChangeFlagship(change.Ship),
            Repair repair => RepairShip(repair),
            SetRelation policy => ChangeRelation(policy),
            SetBatteryPolicy battery => PrepareBattery(battery.At, battery.Policy),
            SignFreight freight => SignFreightContract(Banner.Freehold, freight.Ship, freight.Terms),
            LoadFreight load => TransferFreight(Flagship, load.Id, delivering: false),
            DeliverFreight delivery => TransferFreight(Flagship, delivery.Id, delivering: true),
            CancelFreight release => CancelFreightContract(release.Ship, release.Id),
            PledgeCorridor pledge => SelectCorridorProof(pledge),
            Withdraw withdraw => BeginWithdrawal(Banner.Freehold, withdraw.Ship, withdraw.Yard),
            ResumeDuty resume => ResumeWithdrawal(resume.Ship, resume.StandBy),
            TakePosting service => StartRegionalPosting(service.Ship, service.Offer),
            EndPosting end => FinishPosting(end.Ship),
            ServicePlant recipe => RunPlant(recipe.Material),
            DeliverFuel supply => SupplyCrewShip(supply.Ship),
            AcknowledgeRecovery recovery => CompleteRecovery(recovery.At),
            _ => ExecuteExtension(command)
        };

        Report(result.Message, result.Ok || command is Dock or Jump ? NoticeKind.Info : NoticeKind.Alert);
        ObserveCommand(command.GetType().Name, result.Message, $"credits={beforeCredits}",
            $"credits={Credits};ok={result.Ok};tick={State.Tick}");
        if (result.Ok)
        {
            HandleCommandSideEffects(command, prevFlagship, prevRelation);
            AdvanceCharters();
        }
        TrimEconomyLedger();
        return result;
    }

    private ActionResult? ValidateCommand(Command? command)
    {
        if (command is null)
            return ActionResult.Reject("Unknown instruction.");

        switch (command)
        {
            case Assign order when !Charted(order.Order.Source) || !Charted(order.Order.Destination):
                return ActionResult.Reject("Standing orders require charted sectors.");
            case Jump jump when !Charted(jump.Destination) || jump.Destination.Value >= State.Sectors.Count:
                return ActionResult.Reject("Uncharted destination sector.");
            case Exchange trade when !Enum.IsDefined(trade.Material):
                return ActionResult.Reject("Unknown trade material.");
            case Exchange trade when trade.Amount == int.MinValue:
                return ActionResult.Reject("Trade quantity out of bounds.");
            case Store store when !Enum.IsDefined(store.Material):
                return ActionResult.Reject("Unknown cargo material.");
            case Store store when store.Amount == int.MinValue:
                return ActionResult.Reject("Transfer quantity out of bounds.");
            case Commission commission when !Valid(commission.At) || commission.At.Value >= State.Sectors.Count:
                return ActionResult.Reject("Invalid shipyard sector.");
            case Commission commission when !Enum.IsDefined(commission.Hull):
                return ActionResult.Reject("Unknown vessel hull class.");
            case Commission when State.Ships.Count >= MaximumShips:
                return ActionResult.Reject("Fleet registry is at maximum capacity.");
            case Construct construct when !Charted(construct.At) || construct.At.Value >= State.Sectors.Count:
                return ActionResult.Reject("Invalid construction sector.");
            case Construct construct when IsDeadspace(construct.At):
                return ActionResult.Reject("Deadspace cannot support a permanent station.");
            case SetRelation { Relation: Relation.War } when State.Config?.PeacefulSandbox == true:
                return ActionResult.Reject("War is disabled in this peaceful campaign.");
            case Construct construct when (int)construct.Facility == 0:
                return ActionResult.Reject("No facility specified for construction.");
            case Upgrade upgrade when !Valid(upgrade.At) || upgrade.At.Value >= State.Sectors.Count:
                return ActionResult.Reject("Invalid port sector.");
            case SetRelation policy when !Enum.IsDefined(policy.Banner) || !Enum.IsDefined(policy.Relation):
                return ActionResult.Reject("Invalid diplomatic directive.");
            case SetRelation policy when policy.Banner == Banner.Freehold:
                return ActionResult.Reject("Cannot alter diplomatic stance toward Freehold.");
            case ServicePlant recipe when !Enum.IsDefined(recipe.Material):
                return ActionResult.Reject("Unknown refinery feedstock.");
            default:
                return null;
        }
    }

    private void HandleCommandSideEffects(Command command, ShipId prevFlagship, Relation prevRelation)
    {
        if (State.Flagship != prevFlagship && Find(State.Flagship) is { } newFlagship)
        {
            SyncFlagshipBaseline(newFlagship);
        }
        else if (command is Jump && Find(State.Flagship) is { } jumpedShip && jumpedShip.Sector != Telemetry.FlagshipSector)
        {
            Telemetry.FlagshipSector = jumpedShip.Sector;
            EmitSectorArrivalSignals(jumpedShip);
        }
        else if (command is SetRelation policy)
        {
            SyncDiplomacySnapshot();
            if (prevRelation != Relation.War && policy.Relation == Relation.War)
                EmitHostileExposureSignals(policy.Banner);
        }
    }

    private void RebuildShipIndex()
    {
        shipIndices.Clear();
        var ships = State.Ships;
        var count = ships.Count;
        for (var i = 0; i < count; i++)
            shipIndices[ships[i].Id] = i;

        indexedShipCount = count;
        indexedNextShip = State.NextShip;
        indexedFirstShip = count > 0 ? ships[0].Id : default;
        indexedLastShip = count > 0 ? ships[count - 1].Id : default;
    }

    private static uint MixSeed(int seed)
    {
        // SplitMix32 avalanche prevents low-bit correlation between adjacent campaign seeds.
        var z = unchecked((uint)seed + 0x9E3779B9u);
        z = (z ^ (z >> 16)) * 0x85EBCA6Bu;
        z = (z ^ (z >> 13)) * 0xC2B2AE35u;
        z ^= z >> 16;
        return z | 1u;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint NextRandomUInt()
    {
        var x = State.Random;
        if (x == 0u) x = 0x9E3779B9u;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        State.Random = x;
        return x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float NextUnitFloat() => (NextRandomUInt() >> 8) * (1f / 16777216f);

    private Vector2 FindRockPosition(Sector sector, int radius, float minRadius, float maxRadius, bool generated)
    {
        const int maxCandidates = 24;
        var rocks = sector.Rocks;
        var gates = Network.GatesOf(sector.Id);
        var reserveStarter = !generated && sector.Id == Catalog.Home;
        var sectorPhase = sector.Id.Value * 1.17f;

        var rMinSq = minRadius * minRadius;
        var rMaxSq = maxRadius * maxRadius;
        var berthClearance = BerthRadius + radius + 190f;
        var gateClearance = JumpRadius + radius + 54f;

        var bestPos = new Vector2(minRadius, 0f);
        var bestMargin = float.NegativeInfinity;

        for (var attempt = 0; attempt < maxCandidates; attempt++)
        {
            var rawAngle = NextUnitFloat() * MathF.Tau;
            // Subtle 3-lobe orbital resonance creates organic asteroid clusters without hard gaps.
            var angle = rawAngle + 0.14f * MathF.Sin(3f * rawAngle + sectorPhase);
            var dist = MathF.Sqrt(rMinSq + NextUnitFloat() * (rMaxSq - rMinSq));
            var candidate = Unit(angle) * dist;

            var minMargin = dist - berthClearance;

            for (var g = 0; g < gates.Length; g++)
            {
                var gateDist = Vector2.Distance(candidate, gates[g]) - gateClearance;
                if (gateDist < minMargin) minMargin = gateDist;
            }

            if (reserveStarter)
            {
                var flagDist = Vector2.Distance(candidate, FlagshipSpawnPosition) - (radius + 92f);
                if (flagDist < minMargin) minMargin = flagDist;
                for (var s = 0; s < 3; s++)
                {
                    // Reserve the actual approach from spawn, including the rig's braking room.
                    var starterPos = new Vector2(269f + s * 109f, 173f + s * 70f);
                    if (State.Config?.Geography != null)
                    {
                        var leg = StarterBeltPosition(s) - FlagshipSpawnPosition;
                        var t = Vector2.Dot(candidate - FlagshipSpawnPosition, leg) / leg.LengthSquared();
                        starterPos = FlagshipSpawnPosition + leg * Math.Clamp(t, 0, 1);
                        minMargin = Math.Min(minMargin, Vector2.Distance(candidate, starterPos) - radius - 155f);
                    }
                    var starterClear = (30f + s * 3f) + radius + 36f;
                    var d = Vector2.Distance(candidate, starterPos) - starterClear;
                    if (d < minMargin) minMargin = d;
                }
            }

            for (var i = 0; i < rocks.Count; i++)
            {
                var other = rocks[i];
                var required = radius + (float)other.Radius + 24f;
                var d = Vector2.Distance(candidate, other.Position) - required;
                if (d < minMargin) minMargin = d;
                if (minMargin <= bestMargin) break;
            }

            if (minMargin > bestMargin)
            {
                bestMargin = minMargin;
                bestPos = candidate;
                if (minMargin >= 0f)
                    return candidate;
            }
        }

        return bestPos;
    }

    private Vector2 FindStagingPosition(SectorId id, Hull hull, int serial)
    {
        var baseRadius = hull switch
        {
            Hull.Escort => 292f + (serial % 5) * 28f,
            Hull.Miner => 244f + (serial % 5) * 26f,
            _ => 210f + (serial % 5) * 24f
        };
        var baseAngle = serial * GoldenAngle;

        if (!Valid(id) || id.Value >= State.Sectors.Count)
            return Unit(baseAngle) * baseRadius;

        var sector = At(id);
        var rocks = sector.Rocks;
        var ships = State.Ships;
        var gates = Network.GatesOf(id);

        var bestPos = Unit(baseAngle) * baseRadius;
        var bestMargin = float.NegativeInfinity;

        for (var attempt = 0; attempt < 16; attempt++)
        {
            var angle = baseAngle + attempt * 0.3926991f;
            var ring = baseRadius + (attempt / 8) * 48f;
            var candidate = Unit(angle) * ring;

            var minMargin = ring - (BerthRadius + 44f);

            for (var g = 0; g < gates.Length; g++)
            {
                var d = Vector2.Distance(candidate, gates[g]) - (JumpRadius + 40f);
                if (d < minMargin) minMargin = d;
            }

            for (var r = 0; r < rocks.Count; r++)
            {
                var rock = rocks[r];
                var d = Vector2.Distance(candidate, rock.Position) - ((float)rock.Radius + 34f);
                if (d < minMargin) minMargin = d;
                if (minMargin <= bestMargin) break;
            }

            if (minMargin > bestMargin)
            {
                for (var s = 0; s < ships.Count; s++)
                {
                    var other = ships[s];
                    if (other.Sector != id) continue;
                    var d = Vector2.Distance(candidate, other.Position) - 42f;
                    if (d < minMargin) minMargin = d;
                    if (minMargin <= bestMargin) break;
                }
            }

            if (minMargin > bestMargin)
            {
                bestMargin = minMargin;
                bestPos = candidate;
                if (minMargin >= 0f)
                    return candidate;
            }
        }

        return bestPos;
    }

    private void InitializeTelemetry()
    {
        Telemetry.Initialized = true;
        var sectorCount = Math.Min(State.Sectors.Count, Telemetry.Sectors.Length);
        for (var i = 0; i < sectorCount; i++)
        {
            var sector = State.Sectors[i];
            Banner? controller = sector.Controller;
            var hasPort = sector.Port is not null;
            Banner? portOwner = sector.Port is { } port ? port.Owner : null;
            var supplyCritical = sector.Port is { } p && RelayReserveCritical(p);

            Telemetry.Sectors[i] = new SectorTelemetry
            {
                Controller = controller,
                PortOwner = portOwner,
                HasPort = hasPort,
                SupplyCriticalLatched = supplyCritical,
                LastSupplyAlertTick = long.MinValue / 4,
                PeakRocks = Math.Max(sector.Rocks.Count, 31)
            };
        }

        SyncDiplomacySnapshot();

        if (Find(State.Flagship) is { } flagship)
            SyncFlagshipBaseline(flagship);

        Telemetry.VesselCount = 0;
        Telemetry.FleetSweep++;
        var ships = State.Ships;
        for (var i = 0; i < ships.Count && Telemetry.VesselCount < Telemetry.Vessels.Length; i++)
        {
            var ship = ships[i];
            if (ship.Banner != Banner.Freehold || ship.Id == State.Flagship)
                continue;
            Telemetry.Vessels[Telemetry.VesselCount++] = new TrackedVessel
            {
                Id = ship.Id,
                Sector = ship.Sector,
                LastHp = ship.HitPoints,
                MaxHp = Math.Max(1.0, (double)Catalog.Ship(ship.Hull).HullPoints),
                LastDistressTick = long.MinValue / 4,
                LastSeenGeneration = Telemetry.FleetSweep,
                Name = ship.Name
            };
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnsureTelemetryInitialized()
    {
        if (!Telemetry.Initialized)
            InitializeTelemetry();
    }

    private void SyncFlagshipBaseline(Ship ship)
    {
        var maxShield = (double)Catalog.Part(ship.Fit.Shield).Rating;
        var maxHp = Math.Max(1.0, (double)Catalog.Ship(ship.Hull).HullPoints);
        var shieldRatio = maxShield > 0.0 ? CampaignCoreRatio(ship.Shield, maxShield) : 0.0;
        var hpRatio = CampaignCoreRatio(ship.HitPoints, maxHp);

        // A new baseline starts with no loss history, so the previous flagship's fight cannot raise a trend alert.
        Telemetry.FlagshipHullLossRate = 0.0;
        Telemetry.HullTrendWarning = false;
        Telemetry.CriticalHullTrendWarning = false;

        Telemetry.Flagship = ship.Id;
        Telemetry.FlagshipSector = ship.Sector;
        Telemetry.FlagshipShieldRatio = shieldRatio;
        Telemetry.FlagshipHullRatio = hpRatio;
        Telemetry.ShieldBroken = maxShield > 0.0 && shieldRatio <= ShieldBreakTriggerThreshold;
        Telemetry.HullWarning = hpRatio <= HullWarnTriggerThreshold;
        Telemetry.CriticalHullWarning = hpRatio <= HullCriticalTriggerThreshold;
    }

    private void UpdateFlagshipTelemetry(Ship ship, Sector sector)
    {
        if (ship.Id != Telemetry.Flagship)
        {
            SyncFlagshipBaseline(ship);
            return;
        }

        if (ship.Sector != Telemetry.FlagshipSector)
        {
            Telemetry.FlagshipSector = ship.Sector;
            var hostileCount = EmitSectorArrivalSignals(ship);
            if (hostileCount > 0)
            {
                var noun = hostileCount == 1 ? "contact" : "contacts";
                Report($"Sensor alert: {hostileCount} hostile {noun} in sector {sector.Id.Value + 1}.", NoticeKind.Alert);
            }
            else if (sector.Port is { } port && Hostile(Banner.Freehold, port.Owner))
            {
                Report($"Entering hostile {port.Owner} port space in sector {sector.Id.Value + 1}.", NoticeKind.Alert);
            }
        }

        long tick = State.Tick;
        var maxShield = (double)Catalog.Part(ship.Fit.Shield).Rating;
        if (maxShield > 0.0)
        {
            var shieldRatio = CampaignCoreRatio(ship.Shield, maxShield);
            if (!Telemetry.ShieldBroken
                && Telemetry.FlagshipShieldRatio > ShieldBreakArmThreshold
                && shieldRatio <= ShieldBreakTriggerThreshold
                && tick - Telemetry.LastShieldAlert >= FlagshipAlertCooldownTicks)
            {
                Telemetry.ShieldBroken = true;
                Telemetry.LastShieldAlert = tick;
                Report($"Shields collapsed on {ship.Name}.", NoticeKind.Alert);
                Emit(NoticeKind.Alert, ship.Position, ship.Position, ship.Banner);
            }
            else if (Telemetry.ShieldBroken && shieldRatio >= ShieldBreakRearmThreshold)
            {
                Telemetry.ShieldBroken = false;
            }
            Telemetry.FlagshipShieldRatio = shieldRatio;
        }

        var maxHp = Math.Max(1.0, (double)Catalog.Ship(ship.Hull).HullPoints);
        var hpRatio = CampaignCoreRatio(ship.HitPoints, maxHp);

        // Hull loss rate: exponentially weighted mean of the hull fraction lost per second, independent of tick rate.
        var instantLoss = Math.Max(0.0, Telemetry.FlagshipHullRatio - hpRatio) * TicksPerSecond;
        var lossRate = Telemetry.FlagshipHullLossRate
            + (instantLoss - Telemetry.FlagshipHullLossRate) * CampaignCoreTuning.FlagshipLossBlend;
        if (!(lossRate >= CampaignCoreTuning.NegligibleLossRate)) lossRate = 0.0;
        Telemetry.FlagshipHullLossRate = lossRate;

        var underFire = lossRate > CampaignCoreTuning.QuietLossRate;
        var secondsLeft = underFire && hpRatio > 0.0 ? hpRatio / lossRate : double.PositiveInfinity;
        var warnCooled = tick - Telemetry.LastHullAlert >= FlagshipAlertCooldownTicks;
        var criticalCooled = tick - Telemetry.LastCriticalHullAlert >= FlagshipAlertCooldownTicks;

        // Thresholds are level-triggered behind their latches, so an alert blocked by the cooldown is delayed, not lost.
        if (!Telemetry.CriticalHullWarning && criticalCooled && hpRatio <= HullCriticalTriggerThreshold)
        {
            Telemetry.CriticalHullWarning = true;
            Telemetry.HullWarning = true;
            Telemetry.CriticalHullTrendWarning = true;
            Telemetry.HullTrendWarning = true;
            Telemetry.LastHullAlert = tick;
            Telemetry.LastCriticalHullAlert = tick;
            Report($"Critical hull breach on {ship.Name}{CampaignCoreHullDetail(hpRatio, lossRate)}", NoticeKind.Alert);
            Emit(NoticeKind.Alert, ship.Position, ship.Position, ship.Banner);
        }
        else if (!Telemetry.CriticalHullWarning && !Telemetry.CriticalHullTrendWarning && criticalCooled
            && secondsLeft <= CampaignCoreTuning.HullCriticalLeadSeconds)
        {
            Telemetry.CriticalHullTrendWarning = true;
            Telemetry.HullTrendWarning = true;
            if (hpRatio <= HullCriticalTriggerThreshold + CampaignCoreTuning.TrendMergeBand)
                Telemetry.CriticalHullWarning = true;
            if (hpRatio <= HullWarnTriggerThreshold + CampaignCoreTuning.TrendMergeBand)
                Telemetry.HullWarning = true;
            Telemetry.LastHullAlert = tick;
            Telemetry.LastCriticalHullAlert = tick;
            Report($"Hull loss imminent on {ship.Name}{CampaignCoreHullDetail(hpRatio, lossRate)}", NoticeKind.Alert);
            Emit(NoticeKind.Alert, ship.Position, ship.Position, ship.Banner);
        }
        else if (!Telemetry.HullWarning && warnCooled && hpRatio <= HullWarnTriggerThreshold)
        {
            Telemetry.HullWarning = true;
            Telemetry.HullTrendWarning = true;
            Telemetry.LastHullAlert = tick;
            Report($"Hull integrity below 35% on {ship.Name}{CampaignCoreHullDetail(hpRatio, lossRate)}", NoticeKind.Alert);
            Emit(NoticeKind.Alert, ship.Position, ship.Position, ship.Banner);
        }
        else if (!Telemetry.HullWarning && !Telemetry.HullTrendWarning && warnCooled
            && secondsLeft <= CampaignCoreTuning.HullWarnLeadSeconds)
        {
            Telemetry.HullTrendWarning = true;
            if (hpRatio <= HullWarnTriggerThreshold + CampaignCoreTuning.TrendMergeBand)
                Telemetry.HullWarning = true;
            Telemetry.LastHullAlert = tick;
            Report($"Hull failing on {ship.Name}{CampaignCoreHullDetail(hpRatio, lossRate)}", NoticeKind.Alert);
            Emit(NoticeKind.Alert, ship.Position, ship.Position, ship.Banner);
        }
        else
        {
            if (Telemetry.CriticalHullWarning && hpRatio >= HullCriticalRearmThreshold)
                Telemetry.CriticalHullWarning = false;
            if (Telemetry.HullWarning && hpRatio >= HullWarnRearmThreshold)
                Telemetry.HullWarning = false;

            // Trend alerts rearm only once fire has ceased, giving one per engagement rather than one per volley.
            if (!underFire)
            {
                Telemetry.HullTrendWarning = false;
                Telemetry.CriticalHullTrendWarning = false;
            }
        }
        Telemetry.FlagshipHullRatio = hpRatio;
    }

    private int EmitSectorArrivalSignals(Ship flagship)
    {
        var ships = State.Ships;
        var sectorId = flagship.Sector;
        var origin = flagship.Position;
        var hostileCount = 0;

        // Track up to 4 nearest hostile contacts without heap allocation.
        Span<Vector2> nearestPos = stackalloc Vector2[4];
        Span<float> nearestDistSq = stackalloc float[4];
        Span<Banner> nearestBanner = stackalloc Banner[4];
        var tracked = 0;

        for (var i = 0; i < ships.Count; i++)
        {
            var other = ships[i];
            if (other.Sector != sectorId || !Hostile(flagship.Banner, other.Banner))
                continue;
            hostileCount++;

            var distSq = Vector2.DistanceSquared(origin, other.Position);
            if (tracked < 4)
            {
                var insertAt = tracked++;
                while (insertAt > 0 && distSq < nearestDistSq[insertAt - 1])
                {
                    nearestDistSq[insertAt] = nearestDistSq[insertAt - 1];
                    nearestPos[insertAt] = nearestPos[insertAt - 1];
                    nearestBanner[insertAt] = nearestBanner[insertAt - 1];
                    insertAt--;
                }
                nearestDistSq[insertAt] = distSq;
                nearestPos[insertAt] = other.Position;
                nearestBanner[insertAt] = other.Banner;
            }
            else if (distSq < nearestDistSq[3])
            {
                var insertAt = 3;
                while (insertAt > 0 && distSq < nearestDistSq[insertAt - 1])
                {
                    nearestDistSq[insertAt] = nearestDistSq[insertAt - 1];
                    nearestPos[insertAt] = nearestPos[insertAt - 1];
                    nearestBanner[insertAt] = nearestBanner[insertAt - 1];
                    insertAt--;
                }
                nearestDistSq[insertAt] = distSq;
                nearestPos[insertAt] = other.Position;
                nearestBanner[insertAt] = other.Banner;
            }
        }

        for (var i = 0; i < tracked; i++)
            Emit(NoticeKind.Alert, origin, nearestPos[i], nearestBanner[i]);

        return hostileCount;
    }

    private void EmitHostileExposureSignals(Banner newEnemy)
    {
        var ships = State.Ships;
        var localSector = Find(State.Flagship)?.Sector ?? Catalog.Home;
        for (var i = 0; i < ships.Count; i++)
        {
            var ship = ships[i];
            if (ship.Banner != Banner.Freehold || !Valid(ship.Sector) || ship.Sector.Value >= State.Sectors.Count)
                continue;
            var sector = At(ship.Sector);
            Banner? controller = sector.Controller;
            var hostilePort = sector.Port is { } port && port.Owner == newEnemy;
            if ((controller is { } owner && owner == newEnemy) || hostilePort)
            {
                if (ship.Sector == localSector)
                    Emit(NoticeKind.Alert, ship.Position, Vector2.Zero, newEnemy);
            }
        }
    }

    private void UpdateMacroTelemetry()
    {
        long tick = State.Tick;
        var sectorCount = Math.Min(State.Sectors.Count, Telemetry.Sectors.Length);
        for (var i = 0; i < sectorCount; i++)
        {
            var sector = State.Sectors[i];
            ref var snapshot = ref Telemetry.Sectors[i];

            Banner? controller = sector.Controller;
            if (controller != snapshot.Controller)
            {
                var lostFreehold = snapshot.Controller == Banner.Freehold;
                snapshot.Controller = controller;
                if (controller is { } newOwner)
                {
                    var kind = lostFreehold || Hostile(Banner.Freehold, newOwner) ? NoticeKind.Alert : NoticeKind.Info;
                    Report($"Sector {sector.Id.Value + 1} control shifted to {newOwner}.", kind);
                }
                else if (lostFreehold)
                {
                    Report($"Sector {sector.Id.Value + 1} control lost.", NoticeKind.Alert);
                }
            }

            if (sector.Port is { } port)
            {
                if (snapshot.HasPort && snapshot.PortOwner != port.Owner)
                {
                    var kind = snapshot.PortOwner == Banner.Freehold || Hostile(Banner.Freehold, port.Owner)
                        ? NoticeKind.Alert
                        : NoticeKind.Info;
                    Report($"Sector {sector.Id.Value + 1} port captured by {port.Owner}.", kind);
                }

                snapshot.HasPort = true;
                snapshot.PortOwner = port.Owner;

                if (port.Owner == Banner.Freehold)
                {
                    if (!snapshot.SupplyCriticalLatched
                        && RelayReserveCritical(port)
                        && tick - snapshot.LastSupplyAlertTick >= PortSupplyCooldownTicks)
                    {
                        snapshot.SupplyCriticalLatched = true;
                        snapshot.LastSupplyAlertTick = tick;
                        Report(
                            $"{Spec(sector.Id).Name} relay low. Deliver flux cells to its depot.",
                            NoticeKind.Alert);
                    }
                    else if (snapshot.SupplyCriticalLatched && !RelayReserveCritical(port))
                    {
                        snapshot.SupplyCriticalLatched = false;
                    }
                }
                else
                {
                    snapshot.SupplyCriticalLatched = false;
                }
            }
            else
            {
                snapshot.HasPort = false;
                snapshot.PortOwner = null;
                snapshot.SupplyCriticalLatched = false;
            }
        }

        CheckExternalDiplomacyShifts();
        UpdateRemoteFleetTelemetry(tick);
    }

    public bool HasCriticalRelayReserve(SectorId at) => Valid(at) &&
        At(at).Port is { Owner: Banner.Freehold } port && RelayReserveCritical(port);

    private static bool RelayReserveCritical(Port port) =>
        port.Has(Facility.Relay) && port.Integrity > 0 &&
        port.SupplySeconds <= PortSupplyCriticalSeconds && port.Stock.Cells == 0;

    private void SyncDiplomacySnapshot()
    {
        var bannerCount = Catalog.Banners.Length;
        for (var a = 0; a < bannerCount; a++)
        for (var b = a + 1; b < bannerCount; b++)
        {
            var rel = Between((Banner)a, (Banner)b);
            Telemetry.Diplomacy[a * bannerCount + b] = rel;
            Telemetry.Diplomacy[b * bannerCount + a] = rel;
        }
    }

    private void CheckExternalDiplomacyShifts()
    {
        var bannerCount = Catalog.Banners.Length;
        for (var a = 0; a < bannerCount; a++)
        for (var b = a + 1; b < bannerCount; b++)
        {
            var current = Between((Banner)a, (Banner)b);
            var idx = a * bannerCount + b;
            if (Telemetry.Diplomacy[idx] == current) continue;

            Telemetry.Diplomacy[idx] = current;
            Telemetry.Diplomacy[b * bannerCount + a] = current;
            var kind = current == Relation.War ? NoticeKind.Alert : NoticeKind.Info;
            Report($"{(Banner)a} and {(Banner)b} entered {current} relations.", kind);
        }
    }

    private void UpdateRemoteFleetTelemetry(long tick)
    {
        Telemetry.FleetSweep++;
        var flagshipId = State.Flagship;
        var localSector = Find(flagshipId)?.Sector ?? Catalog.Home;
        var ships = State.Ships;

        for (var i = 0; i < ships.Count; i++)
        {
            var ship = ships[i];
            if (ship.Banner != Banner.Freehold || ship.Id == flagshipId)
                continue;

            var slot = FindTrackedFleetSlot(ship.Id);
            if (slot >= 0)
            {
                ref var entry = ref Telemetry.Vessels[slot];
                entry.LastSeenGeneration = Telemetry.FleetSweep;
                entry.Sector = ship.Sector;
                entry.Name = ship.Name;

                double currentHp = ship.HitPoints;
                if (double.IsNaN(currentHp)) currentHp = 0.0;
                var damageTaken = entry.LastHp - currentHp;
                var hpRatio = CampaignCoreRatio(currentHp, entry.MaxHp);

                // The sweep runs once per second, so the hull share lost since the last sweep is a per-second rate.
                var instantLoss = CampaignCoreRatio(Math.Max(0.0, damageTaken), entry.MaxHp);
                var lossRate = entry.LossRate + (instantLoss - entry.LossRate) * CampaignCoreTuning.RemoteLossBlend;
                if (!(lossRate >= CampaignCoreTuning.NegligibleLossRate)) lossRate = 0.0;
                entry.LossRate = lossRate;

                var secondsLeft = lossRate > CampaignCoreTuning.QuietLossRate && hpRatio > 0.0
                    ? hpRatio / lossRate
                    : double.PositiveInfinity;
                var heavyHit = damageTaken >= entry.MaxHp * 0.18
                    || (damageTaken > 0.0
                        && (hpRatio <= 0.40 || secondsLeft <= CampaignCoreTuning.RemoteDistressLeadSeconds));

                if (heavyHit && ship.Sector != localSector && tick - entry.LastDistressTick >= RemoteDistressCooldownTicks)
                {
                    entry.LastDistressTick = tick;
                    var detail = CampaignCoreHullDetail(hpRatio, lossRate);
                    Report($"Distress from {ship.Name} in sector {ship.Sector.Value + 1}{detail}", NoticeKind.Alert);
                }

                entry.LastHp = currentHp;
            }
            else if (Telemetry.VesselCount < Telemetry.Vessels.Length)
            {
                Telemetry.Vessels[Telemetry.VesselCount++] = new TrackedVessel
                {
                    Id = ship.Id,
                    Sector = ship.Sector,
                    LastHp = ship.HitPoints,
                    MaxHp = Math.Max(1.0, (double)Catalog.Ship(ship.Hull).HullPoints),
                    LastDistressTick = long.MinValue / 4,
                    LastSeenGeneration = Telemetry.FleetSweep,
                    Name = ship.Name
                };
            }
        }

        // Compact removed slots and report casualties for previously tracked remote vessels.
        var write = 0;
        for (var read = 0; read < Telemetry.VesselCount; read++)
        {
            var entry = Telemetry.Vessels[read];
            if (entry.LastSeenGeneration == Telemetry.FleetSweep)
            {
                Telemetry.Vessels[write++] = entry;
            }
            else if (entry.Id != flagshipId)
            {
                Report($"{entry.Name} lost in sector {entry.Sector.Value + 1}.", NoticeKind.Alert);
            }
        }
        Telemetry.VesselCount = write;
    }

    private int FindTrackedFleetSlot(ShipId id)
    {
        for (var i = 0; i < Telemetry.VesselCount; i++)
            if (Telemetry.Vessels[i].Id == id) return i;
        return -1;
    }

    private void SanitizeActiveSectorPositions(Sector sector)
    {
        var ships = State.Ships;
        var id = sector.Id;
        for (var i = 0; i < ships.Count; i++)
        {
            var ship = ships[i];
            if (ship.Sector == id)
                SanitizeShipPosition(ship);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SanitizeShipPosition(Ship ship)
    {
        var pos = ship.Position;
        if (!CampaignCoreIsFinite(pos))
        {
            ship.Position = new(BerthRadius + 80f, 0f);
            return;
        }
        var lenSq = pos.LengthSquared();
        const float maxSq = MaxPlayableEnvelope * MaxPlayableEnvelope;
        if (lenSq > maxSq)
            ship.Position = pos * (MaxPlayableEnvelope / MathF.Sqrt(lenSq));
    }

    // Uniquely named so it cannot collide with IsFinite helpers declared by sibling partials.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CampaignCoreIsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 SafeNormalize(Vector2 v)
    {
        var lenSq = v.LengthSquared();
        return float.IsFinite(lenSq) && lenSq > 1e-10f ? v / MathF.Sqrt(lenSq) : Vector2.UnitX;
    }

    // Missing share of an unmined belt's tonnage (0 = full, 1 = stripped), computed from saved rocks only.
    private static float CampaignCoreBeltDepletion(Sector sector)
    {
        var rocks = sector.Rocks;
        long tons = 0;
        for (var i = 0; i < rocks.Count; i++)
            tons += Math.Max(0, rocks[i].Units);
        return 1f - Math.Clamp(tons / CampaignCoreTuning.NominalBeltTons, 0f, 1f);
    }

    // value / maximum clamped to [0, 1]; an undefined quotient reads as empty rather than poisoning later comparisons.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double CampaignCoreRatio(double value, double maximum)
    {
        var ratio = value / maximum;
        return double.IsNaN(ratio) ? 0.0 : Math.Clamp(ratio, 0.0, 1.0);
    }

    // The numbers behind a hull alert: remaining hull, smoothed loss rate and projected time to loss (rounded down).
    private static string CampaignCoreHullDetail(double hullRatio, double lossRate)
    {
        var hull = double.IsNaN(hullRatio) ? 0.0 : Math.Clamp(hullRatio, 0.0, 1.0);
        var hullPercent = (int)Math.Round(hull * 100.0);
        if (hull > 0.0 && hullPercent < 1) hullPercent = 1;

        var loss = double.IsNaN(lossRate) ? 0.0 : Math.Clamp(lossRate, 0.0, 9.99);
        var lossPercent = (int)Math.Round(loss * 100.0);
        if (lossPercent < 1 || hull <= 0.0)
            return $": {hullPercent}% hull.";

        var seconds = (int)Math.Clamp(Math.Floor(hull / loss), 1.0, 999.0);
        return $": {hullPercent}% hull, losing {lossPercent}%/s, about {seconds} s left.";
    }
}

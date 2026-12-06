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
    private const double PortSupplyRearmSeconds = 10.0;

    private const long FlagshipAlertCooldownTicks = 3 * TicksPerSecond;
    private const long RemoteDistressCooldownTicks = 25 * TicksPerSecond;
    private const long PortSupplyCooldownTicks = 30 * TicksPerSecond;

    private readonly List<Signal> signals = new(96);
    private readonly List<Ship> active = new(96);
    private readonly ShipGrid grid = new();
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

    private static readonly Vector2 FlagshipSpawnPosition = new(45f, 172f);

    private CampaignTelemetry Telemetry => State.Telemetry;

    private static class SectorTopology
    {
        public static readonly int Count = Catalog.SectorCount;
        public static readonly bool[] Adjacency;
        public static readonly int[] Distances;
        public static readonly SectorId[][] Neighbors;
        public static readonly Vector2[][] NeighborGates;

        static SectorTopology()
        {
            var count = Count;
            Adjacency = new bool[count * count];
            Distances = new int[count * count];
            Neighbors = new SectorId[count][];
            NeighborGates = new Vector2[count][];

            for (var i = 0; i < Distances.Length; i++)
                Distances[i] = -1;

            var degrees = new int[count];
            var lanes = Catalog.Lanes;
            for (var i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i];
                var a = lane.A.Value;
                var b = lane.B.Value;
                if ((uint)a >= (uint)count || (uint)b >= (uint)count || a == b)
                    continue;
                if (!Adjacency[a * count + b])
                {
                    Adjacency[a * count + b] = true;
                    Adjacency[b * count + a] = true;
                    degrees[a]++;
                    degrees[b]++;
                }
            }

            for (var i = 0; i < count; i++)
            {
                var deg = degrees[i];
                var list = deg > 0 ? new SectorId[deg] : Array.Empty<SectorId>();
                var gates = deg > 0 ? new Vector2[deg] : Array.Empty<Vector2>();
                var cursor = 0;
                var fromId = new SectorId(i);
                var row = i * count;
                for (var j = 0; j < count; j++)
                {
                    if (!Adjacency[row + j]) continue;
                    var toId = new SectorId(j);
                    list[cursor] = toId;
                    gates[cursor] = ComputeGate(fromId, toId);
                    cursor++;
                }
                Neighbors[i] = list;
                NeighborGates[i] = gates;
            }

            // All-pairs shortest-path hop distances via fixed-buffer BFS.
            var queue = new int[count];
            for (var start = 0; start < count; start++)
            {
                var row = start * count;
                Distances[row + start] = 0;
                var head = 0;
                var tail = 0;
                queue[tail++] = start;
                while (head < tail)
                {
                    var current = queue[head++];
                    var nextDist = Distances[row + current] + 1;
                    var adj = Neighbors[current];
                    for (var n = 0; n < adj.Length; n++)
                    {
                        var next = adj[n].Value;
                        if (Distances[row + next] >= 0) continue;
                        Distances[row + next] = nextDist;
                        queue[tail++] = next;
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool AreConnected(SectorId a, SectorId b) =>
            (uint)a.Value < (uint)Count && (uint)b.Value < (uint)Count && Adjacency[a.Value * Count + b.Value];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int HopDistance(SectorId a, SectorId b) =>
            (uint)a.Value < (uint)Count && (uint)b.Value < (uint)Count ? Distances[a.Value * Count + b.Value] : -1;

        public static Vector2 ComputeGate(SectorId from, SectorId to)
        {
            if ((uint)from.Value >= (uint)Count || (uint)to.Value >= (uint)Count)
                return new(Radius - GateMargin, 0f);
            var delta = Catalog.Sector(to).Map - Catalog.Sector(from).Map;
            var lenSq = delta.LengthSquared();
            if (!float.IsFinite(lenSq) || lenSq <= 1e-8f)
                return new(Radius - GateMargin, 0f);
            return delta * ((Radius - GateMargin) / MathF.Sqrt(lenSq));
        }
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

    public static Campaign New(int seed = 41702)
    {
        var game = new Campaign(new()
        {
            Seed = seed,
            Random = MixSeed(seed)
        });
        foreach (var banner in Catalog.Banners)
            game.State.Factions.Add(new() { Banner = banner, Credits = banner == Banner.Freehold ? 265 : 3500 });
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
            for (var n = 0; n < 31; n++)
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
        var flagship = game.NewShip(Banner.Freehold, Hull.Rig, Catalog.Home, "Tin Finch");
        game.State.Flagship = flagship.Id;
        flagship.Position = FlagshipSpawnPosition;
        flagship.Status = "Flagship";
        var starter = game.At(Catalog.Home);
        for (var i = 0; i < 3; i++)
        {
            var rock = starter.Rocks[i];
            rock.Position = new(269 + i * 109, 173 + i * 70);
            rock.Material = i == 2 ? Material.Ice : Material.Ore;
            rock.Units = 20;
            rock.Radius = 30 + i * 3;
            rock.Grade = 2;
            rock.TraceRemaining = 0;
        }
        game.SeedFleet(Banner.Meridian, new(8), new(4), new(6));
        game.SeedFleet(Banner.Cinder, new(5), new(7), new(3));
        game.SeedFleet(Banner.Vesper, new(9), new(11), new(7));
        game.InitializeTelemetry();
        game.Report("Wake Exchange to Tin Finch. Scan the belt on your bow.", NoticeKind.Info);
        return game;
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
        var spare = NewShip(banner, Hull.Rig, home);
        spare.Order = new(Duty.Mine, home, home);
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

    private void AddRock(Sector sector, bool generated)
    {
        if (generated && sector.Rocks.Count >= MaximumRocks)
            return;

        var spec = Catalog.Sector(sector.Id);
        var id = State.NextRock++;

        // Frontier depth gently enriches outer-sector veins while core sectors stay accessible.
        var hops = SectorTopology.HopDistance(Catalog.Home, sector.Id);
        var frontier = hops > 0 ? Math.Clamp(hops / 5f, 0f, 1f) : 0f;

        // Track depletion pressure so heavily stripped belts replenish steadier primary feedstock.
        var sectorIdx = sector.Id.Value;
        var peak = (uint)sectorIdx < (uint)Telemetry.Sectors.Length ? Math.Max(Telemetry.Sectors[sectorIdx].PeakRocks, 31) : 31;
        var depletion = 1f - Math.Clamp((float)sector.Rocks.Count / Math.Max(1, peak), 0f, 1f);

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
        var primaryChance = generated && depletion > 0.35f ? 62 : 57;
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

        var traceRemaining = 0;
        if (kind != spec.Trace)
        {
            if (grade >= 3)
                traceRemaining = Math.Clamp((grade - 1) + (radius >= 34 ? 1 : 0), 1, 4);
            else if (grade == 2 && radius >= 35 && Range(100) < 35)
                traceRemaining = 1;
        }

        var position = FindRockPosition(sector, radius, minBandRadius, maxBandRadius, generated);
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

    public static Vector2 Gate(SectorId from, SectorId to) => SectorTopology.ComputeGate(from, to);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector2 Unit(float angle)
    {
        if (!float.IsFinite(angle)) return Vector2.UnitX;
        var (sin, cos) = MathF.SinCos(angle);
        return new(cos, sin);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Angle(Vector2 direction)
    {
        if (!float.IsFinite(direction.X) || !float.IsFinite(direction.Y)) return 0f;
        if (direction.LengthSquared() <= 1e-12f) return 0f;
        return MathF.Atan2(direction.Y, direction.X);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Wrap(float angle) => float.IsFinite(angle) ? MathF.IEEERemainder(angle, MathF.Tau) : 0f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Valid(SectorId id) => id.Value is >= 0 and < Catalog.SectorCount;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Connected(SectorId a, SectorId b) => SectorTopology.AreConnected(a, b);

    public Relation Between(Banner a, Banner b)
    {
        if (a == b) return Relation.Trade;
        var diplomacy = State.Diplomacy;
        for (var i = 0; i < diplomacy.Count; i++)
        {
            var relation = diplomacy[i];
            if ((relation.A == a && relation.B == b) || (relation.A == b && relation.B == a))
                return relation.Status;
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
        log.Insert(0, new(text, kind, State.Tick));
        while (log.Count > MaxLogEntries)
            log.RemoveAt(log.Count - 1);
    }

    private void Emit(NoticeKind kind, Vector2 from, Vector2 to, Banner banner, Material material = Material.Ore, ShipId? source = null)
    {
        if (!IsFinite(from) || !IsFinite(to)) return;

        var count = signals.Count;
        if (count == 0)
        {
            trackedSignalCount = 0;
            infoSignalCount = 0;
        }

        var isAlert = kind == NoticeKind.Alert;
        var synced = trackedSignalCount == count;

        // Under heavy traffic, coalesce near-identical signals to preserve visual clarity and headroom.
        if (synced && count >= 112)
        {
            var priorityTag = isAlert ? (byte)1 : (byte)0;
            var checkStart = Math.Max(0, count - 24);
            for (var i = count - 1; i >= checkStart; i--)
            {
                if (signalPriority[i] == priorityTag && signals[i].Kind == kind && signals[i].Source == source
                    && Vector2.DistanceSquared(signalFrom[i], from) <= 64f
                    && Vector2.DistanceSquared(signalTo[i], to) <= 64f)
                    return;
            }
        }

        if (count < MaxSignals)
        {
            // Reserve top slots for critical Alerts so routine traffic cannot drown out hazards.
            if (!isAlert && count >= InfoSignalQuota)
                return;

            signals.Add(new(kind, from, to, banner, material, source));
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
                signals[i] = new(kind, from, to, banner, material, source);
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
        State.Tick++;
        var ship = Flagship;
        SanitizeShipPosition(ship);
        Fly(ship, input);
        SanitizeShipPosition(ship);

        var sector = At(ship.Sector);
        UpdateTactical(sector, ship);
        UpdateDebris(sector, ship);
        SanitizeActiveSectorPositions(sector);
        UpdateFlagshipTelemetry(ship, sector);

        if (State.Tick % TicksPerSecond == 0)
        {
            UpdateEconomy();
            AdvanceCharters();
            UpdateMacroTelemetry();
        }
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
            Report(rejection.Message, NoticeKind.Alert);
            return rejection;
        }

        var prevFlagship = State.Flagship;
        var prevRelation = command is SetRelation policyCheck ? Between(Banner.Freehold, policyCheck.Banner) : Relation.Neutral;

        var result = command switch
        {
            Dock => ToggleDock(),
            Jump jump => TryJump(jump.Destination),
            Exchange trade => ManualTrade(trade.Material, trade.Amount),
            Store store => Transfer(store.Material, store.Amount),
            TradeHold => SellCargo(),
            ClaimContract => SettleCharter(),
            Equip equip => FitModule(equip.Ship, equip.Module),
            Commission commission => BuyShip(Banner.Freehold, commission.Hull, commission.At),
            Assign assign => OrderShip(assign.Ship, assign.Order),
            Recruit recruit => Hire(recruit.Ship, recruit.Count),
            Construct construct => BuildPlayer(construct.At, construct.Facility),
            Upgrade upgrade => UpgradePort(upgrade.At),
            SwitchFlagship change => ChangeFlagship(change.Ship),
            Repair repair => RepairShip(repair.Ship),
            SetRelation policy => ChangeRelation(policy.Banner, policy.Relation),
            ServicePlant recipe => RunPlant(recipe.Material),
            DeliverFuel supply => SupplyCrewShip(supply.Ship),
            _ => ActionResult.Reject("Unknown instruction.")
        };

        Report(result.Message, result.Ok ? NoticeKind.Info : NoticeKind.Alert);
        if (result.Ok)
        {
            HandleCommandSideEffects(command, prevFlagship, prevRelation);
            AdvanceCharters();
        }
        return result;
    }

    private ActionResult? ValidateCommand(Command? command)
    {
        if (command is null)
            return ActionResult.Reject("Unknown instruction.");

        switch (command)
        {
            case Jump jump when !Valid(jump.Destination) || jump.Destination.Value >= State.Sectors.Count:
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
            case Construct construct when !Valid(construct.At) || construct.At.Value >= State.Sectors.Count:
                return ActionResult.Reject("Invalid construction sector.");
            case Construct construct when !Enum.IsDefined(construct.Facility):
                return ActionResult.Reject("Unknown facility.");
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
        var gates = Valid(sector.Id) ? SectorTopology.NeighborGates[sector.Id.Value] : Array.Empty<Vector2>();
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
                    var starterPos = new Vector2(269f + s * 109f, 173f + s * 70f);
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
        var gates = SectorTopology.NeighborGates[id.Value];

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
        var shieldRatio = maxShield > 0.0 ? Math.Clamp((double)ship.Shield / maxShield, 0.0, 1.0) : 0.0;
        var hpRatio = Math.Clamp((double)ship.HitPoints / maxHp, 0.0, 1.0);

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
            var shieldRatio = Math.Clamp((double)ship.Shield / maxShield, 0.0, 1.0);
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
        var hpRatio = Math.Clamp((double)ship.HitPoints / maxHp, 0.0, 1.0);
        if (!Telemetry.CriticalHullWarning
            && Telemetry.FlagshipHullRatio > HullCriticalTriggerThreshold
            && hpRatio <= HullCriticalTriggerThreshold
            && tick - Telemetry.LastHullAlert >= FlagshipAlertCooldownTicks)
        {
            Telemetry.CriticalHullWarning = true;
            Telemetry.HullWarning = true;
            Telemetry.LastHullAlert = tick;
            Report($"Critical hull breach on {ship.Name}.", NoticeKind.Alert);
            Emit(NoticeKind.Alert, ship.Position, ship.Position, ship.Banner);
        }
        else if (!Telemetry.HullWarning
            && Telemetry.FlagshipHullRatio > HullWarnTriggerThreshold
            && hpRatio <= HullWarnTriggerThreshold
            && tick - Telemetry.LastHullAlert >= FlagshipAlertCooldownTicks)
        {
            Telemetry.HullWarning = true;
            Telemetry.LastHullAlert = tick;
            Report($"Hull integrity below 35% on {ship.Name}.", NoticeKind.Alert);
            Emit(NoticeKind.Alert, ship.Position, ship.Position, ship.Banner);
        }
        else
        {
            if (Telemetry.CriticalHullWarning && hpRatio >= HullCriticalRearmThreshold)
                Telemetry.CriticalHullWarning = false;
            if (Telemetry.HullWarning && hpRatio >= HullWarnRearmThreshold)
                Telemetry.HullWarning = false;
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
                    if (!snapshot.SupplyCriticalLatched && RelayReserveCritical(port)
                        && tick - snapshot.LastSupplyAlertTick >= PortSupplyCooldownTicks)
                    {
                        snapshot.SupplyCriticalLatched = true;
                        snapshot.LastSupplyAlertTick = tick;
                        Report($"{Catalog.Sector(sector.Id).Name} relay low. Deliver flux cells to its depot.", NoticeKind.Alert);
                    }
                    else if (snapshot.SupplyCriticalLatched &&
                        (port.Stock.Cells > 0 || port.SupplySeconds >= PortSupplyRearmSeconds || !port.Has(Facility.Relay)))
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

    private static bool RelayReserveCritical(Port port) =>
        port.Integrity > 0 && port.Has(Facility.Relay) && port.Stock.Cells == 0 &&
        port.SupplySeconds <= PortSupplyCriticalSeconds;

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
                var damageTaken = entry.LastHp - currentHp;
                var hpRatio = Math.Clamp(currentHp / entry.MaxHp, 0.0, 1.0);
                var heavyHit = damageTaken >= entry.MaxHp * 0.18 || (damageTaken > 0.0 && hpRatio <= 0.40);

                if (heavyHit && ship.Sector != localSector && tick - entry.LastDistressTick >= RemoteDistressCooldownTicks)
                {
                    entry.LastDistressTick = tick;
                    var pct = Math.Clamp((int)Math.Round(hpRatio * 100.0), 1, 99);
                    Report($"Distress from {ship.Name} in sector {ship.Sector.Value + 1} ({pct}% hull).", NoticeKind.Alert);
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
        if (!IsFinite(pos))
        {
            ship.Position = new(BerthRadius + 80f, 0f);
            return;
        }
        var lenSq = pos.LengthSquared();
        const float maxSq = MaxPlayableEnvelope * MaxPlayableEnvelope;
        if (lenSq > maxSq)
            ship.Position = pos * (MaxPlayableEnvelope / MathF.Sqrt(lenSq));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 SafeNormalize(Vector2 v)
    {
        var lenSq = v.LengthSquared();
        return float.IsFinite(lenSq) && lenSq > 1e-10f ? v / MathF.Sqrt(lenSq) : Vector2.UnitX;
    }
}

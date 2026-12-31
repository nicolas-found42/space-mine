// Shallow in original: omnidirectional Lerp flight with fixed turn rates, single-nearest target tunnel vision,
// fixed 0.24s lead, single-ship point-check shot hits, flat shield delay, order-biased off-screen combat with
// double-counted counter-fire, and unlimited per-tick port battery fire.
// Replaced with: directional main/RCS thrust and hull inertia; Stefan-Boltzmann-like thermal cooling coupled to
// drive load; exact quadratic ballistic intercept; multi-factor target scoring with heading commitment, role
// tactics (escort screening, hauler evasion, weapon standoff, shield-break kiting), and separation; swept
// ray-circle collision with centrality/kinetic/range scaling and momentum recoil/knockback; shield collapse
// hysteresis and ablative hull armor; simultaneous screened off-screen combat with weapon-hull matchups and
// saturating port screening (screen/(screen+42)) plus finite-salvo integrity-scaled port batteries.
// Constants (assuming ~60Hz ticks via StepTime, Radius~2300, Mass 60..600): MaxShipRadius=43u, ShieldHoldDelay=
// 105..200t, CollapseDelay=240t, ArmorRatio 4..24%, CoreFactor 0.85..1.10, KineticFactor 0.88..1.15, ScreenHalf=42.
// Observable changes: Capitals turn/accelerate slower than Rigs; AI leads accurately, kites at weapon range,
// retreats when shields break at low HP, and avoids stacking; ArcLance fires past 630u and Scattergun holds fire
// past 290u; high heat adds slight fire cooldown/dispersion; recoil/knockback nudges ships; off-screen battles
// respect escort screens without list-order bias; RecoverFlagship picks safest Exchange port and clears delays.
// Subsystem hits live in Subsystems.cs and local port-battery bolts in BatteryBolts.cs. Left out: persistent
// per-ship morale/target locks on Ship and ammo pools.
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace FarClaim.Core;

internal sealed class ShipGrid
{
    private const int Cell = 64;
    internal const int Side = 69;
    private const float GridOrigin = -Side * Cell * 0.5f;
    private const float GridInverse = 1f / Cell;
    private const int CellCount = Side * Side;
    private struct GridCellData { public int Stamp, Start, End, Cursor, Banners; }
    private readonly GridCellData[] cells = new GridCellData[CellCount];
    private readonly int[] usedCells = new int[Campaign.MaximumShips];
    private readonly int[] items = new int[Campaign.MaximumShips];
    private readonly Ship[] gridShips = new Ship[Campaign.MaximumShips];
    private readonly float[] gridX = new float[Campaign.MaximumShips];
    private readonly float[] gridY = new float[Campaign.MaximumShips];
    private readonly float[] gridRadius = new float[Campaign.MaximumShips];
    private readonly float[] gridRadiusSq = new float[Campaign.MaximumShips];
    private readonly int[] gridBanner = new int[Campaign.MaximumShips];
    private readonly int[] gridId = new int[Campaign.MaximumShips];
    private readonly int[] gridCell = new int[Campaign.MaximumShips];
    private int generation;
    private int usedCount;
    private int count;
    internal static int CellAt(float coordinate)
    {
        var cell = (int)((coordinate - GridOrigin) * GridInverse);
        return cell < 0 ? 0 : cell >= Side ? Side - 1 : cell;
    }

    public void Build(List<Ship> active)
    {
        if (++generation == 0)
        {
            Array.Clear(cells);
            generation = 1;
        }
        var gen = generation;
        count = active.Count;
        usedCount = 0;
        for (var i = 0; i < count; i++)
        {
            var ship = active[i];
            var position = ship.Position;
            gridShips[i] = ship;
            gridX[i] = position.X;
            gridY[i] = position.Y;
            var radius = Campaign.ShipRadius(ship);
            gridRadius[i] = radius;
            gridRadiusSq[i] = radius * radius;
            gridBanner[i] = (int)ship.Banner;
            gridId[i] = ship.Id.Value;
            var cellId = CellAt(position.Y) * Side + CellAt(position.X);
            gridCell[i] = cellId;
            ref var cell = ref cells[cellId];
            if (cell.Stamp != gen)
            {
                cell.Stamp = gen;
                cell.Start = 0;
                cell.Banners = 0;
                usedCells[usedCount++] = cellId;
            }
            cell.Banners |= 1 << gridBanner[i];
            cell.Start++;
        }
        var total = 0;
        for (var u = 0; u < usedCount; u++)
        {
            ref var cell = ref cells[usedCells[u]];
            var entries = cell.Start;
            cell.Start = total;
            cell.Cursor = total;
            total += entries;
            cell.End = total;
        }
        for (var i = 0; i < count; i++)
        {
            ref var cell = ref cells[gridCell[i]];
            items[cell.Cursor++] = i;
        }
    }

    internal int OccupiedCount => usedCount;
    internal int OccupiedCell(int index) => usedCells[index];
    internal bool CellOccupied(int cell) => cells[cell].Stamp == generation && cells[cell].End > cells[cell].Start;
    internal int CellStart(int cell) => cells[cell].Start;
    internal int CellEnd(int cell) => cells[cell].End;
    internal int ItemAt(int slot) => items[slot];
    internal Ship ShipAtIndex(int index) => gridShips[index];

    internal void GatherInRange(Vector2 center, float range, List<Ship> results)
    {
        results.Clear();
        if (range <= 0f || count <= 1) return;
        var rangeSq = range * range;
        var minX = CellAt(center.X - range);
        var maxX = CellAt(center.X + range);
        var minY = CellAt(center.Y - range);
        var maxY = CellAt(center.Y + range);
        var gen = generation;
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            ref readonly var cell = ref cells[y * Side + x];
            if (cell.Stamp != gen) continue;
            var end = cell.End;
            for (var k = cell.Start; k < end; k++)
            {
                var index = items[k];
                var ship = gridShips[index];
                if (!ship.Alive || ship.Docked) continue;
                var dx = gridX[index] - center.X;
                var dy = gridY[index] - center.Y;
                if (dx * dx + dy * dy <= rangeSq)
                    results.Add(ship);
            }
        }
    }

    internal void GatherHostilePairs(Ship ship, Vector2 center, float range, List<Ship> results)
    {
        results.Clear();
        if (range <= 0f || count <= 1) return;
        var rangeSq = range * range;
        var minX = CellAt(center.X - range);
        var maxX = CellAt(center.X + range);
        var minY = CellAt(center.Y - range);
        var maxY = CellAt(center.Y + range);
        var gen = generation;
        var selfId = ship.Id.Value;
        var selfBanner = (int)ship.Banner;
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            ref readonly var cell = ref cells[y * Side + x];
            if (cell.Stamp != gen) continue;
            var end = cell.End;
            for (var k = cell.Start; k < end; k++)
            {
                var index = items[k];
                if (gridId[index] <= selfId || gridBanner[index] == selfBanner) continue;
                var other = gridShips[index];
                if (!other.Alive || other.Docked) continue;
                var dx = gridX[index] - center.X;
                var dy = gridY[index] - center.Y;
                if (dx * dx + dy * dy <= rangeSq)
                    results.Add(other);
            }
        }
    }

    internal bool TrySweepHit(
        int collisionMask,
        Banner shotBanner,
        long ownerId,
        Vector2 from,
        Vector2 to,
        float maxTargetRadius,
        out Ship? hit,
        out Vector2 impactPoint,
        out float coreFactor)
    {
        hit = null;
        impactPoint = to;
        coreFactor = 1f;
        var delta = to - from;
        var a = delta.LengthSquared();
        var minX = CellAt(MathF.Min(from.X, to.X) - maxTargetRadius);
        var maxX = CellAt(MathF.Max(from.X, to.X) + maxTargetRadius);
        var minY = CellAt(MathF.Min(from.Y, to.Y) - maxTargetRadius);
        var maxY = CellAt(MathF.Max(from.Y, to.Y) + maxTargetRadius);
        var bestT = float.PositiveInfinity;
        var gen = generation;
        var shotBannerValue = (int)shotBanner;

        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            ref readonly var cell = ref cells[y * Side + x];
            if (cell.Stamp != gen || (cell.Banners & collisionMask) == 0) continue;
            var end = cell.End;
            for (var k = cell.Start; k < end; k++)
            {
                var index = items[k];
                if (gridId[index] == ownerId) continue;
                var banner = gridBanner[index];
                if (shotBannerValue == banner || (collisionMask & (1 << banner)) == 0) continue;
                var candidate = gridShips[index];
                if (!candidate.Alive || candidate.Docked) continue;
                var radius = gridRadius[index];
                var rSq = gridRadiusSq[index];
                var fx = from.X - gridX[index];
                var fy = from.Y - gridY[index];
                var c = fx * fx + fy * fy - rSq;
                float t;
                if (c <= 0f)
                {
                    t = 0f;
                }
                else
                {
                    if (a <= 1e-6f) continue;
                    var b = fx * delta.X + fy * delta.Y;
                    if (b >= 0f) continue;
                    var disc = b * b - a * c;
                    if (disc < 0f) continue;
                    t = (-b - MathF.Sqrt(disc)) / a;
                    if (t < 0f || t > 1f) continue;
                }

                if (t >= bestT) continue;
                bestT = t;
                hit = candidate;
                impactPoint = from + delta * t;
                var u = a > 1e-6f ? Math.Clamp(-(fx * delta.X + fy * delta.Y) / a, 0f, 1f) : 0f;
                var px = from.X + delta.X * u - gridX[index];
                var py = from.Y + delta.Y * u - gridY[index];
                var perpSq = px * px + py * py;
                var centrality = MathF.Sqrt(Math.Clamp(1f - perpSq / MathF.Max(1f, rSq), 0f, 1f));
                coreFactor = 0.85f + 0.25f * centrality;
            }
        }
        return hit is not null;
    }
}

public sealed partial class Campaign
{
    // Preserve the grid's row, column and insertion order for tie-breaking and separation.
    // Cell membership stays fixed for one pass, but later pilots see earlier pilots' moves.
    private sealed class SensorGrid
    {
        private const int Side = ShipGrid.Side;
        private static int CellAt(float value) => ShipGrid.CellAt(value);
        private readonly int[] offsets = new int[Side * Side + 1];
        private int[] slots = new int[MaximumShips];
        public Ship[] Ships = new Ship[MaximumShips];
        public float[] PosX = new float[MaximumShips];
        public float[] PosY = new float[MaximumShips];
        public float[] Radius = new float[MaximumShips];
        public float[] Vulnerability = new float[MaximumShips];
        public int[] Banners = new int[MaximumShips];
        public int[] Hulls = new int[MaximumShips];
        public int[] Duties = new int[MaximumShips];
        public int[] TargetBits = new int[MaximumShips];
        public int[] Flags = new int[MaximumShips];
        public int[] Ids = new int[MaximumShips];
        private int count;
        public int Count => count;

        public int RowStart(int y, int minX) => offsets[y * Side + minX];
        public int RowEnd(int y, int maxX) => offsets[y * Side + maxX + 1];
        public void Clear() => count = 0;

        public void Build(Campaign game, List<Ship> active, SectorId sector,
            float[] fineX, float[] fineY, float[] fineRadius)
        {
            if (active.Count > slots.Length)
            {
                var size = Math.Max(active.Count, slots.Length * 2);
                Array.Resize(ref slots, size);
                Array.Resize(ref Ships, size);
                Array.Resize(ref PosX, size);
                Array.Resize(ref PosY, size);
                Array.Resize(ref Radius, size);
                Array.Resize(ref Vulnerability, size);
                Array.Resize(ref Banners, size);
                Array.Resize(ref Hulls, size);
                Array.Resize(ref Duties, size);
                Array.Resize(ref Flags, size);
                Array.Resize(ref TargetBits, size);
                Array.Resize(ref Ids, size);
            }
            Array.Fill(slots, -1, 0, active.Count);
            offsets.AsSpan().Clear();
            var live = 0;
            for (var i = 0; i < active.Count; i++)
            {
                var ship = active[i];
                if (ship.Docked) continue;
                var cell = CellAt(fineY[i]) * Side + CellAt(fineX[i]);
                slots[i] = cell;
                offsets[cell]++;
                live++;
            }
            count = live;
            for (var i = 1; i < offsets.Length; i++) offsets[i] += offsets[i - 1];
            for (var i = active.Count - 1; i >= 0; i--)
                if (slots[i] >= 0) slots[i] = --offsets[slots[i]];
            for (var i = 0; i < active.Count; i++)
            {
                var slot = slots[i];
                if (slot < 0) continue;
                var ship = active[i];
                Ships[slot] = ship;
                PosX[slot] = fineX[i];
                PosY[slot] = fineY[i];
                Radius[slot] = fineRadius[i];
                Vulnerability[slot] = (ship.Shield == 0 ? 1.28f : 1f) + (1f - TacticalRuntime.HullRatio(ship)) * 0.25f;
                Banners[slot] = (int)ship.Banner;
                Hulls[slot] = (int)ship.Hull;
                Duties[slot] = (int)ship.Order.Duty;
                Flags[slot] = (game.Protects(ship, sector) ? 1 : 0) | (ship.Order.IsCombat() ? 2 : 0) |
                    (ship.HitPoints > 0 ? 4 : 0) | (ship.Docked ? 8 : 0);
                Ids[slot] = ship.Id.Value;
                TargetBits[slot] = (Flags[slot] & 12) == 4 ? 1 << Banners[slot] : 0;
            }
        }

        public void Refresh(Campaign game, int index, Ship ship, SectorId sector)
        {
            var slot = slots[index];
            var pos = ship.Position;
            PosX[slot] = pos.X;
            PosY[slot] = pos.Y;
            Vulnerability[slot] = (ship.Shield == 0 ? 1.28f : 1f) + (1f - TacticalRuntime.HullRatio(ship)) * 0.25f;
            var flags = Flags[slot];
            Flags[slot] = (flags & 3) | (ship.HitPoints > 0 ? 4 : 0) | (ship.Docked ? 8 : 0);
            TargetBits[slot] = (Flags[slot] & 12) == 4 ? 1 << Banners[slot] : 0;
        }

        internal bool HasFriendlyInLineOfFire(Banner banner, long shooterId, Vector2 origin, Vector2 direction, float maxRange)
        {
            if (maxRange <= 1f) return false;
            var end = origin + direction * maxRange;
            const float maxRadius = 43f;
            var minX = CellAt(MathF.Min(origin.X, end.X) - maxRadius);
            var maxX = CellAt(MathF.Max(origin.X, end.X) + maxRadius);
            var minY = CellAt(MathF.Min(origin.Y, end.Y) - maxRadius);
            var maxY = CellAt(MathF.Max(origin.Y, end.Y) + maxRadius);
            var bannerValue = (int)banner;
            for (var y = minY; y <= maxY; y++)
            {
                var start = RowStart(y, minX);
                var finish = RowEnd(y, maxX);
                for (var k = start; k < finish; k++)
                {
                    var flags = Flags[k];
                    if ((flags & 4) == 0 || (flags & 8) != 0 || Banners[k] != bannerValue || Ids[k] == shooterId) continue;
                    var toCandidate = new Vector2(PosX[k], PosY[k]) - origin;
                    var along = Vector2.Dot(toCandidate, direction);
                    if (along <= 0f || along >= maxRange) continue;
                    var perpSq = toCandidate.LengthSquared() - along * along;
                    var clearance = Radius[k] * 0.92f;
                    if (perpSq < clearance * clearance) return true;
                }
            }
            return false;
        }
    }

    private readonly TacticalRuntime tacticalRuntime = new();
    private readonly bool[] deferredShotLive = new bool[ShotLimit];
    private bool activeHasPointDefence;
    private int deferredShotRemovals;
    private const int TargetRefreshTicks = 36;
    private readonly Ship[] scoreShips = new Ship[MaximumShips];
    private readonly float[] scoreDx = new float[MaximumShips];
    private readonly float[] scoreDy = new float[MaximumShips];
    private readonly float[] scoreDistSq = new float[MaximumShips];
    private readonly float[] scoreVuln = new float[MaximumShips];
    private readonly float[] scoreMatchup = new float[MaximumShips];
    // Both the vector and scalar scoring paths share the same roster as ScoreTarget.
    private static readonly float[] StandardMatchups = Matchups(Module.Coilgun);
    private static readonly float[] LanceMatchups = Matchups(Module.ArcLance);
    private static readonly float[] ScatterMatchups = Matchups(Module.Scattergun);

    private static float[] Matchups(Module gun) =>
        Array.ConvertAll(Catalog.Hulls, hull => TacticalRuntime.WeaponHullMatchup(gun, hull));

    private bool Protects(Ship ship, SectorId sector) => ship.Withdrawal is null && ship.Order.IsCombat() &&
        (ship.Order.Ward is { } ward ? Find(ward) is { Alive: true, TransitSeconds: 0 } protectee && protectee.Sector == sector :
            ship.Order.Source == sector || ship.Order.Duty != Duty.Assault && ship.Order.Destination == sector);

    private bool IsProtector(Ship ship, bool contactProtector, SectorId sector) =>
        contactProtector || ship.Order.Ward is not null && Protects(ship, sector);

    private static float TacticalHeatLimit(Ship enemy, float enemyDist, TacticalRuntime.WeaponEnvelope weapon)
    {
        if (enemy.Shield == 0 && enemyDist < weapon.PreferredRange * 1.1f)
            return TacticalRuntime.KillShotHeatCeiling;
        if (enemyDist > weapon.PreferredRange * 1.25f)
            return TacticalRuntime.ConservativeHeatCeiling;
        return TacticalRuntime.StandardHeatCeiling;
    }

    // Abstract combat uses the same gun output the local Fire path applies:
    // overheating scales output, a burned-out module contributes nothing and
    // high heat stretches the firing cycle instead of leaving remote damage flat.
    internal static float Firepower(Ship ship)
    {
        var output = OverheatOutputMultiplier(ship, Slot.Gun);
        if (output <= 0f) return 0f;
        var heatLoad = MathF.Max(0f, (ship.Heat - TacticalRuntime.ThermalLagStart) /
            (100f - TacticalRuntime.ThermalLagStart));
        var cooldownScale = 1f / (1f + TacticalRuntime.MaxThermalCooldownPenalty * heatLoad);
        return (Catalog.Part(ship.Fit.Gun).Rating + Catalog.Ship(ship.Hull).GunScale) * output * cooldownScale;
    }
    internal const float MaximumShipRadius = 43;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static float HullRadius(Hull hull) => hull switch
    {
        Hull.Capital => MaximumShipRadius, Hull.Frigate => 33, Hull.Hauler or Hull.Lighter => 27, _ => 20
    };
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static float ShipRadius(Ship ship) => HullRadius(ship.Hull);


    private bool HasFriendlyInLineOfFire(List<Ship> active, Banner banner, long shooterId, Vector2 origin, Vector2 direction, float maxRange)
    {
        if (maxRange <= 1f) return false;
        var end = origin + direction * maxRange;
        if (fineBuiltTick != State.Tick || fineActive is null)
        {
            for (var i = 0; i < active.Count; i++)
            {
                var candidate = active[i];
                if (!candidate.Alive || candidate.Docked || candidate.Banner != banner || candidate.Id.Value == shooterId) continue;
                var toCandidate = candidate.Position - origin;
                var along = Vector2.Dot(toCandidate, direction);
                if (along <= 0f || along >= maxRange) continue;
                var perpSq = toCandidate.LengthSquared() - along * along;
                var clearance = ShipRadius(candidate) * 0.92f;
                if (perpSq < clearance * clearance) return true;
            }
            return false;
        }
        // Fine grid holds pre-move centres; pad by clearance plus the largest per-tick displacement.
        const float padding = 43f * 0.92f + 6f;
        var minX = FineCellAt(MathF.Min(origin.X, end.X) - padding);
        var maxX = FineCellAt(MathF.Max(origin.X, end.X) + padding);
        var minY = FineCellAt(MathF.Min(origin.Y, end.Y) - padding);
        var maxY = FineCellAt(MathF.Max(origin.Y, end.Y) + padding);
        var generation = fineGeneration;
        var bannerValue = (int)banner;
        var candidates = fineActive;
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            ref readonly var data = ref fineCells[y * FineStride + x];
            if (data.Stamp != generation) continue;
            var finish = data.End;
            for (var k = data.Start; k < finish; k++)
            {
                var index = fineItems[k];
                if (fineBanner[index] != bannerValue || fineId[index] == shooterId) continue;
                var dx = fineX[index] - origin.X;
                var dy = fineY[index] - origin.Y;
                var along = dx * direction.X + dy * direction.Y;
                if (along <= 0f || along >= maxRange) continue;
                var perpSq = dx * dx + dy * dy - along * along;
                var clearance = fineRadius[index] * 0.92f;
                if (perpSq < clearance * clearance) return true;
            }
        }
        return false;
    }

    private void UpdateTactical(Sector sector, Ship flagship)
    {
        var dt = MathF.Max(0.001f, StepTime);
        active.Clear();
        var needsSensors = false;
        activeHasPointDefence = false;
        foreach (var ship in State.Ships)
        {
            if (ship.Fault != Subsystem.None) TickFault(ship);
            if (!ship.Alive || ship.Sector != sector.Id || ship.TransitSeconds != 0) continue;
            active.Add(ship);
            if (!needsSensors && ship.Id != flagship.Id && !ship.Docked) needsSensors = true;
            if (!activeHasPointDefence && ship.HasPointDefenceRig) activeHasPointDefence = true;
        }

        contactPairCount = 0;
        if (active.Count > 1) BuildFineSeparationGrid(active, sector.Id);
        var fullEvalTick = State.Tick == 1 || State.Tick % TargetRefreshTicks == 0;
        var gridReady = false;
        // Docked crews still cool down and shots still advance when nobody is scanning.
        if (fullEvalTick && needsSensors)
        {
            grid.Build(this, active, sector.Id, fineX, fineY, fineRadius);
            gridReady = true;
        }
        else grid.Clear();
        Span<int> warMasks = stackalloc int[4];
        for (var a = 0; a < 4; a++)
        {
            var mask = 0;
            for (var b = 0; b < 4; b++)
                if (Between((Banner)a, (Banner)b) == Relation.War) mask |= 1 << b;
            warMasks[a] = mask;
        }
        var wingActive = State.WingCommand is not null;
        for (var index = 0; index < active.Count; index++)
        {
            var ship = active[index];
            if (ship.Id == flagship.Id) continue;
            if (ship.FireCooldown > 0) ship.FireCooldown--;
            if (ship.AuxiliaryCooldown > 0) ship.AuxiliaryCooldown--;
            if (ship.Docked)
            {
                Cool(ship, TacticalRuntime.DockedCoolingRate);
                ship.ActiveTicks++;
                continue;
            }

            ref readonly var fit = ref ship.FitRef;
            ref var shipPosition = ref ship.PositionRef;
            ref var shipVelocity = ref ship.VelocityRef;
            var shipOrder = ship.Order;
            var hullRatio = fineHullRatio[index];
            var mass = fineMass[index];
            var maxSpeed = fineMaxSpeed[index];
            var shipDuty = shipOrder.Duty;
            var shipBanner = ship.Banner;
            var isNonCombatant = shipDuty is Duty.Haul or Duty.Mine;
            var isEscortWithoutWard = shipDuty == Duty.Escort && shipOrder.Ward is null;
            var gun = fit.Gun;
            var weapon = fineWeapon[index];
            var center = shipPosition;
            var myRadius = fineRadius[index];
            var separation = Vector2.Zero;
            var friendlyCombatNearby = 0;
            var hostileCombatNearby = 0;
            Ship? enemy = null;
            Ship? nearestFriendlyProtector = null;
            Ship? escortWard = null;
            var focus = shipBanner == Banner.Freehold ? GetFocusTarget(sector.Id) : null;
            var patrolFriendly = shipDuty == Duty.Patrol && sector.Port is { } patrolPort && patrolPort.Owner == shipBanner;
            var doctrine = ship.Doctrine;
            var simpleScore = doctrine == TargetingDoctrine.Balanced && !isEscortWithoutWard &&
                !(shipDuty == Duty.Patrol && patrolFriendly) && focus is null && shipDuty != Duty.Escort && !isNonCombatant;
            var cachedTarget = ship.CachedTarget;
            var missingTarget = false;
            if (cachedTarget is null && ship.CachedTargetId > 0)
            {
                cachedTarget = ship.CachedTarget = Find(new ShipId(ship.CachedTargetId));
                if (cachedTarget is null) missingTarget = true;
            }
            var useCache = simpleScore && State.WingCommand is null && !fullEvalTick && ship.CachedTargetTick > 0 &&
                !missingTarget && (cachedTarget is null ||
                cachedTarget is { Alive: true, Docked: false, TransitSeconds: 0 } && cachedTarget.Sector == sector.Id &&
                (warMasks[(int)shipBanner] & (1 << (int)cachedTarget.Banner)) != 0);
            if (useCache)
            {
                enemy = cachedTarget;
                friendlyCombatNearby = enemy is null ? 0 : ship.CachedFriendlyNearby;
                hostileCombatNearby = enemy is null ? 0 : ship.CachedHostileNearby;
                separation = new Vector2(separationX[index], separationY[index]);
            }
            else
            {
                var sensorRange = shipDuty is Duty.Assault or Duty.Patrol ? 860f : shipDuty == Duty.Escort ? 760f : 480f;
                if (ship.Hull == Hull.Capital) sensorRange += 120f;
                if (ship.Fault == Subsystem.Sensors || ship.Wear is not null) sensorRange *= MathF.Max(.5f, SubsystemOutput(ship, Subsystem.Sensors));
                var rangeSq = sensorRange * sensorRange;
                var enemies = warMasks[(int)shipBanner];
                var minX = ShipGrid.CellAt(center.X - sensorRange);
                var maxX = ShipGrid.CellAt(center.X + sensorRange);
                var minY = ShipGrid.CellAt(center.Y - sensorRange);
                var maxY = ShipGrid.CellAt(center.Y + sensorRange);
                var scorePreferredRange = MathF.Max(120f, weapon.PreferredRange);
                var scoreMaxFireRange = weapon.MaxFireRange;
                var matchups = gun switch
                {
                    Module.ArcLance => LanceMatchups,
                    Module.Scattergun => ScatterMatchups,
                    _ => StandardMatchups
                };
                var nose = ship.Forward;
                if (!gridReady)
                {
                    grid.Build(this, active, sector.Id, fineX, fineY, fineRadius);
                    gridReady = true;
                }
                if (simpleScore)
                {
                    separation = new Vector2(separationX[index], separationY[index]);
                    var oneVector = Vector128.Create(1f);
                    var zeroVector = Vector128<float>.Zero;
                    var boreBaseVector = Vector128.Create(0.78f);
                    var boreScaleVector = Vector128.Create(0.34f);
                    var prefVector = Vector128.Create(scorePreferredRange);
                    var maxRangeVector = Vector128.Create(scoreMaxFireRange);
                    var inRangeVector = Vector128.Create(1.22f);
                    var outRangeVector = Vector128.Create(0.85f);
                    var centerXVector = Vector128.Create(center.X);
                    var centerYVector = Vector128.Create(center.Y);
                    var noseXVector = Vector128.Create(nose.X);
                    var noseYVector = Vector128.Create(nose.Y);
                    var rangeSqVector = Vector128.Create(rangeSq);
                    var selfId = ship.Id.Value;
                    var bestNum = 0f;
                    var bestDen = 1f;
                    var friendsMask = Vector128.Create(1 << (int)shipBanner);
                    var enemiesMask = Vector128.Create(enemies);
                    var selfVector = Vector128.Create(selfId);
                    var total = grid.Count;
                    var k = 0;
                    for (; k + 4 <= total; k += 4)
                    {
                        var dxv = Vector128.Subtract(Vector128.LoadUnsafe(ref grid.PosX[k]), centerXVector);
                        var dyv = Vector128.Subtract(Vector128.LoadUnsafe(ref grid.PosY[k]), centerYVector);
                        var dv = Vector128.Add(Vector128.Multiply(dxv, dxv), Vector128.Multiply(dyv, dyv));
                        var inMask = Vector128.LessThanOrEqual(dv, rangeSqVector).ExtractMostSignificantBits();
                        if (inMask == 0) continue;
                        // Count protectors even when no target can improve the current score.
                        var targets = Vector128.LoadUnsafe(ref grid.TargetBits[k]);
                        var friends = Vector128.Equals(targets, friendsMask);
                        var hostile = Vector128.GreaterThan(targets & enemiesMask, Vector128<int>.Zero);
                        var protects = Vector128.LoadUnsafe(ref grid.Flags[k]) << 31;
                        var self = Vector128.Equals(Vector128.LoadUnsafe(ref grid.Ids[k]), selfVector);
                        var nearby = inMask & (protects & ~self).ExtractMostSignificantBits();
                        friendlyCombatNearby += BitOperations.PopCount(nearby & friends.ExtractMostSignificantBits());
                        hostileCombatNearby += BitOperations.PopCount(nearby & hostile.ExtractMostSignificantBits());
                        inMask &= hostile.ExtractMostSignificantBits();
                        if (inMask == 0) continue;
                        var tv = Vector128.Sqrt(Vector128.Max(oneVector, dv));
                        var qv = Vector128.Add(Vector128.Multiply(noseXVector, dxv), Vector128.Multiply(noseYVector, dyv));
                        var borev = Vector128.Add(Vector128.Multiply(boreBaseVector, tv),
                            Vector128.Multiply(boreScaleVector, Vector128.Max(zeroVector, qv)));
                        var rfv = Vector128.ConditionalSelect(Vector128.LessThanOrEqual(tv, maxRangeVector), inRangeVector, outRangeVector);
                        var vm = Vector128.Create(
                            matchups[grid.Hulls[k]],
                            matchups[grid.Hulls[k + 1]],
                            matchups[grid.Hulls[k + 2]],
                            matchups[grid.Hulls[k + 3]]);
                        var vv = Vector128.LoadUnsafe(ref grid.Vulnerability[k]);
                        var candNumVec = Vector128.Multiply(Vector128.Multiply(Vector128.Multiply(vv, vm), rfv), borev);
                        var candDenVec = Vector128.Multiply(tv, Vector128.Add(prefVector, tv));
                        // Resolve the surviving candidates in grid order, preserving first-on-tie.
                        var mask = inMask & Vector128.GreaterThan(candNumVec * Vector128.Create(bestDen),
                            candDenVec * Vector128.Create(bestNum)).ExtractMostSignificantBits();
                        while (mask != 0)
                        {
                            var lane = System.Numerics.BitOperations.TrailingZeroCount(mask);
                            mask &= mask - 1;
                            var slot = k + lane;
                            var candNum = candNumVec.GetElement(lane);
                            var candDen = candDenVec.GetElement(lane);
                            if (candNum * bestDen > bestNum * candDen)
                            {
                                bestNum = candNum;
                                bestDen = candDen;
                                enemy = grid.Ships[slot];
                            }
                        }
                    }
                    for (; k < total; k++)
                    {
                        var delta = new Vector2(grid.PosX[k] - center.X, grid.PosY[k] - center.Y);
                        var distSq = delta.LengthSquared();
                        if (!(distSq <= rangeSq)) continue;
                        var flags = grid.Flags[k];
                        if (grid.Ids[k] == selfId || (flags & 4) == 0 || (flags & 8) != 0) continue;
                        var banner = grid.Banners[k];
                        if (banner == (int)shipBanner)
                        {
                            if ((flags & 1) != 0) friendlyCombatNearby++;
                            continue;
                        }
                        if ((enemies & (1 << banner)) == 0) continue;
                        if ((flags & 1) != 0) hostileCombatNearby++;
                        var t = MathF.Sqrt(MathF.Max(1f, distSq));
                        var q = nose.X * delta.X + nose.Y * delta.Y;
                        var boreTimesDist = 0.78f * t + 0.34f * MathF.Max(0f, q);
                        var rangeFactor = t <= scoreMaxFireRange ? 1.22f : 0.85f;
                        var candNum = grid.Vulnerability[k] * matchups[grid.Hulls[k]] * rangeFactor * boreTimesDist;
                        var candDen = t * (scorePreferredRange + t);
                        if (candNum * bestDen > bestNum * candDen)
                        {
                            bestNum = candNum;
                            bestDen = candDen;
                            enemy = grid.Ships[k];
                        }
                    }
                    ship.CachedTarget = enemy;
                    ship.CachedTargetId = enemy?.Id.Value ?? 0;
                    ship.CachedFriendlyNearby = friendlyCombatNearby;
                    ship.CachedHostileNearby = hostileCombatNearby;
                    ship.CachedTargetTick = State.Tick;
                }
                else
                {
                    var bestEnemyScore = float.NegativeInfinity;
                    var nearestProtectorSq = float.PositiveInfinity;
                    escortWard = shipOrder.Ward is { } named && Find(named) is { Alive: true, TransitSeconds: 0 } ward &&
                        ward.Sector == sector.Id && CanWard(ship, ward) ? ward : null;
                    var bestWardScore = float.NegativeInfinity;
                    var maxAvoid = (myRadius + TacticalRuntime.MaxShipRadius) * TacticalRuntime.SeparationFactor;
                    var maxAvoidSq = maxAvoid * maxAvoid;
                    var targetWard = shipOrder.Ward is null ? flagship : escortWard;
                    for (var y = minY; y <= maxY; y++)
                    {
                        var slotStart = grid.RowStart(y, minX);
                        var slotEnd = grid.RowEnd(y, maxX);
                        for (var k = slotStart; k < slotEnd; k++)
                        {
                            var flags = grid.Flags[k];
                            var pos = new Vector2(grid.PosX[k], grid.PosY[k]);
                            var delta = pos - center;
                            var distSq = delta.LengthSquared();
                            if (!(distSq <= rangeSq)) continue;
                            var idv = grid.Ids[k];
                            if (idv == ship.Id.Value || (flags & 4) == 0 || (flags & 8) != 0) continue;
                            if (distSq < maxAvoidSq)
                            {
                                var combinedRadius = myRadius + grid.Radius[k];
                                var avoidDist = combinedRadius * TacticalRuntime.SeparationFactor;
                                if (distSq < avoidDist * avoidDist)
                                {
                                    var dist = MathF.Sqrt(MathF.Max(1f, distSq));
                                    var pushDir = distSq > 1e-4f
                                        ? -delta / dist
                                        : Unit(TacticalRuntime.Hash01(ship.Id.Value, idv, 17) * MathF.PI * 2f);
                                    var urgency = 1f - dist / avoidDist;
                                    var weight = grid.Banners[k] == (int)shipBanner ? 1.15f : 0.75f;
                                    separation += pushDir * (urgency * urgency * maxSpeed * TacticalRuntime.SeparationGain * weight);
                                }
                            }
                            var banner = grid.Banners[k];
                            if (banner == (int)shipBanner)
                            {
                                if ((flags & 1) != 0)
                                {
                                    if (!isNonCombatant) friendlyCombatNearby++;
                                    else if (distSq < nearestProtectorSq)
                                    {
                                        nearestProtectorSq = distSq;
                                        nearestFriendlyProtector = grid.Ships[k];
                                    }
                                }
                                if (isEscortWithoutWard)
                                {
                                    var hullValue = grid.Hulls[k];
                                    var dutyValue = grid.Duties[k];
                                    var wardPriority = idv == flagship.Id.Value ? 2.4f
                                        : dutyValue is (int)Duty.Haul or (int)Duty.Mine ? 1.8f
                                        : hullValue == (int)Hull.Capital ? 1.2f
                                        : 0f;
                                    if (wardPriority > 0f)
                                    {
                                        var wardScore = wardPriority - MathF.Sqrt(distSq) / 900f;
                                        if (wardScore > bestWardScore)
                                        {
                                            bestWardScore = wardScore;
                                            escortWard = grid.Ships[k];
                                        }
                                    }
                                }
                                continue;
                            }
                            if ((enemies & (1 << banner)) == 0) continue;
                            if ((flags & 1) != 0 && !isNonCombatant) hostileCombatNearby++;
                            var hull = (Hull)grid.Hulls[k];
                            var duty = (Duty)grid.Duties[k];
                            var matchup = matchups[(int)hull];
                            var targetDist = MathF.Sqrt(MathF.Max(1f, distSq));
                            var targetDir = delta / targetDist;
                            var distanceScore = 1f / (1f + targetDist / scorePreferredRange);
                            var boreAlignment = 0.78f + 0.34f * MathF.Max(0f, Vector2.Dot(nose, targetDir));
                            var roleBonus = 1f;
                            var contactShip = grid.Ships[k];
                            if (shipDuty == Duty.Escort)
                            {
                                if (targetWard is { Alive: true, Docked: false } &&
                                    Vector2.DistanceSquared(pos, targetWard.Position) < 420f * 420f)
                                    roleBonus *= 1.6f;
                                if (duty is Duty.Assault or Duty.Patrol) roleBonus *= 1.18f;
                            }
                            else if (shipDuty == Duty.Patrol && patrolFriendly)
                            {
                                if (pos.LengthSquared() < 650f * 650f) roleBonus *= 1.25f;
                                if (contactShip.Assault is { Interrupted: false }) roleBonus *= 1.5f;
                                else if (duty == Duty.Assault) roleBonus *= 1.20f;
                            }
                            var inRangeBonus = targetDist <= scoreMaxFireRange ? 1.22f : 0.85f;
                            var score = distanceScore * boreAlignment * grid.Vulnerability[k] * matchup * roleBonus * inRangeBonus;
                            var doctrinePriority = doctrine switch
                            {
                                TargetingDoctrine.ScreenEscorts when hull == Hull.Escort || duty == Duty.Escort => 1.8f,
                                TargetingDoctrine.FocusBatteries when duty == Duty.Assault || hull is Hull.Frigate or Hull.Capital => 1.8f,
                                TargetingDoctrine.ProtectHaulers when duty is Duty.Assault or Duty.Patrol => 1.7f,
                                TargetingDoctrine.HuntRaiders when (flags & 2) != 0 => 1.6f,
                                _ => 1f
                            };
                            score = score * doctrinePriority * (focus is not null && idv == focus.Value.Value ? 8f : 1f);
                            if (score > bestEnemyScore)
                            {
                                bestEnemyScore = score;
                                enemy = contactShip;
                            }
                        }
                    }
                }
            }
            if (wingActive) enemy = ApplyWingOrder(ship, enemy, weapon.MaxFireRange);

            if (sector.Port is not null && shipDuty != Duty.Haul)
            {
                var berthClear = BerthRadius * 1.25f + myRadius;
                var centerDistSq = shipPosition.LengthSquared();
                if (centerDistSq < berthClear * berthClear)
                {
                    var centerDist = MathF.Sqrt(MathF.Max(1f, centerDistSq));
                    var away = centerDistSq > 1e-4f ? shipPosition / centerDist : Vector2.UnitY;
                    separation += away * ((1f - centerDist / berthClear) * maxSpeed * 1.1f);
                }
            }

            var retreating = ship.Shield == 0 && ship.ShieldDelay > 0 && hullRatio < TacticalRuntime.RetreatHullThreshold;
            var desiredVelocity = Vector2.Zero;
            var desiredHeading = ship.Heading;
            var fireAllowed = false;
            var pursuing = false;
            var fleeing = false;

            if (ship.Withdrawal is { } withdrawal)
            {
                if (withdrawal.Phase == WithdrawalPhase.Approach && Linked(ship.Sector, withdrawal.Hop))
                {
                    var toGate = GatePosition(ship.Sector, withdrawal.Hop) - ship.Position;
                    var distance = toGate.Length();
                    if (distance > 52)
                    {
                        desiredHeading = Angle(toGate);
                        desiredVelocity = Vector2.Normalize(toGate) * Math.Min(maxSpeed, distance * 1.15f);
                    }
                }
            }
            else if (enemy is not null)
            {
                var toEnemy = enemy.Position - shipPosition;
                var enemyLenSq = toEnemy.X * toEnemy.X + toEnemy.Y * toEnemy.Y;
                float enemyDist;
                Vector2 enemyDir;
                if (enemyLenSq > 1f)
                {
                    var invDist = MathF.ReciprocalSqrtEstimate(enemyLenSq);
                    invDist *= 1.5f - 0.5f * enemyLenSq * invDist * invDist;
                    enemyDist = enemyLenSq * invDist;
                    enemyDir = toEnemy * invDist;
                }
                else
                {
                    enemyDist = 1f;
                    enemyDir = toEnemy;
                }
                var interceptVec = TacticalRuntime.SolveIntercept(ship, enemy, weapon.MuzzleSpeed, weapon.MaxFlightTime, myRadius);
                var aimAngle = Angle(interceptVec);
                var headingNow = ship.Heading;
                var aimDelta = aimAngle - headingNow;
                if (aimDelta > MathF.PI) aimDelta -= MathF.Tau;
                else if (aimDelta < -MathF.PI) aimDelta += MathF.Tau;
                var aimError = MathF.Abs(aimDelta);

                if (isNonCombatant)
                {
                    var fleeDir = -enemyDir;
                    if (sector.Port is { } port && port.Owner == ship.Banner)
                        fleeDir += TacticalRuntime.NormalizeOrZero(-shipPosition) * 0.65f;
                    else if (nearestFriendlyProtector is not null)
                        fleeDir += TacticalRuntime.NormalizeOrZero(nearestFriendlyProtector.Position - shipPosition) * 0.7f;
                    fleeDir = TacticalRuntime.NormalizeOrZero(fleeDir);
                    desiredVelocity = fleeDir * maxSpeed;
                    var defensiveShot = enemyDist < MathF.Min(weapon.MaxFireRange, 340f) && hullRatio > 0.45f;
                    desiredHeading = defensiveShot ? aimAngle : Angle(fleeDir);
                    fireAllowed = defensiveShot;
                    fleeing = !defensiveShot;
                }
                else
                {
                    var preferredRange = weapon.PreferredRange;
                    if (retreating) preferredRange = MathF.Min(weapon.MaxFireRange * 0.96f, preferredRange * 1.48f);
                    else if (hostileCombatNearby > friendlyCombatNearby + 1) preferredRange *= 1.18f;

                    var orbitSign = ((ship.Id.Value & 1) == 0 ? 1f : -1f);
                    var tangent = new Vector2(-enemyDir.Y * orbitSign, enemyDir.X * orbitSign);
                    var rangeError = enemyDist - preferredRange;
                    var radialBlend = rangeError / (MathF.Abs(rangeError) + weapon.RangeBand);
                    var maneuverDir = enemyDir * radialBlend + tangent * (1f - 0.55f * MathF.Abs(radialBlend));

                    if (retreating && sector.Port is { } friendlyPort && friendlyPort.Owner == ship.Banner)
                        maneuverDir += TacticalRuntime.NormalizeOrZero(-shipPosition) * 0.45f;

                    maneuverDir = TacticalRuntime.NormalizeOrZero(maneuverDir);
                    desiredVelocity = maneuverDir * maxSpeed;
                    var closingFromAfar = enemyDist > weapon.MaxFireRange * 1.28f;
                    desiredHeading = closingFromAfar ? Angle(maneuverDir) : aimAngle;
                    fireAllowed = true;
                    pursuing = !retreating && enemyDist > weapon.MaxFireRange * AiBoostPursuitReach;
                }

                if (fireAllowed && MountReady(ship) && enemyDist <= weapon.MaxFireRange)
                {
                    var heatLimit = TacticalHeatLimit(enemy, enemyDist, weapon);
                    var angularTargetSize = ShipRadius(enemy) * 1.1f / enemyDist;
                    var heatTightening = ship.Heat > 55f ? Math.Clamp(1f - (ship.Heat - 55f) * 0.012f, 0.58f, 1f) : 1f;
                    var fireTolerance = MathF.Max(0.045f, (weapon.AimTolerance + angularTargetSize * 0.55f) * heatTightening);

                    // A gimballed mount covers the residual aim error inside its cone, so the hull may open fire as
                    // soon as the lead point enters it rather than waiting for the nose to settle.
                    fireTolerance = MathF.Max(fireTolerance, Catalog.Gimbal(fit.Gun) * heatTightening);
                    if (ship.Heat < heatLimit && aimError < fireTolerance)
                    {
                        var muzzleDir = ship.Forward;
                        var spawn = shipPosition + muzzleDir * myRadius;
                        if (!HasFriendlyInLineOfFire(active, ship.Banner, ship.Id.Value, spawn, muzzleDir, MathF.Min(enemyDist, 260f)))
                        {
                            var gunCone = Catalog.Gimbal(gun);
                            var gimbalOffset = aimError <= gunCone ? aimDelta : 0f;
                            Fire(ship, enemy, mainGimbal: gimbalOffset);
                        }
                        else
                        {
                            var sideStep = new Vector2(-muzzleDir.Y, muzzleDir.X) * ((ship.Id.Value & 1) == 0 ? 1f : -1f);
                            separation += sideStep * (maxSpeed * 0.65f);
                        }
                    }
                }
            }
            else
            {
                var goal = WingOrderGoal(ship, flagship) ?? TacticalRuntime.OutOfCombatGoal(this, sector, ship, escortWard);
                var toGoal = goal - shipPosition;
                var goalDistSq = toGoal.LengthSquared();
                if (goalDistSq > 16f)
                {
                    var goalDist = MathF.Sqrt(goalDistSq);
                    var arrivalScale = Math.Clamp(goalDist / 90f, 0.28f, 1f);
                    desiredVelocity = (toGoal / goalDist) * (maxSpeed * arrivalScale);
                    desiredHeading = Angle(toGoal);
                }
                else if (ship.Order.Duty == Duty.Assault && sector.Port is { } hostilePort && Hostile(ship.Banner, hostilePort.Owner))
                {
                    desiredHeading = Angle(-shipPosition);
                }
            }

            if (wingActive && enemy is not null && ship.Withdrawal is null) desiredVelocity = WingHoldVelocity(ship, flagship, desiredVelocity, maxSpeed);

            var rimThreshold = Radius - TacticalRuntime.RimMargin;
            var posLenSq = shipPosition.LengthSquared();
            if (posLenSq > rimThreshold * rimThreshold)
            {
                var posLen = MathF.Sqrt(posLenSq);
                var inward = -shipPosition / posLen;
                var rimPressure = Math.Clamp((posLen - rimThreshold) / TacticalRuntime.RimMargin, 0f, 1.5f);
                desiredVelocity += inward * (maxSpeed * 0.85f * rimPressure);
            }

            var boosting = AiBoost(ship, desiredVelocity, pursuing, fleeing);
            if (boosting)
            {
                maxSpeed *= BoostSpeedScale;
                desiredVelocity *= BoostSpeedScale;
            }
            desiredVelocity += separation;
            var desiredSpeedSq = desiredVelocity.LengthSquared();
            if (desiredSpeedSq > maxSpeed * maxSpeed)
                desiredVelocity *= maxSpeed / MathF.Sqrt(desiredSpeedSq);

            var turnRate = TacticalRuntime.TurnRate(ship, mass, hullRatio);
            var maxTurn = turnRate * dt;
            if (maxTurn > MathF.PI) maxTurn = MathF.PI;
            var currentHeading = ship.Heading;
            var headingDiff = desiredHeading - currentHeading;
            if (headingDiff > MathF.PI) headingDiff -= MathF.Tau;
            else if (headingDiff < -MathF.PI) headingDiff += MathF.Tau;
            if (headingDiff > maxTurn) headingDiff = maxTurn;
            else if (headingDiff < -maxTurn) headingDiff = -maxTurn;
            var nextHeading = currentHeading + headingDiff;
            if (nextHeading > MathF.PI) nextHeading -= MathF.Tau;
            else if (nextHeading < -MathF.PI) nextHeading += MathF.Tau;
            ship.Heading = nextHeading;

            // The boosted speed cap already raises acceleration by BoostSpeedScale; the rest makes up the player's
            // 3x burst authority.
            var throttleRatio = TacticalRuntime.IntegrateFlight(ship, desiredVelocity, maxSpeed, dt,
                boosting ? BoostAuthorityScale / BoostSpeedScale : 1f);
            if (boosting) ship.DriveOutput = ship.DriveOutput with { Thrust = 1f, Boosting = true };
            var coolRate = TacticalRuntime.RadiatorCoolingRate(ship.Heat, throttleRatio);
            Cool(ship, coolRate);

            shipPosition += shipVelocity * StepTime;
            ship.ActiveTicks++;
            Constrain(ship);
            var rockCheck = HullFootprint.Shaped(ship) || rockGridDirty || rockGridSector != sector.Id.Value ||
                rockGridCount != sector.Rocks.Count;
            if (!rockCheck)
            {
                var rockMask = HullRadius(ship.Hull) <= 20f ? rockShipMaskSmall : rockShipMask;
                rockCheck = rockMask[MaskCellAt(shipPosition.Y) * MaskGridSide + MaskCellAt(shipPosition.X)] == rockMaskGeneration;
            }
            if (rockCheck) CollideRock(ship, sector, maskChecked: true);
            if (gridReady) grid.Refresh(this, index, ship, sector.Id);
        }

        if (State.Shots.Count > 0) boltGrid.Build(active);
        AdvanceShots(sector, warMasks);
        ResolveHullContacts();
    }

    private const int ShotLimit = 1024;
    private readonly record struct BoltProfile(int Cooldown, float Speed, int Lifetime);

    private static BoltProfile Bolts(Module gun) => gun switch
    {
        Module.ArcLance => new(34, 860, 82),
        Module.Scattergun => new(28, 670, 25),
        Module.PrismDriver => new(32, 600, 60),
        Module.StasisOrb => new(26, 470, 66),
        Module.ShieldLeech => new(29, 740, 35),
        _ => new(16, 670, 54)
    };

    private static bool MountReady(Ship ship) => ship.FireCooldown == 0 ||
        ship.HasAuxiliaryGun && ship.AuxiliaryCooldown == 0;

    private void Fire(Ship ship, Ship? target = null, float? bearing = null, float? mainGimbal = null)
    {
        // Gun overheat is a direct 1.45x output multiplier on projectile damage; a burned-out
        // gun yields 0 and suppresses the shot. Beam/drive/shield slots apply their own multipliers.
        ref readonly var fit = ref ship.FitRef;
        var output = OverheatOutputMultiplier(ship, Slot.Gun);
        var mount = SubsystemOutput(ship, Subsystem.Gun);
        if (output <= 0f || mount <= 0f) return;
        var heatLoad = MathF.Max(0f, (ship.Heat - TacticalRuntime.ThermalLagStart) / (100f - TacticalRuntime.ThermalLagStart));
        var delay = 1f + TacticalRuntime.MaxThermalCooldownPenalty * heatLoad;
        if (ship.FireCooldown == 0) FireMain(ship, target, output, delay / mount, heatLoad, bearing, mainGimbal);
        if (ship.AuxiliaryCooldown == 0 && fit.Frame.AuxiliaryGun is { } auxiliary && State.Shots.Count < ShotLimit)
        {
            ship.AuxiliaryCooldown = (int)MathF.Round(Bolts(auxiliary).Cooldown * delay / mount);
            FireAuxiliary(ship, auxiliary, ShipRadius(ship), output, target, bearing);
        }

    }

    private void FireMain(Ship ship, Ship? target, float output, float delay, float heatLoad, float? bearing, float? preparedGimbal = null)
    {
        ref readonly var fit = ref ship.FitRef;
        var gun = Catalog.Part(fit.Gun);
        var hullSpec = Catalog.Ship(ship.Hull);
        var profile = Bolts(fit.Gun);
        ship.FireCooldown = (int)MathF.Round(profile.Cooldown * delay);
        ship.Heat = Math.Min(100f, ship.Heat + gun.Heat * 0.39f);

        var rounds = fit.Gun == Module.Scattergun ? 3 : 1;
        var baseDamage = Math.Max(1, (int)MathF.Round((gun.Rating + hullSpec.GunScale / rounds) * output * CompanyGunMultiplier(ship)));
        var radius = ShipRadius(ship);
        var fired = 0;
        var gimbal = preparedGimbal ?? GimbalOffset(ship, target, fit.Gun, bearing);

        // GunScale already budgets the whole battery. Split each pellet's
        // integer damage exactly, including the remainder on low-power shots.
        var bank = Catalog.Mounts(ship);
        var lateral = new Vector2(-ship.Forward.Y, ship.Forward.X) * radius;
        for (var mount = 0; mount < bank.Guns && mount < baseDamage; mount++)
        for (var i = 0; i < rounds && State.Shots.Count < ShotLimit; i++)
        {
            var baseSpread = rounds == 3 ? (i - 1) * 0.095f : 0f;
            var bloomScale = fit.Gun == Module.ArcLance ? 0.012f : 0.026f;
            var bloom = heatLoad > 0f
                ? (TacticalRuntime.Hash01(ship.Id.Value, State.Tick, i + 1) * 2f - 1f) * bloomScale * heatLoad
                : 0f;
            var pelletSpeedScale = rounds == 3 ? (i == 1 ? 1.03f : 0.98f) : 1f;
            var jam = ship.EwarJamRemaining > 0f
                ? (TacticalRuntime.Hash01(ship.Id.Value, State.Tick, i + 71) * 2f - 1f) * 0.22f
                : 0f;
            var headingDelta = gimbal + baseSpread + bloom + jam;
            var heading = headingDelta == 0f ? ship.Forward : Unit(ship.Heading + headingDelta);
            var spawn = ship.Position + heading * radius + lateral * bank.GunOffset(mount);
            State.Shots.Add(new()
            {
                Owner = ship.Id,
                Emitter = fit.Gun,
                Banner = ship.Banner,
                Position = spawn,
                Velocity = heading * (profile.Speed * pelletSpeedScale) + ship.Velocity * 0.4f,
                Damage = baseDamage / bank.Guns + (mount < baseDamage % bank.Guns ? 1 : 0),
                TicksLeft = profile.Lifetime
            });
            Emit(NoticeKind.Shot, spawn, spawn + heading * 29, ship.Banner, source: ship.Id, emitter: fit.Gun);
            fired++;
        }

        if (fired > 0)
        {
            var mass = TacticalRuntime.EffectiveMass(ship);
            var impulse = fit.Gun switch
            {
                Module.ArcLance => 1850f,
                Module.Scattergun => 780f * fired / bank.Guns,
                _ => 920f
            };
            ship.Velocity -= ship.Forward * MathF.Min(TacticalRuntime.MaxRecoilDeltaV, impulse / mass);
        }
    }

    private void FireAuxiliary(Ship ship, Module auxiliary, float radius, float output, Ship? target, float? bearing)
    {
        var weapon = Catalog.Part(auxiliary);
        var profile = Bolts(auxiliary);
        var rounds = auxiliary == Module.Scattergun ? 3 : 1;
        var damage = Math.Max(1, (int)MathF.Round(weapon.Rating * ShipFrame.AuxiliaryOutput * output * CompanyGunMultiplier(ship)));
        var side = ship.FitRef.Frame.Layout.ServiceCell < HullLayout.Width ? -1f : 1f;
        var offset = new Vector2(-ship.Forward.Y, ship.Forward.X) * (0.65f * side * radius);
        if (State.Shots.Count >= ShotLimit) return;
        var gimbal = GimbalOffset(ship, target, auxiliary, bearing);
        for (var round = 0; round < rounds && State.Shots.Count < ShotLimit; round++)
        {
            var spread = rounds == 3 ? (round - 1) * 0.095f : 0f;
            var jam = ship.EwarJamRemaining > 0f
                ? (TacticalRuntime.Hash01(ship.Id.Value, State.Tick, round + 81) * 2f - 1f) * 0.22f
                : 0f;
            var aimDelta = gimbal + spread + jam;
            var aim = aimDelta == 0f ? ship.Forward : Unit(ship.Heading + aimDelta);
            var spawn = ship.Position + aim * radius + offset;
            State.Shots.Add(new()
            {
                Owner = ship.Id, Emitter = auxiliary, Banner = ship.Banner, Position = spawn,
                Velocity = aim * profile.Speed + ship.Velocity * 0.4f, Damage = damage, TicksLeft = profile.Lifetime
            });
            Emit(NoticeKind.Shot, spawn, spawn + aim * 29, ship.Banner, source: ship.Id, emitter: auxiliary, auxiliary: true);
        }
        ship.Heat = Math.Min(100f, ship.Heat + weapon.Heat * 0.39f);
    }

    // The parent retains the centre path. Both side paths start on the
    // following tick, with the same remaining lifetime and no extra damage.
    private void SplitPrism(Projectile shot)
    {
        if (shot.TicksLeft != Bolts(Module.PrismDriver).Lifetime - 12 ||
            State.Shots.Count - deferredShotRemovals > ShotLimit - 2 || shot.Damage < 3) return;
        var share = shot.Damage / 3;
        shot.Damage -= 2 * share;
        for (int side = -1; side <= 1; side += 2)
        {
            State.Shots.Add(new()
            {
                Owner = shot.Owner, Banner = shot.Banner, Emitter = shot.Emitter,
                Position = shot.Position, Damage = share, TicksLeft = shot.TicksLeft,
                Velocity = Unit(Angle(shot.Velocity) + side * .18f) * shot.Velocity.Length()
            });
        }
    }

    private static void Siphon(Ship? owner, Ship target, float shieldBefore)
    {
        if (owner is not { Alive: true, Docked: false } || owner.Sector != target.Sector ||
            owner.TransitSeconds > 0 || owner.Banner == target.Banner) return;
        var lost = Math.Max(0, shieldBefore - target.Shield);
        owner.Shield = Math.Min(owner.MaximumShield, owner.Shield + lost * .5f);
    }

    private void AdvanceShots(Sector sector, ReadOnlySpan<int> warMasks)
    {
        ArmPointDefence();
        var initialCount = State.Shots.Count;
        deferredShotRemovals = 0;
        for (var i = initialCount - 1; i >= 0; i--)
        {
            var shot = State.Shots[i];
            if (pointDefence.Count > 0 && InterceptShot(shot, i))
            {
                deferredShotLive[i] = false;
                deferredShotRemovals++;
                continue;
            }
            var next = shot.PositionRef + shot.VelocityRef * StepTime;
            // A pilot's round stops at the first foreign hull, even in peacetime.
            // Automated fire keeps its existing hostile-only targeting and collision rules.
            var enemies = warMasks[(int)shot.Banner];
            var found = boltGrid.TrySweepHit(
                    shot.Owner == State.Flagship ? ~0 : enemies,
                    shot.Banner,
                    shot.Owner.Value,
                    shot.PositionRef,
                    next,
                    TacticalRuntime.MaxShipRadius,
                    out var hit,
                    out var impactPoint,
                    out var coreFactor);
            var path = next - shot.PositionRef;
            var pathLenSq = path.LengthSquared();
            if (pathLenSq > 1e-8f &&
                (RockPathPossible(sector, shot.PositionRef, next) || CargoPathPossible(sector, shot.PositionRef, next)))
            {
                var pathLen = MathF.Sqrt(pathLenSq);
                var axis = path / pathLen;
                var range = found ? Vector2.Distance(shot.PositionRef, impactPoint) : pathLen;
                var rock = CastRocksActive(sector, shot.PositionRef, axis, range);
                if (StrikeCargo(sector, shot, axis, rock?.Distance ?? range))
                {
                    deferredShotLive[i] = false;
                    deferredShotRemovals++;
                    continue;
                }
                if (rock is { } contact)
                {
                    if (shot.Emitter == Module.StasisOrb)
                    {
                        var body = contact.Rock.Body ??= contact.Rock.Shape;
                        body.Velocity *= StasisRetention;
                        body.Spin *= StasisRetention;
                        Emit(NoticeKind.Hit, contact.Point, contact.Rock.Position, shot.Banner, contact.Rock.Material);
                        deferredShotLive[i] = false;
                        deferredShotRemovals++;
                        continue;
                    }
                    var width = shot.Emitter switch { Module.ArcLance => .095f, Module.Scattergun => 2.4f, _ => .8f };
                    ImpactRock(sector, contact, shot.Damage * .78f, width, shot.Banner);
                    deferredShotLive[i] = false;
                    deferredShotRemovals++;
                    continue;
                }
            }
            if (found && hit is not null)
            {
                deferredShotLive[i] = false;
                deferredShotRemovals++;
                if ((enemies & (1 << (int)hit.Banner)) == 0)
                {
                    Emit(NoticeKind.Hit, impactPoint, hit.Position, hit.Banner, source: shot.Owner,
                        impact: ImpactOutcome.Scrape, subject: hit.Id, emitter: shot.Emitter);
                    continue;
                }
                var energyFactor = shot.TicksLeft >= TacticalRuntime.FalloffTicks
                    ? 1f
                    : 0.74f + 0.26f * (shot.TicksLeft / (float)TacticalRuntime.FalloffTicks);
                var shotSpeed = MathF.Max(1f, shot.Velocity.Length());
                var shotDir = shot.Velocity / shotSpeed;
                var relVel = shot.Velocity - hit.Velocity;
                var kineticFactor = Math.Clamp(Vector2.Dot(relVel, shotDir) / shotSpeed, 0.88f, 1.15f);
                var effectiveDamage = Math.Max(1, (int)MathF.Round(shot.Damage * coreFactor * energyFactor * kineticFactor));

                var shieldFactor = hit.Shield >= effectiveDamage ? 0.48f : 1f;
                var knockback = MathF.Min(
                    TacticalRuntime.MaxImpactKnockback,
                    effectiveDamage * 110f * shieldFactor / TacticalRuntime.EffectiveMass(hit));
                if (shot.Emitter == Module.StasisOrb) hit.Velocity *= StasisRetention;
                else hit.Velocity += TacticalRuntime.NormalizeOrZero(relVel) * knockback;

                var shieldBefore = hit.Shield;
                var hullBefore = hit.HitPoints;
                Damage(hit, effectiveDamage, impactPoint, shot.Banner, IsPortFire(shot) ? null : shot.Owner,
                    type: WeaponDamageType(shot.Emitter), severity: ImpactSeverity(hit, impactPoint, relVel, shotSpeed),
                    travel: relVel);
                StrikeSubsystem(hit, hullBefore - hit.HitPoints, impactPoint);
                if (shot.Emitter == Module.ShieldLeech) Siphon(Find(shot.Owner), hit, shieldBefore);
                sector.LastBattle = State.Tick;
                // A rescue can clear the entire volley while Damage is resolving.
                if (State.Shots.Count <= deferredShotRemovals)
                {
                    State.Shots.Clear();
                    deferredShotRemovals = 0;
                    return;
                }
                continue;
            }

            shot.PositionRef = next;
            if (--shot.TicksLeft <= 0 || next.LengthSquared() > (Radius + 100) * (Radius + 100))
            {
                deferredShotLive[i] = false;
                deferredShotRemovals++;
            }
            else
            {
                deferredShotLive[i] = true;
                if (shot.Emitter == Module.PrismDriver) SplitPrism(shot);
            }
        }
        // With no gaps, even newly split projectiles are already in order.
        if (deferredShotRemovals == 0) return;
        var live = 0;
        for (var i = 0; i < initialCount; i++)
            if (deferredShotLive[i]) State.Shots[live++] = State.Shots[i];
        for (var i = initialCount; i < State.Shots.Count; i++)
            State.Shots[live++] = State.Shots[i];
        if (live < State.Shots.Count) State.Shots.RemoveRange(live, State.Shots.Count - live);
        deferredShotRemovals = 0;
    }

    private void Damage(Ship ship, int amount, Vector2 impact, Banner attacker, ShipId? source = null,
        ImpactOutcome contact = ImpactOutcome.None, bool allowEscort = true, DamageType type = DamageType.Kinetic,
        float severity = 0, Vector2 travel = default)
    {
        if (!ship.Alive || amount <= 0) return;
        if (allowEscort && IsWard(ship) && Hostile(ship.Banner, attacker)) amount -= ShareWardHit(ship, amount, attacker, source);
        var shieldMultiplier = DamageMultiplier(type, true);
        var hullMultiplier = DamageMultiplier(type, false);
        var previousShield = ship.Shield;
        var shieldDamage = Math.Max(1, (int)MathF.Round(amount * shieldMultiplier));
        var shield = Math.Min(previousShield, shieldDamage);
        ship.Shield = previousShield - shield;
        // Shield points are post-multiplier: carry only the raw remainder past a broken shield.
        var spillover = previousShield >= shieldDamage ? 0f : amount - previousShield / shieldMultiplier;

        int delay;
        if (previousShield > 0 && ship.Shield == 0)
        {
            delay = TacticalRuntime.ShieldCollapseDelay;
            if (ship.Assault is { Interrupted: false } committed)
                ship.Assault = committed with { DueAt = State.Tick + 2 * TicksPerSecond, Interrupted = true };
        }
        else if (previousShield > 0)
        {
            var fractionLost = Math.Clamp((float)shield / Math.Max(1, ship.MaximumShield), 0f, 1f);
            delay = TacticalRuntime.ShieldHoldBaseDelay + (int)MathF.Round(TacticalRuntime.ShieldHoldScaleDelay * fractionLost);
        }
        else
        {
            delay = TacticalRuntime.HullHitShieldDelay;
        }
        ship.ShieldDelay = Math.Max(ship.ShieldDelay, delay);

        var hullDamage = 0;
        if (spillover > 0)
        {
            var baseArmor = ship.Hull switch
            {
                Hull.Capital => 0.24f,
                Hull.Frigate => 0.15f,
                Hull.Hauler or Hull.Lighter => 0.10f,
                _ => 0.04f
            };
            var integrity = TacticalRuntime.HullRatio(ship);
            var effectiveArmor = baseArmor * (0.35f + 0.65f * integrity);
            hullDamage = Math.Max(1, (int)MathF.Round(spillover * hullMultiplier * (1f - effectiveArmor) * CompanyHullDamageFactor(ship)));
            ship.HitPoints = Math.Max(0, ship.HitPoints - hullDamage);
            // Only blows with a known point of contact wear a section; area and system damage stay global.
            if (severity > 0)
                WearSection(ship, impact, hullDamage, type, severity,
                    TacticalRuntime.NormalizeOrZero(travel) * MathF.Min(70f, 8f + hullDamage * 3f));
            if (ship.Withdrawal is { Phase: WithdrawalPhase.Spooling, Extended: false } escaping)
                ship.Withdrawal = escaping with { ReadyAt = escaping.ReadyAt + TicksPerSecond, Extended = true };
        }

        ship.Heat = Math.Min(100f, ship.Heat + shield * 0.07f + hullDamage * 0.22f);

        if (ship.Sector == Flagship.Sector)
        {
            if (contact == ImpactOutcome.None)
                contact = previousShield > 0 && ship.Shield == 0 ? ImpactOutcome.ShieldBreak :
                    hullDamage > 0 ? ImpactOutcome.Hull : ImpactOutcome.Shield;
            Emit(NoticeKind.Hit, impact, ship.Position, shield >= amount ? ship.Banner : attacker, source: source,
                impact: contact, subject: ship.Id);
        }
        if (ship.Alive)
        {
            if (hullDamage > 0 && Hostile(ship.Banner, attacker)) DivertDamagedConvoy(ship);
            return;
        }

        if (ship.Id == State.Flagship && TowFlagshipToYard(ship)) return;
        var sector = At(ship.Sector);
        if (ship.Id == State.Flagship && TowedCargo is { } tow) tow.Towed = false;
        RecordOfficerShipLost(ship);
        ReleaseCaptain(ship.Id);
        RecordRouteLoss(ship);
        if (ship.Freight is { } freight) ReleaseFreight(ship, freight, FreightOutcome.VesselLost);
        ClosePosting(ship, PostingOutcome.Lost);
        TrackProofDischarge(ship, ship.Sector, Material.Cells, ship.Cargo.Cells, intoDepot: false);
        // No explosion: the sections still attached separate and drift on with the hull's own momentum.
        if (ship.Sector == Flagship.Sector)
            Emit(NoticeKind.Break, ship.Position, ship.Position + ship.Velocity, ship.Banner, Material.Alloy, subject: ship.Id,
                sections: (byte)(AllSections & ~ship.Severed));
        var cargoDrift = ship.Velocity * 0.35f;
        foreach (var material in Catalog.Materials)
        {
            var total = ship.Cargo[material] + ship.Packed[material];
            if (total <= 0) continue;
            var units = total / 2;
            if (units > 0)
            {
                AddDebris(sector, ship.Position + Unit(Range(6284) / 1000f) * 22,
                    cargoDrift + Unit(Range(6284) / 1000f) * 65, material, units);
                RecordEconomy(EconomyEntryKind.Destruction, sector.Id, ship.Banner, EconomyAccount.Vessel,
                    EconomyAccount.Debris, material: material, units: units, ship: ship.Id);
            }
            if (total - units > 0)
                RecordEconomy(EconomyEntryKind.Destruction, sector.Id, ship.Banner, EconomyAccount.Vessel,
                    EconomyAccount.Consumed, material: material, units: total - units, ship: ship.Id);
        }
        DropHullSalvage(ship, sector);
        var cargoAboard = ship.Payload;
        ship.Packed = default;
        ship.Cargo = default;
        ship.Shipment = null;
        if (attacker == Banner.Freehold && ship.Banner != attacker)
        {
            State.Progress.Defeated++;
            AdjustStanding(ship.Banner, StandingPerHullDestroyed, "Hull destroyed in combat");
        }
        Of(ship.Banner).Losses++;
        RecordCareerHullLoss(ship);
        if (ship.Banner == Banner.Freehold)
            Report($"{ship.Name} lost at {Spec(sector.Id).Name}.", NoticeKind.Alert);
        if (ship.Id == State.Flagship) RecoverFlagship(ship, cargoAboard);
    }

    private ActionResult CompleteRecovery(long at)
    {
        if (State.Progress.LastRecovery is not { Acknowledged: false } recovery || recovery.At != at)
            return ActionResult.Reject("There is no matching rescue to acknowledge.");
        State.Progress.LastRecovery = recovery with { Acknowledged = true };
        return ActionResult.Accept("Rescue acknowledged. Loaner ready.");
    }

    private void RecoverFlagship(Ship ship, int cargoAboard)
    {
        var refuge = Catalog.Home;
        if (!Accessible(Banner.Freehold, refuge))
        {
            SectorId? friendly = null;
            SectorId? neutral = null;
            var bestFriendly = float.NegativeInfinity;
            var bestNeutral = float.NegativeInfinity;
            foreach (var sector in State.Sectors)
            {
                if (sector.Port is not { } port || !port.Has(Facility.Exchange)) continue;
                var integrityRatio = port.MaximumIntegrity > 0 ? (float)port.Integrity / port.MaximumIntegrity : 0f;
                var score = integrityRatio * 100f - sector.HostileSeconds * 4f + (port.Has(Facility.Battery) ? 15f : 0f);
                if (port.Owner == Banner.Freehold)
                {
                    if (score > bestFriendly)
                    {
                        bestFriendly = score;
                        friendly = sector.Id;
                    }
                }
                else if (Accessible(Banner.Freehold, sector.Id) && score > bestNeutral)
                {
                    bestNeutral = score;
                    neutral = sector.Id;
                }
            }
            refuge = friendly ?? neutral ?? refuge;
        }
        State.Progress.LastRecovery = new(State.Tick, ship.Name, ship.Sector, refuge, cargoAboard);
        ship.Sector = refuge;
        ship.Next = refuge;
        ship.TransitSeconds = 0;
        ship.Hull = Hull.Rig;
        ship.ConstructionBill = default(Load);
        ship.Fit = Catalog.Standard;
        State.RefitUndo?.RemoveAll(entry => entry.Ship == ship.Id);
        ship.ModuleWear = null;
        ship.OverheatMask = 0;
        ClearFault(ship);
        RestoreSections(ship);
        ship.HitPoints = ship.MaximumHull;
        ship.Shield = ship.MaximumShield;
        State.Wing = default;
        ship.TravelTicks = 0;
        ship.ToolsStowed = false;
        ship.ToolsChangeTick = 0;
        ship.ShieldDelay = 0;
        ship.FireCooldown = ship.AuxiliaryCooldown = 0;
        ship.Heading = 0f;
        ship.Position = new(0, 95);
        ship.Velocity = default;
        ship.Crew = 1;
        ship.Heat = 0;
        ship.Docked = Accessible(Banner.Freehold, refuge);
        ship.Fuel = 23;
        ship.Name = "Rescue Wren";
        ship.Order = new(Duty.Standby, refuge, refuge);
        State.Shots.Clear();
        Report($"Distress tug recovered you at {Spec(refuge).Name}. A loaner rig is ready.", NoticeKind.Alert);
    }

    private void ResolveConflict(Sector sector, List<Ship> ships, long clock)
    {
        var local = Flagship.Sector == sector.Id;
        var warHere = false;
        var bannerPowers = tacticalRuntime.BannerPowers;
        var pendingStrikes = tacticalRuntime.PendingStrikes;
        var struckShips = tacticalRuntime.StruckShips;
        var focus = GetFocusTarget(sector.Id);
        bannerPowers.Clear();
        pendingStrikes.Clear();
        struckShips.Clear();

        if (!local || sector.Port is not null)
        {
            for (var i = 0; i < ships.Count; i++)
            {
                var s = ships[i];
                if (!s.Alive || s.Docked || !Protects(s, sector.Id)) continue;
                var weight = Firepower(s) * (0.55f + 0.45f * TacticalRuntime.HullRatio(s));
                tacticalRuntime.AddBannerPower(s.Banner, weight);
            }
        }

        if (local)
        {
            for (var i = 0; i < ships.Count && !warHere; i++)
            {
                var a = ships[i];
                if (!a.Alive || a.Docked || !Protects(a, sector.Id)) continue;
                for (var j = 0; j < ships.Count; j++)
                {
                    var b = ships[j];
                    if (!b.Alive || b.Docked || !Hostile(a.Banner, b.Banner)) continue;
                    warHere = true;
                    break;
                }
            }
        }
        else
        for (var i = 0; i < ships.Count; i++)
        {
            var a = ships[i];
            if (!a.Alive || a.Docked || !Protects(a, sector.Id)) continue;
            Ship? victim = null;
            var bestScore = float.NegativeInfinity;
            for (var j = 0; j < ships.Count; j++)
            {
                var b = ships[j];
                if (!b.Alive || b.Docked || !Hostile(a.Banner, b.Banner)) continue;
                var bIsProtector = Protects(b, sector.Id);
                var bScreen = tacticalRuntime.GetBannerScreen(b.Banner);
                var screenFactor = !bIsProtector && bScreen > 0f ? 0.22f : 1f;
                var matchup = TacticalRuntime.WeaponHullMatchup(a.Fit.Gun, b.Hull);
                var vulnBonus = b.Shield == 0 ? 1.25f : 1f;
                vulnBonus += (1f - TacticalRuntime.HullRatio(b)) * 0.22f;
                var commitNoise = 0.86f + 0.28f * TacticalRuntime.Hash01(a.Id.Value, b.Id.Value, clock / 4);
                var counterAssault = a.Order.Duty == Duty.Patrol && b.Assault is { Interrupted: false } ? 1.5f : 1f;
                var focusPriority = a.Banner == Banner.Freehold && b.Id == focus ? 8f : 1f;
                var score = screenFactor * matchup * vulnBonus * commitNoise * counterAssault *
                    DoctrineTargetPriority(a, b) * focusPriority;
                if (score > bestScore)
                {
                    bestScore = score;
                    victim = b;
                }
            }

            if (victim is null) continue;
            warHere = true;

            var cadence = a.Fit.Gun == Module.ArcLance ? 3 : 2;
            if ((clock + a.Id.Value) % cadence != 0) continue;

            var attackerRatio = TacticalRuntime.HullRatio(a);
            var weaponScale = a.Fit.Gun switch
            {
                Module.ArcLance => 1.38f,
                Module.Scattergun => 1.08f,
                _ => 1f
            };
            var matchupScale = TacticalRuntime.WeaponHullMatchup(a.Fit.Gun, victim.Hull);
            var victimProtected = !Protects(victim, sector.Id) && tacticalRuntime.GetBannerScreen(victim.Banner) > 0f;
            var screenDamping = victimProtected ? 0.62f : 1f;
            var friendlyCount = Math.Max(1, tacticalRuntime.GetBannerProtectors(a.Banner));
            var crowding = friendlyCount <= 3 ? 1f : MathF.Pow(3f / friendlyCount, 0.18f);

            var rawDamage = (Firepower(a) * 0.26f) * weaponScale * matchupScale * (0.65f + 0.35f * attackerRatio) * screenDamping * crowding;
            var damage = Math.Max(2, (int)MathF.Round(rawDamage * EffectiveAccuracyMultiplier(a) * CompanyGunMultiplier(a)));
            pendingStrikes.Add(new(victim, damage, a, a.Fit.Gun));
            if (a.Fit.Frame.AuxiliaryGun is { } auxiliary)
            {
                var weapon = Catalog.Part(auxiliary);
                var auxiliaryDamage = weapon.Rating * ShipFrame.AuxiliaryOutput * 0.26f *
                    TacticalRuntime.WeaponHullMatchup(auxiliary, victim.Hull) * screenDamping * crowding *
                    (auxiliary == Module.Scattergun ? 3 : 1) * (0.65f + 0.35f * attackerRatio) *
                    EffectiveAccuracyMultiplier(a) * CompanyGunMultiplier(a);
                pendingStrikes.Add(new(victim, Math.Max(1, (int)MathF.Round(auxiliaryDamage)), a, auxiliary));
            }

            if (!Protects(victim, sector.Id) && (clock + victim.Id.Value) % 3 == 0)
            {
                var defensive = Math.Max(1, (int)MathF.Round(Firepower(victim) * 0.11f * (0.65f + 0.35f * TacticalRuntime.HullRatio(victim))));
                pendingStrikes.Add(new(a, defensive, victim, victim.Fit.Gun));
            }
        }

        for (var i = 0; i < pendingStrikes.Count; i++)
        {
            var strike = pendingStrikes[i];
            if (!strike.Target.Alive) continue;
            struckShips.Add(strike.Target.Id.Value);
            var shieldBefore = strike.Target.Shield;
            Damage(strike.Target, strike.Damage, strike.Target.Position, strike.Attacker.Banner,
                type: WeaponDamageType(strike.Emitter));
            if (strike.Emitter == Module.ShieldLeech)
                Siphon(strike.Attacker, strike.Target, shieldBefore);
        }

        if (sector.Port is { } port)
            warHere = ResolveStationSiege(sector, port, ships, local, clock) || warHere;

        sector.HostileSeconds = warHere ? Math.Min(30, sector.HostileSeconds + 3) : Math.Max(0, sector.HostileSeconds - 1);
        if (warHere) sector.LastBattle = State.Tick;
        ReportTradeBreach(sector, ships, warHere);

        if (!local)
        {
            var ticksPerSecond = Math.Max(1, (int)MathF.Round(1f / MathF.Max(0.005f, StepTime)));
            for (var i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (!ship.Alive) continue;
                ship.Heat = MathF.Max(0f, ship.Heat - 16f);
                if (struckShips.Contains(ship.Id.Value)) continue;
                ship.ShieldDelay = Math.Max(0, ship.ShieldDelay - ticksPerSecond);
                if (!warHere && ship.ShieldDelay == 0)
                {
                    var recharge = Math.Max(4, (int)MathF.Round(ship.MaximumShield * 0.08f));
                    ship.Shield = Math.Min(ship.MaximumShield, ship.Shield + recharge);
                }
            }
        }

        if (sector.Port is not { } victoryPort || victoryPort.Owner != Banner.Freehold || !warHere) return;
        if (clock % 12 == 0 && sector.Controller == Banner.Freehold && victoryPort.Integrity > 80)
            State.Progress.RaidsWon++;
    }

    private void Capture(Sector sector, Port port, Banner winner, bool commercial = false)
    {
        sector.Controller = null;
        sector.ControlSeconds = 0;
        port.SupplySeconds = 0;
        CaptureYardProject(sector, port);
        port.FrameOrigin ??= port.Owner;
        port.Owner = winner;
        State.Strategic?.ClaimWarrants.Remove(sector.Id.Value);
        if (!commercial)
        {
            var baseIntegrity = Math.Max(34, port.MaximumIntegrity / 3);
            port.Integrity = port.MaximumIntegrity > 0 ? Math.Min(port.MaximumIntegrity, baseIntegrity) : baseIntegrity;
        }
        foreach (var ship in State.Ships)
        {
            if (ship.Shipment is { } shipment && shipment.Destination == sector.Id && shipment.Receiver != winner)
                ship.Shipment = null;
            if (ship.Freight is { } job && !FreightOpen(ship, job)) ReleaseFreight(ship, job, FreightOutcome.AccessLost);
        }
        if (winner == Banner.Freehold)
        {
            if (!commercial) State.Progress.Captures++;
            var eventText = commercial ? "Freehold acquired the port" : "Freehold colors raised";
            Report($"{eventText} at {Spec(sector.Id).Name}. Supply the relay to make it yours.", NoticeKind.Claim);
        }
        else if (Flagship.Sector == sector.Id && Flagship.Docked && !Accessible(Banner.Freehold, sector.Id))
        {
            Flagship.Docked = false;
            Flagship.Position = Vector2.UnitY * (BerthRadius + 25);
            Flagship.Velocity = Vector2.UnitY * 45f;
            Report($"Hostile forces seized {Spec(sector.Id).Name}; your moorings were cast off.", NoticeKind.Alert);
        }
    }

    private sealed class TacticalRuntime
    {
        public const float MaxShipRadius = 43f;
        public const float SeparationFactor = 2.15f;
        public const float SeparationGain = 1.25f;
        public const float RimMargin = 220f;
        public const float RetreatHullThreshold = 0.52f;
        public const float StandardHeatCeiling = 84f;
        public const float ConservativeHeatCeiling = 72f;
        public const float KillShotHeatCeiling = 92f;
        public const float ThermalLagStart = 70f;
        public const float MaxThermalCooldownPenalty = 0.35f;
        public const float MaxRecoilDeltaV = 26f;
        public const float MaxImpactKnockback = 38f;
        public const int FalloffTicks = 10;
        public const int ShieldHoldBaseDelay = 105;
        public const int ShieldHoldScaleDelay = 95;
        public const int HullHitShieldDelay = 215;
        public const int ShieldCollapseDelay = 240;
        public const int DockedCoolingRate = 22;
        public const float PortScreenHalfWeight = 42f;
        public const float PortSiegeRange = 870f;

        public readonly List<Ship> Nearby = new(32);
        public readonly List<BannerPower> BannerPowers = new(8);
        public readonly List<PendingStrike> PendingStrikes = new(32);
        public readonly HashSet<long> StruckShips = new();

        public struct BannerPower
        {
            public Banner Banner;
            public float ScreenPower;
            public int Protectors;
        }

        public readonly struct PendingStrike
        {
            public readonly Ship Target;
            public readonly int Damage;
            public readonly Ship Attacker;
            public readonly Module Emitter;

            public PendingStrike(Ship target, int damage, Ship attacker, Module emitter)
            {
                Target = target;
                Damage = damage;
                Attacker = attacker;
                Emitter = emitter;
            }
        }

        public readonly struct WeaponEnvelope
        {
            public readonly float MuzzleSpeed;
            public readonly float MaxFlightTime;
            public readonly float MaxFireRange;
            public readonly float PreferredRange;
            public readonly float RangeBand;
            public readonly float AimTolerance;

            public WeaponEnvelope(float muzzleSpeed, float maxFlightTime, float maxFireRange, float preferredRange, float rangeBand, float aimTolerance)
            {
                MuzzleSpeed = muzzleSpeed;
                MaxFlightTime = maxFlightTime;
                MaxFireRange = maxFireRange;
                PreferredRange = preferredRange;
                RangeBand = rangeBand;
                AimTolerance = aimTolerance;
            }
        }

        public void AddBannerPower(Banner banner, float weight)
        {
            for (var i = 0; i < BannerPowers.Count; i++)
            {
                if (BannerPowers[i].Banner != banner) continue;
                var entry = BannerPowers[i];
                entry.ScreenPower += weight;
                entry.Protectors++;
                BannerPowers[i] = entry;
                return;
            }
            BannerPowers.Add(new BannerPower { Banner = banner, ScreenPower = weight, Protectors = 1 });
        }

        public float GetBannerScreen(Banner banner)
        {
            for (var i = 0; i < BannerPowers.Count; i++)
                if (BannerPowers[i].Banner == banner) return BannerPowers[i].ScreenPower;
            return 0f;
        }

        public int GetBannerProtectors(Banner banner)
        {
            for (var i = 0; i < BannerPowers.Count; i++)
                if (BannerPowers[i].Banner == banner) return BannerPowers[i].Protectors;
            return 0;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static float HullRatio(Ship ship)
        {
            var maximum = ship.MaximumHull;
            return maximum > 0 ? Math.Clamp(ship.HitPoints / (float)maximum, 0f, 1f) : 1f;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static float EffectiveMass(Ship ship) => MathF.Max(40, FlightDynamics.Mass(ship));

        public static float MaxSpeed(Ship ship, float mass, float hullRatio)
        {
            var baseSpeed = Math.Clamp(168f - mass * 0.17f, 52f, 162f);
            var hullMobility = hullRatio >= 0.5f ? 1f : 0.74f + 0.52f * hullRatio;
            var heatMobility = ship.Heat <= 75f ? 1f : 1f - (ship.Heat - 75f) * 0.006f;
            return baseSpeed * hullMobility * heatMobility;
        }

        public static float TurnRate(Ship ship, float mass, float hullRatio)
        {
            var hullBase = ship.Hull switch
            {
                Hull.Capital => 2.15f,
                Hull.Frigate => 3.55f,
                Hull.Hauler or Hull.Lighter => 2.85f,
                _ => 5.25f
            };
            var massFactor = Math.Clamp(185f / (mass + 85f), 0.72f, 1.25f);
            var damageFactor = hullRatio >= 0.5f ? 1f : 0.82f + 0.36f * hullRatio;
            return hullBase * massFactor * damageFactor;
        }

        public static float SensorRange(Ship ship)
        {
            var baseRange = ship.Order.Duty switch
            {
                Duty.Assault or Duty.Patrol => 860f,
                Duty.Escort => 760f,
                _ => 480f
            };
            return ship.Hull == Hull.Capital ? baseRange + 120f : baseRange;
        }

        private static readonly WeaponEnvelope[] HullWeaponTable = BuildHullWeaponTable();

        private static WeaponEnvelope[] BuildHullWeaponTable()
        {
            var table = new WeaponEnvelope[Catalog.Hulls.Length * 32];
            for (var hull = 0; hull < Catalog.Hulls.Length; hull++)
            for (var gun = 0; gun < 32; gun++)
                table[hull * 32 + gun] = GetWeaponEnvelope((Module)gun, StepTime, HullRadius((Hull)hull));
            return table;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static WeaponEnvelope WeaponFor(Hull hull, Module gun)
        {
            var index = (int)hull * 32 + (int)gun;
            return (uint)index < (uint)HullWeaponTable.Length ? HullWeaponTable[index] :
                GetWeaponEnvelope(gun, StepTime, HullRadius(hull));
        }

        public static WeaponEnvelope GetWeaponEnvelope(Module gun, float dt, float shipRadius)
        {
            var profile = Bolts(gun);
            var speed = profile.Speed;
            var flightTime = profile.Lifetime * dt;
            var physicalRange = speed * flightTime + shipRadius;
            return gun switch
            {
                Module.ArcLance => new WeaponEnvelope(speed, flightTime, MathF.Min(physicalRange * 0.90f, 920f), 540f, 140f, 0.065f),
                Module.Scattergun => new WeaponEnvelope(speed, flightTime, MathF.Min(physicalRange * 0.92f, 290f), 165f, 65f, 0.165f),
                Module.PrismDriver => new WeaponEnvelope(speed, flightTime, physicalRange * .9f, 230, 90, .15f),
                Module.ShieldLeech => new WeaponEnvelope(speed, flightTime, physicalRange * .9f, 210, 82, .10f),
                _ => new WeaponEnvelope(speed, flightTime, MathF.Min(physicalRange * 0.90f, 590f), 320f, 105f, 0.105f)
            };
        }

        public static float WeaponHullMatchup(Module gun, Hull targetHull) => gun switch
        {
            Module.ArcLance => targetHull switch { Hull.Capital => 1.22f, Hull.Frigate => 1.10f, Hull.Hauler or Hull.Lighter => 1.0f, _ => 0.80f },
            Module.Scattergun => targetHull switch { Hull.Capital => 0.88f, Hull.Frigate => 1.0f, _ => 1.14f },
            _ => 1f
        };

        public static float ScoreTarget(
            Ship ship,
            Module gun,
            Ship candidate,
            float vulnerability,
            Vector2 delta,
            float distSq,
            Vector2 nose,
            WeaponEnvelope weapon,
            Sector sector,
            Ship? ward)
        {
            var dist = MathF.Sqrt(MathF.Max(1f, distSq));
            var dir = delta / dist;
            var distanceScore = 1f / (1f + dist / MathF.Max(120f, weapon.PreferredRange));
            var boreAlignment = 0.78f + 0.34f * MathF.Max(0f, Vector2.Dot(nose, dir));
            var matchup = WeaponHullMatchup(gun, candidate.Hull);

            var roleBonus = 1f;
            if (ship.Order.Duty == Duty.Escort)
            {
                if (ward is { Alive: true, Docked: false } &&
                    Vector2.DistanceSquared(candidate.Position, ward.Position) < 420f * 420f)
                    roleBonus *= 1.6f;
                if (candidate.Order.Duty is Duty.Assault or Duty.Patrol) roleBonus *= 1.18f;
            }
            else if (ship.Order.Duty == Duty.Patrol && sector.Port is { } port && port.Owner == ship.Banner)
            {
                if (candidate.Position.LengthSquared() < 650f * 650f) roleBonus *= 1.25f;
                if (candidate.Assault is { Interrupted: false }) roleBonus *= 1.5f;
                else if (candidate.Order.Duty == Duty.Assault) roleBonus *= 1.20f;
            }

            var inRangeBonus = dist <= weapon.MaxFireRange ? 1.22f : 0.85f;
            return distanceScore * boreAlignment * vulnerability * matchup * roleBonus * inRangeBonus;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static Vector2 SolveIntercept(Ship shooter, Ship target, float muzzleSpeed, float maxFlightTime, float shooterRadius)
        {
            var p = target.Position - shooter.Position;
            var v = target.Velocity - shooter.Velocity * 0.4f;
            var a = v.LengthSquared() - muzzleSpeed * muzzleSpeed;
            var b = Vector2.Dot(p, v);
            var c = p.LengthSquared();
            var t = -1f;

            if (MathF.Abs(a) < 1e-4f)
            {
                if (b < -1e-4f) t = -c / (2f * b);
            }
            else
            {
                var disc = b * b - a * c;
                if (disc >= 0f)
                {
                    var sqrtDisc = MathF.Sqrt(disc);
                    var t1 = (-b - sqrtDisc) / a;
                    var t2 = (-b + sqrtDisc) / a;
                    if (t1 > 0f && t2 > 0f) t = MathF.Min(t1, t2);
                    else if (t1 > 0f) t = t1;
                    else if (t2 > 0f) t = t2;
                }
            }

            if (t < 0f) t = MathF.Sqrt(MathF.Max(0f, c)) / MathF.Max(1f, muzzleSpeed);
            t = Math.Clamp(t - shooterRadius / MathF.Max(1f, muzzleSpeed), 0f, maxFlightTime);
            return p + v * t;
        }

        public static Vector2 OutOfCombatGoal(Campaign campaign, Sector sector, Ship ship, Ship? escortWard)
        {
            if (ship.Order.Duty == Duty.Escort && escortWard is not null)
            {
                if (campaign.State.Wing.Shape != WingShape.Loose && campaign.WingMember(ship))
                    return campaign.WingGoal(ship, escortWard);
                var flankAngle = (ship.Id.Value * 1.618f) + (ship.ActiveTicks % 60000) * 0.0025f;
                var offset = Campaign.Unit(flankAngle) * (ShipRadius(escortWard) + ShipRadius(ship) + 75f);
                return escortWard.Position + escortWard.Velocity * 0.45f + offset;
            }

            if (ship.Order.Duty == Duty.Assault && sector.Port is { } port && campaign.Hostile(ship.Banner, port.Owner))
            {
                var siegeAngle = (ship.Id.Value * 0.93f) + (ship.ActiveTicks % 60000) * 0.0032f;
                var siegeRadius = MathF.Max(BerthRadius + 150f, 360f + (Hash01(ship.Id.Value, 7, 1) - 0.5f) * 140f);
                return Campaign.Unit(siegeAngle) * siegeRadius;
            }

            var angle = (ship.Id.Value * 0.87f) + (ship.ActiveTicks % 60000) * (ship.Hull is Hull.Hauler or Hull.Lighter ? 0.002f : 0.004f);
            var baseRadius = ship.Order.Duty switch { Duty.Mine => 550f, Duty.Haul => 240f, Duty.Assault => 340f, _ => 720f };
            var laneOffset = (Hash01(ship.Id.Value, 19, 3) - 0.5f) * 84f;
            return Campaign.Unit(angle) * MathF.Max(BerthRadius + 65f, baseRadius + laneOffset);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static float IntegrateFlight(Ship ship, Vector2 desiredVelocity, float maxSpeed, float dt, float authority = 1f)
        {
            var accelFactor = ship.Hull switch
            {
                Hull.Capital => 1.60f,
                Hull.Frigate => 2.30f,
                Hull.Hauler or Hull.Lighter => 1.90f,
                _ => 3.10f
            };
            var mainAccel = maxSpeed * accelFactor * authority;
            var maxFwdDv = mainAccel * dt;
            var maxRevDv = mainAccel * 0.60f * dt;
            var maxLatDv = mainAccel * 0.58f * dt;

            ref var velocity = ref ship.VelocityRef;
            var dv = desiredVelocity - velocity;
            var forward = ship.Forward;
            var right = new Vector2(-forward.Y, forward.X);
            var dotFwd = Vector2.Dot(dv, forward);
            var dotLat = Vector2.Dot(dv, right);
            var dvFwd = dotFwd > maxFwdDv ? maxFwdDv : dotFwd < -maxRevDv ? -maxRevDv : dotFwd;
            var dvLat = dotLat > maxLatDv ? maxLatDv : dotLat < -maxLatDv ? -maxLatDv : dotLat;
            var fwdDenom = MathF.Max(1e-4f, maxFwdDv);
            var revDenom = MathF.Max(1e-4f, maxRevDv);
            var latDenom = MathF.Max(1e-4f, maxLatDv);
            var fwdRatio = dvFwd / fwdDenom;
            var revRatio = -dvFwd / revDenom;
            var latRatio = dvLat / latDenom;
            ship.DriveOutput = new(fwdRatio < 0f ? 0f : fwdRatio > 1f ? 1f : fwdRatio,
                revRatio < 0f ? 0f : revRatio > 1f ? 1f : revRatio);
            velocity += forward * dvFwd + right * dvLat;

            var speedSq = velocity.LengthSquared();
            var cap = maxSpeed * 1.05f;
            if (speedSq > cap * cap)
            {
                var speed = MathF.Sqrt(speedSq);
                var damped = maxSpeed + (speed - maxSpeed) * MathF.Exp(-2.4f * dt);
                velocity *= damped / speed;
            }
            var thrustEffort = MathF.Abs(fwdRatio) + 0.5f * MathF.Abs(latRatio);
            return thrustEffort < 0f ? 0f : thrustEffort > 1f ? 1f : thrustEffort;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static int RadiatorCoolingRate(float heat, float throttleRatio)
        {
            var radiative = 14.2f + 0.065f * Math.Clamp(heat, 0f, 100f);
            var driveLoad = 2.6f * Math.Clamp(throttleRatio, 0f, 1f);
            return Math.Clamp((int)MathF.Round(radiative - driveLoad), 12, 22);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static Vector2 NormalizeOrZero(Vector2 v)
        {
            var lenSq = v.X * v.X + v.Y * v.Y;
            if (lenSq <= 1e-6f) return Vector2.Zero;
            var inv = MathF.ReciprocalSqrtEstimate(lenSq);
            inv *= 1.5f - 0.5f * lenSq * inv * inv;
            return v * inv;
        }

        public static float Hash01(long a, long b, long c)
        {
            unchecked
            {
                var h = (ulong)a * 0x9E3779B97F4A7C15UL;
                h ^= (ulong)b * 0xBF58476D1CE4E5B9UL + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
                h ^= (ulong)c * 0x94D049BB133111EBUL + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (h & 0xFFFFFFUL) / (float)0x1000000UL;
            }
        }
    }
}

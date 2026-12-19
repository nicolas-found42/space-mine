using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    // Coarse flat grid over the active arena for loose cargo and rock broad-phase queries.
    private const int ObstacleGridSide = 12;
    private const float ObstacleGridCell = 384f;
    private const float ObstacleGridOrigin = -ObstacleGridSide * ObstacleGridCell * 0.5f;
    private const float ObstacleGridInverse = 1f / ObstacleGridCell;
    private const int ObstacleGridCells = ObstacleGridSide * ObstacleGridSide;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int ObstacleCellAt(float coordinate)
    {
        var cell = (int)((coordinate - ObstacleGridOrigin) * ObstacleGridInverse);
        return cell < 0 ? 0 : cell >= ObstacleGridSide ? ObstacleGridSide - 1 : cell;
    }

    private const int FlotsamGridSide = 73;
    private const float FlotsamGridCell = 64f;
    private const float FlotsamGridOrigin = -FlotsamGridSide * FlotsamGridCell * 0.5f;
    private const float FlotsamGridInverse = 1f / FlotsamGridCell;
    private const int FlotsamGridCells = FlotsamGridSide * FlotsamGridSide;
    private struct FlotsamCellData { public int Stamp, Start, End, Cursor; }
    private readonly FlotsamCellData[] flotsamCells = new FlotsamCellData[FlotsamGridCells];
    private const int FlotsamRowWords = (FlotsamGridSide + 63) / 64;
    private readonly ulong[] flotsamRowMask = new ulong[FlotsamGridSide * FlotsamRowWords];
    private readonly int[] flotsamUsedCells = new int[4096];
    private int[] flotsamItems = new int[2048];
    private int[] flotsamStamp = new int[256];
    private int[] flotsamHits = new int[256];
    private int flotsamGeneration;
    private int flotsamStampGeneration;
    private int flotsamUsedCount;
    private int flotsamGridSector = -1;
    private int flotsamGridCount = -1;
    private bool flotsamGridDirty = true;
    private float flotsamGridShift;
    private float flotsamGridMaxRadius = 5f;
    private long flotsamGridTick;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int FlotsamCellAt(float coordinate)
    {
        var cell = (int)((coordinate - FlotsamGridOrigin) * FlotsamGridInverse);
        return cell < 0 ? 0 : cell >= FlotsamGridSide ? FlotsamGridSide - 1 : cell;
    }

    private void BuildFlotsamGrid(Sector sector)
    {
        var list = sector.Flotsam;
        var count = list.Count;
        flotsamGridSector = sector.Id.Value;
        flotsamGridCount = count;
        flotsamGridDirty = false;
        flotsamGridTick = State.Tick;
        flotsamGridShift = 0f;
        flotsamGridMaxRadius = 5f;
        for (var i = 0; i < count; i++)
        {
            var extent = list[i].Body?.Extent ?? 5f;
            if (extent > flotsamGridMaxRadius) flotsamGridMaxRadius = extent;
        }
        if (++flotsamGeneration == 0)
        {
            Array.Clear(flotsamCells);
            flotsamGeneration = 1;
        }
        var generation = flotsamGeneration;
        flotsamUsedCount = 0;
        Array.Clear(flotsamRowMask);
        var total = 0;
        for (var i = 0; i < count; i++)
        {
            var item = list[i];
            var pos = item.Position;
            var radius = item.HitRadius;
            var minX = FlotsamCellAt(pos.X - radius);
            var maxX = FlotsamCellAt(pos.X + radius);
            var minY = FlotsamCellAt(pos.Y - radius);
            var maxY = FlotsamCellAt(pos.Y + radius);
            for (var y = minY; y <= maxY; y++)
            for (var x = minX; x <= maxX; x++)
            {
                var cell = y * FlotsamGridSide + x;
                ref var data = ref flotsamCells[cell];
                if (data.Stamp != generation)
                {
                    data.Stamp = generation;
                    data.Start = 0;
                    flotsamUsedCells[flotsamUsedCount++] = cell;
                }
                data.Start++;
                total++;
            }
        }
        if (flotsamItems.Length < total) flotsamItems = new int[Math.Max(total, flotsamItems.Length * 2)];
        var cursor = 0;
        for (var u = 0; u < flotsamUsedCount; u++)
        {
            var cell = flotsamUsedCells[u];
            ref var data = ref flotsamCells[cell];
            var entries = data.Start;
            data.Start = cursor;
            data.Cursor = cursor;
            cursor += entries;
            data.End = cursor;
        }
        for (var i = 0; i < count; i++)
        {
            var item = list[i];
            var pos = item.Position;
            var radius = item.HitRadius;
            var minX = FlotsamCellAt(pos.X - radius);
            var maxX = FlotsamCellAt(pos.X + radius);
            var minY = FlotsamCellAt(pos.Y - radius);
            var maxY = FlotsamCellAt(pos.Y + radius);
            for (var y = minY; y <= maxY; y++)
            for (var x = minX; x <= maxX; x++)
            {
                var cell = y * FlotsamGridSide + x;
                ref var data = ref flotsamCells[cell];
                flotsamItems[data.Cursor++] = i;
                flotsamRowMask[y * FlotsamRowWords + (x >> 6)] |= 1UL << (x & 63);
            }
        }
    }

    private bool TryGatherFlotsam(Vector2 from, Vector2 to, float padding, out int hitCount)
    {
        hitCount = 0;
        if (flotsamUsedCount == 0) return false;
        var minX = FlotsamCellAt(MathF.Min(from.X, to.X) - padding);
        var maxX = FlotsamCellAt(MathF.Max(from.X, to.X) + padding);
        var minY = FlotsamCellAt(MathF.Min(from.Y, to.Y) - padding);
        var maxY = FlotsamCellAt(MathF.Max(from.Y, to.Y) + padding);
        if (++flotsamStampGeneration == 0)
        {
            Array.Clear(flotsamStamp);
            flotsamStampGeneration = 1;
        }
        var stamp = flotsamStampGeneration;
        var generation = flotsamGeneration;
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            var cell = y * FlotsamGridSide + x;
            ref readonly var data = ref flotsamCells[cell];
            if (data.Stamp != generation) continue;
            var end = data.End;
            for (var k = data.Start; k < end; k++)
            {
                var index = flotsamItems[k];
                if (index >= flotsamStamp.Length)
                {
                    var size = Math.Max(index + 1, flotsamStamp.Length * 2);
                    Array.Resize(ref flotsamStamp, size);
                }
                if (flotsamStamp[index] == stamp) continue;
                flotsamStamp[index] = stamp;
                if (hitCount == flotsamHits.Length) Array.Resize(ref flotsamHits, flotsamHits.Length * 2);
                flotsamHits[hitCount++] = index;
            }
        }
        for (var i = 1; i < hitCount; i++)
        {
            var value = flotsamHits[i];
            var j = i - 1;
            while (j >= 0 && flotsamHits[j] > value)
            {
                flotsamHits[j + 1] = flotsamHits[j];
                j--;
            }
            flotsamHits[j + 1] = value;
        }
        return hitCount > 0;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool CargoHit(Flotsam item, float originX, float originY, float axisX, float axisY, float distance, out float hitDistance)
    {
        var pos = item.PositionRef;
        var deltaX = pos.X - originX;
        var deltaY = pos.Y - originY;
        var radius = item.HitRadius;
        hitDistance = distance;
        var lineCross = deltaX * axisY - deltaY * axisX;
        if (lineCross > radius || lineCross < -radius) return false;
        var dot = deltaX * axisX + deltaY * axisY;
        var along = dot < 0f ? 0f : dot > distance ? distance : dot;
        var perpX = deltaX - axisX * along;
        var perpY = deltaY - axisY * along;
        if (perpX * perpX + perpY * perpY > radius * radius) return false;
        if (item.Body is { } piece)
        {
            if (!piece.Cast(new Vector2(-deltaX, -deltaY), new Vector2(axisX, axisY), distance, out along, out _)) return false;
        }
        else
        {
            var projected = dot;
            var crossX = deltaX - projected * axisX;
            var crossY = deltaY - projected * axisY;
            var inside = radius * radius - (crossX * crossX + crossY * crossY);
            along = projected - MathF.Sqrt(inside > 0f ? inside : 0f);
            if (along < 0f) along = 0f;
        }
        hitDistance = along;
        return true;
    }

    private Flotsam? CastCargoActive(Sector sector, Vector2 origin, Vector2 axis, ref float distance)
    {
        var list = sector.Flotsam;
        if (list.Count == 0) return null;
        if (list.Count < 8) return CastCargo(sector, origin, axis, ref distance);
        EnsureFlotsamGrid(sector);
        if (flotsamGridCount == 0 && list.Count == 0) return null;
        var end = origin + axis * distance;
        TryGatherFlotsam(origin, end, flotsamGridShift, out var hitCount);
        Flotsam? target = null;
        var originX = origin.X;
        var originY = origin.Y;
        var axisX = axis.X;
        var axisY = axis.Y;
        for (var h = 0; h < hitCount; h++)
        {
            var item = list[flotsamHits[h]];
            if (!CargoHit(item, originX, originY, axisX, axisY, distance, out var along)) continue;
            distance = along;
            target = item;
        }
        // Items appended after the last grid build form a tail; all have higher indices than grid items.
        if (flotsamGridCount < list.Count)
        {
            var endX = originX + axisX * distance;
            var endY = originY + axisY * distance;
            var pad = flotsamGridMaxRadius;
            var tailMinX = MathF.Min(originX, endX) - pad;
            var tailMaxX = MathF.Max(originX, endX) + pad;
            var tailMinY = MathF.Min(originY, endY) - pad;
            var tailMaxY = MathF.Max(originY, endY) + pad;
            for (var i = flotsamGridCount; i < list.Count; i++)
            {
                var item = list[i];
                ref readonly var tp = ref item.PositionRef;
                if (tp.X < tailMinX || tp.X > tailMaxX || tp.Y < tailMinY || tp.Y > tailMaxY) continue;
                if (!CargoHit(item, originX, originY, axisX, axisY, distance, out var along)) continue;
                distance = along;
                target = item;
            }
        }
        return target;
    }

    // Rock broad-phase grid: each rock is inserted into every coarse cell its
    // bounding circle's AABB touches. Candidate lists are returned in sector
    // roster order so collision and cast tie handling stay identical.
    private readonly int[] rockOffsets = new int[ObstacleGridCells + 1];
    private int[] rockSlots = new int[512];
    private int[] rockStamp = new int[64];
    private int[] rockHits = new int[64];
    private int rockStampGeneration;
    private int rockGridSector = -1;
    private int rockGridCount = -1;
    private bool rockGridDirty = true;
    private int rockHitCount;
    private readonly int[] rockDebrisMask = new int[MaskGridCells];
    private readonly int[] rockShipMask = new int[MaskGridCells];
    private readonly int[] rockShipMaskSmall = new int[MaskGridCells];
    private int rockMaskGeneration;
    private readonly int[] rockBuildObstacleKey = new int[64];
    private readonly int[] rockBuildDebrisKey = new int[64];
    private readonly int[] rockBuildShipKey = new int[64];
    private readonly int[] rockBuildSmallKey = new int[64];
    private int rockKeyCount;
    private int rockBodyCount;
    private bool rockCollisionsPending = true;

    private static int FineRangeKey(float x, float y, float padding)
    {
        var minX = MaskCellAt(x - padding);
        var maxX = MaskCellAt(x + padding);
        var minY = MaskCellAt(y - padding);
        var maxY = MaskCellAt(y + padding);
        return minX | (maxX << 7) | (minY << 14) | (maxY << 21);
    }

    private static int ObstacleRangeKey(Rock rock)
    {
        var pos = rock.Position;
        var bounds = rock.Bounds;
        var minX = ObstacleCellAt(pos.X - bounds);
        var maxX = ObstacleCellAt(pos.X + bounds);
        var minY = ObstacleCellAt(pos.Y - bounds);
        var maxY = ObstacleCellAt(pos.Y + bounds);
        return minX | (maxX << 4) | (minY << 8) | (maxY << 12);
    }

    private void EnsureRockGrid(Sector sector)
    {
        if (rockGridDirty || rockGridSector != sector.Id.Value || rockGridCount != sector.Rocks.Count)
            BuildRockGrid(sector);
    }

    private bool RockPathPossible(Sector sector, Vector2 from, Vector2 to)
    {
        EnsureRockGrid(sector);
        if (rockGridCount == 0) return false;
        var generation = rockMaskGeneration;
        var minX = MaskCellAt(MathF.Min(from.X, to.X));
        var maxX = MaskCellAt(MathF.Max(from.X, to.X));
        var minY = MaskCellAt(MathF.Min(from.Y, to.Y));
        var maxY = MaskCellAt(MathF.Max(from.Y, to.Y));
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
            if (rockDebrisMask[y * MaskGridSide + x] == generation) return true;
        return false;
    }

    private void EnsureFlotsamGrid(Sector sector)
    {
        var list = sector.Flotsam;
        if (flotsamGridDirty || flotsamGridSector != sector.Id.Value || flotsamGridCount > list.Count ||
            flotsamGridCount + 32 < list.Count || flotsamGridShift > 48f || State.Tick - flotsamGridTick > 240)
            BuildFlotsamGrid(sector);
    }



    private bool CargoPathPossible(Sector sector, Vector2 from, Vector2 to)
    {
        var list = sector.Flotsam;
        if (list.Count == 0) return false;
        if (list.Count < 8) return true;
        EnsureFlotsamGrid(sector);
        if (flotsamGridCount == 0) return list.Count > 0;
        if (list.Count > flotsamGridCount) return true;
        var padding = flotsamGridShift;
        var minX = FlotsamCellAt(MathF.Min(from.X, to.X) - padding);
        var maxX = FlotsamCellAt(MathF.Max(from.X, to.X) + padding);
        var minY = FlotsamCellAt(MathF.Min(from.Y, to.Y) - padding);
        var maxY = FlotsamCellAt(MathF.Max(from.Y, to.Y) + padding);
        var wordMin = minX >> 6;
        var wordMax = maxX >> 6;
        var lowMask = ~0UL << (minX & 63);
        var highMask = ~0UL >> (63 - (maxX & 63));
        for (var y = minY; y <= maxY; y++)
        {
            var row = y * FlotsamRowWords;
            if (wordMin == wordMax)
            {
                if ((flotsamRowMask[row + wordMin] & lowMask & highMask) != 0) return true;
                continue;
            }
            if ((flotsamRowMask[row + wordMin] & lowMask) != 0) return true;
            for (var w = wordMin + 1; w < wordMax; w++)
                if (flotsamRowMask[row + w] != 0) return true;
            if ((flotsamRowMask[row + wordMax] & highMask) != 0) return true;
        }
        return false;
    }

    private static void MarkRockCells(int[] mask, int generation, float x, float y, float padding)
    {
        var minX = MaskCellAt(x - padding);
        var maxX = MaskCellAt(x + padding);
        var minY = MaskCellAt(y - padding);
        var maxY = MaskCellAt(y + padding);
        for (var cy = minY; cy <= maxY; cy++)
        for (var cx = minX; cx <= maxX; cx++)
            mask[cy * MaskGridSide + cx] = generation;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool RockMaskAt(Sector sector, Vector2 position, int[] mask)
    {
        EnsureRockGrid(sector);
        if (rockGridCount <= 0) return false;
        return mask[MaskCellAt(position.Y) * MaskGridSide + MaskCellAt(position.X)] == rockMaskGeneration;
    }

    private void BuildRockGrid(Sector sector)
    {
        var rocks = sector.Rocks;
        var count = rocks.Count;
        rockGridSector = sector.Id.Value;
        rockGridCount = count;
        rockGridDirty = false;
        rockOffsets.AsSpan().Clear();
        if (++rockMaskGeneration == 0)
        {
            Array.Clear(rockDebrisMask);
            Array.Clear(rockShipMask);
            Array.Clear(rockShipMaskSmall);
            rockMaskGeneration = 1;
        }
        var maskGeneration = rockMaskGeneration;
        rockKeyCount = count;
        rockBodyCount = 0;
        for (var i = 0; i < count; i++)
        {
            var rock = rocks[i];
            var pos = rock.Position;
            var bounds = rock.Bounds;
            MarkRockCells(rockDebrisMask, maskGeneration, pos.X, pos.Y, bounds + RockDebrisPadding);
            MarkRockCells(rockShipMask, maskGeneration, pos.X, pos.Y, bounds + RockShipPadding);
            MarkRockCells(rockShipMaskSmall, maskGeneration, pos.X, pos.Y, bounds + RockSmallShipPadding);
            rockBuildObstacleKey[i] = ObstacleRangeKey(rock);
            rockBuildDebrisKey[i] = FineRangeKey(pos.X, pos.Y, bounds + RockDebrisPadding);
            rockBuildShipKey[i] = FineRangeKey(pos.X, pos.Y, bounds + RockShipPadding);
            rockBuildSmallKey[i] = FineRangeKey(pos.X, pos.Y, bounds + RockSmallShipPadding);
            if (rock.Body != null) rockBodyCount++;
        }
        if (count == 0) return;
        for (var i = 0; i < count; i++)
        {
            var rock = rocks[i];
            var pos = rock.Position;
            var bounds = rock.Bounds;
            var minX = ObstacleCellAt(pos.X - bounds);
            var maxX = ObstacleCellAt(pos.X + bounds);
            var minY = ObstacleCellAt(pos.Y - bounds);
            var maxY = ObstacleCellAt(pos.Y + bounds);
            for (var y = minY; y <= maxY; y++)
            for (var x = minX; x <= maxX; x++)
                rockOffsets[y * ObstacleGridSide + x]++;
        }
        var total = 0;
        for (var i = 0; i < ObstacleGridCells; i++)
        {
            total += rockOffsets[i];
            rockOffsets[i] = total;
        }
        rockOffsets[ObstacleGridCells] = total;
        if (rockSlots.Length < total) rockSlots = new int[Math.Max(total, rockSlots.Length * 2)];
        // offsets now hold end cursors; prefix starts after the backward scatter.
        for (var i = count - 1; i >= 0; i--)
        {
            var rock = rocks[i];
            var pos = rock.Position;
            var bounds = rock.Bounds;
            var minX = ObstacleCellAt(pos.X - bounds);
            var maxX = ObstacleCellAt(pos.X + bounds);
            var minY = ObstacleCellAt(pos.Y - bounds);
            var maxY = ObstacleCellAt(pos.Y + bounds);
            for (var y = minY; y <= maxY; y++)
            for (var x = minX; x <= maxX; x++)
                rockSlots[--rockOffsets[y * ObstacleGridSide + x]] = i;
        }
    }

    private int GatherRocks(Sector sector, float minX, float minY, float maxX, float maxY)
    {
        if (rockGridDirty || rockGridSector != sector.Id.Value || rockGridCount != sector.Rocks.Count)
            BuildRockGrid(sector);
        rockHitCount = 0;
        if (rockGridCount == 0) return 0;
        var x0 = ObstacleCellAt(minX);
        var x1 = ObstacleCellAt(maxX);
        var y0 = ObstacleCellAt(minY);
        var y1 = ObstacleCellAt(maxY);
        if (++rockStampGeneration == 0)
        {
            Array.Clear(rockStamp);
            rockStampGeneration = 1;
        }
        var generation = rockStampGeneration;
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var cell = y * ObstacleGridSide + x;
            var start = rockOffsets[cell];
            var end = rockOffsets[cell + 1];
            for (var i = start; i < end; i++)
            {
                var index = rockSlots[i];
                if (index >= rockStamp.Length)
                {
                    var size = Math.Max(index + 1, rockStamp.Length * 2);
                    Array.Resize(ref rockStamp, size);
                }
                if (rockStamp[index] == generation) continue;
                rockStamp[index] = generation;
                if (rockHitCount == rockHits.Length) Array.Resize(ref rockHits, rockHits.Length * 2);
                rockHits[rockHitCount++] = index;
            }
        }
        for (var i = 1; i < rockHitCount; i++)
        {
            var value = rockHits[i];
            var j = i - 1;
            while (j >= 0 && rockHits[j] > value)
            {
                rockHits[j + 1] = rockHits[j];
                j--;
            }
            rockHits[j + 1] = value;
        }
        return rockHitCount;
    }

    private RockHit? CastRocksActive(Sector sector, Vector2 origin, Vector2 axis, float reach)
    {
        var end = origin + axis * reach;
        if (rockGridDirty || rockGridSector != sector.Id.Value || rockGridCount != sector.Rocks.Count)
            BuildRockGrid(sector);
        if (rockGridCount == 0) return null;
        var mask = rockMaskGeneration;
        var minMaskX = MaskCellAt(MathF.Min(origin.X, end.X));
        var maxMaskX = MaskCellAt(MathF.Max(origin.X, end.X));
        var minMaskY = MaskCellAt(MathF.Min(origin.Y, end.Y));
        var maxMaskY = MaskCellAt(MathF.Max(origin.Y, end.Y));
        var anyRock = false;
        for (var cy = minMaskY; cy <= maxMaskY && !anyRock; cy++)
        for (var cx = minMaskX; cx <= maxMaskX; cx++)
            if (rockDebrisMask[cy * MaskGridSide + cx] == mask)
            {
                anyRock = true;
                break;
            }
        if (!anyRock) return null;
        var count = GatherRocks(sector, MathF.Min(origin.X, end.X), MathF.Min(origin.Y, end.Y),
            MathF.Max(origin.X, end.X), MathF.Max(origin.Y, end.Y));
        RockHit? hit = null;
        var rocks = sector.Rocks;
        for (var h = 0; h < count; h++)
        {
            var rock = rocks[rockHits[h]];
            var delta = rock.Position - origin;
            var along = Vector2.Dot(delta, axis);
            if (along < -rock.Bounds || along > reach + rock.Bounds) continue;
            if ((delta - along * axis).LengthSquared() > rock.Bounds * rock.Bounds) continue;
            var body = rock.Shape;
            if (!body.Cast(-delta, axis, reach, out var distance, out var cell)) continue;
            reach = distance;
            hit = new(rock, cell, origin + axis * distance, axis, distance);
        }
        return hit;
    }

    // Rock masks use a 64u cell grid; the near-field ship grid uses 192u cells so the
    // 2.15x separation radius (max 185u) and contact reach fit inside adjacent cells.
    private const float RockShipPadding = 46f;
    private const float RockSmallShipPadding = 24f;
    private const float RockDebrisPadding = 4f;
    private const int MaskGridSide = 69;
    private const float MaskGridCell = 64f;
    private const float MaskGridOrigin = -MaskGridSide * MaskGridCell * 0.5f;
    private const float MaskGridInverse = 1f / MaskGridCell;
    private const int MaskGridCells = MaskGridSide * MaskGridSide;
    private const int FineGridSide = 48;
    private const float FineGridCell = 96f;
    private const float FineGridOrigin = -FineGridSide * FineGridCell * 0.5f;
    private const float FineGridInverse = 1f / FineGridCell;
    private const int FineGridCells = FineGridSide * FineGridSide;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int MaskCellAt(float coordinate)
    {
        var cell = (int)((coordinate - MaskGridOrigin) * MaskGridInverse);
        return cell < 0 ? 0 : cell >= MaskGridSide ? MaskGridSide - 1 : cell;
    }
    private struct FineCellData { public int Stamp, Start, End, Cursor; }
    private readonly FineCellData[] fineCells = new FineCellData[FineGridCells];
    private readonly int[] fineItems = new int[MaximumShips];
    private readonly int[] fineUsed = new int[MaximumShips];
    private readonly float[] fineMaxSpeed = new float[MaximumShips];
    private readonly float[] fineRadius = new float[MaximumShips];
    private readonly float[] fineHullRatio = new float[MaximumShips];
    private readonly float[] fineMass = new float[MaximumShips];
    private readonly float[] fineX = new float[MaximumShips];
    private readonly float[] fineY = new float[MaximumShips];
    private readonly TacticalRuntime.WeaponEnvelope[] fineWeapon = new TacticalRuntime.WeaponEnvelope[MaximumShips];
    private readonly float[] separationX = new float[MaximumShips];
    private readonly float[] separationY = new float[MaximumShips];
    private readonly float[] fineAvoid = new float[MaximumShips];
    private readonly float[] fineContactReach = new float[MaximumShips];
    private readonly byte[] fineBanner = new byte[MaximumShips];
    private readonly int[] fineId = new int[MaximumShips];
    private readonly int[] fineCellIndex = new int[MaximumShips];
    private int[] contactPairA = new int[1024];
    private int[] contactPairB = new int[1024];
    private int contactPairCount;
    private static readonly (int Dx, int Dy)[] FineNeighborOffsets =
    [
        (1, 0), (-1, 1), (0, 1), (1, 1)
    ];
    private void AddContactCandidate(int ia, int ib)
    {
        if (contactPairCount == contactPairA.Length)
        {
            Array.Resize(ref contactPairA, contactPairCount * 2);
            Array.Resize(ref contactPairB, contactPairCount * 2);
        }
        contactPairA[contactPairCount] = ia;
        contactPairB[contactPairCount] = ib;
        contactPairCount++;
    }
    private int fineGeneration;
    private int fineUsedCount;
    private List<Ship>? fineActive;
    private long fineBuiltTick = -1;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int FineCellAt(float coordinate)
    {
        var cell = (int)((coordinate - FineGridOrigin) * FineGridInverse);
        return cell < 0 ? 0 : cell >= FineGridSide ? FineGridSide - 1 : cell;
    }

    private void BuildFineSeparationGrid(List<Ship> active, SectorId sector)
    {
        if (++fineGeneration == 0)
        {
            Array.Clear(fineCells);
            fineGeneration = 1;
        }
        var generation = fineGeneration;
        fineUsedCount = 0;
        contactPairCount = 0;
        fineActive = active;
        fineBuiltTick = State.Tick;
        var count = active.Count;
        for (var i = 0; i < count; i++)
        {
            var ship = active[i];
            separationX[i] = 0f;
            separationY[i] = 0f;
            if (ship.Docked) continue;
            var maxHull = ship.MaximumHull;
            var hullRatio = maxHull > 0 ? Math.Clamp(ship.HitPoints / (float)maxHull, 0f, 1f) : 1f;
            var dry = ship.DryMass;
            var payload = ship.Payload;
            var mass = MathF.Max(40f, MathF.Max(1f, dry + MathF.Max(0, payload) * 0.5f));
            fineHullRatio[i] = hullRatio;
            fineMass[i] = mass;
            var baseSpeed = Math.Clamp(168f - mass * 0.17f, 52f, 162f);
            var mobility = hullRatio >= 0.5f ? 1f : 0.74f + 0.52f * hullRatio;
            var heat = ship.Heat;
            if (heat > 75f) mobility *= 1f - (heat - 75f) * 0.006f;
            if (ship.EwarSlowRemaining > 0f) mobility *= EwarSlowSpeedMultiplier;
            var fault = ship.Fault;
            if (fault == Subsystem.Drive) mobility *= SubsystemOutput(ship, Subsystem.Drive);
            fineMaxSpeed[i] = baseSpeed * mobility;
            var radius = HullRadius(ship.Hull);
            fineRadius[i] = radius;
            fineAvoid[i] = radius * TacticalRuntime.SeparationFactor;
            fineContactReach[i] = radius * 0.8f + 5f;
            fineBanner[i] = (byte)ship.Banner;
            fineId[i] = ship.Id.Value;
            fineWeapon[i] = TacticalRuntime.WeaponFor(ship.Hull, ship.FitRef.Gun);
            var pos = ship.Position;
            fineX[i] = pos.X;
            fineY[i] = pos.Y;
            var cell = FineCellAt(pos.Y) * FineGridSide + FineCellAt(pos.X);
            fineCellIndex[i] = cell;
            ref var data = ref fineCells[cell];
            if (data.Stamp != generation)
            {
                data.Stamp = generation;
                data.Start = 0;
                fineUsed[fineUsedCount++] = cell;
            }
            data.Start++;
        }
        var total = 0;
        for (var u = 0; u < fineUsedCount; u++)
        {
            var cell = fineUsed[u];
            ref var data = ref fineCells[cell];
            var entries = data.Start;
            data.Start = total;
            data.Cursor = total;
            total += entries;
            data.End = total;
        }
        for (var i = 0; i < count; i++)
        {
            var ship = active[i];
            if (ship.Docked) continue;
            ref var data = ref fineCells[fineCellIndex[i]];
            fineItems[data.Cursor++] = i;
        }
        for (var u = 0; u < fineUsedCount; u++)
        {
            var cell = fineUsed[u];
            ref readonly var data = ref fineCells[cell];
            var cx = cell % FineGridSide;
            var cy = cell / FineGridSide;
            var start = data.Start;
            var end = data.End;
            for (var p = start; p < end; p++)
            {
                var ia = fineItems[p];
                var xa = fineX[ia];
                var ya = fineY[ia];
                for (var q = p + 1; q < end; q++)
                {
                    var ib = fineItems[q];
                    var dx = fineX[ib] - xa;
                    var dy = fineY[ib] - ya;
                    var distSq = dx * dx + dy * dy;
                    var contactReach = fineContactReach[ia] + fineContactReach[ib];
                    if (distSq < contactReach * contactReach && fineBanner[ia] != fineBanner[ib])
                        AddContactCandidate(ia, ib);
                    var avoidDist = fineAvoid[ia] + fineAvoid[ib];
                    if (distSq >= avoidDist * avoidDist) continue;
                    AddFinePair(ia, ib, dx, dy, distSq, avoidDist);
                }
            }
            for (var o = 0; o < FineNeighborOffsets.Length; o++)
            {
                var nx = cx + FineNeighborOffsets[o].Dx;
                var ny = cy + FineNeighborOffsets[o].Dy;
                if ((uint)nx >= FineGridSide || (uint)ny >= FineGridSide) continue;
                var neighbor = ny * FineGridSide + nx;
                ref readonly var ndata = ref fineCells[neighbor];
                if (ndata.Stamp != generation) continue;
                var nend = ndata.End;
                for (var p = start; p < end; p++)
                {
                    var ia = fineItems[p];
                    var xa = fineX[ia];
                    var ya = fineY[ia];
                    for (var q = ndata.Start; q < nend; q++)
                    {
                        var ib = fineItems[q];
                        var dx = fineX[ib] - xa;
                        var dy = fineY[ib] - ya;
                        var distSq = dx * dx + dy * dy;
                        var contactReach = fineContactReach[ia] + fineContactReach[ib];
                        if (distSq < contactReach * contactReach && fineBanner[ia] != fineBanner[ib])
                            AddContactCandidate(ia, ib);
                        var avoidDist = fineAvoid[ia] + fineAvoid[ib];
                        if (distSq >= avoidDist * avoidDist) continue;
                        AddFinePair(ia, ib, dx, dy, distSq, avoidDist);
                    }
                }
            }
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void AddFinePair(int ia, int ib, float dx, float dy, float distSq, float avoidDist)
    {
        float dist, inv;
        if (distSq > 1f)
        {
            inv = MathF.ReciprocalSqrtEstimate(distSq);
            inv *= 1.5f - 0.5f * distSq * inv * inv;
            dist = distSq * inv;
        }
        else
        {
            dist = 1f;
            inv = 1f;
        }
        var urgency = 1f - dist / avoidDist;
        var weight = fineBanner[ia] == fineBanner[ib] ? 1.15f : 0.75f;
        float px, py;
        if (distSq > 1e-4f)
        {
            px = -dx * inv;
            py = -dy * inv;
        }
        else
        {
            var (sinA, cosA) = Campaign.FastSinCos(TacticalRuntime.Hash01(fineId[ia], fineId[ib], 17) * MathF.PI * 2f);
            px = cosA;
            py = sinA;
        }
        var urgencySq = urgency * urgency * TacticalRuntime.SeparationGain;
        var factorA = urgencySq * fineMaxSpeed[ia] * weight;
        var factorB = urgencySq * fineMaxSpeed[ib] * weight;
        separationX[ia] += px * factorA;
        separationY[ia] += py * factorA;
        separationX[ib] -= px * factorB;
        separationY[ib] -= py * factorB;
    }
}

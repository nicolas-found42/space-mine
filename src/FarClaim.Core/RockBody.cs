using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

// A piece retains its parent's material coordinates. Removing cells changes its centre of
// mass, never the world position of surviving material. Rows are immutable after construction.
public sealed partial class RockBody
{
    public const int Size = 25;
    public required uint[] Rows { get; init; }
    public required float Pitch { get; init; }
    public int Source { get; init; }
    public float Angle { get; set; }
    public float Spin { get; set; }
    public Vector2 Velocity { get; set; }
    public List<Scar> Scars { get; init; } = [];

    public readonly record struct Scar(int Cell, float Work);
    private readonly record struct Metrics(int Count, Vector2 Center, float Extent, float Inertia);
    private Metrics? metrics;
    private Metrics Shape => metrics ??= Measure();
    [JsonIgnore] public int Count => Shape.Count;
    [JsonIgnore] public Vector2 Center => Shape.Center;
    [JsonIgnore] public float Extent => Shape.Extent;
    [JsonIgnore] public float Inertia => Shape.Inertia;

    // A private seed keeps geology independent of trading and campaign RNG. The
    // centre of mass is measured from the occupied cells, not the grid midpoint.
    public static RockBody Whole(Rock rock)
    {
        var seed = unchecked((uint)rock.Id.Value * 2654435761u);
        float Sample()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return (seed >> 8) / 16777216f;
        }

        var orientation = Sample() * MathF.Tau;
        var axis = new Vector2(MathF.Cos(orientation), MathF.Sin(orientation));
        var lobes = Sample() < .28f;
        var aspect = .61f + .35f * Sample();
        var waist = .42f + .22f * Sample();
        var skew = (Sample() - .5f) * .34f;
        Span<float> rim = stackalloc float[16];
        for (var i = 0; i < rim.Length; i++) rim[i] = .77f + .26f * Sample();

        var rows = new uint[Size];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var p = new Vector2(x - Size / 2, y - Size / 2) / (Size * .5f);
            float u = Vector2.Dot(p, axis), v = Vector2.Dot(p, Perp(axis));
            // Interpolate an asymmetric weathered rim around the long axis.
            var sector = (MathF.Atan2(v, u) / MathF.Tau + .5f) * rim.Length;
            int index = (int)sector;
            var radius = float.Lerp(rim[index % rim.Length], rim[(index + 1) % rim.Length], sector - index);
            var breadth = aspect * (1 + skew * u);
            if (lobes) breadth *= 1 - waist * Math.Max(0, 1 - Math.Abs(u - skew) * 2.4f);
            if (u * u + v * v / (breadth * breadth) <= radius * radius) rows[y] |= 1u << x;
        }
        // Discard diagonal specks before assigning ore. Fit the furthest corner
        // inside the placement radius even when one lobe outweighs the other.
        var solid = Components(rows).MaxBy(part => part.Sum(bits => BitOperations.PopCount(bits)))!;
        var unit = new RockBody { Rows = solid, Pitch = 1 };
        return new() { Rows = solid, Pitch = rock.Radius / Math.Max(12.5f, unit.Extent), Source = rock.Id.Value };
    }

    internal bool Fits(Rock rock)
    {
        var equivalent = Pitch * MathF.Sqrt(Count / MathF.PI);
        if (Math.Abs(equivalent - rock.Radius) <= Math.Max(1, rock.Radius * .07f)) return true;
        // Before the first excavation the radius is the placement envelope.
        if (Source != rock.Id.Value) return false;
        var intact = Whole(rock);
        return Pitch == intact.Pitch && Rows.SequenceEqual(intact.Rows);
    }

    public Vector2 AimPoint(Vector2 position, Vector2 observer)
    {
        if (Solid((int)Center.X, (int)Center.Y)) return position;
        // The centre of mass can lie in a hole. Seek a near-central surface cell.
        var near = Grid(observer - position);
        var cell = Cells(Rows).MinBy(i => Vector2.DistanceSquared(Cell(i), Center) +
            .02f * Vector2.DistanceSquared(Cell(i), near));
        return position + Offset(Cell(cell));
    }

    public bool Solid(int x, int y) => (uint)x < Size && (uint)y < Size && (Rows[y] & (1u << x)) != 0;
    internal static Vector2 Cell(int id) => new(id % Size + .5f, id / Size + .5f);
    internal static Vector2 Perp(Vector2 v) => new(-v.Y, v.X);
    private static Vector2 Rotate(Vector2 v, float angle)
    {
        if (angle == 0) return v;
        var (sin, cos) = MathF.SinCos(angle);
        return v * cos + Perp(v) * sin;
    }
    public Vector2 Offset(Vector2 gridPoint) => Rotate((gridPoint - Center) * Pitch, Angle);
    public Vector2 Grid(Vector2 delta) => Center + Rotate(delta, -Angle) / Pitch;
    public Vector2 SurfaceVelocity(Vector2 offset) => Velocity + Perp(offset) * Spin;
    internal void Push(Vector2 impulse, Vector2 offset, float mass)
    {
        Velocity += impulse / mass;
        Spin = Math.Clamp(Spin + Vector2.Dot(Perp(offset), impulse) / (mass * Inertia), -4, 4);
    }

    private Metrics Measure()
    {
        var total = Vector2.Zero;
        int n = 0;
        foreach (var i in Cells(Rows)) { total += Cell(i); n++; }
        var center = total / n;
        float moment = 0, radius = 0;
        foreach (var i in Cells(Rows))
        {
            var d = Cell(i) - center;
            moment += d.LengthSquared() + 1f / 6;
            radius = Math.Max(radius, (Vector2.Abs(d) + new Vector2(.5f)).LengthSquared());
        }
        return new(n, center, MathF.Sqrt(radius) * Pitch, Math.Max(.01f, moment * Pitch * Pitch / n));
    }

    internal static IEnumerable<int> Cells(uint[] rows)
    {
        for (var y = 0; y < Size; y++)
            for (var bits = rows[y]; bits != 0; bits &= bits - 1)
                yield return y * Size + BitOperations.TrailingZeroCount(bits);
    }

    // Exact entry into the occupied grid, including an origin inside the bounding circle.
    public bool Cast(Vector2 origin, Vector2 direction, float reach, out float distance, out int cell)
    {
        var p = Grid(origin);
        var d = Rotate(direction, -Angle) / Pitch;
        distance = 0;
        cell = -1;
        var end = reach;
        if (!Clip(p.X, d.X, ref distance, ref end) || !Clip(p.Y, d.Y, ref distance, ref end)) return false;
        var start = p + d * (distance + .0001f);
        int x = Math.Clamp((int)start.X, 0, Size - 1), y = Math.Clamp((int)start.Y, 0, Size - 1);
        int sx = Math.Sign(d.X), sy = Math.Sign(d.Y);
        var tx = sx == 0 ? float.PositiveInfinity : ((sx > 0 ? x + 1 : x) - p.X) / d.X;
        var ty = sy == 0 ? float.PositiveInfinity : ((sy > 0 ? y + 1 : y) - p.Y) / d.Y;
        while (distance <= end && (uint)x < Size && (uint)y < Size)
        {
            if (Solid(x, y)) { cell = x + y * Size; return true; }
            if (tx < ty) { distance = tx; tx += Math.Abs(1 / d.X); x += sx; }
            else { distance = ty; ty += Math.Abs(1 / d.Y); y += sy; }
        }
        return false;
    }

    private static bool Clip(float origin, float speed, ref float entry, ref float exit)
    {
        if (speed == 0) return origin >= 0 && origin < Size;
        float a = -origin / speed, b = (Size - origin) / speed;
        entry = Math.Max(entry, Math.Min(a, b));
        exit = Math.Min(exit, Math.Max(a, b));
        return entry <= exit;
    }

    // Closest point on solid material to a circle, in the body's frame.
    internal bool Contact(Vector2 delta, float radius, out Vector2 normal, out float penetration, out int cell)
    {
        cell = -1;
        var p = Grid(delta);
        var r = radius / Pitch;
        var closest = r * r;
        var outward = Vector2.Zero;
        for (int y = Math.Max(0, (int)(p.Y - r)); y <= Math.Min(Size - 1, p.Y + r); y++)
        for (int x = Math.Max(0, (int)(p.X - r)); x <= Math.Min(Size - 1, p.X + r); x++)
        {
            if (!Solid(x, y)) continue;
            var q = p - Vector2.Clamp(p, new(x, y), new(x + 1, y + 1));
            if (q.LengthSquared() >= closest) continue;
            closest = q.LengthSquared();
            outward = q;
            cell = y * Size + x;
        }
        normal = closest > 1e-8f ? Rotate(outward / MathF.Sqrt(closest), Angle) :
            delta.LengthSquared() > .0001f ? Vector2.Normalize(delta) : Vector2.UnitX;
        penetration = radius - MathF.Sqrt(closest) * Pitch;
        return closest < r * r;
    }

    internal bool SweptContact(Vector2 delta, Vector2 velocity, float radius, ref float seconds, out Vector2 normal)
    {
        // Sweep against the rounded expansion of each solid cell. Physics
        // queries use the fixed material pose of the current simulation tick.
        var found = SweepGrid(Grid(delta), Rotate(velocity, -Angle) / Pitch, radius, ref seconds, out normal);
        normal = Rotate(normal, Angle);
        return found;
    }

    internal bool ForecastContact(Vector2 delta, Vector2 velocity, float radius, ref float seconds)
    {
        if (Math.Abs(Spin) < .001f || seconds <= 0) return SweptContact(delta, velocity, radius, ref seconds, out _);
        var reach = Extent + radius + 1;
        var v2 = velocity.LengthSquared();
        var entry = 0f;
        var end = seconds;
        if (v2 > .0001f)
        {
            var nearest = -Vector2.Dot(delta, velocity) / v2;
            var cross = (delta + nearest * velocity).LengthSquared();
            if (cross > reach * reach) return false;
            var half = MathF.Sqrt((reach * reach - cross) / v2);
            entry = Math.Max(0, nearest - half);
            end = Math.Min(end, nearest + half);
        }
        if (entry > end) return false;
        var slices = Math.Max(1, (int)MathF.Ceiling((end - entry) * Math.Max(16, Math.Abs(Spin) * 12)));
        Vector2 LocalAt(float t) => Center + Rotate(delta + velocity * t, -Angle - Spin * t) / Pitch;
        var before = LocalAt(entry);
        for (var i = 0; i < slices; i++)
        {
            var from = entry + (end - entry) * i / slices;
            var to = entry + (end - entry) * (i + 1) / slices;
            var after = LocalAt(to);
            var fraction = 1f;
            if (SweepGrid(before, after - before, radius, ref fraction, out _))
            {
                seconds = from + fraction * (to - from);
                return true;
            }
            before = after;
        }
        return false;
    }

    private bool SweepGrid(Vector2 p, Vector2 d, float radius, ref float seconds, out Vector2 normal)
    {
        var r = radius / Pitch;
        var directionLength = d.LengthSquared();
        normal = default;
        var found = false;
        foreach (var cell in Cells(Rows))
        {
            float enter = 0, leave = seconds;
            var min = Cell(cell) - new Vector2(.5f);
            var max = min + Vector2.One;
            var top = min - new Vector2(r);
            var scale = Size / (1 + r * 2);
            if (!Clip((p.X - top.X) * scale, d.X * scale, ref enter, ref leave) ||
                !Clip((p.Y - top.Y) * scale, d.Y * scale, ref enter, ref leave)) continue;
            var point = p + enter * d;
            var closest = Vector2.Clamp(point, min, max);
            var outward = point - closest;
            if (outward.LengthSquared() > r * r + 1e-6f)
            {
                if (directionLength <= 0) continue;
                var start = p - closest;
                var along = Vector2.Dot(start, d);
                var side = start - d * (along / directionLength);
                var reach = r * r - side.LengthSquared();
                if (reach < 0) continue;
                var closestTime = -along / directionLength;
                var half = MathF.Sqrt(reach / directionLength);
                enter = Math.Max(enter, closestTime - half);
                leave = Math.Min(leave, closestTime + half);
                if (enter > leave) continue;
                outward = p + enter * d - closest;
            }
            seconds = enter;
            found = true;
            normal = outward.LengthSquared() > 1e-8f ? Vector2.Normalize(outward) : default;
        }
        return found;
    }

    // The glowing contact of a cutter. Nearby contacts share one scar, which carries the face's heat so far.
    internal void Mark(int cell, float work)
    {
        for (var i = 0; i < Scars.Count; i++)
        {
            if (Vector2.DistanceSquared(Cell(cell), Cell(Scars[i].Cell)) >= 10f) continue;
            Scars[i] = new(cell, work);
            return;
        }
        if (Scars.Count == 16) Scars.RemoveAt(0);
        Scars.Add(new(cell, work));
    }

    internal float Stress(int cell, float work, float limit)
    {
        // Separate faces keep separate work. Nearby impacts feed the same crack.
        int index = -1;
        var best = 10f;
        for (var i = 0; i < Scars.Count; i++)
        {
            var gap = Vector2.DistanceSquared(Cell(cell), Cell(Scars[i].Cell));
            if (gap < best) { index = i; best = gap; }
        }
        if (index >= 0) { work += Scars[index].Work; Scars.RemoveAt(index); }
        if (work < limit)
        {
            if (Scars.Count == 16) Scars.RemoveAt(0);
            Scars.Add(new(cell, work));
        }
        return work;
    }

    // Advance a connected cutting front. A narrow tool favours depth, a rake favours
    // neighbouring surface material. The cohesion field weights each cell's cost and
    // the mineral grain breaks ties, both independently of game RNG.
    internal (RockBody Removed, List<RockBody> Islands) Excise(int start, Vector2 axis, float width, int cells, bool resonate)
    {
        var left = (uint[])Rows.Clone();
        var cut = new uint[Size];
        foreach (var id in CutOrder(start, axis, width, cells, resonate))
        {
            int x = id % Size, y = id / Size;
            left[y] &= ~(1u << x);
            cut[y] |= 1u << x;
        }
        var islands = Components(left).Select(Piece).OrderByDescending(b => b.Count).ToList();
        return (Piece(cut), islands);
    }

    internal IEnumerable<int> CutOrder(int start, Vector2 axis, float width, int cells, bool resonate)
    {
        var queue = new PriorityQueue<int, (float, int)>();
        var visited = new uint[Size];
        var along = Rotate(axis, -Angle);
        var fault = resonate ? WeakSection(Cell(start), along) : default;
        void Visit(int x, int y)
        {
            if (!Solid(x, y)) return;
            var bit = 1u << x;
            if ((visited[y] & bit) != 0) return;
            visited[y] |= bit;
            int id = y * Size + x;
            var offset = Cell(id) - Cell(start);
            var depth = Vector2.Dot(along, offset);
            var cross = Vector2.Dot(Perp(along), offset) / width;
            var grain = (unchecked((uint)(id * 73856093 ^ Source * 19349663)) >> 24) / 255f;
            var cost = depth * depth + cross * cross;
            if (resonate)
            {
                var across = Vector2.Dot(offset, Perp(along));
                var normal = (depth - fault.Depth - fault.Slope * across) / width;
                cost = Math.Min(cost, fault.Depth * fault.Depth + across * across + normal * normal);
            }
            // Porous, weakly bonded material yields first; dense knots resist the front.
            queue.Enqueue(id, (cost * (.89f + .22f * grain) * Cohesion(id), id));
        }
        Visit(start % Size, start / Size);
        while (cells-- > 0 && queue.TryDequeue(out var id, out _))
        {
            int x = id % Size, y = id / Size;
            yield return id;
            if (cells == 0) yield break;
            Visit(x - 1, y); Visit(x + 1, y); Visit(x, y - 1); Visit(x, y + 1);
        }
    }

    // Search the interior for a thin load-bearing section across the bore.
    // Count only solid material. A notch can steer the next split. The priority
    // flood still has to reach this section from the contact with its cell budget.
    private (float Depth, float Slope) WeakSection(Vector2 start, Vector2 along)
    {
        var middle = Vector2.Dot(Center - start, along);
        var best = float.PositiveInfinity;
        (float, float) fault = (middle, 0);
        foreach (var slope in new[] { -.45f, -.22f, 0, .22f, .45f })
        {
            var normal = along - Perp(along) * slope;
            for (var shift = -3; shift <= 3; shift++)
            {
                float depth = middle + shift;
                if (depth < 2) continue;
                float load = .65f * Math.Abs(shift);
                int before = 0, after = 0;
                foreach (var id in Cells(Rows))
                {
                    var d = Vector2.Dot(Cell(id) - start, normal) - depth;
                    load += Math.Max(0, 1 - Math.Abs(d));
                    if (d < 0) before++; else after++;
                }
                if (load >= best || Math.Min(before, after) < Count / 5) continue;
                best = load;
                fault = (depth, slope);
            }
        }
        return fault;
    }

    // A resonating core sheds several recoverable chips. Start at the most
    // widely separated remaining sites and grow connected regions simultaneously.
    internal RockBody[] Crumble(int pieces)
    {
        var cells = Cells(Rows).ToArray();
        var groups = new uint[Math.Min(pieces, cells.Length)][];
        var open = (uint[])Rows.Clone();
        var queue = new Queue<(int Cell, int Group)>();
        void Claim(int x, int y, int group)
        {
            if ((uint)x >= Size || (uint)y >= Size || (open[y] & (1u << x)) == 0) return;
            groups[group][y] |= 1u << x;
            open[y] &= ~(1u << x);
            queue.Enqueue((y * Size + x, group));
        }
        var distances = cells.Select(id => Vector2.DistanceSquared(Cell(id), Center)).ToArray();
        for (var i = 0; i < groups.Length; i++)
        {
            groups[i] = new uint[Size];
            var seed = cells[Array.IndexOf(distances, distances.Max())];
            Claim(seed % Size, seed / Size, i);
            for (var j = 0; j < cells.Length; j++)
            {
                var gap = Vector2.DistanceSquared(Cell(seed), Cell(cells[j]));
                distances[j] = i == 0 ? gap : Math.Min(gap, distances[j]);
            }
        }
        while (queue.TryDequeue(out var current))
        {
            int x = current.Cell % Size, y = current.Cell / Size;
            Claim(x - 1, y, current.Group); Claim(x + 1, y, current.Group);
            Claim(x, y - 1, current.Group); Claim(x, y + 1, current.Group);
        }
        return groups.Select(Piece).OrderBy(b => b.Count).ToArray();
    }

    // The largest connected part of a set of removed cells, as a free body.
    internal RockBody Chip(uint[] rows) =>
        Piece(Components((uint[])rows.Clone()).MaxBy(part => part.Sum(bits => BitOperations.PopCount(bits)))!);

    private RockBody Piece(uint[] rows)
    {
        var part = new RockBody { Rows = rows, Pitch = Pitch, Source = Source, Angle = Angle, Spin = Spin };
        part.Velocity = SurfaceVelocity(Offset(part.Center));
        foreach (var s in Scars)
            if (part.Solid(s.Cell % Size, s.Cell / Size)) part.Scars.Add(s);
        return part;
    }

    private static IEnumerable<uint[]> Components(uint[] remaining)
    {
        var queue = new Queue<int>();
        for (int row = 0; row < Size; row++)
        while (remaining[row] != 0)
        {
            var region = new uint[Size];
            void Take(int x, int y)
            {
                if ((uint)x >= Size || (uint)y >= Size || (remaining[y] & (1u << x)) == 0) return;
                remaining[y] &= ~(1u << x);
                region[y] |= 1u << x;
                queue.Enqueue(y * Size + x);
            }
            Take(BitOperations.TrailingZeroCount(remaining[row]), row);
            while (queue.TryDequeue(out var i))
            {
                int x = i % Size, y = i / Size;
                Take(x - 1, y); Take(x + 1, y); Take(x, y - 1); Take(x, y + 1);
            }
            yield return region;
        }
    }

    internal bool Valid() => Rows is { Length: Size } && Rows.All(r => r < 1u << Size) &&
        Components((uint[])Rows.Clone()).Count() == 1 && Pitch is > 0 and <= 8 && Source > 0 &&
        float.IsFinite(Angle) && Math.Abs(Spin) <= 4 && Velocity.LengthSquared() <= 1e8f &&
        Scars is { Count: <= 16 } && Scars.All(s => s.Cell >= 0 && Solid(s.Cell % Size, s.Cell / Size)
            && s.Work is > 0 and < 100);
}

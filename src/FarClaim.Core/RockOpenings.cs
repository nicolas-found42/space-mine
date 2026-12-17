using System.Numerics;

namespace FarClaim.Core;

// How a ship of a given clearance can use an empty region inside a rock's hull.
// A pocket is sealed; a tight opening admits a beam but not the hull; a recess
// admits the hull through one mouth; a passage connects two distinct mouths.
public enum OpeningKind { Pocket, Tight, Recess, Passage }

// Centroid and mouths are in the primary body's grid coordinates and may lie
// outside it when a neighbouring remnant is included. Mask holds the cells
// of the region that fall inside the primary grid.
public sealed record RockOpening(OpeningKind Kind, Vector2 Centroid, int Cells, Vector2[] Mouths, uint[] Mask)
{
    public bool Overlaps(uint[] cells)
    {
        for (var y = 0; y < RockBody.Size; y++)
            if ((Mask[y] & cells[y]) != 0) return true;
        return false;
    }
}

public sealed partial class RockBody
{
    private const float MinimumDepth = 1.5f;
    private const int MaximumOpeningGrid = 96;
    private (float Radius, RockOpening[] Openings)? openings;

    // Research note 28: expand the solid mask by the ship's clearance and flood the
    // exterior. Rows never change after construction, so one result per clearance holds.
    // In this 2D field a cut that opens both faces separates the body, so a single body
    // holds recesses and pockets; passages appear between remnants (see the overload).
    public IReadOnlyList<RockOpening> ClassifyOpenings(float shipRadius)
    {
        shipRadius = float.IsFinite(shipRadius) ? Math.Max(0, shipRadius) : 0;
        if (openings is { } cached && cached.Radius == shipRadius) return cached.Openings;
        var result = ClassifyOpenings(Vector2.Zero, [], shipRadius);
        openings = (shipRadius, result);
        return result;
    }

    // Judge openings against the instantaneous solids of this body and nearby
    // remnants, sampled onto this body's grid at its pitch and rotation.
    public RockOpening[] ClassifyOpenings(Vector2 position, IEnumerable<(RockBody Body, Vector2 Position)> neighbours, float shipRadius)
    {
        shipRadius = float.IsFinite(shipRadius) ? Math.Max(0, shipRadius) : 0;
        var r = shipRadius / Pitch;
        var others = neighbours.Where(n => n.Body != this).ToArray();
        float minX = 0, minY = 0, maxX = Size, maxY = Size;
        foreach (var (body, at) in others)
        {
            var g = Grid(at - position);
            var reach = body.Extent / Pitch + 1;
            (minX, minY) = (Math.Min(minX, g.X - reach), Math.Min(minY, g.Y - reach));
            (maxX, maxY) = (Math.Max(maxX, g.X + reach), Math.Max(maxY, g.Y + reach));
        }
        var pad = (int)MathF.Ceiling(r) + 2;
        int left = Math.Max((int)MathF.Floor(minX), -MaximumOpeningGrid / 2) - pad;
        int top = Math.Max((int)MathF.Floor(minY), -MaximumOpeningGrid / 2) - pad;
        int w = Math.Min((int)MathF.Ceiling(maxX), Size + MaximumOpeningGrid / 2) + pad - left;
        int h = Math.Min((int)MathF.Ceiling(maxY), Size + MaximumOpeningGrid / 2) + pad - top;
        var solid = new bool[w * h];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            int gx = x + left, gy = y + top;
            var filled = Solid(gx, gy);
            if (!filled && others.Length > 0)
            {
                var world = position + Offset(new(gx + .5f, gy + .5f));
                foreach (var (body, at) in others)
                {
                    var local = body.Grid(world - at);
                    if (body.Solid((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y))) { filled = true; break; }
                }
            }
            solid[y * w + x] = filled;
        }
        return Classify(solid, w, h, left, top, r);
    }

    private static RockOpening[] Classify(bool[] solid, int w, int h, int left, int top, float r)
    {
        const byte Exterior = 0, SolidCell = 1, Interior = 2;
        var hull = Hull(solid, w, h);
        var kind = new byte[w * h];
        var free = new bool[w * h];
        var reach = (int)MathF.Ceiling(r);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var index = y * w + x;
            var p = new Vector2(x + .5f, y + .5f);
            kind[index] = solid[index] ? SolidCell : InsideHull(hull, p) ? Interior : Exterior;
            if (solid[index]) continue;
            var clear = true;
            // The same rounded-square test the hull contact uses, in grid units.
            for (var sy = Math.Max(0, y - reach); sy <= Math.Min(h - 1, y + reach) && clear; sy++)
            for (var sx = Math.Max(0, x - reach); sx <= Math.Min(w - 1, x + reach) && clear; sx++)
                clear = !solid[sy * w + sx] || (p - Vector2.Clamp(p, new(sx, sy), new(sx + 1, sy + 1))).LengthSquared() >= r * r;
            free[index] = clear;
        }

        // Free exterior space the ship can reach from beyond the rock.
        var outside = new bool[w * h];
        var queue = new Queue<int>();
        for (var i = 0; i < w * h; i++)
            if ((i % w == 0 || i / w == 0 || i % w == w - 1 || i / w == h - 1) && free[i] && kind[i] == Exterior)
            {
                outside[i] = true;
                queue.Enqueue(i);
            }
        Flood(queue, w, h, i => kind[i] == Exterior && free[i], outside);

        Vector2 GridPoint(int cell) => new(cell % w + left + .5f, cell / w + top + .5f);
        var region = new int[w * h];
        Array.Fill(region, -1);
        var result = new List<RockOpening>();
        for (var seed = 0; seed < w * h; seed++)
        {
            if (kind[seed] != Interior || region[seed] != -1) continue;
            var id = result.Count;
            var cells = new List<int> { seed };
            region[seed] = id;
            for (var k = 0; k < cells.Count; k++)
                foreach (var next in Neighbors(cells[k], w, h))
                    if (kind[next] == Interior && region[next] == -1) { region[next] = id; cells.Add(next); }
            // Gaps between a stepped outline and its hull are surface texture, not openings.
            if (cells.Max(cell => Depth(hull, new(cell % w + .5f, cell / w + .5f))) < MinimumDepth)
            {
                foreach (var cell in cells) region[cell] = int.MaxValue;
                continue;
            }

            // Mouths are exterior cells beside the region, grouped where they touch.
            var mouth = new Dictionary<int, int>();
            foreach (var cell in cells)
                foreach (var next in Neighbors(cell, w, h))
                    if (kind[next] == Exterior) mouth.TryAdd(next, -1);
            var groups = new List<List<int>>();
            foreach (var start in mouth.Keys.ToArray())
            {
                if (mouth[start] >= 0) continue;
                var group = new List<int> { start };
                mouth[start] = groups.Count;
                for (var k = 0; k < group.Count; k++)
                    for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        int nx = group[k] % w + dx, ny = group[k] / w + dy;
                        if ((uint)nx >= w || (uint)ny >= h) continue;
                        if (mouth.TryGetValue(ny * w + nx, out var owner) && owner < 0) { mouth[ny * w + nx] = groups.Count; group.Add(ny * w + nx); }
                    }
                groups.Add(group);
            }

            var opening = OpeningKind.Pocket;
            if (groups.Count > 0)
            {
                opening = OpeningKind.Tight;
                // Fly only through the region and its mouths, entering where open space reaches.
                for (var g = 0; g < groups.Count && opening != OpeningKind.Passage; g++)
                {
                    var seen = new bool[w * h];
                    queue.Clear();
                    foreach (var cell in groups[g])
                        if (outside[cell]) { seen[cell] = true; queue.Enqueue(cell); }
                    Flood(queue, w, h, i => free[i] && (region[i] == id || mouth.ContainsKey(i)), seen);
                    if (opening == OpeningKind.Tight && cells.Any(cell => seen[cell])) opening = OpeningKind.Recess;
                    for (var other = 0; other < groups.Count; other++)
                        if (other != g && groups[other].Any(cell => seen[cell] && outside[cell])) opening = OpeningKind.Passage;
                }
            }
            var mask = new uint[Size];
            var sum = Vector2.Zero;
            foreach (var cell in cells)
            {
                var p = GridPoint(cell);
                sum += p;
                int x = (int)p.X, y = (int)MathF.Floor(p.Y);
                if ((uint)x < Size && (uint)y < Size && p.X >= 0) mask[y] |= 1u << x;
            }
            var mouths = groups.Select(group => group.Aggregate(Vector2.Zero, (total, cell) => total + GridPoint(cell)) / group.Count).ToArray();
            result.Add(new(opening, sum / cells.Count, cells.Count, mouths, mask));
        }
        return [.. result];
    }

    private static void Flood(Queue<int> queue, int w, int h, Func<int, bool> open, bool[] seen)
    {
        while (queue.Count > 0)
            foreach (var next in Neighbors(queue.Dequeue(), w, h))
                if (!seen[next] && open(next)) { seen[next] = true; queue.Enqueue(next); }
    }

    private static IEnumerable<int> Neighbors(int i, int w, int h)
    {
        int x = i % w, y = i / w;
        if (x > 0) yield return i - 1;
        if (x < w - 1) yield return i + 1;
        if (y > 0) yield return i - w;
        if (y < h - 1) yield return i + w;
    }

    // Convex hull of the occupied cell corners, counter-clockwise.
    private static Vector2[] Hull(bool[] solid, int w, int h)
    {
        var points = new SortedSet<(int X, int Y)>();
        for (var i = 0; i < solid.Length; i++)
        {
            if (!solid[i]) continue;
            int x = i % w, y = i / w;
            points.Add((x, y)); points.Add((x + 1, y)); points.Add((x, y + 1)); points.Add((x + 1, y + 1));
        }
        var sorted = points.ToArray();
        if (sorted.Length < 3) return [];
        static long Cross((int X, int Y) o, (int X, int Y) a, (int X, int Y) b) =>
            (long)(a.X - o.X) * (b.Y - o.Y) - (long)(a.Y - o.Y) * (b.X - o.X);
        var hull = new (int X, int Y)[sorted.Length * 2];
        var k = 0;
        foreach (var p in sorted)
        {
            while (k >= 2 && Cross(hull[k - 2], hull[k - 1], p) <= 0) k--;
            hull[k++] = p;
        }
        for (int i = sorted.Length - 2, lower = k + 1; i >= 0; i--)
        {
            while (k >= lower && Cross(hull[k - 2], hull[k - 1], sorted[i]) <= 0) k--;
            hull[k++] = sorted[i];
        }
        return [.. hull.Take(k - 1).Select(p => new Vector2(p.X, p.Y))];
    }

    private static float Depth(Vector2[] hull, Vector2 p)
    {
        var depth = float.PositiveInfinity;
        for (var i = 0; i < hull.Length; i++)
        {
            Vector2 a = hull[i], edge = hull[(i + 1) % hull.Length] - a;
            depth = Math.Min(depth, (edge.X * (p.Y - a.Y) - edge.Y * (p.X - a.X)) / edge.Length());
        }
        return depth;
    }

    private static bool InsideHull(Vector2[] hull, Vector2 p) => hull.Length >= 3 && Depth(hull, p) >= 0;
}

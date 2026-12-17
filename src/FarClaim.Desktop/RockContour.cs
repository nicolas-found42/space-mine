using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Research note 27: marching squares turn the baked opacity of a cut rock into closed
// outline loops, so the rim reads as one continuous edge at close zoom. Render only: the
// collision mask stays the cell grid.
internal static class RockContour
{
    public static Vector2[][] Trace(byte[] opacity, int size, byte level = 128, float tolerance = .45f)
    {
        float At(int x, int y) => (uint)x < (uint)size && (uint)y < (uint)size ? opacity[y * size + x] : 0;
        bool Inside(int x, int y) => At(x, y) >= level;
        // Edge keys: 2 * corner + 0 for the edge to the right, + 1 for the edge below.
        // The grid runs one sample past each side so loops close against empty space.
        var span = size + 2;
        int Key(int x, int y, int down) => ((y + 1) * span + x + 1) * 2 + down;
        Vector2 Cross(int ax, int ay, int bx, int by)
        {
            float a = At(ax, ay), b = At(bx, by);
            var t = Math.Abs(b - a) < 1e-3f ? .5f : Math.Clamp((level - a) / (b - a), 0, 1);
            return new Vector2(ax + (bx - ax) * t + .5f, ay + (by - ay) * t + .5f);
        }
        var next = new Dictionary<int, int>();
        var point = new Dictionary<int, Vector2>();
        void Link(int from, int to) => next[from] = to;
        for (var y = -1; y < size; y++)
        for (var x = -1; x < size; x++)
        {
            var mask = (Inside(x, y) ? 1 : 0) | (Inside(x + 1, y) ? 2 : 0) | (Inside(x + 1, y + 1) ? 4 : 0) | (Inside(x, y + 1) ? 8 : 0);
            if (mask is 0 or 15) continue;
            int top = Key(x, y, 0), right = Key(x + 1, y, 1), bottom = Key(x, y + 1, 0), left = Key(x, y, 1);
            point.TryAdd(top, Cross(x, y, x + 1, y));
            point.TryAdd(right, Cross(x + 1, y, x + 1, y + 1));
            point.TryAdd(bottom, Cross(x, y + 1, x + 1, y + 1));
            point.TryAdd(left, Cross(x, y, x, y + 1));
            // Segments run with solid on their left in screen space (+Y down), so every loop
            // winds the same way and saddles resolve by the cell average.
            var joined = (At(x, y) + At(x + 1, y) + At(x + 1, y + 1) + At(x, y + 1)) / 4 >= level;
            switch (mask)
            {
                case 1: Link(left, top); break;
                case 2: Link(top, right); break;
                case 3: Link(left, right); break;
                case 4: Link(right, bottom); break;
                case 5: if (joined) { Link(left, bottom); Link(right, top); } else { Link(left, top); Link(right, bottom); } break;
                case 6: Link(top, bottom); break;
                case 7: Link(left, bottom); break;
                case 8: Link(bottom, left); break;
                case 9: Link(bottom, top); break;
                case 10: if (joined) { Link(top, left); Link(bottom, right); } else { Link(top, right); Link(bottom, left); } break;
                case 11: Link(bottom, right); break;
                case 12: Link(right, left); break;
                case 13: Link(right, top); break;
                case 14: Link(top, left); break;
            }
        }
        var loops = new List<Vector2[]>();
        var seen = new HashSet<int>();
        foreach (var start in next.Keys.Order())
        {
            if (seen.Contains(start)) continue;
            var loop = new List<Vector2>();
            var key = start;
            while (seen.Add(key) && next.TryGetValue(key, out var following))
            {
                loop.Add(point[key]);
                key = following;
            }
            if (key == start && loop.Count >= 3) loops.Add(Simplify(loop, tolerance));
        }
        return [.. loops];
    }

    // Drops vertices that sit within the tolerance of the chord between their kept neighbours.
    private static Vector2[] Simplify(List<Vector2> loop, float tolerance)
    {
        var kept = new List<Vector2> { loop[0] };
        for (var i = 1; i < loop.Count; i++)
        {
            var from = kept[^1];
            var to = loop[(i + 1) % loop.Count];
            var chord = to - from;
            var length = chord.Length();
            var off = length < 1e-4f ? Vector2.Distance(loop[i], from)
                : Math.Abs(chord.X * (loop[i].Y - from.Y) - chord.Y * (loop[i].X - from.X)) / length;
            if (off > tolerance) kept.Add(loop[i]);
        }
        return [.. kept];
    }
}

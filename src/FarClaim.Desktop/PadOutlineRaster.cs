using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Turns a traced controller outline into a smooth alpha mask once per size. Each stroke is drawn as a
// round-capped line by its distance to the path, so joints stay as clean as the source art. The inside
// becomes a faint body fill, which gives the drawing its silhouette.
internal static class PadOutlineRaster
{
    public const int Margin = 4;

    public static byte[] Render(PadOutline outline, int width, int height, float stroke, byte body)
    {
        var half = new Vector2((width - Margin * 2) / 2f, (height - Margin * 2) / 2f);
        var center = new Vector2(width / 2f, height / 2f);
        var line = new float[width * height];
        var radius = stroke / 2;
        foreach (var path in outline.Strokes)
        {
            for (var i = 2; i + 1 < path.Length; i += 2)
            {
                var a = center + new Vector2(path[i - 2], path[i - 1]) * half;
                var b = center + new Vector2(path[i], path[i + 1]) * half;
                var left = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, b.X) - radius - 1));
                var right = Math.Min(width - 1, (int)MathF.Ceiling(MathF.Max(a.X, b.X) + radius + 1));
                var top = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, b.Y) - radius - 1));
                var bottom = Math.Min(height - 1, (int)MathF.Ceiling(MathF.Max(a.Y, b.Y) + radius + 1));
                var span = b - a;
                var length = span.LengthSquared();
                for (var y = top; y <= bottom; y++)
                for (var x = left; x <= right; x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    var t = length > 0 ? Math.Clamp(Vector2.Dot(p - a, span) / length, 0, 1) : 0;
                    var coverage = Math.Clamp(radius + .5f - Vector2.Distance(p, a + span * t), 0, 1);
                    ref var cell = ref line[y * width + x];
                    if (coverage > cell) cell = coverage;
                }
            }
        }
        // A pixel is inside the body when the outline lies on both sides of it along its row and along
        // its column. That holds for a controller's silhouette, including the gap between the grips,
        // and does not leak through the small gaps where separate strokes meet in the source art.
        var rowStart = Enumerable.Repeat(int.MaxValue, height).ToArray();
        var rowEnd = Enumerable.Repeat(-1, height).ToArray();
        var columnStart = Enumerable.Repeat(int.MaxValue, width).ToArray();
        var columnEnd = Enumerable.Repeat(-1, width).ToArray();
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            if (line[y * width + x] < .5f) continue;
            rowStart[y] = Math.Min(rowStart[y], x);
            rowEnd[y] = Math.Max(rowEnd[y], x);
            columnStart[x] = Math.Min(columnStart[x], y);
            columnEnd[x] = Math.Max(columnEnd[x], y);
        }
        bool Inside(int x, int y) => x > rowStart[y] && x < rowEnd[y] && y > columnStart[x] && y < columnEnd[x];
        var alpha = new byte[line.Length];
        for (var i = 0; i < alpha.Length; i++)
            alpha[i] = (byte)Math.Max(line[i] * 255 + .5f, Inside(i % width, i / width) ? body : 0);
        return alpha;
    }
}

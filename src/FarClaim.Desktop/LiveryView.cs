using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawLivery(Ship ship, Vector2 center, Vector2 forward, Vector2 across, float size)
    {
        var scheme = ship.Fit.Paintwork;
        var modular = ship.Fit.Frame.Layout.Custom;
        var baseColor = Procedural.Pigment(scheme.Hull, Procedural.Banners[(int)ship.Banner]);
        var accent = Procedural.Pigment(scheme.Trim, new Color(192, 168, 124));
        var rail = Ink.Mix(baseColor, new Color(56, 65, 73), .67f);
        Vector2 At(Vector2 point) => center + forward * point.X + across * point.Y;
        void Stroke(Vector2 from, Vector2 to, float width, Color ink) =>
            draw.Line(At(from), At(to), ink, size * width);

        for (var side = -1; side <= 1; side += 2)
        {
            var edge = LiveryRail(ship, side, -.20f);
            var root = edge - new Vector2(0, side * .021f);
            if (scheme.Wings != Vanes.Stock)
            {
                var sweep = scheme.Wings switch { Vanes.Swept => -.086f, Vanes.Straight => .014f, _ => .068f };
                var tip = edge + new Vector2(sweep, side * (modular ? .044f : .083f));
                Stroke(root, tip, .053f, Ink.Background);
                Stroke(root, tip, .041f, rail);
                var inboard = new Vector2(0, -side * .010f);
                Stroke(root + inboard, tip + inboard, .012f, accent);
                Stroke(tip - new Vector2(.025f, 0), tip + new Vector2(.013f, 0), .020f, rail);
                if (scheme.Wings == Vanes.Salvaged)
                    Stroke(root - new Vector2(.043f, 0), tip, .011f, rail);
            }
            if (scheme.Nose == Prow.Fork)
            {
                var stem = modular ? new Vector2(.147f, side * .034f) : LiveryRail(ship, side, .70f);
                var tip = stem + new Vector2(modular ? .076f : .090f, side * .009f);
                Stroke(stem, tip, .033f, Ink.Background);
                Stroke(stem, tip, .020f, rail);
                Stroke(Vector2.Lerp(stem, tip, .46f), tip, .009f, accent);
            }
            if (scheme.Trim != Paint.Factory)
            {
                var trimRoot = root - new Vector2(0, side * .011f);
                Stroke(trimRoot - new Vector2(.039f, 0), trimRoot + new Vector2(.046f, 0), .010f, accent);
            }
            if (scheme.Mark == Marking.Racing)
                Stroke(root - new Vector2(.031f, 0), root + new Vector2(.035f, 0), .015f, accent);
            if (scheme.Mark == Marking.Chevron)
                Stroke(root - new Vector2(.032f, 0), root + new Vector2(.030f, -side * .028f), .016f, accent);
        }
        if (scheme.Nose == Prow.Survey)
        {
            var sensor = modular ? new Vector2(.191f, 0) : LiveryRail(ship, -1, .64f);
            Stroke(sensor - new Vector2(.039f, 0), sensor + new Vector2(.051f, 0), .040f, Ink.Background);
            Stroke(sensor - new Vector2(.032f, 0), sensor + new Vector2(.043f, 0), .023f, rail);
            Stroke(sensor + new Vector2(.040f, -.018f), sensor + new Vector2(.040f, .018f), .014f, accent);
        }
        var stern = modular ? -.151f : -.12f;
        var bandHalfWidth = modular ? .043f : .064f;
        if (scheme.Mark == Marking.Band)
            Stroke(new(stern, -bandHalfWidth), new(stern, bandHalfWidth), .026f, accent);
        if (scheme.Mark == Marking.Hazard)
        {
            for (var i = -1; i <= 1; i++)
            {
                var x = stern + i * .031f;
                Stroke(new(x - .012f, -bandHalfWidth), new(x + .012f, bandHalfWidth), .012f, accent);
            }
        }
        if (scheme.Badge != Insignia.None)
            DrawBadge(scheme.Badge, At(new(stern, 0)), forward, across, size * (modular ? .64f : .82f), accent);
    }

    private static Vector2 LiveryRail(Ship ship, int side, float station)
    {
        var layout = ship.Fit.Frame.Layout;
        if (!layout.Custom) return Procedural.StockFrameSocket(ship.Banner, ship.Hull, side, station);
        var row = side < 0 ? 0 : HullLayout.Height - 1;
        var bestCell = HullLayout.Bridge;
        var nearest = float.PositiveInfinity;
        for (var column = 0; column < HullLayout.Width; column++)
        {
            var cell = row * HullLayout.Width + column;
            if (!layout.Occupied(cell)) cell = HullLayout.Width + column;
            if (!layout.Occupied(cell)) continue;
            var x = HullFootprint.Offset(cell).X;
            var priority = MathF.Abs(x - station * 2f);
            if (cell / HullLayout.Width != row) priority += .66f;
            if (priority >= nearest) continue;
            bestCell = cell;
            nearest = priority;
        }
        var offset = HullFootprint.Offset(bestCell);
        // Seat the attachment inside the armor bevel on each actual occupied side.
        return (offset + new Vector2(0, side * .34f)) * .151f;
    }

    private void DrawBadge(Insignia badgeShape, Vector2 badge, Vector2 forward, Vector2 across, float size, Color accent)
    {
        draw.Circle(badge, .046f * size, Ink.Background, .068f * size, 12);
        if (badgeShape == Insignia.Star)
        {
            for (var i = 0; i < 3; i++)
            {
                var spoke = (forward * MathF.Cos(i * MathF.PI / 3) + across * MathF.Sin(i * MathF.PI / 3)) * .052f;
                draw.Line(badge - spoke, badge + spoke, accent, .015f * size);
            }
        }
        else draw.Circle(badge, .05f * size, accent, .014f * size, badgeShape == Insignia.Diamond ? 4 : 16);
    }
}

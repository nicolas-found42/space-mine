using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawLivery(Livery scheme, Vector2 center, Vector2 forward, Vector2 across, float size)
    {
        var baseColor = Procedural.Pigment(scheme.Hull, Procedural.Banners[(int)Banner.Freehold]);
        var accent = Procedural.Pigment(scheme.Trim, Ink.Text);
        var rail = Ink.Mix(baseColor, Ink.Panel, .55f);
        Vector2 At(float x, float y) => center + forward * x + across * y;
        void Stroke(float x, float y, float x2, float y2, float width, Color ink) =>
            draw.Line(At(x, y), At(x2, y2), ink, size * width);

        for (var side = -1; side <= 1; side += 2)
        {
            if (scheme.Wings != Vanes.Stock)
            {
                var tip = scheme.Wings switch { Vanes.Swept => -.32f, Vanes.Straight => .03f, _ => .19f };
                Stroke(0, .17f * side, tip, .42f * side, .11f, Ink.Background);
                Stroke(0, .17f * side, tip, .42f * side, .09f, rail);
                Stroke(.02f, .21f * side, tip + .02f, .41f * side, .025f, baseColor);
                Stroke(tip - .055f, .416f * side, tip + .052f, .416f * side, .04f, accent);
                if (scheme.Wings == Vanes.Salvaged)
                    Stroke(-.24f, .19f * side, tip, .405f * side, .023f, accent);
            }
            if (scheme.Engines != Nozzles.Stock)
            {
                var y = .135f * side;
                Stroke(-.23f, y, -.445f, y, .107f, rail);
                Stroke(-.245f, y, -.397f, y, .054f, baseColor);
                Stroke(-.412f, y, -.438f, y, .084f, accent);
                if (scheme.Engines == Nozzles.Cluster)
                    Stroke(-.30f, .05f * side, -.49f, .05f * side, .05f, accent);
            }
            if (scheme.Nose == Prow.Fork)
            {
                Stroke(.13f, .16f * side, .47f, .12f * side, .066f, rail);
                Stroke(.22f, .15f * side, .47f, .12f * side, .026f, accent);
            }
            if (scheme.Trim != Paint.Factory)
                Stroke(-.26f, .205f * side, .11f, .205f * side, .026f, accent);
            if (scheme.Mark == Marking.Racing) Stroke(-.29f, .075f * side, .12f, .075f * side, .027f, accent);
            if (scheme.Mark == Marking.Chevron) Stroke(-.15f, .18f * side, -.026f, 0, .043f, accent);
        }
        if (scheme.Nose == Prow.Survey)
        {
            Stroke(.14f, 0, .44f, 0, .048f, baseColor);
            Stroke(.44f, -.075f, .44f, .075f, .028f, accent);
            draw.Glow(At(.44f, 0), size * .16f, Ink.Alpha(accent, 120));
        }
        if (scheme.Mark == Marking.Band) Stroke(-.12f, -.17f, -.12f, .17f, .075f, accent);
        if (scheme.Mark == Marking.Hazard)
            for (var i = 0; i < 4; i++)
                Stroke(-.26f + i * .057f, .13f, -.17f + i * .057f, -.13f, .026f, accent);
        if (scheme.Badge == Insignia.None) return;
        DrawBadge(scheme.Badge, At(-.12f, 0), forward, across, size, accent);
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

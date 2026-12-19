using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawDetails(Livery look)
    {
        var d = look.Details;
        void Pick(int column, int row, string title, string value, HullDetails next)
        {
            var x = 62 + column * 462;
            var y = 365 + row * 57;
            Label(title, x, y + 11);
            Button(new(x + 141, y, 236, 40), value.ToUpperInvariant(),
                () => Draft = Draft with { Paintwork = look with { Details = next } });
        }
        Pick(0, 0, "PORT", d.Port.ToString(), d with { Port = NextEnum(d.Port) });
        Pick(1, 0, "STARBOARD", d.Starboard.ToString(), d with { Starboard = NextEnum(d.Starboard) });
        Pick(0, 1, "PAIR PARTS", "MATCH PORT", d with { Starboard = d.Port });
        Pick(1, 1, "SERVICE", d.Service ? "SHOW BARS" : "HIDDEN", d with { Service = !d.Service });
        Pick(0, 2, "DECAL COLOR", d.Ink.ToString(), d with { Ink = NextEnum(d.Ink) });
        Pick(1, 2, "PLACEMENT", d.Position.ToString(), d with { Position = NextEnum(d.Position) });
        Pick(0, 3, "DECAL", d.Decal.ToString(), d with { Decal = NextEnum(d.Decal) });
        Pick(1, 3, "ANGLE", d.Tilt.ToString(), d with { Tilt = NextEnum(d.Tilt) });
        Pick(0, 4, "MIRROR", d.Mirror ? "PAIRED" : "SINGLE", d with { Mirror = !d.Mirror });
        Pick(1, 4, "SIZE", d.Size.ToString(), d with { Size = NextEnum(d.Size) });
        Label("Service bars at 1, 50, 250 and 1,000 t delivered by this ship.", 62, 649, Ink.Amber);
        Label("Side parts and markings are cosmetic.", 62, 681);
        Button(new(665, 653, 236, 40), "BACK TO PAINT", () => detailing = false);
    }

    private void DrawHullDetails(Ship ship, Vector2 center, Vector2 forward, Vector2 across, float size)
    {
        var d = ship.Fit.Paintwork.Details;
        var modular = ship.Fit.Frame.Layout.Custom;
        var color = Procedural.Pigment(d.Ink, Ink.Text);
        var trim = Procedural.Pigment(ship.Fit.Paintwork.Trim, Ink.Dim);
        for (var side = -1; side <= 1; side += 2)
        {
            var axis = across * side;
            var socket = LiveryRail(ship, side, -.44f);
            var stem = center + forward * socket.X + across * socket.Y;
            var reach = modular ? .050f : .087f;
            var tip = stem + axis * reach;
            var part = side < 0 ? d.Port : d.Starboard;
            if (part != Fairing.None) draw.Line(stem, tip, trim, size * .036f);
            switch (part)
            {
                case Fairing.Truss:
                    draw.Line(tip, stem + forward * .051f, trim, size * .022f);
                    draw.Line(tip, stem - forward * .051f, trim, size * .022f);
                    break;
                case Fairing.Dish:
                    draw.Circle(tip, size * reach * .66f, trim, size * .018f, 12);
                    draw.Line(tip, tip + forward * reach * .84f, Ink.Text, size * .012f);
                    break;
                case Fairing.Skid:
                case Fairing.Float:
                    var a = tip - forward * reach * 1.25f;
                    var b = tip + forward * reach;
                    draw.Line(a, b, Ink.Background, size * reach * (part == Fairing.Float ? 1.25f : .76f));
                    draw.Line(a, b, trim, size * reach * (part == Fairing.Float ? .97f : .46f));
                    draw.Line(a + forward * reach * .38f, b, Ink.Text, size * .010f);
                    break;
            }
            if (d.Decal == Stencil.None || !d.Mirror && side > 0) continue;
            var station = d.Position switch { Placement.Bow => .62f, Placement.Aft => -.55f, _ => 0f };
            var decal = LiveryRail(ship, side, station);
            var origin = center + forward * decal.X + across * decal.Y - axis * (modular ? .028f : .014f);
            var tilt = d.Tilt switch { Angle.Rising => .7854f, Angle.Falling => -.7854f, Angle.Upright => 1.5708f, _ => 0 };
            var span = d.Size switch { Scale.Large => .084f, Scale.Small => .04f, _ => .06f };
            if (modular) span *= .53f;
            var u = (forward * MathF.Cos(tilt) + axis * MathF.Sin(tilt)) * span;
            var v = (axis * MathF.Cos(tilt) - forward * MathF.Sin(tilt)) * span;
            void Line(Vector2 from, Vector2 to) => draw.Line(origin + from, origin + to, color, size * span * .35f);
            if (d.Decal is Stencil.Arrow or Stencil.Kite)
            {
                Line(v, u); Line(-v, u);
                if (d.Decal == Stencil.Kite) { Line(v, -u); Line(-v, -u); }
            }
            else if (d.Decal == Stencil.Cross) { Line(-u, u); Line(-v, v); }
            else { Line(-u - v * .5f, u - v * .5f); Line(-u + v * .5f, u + v * .5f); }
        }
        for (var i = 0; i < d.ServiceBars(ship.TonsDelivered); i++)
        {
            var mark = modular ? center - forward * (.191f - i * .024f) : center - forward * (.30f - i * .032f);
            var half = across * (modular ? .026f : .047f);
            draw.Line(mark - half, mark + half, Ink.Amber, size * .012f);
        }
    }
}

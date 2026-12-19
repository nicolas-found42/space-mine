using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class Procedural
{
    private static Texture2D HomeStationTile(GraphicsDevice device)
    {
        var tile = new Tile(HomeStationSize, 0x51A7, surfaceSheen: .35f, weathering: .33f);
        new StationPainter(tile, Banners[(int)Banner.Freehold]).WakeExchange();
        return tile.Upload(device);
    }

    private static Texture2D StationTile(GraphicsDevice device, Banner banner)
    {
        var tile = new Tile(384, (int)banner * 53 + 17, surfaceSheen: .30f, weathering: .32f);
        var yard = new StationPainter(tile, Banners[(int)banner]);
        switch (banner)
        {
            case Banner.Meridian: yard.Meridian(); break;
            case Banner.Cinder: yard.Cinder(); break;
            case Banner.Vesper: yard.Vesper(); break;
            default: yard.Worksite(); break;
        }
        return tile.Upload(device);
    }

    private static void ColonyBerth(Tile tile, Color paint) => new StationPainter(tile, paint).Worksite();

    // Stations bake once per palette. The silhouette, material hierarchy and upper-left key are painted
    // through the same relief rasterizer as the ships. Cast faces are actual polygons offset from roofs.
    private sealed class StationPainter(Tile tile, Color paint)
    {
        private static readonly Color Void = new(14, 22, 32);
        private static readonly Color Skirt = new(34, 46, 57);
        private static readonly Color Girder = new(66, 82, 92);
        private static readonly Color Steel = new(114, 132, 139);
        private static readonly Color Zinc = new(158, 172, 172);
        private static readonly Color Ceramic = new(202, 198, 178);
        private static readonly Color Copper = new(145, 106, 65);
        private static readonly Color Window = new(244, 193, 117);
        private static readonly Color Utility = new(164, 222, 225);

        private static Vector2 Radial(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

        private void Shape(Color color, ReadOnlySpan<Vector2> vertices)
        {
            var points = new (float X, float Y)[vertices.Length];
            for (var i = 0; i < vertices.Length; i++)
                points[i] = (vertices[i].X, vertices[i].Y);
            tile.Polygon(color, points);
        }

        private void Block(Vector2 center, float angle, float length, float width, Color color, float depth = 0f)
        {
            var u = Radial(angle) * (length * .5f);
            var v = new Vector2(-u.Y, u.X) * (width / length);
            var cut = MathF.Min(length, width) * .24f;
            var a = u * (1f - 2f * cut / length);
            var b = v * (1f - 2f * cut / width);
            Span<Vector2> face = stackalloc Vector2[8]
            {
                -a - v, a - v, u - b, u + b, a + v, -a + v, -u + b, -u - b
            };
            var drop = new Vector2(depth * .45f, depth);
            if (depth > 0f)
            {
                Span<Vector2> wall = stackalloc Vector2[8];
                for (var i = 0; i < face.Length; i++) wall[i] = center + face[i] + drop;
                Shape(Void, wall);
                for (var i = 0; i < face.Length; i++)
                {
                    var next = (i + 1) % face.Length;
                    var edge = face[next] - face[i];
                    if (edge.X * drop.Y - edge.Y * drop.X >= 0f) continue;
                    var side = Color.Lerp(Skirt, color, edge.X < 0f ? .23f : .13f);
                    Shape(side, [center + face[i], center + face[next], wall[next], wall[i]]);
                }
            }
            for (var i = 0; i < face.Length; i++) face[i] += center;
            Shape(color, face);
        }

        private void Bar(Vector2 start, Vector2 end, float width, Color color)
        {
            var span = end - start;
            var side = Vector2.Normalize(new Vector2(-span.Y, span.X)) * (width * .5f);
            Shape(color, [start - side, end - side, end + side, start + side]);
        }

        private void Rail(Vector2 start, Vector2 end, float width, int cells)
        {
            var side = Vector2.Normalize(new Vector2(start.Y - end.Y, end.X - start.X)) * (width * .5f);
            Bar(start - side, end - side, .035f, Skirt);
            Bar(start + side, end + side, .039f, Skirt);
            for (var i = 0; i < cells; i++)
            {
                var a = Vector2.Lerp(start, end, i / (float)cells);
                var b = Vector2.Lerp(start, end, (i + 1f) / cells);
                var flip = i % 2 == 0 ? side : -side;
                Bar(a + flip, b - flip, .019f, Girder);
            }
            Bar(start - side, end - side, .013f, Steel);
            Bar(start + side, end + side, .012f, Girder);
        }

        private void Segment(Vector2 center, float from, float to, float inside, float outside, Color color)
        {
            var middle = (from + to) * .5f;
            var a = Radial(from);
            var b = Radial(middle);
            var c = Radial(to);
            Shape(color, [center + a * inside, center + a * outside, center + b * outside,
                center + c * outside, center + c * inside, center + b * inside]);
        }

        private void SpacedBand(Vector2 center, float inside, float outside, int panels, float phase, Color color)
        {
            var step = MathF.Tau / panels;
            for (var i = 0; i < panels; i++)
            {
                var angle = i * step + phase;
                var normal = Radial(angle);
                var light = Math.Clamp(.22f + .16f * (normal.X * KeyX + normal.Y * KeyY), 0f, 1f);
                var panel = Color.Lerp(Skirt, color, .60f + light);
                Segment(center, angle - step * .474f, angle + step * .474f, inside, outside, panel);
            }
        }

        private void Annulus(Vector2 center, float inside, float outside, int panels, float phase, Color armor,
            float depth, bool occupied)
        {
            var drop = new Vector2(depth * .35f, depth);
            tile.Ring(outside, outside - inside + depth * .42f, Void, center.X + drop.X, center.Y + drop.Y);
            tile.Ring(outside, outside - inside + depth * .31f, Girder, center.X + drop.X * .56f,
                center.Y + drop.Y * .55f);
            tile.Ring(outside, outside - inside, Skirt, center.X, center.Y);
            SpacedBand(center, inside + .008f, outside - .007f, panels, phase, armor);
            tile.Ring(inside + .026f, .013f, Steel, center.X, center.Y);

            var step = MathF.Tau / panels;
            for (var i = 0; i < panels; i++)
            {
                var angle = i * step + phase;
                var radius = outside - .035f;
                var u = Radial(angle);
                var tangent = new Vector2(-u.Y, u.X);
                var well = center + u * radius;
                var width = radius * step * .63f;
                Block(well, angle, .041f, width, Void);
                for (var pane = 0; pane < 4; pane++)
                {
                    var lamp = well + tangent * ((pane - 1.5f) * width * .22f);
                    var lit = occupied && (i * 5 + pane * 3) % 11 >= 2;
                    Block(lamp, angle, .017f, width * .145f, lit ? Window : Girder);
                }
                if (occupied && i % 3 == 0) tile.Spill(well.X, well.Y, .092f, Window, .15f);
                if (i % 3 == 1)
                    Block(center + u * (inside + .064f), angle, .032f, width * .28f, Color.Lerp(Steel, paint, .54f));
            }
        }

        private void Receiver(float angle, float radius, Color guide)
        {
            var u = Radial(angle);
            var side = new Vector2(-u.Y, u.X);
            var center = u * radius;
            Block(center, angle, .18f, .153f, Girder, .035f);
            Block(center + u * .041f, angle, .11f, .075f, Void);
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var jaw = center + side * (.064f * sign);
                Block(jaw + u * .045f, angle, .097f, .038f, Zinc, .019f);
                Block(jaw + u * .076f, angle, .022f, .020f, guide);
            }
            Block(center - u * .040f, angle, .033f, .095f, Color.Lerp(Girder, paint, .58f));
        }

        private void Stack(Vector2 center, float angle, float length, float width, Color armor, Color glass)
        {
            var u = Radial(angle);
            var v = new Vector2(-u.Y, u.X);
            Block(center, angle, length, width, Girder, .045f);
            Block(center - u * .028f, angle, length * .80f, width * .78f, armor, .038f);
            Block(center - u * (length * .18f), angle, length * .49f, width * .69f, Skirt);
            var ledge = center + u * (length * .238f);
            Block(ledge, angle, .063f, width * .76f, Void);
            for (var i = 0; i < 5; i++)
                Block(ledge + v * ((i - 2) * width * .137f), angle, .024f, width * .080f, glass);
            Block(center - u * (length * .35f), angle, .021f, width * .59f, Color.Lerp(armor, paint, .62f));
            tile.Spill(ledge.X, ledge.Y, .113f, glass, .18f);
        }

        private void Radiator(Vector2 center, float angle, float length, float width, int fins)
        {
            var u = Radial(angle);
            var v = new Vector2(-u.Y, u.X);
            Block(center, angle, length, width, Skirt, .028f);
            Block(center, angle, length * .89f, width * .88f, Void);
            for (var i = 0; i < fins; i++)
            {
                var at = center + u * ((i / (fins - 1f) - .5f) * length * .77f);
                Bar(at - v * width * .35f, at + v * width * .35f, .015f, i % 3 == 0 ? Steel : Girder);
            }
            Bar(center - u * length * .45f - v * width * .44f,
                center + u * length * .45f - v * width * .44f, .021f, Zinc);
        }

        public void WakeExchange()
        {
            var deck = new Vector2(-.020f, -.043f);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * MathF.Tau / 6f;
                var u = Radial(angle);
                Rail(u * .19f, u * .89f, .112f, 6);
            }

            // Offset tiers expose the forward skirt of each deck and preserve the open structural bays.
            Annulus(deck, .683f, .870f, 18, MathF.PI / 18f, Color.Lerp(Steel, Copper, .26f), .076f, true);
            Annulus(deck + new Vector2(-.016f, -.021f), .372f, .535f, 12, 0f, Zinc, .064f, true);

            for (var i = 0; i < 6; i++)
            {
                var angle = i * MathF.Tau / 6f;
                var u = Radial(angle);
                Receiver(angle, .865f, Utility);
                var bridge = u * .624f + deck;
                Block(bridge, angle, .259f, .093f, Skirt, .031f);
                Radiator(bridge, angle, .205f, .066f, 5);
            }

            Rail(new Vector2(-.603f, .339f), new Vector2(-.184f, .552f), .108f, 5);
            Rail(new Vector2(.590f, -.417f), new Vector2(.184f, -.657f), .104f, 5);
            Stack(new Vector2(-.427f, .429f), .47f, .183f, .142f, Copper, Utility);
            Stack(new Vector2(.454f, -.491f), .52f, .171f, .145f, Steel, Utility);

            var hub = new Vector2(-.044f, -.085f);
            tile.Ring(.332f, .332f, Void, hub.X + .032f, hub.Y + .084f);
            tile.Ring(.315f, .315f, Skirt, hub.X + .023f, hub.Y + .063f);
            tile.Ring(.312f, .312f, Girder, hub.X, hub.Y);
            SpacedBand(hub, .261f, .308f, 10, .18f, Steel);
            Stack(hub, 1.24f, .429f, .377f, Ceramic, Window);
            Block(hub + new Vector2(-.060f, -.104f), -.33f, .212f, .090f, Zinc, .022f);
            Radiator(hub + new Vector2(.003f, -.024f), -.33f, .148f, .070f, 7);
            Block(hub + new Vector2(.019f, .060f), -.33f, .133f, .031f, Utility);
        }

        public void Meridian()
        {
            var pale = Color.Lerp(Ceramic, paint, .16f);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * MathF.Tau / 6f;
                var u = Radial(angle);
                Rail(u * .25f, u * .845f, .077f, 4);
            }
            Block(new Vector2(0f, -.035f), MathF.PI * .5f, 1.73f, .274f, Steel, .061f);
            for (var side = -1; side <= 1; side += 2)
            {
                var x = side * .091f;
                Bar(new Vector2(x, -.833f), new Vector2(x, .769f), .052f, Skirt);
                Bar(new Vector2(x - .007f, -.811f), new Vector2(x - .007f, .745f), .017f, Zinc);
            }
            Radiator(new Vector2(-.016f, -.745f), MathF.PI * .5f, .164f, .136f, 6);
            Radiator(new Vector2(-.016f, .700f), MathF.PI * .5f, .164f, .136f, 6);
            for (var i = 0; i < 3; i++)
            {
                var y = -.545f + i * .51f;
                Block(new Vector2(-.035f, y), 0f, i == 1 ? 1.73f : 1.23f, .235f, Girder, .045f);
                Bar(new Vector2(-.563f, y + .071f), new Vector2(.544f, y + .071f), .037f, Skirt);
                Bar(new Vector2(-.542f, y + .076f), new Vector2(.518f, y + .076f), .011f, Zinc);
                Radiator(new Vector2(.009f, y - .025f), 0f, .252f, .111f, 9);
                for (var side = -1; side <= 1; side += 2)
                {
                    var center = new Vector2(side * (i == 1 ? .505f : .410f), y);
                    var angle = side > 0f ? 0f : MathF.PI;
                    Stack(center, angle, i == 1 ? .53f : .43f, .214f, pale, Utility);
                    if (i == 1 || side < 0)
                        Radiator(center - new Vector2(side * .055f, .004f), angle, .116f, .081f, 5);
                    else
                    {
                        Block(center - new Vector2(side * .059f, .012f), angle, .102f, .079f, Steel, .020f);
                        Bar(center - new Vector2(side * .093f, .010f),
                            center - new Vector2(side * .021f, .010f), .016f, Void);
                    }
                }
            }
            Stack(new Vector2(-.051f, -.089f), MathF.PI * .5f, .612f, .374f, pale, Utility);
            Block(new Vector2(-.065f, -.172f), MathF.PI * .5f, .201f, .182f, Steel, .028f);
            Radiator(new Vector2(-.088f, -.187f), MathF.PI * .5f, .158f, .105f, 6);
            Block(new Vector2(.001f, -.154f), MathF.PI * .5f, .073f, .042f, pale);
            for (var i = 0; i < 6; i++) Receiver(i * MathF.Tau / 6f, .849f, Utility);
        }

        public void Cinder()
        {
            var rust = Color.Lerp(Copper, paint, .30f);
            for (var i = 0; i < 3; i++)
            {
                var angle = -MathF.PI * .5f + i * MathF.Tau / 3f;
                var u = Radial(angle);
                var v = new Vector2(-u.Y, u.X);
                // Steel-rooted coolant conduits meet both the hub and the transverse truss.
                for (var side = -1; side <= 1; side += 2)
                {
                    var root = u * .234f + v * (.070f * side);
                    var collar = u * .484f + v * (.136f * side);
                    Bar(root, collar, .065f, Skirt);
                    Bar(root - v * .007f, collar - v * .007f, .022f, Copper);
                }
                // Each wing is a triangulated heat-exchange frame around an open well.
                Rail(u * .77f, u * .42f + v * .45f, .115f, 4);
                Rail(u * .77f, u * .42f - v * .45f, .115f, 4);
                Rail(u * .42f - v * .45f, u * .42f + v * .45f, .118f, 5);
                Block(u * .389f, angle, .165f, .337f, Girder, .047f);
                Radiator(u * .569f, angle, .321f, .206f, 9);
                Block(u * .793f, angle, .231f, .287f, rust, .036f);
                Block(u * .793f - v * .103f, angle, .151f, .054f, Girder, .017f);
                Block(u * .793f + v * .103f, angle, .151f, .054f, Girder, .017f);
                Radiator(u * .781f, angle, .117f, .125f, 5);
                Block(u * .862f, angle, .035f, .118f, Window);
                for (var side = -1; side <= 1; side += 2)
                {
                    var pod = u * .441f + v * (.393f * side);
                    var podAngle = angle + .76f * side;
                    Block(pod, podAngle, .244f, .176f, Girder, .038f);
                    Block(pod, podAngle, .200f, .143f, rust, .020f);
                    Radiator(pod - u * .016f, podAngle, .119f, .093f, 4);
                    Block(pod + u * .057f, podAngle, .028f, .051f, Color.Lerp(Zinc, paint, .40f));
                }
            }
            for (var i = 0; i < 6; i++)
            {
                var angle = i * MathF.Tau / 6f;
                var u = Radial(angle);
                Rail(u * .544f, u * .845f, .083f, 3);
                Receiver(angle, .841f, Window);
            }
            tile.Ring(.333f, .333f, Skirt, .031f, .063f);
            tile.Ring(.319f, .319f, Girder);
            SpacedBand(Vector2.Zero, .264f, .317f, 9, .17f, Steel);
            for (var i = 0; i < 3; i++)
            {
                var angle = -MathF.PI * .5f + i * MathF.Tau / 3f;
                var u = Radial(angle);
                Stack(u * .151f, angle, .288f, .201f, rust, Window);
                Block(u * .111f, angle, .087f, .081f, Steel, .016f);
                Block(u * .111f, angle, .058f, .032f, Void);
            }
            tile.Ring(.078f, .078f, Void);
            tile.Ring(.054f, .054f, Color.Lerp(Window, paint, .45f));
        }

        public void Vesper()
        {
            var alloy = Color.Lerp(Steel, paint, .33f);
            var glass = Color.Lerp(Utility, paint, .64f);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * MathF.Tau / 6f;
                var u = Radial(angle);
                Rail(u * .171f, u * .861f, .087f, 6);
            }
            var rim = new Vector2(0f, -.027f);
            Annulus(rim, .711f, .897f, 12, MathF.PI / 12f, alloy, .051f, false);
            for (var i = 0; i < 6; i++)
            {
                var angle = (i + .5f) * MathF.Tau / 6f;
                var center = rim + Radial(angle) * .786f;
                var collarAngle = i * MathF.Tau / 6f;
                var collar = Radial(collarAngle);
                Block(rim + collar * .709f, collarAngle, .119f, .151f, Steel, .021f);
                Block(rim + collar * .694f, collarAngle, .039f, .110f, Skirt);
                Radiator(center, angle, .177f, .207f, 5);
                Block(center, angle + MathF.PI * .5f, .127f, .021f, glass);
                Receiver(collarAngle, .863f, glass);
            }
            var hub = new Vector2(-.015f, -.048f);
            Annulus(hub, .295f, .433f, 8, .11f, alloy, .039f, false);
            // The inner ring carries a transmitter and a distinct power junction at existing spoke crossings.
            var feed = hub + Radial(MathF.PI / 3f) * .391f;
            Block(feed, MathF.PI / 3f, .161f, .124f, Steel, .027f);
            Radiator(feed, MathF.PI / 3f, .114f, .083f, 4);
            var antenna = hub + Radial(MathF.PI) * .398f;
            Block(antenna, MathF.PI, .156f, .163f, alloy, .028f);
            tile.Ring(.052f, .052f, Void, antenna.X, antenna.Y);
            tile.Ring(.038f, .038f, Steel, antenna.X, antenna.Y);
            Block(antenna, -.42f, .067f, .018f, glass);
            Stack(hub, -.45f, .554f, .316f, Zinc, glass);
            Block(hub, -.45f, .23f, .113f, Skirt, .031f);
            Block(hub, -.45f, .164f, .047f, glass);
            tile.Spill(hub.X, hub.Y, .133f, glass, .24f);
        }

        public void Worksite()
        {
            var oxide = Color.Lerp(Copper, paint, .26f);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * MathF.Tau / 6f;
                var u = Radial(angle);
                Rail(u * .407f, u * .845f, .105f, 4);
            }
            // Loading slips are visible through the terminal's two parallel arms.
            Block(new Vector2(0f, -.233f), MathF.PI * .5f, .861f, .855f, Skirt, .057f);
            Block(new Vector2(0f, .013f), MathF.PI * .5f, .653f, .486f, Girder, .028f);
            Radiator(new Vector2(0f, .206f), MathF.PI * .5f, .298f, .315f, 6);
            for (var side = -1; side <= 1; side += 2)
            {
                var joist = new Vector2(side * .365f, .234f);
                Block(joist, MathF.PI * .5f, 1.065f, .244f, Girder, .056f);
                Stack(joist + new Vector2(0f, -.177f), MathF.PI * .5f, .441f, .206f, oxide, Window);
                Radiator(joist + new Vector2(0f, .230f), MathF.PI * .5f, .271f, .171f, 7);
                var lamp = new Vector2(side * .278f, .534f);
                Block(lamp, MathF.PI * .5f, .183f, .038f, Utility);
                tile.Spill(lamp.X, lamp.Y, .137f, Utility, .18f);
                var outer = new Vector2(side * .639f, -.366f);
                Stack(outer, side * .31f, .342f, .228f, Steel, Utility);
            }
            Stack(new Vector2(-.056f, -.377f), MathF.PI * .5f, .514f, .662f, Ceramic, Window);
            for (var i = 0; i < 6; i++) Receiver(i * MathF.Tau / 6f, .852f, Utility);
        }
    }
}

using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class Procedural
{
    // A deck section gives the local centerline and half-width at a station along a loft.
    // Paired decks are mirrored around the keel, then attached by girders below the plating.
    private readonly record struct DeckSection(float X, float Y, float HalfWidth);
    private sealed record HullLayout(DeckSection[] Keel, DeckSection[] Flank, float BridgeX, float Stagger = 0);

    private static readonly HullLayout[][] HullLayouts =
    [
        [
            // Wren: parallel tool rails, with a squared throat and staggered jaws.
            new([new(-.96f,0,.20f),new(-.80f,0,.38f),new(-.13f,0,.34f),new(.17f,0,.21f),new(.20f,0,.16f)],
                [new(-.89f,.46f,.13f),new(-.69f,.48f,.21f),new(.48f,.48f,.18f),new(.69f,.48f,.15f),new(.89f,.40f,.10f)], -.30f, .035f),
            // Kestrel: swept ore heads ahead of a substantial rear machine bed.
            new([new(-.94f,0,.24f),new(-.73f,0,.47f),new(-.31f,0,.42f),new(.15f,0,.21f),new(.56f,0,.07f)],
                [new(-.79f,.48f,.14f),new(-.60f,.51f,.22f),new(-.13f,.45f,.17f),new(.43f,.47f,.15f),new(.75f,.58f,.12f),new(.94f,.64f,.08f)], -.42f),
            // Tern: isolated freight bins, a long coupling and forward wheelhouse.
            new([new(-.94f,0,.24f),new(-.72f,0,.31f),new(-.48f,0,.22f),new(.52f,0,.17f),new(.70f,0,.30f),new(.97f,0,.18f)],
                [new(-.94f,.44f,.18f),new(-.73f,.47f,.22f),new(.22f,.43f,.19f),new(.40f,.39f,.13f),new(.54f,.35f,.09f)], .72f),
            // Lance: a thin lance deck on forked drive wings.
            new([new(-.84f,0,.19f),new(-.48f,0,.27f),new(.01f,0,.30f),new(.63f,0,.12f),new(.97f,0,.055f)],
                [new(-.89f,.54f,.14f),new(-.70f,.54f,.20f),new(-.25f,.41f,.14f),new(.12f,.29f,.11f),new(.43f,.24f,.065f)], -.16f),
            // Stave: paired battery galleries beside a long, narrow weapons keel.
            new([new(-.94f,0,.24f),new(-.69f,0,.36f),new(-.07f,0,.30f),new(.47f,0,.20f),new(.96f,0,.11f)],
                [new(-.77f,.46f,.12f),new(-.58f,.56f,.21f),new(.27f,.56f,.21f),new(.52f,.52f,.17f),new(.68f,.37f,.09f)], -.42f),
            // Keel: the working side extends beyond the covered armor deck.
            new([new(-.94f,0,.27f),new(-.74f,0,.45f),new(.10f,0,.45f),new(.13f,0,.37f),new(.62f,0,.37f),new(.65f,0,.25f),new(.96f,-.035f,.21f)],
                [new(-.84f,.50f,.17f),new(-.65f,.57f,.20f),new(.09f,.57f,.20f),new(.18f,.50f,.18f),new(.53f,.50f,.16f),new(.64f,.41f,.11f)], -.41f, .075f)
        ],
        [
            // Meridian: rectilinear hulls, with stepping machinery banks and squared noses.
            new([new(-.95f,0,.27f),new(-.72f,0,.29f),new(.09f,0,.29f),new(.12f,0,.18f),new(.88f,0,.18f)],
                [new(-.86f,.41f,.15f),new(-.71f,.47f,.17f),new(-.04f,.47f,.17f),new(-.01f,.39f,.15f),new(.42f,.38f,.13f)], .19f),
            new([new(-.96f,0,.22f),new(-.77f,0,.32f),new(.49f,0,.32f),new(.52f,0,.22f),new(.93f,0,.21f)],
                [new(-.76f,.35f,.13f),new(-.17f,.43f,.17f),new(.47f,.43f,.17f),new(.50f,.50f,.19f),new(.87f,.51f,.17f)], -.27f),
            new([new(-.96f,0,.27f),new(-.66f,0,.29f),new(.54f,0,.29f),new(.58f,0,.22f),new(.92f,0,.22f)],
                [new(-.80f,.47f,.20f),new(-.68f,.50f,.24f),new(.58f,.50f,.24f),new(.72f,.45f,.17f)], .59f),
            new([new(-.95f,0,.16f),new(-.61f,0,.25f),new(.19f,0,.25f),new(.22f,0,.15f),new(.98f,0,.11f)],
                [new(-.88f,.43f,.17f),new(-.72f,.52f,.21f),new(-.43f,.52f,.21f),new(-.40f,.40f,.15f),new(.21f,.39f,.14f),new(.38f,.33f,.09f)], -.07f),
            new([new(-.97f,0,.24f),new(-.79f,0,.38f),new(.36f,0,.38f),new(.40f,0,.28f),new(.94f,0,.26f)],
                [new(-.81f,.54f,.19f),new(-.61f,.56f,.22f),new(.43f,.56f,.22f),new(.46f,.48f,.14f),new(.75f,.48f,.14f)], -.32f),
            new([new(-.95f,0,.31f),new(-.77f,0,.43f),new(.38f,0,.43f),new(.42f,0,.32f),new(.94f,0,.30f)],
                [new(-.92f,.48f,.17f),new(-.75f,.58f,.22f),new(.21f,.58f,.22f),new(.24f,.51f,.18f),new(.72f,.51f,.18f),new(.84f,.43f,.10f)], -.35f)
        ],
        [
            // Cinder: broad swept plates funnel into a forward point and divide around the aft thrust notch.
            new([new(-.65f,0,.20f),new(-.43f,0,.38f),new(-.02f,0,.27f),new(.52f,0,.14f),new(.78f,0,.085f)],
                [new(-.95f,.54f,.11f),new(-.71f,.51f,.20f),new(-.27f,.42f,.21f),new(.15f,.31f,.14f),new(.61f,.23f,.085f)], -.18f),
            new([new(-.73f,0,.20f),new(-.53f,0,.41f),new(-.16f,0,.36f),new(.72f,0,.08f),new(.86f,0,.045f)],
                [new(-.91f,.50f,.12f),new(-.63f,.48f,.23f),new(-.13f,.40f,.21f),new(.37f,.40f,.15f),new(.87f,.51f,.10f)], -.37f),
            new([new(-.72f,0,.21f),new(-.48f,0,.37f),new(.33f,0,.31f),new(.37f,0,.18f),new(.84f,0,.18f)],
                [new(-.96f,.56f,.13f),new(-.65f,.51f,.25f),new(.21f,.49f,.25f),new(.26f,.42f,.17f),new(.56f,.37f,.15f),new(.67f,.31f,.07f)], .44f),
            new([new(-.60f,0,.19f),new(-.34f,0,.27f),new(.04f,0,.19f),new(.98f,0,.039f)],
                [new(-.97f,.58f,.13f),new(-.78f,.60f,.22f),new(-.31f,.45f,.15f),new(.24f,.23f,.12f),new(.56f,.09f,.08f)], -.13f),
            new([new(-.70f,0,.25f),new(-.48f,0,.38f),new(.16f,0,.34f),new(.64f,0,.18f),new(.97f,0,.045f)],
                [new(-.95f,.58f,.13f),new(-.70f,.55f,.22f),new(-.13f,.46f,.24f),new(.48f,.34f,.19f),new(.77f,.18f,.08f)], -.35f),
            new([new(-.72f,0,.30f),new(-.42f,0,.44f),new(.23f,0,.36f),new(.78f,0,.22f),new(.97f,0,.07f)],
                [new(-.95f,.61f,.14f),new(-.66f,.56f,.24f),new(-.11f,.52f,.26f),new(.41f,.42f,.22f),new(.79f,.23f,.11f)], -.31f)
        ],
        [
            // Vesper: crescent roots carry outboard research nacelles around a tapered opening.
            new([new(-.94f,0,.20f),new(-.75f,0,.34f),new(-.47f,0,.34f),new(-.24f,0,.23f),new(-.09f,0,.08f)],
                [new(-.80f,.31f,.13f),new(-.53f,.46f,.19f),new(-.19f,.51f,.17f),new(.32f,.46f,.12f),new(.71f,.34f,.09f),new(.93f,.24f,.04f)], -.66f),
            new([new(-.92f,0,.19f),new(-.71f,0,.33f),new(-.37f,0,.36f),new(-.12f,0,.22f),new(.02f,0,.07f)],
                [new(-.86f,.34f,.13f),new(-.54f,.48f,.23f),new(-.06f,.54f,.20f),new(.46f,.50f,.15f),new(.78f,.43f,.13f),new(.96f,.38f,.08f)], -.48f, .035f),
            new([new(-.93f,0,.23f),new(-.69f,0,.37f),new(-.18f,0,.34f),new(.38f,0,.23f),new(.52f,0,.08f)],
                [new(-.88f,.37f,.13f),new(-.60f,.50f,.19f),new(-.06f,.53f,.19f),new(.62f,.49f,.16f),new(.82f,.38f,.12f),new(.95f,.29f,.07f)], .18f),
            new([new(-.85f,0,.22f),new(-.63f,0,.36f),new(-.37f,0,.36f),new(-.02f,0,.21f),new(.18f,0,.07f)],
                [new(-.82f,.41f,.11f),new(-.57f,.55f,.20f),new(-.26f,.55f,.18f),new(.23f,.43f,.13f),new(.72f,.31f,.09f),new(.96f,.24f,.035f)], -.45f),
            new([new(-.90f,0,.22f),new(-.63f,0,.40f),new(-.18f,0,.39f),new(.19f,0,.25f),new(.39f,0,.08f)],
                [new(-.86f,.38f,.12f),new(-.52f,.55f,.23f),new(-.09f,.57f,.21f),new(.47f,.53f,.17f),new(.81f,.42f,.12f),new(.96f,.35f,.055f)], -.36f, .025f),
            new([new(-.94f,0,.24f),new(-.72f,0,.44f),new(-.21f,0,.43f),new(.19f,0,.35f),new(.48f,0,.24f),new(.59f,0,.10f)],
                [new(-.91f,.39f,.14f),new(-.63f,.57f,.22f),new(-.08f,.60f,.22f),new(.43f,.57f,.18f),new(.76f,.45f,.13f),new(.94f,.35f,.08f)], -.40f, .025f)
        ]
    ];

    private readonly Dictionary<Texture2D, DirectionalRim> shipRims = [];

    public DirectionalRim HullRim(Texture2D hull) => shipRims[hull];

    private static Vector2 StockHullScale(Hull hull) => hull switch
    {
        Hull.Rig => new(.73f, .67f),
        Hull.Miner => new(.74f, .76f),
        Hull.Hauler => new(.97f, .69f),
        Hull.Escort => new(.88f, .69f),
        Hull.Frigate => new(.96f, .90f),
        _ => new(1f, .97f)
    };

    private Texture2D ShipTile(GraphicsDevice device, Banner banner, Hull hull, Livery scheme = default, bool engineering = false)
    {
        var tile = new Tile(engineering ? EngineeringTextureSize : HullTextureSize, (int)banner * 31 + (int)hull * 7 + 5,
            surfaceSheen: scheme.Finish == Finish.Metallic ? .28f : .15f, weathering: engineering ? .41f : .23f);
        var paint = Pigment(scheme.Hull, Banners[(int)banner]);
        if (scheme.Finish == Finish.Matte) paint = Color.Lerp(paint, Ink.Panel, .30f);
        var metal = banner switch
        {
            Banner.Meridian => new Color(106, 113, 112),
            Banner.Cinder => new Color(102, 70, 67),
            Banner.Vesper => new Color(91, 86, 120),
            _ => new Color(94, 109, 113)
        };
        if (scheme.Hull != Paint.Factory) metal = Color.Lerp(metal, paint, .46f);
        var work = new StockHullPainter(tile, StockHullScale(hull), metal, paint, engineering);
        var layout = HullLayouts[(int)banner][(int)hull];
        work.Assembly(layout, hull, banner);
        var texture = tile.Upload(device);
        if (!engineering) shipRims.Add(texture, tile.Rim());
        return texture;
    }

    private static DeckSection WingSection(HullLayout layout, int index, int side)
    {
        var section = layout.Flank[index];
        return new(section.X + layout.Stagger * side, section.Y * side, section.HalfWidth);
    }

    // Body and plume are authored against the same aft collar. The draw quad spans [-.5, .5].
    public static Vector2 StockDriveSocket(Banner banner, Hull hull, int side)
    {
        hull = (Hull)Wrap((int)hull, HullSlots);
        var collar = WingSection(HullLayouts[Wrap((int)banner, BannerSlots)][(int)hull], 0, side);
        return new Vector2(collar.X - .019f, collar.Y) * StockHullScale(hull) * .5f;
    }

    internal static Vector2 StockUtilitySocket(Banner banner, Hull hull, int side) =>
        StockFlankSocket(banner, hull, side, -.19f, .64f);

    internal static Vector2 StockFrameSocket(Banner banner, Hull hull, int side, float station) =>
        StockFlankSocket(banner, hull, side, station, 0f);

    private static Vector2 StockFlankSocket(Banner banner, Hull hull, int side, float x, float outward)
    {
        hull = (Hull)Wrap((int)hull, HullSlots);
        var layout = HullLayouts[Wrap((int)banner, BannerSlots)][(int)hull];
        var last = layout.Flank.Length - 1;
        var first = WingSection(layout, 0, side);
        var end = WingSection(layout, last, side);
        x = Math.Clamp(x, first.X, end.X);
        for (var i = 1; i <= last; i++)
        {
            var next = WingSection(layout, i, side);
            if (x <= next.X)
            {
                var along = (x - first.X) / (next.X - first.X);
                var y = MathHelper.Lerp(first.Y, next.Y, along);
                var width = MathHelper.Lerp(first.HalfWidth, next.HalfWidth, along);
                return new Vector2(x, y + width * outward * side) * StockHullScale(hull) * .5f;
            }
            first = next;
        }
        return new Vector2(end.X, end.Y) * StockHullScale(hull) * .5f;
    }

    private sealed class StockHullPainter(Tile tile, Vector2 scale, Color steel, Color paint, bool engineering)
    {
        private static readonly Color Void = new(15, 21, 28);
        private static readonly Color Iron = new(42, 49, 54);
        private static readonly Color Alloy = new(180, 174, 153);
        private static readonly Color Glass = new(143, 209, 202);

        private readonly Color face = Color.Lerp(steel, Alloy, .33f);
        private readonly Color edge = Color.Lerp(steel, Alloy, .78f);
        private readonly Color wall = Color.Lerp(steel, Void, .69f);
        private readonly Color coat = Color.Lerp(steel, paint, .71f);

        private void Polygon(Color color, params (float X, float Y)[] path)
        {
            for (var i = 0; i < path.Length; i++)
                path[i] = (path[i].X * scale.X, path[i].Y * scale.Y);
            tile.Polygon(color, path);
        }

        private void Rect(Color color, float x, float y, float width, float height) =>
            tile.Plate(x * scale.X, y * scale.Y, width * scale.X, height * scale.Y, color);

        public void Assembly(HullLayout layout, Hull hull, Banner banner)
        {
            // Girders bridge the gaps underneath the keel and the independently raised side banks.
            for (var side = -1; side <= 1; side += 2)
            {
                Girders(WingSection(layout, 1, side), -.58f);
                var (x, y, width) = WingSection(layout, layout.Flank.Length / 2, side);
                var limit = hull is Hull.Rig or Hull.Miner ? -.015f : .13f;
                Girders(new(MathF.Min(x, limit), y, width), -.27f);
            }

            Deck(layout.Keel);
            ServiceDeck(layout.Keel, hull, banner);
            for (var side = -1; side <= 1; side += 2)
            {
                var flank = new DeckSection[layout.Flank.Length];
                for (var i = 0; i < flank.Length; i++) flank[i] = WingSection(layout, i, side);
                Deck(flank);
                ShoulderLivery(flank, banner, side);
                Equipment(flank, hull, side);
                Drive(flank[0], flank[1], banner);
            }

            Bridge(layout.BridgeX, hull, banner);
            if (banner == Banner.Freehold && hull == Hull.Rig)
            {
                for (var side = -1; side <= 1; side += 2)
                {
                    var x = .32f / scale.X;
                    var y = side * .43f / scale.Y;
                    Box(Iron, x - .076f, y - .046f, .158f, .090f);
                    Lamp(x, y, .081f, .031f, FarClaimGame.WorkLamp);
                }
            }
        }

        private void Girders(DeckSection end, float root)
        {
            var outer = end.Y;
            Polygon(Void, (root - .14f, 0), (root + .15f, 0),
                (end.X + .12f, outer), (end.X - .14f, outer));
            Polygon(Iron, (root - .12f, 0), (root + .11f, 0),
                (end.X + .082f, outer), (end.X - .12f, outer));
            Polygon(face, (root - .094f, 0), (root - .061f, 0),
                (end.X - .052f, outer), (end.X - .089f, outer));
        }

        private void Deck(DeckSection[] sections)
        {
            var outline = new (float X, float Y)[sections.Length * 2];
            for (var i = 0; i < sections.Length; i++)
            {
                var (x, y, width) = sections[i];
                outline[i] = (x, y - width);
                outline[outline.Length - i - 1] = (x, y + width);
            }
            Polygon(Void, outline);

            // Cross-section of each slab: narrow specular lip, upper chamfer, raised face, shaded lower wall.
            Span<float> levels = [-.94f, -.80f, -.57f, .53f, .93f];
            for (var i = 1; i < sections.Length; i++)
            {
                var a = sections[i - 1];
                var b = sections[i];
                var panel = Color.Lerp(face, steel, i % 2 == 0 ? .25f : .07f);
                Strip(edge, a, b, levels[0], levels[1]);
                Strip(steel, a, b, levels[1], levels[2]);
                Strip(panel, a, b, levels[2], levels[3]);
                Strip(wall, a, b, levels[3], levels[4]);

                if (i > 1 && b.X - a.X > .115f)
                {
                    var t = MathF.Min(.055f / (b.X - a.X), .32f);
                    var seam = Blend(a, b, t);
                    Strip(wall, a, Blend(a, b, t * .35f), -.72f, .78f);
                    Strip(Color.Lerp(panel, edge, .43f), Blend(a, b, t * .35f), seam, -.65f, -.53f);
                }
            }
        }

        private static DeckSection Blend(DeckSection a, DeckSection b, float t) =>
            new(MathHelper.Lerp(a.X, b.X, t), MathHelper.Lerp(a.Y, b.Y, t), MathHelper.Lerp(a.HalfWidth, b.HalfWidth, t));

        private void Strip(Color color, DeckSection a, DeckSection b, float upper, float lower) =>
            Polygon(color, (a.X, a.Y + a.HalfWidth * upper), (b.X, b.Y + b.HalfWidth * upper),
                (b.X, b.Y + b.HalfWidth * lower), (a.X, a.Y + a.HalfWidth * lower));

        private void ShoulderLivery(DeckSection[] flank, Banner banner, int side)
        {
            var tint = Color.Lerp(coat, paint, .30f);
            var edgeColor = Color.Lerp(tint, edge, .40f);
            var upper = side < 0 ? -.72f : .26f;
            var lower = side < 0 ? -.26f : .72f;
            for (var i = 1; i < flank.Length; i++)
            {
                var a = flank[i - 1];
                var b = flank[i];
                switch (banner)
                {
                    case Banner.Freehold when i == flank.Length - 1:
                        Strip(tint, Blend(a, b, .45f), Blend(a, b, .95f), -.78f, .72f);
                        Strip(edgeColor, Blend(a, b, .45f), Blend(a, b, .59f), -.78f, .72f);
                        break;
                    case Banner.Meridian when i % 2 == 0:
                        Strip(tint, Blend(a, b, .10f), Blend(a, b, .87f), upper, lower);
                        break;
                    case Banner.Cinder when i >= 2:
                        Strip(tint, a, b, upper, lower);
                        Strip(edgeColor, a, b, upper, upper + .084f);
                        break;
                    case Banner.Vesper when i >= 2:
                        Strip(tint, a, b, upper + .087f, lower - .089f);
                        Strip(edgeColor, a, b, upper + .081f, upper + .150f);
                        break;
                }
            }
        }

        private void ServiceDeck(DeckSection[] keel, Hull hull, Banner banner)
        {
            // The well follows the keel taper. Hardware rises out of it with room around each assembly.
            var raceway = keel.Skip(1).Select(section => new DeckSection(
                section.X - .024f, section.Y, section.HalfWidth * .69f)).ToArray();
            for (var i = 1; i < raceway.Length; i++)
            {
                var a = raceway[i - 1];
                var b = raceway[i];
                Strip(Void, a, b, -.99f, .99f);
                Strip(wall, a, b, -.83f, .70f);
                Strip(edge, a, b, .78f, .92f);
            }

            var (start, end, count) = hull switch
            {
                Hull.Rig when banner == Banner.Cinder => (-.46f, .01f, 2),
                Hull.Rig => (-.73f, -.36f, 2),
                Hull.Miner => (-.75f, .37f, 3),
                Hull.Hauler => (-.71f, .32f, 3),
                Hull.Escort => (-.52f, .51f, 3),
                Hull.Frigate => (-.68f, .53f, 3),
                _ => (-.66f, .66f, 4)
            };
            start = MathF.Max(start, keel[1].X + .035f);
            end = MathF.Min(end, keel[^1].X - .11f);
            var step = (end - start) / count;
            for (var i = 0; i < count; i++)
            {
                var x = start + step * (i + .5f);
                var deckIndex = Array.FindIndex(keel, section => section.X > x);
                var left = keel[deckIndex - 1];
                var right = keel[deckIndex];
                var (_, y, halfWidth) = Blend(left, right, (x - left.X) / (right.X - left.X));
                var width = step * (hull == Hull.Hauler ? .93f : .82f);
                var depth = halfWidth * 1.08f;
                var x0 = x - width * .50f;
                var y0 = y - depth * .50f;
                var deckColor = banner == Banner.Cinder ? Color.Lerp(steel, Alloy, .15f) : steel;
                Box(deckColor, x0, y0, width, depth);

                if (hull is Hull.Rig or Hull.Miner)
                {
                    // High pressure conduits rise off the well and enter a flared manifold.
                    var copper = new Color(169, 132, 86);
                    Rect(Void, x0 + .019f, y0 + depth * .21f, width - .035f, depth * .57f);
                    for (var pipe = -1; pipe <= 1; pipe += 2)
                    {
                        var tube = y + pipe * depth * .17f;
                        Rect(copper, x0 + .025f, tube - .013f, width - .050f, .026f);
                        Rect(edge, x0 + .025f, tube - .013f, width - .054f, .008f);
                    }
                    Rect(face, x - .029f, y0 + depth * .12f, .046f, depth * .77f);
                }
                else
                {
                    // Freight and military plants use the same heat sink with different case profiles.
                    var ribs = hull == Hull.Hauler ? 3 : 5;
                    var slot = (width - .046f) / ribs;
                    Rect(Void, x0 + .023f, y0 + depth * .19f, width - .046f, depth * .62f);
                    for (var rib = 0; rib < ribs; rib++)
                        Rect(rib == 0 ? edge : face, x0 + .027f + slot * rib, y0 + depth * .22f, slot * .46f, depth * .46f);
                    Rect(coat, x0 + .023f, y0 + depth * .78f, width - .046f, depth * .09f);
                }
            }
        }

        private void Drive(DeckSection rear, DeckSection root, Banner banner)
        {
            var (x, y, width) = rear;
            var cuff = new DeckSection(x - .019f, y, width * .74f);
            var housing = new DeckSection(x + .056f, y, width * .98f);
            var bed = Blend(rear, root, .88f);
            Strip(Void, cuff, housing, -.99f, .99f);
            Strip(Void, housing, bed, -.99f, .99f);
            Strip(edge, cuff, housing, -.96f, -.59f);
            Strip(steel, cuff, housing, .56f, .94f);
            Strip(wall, housing, bed, -.85f, -.49f);
            Strip(wall, housing, bed, .46f, .85f);
            Strip(face, housing, bed, -.45f, .45f);
            var exhaust = Color.Lerp(Color.Lerp(Glass, paint, banner == Banner.Cinder ? .58f : .24f), Iron, .29f);
            Rect(exhaust, x - .006f, y - width * .42f, .024f, width * .84f);
            for (var slot = 0; slot < 3; slot++)
            {
                var a = Blend(housing, bed, .12f + slot * .24f);
                var b = Blend(housing, bed, .23f + slot * .25f);
                Strip(Void, a, b, -.46f, .50f);
            }
        }

        private void Equipment(DeckSection[] deck, Hull hull, int side)
        {
            // Freight cases wrap across the hold. Battery and radiator boxes sit along the nacelle axis.
            for (var i = 1; i < deck.Length; i++)
            {
                var a = deck[i - 1];
                var b = deck[i];
                var length = b.X - a.X;
                if (length < .104f) continue;

                var count = hull is Hull.Hauler or Hull.Capital ? Math.Max(1, (int)(length / .16f)) : 1;
                for (var bay = 0; bay < count; bay++)
                {
                    var (x, y, width) = Blend(a, b, (bay + .5f) / count);
                    var w = MathF.Min(length / count * .72f, hull == Hull.Escort ? .21f : .27f);
                    var height = width * (hull == Hull.Hauler ? 1.31f : 1.03f);
                    if (height < .057f) continue;

                    var x0 = x - w / 2;
                    var y0 = y - height / 2;
                    var painted = (i + bay + side + 1) % 3 == 1;
                    Box(painted ? coat : steel, x0, y0, w, height);
                    if (hull is Hull.Frigate or Hull.Capital)
                    {
                        tile.Ring(height * .31f * scale.Y, height * .29f * scale.Y, Iron, x * scale.X, y * scale.Y);
                        tile.Ring(height * .19f * scale.Y, height * .05f * scale.Y, face, x * scale.X, y * scale.Y);
                    }
                    else
                    {
                        var rib = w * .09f;
                        Rect(Iron, x0 + w * .30f, y0 + height * .23f, rib, height * .50f);
                        Rect(painted ? paint : edge, x0 + w * .52f, y0 + height * .25f, rib, height * .43f);
                    }

                    if (engineering && w > .12f)
                    {
                        Rect(edge, x0 + w * .16f, y0 + height * .24f, .012f, .014f);
                        Rect(wall, x0 + w * .16f, y0 + height * .69f, .012f, .014f);
                    }
                }
            }
        }

        private void Box(Color color, float x, float y, float w, float h)
        {
            var cut = MathF.Min(w, h) * .18f;
            Polygon(Void, (x, y + cut), (x + cut, y), (x + w - cut, y), (x + w, y + cut),
                (x + w, y + h - cut), (x + w - cut, y + h), (x, y + h));
            Polygon(color, (x + cut * .42f, y + cut), (x + cut, y + cut * .39f),
                (x + w - cut, y + cut * .39f), (x + w - cut * .42f, y + cut),
                (x + w - cut, y + h - cut * .47f), (x + cut * .42f, y + h - cut * .47f));
            Rect(Color.Lerp(color, edge, .63f), x + cut, y + cut * .48f, w - cut * 2, cut * .43f);
            Rect(Color.Lerp(color, Iron, .61f), x + cut, y + h - cut, w - cut * 2, cut * .52f);
        }

        private void Bridge(float x, Hull hull, Banner banner)
        {
            var width = hull == Hull.Hauler ? .29f : .34f;
            var height = hull is Hull.Frigate or Hull.Capital ? .26f : .22f;
            var front = x + width * .55f;
            var back = front - width;
            Box(coat, back, -height / 2, width, height);
            Polygon(Iron, (x - .022f, -height * .34f), (front - .037f, -height * .28f),
                (front - .019f, 0), (front - .037f, height * .29f), (x - .023f, height * .29f));
            for (var i = -1; i <= 1; i++)
                Lamp(front - .074f, i * height * .20f, .048f, height * .115f, Glass);

            // Faction stencil on the armored side of the window band.
            var mark = back + .076f;
            var ink = Color.Lerp(paint, Alloy, .37f);
            var r = .043f;
            switch (banner)
            {
                case Banner.Freehold:
                    Polygon(ink, (mark-r,-r), (mark+r,0), (mark-r,r), (mark-r,r*.53f), (mark+r*.26f,0),(mark-r,-r*.53f));
                    break;
                case Banner.Meridian:
                    Rect(ink, mark - .007f, -r, .014f, 2f*r);
                    for (var i = -1; i <= 1; i++) Rect(ink, mark-r, i*r*.68f-.006f, 2f*r, .012f);
                    break;
                case Banner.Cinder:
                    Polygon(ink, (mark-r,-r), (mark+r,0), (mark-r,r));
                    Polygon(coat, (mark-r*.70f,-r*.53f), (mark+r*.30f,0), (mark-r*.70f,r*.53f));
                    break;
                case Banner.Vesper:
                    tile.Ring(r*scale.Y, .012f*scale.Y, ink, mark*scale.X, 0);
                    tile.Ring(.013f*scale.Y, .013f*scale.Y, ink, mark*scale.X, 0);
                    break;
            }
        }

        private void Lamp(float x, float y, float width, float height, Color color)
        {
            Rect(color, x - width / 2, y - height / 2, width, height);
            tile.Spill(x * scale.X, y * scale.Y, .072f * scale.Y, color, .16f);
        }
    }
}

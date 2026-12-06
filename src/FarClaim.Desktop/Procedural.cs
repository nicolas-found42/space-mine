using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed class Procedural : IDisposable
{
    private readonly Texture2D[,] ships = new Texture2D[4, 6];
    private readonly Texture2D[] stations = new Texture2D[4];
    private readonly Texture2D[,] rocks = new Texture2D[5, 12];
    private readonly Texture2D[] worlds = new Texture2D[5];
    private readonly Texture2D[] skies = new Texture2D[5];
    public static readonly Color[] Banners = [new(245, 190, 91), new(110, 216, 210), new(245, 97, 82), new(189, 152, 243)];
    public static readonly Color[] Materials = [new(245, 176, 95), new(220, 152, 196), new(109, 211, 244),
        new(202, 219, 226), new(128, 232, 165), new(223, 173, 252)];
    public static readonly Color[] Biomes = [new(153, 77, 66), new(60, 113, 159), new(110, 71, 142),
        new(67, 126, 117), new(64, 70, 120)];

    public Procedural(GraphicsDevice graphics)
    {
        foreach (var banner in Catalog.Banners)
        {
            foreach (var hull in Catalog.Hulls) ships[(int)banner, (int)hull] = ShipTile(graphics, banner, hull);
            stations[(int)banner] = StationTile(graphics, banner);
        }
        foreach (var biome in Enum.GetValues<Biome>())
        {
            skies[(int)biome] = SkyTile(graphics, biome);
            worlds[(int)biome] = PlanetTile(graphics, biome);
            for (var v = 0; v < 12; v++) rocks[(int)biome, v] = RockTile(graphics, biome, v);
        }
    }

    public Texture2D Ship(Banner banner, Hull hull) => ships[(int)banner, (int)hull];
    public Texture2D Station(Banner banner) => stations[(int)banner];
    public Texture2D Rock(Biome biome, int serial) => rocks[(int)biome, serial % 12];
    public Texture2D Sky(Biome biome) => skies[(int)biome];
    public Texture2D Planet(Biome biome) => worlds[(int)biome];

    public static Texture2D Texture(GraphicsDevice device, int width, int height, Func<int, int, Color> paint)
    {
        var pixels = new Color[width * height];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++) pixels[y * width + x] = paint(x, y);
        var texture = new Texture2D(device, width, height);
        texture.SetData(pixels);
        return texture;
    }

    private sealed class Tile(int size)
    {
        private readonly Color[] pixels = new Color[size * size];

        public void Polygon(Color tint, params (float X, float Y)[] path)
        {
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var px = (x + 0.5f) * 2 / size - 1;
                var py = (y + 0.5f) * 2 / size - 1;
                var inside = false;
                for (int i = 0, j = path.Length - 1; i < path.Length; j = i++)
                {
                    var a = path[i];
                    var b = path[j];
                    if ((a.Y > py) != (b.Y > py) && px < (b.X - a.X) * (py - a.Y) / (b.Y - a.Y) + a.X)
                        inside = !inside;
                }
                if (inside) pixels[y * size + x] = tint;
            }
        }

        public void Ring(float radius, float thick, Color tint, float x0 = 0, float y0 = 0)
        {
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var px = (x + 0.5f) * 2 / size - 1 - x0;
                var py = (y + 0.5f) * 2 / size - 1 - y0;
                var length = MathF.Sqrt(px * px + py * py);
                if (length < radius && length >= radius - thick) pixels[y * size + x] = tint;
            }
        }

        public void Plate(float x, float y, float w, float h, Color tint) =>
            Polygon(tint, (x, y), (x + w, y), (x + w, y + h), (x, y + h));

        public Texture2D Upload(GraphicsDevice device)
        {
            var texture = new Texture2D(device, size, size);
            texture.SetData(pixels);
            return texture;
        }
    }

    private static Texture2D ShipTile(GraphicsDevice device, Banner banner, Hull hull)
    {
        var tile = new Tile(104);
        var paint = Banners[(int)banner];
        var shell = Color.Lerp(new Color(27, 43, 59), paint, 0.27f);
        var dark = new Color(16, 26, 40);
        var light = Color.Lerp(paint, Ink.Text, 0.25f);
        var trim = Color.Lerp(shell, light, 0.46f);
        var hefty = hull is Hull.Hauler or Hull.Capital;
        switch (banner)
        {
            case Banner.Freehold:
                tile.Polygon(shell, (-.92f,-.68f),(.59f,-.64f),(.82f,-.38f),(.19f,-.24f),(.34f,0),(.19f,.24f),
                    (.82f,.38f),(.59f,.64f),(-.92f,.68f),(-.73f,.24f),(-.95f,0),(-.73f,-.24f));
                tile.Polygon(trim,(-.80f,-.61f),(.61f,-.54f),(.67f,-.44f),(-.72f,-.38f));
                tile.Polygon(dark,(-.8f,.42f),(.7f,.43f),(.51f,.58f),(-.82f,.62f));
                tile.Plate(-.82f,-.53f,.24f,.16f,paint); tile.Plate(-.82f,.37f,.24f,.16f,paint);
                break;
            case Banner.Meridian:
                tile.Polygon(shell,(-.95f,-.36f),(-.52f,-.58f),(.26f,-.55f),(.33f,-.31f),(.86f,-.24f),(.92f,0),
                    (.86f,.24f),(.33f,.31f),(.26f,.55f),(-.52f,.58f),(-.95f,.36f));
                tile.Plate(-.76f,-.20f,1.59f,.4f,trim);
                tile.Plate(-.81f,-.44f,.89f,.12f,dark); tile.Plate(-.81f,.32f,.89f,.12f,dark);
                tile.Plate(-.89f,-.16f,.22f,.32f,paint);
                break;
            case Banner.Cinder:
                tile.Polygon(shell,(-.92f,-.69f),(-.25f,-.55f),(.97f,0),(-.25f,.55f),(-.92f,.69f),
                    (-.60f,.13f),(-.82f,0),(-.60f,-.13f));
                tile.Polygon(trim,(-.80f,-.58f),(.81f,0),(-.64f,-.17f));
                tile.Polygon(dark,(-.81f,.58f),(.81f,0),(-.64f,.14f));
                tile.Polygon(paint,(-.85f,-.59f),(-.50f,-.47f),(-.59f,-.27f));
                tile.Polygon(paint,(-.85f,.59f),(-.50f,.47f),(-.59f,.27f));
                break;
            case Banner.Vesper:
                tile.Polygon(shell,(-.88f,-.52f),(-.39f,-.71f),(.29f,-.56f),(.81f,-.30f),(.92f,-.08f),
                    (.15f,-.25f),(-.35f,0),(.15f,.25f),(.92f,.08f),(.81f,.30f),(.29f,.56f),(-.39f,.71f),(-.88f,.52f),(-.94f,0));
                tile.Polygon(trim,(-.73f,-.49f),(-.36f,-.61f),(.70f,-.30f),(-.25f,-.37f));
                tile.Polygon(dark,(-.73f,.49f),(-.36f,.61f),(.70f,.30f),(-.25f,.37f));
                tile.Plate(-.82f,-.20f,.19f,.4f,paint);
                break;
        }
        if (hefty)
        {
            tile.Plate(-.55f,-.49f,.61f,.23f,dark); tile.Plate(-.55f,.26f,.61f,.23f,dark);
            for (var i = 0; i < 3; i++)
            {
                tile.Plate(-.50f + i * .19f,-.45f,.14f,.16f,trim);
                tile.Plate(-.50f + i * .19f,.29f,.14f,.16f,trim);
            }
        }
        if (hull is Hull.Frigate or Hull.Capital or Hull.Escort)
        {
            tile.Plate(.34f,-.44f,.38f,.095f,light); tile.Plate(.34f,.345f,.38f,.095f,light);
        }
        tile.Polygon(dark,(-.43f,-.25f),(.27f,-.19f),(.43f,0),(.27f,.19f),(-.43f,.24f));
        tile.Polygon(light,(-.07f,-.14f),(.20f,-.11f),(.32f,0),(.20f,.11f),(-.07f,.14f),(-.14f,0));
        tile.Plate(-.49f,-.065f,.26f,.13f,paint);
        return tile.Upload(device);
    }

    private static Texture2D StationTile(GraphicsDevice device, Banner banner)
    {
        var tile = new Tile(296);
        var color = Banners[(int)banner];
        var baseTint = Color.Lerp(new Color(43, 55, 72), color, .20f);
        var side = Color.Lerp(baseTint, color, .22f);
        var dark = new Color(25, 31, 44);
        switch (banner)
        {
            case Banner.Freehold:
                tile.Polygon(baseTint,(-.88f,-.58f),(-.64f,-.82f),(.50f,-.78f),(.87f,-.53f),(.87f,.52f),
                    (.47f,.81f),(-.67f,.78f),(-.88f,.47f));
                tile.Polygon(dark,(-.64f,-.48f),(.59f,-.56f),(.69f,-.32f),(.68f,.36f),(.48f,.56f),(-.61f,.55f));
                tile.Plate(-.97f,-.16f,1.87f,.32f,baseTint); tile.Plate(-.14f,-.92f,.28f,1.82f,side);
                foreach (var pole in new[] { -1f, 1f })
                {
                    var y = pole * .665f;
                    tile.Plate(-.58f, y - .045f, 1.02f, .09f, dark);
                    for (var slat = 0; slat < 9; slat++)
                        tile.Plate(-.54f + slat * .109f, y - .017f, .056f, .035f, side);
                    tile.Plate(pole * .72f - .035f, -.43f, .07f, .86f, dark);
                    for (var lamp = 0; lamp < 7; lamp++)
                        tile.Plate(pole * .72f - .014f, -.37f + lamp * .11f, .028f, .039f, side);
                }
                break;
            case Banner.Meridian:
                tile.Plate(-.28f,-.89f,.57f,1.76f,side);
                for (var i = 0; i < 3; i++)
                {
                    var y = -.69f + i * .58f;
                    tile.Plate(-.84f,y,1.68f,.28f,baseTint);
                    tile.Plate(-.76f,y+.06f,.44f,.08f,color);
                    tile.Plate(.35f,y+.06f,.42f,.08f,color);
                }
                break;
            case Banner.Cinder:
                tile.Polygon(baseTint,(0,-.94f),(.91f,.47f),(.52f,.68f),(0,.37f),(-.52f,.68f),(-.91f,.47f));
                tile.Polygon(dark,(0,-.61f),(.59f,.38f),(0,.13f),(-.59f,.38f));
                tile.Polygon(side,(-.15f,-.64f),(.15f,-.64f),(.22f,.66f),(0,.88f),(-.22f,.66f));
                break;
            case Banner.Vesper:
                tile.Ring(.91f,.14f,baseTint); tile.Ring(.74f,.05f,color);
                tile.Plate(-.10f,-.91f,.20f,1.82f,side); tile.Plate(-.82f,-.10f,1.64f,.20f,side);
                break;
        }
        tile.Ring(.39f,.031f,dark);
        tile.Ring(.36f,.34f,baseTint);
        tile.Ring(.35f,.053f,side); tile.Ring(.266f,.046f,dark); tile.Ring(.19f,.036f,color);
        tile.Plate(-.09f,-.09f,.18f,.18f,dark);
        tile.Plate(-.057f,-.057f,.114f,.114f,Ink.Text);
        for (var i = 0; i < 8; i++)
        {
            var angle = i * MathF.PI / 4f;
            var x = MathF.Cos(angle) * 0.67f;
            var y = MathF.Sin(angle) * 0.67f;
            tile.Plate(x - .045f,y - .019f,.09f,.038f,color);
        }
        return tile.Upload(device);
    }

    private static Texture2D RockTile(GraphicsDevice device, Biome biome, int index)
    {
        var rng = new Random(index * 45 + (int)biome * 97 + 12);
        var radius = Enumerable.Range(0, 11).Select(_ => .70f + rng.NextSingle() * .24f).ToArray();
        var color = Color.Lerp(new Color(35, 38, 47), Biomes[(int)biome], .5f);
        return Texture(device, 88, 88, (x, y) =>
        {
            var p = new Vector2(x / 43.5f - 1, y / 43.5f - 1);
            var angle = (MathF.Atan2(p.Y, p.X) + MathF.PI) * 11 / MathF.Tau;
            var a = (int)angle % 11;
            var edge = MathHelper.Lerp(radius[a], radius[(a + 1) % 11], angle - (int)angle);
            var d = p.Length() / edge;
            if (d > 1) return Color.Transparent;
            var n = Fractal(p.X * 5 + index, p.Y * 5, index * 71 + 4);
            var facets = (int)(n * 6) / 6f;
            var lighting = Math.Clamp(.25f - p.Y * .38f - p.X * .18f + facets * .35f, 0, 1);
            var lit = Color.Lerp(color, new Color(193, 171, 151), lighting * .66f);
            var mineral = Fractal(p.Y * 2.6f + index * 7, p.X * 8.5f, index * 83 + 23);
            if (mineral > .68f) lit = Color.Lerp(lit, Biomes[(int)biome], .42f);
            var facetEdge = MathF.Abs(n * 6 - MathF.Round(n * 6));
            if (facetEdge < .034f) lit = Color.Lerp(lit, color, .59f);
            if (d > .89f) lit = Color.Lerp(lit, color, p.Y > 0 ? .64f : .14f);
            return Ink.Alpha(lit, (int)(Math.Clamp((1 - d) * 58, 0, 1) * 255));
        });
    }

    private static Texture2D SkyTile(GraphicsDevice device, Biome biome)
    {
        var bias = (int)biome * 1727 + 199;
        var tone = Biomes[(int)biome];
        return Texture(device, 500, 310, (x, y) =>
        {
            var u = x / 499f;
            var v = y / 309f;
            var flow = v - .68f + MathF.Sin(u * 4.3f + bias * .01f) * .23f + u * .13f;
            var n = Fractal(u * 5.1f + bias, v * 4.2f, bias);
            var shape = MathF.Exp(-flow * flow * 29) * MathF.Pow(n, 2.0f);
            var light = Math.Clamp(shape * .60f, 0, .58f);
            var coal = new Color(7, 12, 22);
            return Color.Lerp(coal, tone, light);
        });
    }

    private static Texture2D PlanetTile(GraphicsDevice device, Biome biome)
    {
        var tone = Biomes[(int)biome];
        var bias = (int)biome * 65 + 481;
        return Texture(device, 336, 336, (x, y) =>
        {
            var p = new Vector2(x / 167.5f - 1, y / 167.5f - 1) / .91f;
            var d = p.Length();
            if (d > 1)
            {
                if (d > 1.10f) return Color.Transparent;
                var rim = (1.10f - d) * (.45f - p.X * .23f - p.Y * .12f);
                return Ink.Alpha(tone, (int)(rim * 410));
            }
            var n = MathF.Sqrt(1 - d * d);
            var field = Fractal((p.X + n * .32f) * 4 + bias, (p.Y - n * .15f) * 4, bias);
            if (biome == Biome.Gas)
                field = .57f + .24f * MathF.Sin(p.Y * 53 + field * 4) + .09f * MathF.Sin(p.Y * 112);
            var light = Math.Clamp(-p.X * .77f - p.Y * .45f + n * .34f - .03f, 0, 1);
            var color = Color.Lerp(new Color(15, 20, 33), tone, field * .74f + .11f);
            var bright = Color.Lerp(color, new Color(218, 161, 118), .16f + field * .17f);
            return Color.Lerp(new Color(8, 12, 23), bright, MathF.Pow(light, .76f));
        });
    }

    private static float Fractal(float x, float y, int seed)
    {
        var f = 0f;
        var weight = .55f;
        for (var i = 0; i < 4; i++)
        {
            var ax = (int)MathF.Floor(x);
            var ay = (int)MathF.Floor(y);
            var fx = x - ax; var fy = y - ay;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            var top = MathHelper.Lerp(Hash(ax, ay, seed), Hash(ax + 1, ay, seed), fx);
            var bottom = MathHelper.Lerp(Hash(ax, ay + 1, seed), Hash(ax + 1, ay + 1, seed), fx);
            f += MathHelper.Lerp(top, bottom, fy) * weight;
            x *= 2.13f; y *= 2.07f; weight *= .46f;
        }
        return f;
    }

    private static float Hash(int x, int y, int seed)
    {
        var n = unchecked((uint)(x * 1274126177 + y * 4194319 + seed * 9349));
        n = (n ^ n >> 15) * 2246822519u;
        return (n ^ n >> 13) / (float)uint.MaxValue;
    }

    public void Dispose()
    {
        foreach (var texture in ships) texture.Dispose();
        foreach (var texture in stations) texture.Dispose();
        foreach (var texture in rocks) texture.Dispose();
        foreach (var texture in worlds) texture.Dispose();
        foreach (var texture in skies) texture.Dispose();
    }
}

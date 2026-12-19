using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class Procedural : IDisposable
{
    public const int EngineeringTextureSize = 384;
    private const int HullTextureSize = 320;
    internal const int RockTextureSize = 320;
    private const int HomeStationSize = 640;
    private const int BlueprintWidth = 800;
    private const int BlueprintHeight = 450;
    private const int NebulaWidth = 640;
    private const int NebulaHeight = 320;
    private const int BannerSlots = 4;
    private const int HullSlots = 6;
    private const int FacilitySlots = 6;
    private const int BiomeSlots = 5;
    private const int RockVariants = 12;

    // Key light for hull plating and rocks (unit vectors, screen space, +Y down): the authored art is top-lit.
    private const float KeyX = -.431f, KeyY = -.902f;
    private const float RockKeyX = -.37f, RockKeyY = -.77f, RockKeyZ = .52f;
    // Planet sun keeps the authored (deliberately un-normalised) coefficients so the terminator stays where it was.
    private const float SunX = -.77f, SunY = -.45f, SunZ = .34f;
    private const int DitherSeed = 0x5EED;
    private const float NoiseBound = 100000f;

    private readonly Texture2D[,] ships = new Texture2D[BannerSlots, HullSlots];
    private readonly Texture2D?[,] engineeringHulls = new Texture2D[BannerSlots, HullSlots];
    private readonly GraphicsDevice device;
    private readonly Texture2D[] stations = new Texture2D[BannerSlots];
    private Texture2D? colonyBerth;
    private Texture2D? homeStation;
    private Texture2D? blueprintHangar;
    private Texture2D? blueprintMining;
    private Texture2D? blueprintWake;
    private Texture2D? nebula;

    // Legacy illustration names now resolve to the generated procedural plates so no deck falls back to a PNG.
    public Texture2D Hangar => BlueprintHangar;
    public Texture2D Mining => BlueprintMining;
    public Texture2D Wake => BlueprintWake;
    public Texture2D Exchange => HomeStation;

    /// <summary>Tier-III Freehold home station: concentric rings, docking clamps, slipway gantries and furnace windows.</summary>
    public Texture2D HomeStation => homeStation ??= HomeStationTile(device);
    public Texture2D BlueprintHangar => blueprintHangar ??= BlueprintHangarPlate(device);
    public Texture2D BlueprintMining => blueprintMining ??= BlueprintMiningPlate(device);
    public Texture2D BlueprintWake => blueprintWake ??= BlueprintWakePlate(device);
    /// <summary>Transparent 2:1 procedural dust/caustic overlay tinted by the caller in flight.</summary>
    public Texture2D Nebula => nebula ??= NebulaTile(device);

    private readonly Texture2D[,] facilities = new Texture2D[BannerSlots, FacilitySlots];
    private readonly Texture2D[,] rocks = new Texture2D[BiomeSlots, RockVariants];
    private readonly Texture2D[] worlds = new Texture2D[BiomeSlots];
    private readonly Texture2D[] skies = new Texture2D[BiomeSlots];
    private bool disposed;

    public Procedural(GraphicsDevice graphics)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        device = graphics;
        try
        {
            // `??=` keeps aliased or repeated catalog entries from orphaning an already-built GPU texture.
            foreach (var banner in Catalog.Banners)
            {
                var b = (int)banner;
                if ((uint)b >= BannerSlots) continue;
                foreach (var hull in Catalog.Hulls)
                {
                    var h = (int)hull;
                    if ((uint)h < HullSlots) ships[b, h] ??= ShipTile(graphics, banner, hull);
                }
                stations[b] ??= StationTile(graphics, banner);
            }
            foreach (var biome in Enum.GetValues<Biome>())
            {
                var slot = (int)biome;
                if ((uint)slot < BiomeSlots) BuildBiome(graphics, biome, slot);
            }
            // Back-fill any slot the catalogs skipped so lookups never hand a null texture to the renderer.
            for (var b = 0; b < BannerSlots; b++)
            {
                for (var h = 0; h < HullSlots; h++) ships[b, h] ??= ShipTile(graphics, (Banner)b, (Hull)h);
                stations[b] ??= StationTile(graphics, (Banner)b);
                for (var i = 0; i < FacilitySlots; i++)
                    facilities[b, i] = FacilityTile(graphics, (Banner)b, (Facility)i);
            }
            for (var slot = 0; slot < BiomeSlots; slot++) BuildBiome(graphics, (Biome)slot, slot);
            colonyBerth = BuildColonyBerth();
        }
        catch
        {
            Dispose(); // a failed bake must not strand the textures that were already uploaded
            throw;
        }
    }

    private void BuildBiome(GraphicsDevice graphics, Biome biome, int slot)
    {
        skies[slot] ??= SkyTile(graphics, biome);
        worlds[slot] ??= PlanetTile(graphics, biome);
        // Rock variants bake lazily: 320 px variants are costly and a session touches only a fraction of them.
    }

    // Lookups wrap instead of throwing: negative rock serials and out-of-range enum values from old saves stay valid.
    public Texture2D Ship(Banner banner, Hull hull)
    {
        var b = Wrap((int)banner, BannerSlots);
        var h = Wrap((int)hull, HullSlots);
        return ships[b, h] ??= ShipTile(device, (Banner)b, (Hull)h);
    }
    public Texture2D EngineeringHull(Banner banner, Hull hull)
    {
        var b = Wrap((int)banner, BannerSlots);
        var h = Wrap((int)hull, HullSlots);
        return engineeringHulls[b, h] ??= ShipTile(device, (Banner)b, (Hull)h, engineering: true);
    }

    private Texture2D BuildColonyBerth()
    {
        var colony = new Tile(384, 217, surfaceSheen: .31f, weathering: .64f);
        ColonyBerth(colony, Banners[(int)Banner.Freehold]);
        return colony.Upload(device);
    }

    public Texture2D Station(Banner banner, bool home)
    {
        if (banner == Banner.Freehold && !home)
            return colonyBerth ??= BuildColonyBerth();
        var b = Wrap((int)banner, BannerSlots);
        return stations[b] ??= StationTile(device, (Banner)b);
    }

    public Texture2D PortModule(Banner banner, Facility facility)
    {
        var b = Wrap((int)banner, BannerSlots);
        var f = Wrap((int)facility, FacilitySlots);
        return facilities[b, f] ??= FacilityTile(device, (Banner)b, (Facility)f);
    }
    public Texture2D Rock(Biome biome, int serial)
    {
        var slot = Wrap((int)biome, BiomeSlots);
        var variant = Wrap(serial, RockVariants);
        return rocks[slot, variant] ??= Bake(device, RockTextureSize, RockTextureSize, RockShader((Biome)slot, variant));
    }
    public Texture2D Sky(Biome biome)
    {
        var b = Wrap((int)biome, BiomeSlots);
        return skies[b] ??= SkyTile(device, (Biome)b);
    }

    public Texture2D Planet(Biome biome)
    {
        var b = Wrap((int)biome, BiomeSlots);
        return worlds[b] ??= PlanetTile(device, (Biome)b);
    }

    public static Texture2D Texture(GraphicsDevice device, int width, int height, Func<int, int, Color> paint)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(paint);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), width, "Texture width must be positive.");
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), height, "Texture height must be positive.");
        // Caller-supplied painters may carry state, so this path stays sequential and row-major.
        var pixels = new Color[checked(width * height)];
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++) pixels[row + x] = paint(x, y);
        }
        return Commit(device, width, height, pixels);
    }

    // Internal shaders are pure functions of (x, y), so rows bake in parallel with bit-identical output.
    private static Texture2D Bake(GraphicsDevice device, int width, int height, Func<int, int, Color> shade)
    {
        var pixels = new Color[width * height];
        System.Threading.Tasks.Parallel.For(0, height, y =>
        {
            var row = y * width;
            for (var x = 0; x < width; x++) pixels[row + x] = shade(x, y);
        });
        return Commit(device, width, height, pixels);
    }

    private static Texture2D BakeRaw(GraphicsDevice device, int width, int height, Func<int, int, Color> paint)
    {
        var pixels = new Color[width * height];
        System.Threading.Tasks.Parallel.For(0, height, y =>
        {
            var row = y * width;
            for (var x = 0; x < width; x++) pixels[row + x] = paint(x, y);
        });
        return Commit(device, width, height, pixels);
    }

    // DesktopGL allocates the mip levels without filling them when only level zero is uploaded.
    private static Texture2D Commit(GraphicsDevice device, int width, int height, Color[] pixels)
    {
        var texture = new Texture2D(device, width, height, true, SurfaceFormat.Color);
        try
        {
            texture.SetData(pixels);
            for (var level = 1; level < texture.LevelCount; level++)
            {
                var mipWidth = Math.Max(1, width / 2);
                var mipHeight = Math.Max(1, height / 2);
                BuildMip(pixels, width, height, mipWidth, mipHeight);
                texture.SetData(level, null, pixels, 0, mipWidth * mipHeight);
                width = mipWidth;
                height = mipHeight;
            }
        }
        catch
        {
            texture.Dispose();
            throw;
        }
        return texture;
    }

    // Commit owns the uploaded level. In row order each output index is at or before
    // the first source pixel of its block, so no later block needs the overwritten pixel.
    private static void BuildMip(Color[] pixels, int width, int height, int mipWidth, int mipHeight)
    {
        for (var y = 0; y < mipHeight; y++)
        {
            var top = y * height / mipHeight;
            var bottom = (y + 1) * height / mipHeight;
            for (var x = 0; x < mipWidth; x++)
            {
                var left = x * width / mipWidth;
                var right = (x + 1) * width / mipWidth;
                var covered = 0;
                var color = new Lin();
                for (var sy = top; sy < bottom; sy++)
                for (var sx = left; sx < right; sx++)
                {
                    var pixel = pixels[sy * width + sx];
                    if (pixel.A == 0) continue;
                    covered += pixel.A;
                    color += Lin.From(pixel) * pixel.A;
                }
                if (covered == 0)
                {
                    pixels[y * mipWidth + x] = default;
                    continue;
                }
                // Weight the linear colour by coverage so transparent texels do not darken the plate edge.
                var averageCoverage = covered / (255f * (right - left) * (bottom - top));
                pixels[y * mipWidth + x] = Encode(color * (1f / covered), averageCoverage, x, y);
            }
        }
    }

    // Linear-light RGB. Palette ramps stay in authored sRGB; lighting, coverage and glow are composited here.
    private readonly struct Lin(float r, float g, float b)
    {
        private static readonly float[] Table = BuildTable();
        public readonly float R = r, G = g, B = b;

        public float Luma => .2126f * R + .7152f * G + .0722f * B;

        public static Lin From(Color color) => new(Table[color.R], Table[color.G], Table[color.B]);

        public static Lin From(int red, int green, int blue) =>
            new(Table[Math.Clamp(red, 0, 255)], Table[Math.Clamp(green, 0, 255)], Table[Math.Clamp(blue, 0, 255)]);

        // sRGB electro-optical transfer for a 0..255 channel value.
        public static float Decode(float channel)
        {
            if (!(channel > 0f)) return 0f;
            var v = MathF.Min(channel * (1f / 255f), 1f);
            return v <= .04045f ? v * (1f / 12.92f) : MathF.Pow((v + .055f) * (1f / 1.055f), 2.4f);
        }

        public static Lin Mix(Lin a, Lin b, float t) =>
            new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

        public static Lin operator +(Lin a, Lin b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
        public static Lin operator *(Lin a, float k) => new(a.R * k, a.G * k, a.B * k);

        private static float[] BuildTable()
        {
            var table = new float[256];
            for (var i = 0; i < table.Length; i++) table[i] = Decode(i);
            return table;
        }
    }

    // Coverage goes through Ink.Alpha so the project's existing straight/premultiplied convention is honoured.
    private static Color Encode(Lin color, float coverage, int x, int y)
    {
        if (!(coverage > 0f)) return Color.Transparent; // also rejects NaN
        var alpha = coverage >= 1f ? 255 : (int)(coverage * 255f + .5f);
        if (alpha <= 0) return Color.Transparent;
        // Sub-LSB luminance dither breaks 8-bit banding in dark gradients; kept under half a step so exact
        // palette values round-trip unchanged.
        var dither = (Hash(x, y, DitherSeed) - .5f) * .996f;
        var solid = new Color(Quantize(color.R, dither), Quantize(color.G, dither), Quantize(color.B, dither));
        return alpha >= 255 ? solid : Ink.Alpha(solid, alpha);
    }

    private static int Quantize(float linear, float dither)
    {
        if (!(linear > 0f)) return 0;
        if (linear >= 1f) return 255;
        var s = linear <= .0031308f ? linear * 12.92f : 1.055f * MathF.Pow(linear, 1f / 2.4f) - .055f;
        return Math.Clamp((int)MathF.Floor(s * 255f + .5f + dither), 0, 255);
    }

    // Layered signed-distance compositor: analytic edge coverage, bevel relief, contact shadows and light spill
    // accumulated in premultiplied linear light.
    private sealed class Tile(int size, int seed, float surfaceSheen = .07f, float weathering = .09f)
    {
        private const float HighlightGain = .55f;
        private const float ShadeGain = .42f;
        private const float ShadowGain = .38f;

        private readonly float[] red = new float[size * size];
        private readonly float[] green = new float[size * size];
        private readonly float[] blue = new float[size * size];
        private readonly float[] alpha = new float[size * size];
        private readonly float texel = 2f / size;
        private readonly float reach = MathF.Max(5f / size, .022f); // contact-shadow throw

        public void Polygon(Color tint, params (float X, float Y)[] path)
        {
            if (path is null || path.Length < 3) return;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (var i = 0; i < path.Length; i++)
            {
                var (vx, vy) = path[i];
                if (!float.IsFinite(vx) || !float.IsFinite(vy)) return;
                minX = MathF.Min(minX, vx); maxX = MathF.Max(maxX, vx);
                minY = MathF.Min(minY, vy); maxY = MathF.Max(maxY, vy);
            }
            if (!Window(minX, minY, maxX, maxY, out var left, out var top, out var right, out var bottom)) return;
            var ink = Lin.From(tint);
            var tone = MathF.Sqrt(ink.Luma);
            var opacity = tint.A / 255f;
            var bevel = Bevel(MathF.Min(maxX - minX, maxY - minY));
            for (var y = top; y <= bottom; y++)
            {
                var py = (y + .5f) * texel - 1f;
                for (var x = left; x <= right; x++)
                {
                    var px = (x + .5f) * texel - 1f;
                    var inside = false;
                    var best = float.MaxValue;
                    float bx = 0f, by = 0f;
                    for (int i = 0, j = path.Length - 1; i < path.Length; j = i++)
                    {
                        var a = path[i];
                        var b = path[j];
                        var ex = b.X - a.X;
                        var ey = b.Y - a.Y;
                        var wx = px - a.X;
                        var wy = py - a.Y;
                        var span = ex * ex + ey * ey;
                        var t = span > 1e-12f ? Math.Clamp((wx * ex + wy * ey) / span, 0f, 1f) : 0f;
                        var dx = wx - ex * t;
                        var dy = wy - ey * t;
                        var dd = dx * dx + dy * dy;
                        if (dd < best) { best = dd; bx = dx; by = dy; }
                        // Even-odd crossing; the straddle test guarantees ey != 0 before the divide.
                        if ((a.Y > py) != (b.Y > py) && px < ex * (py - a.Y) / ey + a.X) inside = !inside;
                    }
                    var dist = MathF.Sqrt(best);
                    var sign = inside ? -1f : 1f;
                    var inv = dist > 1e-6f ? sign / dist : 0f;
                    Stamp(y * size + x, px, py, dist * sign, bx * inv, by * inv, ink, tone, opacity, bevel);
                }
            }
        }

        public void Ring(float radius, float thick, Color tint, float x0 = 0, float y0 = 0)
        {
            if (!float.IsFinite(radius) || !float.IsFinite(thick) || !float.IsFinite(x0) || !float.IsFinite(y0)) return;
            if (radius <= 0f || thick <= 0f) return;
            if (!Window(x0 - radius, y0 - radius, x0 + radius, y0 + radius,
                    out var left, out var top, out var right, out var bottom)) return;
            var inner = radius - thick; // <= 0 collapses the annulus into a disc
            var ink = Lin.From(tint);
            var tone = MathF.Sqrt(ink.Luma);
            var opacity = tint.A / 255f;
            var bevel = Bevel(inner > 0f ? thick : radius * 2f);
            for (var y = top; y <= bottom; y++)
            {
                var py = (y + .5f) * texel - 1f;
                var dy = py - y0;
                for (var x = left; x <= right; x++)
                {
                    var px = (x + .5f) * texel - 1f;
                    var dx = px - x0;
                    var length = MathF.Sqrt(dx * dx + dy * dy);
                    var inv = length > 1e-6f ? 1f / length : 0f;
                    var rim = length - radius;
                    var bore = inner - length;
                    if (inner <= 0f || rim >= bore)
                        Stamp(y * size + x, px, py, rim, dx * inv, dy * inv, ink, tone, opacity, bevel);
                    else
                        Stamp(y * size + x, px, py, bore, -dx * inv, -dy * inv, ink, tone, opacity, bevel);
                }
            }
        }

        public void Plate(float x, float y, float w, float h, Color tint)
        {
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(w) || !float.IsFinite(h)) return;
            var hw = MathF.Abs(w) * .5f;
            var hh = MathF.Abs(h) * .5f;
            if (hw <= 0f || hh <= 0f) return;
            var cx = x + w * .5f;
            var cy = y + h * .5f;
            if (!Window(cx - hw, cy - hh, cx + hw, cy + hh, out var left, out var top, out var right, out var bottom)) return;
            var ink = Lin.From(tint);
            var tone = MathF.Sqrt(ink.Luma);
            var opacity = tint.A / 255f;
            var bevel = Bevel(MathF.Min(hw, hh) * 2f);
            for (var row = top; row <= bottom; row++)
            {
                var py = (row + .5f) * texel - 1f;
                var dy = py - cy;
                var qy = MathF.Abs(dy) - hh;
                for (var col = left; col <= right; col++)
                {
                    var px = (col + .5f) * texel - 1f;
                    var dx = px - cx;
                    var qx = MathF.Abs(dx) - hw;
                    float sd, nx, ny;
                    if (qx > 0f || qy > 0f)
                    {
                        var ox = MathF.Max(qx, 0f);
                        var oy = MathF.Max(qy, 0f);
                        sd = MathF.Sqrt(ox * ox + oy * oy);
                        var inv = sd > 1e-12f ? 1f / sd : 0f;
                        nx = MathF.CopySign(ox, dx) * inv;
                        ny = MathF.CopySign(oy, dy) * inv;
                    }
                    else if (qx > qy) { sd = qx; nx = MathF.CopySign(1f, dx); ny = 0f; }
                    else { sd = qy; nx = 0f; ny = MathF.CopySign(1f, dy); }
                    Stamp(row * size + col, px, py, sd, nx, ny, ink, tone, opacity, bevel);
                }
            }
        }

        // Emissive bounce: adds light to surfaces already present without ever widening the silhouette.
        public void Spill(float x0, float y0, float radius, Color tint, float strength)
        {
            if (!float.IsFinite(x0) || !float.IsFinite(y0) || !float.IsFinite(radius)) return;
            if (radius <= 0f || !(strength > 0f)) return;
            if (!Window(x0 - radius, y0 - radius, x0 + radius, y0 + radius,
                    out var left, out var top, out var right, out var bottom)) return;
            var ink = Lin.From(tint);
            var rr = radius * radius;
            for (var y = top; y <= bottom; y++)
            {
                var dy = (y + .5f) * texel - 1f - y0;
                for (var x = left; x <= right; x++)
                {
                    var dx = (x + .5f) * texel - 1f - x0;
                    var dd = dx * dx + dy * dy;
                    if (dd >= rr) continue;
                    var i = y * size + x;
                    var under = alpha[i];
                    if (under <= 0f) continue;
                    var fall = 1f - dd / rr;
                    fall = fall * fall * strength * under; // premultiplied add
                    red[i] += ink.R * fall;
                    green[i] += ink.G * fall;
                    blue[i] += ink.B * fall;
                }
            }
        }

        public DirectionalRim Rim()
        {
            const int outputSize = 96;
            var coverage = new byte[outputSize * outputSize];
            for (var y = 0; y < outputSize; y++)
            for (var x = 0; x < outputSize; x++)
            {
                var sourceX = (2 * x + 1) * size / (2 * outputSize);
                var sourceY = (2 * y + 1) * size / (2 * outputSize);
                coverage[y * outputSize + x] = (byte)(255 * Math.Clamp(alpha[sourceY * size + sourceX], 0f, 1f));
            }
            return new(outputSize, coverage);
        }

        public Texture2D Upload(GraphicsDevice device)
        {
            var pixels = new Color[size * size];
            for (var i = 0; i < pixels.Length; i++)
            {
                var a = alpha[i];
                if (a <= 1e-4f) continue; // default(Color) is already fully transparent
                var inv = 1f / a;
                pixels[i] = Encode(new Lin(red[i] * inv, green[i] * inv, blue[i] * inv), a, i % size, i / size);
            }
            return Commit(device, size, size, pixels);
        }

        // Clipped pixel window of a shape plus its anti-alias and shadow margin; untouched pixels cost nothing.
        private bool Window(float minX, float minY, float maxX, float maxY,
            out int left, out int top, out int right, out int bottom)
        {
            var pad = reach + texel;
            var half = size * .5f;
            left = Math.Max(0, (int)MathF.Floor((Math.Clamp(minX, -2f, 2f) - pad + 1f) * half));
            top = Math.Max(0, (int)MathF.Floor((Math.Clamp(minY, -2f, 2f) - pad + 1f) * half));
            right = Math.Min(size - 1, (int)MathF.Ceiling((Math.Clamp(maxX, -2f, 2f) + pad + 1f) * half));
            bottom = Math.Min(size - 1, (int)MathF.Ceiling((Math.Clamp(maxY, -2f, 2f) + pad + 1f) * half));
            return left <= right && top <= bottom;
        }

        // Bevel width tracks feature size so slats and lamps keep a flat face instead of turning into pillows.
        private float Bevel(float extent) =>
            Math.Clamp(extent * .22f, 1.2f * texel, MathF.Max(2.2f * texel, .03f));

        // sd: signed distance (negative inside); (nx, ny): outward unit normal of the nearest edge.
        private void Stamp(int i, float px, float py, float sd, float nx, float ny, Lin ink, float tone,
            float opacity, float bevel)
        {
            var under = alpha[i];
            // Relative-albedo relief: a layer lighter than what it lands on reads as raised plating, a darker one
            // as a recessed well, and a matching one stays seamless.
            var rise = 1f;
            if (under > 1e-4f)
            {
                var below = MathF.Sqrt(MathF.Max(0f, (red[i] * .2126f + green[i] * .7152f + blue[i] * .0722f) / under));
                rise = Math.Clamp((tone - below) * 8f, -1f, 1f);
            }
            var facing = nx * KeyX + ny * KeyY;
            var cover = Math.Clamp(.5f - sd / texel, 0f, 1f) * opacity;
            if (rise > 0f && under > 1e-4f && cover < 1f && sd < reach)
            {
                // Contact shadow thrown onto the surface beneath, on the side facing away from the key light.
                var fall = 1f - MathF.Max(sd, 0f) / reach;
                var occlude = 1f - ShadowGain * fall * fall * (.5f - .5f * facing) * rise * opacity * (1f - cover);
                red[i] *= occlude;
                green[i] *= occlude;
                blue[i] *= occlude;
            }
            if (cover <= 0f) return;

            var edge = 1f - Smooth(-sd / bevel);
            var relief = facing * edge * rise;
            var sheen = 1f + surfaceSheen * (px * KeyX + py * KeyY);
            var grain = 1f + weathering * (Fractal(px * 6f + seed, py * 6f, seed, 3) - .5f);
            var gain = sheen * grain;
            var r = ink.R * gain;
            var g = ink.G * gain;
            var b = ink.B * gain;
            if (relief > 0f)
            {
                var lift = relief * HighlightGain;
                r += (r * .6f + .05f) * lift;
                g += (g * .6f + .05f) * lift;
                b += (b * .6f + .05f) * lift;
            }
            else
            {
                var sink = 1f + relief * ShadeGain;
                r *= sink;
                g *= sink;
                b *= sink;
            }
            var keep = 1f - cover; // Porter-Duff "over" in premultiplied space conserves coverage exactly
            red[i] = r * cover + red[i] * keep;
            green[i] = g * cover + green[i] * keep;
            blue[i] = b * cover + blue[i] * keep;
            alpha[i] = cover + under * keep;
        }
    }

    private readonly Dictionary<(Hull, Paint, Finish, bool), Texture2D> painted = [];

    public static Color Pigment(Paint paint, Color fallback) => paint switch
    {
        Paint.Amber => Ink.Amber, Paint.Glacier => Materials[(int)Material.Ice], Paint.Mint => Ink.Mint,
        Paint.Ember => Banners[(int)Banner.Cinder], Paint.Violet => Banners[(int)Banner.Vesper],
        Paint.Ivory => Ink.Text, Paint.Graphite => Ink.Faint, _ => fallback
    };

    public Texture2D PaintedHull(Banner banner, Hull hull, Livery scheme, bool engineering = false)
    {
        var stock = engineering ? EngineeringHull(banner, hull) : Ship(banner, hull);
        if (banner != Banner.Freehold || scheme.Hull == Paint.Factory && scheme.Finish == Finish.Satin) return stock;
        var key = (hull, scheme.Hull, scheme.Finish, engineering);
        if (!painted.TryGetValue(key, out var tile))
            painted[key] = tile = ShipTile(stock.GraphicsDevice, banner, hull, scheme, engineering);
        return tile;
    }

    private static Texture2D FacilityTile(GraphicsDevice device, Banner frame, Facility facility)
    {
        var tile = new Tile(128, 900 + (int)frame * 17 + (int)facility, surfaceSheen: .29f, weathering: .32f);
        var tint = Banners[(int)frame];
        var voidMetal = new Color(15, 21, 29);
        var girder = new Color(42, 52, 62);
        var steel = Ink.Mix(new Color(91, 102, 109), tint, .15f);
        var alloy = Ink.Mix(new Color(169, 174, 164), tint, .14f);
        var livery = Ink.Mix(new Color(81, 85, 83), tint, .58f);
        var hazard = new Color(171, 124, 73);
        var lamp = new Color(207, 180, 117);

        // The end at negative X seats under the parent frame. Keep the builder's
        // load-bearing joint and paint scheme with the hardware after capture.
        tile.Plate(-.97f, -.16f, .84f, .32f, voidMetal);
        switch (frame)
        {
            case Banner.Meridian:
                tile.Plate(-.94f, -.20f, .68f, .38f, girder);
                tile.Plate(-.92f, -.15f, .67f, .12f, alloy);
                tile.Plate(-.67f, -.18f, .12f, .36f, steel);
                break;
            case Banner.Cinder:
                tile.Polygon(girder,(-.95f,-.34f),(-.46f,-.26f),(-.09f,-.13f),(-.09f,.15f),(-.52f,.25f),(-.95f,.34f));
                tile.Polygon(livery,(-.93f,-.29f),(-.51f,-.26f),(-.17f,-.11f),(-.32f,-.04f),(-.88f,-.14f));
                break;
            case Banner.Vesper:
                for (var side = -1; side <= 1; side += 2)
                    tile.Polygon(steel,(-.95f,side*.34f),(-.62f,side*.25f),(-.11f,side*.12f),
                        (-.13f,side*.06f),(-.68f,side*.15f),(-.95f,side*.24f));
                break;
            default:
                tile.Plate(-.96f,-.22f,.71f,.13f,alloy);
                tile.Plate(-.96f,.09f,.71f,.13f,steel);
                tile.Plate(-.65f,-.21f,.14f,.42f,girder);
                break;
        }

        void Housing(float x, float y, float width, float height, Color face)
        {
            var edge = Math.Min(.11f, height * .23f);
            tile.Polygon(voidMetal,(x,y+edge),(x+edge,y-.02f),(x+width-edge,y-.02f),(x+width+.04f,y+edge),
                (x+width+.04f,y+height-edge),(x+width-edge,y+height+.055f),(x+edge,y+height+.055f),(x,y+height-edge));
            tile.Polygon(face,(x+.035f,y+edge),(x+edge,y),(x+width-edge,y),(x+width,y+edge),
                (x+width,y+height-edge),(x+width-edge,y+height),(x+edge,y+height),(x+.035f,y+height-edge));
            tile.Plate(x+edge,y+.025f,width-edge*2,.033f,alloy);
            tile.Plate(x+edge,y+height-.060f,width-edge*2,.033f,girder);
        }

        switch (facility)
        {
            case Facility.Exchange:
                // A dock transfer gantry with outboard rams and a recessed belt of cargo rollers.
                Housing(-.41f,-.66f,.50f,1.32f,steel);
                tile.Plate(-.23f,-.48f,.22f,.96f,voidMetal);
                for (var i = 0; i < 7; i++)
                    tile.Plate(-.19f,-.433f+i*.126f,.127f,.048f,i % 3 == 0 ? alloy : girder);
                for (var side = -1; side <= 1; side += 2)
                {
                    var y = side * .44f;
                    Housing(-.03f,y-.15f,.79f,.30f,girder);
                    tile.Plate(.11f,y-.063f,.43f,.126f,voidMetal);
                    tile.Plate(.18f,y-.048f,.36f,.067f,alloy);
                    Housing(.53f,y-.19f,.27f,.38f,livery);
                    tile.Plate(.70f,y-.084f,.054f,.168f,lamp);
                }
                break;

            case Facility.Refinery:
                // Wide ore intake in the centre, with a separately housed outlet on each shoulder.
                Housing(-.40f,-.62f,1.11f,1.24f,steel);
                tile.Polygon(girder,(-.30f,-.27f),(.66f,-.29f),(.88f,-.23f),(.88f,.23f),(.66f,.29f),(-.30f,.27f));
                tile.Polygon(voidMetal,(-.16f,-.12f),(.67f,-.19f),(.82f,-.16f),(.82f,.16f),(.67f,.19f),(-.16f,.12f));
                for (var i = 0; i < 4; i++)
                    tile.Plate(.02f+i*.17f,-.108f-i*.013f,.039f,.216f+i*.026f,girder);
                tile.Plate(.69f,-.25f,.14f,.046f,alloy);
                tile.Plate(.69f,.208f,.14f,.046f,alloy);
                for (var side = -1; side <= 1; side += 2)
                {
                    var y = side * .465f;
                    Housing(.02f,y-.13f,.64f,.26f,livery);
                    tile.Plate(.22f,y-.062f,.44f,.125f,girder);
                    tile.Ring(.150f,.150f,alloy,.67f,y);
                    tile.Ring(.101f,.101f,voidMetal,.67f,y);
                    tile.Plate(.609f,y+.022f,.122f,.039f,hazard);
                }
                break;

            case Facility.Depot:
                // Raised, replaceable containers across the fixed stack frame.
                Housing(-.42f,-.66f,.50f,1.32f,girder);
                for (var row = -1; row <= 1; row++)
                {
                    var y = row * .43f - .167f;
                    var length = row == 0 ? 1.14f : .97f;
                    Housing(-.33f,y,length,.335f,row == 0 ? livery : steel);
                    tile.Plate(-.23f,y+.089f,length-.23f,.139f,girder);
                    for (var rib = 0; rib < 4; rib++)
                        tile.Plate(-.20f+rib*.158f,y+.068f,.052f,.190f,steel);
                    tile.Plate(length-.48f,y+.116f,.073f,.082f,hazard);
                }
                break;

            case Facility.Shipyard:
                Housing(-.42f,-.74f,.35f,1.48f,steel);
                for (var side = -1; side <= 1; side += 2)
                {
                    var y = side * .53f;
                    Housing(-.32f,y-.13f,1.11f,.26f,girder);
                    tile.Plate(-.23f,y-.061f,.89f,.122f,steel);
                    for (var cleat = 0; cleat < 4; cleat++)
                        tile.Plate(-.17f+cleat*.219f,y-.089f,.079f,.179f,girder);
                    Housing(.55f,y-.21f,.29f,.42f,livery);
                    tile.Plate(.68f,y-.131f,.079f,.068f,hazard);
                    tile.Plate(.68f,y+.052f,.079f,.068f,hazard);
                }
                break;

            case Facility.Battery:
                Housing(-.45f,-.46f,.80f,.92f,girder);
                tile.Ring(.36f,.36f,voidMetal,.13f,0);
                tile.Ring(.30f,.084f,alloy,.13f,0);
                for (var side = -1; side <= 1; side += 2)
                {
                    var y = side * .14f;
                    tile.Plate(.18f,y-.067f,.68f,.134f,voidMetal);
                    tile.Plate(.22f,y-.056f,.59f,.085f,alloy);
                    tile.Plate(.75f,y-.068f,.101f,.137f,girder);
                }
                Housing(-.19f,-.28f,.55f,.56f,livery);
                tile.Plate(-.03f,-.11f,.25f,.22f,girder);
                tile.Plate(.09f,-.076f,.080f,.152f,hazard);
                break;

            case Facility.Relay:
                Housing(-.49f,-.49f,.59f,.98f,steel);
                tile.Ring(.365f,.33f,girder,.435f,0);
                tile.Ring(.386f,.068f,alloy,.429f,-.025f);
                tile.Ring(.245f,.063f,steel,.429f,-.025f);
                tile.Plate(-.21f,-.07f,.86f,.14f,voidMetal);
                tile.Plate(-.15f,-.047f,.75f,.078f,steel);
                tile.Ring(.108f,.108f,livery,.429f,-.025f);
                tile.Ring(.038f,.038f,lamp,.429f,-.025f);
                tile.Plate(-.39f,-.26f,.110f,.49f,girder);
                break;
        }
        return tile.Upload(device);
    }

    // Research note 12: shard rocks cleave, veil rocks form shelves and cinders break into
    // compact masses. The fracture bake keeps stone where a five-cell average of the collision
    // mask exceeds this threshold, so a profile only carves inward from the physical rim: from
    // nothing at the lowest value to about one cell at the highest.
    internal const float LowestRim = .30f, HighestRim = .70f;

    internal static float RimThreshold(Biome biome, float along, float across, int source)
    {
        static float Ramp(float t) => t - MathF.Floor(t);
        var level = biome switch
        {
            // Cleavage: a plane family oblique to the grain gives straight stepped faces.
            Biome.Shards => Ramp((along * .80f + across * .60f) / 3.1f + source * .31f),
            // Shelves: ledges stacked across the long axis.
            Biome.Veil => Ramp(across / 2.3f + source * .23f),
            // Compact broken masses: blocky chunks of about two cells bitten from the rim.
            Biome.Cinders => Hash((int)MathF.Floor(along / 2.1f), (int)MathF.Floor(across / 2.1f), source * 7 + 3),
            // Dust-softened rims in the gas fields round every corner.
            Biome.Gas => .55f + .15f * MathF.Sin(along * .8f + source),
            // Dark rocks keep the hard collision outline.
            _ => .05f,
        };
        return LowestRim + (HighestRim - LowestRim) * level;
    }

    // Fragments sample the same texels as the full rock texture, without a GPU round trip.
    internal static Func<int, int, Color> RockShader(Biome biome, int serial)
    {
        biome = (Biome)Wrap((int)biome, BiomeSlots);
        var index = Wrap(serial, RockVariants);
        const int Lobes = 11;
        const float Half = (RockTextureSize - 1) * .5f;
        // Facet cells across the rock radius, and the stretch that makes them read as
        // cleavage sheets, shelves or broken clinker.
        var (Grid, stretch) = biome switch
        {
            Biome.Shards => (2.6f, new Vector2(1.9f, .62f)),
            Biome.Veil => (2.9f, new Vector2(.55f, 1.9f)),
            Biome.Cinders => (3.9f, new Vector2(1.05f, 1.05f)),
            Biome.Gas => (2.4f, Vector2.One),
            _ => (3.1f, Vector2.One),
        };
        var slot = (int)biome;
        var seed = unchecked(index * 45 + slot * 97 + 12);
        var tone = Biomes[Wrap(slot, Biomes.Length)];
        var toneLin = Lin.From(tone);
        var body = Color.Lerp(new Color(35, 38, 47), tone, .5f);
        float bodyR = body.R, bodyG = body.G, bodyB = body.B;

        // Hash-derived silhouette lobes: no System.Random, so shapes are identical on every runtime.
        var radius = new float[Lobes];
        for (var k = 0; k < Lobes; k++) radius[k] = .70f + Hash(k, 0, seed) * .24f;

        var craters = 1 + (int)(Bits(index, slot, seed + 41) % 3u);
        var craterX = new float[craters];
        var craterY = new float[craters];
        var craterR = new float[craters];
        for (var c = 0; c < craters; c++)
        {
            var turn = Hash(c, 1, seed + 43) * MathF.Tau;
            var reach = MathF.Sqrt(Hash(c, 2, seed + 43)) * .46f; // sqrt keeps impacts uniform over the disc
            craterX[c] = MathF.Cos(turn) * reach;
            craterY[c] = MathF.Sin(turn) * reach;
            craterR[c] = .11f + Hash(c, 3, seed + 43) * .12f;
        }
        var shiftX = index * 1.37f + 40f;
        var shiftY = slot * 2.71f + 40f;
        var aspect = biome switch
        {
            Biome.Shards => new Vector2(1f, 1.30f),
            Biome.Veil => new Vector2(1.02f, 1.24f),
            Biome.Gas => new Vector2(1.18f, 1f),
            Biome.Dark => new Vector2(1.13f, 1.01f),
            _ => Vector2.One
        };

        return (x, y) =>
        {
            var px = (x / Half - 1f) * aspect.X;
            var py = (y / Half - 1f) * aspect.Y;
            var length = MathF.Sqrt(px * px + py * py);

            // Periodic Catmull-Rom through the lobes removes the kinks of the old linear outline; a fine
            // fractal term chips the rim.
            var around = (MathF.Atan2(py, px) + MathF.PI) * Lobes / MathF.Tau;
            var whole = MathF.Floor(around);
            var a = Wrap((int)whole, Lobes);
            var edge = Spline(radius[Wrap(a - 1, Lobes)], radius[a], radius[(a + 1) % Lobes], radius[(a + 2) % Lobes],
                around - whole);
            var ux = length > 1e-5f ? px / length : 1f;
            var uy = length > 1e-5f ? py / length : 0f;
            edge += (Fractal(ux * 2.6f + index * 3.1f, uy * 2.6f + 9f, seed + 7, 3) - .5f) * .10f;
            edge = Math.Clamp(edge, .60f, .985f);

            var cover = Math.Clamp((edge - length) * Half + .5f, 0f, 1f);
            if (cover <= 0f) return Color.Transparent;
            var d = MathF.Min(length / edge, 1f);

            // Voronoi facets: each cell is a cleaved plane whose normal is the dome normal at the cell site plus
            // a hashed tilt, so facets catch the key light individually.
            Facet(px * Grid * stretch.X + shiftX, py * Grid * stretch.Y + shiftY, seed + 3, out var gap, out var siteX, out var siteY, out var id);
            var fx = (siteX - shiftX) / (Grid * stretch.X);
            var fy = (siteY - shiftY) / (Grid * stretch.Y);
            var nx = fx * .9f + ((id & 0xFFFF) * (1f / 65535f) - .5f) * .55f;
            var ny = fy * .9f + ((id >> 16) * (1f / 65535f) - .5f) * .55f;
            var nz = MathF.Sqrt(MathF.Max(.08f, 1f - fx * fx - fy * fy));
            nx += (px / edge - nx) * .28f; // a little true curvature inside each facet
            ny += (py / edge - ny) * .28f;
            var scale = 1f / MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            var ndl = (nx * RockKeyX + ny * RockKeyY + nz * RockKeyZ) * scale;

            var floor = 1f;
            for (var c = 0; c < craterR.Length; c++)
            {
                var cx = px - craterX[c];
                var cy = py - craterY[c];
                var span = MathF.Sqrt(cx * cx + cy * cy);
                var q = span / craterR[c];
                if (q >= 1.3f) continue;
                // Bowl walls slope toward the centre (the sun-side wall falls into shadow); the raised lip
                // outside q = 1 slopes outward and catches light instead.
                var toward = span > 1e-5f ? (cx * KeyX + cy * KeyY) / span : 0f;
                var lip = Smooth((q - .80f) / .20f);
                var wall = -q * MathF.Sqrt(q) * (1f - lip);
                var crest = lip * (1f - Math.Clamp((q - 1f) / .3f, 0f, 1f));
                ndl += toward * (wall * .50f + crest * .22f);
                floor *= 1f - .14f * (1f - Smooth(q));
            }

            // Authored ramp (body tone -> warm sunlit dust) stays in sRGB; occlusion terms multiply in linear light.
            var diffuse = Math.Clamp(ndl, 0f, 1f);
            var wrap = Math.Clamp(ndl * .5f + .5f, 0f, 1f);
            var sun = Math.Clamp(ndl * .75f + .03f, 0f, 1f) * .66f;
            var grain = .72f + .56f * Fractal(px * 14f + index * 5.3f, py * 14f, seed + 19, 3);
            var lit = new Lin(Lin.Decode(bodyR + (193f - bodyR) * sun), Lin.Decode(bodyG + (171f - bodyG) * sun),
                Lin.Decode(bodyB + (151f - bodyB) * sun));
            lit *= (.62f + .38f * wrap) * grain * floor;

            var vein = Smooth((Fractal(py * 2.6f + index * 7, px * 8.5f, seed + 23) - .60f) / .12f);
            if (vein > 0f)
            {
                lit = Lin.Mix(lit, toneLin * (.45f + .8f * wrap), vein * .5f);
                lit += toneLin * (vein * diffuse * diffuse * .18f); // crystalline glint on sun-facing ore
            }
            // A dark fissure with a broken sun-facing rim reads through the
            // cutter light. Keep both in parent coordinates on a split.
            var ridge = Math.Clamp(1f - MathF.Abs(gap - .115f) * 14, 0, 1);
            lit *= 1f - .57f * (1f - Smooth(gap / .115f));
            lit *= 1f + ridge * diffuse * Math.Max(0, grain - .85f) * 2.5f;
            lit *= .70f + .30f * Smooth((1f - d) / .22f);      // limb occlusion
            return Encode(lit, cover, x, y);
        };
    }

    private static Texture2D SkyTile(GraphicsDevice device, Biome biome)
    {
        const int Width = 768;
        const int Height = 476;
        const int StarCell = 14;
        var slot = (int)biome;
        var bias = slot * 1727 + 199;
        var tone = Biomes[Wrap(slot, Biomes.Length)];
        var landmarkTone = Lin.From(tone);
        float toneR = tone.R, toneG = tone.G, toneB = tone.B;
        // A channel-rotated companion stands in for a second emission line, so each nebula is two-toned yet
        // still dominated by its biome hue.
        var twinR = toneR + (toneB - toneR) * .55f;
        var twinG = toneG + (toneR - toneG) * .55f;
        var twinB = toneB + (toneG - toneB) * .55f;
        var coal = Lin.From(7, 12, 22);
        var core = new Lin(1f, .93f, .82f);
        var cool = new Lin(.72f, .82f, 1f);
        var amber = new Lin(1f, .84f, .66f);
        return Bake(device, Width, Height, (x, y) =>
        {
            var u = x / (Width - 1f);
            var v = y / (Height - 1f);
            var ax = u * (Width / (float)Height); // aspect-corrected so structures stay isotropic

            // Domain warp folds the gas into filaments instead of the old axis-aligned blobs.
            var wx = Fractal(ax * 2.3f + bias * .13f, v * 2.3f, bias + 11, 3) - .5f;
            var wy = Fractal(ax * 2.3f - 5.7f, v * 2.3f + bias * .07f, bias + 29, 3) - .5f;
            var horizontal = u - .54f;
            var envelope = biome switch
            {
                Biome.Cinders => CloudBand(v - .78f + .38f * horizontal * horizontal - .18f * horizontal + wy * .12f, .12f) *
                    (.34f + .66f * Smooth(u * 1.7f)),
                Biome.Shards => CloudBand(v - .92f + u * .76f + wy * .07f, .10f) *
                    (.20f + .80f * MathF.Max(CloudBand(u - .27f, .17f), CloudBand(u - .78f, .19f))),
                Biome.Veil => .63f * CloudBand(v - .74f + .12f * horizontal + wy * .09f, .12f) +
                    .42f * CloudBand(v - .30f + .18f * horizontal - wx * .07f, .065f),
                Biome.Gas => .72f * CloudBand(v - .75f - .30f * horizontal * horizontal + wy * .08f, .14f) +
                    .66f * CloudBand(v - .25f + .48f * horizontal * horizontal + wx * .16f, .11f),
                _ => .21f * CloudBand(v - .58f + .42f * horizontal - wx * .12f, .13f) *
                    CloudBand(u - .22f, .26f)
            };

            var light = 0f;
            var color = coal;
            if (envelope > .01f)
            {
                var body = (envelope - .01f) * (1f / .99f); // fades to exactly zero where the band is skipped
                var n = Fractal(u * 5.1f + bias + wx * 1.5f, v * 4.2f + wy * 1.5f, bias, 5);
                var ridge = 1f - MathF.Abs(2f * Fractal(ax * 6.4f + wx * 2.4f + 91f, v * 6.4f + wy * 2.4f - bias * .05f,
                    bias + 53) - 1f);
                ridge *= ridge * ridge;
                ridge *= ridge; // ^6: bright shock fronts along the noise ridgeline
                var emission = body * n * n * (.85f + .95f * ridge);
                // Dust lanes absorb rather than emit, carving dark rifts through the band.
                var lane = Smooth((Fractal(ax * 4.6f - wy * 2f + 13f, v * 4.6f + wx * 2f + bias * .03f, bias + 97) - .55f) / .16f);
                emission *= 1f - .55f * lane;
                light = MathF.Min(emission * .58f, biome == Biome.Dark ? .14f : .43f);

                // Authored coal -> tone ramp, evaluated in sRGB exactly as before, then decoded.
                var hue = Smooth((Fractal(ax * 1.4f + 3f, v * 1.4f + bias * .011f, bias + 201, 2) - .40f) / .25f) * .45f;
                var glowR = toneR + (twinR - toneR) * hue;
                var glowG = toneG + (twinG - toneG) * hue;
                var glowB = toneB + (twinB - toneB) * hue;
                color = new Lin(Lin.Decode(7f + (glowR - 7f) * light), Lin.Decode(12f + (glowG - 12f) * light),
                    Lin.Decode(22f + (glowB - 22f) * light));
                color += core * (light * light * light * .22f); // dense knots bleach toward white
            }

            // Both ends of the Wake–Orchard lane look onto the same ash crescent. The angular
            // Orchard band is local, so the smaller crescent reads behind it on arrival.
            var landmark = LandmarkLight(biome, u, v, wx, wy);
            color += landmarkTone * (landmark * .055f);
            light += landmark * .07f;

            // Stars: one candidate per grid cell, power-law magnitudes, dimmed behind dense gas.
            var gx = x / StarCell;
            var gy = y / StarCell;
            var extinction = 1f - .7f * Math.Clamp(light / .58f, 0f, 1f);
            for (var oy = -1; oy <= 1; oy++)
            for (var ox = -1; ox <= 1; ox++)
            {
                var cx = gx + ox;
                var cy = gy + oy;
                var bits = Bits(cx, cy, bias + 733);
                if ((bits & 0xFF) > 19) continue; // roughly 8% of cells host a star
                var sx = (cx + ((bits >> 8) & 0xFF) * (1f / 255f)) * StarCell;
                var sy = (cy + ((bits >> 16) & 0xFF) * (1f / 255f)) * StarCell;
                var dx = x - sx;
                var dy = y - sy;
                var dd = dx * dx + dy * dy;
                if (dd > 6.25f) continue;
                var magnitude = (bits >> 24) * (1f / 255f);
                magnitude *= magnitude;
                magnitude *= magnitude;
                magnitude *= magnitude; // ^8: many faint, few bright
                var glow = MathF.Exp(-dd * (1.9f - magnitude)) * (.015f + .22f * magnitude) * extinction;
                color += Lin.Mix(cool, amber, Hash(cx, cy, bias + 734)) * glow;
            }
            return Encode(color, 1f, x, y);
        });
    }

    private static float LandmarkLight(Biome biome, float u, float v, float wx, float wy)
    {
        var brokenAsh = Math.Max(CloudBand(u - .27f, .16f), .74f * CloudBand(u - .47f, .13f));
        var ash = MathF.Abs(u - .32f);
        return biome switch
        {
            Biome.Cinders => brokenAsh * CloudBand(v - .81f + ash * ash * .82f + wy * .018f, .022f),
            Biome.Shards => .55f * brokenAsh * CloudBand(v - .81f + ash * .31f + wy * .014f, .014f) +
                .74f * CloudBand(v - .78f + u * .69f + wx * .02f, .028f) *
                    Math.Max(CloudBand(u - .30f, .11f), CloudBand(u - .72f, .10f)),
            Biome.Veil => CloudBand(v - .28f + (u - .5f) * .16f, .023f) *
                (CloudBand(u - .20f, .18f) + CloudBand(u - .78f, .14f)),
            Biome.Gas => .64f * (CloudBand(v - .25f - ash * ash * .52f, .07f) +
                CloudBand(v - .77f + ash * ash * .86f, .07f)),
            _ => .25f * CloudBand(v - .68f + wx * .1f, .10f) * CloudBand(u - .27f, .14f)
        };
    }

    private static float CloudBand(float distance, float width)
    {
        var normalized = distance / width;
        return MathF.Exp(-normalized * normalized);
    }

    private static Texture2D PlanetTile(GraphicsDevice device, Biome biome)
    {
        const int Size = 336;
        const float Half = 167.5f;
        const float Disc = .91f;
        const float Halo = 1.10f;
        const float Grain = 2.3f;   // terrain base frequency on the unit sphere
        const float Step = .04f;    // wide finite-difference step: relief follows landforms, not pixel noise
        var slot = (int)biome;
        var bias = slot * 65 + 481;
        var gas = biome == Biome.Gas;
        var tone = Biomes[Wrap(slot, Biomes.Length)];
        var toneLin = Lin.From(tone);
        var night = Lin.From(8, 12, 23);
        var halo = Lin.Mix(toneLin, new Lin(1f, 1f, 1f), .16f);
        float toneR = tone.R, toneG = tone.G, toneB = tone.B;

        // Per-biome axis: roll about the view axis, nod toward the camera, spin for a unique face. Sampling
        // 3D noise on the rotated unit normal is seamless and free of the old planar-projection stretch.
        var roll = (Hash(slot, 1, bias) - .5f) * .9f;
        var nod = .18f + Hash(slot, 2, bias) * .32f;
        var spin = Hash(slot, 3, bias) * MathF.Tau;
        float sr = MathF.Sin(roll), cr = MathF.Cos(roll);
        float sn = MathF.Sin(nod), cn = MathF.Cos(nod);
        float ss = MathF.Sin(spin), cs = MathF.Cos(spin);
        float m00 = cs * cr - ss * sr * sn, m01 = cs * sr + ss * cr * sn, m02 = ss * cn;
        float m10 = -sr * cn, m11 = cr * cn, m12 = -sn;
        float m20 = -ss * cr - cs * sr * sn, m21 = -ss * sr + cs * cr * sn, m22 = cs * cn;

        var cloudCover = gas ? 0f : .25f + Hash(slot, 4, bias) * .45f;
        var relief = .07f + Hash(slot, 5, bias) * .07f;
        // Sun direction in sample space: cloud shadows are found by stepping toward it.
        var sunX = m00 * SunX + m01 * SunY + m02 * SunZ;
        var sunY = m10 * SunX + m11 * SunY + m12 * SunZ;
        var sunZ = m20 * SunX + m21 * SunY + m22 * SunZ;

        // Anticyclones are placed on the visible hemisphere, then carried into sample space.
        const int Storms = 3;
        var stormX = new float[Storms];
        var stormY = new float[Storms];
        var stormZ = new float[Storms];
        var stormSize = new float[Storms];
        for (var s = 0; s < Storms; s++)
        {
            // The great storm sits on the sunward limb so it is never lost in the night side.
            var vx = s == 0 ? -.15f - Hash(s, 6, bias) * .35f : Hash(s, 6, bias) - .5f;
            var vy = (Hash(s, 7, bias) - .5f) * .8f;
            var vz = MathF.Sqrt(MathF.Max(.05f, 1f - vx * vx - vy * vy));
            stormX[s] = m00 * vx + m01 * vy + m02 * vz;
            stormY[s] = m10 * vx + m11 * vy + m12 * vz;
            stormZ[s] = m20 * vx + m21 * vy + m22 * vz;
            stormSize[s] = s == 0 ? .26f : .10f + Hash(s, 8, bias) * .08f;
        }

        return Bake(device, Size, Size, (x, y) =>
        {
            var px = (x / Half - 1f) / Disc;
            var py = (y / Half - 1f) / Disc;
            var d = MathF.Sqrt(px * px + py * py);
            if (d >= Halo) return Color.Transparent;

            // Atmosphere beyond the limb: density falls off exponentially with height and is brighter sunward.
            var day = Math.Clamp(.45f - px * .23f - py * .12f, 0f, 1f);
            var height = Math.Clamp((d - 1f) / (Halo - 1f), 0f, 1f);
            var haze = MathF.Exp(-height * 3.4f) * (1f - height) * (1f - height) * day * .46f;
            var cover = Math.Clamp((1f - d) * (Half * Disc) + .5f, 0f, 1f); // analytic limb anti-aliasing
            if (cover <= 0f) return Encode(halo, haze, x, y);

            var dn = MathF.Min(d, .9995f);
            var squeeze = d > 1e-6f ? dn / d : 0f;
            var nx = px * squeeze;
            var ny = py * squeeze;
            var nz = MathF.Sqrt(MathF.Max(0f, 1f - dn * dn));
            var sx = m00 * nx + m01 * ny + m02 * nz;
            var sy = m10 * nx + m11 * ny + m12 * nz;
            var sz = m20 * nx + m21 * ny + m22 * nz;

            float field;
            float lx = nx, ly = ny, lz = nz; // shading normal
            var veil = 0f;
            var ember = 0f; // storm upwelling: shifts the palette toward its warm anchor
            var shade = 1f;
            if (gas)
            {
                // Zonal jets: belts keyed to latitude, sheared by latitude-stretched turbulence that is
                // strongest at belt boundaries where real jets shear hardest.
                var turbulence = Fractal3(sx * 2.4f + 9f, sy * 8.5f, sz * 2.4f - 4f, bias + 9, 4) - .5f;
                var eddies = Fractal3(sx * 6f - 3f, sy * 17f + 5f, sz * 6f, bias + 23, 3) - .5f;
                var belt = MathF.Sin(sy * 27f + turbulence * 4.4f + bias);
                field = .57f + .24f * belt + .09f * MathF.Sin(sy * 63f + eddies * 6f) + eddies * .16f * (1f - belt * belt);
                field -= .10f * sy * sy * sy * sy; // polar hoods
                for (var s = 0; s < stormSize.Length; s++)
                {
                    var ex = sx - stormX[s];
                    var ey = sy - stormY[s];
                    var ez = sz - stormZ[s];
                    var size = stormSize[s];
                    var e = (ex * ex + ez * ez) / (size * size) + ey * ey / (size * size * .22f); // zonally stretched oval
                    if (e >= 6f) continue;
                    // Bright spiral core inside a dark collar where the vortex strips the surrounding belt.
                    var spot = MathF.Min(1f, MathF.Exp(-e * 1.5f) * 1.25f);
                    var swirl = MathF.Sin(MathF.Sqrt(e) * 6.5f - turbulence * 5f);
                    var collar = e - 2.4f;
                    field += (.84f + .12f * swirl - field) * spot - .22f * MathF.Exp(-collar * collar * 1.1f);
                    ember = MathF.Max(ember, spot);
                }
                shade = .78f + .22f * MathF.Sqrt(nz); // deep-atmosphere limb darkening
            }
            else
            {
                var warp = Fractal3(sx * 1.6f + 11f, sy * 1.6f - 5f, sz * 1.6f + 3f, bias + 5, 3) - .5f;
                var qx = sx + warp * .55f;
                var qy = sy - warp * .40f;
                var qz = sz + warp * .45f;
                field = Fractal3(qx * Grain, qy * Grain, qz * Grain, bias, 5);

                // Relief: slope the normal against the height gradient measured along two surface tangents.
                var tl = MathF.Sqrt(nz * nz + nx * nx);
                var t1x = tl > 1e-4f ? nz / tl : 1f;
                var t1z = tl > 1e-4f ? -nx / tl : 0f;
                var t2x = ny * t1z;
                var t2y = nz * t1x - nx * t1z;
                var t2z = -ny * t1x;
                var ax = (m00 * t1x + m02 * t1z) * Step;
                var ay = (m10 * t1x + m12 * t1z) * Step;
                var az = (m20 * t1x + m22 * t1z) * Step;
                var bx = (m00 * t2x + m01 * t2y + m02 * t2z) * Step;
                var by = (m10 * t2x + m11 * t2y + m12 * t2z) * Step;
                var bz = (m20 * t2x + m21 * t2y + m22 * t2z) * Step;
                var g1 = (Fractal3((qx + ax) * Grain, (qy + ay) * Grain, (qz + az) * Grain, bias, 5) - field) / Step * relief;
                var g2 = (Fractal3((qx + bx) * Grain, (qy + by) * Grain, (qz + bz) * Grain, bias, 5) - field) / Step * relief;
                lx = nx - g1 * t1x - g2 * t2x;
                ly = ny - g2 * t2y;
                lz = nz - g1 * t1z - g2 * t2z;
                var inv = 1f / MathF.Sqrt(MathF.Max(1e-12f, lx * lx + ly * ly + lz * lz));
                lx *= inv; ly *= inv; lz *= inv;

                // Latitude-stretched cloud streaks, and the shadow they cast one short step toward the sun.
                var drift = warp * .9f;
                var streak = Fractal3(sx * 2.1f + 31f + drift, sy * 5.4f - 7f, sz * 2.1f - 17f, bias + 71, 4);
                veil = Smooth((streak - .52f) / .16f) * cloudCover;
                var above = Fractal3((sx + sunX * .035f) * 2.1f + 31f + drift, (sy + sunY * .035f) * 5.4f - 7f,
                    (sz + sunZ * .035f) * 2.1f - 17f, bias + 71, 4);
                shade = 1f - .45f * Smooth((above - .52f) / .16f) * cloudCover * (1f - veil);
            }

            // Authored palette ramp, evaluated in sRGB exactly as before, then decoded for linear lighting.
            field = Math.Clamp(field, 0f, 1f);
            var ramp = Math.Clamp(field * .74f + .11f, 0f, 1f);
            var glowMix = .16f + field * .17f + ember * .38f;
            var r = 15f + (toneR - 15f) * ramp;
            var g = 20f + (toneG - 20f) * ramp;
            var b = 33f + (toneB - 33f) * ramp;
            r += (218f - r) * glowMix;
            g += (161f - g) * glowMix;
            b += (118f - b) * glowMix;
            if (veil > 0f)
            {
                var k = veil * .85f;
                r += (toneR + (236f - toneR) * .62f - r) * k;
                g += (toneG + (236f - toneG) * .62f - g) * k;
                b += (toneB + (236f - toneB) * .62f - b) * k;
            }
            var albedo = new Lin(Lin.Decode(r), Lin.Decode(g), Lin.Decode(b));

            var light = Math.Clamp(lx * SunX + ly * SunY + lz * SunZ - .03f, 0f, 1f);
            var energy = light * MathF.Sqrt(light) * shade; // ^1.5 reproduces the authored soft terminator in linear light
            var surface = night + albedo * energy;
            // Limb in-scatter: grazing sightlines cross more air, veiling the surface with sunlit haze that
            // reaches slightly past the terminator.
            var rim = 1f - nz;
            rim *= rim * rim;
            var twilight = Math.Clamp(nx * SunX + ny * SunY + nz * SunZ + .12f, 0f, 1f);
            surface = surface * (1f - rim * .30f) + halo * (rim * .60f * twilight);

            if (cover >= 1f) return Encode(surface, 1f, x, y);
            // Limb pixel: disc over halo, resolved back to straight colour plus combined coverage.
            var behind = haze * (1f - cover);
            var total = cover + behind;
            var blend = new Lin((surface.R * cover + halo.R * behind) / total, (surface.G * cover + halo.G * behind) / total,
                (surface.B * cover + halo.B * behind) / total);
            return Encode(blend, total, x, y);
        });
    }

    private static readonly Color SchematicCyan = new(104, 208, 240);
    private static readonly Color SchematicAmber = new(251, 198, 104);
    private static readonly Color SchematicMint = new(114, 219, 185);
    private static readonly Color SchematicSteel = new(150, 178, 196);
    private static readonly Color SchematicDim = new(50, 78, 102);

    // Lightweight antialiased vector plate painter for blueprint backdrops. Shapes composite in straight sRGB with
    // analytic pixel coverage; additive glow is accumulated separately so emitters never tint the paper tone.
    // Layout coordinates stay in logical units; `density` multiplies the backing pixels so a plate
    // stretched across the deck is baked near the pixel pitch it is shown at.
    private sealed class Sketch(int logicalWidth, int logicalHeight, int density = 1)
    {
        private readonly float scale = Math.Max(1, density);
        private readonly int width = logicalWidth * Math.Max(1, density);
        private readonly int height = logicalHeight * Math.Max(1, density);
        private readonly float[] red = new float[PixelCount(logicalWidth, logicalHeight, density)];
        private readonly float[] green = new float[PixelCount(logicalWidth, logicalHeight, density)];
        private readonly float[] blue = new float[PixelCount(logicalWidth, logicalHeight, density)];
        private readonly float[] alpha = new float[PixelCount(logicalWidth, logicalHeight, density)];
        private readonly float[] lightR = new float[PixelCount(logicalWidth, logicalHeight, density)];
        private readonly float[] lightG = new float[PixelCount(logicalWidth, logicalHeight, density)];
        private readonly float[] lightB = new float[PixelCount(logicalWidth, logicalHeight, density)];

        public int Width => logicalWidth;
        public int Height => logicalHeight;
        private static int PixelCount(int w, int h, int density) => w * h * Math.Max(1, density) * Math.Max(1, density);

        private bool Window(float minX, float minY, float maxX, float maxY,
            out int left, out int top, out int right, out int bottom)
        {
            left = Math.Max(0, (int)MathF.Floor(minX));
            top = Math.Max(0, (int)MathF.Floor(minY));
            right = Math.Min(width - 1, (int)MathF.Ceiling(maxX));
            bottom = Math.Min(height - 1, (int)MathF.Ceiling(maxY));
            return left <= right && top <= bottom;
        }

        private void Over(int index, Color color, float cover)
        {
            if (!(cover > 0f)) return;
            if (cover > 1f) cover = 1f;
            var source = color.A * (1f / 255f) * cover;
            if (!(source > 0f)) return;
            var under = alpha[index];
            var result = source + under * (1f - source);
            if (!(result > 1e-6f)) return;
            var keep = under * (1f - source);
            var inv = 1f / result;
            red[index] = (color.R * (1f / 255f) * source + red[index] * keep) * inv;
            green[index] = (color.G * (1f / 255f) * source + green[index] * keep) * inv;
            blue[index] = (color.B * (1f / 255f) * source + blue[index] * keep) * inv;
            alpha[index] = result;
        }

        public void Line(float ax, float ay, float bx, float by, float thickness, Color color)
        {
            if (!float.IsFinite(ax) || !float.IsFinite(ay) || !float.IsFinite(bx) || !float.IsFinite(by)) return;
            if (!(thickness > 0f) || !float.IsFinite(thickness)) return;
            ax *= scale; ay *= scale; bx *= scale; by *= scale; thickness *= scale;
            var half = thickness * .5f;
            if (!Window(MathF.Min(ax, bx) - half - 1f, MathF.Min(ay, by) - half - 1f,
                    MathF.Max(ax, bx) + half + 1f, MathF.Max(ay, by) + half + 1f,
                    out var left, out var top, out var right, out var bottom)) return;
            var dx = bx - ax;
            var dy = by - ay;
            var span = dx * dx + dy * dy;
            var invSpan = span > 1e-6f ? 1f / span : 0f;
            for (var y = top; y <= bottom; y++)
            {
                var py = y + .5f;
                var row = y * width;
                for (var x = left; x <= right; x++)
                {
                    var px = x + .5f;
                    var t = span > 1e-6f ? Math.Clamp(((px - ax) * dx + (py - ay) * dy) * invSpan, 0f, 1f) : 0f;
                    var qx = px - (ax + dx * t);
                    var qy = py - (ay + dy * t);
                    var cover = Math.Clamp(half - MathF.Sqrt(qx * qx + qy * qy) + .5f, 0f, 1f);
                    if (cover > 0f) Over(row + x, color, cover);
                }
            }
        }

        public void Line(Vector2 a, Vector2 b, float thickness, Color color) =>
            Line(a.X, a.Y, b.X, b.Y, thickness, color);

        public void Polyline(ReadOnlySpan<Vector2> points, float thickness, Color color, bool closed = false)
        {
            if (points.Length < 2) return;
            for (var i = 1; i < points.Length; i++) Line(points[i - 1], points[i], thickness, color);
            if (closed && points.Length > 2) Line(points[^1], points[0], thickness, color);
        }

        public void DashedLine(float ax, float ay, float bx, float by, float dash, float gap,
            float thickness, Color color, float phase = 0f)
        {
            var dx = bx - ax;
            var dy = by - ay;
            var length = MathF.Sqrt(dx * dx + dy * dy);
            if (!(length > .01f) || !float.IsFinite(length) || !(dash > 0f)) return;
            if (!(gap >= 0f) || !float.IsFinite(gap)) gap = dash * .5f;
            var step = dash + gap;
            var offset = float.IsFinite(phase) ? phase % step : 0f;
            if (offset < 0f) offset += step;
            var ux = dx / length;
            var uy = dy / length;
            var s = -offset;
            for (var guard = 0; guard < 4096 && s < length; guard++)
            {
                var from = MathF.Max(0f, s);
                var to = MathF.Min(length, s + dash);
                if (to > from) Line(ax + ux * from, ay + uy * from, ax + ux * to, ay + uy * to, thickness, color);
                s += step;
            }
        }

        public void FillRect(float x, float y, float w, float h, Color color)
        {
            if (!float.IsFinite(x) || !float.IsFinite(y) || !(w > 0f) || !(h > 0f) ||
                float.IsInfinity(w) || float.IsInfinity(h)) return;
            x *= scale; y *= scale; w *= scale; h *= scale;
            if (!Window(x - 1f, y - 1f, x + w + 1f, y + h + 1f, out var left, out var top, out var right, out var bottom)) return;
            for (var row = top; row <= bottom; row++)
            {
                var py = row + .5f;
                var coverY = Math.Clamp(MathF.Min(y + h, py + .5f) - MathF.Max(y, py - .5f), 0f, 1f);
                if (!(coverY > 0f)) continue;
                var baseIndex = row * width;
                for (var col = left; col <= right; col++)
                {
                    var px = col + .5f;
                    var coverX = Math.Clamp(MathF.Min(x + w, px + .5f) - MathF.Max(x, px - .5f), 0f, 1f);
                    if (coverX > 0f) Over(baseIndex + col, color, coverX * coverY);
                }
            }
        }

        public void FrameRect(float x, float y, float w, float h, float thickness, Color color)
        {
            if (!(thickness > 0f) || !float.IsFinite(thickness)) return;
            var t = MathF.Min(thickness, MathF.Min(w, h) * .5f);
            if (!(t > 0f)) return;
            FillRect(x, y, w, t, color);
            FillRect(x, y + h - t, w, t, color);
            FillRect(x, y + t, t, h - t * 2f, color);
            FillRect(x + w - t, y + t, t, h - t * 2f, color);
        }

        public void Disc(float cx, float cy, float radius, Color color)
        {
            if (!float.IsFinite(cx) || !float.IsFinite(cy) || !(radius > 0f) || !float.IsFinite(radius)) return;
            cx *= scale; cy *= scale; radius *= scale;
            if (!Window(cx - radius - 1f, cy - radius - 1f, cx + radius + 1f, cy + radius + 1f,
                    out var left, out var top, out var right, out var bottom)) return;
            for (var y = top; y <= bottom; y++)
            {
                var dy = y + .5f - cy;
                var row = y * width;
                for (var x = left; x <= right; x++)
                {
                    var dx = x + .5f - cx;
                    var cover = Math.Clamp(radius - MathF.Sqrt(dx * dx + dy * dy) + .5f, 0f, 1f);
                    if (cover > 0f) Over(row + x, color, cover);
                }
            }
        }

        public void Ring(float cx, float cy, float radius, float thickness, Color color)
        {
            if (!float.IsFinite(cx) || !float.IsFinite(cy) || !(radius > 0f) || !(thickness > 0f)) return;
            if (!float.IsFinite(radius) || !float.IsFinite(thickness)) return;
            cx *= scale; cy *= scale; radius *= scale; thickness *= scale;
            var outer = radius + thickness * .5f;
            if (!Window(cx - outer - 1f, cy - outer - 1f, cx + outer + 1f, cy + outer + 1f,
                    out var left, out var top, out var right, out var bottom)) return;
            var half = thickness * .5f;
            for (var y = top; y <= bottom; y++)
            {
                var dy = y + .5f - cy;
                var row = y * width;
                for (var x = left; x <= right; x++)
                {
                    var dx = x + .5f - cx;
                    var cover = Math.Clamp(half - MathF.Abs(MathF.Sqrt(dx * dx + dy * dy) - radius) + .5f, 0f, 1f);
                    if (cover > 0f) Over(row + x, color, cover);
                }
            }
        }

        public void Arc(float cx, float cy, float radius, float start, float sweep, float thickness, Color color, int segments = 72)
        {
            if (!(radius > 0f) || !float.IsFinite(radius) || !(thickness > 0f) || !float.IsFinite(thickness)) return;
            if (sweep == 0f || !float.IsFinite(sweep)) return;
            sweep = Math.Clamp(sweep, -MathF.Tau, MathF.Tau);
            var count = Math.Clamp((int)MathF.Ceiling(MathF.Abs(sweep) / (MathF.Tau / Math.Max(4, segments))), 2, 512);
            var step = sweep / count;
            float prevX = cx + MathF.Cos(start) * radius, prevY = cy + MathF.Sin(start) * radius;
            for (var i = 1; i <= count; i++)
            {
                var angle = start + step * i;
                var x = cx + MathF.Cos(angle) * radius;
                var y = cy + MathF.Sin(angle) * radius;
                Line(prevX, prevY, x, y, thickness, color);
                prevX = x;
                prevY = y;
            }
        }

        public void Ellipse(float cx, float cy, float rx, float ry, float thickness, Color color, int segments = 72)
        {
            if (!(rx > 0f) || !(ry > 0f) || !float.IsFinite(rx) || !float.IsFinite(ry)) return;
            var count = Math.Clamp(segments, 8, 512);
            Span<Vector2> points = stackalloc Vector2[count + 1];
            for (var i = 0; i <= count; i++)
            {
                var angle = i * MathF.Tau / count;
                points[i] = new Vector2(cx + MathF.Cos(angle) * rx, cy + MathF.Sin(angle) * ry);
            }
            Polyline(points, thickness, color);
        }

        public void Glow(float cx, float cy, float radius, Color color, float strength)
        {
            if (!float.IsFinite(cx) || !float.IsFinite(cy) || !(radius > 0f) || !(strength > 0f) || !float.IsFinite(strength)) return;
            cx *= scale; cy *= scale; radius *= scale;
            if (!Window(cx - radius, cy - radius, cx + radius, cy + radius,
                    out var left, out var top, out var right, out var bottom)) return;
            var rr = radius * radius;
            var cr = color.R * (1f / 255f) * strength;
            var cg = color.G * (1f / 255f) * strength;
            var cb = color.B * (1f / 255f) * strength;
            for (var y = top; y <= bottom; y++)
            {
                var dy = y + .5f - cy;
                var row = y * width;
                for (var x = left; x <= right; x++)
                {
                    var dx = x + .5f - cx;
                    var dd = dx * dx + dy * dy;
                    if (dd >= rr) continue;
                    var fall = 1f - dd / rr;
                    fall *= fall;
                    lightR[row + x] += cr * fall;
                    lightG[row + x] += cg * fall;
                    lightB[row + x] += cb * fall;
                }
            }
        }

        public Texture2D Upload(GraphicsDevice device, Color top, Color bottom, float vignette = .22f)
        {
            var pixels = new Color[width * height];
            var topR = top.R * (1f / 255f);
            var topG = top.G * (1f / 255f);
            var topB = top.B * (1f / 255f);
            var dR = (bottom.R - top.R) * (1f / 255f);
            var dG = (bottom.G - top.G) * (1f / 255f);
            var dB = (bottom.B - top.B) * (1f / 255f);
            System.Threading.Tasks.Parallel.For(0, height, y =>
            {
                var v = height > 1 ? y / (height - 1f) : 0f;
                var ny = (v - .5f) * 2f;
                var row = y * width;
                for (var x = 0; x < width; x++)
                {
                    var u = width > 1 ? x / (width - 1f) : 0f;
                    var nx = (u - .5f) * 2f;
                    var edge = MathF.Max(MathF.Abs(nx), MathF.Abs(ny));
                    var shade = 1f - vignette * edge * edge * edge;
                    var index = row + x;
                    var a = alpha[index];
                    var r = (topR + dR * v) * shade * (1f - a) + red[index] * a + lightR[index];
                    var g = (topG + dG * v) * shade * (1f - a) + green[index] * a + lightG[index];
                    var b = (topB + dB * v) * shade * (1f - a) + blue[index] * a + lightB[index];
                    var dither = (Hash(x, y, DitherSeed) - .5f) * 1.6f;
                    pixels[index] = new Color(
                        (byte)Math.Clamp((int)MathF.Floor(Math.Clamp(r, 0f, 1f) * 255f + .5f + dither), 0, 255),
                        (byte)Math.Clamp((int)MathF.Floor(Math.Clamp(g, 0f, 1f) * 255f + .5f + dither), 0, 255),
                        (byte)Math.Clamp((int)MathF.Floor(Math.Clamp(b, 0f, 1f) * 255f + .5f + dither), 0, 255));
                }
            });
            return Commit(device, width, height, pixels);
        }
    }

    private static void BlueprintFrame(Sketch s, Color accent, bool grid = true)
    {
        var w = s.Width;
        var h = s.Height;
        if (grid)
        {
            for (var x = 40; x < w; x += 40)
                s.Line(x, 18, x, h - 18, x % 200 == 0 ? 1.2f : 1f, Ink.Alpha(SchematicDim, x % 200 == 0 ? 62 : 24));
            for (var y = 40; y < h; y += 40)
                s.Line(18, y, w - 18, y, y % 200 == 0 ? 1.2f : 1f, Ink.Alpha(SchematicDim, y % 200 == 0 ? 62 : 24));
        }
        s.FrameRect(20, 18, w - 40, h - 36, 1.3f, Ink.Alpha(accent, 118));
        s.FrameRect(28, 26, w - 56, h - 52, 1f, Ink.Alpha(SchematicSteel, 42));
        for (var x = 40; x < w - 30; x += 40)
        {
            var major = x % 200 == 0;
            var len = major ? 7f : 3f;
            var tint = Ink.Alpha(accent, major ? 138 : 62);
            s.Line(x, 18, x, 18 + len, 1f, tint);
            s.Line(x, h - 18, x, h - 18 - len, 1f, tint);
        }
        for (var y = 40; y < h - 30; y += 40)
        {
            var major = y % 200 == 0;
            var len = major ? 7f : 3f;
            var tint = Ink.Alpha(accent, major ? 138 : 62);
            s.Line(20, y, 20 + len, y, 1f, tint);
            s.Line(w - 20, y, w - 20 - len, y, 1f, tint);
        }
        CornerMarks(s, 20, 18, w - 40, h - 36, 18, 2f, accent);
    }

    private static void CornerMarks(Sketch s, float x, float y, float w, float h, float arm, float thickness, Color color)
    {
        s.Line(x, y, x + arm, y, thickness, color);
        s.Line(x, y, x, y + arm, thickness, color);
        s.Line(x + w, y, x + w - arm, y, thickness, color);
        s.Line(x + w, y, x + w, y + arm, thickness, color);
        s.Line(x, y + h, x + arm, y + h, thickness, color);
        s.Line(x, y + h, x, y + h - arm, thickness, color);
        s.Line(x + w, y + h, x + w - arm, y + h, thickness, color);
        s.Line(x + w, y + h, x + w, y + h - arm, thickness, color);
    }

    private static void DimensionLine(Sketch s, Vector2 a, Vector2 b, Color color)
    {
        s.Line(a, b, 1f, color);
        var delta = b - a;
        var length = delta.Length();
        if (!(length > 1f) || !float.IsFinite(length)) return;
        var along = delta / length;
        var normal = new Vector2(-along.Y, along.X);
        s.Line(a - normal * 6f, a + normal * 6f, 1.2f, color);
        s.Line(b - normal * 6f, b + normal * 6f, 1.2f, color);
        s.Line(a, a + along * 7f + normal * 3f, 1f, color);
        s.Line(a, a + along * 7f - normal * 3f, 1f, color);
        s.Line(b, b - along * 7f + normal * 3f, 1f, color);
        s.Line(b, b - along * 7f - normal * 3f, 1f, color);
    }

    private static void SchematicPips(Sketch s, float x, float y, int count, float width, Color color)
    {
        for (var i = 0; i < count; i++)
            s.FillRect(x + i * width, y, width * .62f, 3f, Ink.Alpha(color, 150 - i * 6));
    }

    private static void ThermalNode(Sketch s, Vector2 center, Vector2 target, float radius, Color color, float load)
    {
        s.DashedLine(center.X, center.Y, target.X, target.Y, 7f, 5f, 1f, Ink.Alpha(color, 120));
        s.Ring(center.X, center.Y, radius, 2f, Ink.Alpha(color, 205));
        s.Ring(center.X, center.Y, radius * .62f, 1.2f, Ink.Alpha(color, 92));
        s.Arc(center.X, center.Y, radius + 6f, -MathF.PI * .5f, MathF.Tau * Math.Clamp(load, 0f, 1f), 3f, Ink.Alpha(color, 175));
        s.Line(center.X - radius * 1.35f, center.Y, center.X + radius * 1.35f, center.Y, 1f, Ink.Alpha(color, 80));
        s.Line(center.X, center.Y - radius * 1.35f, center.X, center.Y + radius * 1.35f, 1f, Ink.Alpha(color, 80));
        s.Disc(center.X, center.Y, radius * .22f, Ink.Alpha(color, 230));
        s.Disc(target.X, target.Y, 2.3f, Ink.Alpha(color, 200));
        s.Glow(center.X, center.Y, radius * 2.2f, color, .12f + .12f * Math.Clamp(load, 0f, 1f));
    }

    private static Texture2D BlueprintHangarPlate(GraphicsDevice device, int density = BlueprintDensity)
    {
        var s = new Sketch(BlueprintWidth, BlueprintHeight, density);
        BlueprintFrame(s, SchematicCyan);
        var cyan = SchematicCyan;
        var amber = SchematicAmber;
        var mint = SchematicMint;
        var steel = SchematicSteel;

        // Drydock bay, gantry towers, overhead crane bridge and floor hatch.
        s.FrameRect(116, 66, 568, 318, 1.6f, Ink.Alpha(cyan, 150));
        s.FrameRect(123, 73, 554, 304, 1f, Ink.Alpha(steel, 52));
        CornerMarks(s, 116, 66, 568, 318, 16, 2f, Ink.Alpha(amber, 190));
        s.Line(140, 352, 660, 352, 1.4f, Ink.Alpha(steel, 95));
        for (var x = 150; x < 660; x += 14)
            s.Line(x, 352, x + 6, 342, 1f, Ink.Alpha(steel, 52));

        // Gantry towers.
        foreach (var (x0, x1) in new[] { (148f, 176f), (628f, 656f) })
        {
            s.Line(x0, 108, x0, 344, 2.2f, Ink.Alpha(steel, 165));
            s.Line(x1, 108, x1, 344, 2.2f, Ink.Alpha(steel, 165));
            for (var y = 122; y < 344; y += 26)
            {
                s.Line(x0, y, x1, y + 26, 1f, Ink.Alpha(cyan, 68));
                s.Line(x1, y, x0, y + 26, 1f, Ink.Alpha(cyan, 68));
            }
        }
        // Crane bridge and travelling trolley.
        s.FillRect(176, 96, 452, 10, new Color(12, 22, 36, 225));
        s.Line(176, 96, 628, 96, 2f, Ink.Alpha(cyan, 200));
        s.Line(176, 106, 628, 106, 1.5f, Ink.Alpha(steel, 140));
        for (var x = 184; x < 620; x += 24)
        {
            s.Line(x, 96, x + 12, 106, 1f, Ink.Alpha(steel, 65));
            s.Line(x + 12, 96, x, 106, 1f, Ink.Alpha(steel, 65));
        }
        s.FillRect(380, 105, 32, 16, new Color(40, 33, 20, 235));
        s.FrameRect(380, 105, 32, 16, 1.2f, Ink.Alpha(amber, 220));
        s.Line(388, 121, 366, 192, 1.2f, Ink.Alpha(amber, 150));
        s.Line(404, 121, 426, 192, 1.2f, Ink.Alpha(amber, 150));
        s.Glow(396, 112, 44, amber, .12f);

        // Hull schematic: capsule frame with internal ribs.
        Vector2[] hull =
        [
            new(222, 240), new(252, 201), new(332, 193), new(440, 197), new(520, 211),
            new(580, 240), new(520, 269), new(440, 283), new(332, 287), new(252, 279)
        ];
        s.Polyline(hull, 2.2f, Ink.Alpha(cyan, 230), true);
        Span<Vector2> innerHull = stackalloc Vector2[hull.Length];
        for (var i = 0; i < hull.Length; i++) innerHull[i] = new Vector2(400 + (hull[i].X - 400) * .945f, 240 + (hull[i].Y - 240) * .90f);
        s.Polyline(innerHull, 1f, Ink.Alpha(steel, 72), true);
        s.DashedLine(226, 240, 578, 240, 10, 6, 1f, Ink.Alpha(steel, 62));
        for (var x = 262; x <= 510; x += 34)
        {
            var half = 26f + 10f * MathF.Sin((x - 222f) / 358f * MathF.PI);
            s.Line(x, 240 - half, x, 240 + half, 1f, Ink.Alpha(steel, 58));
        }
        // Cockpit wedge and engine blocks.
        s.FillRect(510, 226, 44, 28, new Color(16, 44, 60, 230));
        s.FrameRect(510, 226, 44, 28, 1.4f, Ink.Alpha(cyan, 215));
        s.Line(514, 240, 550, 240, 1f, Ink.Alpha(cyan, 95));
        for (var engine = 0; engine < 3; engine++)
        {
            var ey = 219 + engine * 18;
            s.FillRect(204, ey, 24, 13, new Color(24, 22, 18, 240));
            s.FrameRect(204, ey, 24, 13, 1.2f, Ink.Alpha(amber, 205));
        }
        s.Glow(208, 240, 54, amber, .16f);

        // Cargo bays with live segmented fill bars.
        var fills = new[] { .74f, .46f, .88f };
        for (var bay = 0; bay < 3; bay++)
        {
            var bx = 296 + bay * 62;
            s.FillRect(bx, 206, 52, 68, new Color(10, 22, 35, 236));
            s.FrameRect(bx, 206, 52, 68, 1.3f, Ink.Alpha(cyan, 175));
            s.FrameRect(bx + 4, 210, 44, 10, 1f, Ink.Alpha(steel, 86));
            var fill = fills[bay];
            var tint = bay == 1 ? mint : amber;
            const int cells = 5;
            for (var cell = 0; cell < cells; cell++)
            {
                var cellFill = Math.Clamp(fill * cells - cell, 0f, 1f);
                var cy = 264 - cell * 9;
                s.FillRect(bx + 6, cy, 40, 6, Ink.Alpha(steel, 34));
                if (cellFill > 0f) s.FillRect(bx + 6, cy, 40 * cellFill, 6, Ink.Alpha(tint, 200));
            }
            s.Line(bx + 6, 224, bx + 46, 224, 1f, Ink.Alpha(steel, 68));
            s.Disc(bx + 46, 258 - (int)(fill * 45), 2.5f, Ink.Alpha(tint, 240));
        }

        // Thermal telemetry nodes around the hull.
        ThermalNode(s, new(268, 146), new(330, 205), 15f, cyan, .48f);
        ThermalNode(s, new(424, 142), new(424, 198), 15f, amber, .72f);
        ThermalNode(s, new(572, 166), new(528, 220), 13f, mint, .36f);
        ThermalNode(s, new(366, 330), new(360, 278), 13f, amber, .63f);
        ThermalNode(s, new(534, 322), new(500, 270), 12f, cyan, .55f);
        DimensionLine(s, new(222, 332), new(580, 332), Ink.Alpha(steel, 130));
        s.Line(210, 198, 210, 282, 1f, Ink.Alpha(steel, 100));
        s.Line(205, 198, 215, 198, 1f, Ink.Alpha(steel, 100));
        s.Line(205, 282, 215, 282, 1f, Ink.Alpha(steel, 100));

        // Right telemetry column: stacked gauges and a cargo sparkline.
        s.FillRect(694, 86, 80, 306, new Color(8, 17, 29, 214));
        s.FrameRect(694, 86, 80, 306, 1.2f, Ink.Alpha(steel, 105));
        SchematicPips(s, 704, 100, 4, 12f, cyan);
        for (var gauge = 0; gauge < 3; gauge++)
        {
            var gx = 708 + gauge * 20;
            var gy = 126;
            var gh = 158f;
            s.FrameRect(gx, gy, 12, gh, 1f, Ink.Alpha(steel, 115));
            var tint = gauge == 1 ? mint : amber;
            var fill = fills[gauge];
            const int blocks = 10;
            for (var block = 0; block < blocks; block++)
            {
                var lit = block < (int)MathF.Round(fill * blocks);
                s.FillRect(gx + 2, gy + gh - 4 - block * 15.2f, 8, 12, Ink.Alpha(lit ? tint : steel, lit ? 208 : 32));
            }
        }
        // Sparkline lake.
        s.FillRect(704, 308, 60, 52, new Color(7, 14, 24, 235));
        s.FrameRect(704, 308, 60, 52, 1f, Ink.Alpha(steel, 100));
        Span<Vector2> trace = stackalloc Vector2[21];
        for (var i = 0; i < trace.Length; i++)
        {
            var t = i / (trace.Length - 1f);
            trace[i] = new Vector2(710 + t * 48, 342 - MathF.Sin(t * 7.5f) * 10 - MathF.Sin(t * 17f) * 3.5f);
        }
        s.Polyline(trace, 1.4f, Ink.Alpha(cyan, 205));
        s.Line(710, 342, 758, 342, 1f, Ink.Alpha(steel, 70));

        // Left ornament: bay index ticks and callout bars.
        for (var i = 0; i < 7; i++)
        {
            var y = 104 + i * 36;
            s.Line(38, y, 48, y, 1.5f, Ink.Alpha(steel, 150));
            s.FillRect(54, y - 1.5f, 26 + (i % 3) * 10, 3, Ink.Alpha(i % 4 == 1 ? amber : cyan, 115));
        }
        // Small hanger crane silhouettes on the upper corners for depth.
        s.Line(52, 68, 92, 68, 1.4f, Ink.Alpha(steel, 95));
        s.Line(72, 68, 72, 84, 1.2f, Ink.Alpha(steel, 95));
        s.Line(66, 84, 78, 84, 1.2f, Ink.Alpha(amber, 150));
        s.Line(744, 68, 772, 68, 1.4f, Ink.Alpha(steel, 95));
        s.Line(758, 68, 758, 82, 1.2f, Ink.Alpha(steel, 95));
        return s.Upload(device, new Color(7, 13, 24), new Color(10, 20, 34));
    }

    private static Texture2D BlueprintMiningPlate(GraphicsDevice device, int density = BlueprintDensity)
    {
        var s = new Sketch(BlueprintWidth, BlueprintHeight, density);
        BlueprintFrame(s, SchematicMint);
        var cyan = SchematicCyan;
        var amber = SchematicAmber;
        var mint = SchematicMint;
        var steel = SchematicSteel;

        // Topographic massifs: nested perturbed contours suggest surveyed relief around the corridor.
        void Relief(float cx, float cy, float rx, float ry, float phase, float wobble, float scaleX, float scaleY)
        {
            const float Tau = MathF.Tau;
            ReadOnlySpan<float> levels = [1f, .82f, .66f, .51f, .38f, .27f, .17f];
            Span<Vector2> loop = stackalloc Vector2[73];
            for (var level = 0; level < levels.Length; level++)
            {
                var scale = levels[level];
                for (var i = 0; i <= 72; i++)
                {
                    var angle = i * Tau / 72f;
                    var mod = 1f + wobble * scale * (
                        MathF.Sin(angle * 3f + phase + level * .45f) * .55f +
                        MathF.Sin(angle * 5f - phase * .7f + level * .30f) * .30f +
                        MathF.Cos(angle * 7f + phase * 1.3f) * .15f);
                    loop[i] = new Vector2(cx + MathF.Cos(angle) * rx * scaleX * scale * mod,
                        cy + MathF.Sin(angle) * ry * scaleY * scale * mod);
                }
                var tint = level == 0 ? Ink.Alpha(cyan, 108) : level == 3 ? Ink.Alpha(mint, 86) : Ink.Alpha(steel, 84 - level * 7);
                s.Polyline(loop, level == 0 ? 1.4f : 1f, tint);
            }
        }
        Relief(156, 158, 94, 76, .4f, .20f, 1f, 1f);
        Relief(648, 300, 108, 86, 1.9f, .18f, 1f, 1f);
        Relief(632, 100, 68, 54, 3.1f, .22f, 1f, 1f);
        Relief(178, 352, 80, 58, 4.7f, .20f, 1f, 1f);

        // Corridor ribbon: control path sampled into offset geological contour bands and a dashed route.
        const int Samples = 48;
        Span<Vector2> path = stackalloc Vector2[Samples + 1];
        for (var i = 0; i <= Samples; i++)
        {
            var t = i / (float)Samples;
            path[i] = new Vector2(52 + 700 * t, 342 - 206 * t + MathF.Sin(t * 4.1f) * 34f + MathF.Sin(t * 9.3f + .6f) * 9f);
        }
        Span<Vector2> leftEdge = stackalloc Vector2[Samples + 1];
        Span<Vector2> rightEdge = stackalloc Vector2[Samples + 1];
        Span<Vector2> innerLeft = stackalloc Vector2[Samples + 1];
        Span<Vector2> innerRight = stackalloc Vector2[Samples + 1];
        for (var i = 0; i <= Samples; i++)
        {
            var prev = path[Math.Max(0, i - 1)];
            var next = path[Math.Min(Samples, i + 1)];
            var tangent = next - prev;
            var len = tangent.Length();
            var normal = len > 1e-4f ? new Vector2(-tangent.Y / len, tangent.X / len) : new Vector2(0, 1);
            leftEdge[i] = path[i] + normal * 40f;
            rightEdge[i] = path[i] - normal * 40f;
            innerLeft[i] = path[i] + normal * 26f;
            innerRight[i] = path[i] - normal * 26f;
        }
        s.Polyline(leftEdge, 1.5f, Ink.Alpha(cyan, 146));
        s.Polyline(rightEdge, 1.5f, Ink.Alpha(cyan, 146));
        s.Polyline(innerLeft, 1f, Ink.Alpha(steel, 76));
        s.Polyline(innerRight, 1f, Ink.Alpha(steel, 76));
        for (var i = 2; i < Samples; i += 5)
        {
            s.Line(leftEdge[i], rightEdge[i], 1f, Ink.Alpha(steel, 62));
            s.Line(leftEdge[i] + new Vector2(0, 4), rightEdge[i] + new Vector2(0, 4), 1f, Ink.Alpha(steel, 32));
        }
        for (var i = 0; i < Samples; i++)
            s.DashedLine(path[i].X, path[i].Y, path[i + 1].X, path[i + 1].Y, 11f, 7f, 1.6f, Ink.Alpha(amber, 200), i * 3f);

        // Ore seams cross the corridor as short bright contour veins.
        Span<Vector2> seamA = stackalloc Vector2[7];
        Span<Vector2> seamB = stackalloc Vector2[7];
        for (var i = 0; i < 7; i++)
        {
            var t = i / 6f;
            seamA[i] = new Vector2(258 + t * 54, 212 + t * 68 + MathF.Sin(t * 5f) * 8f);
            seamB[i] = new Vector2(486 + t * 58, 142 + t * 70 + MathF.Sin(t * 4.4f) * 9f);
        }
        s.Polyline(seamA, 1.8f, Ink.Alpha(mint, 195));
        s.Polyline(seamB, 1.8f, Ink.Alpha(amber, 180));

        // Bore target with cell survey grid, resonant fault line and seismograph preview.
        var target = new Vector2(418, 226);
        s.FillRect(target.X - 52, target.Y - 52, 104, 104, new Color(8, 18, 27, 132));
        s.FrameRect(target.X - 52, target.Y - 52, 104, 104, 1.3f, Ink.Alpha(cyan, 175));
        for (var i = 1; i < 5; i++)
        {
            var offset = -52 + i * 20.8f;
            s.Line(target.X + offset, target.Y - 52, target.X + offset, target.Y + 52, 1f, Ink.Alpha(steel, 42));
            s.Line(target.X - 52, target.Y + offset, target.X + 52, target.Y + offset, 1f, Ink.Alpha(steel, 42));
        }
        Span<Vector2> fault = stackalloc Vector2[9];
        for (var i = 0; i < fault.Length; i++)
        {
            var t = i / (fault.Length - 1f);
            fault[i] = new Vector2(target.X - 50 + t * 100, target.Y - 46 + t * 92 + MathF.Sin(t * 24f) * 7f);
        }
        s.Polyline(fault, 2f, Ink.Alpha(amber, 235));
        s.Ring(target.X, target.Y, 43f, 2f, Ink.Alpha(cyan, 205));
        s.Ring(target.X, target.Y, 29f, 1.4f, Ink.Alpha(mint, 150));
        s.Ring(target.X, target.Y, 15f, 1.2f, Ink.Alpha(amber, 190));
        s.Arc(target.X, target.Y, 50f, -.9f, 1.25f, 2.2f, Ink.Alpha(amber, 170), 40);
        s.Arc(target.X, target.Y, 50f, MathF.PI - .35f, 1.25f, 2.2f, Ink.Alpha(amber, 170), 40);
        s.Line(target.X - 62, target.Y, target.X + 62, target.Y, 1f, Ink.Alpha(cyan, 95));
        s.Line(target.X, target.Y - 62, target.X, target.Y + 62, 1f, Ink.Alpha(cyan, 95));
        s.DashedLine(target.X - 44, target.Y - 44, target.X + 44, target.Y + 44, 8, 6, 1f, Ink.Alpha(cyan, 105));
        s.Glow(target.X, target.Y, 80, mint, .13f);
        s.Glow(target.X, target.Y, 46, amber, .10f);

        // Right-top inset: seismograph strip and grade markers.
        s.FillRect(596, 52, 170, 92, new Color(7, 15, 25, 226));
        s.FrameRect(596, 52, 170, 92, 1.2f, Ink.Alpha(steel, 110));
        SchematicPips(s, 606, 64, 4, 11f, mint);
        Span<Vector2> wave = stackalloc Vector2[34];
        for (var i = 0; i < wave.Length; i++)
        {
            var t = i / (wave.Length - 1f);
            var envelope = MathF.Exp(-MathF.Pow((t - .48f) * 3.2f, 2f));
            wave[i] = new Vector2(608 + t * 146, 104 - MathF.Sin(t * 38f) * envelope * 18f);
        }
        s.Polyline(wave, 1.5f, Ink.Alpha(cyan, 215));
        s.Line(608, 104, 754, 104, 1f, Ink.Alpha(steel, 62));
        for (var i = 0; i < 4; i++) s.FillRect(610 + i * 17, 128, 11, 5, Ink.Alpha(i == 2 ? amber : mint, 175));

        // Bottom-left survey legend and depth scale.
        s.FillRect(38, 382, 236, 42, new Color(7, 15, 25, 218));
        s.FrameRect(38, 382, 236, 42, 1f, Ink.Alpha(steel, 105));
        for (var i = 0; i < 6; i++)
        {
            s.Line(52 + i * 36, 392, 62 + i * 36, 392, 2f, Ink.Alpha(i == 4 ? amber : cyan, 175));
            s.FillRect(52 + i * 36, 402, 18 + (i % 3) * 4, 3, Ink.Alpha(steel, 126));
            s.FillRect(52 + i * 36, 410, 24 - (i % 2) * 7, 3, Ink.Alpha(steel, 84));
        }
        // Scale bar.
        s.Line(612, 412, 750, 412, 1.4f, Ink.Alpha(steel, 145));
        for (var i = 0; i <= 6; i++)
        {
            var x = 612 + i * 23;
            s.Line(x, 406, x, 418, 1f, Ink.Alpha(steel, 142));
        }
        s.FillRect(612, 412, 69, 4, Ink.Alpha(mint, 155));
        return s.Upload(device, new Color(7, 15, 23), new Color(9, 21, 32));
    }

    private static Texture2D BlueprintWakePlate(GraphicsDevice device, int density = BlueprintDensity)
    {
        var s = new Sketch(BlueprintWidth, BlueprintHeight, density);
        BlueprintFrame(s, SchematicCyan, grid: false);
        var cyan = SchematicCyan;
        var amber = SchematicAmber;
        var mint = SchematicMint;
        var steel = SchematicSteel;

        // Sparse far-sky grid: thin polar axes plus a scatter of stars.
        var hub = new Vector2(398, 232);
        s.DashedLine(30, hub.Y, 770, hub.Y, 12, 8, 1f, Ink.Alpha(steel, 55));
        s.DashedLine(hub.X, 42, hub.X, 438, 12, 8, 1f, Ink.Alpha(steel, 55));
        for (var i = 0; i < 12; i++)
        {
            var angle = i * MathF.Tau / 12f + .12f;
            var inner = hub + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 28f;
            var outer = hub + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 520f;
            s.Line(inner, outer, 1f, Ink.Alpha(steel, i % 3 == 0 ? 38 : 20));
        }
        for (var ring = 0; ring < 5; ring++)
        {
            var radius = 68f + ring * 58f;
            s.Ring(hub.X, hub.Y, radius, ring == 2 ? 1.4f : 1f, Ink.Alpha(ring == 2 ? cyan : steel, ring == 2 ? 86 : 46));
        }
        // Radar sweep wedge and compass ticks.
        Span<Vector2> wedge = stackalloc Vector2[18];
        for (var i = 0; i <= 16; i++)
        {
            var angle = .22f + i * .048f;
            wedge[i] = hub + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 295f;
        }
        var origin = new Vector2(hub.X, hub.Y);
        for (var i = 0; i < wedge.Length - 1; i++) s.Line(i == 0 ? origin : wedge[i], wedge[i + 1], 1.1f, Ink.Alpha(cyan, 78 - i * 3));
        s.Line(origin, wedge[^1], 1f, Ink.Alpha(cyan, 34));
        s.Glow(hub.X, hub.Y, 120, cyan, .12f);

        // Stars from deterministic hashed cells.
        for (var cy = 0; cy < 18; cy++)
        for (var cx = 0; cx < 32; cx++)
        {
            var bits = Bits(cx, cy, 0x57A2);
            if ((bits & 0xFF) > 46) continue;
            var sx = 24 + (cx + ((bits >> 8) & 0xFF) * (1f / 255f)) * 23.4f;
            var sy = 26 + (cy + ((bits >> 16) & 0xFF) * (1f / 255f)) * 22.2f;
            var mag = ((bits >> 24) & 0xFF) * (1f / 255f);
            var size = mag > .82f ? 1.8f : mag > .55f ? 1.2f : .8f;
            var star = mag > .75f ? amber : mag > .35f ? cyan : steel;
            s.Disc(sx, sy, size, Ink.Alpha(star, 70 + (int)(mag * 140)));
            if (mag > .86f) s.Glow(sx, sy, 12f, star, .25f);
        }

        // Planet and orbital track in the upper left.
        var planet = new Vector2(126, 112);
        s.Disc(planet.X, planet.Y, 34f, new Color(16, 30, 48, 240));
        s.Ring(planet.X, planet.Y, 34f, 1.6f, Ink.Alpha(mint, 185));
        s.Arc(planet.X, planet.Y, 27f, -.3f, 2.1f, 1.2f, Ink.Alpha(steel, 96));
        s.Ellipse(planet.X, planet.Y, 66f, 24f, 1f, Ink.Alpha(steel, 68));
        s.DashedLine(planet.X + 34, planet.Y - 12, 250, 60, 8, 7, 1f, Ink.Alpha(steel, 68));

        // Sector cluster: hex cells connected by dashed lane corridors; primary route bright.
        Vector2[] nodes =
        [
            new(116, 328), new(206, 286), new(292, 306), new(388, 226), new(474, 246),
            new(560, 188), new(650, 158), new(692, 252), new(512, 344), new(336, 168)
        ];
        Span<Vector2> hex = stackalloc Vector2[7];
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            var radius = i is 3 or 5 ? 29f : 23f;
            for (var k = 0; k <= 6; k++)
            {
                var angle = k * MathF.Tau / 6f + MathF.PI / 6f;
                hex[k] = node + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius * .86f);
            }
            var outline = i is 3 or 5 ? Ink.Alpha(amber, 175) : Ink.Alpha(cyan, 128);
            s.Polyline(hex, i is 3 or 5 ? 1.6f : 1.2f, outline);
            s.Disc(node.X, node.Y, i is 3 or 5 ? 5f : 3.4f, Ink.Alpha(i is 3 or 5 ? amber : cyan, 225));
            s.Ring(node.X, node.Y, radius + 6f, 1f, Ink.Alpha(steel, 64));
            if (i is 3 or 5)
            {
                s.Ring(node.X, node.Y, radius + 13f, 1.2f, Ink.Alpha(amber, 112));
                s.Glow(node.X, node.Y, 64f, amber, .16f);
            }
        }
        // Primary corridor chain.
        for (var i = 1; i < 8; i++)
        {
            var a = nodes[i - 1];
            var b = nodes[i];
            s.DashedLine(a.X, a.Y, b.X, b.Y, 11f, 7f, 1.7f, Ink.Alpha(cyan, 196), i * 5f);
        }
        // Secondary routes.
        s.DashedLine(nodes[4].X, nodes[4].Y, nodes[8].X, nodes[8].Y, 7f, 7f, 1.1f, Ink.Alpha(steel, 120));
        s.DashedLine(nodes[3].X, nodes[3].Y, nodes[9].X, nodes[9].Y, 7f, 7f, 1.1f, Ink.Alpha(steel, 120));
        s.DashedLine(nodes[9].X, nodes[9].Y, nodes[1].X, nodes[1].Y, 7f, 7f, 1.1f, Ink.Alpha(mint, 125));
        s.DashedLine(nodes[6].X, nodes[6].Y, nodes[7].X, nodes[7].Y, 7f, 7f, 1.1f, Ink.Alpha(steel, 120));

        // Lane beacons along the main corridor with pulsing rings.
        for (var i = 1; i < 8; i++)
        {
            var a = nodes[i - 1];
            var b = nodes[i];
            for (var bead = 1; bead <= 2; bead++)
            {
                var t = bead / 3f;
                var p = Vector2.Lerp(a, b, t);
                s.Disc(p.X, p.Y, 1.8f, Ink.Alpha(amber, 195));
                s.Ring(p.X, p.Y, 5f + bead * 2f, 1f, Ink.Alpha(amber, 105));
            }
        }
        // Inset legend: relay beacon key and route ticks.
        s.FillRect(592, 358, 176, 64, new Color(7, 14, 25, 224));
        s.FrameRect(592, 358, 176, 64, 1.2f, Ink.Alpha(steel, 105));
        SchematicPips(s, 604, 370, 4, 11f, cyan);
        for (var i = 0; i < 3; i++)
        {
            var y = 388 + i * 10;
            s.DashedLine(606, y, 638, y, 8, 4, 1.3f, Ink.Alpha(i == 0 ? cyan : i == 1 ? amber : steel, 175), i * 3f);
            s.FillRect(646, y - 2, 46 + i * 12, 3, Ink.Alpha(steel, 130));
            s.FillRect(700, y - 2, 26, 3, Ink.Alpha(steel, 76));
        }
        // Bottom-left bearing ticks.
        for (var i = 0; i < 9; i++)
        {
            var angle = MathF.PI * (0.04f + i * .115f);
            var inner = new Vector2(96, 420) + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 26f;
            var outer = new Vector2(96, 420) + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (i % 2 == 0 ? 50f : 42f);
            s.Line(inner, outer, 1.2f, Ink.Alpha(steel, 120));
        }
        s.Arc(96, 420, 32f, -MathF.PI * .15f, MathF.PI * .75f, 1.2f, Ink.Alpha(cyan, 120), 30);
        return s.Upload(device, new Color(6, 11, 21), new Color(10, 19, 34));
    }

    private static Texture2D NebulaTile(GraphicsDevice device)
    {
        const int Seed = 0x9EBA;
        return BakeRaw(device, NebulaWidth, NebulaHeight, (x, y) =>
        {
            var u = x / (NebulaWidth - 1f);
            var v = y / (NebulaHeight - 1f);
            var ex = (u - .5f) * 2f;          // -1..1 across the 2:1 plate
            var ey = (v - .5f) * 2f;          // -1..1 across the short axis
            var radial = MathF.Sqrt(ex * ex + ey * ey);
            // Irregular low-frequency boundary plus a hard edge guarantee: every border texel stays transparent.
            var breakup = Fractal(ex * 1.15f + 3.3f, ey * 1.15f - 1.7f, Seed + 313, 3) - .5f;
            var maskShape = radial + breakup * .32f;
            var mask = (1f - Smooth((maskShape - .44f) / .52f)) * (1f - Smooth((radial - .84f) / .16f));
            if (!(mask > 0f)) return Color.Transparent;
            // Physical isotropic coordinates: half-width equals full height in pixels on the 2:1 plate.
            var ax = ex * 1.55f;
            var ay = ey * .775f;
            var wx = Fractal(ax * 1.7f + 4.1f, ay * 1.7f - 2.3f, Seed + 11, 3) - .5f;
            var wy = Fractal(ax * 1.7f - 7.7f, ay * 1.7f + 5.9f, Seed + 29, 3) - .5f;
            var dust = Fractal(ax * 2.7f + wx * 1.35f, ay * 2.7f + wy * 1.35f, Seed, 5);
            var wisp = MathF.Exp(-MathF.Pow((Fractal(ax * 3.0f + wx * 1.8f + 5f, ay * 3.0f + wy * 1.8f - 3f, Seed + 131, 4) - .48f) / .20f, 2f));
            var lane = Smooth((Fractal(ax * 3.4f - wy * 1.6f + 13.1f, ay * 3.4f + wx * 1.6f, Seed + 97, 4) - .53f) / .16f);
            var ridgeA = 1f - MathF.Abs(2f * Fractal(ax * 4.6f + wx * 2.2f + 17f, ay * 4.6f + wy * 2.2f - 3f, Seed + 53, 4) - 1f);
            ridgeA = ridgeA * ridgeA * ridgeA;
            var ridgeB = 1f - MathF.Abs(2f * Fractal(ax * 6.4f - wy * 2.4f - 9f, ay * 6.4f + wx * 2.4f + 4f, Seed + 71, 3) - 1f);
            ridgeB = ridgeB * ridgeB * ridgeB * ridgeB;
            var density = (dust * dust * .72f + wisp * .46f + ridgeA * .46f + ridgeB * .24f) * (1f - .58f * lane) * mask;
            if (!(density > .012f)) return Color.Transparent;
            var a = Math.Clamp(density * .82f, 0f, .68f);
            var hue = Fractal(ax * 1.4f + 2f, ay * 1.4f + 6f, Seed + 201, 2);
            var warm = Smooth((hue - .36f) / .28f);
            var r = .90f + .06f * warm;
            var g = .92f + .05f * warm;
            var b = 1f - .06f * warm;
            return new Color(
                (byte)Math.Clamp((int)MathF.Floor(Math.Clamp(r, 0f, 1f) * 255f + .5f), 0, 255),
                (byte)Math.Clamp((int)MathF.Floor(Math.Clamp(g, 0f, 1f) * 255f + .5f), 0, 255),
                (byte)Math.Clamp((int)MathF.Floor(Math.Clamp(b, 0f, 1f) * 255f + .5f), 0, 255),
                (byte)Math.Clamp((int)MathF.Floor(a * 255f + .5f), 0, 255));
        });
    }

    private static int Wrap(int value, int count)
    {
        var m = value % count;
        return m < 0 ? m + count : m;
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f); // quintic: C2 across lattice cells

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static float Spline(float p0, float p1, float p2, float p3, float t) =>
        .5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
               + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t);

    // Normalised value-noise fBm in [0, 1). Each octave is rotated (3-4-5 triangle, so the doubling is exact)
    // and offset so lattice axes never line up between octaves.
    private static float Fractal(float x, float y, int seed, int octaves = 4)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y)) return .5f;
        x = Math.Clamp(x, -NoiseBound, NoiseBound);
        y = Math.Clamp(y, -NoiseBound, NoiseBound);
        var sum = 0f;
        var norm = 0f;
        var weight = 1f;
        for (var i = 0; i < octaves; i++)
        {
            var bx = MathF.Floor(x);
            var by = MathF.Floor(y);
            var ax = (int)bx;
            var ay = (int)by;
            var fx = Fade(x - bx);
            var fy = Fade(y - by);
            var layer = seed + i * 131;
            var top = Lerp(Hash(ax, ay, layer), Hash(ax + 1, ay, layer), fx);
            var bottom = Lerp(Hash(ax, ay + 1, layer), Hash(ax + 1, ay + 1, layer), fx);
            sum += Lerp(top, bottom, fy) * weight;
            norm += weight;
            var rx = x * 1.6f - y * 1.2f + 17.3f;
            y = x * 1.2f + y * 1.6f - 9.1f;
            x = rx;
            weight *= .5f;
        }
        return norm > 0f ? sum / norm : .5f;
    }

    // 3D counterpart used on sphere normals; the per-octave turn is an exact orthonormal rotation scaled by 2.
    private static float Fractal3(float x, float y, float z, int seed, int octaves)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) return .5f;
        x = Math.Clamp(x, -NoiseBound, NoiseBound);
        y = Math.Clamp(y, -NoiseBound, NoiseBound);
        z = Math.Clamp(z, -NoiseBound, NoiseBound);
        const float Turn = 2f / 3f;
        var sum = 0f;
        var norm = 0f;
        var weight = 1f;
        for (var i = 0; i < octaves; i++)
        {
            var bx = MathF.Floor(x);
            var by = MathF.Floor(y);
            var bz = MathF.Floor(z);
            var ax = (int)bx;
            var ay = (int)by;
            var az = (int)bz;
            var fx = Fade(x - bx);
            var fy = Fade(y - by);
            var fz = Fade(z - bz);
            var layer = seed + i * 131;
            var near = Lerp(
                Lerp(Hash3(ax, ay, az, layer), Hash3(ax + 1, ay, az, layer), fx),
                Lerp(Hash3(ax, ay + 1, az, layer), Hash3(ax + 1, ay + 1, az, layer), fx), fy);
            var far = Lerp(
                Lerp(Hash3(ax, ay, az + 1, layer), Hash3(ax + 1, ay, az + 1, layer), fx),
                Lerp(Hash3(ax, ay + 1, az + 1, layer), Hash3(ax + 1, ay + 1, az + 1, layer), fx), fy);
            sum += Lerp(near, far, fz) * weight;
            norm += weight;
            var rx = (2f * x - y + 2f * z) * Turn + 13.7f;
            var ry = (2f * x + 2f * y - z) * Turn - 6.3f;
            z = (2f * y + 2f * z - x) * Turn + 4.9f;
            x = rx;
            y = ry;
            weight *= .5f;
        }
        return norm > 0f ? sum / norm : .5f;
    }

    // Worley cell lookup: nearest feature site, its identity bits, and the F2 - F1 gap that marks cell borders.
    private static void Facet(float x, float y, int seed, out float gap, out float siteX, out float siteY, out uint id)
    {
        gap = 1f; siteX = x; siteY = y; id = 0u;
        if (!float.IsFinite(x) || !float.IsFinite(y)) return;
        x = Math.Clamp(x, -NoiseBound, NoiseBound);
        y = Math.Clamp(y, -NoiseBound, NoiseBound);
        var bx = (int)MathF.Floor(x);
        var by = (int)MathF.Floor(y);
        var first = float.MaxValue;
        var second = float.MaxValue;
        for (var oy = -1; oy <= 1; oy++)
        for (var ox = -1; ox <= 1; ox++)
        {
            var cx = bx + ox;
            var cy = by + oy;
            var bits = Bits(cx, cy, seed);
            var jx = cx + (bits & 0xFFFF) * (1f / 65536f);
            var jy = cy + (bits >> 16) * (1f / 65536f);
            var dx = jx - x;
            var dy = jy - y;
            var dd = dx * dx + dy * dy;
            if (dd < first)
            {
                second = first;
                first = dd;
                siteX = jx;
                siteY = jy;
                id = Bits(cx, cy, seed + 1);
            }
            else if (dd < second) second = dd;
        }
        gap = MathF.Sqrt(second) - MathF.Sqrt(first);
    }

    // Top 24 bits only: the old divide by (float)uint.MaxValue could round up to exactly 1.0.
    private static float Hash(int x, int y, int seed) => (Bits(x, y, seed) >> 8) * (1f / 16777216f);

    private static float Hash3(int x, int y, int z, int seed)
    {
        unchecked
        {
            var n = (uint)x * 0x9E3779B1u + (uint)y * 0x85EBCA77u + (uint)z * 0x27D4EB2Fu + (uint)seed * 0xC2B2AE3Du;
            return (Avalanche(n) >> 8) * (1f / 16777216f);
        }
    }

    private static uint Bits(int x, int y, int seed)
    {
        unchecked
        {
            return Avalanche((uint)x * 0x9E3779B1u + (uint)y * 0x85EBCA77u + (uint)seed * 0xC2B2AE3Du);
        }
    }

    // Full-avalanche integer finaliser (lowbias32): every input bit flips about half the output bits, which
    // removes the diagonal correlation the previous two-round mix left in the lattice.
    private static uint Avalanche(uint n)
    {
        unchecked
        {
            n ^= n >> 16;
            n *= 0x7FEB352Du;
            n ^= n >> 15;
            n *= 0x846CA68Bu;
            n ^= n >> 16;
            return n;
        }
    }

    public void Dispose()
    {
        if (disposed) return; // idempotent, and safe on a partially built instance
        disposed = true;
        ClearTextures();
    }

    private void ClearTextures()
    {
        foreach (var rim in shipRims.Values) rim.Dispose();
        shipRims.Clear();
        foreach (var texture in painted.Values) texture.Dispose();
        painted.Clear();
        foreach (var texture in ships) texture?.Dispose();
        foreach (var texture in engineeringHulls) texture?.Dispose();
        foreach (var texture in stations) texture?.Dispose();
        colonyBerth?.Dispose();
        homeStation?.Dispose();
        blueprintHangar?.Dispose();
        blueprintMining?.Dispose();
        blueprintWake?.Dispose();
        nebula?.Dispose();
        modularDeck?.Dispose();
        foreach (var fitting in fittings) fitting?.Dispose();
        modularDeck = null;
        foreach (var texture in facilities) texture?.Dispose();
        foreach (var texture in rocks) texture?.Dispose();
        foreach (var texture in worlds) texture?.Dispose();
        foreach (var texture in skies) texture?.Dispose();
        Array.Clear(ships);
        Array.Clear(engineeringHulls);
        Array.Clear(stations);
        Array.Clear(facilities);
        Array.Clear(rocks);
        Array.Clear(worlds);
        Array.Clear(skies);
        colonyBerth = homeStation = blueprintHangar = blueprintMining = blueprintWake = nebula = null;
    }
}

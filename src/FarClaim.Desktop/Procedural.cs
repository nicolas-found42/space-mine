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

    private static readonly (float X, float Y)[][] FreeholdFrames =
    [
        // Wren rig: exposed parallel tool rails.
        [(-.92f,-.68f),(.59f,-.64f),(.83f,-.34f),(.16f,-.33f),(.16f,.27f),(.83f,.28f),
            (.82f,.38f),(.59f,.64f),(-.92f,.68f),(-.73f,.24f),(-.95f,0),(-.73f,-.24f)],
        // Kestrel: rear machinery and two forward exciter arms.
        [(-.89f,-.38f),(-.66f,-.73f),(-.11f,-.63f),(.18f,-.39f),(.52f,-.28f),(.46f,-.06f),
            (.63f,0),(.46f,.06f),(.52f,.28f),(.18f,.39f),(-.11f,.63f),(-.66f,.73f),(-.89f,.38f)],
        // Tern: square engines and cargo cradle feeding a narrow tug neck.
        [(-.96f,-.62f),(-.70f,-.62f),(-.61f,-.28f),(.49f,-.23f),(.59f,-.37f),(.88f,-.37f),
            (.97f,-.21f),(.97f,.21f),(.88f,.37f),(.59f,.37f),(.49f,.23f),(-.61f,.28f),(-.70f,.62f),(-.96f,.62f)],
        // Escort: thin snout and sharply swept drive wings.
        [(-.84f,-.50f),(-.43f,-.27f),(-.22f,-.37f),(.16f,-.31f),(.90f,-.10f),(.98f,0),
            (.90f,.10f),(.16f,.31f),(-.22f,.37f),(-.43f,.27f),(-.84f,.50f),(-.77f,0)],
        // Stave: axial gun keel with open spaces between its outrigger batteries.
        [(-.92f,-.31f),(-.65f,-.39f),(.13f,-.36f),(.50f,-.25f),(.97f,-.13f),(.97f,.13f),
            (.50f,.25f),(.13f,.36f),(-.65f,.39f),(-.92f,.31f)],
        // Keel: stepped armor decks and a blunt asymmetric engineering nose.
        [(-.90f,-.48f),(-.72f,-.65f),(.09f,-.65f),(.09f,-.54f),(.55f,-.54f),(.55f,-.42f),(.88f,-.42f),
            (.96f,-.20f),(.91f,.30f),(.55f,.45f),(.55f,.57f),(.10f,.57f),(.10f,.69f),(-.72f,.69f),(-.90f,.48f)]
    ];

    private readonly Dictionary<Texture2D, DirectionalRim> shipRims = [];

    public DirectionalRim HullRim(Texture2D hull) => shipRims[hull];

    private Texture2D ShipTile(GraphicsDevice device, Banner banner, Hull hull, Livery scheme = default, bool engineering = false)
    {
        var tile = new Tile(engineering ? EngineeringTextureSize : HullTextureSize, (int)banner * 31 + (int)hull * 7 + 5,
            surfaceSheen: engineering ? .28f : .07f, weathering: engineering ? .53f : .09f);
        var paint = Pigment(scheme.Hull, Banners[Wrap((int)banner, Banners.Length)]);
        var shell = Color.Lerp(new Color(27, 43, 59), paint, scheme.Hull != Paint.Factory ? .62f : banner == Banner.Freehold && hull != Hull.Rig ? .17f : .27f);
        if (scheme.Finish == Finish.Matte) paint = Ink.Mix(paint, Ink.Panel, .35f);
        var dark = new Color(16, 26, 40);
        var light = Color.Lerp(paint, Ink.Text, 0.25f);
        var trim = Color.Lerp(shell, light, 0.46f);
        var scale = hull switch
        {
            Hull.Rig => new Vector2(.73f, .67f),
            Hull.Miner => new Vector2(.74f, .76f),
            Hull.Hauler => new Vector2(.97f, .55f),
            Hull.Escort => new Vector2(.82f, .64f),
            Hull.Frigate => new Vector2(.93f, .85f),
            _ => new Vector2(1f, .97f)
        };
        void Body(Color tint, params (float X, float Y)[] outline)
        {
            for (var i = 0; i < outline.Length; i++)
                outline[i] = (outline[i].X * scale.X, outline[i].Y * scale.Y);
            tile.Polygon(tint, outline);
        }
        void Panel(float x, float y, float width, float height, Color tint) =>
            tile.Plate(x * scale.X, y * scale.Y, width * scale.X, height * scale.Y, tint);

        switch (banner)
        {
            case Banner.Freehold:
                Body(shell, [.. FreeholdFrames[(int)hull]]);
                if (hull == Hull.Rig)
                {
                    Body(trim,(-.80f,-.61f),(.61f,-.54f),(.67f,-.44f),(-.72f,-.38f));
                    Body(dark,(-.8f,.42f),(.7f,.43f),(.51f,.58f),(-.82f,.62f));
                    Panel(-.82f,-.53f,.24f,.16f,paint);
                    Panel(-.82f,.37f,.24f,.16f,paint);
                }
                break;
            case Banner.Meridian:
                Body(shell,(-.95f,-.36f),(-.52f,-.58f),(.26f,-.55f),(.33f,-.31f),(.89f,-.24f),(.89f,.24f),(.33f,.31f),(.26f,.55f),(-.52f,.58f),(-.95f,.36f));
                Panel(-.76f,-.20f,1.59f,.4f,trim);
                Panel(-.81f,-.44f,.89f,.12f,dark); Panel(-.81f,.32f,.89f,.12f,dark);
                Panel(-.89f,-.16f,.22f,.32f,paint);
                break;
            case Banner.Cinder:
                Body(shell,(-.92f,-.69f),(-.25f,-.55f),(.97f,0),(-.25f,.55f),(-.92f,.69f),
                    (-.60f,.13f),(-.82f,0),(-.60f,-.13f));
                Body(trim,(-.80f,-.58f),(.81f,0),(-.64f,-.17f));
                Body(dark,(-.81f,.58f),(.81f,0),(-.64f,.14f));
                Body(paint,(-.85f,-.59f),(-.50f,-.47f),(-.59f,-.27f));
                Body(paint,(-.85f,.59f),(-.50f,.47f),(-.59f,.27f));
                break;
            case Banner.Vesper:
                Body(shell,(-.88f,-.52f),(-.39f,-.71f),(.29f,-.56f),(.81f,-.30f),(.92f,-.08f),
                    (.15f,-.25f),(-.35f,0),(.15f,.25f),(.92f,.08f),(.81f,.30f),(.29f,.56f),(-.39f,.71f),(-.88f,.52f),(-.94f,0));
                Body(trim,(-.73f,-.49f),(-.36f,-.61f),(.70f,-.30f),(-.25f,-.37f));
                Body(dark,(-.73f,.49f),(-.36f,.61f),(.70f,.30f),(-.25f,.37f));
                Panel(-.82f,-.20f,.19f,.4f,paint);
                break;
        }
        AddHullStructure(tile, banner, hull, shell, trim, dark, paint);
        if (scheme.Finish == Finish.Metallic)
        {
            tile.Plate(-.68f, -.38f, 1.2f, .064f, Ink.Text);
            tile.Plate(-.68f, .325f, 1.2f, .064f, Ink.Dim);
        }
        if (banner == Banner.Freehold && hull != Hull.Rig)
        {
            DrawFreeholdDeck(tile, hull, shell, dark, paint);
            DrawFreeholdBridge(tile, hull, dark, trim, paint);
        }
        else
        {
            tile.Polygon(dark,(-.43f,-.25f),(.27f,-.19f),(.43f,0),(.27f,.19f),(-.43f,.24f));
            tile.Polygon(light,(-.07f,-.14f),(.20f,-.11f),(.32f,0),(.20f,.11f),(-.07f,.14f),(-.14f,0));
            tile.Spill(.10f,-.04f,.22f,Ink.Text,.20f);
            tile.Plate(-.49f,-.065f,.26f,.13f,paint);
            tile.Spill(-.36f,0f,.30f,paint,.14f);
        }
        if (banner == Banner.Freehold && hull == Hull.Rig)
        {
            var steel = Color.Lerp(trim, Ink.Text, .24f);
            for (var rail = -1; rail <= 1; rail += 2)
            {
                var y = rail * .43f;
                tile.Plate(-.71f, y - .05f, .99f, .10f, dark);
                tile.Plate(-.63f, y - .028f, .82f, .055f, steel);
                tile.Plate(.22f, y - .062f, .19f, .124f, paint);
                // Work lamps share Wake Exchange's berth lamp material.
                tile.Spill(.30f, y, .15f, FarClaimGame.WorkLamp, .32f);
                tile.Plate(.28f, y - .031f, .087f, .065f, FarClaimGame.WorkLamp);
            }
            tile.Polygon(dark,(.18f,-.21f),(.55f,-.23f),(.48f,0),(.55f,.23f),(.18f,.21f),(.35f,0));
            tile.Polygon(steel,(.41f,-.26f),(.71f,-.37f),(.63f,-.23f),(.49f,-.19f));
            tile.Polygon(trim,(.41f,.26f),(.71f,.37f),(.63f,.23f),(.49f,.19f));
        }
        if (engineering)
        {
            var panelInk = Ink.Mix(dark, shell, .44f);
            var steel = Ink.Mix(shell, Ink.Text, .42f);
            for (var i = 0; i < 5; i++)
            {
                var x = -.62f + i * .13f;
                Panel(x, -.105f, .083f, .017f, panelInk);
                Panel(x, .091f, .083f, .017f, steel);
            }
            Panel(-.65f, -.054f, .13f, .016f, steel);
            Panel(-.65f, .038f, .13f, .016f, steel);
        }
        var texture = tile.Upload(device);
        if (!engineering) shipRims.Add(texture, tile.Rim());
        return texture;
    }

    private static void DrawFreeholdDeck(Tile tile, Hull hull, Color shell, Color recess, Color paint)
    {
        var steel = Color.Lerp(shell, new Color(151, 173, 185), .36f);
        var side = Color.Lerp(shell, recess, .39f);
        switch (hull)
        {
            case Hull.Capital:
                tile.Polygon(steel,(-.12f,-.42f),(.40f,-.42f),(.51f,-.32f),(.84f,-.32f),(.85f,-.22f),(.54f,-.17f),(-.12f,-.24f));
                tile.Polygon(side,(-.12f,.15f),(.57f,.14f),(.83f,.22f),(.80f,.30f),(.53f,.36f),(.45f,.47f),(-.12f,.46f));
                tile.Polygon(recess,(-.20f,-.11f),(.61f,-.12f),(.78f,-.025f),(.62f,.069f),(-.19f,.10f));
                for (var plate = 0; plate < 4; plate++)
                {
                    var x = -.06f + plate * .174f;
                    tile.Plate(x,-.087f,.14f,.13f,side);
                    tile.Plate(x+.018f,-.083f,.062f,.016f,steel);
                }
                tile.Plate(.69f,-.027f,.11f,.037f,paint);
                break;
            case Hull.Frigate:
                tile.Polygon(steel,(-.72f,-.205f),(.16f,-.23f),(.53f,-.14f),(.83f,-.076f),(.10f,-.043f),(-.72f,-.082f));
                tile.Polygon(side,(-.72f,.037f),(.10f,.018f),(.83f,.066f),(.46f,.133f),(.10f,.224f),(-.72f,.206f));
                tile.Plate(.03f,-.031f,.67f,.049f,recess);
                tile.Plate(.12f,-.017f,.41f,.018f,paint);
                break;
            case Hull.Hauler:
                tile.Plate(-.61f,-.087f,1.23f,.174f,recess);
                tile.Plate(-.52f,-.049f,1.11f,.097f,steel);
                for (var bracket = 0; bracket < 3; bracket++)
                {
                    var x = -.47f + bracket * .24f;
                    tile.Plate(x,-.31f,.044f,.62f,side);
                    tile.Plate(x+.010f,-.305f,.014f,.61f,steel);
                }
                break;
            case Hull.Miner:
                tile.Plate(-.52f,-.256f,.49f,.13f,side);
                tile.Plate(-.52f,.126f,.49f,.13f,side);
                tile.Polygon(steel,(-.07f,-.19f),(.26f,-.17f),(.35f,-.065f),(.42f,0),(.24f,.027f),(-.07f,.083f));
                break;
            case Hull.Escort:
                tile.Polygon(steel,(-.32f,-.13f),(.08f,-.163f),(.68f,-.048f),(.42f,-.017f),(-.32f,-.025f));
                tile.Polygon(side,(-.32f,.026f),(.42f,.016f),(.68f,.045f),(.08f,.147f),(-.32f,.13f));
                break;
        }
    }

    private static void DrawFreeholdBridge(Tile tile, Hull hull, Color recess, Color metal, Color paint)
    {
        var (x, y, length, height) = hull switch
        {
            Hull.Miner => (-.43f, -.12f, .38f, .24f),
            Hull.Hauler => (.59f, -.14f, .26f, .28f),
            Hull.Escort => (-.10f, -.10f, .29f, .20f),
            Hull.Frigate => (-.47f, -.16f, .35f, .23f),
            _ => (-.60f, -.26f, .36f, .27f)
        };
        var glass = Color.Lerp(paint, new Color(166, 225, 225), .69f);
        tile.Plate(x - .02f, y - .025f, length + .04f, height + .05f, metal);
        tile.Plate(x, y, length, height, recess);
        for (var window = 0; window < 3; window++)
            tile.Plate(x + length * (.13f + window * .22f), y + height * .28f, length * .145f, height * .31f, glass);
        tile.Spill(x + length * .55f, y + height * .44f, .17f, glass, .18f);
    }

    private static void AddHullStructure(Tile tile, Banner banner, Hull hull, Color frame, Color metal, Color recess, Color paint)
    {
        if (hull == Hull.Rig) return;
        var stagger = banner switch
        {
            Banner.Freehold => .06f,
            Banner.Cinder => -.13f,
            Banner.Vesper => .12f,
            _ => 0
        };
        for (var side = -1; side <= 1; side += 2)
        {
            var offset = stagger * side;
            switch (hull)
            {
                case Hull.Miner:
                    tile.Polygon(frame,(.18f,side*.28f),(.90f,side*.42f),(.84f,side*.66f),(.38f,side*.56f));
                    tile.Polygon(metal,(.63f,side*.42f),(.93f,side*.44f),(.86f,side*.54f),(.65f,side*.54f));
                    tile.Plate(.53f, side * .47f - .027f, .17f, .054f, paint);
                    break;
                case Hull.Hauler:
                    tile.Plate(-.76f+offset, side * .41f - .13f, 1.34f, .26f, frame);
                    tile.Plate(-.69f+offset, side * .42f - .085f, 1.19f, .17f, recess);
                    for (var bay = 0; bay < 3; bay++)
                    {
                        var x = -.64f + offset + bay * .36f;
                        tile.Plate(x, side * .42f - .062f, .29f, .124f, metal);
                        tile.Plate(x + .015f, side * .42f - .043f, .047f, .086f, paint);
                    }
                    break;
                case Hull.Escort:
                    tile.Polygon(frame,(-.18f,side*.30f),(-.79f+offset,side*.72f),(-.82f+offset,side*.53f),(-.69f,side*.29f));
                    tile.Polygon(metal,(-.34f,side*.31f),(-.81f+offset,side*.64f),(-.72f+offset,side*.45f));
                    tile.Plate(.24f, side * .39f - .048f, .42f, .096f, recess);
                    tile.Plate(.43f, side * .39f - .022f, .25f, .044f, paint);
                    break;
                case Hull.Frigate:
                    tile.Polygon(frame,(-.68f+offset,side*.42f),(-.49f,side*.72f),(.28f,side*.79f),(.63f,side*.43f));
                    tile.Polygon(recess,(-.41f,side*.50f),(.30f,side*.54f),(.35f,side*.68f),(-.39f,side*.64f));
                    tile.Plate(-.30f, side * .59f - .036f, .52f, .072f, metal);
                    tile.Plate(.13f, side * .59f - .027f, .17f, .054f, paint);
                    break;
                case Hull.Capital:
                    for (var deck = 0; deck < 3; deck++)
                    {
                        var x = -.81f + offset + deck * .38f;
                        var y = side * (.57f + (deck == 1 ? .09f : 0f));
                        tile.Plate(x, y - .178f, .29f, .356f, frame);
                        tile.Plate(x + .039f, y - .114f, .21f, .228f, recess);
                        tile.Plate(x + .059f, y - .081f, .17f, .16f, metal);
                        tile.Plate(x + .071f, y - .032f, .026f, .064f, paint);
                    }
                    break;
            }
        }
    }

    private static Texture2D StationTile(GraphicsDevice device, Banner banner)
    {
        var tile = new Tile(384, (int)banner * 53 + 17, surfaceSheen: .31f, weathering: .73f);
        var color = Banners[Wrap((int)banner, Banners.Length)];
        var baseTint = Color.Lerp(new Color(43, 55, 72), color, .20f);
        var side = Color.Lerp(baseTint, color, .22f);
        var dark = new Color(25, 31, 44);
        switch (banner)
        {
            case Banner.Freehold:
                WorksiteBerth(tile, color, baseTint, side, dark);
                return tile.Upload(device);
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
        tile.Spill(0f,0f,.40f,color,.20f);           // reactor glow washing the hub deck
        tile.Plate(-.09f,-.09f,.18f,.18f,dark);
        tile.Plate(-.057f,-.057f,.114f,.114f,Ink.Text);
        for (var i = 0; i < 8; i++)
        {
            var angle = i * MathF.PI / 4f;
            var x = MathF.Cos(angle) * 0.67f;
            var y = MathF.Sin(angle) * 0.67f;
            tile.Spill(x,y,.085f,color,.30f);        // docking beacons light their own mounts
            tile.Plate(x - .045f,y - .019f,.09f,.038f,color);
        }
        return tile.Upload(device);
    }

    private static void WorksiteBerth(Tile tile, Color paint, Color hull, Color side, Color shadow)
    {
        var rail = Color.Lerp(side, new Color(174, 188, 192), .47f);
        var lamp = new Color(175, 232, 225);
        var deck = new Color(55, 71, 86);
        var aluminum = new Color(97, 108, 109);
        var coating = new Color(67, 83, 92);
        var oxide = new Color(104, 78, 58);
        var bayFloor = new Color(32, 49, 61);
        var keel = new Color(19, 30, 44);
        // The raised outer deck is open at the approach end. Its dark underside extends beyond the lit face.
        tile.Polygon(keel,(-.90f,-.54f),(-.63f,-.82f),(.50f,-.81f),(.85f,-.53f),(.88f,.45f),(.61f,.89f),
            (.24f,.94f),(.20f,.38f),(-.20f,.38f),(-.24f,.94f),(-.61f,.91f),(-.89f,.52f));
        tile.Polygon(hull,(-.89f,-.58f),(-.65f,-.85f),(.49f,-.84f),(.82f,-.59f),(.85f,.39f),(.58f,.84f),
            (.26f,.88f),(.22f,.31f),(-.22f,.31f),(-.26f,.88f),(-.60f,.86f),(-.88f,.45f));
        tile.Polygon(side,(-.88f,-.57f),(-.65f,-.85f),(.49f,-.84f),(.73f,-.66f),(.45f,-.74f),(-.61f,-.73f),(-.81f,-.51f));
        tile.Polygon(oxide,(-.87f,.21f),(-.81f,.38f),(-.56f,.76f),(-.30f,.80f),(-.29f,.86f),(-.59f,.85f),(-.87f,.44f));
        tile.Polygon(shadow,(.79f,-.42f),(.83f,-.37f),(.85f,.38f),(.58f,.83f),(.33f,.86f),(.31f,.81f),(.56f,.77f),(.79f,.38f));

        // A well, ramp and lit inner walls define the working berth without filling the open mouth.
        tile.Polygon(shadow,(-.38f,.04f),(.38f,.04f),(.38f,.66f),(.19f,.69f),(.16f,.43f),(-.16f,.43f),(-.19f,.69f),(-.38f,.66f));
        tile.Polygon(bayFloor,(-.27f,.11f),(.27f,.11f),(.18f,.43f),(-.18f,.43f));
        tile.Plate(-.20f,.19f,.40f,.031f,rail);
        for (var step = 0; step < 4; step++)
        {
            var y = .24f + step * .041f;
            tile.Plate(-.14f,y,.28f,.012f,keel);
        }

        for (var sign = -1f; sign <= 1f; sign += 2f)
        {
            var gantryX = sign * .43f;
            var railX = sign * .30f;
            var outerX = sign * .72f;
            tile.Polygon(deck,(sign*.41f,-.56f),(sign*.72f,-.53f),(sign*.76f,.34f),
                (sign*.55f,.71f),(sign*.42f,.72f),(sign*.49f,.19f));
            tile.Polygon(coating,(sign*.43f,-.53f),(sign*.65f,-.49f),(sign*.68f,.25f),
                (sign*.54f,.59f),(sign*.47f,.62f),(sign*.53f,.19f));
            tile.Plate(outerX - .036f,-.45f,.072f,.74f,keel);
            for (var rung = 0; rung < 6; rung++)
            {
                var y = -.41f + rung * .105f;
                tile.Polygon(side,(outerX-.028f,y),(outerX+.028f,y+.035f),(outerX+.028f,y+.066f),(outerX-.028f,y+.029f));
            }
            tile.Plate(gantryX - .052f,.28f,.104f,.53f,shadow);
            tile.Plate(gantryX - .034f,.31f,.068f,.43f,rail);
            tile.Plate(railX - .023f,.39f,.046f,.36f,deck);
            tile.Plate(railX - .014f,.43f,.028f,.22f,lamp);
            tile.Plate(gantryX - .075f,.71f,.15f,.106f,paint);
            tile.Plate(gantryX - .027f,.735f,.054f,.032f,lamp);
            tile.Spill(railX,.56f,.26f,lamp,.33f);
            tile.Spill(gantryX,.75f,.16f,paint,.22f);
        }

        // Retrofit radiator and separate armored access panels give the two service decks different construction.
        tile.Plate(-.649f,-.389f,.132f,.585f,aluminum);
        tile.Plate(-.634f,-.369f,.099f,.545f,keel);
        for (var slat = 0; slat < 12; slat++)
        {
            var y = -.344f + slat * .043f;
            tile.Polygon(coating,(-.627f,y),(-.548f,y+.009f),(-.548f,y+.026f),(-.627f,y+.017f));
        }
        for (var panel = 0; panel < 3; panel++)
        {
            var y = -.43f + panel * .215f;
            var x = .506f + panel * .027f;
            tile.Polygon(shadow,(x,y),(x+.129f,y+.021f),(x+.129f,y+.194f),(x+.016f,y+.180f));
            tile.Polygon(panel == 1 ? aluminum : rail,(x+.013f,y+.022f),(x+.114f,y+.037f),
                (x+.114f,y+.164f),(x+.027f,y+.156f));
            tile.Plate(x+.039f,y+.061f,.016f,.026f,keel);
            tile.Plate(x+.073f,y+.117f,.028f,.015f,oxide);
        }

        tile.Plate(-.55f,-.76f,1.10f,.15f,shadow);
        for (var bay = 0; bay < 10; bay++)
            tile.Plate(-.50f + bay * .104f,-.723f,.058f,.033f,bay % 3 == 2 ? paint : rail);
        // The upper machinery reads as an elevated hub, clear of the cargo aperture below it.
        tile.Ring(.373f,.373f,shadow,0,-.259f);
        tile.Ring(.341f,.341f,deck,0,-.318f);
        tile.Ring(.312f,.045f,rail,0,-.318f);
        tile.Ring(.224f,.224f,keel,0,-.318f);
        for (var mount = 0; mount < 8; mount++)
        {
            var angle = mount * MathF.PI / 4f + .20f;
            var x = MathF.Cos(angle) * .289f;
            var y = MathF.Sin(angle) * .289f - .318f;
            tile.Ring(.017f,.017f,shadow,x,y);
            tile.Ring(.008f,.008f,aluminum,x-.002f,y-.002f);
        }
        tile.Ring(.175f,.028f,paint,0,-.318f);
        tile.Ring(.143f,.143f,deck,0,-.318f);
        tile.Ring(.126f,.032f,coating,0,-.318f);
        tile.Plate(-.112f,-.371f,.224f,.106f,shadow);
        tile.Plate(-.068f,-.343f,.136f,.043f,lamp);
        tile.Spill(0,-.32f,.29f,lamp,.22f);
    }

    private static void ColonyBerth(Tile tile, Color charterGold)
    {
        var footing = new Color(26, 34, 43);
        var wall = new Color(80, 86, 89);
        var roof = new Color(114, 112, 96);
        var grate = new Color(51, 66, 77);
        var strip = new Color(161, 173, 160);
        var guide = new Color(171, 232, 220);

        // A recessed loading deck behind a raised gatehouse. The dark wall and projecting roof share no edge.
        tile.Polygon(footing,(-.59f,-.64f),(.53f,-.65f),(.67f,-.32f),(.59f,.27f),(.24f,.73f),(-.25f,.73f),(-.63f,.24f));
        tile.Polygon(wall,(-.55f,-.56f),(.48f,-.57f),(.42f,.21f),(.23f,.66f),(-.23f,.66f),(-.51f,.22f));
        tile.Polygon(footing,(-.40f,-.40f),(.42f,-.40f),(.24f,.63f),(-.22f,.63f));
        tile.Polygon(grate,(-.31f,.01f),(.31f,.01f),(.20f,.62f),(-.19f,.62f));
        for (var track = 0; track < 8; track++)
        {
            var y = -.02f + track * .084f;
            var halfSpan = .25f - track * .011f;
            tile.Plate(-halfSpan,y,halfSpan * 2,.025f,footing);
        }
        // Container stacks and a service airlock establish the scale of the loading deck.
        var container = new Color(135, 109, 75);
        for (var stack = 0; stack < 3; stack++)
        {
            var x = -.25f + stack * .018f;
            var y = .06f + stack * .13f;
            tile.Polygon(footing,(x,y),(x+.115f,y),(x+.132f,y+.085f),(x+.098f,y+.108f),(x+.017f,y+.100f));
            tile.Plate(x+.009f,y+.006f,.102f,.072f,stack == 1 ? wall : container);
            tile.Plate(x+.024f,y+.017f,.020f,.046f,footing);
            tile.Plate(x+.079f,y+.017f,.012f,.046f,footing);
        }
        tile.Polygon(wall,(.121f,-.132f),(.278f,-.136f),(.251f,.192f),(.146f,.206f));
        tile.Polygon(footing,(.140f,-.111f),(.252f,-.107f),(.229f,.142f),(.155f,.153f));
        tile.Plate(.170f,-.042f,.048f,.128f,strip);
        tile.Plate(.168f,.041f,.051f,.018f,guide);
        for (var inset = 0; inset < 5; inset++)
        {
            var y = .19f + inset * .083f;
            tile.Plate(.087f - inset * .006f,y,.024f,.027f,guide);
        }

        for (var side = -1f; side <= 1f; side += 2f)
        {
            // Three separate chords leave the structure open to the sky between the connecting braces.
            tile.Polygon(wall,(side*.30f,-.53f),(side*.91f,-.01f),(side*.90f,.08f),(side*.29f,-.42f));
            tile.Polygon(wall,(side*.37f,.27f),(side*.89f,.18f),(side*.89f,.27f),(side*.32f,.37f));
            tile.Polygon(grate,(side*.66f,.03f),(side*.74f,-.16f),(side*.79f,-.13f),(side*.72f,.23f),(side*.65f,.25f));
            tile.Polygon(footing,(side*.75f,-.24f),(side*.92f,-.13f),(side*.95f,.33f),(side*.84f,.59f),
                (side*.71f,.55f),(side*.74f,.23f));
            tile.Polygon(roof,(side*.74f,-.26f),(side*.87f,-.15f),(side*.89f,.32f),(side*.80f,.51f),
                (side*.71f,.46f),(side*.77f,.23f));
            tile.Polygon(grate,(side*.79f,-.12f),(side*.84f,-.09f),(side*.85f,.32f),(side*.81f,.40f),(side*.76f,.38f));
            tile.Plate(side*.81f-.04f,.10f,.08f,.057f,charterGold);

            tile.Polygon(footing,(side*.39f,.03f),(side*.52f,.09f),(side*.51f,.63f),(side*.37f,.94f),
                (side*.19f,.83f),(side*.24f,.28f));
            tile.Polygon(roof,(side*.35f,.02f),(side*.45f,.08f),(side*.45f,.60f),(side*.34f,.84f),
                (side*.22f,.78f),(side*.25f,.31f));
            tile.Polygon(grate,(side*.33f,.19f),(side*.40f,.20f),(side*.40f,.57f),(side*.32f,.76f),
                (side*.27f,.73f),(side*.31f,.35f));
            tile.Plate(side*.29f-.023f,.51f,.046f,.17f,guide);
            tile.Spill(side*.24f,.61f,.28f,guide,.32f);
        }

        tile.Polygon(footing,(-.49f,-.35f),(-.38f,-.02f),(.40f,-.02f),(.51f,-.34f),(.42f,-.50f),(-.41f,-.52f));
        tile.Polygon(wall,(-.50f,-.43f),(-.40f,-.17f),(.40f,-.17f),(.51f,-.41f),(.43f,-.59f),(-.46f,-.62f));
        tile.Polygon(roof,(-.49f,-.45f),(-.39f,-.75f),(.27f,-.83f),(.49f,-.62f),(.49f,-.43f),(.38f,-.31f),(-.39f,-.31f));
        tile.Polygon(grate,(-.33f,-.61f),(.26f,-.70f),(.39f,-.57f),(.32f,-.43f),(-.35f,-.43f));
        tile.Plate(-.26f,-.555f,.53f,.048f,strip);
        tile.Plate(-.34f,-.284f,.68f,.063f,footing);
        for (var lamp = 0; lamp < 5; lamp++)
            tile.Plate(-.256f + lamp * .109f,-.270f,.071f,.025f,guide);
        tile.Spill(0,-.23f,.36f,guide,.18f);
    }

    private static Texture2D FacilityTile(GraphicsDevice device, Banner frame, Facility facility)
    {
        var tile = new Tile(112, 900 + (int)frame * 17 + (int)facility, surfaceSheen: .24f, weathering: .44f);
        var tint = Banners[(int)frame];
        var steel = Ink.Mix(new Color(60, 77, 92), tint, .28f);
        var dark = new Color(18, 28, 42);
        var rail = Ink.Mix(steel, new Color(161, 181, 186), .42f);
        var marker = Ink.Mix(tint, Ink.Text, .43f);
        // Every facility carries the original frame's joint, even after a different banner takes ownership.
        switch (frame)
        {
            case Banner.Meridian:
                tile.Plate(-.94f, -.19f, .93f, .38f, steel);
                tile.Plate(-.89f, -.09f, .21f, .18f, dark);
                tile.Plate(-.61f, -.024f, .45f, .048f, rail);
                break;
            case Banner.Cinder:
                tile.Polygon(steel, (-.94f,-.29f), (-.13f,-.13f), (.04f,0), (-.13f,.13f), (-.94f,.29f), (-.76f,0));
                tile.Polygon(rail, (-.80f,-.19f), (-.35f,-.10f), (-.67f,-.10f));
                break;
            case Banner.Vesper:
                tile.Polygon(steel, (-.88f,-.35f), (-.56f,-.28f), (-.14f,-.11f), (.01f,0), (-.14f,.11f),
                    (-.56f,.28f), (-.88f,.35f), (-.59f,.15f), (-.43f,0), (-.59f,-.15f));
                tile.Plate(-.59f,-.029f,.42f,.058f,rail);
                break;
            default:
                tile.Plate(-.90f,-.20f,.83f,.13f,steel);
                tile.Plate(-.90f,.07f,.83f,.13f,steel);
                tile.Plate(-.58f,-.14f,.13f,.28f,rail);
                break;
        }
        switch (facility)
        {
            case Facility.Exchange:
                tile.Polygon(steel,(-.28f,-.52f),(-.17f,-.62f),(.14f,-.62f),(.20f,.63f),(-.19f,.63f),(-.28f,.54f));
                tile.Plate(-.19f,-.45f,.22f,.90f,dark);
                for (var i = 0; i < 6; i++) tile.Plate(-.145f,-.39f + i * .15f,.12f,.053f,rail);
                for (var side = -1; side <= 1; side += 2)
                {
                    var y = side * .43f;
                    tile.Polygon(steel,(.04f,y-.14f),(.56f,y-.14f),(.69f,y-.075f),(.69f,y+.075f),(.56f,y+.14f),(.04f,y+.14f));
                    tile.Plate(.09f,y-.047f,.53f,.094f,dark);
                    tile.Plate(.23f,y-.036f,.22f,.066f,rail);
                    tile.Plate(.56f,y-.082f,.084f,.164f,marker);
                }
                break;
            case Facility.Refinery:
                tile.Polygon(steel,(-.40f,-.57f),(.36f,-.57f),(.68f,-.37f),(.54f,.40f),(.30f,.57f),(-.40f,.57f));
                tile.Ring(.25f,.22f,dark,.21f,-.28f);
                tile.Ring(.25f,.22f,dark,.21f,.28f);
                tile.Ring(.16f,.042f,marker,.21f,-.28f);
                tile.Ring(.16f,.042f,marker,.21f,.28f);
                tile.Plate(-.325f,-.43f,.25f,.86f,rail);
                for (var pipe = 0; pipe < 4; pipe++) tile.Plate(-.294f,-.35f + pipe * .21f,.186f,.069f,dark);
                tile.Spill(.21f,-.28f,.24f,marker,.17f);
                tile.Spill(.21f,.28f,.24f,marker,.17f);
                break;
            case Facility.Depot:
                for (var row = -1; row <= 1; row++)
                {
                    var y = row * .40f - .17f;
                    tile.Plate(-.38f,y,.99f,.34f,steel);
                    tile.Plate(-.27f,y+.065f,.68f,.21f,dark);
                    tile.Plate(-.24f,y+.080f,.52f,.12f,rail);
                    for (var seam = 0; seam < 3; seam++) tile.Plate(-.08f + seam * .13f,y+.080f,.030f,.12f,steel);
                    tile.Plate(.37f,y+.072f,.16f,.19f,marker);
                }
                break;
            case Facility.Shipyard:
                tile.Plate(-.40f,-.68f,.28f,1.36f,steel);
                tile.Plate(-.22f,-.68f,.89f,.19f,steel);
                tile.Plate(-.22f,.49f,.89f,.19f,steel);
                tile.Plate(.55f,-.65f,.19f,.30f,marker);
                tile.Plate(.55f,.35f,.19f,.30f,marker);
                tile.Plate(-.34f,-.49f,.14f,.98f,dark);
                tile.Plate(-.09f,-.623f,.65f,.063f,rail);
                tile.Plate(-.09f,.551f,.65f,.063f,rail);
                break;
            case Facility.Battery:
                tile.Polygon(steel,(-.48f,-.46f),(.22f,-.49f),(.56f,0),(.22f,.49f),(-.48f,.46f));
                tile.Ring(.24f,.23f,dark,.15f,0);
                tile.Plate(.17f,-.14f,.61f,.096f,marker);
                tile.Plate(.17f,.045f,.61f,.096f,marker);
                tile.Polygon(rail,(-.26f,-.21f),(.14f,-.21f),(.37f,0),(.14f,.21f),(-.26f,.21f));
                tile.Plate(-.16f,-.088f,.26f,.176f,dark);
                break;
            case Facility.Relay:
                tile.Polygon(steel,(-.52f,-.47f),(-.06f,-.50f),(.39f,0),(-.06f,.50f),(-.52f,.47f));
                tile.Plate(-.06f,-.057f,.83f,.11f,marker);
                tile.Ring(.32f,.068f,marker,.45f,0);
                tile.Ring(.22f,.031f,rail,.45f,0);
                tile.Ring(.07f,.07f,marker,.45f,0);
                tile.Plate(-.41f,-.25f,.158f,.50f,dark);
                tile.Plate(-.38f,-.074f,.098f,.148f,rail);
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
            var grain = .88f + .24f * Fractal(px * 9f + index * 5.3f, py * 9f, seed + 19, 3);
            var lit = new Lin(Lin.Decode(bodyR + (193f - bodyR) * sun), Lin.Decode(bodyG + (171f - bodyG) * sun),
                Lin.Decode(bodyB + (151f - bodyB) * sun));
            lit *= (.62f + .38f * wrap) * grain * floor;

            var vein = Smooth((Fractal(py * 2.6f + index * 7, px * 8.5f, seed + 23) - .60f) / .12f);
            if (vein > 0f)
            {
                lit = Lin.Mix(lit, toneLin * (.45f + .8f * wrap), vein * .5f);
                lit += toneLin * (vein * diffuse * diffuse * .18f); // crystalline glint on sun-facing ore
            }
            lit *= 1f - .26f * (1f - Smooth(gap / .16f));      // creases between facets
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

    private static Texture2D HomeStationTile(GraphicsDevice device)
    {
        var tile = new Tile(HomeStationSize, 0x51A7, surfaceSheen: .30f, weathering: .50f);
        var gold = Banners[(int)Banner.Freehold];
        var baseTint = Color.Lerp(new Color(38, 52, 70), gold, .22f);
        var side = Color.Lerp(baseTint, gold, .26f);
        var dark = new Color(18, 26, 40);
        var voidInk = new Color(10, 16, 27);
        var steel = Color.Lerp(baseTint, new Color(170, 190, 200), .48f);
        var coating = Color.Lerp(side, dark, .30f);
        var ceramic = Color.Lerp(steel, new Color(232, 228, 212), .58f);
        var lamp = new Color(170, 231, 228);
        var furnace = new Color(255, 164, 82);
        var hot = new Color(255, 232, 184);
        var redBeacon = new Color(255, 114, 88);
        var blueBeacon = new Color(112, 202, 240);

        void Oriented(float cx, float cy, float angle, float halfLen, float halfWid, Color tint)
        {
            var ux = MathF.Cos(angle);
            var uy = MathF.Sin(angle);
            var tx = -uy;
            var ty = ux;
            tile.Polygon(tint,
                (cx + ux * halfLen - tx * halfWid, cy + uy * halfLen - ty * halfWid),
                (cx + ux * halfLen + tx * halfWid, cy + uy * halfLen + ty * halfWid),
                (cx - ux * halfLen + tx * halfWid, cy - uy * halfLen + ty * halfWid),
                (cx - ux * halfLen - tx * halfWid, cy - uy * halfLen - ty * halfWid));
        }
        void Slab(float radius, float angle, float halfRad, float halfTan, Color tint) =>
            Oriented(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius, angle, halfRad, halfTan, tint);
        void Beam(float angle, float r0, float r1, float halfWidth, Color tint)
        {
            var ux = MathF.Cos(angle);
            var uy = MathF.Sin(angle);
            var tx = -uy;
            var ty = ux;
            tile.Polygon(tint,
                (ux * r0 + tx * halfWidth, uy * r0 + ty * halfWidth),
                (ux * r1 + tx * halfWidth, uy * r1 + ty * halfWidth),
                (ux * r1 - tx * halfWidth, uy * r1 - ty * halfWidth),
                (ux * r0 - tx * halfWidth, uy * r0 - ty * halfWidth));
        }

        // Structural trusses: four broad diagonal arms and four narrow cardinal ribs.
        for (var i = 0; i < 4; i++)
        {
            var angle = MathF.PI * .25f + i * MathF.PI * .5f;
            Beam(angle, .275f, .855f, .056f, dark);
            Beam(angle, .30f, .84f, .028f, coating);
            Slab(.48f, angle, .020f, .068f, steel);
            Slab(.69f, angle, .018f, .058f, steel);
        }
        for (var i = 0; i < 4; i++)
        {
            var angle = i * MathF.PI * .5f;
            Beam(angle, .30f, .82f, .024f, dark);
        }

        // Slipway gantry bridges span the annulus fore and aft, with braced rails and travelling trolleys.
        for (var sign = -1; sign <= 1; sign += 2)
        {
            var gy = sign * .675f;
            tile.Plate(-.60f, gy - .058f, 1.20f, .116f, voidInk);
            tile.Plate(-.57f, gy - .040f, 1.14f, .080f, coating);
            tile.Plate(-.545f, gy - .018f, 1.09f, .036f, steel);
            tile.Plate(-.52f, gy - .006f, 1.04f, .012f, dark);
            for (var strut = 0; strut < 13; strut++)
            {
                var x = -.515f + strut * .086f;
                tile.Polygon(dark, (x, gy - .052f), (x + .022f, gy - .052f), (x + .046f, gy + .052f), (x + .024f, gy + .052f));
            }
            var trolleyX = sign < 0 ? -.27f : .25f;
            tile.Plate(trolleyX - .07f, gy - .095f, .14f, .19f, voidInk);
            tile.Plate(trolleyX - .052f, gy - .074f, .104f, .148f, steel);
            tile.Plate(trolleyX - .024f, gy - .040f, .048f, .080f, gold);
            tile.Ring(.015f, .015f, lamp, trolleyX, gy);
            tile.Plate(trolleyX - .085f, gy - .060f, .024f, .12f, dark);
            tile.Plate(trolleyX + .061f, gy - .060f, .024f, .12f, dark);
        }

        // Outer docking ring.
        tile.Ring(.945f, .125f, voidInk);
        tile.Ring(.922f, .092f, baseTint);
        for (var seam = 0; seam < 24; seam++)
            Slab(.872f, seam * MathF.Tau / 24f, .049f, .006f, voidInk);
        tile.Ring(.886f, .018f, side);
        tile.Ring(.838f, .014f, steel);

        // Primary docking clamps with jaw fingers.
        for (var i = 0; i < 4; i++)
        {
            var angle = i * MathF.PI * .5f;
            Slab(.878f, angle, .098f, .094f, voidInk);
            Slab(.888f, angle, .072f, .068f, coating);
            Slab(.902f, angle, .040f, .044f, steel);
            var px = MathF.Cos(angle);
            var py = MathF.Sin(angle);
            var tx = -py;
            var ty = px;
            Oriented(px * .822f + tx * .060f, py * .822f + ty * .060f, angle, .048f, .022f, steel);
            Oriented(px * .822f - tx * .060f, py * .822f - ty * .060f, angle, .048f, .022f, steel);
            tile.Ring(.014f, .014f, i % 2 == 0 ? lamp : gold, px * .915f, py * .915f);
        }

        // Traffic beacons around the outer ring.
        for (var i = 0; i < 12; i++)
        {
            var angle = (i + .5f) * MathF.Tau / 12f;
            var px = MathF.Cos(angle);
            var py = MathF.Sin(angle);
            Slab(.910f, angle, .017f, .029f, voidInk);
            var beacon = (i % 4) switch
            {
                0 => gold, 1 => lamp, 2 => blueBeacon, _ => redBeacon
            };
            tile.Ring(.011f, .011f, beacon, px * .912f, py * .912f);
        }

        // Inner furnace ring with glowing window slits and a pressure lip.
        tile.Ring(.572f, .140f, dark);
        tile.Ring(.548f, .104f, baseTint);
        tile.Ring(.546f, .016f, side);
        for (var i = 0; i < 12; i++)
        {
            var angle = i * MathF.Tau / 12f + .10f;
            Slab(.502f, angle, .020f, .050f, i % 3 == 0 ? hot : furnace);
        }
        tile.Ring(.463f, .020f, voidInk);
        tile.Ring(.451f, .016f, steel);

        // Hub: stepped ceramic cap, reactor cross slit and bolt ring.
        tile.Ring(.365f, .365f, voidInk);
        tile.Ring(.337f, .337f, baseTint);
        tile.Ring(.286f, .042f, steel);
        tile.Ring(.246f, .246f, dark);
        tile.Ring(.198f, .198f, coating);
        tile.Polygon(steel,
            (MathF.Cos(.3927f) * .178f, MathF.Sin(.3927f) * .178f),
            (MathF.Cos(1.1781f) * .178f, MathF.Sin(1.1781f) * .178f),
            (MathF.Cos(1.9635f) * .178f, MathF.Sin(1.9635f) * .178f),
            (MathF.Cos(2.7489f) * .178f, MathF.Sin(2.7489f) * .178f),
            (MathF.Cos(3.5343f) * .178f, MathF.Sin(3.5343f) * .178f),
            (MathF.Cos(4.3197f) * .178f, MathF.Sin(4.3197f) * .178f),
            (MathF.Cos(5.1051f) * .178f, MathF.Sin(5.1051f) * .178f),
            (MathF.Cos(5.8905f) * .178f, MathF.Sin(5.8905f) * .178f));
        tile.Ring(.132f, .132f, ceramic);
        tile.Ring(.108f, .108f, dark);
        tile.Plate(-.094f, -.012f, .188f, .024f, hot);
        tile.Plate(-.012f, -.094f, .024f, .188f, hot);
        tile.Ring(.052f, .052f, hot);
        tile.Ring(.034f, .034f, lamp);
        for (var bolt = 0; bolt < 8; bolt++)
        {
            var angle = bolt * MathF.Tau / 8f + .20f;
            var bx = MathF.Cos(angle) * .222f;
            var by = MathF.Sin(angle) * .222f;
            tile.Ring(.012f, .012f, voidInk, bx, by);
            tile.Ring(.006f, .006f, steel, bx, by);
        }

        // Emissive bounce lights the clamps, gantries and hub without widening the silhouette.
        tile.Spill(0f, 0f, .66f, furnace, .30f);
        tile.Spill(0f, 0f, .44f, hot, .20f);
        tile.Spill(0f, 0f, .34f, lamp, .16f);
        for (var sign = -1; sign <= 1; sign += 2)
        {
            var gy = sign * .675f;
            var trolleyX = sign < 0 ? -.27f : .25f;
            tile.Spill(trolleyX, gy, .20f, lamp, .30f);
            tile.Spill(trolleyX, gy, .14f, gold, .16f);
        }
        for (var i = 0; i < 4; i++)
        {
            var angle = i * MathF.PI * .5f;
            tile.Spill(MathF.Cos(angle) * .915f, MathF.Sin(angle) * .915f, .18f, i % 2 == 0 ? lamp : gold, .28f);
        }
        for (var i = 0; i < 12; i++)
        {
            var angle = (i + .5f) * MathF.Tau / 12f;
            var beacon = (i % 4) switch { 0 => gold, 1 => lamp, 2 => blueBeacon, _ => redBeacon };
            tile.Spill(MathF.Cos(angle) * .912f, MathF.Sin(angle) * .912f, .13f, beacon, .24f);
        }
        return tile.Upload(device);
    }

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

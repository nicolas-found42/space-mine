using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class Procedural
{
    private readonly record struct ModelKey(Banner Banner, ShipAssembly Assembly, Paint Hull, Finish Finish,
        ShipAssembly.Section Sections = ShipAssembly.Section.All);
    private readonly record struct HulkKey(Banner Banner, Hull Donor, HullSection Slot, Paint Hull, Finish Finish);
    private readonly Dictionary<HulkKey, (Texture2D Image, Vector2 Center)> hulks = [];
    private readonly Dictionary<ModelKey, Texture2D> assembled = [];
    private readonly HashSet<ModelKey> inView = [];
    private readonly Dictionary<(Hull, HullSection), (Texture2D Image, Rectangle Bounds)> parts = [];

    public Texture2D Model(Ship ship) => Model(ship.Banner, ship.Hull, ship.Fit, ship.Severed);

    // A hull drawn without the sections torn off it.
    public Texture2D Model(Banner banner, Hull chassis, in Fitting fit, byte severed = 0)
    {
        var paint = fit.Paintwork;
        if (fit.Frame.Sections == default && severed == 0) return PaintedHull(banner, chassis, paint);
        var recipe = ShipAssembly.Resolve(chassis, fit.Frame.Sections);
        var sections = ShipAssembly.Section.All;
        for (var slot = 0; slot < Campaign.SectionCount; slot++)
            if ((severed & (1 << slot)) != 0) sections &= ~Layer((HullSection)slot);
        var key = new ModelKey(banner, recipe, paint.Hull, paint.Finish, sections);
        inView.Add(key);
        if (!assembled.TryGetValue(key, out var model))
            assembled.Add(key, model = Assemble(banner, recipe, paint, sections));
        return model;
    }

    private static ShipAssembly.Section Layer(HullSection slot) => slot switch
    {
        HullSection.Port => ShipAssembly.Section.Port,
        HullSection.Starboard => ShipAssembly.Section.Starboard,
        HullSection.Keel => ShipAssembly.Section.Keel,
        HullSection.Engines => ShipAssembly.Section.Engines,
        HullSection.Bridge => ShipAssembly.Section.Bridge,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    private static Hull Donor(ShipAssembly recipe, HullSection slot) => slot switch
    {
        HullSection.Port => recipe.Port,
        HullSection.Starboard => recipe.Starboard,
        HullSection.Engines => recipe.Engines,
        HullSection.Bridge => recipe.Bridge,
        _ => recipe.Keel
    };

    // One torn-away section in its owner's paint, unlit: windows dark and plating dimmed. Center is the
    // section's centre of area in canvas fractions from the middle, X toward the prow and Y toward starboard.
    public (Texture2D Image, Vector2 Center) SectionHulk(Banner banner, Hull chassis, in Fitting fit, HullSection slot)
    {
        var paint = fit.Paintwork;
        var donor = Donor(ShipAssembly.Resolve(chassis, fit.Frame.Sections), slot);
        var key = new HulkKey(banner, donor, slot, paint.Hull, paint.Finish);
        if (hulks.TryGetValue(key, out var cached)) return cached;
        const int size = EngineeringTextureSize;
        var pixels = new Color[size * size];
        ShipAssembly.Stock(donor).Compose(banner, Sheet, pixels, Layer(slot));
        if (Enamelled(banner, paint)) ApplyEnamel(pixels, Pigment(paint.Hull, Banners[(int)banner]), paint);
        double sumX = 0, sumY = 0, weight = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            if (p.A == 0) continue;
            sumX += i % size * (double)p.A;
            sumY += i / size * (double)p.A;
            weight += p.A;
            var dim = p.ToVector3();
            var value = MathF.Max(dim.X, MathF.Max(dim.Y, dim.Z));
            // Hot glass and lamps go out with the power; the plating keeps its paint under a dull scorch.
            dim = value > .82f ? dim * .38f : dim * .74f;
            pixels[i] = new Color(new Vector4(dim, p.A / 255f));
        }
        var center = weight > 0 ? new Vector2((float)(sumX / weight) / size - .5f, (float)(sumY / weight) / size - .5f) : Vector2.Zero;
        return hulks[key] = (Commit(device, size, size, pixels), center);
    }

    // Retire between batches only. Keep the whole visible fleet even on crowded frames.
    public void BeginModels()
    {
        if (assembled.Count > 24 && assembled.Count > inView.Count)
            foreach (var key in assembled.Keys)
            {
                if (inView.Contains(key)) continue;
                assembled.Remove(key, out var model);
                shipRims.Remove(model!, out var rim);
                rim?.Dispose();
                model!.Dispose();
            }
        inView.Clear();
    }

    public (Texture2D Image, Rectangle Bounds) SectionModel(Hull donor, HullSection slot)
    {
        if (parts.TryGetValue((donor, slot), out var cached)) return cached;
        var layer = Layer(slot);
        const int size = EngineeringTextureSize;
        var pixels = new Color[size * size];
        ShipAssembly.Stock(donor).Compose(Banner.Freehold, Sheet, pixels, layer);
        int left = size, top = size, right = 0, bottom = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].A < 16) continue;
            left = Math.Min(left, i % size);
            right = Math.Max(right, i % size);
            top = Math.Min(top, i / size);
            bottom = Math.Max(bottom, i / size);
        }
        if (right < left || bottom < top) throw new InvalidDataException($"Missing {donor} {slot}.");
        return parts[(donor, slot)] = (Commit(device, size, size, pixels), new(left, top, right - left + 1, bottom - top + 1));
    }
}

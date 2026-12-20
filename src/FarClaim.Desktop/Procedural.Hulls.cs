using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class Procedural
{
    private readonly Dictionary<Texture2D, DirectionalRim> shipRims = [];
    private readonly Dictionary<string, ModelSheet> sheets = [];

    public DirectionalRim HullRim(Texture2D hull) => shipRims[hull];

    private ModelSheet Sheet(string name)
    {
        if (!sheets.TryGetValue(name, out var sheet))
            sheets[name] = sheet = new ModelSheet(device, name, name switch
            {
                "Ports" => HomeStationSize,
                "Outposts" => 512,
                "Facilities" or "Hardware" => 192,
                _ => EngineeringTextureSize
            });
        return sheet;
    }

    private readonly Texture2D?[] hardware = new Texture2D?[9];

    internal Texture2D Hardpoint(Module module)
    {
        var cell = module switch
        {
            Module.Coilgun => 0, Module.ArcLance => 1, Module.Scattergun => 2,
            Module.PrismDriver => 3, Module.StasisOrb => 4, Module.ShieldLeech => 5,
            Module.SplitBeam => 7, Module.DeepBeam => 8,
            // Data packs define stats without artwork. Share the starter emitter
            // with registered beams while keeping the fitted module's own ID.
            _ when Fitting.Fits(Slot.Beam, module) => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(module))
        };
        if (hardware[cell] is { } model) return model;
        return hardware[cell] = Commit(device, Sheet("Hardware").Size, Sheet("Hardware").Size, HardwarePixels(cell));
    }

    private readonly Dictionary<(int Cell, Banner Banner, Paint Hull, Finish Finish), Texture2D> enamelledHardware = [];

    // Hardware wears the hull's enamel so the receiver and cowl stripes match the plating they sit in.
    internal Texture2D Hardpoint(Module module, Banner banner, Livery paint)
    {
        var plain = Hardpoint(module);
        if (!Enamelled(banner, paint)) return plain;
        var cell = Array.IndexOf(hardware, plain);
        var key = (cell, banner, paint.Hull, paint.Finish);
        if (enamelledHardware.TryGetValue(key, out var model)) return model;
        var pixels = HardwarePixels(cell);
        ApplyEnamel(pixels, Pigment(paint.Hull, Banners[(int)banner]), paint);
        return enamelledHardware[key] = Commit(device, Sheet("Hardware").Size, Sheet("Hardware").Size, pixels);
    }

    private Color[] HardwarePixels(int cell)
    {
        var sheet = Sheet("Hardware");
        var pixels = new Color[sheet.Size * sheet.Size];
        sheet.Overlay(pixels, cell);
        return pixels;
    }

    private Texture2D ShipTile(Banner banner, Hull hull, Livery scheme = default) =>
        Assemble(banner, ShipAssembly.Stock(hull), scheme);

    private bool Enamelled(Banner banner, Livery paint) => profiles[(int)banner] != null || banner != Banner.Freehold ||
        Ink.ColorblindMode != 0 || paint.Hull != Paint.Factory || paint.Finish != Finish.Satin;

    private Texture2D Assemble(Banner banner, ShipAssembly recipe, Livery paint,
        ShipAssembly.Section sections = ShipAssembly.Section.All)
    {
        var pixels = new Color[EngineeringTextureSize * EngineeringTextureSize];
        recipe.Compose(banner, Sheet, pixels, sections);
        if (Enamelled(banner, paint))
            ApplyEnamel(pixels, Pigment(paint.Hull, Banners[(int)banner]), paint);

        // Commit uses its input as scratch space for mip levels. Keep the final silhouette first.
        var opacity = Array.ConvertAll(pixels, c => c.A);
        var model = Commit(device, EngineeringTextureSize, EngineeringTextureSize, pixels);
        shipRims.Add(model, new(EngineeringTextureSize, opacity));
        return model;
    }

    private (Banner Builder, ShipAssembly Recipe, Livery Paint, Texture2D Model)? preview;

    // One borrowed texture. Swap between frames and release the previous draft, including light masks.
    internal Texture2D Preview(Banner builder, ShipAssembly recipe, Livery paint = default)
    {
        if (preview is { } old && old.Builder == builder && old.Recipe == recipe && old.Paint == paint)
            return old.Model;
        var model = Assemble(builder, recipe, paint);
        if (preview is { } previous)
        {
            shipRims.Remove(previous.Model, out var rim);
            rim?.Dispose();
            previous.Model.Dispose();
        }
        preview = (builder, recipe, paint, model);
        return model;
    }

    private Texture2D FacilityTile(Banner banner, Facility facility) =>
        PortTile((int)facility, banner, "Facilities");

    private Texture2D PortTile(int cell, Banner banner, string name = "Ports")
    {
        var sheet = Sheet(name);
        var pixels = new Color[sheet.Size * sheet.Size];
        sheet.Overlay(pixels, cell);
        if (profiles[(int)banner] != null || banner != Banner.Freehold || Ink.ColorblindMode != 0)
            ApplyEnamel(pixels, Banners[(int)banner], default);
        return Commit(device, sheet.Size, sheet.Size, pixels);
    }

    internal Texture2D ArchitecturePreview(FactionFocus focus) => PortTile((int)focus, Banner.Freehold);

    private static void ApplyEnamel(Color[] pixels, Color pigment, Livery paint)
    {
        // The registry enamel is saturated orange. Keep reflected light, glass and hot windows.
        var dye = pigment.ToVector3();
        var custom = paint.Hull != Paint.Factory;
        for (var i = 0; i < pixels.Length; ++i)
        {
            var p = pixels[i];
            if (p.A == 0) continue;
            var rgb = p.ToVector3();
            var mask = Math.Clamp((p.R - p.G - 6f) / 30, 0, 1) * Math.Clamp((p.R - p.B) / 45f, 0, 1);
            var value = Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z));
            if (custom && value < .91f) rgb = Vector3.Lerp(rgb, dye * value, .38f);
            rgb = Vector3.Lerp(rgb, dye * value, mask);
            rgb *= paint.Finish switch
            {
                Finish.Matte => .79f,
                Finish.Metallic => .84f + value * .56f,
                _ => 1f
            };
            pixels[i] = new Color(new Vector4(rgb, p.A / 255f));
        }
    }

    private FactionFocus Architecture(Banner banner) => profiles[(int)banner]?.Focus ?? banner switch
    {
        Banner.Cinder => FactionFocus.Military,
        Banner.Meridian => FactionFocus.Industry,
        Banner.Vesper => FactionFocus.Diplomacy,
        _ => FactionFocus.Trading
    };

    private Texture2D StationTile(Banner banner) => PortTile((int)Architecture(banner), banner);

    private Texture2D OutpostTile(Banner banner, PortFrame frame)
    {
        var focus = profiles[(int)banner]?.Focus ?? frame switch
        {
            PortFrame.Quay => FactionFocus.Trading,
            PortFrame.Foundry => FactionFocus.Industry,
            PortFrame.Array => FactionFocus.Diplomacy,
            _ => FactionFocus.Mining
        };
        return PortTile((int)focus, banner, "Outposts");
    }

    internal Vector2 FrameSocket(Ship ship, int side, float station)
    {
        var rim = HullRim(Model(ship));
        var x = station * .4f;
        var y = rim.DriveEdge(x, alongHull: false, positive: side > 0);
        return new(x, y - side * .018f);
    }
}

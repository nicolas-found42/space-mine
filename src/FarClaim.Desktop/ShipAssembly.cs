using System.Text.Json;
using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

// A visual recipe, independent of costs, equipment, and the existing player-built grid.
// Each slot refers to its donor by stable hull name. Atlas positions never enter the recipe.
internal readonly record struct ShipAssembly(Hull Keel, Hull Port, Hull Starboard, Hull Engines, Hull Bridge)
{
    public static ShipAssembly Stock(Hull hull) => new(hull, hull, hull, hull, hull);

    public static ShipAssembly Resolve(Hull chassis, HullSections parts) => new(
        parts.Keel ?? chassis, parts.Port ?? chassis, parts.Starboard ?? chassis,
        parts.Engines ?? chassis, parts.Bridge ?? chassis);

    // Guns and Tools are the across-keel offsets of the bank mounts cast into the keel, in the same units.
    private sealed record Part(int Cell, float Aft, float Span, float Tool, float Gun, float[] Guns, float[] Tools);
    private static readonly Dictionary<Hull, Part> Parts = LoadParts();

    private static Dictionary<Hull, Part> LoadParts()
    {
        using var file = typeof(ShipAssembly).Assembly.GetManifestResourceStream("FarClaim.Desktop.Assets.ShipParts.json")
            ?? throw new InvalidDataException("Missing ship part manifest.");
        var parts = JsonSerializer.Deserialize<Dictionary<Hull, Part>>(file) ?? [];
        var cells = new HashSet<int>();
        foreach (var hull in Catalog.Hulls)
            if (!parts.TryGetValue(hull, out var part) || part.Cell is < 0 or >= 9 || !cells.Add(part.Cell)
                || part.Tool is <= 0 or >= 50 || Math.Abs(part.Gun) >= 50
                || part.Aft is <= -50 or >= 0 || part.Span is <= 0 or >= 50
                || part.Guns?.Length != Catalog.Mounts(hull).Guns || part.Tools?.Length != Catalog.Mounts(hull).Cutters
                || part.Guns.Concat(part.Tools).Any(y => Math.Abs(y) >= 30))
                throw new InvalidDataException($"Invalid ship part registration for {hull}.");
        return parts;
    }

    public (Vector2 Tool, Vector2 Gun) Hardpoints()
    {
        var keel = Parts[Keel];
        return (new(keel.Tool * .01f, 0), new(keel.Gun * .01f, 0));
    }

    // Across-keel offsets of the keel's gun and cutter wells, as fractions of the hull drawing.
    public float GunSlot(int index) => Parts[Keel].Guns[index] * .01f;
    public float ToolSlot(int index) => Parts[Keel].Tools[index] * .01f;

    public Vector2 Exhaust(int side)
    {
        var drive = Parts[Engines];
        return new(drive.Aft * .01f, drive.Span * side * .01f);
    }

    [Flags]
    internal enum Section { Engines = 1, Port = 2, Starboard = 4, Keel = 8, Bridge = 16, All = 31 }

    // Coordinate system shared by every layer. The bow faces +X, port is the upper half.
    public void Compose(Banner builder, Func<string, ModelSheet> sheet, Color[] pixels, Section sections = Section.All)
    {
        const int size = Procedural.EngineeringTextureSize;
        if (sections.HasFlag(Section.Engines)) sheet($"{builder}Engines").Overlay(pixels, Parts[Engines].Cell);
        if (sections.HasFlag(Section.Port)) sheet($"{builder}Flanks").Overlay(pixels, Parts[Port].Cell, 0, size / 2);
        if (sections.HasFlag(Section.Starboard)) sheet($"{builder}Flanks").Overlay(pixels, Parts[Starboard].Cell, size / 2, size);
        if (sections.HasFlag(Section.Keel)) sheet($"{builder}Keel").Overlay(pixels, Parts[Keel].Cell);
        if (sections.HasFlag(Section.Bridge)) sheet("Bridge").Overlay(pixels, Parts[Bridge].Cell);
    }
}

// Keep only occupied runs of each row. Transparent gutters and the other half of an
// asymmetric part never overwrite the geometry underneath.
internal sealed class ModelSheet
{
    private readonly record struct Run(int X, Color[] Pixels);
    private readonly Run?[][] rows = new Run?[9][];
    public int Size { get; }

    public ModelSheet(GraphicsDevice device, string name, int size)
    {
        Size = size;
        using var file = typeof(ModelSheet).Assembly.GetManifestResourceStream($"FarClaim.Desktop.Assets.{name}.png")
            ?? throw new InvalidDataException($"Missing model sheet {name}.");
        var stride = size * 3;
        // Read the decoder's straight RGBA directly before upload, avoiding a GPU readback.
        using var source = Texture2D.FromStream(device, file, rgba =>
        {
            if (rgba.Length != stride * stride * 4) throw new InvalidDataException($"Invalid {name} atlas size.");
            var data = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Color>(rgba);
            for (var cell = 0; cell < rows.Length; cell++)
            {
                rows[cell] = new Run?[size];
                var start = cell / 3 * size * stride + cell % 3 * size;
                for (var y = 0; y < size; y++)
                {
                    var row = data.Slice(start + y * stride, size);
                    var x = 0;
                    while (x < size && row[x].A == 0) x++;
                    if (x == size) continue;
                    var end = size;
                    while (row[end - 1].A == 0) end--;
                    rows[cell][y] = new(x, row[x..end].ToArray());
                }
            }
        });
        if (source.Width != stride || source.Height != stride)
            throw new InvalidDataException($"Expected a {stride}px square model sheet for {name}.");
    }

    public void Overlay(Color[] target, int cell, int start = 0, int? end = null)
    {
        for (var y = start; y < (end ?? Size); y++)
        {
            if (rows[cell][y] is not { } row) continue;
            var i = y * Size + row.X;
            foreach (var src in row.Pixels)
            {
                ref var dst = ref target[i++];
                if (src.A == 0) continue;
                if (src.A == 255 || dst.A == 0)
                {
                    dst = src;
                    continue;
                }
                var under = dst.A * (1f - src.A / 255f);
                var alpha = src.A + under;
                var rgb = Vector3.Lerp(src.ToVector3(), dst.ToVector3(), under / alpha);
                dst = new Color(new Vector4(rgb, alpha / 255f));
            }
        }
    }
}

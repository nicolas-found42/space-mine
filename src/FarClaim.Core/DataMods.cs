using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed class DataPackMismatchException(string? required)
    : IOException(required is null ? "Disable data mods to open this campaign." :
        $"Restore the original data mod {required[..Math.Clamp(required.IndexOf('@'), 0, 24)]} to open this campaign.");

internal sealed record HullVariant(Hull Hull, string Name, int Price, int HullPoints, int Cargo);

// One data-only overlay per process. Module numbers follow the built-ins in declaration order.
// Saves pin the exact bytes so changing that order can't silently exchange a ship's equipment.
internal sealed record DataPack(int Version, string Id, ModuleSpec[] Modules, HullVariant[] Hulls,
    Dictionary<Material, int> Prices)
{
    internal string Fingerprint { get; private set; } = "";
    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        MaxDepth = 6
    };

    internal static DataPack Read(Stream file)
    {
        if (file.Length is <= 0 or > 65536) throw new InvalidDataException("Expected 1 to 65536 bytes.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        DataPack? pack;
        try { pack = JsonSerializer.Deserialize<DataPack>(bytes, Options); }
        catch (JsonException error) { throw new InvalidDataException("Invalid data mod JSON.", error); }
        if (pack is not { Version: 1, Id.Length: > 0 and <= 24, Modules.Length: <= 16, Hulls.Length: <= (int)Hull.Lighter + 1, Prices: not null } ||
            !pack.Id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-') ||
            pack.Modules.Length + pack.Hulls.Length + pack.Prices.Count == 0)
            throw new InvalidDataException("Invalid mod version, ID or item count.");
        var names = new HashSet<string>(Catalog.BuiltInNames, StringComparer.OrdinalIgnoreCase);
        foreach (var part in pack.Modules)
        {
            if (part is null || !Blueprint.ValidName(part.Name) || !names.Add(part.Name) || !Blueprint.ValidName(part.Effect) ||
                part.Price is < 1 or > 5000 || part.Mass is < 1 or > 100 || part.Draw is < 0 or > 100 ||
                part.Heat is < -10 or > 100 || part.Rating < 1 || part.Rating > (part.Slot switch
                {
                    Slot.Drive => 400, Slot.Beam => 60, Slot.Hold => 100, Slot.Core => 200,
                    Slot.Scanner => 2000, Slot.Shield => 200, _ => 0
                }))
                throw new InvalidDataException("Invalid module name, slot or stats.");
        }
        var replaced = new HashSet<Hull>();
        foreach (var hull in pack.Hulls)
            if (hull is null || !Enum.IsDefined(hull.Hull) || !replaced.Add(hull.Hull) ||
                !Blueprint.ValidName(hull.Name) || !names.Add(hull.Name) || hull.Price is < 1 or > 10000 ||
                hull.HullPoints is < 50 or > 1500 || hull.Cargo is < 20 or > 500)
                throw new InvalidDataException("Invalid hull variant.");
        if (pack.Prices.Any(p => !Enum.IsDefined(p.Key) || p.Value is < 1 or > 500))
            throw new InvalidDataException("Invalid commodity price.");
        pack.Fingerprint = pack.Id + "@" + Convert.ToHexString(SHA256.HashData(bytes));
        return pack;
    }
}

public static partial class Catalog
{
    internal static IEnumerable<string> BuiltInNames => PartList.Select(p => p.Name).Concat(HullList.Select(h => h.Name));
    internal static DataPack? ActivePack { get; private set; }
    private static ModuleSpec[] Parts => packedParts ?? PartList;
    private static HullSpec[] Ships => packedShips ?? HullList;
    private static ModuleSpec[]? packedParts;
    private static HullSpec[]? packedShips;
    private static Module[][]? packedSlots;

    // Called before creating a campaign or starting the background save publisher.
    internal static void SetDataPack(DataPack? pack)
    {
        ActivePack = pack;
        packedParts = pack is null ? null : [.. PartList, .. pack.Modules];
        packedShips = pack is null ? null : [.. HullList];
        if (pack != null)
            foreach (var h in pack.Hulls)
                Ships[(int)h.Hull] = HullList[(int)h.Hull] with
                    { Name = h.Name, Price = h.Price, Cargo = h.Cargo, HullPoints = h.HullPoints };
        Modules = Enumerable.Range(0, Parts.Length).Select(i => (Module)i).ToArray();
        packedSlots = pack is null ? null : Slots.Select(s => Modules.Where(m => Part(m).Slot == s).ToArray()).ToArray();
    }
}

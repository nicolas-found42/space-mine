using System.Text.Json;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum DesignTag { General, Mining, Freight, Survey, Industry, Favorite }

public readonly record struct PartSet(byte Mask)
{
    public bool Includes(Slot slot) => (Mask & (1 << (int)slot)) != 0;
    public PartSet Toggle(Slot slot) => new((byte)(Mask ^ (1 << (int)slot)));

    public Fitting Overlay(Fitting target, Fitting source)
    {
        foreach (var slot in Catalog.Slots)
        {
            if (!Includes(slot)) continue;
            target = source.At(slot) is { } module ? target.With(slot, module) : target.WithoutPlant();
            var tune = target.Tune;
            target = target with
            {
                Tune = slot switch
                {
                    Slot.Drive => tune with { Drive = source.Tune.Drive, Steering = source.Tune.Steering },
                    Slot.Beam => tune with { Cutter = source.Tune.Cutter },
                    Slot.Scanner => tune with { Scan = source.Tune.Scan },
                    Slot.Plant => tune with { Plant = source.Tune.Plant },
                    Slot.Hold => tune with { Collector = source.Tune.Collector },
                    _ => tune
                }
            };
        }
        return target;
    }
}

public sealed record DevelopBlueprint(Hull Hull) : Command
{
    public override ActionResult ValidateShape() => !Enum.IsDefined(Hull) ? ActionResult.Reject("Choose a valid hull.") : WellFormed;
}

public sealed record CatalogDesign(FitDoctrineId Id, string Name, DesignTag Tag) : Command;

public sealed record Blueprint(int Version, string Name, Hull Hull, Fitting Fit, DesignTag Tag, PartSet Parts)
{
    public const int Limit = 16384;
    internal static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 12,
        Converters = { new BlueprintModuleConverter(), new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static Blueprint From(FitDoctrine design) => new(1, design.Name, design.Hull, design.Fit, design.Tag, design.Parts);

    public string Export() => JsonSerializer.Serialize(this, Options);
    public string ShareCode() => BlueprintCode.Encode(Export());
    public static Blueprint Import(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > Limit) throw new InvalidDataException("Check blueprint length.");
        Blueprint? plan;
        try { plan = JsonSerializer.Deserialize<Blueprint>(BlueprintCode.Decode(text.Trim()), Options); }
        catch (JsonException e) { throw new InvalidDataException("Unreadable blueprint. Check the file or pasted text.", e); }
        if (plan is not { Version: 1 } || !Enum.IsDefined(plan.Tag) || !ValidName(plan.Name))
            throw new InvalidDataException("Unknown blueprint format, tag or name.");
        if (Campaign.DesignBlocker(plan.Hull, plan.Fit) is { } problem) throw new InvalidDataException(problem);
        return plan;
    }

    internal static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 32 &&
        !name.Any(c => c is < ' ' or > '~');
}

public sealed record BlueprintListing(int Version, string Author, Blueprint Plan)
{
    public string Export() => JsonSerializer.Serialize(this, Blueprint.Options);
    public int BuildPrice() => Campaign.DesignPrice(Plan.Hull, Plan.Fit);

    public static BlueprintListing Import(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > Blueprint.Limit)
            throw new InvalidDataException("Check listing length.");
        BlueprintListing? listing;
        try { listing = JsonSerializer.Deserialize<BlueprintListing>(text, Blueprint.Options); }
        catch (JsonException e) { throw new InvalidDataException("Unreadable blueprint listing.", e); }
        if (listing is not { Version: 1, Plan: { Version: 1 } plan } ||
            !Blueprint.ValidName(listing.Author) || !Blueprint.ValidName(plan.Name) ||
            plan.Parts != default || !Enum.IsDefined(plan.Tag))
            throw new InvalidDataException("Unknown listing format, author or design.");
        if (Campaign.DesignBlocker(plan.Hull, plan.Fit) is { } issue)
            throw new InvalidDataException(issue);
        return listing;
    }
}

public sealed partial class Campaign
{
    private ActionResult UpdateCatalog(CatalogDesign cmd)
    {
        if (FindDoctrine(cmd.Id) is not { } design || !Blueprint.ValidName(cmd.Name) || !Enum.IsDefined(cmd.Tag))
            return ActionResult.Reject("Choose a design, a tag and a printable name.");
        design.Name = cmd.Name.Trim();
        design.Tag = cmd.Tag;
        return ActionResult.Accept($"Listed {design.Name} under {design.Tag}.");
    }
}

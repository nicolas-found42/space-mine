using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Modules a Freehold yard keeps after refits. Refits there store a removed upgrade part instead of trading it in,
// and draw a stored part before buying a new one. Standard-issue parts still trade in: every new hull carries them.
public sealed partial class Port
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Module>? SpareParts { get; set; }
}

public sealed partial class Campaign
{
    public const int SparePartsCap = 8;

    public static bool KeepsSpares(Port? port) =>
        port is { Owner: Banner.Freehold, Integrity: > 0 } && port.Has(Facility.Shipyard);

    public int SpareCount(SectorId at, Module module) =>
        Valid(at) && At(at).Port is { } port && KeepsSpares(port) && port.SpareParts is { } spares
            ? spares.Count(part => part == module) : 0;

    // Which sides of a refit the yard's spare pool covers: the new part from stock, the old part into stock.
    private (bool Draw, bool Store) SparePlan(SectorId at, Module? removed, Module installed)
    {
        if (!Valid(at) || At(at).Port is not { } port || !KeepsSpares(port)) return (false, false);
        var stocked = port.SpareParts?.Count ?? 0;
        var draw = port.SpareParts?.Contains(installed) == true;
        var store = removed is { } old && Catalog.Standard.At(Catalog.Part(old).Slot) != old &&
            stocked - (draw ? 1 : 0) < SparePartsCap;
        return (draw, store);
    }

    private static void MoveSpares(Port port, Module? take, Module? put)
    {
        var spares = port.SpareParts ??= [];
        if (take is { } drawn) spares.Remove(drawn);
        if (put is { } stored) spares.Add(stored);
        spares.Sort();
        if (spares.Count == 0) port.SpareParts = null;
    }

    private static bool ValidSpareParts(CampaignState state) => state.Sectors.All(sector =>
        sector.Port?.SpareParts is not { } spares ||
        spares.Count is > 0 and <= SparePartsCap && spares.All(DomainGuard.IsDefined)) &&
        state.RefitUndo?.All(entry => entry.Drawn is not { } drawn || DomainGuard.IsDefined(drawn)) != false &&
        state.RefitUndo?.All(entry => entry.Stored is not { } stored || DomainGuard.IsDefined(stored)) != false;
}

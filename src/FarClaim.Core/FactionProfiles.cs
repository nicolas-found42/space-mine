namespace FarClaim.Core;

public enum FactionFocus { Mining, Military, Diplomacy, Trading, Industry }

// The banner stays the treaty and mission key. A new chart deals each house an
// independent identity, business and flag. Old campaigns have no profile.
public sealed record FactionProfile(FactionFocus Focus, int Color, int House)
{
    private static readonly string[] Houses =
        ["Arden", "Beryl", "Clove", "Dawn", "Esker", "Fallow", "Gale", "Haven",
         "Ilex", "Juno", "Koru", "Lumen", "Morrow", "Nacre", "Oris", "Pallas"];

    [System.Text.Json.Serialization.JsonIgnore]
    public string CallSign => Houses[House];

    [System.Text.Json.Serialization.JsonIgnore]
    public string Name => CallSign + (Focus switch
    {
        FactionFocus.Mining => " Prospectors",
        FactionFocus.Military => " Guard",
        FactionFocus.Diplomacy => " Accord",
        FactionFocus.Trading => " Exchange",
        _ => " Works"
    });

    internal static void Deal(List<Faction> factions, int seed)
    {
        // An isolated stream keeps ore, gates and combat rolls independent of palette changes.
        var random = new Random(seed ^ 0x46524D);
        var roles = Enum.GetValues<FactionFocus>();
        var colors = Enumerable.Range(0, factions.Count).ToArray();
        var houses = Enumerable.Range(0, Houses.Length).ToArray();
        random.Shuffle(roles);
        random.Shuffle(colors);
        random.Shuffle(houses);
        for (var i = 0; i < factions.Count; i++)
            factions[i].Profile = new(roles[i], colors[i], houses[i]);
    }

    internal static bool Valid(List<Faction> factions)
    {
        if (factions.All(f => f.Profile is null)) return true;
        var colors = new HashSet<int>();
        var houses = new HashSet<int>();
        var focuses = new HashSet<FactionFocus>();
        return factions.All(f => f.Profile is { } p && Enum.IsDefined(p.Focus) && focuses.Add(p.Focus) &&
            (uint)p.Color < factions.Count && colors.Add(p.Color) &&
            (uint)p.House < Houses.Length && houses.Add(p.House));
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public Hull Tender => Focus switch
    {
        FactionFocus.Mining => Hull.Dredger,
        FactionFocus.Military => Hull.Escort,
        FactionFocus.Trading => Hull.Lighter,
        FactionFocus.Diplomacy => Hull.Surveyor,
        _ => Hull.Miner
    };

    [System.Text.Json.Serialization.JsonIgnore]
    public Facilities Outpost => Focus switch
    {
        FactionFocus.Military => Facilities.Battery,
        FactionFocus.Trading => Facilities.Depot,
        FactionFocus.Industry => Facilities.Refinery,
        FactionFocus.Mining => Facilities.Depot | Facilities.Refinery,
        _ => Facilities.None
    };

    // Ratio of mining, freight, combat and survey vessels. Pick the most
    // underrepresented job, counting hulls even while they are between orders.
    internal Hull Purchase(int mining, int freight, int combat, int survey, int level)
    {
        var (drills, holds, guns, scouts) = Focus switch
        {
            FactionFocus.Mining => (6, 2, 1, 1),
            FactionFocus.Military => (2, 1, 6, 1),
            FactionFocus.Diplomacy => (2, 3, 1, 4),
            FactionFocus.Trading => (1, 6, 1, 2),
            _ => (4, 4, 1, 1)
        };
        var next = mining + freight + combat + survey + 1;
        var mine = next * drills - mining * 10;
        var haul = next * holds - freight * 10;
        var guard = next * guns - combat * 10;
        var scout = next * scouts - survey * 10;
        var demand = Math.Max(Math.Max(mine, haul), Math.Max(guard, scout));
        if (demand == guard)
            return level >= 3 && combat >= 4 ? Hull.Capital : level >= 2 && combat >= 2 ? Hull.Frigate : Hull.Escort;
        if (demand == haul) return freight % 2 == 0 ? Hull.Hauler : Hull.Lighter;
        if (demand == scout) return Hull.Surveyor;
        return mining % 2 == 0 ? Hull.Miner : Hull.Dredger;
    }
}

public sealed partial class Campaign
{
    public string HouseName(Banner banner) => Of(banner).Profile?.Name ?? Catalog.Faction(banner).Name;

    public string HouseLabel(Banner banner) => Of(banner).Profile is { } profile
        ? $"{Catalog.Faction(banner).ShortName} · {profile.CallSign} · {profile.Focus}" : Catalog.Faction(banner).Name;
}

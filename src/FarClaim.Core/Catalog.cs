using System.Numerics;

namespace FarClaim.Core;

public sealed record ModuleSpec(Slot Slot, string Name, int Price, int Mass, int Draw, int Heat, int Rating, string Effect);
public sealed record HullSpec(string Name, int Price, Load Materials, int Mass, int HullPoints, int Cargo, int Slots, int Crew, int GunScale);
public sealed record FacilitySpec(string Name, int Price, Load Cost, string Effect);
public sealed record BannerSpec(string Name, string ShortName, string Doctrine);
public sealed record SectorSpec(string Name, string Mark, Biome Biome, Vector2 Map, Material Ore, Material Trace, string Survey);

public static class Catalog
{
    public static readonly Material[] Materials = Enum.GetValues<Material>();
    public static readonly Module[] Modules = Enum.GetValues<Module>();
    public static readonly Slot[] Slots = Enum.GetValues<Slot>();
    public static readonly Hull[] Hulls = Enum.GetValues<Hull>();
    public static readonly Facility[] Facilities = Enum.GetValues<Facility>();
    public static readonly Banner[] Banners = Enum.GetValues<Banner>();
    public static readonly Duty[] Duties = Enum.GetValues<Duty>();

    private static readonly ModuleSpec[] PartList =
    [
        new(Slot.Drive, "Vernier cluster", 95, 8, 6, 5, 128, "Agile and cool"),
        new(Slot.Drive, "Spindle torch", 245, 16, 16, 14, 216, "High sustained thrust"),
        new(Slot.Drive, "Vector lattice", 480, 12, 21, 8, 246, "Responsive heavy-hull drive"),
        new(Slot.Beam, "Needle cutter", 85, 5, 6, 17, 11, "Single-point extraction"),
        new(Slot.Beam, "Split cutter", 260, 12, 12, 23, 23, "Faster rock fracture"),
        new(Slot.Beam, "Bore resonator", 490, 22, 20, 31, 38, "Heavy-duty extraction"),
        new(Slot.Hold, "Clamp rack", 75, 6, 0, 0, 0, "Light cargo rack"),
        new(Slot.Hold, "Pannier frame", 195, 17, 0, 0, 19, "Adds 19 t of cargo"),
        new(Slot.Hold, "Armored vault", 385, 31, 0, 0, 32, "Adds 32 t of cargo"),
        new(Slot.Core, "Rail dynamo", 95, 10, 0, 0, 54, "54 power capacity"),
        new(Slot.Core, "Brazier core", 310, 24, 0, 4, 82, "82 power, runs warm"),
        new(Slot.Core, "Flux spindle", 655, 21, 0, -3, 110, "110 power, active cooling"),
        new(Slot.Scanner, "Echo transponder", 90, 3, 3, 1, 510, "510 survey radius"),
        new(Slot.Scanner, "Far-field array", 250, 7, 10, 3, 1080, "1080 survey radius"),
        new(Slot.Shield, "Film shield", 120, 8, 5, 5, 30, "30 points of shielding"),
        new(Slot.Shield, "Bulwark ring", 360, 17, 15, 9, 83, "83 points of shielding"),
        new(Slot.Gun, "Coil repeater", 110, 10, 7, 13, 14, "Fast midrange rounds"),
        new(Slot.Gun, "Arc lance", 405, 20, 20, 26, 31, "Long-range energy bolts"),
        new(Slot.Gun, "Shard volley", 330, 16, 15, 20, 11, "Three close-range rounds"),
        new(Slot.Plant, "Field smelter", 235, 14, 10, 7, 1, "Turns 3 ore into 1 alloy"),
        new(Slot.Plant, "Ice fractionator", 275, 12, 13, 5, 1, "Turns 2 ice into 1 cell")
    ];

    private static readonly HullSpec[] HullList =
    [
        new("Wren rig", 360, new(Alloy: 2), 38, 105, 20, 7, 1, 7),
        new("Kestrel miner", 570, new(Alloy: 4), 62, 140, 34, 8, 2, 9),
        new("Tern hauler", 770, new(Alloy: 6), 96, 190, 60, 8, 2, 10),
        new("Pike escort", 960, new(Alloy: 8, Cells: 2), 80, 225, 19, 8, 3, 21),
        new("Stave frigate", 1660, new(Alloy: 14, Cells: 5), 151, 365, 37, 8, 4, 35),
        new("Keel capital", 2950, new(Alloy: 25, Cells: 10), 264, 620, 66, 8, 6, 61)
    ];

    private static readonly FacilitySpec[] FacilityList =
    [
        new("Exchange", 280, new(Alloy: 5, Cells: 2), "Trade and a civilian reserve"),
        new("Refinery", 350, new(Alloy: 6, Cells: 2), "Ore to alloy, ice to cells"),
        new("Depot", 250, new(Alloy: 4, Cells: 1), "Expands warehouse capacity"),
        new("Shipyard", 650, new(Alloy: 10, Cells: 4), "Builds and recruits ships"),
        new("Battery", 430, new(Alloy: 7, Cells: 3), "Defends the orbital claim"),
        new("Claim relay", 570, new(Alloy: 9, Cells: 5), "Asserts territorial control")
    ];

    public static readonly Fitting Standard = new(Module.Vernier, Module.StarterBeam, Module.Rack, Module.Dynamo,
        Module.Echo, Module.Bubble, Module.Coilgun);

    private static readonly BannerSpec[] BannerList =
    [
        new("Wayfarer Freehold", "FREEHOLD", "Independent prospectors and convoy guilds"),
        new("Meridian Compact", "MERIDIAN", "Industrial trade and defended shipping lanes"),
        new("Cinder Regency", "CINDER", "Expansionist shipyards, escorts and raids"),
        new("Vesper Survey", "VESPER", "Long surveys, remote claims and precise strikes")
    ];

    private static readonly SectorSpec[] SectorList =
    [
        new("Needle's Wake", "NW", Biome.Cinders, new(0.18f, 0.61f), Material.Ore, Material.Ice, "Iron and ice caught in the wake of a burnt moon."),
        new("Glass Orchard", "GO", Biome.Shards, new(0.31f, 0.38f), Material.Silica, Material.Relics, "Brittle silicate spires surround an old observatory."),
        new("Rime Cut", "RC", Biome.Veil, new(0.38f, 0.78f), Material.Ice, Material.Ore, "Cold fog hides deep shelves of process ice."),
        new("Copper Reach", "CR", Biome.Cinders, new(0.48f, 0.53f), Material.Ore, Material.Silica, "A hot belt and the crossroads of the inner charter."),
        new("Morrow Sound", "MS", Biome.Gas, new(0.43f, 0.16f), Material.Ice, Material.Relics, "A broad gas shadow along a surveyed trade corridor."),
        new("The Sinter", "TS", Biome.Cinders, new(0.64f, 0.72f), Material.Ore, Material.Relics, "Red clinker and wreck metal from a failed crossing."),
        new("Lacuna", "LA", Biome.Dark, new(0.63f, 0.35f), Material.Relics, Material.Silica, "A dark gap littered with intact survey instruments."),
        new("Anchor Deep", "AD", Biome.Veil, new(0.77f, 0.57f), Material.Ice, Material.Ore, "Slow ice reefs with long sightlines to the lanes."),
        new("Kiln Meridian", "KM", Biome.Gas, new(0.80f, 0.20f), Material.Ore, Material.Silica, "Old industrial space along the Compact's patrol route."),
        new("Sable Verge", "SV", Biome.Dark, new(0.92f, 0.42f), Material.Relics, Material.Ice, "An outer passage where the survey beacons go dark."),
        new("Candle Drift", "CD", Biome.Shards, new(0.76f, 0.88f), Material.Silica, Material.Ore, "A low belt reflecting the light of the Sinter."),
        new("The Still", "ST", Biome.Veil, new(0.91f, 0.74f), Material.Ice, Material.Relics, "Ice in the quiet beyond the final official beacon.")
    ];

    public static readonly (SectorId A, SectorId B)[] Lanes =
    [
        (new(0), new(1)), (new(0), new(2)), (new(1), new(3)), (new(1), new(4)), (new(2), new(3)),
        (new(2), new(5)), (new(3), new(5)), (new(3), new(6)), (new(4), new(6)), (new(4), new(8)),
        (new(5), new(7)), (new(5), new(10)), (new(6), new(7)), (new(6), new(8)), (new(7), new(9)),
        (new(7), new(11)), (new(8), new(9)), (new(9), new(11)), (new(10), new(11))
    ];

    public const int SectorCount = 12;
    public static readonly SectorId Home = new(0);
    public static ModuleSpec Part(Module module) => PartList[(int)module];
    public static HullSpec Ship(Hull hull) => HullList[(int)hull];
    public static FacilitySpec Station(Facility facility) => FacilityList[(int)facility];
    public static BannerSpec Faction(Banner banner) => BannerList[(int)banner];
    public static SectorSpec Sector(SectorId id) => SectorList[id.Value];
    public static int BasePrice(Material material) => material switch
    {
        Material.Ore => 15, Material.Silica => 20, Material.Ice => 12,
        Material.Alloy => 39, Material.Cells => 26, Material.Relics => 68,
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    public static Facilities Flag(Facility facility) => (Facilities)(1 << (int)facility);

    public static Fitting DefaultFit(Hull hull) => hull switch
    {
        Hull.Miner => Standard with { Beam = Module.SplitBeam, Core = Module.HotCore },
        Hull.Hauler => Standard with { Drive = Module.Torch, Hold = Module.ExpandedRack, Core = Module.HotCore },
        Hull.Escort => Standard with { Drive = Module.Torch, Gun = Module.Scattergun, Core = Module.HotCore },
        Hull.Frigate or Hull.Capital => Standard with
        {
            Drive = Module.VectorDrive, Core = Module.FluxCore, Gun = Module.ArcLance, Shield = Module.Bulwark
        },
        _ => Standard
    };

    public static int Mass(Hull hull, Fitting fit)
    {
        var mass = Ship(hull).Mass;
        foreach (var slot in Slots)
            if (fit.At(slot) is { } part)
                mass += Part(part).Mass;
        return mass;
    }

    public static int Draw(Fitting fit)
    {
        var draw = 0;
        foreach (var slot in Slots)
            if (fit.At(slot) is { } part)
                draw += Part(part).Draw;
        return draw;
    }
}

namespace FarClaim.Core;

public enum HullSection { Keel, Port, Starboard, Engines, Bridge }

// Null means the chassis' own section. Store donor IDs only, never prices or atlas offsets.
public readonly record struct HullSections(Hull? Keel = null, Hull? Port = null,
    Hull? Starboard = null, Hull? Engines = null, Hull? Bridge = null)
{
    public Hull? At(HullSection slot) => slot switch
    {
        HullSection.Keel => Keel,
        HullSection.Port => Port,
        HullSection.Starboard => Starboard,
        HullSection.Engines => Engines,
        HullSection.Bridge => Bridge,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    public HullSections With(HullSection slot, Hull chassis, Hull donor, bool pair = false)
    {
        Hull? part = donor == chassis ? null : donor;
        return slot switch
        {
            HullSection.Keel => this with { Keel = part },
            HullSection.Port or HullSection.Starboard when pair => this with { Port = part, Starboard = part },
            HullSection.Port => this with { Port = part },
            HullSection.Starboard => this with { Starboard = part },
            HullSection.Engines => this with { Engines = part },
            HullSection.Bridge => this with { Bridge = part },
            _ => throw new ArgumentOutOfRangeException(nameof(slot))
        };
    }

    public static readonly HullSection[] Slots =
        [HullSection.Keel, HullSection.Port, HullSection.Starboard, HullSection.Engines, HullSection.Bridge];

    internal bool Valid(Hull? chassis = null)
    {
        bool Legal(Hull? donor) => donor is null || donor != chassis && Enum.IsDefined(donor.Value);
        if (!(Legal(Keel) && Legal(Port) && Legal(Starboard) && Legal(Engines) && Legal(Bridge))) return false;
        return chassis is not { } frame || Blocker(frame) is null;
    }

    // A section bolts onto a frame at most one size class away; variants share their parent's class.
    public static bool Fits(Hull chassis, Hull donor) =>
        Enum.IsDefined(donor) && Math.Abs(Catalog.HullTier(donor) - Catalog.HullTier(chassis)) <= 1;

    public static string Name(HullSection slot) => slot switch
    {
        HullSection.Keel => "Keel",
        HullSection.Port => "Port flank",
        HullSection.Starboard => "Starboard flank",
        HullSection.Engines => "Engine block",
        _ => "Bridge"
    };

    // The first reason this set of sections cannot be built on the chassis, naming the section and the fix.
    public string? Blocker(Hull chassis)
    {
        foreach (var slot in Slots)
        {
            if (At(slot) is not { } donor) continue;
            if (donor == chassis || !Enum.IsDefined(donor)) return $"{Name(slot)}: choose another section or restore the chassis part.";
            if (!Fits(chassis, donor))
                return $"{Name(slot)}: a {Catalog.Ship(donor).Name} section is too far from the {Catalog.Ship(chassis).Name} frame size. Pick one within a size class.";
        }
        return Catalog.HullTier(Port ?? chassis) != Catalog.HullTier(Starboard ?? chassis)
            ? "Port and starboard flanks must share a size class to keep the hull balanced." : null;
    }

    // Donors that fit this slot, in catalogue order, with the chassis' own part first.
    public static IEnumerable<Hull> Donors(Hull chassis)
    {
        yield return chassis;
        foreach (var hull in Enum.GetValues<Hull>())
            if (hull != chassis && Fits(chassis, hull)) yield return hull;
    }

    // Compact sections save mass, industrial castings shed heat, active systems need power.
    public static FrameSpec Spec(HullSection slot, Hull? donor)
    {
        FrameSpec part = donor switch
        {
            Hull.Rig => new(-2, -1, 0, 45),
            Hull.Miner => new(3, 1, 0, 55),
            Hull.Hauler => new(1, 1, 1, 75),
            Hull.Escort => new(-1, 0, 1, 80),
            Hull.Frigate => new(0, 1, 2, 110),
            Hull.Capital => new(4, 2, 2, 135),
            Hull.Surveyor => new(-3, 0, 3, 125),
            Hull.Dredger => new(6, 2, 0, 115),
            Hull.Lighter => new(-1, 1, 3, 145),
            _ => default
        };
        return slot is HullSection.Keel or HullSection.Engines ? part + part : part;
    }

    public FrameSpec Total() => this == default ? default :
        Spec(HullSection.Keel, Keel) + Spec(HullSection.Port, Port) + Spec(HullSection.Starboard, Starboard) +
        Spec(HullSection.Engines, Engines) + Spec(HullSection.Bridge, Bridge);

    internal int Changes(HullSections other) => (Keel != other.Keel ? 1 : 0) + (Port != other.Port ? 1 : 0) +
        (Starboard != other.Starboard ? 1 : 0) + (Engines != other.Engines ? 1 : 0) + (Bridge != other.Bridge ? 1 : 0);
}

namespace FarClaim.Core;

// A weapon or cutter fitting equips a linked bank. Utility kits are individually
// selected. The service bay (plant or auxiliary weapon) is separate from both.
public readonly record struct HullMounts(int Guns, int Cutters, int Utilities, bool SupportsAuxiliary = false)
{
    public float GunOffset(int index) => (index - (Guns - 1) * .5f) * .38f;
    public const float CutterSpacing = 8f;
    public float CutterOffset(int index) => (index - (Cutters - 1) * .5f) * CutterSpacing;
    public float CuttingScale => 1f + (Cutters - 1) * .25f;
}

public static partial class Catalog
{
    public static HullMounts Mounts(Hull hull) => hull switch
    {
        Hull.Miner => new(1, 2, 3),
        Hull.Dredger => new(1, 3, 3),
        Hull.Escort => new(2, 1, 2, true),
        Hull.Frigate => new(3, 1, 2, true),
        Hull.Capital => new(4, 1, 2, true),
        Hull.Hauler or Hull.Lighter => new(1, 1, 2, true),
        Hull.Rig or Hull.Surveyor => new(1, 1, 2),
        _ => throw new ArgumentOutOfRangeException(nameof(hull))
    };

    // Gun and cutter banks are cast into the keel, so a donor keel brings its own. Utility rails and the
    // auxiliary recoil mount stay with the chassis frame.
    public static HullMounts Mounts(Hull hull, in Fitting fit)
    {
        var frame = Mounts(hull);
        if (fit.Frame.Sections.Keel is not { } donor || !Enum.IsDefined(donor)) return frame;
        var keel = Mounts(donor);
        return frame with { Guns = keel.Guns, Cutters = keel.Cutters };
    }

    public static HullMounts Mounts(Ship ship) => Mounts(ship.Hull, ship.FitRef);
}

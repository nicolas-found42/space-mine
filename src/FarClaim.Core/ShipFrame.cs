using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum Framing { Alloy, Carbon, Ceramic, Laminate }
public readonly record struct FrameSpec(int Mass, int Cooling, int Draw, int Price)
{
    public static FrameSpec operator +(FrameSpec a, FrameSpec b) =>
        new(a.Mass + b.Mass, a.Cooling + b.Cooling, a.Draw + b.Draw, a.Price + b.Price);
}

public readonly record struct ShipFrame(Framing Bow, Framing Spine, Framing Stern)
{
    public const float AuxiliaryOutput = 0.55f;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HullSections Sections { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HullLayout Layout { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Module? AuxiliaryGun { get; init; }

    public bool Valid() => Enum.IsDefined(Bow) && Enum.IsDefined(Spine) && Enum.IsDefined(Stern) &&
        Sections.Valid() && (!Layout.Custom || Sections == default) && Layout.Valid() && (AuxiliaryGun is not { } aux || Fitting.Fits(Slot.Gun, aux) && Layout.ServiceClear);

    public string? LayoutBlocker(Hull hull, bool hasPlant)
    {
        if (Sections.Blocker(hull) is { } section) return section;
        if (Layout.Custom && Sections != default) return "Use either a panel grid or fitted hull sections.";
        if (!Layout.Valid()) return "Keep panels connected to the keel. Leave prow and exhaust clear.";
        if (Layout.Panels > Layout.PanelLimit(hull)) return "Remove panels to fit this hull's frame rating.";
        if (AuxiliaryGun is not { } aux) return null;
        if (!Fitting.Fits(Slot.Gun, aux)) return "Choose a weapon for the auxiliary hardpoint.";
        if (!Catalog.Mounts(hull).SupportsAuxiliary) return "This hull cannot support the recoil of an auxiliary weapon.";
        if (hasPlant) return "The auxiliary hardpoint shares the processing plant's service trunk.";
        return !Layout.ServiceClear ? "Place the auxiliary hardpoint on a side panel with forward clearance." : null;
    }

    public Load ConstructionExtras() => new(Alloy: Layout.Panels,
        Cells: AuxiliaryGun.HasValue ? 2 : 0);
    public static FrameSpec Section(Framing material) => material switch
    {
        Framing.Carbon => new(-5, -1, 0, 145),
        Framing.Ceramic => new(6, 2, 0, 105),
        Framing.Laminate => new(-2, 1, 4, 210),
        _ => default
    };

    public FrameSpec Total()
    {
        var bow = Section(Bow);
        var spine = Section(Spine);
        var stern = Section(Stern);
        var auxiliary = AuxiliaryGun is { } gun && Fitting.Fits(Slot.Gun, gun) ? Catalog.Part(gun) : default;
        return Sections.Total() + new FrameSpec(bow.Mass + spine.Mass + stern.Mass + Layout.Panels * 2 + (auxiliary?.Mass ?? 0),
            bow.Cooling + spine.Cooling + stern.Cooling,
            bow.Draw + spine.Draw + stern.Draw + (auxiliary?.Draw ?? 0),
            bow.Price + spine.Price + stern.Price + Layout.Panels * 35 + (auxiliary?.Price ?? 0));
    }

    public int Changes(ShipFrame other) => (Bow != other.Bow ? 1 : 0) + (Spine != other.Spine ? 1 : 0) +
        (Stern != other.Stern ? 1 : 0) + Layout.Changes(other.Layout) + Sections.Changes(other.Sections) + (AuxiliaryGun != other.AuxiliaryGun ? 1 : 0);
}

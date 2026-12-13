namespace FarClaim.Core;

public enum Framing { Alloy, Carbon, Ceramic, Laminate }
public readonly record struct FrameSpec(int Mass, int Cooling, int Draw, int Price);

public readonly record struct ShipFrame(Framing Bow, Framing Spine, Framing Stern)
{
    public bool Valid() => Enum.IsDefined(Bow) && Enum.IsDefined(Spine) && Enum.IsDefined(Stern);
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
        return new(bow.Mass + spine.Mass + stern.Mass, bow.Cooling + spine.Cooling + stern.Cooling,
            bow.Draw + spine.Draw + stern.Draw, bow.Price + spine.Price + stern.Price);
    }

    public int Changes(ShipFrame other) => (Bow != other.Bow ? 1 : 0) + (Spine != other.Spine ? 1 : 0) +
        (Stern != other.Stern ? 1 : 0);
}

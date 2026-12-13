namespace FarClaim.Core;

public enum Fairing { None, Float, Truss, Dish, Skid }
public enum Stencil { None, Arrow, Bars, Cross, Kite }
public enum Placement { Midship, Bow, Aft }
public enum Angle { Level, Rising, Falling, Upright }
public enum Scale { Medium, Small, Large }

public readonly record struct HullDetails(Fairing Port, Fairing Starboard, Stencil Decal, Paint Ink,
    Placement Position, Angle Tilt, Scale Size, bool Mirror, bool Service)
{
    public bool Valid() => Enum.IsDefined(Port) && Enum.IsDefined(Starboard) && Enum.IsDefined(Decal) &&
        Enum.IsDefined(Ink) && Enum.IsDefined(Position) && Enum.IsDefined(Tilt) && Enum.IsDefined(Size);

    public int ServiceBars(int tons) => !Service ? 0 : tons switch { >= 1000 => 4, >= 250 => 3, >= 50 => 2, > 0 => 1, _ => 0 };
}

public enum Paint { Factory, Amber, Glacier, Mint, Ember, Violet, Ivory, Graphite }
public enum Finish { Satin, Matte, Metallic }
public enum Marking { Plain, Band, Chevron, Racing, Hazard }
public enum Insignia { None, Star, Orbit, Diamond }
public enum Prow { Stock, Survey, Fork }
public enum Vanes { Stock, Swept, Straight, Salvaged }
public enum Nozzles { Stock, Twin, Cluster }

public readonly record struct Livery(Paint Hull, Paint Trim, Paint Trail, Finish Finish, Marking Mark,
    Insignia Badge, Prow Nose, Vanes Wings, Nozzles Engines)
{
    public HullDetails Details { get; init; }
    public bool Valid() => Details.Valid() && Enum.IsDefined(Hull) && Enum.IsDefined(Trim) && Enum.IsDefined(Trail) &&
        Enum.IsDefined(Finish) && Enum.IsDefined(Mark) && Enum.IsDefined(Badge) &&
        Enum.IsDefined(Nose) && Enum.IsDefined(Wings) && Enum.IsDefined(Engines);
}

public sealed partial class Campaign
{
    public string? WorkshopBlocker(Hull hull, Fitting fit) =>
        DesignBlocker(hull, fit) ?? (fit.Paintwork.Wings == Vanes.Salvaged && State.Exploration?.VaneSource is null
            ? "Recover vanes by salvaging an anomaly in Command [F6]." : null);
}

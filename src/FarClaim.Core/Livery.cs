namespace FarClaim.Core;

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
    public bool Valid() => Enum.IsDefined(Hull) && Enum.IsDefined(Trim) && Enum.IsDefined(Trail) &&
        Enum.IsDefined(Finish) && Enum.IsDefined(Mark) && Enum.IsDefined(Badge) &&
        Enum.IsDefined(Nose) && Enum.IsDefined(Wings) && Enum.IsDefined(Engines);
}

public sealed partial class Campaign
{
    public string? WorkshopBlocker(Hull hull, Fitting fit) =>
        DesignBlocker(hull, fit) ?? (fit.Paintwork.Wings == Vanes.Salvaged && State.Exploration?.VaneSource is null
            ? "Recover vanes by salvaging an anomaly in Command [F6]." : null);
}

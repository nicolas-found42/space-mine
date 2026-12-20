namespace FarClaim.Core;

public enum DriveTrim { Standard, Economy, Sprint }
public enum Gyros { Standard, Precision, Agile }
public enum Optics { Standard, Longwave, Fracture, Assay }
public enum SurveyBand { Standard, Deep, Rapid }
public enum Tractor { Standard, Wide, Heavy }
public enum Processing { Manual, Cold, Batch }
public enum PowerBus { Balanced, Engines, Industry, Shields }
public enum HeatGuard { Manual, Cutters, Shields, Drive }

public readonly record struct ShipTuning(DriveTrim Drive, Gyros Steering, Optics Cutter, SurveyBand Scan,
    Tractor Collector, Processing Plant, PowerBus Power, HeatGuard Shed)
{
    public bool Valid() => Enum.IsDefined(Drive) && Enum.IsDefined(Steering) && Enum.IsDefined(Cutter) &&
        Enum.IsDefined(Scan) && Enum.IsDefined(Collector) && Enum.IsDefined(Plant) && Enum.IsDefined(Power) && Enum.IsDefined(Shed);

    public int ExtraDraw() => (Collector == Tractor.Wide ? 5 : 0) + (Scan == SurveyBand.Deep ? 4 : 0) +
        (Plant switch { Processing.Batch => 5, Processing.Cold => 3, _ => 0 });

    public float Thrust() => (Drive switch { DriveTrim.Economy => .85f, DriveTrim.Sprint => 1.2f, _ => 1f }) *
        (Power switch { PowerBus.Engines => 1.25f, PowerBus.Balanced => 1f, _ => .85f });
    public float DriveHeat() => Drive switch { DriveTrim.Economy => .55f, DriveTrim.Sprint => 1.65f, _ => 1f };
    public float Turn() => Steering switch { Gyros.Precision => .8f, Gyros.Agile => 1.2f, _ => 1f };
    public float Slew() => Steering switch { Gyros.Precision => 1.5f, Gyros.Agile => .7f, _ => 1f };
    public float Recharge() => Power switch { PowerBus.Shields => 1.5f, PowerBus.Balanced => 1f, _ => .75f };
    public float CutRate(bool trace) => (Cutter switch
    {
        Optics.Longwave => .8f, Optics.Fracture => 1.3f, Optics.Assay => trace ? 1.65f : .7f, _ => 1f
    }) * (Power switch { PowerBus.Industry => 1.3f, PowerBus.Balanced => 1f, _ => .8f });
    public float CutHeat() => Cutter switch { Optics.Fracture => 1.4f, Optics.Longwave => .9f, _ => 1f };
    public int Reach(Module beam) => (beam switch
    {
        Module.DeepBeam => 362, Module.SplitBeam => 314, Module.ForkCutter => 244,
        Module.VeinSieve => 292, Module.HaulBeam => 395, _ => 278
    }) +
        (Cutter switch { Optics.Longwave => 120, Optics.Fracture => -70, _ => 0 });
    public int Range(Module scanner) => Catalog.Part(scanner).Rating * (Scan switch
        { SurveyBand.Deep => 135, SurveyBand.Rapid => 70, _ => 100 }) / 100;
    public int ScanTicks() => Scan switch { SurveyBand.Deep => 126, SurveyBand.Rapid => 38, _ => 80 };
    public int Radius() => Collector switch { Tractor.Wide => 202, Tractor.Heavy => 92, _ => 128 };
    public float Pull() => Collector switch { Tractor.Wide => .65f, Tractor.Heavy => 1.8f, _ => 1f };
}

public sealed record RoutePower(ShipId Ship, PowerBus Power) : Command;

public sealed partial class Campaign
{
    private ActionResult SwitchBus(RoutePower cmd)
    {
        if (!Enum.IsDefined(cmd.Power) || Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Choose a Freehold ship and a valid power bus.");
        ship.Fit = ship.Fit with { Tune = ship.Fit.Tune with { Power = cmd.Power } };
        return ActionResult.Accept($"Power distribution · {cmd.Power}");
    }

    public const int HeatGuardThreshold = 88;
    public static HeatGuard Suspended(Ship ship) => ship.Heat >= HeatGuardThreshold ? ship.ShedGuard : HeatGuard.Manual;

    public static int CrewCut(Ship ship)
    {
        ref readonly var fit = ref ship.FitRef;
        var rate = Math.Max(1, Catalog.Part(fit.Beam).Rating / 6) * Catalog.Mounts(ship.Hull).Cutters;
        return Math.Max(1, (int)MathF.Round(rate * fit.Cutting(false) * OverheatOutputMultiplier(ship, Slot.Beam)));
    }
}

using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum RigKit { Empty, Radiator, Brake, Aperture, Winch, Resonator, Charger, PointDefence }
public readonly record struct RigSpec(string Name, string Effect, int Calibration, int Draw, int Mass, int Price);

public readonly record struct RigPair(RigKit Port, RigKit Starboard)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RigKit Dorsal { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DorsalOffline { get; init; }
    public bool PortOffline { get; init; }
    public bool StarboardOffline { get; init; }

    public static readonly RigKit[] Kits = Enum.GetValues<RigKit>();
    public static int Limit(Hull hull) => hull switch { Hull.Rig => 3, Hull.Miner or Hull.Dredger => 6, Hull.Frigate or Hull.Capital => 5, _ => 4 };

    public static RigSpec Spec(RigKit kit) => kit switch
    {
        RigKit.Radiator => new("Fin radiator", "+5 cooling before heat scaling", 2, 2, 9, 160),
        RigKit.Brake => new("Brake vanes", "Faster active braking", 1, 3, 6, 95),
        RigKit.Aperture => new("Lens rail", "+170 u survey reach", 1, 4, 4, 125),
        RigKit.Winch => new("Haul winch", "+55 u tractor reach", 2, 5, 7, 175),
        RigKit.Resonator => new("Cut stabilizer", "+25% extraction rate", 3, 7, 11, 285),
        RigKit.Charger => new("Charge bank", "+30% shield recovery", 2, 5, 10, 220),
        RigKit.PointDefence => new("Point defence", "40% to down a bolt within 150 u", 3, 6, 8, 260),
        _ => new("Empty", "Free mount", 0, 0, 0, 0)
    };

    public bool Valid(Hull hull) => Valid() && (Dorsal == RigKit.Empty || Catalog.Mounts(hull).Utilities == 3);
    public bool Valid() => Enum.IsDefined(Dorsal) &&
        (Dorsal == RigKit.Empty ? !DorsalOffline : Dorsal != Port && Dorsal != Starboard) && Enum.IsDefined(Port) && Enum.IsDefined(Starboard) &&
        (Port != RigKit.Empty ? Port != Starboard : !PortOffline) && (Starboard != RigKit.Empty || !StarboardOffline);
    public bool Has(RigKit kit) => Port == kit && !PortOffline || Starboard == kit && !StarboardOffline || Dorsal == kit && !DorsalOffline;
    public RigPair Mount(bool port, RigKit kit)
    {
        var left = port ? kit : Port == kit ? RigKit.Empty : Port;
        var right = !port ? kit : Starboard == kit ? RigKit.Empty : Starboard;
        return Set(left, right, Dorsal == kit ? RigKit.Empty : Dorsal);
    }
    public RigPair MountDorsal(RigKit kit) =>
        Set(Port == kit ? RigKit.Empty : Port, Starboard == kit ? RigKit.Empty : Starboard, kit);

    private RigPair Set(RigKit left, RigKit right, RigKit dorsal) => new(left, right)
    {
        Dorsal = dorsal,
        PortOffline = left == Port && PortOffline,
        StarboardOffline = right == Starboard && StarboardOffline,
        DorsalOffline = dorsal == Dorsal && DorsalOffline
    };
    public int Draw() => (PortOffline ? 0 : Spec(Port).Draw) + (StarboardOffline ? 0 : Spec(Starboard).Draw)
        + (DorsalOffline ? 0 : Spec(Dorsal).Draw);
    public int Mass() => Spec(Port).Mass + Spec(Starboard).Mass + Spec(Dorsal).Mass;
    public int Price() => Spec(Port).Price + Spec(Starboard).Price + Spec(Dorsal).Price;
    public int Calibration() => Spec(Port).Calibration + Spec(Starboard).Calibration + Spec(Dorsal).Calibration;
    public int Cooling() => Has(RigKit.Radiator) ? 5 : 0;
    public float Brake(float stock) => Has(RigKit.Brake) ? .912f : stock;
    public float Recharge() => Has(RigKit.Charger) ? 1.3f : 1;
}

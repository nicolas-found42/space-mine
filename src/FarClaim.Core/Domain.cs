using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Identifiers expose a stable total order so simulation code can sort keys instead of leaning on hash order.
public readonly record struct SectorId(int Value)
{
    public int CompareTo(SectorId other) => Value.CompareTo(other.Value);
}
public readonly record struct ShipId(int Value)
{
    public int CompareTo(ShipId other) => Value.CompareTo(other.Value);
}
public readonly record struct RockId(int Value)
{
    public int CompareTo(RockId other) => Value.CompareTo(other.Value);
}

public enum Banner { Freehold, Meridian, Cinder, Vesper }
public enum Material { Ore, Silica, Ice, Alloy, Cells, Relics }
public enum Biome { Cinders, Veil, Shards, Gas, Dark }
public enum Hull { Rig, Miner, Hauler, Escort, Frigate, Capital, Surveyor, Dredger, Lighter }
public enum Slot { Drive, Beam, Hold, Core, Scanner, Shield, Gun, Plant }
public enum Module
{
    Vernier, Torch, VectorDrive, StarterBeam, SplitBeam, DeepBeam, Rack, ExpandedRack,
    ShieldedRack, Dynamo, HotCore, FluxCore, Echo, SurveyArray, Bubble, Bulwark,
    Coilgun, ArcLance, Scattergun, Smelter, Fractionator,
    // Keep existing save and blueprint IDs stable.
    ForkCutter, VeinSieve, HaulBeam, PrismDriver, StasisOrb, ShieldLeech
}
public enum Facility { Exchange, Refinery, Depot, Shipyard, Battery, Relay }
[Flags]
public enum Facilities { None = 0, Exchange = 1, Refinery = 2, Depot = 4, Shipyard = 8, Battery = 16, Relay = 32 }
public enum Duty { Standby, Mine, Haul, Patrol, Assault, Escort, Salvage, Found }
public enum Voyage { Idle, Departing, InLane, Working, Delivering, Waiting }
public enum Relation { Trade, Neutral, War }
public enum NoticeKind { Info, Dock, Scan, Beam, Shot, Hit, Break, Collect, Trade, Jump, Alert, Claim, Undock }

// NOTE: everything added to the value types below is a method or a static member on purpose. Instance
// properties would leak into System.Text.Json payloads and record ToString() output; methods cannot.
public readonly record struct Load(int Ore = 0, int Silica = 0, int Ice = 0, int Alloy = 0, int Cells = 0, int Relics = 0)
{
    // Material values are contiguous 0..KindCount-1, so `for (i < KindCount) load[(Material)i]` is the
    // allocation-free, deterministically ordered way to walk a load.
    public const int KindCount = 6;

    public static Load Empty => default;

    // Saturates rather than wraps: a wrapped total reads as a negative (i.e. empty) hold and would let
    // capacity checks wave through unlimited cargo.
    public int Total => Saturate(Sum());

    public int this[Material material] => material switch
    {
        Material.Ore => Ore, Material.Silica => Silica, Material.Ice => Ice,
        Material.Alloy => Alloy, Material.Cells => Cells, Material.Relics => Relics,
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    // Signed on purpose (negative quantity withdraws). Arithmetic saturates at the int range so an
    // overflowing deposit can never flip a stockpile negative.
    public Load Add(Material material, int quantity) => material switch
    {
        Material.Ore => this with { Ore = Saturate((long)Ore + quantity) },
        Material.Silica => this with { Silica = Saturate((long)Silica + quantity) },
        Material.Ice => this with { Ice = Saturate((long)Ice + quantity) },
        Material.Alloy => this with { Alloy = Saturate((long)Alloy + quantity) },
        Material.Cells => this with { Cells = Saturate((long)Cells + quantity) },
        Material.Relics => this with { Relics = Saturate((long)Relics + quantity) },
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    public bool Covers(Load cost) => Ore >= cost.Ore && Silica >= cost.Silica && Ice >= cost.Ice &&
        Alloy >= cost.Alloy && Cells >= cost.Cells && Relics >= cost.Relics;

    public static Load operator +(Load a, Load b) =>
        new(Saturate((long)a.Ore + b.Ore), Saturate((long)a.Silica + b.Silica), Saturate((long)a.Ice + b.Ice),
            Saturate((long)a.Alloy + b.Alloy), Saturate((long)a.Cells + b.Cells), Saturate((long)a.Relics + b.Relics));
    public static Load operator -(Load a, Load b) =>
        new(Saturate((long)a.Ore - b.Ore), Saturate((long)a.Silica - b.Silica), Saturate((long)a.Ice - b.Ice),
            Saturate((long)a.Alloy - b.Alloy), Saturate((long)a.Cells - b.Cells), Saturate((long)a.Relics - b.Relics));

    // Batch pricing (unit cost x count); saturates so an absurd count cannot wrap into a cheap or negative bill.
    public static Load operator *(Load a, int count) =>
        new(Saturate((long)a.Ore * count), Saturate((long)a.Silica * count), Saturate((long)a.Ice * count),
            Saturate((long)a.Alloy * count), Saturate((long)a.Cells * count), Saturate((long)a.Relics * count));

    public static Load Of(Material material, int quantity) => default(Load).Add(material, quantity);

    public static Load Min(Load a, Load b) =>
        new(Math.Min(a.Ore, b.Ore), Math.Min(a.Silica, b.Silica), Math.Min(a.Ice, b.Ice),
            Math.Min(a.Alloy, b.Alloy), Math.Min(a.Cells, b.Cells), Math.Min(a.Relics, b.Relics));
    public static Load Max(Load a, Load b) =>
        new(Math.Max(a.Ore, b.Ore), Math.Max(a.Silica, b.Silica), Math.Max(a.Ice, b.Ice),
            Math.Max(a.Alloy, b.Alloy), Math.Max(a.Cells, b.Cells), Math.Max(a.Relics, b.Relics));

    public bool IsEmpty() => (Ore | Silica | Ice | Alloy | Cells | Relics) == 0;

    // OR-ing the components propagates any sign bit, so one comparison checks all six.
    public bool IsNonNegative() => (Ore | Silica | Ice | Alloy | Cells | Relics) >= 0;

    // Repairs a load read from an old or hand-edited save: debts become zero, nothing else changes.
    public Load ClampNonNegative() =>
        new(Math.Max(Ore, 0), Math.Max(Silica, 0), Math.Max(Ice, 0), Math.Max(Alloy, 0), Math.Max(Cells, 0), Math.Max(Relics, 0));

    public Load WithAmount(Material material, int quantity) => material switch
    {
        Material.Ore => this with { Ore = quantity },
        Material.Silica => this with { Silica = quantity },
        Material.Ice => this with { Ice = quantity },
        Material.Alloy => this with { Alloy = quantity },
        Material.Cells => this with { Cells = quantity },
        Material.Relics => this with { Relics = quantity },
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    // What is still missing to pay `cost`, per material (never negative). Empty means the cost is covered.
    public Load Shortfall(Load cost) =>
        new(Missing(Ore, cost.Ore), Missing(Silica, cost.Silica), Missing(Ice, cost.Ice),
            Missing(Alloy, cost.Alloy), Missing(Cells, cost.Cells), Missing(Relics, cost.Relics));

    // Atomic payment: either the whole cost leaves or nothing does. A cost with a negative component is
    // refused outright, because "paying" it would mint that material out of thin air.
    public bool TryPay(Load cost, out Load remainder)
    {
        if (!cost.IsNonNegative() || !Covers(cost))
        {
            remainder = this;
            return false;
        }
        remainder = this - cost;
        return true;
    }

    // Atomic single-material withdrawal; never drives the component below zero.
    public bool TryRemove(Material material, int quantity, out Load remainder)
    {
        remainder = this;
        if (quantity < 0 || !DomainGuard.IsDefined(material) || this[material] < quantity) return false;
        remainder = Add(material, -quantity);
        return true;
    }

    // All-or-nothing deposit against a total capacity.
    public bool TryAdd(Material material, int quantity, int capacity, out Load result)
    {
        result = this;
        if (quantity < 0 || !DomainGuard.IsDefined(material)) return false;
        if (Sum() + quantity > capacity || (long)this[material] + quantity > int.MaxValue) return false;
        result = Add(material, quantity);
        return true;
    }

    // Partial deposit: accepts as much of `requested` as fits under `capacity` and reports the accepted
    // amount, so the caller can leave the exact remainder at the source instead of silently dropping it.
    public Load AddUpTo(Material material, int requested, int capacity, out int accepted)
    {
        accepted = 0;
        if (requested <= 0 || !DomainGuard.IsDefined(material)) return this;
        long fit = Math.Min(requested, Math.Min(capacity - Sum(), (long)int.MaxValue - this[material]));
        if (fit <= 0) return this;
        accepted = (int)fit;
        return Add(material, accepted);
    }

    // Conserving move between two loads: the amount leaving `from` is exactly the amount entering `to`,
    // limited by the request, the source stock, the destination's free capacity and the int range.
    // Pass int.MaxValue as toCapacity for an uncapped destination. Returns the amount moved.
    public static int Transfer(ref Load from, ref Load to, Material material, int requested, int toCapacity)
    {
        if (requested <= 0 || !DomainGuard.IsDefined(material)) return 0;
        long room = Math.Min(toCapacity - to.Sum(), (long)int.MaxValue - to[material]);
        long moved = Math.Min(Math.Min(requested, from[material]), room);
        if (moved <= 0) return 0;
        int amount = (int)moved;
        from = from.Add(material, -amount);
        to = to.Add(material, amount);
        return amount;
    }

    // How many whole copies of `unitCost` this load can pay for. A free cost returns int.MaxValue;
    // a malformed (negative) cost returns 0 so it can never be bought in bulk.
    public int MaxMultiples(Load unitCost)
    {
        if (!unitCost.IsNonNegative()) return 0;
        int best = int.MaxValue;
        for (int i = 0; i < KindCount; i++)
        {
            var material = (Material)i;
            int cost = unitCost[material];
            if (cost == 0) continue;
            int have = this[material];
            if (have < cost) return 0;
            best = Math.Min(best, have / cost);
        }
        return best;
    }

    // Exact rational scaling (numerator/denominator), truncating toward zero so scaling can only ever
    // lose a fraction of a unit, never fabricate one. Integer math keeps it bit-identical everywhere.
    public Load Scale(int numerator, int denominator)
    {
        if (numerator < 0) throw new ArgumentOutOfRangeException(nameof(numerator));
        if (denominator <= 0) throw new ArgumentOutOfRangeException(nameof(denominator));
        return new(Part(Ore, numerator, denominator), Part(Silica, numerator, denominator), Part(Ice, numerator, denominator),
            Part(Alloy, numerator, denominator), Part(Cells, numerator, denominator), Part(Relics, numerator, denominator));
    }

    // Splits off at most `limit` units, spread proportionally across materials (largest-remainder method,
    // ties resolved in Material order). Invariants: taken + left == this, and taken.Total == min(limit, Total).
    // Suits capped pickups, partial jettison and proportional cargo loss.
    public void Apportion(int limit, out Load taken, out Load left)
    {
        taken = default;
        left = this;
        if (limit <= 0 || !IsNonNegative()) return;

        long total = Sum();
        if (total <= limit)
        {
            taken = this;
            left = default;
            return;
        }

        Span<int> have = stackalloc int[KindCount] { Ore, Silica, Ice, Alloy, Cells, Relics };
        Span<int> take = stackalloc int[KindCount];
        Span<long> remainder = stackalloc long[KindCount];
        long assigned = 0;
        for (int i = 0; i < KindCount; i++)
        {
            long share = (long)have[i] * limit; // < 2^62, cannot overflow
            take[i] = (int)(share / total);
            remainder[i] = share % total;
            assigned += take[i];
        }

        // Floor shares leave fewer than KindCount units unassigned; hand them to the largest remainders.
        for (long spare = limit - assigned; spare > 0; spare--)
        {
            int best = -1;
            for (int i = 0; i < KindCount; i++)
            {
                if (remainder[i] > 0 && (best < 0 || remainder[i] > remainder[best])) best = i;
            }
            if (best < 0) break;
            take[best]++;
            remainder[best] = 0;
        }

        taken = new Load(take[0], take[1], take[2], take[3], take[4], take[5]);
        left = this - taken;
    }

    // Largest positive component; ties resolve to the lowest Material value.
    public bool TryGetDominant(out Material material)
    {
        material = default;
        int best = 0;
        for (int i = 0; i < KindCount; i++)
        {
            int quantity = this[(Material)i];
            if (quantity > best)
            {
                best = quantity;
                material = (Material)i;
            }
        }
        return best > 0;
    }

    // Player-facing summary such as "12 Ore, 3 Ice". Allocates; meant for notices and results, not ticks.
    public string Describe()
    {
        if (IsEmpty()) return "nothing";
        var text = new System.Text.StringBuilder(48);
        for (int i = 0; i < KindCount; i++)
        {
            var material = (Material)i;
            int quantity = this[material];
            if (quantity == 0) continue;
            if (text.Length > 0) text.Append(", ");
            text.Append(quantity.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(' ').Append(DomainGuard.Name(material));
        }
        return text.ToString();
    }

    private long Sum() => (long)Ore + Silica + Ice + Alloy + Cells + Relics;

    private static int Saturate(long value) =>
        value > int.MaxValue ? int.MaxValue : value < int.MinValue ? int.MinValue : (int)value;

    private static int Missing(int have, int cost) => Saturate(Math.Max(0L, (long)cost - have));

    private static int Part(int quantity, int numerator, int denominator) =>
        Saturate((long)quantity * numerator / denominator);
}

public readonly record struct Fitting(Module Drive, Module Beam, Module Hold, Module Core, Module Scanner,
    Module Shield, Module Gun, Module? Plant = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ShipTuning Tune { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Livery Paintwork { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public CrewPlan CrewPlan { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RigPair Rigs { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public CargoSystems CargoGear { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ShipFrame Frame { get; init; }

    public int AddedMass() => Frame.Total().Mass + Rigs.Mass() + CargoGear.Mass();
    public int AddedDraw() => Frame.Total().Draw + Tune.ExtraDraw() + Rigs.Draw() + CargoGear.Draw();
    public int AddedPrice() => Frame.Total().Price + Rigs.Price() + CargoGear.Price();
    public int AddedCooling() => Frame.Total().Cooling + Rigs.Cooling();

    public int ScanRadius() => Tune.Range(Scanner) + (Rigs.Has(RigKit.Aperture) ? 170 : 0);
    public int TractorRadius() => Tune.Radius() + (Rigs.Has(RigKit.Winch) ? 55 : 0);
    public float Cutting(bool trace) => Tune.CutRate(trace) * (Rigs.Has(RigKit.Resonator) ? 1.25f : 1f);

    public Module? At(Slot slot) => slot switch
    {
        Slot.Drive => Drive, Slot.Beam => Beam, Slot.Hold => Hold, Slot.Core => Core, Slot.Scanner => Scanner,
        Slot.Shield => Shield, Slot.Gun => Gun, Slot.Plant => Plant,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    // Unchecked by contract: places any part in any slot. Use TryInstall when the part comes from input.
    public Fitting With(Slot slot, Module part) => slot switch
    {
        Slot.Drive => this with { Drive = part }, Slot.Beam => this with { Beam = part },
        Slot.Hold => this with { Hold = part }, Slot.Core => this with { Core = part },
        Slot.Scanner => this with { Scanner = part }, Slot.Shield => this with { Shield = part },
        Slot.Gun => this with { Gun = part }, Slot.Plant => this with { Plant = part },
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    // Fittings and saved projectiles share this slot check.
    public static bool TrySlotOf(Module part, out Slot slot)
    {
        switch (part)
        {
            case Module.Vernier: case Module.Torch: case Module.VectorDrive:
                slot = Slot.Drive; return true;
            case Module.StarterBeam: case Module.SplitBeam: case Module.DeepBeam:
            case Module.ForkCutter: case Module.VeinSieve: case Module.HaulBeam:
                slot = Slot.Beam; return true;
            case Module.Rack: case Module.ExpandedRack: case Module.ShieldedRack:
                slot = Slot.Hold; return true;
            case Module.Dynamo: case Module.HotCore: case Module.FluxCore:
                slot = Slot.Core; return true;
            case Module.Echo: case Module.SurveyArray:
                slot = Slot.Scanner; return true;
            case Module.Bubble: case Module.Bulwark:
                slot = Slot.Shield; return true;
            case Module.Coilgun: case Module.ArcLance: case Module.Scattergun:
            case Module.PrismDriver: case Module.StasisOrb: case Module.ShieldLeech:
                slot = Slot.Gun; return true;
            case Module.Smelter: case Module.Fractionator:
                slot = Slot.Plant; return true;
            default:
                if (Catalog.TryPart(part, out var extra)) { slot = extra!.Slot; return true; }
                slot = default; return false;
        }
    }

    public static bool Fits(Slot slot, Module part) => TrySlotOf(part, out var home) && home == slot;

    // Routes the part to its own slot. An unknown module leaves the fitting untouched and returns false,
    // so a bad Equip command can never overwrite a drive with a gun.
    public bool TryInstall(Module part, out Fitting result)
    {
        if (!TrySlotOf(part, out var slot))
        {
            result = this;
            return false;
        }
        result = With(slot, part);
        return true;
    }

    public bool Has(Module part) =>
        Drive == part || Beam == part || Hold == part || Core == part || Scanner == part ||
        Shield == part || Gun == part || Plant == part;

    public bool HasPlant() => Plant.HasValue;

    public Fitting WithoutPlant() => this with { Plant = null, Tune = Tune with { Plant = Processing.Manual } };

    // True when every slot holds a module of its own class. default(Fitting) is NOT coherent (it reads as
    // a Vernier in all seven mandatory slots), which makes this a cheap check for an uninitialised fitting.
    public bool IsCoherent() => !TryFindMisfit(out _);

    // First slot, in Slot order, whose module does not belong there.
    public bool TryFindMisfit(out Slot slot)
    {
        if (!Fits(Slot.Drive, Drive)) { slot = Slot.Drive; return true; }
        if (!Fits(Slot.Beam, Beam)) { slot = Slot.Beam; return true; }
        if (!Fits(Slot.Hold, Hold)) { slot = Slot.Hold; return true; }
        if (!Fits(Slot.Core, Core)) { slot = Slot.Core; return true; }
        if (!Fits(Slot.Scanner, Scanner)) { slot = Slot.Scanner; return true; }
        if (!Fits(Slot.Shield, Shield)) { slot = Slot.Shield; return true; }
        if (!Fits(Slot.Gun, Gun)) { slot = Slot.Gun; return true; }
        if (Plant is { } plant && !Fits(Slot.Plant, plant)) { slot = Slot.Plant; return true; }
        slot = default;
        return false;
    }

    // Number of slots that differ; refit cost and time scale with this, not with the whole loadout.
    public int CountDifferences(Fitting other) =>
        Frame.Changes(other.Frame) + (CargoGear.Bay != other.CargoGear.Bay ? 1 : 0) +
        (Drive != other.Drive ? 1 : 0) + (Beam != other.Beam ? 1 : 0) + (Hold != other.Hold ? 1 : 0) +
        (Core != other.Core ? 1 : 0) + (Scanner != other.Scanner ? 1 : 0) + (Shield != other.Shield ? 1 : 0) +
        (Gun != other.Gun ? 1 : 0) + (Plant != other.Plant ? 1 : 0) +
        (Rigs.Port != other.Rigs.Port ? 1 : 0) + (Rigs.Starboard != other.Rigs.Starboard ? 1 : 0) +
        (Rigs.Dorsal != other.Rigs.Dorsal ? 1 : 0);
}

public readonly record struct Radio(string Text, NoticeKind Kind, long Tick)
{
    // default(Radio) carries a null Text; this never does.
    public string TextOrEmpty() => Text ?? string.Empty;

    public bool IsBlank() => string.IsNullOrWhiteSpace(Text);

    public bool IsUrgent() => Kind == NoticeKind.Alert;

    // Ticks since the notice was raised. A notice stamped in the future (clock rewound by a reload) reads
    // as age 0, and an overflowing difference saturates, so log pruning never sees a negative age.
    public long Age(long now)
    {
        if (now <= Tick) return 0;
        long age = unchecked(now - Tick);
        return age < 0 ? long.MaxValue : age;
    }

    public bool IsStale(long now, long lifetime) => Age(now) > Math.Max(lifetime, 0);
}

public enum ImpactOutcome { None, Scrape, Shield, ShieldBreak, Hull }
public enum BeamOutcome { OpenRay, RockCut, PrecisionCut, StripCut, CorePulse, HullStop, CargoStop, CargoPush, CargoPull }
public enum BeamLane { Center, Port, Starboard }
public readonly record struct DriveSample(float Thrust, float Brake, float Reverse = 0, float Strafe = 0, bool Boosting = false);

public readonly record struct Signal(NoticeKind Kind, Vector2 From, Vector2 To, Banner Banner, Material Material = Material.Ore)
{
    public float? ScanHeading { get; init; }
    public Module? Emitter { get; init; }
    public ShipId? Source { get; init; }
    public ShipId? Subject { get; init; }
    public ImpactOutcome Impact { get; init; }
    public BeamOutcome Beam { get; init; }
    public BeamLane Lane { get; init; }
    public bool Auxiliary { get; init; }
    // Hull sections breaking away in a Break signal about a ship, one bit per HullSection.
    public byte Sections { get; init; }

    public bool IsFinite() => DomainGuard.IsFinite(From) && DomainGuard.IsFinite(To);

    public float LengthSquared() => Vector2.DistanceSquared(From, To);

    // Unit vector From -> To, or Vector2.Zero when the endpoints coincide or are not finite.
    public Vector2 Direction()
    {
        DomainGuard.TryNormalize(To - From, out var unit);
        return unit;
    }

    // Collapses non-finite endpoints onto the other endpoint (or the origin) so a single NaN position
    // cannot poison every renderer and listener downstream.
    public Signal Sanitized()
    {
        bool fromOk = DomainGuard.IsFinite(From), toOk = DomainGuard.IsFinite(To);
        if (fromOk && toOk) return this;
        var from = fromOk ? From : toOk ? To : Vector2.Zero;
        return this with { From = from, To = toOk ? To : from };
    }
}

public enum FlightAssist { Coast, Free, Course }

public readonly record struct FlightInput(float Turn, float Thrust, bool Brake, bool Scan, bool Mine, bool Fire,
    Vector2? Aim = null, bool Assay = false, bool Pulse = false, bool Strip = false, bool Skim = false,
    float Strafe = 0, FlightAssist Assist = FlightAssist.Coast, bool Boost = false, bool Travel = false, bool Retro = false,
    bool Drift = false, bool Dash = false, bool Vent = false)
{
    [JsonIgnore]
    public bool ManualOverride => Turn != 0 || Thrust != 0 || Strafe != 0 || Brake || Retro || Boost || Travel || Drift || Dash || Aim != null;

    // When set, Strafe is screen right and Thrust is screen up until the drive resolves the turn.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ScreenRelative { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? WeaponBearing { get; init; }

    public static FlightInput Neutral => default;

    public bool IsFinite() =>
        (WeaponBearing is not { } angle || float.IsFinite(angle)) &&
        float.IsFinite(Strafe) && float.IsFinite(Turn) && float.IsFinite(Thrust) && (Aim is not { } aim || DomainGuard.IsFinite(aim));

    // Input boundary hardening: NaN axes become 0, axes clamp to [-1, 1] (so +/-Infinity is full
    // deflection), and a non-finite aim point is dropped. Idempotent.
    public FlightInput Sanitized() => this with
    {
        WeaponBearing = WeaponBearing is { } angle && float.IsFinite(angle) ? angle : null,
        Turn = Axis(Turn),
        Strafe = Axis(Strafe),
        Thrust = Axis(Thrust),
        Aim = Aim is { } aim && DomainGuard.IsFinite(aim) ? Aim : null
    };

    // Rescaled deadzone: output is 0 inside the zone and ramps continuously from 0 at its edge to full
    // deflection at 1. A plain cutoff would step from 0 straight to `deadzone` and make fine trim impossible.
    public FlightInput WithDeadzone(float deadzone)
    {
        float zone = float.IsNaN(deadzone) ? 0f : Math.Clamp(deadzone, 0f, 0.95f);
        return this with { Turn = Rescale(Axis(Turn), zone), Strafe = Rescale(Axis(Strafe), zone), Thrust = Rescale(Axis(Thrust), zone) };
    }

    public bool IsIdle() =>
        Axis(Strafe) == 0f && Axis(Turn) == 0f && Axis(Thrust) == 0f && !Boost && !Travel && !Retro && !Drift && !Dash && !Vent && !Brake && !Scan && !Mine && !Fire && !Assay && !Pulse && !Strip && !Skim;

    public bool TryGetAim(out Vector2 aim)
    {
        if (Aim is { } point && DomainGuard.IsFinite(point))
        {
            aim = point;
            return true;
        }
        aim = default;
        return false;
    }

    // Unit vector from `origin` toward the aim point. False (and Vector2.Zero) when there is no usable aim
    // or the aim sits on the origin, so callers keep their previous heading instead of normalising zero.
    public bool TryGetAimDirection(Vector2 origin, out Vector2 direction)
    {
        if (TryGetAim(out var aim)) return DomainGuard.TryNormalize(aim - origin, out direction);
        direction = Vector2.Zero;
        return false;
    }

    private static float Axis(float value) => float.IsNaN(value) ? 0f : Math.Clamp(value, -1f, 1f);

    private static float Rescale(float value, float zone)
    {
        float magnitude = MathF.Abs(value);
        return magnitude <= zone ? 0f : MathF.CopySign((magnitude - zone) / (1f - zone), value);
    }
}

public readonly record struct Order(Duty Duty, SectorId Source, SectorId Destination, Material Material = Material.Ore, bool SettleAtExchange = false,
    bool ProspectNearby = false, int StockTarget = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ShipId? Ward = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] OrderAutonomy Autonomy = default,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MiningPick Pick = MiningPick.Grade,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Refine = false)
{
    public static Order StandbyAt(SectorId sector) => new(Duty.Standby, sector, sector);

    public bool IsLocal() => Source == Destination;

    public bool Touches(SectorId sector) => Source == sector || Destination == sector;

    public bool IsCombat() => Duty is Duty.Patrol or Duty.Assault or Duty.Escort;

    public bool IsIndustrial() => Duty is Duty.Mine or Duty.Haul or Duty.Salvage;

    // The return leg of a route.
    public Order Reversed() => this with { Source = Destination, Destination = Source };

    // Structural check only: catches enum values outside the declared range (tampered or newer saves)
    // before they reach a switch that would throw halfway through a state change.
    public ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Duty) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Duty), (int)Duty))
        : !DomainGuard.IsDefined(Material) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Material), (int)Material))
        : Ward is not null && Duty != Duty.Escort ? ActionResult.Reject("Only an escort can name a ward.")
        : !Campaign.IsDefinedPick(Pick) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Pick), (int)Pick))
        : Campaign.RefineShapeBlocker(this) is { } refine ? ActionResult.Reject(refine)
        : !Autonomy.ValidFor(this) ? ActionResult.Reject("Autonomy mode or quantity does not match the standing order.")
        : ActionResult.Accept(string.Empty);
}

public readonly record struct ActionResult(bool Ok, string Message)
{
    public static ActionResult Reject(string message) => new(false, message ?? string.Empty);
    public static ActionResult Accept(string message) => new(true, message ?? string.Empty);

    public static ActionResult Require(bool condition, string failure) =>
        condition ? Accept(string.Empty) : Reject(failure);

    // Names exactly what is missing, e.g. "Short 5 Alloy, 2 Cells." A negative cost is rejected as invalid.
    public static ActionResult RequireCovers(Load have, Load cost)
    {
        if (!cost.IsNonNegative()) return Reject("Invalid cost.");
        return have.Covers(cost) ? Accept(string.Empty) : Reject("Short " + have.Shortfall(cost).Describe() + ".");
    }

    // default(ActionResult) carries a null Message; this never does.
    public string MessageOrEmpty() => Message ?? string.Empty;

    // Short-circuit chaining for precondition lists: the first rejection wins and later checks are
    // skipped, so every check runs before any state is mutated.
    public ActionResult Then(ActionResult next) => Ok ? next : this;
}

[JsonPolymorphic]
[JsonDerivedType(typeof(SetCertifiedDuty), "SetCertifiedDuty")]
[JsonDerivedType(typeof(EstablishTenderGroup), "EstablishTenderGroup")]
[JsonDerivedType(typeof(OrderTenderDelivery), "OrderTenderDelivery")]
[JsonDerivedType(typeof(RecallTenderGroup), "RecallTenderGroup")]
[JsonDerivedType(typeof(Dock), "Dock")]
[JsonDerivedType(typeof(Jump), "Jump")]
[JsonDerivedType(typeof(FormWing), "FormWing")]
[JsonDerivedType(typeof(Exchange), "Exchange")]
[JsonDerivedType(typeof(Store), "Store")]
[JsonDerivedType(typeof(TradeHold), "TradeHold")]
[JsonDerivedType(typeof(ClaimContract), "ClaimContract")]
[JsonDerivedType(typeof(FileRatification), "FileRatification")]
[JsonDerivedType(typeof(FileCharter), "FileCharter")]
[JsonDerivedType(typeof(Equip), "Equip")]
[JsonDerivedType(typeof(Commission), "Commission")]
[JsonDerivedType(typeof(QueueHull), "QueueHull")]
[JsonDerivedType(typeof(CancelHull), "CancelHull")]
[JsonDerivedType(typeof(Assign), "Assign")]
[JsonDerivedType(typeof(Construct), "Construct")]
[JsonDerivedType(typeof(Upgrade), "Upgrade")]
[JsonDerivedType(typeof(Recruit), "Recruit")]
[JsonDerivedType(typeof(SwitchFlagship), "SwitchFlagship")]
[JsonDerivedType(typeof(Repair), "Repair")]
[JsonDerivedType(typeof(SetRelation), "SetRelation")]
[JsonDerivedType(typeof(SetBatteryPolicy), "SetBatteryPolicy")]
[JsonDerivedType(typeof(SignFreight), "SignFreight")]
[JsonDerivedType(typeof(LoadFreight), "LoadFreight")]
[JsonDerivedType(typeof(DeliverFreight), "DeliverFreight")]
[JsonDerivedType(typeof(CancelFreight), "CancelFreight")]
[JsonDerivedType(typeof(PledgeCorridor), "PledgeCorridor")]
[JsonDerivedType(typeof(Withdraw), "Withdraw")]
[JsonDerivedType(typeof(ResumeDuty), "ResumeDuty")]
[JsonDerivedType(typeof(TakePosting), "TakePosting")]
[JsonDerivedType(typeof(EndPosting), "EndPosting")]
[JsonDerivedType(typeof(ServicePlant), "ServicePlant")]
[JsonDerivedType(typeof(DeliverFuel), "DeliverFuel")]
[JsonDerivedType(typeof(AcknowledgeRecovery), "AcknowledgeRecovery")]
[JsonDerivedType(typeof(AcknowledgeEnding), "AcknowledgeEnding")]
[JsonDerivedType(typeof(AcceptRelief), "AcceptRelief")]
[JsonDerivedType(typeof(TollRefine), "TollRefine")]
[JsonDerivedType(typeof(CreateSquadron), "CreateSquadron")]
[JsonDerivedType(typeof(AssignSquadronLead), "AssignSquadronLead")]
[JsonDerivedType(typeof(AssignToSquadron), "AssignToSquadron")]
[JsonDerivedType(typeof(ReinforceSquadron), "ReinforceSquadron")]
[JsonDerivedType(typeof(SetAutoResumeWithdrawals), "SetAutoResumeWithdrawals")]
[JsonDerivedType(typeof(CatalogDesign), "CatalogDesign")]
[JsonDerivedType(typeof(SaveFitDoctrine), "SaveFitDoctrine")]
[JsonDerivedType(typeof(ApplyFitDoctrine), "ApplyFitDoctrine")]
[JsonDerivedType(typeof(DeleteDesign), "DeleteDesign")]
[JsonDerivedType(typeof(RenameShip), "RenameShip")]
[JsonDerivedType(typeof(InstallDesign), "InstallDesign")]
[JsonDerivedType(typeof(BuildDesign), "BuildDesign")]
[JsonDerivedType(typeof(RoutePower), "RoutePower")]
[JsonDerivedType(typeof(SupplyYard), "SupplyYard")]
[JsonDerivedType(typeof(LaunchCutter), "LaunchCutter")]
[JsonDerivedType(typeof(LaunchTender), "LaunchTender")]
[JsonDerivedType(typeof(SetCrest), "SetCrest")]
[JsonDerivedType(typeof(SetReplacement), "SetReplacement")]
[JsonDerivedType(typeof(PaintYard), "PaintYard")]
[JsonDerivedType(typeof(SwapParts), "SwapParts")]
[JsonDerivedType(typeof(UndoRefit), "UndoRefit")]
[JsonDerivedType(typeof(ToggleOverheat), "ToggleOverheat")]
[JsonDerivedType(typeof(BuyRepairPaste), "BuyRepairPaste")]
[JsonDerivedType(typeof(ApplyRepairPaste), "ApplyRepairPaste")]
[JsonDerivedType(typeof(SetShipDoctrine), "SetShipDoctrine")]
[JsonDerivedType(typeof(SetFocusTarget), "SetFocusTarget")]
[JsonDerivedType(typeof(SetTacticalPause), "SetTacticalPause")]
[JsonDerivedType(typeof(SetHubSpecialization), "SetHubSpecialization")]
[JsonDerivedType(typeof(DesignateCoreDepot), "DesignateCoreDepot")]
[JsonDerivedType(typeof(ArmReinforcement), "ArmReinforcement")]
[JsonDerivedType(typeof(RecruitOfficer), "RecruitOfficer")]
[JsonDerivedType(typeof(AssignOfficer), "AssignOfficer")]
[JsonDerivedType(typeof(ReassignLegacyOfficer), "ReassignLegacyOfficer")]
[JsonDerivedType(typeof(RewardOfficer), "RewardOfficer")]
[JsonDerivedType(typeof(UnlockDoctrineRank), "UnlockDoctrineRank")]
[JsonDerivedType(typeof(RespecDoctrines), "RespecDoctrines")]
[JsonDerivedType(typeof(SetOperatingPolicy), "SetOperatingPolicy")]
[JsonDerivedType(typeof(IssueDirective), "IssueDirective")]
[JsonDerivedType(typeof(LaunchScanProbe), "LaunchScanProbe")]
[JsonDerivedType(typeof(DispatchScout), "DispatchScout")]
[JsonDerivedType(typeof(SetSensorFocus), "SetSensorFocus")]
[JsonDerivedType(typeof(SendGoodwillMission), "SendGoodwillMission")]
[JsonDerivedType(typeof(StartRelicLab), "StartRelicLab")]
[JsonDerivedType(typeof(CancelRelicLab), "CancelRelicLab")]
[JsonDerivedType(typeof(AcceptOpportunity), "AcceptOpportunity")]
[JsonDerivedType(typeof(CancelOpportunity), "CancelOpportunity")]
[JsonDerivedType(typeof(ClaimBranchPrivilege), "ClaimBranchPrivilege")]
[JsonDerivedType(typeof(DeclineBranchPrivilege), "DeclineBranchPrivilege")]
[JsonDerivedType(typeof(SignAgreement), "SignAgreement")]
[JsonDerivedType(typeof(CancelAgreement), "CancelAgreement")]
[JsonDerivedType(typeof(PublishObservationReport), "PublishObservationReport")]
[JsonDerivedType(typeof(SellReport), "SellReport")]
[JsonDerivedType(typeof(ActOnReport), "ActOnReport")]
[JsonDerivedType(typeof(BindInsurance), "BindInsurance")]
[JsonDerivedType(typeof(RecoverInsuredProperty), "RecoverInsuredProperty")]
[JsonDerivedType(typeof(VerifySite), "VerifySite")]
[JsonDerivedType(typeof(ChooseSite), "ChooseSite")]
[JsonDerivedType(typeof(WorkSite), "WorkSite")]
[JsonDerivedType(typeof(AbandonSite), "AbandonSite")]
[JsonDerivedType(typeof(RelocateArtifact), "RelocateArtifact")]
[JsonDerivedType(typeof(StartTechnology), "StartTechnology")]
[JsonDerivedType(typeof(CancelTechnology), "CancelTechnology")]
[JsonDerivedType(typeof(RecoverLostOfficer), "RecoverLostOfficer")]
[JsonDerivedType(typeof(RecruitSettlementWorkers), "RecruitSettlementWorkers")]
[JsonDerivedType(typeof(TrainSettlementWorker), "TrainSettlementWorker")]
[JsonDerivedType(typeof(SignTreaty), "SignTreaty")]
[JsonDerivedType(typeof(PayRestitution), "PayRestitution")]
[JsonDerivedType(typeof(OrderCommission), "OrderCommission")]
[JsonDerivedType(typeof(CancelCommission), "CancelCommission")]
[JsonDerivedType(typeof(ConfigureDelegation), "ConfigureDelegation")]
[JsonDerivedType(typeof(SelectAmbition), "SelectAmbition")]
[JsonDerivedType(typeof(DeployRivalExpedition), "DeployRivalExpedition")]
[JsonDerivedType(typeof(RespondRivalSiteClaim), "RespondRivalSiteClaim")]
[JsonDerivedType(typeof(WithdrawRivalSiteClaim), "WithdrawRivalSiteClaim")]
[JsonDerivedType(typeof(PurchaseTechnologyLicense), "PurchaseTechnologyLicense")]
[JsonDerivedType(typeof(RevokeTechnologyLicense), "RevokeTechnologyLicense")]
[JsonDerivedType(typeof(OrderLicensedProduction), "OrderLicensedProduction")]
[JsonDerivedType(typeof(ReserveHullRecovery), "ReserveHullRecovery")]
[JsonDerivedType(typeof(CancelHullRecovery), "CancelHullRecovery")]
[JsonDerivedType(typeof(RegisterRecoveredSample), "RegisterRecoveredSample")]
[JsonDerivedType(typeof(ReverseEngineerSample), "ReverseEngineerSample")]
[JsonDerivedType(typeof(SellRecoveredSample), "SellRecoveredSample")]
[JsonDerivedType(typeof(InstallRecoveredSample), "InstallRecoveredSample")]
[JsonDerivedType(typeof(RecordTechnologyEvidence), "RecordTechnologyEvidence")]
[JsonDerivedType(typeof(StartTechnologyWithEvidence), "StartTechnologyWithEvidence")]
[JsonDerivedType(typeof(RelocateLabWork), "RelocateLabWork")]
[JsonDerivedType(typeof(RestoreStationSite), "RestoreStationSite")]
[JsonDerivedType(typeof(DismantleStationSite), "DismantleStationSite")]
[JsonDerivedType(typeof(RefitSiteLab), "RefitSiteLab")]
[JsonDerivedType(typeof(SurveyBeaconSite), "SurveyBeaconSite")]
[JsonDerivedType(typeof(LicenseBeaconSite), "LicenseBeaconSite")]
[JsonDerivedType(typeof(EstablishIceOutpost), "EstablishIceOutpost")]
[JsonDerivedType(typeof(DeliverIceOutpost), "DeliverIceOutpost")]
[JsonDerivedType(typeof(TriggerVolatileSiteSurge), "TriggerVolatileSiteSurge")]
[JsonDerivedType(typeof(RecoverVolatileSite), "RecoverVolatileSite")]
[JsonDerivedType(typeof(ResolveDistressSite), "ResolveDistressSite")]
[JsonDerivedType(typeof(PhaseFiveStartIncident), "PhaseFiveStartIncident")]
[JsonDerivedType(typeof(PhaseFiveSetIncidentApproach), "PhaseFiveSetIncidentApproach")]
[JsonDerivedType(typeof(PhaseFiveCommitIncidentBudget), "PhaseFiveCommitIncidentBudget")]
[JsonDerivedType(typeof(PhaseFivePurgeIncidentSector), "PhaseFivePurgeIncidentSector")]
[JsonDerivedType(typeof(PhaseFiveRecoverIncidentLosses), "PhaseFiveRecoverIncidentLosses")]
[JsonDerivedType(typeof(PhaseFiveWarnFluxFront), "PhaseFiveWarnFluxFront")]
[JsonDerivedType(typeof(PhaseFiveReportShortage), "PhaseFiveReportShortage")]
[JsonDerivedType(typeof(PhaseFiveReportLaborGrievance), "PhaseFiveReportLaborGrievance")]
[JsonDerivedType(typeof(PhaseFiveReportDisplacement), "PhaseFiveReportDisplacement")]
[JsonDerivedType(typeof(PhaseFiveEmergencyAction), "PhaseFiveEmergencyAction")]
[JsonDerivedType(typeof(PhaseFiveRegisterFuelLot), "PhaseFiveRegisterFuelLot")]
[JsonDerivedType(typeof(PhaseFiveContaminateFuelLot), "PhaseFiveContaminateFuelLot")]
[JsonDerivedType(typeof(PhaseFiveTraceFuelLot), "PhaseFiveTraceFuelLot")]
[JsonDerivedType(typeof(PhaseFiveAddReserve), "PhaseFiveAddReserve")]
[JsonDerivedType(typeof(PhaseFiveRecordIndustrialRisk), "PhaseFiveRecordIndustrialRisk")]
[JsonDerivedType(typeof(PhaseFiveReserveEvacuation), "PhaseFiveReserveEvacuation")]
[JsonDerivedType(typeof(PhaseFiveDepartEvacuation), "PhaseFiveDepartEvacuation")]
[JsonDerivedType(typeof(PhaseFiveInterruptEvacuation), "PhaseFiveInterruptEvacuation")]
[JsonDerivedType(typeof(PhaseFiveRescueEvacuee), "PhaseFiveRescueEvacuee")]
[JsonDerivedType(typeof(PhaseFiveAssignEvacuees), "PhaseFiveAssignEvacuees")]
[JsonDerivedType(typeof(PhaseFiveRequestReturn), "PhaseFiveRequestReturn")]
[JsonDerivedType(typeof(PhaseFiveCompleteResettlement), "PhaseFiveCompleteResettlement")]
[JsonDerivedType(typeof(PhaseFivePlanReconstruction), "PhaseFivePlanReconstruction")]
[JsonDerivedType(typeof(PhaseFiveBookGateCrossing), "PhaseFiveBookGateCrossing")]
[JsonDerivedType(typeof(PhaseFiveCommitGateCrossing), "PhaseFiveCommitGateCrossing")]
[JsonDerivedType(typeof(PhaseFiveCancelGateBooking), "PhaseFiveCancelGateBooking")]
[JsonDerivedType(typeof(PhaseFiveGateDamage), "PhaseFiveGateDamage")]
[JsonDerivedType(typeof(PhaseFiveGateDrain), "PhaseFiveGateDrain")]
[JsonDerivedType(typeof(PhaseFiveGateBlockade), "PhaseFiveGateBlockade")]
[JsonDerivedType(typeof(PhaseFiveGateRepair), "PhaseFiveGateRepair")]
[JsonDerivedType(typeof(PhaseFiveSetGateAccess), "PhaseFiveSetGateAccess")]
[JsonDerivedType(typeof(PhaseFiveSurveyStripper), "PhaseFiveSurveyStripper")]
[JsonDerivedType(typeof(PhaseFiveSetStripperMode), "PhaseFiveSetStripperMode")]
[JsonDerivedType(typeof(PhaseFiveSetStripperCrew), "PhaseFiveSetStripperCrew")]
[JsonDerivedType(typeof(PhaseFiveServiceStripper), "PhaseFiveServiceStripper")]
[JsonDerivedType(typeof(PhaseFiveUnloadStripper), "PhaseFiveUnloadStripper")]
[JsonDerivedType(typeof(PhaseFiveStripperRivalMove), "PhaseFiveStripperRivalMove")]
[JsonDerivedType(typeof(PhaseFiveReserveDrydockJob), "PhaseFiveReserveDrydockJob")]
[JsonDerivedType(typeof(PhaseFiveLicenseDesign), "PhaseFiveLicenseDesign")]
[JsonDerivedType(typeof(PhaseFiveCancelDrydockJob), "PhaseFiveCancelDrydockJob")]
[JsonDerivedType(typeof(PhaseFiveSelectVictoryProject), "PhaseFiveSelectVictoryProject")]
[JsonDerivedType(typeof(PhaseFiveRivalMove), "PhaseFiveRivalMove")]
[JsonDerivedType(typeof(PhaseFiveRespondRivalOffer), "PhaseFiveRespondRivalOffer")]
[JsonDerivedType(typeof(PhaseFiveArbitrateDispute), "PhaseFiveArbitrateDispute")]
[JsonDerivedType(typeof(P2AcceptObligationCommand), "P2AcceptObligationCommand")]
[JsonDerivedType(typeof(P2CancelObligationCommand), "P2CancelObligationCommand")]
[JsonDerivedType(typeof(P2MarkGuaranteedLoadedCommand), "P2MarkGuaranteedLoadedCommand")]
[JsonDerivedType(typeof(P2SponsorChangeCourseCommand), "P2SponsorChangeCourseCommand")]
[JsonDerivedType(typeof(P2DispatchRivalReliefCommand), "P2DispatchRivalReliefCommand")]
[JsonDerivedType(typeof(P2ReportDamagedStockCommand), "P2ReportDamagedStockCommand")]
[JsonDerivedType(typeof(P2AcceptTemplateCommand), "P2AcceptTemplateCommand")]
[JsonDerivedType(typeof(P2DeclineTemplateCommand), "P2DeclineTemplateCommand")]
[JsonDerivedType(typeof(P2SettleTemplateCommand), "P2SettleTemplateCommand")]
[JsonDerivedType(typeof(P2RivalResolveTemplateCommand), "P2RivalResolveTemplateCommand")]
[JsonDerivedType(typeof(P2ClaimBranchQualificationCommand), "P2ClaimBranchQualificationCommand")]
[JsonDerivedType(typeof(P2DeclineBranchQualificationCommand), "P2DeclineBranchQualificationCommand")]
[JsonDerivedType(typeof(P2ExitBranchQualificationCommand), "P2ExitBranchQualificationCommand")]
[JsonDerivedType(typeof(P2CureBranchQualificationCommand), "P2CureBranchQualificationCommand")]
[JsonDerivedType(typeof(P2OfferPremiumTemplateCommand), "P2OfferPremiumTemplateCommand")]
[JsonDerivedType(typeof(P2DeclinePremiumOfferCommand), "P2DeclinePremiumOfferCommand")]
[JsonDerivedType(typeof(P2IssueOverclockCommand), "P2IssueOverclockCommand")]
[JsonDerivedType(typeof(P2IssueDeepScanCommand), "P2IssueDeepScanCommand")]
[JsonDerivedType(typeof(P2IssueMobilizationCommand), "P2IssueMobilizationCommand")]
[JsonDerivedType(typeof(P2ReleaseStrategicReserveCommand), "P2ReleaseStrategicReserveCommand")]
[JsonDerivedType(typeof(P2DrawReserveCommand), "P2DrawReserveCommand")]
[JsonDerivedType(typeof(P2PlaceProcurementCommand), "P2PlaceProcurementCommand")]
[JsonDerivedType(typeof(P2RegisterEvacueesCommand), "P2RegisterEvacueesCommand")]
[JsonDerivedType(typeof(P2IssueEvacuationCommand), "P2IssueEvacuationCommand")]
[JsonDerivedType(typeof(P2ClaimRefugeReliefCommand), "P2ClaimRefugeReliefCommand")]
[JsonDerivedType(typeof(P2SignRepeatAgreementCommand), "P2SignRepeatAgreementCommand")]
[JsonDerivedType(typeof(P2QueueRepeatTrancheCommand), "P2QueueRepeatTrancheCommand")]
[JsonDerivedType(typeof(P2SetRepeatBudgetCommand), "P2SetRepeatBudgetCommand")]
[JsonDerivedType(typeof(P2DeclineRepeatAgreementCommand), "P2DeclineRepeatAgreementCommand")]
[JsonDerivedType(typeof(P2DispatchRepeatTrancheCommand), "P2DispatchRepeatTrancheCommand")]
[JsonDerivedType(typeof(P2InterruptLaneCommand), "P2InterruptLaneCommand")]
[JsonDerivedType(typeof(P2AssignReplacementCarrierCommand), "P2AssignReplacementCarrierCommand")]
[JsonDerivedType(typeof(P2AssignSubstituteSourceCommand), "P2AssignSubstituteSourceCommand")]
[JsonDerivedType(typeof(P2DeliverTrancheByShipmentCommand), "P2DeliverTrancheByShipmentCommand")]
[JsonDerivedType(typeof(P2TerminateRepeatAgreementCommand), "P2TerminateRepeatAgreementCommand")]
[JsonDerivedType(typeof(P2PublishReportCommand), "P2PublishReportCommand")]
[JsonDerivedType(typeof(P2SellReportCommand), "P2SellReportCommand")]
[JsonDerivedType(typeof(P2ActOnReportCommand), "P2ActOnReportCommand")]
[JsonDerivedType(typeof(P2RecordLaneEventCommand), "P2RecordLaneEventCommand")]
[JsonDerivedType(typeof(P2FundProtectionCommand), "P2FundProtectionCommand")]
[JsonDerivedType(typeof(P2FulfillProtectionCommand), "P2FulfillProtectionCommand")]
[JsonDerivedType(typeof(P2BindPolicyCommand), "P2BindPolicyCommand")]
[JsonDerivedType(typeof(P2ReportLossCommand), "P2ReportLossCommand")]
[JsonDerivedType(typeof(P2RecoverPropertyCommand), "P2RecoverPropertyCommand")]
[JsonDerivedType(typeof(P2VoluntaryDisposalCommand), "P2VoluntaryDisposalCommand")]
[JsonDerivedType(typeof(P2CompleteSafeManifestArrivalCommand), "P2CompleteSafeManifestArrivalCommand")]
[JsonDerivedType(typeof(P2RecordSafeArrivalCommand), "P2RecordSafeArrivalCommand")]
[JsonDerivedType(typeof(ResolveAnomaly), "ResolveAnomaly")]
[JsonDerivedType(typeof(ResearchBlueprint), "ResearchBlueprint")]
[JsonDerivedType(typeof(DevelopBlueprint), "DevelopBlueprint")]
[JsonDerivedType(typeof(ActivateRelicTriumph), "ActivateRelicTriumph")]
[JsonDerivedType(typeof(EnforceStatusQuo), "EnforceStatusQuo")]
[JsonDerivedType(typeof(OfferVassalage), "OfferVassalage")]
[JsonDerivedType(typeof(CharterBondedPassage), "CharterBondedPassage")]
[JsonDerivedType(typeof(SetBorderAim), "SetBorderAim")]
[JsonDerivedType(typeof(WithdrawBorderAim), "WithdrawBorderAim")]
[JsonDerivedType(typeof(FileClaimWarrant), "FileClaimWarrant")]
[JsonDerivedType(typeof(WithdrawClaimWarrant), "WithdrawClaimWarrant")]
[JsonDerivedType(typeof(SettleBorderAim), "SettleBorderAim")]
[JsonDerivedType(typeof(TriggerCommercialFlip), "TriggerCommercialFlip")]
[JsonDerivedType(typeof(PlaceLimitOrder), "PlaceLimitOrder")]
[JsonDerivedType(typeof(StartLift), "StartLift")]
[JsonDerivedType(typeof(OpenLift), "OpenLift")]
[JsonDerivedType(typeof(PressOre), "PressOre")]
[JsonDerivedType(typeof(ReclaimIce), "ReclaimIce")]
[JsonDerivedType(typeof(WorkDeposit), "WorkDeposit")]
[JsonDerivedType(typeof(MarkSeam), "MarkSeam")]
[JsonDerivedType(typeof(InstallMoonDrill), "InstallMoonDrill")]
[JsonDerivedType(typeof(TriggerCrisis), "TriggerCrisis")]
[JsonDerivedType(typeof(SetCrisisApproach), "SetCrisisApproach")]
[JsonDerivedType(typeof(CounterCrisisSector), "CounterCrisisSector")]
[JsonDerivedType(typeof(AdvanceMegastructure), "AdvanceMegastructure")]
[JsonDerivedType(typeof(Ceasefire), "Ceasefire")]
[JsonDerivedType(typeof(ChooseCharterReward), "ChooseCharterReward")]
[JsonDerivedType(typeof(RespondToCrisis), "RespondToCrisis")]
[JsonDerivedType(typeof(DropBookmark), "DropBookmark")]
[JsonDerivedType(typeof(SelectRatificationPath), "SelectRatificationPath")]
[JsonDerivedType(typeof(ChooseCouncilLicense), "ChooseCouncilLicense")]
[JsonDerivedType(typeof(SetDrillSurfaceMode), "SetDrillSurfaceMode")]
[JsonDerivedType(typeof(CollectDrillStock), "CollectDrillStock")]
[JsonDerivedType(typeof(ToggleTowAnchor), "ToggleTowAnchor")]
[JsonDerivedType(typeof(SetDirectionalScan), "SetDirectionalScan")]
[JsonDerivedType(typeof(ToggleStowedTools), "ToggleStowedTools")]
[JsonDerivedType(typeof(SetFlagshipAutoRepair), "SetFlagshipAutoRepair")]
[JsonDerivedType(typeof(RemoveBookmark), "RemoveBookmark")]
[JsonDerivedType(typeof(CancelLimitOrder), "CancelLimitOrder")]
[JsonDerivedType(typeof(SetPortSupplyPriority), "SetPortSupplyPriority")]
[JsonDerivedType(typeof(OrderWing), "OrderWing")]
[JsonDerivedType(typeof(HuntRaiderFleet), "HuntRaiderFleet")]
[JsonDerivedType(typeof(CloneSquadron), "CloneSquadron")]
[JsonDerivedType(typeof(SetFlagshipTow), "SetFlagshipTow")]
[JsonDerivedType(typeof(BoardShip), "BoardShip")]
[JsonDerivedType(typeof(SetPowerPriority), "SetPowerPriority")]
public abstract record Command
{
    protected static readonly ActionResult WellFormed = ActionResult.Accept(string.Empty);

    // World-independent validation: enum members inside their declared range and amounts that can be
    // negated safely. JSON happily deserialises Material = 99 or Amount = int.MinValue; rejecting those
    // here keeps a handler from throwing, or overflowing a negation, after it has begun mutating state.
    // Game rules (ownership, funds, docking, relations) stay with the handlers.
    public virtual ActionResult ValidateShape() => WellFormed;
}
public sealed record Dock : Command;
public sealed record Jump(SectorId Destination, Departure Departure = Departure.Standard) : Command;
public sealed record Exchange(Material Material, int Amount) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Material) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Material), (int)Material))
        : Amount == int.MinValue ? ActionResult.Reject("Exchange amount is out of range.")
        : WellFormed;

    // |Amount| without the Math.Abs(int.MinValue) overflow trap.
    public int Magnitude() => DomainGuard.Magnitude(Amount);
}
public sealed record Store(Material Material, int Amount) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Material) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Material), (int)Material))
        : Amount == int.MinValue ? ActionResult.Reject("Store amount is out of range.")
        : WellFormed;

    public int Magnitude() => DomainGuard.Magnitude(Amount);
}
public sealed record TradeHold : Command;
// Files the earliest earned charter. Cash keeps the old quick-file behaviour; a grant kind files the earliest award offering it.
public sealed record ClaimContract(CharterRewardKind Choice = CharterRewardKind.Cash) : Command;
public sealed record FileRatification : Command;
public enum AwardUse { Cash, SurveyArray, SpotFreight }
public sealed record FileCharter(int Award, AwardUse Use, WakeAwardTerms Terms) : Command;
public sealed record ChooseCharterReward(int Award, CharterRewardKind Choice, int ExpectedCash = -1, SectorId? HubSector = null) : Command
{
    public override ActionResult ValidateShape() =>
        Award < 0 ? ActionResult.Reject("Charter reward award index is out of range.")
        : !Enum.IsDefined(Choice) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(CharterRewardKind), (int)Choice))
        : WellFormed;
}
public sealed record Equip(ShipId Ship, Module Module) : Command
{
    public override ActionResult ValidateShape() =>
        Fitting.TrySlotOf(Module, out _) ? WellFormed : ActionResult.Reject(DomainGuard.UnknownMember(nameof(Module), (int)Module));

    // The slot this module occupies; false for a module outside the declared range.
    public bool TryGetSlot(out Slot slot) => Fitting.TrySlotOf(Module, out slot);
}
public sealed record Commission(Hull Hull, SectorId At) : Command
{
    public override ActionResult ValidateShape() =>
        DomainGuard.IsDefined(Hull) ? WellFormed : ActionResult.Reject(DomainGuard.UnknownMember(nameof(Hull), (int)Hull));
}
public sealed record QueueHull(Hull Hull, SectorId At) : Command
{
    public override ActionResult ValidateShape() =>
        DomainGuard.IsDefined(Hull) ? WellFormed : ActionResult.Reject(DomainGuard.UnknownMember(nameof(Hull), (int)Hull));
}
public sealed record CancelHull(SectorId At, YardProjectId Project) : Command;
public sealed record SetBatteryPolicy(SectorId At, BatteryPolicy Policy) : Command;
public sealed record SignFreight(ShipId Ship, FreightTerms Terms) : Command;
public sealed record LoadFreight(FreightId Id) : Command;
public sealed record DeliverFreight(FreightId Id) : Command;
public sealed record CancelFreight(ShipId Ship, FreightId Id) : Command;
public sealed record PledgeCorridor(CorridorEvidence Mode, SectorId First, SectorId Second) : Command;
public sealed record Withdraw(ShipId Ship, SectorId Yard) : Command;
public sealed record ResumeDuty(ShipId Ship, bool StandBy = false) : Command;
public sealed record TakePosting(ShipId Ship, PostingOffer Offer) : Command;
public sealed record EndPosting(ShipId Ship) : Command;
public sealed record CreateSquadron(string Name, SectorId HomeYard, Order StandingOrder, Hull TargetHull, int TargetCount) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(TargetHull) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Hull), (int)TargetHull))
        : StandingOrder.ValidateShape();
}
public sealed record AssignSquadronLead(SquadronId Squadron, OfficerId Officer, bool TrainReserve = false) : Command;
public sealed record AssignToSquadron(SquadronId Squadron, ShipId Ship) : Command;
public sealed record ReinforceSquadron(SquadronId Squadron) : Command;
public sealed record SetAutoResumeWithdrawals(bool Enabled) : Command;
public sealed record SaveFitDoctrine(string Name, Hull Hull, Fitting Fit, DesignTag Tag = default, PartSet Parts = default) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Hull) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Hull), (int)Hull)) : WellFormed;
}
public sealed record ApplyFitDoctrine(ShipId Ship, FitDoctrineId Doctrine) : Command;
public sealed record UndoRefit(ShipId Ship) : Command;
public sealed record ToggleOverheat(ShipId Ship, Slot Slot) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Slot) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Slot), (int)Slot)) : WellFormed;
}
public sealed record BuyRepairPaste(ShipId Ship, int Packs) : Command;
public sealed record ApplyRepairPaste(ShipId Ship, Slot? Target = null) : Command;
public sealed record SetShipDoctrine(ShipId Ship, TargetingDoctrine Doctrine, FleetRole Role, DroneMode Drones) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Doctrine) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(TargetingDoctrine), (int)Doctrine))
        : !Enum.IsDefined(Role) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(FleetRole), (int)Role))
        : !Enum.IsDefined(Drones) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(DroneMode), (int)Drones))
        : WellFormed;
}
public sealed record SetFocusTarget(SectorId Sector, ShipId? Target) : Command;
public sealed record SetTacticalPause(bool Paused) : Command;
public sealed record SetHubSpecialization(SectorId At, HubSpecialization Spec) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Spec) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(HubSpecialization), (int)Spec)) : WellFormed;
}
public sealed record DesignateCoreDepot(SectorId At, bool IsCore) : Command;
public sealed record ArmReinforcement(SectorId At, bool Armed) : Command;
public sealed record RecruitOfficer(string Name, OfficerRole Role, OfficerTrait Trait) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Role) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(OfficerRole), (int)Role))
        : !Enum.IsDefined(Trait) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(OfficerTrait), (int)Trait))
        : WellFormed;
}
public sealed record AssignOfficer(OfficerId Officer, ShipId? Ship = null, SectorId? Sector = null) : Command;
public sealed record ReassignLegacyOfficer(OfficerId Officer) : Command;
public sealed record RewardOfficer(OfficerId Officer, int BonusCredits) : Command;
public sealed record UnlockDoctrineRank(DoctrineBranch Branch) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Branch) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(DoctrineBranch), (int)Branch)) : WellFormed;
}
public sealed record RespecDoctrines : Command;
public sealed record SetOperatingPolicy(OperatingPolicy Policy) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Policy) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(OperatingPolicy), (int)Policy)) : WellFormed;
}
public sealed record IssueDirective(ExecutiveDirective Directive, SectorId Target) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Directive) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(ExecutiveDirective), (int)Directive)) : WellFormed;
}
public sealed record LaunchScanProbe(SectorId Sector, SectorId? KitSource = null) : Command;
public sealed record DispatchScout(SectorId Sector) : Command;
public sealed record SetSensorFocus(SectorId? Sector = null) : Command;
public sealed record SendGoodwillMission(Banner Target) : Command;
public sealed record StartRelicLab(SectorId Port, Hull Hull) : Command;
public sealed record CancelRelicLab(SectorId? Port = null) : Command;
public sealed record AcceptOpportunity(int Id, int Units, int Revision) : Command;
public sealed record CancelOpportunity(int Id) : Command;
public sealed record ClaimBranchPrivilege(Branch Branch) : Command;
public sealed record DeclineBranchPrivilege(Branch Branch) : Command;
public sealed record SignAgreement(SectorId Supplier, SectorId Destination, Material Material, int Units,
    int PricePerUnit, int Periods, int PeriodSeconds, int GraceSeconds) : Command;
public sealed record CancelAgreement(int Id) : Command;
public sealed record PublishObservationReport(SectorId Sector, Material Material, bool Exclusive, Banner? Buyer = null) : Command;
public sealed record SellReport(int Id, Banner Buyer) : Command;
public sealed record ActOnReport(int Id, Banner Buyer) : Command;
public sealed record BindInsurance(ShipId Ship, int DeclaredValue, InsuranceCause Cause) : Command;
public sealed record RecoverInsuredProperty(ShipId Ship, int Value) : Command;
public sealed record VerifySite(int Id) : Command;
public sealed record ChooseSite(int Id, SiteAction Action, Banner? Buyer = null) : Command;
public sealed record WorkSite(int Id) : Command;
public sealed record AbandonSite(int Id) : Command;
public sealed record RelocateArtifact(RelicKind Relic, ArtifactHostKind Host, SectorId? Sector = null) : Command;
public sealed record StartTechnology(TechnologyField Field, Hull Hull, SectorId Lab) : Command;
public sealed record CancelTechnology(int Id) : Command;
public sealed record RecoverLostOfficer(OfficerId Officer, OfficerRecovery Method) : Command;
public sealed record RecruitSettlementWorkers(SectorId Sector, int Workers) : Command;
public sealed record TrainSettlementWorker(SectorId Sector) : Command;
public sealed record SignTreaty(Banner Counterparty, TreatyKind Kind, Material? Material, int Quota, int Fee, Banner? Witness = null) : Command;
public sealed record PayRestitution(Banner Counterparty, int Amount) : Command;
public sealed record OrderCommission(SectorId Yard, Hull Hull, Banner Buyer) : Command;
public sealed record CancelCommission(int Id) : Command;
public sealed record ConfigureDelegation(DelegationScope Scope, int SpendingCap, int ProtectedReserve, bool AllowDanger, bool RequireExclusiveApproval) : Command;
public sealed record SelectAmbition(AmbitionKind Kind) : Command;
public sealed record ResolveAnomaly(int AnomalyId, AnomalyChoice Choice) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Choice) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(AnomalyChoice), (int)Choice)) : WellFormed;
}
public sealed record ResearchBlueprint(Hull Hull, bool MaterialEfficiency) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Hull) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Hull), (int)Hull)) : WellFormed;
}
public sealed record ActivateRelicTriumph(RelicKind Relic) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Relic) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(RelicKind), (int)Relic)) : WellFormed;
}
public sealed record EnforceStatusQuo(Banner Target) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Target) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Banner), (int)Target)) : WellFormed;
}
public sealed record Ceasefire(Banner Target, int? AcceptedFee = null) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Target) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Banner), (int)Target)) : WellFormed;
}
public sealed record OfferVassalage(Banner Target, int TributePercent) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Target) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Banner), (int)Target)) : WellFormed;
}
public sealed record TriggerCommercialFlip(SectorId Sector) : Command;
public sealed record PlaceLimitOrder(SectorId Sector, Material Material, bool IsBuy, int LimitPrice, int Units) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Material) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Material), (int)Material)) : WellFormed;
}
public sealed record InstallMoonDrill(SectorId Sector) : Command;
public sealed record TriggerCrisis(CrisisKind Kind, SectorId Epicenter) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Kind) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(CrisisKind), (int)Kind)) : WellFormed;
}
public sealed record SetCrisisApproach(SituationApproach Approach) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Approach) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(SituationApproach), (int)Approach)) : WellFormed;
}
public sealed record CounterCrisisSector(SectorId Sector) : Command;
public sealed record AdvanceMegastructure(MegastructureKind Kind, SectorId Sector, SectorId? LinkedSector = null) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Kind) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(MegastructureKind), (int)Kind)) : WellFormed;
}
public sealed record RespondToCrisis(CorridorCrisisResponse Response, SectorId? Sector = null, int? AcceptedCost = null) : Command
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Response) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(CorridorCrisisResponse), (int)Response)) : WellFormed;
}
public sealed record DropBookmark(SectorId Sector, string Label, Vector2 Position) : Command;
public sealed record Assign(ShipId Ship, Order Order, bool Temporary = false) : Command
{
    public override ActionResult ValidateShape() => Order.ValidateShape();
}
public sealed record Construct(SectorId At, Facility Facility) : Command
{
    public override ActionResult ValidateShape() =>
        DomainGuard.IsDefined(Facility) ? WellFormed : ActionResult.Reject(DomainGuard.UnknownMember(nameof(Facility), (int)Facility));

    // The Facilities bit this build would set (None for a facility outside the declared range).
    public Facilities ToFlag() => DomainGuard.ToFlag(Facility);
}
public sealed record Upgrade(SectorId At) : Command;
public readonly record struct CrewHireQuote(int Count, int Cost, int Pool, int Rested);

public sealed record Recruit(ShipId Ship, int Count) : Command
{
    public override ActionResult ValidateShape() =>
        Count == int.MinValue ? ActionResult.Reject("Recruit count is out of range.") : WellFormed;
}
public sealed record SwitchFlagship(ShipId Ship) : Command;
public sealed record Repair(ShipId Ship, int? ExpectedCost = null, int? ExpectedAlloy = null) : Command;
public sealed record SetRelation(Banner Banner, Relation Relation, int? AcceptedFee = null) : Command
{
    public override ActionResult ValidateShape() =>
        !DomainGuard.IsDefined(Banner) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Banner), (int)Banner))
        : !DomainGuard.IsDefined(Relation) ? ActionResult.Reject(DomainGuard.UnknownMember(nameof(Relation), (int)Relation))
        : WellFormed;
}
public sealed record ServicePlant(Material Material) : Command
{
    public override ActionResult ValidateShape() =>
        DomainGuard.IsDefined(Material) ? WellFormed : ActionResult.Reject(DomainGuard.UnknownMember(nameof(Material), (int)Material));
}

public sealed record DeliverFuel(ShipId Ship) : Command;
public sealed record AcknowledgeRecovery(long At) : Command;

// Boundary checks and small pure helpers for the domain enums and vectors. Deliberately plain static
// methods rather than extension methods, so they can never become ambiguous with helpers declared elsewhere.
public static class DomainGuard
{
    public const Facilities AllFacilities = Facilities.Exchange | Facilities.Refinery | Facilities.Depot |
        Facilities.Shipyard | Facilities.Battery | Facilities.Relay;

    // Range checks instead of Enum.IsDefined: no boxing, no reflection. The unsigned cast folds the
    // "negative" and "too large" cases into one comparison.
    public static bool IsDefined(Banner value) => unchecked((uint)value) <= (uint)Banner.Vesper;
    public static bool IsDefined(Material value) => unchecked((uint)value) <= (uint)Material.Relics;
    public static bool IsDefined(Biome value) => unchecked((uint)value) <= (uint)Biome.Dark;
    public static bool IsDefined(Hull value) => unchecked((uint)value) <= (uint)Hull.Lighter;
    public static bool IsDefined(Slot value) => unchecked((uint)value) <= (uint)Slot.Plant;
    public static bool IsDefined(Module value) => Catalog.TryPart(value, out _);
    public static bool IsDefined(Facility value) => unchecked((uint)value) <= (uint)Facility.Relay;
    public static bool IsDefined(Duty value) => unchecked((uint)value) <= (uint)Duty.Found;
    public static bool IsDefined(Voyage value) => unchecked((uint)value) <= (uint)Voyage.Waiting;
    public static bool IsDefined(Relation value) => unchecked((uint)value) <= (uint)Relation.War;
    public static bool IsDefined(NoticeKind value) => unchecked((uint)value) <= (uint)NoticeKind.Claim;
    public static bool IsDefined(Facilities value) => (value & ~AllFacilities) == 0;

    // Facility n maps to bit n of Facilities (Exchange = 1 << 0 ... Relay = 1 << 5).
    public static Facilities ToFlag(Facility facility) =>
        IsDefined(facility) ? (Facilities)(1 << (int)facility) : Facilities.None;

    public static bool Has(Facilities set, Facility facility)
    {
        var flag = ToFlag(facility);
        return flag != Facilities.None && (set & flag) == flag;
    }

    public static Facilities With(Facilities set, Facility facility) => set | ToFlag(facility);

    public static Facilities Without(Facilities set, Facility facility) => set & ~ToFlag(facility);

    // Strips bits that no Facility maps to (stale or corrupt save data).
    public static Facilities Sanitize(Facilities set) => set & AllFacilities;

    public static int Count(Facilities set) => BitOperations.PopCount((uint)(set & AllFacilities));

    public static bool IsHostile(Relation relation) => relation == Relation.War;

    // Relations form a ladder Trade <-> Neutral <-> War; this moves along it and clamps at both ends.
    public static Relation Shift(Relation relation, int steps)
    {
        long rung = Math.Clamp((long)(int)relation + steps, (long)(int)Relation.Trade, (long)(int)Relation.War);
        return (Relation)(int)rung;
    }

    // Constant strings: Enum.ToString() reflects and allocates on every call.
    public static string Name(Material material) => material switch
    {
        Material.Ore => nameof(Material.Ore), Material.Silica => nameof(Material.Silica), Material.Ice => nameof(Material.Ice),
        Material.Alloy => nameof(Material.Alloy), Material.Cells => nameof(Material.Cells), Material.Relics => nameof(Material.Relics),
        _ => "Unknown"
    };

    public static string UnknownMember(string kind, int value) =>
        "Unknown " + kind + " #" + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".";

    // Absolute value that saturates: Math.Abs(int.MinValue) throws, and -int.MinValue is still negative.
    public static int Magnitude(int value) => value == int.MinValue ? int.MaxValue : value < 0 ? -value : value;

    public static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);

    // Normalises without ever producing NaN: zero-length, vanishingly short and non-finite vectors
    // yield Vector2.Zero and false. The 1e-12 floor is on squared length (1e-6 units).
    public static bool TryNormalize(Vector2 value, out Vector2 unit)
    {
        float lengthSquared = value.LengthSquared();
        if (!(lengthSquared > 1e-12f) || !float.IsFinite(lengthSquared))
        {
            unit = Vector2.Zero;
            return false;
        }
        unit = value / MathF.Sqrt(lengthSquared);
        return true;
    }
}

using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

public readonly record struct SectorId(int Value);
public readonly record struct ShipId(int Value);
public readonly record struct RockId(int Value);

public enum Banner { Freehold, Meridian, Cinder, Vesper }
public enum Material { Ore, Silica, Ice, Alloy, Cells, Relics }
public enum Biome { Cinders, Veil, Shards, Gas, Dark }
public enum Hull { Rig, Miner, Hauler, Escort, Frigate, Capital }
public enum Slot { Drive, Beam, Hold, Core, Scanner, Shield, Gun, Plant }
public enum Module
{
    Vernier, Torch, VectorDrive, StarterBeam, SplitBeam, DeepBeam, Rack, ExpandedRack,
    ShieldedRack, Dynamo, HotCore, FluxCore, Echo, SurveyArray, Bubble, Bulwark,
    Coilgun, ArcLance, Scattergun, Smelter, Fractionator
}
public enum Facility { Exchange, Refinery, Depot, Shipyard, Battery, Relay }
[Flags]
public enum Facilities { None = 0, Exchange = 1, Refinery = 2, Depot = 4, Shipyard = 8, Battery = 16, Relay = 32 }
public enum Duty { Standby, Mine, Haul, Patrol, Assault, Escort, Salvage, Found }
public enum Voyage { Idle, Departing, InLane, Working, Delivering, Waiting }
public enum Relation { Trade, Neutral, War }
public enum NoticeKind { Info, Dock, Scan, Beam, Shot, Hit, Break, Collect, Trade, Jump, Alert, Claim }

public readonly record struct Load(int Ore = 0, int Silica = 0, int Ice = 0, int Alloy = 0, int Cells = 0, int Relics = 0)
{
    public int Total => Ore + Silica + Ice + Alloy + Cells + Relics;

    public int this[Material material] => material switch
    {
        Material.Ore => Ore, Material.Silica => Silica, Material.Ice => Ice,
        Material.Alloy => Alloy, Material.Cells => Cells, Material.Relics => Relics,
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    public Load Add(Material material, int quantity) => material switch
    {
        Material.Ore => this with { Ore = Ore + quantity },
        Material.Silica => this with { Silica = Silica + quantity },
        Material.Ice => this with { Ice = Ice + quantity },
        Material.Alloy => this with { Alloy = Alloy + quantity },
        Material.Cells => this with { Cells = Cells + quantity },
        Material.Relics => this with { Relics = Relics + quantity },
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    public bool Covers(Load cost) => Ore >= cost.Ore && Silica >= cost.Silica && Ice >= cost.Ice &&
        Alloy >= cost.Alloy && Cells >= cost.Cells && Relics >= cost.Relics;

    public static Load operator +(Load a, Load b) =>
        new(a.Ore + b.Ore, a.Silica + b.Silica, a.Ice + b.Ice, a.Alloy + b.Alloy, a.Cells + b.Cells, a.Relics + b.Relics);
    public static Load operator -(Load a, Load b) =>
        new(a.Ore - b.Ore, a.Silica - b.Silica, a.Ice - b.Ice, a.Alloy - b.Alloy, a.Cells - b.Cells, a.Relics - b.Relics);
}

public readonly record struct Fitting(Module Drive, Module Beam, Module Hold, Module Core, Module Scanner,
    Module Shield, Module Gun, Module? Plant = null)
{
    public Module? At(Slot slot) => slot switch
    {
        Slot.Drive => Drive, Slot.Beam => Beam, Slot.Hold => Hold, Slot.Core => Core, Slot.Scanner => Scanner,
        Slot.Shield => Shield, Slot.Gun => Gun, Slot.Plant => Plant,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    public Fitting With(Slot slot, Module part) => slot switch
    {
        Slot.Drive => this with { Drive = part }, Slot.Beam => this with { Beam = part },
        Slot.Hold => this with { Hold = part }, Slot.Core => this with { Core = part },
        Slot.Scanner => this with { Scanner = part }, Slot.Shield => this with { Shield = part },
        Slot.Gun => this with { Gun = part }, Slot.Plant => this with { Plant = part },
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };
}

public readonly record struct Radio(string Text, NoticeKind Kind, long Tick);
public readonly record struct Signal(NoticeKind Kind, Vector2 From, Vector2 To, Banner Banner,
    Material Material = Material.Ore, ShipId? Source = null);
public readonly record struct FlightInput(float Turn, float Thrust, bool Brake, bool Scan, bool Mine, bool Fire,
    Vector2? Aim = null, bool Assay = false);
public readonly record struct Order(Duty Duty, SectorId Source, SectorId Destination, Material Material = Material.Ore, bool SettleAtExchange = false, bool ProspectNearby = false, int StockTarget = 0);
public readonly record struct ActionResult(bool Ok, string Message)
{
    public static ActionResult Reject(string message) => new(false, message);
    public static ActionResult Accept(string message) => new(true, message);
}

[JsonPolymorphic]
[JsonDerivedType(typeof(Dock), "Dock")]
[JsonDerivedType(typeof(Jump), "Jump")]
[JsonDerivedType(typeof(Exchange), "Exchange")]
[JsonDerivedType(typeof(Store), "Store")]
[JsonDerivedType(typeof(TradeHold), "TradeHold")]
[JsonDerivedType(typeof(ClaimContract), "ClaimContract")]
[JsonDerivedType(typeof(Equip), "Equip")]
[JsonDerivedType(typeof(Commission), "Commission")]
[JsonDerivedType(typeof(Assign), "Assign")]
[JsonDerivedType(typeof(Construct), "Construct")]
[JsonDerivedType(typeof(Upgrade), "Upgrade")]
[JsonDerivedType(typeof(Recruit), "Recruit")]
[JsonDerivedType(typeof(SwitchFlagship), "SwitchFlagship")]
[JsonDerivedType(typeof(Repair), "Repair")]
[JsonDerivedType(typeof(SetRelation), "SetRelation")]
[JsonDerivedType(typeof(ServicePlant), "ServicePlant")]
[JsonDerivedType(typeof(DeliverFuel), "DeliverFuel")]
public abstract record Command;
public sealed record Dock : Command;
public sealed record Jump(SectorId Destination) : Command;
public sealed record Exchange(Material Material, int Amount) : Command;
public sealed record Store(Material Material, int Amount) : Command;
public sealed record TradeHold : Command;
public sealed record ClaimContract : Command;
public sealed record Equip(ShipId Ship, Module Module) : Command;
public sealed record Commission(Hull Hull, SectorId At) : Command;
public sealed record Assign(ShipId Ship, Order Order) : Command;
public sealed record Construct(SectorId At, Facility Facility) : Command;
public sealed record Upgrade(SectorId At) : Command;
public sealed record Recruit(ShipId Ship, int Count) : Command;
public sealed record SwitchFlagship(ShipId Ship) : Command;
public sealed record Repair(ShipId Ship) : Command;
public sealed record SetRelation(Banner Banner, Relation Relation) : Command;
public sealed record ServicePlant(Material Material) : Command;

public sealed record DeliverFuel(ShipId Ship) : Command;

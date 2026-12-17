using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Capacitor brownouts (research note 19, the Elite Dangerous row: power allocation on pp. 62-63 of the manual is
// separate from the shutdown priorities on pp. 36-37). Installing a part still needs the core to cover the fit's
// rated draw, so a brownout needs a live shortfall: overheated modules draw 45% more, a core below half hull
// delivers less, and a core running past 85% heat sags further. The capacitor bridges a shortfall for a moment;
// once it is empty, modules shut down from the bottom of the ship's priority list until what is left fits the
// supply. They come back together once the whole fit fits again. Frame, tuning, rig and cargo-gear draw is the
// base load and is never shed. Auxiliary weapons draw from, and shut down with, the gun bus.
public readonly record struct PowerBalance(int Core, int Supply, int Demand, int BaseLoad, float Capacitor, byte Shed)
{
    public bool Browned => Shed != 0;
    public int Deficit => Math.Max(0, Demand - Supply);
}

public sealed partial class Ship
{
    // Highest priority first. Null keeps the default order.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Slot[]? PowerPriority { get; set; }
    // One bit per Slot that is currently shut down by a brownout.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public byte Brownout { get; set; }
    // 0 when the capacitor is full, 1 when it is empty.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float CapacitorDrain { get; set; }
}

public sealed record SetPowerPriority(ShipId Ship, Slot Module, int Rank) : ShipSystemsCommand
{
    public override ActionResult ValidateShape() =>
        !Enum.IsDefined(Module) || Array.IndexOf(Campaign.PoweredSlots, Module) < 0
            ? ActionResult.Reject("Choose a powered module.")
            : Rank is < 1 or > 6 ? ActionResult.Reject("Choose a priority from 1 to 6.") : WellFormed;
}

public sealed partial class Campaign
{
    // Modules that draw from the core and can be shut down, in the default priority order (kept longest first).
    public static readonly Slot[] PoweredSlots = [Slot.Drive, Slot.Shield, Slot.Gun, Slot.Scanner, Slot.Beam, Slot.Plant];
    // The capacitor stores half a second of the core's full output.
    public const float CapacitorSeconds = .5f;
    public const float BrownoutOverheatDraw = OverheatBurstMultiplier;
    private const float ShedShieldBleed = .25f;

    public static IReadOnlyList<Slot> PowerOrder(Ship ship) =>
        ship.PowerPriority is { } order && ValidPowerOrder(order) ? order : PoweredSlots;

    public static bool ValidPowerOrder(Slot[]? order)
    {
        if (order is null) return true;
        if (order.Length != PoweredSlots.Length) return false;
        var seen = 0;
        foreach (var slot in order)
        {
            if (Array.IndexOf(PoweredSlots, slot) < 0 || (seen & (1 << (int)slot)) != 0) return false;
            seen |= 1 << (int)slot;
        }
        return true;
    }

    public static bool PowerShed(Ship ship, Slot slot) => (ship.Brownout & (1 << (int)slot)) != 0;

    // The core's live output: full above half hull, down to 55% with the hull gone, and up to a further quarter lost
    // between 85% and 100% heat.
    public static int PowerSupply(Ship ship)
    {
        var core = Catalog.CoreCapacity(ship.Fit);
        if (core <= 0) return 0;
        var hull = ship.MaximumHull > 0 ? Math.Clamp(ship.HitPoints / ship.MaximumHull, 0f, 1f) : 1f;
        var sag = hull >= .5f ? 1f : .55f + .9f * hull;
        var heat = Math.Clamp(ship.Heat, 0f, 100f);
        if (heat > 85f) sag *= 1f - .25f * (heat - 85f) / 15f;
        return (int)MathF.Floor(core * sag);
    }

    // What one powered module asks of the core right now: nothing when empty or burned out, 45% more overheated.
    public static int PowerDemand(Ship ship, Slot slot)
    {
        if (slot == Slot.Gun)
        {
            var guns = AuxiliaryDraw(ship.Fit) + (IsModuleBurnedOut(ship, Slot.Gun) ? 0 : Catalog.Part(ship.Fit.Gun).Draw);
            return IsOverheated(ship, Slot.Gun) ? (int)MathF.Ceiling(guns * BrownoutOverheatDraw) : guns;
        }
        if (ship.Fit.At(slot) is not { } module || IsModuleBurnedOut(ship, slot)) return 0;
        var draw = Catalog.Part(module).Draw;
        return IsOverheated(ship, slot) ? (int)MathF.Ceiling(draw * BrownoutOverheatDraw) : draw;
    }

    public static int PowerBaseLoad(Fitting fit) => Math.Max(0, fit.AddedDraw() - AuxiliaryDraw(fit));

    private static int AuxiliaryDraw(Fitting fit) =>
        fit.Frame.AuxiliaryGun is { } aux && Fitting.Fits(Slot.Gun, aux) ? Catalog.Part(aux).Draw : 0;

    public static PowerBalance AssessPower(Ship ship)
    {
        var supply = PowerSupply(ship);
        var baseLoad = PowerBaseLoad(ship.Fit);
        var demand = baseLoad;
        foreach (var slot in PoweredSlots) demand += PowerDemand(ship, slot);
        return new(Catalog.CoreCapacity(ship.Fit), supply, demand, baseLoad, 1f - ship.CapacitorDrain, ship.Brownout);
    }

    // The smallest set taken from the bottom of the priority list that brings demand within supply.
    public static byte PlanShed(Ship ship, int supply)
    {
        var demand = PowerBaseLoad(ship.Fit);
        foreach (var slot in PoweredSlots) demand += PowerDemand(ship, slot);
        var order = PowerOrder(ship);
        byte shed = 0;
        for (var i = order.Count - 1; i >= 0 && demand > supply; i--)
        {
            var draw = PowerDemand(ship, order[i]);
            if (draw <= 0) continue;
            shed |= (byte)(1 << (int)order[i]);
            demand -= draw;
        }
        return shed;
    }

    internal void StepPower(Ship ship, float dt)
    {
        var before = ship.Brownout;
        if (!ship.Alive || ship.Docked || ship.TransitSeconds != 0)
        {
            ship.Brownout = 0;
            ship.CapacitorDrain = 0;
        }
        else
        {
            var balance = AssessPower(ship);
            var store = MathF.Max(1f, balance.Core * CapacitorSeconds);
            if (balance.Demand <= balance.Supply)
            {
                ship.Brownout = 0;
                ship.CapacitorDrain = MathF.Max(0f, ship.CapacitorDrain - (balance.Supply - balance.Demand) * dt / store);
            }
            else if (ship.Brownout == 0 && ship.CapacitorDrain < 1f)
            {
                ship.CapacitorDrain = MathF.Min(1f, ship.CapacitorDrain + balance.Deficit * dt / store);
                if (ship.CapacitorDrain >= 1f) ship.Brownout = PlanShed(ship, balance.Supply);
            }
            else
            {
                // Re-plan every step so a changed priority list or a cooled core takes effect at once. The surplus
                // left after shutting modules down refills the capacitor for the next spike.
                ship.Brownout = PlanShed(ship, balance.Supply);
                var running = balance.Demand;
                foreach (var slot in PoweredSlots)
                    if (PowerShed(ship, slot)) running -= PowerDemand(ship, slot);
                ship.CapacitorDrain = Math.Clamp(ship.CapacitorDrain - Math.Max(0, balance.Supply - running) * dt / store, 0f, 1f);
            }
            if (PowerShed(ship, Slot.Shield))
                ship.Shield = MathF.Max(0f, ship.Shield - ship.MaximumShield * ShedShieldBleed * dt);
        }

        if (ship.Banner != Banner.Freehold || ship.Brownout == before) return;
        if (ship.Brownout == 0)
            Report($"{ship.Name} power restored · all modules back online.", NoticeKind.Info);
        else if ((ship.Brownout & ~before) != 0)
            Report($"{ship.Name} brownout · {ShedNames(ship.Brownout)} shut down by power priority.", NoticeKind.Alert);
    }

    public static string ShedNames(byte shed)
    {
        var names = new List<string>();
        foreach (var slot in PoweredSlots)
            if ((shed & (1 << (int)slot)) != 0) names.Add(slot.ToString().ToLowerInvariant());
        return names.Count == 0 ? "nothing" : string.Join(", ", names);
    }

    private ActionResult RankPower(SetPowerPriority command)
    {
        if (Find(command.Ship) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Choose a Freehold ship to set power priorities.");
        var order = new List<Slot>(PowerOrder(ship));
        order.Remove(command.Module);
        order.Insert(command.Rank - 1, command.Module);
        ship.PowerPriority = order.SequenceEqual(PoweredSlots) ? null : [.. order];
        if (ship.Brownout != 0) ship.Brownout = PlanShed(ship, PowerSupply(ship));
        return ActionResult.Accept($"{ship.Name} power priority · {command.Module} is now {command.Rank} of 6.");
    }

    private void StepFleetPower()
    {
        foreach (var ship in State.Ships)
            if (ship.Id != State.Flagship)
                StepPower(ship, 1f);
    }

    private static bool ValidPower(Ship ship) =>
        ValidPowerOrder(ship.PowerPriority) && float.IsFinite(ship.CapacitorDrain) && ship.CapacitorDrain is >= 0f and <= 1f &&
        (ship.Brownout & ~PoweredMask) == 0;

    private static readonly byte PoweredMask = (byte)PoweredSlots.Aggregate(0, (mask, slot) => mask | 1 << (int)slot);
}

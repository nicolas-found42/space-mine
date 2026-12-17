namespace FarClaim.Core;

public enum DamageType { Kinetic, Thermal, Em }

public sealed partial class Campaign
{
    public const int RepairPastePrice = 35;
    public const float OverheatBurstMultiplier = 1.45f;
    private const float OverheatWearPerSecond = 14f;
    private const float OverheatHeatPerSecond = 6f;

    public static DamageType WeaponDamageType(Module gun) => gun switch
    {
        Module.ArcLance or Module.ShieldLeech or Module.StasisOrb => DamageType.Em,
        Module.Scattergun or Module.PrismDriver => DamageType.Thermal,
        _ => DamageType.Kinetic
    };

    public static string DamageTag(Module gun) => WeaponDamageType(gun) switch
    {
        DamageType.Em => "EM",
        DamageType.Thermal => "THM",
        _ => "KIN"
    };

    public static float DamageMultiplier(DamageType type, bool hittingShields) => (type, hittingShields) switch
    {
        (DamageType.Em, true) => 1.30f,
        (DamageType.Em, false) => 0.85f,
        (DamageType.Kinetic, true) => 0.90f,
        (DamageType.Kinetic, false) => 1.20f,
        (DamageType.Thermal, true) => 1.10f,
        (DamageType.Thermal, false) => 1.10f,
        _ => 1.0f
    };

    public static bool IsOverheated(Ship ship, Slot slot) =>
        (ship.OverheatMask & (1 << (int)slot)) != 0;

    public static float GetModuleWear(Ship ship, Slot slot) =>
        ship.ModuleWear is { Length: > 0 } wear && (uint)slot < (uint)wear.Length ? wear[(int)slot] : 0f;

    public static bool IsModuleBurnedOut(Ship ship, Slot slot) => GetModuleWear(ship, slot) >= 100f;

    public static float OverheatOutputMultiplier(Ship ship, Slot slot)
    {
        // A module shut down by a brownout (Brownouts.cs) delivers nothing until power returns.
        if (ship.Brownout != 0 && PowerShed(ship, slot)) return 0f;
        if (ship.ModuleWear is null && ship.OverheatMask == 0) return 1f;
        if (IsModuleBurnedOut(ship, slot)) return 0f;
        return IsOverheated(ship, slot) ? OverheatBurstMultiplier : 1f;
    }

    private ActionResult ToggleModuleOverheat(ToggleOverheat cmd)
    {
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a living Freehold ship.");
        if (cmd.Slot is not (Slot.Drive or Slot.Beam or Slot.Shield or Slot.Gun))
            return ActionResult.Reject("Only Drive, Beam, Shield, and Gun slots can be overheated.");
        if (IsModuleBurnedOut(ship, cmd.Slot))
            return ActionResult.Reject($"{cmd.Slot} is burned out. Apply Repair Paste or repair at a shipyard.");

        var bit = (byte)(1 << (int)cmd.Slot);
        var enabling = (ship.OverheatMask & bit) == 0;
        ship.OverheatMask = enabling ? (byte)(ship.OverheatMask | bit) : (byte)(ship.OverheatMask & ~bit);
        return ActionResult.Accept(enabling
            ? $"{ship.Name} {cmd.Slot} overheated (+45% output; accumulating thermal wear)."
            : $"{ship.Name} {cmd.Slot} returned to nominal thermal load.");
    }

    private ActionResult PurchaseRepairPaste(BuyRepairPaste cmd)
    {
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship || !CanServiceAtYard(ship))
            return ActionResult.Reject("Bring a Freehold ship to a service yard to stock Repair Paste.");
        if (cmd.Packs < 1 || cmd.Packs > 20)
            return ActionResult.Reject("Choose 1 to 20 Repair Paste packs.");
        var cost = cmd.Packs * RepairPastePrice;
        if (Credits < cost)
            return ActionResult.Reject($"Need {cost:N0} cr for {cmd.Packs} Repair Paste pack(s).");

        var port = At(ship.Sector).Port!;
        Of(Banner.Freehold).Credits -= cost;
        port.Funds += cost;
        RecordEconomy(EconomyEntryKind.Services, ship.Sector, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, cost, ship: ship.Id);
        ship.RepairPaste += cmd.Packs;
        return ActionResult.Accept($"Loaded {cmd.Packs} Repair Paste pack(s) onto {ship.Name} ({cost:N0} cr).");
    }

    private ActionResult UseRepairPaste(ApplyRepairPaste cmd)
    {
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a living Freehold ship.");
        if (ship.RepairPaste <= 0)
            return ActionResult.Reject($"{ship.Name} carries no Repair Paste.");
        if (ship.ModuleWear is null)
            return ActionResult.Reject($"{ship.Name} has no module thermal wear to repair.");

        if (cmd.Target is { } slot)
        {
            if (!Enum.IsDefined(slot) || GetModuleWear(ship, slot) <= 0)
                return ActionResult.Reject("Select a worn module.");
            ship.ModuleWear[(int)slot] = 0;
            ship.RepairPaste--;
            return ActionResult.Accept($"Restored {slot} on {ship.Name} · {ship.RepairPaste} packs left.");
        }

        var repaired = false;
        for (var i = 0; i < ship.ModuleWear.Length; i++)
        {
            if (ship.ModuleWear[i] <= 0f) continue;
            ship.ModuleWear[i] = Math.Max(0f, ship.ModuleWear[i] - 50f);
            repaired = true;
        }
        if (!repaired)
            return ActionResult.Reject($"{ship.Name} has no module thermal wear to repair.");

        ship.RepairPaste--;
        return ActionResult.Accept($"Applied Repair Paste on {ship.Name} (-50% module wear; {ship.RepairPaste} pack(s) left).");
    }

    internal void StepShipOverheat(Ship ship, float dt)
    {
        if (ship.OverheatMask == 0 || !ship.Alive || ship.Docked) return;
        ship.ModuleWear ??= new float[8];
        for (var s = 0; s < 8; s++)
        {
            var bit = (byte)(1 << s);
            if ((ship.OverheatMask & bit) == 0) continue;
            ship.ModuleWear[s] = Math.Min(100f, ship.ModuleWear[s] + OverheatWearPerSecond * dt);
            ship.Heat = Math.Min(100f, ship.Heat + OverheatHeatPerSecond * dt);
            if (ship.ModuleWear[s] >= 100f)
            {
                ship.OverheatMask = (byte)(ship.OverheatMask & ~bit);
                if (ship.Banner == Banner.Freehold)
                    Report($"{ship.Name} {(Slot)s} burned out from overheating — repair at a shipyard or apply Repair Paste.", NoticeKind.Alert);
            }
        }
    }
}

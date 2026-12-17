namespace FarClaim.Core;

// Light subsystem damage (research note 39: hull hits that "knock out engines, weapons or shields"). A heavy
// hull hit from a bolt may knock one subsystem offline for 3-8 s. A hit taken below 35% hull also leaves it
// degraded once it comes back, until the hull is repaired at a port. One fault at a time, rolled from the
// deterministic tactical hash, and saved with the ship.
public enum Subsystem { None, Drive, Gun, Shield, Sensors }

public sealed partial class Campaign
{
    public const int FaultMinimumTicks = 3 * TicksPerSecond;
    public const int FaultMaximumTicks = 8 * TicksPerSecond;
    public const float FaultChance = .4f;
    public const float FaultLastingHull = .35f;
    public const int FaultRepairCost = 60;
    private const float OfflineDrive = .35f;
    private const float DegradedOutput = .75f;

    public static bool SubsystemOffline(Ship ship, Subsystem system) =>
        system != Subsystem.None && ship.Fault == system && ship.FaultTicks > 0;

    // Output multiplier for one subsystem: 1 when sound, 0.75 when degraded, and while offline 0.35 for the drive
    // (emergency steerage) and 0 for the rest.
    public static float SubsystemOutput(Ship ship, Subsystem system)
    {
        if (system == Subsystem.None || ship.Fault != system) return 1f;
        if (ship.FaultTicks == 0) return ship.FaultLasting ? DegradedOutput : 1f;
        return system == Subsystem.Drive ? OfflineDrive : 0f;
    }

    // A hull hit at least 6% of the hull (minimum 8) rolls for a fault, unless a subsystem is already offline.
    private void StrikeSubsystem(Ship ship, float hullDamage)
    {
        if (!ship.Alive || ship.Docked || ship.FaultTicks > 0 || hullDamage < MathF.Max(8f, ship.MaximumHull * .06f)) return;
        var roll = TacticalRuntime.Hash01(ship.Id.Value, State.Tick, 4409);
        if (roll >= FaultChance) return;
        var system = (Subsystem)(1 + (int)(roll / FaultChance * 4f) % 4);
        var lasting = ship.HitPoints < ship.MaximumHull * FaultLastingHull;
        ship.Fault = system;
        ship.FaultTicks = FaultMinimumTicks +
            (int)(TacticalRuntime.Hash01(ship.Id.Value, State.Tick, 4421) * (FaultMaximumTicks - FaultMinimumTicks));
        ship.FaultLasting |= lasting;
        if (ship.Id == State.Flagship)
            Report($"{SubsystemName(system)} knocked offline for {ship.FaultTicks / TicksPerSecond} s" +
                (ship.FaultLasting ? "; it will run degraded until repaired at a port." : "."), NoticeKind.Alert);
    }

    // Every ship's outage counts down each tick wherever it is; a sound fault clears when the outage ends.
    private void TickFault(Ship ship)
    {
        if (ship.FaultTicks > 0 && --ship.FaultTicks == 0 && !ship.FaultLasting)
            ship.Fault = Subsystem.None;
    }

    private static void ClearFault(Ship ship)
    {
        ship.Fault = Subsystem.None;
        ship.FaultTicks = 0;
        ship.FaultLasting = false;
    }

    public static string SubsystemName(Subsystem system) => system switch
    {
        Subsystem.Drive => "Drive",
        Subsystem.Gun => "Gun mount",
        Subsystem.Shield => "Shield emitter",
        Subsystem.Sensors => "Sensors",
        _ => "No subsystem"
    };
}

using System.Numerics;

namespace FarClaim.Core;

// Gimballed gun mounts (research note 39: "turrets or gimballed mounts ... Endless Sky separates fixed guns from
// tracking turrets"). Each gun slews up to Catalog.Gimbal off the bow to meet the lead point of a locked target.
// The player's lock is the sector focus target when it sits inside the cone, else the hostile whose lead point
// needs the least slew; AI hulls lock the enemy they are already fighting. Outside the cone the gun fires
// straight off the bow as before, so the nose still has to come round.
public readonly record struct GimbalLock(ShipId Target, Vector2 Lead, float Offset, float Cone);

public sealed partial class Campaign
{
    // The player's current gimbal lock, or null when no hostile lead point is inside the gun's cone and range.
    public GimbalLock? AssessGimbal(Ship ship)
    {
        if (!ship.Alive || ship.Docked || ship.TransitSeconds != 0 || Catalog.Gimbal(ship.Fit.Gun) <= 0f ||
            SubsystemOffline(ship, Subsystem.Sensors)) return null;
        GimbalLock? best = null;
        if (ship.Banner == Banner.Freehold && GetFocusTarget(ship.Sector) is { } focus && Find(focus) is { } focused &&
            Lock(ship, focused, ship.Fit.Gun) is { } preferred)
            return preferred;
        foreach (var other in State.Ships)
        {
            if (other.Sector != ship.Sector || other.Id == ship.Id || !other.Alive || other.Docked ||
                other.TransitSeconds != 0 || Between(ship.Banner, other.Banner) != Relation.War) continue;
            if (Lock(ship, other, ship.Fit.Gun) is not { } candidate) continue;
            if (best is null || MathF.Abs(candidate.Offset) < MathF.Abs(best.Value.Offset)) best = candidate;
        }
        return best;
    }

    private GimbalLock? Lock(Ship ship, Ship target, Module gun)
    {
        var cone = Catalog.Gimbal(gun);
        if (cone <= 0f || !target.Alive || target.Docked) return null;
        var radius = ShipRadius(ship);
        var weapon = TacticalRuntime.GetWeaponEnvelope(gun, StepTime, radius);
        if (Vector2.DistanceSquared(ship.Position, target.Position) > weapon.MaxFireRange * weapon.MaxFireRange) return null;
        var intercept = TacticalRuntime.SolveIntercept(ship, target, weapon.MuzzleSpeed, weapon.MaxFlightTime, radius);
        if (intercept.LengthSquared() < 1f) return null;
        var offset = Wrap(Angle(intercept) - ship.Heading);
        return MathF.Abs(offset) <= cone ? new GimbalLock(target.Id, ship.Position + intercept, offset, cone) : null;
    }

    // How far off the bow this gun fires: the lead offset of the given target (or the player's own lock) inside
    // the cone, otherwise straight ahead.
    public static float ManualGunOffset(Ship ship, Module gun, float bearing)
    {
        var cone = Catalog.Gimbal(gun);
        return Math.Clamp(MathF.IEEERemainder(bearing - ship.Heading, MathF.Tau), -cone, cone);
    }

    private float GimbalOffset(Ship ship, Ship? target, Module gun, float? bearing)
    {
        if (bearing is { } requested) return ManualGunOffset(ship, gun, requested);
        if (target is not null) return Lock(ship, target, gun)?.Offset ?? 0f;
        if (ship.Id != State.Flagship) return 0f;
        return AssessGimbal(ship) is { } held && Find(held.Target) is { } locked ? Lock(ship, locked, gun)?.Offset ?? 0f : 0f;
    }
}

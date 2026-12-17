using System.Numerics;

namespace FarClaim.Core;

// Port batteries in the flagship's sector fire real bolts (research note 39: "Station battery shots apply damage
// instantly"). The battery leads its target from the berth edge with a small deterministic spread, so a hull that
// turns or burns after the shot leaves the bolt behind, and a point-defence rig can down it. Battery bolts carry the
// unused ship id 0 as owner, which marks them as port fire. Off-screen sieges keep the instant strategic resolution.
public sealed partial class Campaign
{
    public const float BatteryBoltSpeed = 860f;
    public const int BatteryBoltTicks = 90;
    public const float BatterySpread = .022f;

    public static bool IsPortFire(Projectile shot) => shot.Owner.Value == 0;

    private void LaunchBatteryBolt(Port port, Ship target, int damage)
    {
        if (State.Shots.Count >= ShotLimit) return;
        var bearing = TacticalRuntime.NormalizeOrZero(target.Position);
        if (bearing == Vector2.Zero) bearing = Vector2.UnitX;
        var muzzle = bearing * BerthRadius;
        var lead = BatteryLead(muzzle, target);
        var spread = (TacticalRuntime.Hash01(target.Id.Value, State.Tick, 7331) * 2f - 1f) * BatterySpread;
        var direction = Unit(MathF.Atan2(lead.Y, lead.X) + spread);
        State.Shots.Add(new()
        {
            Owner = default, Banner = port.Owner, Emitter = Module.Coilgun, Position = muzzle,
            Velocity = direction * BatteryBoltSpeed, Damage = damage, TicksLeft = BatteryBoltTicks
        });
        Emit(NoticeKind.Shot, muzzle, muzzle + direction * 44, port.Owner);
    }

    // Where the target will be when a bolt from the muzzle reaches it, assuming it holds its velocity.
    private static Vector2 BatteryLead(Vector2 muzzle, Ship target)
    {
        var offset = target.Position - muzzle;
        var velocity = target.Velocity;
        var a = velocity.LengthSquared() - BatteryBoltSpeed * BatteryBoltSpeed;
        var b = Vector2.Dot(offset, velocity);
        var c = offset.LengthSquared();
        var disc = b * b - a * c;
        var time = disc >= 0f && a < 0f ? (-b - MathF.Sqrt(disc)) / a : MathF.Sqrt(c) / BatteryBoltSpeed;
        time = Math.Clamp(time, 0f, BatteryBoltTicks * StepTime);
        return offset + velocity * time;
    }
}

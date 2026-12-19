using System.Numerics;

namespace FarClaim.Core;

// Point defence (research note 39: "point-defence turrets that shoot down incoming projectiles"). Far Claim has
// no homing ordnance, so a countermeasure verb would have nothing to decoy; instead a utility rig fires a flak
// burst at the first hostile bolt that closes inside its reach. Each burst costs heat and a recharge, and kills
// the bolt on a deterministic roll, so it thins a volley rather than making a hull immune.
public readonly record struct FlakBurst(Vector2 From, Vector2 To, Banner Banner, bool Killed, long Tick);

public sealed partial class Campaign
{
    public const float PointDefenceReach = 150f;
    public const int PointDefenceRecharge = 24;
    public const float PointDefenceChance = .4f;
    public const float PointDefenceHeat = 4f;
    private const int FlakMemory = 16;

    private readonly List<Ship> pointDefence = new(8);
    private readonly List<FlakBurst> flak = new(FlakMemory);

    // Presentation only: recent flak bursts in the local sector, newest last. Not saved.
    public IReadOnlyList<FlakBurst> Flak => flak;

    // Runs once per tick before the bolts move: recharges every local rig and lists the ones ready to fire.
    private void ArmPointDefence()
    {
        pointDefence.Clear();
        if (!activeHasPointDefence) return;
        foreach (var ship in active)
        {
            if (ship.PointDefenceCooldown > 0) ship.PointDefenceCooldown--;
            if (ship.PointDefenceCooldown == 0 && !ship.Docked && ship.HasPointDefenceRig && ship.Heat < 92f &&
                !IsModuleBurnedOut(ship, Slot.Gun))
                pointDefence.Add(ship);
        }
    }

    // True when a ready rig shot this bolt down. A rig only engages a hostile bolt that is still closing on it.
    private bool InterceptShot(Projectile shot, int index)
    {
        for (var k = 0; k < pointDefence.Count; k++)
        {
            var ship = pointDefence[k];
            if (ship.PointDefenceCooldown > 0 || shot.Owner == ship.Id || !Hostile(ship.Banner, shot.Banner)) continue;
            var offset = ship.Position - shot.Position;
            if (offset.LengthSquared() > PointDefenceReach * PointDefenceReach || Vector2.Dot(offset, shot.Velocity) <= 0f) continue;
            ship.PointDefenceCooldown = PointDefenceRecharge;
            ship.Heat = MathF.Min(100f, ship.Heat + PointDefenceHeat);
            var killed = TacticalRuntime.Hash01(ship.Id.Value, State.Tick, index + 7919) < PointDefenceChance;
            var muzzle = ship.Position - Vector2.Normalize(offset) * ShipRadius(ship);
            if (flak.Count == FlakMemory) flak.RemoveAt(0);
            flak.Add(new(muzzle, shot.Position, ship.Banner, killed, State.Tick));
            Emit(NoticeKind.Shot, muzzle, shot.Position, ship.Banner, source: ship.Id);
            if (!killed) continue;
            Emit(NoticeKind.Hit, shot.Position, shot.Position, shot.Banner, impact: ImpactOutcome.Scrape);
            return true;
        }
        return false;
    }
}

using System.Numerics;

namespace FarClaim.Core;

// Ship-to-ship contact (research note 39: hulls "physically collide and bounce"). Hulls used to pass through one
// another. After the bolts move, each overlapping pair is pushed apart through its velocities only, so positions
// stay where this tick's hits were scored: a soft spring for slow drift-overlap, a mass-weighted bounce for a
// closing impact, and a small damage bump to both hulls above a ramming speed. Pairs come from the bolt grid
// rebuilt this tick, so the pass stays local and cheap in the 250-ship workload. Hulls of one banner share
// traffic control (wings, convoys, berth queues) and steer apart already, so only different banners touch.
public sealed partial class Campaign
{
    public const float RamSpeed = 70f;
    public const float RamDamagePer = 12f;
    private const float ContactReach = .8f;
    private const float ContactSpring = 3f;
    private const float ContactSoftness = .2f;
    private const float ContactRestitution = .35f;
    private const float MaxContactSeparation = 140f;

    private void ResolveHullContacts()
    {
        var nearby = tacticalRuntime.Nearby;
        foreach (var ship in active)
        {
            if (!ship.Alive || ship.Docked) continue;
            var radius = ShipRadius(ship);
            boltGrid.GatherInRange(ship.Position, (radius + TacticalRuntime.MaxShipRadius) * ContactReach, nearby);
            foreach (var other in nearby)
            {
                // Each pair once, lower id first; GatherInRange already skips docked and dead hulls.
                if (other.Id.Value <= ship.Id.Value || other.TransitSeconds != 0 || other.Banner == ship.Banner) continue;
                var reach = (radius + ShipRadius(other)) * ContactReach;
                var offset = other.Position - ship.Position;
                var distanceSquared = offset.LengthSquared();
                if (distanceSquared >= reach * reach) continue;
                var distance = MathF.Sqrt(distanceSquared);
                // Coincident hulls part along a fixed id-derived axis so the result never depends on float noise.
                var normal = distance > 1e-3f ? offset / distance : Unit(ship.Id.Value * 2.399f + other.Id.Value);
                var closing = Vector2.Dot(ship.Velocity - other.Velocity, normal);
                var separation = MathF.Min(MaxContactSeparation, (reach - distance) * ContactSpring);
                var impact = closing > 0f;
                var wanted = impact ? MathF.Max(separation, closing * ContactRestitution) : separation;
                var change = (closing + wanted) * (impact ? 1f : ContactSoftness);
                if (change <= 0f) continue;
                var massA = TacticalRuntime.EffectiveMass(ship);
                var massB = TacticalRuntime.EffectiveMass(other);
                var total = massA + massB;
                ship.Velocity -= normal * (change * massB / total);
                other.Velocity += normal * (change * massA / total);
                if (closing <= RamSpeed) continue;
                var bump = Math.Max(1, (int)MathF.Round((closing - RamSpeed) / RamDamagePer));
                var point = ship.Position + normal * MathF.Min(distance, radius);
                Damage(ship, Math.Max(1, (int)MathF.Round(bump * massB * 2f / total)), point, ship.Banner,
                    contact: ImpactOutcome.Scrape, allowEscort: false);
                Damage(other, Math.Max(1, (int)MathF.Round(bump * massA * 2f / total)), point, other.Banner,
                    contact: ImpactOutcome.Scrape, allowEscort: false);
            }
        }
    }
}

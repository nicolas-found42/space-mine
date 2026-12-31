using System.Numerics;

namespace FarClaim.Core;

// Ship-to-ship contact. Each hull is a capsule laid along its keel, so a bow can glance off a flank and a long
// hauler is hard to pass alongside. After the bolts move, each touching pair is pushed apart through its
// velocities only, so positions stay where this tick's hits were scored: a soft spring for slow drift-overlap
// and a mass-weighted bounce for a closing impact. The impulse acts at the contact point, so an off-centre
// blow also sets both hulls turning. Above ramming speed the blow damages both hulls and wears the section
// that took it. Pairs come from the bolt grid rebuilt this tick, so the pass stays local and cheap in the
// 250-ship workload. Hulls of one banner already steer apart in wings, convoys and berth queues, so within a
// banner only the flagship touches its own traffic: the other hull gives way and neither takes damage.
public sealed partial class Campaign
{
    public const float RamSpeed = 70f;
    public const float RamDamagePer = 12f;
    private const float ContactSpring = 3f;
    private const float ContactSoftness = .2f;
    private const float ContactRestitution = .35f;
    private const float MaxContactSeparation = 140f;
    private const float MaxContactSpin = 2.5f;
    // Capsule half-length and half-beam in hull radii.
    private const float CapsuleLength = .45f;
    private const float CapsuleBeam = .55f;

    private void ResolveHullContacts()
    {
        if (contactPairCount == 0 || fineActive is null) return;
        var ships = fineActive;
        for (var i = 0; i < contactPairCount; i++)
        {
            var ship = ships[contactPairA[i]];
            var other = ships[contactPairB[i]];
            if (!ship.Alive || ship.Docked || !other.Alive || other.Docked ||
                ship.TransitSeconds != 0 || other.TransitSeconds != 0) continue;
            if (ship.Id.Value > other.Id.Value) (ship, other) = (other, ship);
            if (!HullsTouch(ship, other, out var normal, out var point, out var depth)) continue;

            var armA = point - ship.Position;
            var armB = point - other.Position;
            var velocityA = PieceVelocity(ship, armA);
            var velocityB = PieceVelocity(other, armB);
            var relative = velocityA - velocityB;
            var closing = Vector2.Dot(relative, normal);
            // Within one banner only the flagship touches its own traffic, and that traffic gives way to it.
            var friendly = ship.Banner == other.Banner;
            if (friendly && ship.Id != State.Flagship && other.Id != State.Flagship) continue;

            var separation = MathF.Min(MaxContactSeparation, depth * ContactSpring);
            var impact = closing > 0f;
            var wanted = impact ? MathF.Max(separation, closing * ContactRestitution) : separation;
            var change = (closing + wanted) * (impact ? 1f : ContactSoftness);
            if (change <= 0f) continue;

            var massA = TacticalRuntime.EffectiveMass(ship);
            var massB = TacticalRuntime.EffectiveMass(other);
            // Inverse mass and inertia; a flagship meeting its own traffic acts as an immovable hull.
            var fixedA = friendly && ship.Id == State.Flagship;
            var fixedB = friendly && other.Id == State.Flagship;
            var inverseA = fixedA ? 0f : 1f / massA;
            var inverseB = fixedB ? 0f : 1f / massB;
            var spinA = fixedA ? 0f : 1f / Inertia(ship, massA);
            var spinB = fixedB ? 0f : 1f / Inertia(other, massB);
            var leverA = Cross(armA, normal);
            var leverB = Cross(armB, normal);
            var impulse = change / (inverseA + inverseB + leverA * leverA * spinA + leverB * leverB * spinB);
            ship.Velocity -= normal * (impulse * inverseA);
            other.Velocity += normal * (impulse * inverseB);
            if (!fixedA) ship.TurnSpeed = Math.Clamp(ship.TurnSpeed - leverA * impulse * spinA, -MaxContactSpin, MaxContactSpin);
            if (!fixedB) other.TurnSpeed = Math.Clamp(other.TurnSpeed + leverB * impulse * spinB, -MaxContactSpin, MaxContactSpin);

            if (friendly || closing <= RamSpeed)
            {
                // Give a perceptible bump the same feedback as a glancing rock strike.
                // Ignore resting overlap so the spring cannot chatter every tick.
                if (closing > 10f && (ship.Id == State.Flagship || other.Id == State.Flagship))
                {
                    var pilot = ship.Id == State.Flagship ? ship : other;
                    Emit(NoticeKind.Hit, point, pilot.Position, pilot.Banner, impact: ImpactOutcome.Scrape, subject: pilot.Id);
                }
                continue;
            }
            var bump = Math.Max(1, (int)MathF.Round((closing - RamSpeed) / RamDamagePer));
            var total = massA + massB;
            var severity = MathF.Min(2.2f, closing * closing / (4f * RamSpeed * RamSpeed));
            Damage(ship, Math.Max(1, (int)MathF.Round(bump * massB * 2f / total)), point, ship.Banner,
                contact: ImpactOutcome.Scrape, allowEscort: false, severity: severity, travel: -relative);
            Damage(other, Math.Max(1, (int)MathF.Round(bump * massA * 2f / total)), point, other.Banner,
                contact: ImpactOutcome.Scrape, allowEscort: false, severity: severity, travel: relative);
        }
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    // A hull turns about its centre like a slender plate: inertia grows with its length squared.
    private static float Inertia(Ship ship, float mass)
    {
        var radius = ShipRadius(ship);
        return mass * radius * radius * .36f;
    }

    // Closest points of the two keel segments. A positive depth means the capsules overlap.
    internal static bool HullsTouch(Ship a, Ship b, out Vector2 normal, out Vector2 point, out float depth)
    {
        var ra = ShipRadius(a);
        var rb = ShipRadius(b);
        var halfA = a.Forward * (ra * CapsuleLength);
        var halfB = b.Forward * (rb * CapsuleLength);
        var (pa, pb) = ClosestPoints(a.Position - halfA, a.Position + halfA, b.Position - halfB, b.Position + halfB);
        var offset = pb - pa;
        var reach = (ra + rb) * CapsuleBeam;
        var distanceSquared = offset.LengthSquared();
        normal = default;
        point = default;
        depth = 0;
        if (distanceSquared >= reach * reach) return false;
        var distance = MathF.Sqrt(distanceSquared);
        // Coincident keels part along a fixed id-derived axis so the result never depends on float noise.
        normal = distance > 1e-3f ? offset / distance : Unit(a.Id.Value * 2.399f + b.Id.Value);
        depth = reach - distance;
        point = pa + normal * (ra * CapsuleBeam - depth * .5f);
        return true;
    }

    private static (Vector2, Vector2) ClosestPoints(Vector2 p1, Vector2 q1, Vector2 p2, Vector2 q2)
    {
        var d1 = q1 - p1;
        var d2 = q2 - p2;
        var r = p1 - p2;
        var a = d1.LengthSquared();
        var e = d2.LengthSquared();
        var f = Vector2.Dot(d2, r);
        float s, t;
        if (a <= 1e-6f && e <= 1e-6f) return (p1, p2);
        if (a <= 1e-6f)
        {
            s = 0;
            t = Math.Clamp(f / e, 0, 1);
        }
        else
        {
            var c = Vector2.Dot(d1, r);
            if (e <= 1e-6f)
            {
                t = 0;
                s = Math.Clamp(-c / a, 0, 1);
            }
            else
            {
                var b = Vector2.Dot(d1, d2);
                var denominator = a * e - b * b;
                s = denominator > 1e-6f ? Math.Clamp((b * f - c * e) / denominator, 0, 1) : 0;
                t = (b * s + f) / e;
                if (t < 0)
                {
                    t = 0;
                    s = Math.Clamp(-c / a, 0, 1);
                }
                else if (t > 1)
                {
                    t = 1;
                    s = Math.Clamp((b - c) / a, 0, 1);
                }
            }
        }
        return (p1 + d1 * s, p2 + d2 * t);
    }
}

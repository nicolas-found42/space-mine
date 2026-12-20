using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    // Only the active sector advances at 60 Hz, like ships, loose cargo and bolts.
    private bool MoveRocks(Sector sector)
    {
        var rocks = sector.Rocks;
        var moved = false;
        var bodyCount = 0;
        for (int i = 0; i < rocks.Count; i++)
        {
            var rock = rocks[i];
            if (rock.Body is not { } body) continue;
            bodyCount++;
            var before = rock.Position;
            if (rock.VaporOffset != default)
                rock.VaporOffset = rock.VaporOffset.LengthSquared() < 1e-6f ? default : rock.VaporOffset * (1 - StepTime);
            if (body.Spin != 0f) body.Angle = Wrap(body.Angle + body.Spin * StepTime);
            if (body.Velocity != default) rock.Position += body.Velocity * StepTime;
            if (rock.Position.LengthSquared() > (Radius - rock.Bounds) * (Radius - rock.Bounds))
            {
                var outward = Vector2.Normalize(rock.Position);
                rock.Position = outward * (Radius - rock.Bounds);
                body.Velocity -= outward * (1.4f * Math.Max(0, Vector2.Dot(outward, body.Velocity)));
            }
            if (rock.Position != before) moved = true;
        }
        if (bodyCount == 0)
        {
            rockBodyCount = 0;
            rockCollisionsPending = false;
            return false;
        }
        var newBodies = bodyCount != rockBodyCount;
        if (newBodies) rockBodyCount = bodyCount;
        if (moved || rockCollisionsPending || newBodies)
        {
            var collided = false;
            for (var i = 0; i < rocks.Count; i++)
            {
                var a = rocks[i];
                if (a.Body == null) continue;
                for (var j = 0; j < rocks.Count; j++)
                {
                    var b = rocks[j];
                    if (j == i || j < i && b.Body != null) continue;
                    if (!Touch(a.Position, a.Body, b, out var normal, out var depth, out var point)) continue;
                    var massA = RockMass(a);
                    var massB = RockMass(b);
                    var restitution = (RockCollisionRestitution(a.Material) + RockCollisionRestitution(b.Material)) * 0.5f;
                    ExchangeImpulse(a.Body, a.Position, massA, b.Body!, b.Position, massB, normal, point, restitution);
                    a.Position += normal * depth * (massB / (massA + massB));
                    b.Position -= normal * depth * (massA / (massA + massB));
                    moved = true;
                    collided = true;
                }
            }
            rockCollisionsPending = collided;
        }
        if (moved)
        {
            var changed = false;
            if (rocks.Count != rockKeyCount)
            {
                changed = true;
            }
            else
            {
                for (var i = 0; i < rocks.Count; i++)
                {
                    var rock = rocks[i];
                    var pos = rock.Position;
                    var bounds = rock.Bounds;
                    var obstacle = ObstacleRangeKey(rock);
                    var debris = FineRangeKey(pos.X, pos.Y, bounds + RockDebrisPadding);
                    var ship = FineRangeKey(pos.X, pos.Y, bounds + RockShipPadding);
                    var small = FineRangeKey(pos.X, pos.Y, bounds + RockSmallShipPadding);
                    if (obstacle != rockBuildObstacleKey[i] || debris != rockBuildDebrisKey[i] ||
                        ship != rockBuildShipKey[i] || small != rockBuildSmallKey[i])
                    {
                        changed = true;
                        break;
                    }
                }
            }
            if (changed) rockGridDirty = true;
        }
        return false;
    }

    // Test exposed cells only. A concave remnant can pass around, or straddle, another piece.
    private static bool Touch(Vector2 position, RockBody a, Rock b, out Vector2 normal, out float depth, out Vector2 point)
    {
        normal = point = default;
        depth = 0;
        var reach = a.Extent + b.Bounds;
        if (Vector2.DistanceSquared(position, b.Position) >= reach * reach) return false;
        var other = b.Shape;
        for (var y = 0; y < RockBody.Size; y++)
        {
            // Exclude cells with all four neighbours. Keep row-major order for equal depths.
            var row = a.Rows[y];
            var interior = y == 0 || y == RockBody.Size - 1 ? 0u :
                (row << 1) & (row >> 1) & a.Rows[y - 1] & a.Rows[y + 1];
            for (var bits = row & ~interior; bits != 0; bits &= bits - 1)
            {
                var cell = y * RockBody.Size + BitOperations.TrailingZeroCount(bits);
                var p = position + a.Offset(RockBody.Cell(cell));
                if (!other.Contact(p - b.Position, a.Pitch * .5f, out var n, out var d, out _) || d <= depth) continue;
                point = p - n * a.Pitch * .5f;
                normal = n;
                depth = d;
            }
        }
        if (depth <= 0) return false;
        b.Body = other;
        return true;
    }

    private static float RockCollisionRestitution(Material material) => material switch
    {
        Material.Alloy or Material.Ore => 0.60f,
        Material.Ice => 0.42f,
        _ => 0.52f
    };

    private static void ExchangeImpulse(RockBody a, Vector2 posA, float massA, RockBody b, Vector2 posB,
        float massB, Vector2 normal, Vector2 point, float restitution)
    {
        var armA = point - posA;
        var armB = point - posB;
        var closing = Vector2.Dot(b.SurfaceVelocity(armB) - a.SurfaceVelocity(armA), normal);
        if (closing <= 0) return;
        var leverA = Vector2.Dot(armA, RockBody.Perp(normal));
        var leverB = Vector2.Dot(armB, RockBody.Perp(normal));
        var inverse = (1 + leverA * leverA / a.Inertia) / massA + (1 + leverB * leverB / b.Inertia) / massB;
        var impulse = normal * (restitution * closing / inverse);
        a.Push(impulse, armA, massA);
        b.Push(-impulse, armB, massB);
    }

    private const float LooseCargoRadius = 4;

    private void DriftDebris(Sector sector, Flotsam item, Vector2 start)
    {
        var piece = item.Body;
        var touched = false;
        if (piece != null)
        {
            piece.Velocity = item.Velocity;
            piece.Angle = Wrap(piece.Angle + StepTime * piece.Spin);
        }
        var padding = piece?.Extent ?? LooseCargoRadius;
        var rockCount = 0;
        if (piece != null ? RockMaskAt(sector, item.Position, rockShipMask)
                : RockMaskAt(sector, item.Position, rockDebrisMask))
            rockCount = GatherRocks(sector, item.Position.X - padding, item.Position.Y - padding,
                item.Position.X + padding, item.Position.Y + padding);
        var rocks = sector.Rocks;
        for (var h = 0; h < rockCount; h++)
        {
            var rock = rocks[rockHits[h]];
            if (piece != null)
            {
                if (!Touch(item.Position, piece, rock, out var n, out var depth, out var point)) continue;
                ExchangeImpulse(piece, item.Position, item.Units * Density(item.Material), rock.Body!, rock.Position,
                    RockMass(rock), n, point, RockCollisionRestitution(rock.Material));
                item.Position += n * depth;
                item.Velocity = piece.Velocity;
            }
            else
            {
                var delta = item.Position - rock.Position;
                var reach = rock.Bounds + LooseCargoRadius;
                if (delta.LengthSquared() >= reach * reach) continue;
                var body = rock.Shape;
                if (!body.Contact(delta, LooseCargoRadius, out var normal, out var overlap, out _)) continue;
                item.Position += normal * overlap;
                DeflectLooseCargo(item, normal, body.Velocity);
                touched = true;
            }
        }
        if (piece == null && !touched && Vector2.DistanceSquared(start, item.Position) >
            4 * LooseCargoRadius * LooseCargoRadius) CatchFastCargo(sector, item, start);
    }

    private static void DeflectLooseCargo(Flotsam item, Vector2 normal, Vector2 surfaceVelocity) =>
        item.Velocity -= normal * (1.4f * Math.Min(0, Vector2.Dot(item.Velocity - surfaceVelocity, normal)));

    private void CatchFastCargo(Sector sector, Flotsam item, Vector2 start)
    {
        var travel = item.Position - start;
        var normal = Vector2.Zero;
        var surfaceVelocity = Vector2.Zero;
        var earliest = 1f;
        var count = GatherRocks(sector,
            MathF.Min(start.X, item.Position.X) - LooseCargoRadius,
            MathF.Min(start.Y, item.Position.Y) - LooseCargoRadius,
            MathF.Max(start.X, item.Position.X) + LooseCargoRadius,
            MathF.Max(start.Y, item.Position.Y) + LooseCargoRadius);
        var rocks = sector.Rocks;
        for (var h = 0; h < count; h++)
        {
            var rock = rocks[rockHits[h]];
            var frameTravel = (rock.Body?.Velocity ?? Vector2.Zero) * StepTime;
            var relative = travel - frameTravel;
            var offset = start - rock.Position + frameTravel;
            var t = Math.Clamp(-Vector2.Dot(relative, offset) / Math.Max(.0001f, relative.LengthSquared()), 0, earliest);
            var reach = rock.Bounds + LooseCargoRadius;
            if ((offset + relative * t).LengthSquared() > reach * reach) continue;
            var body = rock.Shape;
            var hit = earliest;
            if (!body.SweptContact(offset, relative, LooseCargoRadius, ref hit, out var impactNormal) ||
                impactNormal == default || Vector2.Dot(impactNormal, relative) >= 0) continue;
            normal = impactNormal;
            earliest = hit;
            surfaceVelocity = body.Velocity;
        }
        if (normal == default) return;
        item.Position = start + travel * earliest + normal * .001f;
        DeflectLooseCargo(item, normal, surfaceVelocity);
    }

    private static Flotsam? CastCargo(Sector sector, Vector2 origin, Vector2 axis, ref float distance)
    {
        Flotsam? target = null;
        foreach (var item in sector.Flotsam)
        {
            var delta = item.Position - origin;
            var along = Math.Clamp(Vector2.Dot(delta, axis), 0, distance);
            var radius = item.Body?.Extent ?? 5;
            if ((delta - axis * along).LengthSquared() > radius * radius) continue;
            if (item.Body is { } piece)
            {
                if (!piece.Cast(-delta, axis, distance, out along, out _)) continue;
            }
            else
            {
                var projected = Vector2.Dot(delta, axis);
                var cross = delta - projected * axis;
                along = Math.Max(0, projected - MathF.Sqrt(Math.Max(0, radius * radius - cross.LengthSquared())));
            }
            distance = along;
            target = item;
        }
        return target;
    }

    private static void PushCargo(Flotsam target, Vector2 contact, Vector2 impulse)
    {
        var mass = target.Units * Density(target.Material);
        if (target.Body is { } body)
        {
            body.Velocity = target.Velocity;
            body.Push(impulse, contact - target.Position, mass);
            target.Velocity = body.Velocity;
        }
        else target.Velocity += impulse / mass;
    }

    private const float StasisRetention = .24f;

    private bool StrikeCargo(Sector sector, Projectile shot, Vector2 axis, float distance)
    {
        var target = CastCargoActive(sector, shot.Position, axis, ref distance);
        if (target == null) return false;
        var contact = shot.Position + axis * distance;
        if (shot.Emitter == Module.StasisOrb)
        {
            target.Velocity *= StasisRetention;
            if (target.Body is { } body)
            {
                body.Velocity = target.Velocity;
                body.Spin *= StasisRetention;
            }
        }
        else PushCargo(target, contact, axis * shot.Damage * 38);
        Emit(NoticeKind.Hit, contact, target.Position, shot.Banner, target.Material);
        return true;
    }

    // A hull in front of the face intercepts the cutter, including friendly traffic.
    // Docked ships have no exposed hull in the playfield.
    private Ship? CutterBlocker(Ship pilot, Vector2 origin, Vector2 axis, ref float distance)
    {
        Ship? blocker = null;
        foreach (var other in State.Ships)
        {
            if (other == pilot || other.Sector != pilot.Sector || !other.Alive || other.Docked || other.TransitSeconds > 0) continue;
            var delta = other.Position - origin;
            var radius = ShipRadius(other);
            var along = Vector2.Dot(delta, axis);
            if (along < 0 || along - radius >= distance) continue;
            var side = delta - axis * along;
            var chord = radius * radius - side.LengthSquared();
            if (chord <= 0) continue;
            var entry = Math.Max(0, along - MathF.Sqrt(chord));
            if (entry >= distance) continue;
            distance = entry;
            blocker = other;
        }
        return blocker;
    }

    private void CollideRock(Ship ship, Sector sector, bool maskChecked = false)
    {
        // A modular hull meets rock with one disc per occupied cell (HullFootprint); others with one circle.
        if (!maskChecked && !HullFootprint.Shaped(ship) && !RockMaskAt(sector, ship.Position, rockShipMask)) return;
        var reach = PilotReach(ship);
        Span<Vector2> discs = stackalloc Vector2[HullLayout.CellCount];
        var discCount = -1;
        var hull = 0f;
        var count = GatherRocks(sector, ship.Position.X - reach, ship.Position.Y - reach,
            ship.Position.X + reach, ship.Position.Y + reach);
        var rocks = sector.Rocks;
        for (var h = 0; h < count; h++)
        {
            var rock = rocks[rockHits[h]];
            var delta = ship.Position - rock.Position;
            if (delta.LengthSquared() >= (rock.Bounds + reach) * (rock.Bounds + reach)) continue;
            if (discCount < 0) discCount = HullFootprint.Discs(ship, RockCircle(ship), discs, out hull);
            var body = rock.Shape;
            var touched = false;
            var normal = Vector2.Zero;
            var overlap = 0f;
            var cell = -1;
            var disc = Vector2.Zero;
            for (var i = 0; i < discCount; i++)
            {
                if (!body.Contact(delta + discs[i], hull, out var n, out var o, out var c) || touched && o <= overlap) continue;
                (touched, normal, overlap, cell, disc) = (true, n, o, c, discs[i]);
            }
            if (!touched) continue;
            if (rock.Body is null) rockGridDirty = true;
            rock.Body = body;
            ref var shipPosition = ref ship.PositionRef;
            ref var shipVelocity = ref ship.VelocityRef;
            shipPosition += normal * overlap;
            var point = shipPosition + disc - normal * hull;
            var arm = point - rock.Position;
            var relative = shipVelocity - body.SurfaceVelocity(arm);
            var speed = -Vector2.Dot(normal, relative);
            if (speed <= 0) continue;
            ship.TravelTicks = 0;
            var shipMass = FlightDynamics.Mass(ship);
            var mass = RockMass(rock);
            var lever = Vector2.Dot(arm, RockBody.Perp(normal));
            var force = speed * (1 + FlightDynamics.RockRestitution) /
                (1 / shipMass + (1 + lever * lever / body.Inertia) / mass);
            var slide = relative + normal * speed;
            var impulse = normal * force - slide * Math.Min(shipMass, FlightDynamics.RockFriction * force / Math.Max(.001f, slide.Length()));
            shipVelocity += impulse / shipMass;
            body.Push(-impulse, arm, mass);
            if (speed <= FlightDynamics.ImpactThreshold) continue;
            var damage = FlightDynamics.ImpactDamage(shipMass, speed);
            if (damage > 0)
                Damage(ship, damage, point, ship.Banner, contact: ImpactOutcome.Scrape, severity: MathF.Min(2.2f,
                    speed * speed / (4f * FlightDynamics.ImpactThreshold * FlightDynamics.ImpactThreshold)), travel: -relative);
            else Emit(NoticeKind.Hit, point, ship.Position, ship.Banner, impact: ImpactOutcome.Scrape, subject: ship.Id);
            if (damage >= 4)
            {
                // A hull can strike the inside of a cut, far from a radial approach to the centre.
                ImpactRock(sector, new(rock, cell, point, -normal, hull), damage * .8f, 1.7f, ship.Banner, transfer: false);
                return; // A hard collision can change the sector list.
            }
        }
    }
}

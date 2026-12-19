using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    private readonly record struct RockHit(Rock Rock, int Cell, Vector2 Point, Vector2 Axis, float Distance);

    // The broad phase is a circle. Once a face is open the grid, including empty
    // space between two prongs, is authoritative for both tools and moving objects.
    private static RockHit? CastRocks(Sector sector, Vector2 origin, Vector2 axis, float reach)
    {
        RockHit? hit = null;
        foreach (var rock in sector.Rocks)
        {
            var delta = rock.Position - origin;
            var along = Vector2.Dot(delta, axis);
            if (along < -rock.Bounds || along > reach + rock.Bounds) continue;
            if ((delta - along * axis).LengthSquared() > rock.Bounds * rock.Bounds) continue;
            var body = rock.Shape;
            if (!body.Cast(-delta, axis, reach, out var distance, out var cell)) continue;
            reach = distance;
            hit = new(rock, cell, origin + axis * distance, axis, distance);
        }
        return hit;
    }

    private static RockHit Surface(Rock rock, Vector2 from)
    {
        var body = rock.Body ??= rock.Shape;
        var delta = rock.Position - from;
        var axis = delta.LengthSquared() > .001f ? Vector2.Normalize(delta) : Vector2.UnitX;
        var start = -axis * (body.Extent + 1);
        if (body.Cast(start, axis, 2 * body.Extent + 2, out var gap, out var cell))
            return new(rock, cell, rock.Position + start + axis * gap, axis, gap);
        // In a deeply concave remnant the mass centre may be empty.
        cell = RockBody.Cells(body.Rows).MinBy(i => Vector2.DistanceSquared(body.Offset(RockBody.Cell(i)), start));
        return new(rock, cell, rock.Position + body.Offset(RockBody.Cell(cell)), axis, 0);
    }

    public static float Hardness(Rock rock) => (4 + rock.Grade * 2) * (rock.Material switch
    {
        Material.Ice => .78f, Material.Silica => 1.12f, _ => 1f
    });

    private static float Density(Material material) => material switch
    {
        Material.Ice => 6, Material.Silica => 10, _ => 14
    };

    private static float RockMass(Rock rock) => Density(rock.Material) * rock.Units;

    private void Extract(Sector sector, Rock rock, int amount, Vector2 from)
    {
        if (amount > 0) Excavate(sector, Surface(rock, from), amount, 16f, Vector2.Zero);
    }

    private readonly record struct Piece(Vector2 Position, RockBody Body);

    private Piece Excavate(Sector sector, RockHit hit, int amount, float width, Vector2 ejection, bool resonate = false)
    {
        rockGridDirty = true;
        var rock = hit.Rock;
        var original = rock.Body ??= rock.Shape;
        // Artificial high-density trial feed can outlast its last cell.
        if (original.Count == 1 && rock.Units > amount)
        {
            rock.Body = original = RockBody.Whole(rock);
            hit = Surface(rock, hit.Point);
        }
        var center = rock.Position;
        var plume = VaporCenter(rock);
        var count = amount == rock.Units ? original.Count :
            Math.Clamp((int)MathF.Round(original.Count * (amount / (float)rock.Units)), 1, original.Count - 1);
        var (cut, islands) = original.Excise(hit.Cell, hit.Axis, width, count, resonate);
        var offset = original.Offset(cut.Center);
        var piece = new Piece(center + offset, cut);
        // Tool speed specifies separation of the two centres. Divide it between
        // the bodies by mass, so the last sliver cannot receive an unbounded kick.
        if (amount < rock.Units) ejection *= (rock.Units - amount) / (float)rock.Units;
        cut.Velocity += ejection;
        cut.Scars.Clear();
        var impulse = ejection * (amount * Density(rock.Material));
        var remaining = rock.Units - amount;
        rock.Units = remaining;
        if (remaining == 0)
        {
            sector.Rocks.Remove(rock);
            if (State.PulseTarget == rock.Id) ClearPulse();
            return piece;
        }

        // Allocate whole tons once. The largest island keeps the claim, ID and work order.
        var cellsLeft = original.Count - cut.Count;
        var correction = original.Velocity * (remaining + amount) - cut.Velocity * amount;
        var traceLeft = Math.Min(remaining, rock.TraceRemaining);
        for (var i = islands.Count - 1; i >= 0; i--)
        {
            var body = islands[i];
            var position = center + original.Offset(body.Center);
            var units = i == 0 ? remaining :
                Math.Min(remaining - 1, (int)MathF.Round(remaining * (body.Count / (float)cellsLeft)));
            var traceShare = i == 0 ? Math.Min(units, traceLeft) :
                Math.Clamp((int)MathF.Round(traceLeft * (units / (float)remaining)),
                    Math.Max(0, traceLeft - (remaining - units)), Math.Min(units, traceLeft));
            cellsLeft -= body.Count;
            remaining -= units;
            traceLeft -= traceShare;
            if (units == 0) continue; // Sub-ton dust has no recoverable payload.
            if (i != 0)
            {
                var away = body.Center - islands[0].Center;
                if (away.LengthSquared() > .001f)
                    body.Velocity += resonate
                        ? original.Offset(body.Center) * .31f
                        : 9 * Vector2.Normalize(original.Offset(body.Center) - original.Offset(islands[0].Center));
            }
            correction -= body.Velocity * units;
            var fragment = rock;
            if (i != 0)
            {
                if (sector.Rocks.Count >= MaximumRocks - (sector.Lift?.Pieces ?? 0))
                {
                    AddDebris(sector, position, body.Velocity, rock.Material, units, body);
                    continue;
                }
                fragment = new Rock
                {
                    Id = new(State.NextRock++), Material = rock.Material, Grade = rock.Grade,
                    Scanned = rock.Scanned, Lunar = rock.Lunar, Bored = rock.Bored
                };
                sector.Rocks.Add(fragment);
            }
            fragment.Units = units;
            fragment.TraceRemaining = traceShare;
            fragment.Body = body;
            fragment.Position = position;
            fragment.Radius = Math.Max(1, (int)MathF.Round(body.Pitch * MathF.Sqrt(body.Count / MathF.PI)));
            fragment.Fracture = body.Scars.Count == 0 ? 0 : body.Scars.Max(s => s.Work);
            if (i == 0)
            {
                // Ice already in flight cannot jump to the new centroid when
                // its surface recedes. Let freshly emitted vapor replace it.
                if (rock.Material == Material.Ice)
                    rock.VaporOffset += plume - VaporCenter(rock);
                if (rock.AnchorCell is { } anchor && !body.Solid(anchor % RockBody.Size, anchor / RockBody.Size))
                {
                    rock.AnchorCell = null;
                    rock.NotchTicks = 0;
                    if (State.PulseTarget == rock.Id) ClearPulse();
                }
                // Whole-ton rounding and multiple daughters change the mass split.
                // Assign the balancing linear impulse to the largest remnant.
                body.Push(-impulse, piece.Position - position, RockMass(fragment));
                body.Velocity += (correction + ejection * amount) / units;
            }
        }
        return piece;
    }

    private void ImpactRock(Sector sector, RockHit hit, float power, float width, Banner banner, bool transfer = true)
    {
        var rock = hit.Rock;
        var body = rock.Body ??= rock.Shape;
        if (transfer) body.Push(hit.Axis * power * 32, hit.Point - rock.Position, RockMass(rock));
        var limit = Hardness(rock);
        rock.Fracture = body.Stress(hit.Cell, power, limit);
        if (rock.Fracture < limit)
        {
            Emit(NoticeKind.Hit, hit.Point, hit.Point - hit.Axis, banner, rock.Material);
            return;
        }
        var tons = Math.Min(rock.Units, Math.Clamp((int)(rock.Fracture / limit), 1, 5));
        var piece = Excavate(sector, hit, tons, width, -hit.Axis * 28);
        AddDebris(sector, piece.Position, piece.Body.Velocity, rock.Material, tons, piece.Body);
        Emit(NoticeKind.Break, hit.Point, piece.Position, banner, rock.Material);
    }
}

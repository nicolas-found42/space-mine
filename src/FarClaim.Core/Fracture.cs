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
    private const int LooseTons = 2;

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
            Math.Clamp((int)MathF.Round(amount * CellsPerTon(rock)), 1, original.Count - 1);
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
        var correction = original.Velocity * (remaining + amount) - cut.Velocity * amount;
        if (islands.Count > 1) { rock.Spoil = 0; rock.SpoilShape = null; }
        Settle(sector, rock, original, islands, center, plume, correction + ejection * amount, -impulse,
            piece.Position, resonate, keepHeat: false);
        return piece;
    }

    // Assign the remaining whole tons to the surviving islands by cell share.
    // The largest island keeps the rock's identity; the others become new rocks
    // or debris. `momentum` is the linear momentum left for the islands to carry.
    private void Settle(Sector sector, Rock rock, RockBody original, List<RockBody> islands, Vector2 center,
        Vector2 plume, Vector2 momentum, Vector2 impulse, Vector2 impulseAt, bool resonate, bool keepHeat, bool mined = false)
    {
        var remaining = rock.Units;
        var cellsLeft = islands.Sum(b => b.Count);
        var correction = momentum;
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
                // A loose sliver of a ton or two is cargo, not a new rock to cut.
                if (sector.Rocks.Count >= MaximumRocks - (sector.Lift?.Pieces ?? 0) ||
                    mined && units <= LooseTons && rock.Material != Material.Relics && traceShare == 0)
                {
                    if (mined && units <= LooseTons) State.Progress.HandMined += units;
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
            if (i != 0 || !keepHeat) fragment.Fracture = body.Scars.Count == 0 ? 0 : body.Scars.Max(s => s.Work);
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
                body.Push(impulse, impulseAt - position, RockMass(fragment));
                body.Velocity += correction / units;
            }
        }
    }

    // Continuous ablation. Work heats the exact face cell the ray reaches. Once the
    // face holds enough energy for a bite, that cell and its nearest neighbours
    // across the bore leave the body, so the channel advances along the ray. The
    // removed material is owed as spoil and leaves as a chip once it adds up to a
    // whole ton. Islands separate only when the channel actually severs the body.
    // `yield` is tons removed per Hardness of work, which sets the extraction rate.
    private readonly record struct Spall(int Tons, Piece Chip, bool Severed, bool Spent);

    internal static float CellsPerTon(Rock rock) =>
        (rock.Shape.Count + rock.Spoil) / Math.Max(1f, rock.Units);

    public static float SpallProgress(Rock rock) => Math.Clamp(rock.Spoil / CellsPerTon(rock), 0, 1);

    internal static float BiteCost(Rock rock, float yield) => Hardness(rock) / (yield * CellsPerTon(rock));

    private Spall? Bore(Sector sector, RockHit hit, float work, float yield, int bite, float width, Vector2 ejection,
        int limit = 96, bool mined = true)
    {
        var rock = hit.Rock;
        var original = rock.Body ??= rock.Shape;
        if (original.Count <= 1 && rock.Units > 1)
        {
            rock.Body = original = RockBody.Whole(rock);
            rock.Spoil = 0;
            hit = Surface(rock, hit.Point);
        }
        var cost = BiteCost(rock, yield);
        rock.Fracture += work;
        // The face glows where the tool bites; cells cut away below take their scar with them.
        original.Mark(hit.Cell, rock.Fracture);
        var cells = (int)(rock.Fracture / cost);
        if (cells < bite) return null;
        cells = Math.Min(Math.Min(cells, limit), original.Count);
        rock.Fracture = Math.Min(Math.Max(0, rock.Fracture - cells * cost), cost * bite);
        rockGridDirty = true;

        var perTon = CellsPerTon(rock);
        var center = rock.Position;
        var plume = VaporCenter(rock);
        var (cut, islands) = original.Excise(hit.Cell, hit.Axis, width, cells, false);
        rock.Spoil += cut.Count;
        var spoilShape = rock.SpoilShape ?? new uint[RockBody.Size];
        for (var y = 0; y < RockBody.Size; y++) spoilShape[y] |= cut.Rows[y];
        var tons = Math.Min(rock.Units, (int)(rock.Spoil / perTon + .05f));
        // Less than half a ton of crumbs cannot stand as a rock. They leave with the last chip.
        var spent = islands.Count == 0 || tons >= rock.Units ||
            rock.Units - tons == 1 && islands.Sum(b => b.Count) < perTon * .5f;
        if (spent)
        {
            tons = rock.Units;
            foreach (var crumb in islands)
                for (var y = 0; y < RockBody.Size; y++) spoilShape[y] |= crumb.Rows[y];
        }

        // The chip carries the material actually lifted from the bore.
        var chipBody = tons > 0 ? original.Chip(spoilShape) : cut;
        var chipOffset = original.Offset(chipBody.Center);
        chipBody.Velocity = original.SurfaceVelocity(chipOffset) + ejection;
        chipBody.Scars.Clear();
        var chip = new Piece(center + chipOffset, chipBody);
        if (tons > 0)
        {
            rock.Spoil = Math.Max(0, rock.Spoil - tons * perTon);
            rock.SpoilShape = null;
        }
        else rock.SpoilShape = spoilShape;

        var before = rock.Units;
        rock.Units -= tons;
        if (spent)
        {
            sector.Rocks.Remove(rock);
            if (State.PulseTarget == rock.Id) ClearPulse();
            return new(tons, chip, islands.Count > 1, true);
        }
        var momentum = original.Velocity * before - chipBody.Velocity * tons;
        if (islands.Count > 1)
        {
            // A severing cut settles the owed fraction into the daughters by share.
            rock.Spoil = 0;
            rock.SpoilShape = null;
        }
        else if (rock.SpoilShape is { } shape)
        {
            // Spoil cells are never solid in the surviving body.
            for (var y = 0; y < RockBody.Size; y++) shape[y] &= ~islands[0].Rows[y];
        }
        Settle(sector, rock, original, islands, center, plume, momentum, Vector2.Zero, chip.Position, false, keepHeat: true, mined);
        return new(tons, chip, islands.Count > 1, false);
    }

    private void ImpactRock(Sector sector, RockHit hit, float power, float width, Banner banner, bool transfer = true)
    {
        var rock = hit.Rock;
        var body = rock.Body ??= rock.Shape;
        if (transfer) body.Push(hit.Axis * power * 32, hit.Point - rock.Position, RockMass(rock));
        // A round blasts a crater at the impact cell immediately. One Hardness of
        // impact work still frees about one ton, as before.
        var bite = Math.Clamp((int)(CellsPerTon(rock) * .08f), 1, 4);
        var cap = Math.Max(bite, (int)(CellsPerTon(rock) * 5));
        if (Bore(sector, hit, power, 1, bite, width, -hit.Axis * 28, cap, mined: false) is not { } spall)
        {
            Emit(NoticeKind.Hit, hit.Point, hit.Point - hit.Axis, banner, rock.Material);
            return;
        }
        if (spall.Tons == 0)
        {
            Emit(NoticeKind.Hit, hit.Point, hit.Point - hit.Axis, banner, rock.Material);
            return;
        }
        AddDebris(sector, spall.Chip.Position, spall.Chip.Body.Velocity, rock.Material, spall.Tons, spall.Chip.Body);
        Emit(NoticeKind.Break, hit.Point, spall.Chip.Position, banner, rock.Material);
    }
}

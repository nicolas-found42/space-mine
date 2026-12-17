using System.Numerics;

namespace FarClaim.Core;

// Research note 29 asks for a hull outline edited independently of the interior and shown the same in the trial and
// the campaign; note 28 asks that an entrance be judged with the ship's collision footprint. A modular hull's
// occupied cells are that footprint: one disc per cell, laid out exactly as the designer and flight view draw them
// (column along the keel, row across it). The cell pitch is set so the factory outline (keel plus one panel each
// side) spans the old circular clearance, and a hull without a modular layout keeps the old circle unchanged.
public static class HullFootprint
{
    // Cells either side of the keel row that the factory outline occupies: its half-beam is one and a half cells.
    private const float StarterHalfBeam = 1.5f;

    public static bool Shaped(Ship ship) => ship.Fit.Frame.Layout is { Custom: true } layout && layout.Valid();

    // World units between cell centres for a given circular clearance.
    public static float Pitch(float clearance) => clearance / StarterHalfBeam;

    // Half the widest span across the keel, in cells. A ship enters a cut nose first, so this is what has to fit.
    public static float HalfBeam(HullLayout layout)
    {
        var beam = 0f;
        for (var cell = 0; cell < HullLayout.CellCount; cell++)
            if (layout.Occupied(cell)) beam = MathF.Max(beam, MathF.Abs(cell / HullLayout.Width - 1) + .5f);
        return beam;
    }

    // Distance from the hull centre to the farthest point of any occupied cell disc, in cells.
    public static float Reach(HullLayout layout)
    {
        var reach = 0f;
        for (var cell = 0; cell < HullLayout.CellCount; cell++)
            if (layout.Occupied(cell)) reach = MathF.Max(reach, Offset(cell).Length() + .5f);
        return reach;
    }

    // Cell centre in hull cells: X along the keel toward the prow, Y across it.
    public static Vector2 Offset(int cell) => new(cell % HullLayout.Width - 2, cell / HullLayout.Width - 1);

    // Entrance clearance: the radius a cut must leave free for this hull to pass nose first.
    public static float Clearance(Ship ship, float circle) =>
        Shaped(ship) ? Pitch(circle) * HalfBeam(ship.Fit.Frame.Layout) : circle;

    // Bounding radius for broad-phase checks and contact forecasts.
    public static float Bounds(Ship ship, float circle) =>
        Shaped(ship) ? Pitch(circle) * Reach(ship.Fit.Frame.Layout) : circle;

    // World-space disc centres (relative to the ship) and their shared radius. A hull without a modular layout
    // returns one disc at its centre with the old clearance.
    public static int Discs(Ship ship, float circle, Span<Vector2> centres, out float radius)
    {
        if (!Shaped(ship))
        {
            centres[0] = Vector2.Zero;
            radius = circle;
            return 1;
        }
        var pitch = Pitch(circle);
        radius = pitch * .5f;
        var forward = new Vector2(MathF.Cos(ship.Heading), MathF.Sin(ship.Heading));
        var across = new Vector2(-forward.Y, forward.X);
        var layout = ship.Fit.Frame.Layout;
        var count = 0;
        for (var cell = 0; cell < HullLayout.CellCount; cell++)
        {
            if (!layout.Occupied(cell)) continue;
            var offset = Offset(cell) * pitch;
            centres[count++] = forward * offset.X + across * offset.Y;
        }
        return count;
    }
}

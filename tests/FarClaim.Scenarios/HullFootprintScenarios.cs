using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

// Research notes 29 and 28: a modular hull's occupied cells set its collision footprint, which flight collision and
// the cut-entrance check both use; a hull without a modular layout keeps the old circle.
internal static class HullFootprintScenarios
{
    private const float Pitch = 7.36f;
    // Cells 2 and 12 are the factory outline's side panels; without them only the keel remains.
    private static readonly HullLayout KeelOnly = HullLayout.Starter.Toggle(2).Toggle(12);
    private static readonly HullLayout Wide = HullLayout.Starter.Toggle(1).Toggle(3).Toggle(11).Toggle(13);

    private static uint[] Disc()
    {
        var rows = new uint[RockBody.Size];
        for (var y = 0; y < RockBody.Size; y++)
        for (var x = 0; x < RockBody.Size; x++)
            if (Vector2.Distance(new(x + .5f, y + .5f), new(12.5f, 12.5f)) <= 11.6f) rows[y] |= 1u << x;
        return rows;
    }

    private static Ship Wren(HullLayout layout) =>
        new() { Hull = Hull.Rig, Fit = Catalog.DefaultFit(Hull.Rig) with { Frame = new() { Layout = layout } } };

    public static void Run()
    {
        Check.That(KeelOnly.Valid() && Wide.Valid() && Wide.Panels <= Wide.PanelLimit(Hull.Rig) + 2, "Test layouts are invalid.");
        var legacy = Wren(default);
        Check.That(Campaign.PilotClearance(legacy) == 12 && Campaign.PilotReach(legacy) == 12,
            "A hull without a modular layout lost its old 12 u circle.");
        legacy.ToolsStowed = true;
        Check.That(Campaign.PilotClearance(legacy) == 10, "Stowed tools no longer trim the old circle.");
        Check.That(Campaign.PilotClearance(Wren(HullLayout.Starter)) == 12 && Campaign.PilotReach(Wren(HullLayout.Starter)) == 12,
            "The factory outline no longer spans the old circle.");
        var keel = Wren(KeelOnly);
        Check.That(MathF.Abs(Campaign.PilotClearance(keel) - 4) < .01f && Campaign.PilotReach(keel) == 12,
            $"A keel-only hull reported clearance {Campaign.PilotClearance(keel)} and reach {Campaign.PilotReach(keel)}.");
        var wide = Wren(Wide);
        Check.That(Campaign.PilotClearance(wide) == 12 && Campaign.PilotReach(wide) > 15,
            $"Corner panels left reach at {Campaign.PilotReach(wide)}.");

        // The entrance check: a 22 u gap between remnants is tight for the old circle but a passage for the keel.
        var disc = Disc();
        RockBody Body(uint[] rows) => new() { Rows = rows, Pitch = Pitch, Source = 1 };
        var top = Body(disc.Select((row, y) => y < 11 ? row : 0u).ToArray());
        var bottom = Body(disc.Select((row, y) => y >= 14 ? row : 0u).ToArray());
        var whole = Body(disc).Center;
        var topAt = (top.Center - whole) * Pitch;
        var bottomAt = (bottom.Center - whole) * Pitch;
        var carved = disc.Select((row, y) => y is >= 11 and < 14 ? row : 0u).ToArray();
        OpeningKind Gap(Ship ship) => top.ClassifyOpenings(topAt, [(bottom, bottomAt)], Campaign.PilotClearance(ship))
            .First(o => o.Overlaps(carved)).Kind;
        Check.That(Gap(Wren(default)) == OpeningKind.Tight && Gap(keel) == OpeningKind.Passage,
            $"The cut check ignored the footprint: circle {Gap(Wren(default))}, keel {Gap(keel)}.");

        // Flight collision: beside a rock face, the keel slips past broadside where the circle and the wide hull
        // are pushed off, and the same keel turned end-on to the face touches it.
        var surface = 11.6f * Pitch;
        float Push(Ship design, float heading)
        {
            var game = Campaign.New(41702);
            Check.Park(game, Catalog.Home);
            var ship = game.Flagship;
            ship.Hull = design.Hull;
            ship.Fit = design.Fit;
            ship.Docked = false;
            game.Local.Rocks.Clear();
            var site = new Vector2(600, 0);
            game.Local.Rocks.Add(new Rock { Id = new(900), Position = site, Radius = 85, Units = 400, Material = Material.Ore,
                Grade = 1, Body = Body(disc) });
            ship.Position = site + new Vector2(surface + 8, 0);
            ship.Velocity = Vector2.Zero;
            ship.Heading = heading;
            var before = ship.Position.X;
            game.Step();
            return ship.Position.X - before;
        }
        var broadside = MathF.PI / 2;
        var circle = Push(Wren(default), broadside);
        var slim = Push(keel, broadside);
        var broad = Push(wide, broadside);
        var endOn = Push(keel, 0);
        Check.That(circle > .5f && broad > .5f && MathF.Abs(slim) < .1f && endOn > .5f,
            $"Footprint contact pushes: circle {circle:0.00}, wide {broad:0.00}, keel broadside {slim:0.00}, keel end-on {endOn:0.00}.");

        // The isolated trial reports the same footprint the campaign uses.
        var trial = Campaign.Trial(Hull.Rig, keel.Fit, new(100, false, false, false));
        Check.That(trial.Clearance == Campaign.PilotClearance(keel) && trial.Reach == Campaign.PilotReach(keel),
            "The trial showed a different footprint from the campaign.");

        // Old and modular designs survive a save round trip with their footprint.
        var saved = Campaign.New(41702);
        saved.Flagship.Fit = keel.Fit;
        var loaded = Campaign.Deserialize(saved.Serialize());
        Check.That(Campaign.PilotClearance(loaded.Flagship) == Campaign.PilotClearance(keel), "A reload changed the footprint.");
        Console.WriteLine($"  Hull footprint: old circle 12 u; keel-only clearance {Campaign.PilotClearance(keel):0} u, reach {Campaign.PilotReach(keel):0} u; " +
            $"corner panels reach {Campaign.PilotReach(wide):0.0} u; broadside push circle {circle:0.0} u, keel {slim:0.0} u, keel end-on {endOn:0.0} u.");
    }
}

using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

// Research note 28: flyable passages, recesses and closed pockets judged with ship clearance.
internal static class OpeningScenarios
{
    private const float Pitch = 7.36f;
    private static readonly Vector2 Site = new(600, 0);

    private static uint[] Disc()
    {
        var rows = new uint[RockBody.Size];
        for (var y = 0; y < RockBody.Size; y++)
        for (var x = 0; x < RockBody.Size; x++)
            if (Vector2.Distance(new(x + .5f, y + .5f), new(12.5f, 12.5f)) <= 11.6f) rows[y] |= 1u << x;
        return rows;
    }

    // Clear a horizontal band of rows [top, top + width) between columns [left, right].
    private static uint[] Carve(uint[] rows, int top, int width, int left = 0, int right = RockBody.Size - 1)
    {
        var copy = (uint[])rows.Clone();
        var band = 0u;
        for (var x = left; x <= right; x++) band |= 1u << x;
        for (var y = top; y < top + width; y++) copy[y] &= ~band;
        return copy;
    }

    private static uint[] Hollow(uint[] rows, int x0, int y0, int size)
    {
        var copy = (uint[])rows.Clone();
        for (var y = y0; y < y0 + size; y++)
            for (var x = x0; x < x0 + size; x++) copy[y] &= ~(1u << x);
        return copy;
    }

    private static RockBody Body(uint[] rows) => new() { Rows = rows, Pitch = Pitch, Source = 1 };
    private static uint[] Removed(uint[] before, uint[] after) => before.Zip(after, (a, b) => a & ~b).ToArray();

    // A through-cut separates a 2D body. Each remnant keeps the parent's material
    // coordinates and sits at the world position of its own centre of mass.
    private static (RockBody Body, Vector2 Position)[] Remnants(uint[] disc, int top, int width)
    {
        var parent = Body(disc).Center;
        RockBody Part(Func<int, bool> keep) =>
            Body(Enumerable.Range(0, RockBody.Size).Select(y => keep(y) ? disc[y] : 0u).ToArray());
        return [.. new[] { Part(y => y < top), Part(y => y >= top + width) }
            .Select(body => (body, Site + (body.Center - parent) * Pitch))];
    }

    private static RockOpening Carved(IEnumerable<RockOpening> openings, uint[] carved)
    {
        var found = openings.Where(o => o.Overlaps(carved)).ToArray();
        Check.That(found.Length == 1, $"Expected one carved opening, found {found.Length}.");
        return found[0];
    }

    private static RockOpening Gap(uint[] disc, int top, int width, float clearance)
    {
        var parts = Remnants(disc, top, width);
        return Carved(parts[0].Body.ClassifyOpenings(parts[0].Position, [parts[1]], clearance), Removed(disc, Carve(disc, top, width)));
    }

    public static void Run()
    {
        var disc = Disc();
        Check.That(Body(disc).ClassifyOpenings(12).Count == 0, "A convex rock reported an opening.");

        // Clearance 12 u at 7.36 u per cell needs more than 3.3 cells of width.
        var through = Gap(disc, 10, 5, 12);
        Check.That(through is { Kind: OpeningKind.Passage, Mouths.Length: 2 }, $"A 37 u gap between remnants was {through.Kind}.");
        var squeeze = Gap(disc, 11, 3, 12);
        Check.That(squeeze is { Kind: OpeningKind.Tight, Mouths.Length: 2 }, $"A 22 u gap was {squeeze.Kind} for a 24 u hull.");
        // Stowing tools trims clearance to 10 u, which the 22 u gap admits.
        Check.That(Gap(disc, 11, 3, 10).Kind == OpeningKind.Passage && Gap(disc, 11, 3, 11.5f).Kind == OpeningKind.Tight,
            "Stowed tools did not change what the gap admits.");
        Check.That(Gap(disc, 12, 1, 0).Kind == OpeningKind.Passage, "A point probe could not pass a one-cell gap.");

        var bore = Carve(disc, 10, 5, 0, 12);
        var blind = Carved(Body(bore).ClassifyOpenings(12), Removed(disc, bore));
        Check.That(blind is { Kind: OpeningKind.Recess, Mouths.Length: 1 } && blind.Centroid.X < 12,
            $"A blind bore was {blind.Kind} with {blind.Mouths.Length} mouths.");
        var slot = Carve(disc, 11, 3, 0, 12);
        Check.That(Carved(Body(slot).ClassifyOpenings(12), Removed(disc, slot)).Kind == OpeningKind.Tight,
            "A 22 u slot admitted a 24 u hull.");

        var sealed_ = Hollow(disc, 10, 10, 5);
        var pocket = Carved(Body(sealed_).ClassifyOpenings(12), Removed(disc, sealed_));
        Check.That(pocket is { Kind: OpeningKind.Pocket, Mouths.Length: 0, Cells: 25 }, $"A sealed void was {pocket.Kind}.");
        var opened = Carve(sealed_, 10, 5, 0, 12);
        Check.That(Carved(Body(opened).ClassifyOpenings(12), Removed(disc, opened)).Kind == OpeningKind.Recess,
            "Opening a pocket to one face did not make a recess.");

        // A cached answer belongs to one clearance; a second clearance recomputes.
        var body = Body(slot);
        var first = body.ClassifyOpenings(12);
        Check.That(ReferenceEquals(first, body.ClassifyOpenings(12)) && !ReferenceEquals(first, body.ClassifyOpenings(10)) &&
            body.ClassifyOpenings(float.NaN).Any(o => o.Kind == OpeningKind.Recess), "Opening cache mixed clearances.");

        // Natural outlines are never sealed and, as single bodies, carry no passages.
        var natural = new int[4];
        for (var id = 1; id <= 400; id++)
        {
            var rock = new Rock { Id = new(id), Radius = 30 + id % 63 };
            foreach (var opening in RockBody.Whole(rock).ClassifyOpenings(12)) natural[(int)opening.Kind]++;
        }
        Check.That(natural[(int)OpeningKind.Pocket] == 0 && natural[(int)OpeningKind.Passage] == 0,
            $"Natural rocks reported {natural[0]} pockets and {natural[3]} passages.");

        // The judged passage matches flight, and survives a save: the hull crosses
        // between the reloaded remnants without touching either.
        var game = Stage(Remnants(disc, 10, 5));
        var saved = Campaign.Deserialize(game.Serialize());
        var reloaded = saved.Local.Rocks.Select(r => (r.Body!, r.Position)).ToArray();
        var again = Carved(reloaded[0].Item1.ClassifyOpenings(reloaded[0].Position, [reloaded[1]], 12), Removed(disc, Carve(disc, 10, 5)));
        Check.That(again.Kind == OpeningKind.Passage && again.Cells == through.Cells, "A reloaded split judged its gap differently.");
        Fly(saved, Site.Y + (through.Centroid.Y - Body(disc).Center.Y) * Pitch, out var crossed, out var touched);
        Check.That(crossed && !touched, $"The flagship could not fly the judged passage (crossed {crossed}, touched {touched}).");
        var tight = Stage(Remnants(disc, 11, 3));
        Fly(tight, Site.Y + (squeeze.Centroid.Y - Body(disc).Center.Y) * Pitch, out crossed, out touched);
        Check.That(touched, "The flagship slipped through a gap judged too tight.");
        Console.WriteLine($"    passage, tight, recess and pocket judged at 12 u clearance; flagship crossed the passage; 400 natural outlines: {natural[1]} tight, {natural[2]} recess.");
    }

    private static Campaign Stage((RockBody Body, Vector2 Position)[] parts)
    {
        var game = Campaign.New(41702);
        game.Local.Rocks.Clear();
        foreach (var (body, position) in parts)
            game.Local.Rocks.Add(new Rock
            {
                Id = new(game.State.NextRock++), Position = position, Units = 20, Grade = 2, Scanned = true, Body = body,
                Radius = (int)MathF.Round(Pitch * MathF.Sqrt(body.Count / MathF.PI))
            });
        return game;
    }

    private static void Fly(Campaign game, float lane, out bool crossed, out bool touched)
    {
        var ship = game.Flagship;
        ship.Position = new(Site.X - 140, lane);
        ship.Heading = 0;
        ship.Velocity = new(80, 0);
        crossed = touched = false;
        for (var tick = 0; tick < 9 * Campaign.TicksPerSecond && !crossed; tick++)
        {
            game.Step(default);
            game.ClearSignals();
            touched |= game.Local.Rocks.Any(r => r.Body!.Velocity != default) || MathF.Abs(ship.Position.Y - lane) > .5f;
            crossed = ship.Position.X > Site.X + 140;
        }
    }
}

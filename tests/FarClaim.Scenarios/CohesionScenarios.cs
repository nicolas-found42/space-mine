using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

// Research note 28: cutting resistance is a material field, separate from the outline.
internal static class CohesionScenarios
{
    public static void Run()
    {
        var disc = new uint[RockBody.Size];
        for (var y = 0; y < RockBody.Size; y++)
        for (var x = 0; x < RockBody.Size; x++)
            if (Vector2.Distance(new(x + .5f, y + .5f), new(12.5f, 12.5f)) <= 11.6f) disc[y] |= 1u << x;
        RockBody Body(int source) => new() { Rows = disc, Pitch = 4, Source = source };

        // Same parent, same field; the outline does not enter it.
        var a = Body(7);
        var b = new RockBody { Rows = RockBody.Whole(new Rock { Id = new(7), Radius = 60 }).Rows, Pitch = 3, Source = 7 };
        var other = Body(8);
        var cells = Enumerable.Range(0, RockBody.Size * RockBody.Size).ToArray();
        Check.That(cells.All(c => a.Cohesion(c) == b.Cohesion(c)) && cells.Any(c => a.Cohesion(c) != other.Cohesion(c)),
            "Cohesion depended on the outline or ignored the parent rock.");
        Check.That(cells.All(c => a.Cohesion(c) is >= RockBody.MinimumCohesion and <= RockBody.MaximumCohesion) &&
            a.Cohesion(-1) == 1 && a.Cohesion(RockBody.Size * RockBody.Size) == 1, "Cohesion left its range.");

        // A smooth field: neighbouring cells differ far less than independent samples would.
        var step = cells.Where(c => c % RockBody.Size < RockBody.Size - 1).Average(c => Math.Abs(a.Cohesion(c) - a.Cohesion(c + 1)));
        var spread = cells.Max(a.Cohesion) - cells.Min(a.Cohesion);
        Check.That(step < .06f && spread > .1f, $"Cohesion was not a coherent field (step {step:F3}, spread {spread:F3}).");

        // Remnants keep parent coordinates and therefore the parent's field.
        var (removed, islands) = a.Excise(12 * RockBody.Size + 1, Vector2.UnitX, 1.2f, 60, false);
        Check.That(islands.Concat([removed]).All(part => part.Source == 7 &&
            cells.Where(c => part.Solid(c % RockBody.Size, c / RockBody.Size)).All(c => part.Cohesion(c) == a.Cohesion(c))),
            "A remnant lost its parent's cohesion field.");

        // Weak, porous material yields first: across many parents the cut front takes
        // measurably weaker cells than the purely geometric front of the same size.
        const int Parents = 300;
        var start = 12 * RockBody.Size + 1;
        float Cost(int c)
        {
            var offset = new Vector2(c % RockBody.Size - start % RockBody.Size, c / RockBody.Size - start / RockBody.Size);
            return offset.X * offset.X + offset.Y * offset.Y / (2.5f * 2.5f);
        }
        var differences = new double[Parents];
        double cut = 0, geometric = 0;
        for (var source = 1; source <= Parents; source++)
        {
            var body = Body(source);
            var taken = body.CutOrder(start, Vector2.UnitX, 2.5f, 40, false).Average(body.Cohesion);
            var front = cells.Where(c => body.Solid(c % RockBody.Size, c / RockBody.Size)).OrderBy(Cost).ThenBy(c => c).Take(40).Average(body.Cohesion);
            differences[source - 1] = taken - front;
            cut += taken;
            geometric += front;
        }
        var mean = differences.Average();
        var error = Math.Sqrt(differences.Sum(d => (d - mean) * (d - mean)) / (Parents - 1) / Parents);
        Check.That(mean < -4 * error, $"The cut front ignored cohesion (mean difference {mean:F4} ± {error:F4}).");
        Console.WriteLine($"    cut cells average cohesion {cut / Parents:F3} against {geometric / Parents:F3} for the geometric front over {Parents} parents ({mean / error:F1} standard errors).");
    }
}

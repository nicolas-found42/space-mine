using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Bakes the same intact and cut bodies in every biome, checks that the rim profiles differ
    // and stay next to the collision mask, and writes the contact sheet for review.
    private void CaptureBiomeSilhouettes(string name)
    {
        const int Cell = FragmentBakeSize * 2;
        var biomes = Enum.GetValues<Biome>();
        var bodies = new List<RockBody>();
        foreach (var id in new[] { 3, 8, 13 })
            bodies.Add(RockBody.Whole(new Rock { Id = new(id), Radius = 92 }));
        var parent = RockBody.Whole(new Rock { Id = new(21), Radius = 92 });
        var start = (int)parent.Center.Y * RockBody.Size + RockBody.Cells(parent.Rows).Where(c => c / RockBody.Size == (int)parent.Center.Y).Min(c => c % RockBody.Size);
        var (_, islands) = parent.Excise(start, System.Numerics.Vector2.UnitX, 2f, 60, false);
        bodies.Add(islands[0]);

        var sheet = new Color[biomes.Length * Cell * bodies.Count * Cell];
        var masks = new bool[biomes.Length][];
        var least = int.MaxValue;
        for (var b = 0; b < biomes.Length; b++)
        {
            var mask = new List<bool>();
            for (var k = 0; k < bodies.Count; k++)
            {
                var body = bodies[k];
                var pixels = BakeFragment(body, biomes[b], Material.Ore);
                for (var y = 0; y < FragmentBakeSize; y++)
                for (var x = 0; x < FragmentBakeSize; x++)
                {
                    var pixel = pixels[y * FragmentBakeSize + x];
                    mask.Add(pixel.A > 0);
                    var u = (x + .5f) / FragmentBakeScale - .5f;
                    var v = (y + .5f) / FragmentBakeScale - .5f;
                    var near = false;
                    for (var j = (int)MathF.Floor(v); j <= (int)MathF.Floor(v) + 1 && !near; j++)
                    for (var i = (int)MathF.Floor(u); i <= (int)MathF.Floor(u) + 1 && !near; i++)
                        near = body.Solid(i, j);
                    if (pixel.A > 0 && !near)
                        throw new InvalidOperationException($"The {biomes[b]} rim drew stone away from the collision mask at {x},{y}.");
                    for (var dy = 0; dy < 2; dy++)
                    for (var dx = 0; dx < 2; dx++)
                    {
                        var sx = b * Cell + x * 2 + dx;
                        var sy = k * Cell + y * 2 + dy;
                        sheet[sy * biomes.Length * Cell + sx] = pixel.A > 0 ? pixel : new Color(9, 12, 20);
                    }
                }
            }
            masks[b] = [.. mask];
        }
        for (var a = 0; a < biomes.Length; a++)
        for (var b = a + 1; b < biomes.Length; b++)
        {
            var differ = masks[a].Zip(masks[b]).Count(pair => pair.First != pair.Second);
            least = Math.Min(least, differ);
            if (differ < 400)
                throw new InvalidOperationException($"{biomes[a]} and {biomes[b]} rocks share a silhouette ({differ} px differ).");
        }
        using var texture = new Texture2D(GraphicsDevice, biomes.Length * Cell, bodies.Count * Cell);
        texture.SetData(sheet);
        using var output = File.Create(Path.Combine(probeDirectory!, name + ".png"));
        texture.SaveAsPng(output, texture.Width, texture.Height);
        Console.WriteLine($"Rock rims differ by biome on {bodies.Count} bodies (at least {least} px between any two biomes) and stay within one cell of the collision mask.");
    }

    // Checks that every cut piece in view traces to one closed loop that follows the baked
    // edge with far fewer vertices than the pixel staircase, and that the helm drew it.
    private void VerifyCutContours()
    {
        if (contourSegments == 0) throw new InvalidOperationException("No cut rock contour was drawn at close zoom.");
        var biome = Catalog.Sector(campaign.Local.Id).Biome;
        var report = new List<string>();
        foreach (var rock in campaign.Local.Rocks.Where(r => r.Body != null))
        {
            var pixels = BakeFragment(rock.Body!, biome, rock.Material);
            var opacity = pixels.Select(p => p.A).ToArray();
            var loops = RockContour.Trace(opacity, FragmentBakeSize);
            float Area(Vector2[] loop) => .5f * loop.Select((p, k) => p.X * loop[(k + 1) % loop.Length].Y - loop[(k + 1) % loop.Length].X * p.Y).Sum();
            var outer = loops.Where(loop => Math.Abs(Area(loop)) > 4).ToArray();
            if (outer.Length != 1)
                throw new InvalidOperationException($"Rock {rock.Id.Value} traced to {outer.Length} contour loops.");
            var steps = 0;
            for (var y = 0; y < FragmentBakeSize; y++)
            for (var x = 0; x + 1 < FragmentBakeSize; x++)
                if (opacity[y * FragmentBakeSize + x] >= 128 != opacity[y * FragmentBakeSize + x + 1] >= 128) steps++;
            for (var x = 0; x < FragmentBakeSize; x++)
            for (var y = 0; y + 1 < FragmentBakeSize; y++)
                if (opacity[y * FragmentBakeSize + x] >= 128 != opacity[(y + 1) * FragmentBakeSize + x] >= 128) steps++;
            foreach (var vertex in outer[0])
            {
                int px = (int)MathF.Floor(vertex.X - .5f), py = (int)MathF.Floor(vertex.Y - .5f);
                var straddles = false;
                for (var dy = 0; dy <= 1; dy++)
                for (var dx = 0; dx <= 1; dx++)
                {
                    int qx = px + dx, qy = py + dy;
                    var inside = (uint)qx < FragmentBakeSize && (uint)qy < FragmentBakeSize && opacity[qy * FragmentBakeSize + qx] >= 128;
                    straddles |= inside != ((uint)px < FragmentBakeSize && (uint)py < FragmentBakeSize && opacity[py * FragmentBakeSize + px] >= 128);
                }
                if (!straddles) throw new InvalidOperationException($"Rock {rock.Id.Value} contour left the baked edge at {vertex}.");
            }
            if (outer[0].Length * 2 > steps)
                throw new InvalidOperationException($"Rock {rock.Id.Value} contour kept {outer[0].Length} vertices for {steps} edge steps.");
            report.Add($"{outer[0].Length}/{steps}");
        }
        Console.WriteLine($"Cut rocks drew {contourSegments} contour segments; each traced one closed loop (vertices/edge steps {string.Join(", ", report)}).");
    }
}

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
}

using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Measures the blueprint plate bake at 1× and 2× and checks that the deck still shows the same part of it.
    private void ProbePlateDensity()
    {
        var (layoutWidth, layoutHeight) = Procedural.BlueprintLayout;
        var plates = new[] { art.BlueprintHangar, art.BlueprintMining, art.BlueprintWake };
        foreach (var plate in plates)
            if (plate.Width != layoutWidth * Procedural.BlueprintDensity || plate.Height != layoutHeight * Procedural.BlueprintDensity)
                throw new InvalidOperationException($"A blueprint plate baked at {plate.Width} × {plate.Height}, not at {Procedural.BlueprintDensity}× its layout.");
        var resident = plates.Sum(Procedural.TextureBytes);
        if (resident > 32L << 20)
            throw new InvalidOperationException($"Blueprint plates hold {resident >> 20} MB of texture, over the 32 MB allowance.");

        var (single, singleMs, singleAlloc) = MeasurePlate(1);
        var (dense, denseMs, denseAlloc) = MeasurePlate(Procedural.BlueprintDensity);
        try
        {
            var area = new Rectangle(0, 84, Width, canvasHeight - 84);
            var a = IllustrationSource(single, area);
            var b = IllustrationSource(dense, area);
            var d = Procedural.BlueprintDensity;
            if (Math.Abs(b.X - a.X * d) > d || Math.Abs(b.Y - a.Y * d) > d || Math.Abs(b.Width - a.Width * d) > d || Math.Abs(b.Height - a.Height * d) > d)
                throw new InvalidOperationException($"The deck crops the dense plate at {b}, not at {d}× the 1× crop {a}.");

            // The dense plate must resolve a schematic line more sharply on screen. Both plates are stretched to
            // the same deck size, so compare the steepest brightness change per layout pixel across the drydock
            // frame edge at x = 116: a texel of the dense plate spans 1/d of a layout pixel.
            var edgeSingle = SteepestStep(single, 116, 200, 1);
            var edgeDense = SteepestStep(dense, 116, 200, d) * d;
            if (edgeDense < edgeSingle * 3 / 2)
                throw new InvalidOperationException($"The dense plate edge rises {edgeDense} per layout pixel, not clearly sharper than {edgeSingle} at 1×.");
            Console.WriteLine($"Blueprint plates: {dense.Width} × {dense.Height}, {resident / 1048576f:0.0} MB resident for three; " +
                $"hangar bake {singleMs:0} ms / {singleAlloc >> 20} MB at 1×, {denseMs:0} ms / {denseAlloc >> 20} MB at {d}×; " +
                $"frame edge rises {edgeSingle} → {edgeDense} per layout pixel.");
        }
        finally
        {
            single.Dispose();
            dense.Dispose();
        }
    }

    private (Texture2D Plate, double Ms, long Allocated) MeasurePlate(int density)
    {
        var before = GC.GetTotalAllocatedBytes(true);
        var start = Stopwatch.GetTimestamp();
        var plate = Procedural.BakeBlueprintForMeasure(GraphicsDevice, density);
        return (plate, Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetTotalAllocatedBytes(true) - before);
    }

    // Largest green-channel change between neighbouring texels across a vertical line, sampled on one row.
    private static int SteepestStep(Texture2D plate, int layoutX, int layoutY, int density)
    {
        var y = layoutY * density;
        var from = (layoutX - 4) * density;
        var to = (layoutX + 4) * density;
        var row = new Color[to - from + 1];
        plate.GetData(0, new Rectangle(from, y, row.Length, 1), row, 0, row.Length);
        var steepest = 0;
        for (var i = 1; i < row.Length; i++) steepest = Math.Max(steepest, Math.Abs(row[i].G - row[i - 1].G));
        return steepest;
    }
}

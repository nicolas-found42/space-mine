using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed class DirectionalRim(int size, byte[] opacity) : IDisposable
{
    // Art-local directions, clockwise with +Y down. Only the two sides facing the light need textures.
    private readonly Texture2D?[] masks = new Texture2D[4];

    // Locate the solid edge along a row or column at a given normalized hull coordinate.
    public float DriveEdge(float cross, bool alongHull, bool positive)
    {
        var fixedIndex = Math.Clamp((int)((cross + .5f) * size), 0, size - 1);
        var first = positive ? size - 1 : 0;
        var step = positive ? -1 : 1;
        for (var i = first; (uint)i < (uint)size; i += step)
        {
            var index = alongHull ? fixedIndex * size + i : i * size + fixedIndex;
            if (opacity[index] >= 160) return (i + .5f) / size - .5f;
        }
        return 0f;
    }

    public Texture2D Mask(GraphicsDevice device, int direction)
    {
        if (masks[direction] is { } mask) return mask;
        var offset = direction switch
        {
            0 => (X: 2, Y: 0),
            1 => (X: 0, Y: 2),
            2 => (X: -2, Y: 0),
            _ => (X: 0, Y: -2)
        };
        int OpacityAt(int x, int y) => (uint)x < (uint)size && (uint)y < (uint)size ? opacity[y * size + x] : 0;
        return masks[direction] = Procedural.Texture(device, size, size, (x, y) =>
        {
            var inside = opacity[y * size + x];
            if (inside == 0) return new Color(255, 255, 255, 0);
            var outside = OpacityAt(x + offset.X, y + offset.Y);
            return new Color(255, 255, 255, Math.Max(0, inside - outside));
        });
    }

    private Texture2D? shield;

    // Follow the assembled silhouette, including any exchanged outriggers. A broad
    // inner edge survives the mip levels used by small ships at flight scale.
    public Texture2D Shield(GraphicsDevice device) => shield ??= Procedural.Texture(device, size, size, (x, y) =>
    {
        var alpha = opacity[y * size + x];
        if (alpha == 0) return Color.Transparent;
        var step = Math.Max(1, size / 32);
        int Sample(int dx, int dy) => (uint)(x + dx) < size && (uint)(y + dy) < size
            ? opacity[(y + dy) * size + x + dx] : 0;
        var interior = Math.Min(Math.Min(Sample(step, 0), Sample(-step, 0)), Math.Min(Sample(0, step), Sample(0, -step)));
        return new Color(255, 255, 255, alpha * (255 - interior) / 255);
    });

    public void Dispose()
    {
        shield?.Dispose();
        foreach (var mask in masks) mask?.Dispose();
    }
}

internal sealed partial class FarClaimGame
{
    private readonly record struct SectorLight(Vector2 Direction, Color Tint);
    private static readonly SectorLight[] SectorLights =
    [
        new(new(-.55f, -.83f), new(255, 218, 177)),
        new(new(.40f, -.92f), new(184, 218, 255)),
        new(new(-.82f, -.57f), new(207, 189, 247)),
        new(new(.72f, -.69f), new(175, 237, 212)),
        new(new(-.30f, -.95f), new(213, 219, 241))
    ];

    private void DrawSectorRim(DirectionalRim rim, Vector2 center, float size, float heading, Biome biome, int strength)
    {
        var light = SectorLights[(int)biome];
        var headingCos = MathF.Cos(heading);
        var headingSin = MathF.Sin(heading);
        var x = light.Direction.X * headingCos + light.Direction.Y * headingSin;
        var y = light.Direction.Y * headingCos - light.Direction.X * headingSin;
        var norm = Math.Abs(x) + Math.Abs(y);
        var tint = Ink.ColorblindMode == 0 ? light.Tint : Ink.Mix(Procedural.Biomes[(int)biome], Ink.Text, .75f);
        DrawRimSide(x, 0, 2);
        DrawRimSide(y, 1, 3);

        void DrawRimSide(float weight, int positive, int negative)
        {
            var alpha = (int)(strength * Math.Abs(weight) / norm);
            if (alpha < 4) return;
            draw.Sprite(rim.Mask(GraphicsDevice, weight >= 0f ? positive : negative), center, size, size, heading,
                Ink.Alpha(tint, alpha));
        }
    }
}

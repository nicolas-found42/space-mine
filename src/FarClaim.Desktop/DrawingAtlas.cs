using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed class DrawingAtlas : IDisposable
{
    public Texture2D Texture { get; }
    public Rectangle Mono { get; }
    public Rectangle Display { get; }
    public Rectangle Pixel { get; }
    public Rectangle Glow { get; }
    public Rectangle SurfaceLight { get; }
    public Rectangle VerticalGradient { get; }
    public Rectangle HorizontalGradient { get; }
    public Rectangle HazardStripe { get; }
    public Rectangle Vignette { get; }

    private const int Width = 2048, Height = 1024;

    public DrawingAtlas(GraphicsDevice device)
    {
        var pixels = new Color[Width * Height];
        var nextX = 0;
        var nextY = 0;
        var rowHeight = 0;

        Rectangle Add(int width, int height, Func<int, int, Color> pixel)
        {
            const int padding = 1;
            if (nextX + width + 2 * padding > Width)
            {
                nextX = 0;
                nextY += rowHeight;
                rowHeight = 0;
            }
            if (width + 2 * padding > Width || nextY + height + 2 * padding > Height)
                throw new InvalidOperationException($"The {width}×{height} sprite does not fit the drawing atlas.");
            var region = new Rectangle(nextX + padding, nextY + padding, width, height);
            // Extrude the source edge so bilinear filtering behaves as it did for each clamped texture.
            for (var y = -padding; y < height + padding; y++)
            for (var x = -padding; x < width + padding; x++)
                pixels[(region.Y + y) * Width + region.X + x] =
                    pixel(Math.Clamp(x, 0, width - 1), Math.Clamp(y, 0, height - 1));
            nextX += width + 2 * padding;
            rowHeight = Math.Max(rowHeight, height + 2 * padding);
            return region;
        }

        Rectangle LoadFont(string name)
        {
            var assembly = typeof(DrawingAtlas).Assembly;
            using var bitmap = assembly.GetManifestResourceStream($"FarClaim.Desktop.Assets.{name}.png")
                ?? throw new InvalidOperationException($"Font atlas '{name}.png' is not embedded in {assembly.GetName().Name}.");
            using var source = Texture2D.FromStream(device, bitmap);
            var colors = new Color[source.Width * source.Height];
            source.GetData(colors);
            return Add(source.Width, source.Height, (x, y) => colors[y * source.Width + x]);
        }

        Display = LoadFont("Display");
        Mono = LoadFont("Mono");
        Pixel = Add(1, 1, (_, _) => Color.White);
        Glow = Add(96, 96, PaintGlow);
        SurfaceLight = Add(64, 96, (x, y) =>
        {
            var t = y / 95f;
            var inset = Math.Min(1, Math.Min(x, 63 - x) / 4f) * Math.Min(1, Math.Min(y, 95 - y) / 4f);
            var sheen = 34 * MathF.Exp(-3.6f * t) + 7 * t * t;
            return new Color(150, 178, 203, (int)(inset * sheen));
        });
        VerticalGradient = Add(1, 64, (_, y) => new Color(255, 255, 255, (int)((1f - y / 63f) * 255f)));
        HorizontalGradient = Add(64, 1, (x, _) => new Color(255, 255, 255, (int)((1f - x / 63f) * 255f)));
        HazardStripe = Add(512, 32, (x, y) =>
            (x + y) % 16 < 7 ? new Color(255, 255, 255, 92) : Color.Transparent);
        Vignette = Add(192, 192, (x, y) =>
        {
            var nx = x / 95.5f - 1f;
            var ny = y / 95.5f - 1f;
            var edge = MathF.Max(MathF.Abs(nx), MathF.Abs(ny));
            var radial = MathF.Sqrt(nx * nx + ny * ny) * 0.78f;
            var t = Math.Clamp((MathF.Max(edge, radial) - 0.56f) / 0.44f, 0f, 1f);
            return new Color(3, 6, 12, (int)(t * t * 170f));
        });
        Texture = new Texture2D(device, Width, Height);
        try { Texture.SetData(pixels); }
        catch
        {
            Texture.Dispose();
            throw;
        }
    }

    public static Color PaintGlow(int x, int y)
    {
        var radial = new Vector2(x / 47.5f - 1, y / 47.5f - 1).Length();
        return new Color(255, 255, 255, (int)(MathF.Pow(Math.Max(0, 1 - radial), 2.1f) * 255));
    }

    public void Dispose() => Texture.Dispose();
}

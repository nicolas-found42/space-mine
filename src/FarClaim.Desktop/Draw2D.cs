using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed class AtlasFont : IDisposable
{
    private sealed record Glyph(Rectangle Texture, float Left, float Top, float Advance);
    private readonly Dictionary<char, Glyph> glyphs = [];
    private readonly Texture2D atlas;
    private readonly float nativeSize;
    private readonly float ascent;

    public AtlasFont(GraphicsDevice device, string name)
    {
        var assembly = typeof(AtlasFont).Assembly;
        var prefix = $"FarClaim.Desktop.Assets.{name}";
        using var bitmap = assembly.GetManifestResourceStream(prefix + ".png")!;
        atlas = Texture2D.FromStream(device, bitmap);
        using var stream = assembly.GetManifestResourceStream(prefix + ".txt")!;
        using var reader = new StreamReader(stream);
        var header = reader.ReadLine()!.Split(' ');
        nativeSize = int.Parse(header[0], CultureInfo.InvariantCulture);
        ascent = int.Parse(header[1], CultureInfo.InvariantCulture);
        while (reader.ReadLine() is { } line)
        {
            var part = line.Split(' ');
            var value = part.Select(text => float.Parse(text, CultureInfo.InvariantCulture)).ToArray();
            glyphs.Add((char)value[0], new(new((int)value[1], (int)value[2], (int)value[3], (int)value[4]),
                value[5], value[6], value[7]));
        }
    }

    public float Measure(string text, float size)
    {
        var width = 0f;
        foreach (var character in text)
            width += Get(character).Advance;
        return width * size / nativeSize;
    }

    private Glyph Get(char character) => glyphs.TryGetValue(character, out var glyph) ? glyph : glyphs['?'];

    public void Draw(SpriteBatch batch, string text, Vector2 position, float size, Color tint)
    {
        var scale = size / nativeSize;
        var x = position.X;
        var baseline = position.Y + Math.Min(ascent * 0.82f, nativeSize * 0.82f) * scale;
        foreach (var character in text)
        {
            var glyph = Get(character);
            if (glyph.Texture.Width > 0 && glyph.Texture.Height > 0)
                batch.Draw(atlas, new Vector2(x + glyph.Left * scale, baseline + glyph.Top * scale),
                    glyph.Texture, tint, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
            x += glyph.Advance * scale;
        }
    }

    public void Dispose() => atlas.Dispose();
}

internal sealed class Drawing : IDisposable
{
    public SpriteBatch Batch { get; }
    public AtlasFont Mono { get; }
    public AtlasFont Display { get; }
    public Texture2D Pixel { get; }
    public Texture2D GlowTexture { get; }
    private static readonly Vector2[] Ring = Enumerable.Range(0, 97)
        .Select(i => new Vector2(MathF.Cos(i * MathF.Tau / 96), MathF.Sin(i * MathF.Tau / 96))).ToArray();

    public Drawing(GraphicsDevice device)
    {
        Batch = new(device);
        Pixel = new(device, 1, 1);
        Pixel.SetData(new[] { Color.White });
        GlowTexture = Procedural.Texture(device, 96, 96, (x, y) =>
        {
            var radial = new Vector2(x / 47.5f - 1, y / 47.5f - 1).Length();
            return new Color(255, 255, 255, (int)(MathF.Pow(Math.Max(0, 1 - radial), 2.1f) * 255));
        });
        Mono = new(device, "Mono");
        Display = new(device, "Display");
    }

    public void Begin(Matrix? transform = null, BlendState? blend = null) =>
        Batch.Begin(SpriteSortMode.Deferred, blend ?? BlendState.NonPremultiplied, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, transform);
    public void End() => Batch.End();
    public void Rect(float x, float y, float width, float height, Color color)
    {
        if (width <= 0 || height <= 0) return;
        Batch.Draw(Pixel, new(x, y), null, color, 0, Vector2.Zero, new Vector2(width, height), SpriteEffects.None, 0);
    }
    public void Box(Rectangle box, Color color) => Batch.Draw(Pixel, box, color);
    public void Outline(Rectangle rect, Color color)
    {
        Rect(rect.X, rect.Y, rect.Width, 1, color);
        Rect(rect.X, rect.Bottom - 1, rect.Width, 1, color);
        Rect(rect.X, rect.Y, 1, rect.Height, color);
        Rect(rect.Right - 1, rect.Y, 1, rect.Height, color);
    }
    public void Line(Vector2 a, Vector2 b, Color color, float width = 1)
    {
        var delta = b - a;
        Batch.Draw(Pixel, a, null, color, MathF.Atan2(delta.Y, delta.X), new Vector2(0, 0.5f),
            new Vector2(delta.Length(), width), SpriteEffects.None, 0);
    }

    public void Circle(Vector2 center, float radius, Color color, float width = 1, int segments = 48)
    {
        for (var i = 0; i < segments; i++)
            Line(center + Ring[i * 96 / segments] * radius, center + Ring[(i + 1) * 96 / segments] * radius, color, width);
    }

    public void Dash(Vector2 a, Vector2 b, Color color, float step = 12, float width = 1)
    {
        var delta = b - a;
        var length = delta.Length();
        if (length < 0.1f) return;
        var unit = delta / length;
        for (var distance = 0f; distance < length; distance += step)
            Line(a + unit * distance, a + unit * Math.Min(distance + step * 0.54f, length), color, width);
    }

    public void Sprite(Texture2D texture, Vector2 point, float width, float height, float angle, Color color) =>
        Batch.Draw(texture, point, null, color, angle, new Vector2(texture.Width * 0.5f, texture.Height * 0.5f),
            new Vector2(width / texture.Width, height / texture.Height), SpriteEffects.None, 0);

    public void Glow(Vector2 point, float size, Color tint) => Sprite(GlowTexture, point, size, size, 0, tint);
    public void Text(string value, float x, float y, float size, Color tint) => Mono.Draw(Batch, value, new(x, y), size, tint);
    public void Head(string value, float x, float y, float size, Color tint) => Display.Draw(Batch, value, new(x, y), size, tint);
    public void Right(string value, float x, float y, float size, Color tint) => Text(value, x - Mono.Measure(value, size), y, size, tint);
    public void Center(string value, Vector2 center, float size, Color tint) => Text(value, center.X - Mono.Measure(value, size) / 2, center.Y, size, tint);

    public void Dispose()
    {
        Batch.Dispose();
        Pixel.Dispose();
        GlowTexture.Dispose();
        Mono.Dispose();
        Display.Dispose();
    }
}

internal static class Ink
{
    public static readonly Color Background = new(7, 12, 22);
    public static readonly Color Panel = new(13, 23, 36, 244);
    public static readonly Color Raised = new(20, 34, 49);
    public static readonly Color Border = new(55, 72, 88);
    public static readonly Color Line = new(40, 58, 74);
    public static readonly Color Text = new(236, 235, 217);
    public static readonly Color Dim = new(164, 183, 193);
    public static readonly Color Faint = new(113, 140, 158);
    public static readonly Color Amber = new(251, 198, 104);
    public static readonly Color Mint = new(114, 219, 185);
    public static readonly Color Red = new(255, 131, 104);

    public static Color Alpha(Color color, int a) => new(color.R, color.G, color.B, (byte)Math.Clamp(a, 0, 255));
}

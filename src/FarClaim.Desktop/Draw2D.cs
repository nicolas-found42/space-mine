// Draw2D.cs: font atlas, 2D primitives and the palette. Already guarded; changes are narrow.
// Was shallow: arcs used the caller's chord count at any radius, so large rings read as polygons; a surrogate pair
// drew two fallback glyphs and Fit could cut between its halves.
// Now: an arc uses at least ceil(|sweep| / (2 acos(1 - ArcTolerance / r))) chords (sagitta <= 0.25 units), capped at
// MaxArcSegments; a low surrogate has zero advance and draws nothing, so a pair is one fallback and is never split.
// Behaviour changes: circles of radius above ~9 units get more segments than requested; text containing surrogate
// pairs measures one fallback narrower per pair. Left out: anti-aliased strokes and mip-mapped text (need a shader or
// atlas padding data this file cannot see).
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed class AtlasFont : IDisposable
{
    // Value-type glyph: the Latin-1 table below stays contiguous, so the per-character lookup in
    // Measure/Draw is one bounds-checked array read with no hashing and no pointer chase.
    private readonly record struct Glyph(Rectangle Texture, float Left, float Top, float Advance)
    {
        public bool Visible => Texture.Width > 0 && Texture.Height > 0;
    }

    private const int DirectCount = 256;
    private const int FieldCount = 8;
    private const int TabColumns = 4;
    // Fraction of the ascent (capped at the em) from the top of the layout box down to the baseline.
    private const float BaselineFactor = 0.82f;
    // Baseline-to-baseline distance for '\n', in ems.
    private const float LineSpacing = 1.25f;
    // Metric values are clamped to this before integer conversion so a corrupt row cannot overflow.
    private const float MetricLimit = 1_000_000f;

    private readonly Dictionary<char, Glyph> glyphs = [];
    private readonly Glyph[] direct = new Glyph[DirectCount];
    private readonly Texture2D atlas;
    private readonly float nativeSize;
    private readonly float ascent;
    private readonly float baselineOffset;
    private readonly float tabAdvance;
    private readonly Glyph fallback;
    private bool disposed;

    public AtlasFont(GraphicsDevice device, string name)
    {
        var assembly = typeof(AtlasFont).Assembly;
        var prefix = $"FarClaim.Desktop.Assets.{name}";
        using (var bitmap = assembly.GetManifestResourceStream(prefix + ".png")
            ?? throw new InvalidOperationException($"Font atlas '{prefix}.png' is not embedded in {assembly.GetName().Name}."))
            atlas = Texture2D.FromStream(device, bitmap);

        Span<float> field = stackalloc float[FieldCount];
        try
        {
            using var stream = assembly.GetManifestResourceStream(prefix + ".txt")
                ?? throw new InvalidOperationException($"Font metrics '{prefix}.txt' are not embedded in {assembly.GetName().Name}.");
            using var reader = new StreamReader(stream);
            if (reader.ReadLine() is not { } header || ReadFields(header, field) < 2)
                throw new InvalidDataException($"Font metrics '{prefix}.txt' need a '<size> <ascent>' header line.");

            // A non-positive em would turn every scale into Infinity/NaN; fall back to a unit em.
            nativeSize = field[0] > 0f ? field[0] : 1f;
            ascent = field[1];
            baselineOffset = Math.Min(ascent * BaselineFactor, nativeSize * BaselineFactor);

            while (reader.ReadLine() is { } line)
            {
                // Blank, truncated or non-numeric rows are skipped instead of aborting the whole font.
                if (ReadFields(line, field) < FieldCount) continue;
                var code = ToInt(field[0]);
                if (code is < char.MinValue or > char.MaxValue) continue;
                var texture = Clip(field[1], field[2], field[3], field[4], out var trimLeft, out var trimTop);
                // Last definition wins; a duplicated code point must not take the game down at boot.
                glyphs[(char)code] = new Glyph(texture, field[5] + trimLeft, field[6] + trimTop, field[7]);
            }

            // Unknown characters render as '?'. Without one they become an invisible space-wide gap,
            // which keeps layout stable instead of throwing mid-frame.
            fallback = glyphs.TryGetValue('?', out var question)
                ? question
                : new Glyph(default, 0f, 0f, glyphs.TryGetValue(' ', out var blank) ? blank.Advance : nativeSize * 0.5f);
            var space = glyphs.TryGetValue(' ', out var gap) ? gap : fallback;
            tabAdvance = space.Advance * TabColumns;
            if (!glyphs.ContainsKey('\u00A0'))
                glyphs['\u00A0'] = new Glyph(default, 0f, 0f, space.Advance);

            for (var i = 0; i < DirectCount; i++)
                direct[i] = glyphs.TryGetValue((char)i, out var known) ? known : fallback;
        }
        catch
        {
            atlas.Dispose();
            throw;
        }
    }

    /// <summary>Baseline-to-baseline distance used for '\n' at the given size.</summary>
    public float LineHeight(float size) => IsDrawableSize(size) ? size * LineSpacing : 0f;

    public float Measure(string text, float size) => Measure(text.AsSpan(), size);

    /// <summary>Width of the widest line. '\n' starts a new line; '\t' advances four spaces.</summary>
    public float Measure(ReadOnlySpan<char> text, float size)
    {
        if (text.IsEmpty || !IsDrawableSize(size)) return 0f;
        var widest = 0f;
        var width = 0f;
        foreach (var character in text)
        {
            if (character == '\n')
            {
                if (width > widest) widest = width;
                width = 0f;
                continue;
            }
            width += Advance(character);
        }
        if (width > widest) widest = width;
        return widest * size / nativeSize;
    }

    /// <summary>Width of the widest line and the total height of all lines.</summary>
    public Vector2 MeasureBlock(ReadOnlySpan<char> text, float size)
    {
        if (text.IsEmpty || !IsDrawableSize(size)) return Vector2.Zero;
        var breaks = 0;
        foreach (var character in text)
            if (character == '\n') breaks++;
        return new Vector2(Measure(text, size), size * (1f + breaks * LineSpacing));
    }

    /// <summary>
    /// Number of leading characters of the first line that fit inside <paramref name="maxWidth"/>.
    /// Lets callers truncate or ellipsize labels without allocating substrings to probe widths.
    /// </summary>
    public int Fit(ReadOnlySpan<char> text, float size, float maxWidth)
    {
        if (text.IsEmpty || !IsDrawableSize(size) || !(maxWidth > 0f)) return 0;
        // Compare in native atlas units so the loop does no per-glyph scaling.
        var budget = maxWidth * nativeSize / size;
        var width = 0f;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') return i;
            width += Advance(text[i]);
            if (width > budget) return i;
        }
        return text.Length;
    }

    private Glyph Get(char character) =>
        character < DirectCount ? direct[character]
        : glyphs.TryGetValue(character, out var glyph) ? glyph : fallback;

    // Control characters occupy no width (a stray '\r' must not print as '?'); tab is four spaces.
    private float Advance(char character) =>
        char.IsLowSurrogate(character) ? 0f : character >= ' ' ? Get(character).Advance : character == '\t' ? tabAdvance : 0f;

    public void Draw(SpriteBatch batch, string text, Vector2 position, float size, Color tint) =>
        Draw(batch, text.AsSpan(), position, size, tint);

    public void Draw(SpriteBatch batch, ReadOnlySpan<char> text, Vector2 position, float size, Color tint)
    {
        if (disposed || text.IsEmpty || !IsDrawableSize(size)) return;
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y)) return;
        var scale = size / nativeSize;
        var x = position.X;
        var baseline = position.Y + baselineOffset * scale;
        var lineAdvance = size * LineSpacing;
        foreach (var character in text)
        {
            if (character < ' ')
            {
                if (character == '\n')
                {
                    x = position.X;
                    baseline += lineAdvance;
                }
                else if (character == '\t')
                    x += tabAdvance * scale;
                continue;
            }
            if (char.IsLowSurrogate(character)) continue; // second half of a pair: the first already drew the fallback
            var glyph = Get(character);
            if (glyph.Visible)
                batch.Draw(atlas, new Vector2(x + glyph.Left * scale, baseline + glyph.Top * scale),
                    glyph.Texture, tint, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            x += glyph.Advance * scale;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        atlas.Dispose();
    }

    // !(size > 0) also rejects NaN, which would otherwise poison every vertex in the batch.
    private static bool IsDrawableSize(float size) => size > 0f && !float.IsPositiveInfinity(size);

    private static int ToInt(float value) => (int)Math.Clamp(value, -MetricLimit, MetricLimit);

    // Parses up to fields.Length whitespace-separated invariant-culture numbers without allocating.
    // Returns how many were read, or -1 if a token is not a finite number.
    private static int ReadFields(ReadOnlySpan<char> line, Span<float> fields)
    {
        var count = 0;
        var index = 0;
        while (count < fields.Length)
        {
            while (index < line.Length && char.IsWhiteSpace(line[index])) index++;
            if (index >= line.Length) break;
            var start = index;
            while (index < line.Length && !char.IsWhiteSpace(line[index])) index++;
            if (!float.TryParse(line[start..index], NumberStyles.Float | NumberStyles.AllowThousands,
                    CultureInfo.InvariantCulture, out var value) || !float.IsFinite(value))
                return -1;
            fields[count++] = value;
        }
        return count;
    }

    // Clips a glyph cell to the atlas so a bad row can never sample neighbouring glyphs or clamp
    // smear. The trimmed amount is handed back so the bearing shifts and the glyph stays in place.
    private Rectangle Clip(float cellX, float cellY, float cellWidth, float cellHeight, out float trimLeft, out float trimTop)
    {
        trimLeft = 0f;
        trimTop = 0f;
        int x = ToInt(cellX), y = ToInt(cellY), width = ToInt(cellWidth), height = ToInt(cellHeight);
        if (width <= 0 || height <= 0) return default;
        var left = Math.Clamp(x, 0, atlas.Width);
        var top = Math.Clamp(y, 0, atlas.Height);
        var right = Math.Clamp(x + width, 0, atlas.Width);
        var bottom = Math.Clamp(y + height, 0, atlas.Height);
        if (right <= left || bottom <= top) return default;
        trimLeft = left - x;
        trimTop = top - y;
        return new Rectangle(left, top, right - left, bottom - top);
    }
}

internal sealed class Drawing : IDisposable
{
    public SpriteBatch Batch { get; }
    public AtlasFont Mono { get; }
    public AtlasFont Display { get; }
    public Texture2D Pixel { get; }
    public Texture2D GlowTexture { get; }
    public Texture2D SurfaceLight { get; }
    private readonly RasterizerState clipped;

    // Left-centre pivot of the 1x1 pixel: scaling X gives length, scaling Y gives centred thickness.
    private static readonly Vector2 LineOrigin = new(0f, 0.5f);
    private const float DefaultDashStep = 12f;
    // Lit fraction of each dash period.
    private const float DashDuty = 0.54f;
    // Caps on generated quads so one degenerate call (zoomed-out route, absurd segment count)
    // cannot flood the sprite batch.
    private const int MaxDashes = 2048;
    private const int MaxArcSegments = 512;
    // Largest gap, in draw units, allowed between an arc and the chord that stands in for it.
    private const float ArcTolerance = 0.25f;
    private bool disposed;

    public Drawing(GraphicsDevice device)
    {
        SpriteBatch? batch = null;
        Texture2D? pixel = null;
        Texture2D? glow = null;
        Texture2D? surfaceLight = null;
        RasterizerState? clipState = null;
        AtlasFont? mono = null;
        AtlasFont? display = null;
        try
        {
            batch = new SpriteBatch(device);
            clipState = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };
            pixel = new Texture2D(device, 1, 1);
            pixel.SetData(new[] { Color.White });
            glow = Procedural.Texture(device, 96, 96, (x, y) =>
            {
                var radial = new Vector2(x / 47.5f - 1, y / 47.5f - 1).Length();
                return new Color(255, 255, 255, (int)(MathF.Pow(Math.Max(0, 1 - radial), 2.1f) * 255));
            });
            surfaceLight = Procedural.Texture(device, 64, 96, (x, y) =>
            {
                var t = y / 95f;
                var inset = Math.Min(1, Math.Min(x, 63 - x) / 4f) * Math.Min(1, Math.Min(y, 95 - y) / 4f);
                var sheen = 34 * MathF.Exp(-3.6f * t) + 7 * t * t;
                return new Color(150, 178, 203, (int)(inset * sheen));
            });
            mono = new AtlasFont(device, "Mono");
            display = new AtlasFont(device, "Display");
        }
        catch
        {
            // A missing font must not strand the GPU resources created before it.
            display?.Dispose();
            mono?.Dispose();
            surfaceLight?.Dispose();
            clipState?.Dispose();
            glow?.Dispose();
            pixel?.Dispose();
            batch?.Dispose();
            throw;
        }
        Batch = batch;
        Pixel = pixel;
        GlowTexture = glow;
        SurfaceLight = surfaceLight;
        clipped = clipState;
        Mono = mono;
        Display = display;
    }

    public int RasterScale { get; set; } = 1;

    public void Begin(Matrix? transform = null, BlendState? blend = null, bool scissor = false)
    {
        // Camera and HUD translations stay in logical units. Scale only the final raster.
        if (RasterScale != 1)
            transform = (transform ?? Matrix.Identity) * Matrix.CreateScale(RasterScale, RasterScale, 1f);
        Batch.Begin(SpriteSortMode.Deferred, blend ?? BlendState.NonPremultiplied, SamplerState.LinearClamp,
            DepthStencilState.None, scissor ? clipped : RasterizerState.CullNone, null, transform);
    }
    public void End() => Batch.End();

    public void Rect(float x, float y, float width, float height, Color color)
    {
        // !(v > 0) rejects NaN as well as empty extents.
        if (!(width > 0f) || !(height > 0f)) return;
        if (!float.IsFinite(x) || !float.IsFinite(y) || float.IsInfinity(width) || float.IsInfinity(height)) return;
        Batch.Draw(Pixel, new Vector2(x, y), null, color, 0f, Vector2.Zero, new Vector2(width, height), SpriteEffects.None, 0f);
    }

    public void Box(Rectangle box, Color color)
    {
        if (box.Width <= 0 || box.Height <= 0) return;
        Batch.Draw(Pixel, box, color);
    }

    public void Outline(Rectangle rect, Color color) => Outline(rect, color, 1);

    /// <summary>Inset border. No pixel is covered twice, so translucent colours keep even corners.</summary>
    public void Outline(Rectangle rect, Color color, int thickness)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || thickness <= 0) return;
        // The border swallows the interior: one quad instead of four overlapping ones.
        if (thickness * 2L >= rect.Width || thickness * 2L >= rect.Height)
        {
            Rect(rect.X, rect.Y, rect.Width, rect.Height, color);
            return;
        }
        var inner = rect.Height - thickness * 2;
        Rect(rect.X, rect.Y, rect.Width, thickness, color);
        Rect(rect.X, rect.Bottom - thickness, rect.Width, thickness, color);
        Rect(rect.X, rect.Y + thickness, thickness, inner, color);
        Rect(rect.Right - thickness, rect.Y + thickness, thickness, inner, color);
    }

    public void Line(Vector2 a, Vector2 b, Color color, float width = 1)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = dx * dx + dy * dy;
        // One test covers zero length, NaN endpoints and overflowed deltas.
        if (!(lengthSquared > 0f) || float.IsInfinity(lengthSquared) || !(width > 0f) || float.IsInfinity(width)) return;
        Batch.Draw(Pixel, a, null, color, MathF.Atan2(dy, dx), LineOrigin,
            new Vector2(MathF.Sqrt(lengthSquared), width), SpriteEffects.None, 0f);
    }

    /// <summary>Connected line strip over a span of points; optionally closes back to the first.</summary>
    public void Polyline(ReadOnlySpan<Vector2> points, Color color, float width = 1, bool closed = false)
    {
        if (points.Length < 2) return;
        for (var i = 1; i < points.Length; i++)
            Line(points[i - 1], points[i], color, width);
        if (closed && points.Length > 2)
            Line(points[^1], points[0], color, width);
    }

    public void Circle(Vector2 center, float radius, Color color, float width = 1, int segments = 48) =>
        Arc(center, radius, 0f, MathF.Tau, color, width, segments);

    /// <summary>
    /// Arc from <paramref name="start"/> sweeping <paramref name="sweep"/> radians (negative runs the
    /// other way, magnitude capped at a full turn), split into equal chords.
    /// </summary>
    public void Arc(Vector2 center, float radius, float start, float sweep, Color color, float width = 1, int segments = 48)
    {
        if (segments < 1 || !(radius > 0f) || float.IsInfinity(radius) || !(width > 0f) || float.IsInfinity(width)) return;
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(start) || !float.IsFinite(sweep) || sweep == 0f) return;
        sweep = Math.Clamp(sweep, -MathF.Tau, MathF.Tau);
        // Large arcs need more chords than small ones: keep the chord sagitta under ArcTolerance units.
        if (radius > ArcTolerance)
            segments = Math.Max(segments, (int)MathF.Ceiling(MathF.Abs(sweep) * 0.5f / MathF.Acos(1f - ArcTolerance / radius)));
        if (segments > MaxArcSegments) segments = MaxArcSegments;
        var step = sweep / segments;

        // Every chord has the same length, 2r*sin(step/2), and is the previous chord rotated by
        // `step`. Vertices come from a rotation recurrence, so the whole arc costs five trig calls
        // instead of an atan2 and a sqrt per segment, and any segment count is evenly spaced.
        var scale = new Vector2(2f * radius * MathF.Abs(MathF.Sin(step * 0.5f)), width);
        var cosStep = MathF.Cos(step);
        var sinStep = MathF.Sin(step);
        var cos = MathF.Cos(start);
        var sin = MathF.Sin(start);
        // A chord is perpendicular to the radius through its midpoint; which side follows the sweep.
        var rotation = start + step * 0.5f + (step > 0f ? MathF.PI * 0.5f : -MathF.PI * 0.5f);
        for (var i = 0; i < segments; i++)
        {
            Batch.Draw(Pixel, new Vector2(center.X + cos * radius, center.Y + sin * radius), null, color,
                rotation, LineOrigin, scale, SpriteEffects.None, 0f);
            var next = cos * cosStep - sin * sinStep;
            sin = sin * cosStep + cos * sinStep;
            cos = next;
            rotation += step;
        }
    }

    public void Dash(Vector2 a, Vector2 b, Color color, float step = 12, float width = 1) =>
        Dash(a, b, color, step, width, 0f);

    /// <summary>
    /// Dashed line whose pattern is shifted <paramref name="phase"/> units from a towards b.
    /// Feeding an increasing phase animates the dashes along the line.
    /// </summary>
    public void Dash(Vector2 a, Vector2 b, Color color, float step, float width, float phase)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = dx * dx + dy * dy;
        // 0.01 = (0.1)^2: sub-pixel spans are dropped; the same test rejects NaN and overflow.
        if (!(lengthSquared >= 0.01f) || float.IsInfinity(lengthSquared) || !(width > 0f) || float.IsInfinity(width)) return;
        var length = MathF.Sqrt(lengthSquared);

        // A zero, negative or NaN period would never advance along the line.
        if (!(step > 0f) || float.IsInfinity(step)) step = DefaultDashStep;
        // Very long spans get a proportionally coarser period rather than thousands of quads.
        if (length > step * MaxDashes) step = length / MaxDashes;

        // Pattern origin in (-step, 0], so a dash straddling the start is clipped, not dropped.
        var offset = float.IsFinite(phase) ? phase % step : 0f;
        if (offset > 0f) offset -= step;

        var lit = step * DashDuty;
        var unitX = dx / length;
        var unitY = dy / length;
        var rotation = MathF.Atan2(dy, dx);
        // Dash starts are derived from the index, so rounding error does not build up along the line.
        var count = (int)MathF.Ceiling((length - offset) / step);
        for (var i = 0; i < count; i++)
        {
            var from = offset + i * step;
            var to = from + lit;
            if (from < 0f) from = 0f;
            if (to > length) to = length;
            if (!(to > from)) continue;
            Batch.Draw(Pixel, new Vector2(a.X + unitX * from, a.Y + unitY * from), null, color, rotation,
                LineOrigin, new Vector2(to - from, width), SpriteEffects.None, 0f);
        }
    }

    /// <summary>Two-quad gauge: a full-width track with the fill clamped to [0, 1] of it.</summary>
    public void Bar(float x, float y, float width, float height, float fraction, Color fill, Color track)
    {
        Rect(x, y, width, height, track);
        // NaN compares false, so an undefined ratio (0/0) reads as empty rather than corrupt.
        var filled = fraction > 0f ? Math.Min(fraction, 1f) : 0f;
        Rect(x, y, width * filled, height, fill);
    }

    public void Sprite(Texture2D texture, Vector2 point, float width, float height, float angle, Color color)
    {
        if (texture is null || texture.IsDisposed) return;
        // Negative extents stay legal (they mirror the sprite); zero and non-finite ones do not draw.
        if (width == 0f || height == 0f || !float.IsFinite(width) || !float.IsFinite(height)) return;
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y)) return;
        if (!float.IsFinite(angle)) angle = 0f;
        Batch.Draw(texture, point, null, color, angle, new Vector2(texture.Width * 0.5f, texture.Height * 0.5f),
            new Vector2(width / texture.Width, height / texture.Height), SpriteEffects.None, 0f);
    }

    public void Glow(Vector2 point, float size, Color tint) => Sprite(GlowTexture, point, size, size, 0, tint);
    public void Text(string value, float x, float y, float size, Color tint) => Mono.Draw(Batch, value, new(x, y), size, tint);
    public void Head(string value, float x, float y, float size, Color tint) => Display.Draw(Batch, value, new(x, y), size, tint);
    public void Right(string value, float x, float y, float size, Color tint) => Text(value, x - Mono.Measure(value, size), y, size, tint);
    public void Center(string value, Vector2 center, float size, Color tint) => Text(value, center.X - Mono.Measure(value, size) / 2, center.Y, size, tint);

    // Span overloads: per-frame readouts can be formatted into a stackalloc buffer and drawn
    // without creating a string each frame.
    public void Text(ReadOnlySpan<char> value, float x, float y, float size, Color tint) => Mono.Draw(Batch, value, new(x, y), size, tint);
    public void Head(ReadOnlySpan<char> value, float x, float y, float size, Color tint) => Display.Draw(Batch, value, new(x, y), size, tint);
    public void Right(ReadOnlySpan<char> value, float x, float y, float size, Color tint) => Text(value, x - Mono.Measure(value, size), y, size, tint);
    public void Center(ReadOnlySpan<char> value, Vector2 center, float size, Color tint) => Text(value, center.X - Mono.Measure(value, size) / 2, center.Y, size, tint);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Batch.Dispose();
        Pixel.Dispose();
        GlowTexture.Dispose();
        SurfaceLight.Dispose();
        clipped.Dispose();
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

    /// <summary>Scales the colour's existing alpha by <paramref name="opacity"/> in [0, 1], so stacked fades compose.</summary>
    public static Color Fade(Color color, float opacity) =>
        new(color.R, color.G, color.B, (byte)(color.A * Unit(opacity) + 0.5f));

    /// <summary>Per-channel blend from <paramref name="start"/> to <paramref name="end"/>, alpha included.</summary>
    public static Color Mix(Color start, Color end, float amount)
    {
        var t = Unit(amount);
        return new(Channel(start.R, end.R, t), Channel(start.G, end.G, t), Channel(start.B, end.B, t), Channel(start.A, end.A, t));
    }

    /// <summary>Status ramp for gauges: Mint at 0, Amber at the midpoint, Red at 1.</summary>
    public static Color Heat(float level)
    {
        var t = Unit(level);
        return t < 0.5f ? Mix(Mint, Amber, t * 2f) : Mix(Amber, Red, t * 2f - 1f);
    }

    // Clamp to [0, 1] with NaN mapped to 0 (NaN fails the comparison), so byte casts stay defined.
    private static float Unit(float value) => value > 0f ? Math.Min(value, 1f) : 0f;

    private static byte Channel(byte start, byte end, float t) => (byte)(start + (end - start) * t + 0.5f);
}

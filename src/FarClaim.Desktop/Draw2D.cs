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
    private float uiScale = 1f;
    private bool disposed;

    /// <summary>Global font scale driven by <see cref="Drawing.UiScale"/>; scales metrics and glyph quads together.</summary>
    public float UiScale
    {
        get => uiScale;
        set => uiScale = float.IsFinite(value) && value > 0f ? Math.Clamp(value, 0.25f, 4f) : 1f;
    }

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
    public float LineHeight(float size) => IsDrawableSize(size) ? size * uiScale * LineSpacing : 0f;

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
        return widest * (size * uiScale) / nativeSize;
    }

    /// <summary>Width of the widest line and the total height of all lines.</summary>
    public Vector2 MeasureBlock(ReadOnlySpan<char> text, float size)
    {
        if (text.IsEmpty || !IsDrawableSize(size)) return Vector2.Zero;
        var breaks = 0;
        foreach (var character in text)
            if (character == '\n') breaks++;
        return new Vector2(Measure(text, size), size * uiScale * (1f + breaks * LineSpacing));
    }

    /// <summary>
    /// Number of leading characters of the first line that fit inside <paramref name="maxWidth"/>.
    /// Lets callers truncate or ellipsize labels without allocating substrings to probe widths.
    /// </summary>
    public int Fit(ReadOnlySpan<char> text, float size, float maxWidth)
    {
        if (text.IsEmpty || !IsDrawableSize(size) || !(maxWidth > 0f)) return 0;
        // Compare in native atlas units so the loop does no per-glyph scaling.
        var budget = maxWidth * nativeSize / (size * uiScale);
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
        var scaled = size * uiScale;
        var scale = scaled / nativeSize;
        var x = position.X;
        var baseline = position.Y + baselineOffset * scale;
        var lineAdvance = scaled * LineSpacing;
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
    public Texture2D VerticalGradTexture { get; }
    public Texture2D HorizontalGradTexture { get; }
    public Texture2D HazardStripeTexture { get; }
    public Texture2D VignetteTexture { get; }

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
    private readonly BlendState uiBlend;
    private bool disposed;

    public Drawing(GraphicsDevice device)
    {
        SpriteBatch? batch = null;
        BlendState? blend = null;
        Texture2D? pixel = null;
        Texture2D? glow = null;
        Texture2D? surfaceLight = null;
        RasterizerState? clipState = null;
        Texture2D? vGrad = null;
        Texture2D? hGrad = null;
        Texture2D? hazard = null;
        Texture2D? vignette = null;
        AtlasFont? mono = null;
        AtlasFont? display = null;
        try
        {
            batch = new SpriteBatch(device);
            clipState = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };
            blend = new BlendState
            {
                ColorSourceBlend = Blend.SourceAlpha,
                ColorDestinationBlend = Blend.InverseSourceAlpha,
                ColorBlendFunction = BlendFunction.Add,
                AlphaSourceBlend = Blend.Zero,
                AlphaDestinationBlend = Blend.One,
                AlphaBlendFunction = BlendFunction.Add
            };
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
            vGrad = Procedural.Texture(device, 1, 64, (_, y) =>
                new Color(255, 255, 255, (int)((1f - y / 63f) * 255f)));
            hGrad = Procedural.Texture(device, 64, 1, (x, _) =>
                new Color(255, 255, 255, (int)((1f - x / 63f) * 255f)));
            hazard = Procedural.Texture(device, 512, 32, (x, y) =>
            {
                var band = ((x + y) % 16 + 16) % 16;
                return band < 7 ? new Color(255, 255, 255, 92) : Color.Transparent;
            });
            vignette = Procedural.Texture(device, 192, 192, (x, y) =>
            {
                var nx = x / 95.5f - 1f;
                var ny = y / 95.5f - 1f;
                var edge = MathF.Max(MathF.Abs(nx), MathF.Abs(ny));
                var radial = MathF.Sqrt(nx * nx + ny * ny) * 0.78f;
                var t = Math.Clamp((MathF.Max(edge, radial) - 0.56f) / 0.44f, 0f, 1f);
                return new Color(3, 6, 12, (int)(t * t * 170f));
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
            vignette?.Dispose();
            hazard?.Dispose();
            hGrad?.Dispose();
            vGrad?.Dispose();
            glow?.Dispose();
            pixel?.Dispose();
            blend?.Dispose();
            batch?.Dispose();
            throw;
        }
        Batch = batch;
        uiBlend = blend;
        Pixel = pixel;
        GlowTexture = glow;
        SurfaceLight = surfaceLight;
        clipped = clipState;
        VerticalGradTexture = vGrad;
        HorizontalGradTexture = hGrad;
        HazardStripeTexture = hazard;
        VignetteTexture = vignette;
        Mono = mono;
        Display = display;
    }

    public int RasterScale { get; set; } = 1;

    /// <summary>Font-only UI scale (1f default). Scales glyph metrics and drawing consistently through both atlases.</summary>
    public float UiScale
    {
        get => Mono.UiScale;
        set
        {
            Mono.UiScale = value;
            Display.UiScale = value;
        }
    }

    public void Begin(Matrix? transform = null, BlendState? blend = null, bool scissor = false)
    {
        // Camera and HUD translations stay in logical units. Scale only the final raster.
        if (RasterScale != 1)
            transform = (transform ?? Matrix.Identity) * Matrix.CreateScale(RasterScale, RasterScale, 1f);
        Batch.Begin(SpriteSortMode.Deferred, blend ?? uiBlend, SamplerState.LinearClamp,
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

    /// <summary>
    /// Sub-pixel softened line: a crisp core plus one low-alpha shoulder quad either side so rotated
    /// brackets, radar ticks and vector glyphs do not stair-step at high window scales.
    /// </summary>
    public void AaLine(Vector2 a, Vector2 b, Color color, float width = 1f)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (!(lengthSquared > 0f) || float.IsInfinity(lengthSquared) || !(width > 0f) || float.IsInfinity(width)) return;
        if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(b.X) || !float.IsFinite(b.Y)) return;
        var length = MathF.Sqrt(lengthSquared);
        var nx = -dy / length;
        var ny = dx / length;
        var shoulder = width * 0.5f + 0.35f;
        var edge = Ink.Alpha(color, (int)(color.A * (width > 1.5f ? 0.22f : 0.34f)));
        Line(a + new Vector2(nx * shoulder, ny * shoulder), b + new Vector2(nx * shoulder, ny * shoulder), edge, 1f);
        Line(a - new Vector2(nx * shoulder, ny * shoulder), b - new Vector2(nx * shoulder, ny * shoulder), edge, 1f);
        Line(a, b, color, width);
    }

    public void AaPolyline(ReadOnlySpan<Vector2> points, Color color, float width = 1f, bool closed = false)
    {
        if (points.Length < 2) return;
        for (var i = 1; i < points.Length; i++) AaLine(points[i - 1], points[i], color, width);
        if (closed && points.Length > 2) AaLine(points[^1], points[0], color, width);
    }

    public void AaArc(Vector2 center, float radius, float start, float sweep, Color color, float width = 1f, int segments = 48)
    {
        if (segments < 1 || !(radius > 0f) || float.IsInfinity(radius) || !(width > 0f) || float.IsInfinity(width)) return;
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(start) || !float.IsFinite(sweep) || sweep == 0f) return;
        Arc(center, radius, start, sweep, Ink.Fade(color, 0.26f), width + 1.4f, segments);
        Arc(center, radius, start, sweep, color, width, segments);
    }

    public void AaCircle(Vector2 center, float radius, Color color, float width = 1f, int segments = 48) =>
        AaArc(center, radius, 0f, MathF.Tau, color, width, segments);

    public void AaRect(float x, float y, float width, float height, Color color, float thickness = 1f)
    {
        if (!(width > 0f) || !(height > 0f) || !float.IsFinite(width) || !float.IsFinite(height)) return;
        AaLine(new(x, y), new(x + width, y), color, thickness);
        AaLine(new(x + width, y), new(x + width, y + height), color, thickness);
        AaLine(new(x + width, y + height), new(x, y + height), color, thickness);
        AaLine(new(x, y + height), new(x, y), color, thickness);
    }

    public void AaRect(Rectangle rect, Color color, float thickness = 1f) =>
        AaRect(rect.X, rect.Y, rect.Width, rect.Height, color, thickness);

    /// <summary>Crisp sub-pixel registration brackets around <paramref name="rect"/>.</summary>
    public void AaBrackets(Rectangle rect, Color color, float arm = 9f, float thickness = 1.5f)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || !(arm > 0f) || !(thickness > 0f)) return;
        var a = MathF.Min(arm, MathF.Min(rect.Width * 0.5f, rect.Height * 0.5f));
        AaLine(new(rect.Left, rect.Top), new(rect.Left + a, rect.Top), color, thickness);
        AaLine(new(rect.Left, rect.Top), new(rect.Left, rect.Top + a), color, thickness);
        AaLine(new(rect.Right, rect.Top), new(rect.Right - a, rect.Top), color, thickness);
        AaLine(new(rect.Right, rect.Top), new(rect.Right, rect.Top + a), color, thickness);
        AaLine(new(rect.Left, rect.Bottom), new(rect.Left + a, rect.Bottom), color, thickness);
        AaLine(new(rect.Left, rect.Bottom), new(rect.Left, rect.Bottom - a), color, thickness);
        AaLine(new(rect.Right, rect.Bottom), new(rect.Right - a, rect.Bottom), color, thickness);
        AaLine(new(rect.Right, rect.Bottom), new(rect.Right, rect.Bottom - a), color, thickness);
    }

    /// <summary>
    /// Selective emitter bloom: three additive-style radial glow layers local to the emitter. UI text is never
    /// touched because the helper only draws sprites at the supplied point.
    /// </summary>
    public void Bloom(Vector2 point, float size, Color tint, float intensity = 1f)
    {
        if (!(size > 0f) || !float.IsFinite(size) || !(intensity > 0f) || !float.IsFinite(intensity)) return;
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y)) return;
        Glow(point, size * 1.9f, Ink.Alpha(tint, (int)Math.Clamp(tint.A * 0.16f * intensity, 0f, 255f)));
        Glow(point, size * 1.15f, Ink.Alpha(tint, (int)Math.Clamp(tint.A * 0.28f * intensity, 0f, 255f)));
        Glow(point, size * 0.58f, Ink.Alpha(Ink.Mix(tint, Color.White, 0.35f),
            (int)Math.Clamp(tint.A * 0.42f * intensity, 0f, 255f)));
    }

    /// <summary>Layered emissive line: soft wide bloom wings, mid halo, AA core. Works in alpha or additive batches.</summary>
    public void BloomLine(Vector2 a, Vector2 b, Color tint, float width = 2f, float spread = 8f, float intensity = 1f)
    {
        if (!(width > 0f) || !float.IsFinite(width) || !(spread >= 0f) || !float.IsFinite(spread)) return;
        if (!(intensity > 0f) || !float.IsFinite(intensity)) return;
        if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(b.X) || !float.IsFinite(b.Y)) return;
        Line(a, b, Ink.Fade(tint, 0.14f * intensity), width + spread * 2f);
        Line(a, b, Ink.Fade(tint, 0.26f * intensity), width + spread);
        AaLine(a, b, tint, width);
    }

    /// <summary>Approximate blackbody colour for 400 K (deep ember red) to 1800 K (white-hot).</summary>
    public static Color Blackbody(float kelvin)
    {
        if (!float.IsFinite(kelvin)) kelvin = 400f;
        var t = Math.Clamp((kelvin - 400f) / 1400f, 0f, 1f);
        var deep = new Color(92, 12, 4);
        var ember = new Color(178, 38, 10);
        var orange = new Color(255, 86, 24);
        var hot = new Color(255, 160, 60);
        var white = new Color(255, 228, 170);
        if (t < 0.25f) return Ink.Mix(deep, ember, t / 0.25f);
        if (t < 0.5f) return Ink.Mix(ember, orange, (t - 0.25f) / 0.25f);
        if (t < 0.75f) return Ink.Mix(orange, hot, (t - 0.5f) / 0.25f);
        return Ink.Mix(hot, white, (t - 0.75f) / 0.25f);
    }

    /// <summary>Thermal scar with one heat value cooling across the span.</summary>
    public void EmberScar(Vector2 a, Vector2 b, float heat, float width = 1f, int segments = 8) =>
        EmberScar(a, b, heat, heat * 0.35f, width, 1f, segments);

    /// <summary>
    /// Cut-face ember gradient: heatA/heatB in [0, 1] map 400 K..1800 K along the span, layered with a wide
    /// soft bloom underlay and a hot core. Usable from normal or additive batches.
    /// </summary>
    public void EmberScar(Vector2 a, Vector2 b, float heatA, float heatB, float width, float opacity = 1f, int segments = 8)
    {
        if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(b.X) || !float.IsFinite(b.Y)) return;
        if (!(width > 0f) || !float.IsFinite(width) || !(opacity > 0f) || float.IsInfinity(opacity)) return;
        if (!float.IsFinite(heatA)) heatA = 0f;
        if (!float.IsFinite(heatB)) heatB = heatA;
        if (!float.IsFinite(heatA) || !float.IsFinite(heatB)) return;
        heatA = Math.Clamp(heatA, 0f, 1f);
        heatB = Math.Clamp(heatB, 0f, 1f);
        var count = Math.Clamp(segments, 1, 64);
        var previous = a;
        for (var i = 1; i <= count; i++)
        {
            var t = i / (float)count;
            var point = Vector2.Lerp(a, b, t);
            var t0 = (i - 1) / (float)count;
            var heat = heatA + (heatB - heatA) * ((t0 + t) * 0.5f);
            var color = Blackbody(400f + 1400f * heat);
            Line(previous, point, Ink.Fade(color, 0.18f * opacity), width * 2.6f + 1.5f);
            Line(previous, point, Ink.Alpha(Ink.Mix(color, Color.White, heat * heat * 0.42f), (int)MathF.Round(235f * Math.Clamp(opacity, 0f, 1f))),
                MathF.Max(0.55f, width * (0.55f + 0.65f * heat)));
            previous = point;
        }
    }

    /// <summary>Vertical linear gradient from <paramref name="top"/> to <paramref name="bottom"/>.</summary>
    public void GradRect(float x, float y, float width, float height, Color top, Color bottom)
    {
        if (!(width > 0f) || !(height > 0f)) return;
        if (!float.IsFinite(x) || !float.IsFinite(y) || float.IsInfinity(width) || float.IsInfinity(height)) return;
        Batch.Draw(Pixel, new Vector2(x, y), null, bottom, 0f, Vector2.Zero, new Vector2(width, height), SpriteEffects.None, 0f);
        Batch.Draw(VerticalGradTexture, new Vector2(x, y), null, top, 0f, Vector2.Zero,
            new Vector2(width, height / VerticalGradTexture.Height), SpriteEffects.None, 0f);
    }

    public void GradRect(Rectangle rect, Color top, Color bottom) =>
        GradRect(rect.X, rect.Y, rect.Width, rect.Height, top, bottom);

    /// <summary>Horizontal linear gradient from <paramref name="left"/> to <paramref name="right"/>.</summary>
    public void HorizGradRect(Rectangle rect, Color left, Color right)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        Batch.Draw(Pixel, rect, right);
        Batch.Draw(HorizontalGradTexture, new Vector2(rect.X, rect.Y), null, left, 0f, Vector2.Zero,
            new Vector2((float)rect.Width / HorizontalGradTexture.Width, rect.Height), SpriteEffects.None, 0f);
    }

    /// <summary>Corner registration L-brackets around <paramref name="rect"/>.</summary>
    public void CornerBrackets(Rectangle rect, Color color, int arm = 9, int thickness = 2)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || arm <= 0 || thickness <= 0) return;
        var a = Math.Min(arm, Math.Min(rect.Width / 2, rect.Height / 2));
        // Top-left
        Rect(rect.Left, rect.Top, a, thickness, color);
        Rect(rect.Left, rect.Top, thickness, a, color);
        // Top-right
        Rect(rect.Right - a, rect.Top, a, thickness, color);
        Rect(rect.Right - thickness, rect.Top, thickness, a, color);
        // Bottom-left
        Rect(rect.Left, rect.Bottom - thickness, a, thickness, color);
        Rect(rect.Left, rect.Bottom - a, thickness, a, color);
        // Bottom-right
        Rect(rect.Right - a, rect.Bottom - thickness, a, thickness, color);
        Rect(rect.Right - thickness, rect.Bottom - a, thickness, a, color);
    }

    /// <summary>Architectural sci-fi panel with drop shadow, vertical gradient, optional grid, specular bevel, and corner brackets.</summary>
    public void BevelPanel(Rectangle rect, Color top, Color bottom, Color border, Color accent,
        bool corners = true, bool grid = true, bool shadow = true)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        if (shadow)
        {
            Box(new(rect.X + 2, rect.Y + 4, rect.Width, rect.Height), Ink.Shadow);
            Box(new(rect.X - 1, rect.Y + 1, rect.Width + 2, rect.Height + 2), Ink.Alpha(Ink.Shadow, 75));
        }
        GradRect(rect, top, bottom);
        if (grid && rect.Height > 40)
        {
            var gridColor = Ink.Alpha(Ink.Border, 24);
            for (var gy = rect.Top + 44; gy < rect.Bottom - 8; gy += 44)
                Rect(rect.Left + 1, gy, rect.Width - 2, 1, gridColor);
            for (var gx = rect.Left + 64; gx < rect.Right - 8; gx += 64)
                Rect(gx, rect.Top + 1, 1, rect.Height - 2, Ink.Alpha(Ink.Border, 14));
        }
        Outline(rect, border);
        Rect(rect.Left + 1, rect.Top + 1, Math.Max(0, rect.Width - 2), 1, Ink.Bevel);
        if (corners) CornerBrackets(rect, accent, 10, 2);
    }

    /// <summary>Compact framed card with optional left semantic stripe.</summary>
    public void Card(Rectangle rect, Color top, Color bottom, Color border, Color? leftAccent = null, int accentWidth = 3)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        GradRect(rect, top, bottom);
        Outline(rect, border);
        Rect(rect.Left + 1, rect.Top + 1, Math.Max(0, rect.Width - 2), 1, Ink.Alpha(Ink.Bevel, 36));
        if (leftAccent is { } accent && accentWidth > 0 && rect.Width > accentWidth)
            Rect(rect.Left + 1, rect.Top + 1, accentWidth, Math.Max(0, rect.Height - 2), accent);
    }

    /// <summary>Diagonal caution stripes clipped within <paramref name="rect"/>.</summary>
    public void HazardStrip(Rectangle rect, Color tint, float phase = 0f)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        var shift = ((int)MathF.Floor(phase) % 16 + 16) % 16;
        var x = rect.X;
        var remaining = rect.Width;
        var h = Math.Min(rect.Height, HazardStripeTexture.Height);
        while (remaining > 0)
        {
            var chunk = Math.Min(remaining, HazardStripeTexture.Width - shift);
            Batch.Draw(HazardStripeTexture, new Rectangle(x, rect.Y, chunk, rect.Height),
                new Rectangle(shift, 0, chunk, h), tint);
            x += chunk;
            remaining -= chunk;
            shift = 0;
        }
    }

    /// <summary>Segmented aerospace gauge with recessed track, specular tip, cell dividers, and optional critical hazard overlay.</summary>
    public void SegmentedBar(float x, float y, float width, float height, float fraction, Color fill, Color track,
        int segments = 10, bool hazard = false, float phase = 0f)
    {
        if (!(width > 0f) || !(height > 0f)) return;
        Rect(x, y, width, height, track);
        Rect(x, y, width, 1f, Ink.Alpha(Ink.Shadow, 165));
        var filled = fraction > 0f ? Math.Min(fraction, 1f) : 0f;
        var fillW = width * filled;
        if (fillW > 0.5f)
        {
            var bright = Ink.Mix(fill, Ink.Text, 0.28f);
            GradRect(x, y, fillW, height, bright, fill);
            if (hazard && height >= 4f)
            {
                var hazardRect = new Rectangle((int)x, (int)y, Math.Max(1, (int)fillW), Math.Max(1, (int)height));
                HazardStrip(hazardRect, Ink.Alpha(Ink.Text, 85), phase);
            }
            if (fillW >= 2f)
                Rect(x + fillW - 1.5f, y, 1.5f, height, Ink.Mix(fill, Color.White, 0.65f));
        }
        if (segments > 1 && width >= segments * 5f)
        {
            var step = width / segments;
            var cut = Ink.Alpha(Ink.Background, 210);
            for (var i = 1; i < segments; i++)
                Rect(x + step * i - 0.5f, y, 1.5f, height, cut);
        }
        Rect(x, y + height - 1f, width, 1f, Ink.Alpha(Ink.Border, 90));
    }

    /// <summary>Crisp uppercase status pill badge; returns its measured pixel width.</summary>
    public int Badge(float x, float y, string text, Color accent, bool solid = false, float fontSize = 12f)
    {
        var padX = 8;
        var w = (int)MathF.Ceiling(Mono.Measure(text, fontSize)) + padX * 2;
        var h = (int)MathF.Ceiling(fontSize + 8f);
        var box = new Rectangle((int)x, (int)y, w, h);
        Box(box, solid ? Ink.Alpha(accent, 78) : Ink.Alpha(Ink.Inset, 240));
        Outline(box, Ink.Alpha(accent, solid ? 225 : 175));
        Rect(box.X + 1, box.Y + 1, 2, Math.Max(0, box.Height - 2), accent);
        Text(text, box.X + padX + 1, box.Y + 3f, fontSize, solid ? Ink.Text : accent);
        return w;
    }

    public int BadgeRight(float rightX, float y, string text, Color accent, bool solid = false, float fontSize = 12f)
    {
        var w = (int)MathF.Ceiling(Mono.Measure(text, fontSize)) + 16;
        return Badge(rightX - w, y, text, accent, solid, fontSize);
    }

    /// <summary>Structured KPI telemetry tile with top accent rule, label, value, and optional gauge bar.</summary>
    public void KpiTile(Rectangle rect, string label, string value, Color valueColor, float? barFraction = null, Color? barColor = null)
    {
        Card(rect, Ink.CardTop, Ink.CardBottom, Ink.Border);
        Rect(rect.X + 1, rect.Y + 1, Math.Max(0, rect.Width - 2), 2, Ink.Alpha(barColor ?? valueColor, 140));
        Text(label, rect.X + 10, rect.Y + 7, 11f, Ink.Dim);
        var valueSize = rect.Height >= 54 ? 17f : 14f;
        Text(value, rect.X + 10, rect.Y + (rect.Height >= 54 ? 23 : 21), valueSize, valueColor);
        if (barFraction is { } frac)
            SegmentedBar(rect.X + 10, rect.Bottom - 9, Math.Max(8, rect.Width - 20), 4, frac, barColor ?? valueColor, Ink.Line, 6);
    }

    /// <summary>Section header with accent pip, uppercase title, hairline rule, and optional right tag.</summary>
    public void SectionRule(float x, float y, float width, string title, Color accent, string? rightTag = null)
    {
        Rect(x, y + 2, 4, 13, accent);
        Text(title, x + 10, y, 13f, accent);
        var titleW = Mono.Measure(title, 13f) + 18f;
        var rightW = rightTag is null ? 0f : Mono.Measure(rightTag, 12f) + 10f;
        var ruleW = width - titleW - rightW;
        if (ruleW > 8f)
            Rect(x + titleW, y + 7, ruleW, 1, Ink.Line);
        if (rightTag is not null)
            Right(rightTag, x + width, y + 1, 12f, Ink.Dim);
    }

    /// <summary>Beveled keyboard keycap badge for control prompts.</summary>
    public void Keycap(float x, float y, string key, Color accent, float minWidth = 28f)
    {
        var textW = Mono.Measure(key, 12f);
        var w = Math.Max(minWidth, textW + 16f);
        var box = new Rectangle((int)x, (int)y, (int)MathF.Ceiling(w), 22);
        GradRect(box, Ink.CyanFillTop, Ink.Inset);
        Outline(box, Ink.Alpha(accent, 210));
        Rect(box.X + 1, box.Y + 1, Math.Max(0, box.Width - 2), 1, Ink.Alpha(accent, 140));
        Rect(box.X + 1, box.Y + 1, 2, Math.Max(0, box.Height - 2), accent);
        Rect(box.X + 1, box.Bottom - 2, Math.Max(0, box.Width - 2), 1, Ink.Shadow);
        Center(key, new(box.Center.X + 1, box.Y + 4), 12f, Ink.Text);
    }

    public void Vignette(int width, int height, Color tint) =>
        Batch.Draw(VignetteTexture, new Rectangle(0, 0, width, height), tint);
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
        uiBlend.Dispose();
        Pixel.Dispose();
        GlowTexture.Dispose();
        SurfaceLight.Dispose();
        clipped.Dispose();
        VerticalGradTexture.Dispose();
        HorizontalGradTexture.Dispose();
        HazardStripeTexture.Dispose();
        VignetteTexture.Dispose();
        Mono.Dispose();
        Display.Dispose();
    }
}

internal static class Ink
{
    private static int colorblindMode;

    // Mutable backing properties: SetColorblindMode swaps semantic accent hues (and their derived fills) while the
    // structural dark surfaces, text and alpha helpers stay stable.
    public static Color Background { get; private set; } = new(7, 12, 22);
    public static Color Panel { get; private set; } = new(13, 23, 36, 244);
    public static Color PanelTop { get; private set; } = new(17, 30, 46, 246);
    public static Color PanelBottom { get; private set; } = new(9, 16, 27, 248);
    public static Color CardTop { get; private set; } = new(21, 36, 53, 242);
    public static Color CardBottom { get; private set; } = new(13, 23, 35, 246);
    public static Color Inset { get; private set; } = new(8, 14, 23, 245);
    public static Color Raised { get; private set; } = new(20, 34, 49);
    public static Color Border { get; private set; } = new(55, 72, 88);
    public static Color BorderBright { get; private set; } = new(82, 108, 132);
    public static Color Bevel { get; private set; } = new(142, 178, 210, 48);
    public static Color Shadow { get; private set; } = new(2, 5, 10, 155);
    public static Color Line { get; private set; } = new(40, 58, 74);
    public static Color Text { get; private set; } = new(236, 235, 217);
    public static Color Dim { get; private set; } = new(164, 183, 193);
    public static Color Faint { get; private set; } = new(113, 140, 158);
    public static Color Amber { get; private set; } = new(251, 198, 104);
    public static Color Mint { get; private set; } = new(114, 219, 185);
    public static Color Red { get; private set; } = new(255, 131, 104);
    public static Color Cyan { get; private set; } = new(104, 208, 240);
    public static Color AmberFillTop { get; private set; } = new(72, 54, 30);
    public static Color AmberFillBottom { get; private set; } = new(42, 31, 18);
    public static Color CyanFillTop { get; private set; } = new(32, 56, 78);
    public static Color CyanFillBottom { get; private set; } = new(19, 35, 51);
    public static Color BtnFillTop { get; private set; } = new(23, 39, 57);
    public static Color BtnFillBottom { get; private set; } = new(14, 25, 38);

    public static int ColorblindMode => colorblindMode;

    /// <summary>
    /// 0 default, 1 deuteranopia, 2 protanopia, 3 tritanopia. Out-of-range values fall back to default.
    /// </summary>
    public static void SetColorblindMode(int mode)
    {
        if (mode is < 0 or > 3) mode = 0;
        colorblindMode = mode;

        // Structural surfaces remain constant so legibility and layout contrast hold across palettes.
        Background = new(7, 12, 22);
        Panel = new(13, 23, 36, 244);
        PanelTop = new(17, 30, 46, 246);
        PanelBottom = new(9, 16, 27, 248);
        CardTop = new(21, 36, 53, 242);
        CardBottom = new(13, 23, 35, 246);
        Inset = new(8, 14, 23, 245);
        Raised = new(20, 34, 49);
        Border = new(55, 72, 88);
        BorderBright = new(82, 108, 132);
        Bevel = new(142, 178, 210, 48);
        Shadow = new(2, 5, 10, 155);
        Line = new(40, 58, 74);
        Text = new(236, 235, 217);
        Dim = new(164, 183, 193);
        Faint = new(113, 140, 158);
        BtnFillTop = new(23, 39, 57);
        BtnFillBottom = new(14, 25, 38);

        if (mode == 0)
        {
            Amber = new(251, 198, 104);
            Mint = new(114, 219, 185);
            Red = new(255, 131, 104);
            Cyan = new(104, 208, 240);
            AmberFillTop = new(72, 54, 30);
            AmberFillBottom = new(42, 31, 18);
            CyanFillTop = new(32, 56, 78);
            CyanFillBottom = new(19, 35, 51);
            return;
        }

        Color amber, mint, red, cyan;
        switch (mode)
        {
            case 1: // deuteranopia: separate warning/success/danger with yellow, teal-blue and vermillion-orange
                amber = new(246, 208, 72);
                mint = new(76, 198, 186);
                red = new(255, 132, 58);
                cyan = new(120, 186, 255);
                break;
            case 2: // protanopia: brighter warm accents plus aqua/sky blue for non-danger signals
                amber = new(248, 212, 82);
                mint = new(90, 206, 200);
                red = new(255, 148, 78);
                cyan = new(128, 204, 255);
                break;
            default: // tritanopia: avoid blue-yellow confusion with orange, green, pink and teal
                amber = new(255, 170, 78);
                mint = new(112, 222, 148);
                red = new(255, 100, 156);
                cyan = new(96, 214, 218);
                break;
        }
        Amber = amber;
        Mint = mint;
        Red = red;
        Cyan = cyan;
        AmberFillTop = Scale(amber, 0.288f);
        AmberFillBottom = Scale(amber, 0.168f);
        CyanFillTop = Scale(cyan, 0.305f);
        CyanFillBottom = Scale(cyan, 0.200f);
    }

    private static Color Scale(Color color, float factor) => new(
        (int)Math.Clamp(MathF.Round(color.R * factor), 0f, 255f),
        (int)Math.Clamp(MathF.Round(color.G * factor), 0f, 255f),
        (int)Math.Clamp(MathF.Round(color.B * factor), 0f, 255f));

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

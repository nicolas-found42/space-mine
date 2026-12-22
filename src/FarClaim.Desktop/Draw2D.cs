// The interface's typefaces, 2D primitives and palette.
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed class AtlasFont : IDisposable
{
    private readonly record struct Glyph(Rectangle Texture, float Left, float Top)
    {
        public bool Visible => Texture.Width > 0;
    }

    // One baked pixel size. Widths belong to the face, so text measures the same whichever strike draws it.
    private sealed record Strike(float Size, Dictionary<char, Glyph> Glyphs);

    private const int DirectCount = 256;
    private const int KernSide = 128;
    private const int FieldCount = 7;
    private const int TabColumns = 4;
    // Baseline-to-baseline distance for '\n', in ems.
    private const float LineSpacing = 1.25f;
    // A strike may be enlarged this much before the next size up is the better source.
    private const float StrikeSlack = 1.04f;
    // A slot this close under a step takes the step.
    private const float StepSlack = 1f;

    private readonly List<Strike> strikes = [];
    private readonly Dictionary<char, float> widths = [];
    private readonly float[] direct = new float[DirectCount];
    private readonly float[] kerning = new float[KernSide * KernSide];
    private readonly Texture2D atlas;
    private readonly Rectangle region;
    private readonly float ascent;
    private readonly float[] ramp;
    private float uiScale = 1f;
    private bool disposed;

    /// <summary>Global font scale driven by <see cref="Drawing.UiScale"/>; scales metrics and glyph quads together.</summary>
    public float UiScale
    {
        get => uiScale;
        set => uiScale = float.IsFinite(value) && value > 0f ? Math.Clamp(value, 0.25f, 4f) : 1f;
    }

    public AtlasFont(Texture2D atlas, Rectangle region, string name, float[] ramp)
    {
        this.ramp = ramp;
        this.atlas = atlas;
        this.region = region;
        var assembly = typeof(AtlasFont).Assembly;
        var resource = $"FarClaim.Desktop.Assets.{name}.txt";
        using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Font metrics '{resource}' are not embedded in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);
        var field = new float[FieldCount];
        while (reader.ReadLine() is { } line)
        {
            var space = line.IndexOf(' ');
            if (space <= 0) continue;
            void Read(string row, float[] into, int least)
            {
                if (ReadFields(row, into) < least) throw Malformed();
            }
            switch (line[..space])
            {
                case "face": Read(line[space..], field, 1); ascent = field[0]; break;
                case "advance": Read(line[space..], field, 2); widths[(char)field[0]] = field[1]; break;
                case "kern":
                    Read(line[space..], field, 3);
                    if (field[0] < KernSide && field[1] < KernSide) kerning[(int)field[0] * KernSide + (int)field[1]] = field[2];
                    break;
                case "strike": Read(line[space..], field, 1); strikes.Add(new(field[0], [])); break;
                default:
                    if (strikes.Count == 0) throw Malformed();
                    Read(line, field, FieldCount);
                    var cell = new Rectangle((int)field[1], (int)field[2], (int)field[3], (int)field[4]);
                    if (cell.Width <= 0 || cell.Height <= 0 || !new Rectangle(0, 0, region.Width, region.Height).Contains(cell)) throw Malformed();
                    cell.Offset(region.Location);
                    strikes[^1].Glyphs[(char)field[0]] = new(cell, field[5], field[6]);
                    break;
            }

            InvalidDataException Malformed() => new($"Font metrics '{resource}' have a malformed line: {line}");
        }
        if (strikes.Count == 0 || !widths.ContainsKey('?')) throw new InvalidDataException($"Font metrics '{resource}' define no usable strike.");

        // These typographic characters share shapes with the baked set.
        foreach (var (symbol, stand) in new[] { ('‹', '<'), ('›', '>'), ('\u00A0', ' ') })
        {
            widths.TryAdd(symbol, widths[stand]);
            foreach (var strike in strikes)
                if (strike.Glyphs.TryGetValue(stand, out var glyph)) strike.Glyphs.TryAdd(symbol, glyph);
        }
        for (var i = 0; i < DirectCount; i++) direct[i] = widths.GetValueOrDefault((char)i, widths['?']);
    }

    /// <summary>Baseline-to-baseline distance used for '\n' at the given size.</summary>
    public float LineHeight(float size) => IsDrawableSize(size) ? Step(size) * uiScale * LineSpacing : 0f;

    /// <summary>Distance from the top of the layout box to the baseline at the given size.</summary>
    public float Baseline(float size) => ascent * Step(size) * uiScale;

    /// <summary>
    /// The type scale. Callers ask for the size a slot wants and get the step that belongs to the face, so a screen
    /// reads as a handful of sizes and nothing prints below the smallest legible one.
    /// </summary>
    private float Step(float size)
    {
        var step = ramp[0];
        foreach (var candidate in ramp)
        {
            if (candidate > size + StepSlack) break;
            step = candidate;
        }
        return step;
    }

    public float Measure(string text, float size) => Measure(text.AsSpan(), size);

    /// <summary>Width of the widest line. '\n' starts a new line; '\t' advances four spaces.</summary>
    public float Measure(ReadOnlySpan<char> text, float size)
    {
        if (text.IsEmpty || !IsDrawableSize(size)) return 0f;
        text = Casing.Present(text);
        var widest = 0f;
        var width = 0f;
        var previous = '\0';
        foreach (var character in text)
        {
            if (character == '\n')
            {
                widest = Math.Max(widest, width);
                width = 0f;
            }
            else width += Kern(previous, character) + Advance(character);
            previous = character;
        }
        return Math.Max(widest, width) * Step(size) * uiScale;
    }

    /// <summary>Width of the widest line and the total height of all lines.</summary>
    public Vector2 MeasureBlock(ReadOnlySpan<char> text, float size)
    {
        if (text.IsEmpty || !IsDrawableSize(size)) return Vector2.Zero;
        return new Vector2(Measure(text, size), Step(size) * uiScale * (1f + text.Count('\n') * LineSpacing));
    }

    /// <summary>
    /// Number of leading characters of the first line that fit inside <paramref name="maxWidth"/>.
    /// Lets callers truncate or ellipsize labels without allocating substrings to probe widths.
    /// </summary>
    public int Fit(ReadOnlySpan<char> text, float size, float maxWidth)
    {
        if (text.IsEmpty || !IsDrawableSize(size) || !(maxWidth > 0f)) return 0;
        text = Casing.Present(text);
        var budget = maxWidth / (Step(size) * uiScale);
        var width = 0f;
        var previous = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') return i;
            width += Kern(previous, text[i]) + Advance(text[i]);
            if (width > budget) return i;
            previous = text[i];
        }
        return text.Length;
    }

    // Control characters occupy no width (a stray '\r' must not print as '?'); tab is four spaces.
    // The second half of a surrogate pair is silent: the first already drew the fallback.
    private float Advance(char character) =>
        char.IsLowSurrogate(character) ? 0f :
        character < ' ' ? character == '\t' ? direct[' '] * TabColumns : 0f :
        character < DirectCount ? direct[character] : widths.GetValueOrDefault(character, direct['?']);

    private float Kern(char left, char right) =>
        left < KernSide && right < KernSide ? kerning[left * KernSide + right] : 0f;

    private Strike StrikeFor(float pixels)
    {
        foreach (var strike in strikes)
            if (strike.Size * StrikeSlack >= pixels) return strike;
        return strikes[^1];
    }

    public void Draw(SpriteBatch batch, string text, Vector2 position, float size, Color tint, int rasterScale = 1) =>
        Draw(batch, text.AsSpan(), position, size, tint, rasterScale);

    /// <summary>Draws from the strike nearest the size the text reaches in the bound raster.</summary>
    public void Draw(SpriteBatch batch, ReadOnlySpan<char> text, Vector2 position, float size, Color tint, int rasterScale = 1)
    {
        if (disposed || text.IsEmpty || !IsDrawableSize(size)) return;
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y)) return;
        text = Casing.Present(text);
        var scaled = Step(size) * uiScale;
        var strike = StrikeFor(scaled * rasterScale);
        var scale = scaled / strike.Size;
        var x = position.X;
        // Horizontal strokes stay crisp when every line sits on a whole raster row.
        var baseline = Snap(position.Y + ascent * scaled);
        var previous = '\0';
        foreach (var character in text)
        {
            if (character == '\n')
            {
                x = position.X;
                baseline = Snap(baseline + scaled * LineSpacing);
            }
            else
            {
                x += Kern(previous, character) * scaled;
                if (character > ' ' && !char.IsLowSurrogate(character) &&
                    (strike.Glyphs.TryGetValue(character, out var glyph) || !widths.ContainsKey(character) && strike.Glyphs.TryGetValue('?', out glyph)) &&
                    glyph.Visible)
                    batch.Draw(atlas, new Vector2(x + glyph.Left * scale, baseline + glyph.Top * scale),
                        glyph.Texture, tint, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                x += Advance(character) * scaled;
            }
            previous = character;
        }

        float Snap(float y) => MathF.Round(y * rasterScale) / rasterScale;
    }

    public void Dispose() => disposed = true;

    // !(size > 0) also rejects NaN, which would otherwise poison every vertex in the batch.
    private static bool IsDrawableSize(float size) => size > 0f && !float.IsPositiveInfinity(size);

    // Parses up to fields.Length space-separated invariant-culture numbers; -1 if a token is not a number.
    private static int ReadFields(ReadOnlySpan<char> line, Span<float> fields)
    {
        var count = 0;
        foreach (var part in line.Split(' '))
        {
            if (line[part].IsEmpty) continue;
            if (count == fields.Length) break;
            if (!float.TryParse(line[part], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !float.IsFinite(value)) return -1;
            fields[count++] = value;
        }
        return count;
    }
}

internal sealed partial class Drawing : IDisposable
{
    public SpriteBatch Batch { get; }
    public AtlasFont Body { get; }
    public AtlasFont Display { get; }
    private readonly DrawingAtlas atlas;
    private readonly RasterizerState clipped;
    private Texture2D? worldPrimitives;
    private Texture2D PrimitiveTexture => worldPrimitives ?? atlas.Texture;
    private Rectangle SolidPixel => worldPrimitives is null ? atlas.Pixel : FragmentAtlas.WorldPixel;
    private Rectangle GlowRegion => worldPrimitives is null ? atlas.Glow : FragmentAtlas.WorldGlow;

    public void UseWorldPrimitives(Texture2D? texture) => worldPrimitives = texture;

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
        DrawingAtlas? sheet = null;
        RasterizerState? clipState = null;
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
            sheet = new DrawingAtlas(device);
            Body = new AtlasFont(sheet.Texture, sheet.Body, "Text", [13f, 14f, 16f, 18f, 21f, 25f, 30f]);
            Display = new AtlasFont(sheet.Texture, sheet.Display, "Display", [16f, 18f, 20f, 24f, 30f, 38f, 48f, 60f]);
        }
        catch
        {
            sheet?.Dispose();
            clipState?.Dispose();
            blend?.Dispose();
            batch?.Dispose();
            throw;
        }
        Batch = batch;
        uiBlend = blend;
        atlas = sheet;
        clipped = clipState;
    }

    public int RasterScale { get; set; } = 1;

    /// <summary>Font-only UI scale (1f default). Scales glyph metrics and drawing consistently through both atlases.</summary>
    public float UiScale
    {
        get => Body.UiScale;
        set
        {
            Body.UiScale = value;
            Display.UiScale = value;
        }
    }

    public void Begin(Matrix? transform = null, BlendState? blend = null, bool scissor = false, Effect? effect = null)
    {
        // Camera and HUD translations stay in logical units. Scale only the final raster.
        if (RasterScale != 1)
            transform = (transform ?? Matrix.Identity) * Matrix.CreateScale(RasterScale, RasterScale, 1f);
        Batch.Begin(SpriteSortMode.Deferred, blend ?? uiBlend, SamplerState.LinearClamp,
            DepthStencilState.None, scissor ? clipped : RasterizerState.CullNone, effect, transform);
        if (TextLog is not null) NoteBegin(transform, blend, scissor);
    }
    public void End() => Batch.End();

    public void Rect(float x, float y, float width, float height, Color color)
    {
        // !(v > 0) rejects NaN as well as empty extents.
        if (!(width > 0f) || !(height > 0f)) return;
        if (!float.IsFinite(x) || !float.IsFinite(y) || float.IsInfinity(width) || float.IsInfinity(height)) return;
        Batch.Draw(PrimitiveTexture, new Vector2(x, y), SolidPixel, color, 0f, Vector2.Zero, new Vector2(width, height), SpriteEffects.None, 0f);
    }

    public void Box(Rectangle box, Color color)
    {
        if (box.Width <= 0 || box.Height <= 0) return;
        Batch.Draw(PrimitiveTexture, box, SolidPixel, color);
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
        Batch.Draw(PrimitiveTexture, a, SolidPixel, color, MathF.Atan2(dy, dx), LineOrigin,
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
            Batch.Draw(PrimitiveTexture, new Vector2(center.X + cos * radius, center.Y + sin * radius), SolidPixel, color,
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
            Batch.Draw(PrimitiveTexture, new Vector2(a.X + unitX * from, a.Y + unitY * from), SolidPixel, color, rotation,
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

    public void Sprite(Texture2D texture, Vector2 point, float width, float height, float angle, Color color,
        Rectangle? source = null)
    {
        if (texture is null || texture.IsDisposed) return;
        // Negative extents stay legal (they mirror the sprite); zero and non-finite ones do not draw.
        if (width == 0f || height == 0f || !float.IsFinite(width) || !float.IsFinite(height)) return;
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y)) return;
        if (!float.IsFinite(angle)) angle = 0f;
        var spriteWidth = source?.Width ?? texture.Width;
        var spriteHeight = source?.Height ?? texture.Height;
        Batch.Draw(texture, point, source, color, angle, new Vector2(spriteWidth * 0.5f, spriteHeight * 0.5f),
            new Vector2(width / spriteWidth, height / spriteHeight), SpriteEffects.None, 0f);
    }

    public void Glow(Vector2 point, float size, Color tint)
    {
        if (size == 0f || !float.IsFinite(size) || !float.IsFinite(point.X) || !float.IsFinite(point.Y)) return;
        var region = GlowRegion;
        Batch.Draw(PrimitiveTexture, point, region, tint, 0f, new Vector2(region.Width * .5f, region.Height * .5f),
            new Vector2(size / region.Width, size / region.Height), SpriteEffects.None, 0f);
    }

    public void SurfaceSheen(Rectangle box, Color tint) => Batch.Draw(atlas.Texture, box, atlas.SurfaceLight, tint);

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
        Batch.Draw(PrimitiveTexture, new Vector2(x, y), SolidPixel, bottom, 0f, Vector2.Zero, new Vector2(width, height), SpriteEffects.None, 0f);
        Batch.Draw(atlas.Texture, new Vector2(x, y), atlas.VerticalGradient, top, 0f, Vector2.Zero,
            new Vector2(width, height / atlas.VerticalGradient.Height), SpriteEffects.None, 0f);
    }

    public void GradRect(Rectangle rect, Color top, Color bottom) =>
        GradRect(rect.X, rect.Y, rect.Width, rect.Height, top, bottom);

    /// <summary>Horizontal linear gradient from <paramref name="left"/> to <paramref name="right"/>.</summary>
    public void HorizGradRect(Rectangle rect, Color left, Color right)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        Batch.Draw(PrimitiveTexture, rect, SolidPixel, right);
        Batch.Draw(atlas.Texture, new Vector2(rect.X, rect.Y), atlas.HorizontalGradient, left, 0f, Vector2.Zero,
            new Vector2((float)rect.Width / atlas.HorizontalGradient.Width, rect.Height), SpriteEffects.None, 0f);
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

    /// <summary>Flat rounded card: one surface step above the panel it sits on.</summary>
    public void Card(Rectangle rect, Color fill, float radius = 4f) => Round(rect, radius, fill);

    /// <summary>Filled rectangle with rounded corners. Rows never overlap, so translucent fills stay even.</summary>
    public void Round(Rectangle rect, float radius, Color color)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        radius = Math.Clamp(radius, 0f, Math.Min(rect.Width, rect.Height) / 2f);
        const float row = .5f;
        var rows = (int)MathF.Ceiling(radius / row);
        for (var i = 0; i < rows; i++)
        {
            var rise = radius - (i + .5f) * row;
            var inset = radius - MathF.Sqrt(Math.Max(0f, radius * radius - rise * rise));
            Rect(rect.X + inset, rect.Y + i * row, rect.Width - inset * 2, row, color);
            Rect(rect.X + inset, rect.Bottom - (i + 1) * row, rect.Width - inset * 2, row, color);
        }
        Rect(rect.X, rect.Y + rows * row, rect.Width, rect.Height - rows * row * 2, color);
    }

    /// <summary>Border drawn inside a rounded rectangle.</summary>
    public void RoundOutline(Rectangle rect, float radius, Color color, float thickness = 1f)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || !(thickness > 0f)) return;
        radius = Math.Clamp(radius, thickness, Math.Min(rect.Width, rect.Height) / 2f);
        Rect(rect.X + radius, rect.Y, rect.Width - radius * 2, thickness, color);
        Rect(rect.X + radius, rect.Bottom - thickness, rect.Width - radius * 2, thickness, color);
        Rect(rect.X, rect.Y + radius, thickness, rect.Height - radius * 2, color);
        Rect(rect.Right - thickness, rect.Y + radius, thickness, rect.Height - radius * 2, color);
        var turn = radius - thickness / 2;
        var segments = Math.Max(4, (int)radius);
        Arc(new(rect.X + radius, rect.Y + radius), turn, MathF.PI, MathF.PI / 2, color, thickness, segments);
        Arc(new(rect.Right - radius, rect.Y + radius), turn, -MathF.PI / 2, MathF.PI / 2, color, thickness, segments);
        Arc(new(rect.Right - radius, rect.Bottom - radius), turn, 0, MathF.PI / 2, color, thickness, segments);
        Arc(new(rect.X + radius, rect.Bottom - radius), turn, MathF.PI / 2, MathF.PI / 2, color, thickness, segments);
    }

    /// <summary>Section title over a hairline, with an optional count or note at the right.</summary>
    public void SectionRule(float x, float y, float width, string title, string? note = null)
    {
        Text(title, x, y, 14f, Ink.Dim);
        if (note is not null) Right(note, x + width, y, 14f, Ink.Dim);
        Rect(x, y + 21, width, 1, Ink.Line);
    }

    public void Vignette(int width, int height, Color tint) =>
        Batch.Draw(atlas.Texture, new Rectangle(0, 0, width, height), atlas.Vignette, tint);
    // Readout probes read back the strings a frame drew; null outside probes so play pays nothing.
    public List<string>? DrawnStrings;

    public void Text(string value, float x, float y, float size, Color tint)
    {
        Body.Draw(Batch, value, new(x, y), size, tint, RasterScale);
        DrawnStrings?.Add(value.ToString());
        if (TextLog is not null) NoteText(Body, value, x, y, size, tint, false);
    }
    public void Head(string value, float x, float y, float size, Color tint)
    {
        Display.Draw(Batch, value, new(x, y), size, tint, RasterScale);
        DrawnStrings?.Add(value.ToString());
        if (TextLog is not null) NoteText(Display, value, x, y, size, tint, true);
    }
    public void Right(string value, float x, float y, float size, Color tint) => Text(value, x - Body.Measure(value, size), y, size, tint);
    public void Center(string value, Vector2 center, float size, Color tint) => Text(value, center.X - Body.Measure(value, size) / 2, center.Y, size, tint);

    // Span overloads: per-frame readouts can be formatted into a stackalloc buffer and drawn
    // without creating a string each frame.
    public void Text(ReadOnlySpan<char> value, float x, float y, float size, Color tint)
    {
        Body.Draw(Batch, value, new(x, y), size, tint, RasterScale);
        DrawnStrings?.Add(value.ToString());
        if (TextLog is not null) NoteText(Body, value, x, y, size, tint, false);
    }
    public void Head(ReadOnlySpan<char> value, float x, float y, float size, Color tint)
    {
        Display.Draw(Batch, value, new(x, y), size, tint, RasterScale);
        DrawnStrings?.Add(value.ToString());
        if (TextLog is not null) NoteText(Display, value, x, y, size, tint, true);
    }
    public void Right(ReadOnlySpan<char> value, float x, float y, float size, Color tint) => Text(value, x - Body.Measure(value, size), y, size, tint);
    public void Center(ReadOnlySpan<char> value, Vector2 center, float size, Color tint) => Text(value, center.X - Body.Measure(value, size) / 2, center.Y, size, tint);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Batch.Dispose();
        uiBlend.Dispose();
        clipped.Dispose();
        Body.Dispose();
        Display.Dispose();
        atlas.Dispose();
    }
}

/// <summary>
/// Neutral graphite surfaces carry the interface and one amber accent marks what is selected or what to do next.
/// Mint, red and blue report state: good, bad and shields or information. They never decorate.
/// </summary>
internal static class Ink
{
    // Surfaces, darkest to lightest. Panels keep a little of the scene behind them.
    public static readonly Color Background = new(13, 15, 18);
    public static readonly Color Inset = new(17, 20, 23, 248);
    public static readonly Color Panel = new(23, 26, 30, 246);
    public static readonly Color Raised = new(37, 42, 48);
    public static readonly Color Select = new(52, 58, 65);
    public static readonly Color Line = new(43, 48, 55);
    public static readonly Color Border = new(61, 68, 76);
    public static readonly Color BorderBright = new(96, 105, 115);
    public static readonly Color Shadow = new(4, 5, 6, 155);
    public static readonly Color Text = new(238, 236, 230);
    public static readonly Color Dim = new(172, 178, 184);
    public static readonly Color Faint = new(134, 142, 150);

    public static int ColorblindMode { get; private set; }
    public static Color Amber { get; private set; }
    public static Color Mint { get; private set; }
    public static Color Red { get; private set; }
    public static Color Cyan { get; private set; }

    static Ink() => SetColorblindMode(0);

    /// <summary>
    /// 0 default, 1 deuteranopia, 2 protanopia, 3 tritanopia. Out-of-range values fall back to default.
    /// Surfaces and text stay the same, so contrast holds across palettes.
    /// </summary>
    public static void SetColorblindMode(int mode)
    {
        ColorblindMode = mode is < 0 or > 3 ? 0 : mode;
        (Amber, Mint, Red, Cyan) = ColorblindMode switch
        {
            // Separate warning, success and danger with yellow, teal-blue and vermillion.
            1 => (new Color(246, 208, 72), new Color(76, 198, 186), new Color(255, 132, 58), new Color(120, 186, 255)),
            // Brighter warm accents, aqua and sky blue for everything that is not danger.
            2 => (new Color(248, 212, 82), new Color(90, 206, 200), new Color(255, 148, 78), new Color(128, 204, 255)),
            // Avoid blue-yellow confusion with orange, green, pink and teal.
            3 => (new Color(255, 170, 78), new Color(112, 222, 148), new Color(255, 100, 156), new Color(96, 214, 218)),
            _ => (new Color(244, 176, 74), new Color(134, 202, 148), new Color(246, 124, 100), new Color(142, 188, 216))
        };
    }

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

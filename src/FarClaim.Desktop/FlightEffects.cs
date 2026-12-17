using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FlightEffects
{
    private struct Particle
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float? ScanHeading;
        public Color Color;
        public float Life;
        public float Total;
        public float Size;
        public NoticeKind Kind;
    }

    private const int BeamLimit = 100;            // simultaneous beams, the list is sized for it up front
    private const float BeamSeconds = 0.075f;     // s a beam segment stays lit
    private const float Drag = 1.9f;              // 1/s, velocity decay rate of debris in the sector medium
    private const float ExhaustRate = 60f;        // particles/s per engine: one per call at 60 Hz
    private const int ExhaustBurstLimit = 4;      // particles per call, covers frames down to 15 Hz
    private const float EdgeFade = 24f;           // screen px over which effects fade before the safe boundary
    private const float Hemisphere = MathF.PI;    // rad, ejecta spread around the surface normal
    private const float ImpulseShare = 0.908f;    // 1 / mean(1/sqrt(s)) for s uniform in [0.4, 1.4]: keeps mean speed
    private const float Shutter = 0.055f;         // s of motion drawn as each spark's streak
    private const float SparkWhite = 0.6f;        // share of white in a freshly struck spark
    private const int EvictionProbe = 8;          // slots searched for exhaust before evicting something else

    private readonly Particle[] pool = new Particle[2200];
    private int count;
    private int replace;
    public int ActiveParticles => count;
    public int DrawnParticles { get; private set; }
    private readonly Random random = new(71917);
    private readonly List<(Vector2 From, Vector2 To, Color Color, float Left, bool Soft)> beams = new(BeamLimit);
    private const int HitLimit = 24;
    private readonly record struct HitMark(Vector2 Center, float Radius, float Angle, Color Tint, ImpactOutcome Impact,
        float Left, float Duration, bool Player, bool Soft);
    private readonly List<HitMark> hits = new(HitLimit);
    private float frameSeconds;

    public static Color ToolColor(Module? emitter, Color fallback) => emitter switch
    {
        Module.ForkCutter or Module.PrismDriver => Ink.Amber,
        Module.VeinSieve => Ink.Mint,
        Module.HaulBeam or Module.StasisOrb => Ink.ColorblindMode == 0 ? new(90, 190, 255) : Ink.Cyan,
        Module.ShieldLeech => Ink.ColorblindMode == 0 ? new(255, 112, 195) : Procedural.Materials[(int)Material.Relics],
        _ => fallback
    };

    public void Clear() { count = 0; replace = 0; beams.Clear(); hits.Clear(); ClearWreckage(); }

    public void Receive(Signal signal, bool reduced, bool playerHit = false)
    {
        var from = new Vector2(signal.From.X, signal.From.Y);
        var to = new Vector2(signal.To.X, signal.To.Y);
        var tint = Procedural.Banners[(int)signal.Banner];
        var material = Procedural.Materials[(int)signal.Material];
        switch (signal.Kind)
        {
            case NoticeKind.Beam:
                if (beams.Count < BeamLimit) beams.Add((from, to, ToolColor(signal.Emitter, material), BeamSeconds, reduced));
                // Ablated material leaves the face the beam strikes, back toward the emitter.
                Burst(to, material, reduced ? 1 : 3, 58, 0.35f, 4, NoticeKind.Beam, from - to, Hemisphere);
                break;
            case NoticeKind.Hit:
                ReceiveHit(signal.Impact, from, to, tint, reduced, playerHit);
                break;
            case NoticeKind.Break:
                Burst(from, material, reduced ? 3 : 10, 93, 0.42f, 2.4f, NoticeKind.Break, Vector2.Zero, MathF.Tau);
                if (!reduced) Add(from, Vector2.Zero, material, 0.15f, 32, NoticeKind.Break);
                break;
            case NoticeKind.Collect:
                Burst(to, material, reduced ? 3 : 7, 37, 0.27f, 4, NoticeKind.Collect, Vector2.Zero, MathF.Tau);
                break;
            case NoticeKind.Scan:
                Add(from, Vector2.Zero, tint, 0.85f, to.X, NoticeKind.Scan, scanHeading: signal.ScanHeading);
                break;
            case NoticeKind.Claim:
                Add(from, Vector2.Zero, tint, 0.7f, 210, NoticeKind.Scan);
                break;
        }
    }

    private void ReceiveHit(ImpactOutcome outcome, Vector2 from, Vector2 center, Color tint, bool reduced, bool player)
    {
        var normal = from - center;
        var shield = outcome is ImpactOutcome.Shield or ImpactOutcome.ShieldBreak;
        var scrape = outcome == ImpactOutcome.Scrape;
        var color = shield ? Ink.Cyan : Ink.Mix(tint, Ink.Amber, .42f);
        var sparks = scrape ? 5 : shield ? 7 : 10;
        Burst(from, color, reduced ? Math.Min(2, sparks) : sparks, scrape ? 74 : shield ? 63 : 113,
            scrape ? .21f : shield ? .27f : .46f, shield || scrape ? 4 : 6, NoticeKind.Hit, normal, Hemisphere);

        if (hits.Count >= HitLimit - (player ? 0 : 5))
        {
            if (!player) return;
            var other = hits.FindIndex(hit => !hit.Player);
            hits.RemoveAt(other >= 0 ? other : 0);
        }
        var length = Math.Clamp(normal.Length(), 8, 46);
        var angle = normal.LengthSquared() > 1 ? MathF.Atan2(normal.Y, normal.X) : -.75f;
        var life = scrape ? .21f : shield ? .25f : .32f;
        hits.Add(new(center, length, angle, color, outcome, life, life, player, reduced));
    }

    public void Exhaust(Vector2 at, Vector2 heading, Color tint, float power)
    {
        if (!(power > 0f)) power = 0f; // also maps NaN to idle
        // Emission is a rate, not a per-call count: the expected number this frame is rounded stochastically so the
        // long-run density is the same at any frame rate.
        var emit = Math.Min(ExhaustBurstLimit, (int)(ExhaustRate * frameSeconds + random.NextSingle()));
        var reverse = MathF.Atan2(heading.Y, heading.X) + MathF.PI;
        for (var i = 0; i < emit; i++)
        {
            var angle = reverse + (random.NextSingle() - 0.5f) * 0.45f;
            var velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (40 + 95 * power);
            var life = 0.25f + random.NextSingle() * 0.26f;
            var age = frameSeconds * i / emit; // spread a multi-particle frame along the trail
            Add(at + velocity * age, velocity, tint, life, 3 + power * 3, NoticeKind.Shot, age);
        }
    }

    private void Burst(Vector2 from, Color tint, int howMany, float speed, float life, float size, NoticeKind kind,
        Vector2 normal, float arc)
    {
        var facing = 0f;
        var spread = MathF.Tau;
        var span = normal.LengthSquared();
        if (span > 1e-6f && float.IsFinite(span))
        {
            facing = MathF.Atan2(normal.Y, normal.X);
            spread = arc;
        }
        for (var i = 0; i < howMany; i++)
        {
            var angle = facing + (random.NextSingle() - 0.5f) * spread;
            var push = .2f + random.NextSingle();
            var span01 = 0.4f + random.NextSingle();
            var mass = 0.4f + random.NextSingle();
            // Fragments share one impulse: the light ones leave fastest.
            var velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (speed * push * ImpulseShare / MathF.Sqrt(mass));
            Add(from, velocity, tint, life * span01, size * mass, kind);
        }
    }

    private void Add(Vector2 point, Vector2 velocity, Color color, float lifetime, float size, NoticeKind kind, float age = 0f, float? scanHeading = null)
    {
        if (!(lifetime > age) || !float.IsFinite(lifetime) || !float.IsFinite(size)) return;
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y)) return;
        int index;
        if (count < pool.Length) index = count++;
        else
        {
            if (kind == NoticeKind.Shot) return;
            // Pool full: exhaust is the least informative thing on screen, so it goes first.
            index = replace;
            for (var probe = 0; probe < EvictionProbe; probe++)
            {
                var candidate = (replace + probe) % pool.Length;
                if (pool[candidate].Kind != NoticeKind.Shot) continue;
                index = candidate;
                break;
            }
            replace = (index + 1) % pool.Length;
        }
        pool[index] = new() { Position = point, Velocity = velocity, Color = color, Life = lifetime - age, Total = lifetime,
            Size = size, Kind = kind, ScanHeading = scanHeading };
    }

    public void Update(float dt)
    {
        if (!(dt > 0f) || float.IsInfinity(dt))
        {
            frameSeconds = 0f;
            return;
        }
        frameSeconds = dt;
        UpdateWreckage(dt);
        var keep = MathF.Exp(-Drag * dt);
        var glide = (1f - keep) / Drag; // exact integral of the decaying velocity over dt
        for (var i = count - 1; i >= 0; i--)
        {
            ref var item = ref pool[i];
            item.Life -= dt;
            if (item.Life <= 0)
            {
                item = pool[--count];
                continue;
            }
            item.Position += item.Velocity * glide;
            item.Velocity *= keep;
        }
        for (var i = beams.Count - 1; i >= 0; i--)
        {
            var item = beams[i];
            item.Left -= dt;
            if (item.Left <= 0) beams.RemoveAt(i);
            else beams[i] = item;
        }
        for (var i = hits.Count - 1; i >= 0; i--)
        {
            var mark = hits[i];
            var left = mark.Left - dt;
            if (left <= 0) hits.RemoveAt(i);
            else hits[i] = mark with { Left = left };
        }
    }

    public bool HasEmissiveSources => beams.Count != 0 || hits.Count != 0;

    public void DrawEmission(Drawing draw, Matrix projection, Rectangle safe)
    {
        foreach (var beam in beams)
        {
            if (beam.Soft || !safe.Contains(Vector2.Transform(beam.To, projection).ToPoint())) continue;
            draw.Glow(beam.To, 26, Ink.Alpha(beam.Color, 115));
        }
        foreach (var hit in hits)
        {
            if (hit.Soft || !hit.Player || hit.Impact is ImpactOutcome.Scrape or ImpactOutcome.None ||
                !safe.Contains(Vector2.Transform(hit.Center, projection).ToPoint())) continue;
            draw.Glow(hit.Center, hit.Radius * 1.8f, Ink.Alpha(hit.Tint, (int)(84 * hit.Left / hit.Duration)));
        }
    }

    public void Draw(Drawing draw, Matrix projection, Rectangle safe, bool sparse)
    {
        var zoom = projection.M11;
        // 1 well inside the safe region, falling to 0 where the effect's extent would touch its edge.
        float Reveal(Vector2 point, float radius)
        {
            var screen = Vector2.Transform(point, projection);
            var margin = radius * zoom;
            var room = Math.Min(Math.Min(screen.X - margin - safe.Left, safe.Right - screen.X - margin),
                Math.Min(screen.Y - margin - safe.Top, safe.Bottom - screen.Y - margin));
            return room >= EdgeFade ? 1f : room > 0f ? room / EdgeFade : 0f; // NaN fails both tests
        }

        foreach (var beam in beams)
        {
            var reveal = Math.Min(Reveal(beam.From, 12), Reveal(beam.To, 25));
            if (reveal <= 0f) continue;
            // Selective bloom stack: wide soft wings, mid halo, hot core, white incandescence and emitter spill.
            draw.Line(beam.From, beam.To, Ink.Alpha(beam.Color, (int)((beam.Soft ? 168 : 220) * reveal)), 3);
            if (beam.Soft) continue;
            draw.Line(beam.From, beam.To, Ink.Alpha(beam.Color, (int)(24 * reveal)), 22);
            draw.Line(beam.From, beam.To, Ink.Alpha(beam.Color, (int)(48 * reveal)), 13);
            draw.AaLine(beam.From, beam.To, Ink.Alpha(Color.White, (int)(140 * reveal)), 1);
            draw.Bloom(beam.From, 34, Ink.Alpha(beam.Color, (int)(110 * reveal)), .85f);
            draw.Bloom(beam.To, 62, Ink.Alpha(Ink.Mix(beam.Color, Color.White, .25f), (int)(165 * reveal)), 1f);
        }
        foreach (var mark in hits)
        {
            if (sparse && !mark.Player) continue;
            var radius = mark.Radius + (mark.Impact == ImpactOutcome.ShieldBreak ? 6 : 3);
            var reveal = Reveal(mark.Center, radius + 9);
            if (reveal <= 0f) continue;
            var fade = mark.Left / mark.Duration;
            var color = Ink.Alpha(mark.Tint, (int)(215 * reveal * fade));
            if (mark.Impact is ImpactOutcome.Shield or ImpactOutcome.ShieldBreak)
            {
                var spread = mark.Impact == ImpactOutcome.ShieldBreak ? 1.48f : .72f;
                if (mark.Impact == ImpactOutcome.ShieldBreak)
                {
                    // Shield-break arcs carry the bloom budget: a wide broken halo plus a hot inner fracture arc.
                    draw.Arc(mark.Center, radius + 8, mark.Angle - spread, spread * 2, Ink.Fade(color, .32f), 6.5f, 22);
                    if (!mark.Soft) draw.Bloom(mark.Center, radius * 2.6f, Ink.Alpha(mark.Tint, (int)(190 * reveal * fade)), 1.15f);
                    draw.AaArc(mark.Center, radius, mark.Angle - spread, spread * 2, color, 2.8f, 18);
                    draw.AaArc(mark.Center, radius + 5, mark.Angle - .56f, 1.12f, Ink.Mix(color, Color.White, .25f), 2.2f, 14);
                }
                else draw.AaArc(mark.Center, radius, mark.Angle - spread, spread * 2, color, 2.6f, 17);
            }
            else
            {
                var outwards = new Vector2(MathF.Cos(mark.Angle), MathF.Sin(mark.Angle));
                var across = new Vector2(-outwards.Y, outwards.X);
                var contact = mark.Center + outwards * mark.Radius;
                if (mark.Impact == ImpactOutcome.Scrape)
                    draw.AaLine(contact - across * 7, contact + across * 7, color, 1.8f);
                else
                {
                    var vertex = contact + outwards * 4;
                    draw.AaLine(contact - across * 7 - outwards * 3, vertex, color, 2.4f);
                    draw.AaLine(vertex, contact + across * 7 - outwards * 3, color, 2.4f);
                }
            }
        }
        var shown = 0;
        DrawnParticles = 0;
        for (var i = count - 1; i >= 0; i--)
        {
            ref readonly var item = ref pool[i];
            var ring = item.Kind == NoticeKind.Scan;
            if (sparse && (item.Kind == NoticeKind.Shot || item.Size >= 26 && !ring)) continue;
            var reveal = Reveal(item.Position, ring ? item.Size + 16 : item.Size + 18);
            if (reveal <= 0f) continue;
            if (sparse && shown++ >= 46) break;
            DrawnParticles++;
            var fraction = item.Total > 0f ? Math.Clamp(item.Life / item.Total, 0f, 1f) : 0f;
            var alpha = (int)(fraction * reveal * (item.Kind == NoticeKind.Shot ? 80 : 155));
            if (ring && item.ScanHeading is { } heading)
            {
                var radius = item.Size * (1 - fraction) + 14;
                var start = heading - Campaign.ScanHalfAngle;
                draw.Arc(item.Position, radius, start, 2 * Campaign.ScanHalfAngle, Ink.Alpha(item.Color, alpha), 2, 32);
                for (int side = -1; side <= 1; side += 2)
                {
                    var angle = heading + side * Campaign.ScanHalfAngle;
                    var end = item.Position + radius * new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    draw.Line(item.Position, end, Ink.Alpha(item.Color, alpha / 2), 1);
                }
            }
            else if (ring)
                draw.Circle(item.Position, item.Size * (1 - fraction) + 14, Ink.Alpha(item.Color, alpha), 2, 48);
            else if (item.Size >= 26)
                draw.Bloom(item.Position, item.Size * (1.35f - fraction * 0.35f), Ink.Alpha(item.Color, alpha), .9f);
            else
            {
                // Struck sparks are incandescent: white-hot when new, cooling to the material's own colour.
                var heat = item.Kind == NoticeKind.Shot ? 0f : fraction * fraction * SparkWhite;
                var color = Ink.Alpha(heat > 0f ? Color.Lerp(item.Color, Color.White, heat) : item.Color, alpha);
                draw.Line(item.Position, item.Position - item.Velocity * Shutter, color, Math.Min(3, item.Size * fraction));
                if (item.Size > 4)
                {
                    // Layered engine-plume bloom, still budgeted to the existing shot particles.
                    draw.Glow(item.Position, item.Size * 5.2f, Ink.Fade(color, 0.32f));
                    draw.Glow(item.Position, item.Size * 2.8f, Ink.Fade(color, 0.58f));
                }
                else if (item.Size > 2.5f)
                    draw.Glow(item.Position, item.Size * 3, Ink.Alpha(color, color.A / 2));
            }
        }
    }

    // Projection-aware reveal shared by the public world-space helpers below.
    private static float RevealProjected(Vector2 point, Matrix projection, Rectangle safe, float radius, float zoom)
    {
        var screen = Vector2.Transform(point, projection);
        var margin = radius * zoom;
        var room = Math.Min(Math.Min(screen.X - margin - safe.Left, safe.Right - screen.X - margin),
            Math.Min(screen.Y - margin - safe.Top, safe.Bottom - screen.Y - margin));
        return room >= EdgeFade ? 1f : room > 0f ? room / EdgeFade : 0f; // NaN fails both tests
    }

    /// <summary>
    /// Draws a blackbody (1800 K -> 400 K) ember gradient along one cut face. Pass 0..1 heat values;
    /// heat cools across the span, and the wide underlay plus hot-point bloom are skipped when reduced.
    /// </summary>
    public void DrawRockEmberScars(Drawing draw, Vector2 a, Vector2 b, float heatFrom, float heatTo, float width = 1f, bool reduced = false) =>
        DrawEmberSpan(draw, a, b, heatFrom, heatTo, width, 1f, reduced);

    /// <summary>Draws a polyline of cut-face scars whose heat cools from the first vertex toward the last.</summary>
    public void DrawRockEmberScars(Drawing draw, ReadOnlySpan<Vector2> points, float heat, float width = 1f, bool reduced = false)
    {
        if (points.Length < 2) return;
        var total = points.Length - 1;
        for (var i = 1; i < points.Length; i++)
        {
            var t0 = (i - 1) / (float)total;
            var t1 = i / (float)total;
            DrawEmberSpan(draw, points[i - 1], points[i], heat * (1f - .72f * t0), heat * (1f - .72f * t1), width, 1f, reduced);
        }
    }

    /// <summary>World-space ember scars with edge-safe reveal computed from <paramref name="projection"/>.</summary>
    public void DrawRockEmberScars(Drawing draw, Matrix projection, Rectangle safe, ReadOnlySpan<Vector2> points, float heat, float width = 1f, bool reduced = false)
    {
        if (points.Length < 2) return;
        var zoom = projection.M11;
        var total = points.Length - 1;
        for (var i = 1; i < points.Length; i++)
        {
            var midpoint = (points[i - 1] + points[i]) * .5f;
            var reveal = RevealProjected(midpoint, projection, safe, 14, zoom);
            if (reveal <= 0f) continue;
            var t0 = (i - 1) / (float)total;
            var t1 = i / (float)total;
            DrawEmberSpan(draw, points[i - 1], points[i], heat * (1f - .72f * t0), heat * (1f - .72f * t1), width, reveal, reduced);
        }
    }

    private static void DrawEmberSpan(Drawing draw, Vector2 a, Vector2 b, float heatA, float heatB, float width, float opacity, bool reduced)
    {
        if (!(opacity > 0f) || !float.IsFinite(opacity)) return;
        if (!float.IsFinite(heatA)) heatA = 0f;
        if (!float.IsFinite(heatB)) heatB = heatA;
        heatA = Math.Clamp(heatA, 0f, 1f);
        heatB = Math.Clamp(heatB, 0f, 1f);
        if (!(width > 0f) || !float.IsFinite(width)) width = 1f;
        draw.EmberScar(a, b, heatA, heatB, width, opacity, reduced ? 3 : 8);
        if (reduced || opacity < .15f) return;
        var hot = Vector2.Lerp(a, b, .16f);
        var color = Drawing.Blackbody(400f + 1400f * MathF.Max(heatA, heatB));
        draw.Bloom(hot, MathF.Max(14f, width * 15f), Ink.Alpha(color, (int)Math.Clamp(170f * opacity, 0f, 255f)),
            .55f + .35f * MathF.Max(heatA, heatB));
    }

    /// <summary>
    /// Core-resonance fault-line preview: a pulsing seismograph trace running along supplied grid-cell points,
    /// with per-cell target rings and a compact oscilloscope glyph. <paramref name="pulse"/> is any increasing phase.
    /// </summary>
    public void DrawFaultTelegraph(Drawing draw, ReadOnlySpan<Vector2> points, float pulse, bool reduced = false) =>
        DrawFaultTelegraph(draw, points, pulse, reduced, 1f);

    /// <summary>World-space fault telegraph with edge-safe reveal from <paramref name="projection"/>.</summary>
    public void DrawFaultTelegraph(Drawing draw, Matrix projection, Rectangle safe, ReadOnlySpan<Vector2> points, float pulse, bool reduced = false)
    {
        if (points.Length == 0) return;
        var zoom = projection.M11;
        var reveal = 1f;
        for (var i = 0; i < points.Length; i++)
            reveal = Math.Min(reveal, RevealProjected(points[i], projection, safe, 22, zoom));
        if (reveal <= 0f) return;
        DrawFaultTelegraph(draw, points, pulse, reduced, reveal);
    }

    private void DrawFaultTelegraph(Drawing draw, ReadOnlySpan<Vector2> points, float pulse, bool reduced, float opacity)
    {
        if (points.Length == 0 || !(opacity > 0f) || !float.IsFinite(opacity)) return;
        var phase = float.IsFinite(pulse) ? pulse - MathF.Floor(pulse) : .5f;
        if (reduced) phase = .5f;
        var tint = Ink.Mix(Ink.Amber, Ink.Red, .32f);
        var seismic = Ink.Mix(Ink.Cyan, Ink.Mint, .28f);

        // Cell spacing sets every gauge radius so the telegraph fits any grid pitch or zoom.
        var unit = 8f;
        if (points.Length > 1)
        {
            var best = float.MaxValue;
            for (var i = 1; i < points.Length; i++)
            {
                var gap = Vector2.Distance(points[i - 1], points[i]);
                if (gap > 1e-4f && gap < best) best = gap;
            }
            if (best < float.MaxValue && float.IsFinite(best)) unit = Math.Clamp(best, 2f, 24f);
        }
        var count = Math.Min(points.Length, 64);

        // Crack spine: bloomed fault segments with a white-hot core and a pulsing seismograph trace.
        if (count > 1)
        {
            for (var i = 1; i < count; i++)
            {
                var a = points[i - 1];
                var b = points[i];
                var pulseWave = reduced ? 1f : .78f + .22f * MathF.Sin((phase + i * .13f) * MathF.Tau);
                var alpha = (int)Math.Clamp(205f * opacity * pulseWave, 0f, 255f);
                draw.BloomLine(a, b, Ink.Alpha(tint, alpha), 2.1f, 5.5f, .9f);
                draw.AaLine(a, b, Ink.Alpha(Color.White, (int)(alpha * .45f)), .9f);
            }
            Span<Vector2> wave = stackalloc Vector2[(count - 1) * 4 + 1];
            var cursor = 0;
            for (var i = 1; i < count; i++)
            {
                var a = points[i - 1];
                var b = points[i];
                var span = b - a;
                var len = span.Length();
                var normal = len > 1e-4f ? new Vector2(-span.Y / len, span.X / len) : new Vector2(0, 1);
                var amplitude = MathF.Min(unit * .42f, len * .16f);
                for (var step = i == 1 ? 0 : 1; step <= 4; step++)
                {
                    var t = step / 4f;
                    var along = (i - 1 + t) / (count - 1f);
                    var envelope = MathF.Abs(MathF.Sin(along * MathF.PI));
                    var oscillation = MathF.Sin((along * 9.5f + phase * 2.1f) * MathF.Tau) * amplitude * (.35f + .65f * envelope);
                    wave[cursor++] = Vector2.Lerp(a, b, t) + normal * oscillation;
                }
            }
            if (cursor > 1) draw.AaPolyline(wave[..cursor], Ink.Alpha(seismic, (int)Math.Clamp(120f * opacity, 0f, 255f)), 1.1f);
        }

        // Per-cell survey brackets/rings.
        for (var i = 0; i < count; i++)
        {
            var p = points[i];
            var ringScale = reduced ? .60f : .34f + .58f * phase;
            var pulseAlpha = 1f;
            if (!reduced) pulseAlpha = .64f + .36f * MathF.Sin((phase + i * .08f) * MathF.Tau);
            draw.AaCircle(p, unit * (.42f + .42f * ringScale), Ink.Alpha(tint, (int)Math.Clamp(200f * opacity * pulseAlpha, 0f, 255f)), 1.4f, 18);
            draw.AaCircle(p, unit * .23f, Ink.Alpha(tint, (int)Math.Clamp(130f * opacity, 0f, 255f)), 1.1f, 12);
            draw.Line(p - new Vector2(unit * .52f, 0), p + new Vector2(unit * .52f, 0), Ink.Alpha(tint, (int)Math.Clamp(92f * opacity, 0f, 255f)), 1f);
            draw.Line(p - new Vector2(0, unit * .52f), p + new Vector2(0, unit * .52f), Ink.Alpha(tint, (int)Math.Clamp(92f * opacity, 0f, 255f)), 1f);
            draw.Bloom(p, unit * 1.9f, Ink.Alpha(Ink.Mix(tint, Color.White, .2f),
                (int)Math.Clamp(120f * opacity * pulseAlpha, 0f, 255f)), reduced ? .65f : .8f);
        }

        // Compact oscilloscope glyph offset from the fault midpoint.
        var anchor = points[count / 2];
        var axis = new Vector2(1, 0);
        if (count > 1)
        {
            var delta = points[count - 1] - points[0];
            if (delta.LengthSquared() > 1e-4f) axis = Vector2.Normalize(delta);
        }
        var perpendicular = new Vector2(-axis.Y, axis.X);
        var scopeCenter = anchor - perpendicular * unit * 1.9f;
        var halfWidth = MathF.Min(unit * 5.4f, 120f);
        var scopeAmp = MathF.Min(unit * .55f, 14f);
        Span<Vector2> scope = stackalloc Vector2[25];
        for (var i = 0; i < scope.Length; i++)
        {
            var t = i / (scope.Length - 1f);
            var local = (t - .5f) * 2f;
            var envelope = MathF.Exp(-local * local * 2.4f);
            var value = MathF.Sin((t * 6.5f + phase * 1.35f) * MathF.Tau) * envelope;
            scope[i] = scopeCenter + axis * (local * halfWidth) + perpendicular * (value * scopeAmp);
        }
        draw.AaPolyline(scope, Ink.Alpha(seismic, (int)Math.Clamp(170f * opacity, 0f, 255f)), 1.2f);
        draw.Line(scopeCenter - axis * halfWidth, scopeCenter + axis * halfWidth, Ink.Alpha(seismic, (int)Math.Clamp(50f * opacity, 0f, 255f)), 1f);
    }

    // Alias matching the plan's wording so either caller name resolves.
    public void DrawCoreFaultTelegraph(Drawing draw, ReadOnlySpan<Vector2> points, float pulse, bool reduced = false) =>
        DrawFaultTelegraph(draw, points, pulse, reduced);

    public void DrawCoreFaultTelegraph(Drawing draw, Matrix projection, Rectangle safe, ReadOnlySpan<Vector2> points, float pulse, bool reduced = false) =>
        DrawFaultTelegraph(draw, projection, safe, points, pulse, reduced);

    /// <summary>Selective bloom beacon for relay nodes, lane gates and other high-energy emitters.</summary>
    public void DrawRelayBeacon(Drawing draw, Vector2 point, float size, Color tint, float pulse = .5f, bool reduced = false) =>
        DrawBeacon(draw, point, size, tint, 1f, pulse, reduced);

    /// <summary>World-space relay beacon with edge-safe reveal from <paramref name="projection"/>.</summary>
    public void DrawRelayBeacon(Drawing draw, Matrix projection, Rectangle safe, Vector2 point, float size, Color tint, float pulse = .5f, bool reduced = false)
    {
        var reveal = RevealProjected(point, projection, safe, size * 2f, projection.M11);
        if (reveal <= 0f) return;
        DrawBeacon(draw, point, size, tint, reveal, pulse, reduced);
    }

    private static void DrawBeacon(Drawing draw, Vector2 point, float size, Color tint, float opacity, float pulse, bool reduced)
    {
        if (!(size > 0f) || !float.IsFinite(size)) size = 12f;
        var phase = float.IsFinite(pulse) ? pulse - MathF.Floor(pulse) : .5f;
        if (reduced) phase = .5f;
        var sparkle = reduced ? 1f : .75f + .25f * MathF.Sin(phase * MathF.Tau);
        var alpha = Math.Clamp(opacity, 0f, 1f);
        draw.Bloom(point, size * 2.2f, Ink.Alpha(tint, (int)Math.Clamp(150f * sparkle * alpha, 0f, 255f)), 1.05f);
        draw.Glow(point, size * .9f, Ink.Alpha(Ink.Mix(tint, Color.White, .55f), (int)Math.Clamp(210f * sparkle * alpha, 0f, 255f)));
        draw.AaLine(point - new Vector2(size * .8f, 0), point + new Vector2(size * .8f, 0),
            Ink.Alpha(tint, (int)Math.Clamp(175f * alpha, 0f, 255f)), 1.3f);
        draw.AaLine(point - new Vector2(0, size * .8f), point + new Vector2(0, size * .8f),
            Ink.Alpha(tint, (int)Math.Clamp(175f * alpha, 0f, 255f)), 1.3f);
        draw.AaCircle(point, size * .28f, Ink.Alpha(Ink.Mix(tint, Color.White, .35f), (int)Math.Clamp(220f * alpha, 0f, 255f)), 1.4f, 12);
        if (!reduced)
        {
            var ring = size * (.9f + 1.4f * phase);
            draw.AaCircle(point, ring, Ink.Alpha(tint, (int)Math.Clamp(150f * (1f - phase) * alpha, 0f, 255f)), 1.2f, 20);
        }
        else draw.AaCircle(point, size * 1.1f, Ink.Alpha(tint, (int)Math.Clamp(120f * alpha, 0f, 255f)), 1f, 20);
    }
}

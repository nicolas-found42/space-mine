using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed class FlightEffects
{
    private struct Particle
    {
        public Vector2 Position;
        public Vector2 Velocity;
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
    private readonly List<(Vector2 From, Vector2 To, Color Color, float Left)> beams = new(BeamLimit);
    private const int HitLimit = 24;
    private readonly record struct HitMark(Vector2 Center, float Radius, float Angle, Color Tint, ImpactOutcome Impact,
        float Left, float Duration, bool Player);
    private readonly List<HitMark> hits = new(HitLimit);
    private float frameSeconds;

    public static Color ToolColor(Module? emitter, Color fallback) => emitter switch
    {
        Module.ForkCutter or Module.PrismDriver => Ink.Amber,
        Module.VeinSieve => Ink.Mint,
        Module.HaulBeam or Module.StasisOrb => new Color(90, 190, 255),
        Module.ShieldLeech => new Color(255, 112, 195),
        _ => fallback
    };

    public void Clear() { count = 0; replace = 0; beams.Clear(); hits.Clear(); }

    public void Receive(Signal signal, bool reduced, bool playerHit = false)
    {
        var from = new Vector2(signal.From.X, signal.From.Y);
        var to = new Vector2(signal.To.X, signal.To.Y);
        var tint = Procedural.Banners[(int)signal.Banner];
        var material = Procedural.Materials[(int)signal.Material];
        switch (signal.Kind)
        {
            case NoticeKind.Beam:
                if (beams.Count < BeamLimit) beams.Add((from, to, ToolColor(signal.Emitter, material), BeamSeconds));
                // Ablated material leaves the face the beam strikes, back toward the emitter.
                Burst(to, material, reduced ? 1 : 3, 58, 0.35f, 4, NoticeKind.Beam, from - to, Hemisphere);
                break;
            case NoticeKind.Hit:
                ReceiveHit(signal.Impact, from, to, tint, reduced, playerHit);
                break;
            case NoticeKind.Break:
                Burst(from, material, reduced ? 3 : 10, 93, 0.42f, 2.4f, NoticeKind.Break, Vector2.Zero, MathF.Tau);
                Add(from, Vector2.Zero, material, 0.15f, 32, NoticeKind.Break);
                break;
            case NoticeKind.Collect:
                Burst(to, material, 7, 37, 0.27f, 4, NoticeKind.Collect, Vector2.Zero, MathF.Tau);
                break;
            case NoticeKind.Scan:
                Add(from, Vector2.Zero, tint, 0.85f, to.X, NoticeKind.Scan);
                break;
            case NoticeKind.Claim:
                Add(from, Vector2.Zero, tint, 0.7f, 210, NoticeKind.Scan);
                break;
        }
    }

    private void ReceiveHit(ImpactOutcome outcome, Vector2 from, Vector2 center, Color tint, bool reduced, bool player)
    {
        var normal = from - center;
        if (outcome == ImpactOutcome.Scrape)
        {
            Burst(from, new(226, 179, 130), reduced ? 2 : 5, 74, .21f, 4, NoticeKind.Hit, normal, Hemisphere);
            return;
        }

        var shield = outcome is ImpactOutcome.Shield or ImpactOutcome.ShieldBreak;
        var color = shield ? new Color(115, 211, 246) : Ink.Mix(tint, new Color(255, 173, 94), .42f);
        Burst(from, color, reduced ? 3 : shield ? 7 : 10, shield ? 63 : 113, shield ? .27f : .46f,
            shield ? 4 : 6, NoticeKind.Hit, normal, Hemisphere);

        if (hits.Count >= HitLimit - (player ? 0 : 5))
        {
            if (!player) return;
            var other = hits.FindIndex(hit => !hit.Player);
            hits.RemoveAt(other >= 0 ? other : 0);
        }
        var length = Math.Clamp(normal.Length(), 8, 46);
        var angle = normal.LengthSquared() > 1 ? MathF.Atan2(normal.Y, normal.X) : -.75f;
        var life = reduced ? .13f : shield ? .25f : .32f;
        hits.Add(new(center, length, angle, color, outcome, life, life, player));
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

    private void Add(Vector2 point, Vector2 velocity, Color color, float lifetime, float size, NoticeKind kind, float age = 0f)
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
            Size = size, Kind = kind };
    }

    public void Update(float dt)
    {
        if (!(dt > 0f) || float.IsInfinity(dt))
        {
            frameSeconds = 0f;
            return;
        }
        frameSeconds = dt;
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
            draw.Line(beam.From, beam.To, Ink.Alpha(beam.Color, (int)(35 * reveal)), 13);
            draw.Line(beam.From, beam.To, Ink.Alpha(beam.Color, (int)(215 * reveal)), 2.5f);
            draw.Line(beam.From, beam.To, Ink.Alpha(Color.White, (int)(132 * reveal)), 1);
            draw.Glow(beam.To, 45, Ink.Alpha(beam.Color, (int)(65 * reveal)));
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
                draw.Arc(mark.Center, radius, mark.Angle - spread, spread * 2, color, 2.5f, 15);
                if (mark.Impact == ImpactOutcome.ShieldBreak)
                    draw.Arc(mark.Center, radius + 5, mark.Angle - .56f, 1.12f, color, 2f, 12);
            }
            else
            {
                var outwards = new Vector2(MathF.Cos(mark.Angle), MathF.Sin(mark.Angle));
                var across = new Vector2(-outwards.Y, outwards.X);
                var contact = mark.Center + outwards * mark.Radius;
                draw.Line(contact - across * 6 - outwards * 2, contact + across * 6 + outwards * 2, color, 2.2f);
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
            if (ring)
                draw.Circle(item.Position, item.Size * (1 - fraction) + 14, Ink.Alpha(item.Color, alpha), 2, 48);
            else if (item.Size >= 26)
                draw.Glow(item.Position, item.Size * (1.35f - fraction * 0.35f), Ink.Alpha(item.Color, alpha));
            else
            {
                // Struck sparks are incandescent: white-hot when new, cooling to the material's own colour.
                var heat = item.Kind == NoticeKind.Shot ? 0f : fraction * fraction * SparkWhite;
                var color = Ink.Alpha(heat > 0f ? Color.Lerp(item.Color, Color.White, heat) : item.Color, alpha);
                draw.Line(item.Position, item.Position - item.Velocity * Shutter, color, Math.Min(3, item.Size * fraction));
                if (item.Size > 4) draw.Glow(item.Position, item.Size * 3, Ink.Alpha(color, color.A / 2));
            }
        }
    }
}

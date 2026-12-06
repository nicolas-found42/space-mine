// FlightEffects.cs: cosmetic particles, beams and synthesized cues. Nothing here feeds game state.
// Was shallow: drag was explicit Euler (frame-rate dependent, reverses above dt 0.53 s); exhaust density rose with frame
// rate; bursts were isotropic with unrelated size and speed; effects popped at the HUD boundary; a full pool was
// overwritten at an index that grew without bound; cues were a linear chirp plus white noise with a length-relative attack.
// Now: v *= exp(-Drag dt) with the exact position integral x += v (1 - exp(-Drag dt)) / Drag. Exhaust emits
// ExhaustRate * dt particles per call (stochastic rounding, staggered inside the frame). Hit and beam ejecta leave in the
// hemisphere facing away from the struck surface; fragments share impulse, speed ~ 1/sqrt(size). Sparks start white-hot
// and cool to their tint. Everything fades over EdgeFade px before the safe boundary instead of popping.
// Cues: exponential glide f = pitch * end^t; the 1.5x partial is damped 1.5x faster than the fundamental (damping
// proportional to frequency); noise runs through a one-pole low-pass whose cutoff falls from NoiseOpen toward 4x pitch
// (high frequencies die first); fixed 4 ms raised-cosine attack; TPDF dither. Repeats swallowed by the cooldown are
// counted and make the next play up to CrowdGain louder; each play is detuned by a hash of its serial.
// Constants: Drag 1.9 /s (the old coefficient); ExhaustRate 60 /s (one per call at 60 Hz, the old look); EdgeFade 24 px;
// BeamLimit 100 (old cap, now preallocated); Attack 4 ms; NoiseOpen 9 kHz; CrowdGain 0.35; Detune +-0.03 octave.
// Behaviour changes: particle and cue output differ sample-for-sample from before (same seeds, new draw order); exhaust
// count no longer rises with frame rate; ejecta are directional; a full pool evicts exhaust first; a cue whose clock
// runs backwards plays instead of staying muted; replayed cues vary slightly in pitch and level.
// Left out (needs other files): real thrust for exhaust (only speed is passed in), stereo pan and distance falloff
// (Play receives no position), and frame-rate independent gating of AI exhaust (the caller decides when to call).
using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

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
    private readonly Random random = new(71917);
    private readonly List<(Vector2 From, Vector2 To, Color Color, float Left)> beams = new(BeamLimit);
    private const int HitLimit = 24;
    private readonly record struct HitMark(Vector2 Center, float Radius, float Angle, Color Tint, ImpactOutcome Impact,
        float Left, float Duration, bool Player);
    private readonly List<HitMark> hits = new(HitLimit);
    private float frameSeconds;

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
                if (beams.Count < BeamLimit) beams.Add((from, to, material, BeamSeconds));
                // Ablated material leaves the face the beam strikes, back toward the emitter.
                Burst(to, material, reduced ? 1 : 3, 58, 0.35f, 4, NoticeKind.Beam, from - to, Hemisphere);
                break;
            case NoticeKind.Hit:
                ReceiveHit(signal.Impact, from, to, tint, reduced, playerHit);
                break;
            case NoticeKind.Break:
                Burst(from, material, reduced ? 8 : 30, 150, 0.8f, 5, NoticeKind.Break, Vector2.Zero, MathF.Tau);
                Add(from, Vector2.Zero, material, 0.36f, 100, NoticeKind.Break);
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
        for (var i = count - 1; i >= 0; i--)
        {
            ref readonly var item = ref pool[i];
            var ring = item.Kind == NoticeKind.Scan;
            if (sparse && (item.Kind == NoticeKind.Shot || item.Size >= 26 && !ring)) continue;
            var reveal = Reveal(item.Position, ring ? item.Size + 16 : item.Size + 18);
            if (reveal <= 0f) continue;
            if (sparse && shown++ >= 46) break;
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

internal sealed class FlightAudio : IDisposable
{
    private const int MaxCueSeconds = 4;           // s, upper bound on a synthesized buffer
    private const float AttackSeconds = 0.004f;    // s, long enough to hide the onset click, short enough to stay percussive
    private const float OvertoneDamping = 1.05f;   // extra decay exponent of the 1.5x partial: 2.1 * (1.5 - 1)
    private const float NyquistGuard = 0.45f;      // partials above this share of the sample rate are dropped
    private const float NoiseOpen = 9000f;         // Hz, noise bandwidth at the moment of impact
    private const float NoiseClosedFloor = 600f;   // Hz, lowest bandwidth the noise settles to
    private const float NoiseMakeup = 1.1f;        // restores the RMS the 9 kHz pole removes from white noise
    private const float MinGlide = 0.05f, MaxGlide = 20f; // end/start frequency ratio limits
    private const float BeamCooldown = 0.11f, CueCooldown = 0.065f; // s between replays of one cue
    private const float CrowdGain = 0.35f;         // most a swallowed volley can add to the next play's level
    private const float CrowdScale = 8f;           // swallowed events for ~63% of that gain
    private const int CrowdLimit = 64;
    private const float DetuneOctaves = 0.03f;     // +- per play, below a quarter tone

    private readonly Dictionary<NoticeKind, SoundEffect> cues = [];
    private readonly Dictionary<NoticeKind, float> last = [];
    private readonly Dictionary<NoticeKind, int> swallowed = [];
    private readonly Dictionary<NoticeKind, int> serials = [];

    public FlightAudio(bool silent)
    {
        if (silent) return;
        try
        {
            Create(NoticeKind.Info, 0.06f, 480, 0.65f, 0.01f);
            Create(NoticeKind.Alert, 0.26f, 635, 0.74f, 0.07f);
            Create(NoticeKind.Scan, 0.34f, 412, 1.55f, 0.015f);
            Create(NoticeKind.Beam, 0.105f, 118, 1.32f, 0.26f);
            Create(NoticeKind.Hit, 0.17f, 230, 0.28f, 0.35f);
            Create(NoticeKind.Break, 0.35f, 78, 0.46f, 0.63f);
            Create(NoticeKind.Collect, 0.13f, 1000, 1.5f, 0.02f);
            Create(NoticeKind.Dock, 0.24f, 146, 0.75f, 0.31f, doubleClack: true);
            Create(NoticeKind.Undock, 0.23f, 64, 0.59f, 0.83f);
            Create(NoticeKind.Jump, 0.68f, 76, 3.6f, 0.21f);
            Create(NoticeKind.Trade, 0.21f, 550, 1.36f, 0.01f);
            Create(NoticeKind.Claim, 0.53f, 217, 1.11f, 0.01f);
            Create(NoticeKind.Shot, 0.075f, 222, 0.38f, 0.34f);
        }
        catch (Exception error) when (error is NoAudioHardwareException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Audio unavailable: {error.Message}");
        }
    }

    private void Create(NoticeKind kind, float length, float pitch, float end, float grain, bool doubleClack = false)
    {
        const int rate = 24000;
        if (!(length > 0f) || !float.IsFinite(length) || !(pitch > 0f) || !float.IsFinite(pitch)) return;
        if (!float.IsFinite(grain)) grain = 0f;
        var samples = Math.Clamp((int)(rate * length), 1, rate * MaxCueSeconds);
        var bytes = new byte[samples * 2];
        // Pitch is heard logarithmically, so a steady glide is a constant ratio per unit time.
        var glide = MathF.Log(end > MinGlide ? Math.Min(end, MaxGlide) : MinGlide);
        var attack = Math.Max(1, (int)(rate * Math.Min(AttackSeconds, length * 0.25f)));
        var sweep = MathF.Log(Math.Clamp(pitch * 4f, NoiseClosedFloor, NoiseOpen) / NoiseOpen);
        var phase = 0.0;
        var colour = 0f;
        var rng = new Random((int)kind + 5151);
        for (var i = 0; i < samples; i++)
        {
            var ratio = i / (float)samples;
            var frequency = pitch * MathF.Exp(glide * ratio);
            phase += frequency * (Math.PI * 2 / rate);
            if (phase > Math.PI * 4) phase -= Math.PI * 4; // common period of both partials: no precision drift
            var rise = i < attack ? 0.5f - 0.5f * MathF.Cos(MathF.PI * i / attack) : 1f;
            var envelope = rise * MathF.Pow(1 - ratio, 2.1f);
            if (doubleClack)
            {
                var seconds = i / (float)rate;
                var elapsed = Math.Max(0, seconds - .094f);
                envelope = rise * MathF.Exp(-seconds * 67) +
                    Math.Min(1, elapsed / AttackSeconds) * .79f * MathF.Exp(-elapsed * 58);
                envelope *= Math.Clamp((length - seconds) / .01f, 0, 1);
            }
            var tonal = (float)Math.Sin(phase) * 0.66f;
            if (frequency * 1.5f < rate * NyquistGuard)
                tonal += (float)Math.Sin(phase * 1.5) * 0.20f * MathF.Pow(1 - ratio, OvertoneDamping);
            // Broadband energy of an impact narrows as it dissipates: the cutoff slides down over the cue.
            var pole = 1f - MathF.Exp(-MathF.Tau * NoiseOpen * MathF.Exp(sweep * ratio) / rate);
            colour += pole * (rng.NextSingle() * 2 - 1 - colour);
            var dither = rng.NextSingle() - rng.NextSingle(); // triangular, +-1 LSB: no quantisation buzz in the tail
            var level = (tonal + colour * NoiseMakeup * grain) * envelope * 10700 + dither;
            var value = (short)Math.Clamp(MathF.Round(level), short.MinValue, short.MaxValue);
            bytes[i * 2] = (byte)value;
            bytes[i * 2 + 1] = (byte)(value >> 8);
        }
        if (cues.Remove(kind, out var stale)) stale.Dispose();
        cues[kind] = new SoundEffect(bytes, rate, AudioChannels.Mono);
    }

    public void Play(Signal signal, System.Numerics.Vector2 listener, float time, bool muted)
    {
        var spatial = signal.Kind is NoticeKind.Hit or NoticeKind.Beam or NoticeKind.Shot or NoticeKind.Break;
        var offset = spatial ? signal.From - listener : System.Numerics.Vector2.Zero;
        var attenuation = 1f / (1f + offset.LengthSquared() / (740 * 740));
        var pan = Math.Clamp(offset.X / 610, -.82f, .82f);
        var (gain, pitch) = signal.Impact switch
        {
            ImpactOutcome.Scrape => (.48f, -.18f),
            ImpactOutcome.Shield => (.85f, .24f),
            ImpactOutcome.ShieldBreak => (1f, .13f),
            ImpactOutcome.Hull => (1f, -.24f),
            _ => (1f, 0f)
        };
        Play(signal.Kind, time, muted, gain * attenuation, pitch, pan);
    }

    public void Play(NoticeKind kind, float time, bool muted, float gain = 1f, float pitch = 0f, float pan = 0f)
    {
        if (muted || !cues.TryGetValue(kind, out var sound)) return;
        var cooldown = kind == NoticeKind.Beam ? BeamCooldown : CueCooldown;
        // A clock that ran backwards (or is not a number) cannot hold a cue muted.
        if (kind is not (NoticeKind.Dock or NoticeKind.Undock or NoticeKind.Jump) &&
            last.TryGetValue(kind, out var prior) && time >= prior && time - prior < cooldown)
        {
            swallowed[kind] = Math.Min(CrowdLimit, swallowed.GetValueOrDefault(kind) + 1);
            return;
        }
        last[kind] = time;
        var crowd = swallowed.GetValueOrDefault(kind);
        swallowed[kind] = 0;
        var serial = serials.GetValueOrDefault(kind);
        serials[kind] = serial == int.MaxValue ? 0 : serial + 1;
        var level = kind is NoticeKind.Beam or NoticeKind.Shot ? .29f : .53f;
        // Events the cooldown swallowed still happened: the next play carries them, with diminishing returns.
        level *= 1f + CrowdGain * (1f - MathF.Exp(-crowd / CrowdScale));
        var detune = (Scatter(kind, serial) - 0.5f) * 2f * DetuneOctaves;
        sound.Play(Math.Clamp(level * gain, 0f, 1f), Math.Clamp(detune + pitch, -1f, 1f), pan);
    }

    // Stable per-play variation in [0, 1): a hash of the cue and its serial, never the wall clock.
    private static float Scatter(NoticeKind kind, int serial)
    {
        unchecked
        {
            var n = (uint)(int)kind * 0x9E3779B1u + (uint)serial * 0x85EBCA77u;
            n ^= n >> 16;
            n *= 0x7FEB352Du;
            n ^= n >> 15;
            n *= 0x846CA68Bu;
            n ^= n >> 16;
            return (n >> 8) * (1f / 16777216f);
        }
    }

    internal static int Probe()
    {
        using var audio = new FlightAudio(silent: false);
        if (audio.cues.Count != 13)
        {
            Console.Error.WriteLine($"Loaded {audio.cues.Count}/13 sound cues.");
            return 1;
        }
        foreach (var (kind, cue) in audio.cues)
        {
            using var voice = cue.CreateInstance();
            voice.Volume = .3f;
            voice.Play();
            if (voice.State != SoundState.Playing)
            {
                Console.Error.WriteLine($"Playback did not start for {kind}.");
                return 1;
            }
            System.Threading.Thread.Sleep(38);
        }
        Console.WriteLine("Started playback for all 13 synthesized sound cues.");
        return 0;
    }

    public void Dispose()
    {
        foreach (var cue in cues.Values) cue.Dispose();
        cues.Clear();
        last.Clear();
        swallowed.Clear();
        serials.Clear();
    }
}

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

    private readonly Particle[] pool = new Particle[2200];
    private int count;
    private int replace;
    private readonly Random random = new(71917);
    private readonly List<(Vector2 From, Vector2 To, Color Color, float Left)> beams = new(48);

    public void Clear() { count = 0; replace = 0; beams.Clear(); }

    public void Receive(Signal signal, bool reduced)
    {
        var from = new Vector2(signal.From.X, signal.From.Y);
        var to = new Vector2(signal.To.X, signal.To.Y);
        var tint = Procedural.Banners[(int)signal.Banner];
        var material = Procedural.Materials[(int)signal.Material];
        switch (signal.Kind)
        {
            case NoticeKind.Beam:
                if (beams.Count < 100) beams.Add((from, to, material, 0.075f));
                Burst(to, material, reduced ? 1 : 3, 58, 0.35f, 4, NoticeKind.Beam);
                break;
            case NoticeKind.Hit:
                Burst(from, tint, reduced ? 4 : 14, 92, 0.6f, 7, NoticeKind.Hit);
                Add(to, Vector2.Zero, tint, 0.38f, 35, NoticeKind.Scan);
                break;
            case NoticeKind.Break:
                Burst(from, material, reduced ? 8 : 30, 150, 0.8f, 5, NoticeKind.Break);
                Add(from, Vector2.Zero, material, 0.36f, 100, NoticeKind.Break);
                break;
            case NoticeKind.Collect:
                Burst(to, material, 7, 37, 0.27f, 4, NoticeKind.Collect);
                break;
            case NoticeKind.Scan:
                Add(from, Vector2.Zero, tint, 0.85f, to.X, NoticeKind.Scan);
                break;
            case NoticeKind.Claim:
            case NoticeKind.Jump:
                Add(from, Vector2.Zero, tint, 0.7f, 210, NoticeKind.Scan);
                break;
        }
    }

    public void Exhaust(Vector2 at, Vector2 heading, Color tint, float power)
    {
        var angle = MathF.Atan2(heading.Y, heading.X) + MathF.PI + (random.NextSingle() - 0.5f) * 0.45f;
        var velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (40 + 95 * power);
        Add(at, velocity, tint, 0.25f + random.NextSingle() * 0.26f, 3 + power * 3, NoticeKind.Shot);
    }

    private void Burst(Vector2 from, Color tint, int howMany, float speed, float life, float size, NoticeKind kind)
    {
        for (var i = 0; i < howMany; i++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (speed * (.2f + random.NextSingle()));
            Add(from, velocity, tint, life * (0.4f + random.NextSingle()), size * (0.4f + random.NextSingle()), kind);
        }
    }

    private void Add(Vector2 point, Vector2 velocity, Color color, float lifetime, float size, NoticeKind kind)
    {
        if (count == pool.Length && kind == NoticeKind.Shot) return;
        var index = count < pool.Length ? count++ : replace++ % pool.Length;
        pool[index] = new() { Position = point, Velocity = velocity, Color = color, Life = lifetime, Total = lifetime,
            Size = size, Kind = kind };
    }

    public void Update(float dt)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            ref var item = ref pool[i];
            item.Life -= dt;
            if (item.Life <= 0)
            {
                item = pool[--count];
                continue;
            }
            item.Position += item.Velocity * dt;
            item.Velocity *= 1 - dt * 1.9f;
        }
        for (var i = beams.Count - 1; i >= 0; i--)
        {
            var item = beams[i];
            item.Left -= dt;
            if (item.Left <= 0) beams.RemoveAt(i);
            else beams[i] = item;
        }
    }

    public void Draw(Drawing draw, Matrix projection, Rectangle safe, bool sparse)
    {
        var zoom = projection.M11;
        bool Fits(Vector2 point, float radius)
        {
            var screen = Vector2.Transform(point, projection);
            var margin = radius * zoom;
            return screen.X - margin >= safe.Left && screen.X + margin <= safe.Right &&
                screen.Y - margin >= safe.Top && screen.Y + margin <= safe.Bottom;
        }

        foreach (var beam in beams)
        {
            if (!Fits(beam.From, 12) || !Fits(beam.To, 25)) continue;
            draw.Line(beam.From, beam.To, Ink.Alpha(beam.Color, 35), 13);
            draw.Line(beam.From, beam.To, Ink.Alpha(beam.Color, 215), 2.5f);
            draw.Line(beam.From, beam.To, Ink.Alpha(Color.White, 132), 1);
            draw.Glow(beam.To, 45, Ink.Alpha(beam.Color, 65));
        }
        var shown = 0;
        for (var i = count - 1; i >= 0; i--)
        {
            var item = pool[i];
            if (sparse && (item.Kind == NoticeKind.Shot || item.Size >= 26 && item.Kind != NoticeKind.Scan)) continue;
            if (!Fits(item.Position, item.Kind == NoticeKind.Scan ? item.Size + 16 : item.Size + 18)) continue;
            if (sparse && shown++ >= 46) break;
            var fraction = item.Life / item.Total;
            var color = Ink.Alpha(item.Color, (int)(fraction * (item.Kind == NoticeKind.Shot ? 80 : 155)));
            if (item.Kind == NoticeKind.Scan)
                draw.Circle(item.Position, item.Size * (1 - fraction) + 14, color, 2, 48);
            else if (item.Size >= 26)
                draw.Glow(item.Position, item.Size * (1.35f - fraction * 0.35f), color);
            else
            {
                draw.Line(item.Position, item.Position - item.Velocity * 0.055f, color, Math.Min(3, item.Size * fraction));
                if (item.Size > 4) draw.Glow(item.Position, item.Size * 3, Ink.Alpha(color, color.A / 2));
            }
        }
    }
}

internal sealed class FlightAudio : IDisposable
{
    private readonly Dictionary<NoticeKind, SoundEffect> cues = [];
    private readonly Dictionary<NoticeKind, float> last = [];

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
            Create(NoticeKind.Dock, 0.33f, 104, 0.67f, 0.17f);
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

    private void Create(NoticeKind kind, float length, float pitch, float end, float grain)
    {
        const int rate = 24000;
        var samples = (int)(rate * length);
        var bytes = new byte[samples * 2];
        var phase = 0f;
        var rng = new Random((int)kind + 5151);
        for (var i = 0; i < samples; i++)
        {
            var ratio = i / (float)samples;
            phase += pitch * MathHelper.Lerp(1, end, ratio) * MathF.Tau / rate;
            var envelope = Math.Min(1f, ratio * 65) * MathF.Pow(1 - ratio, 2.1f);
            var tonal = MathF.Sin(phase) * 0.66f + MathF.Sin(phase * 1.5f) * 0.20f;
            var value = (short)((tonal + (rng.NextSingle() * 2 - 1) * grain) * envelope * 10700);
            bytes[i * 2] = (byte)value;
            bytes[i * 2 + 1] = (byte)(value >> 8);
        }
        cues[kind] = new SoundEffect(bytes, rate, AudioChannels.Mono);
    }

    public void Play(NoticeKind kind, float time, bool muted)
    {
        if (muted || !cues.TryGetValue(kind, out var sound)) return;
        var cooldown = kind == NoticeKind.Beam ? 0.11f : 0.065f;
        if (last.TryGetValue(kind, out var prior) && time - prior < cooldown) return;
        last[kind] = time;
        sound.Play(kind is NoticeKind.Beam or NoticeKind.Shot ? .29f : .53f, 0, 0);
    }

    internal static int Probe()
    {
        using var audio = new FlightAudio(silent: false);
        if (audio.cues.Count != 12)
        {
            Console.Error.WriteLine($"Loaded {audio.cues.Count}/12 sound cues.");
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
        Console.WriteLine("Started playback for all 12 synthesized sound cues.");
        return 0;
    }

    public void Dispose()
    {
        foreach (var cue in cues.Values) cue.Dispose();
        cues.Clear();
    }
}

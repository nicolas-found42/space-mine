using FarClaim.Core;
using Microsoft.Xna.Framework.Audio;

namespace FarClaim.Desktop;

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
    private const float DetuneOctaves = 0.03f;     // +- per play, below a quarter tone
    private const int Rate = 24000;
    private const int ForegroundLimit = 6;
    private const float MaxCueGain = .235f;
    private const float MaxDriveGain = .54f;
    private const float MaxBedGain = .36f;

    private readonly Dictionary<NoticeKind, SoundEffect> cues = [];
    private readonly Dictionary<NoticeKind, float> last = [];
    private readonly Dictionary<NoticeKind, int> serials = [];
    private readonly List<(SoundEffectInstance Instance, bool Critical)> voices = new(ForegroundLimit);
    private SoundEffect? driveSound, bedSound, brakeSound;
    private SoundEffectInstance? drive, bed;
    private float driveEnvelope, bedEnvelope, duckLeft;
    private float cuePeak, brakePeak, drivePeak, bedPeak;
    private bool braking, unavailable;

    public float DriveLevel { get; set; } = 1;
    public float BedLevel { get; set; } = 1;

    public FlightAudio(bool silent)
    {
        unavailable = silent;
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
            brakeSound = MakeCue(5191, .19f, 72, .48f, .9f, false, out brakePeak);
            driveSound = MakeLoop(1, false, out drivePeak);
            bedSound = MakeLoop(4, true, out bedPeak);
            drive = NewLoop(driveSound);
            bed = NewLoop(bedSound);
        }
        catch (Exception error) when (error is NoAudioHardwareException or InvalidOperationException)
        {
            Disable(error);
        }
    }

    private void Create(NoticeKind kind, float length, float pitch, float end, float grain, bool doubleClack = false)
    {
        cues.Add(kind, MakeCue((int)kind + 5151, length, pitch, end, grain, doubleClack, out var peak));
        cuePeak = Math.Max(peak, cuePeak);
    }

    private static SoundEffect MakeCue(int seed, float length, float pitch, float end, float grain, bool doubleClack,
        out float peak)
    {
        peak = 0;
        var samples = Math.Clamp((int)(Rate * length), 1, Rate * MaxCueSeconds);
        var bytes = new byte[samples * 2];
        // Pitch is heard logarithmically, so a steady glide is a constant ratio per unit time.
        var glide = MathF.Log(end > MinGlide ? Math.Min(end, MaxGlide) : MinGlide);
        var attack = Math.Max(1, (int)(Rate * Math.Min(AttackSeconds, length * 0.25f)));
        var sweep = MathF.Log(Math.Clamp(pitch * 4f, NoiseClosedFloor, NoiseOpen) / NoiseOpen);
        var phase = 0.0;
        var colour = 0f;
        var rng = new Random(seed);
        for (var i = 0; i < samples; i++)
        {
            var ratio = i / (float)samples;
            var frequency = pitch * MathF.Exp(glide * ratio);
            phase += frequency * (Math.PI * 2 / Rate);
            if (phase > Math.PI * 4) phase -= Math.PI * 4; // common period of both partials: no precision drift
            var rise = i < attack ? 0.5f - 0.5f * MathF.Cos(MathF.PI * i / attack) : 1f;
            var envelope = rise * MathF.Pow(1 - ratio, 2.1f);
            if (doubleClack)
            {
                var seconds = i / (float)Rate;
                var elapsed = Math.Max(0, seconds - .094f);
                envelope = rise * MathF.Exp(-seconds * 67) +
                    Math.Min(1, elapsed / AttackSeconds) * .79f * MathF.Exp(-elapsed * 58);
                envelope *= Math.Clamp((length - seconds) / .01f, 0, 1);
            }
            var tonal = (float)Math.Sin(phase) * 0.66f;
            if (frequency * 1.5f < Rate * NyquistGuard)
                tonal += (float)Math.Sin(phase * 1.5) * 0.20f * MathF.Pow(1 - ratio, OvertoneDamping);
            // Broadband energy of an impact narrows as it dissipates: the cutoff slides down over the cue.
            var pole = 1f - MathF.Exp(-MathF.Tau * NoiseOpen * MathF.Exp(sweep * ratio) / Rate);
            colour += pole * (rng.NextSingle() * 2 - 1 - colour);
            var dither = rng.NextSingle() - rng.NextSingle(); // triangular, +-1 LSB: no quantisation buzz in the tail
            var sample = ((tonal + colour * NoiseMakeup * grain) * envelope * 9200 + dither) / 32768f;
            WriteSample(bytes, i, sample, ref peak);
        }
        return new SoundEffect(bytes, Rate, AudioChannels.Mono);
    }

    private static SoundEffect MakeLoop(int seconds, bool ambience, out float peak)
    {
        peak = 0;
        var bytes = new byte[seconds * Rate * sizeof(short)];
        for (var i = 0; i < seconds * Rate; i++)
        {
            var t = Math.Tau * i / Rate;
            var sample = ambience
                ? (.025 * Math.Sin(t * 43.25) + .015 * Math.Sin(t * 69.75 + 1.9) + .006 * Math.Sin(t * 115.25)) *
                  (.77 + .13 * Math.Sin(t * .25) + .10 * Math.Cos(t * .5))
                : (.097 * Math.Sin(t * 66) + .048 * Math.Sin(t * 132 + .3) + .046 * Math.Sin(t * 264) +
                   .014 * Math.Sin(t * 396 + 1.5)) * (.84 + .12 * Math.Sin(t * 5) + .04 * Math.Cos(t * 9));
            WriteSample(bytes, i, (float)sample, ref peak);
        }
        return new SoundEffect(bytes, Rate, AudioChannels.Mono);
    }

    private static void WriteSample(byte[] output, int i, float sample, ref float peak)
    {
        var value = (short)Math.Clamp(MathF.Round(sample * 32768), short.MinValue, short.MaxValue);
        peak = Math.Max(peak, Math.Abs((int)value) / 32768f);
        output[i * 2] = (byte)value;
        output[i * 2 + 1] = (byte)(value >> 8);
    }

    private static SoundEffectInstance NewLoop(SoundEffect sound)
    {
        var loop = sound.CreateInstance();
        loop.IsLooped = true;
        loop.Volume = 0;
        return loop;
    }

    public void Play(Signal signal, System.Numerics.Vector2 listener, float time, bool muted, bool playerHit)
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
        var critical = playerHit && signal.Impact is ImpactOutcome.Hull or ImpactOutcome.ShieldBreak;
        Play(signal.Kind, time, muted, gain * attenuation, pitch, pan, critical);
    }

    public void Play(NoticeKind kind, float time, bool muted, float gain = 1f, float pitch = 0f, float pan = 0f,
        bool critical = false)
    {
        if (muted || unavailable || !cues.TryGetValue(kind, out var sound)) return;
        var cooldown = kind == NoticeKind.Beam ? BeamCooldown : CueCooldown;
        // A clock that ran backwards (or is not a number) cannot hold a cue muted.
        if (kind is not (NoticeKind.Dock or NoticeKind.Undock or NoticeKind.Jump) &&
            last.TryGetValue(kind, out var prior) && time >= prior && time - prior < cooldown)
            return;
        last[kind] = time;
        var serial = serials.GetValueOrDefault(kind);
        serials[kind] = serial == int.MaxValue ? 0 : serial + 1;
        critical |= kind is NoticeKind.Dock or NoticeKind.Undock or NoticeKind.Jump or NoticeKind.Alert;
        var level = kind is NoticeKind.Beam or NoticeKind.Shot ? .15f : MaxCueGain;
        var detune = (Scatter(kind, serial) - 0.5f) * 2f * DetuneOctaves;
        PlayVoice(sound, level * gain, detune + pitch, pan, critical);
    }

    private void PlayVoice(SoundEffect sound, float volume, float pitch, float pan, bool critical)
    {
        try
        {
            ReclaimVoices();
            if (!critical && (voices.Count >= ForegroundLimit || voices.Count(voice => !voice.Critical) >= ForegroundLimit - 1)) return;
            if (voices.Count == ForegroundLimit)
            {
                var victim = voices.FindIndex(voice => !voice.Critical);
                DropVoice(victim < 0 ? 0 : victim);
            }
            var voice = sound.CreateInstance();
            voices.Add((voice, critical));
            voice.Pitch = Math.Clamp(pitch, -1, 1);
            voice.Pan = Math.Clamp(pan, -1, 1);
            voice.Volume = Math.Clamp(volume, 0, MaxCueGain);
            voice.Play();
            if (critical) duckLeft = .29f;
        }
        catch (Exception error) when (error is NoAudioHardwareException or InvalidOperationException)
        {
            Disable(error);
        }
    }

    public void Update(float seconds, DriveSample applied, bool inHelm, bool muted)
    {
        if (unavailable) return;
        try
        {
            if (muted)
            {
                if (voices.Count > 0 || driveEnvelope > 0 || bedEnvelope > 0) Silence();
                return;
            }
            ReclaimVoices();
            var wantsBrake = inHelm && applied.Brake > .1f;
            if (wantsBrake && !braking && brakeSound is { } release)
                PlayVoice(release, .19f * DriveLevel * applied.Brake, .04f, 0, false);
            braking = wantsBrake;
            duckLeft = Math.Max(0, duckLeft - seconds);
            var targetDrive = inHelm ? Math.Max(applied.Thrust, Math.Max(applied.Reverse, Math.Abs(applied.Strafe))) : 0;
            driveEnvelope += (targetDrive - driveEnvelope) * (1 - MathF.Exp(-seconds * (targetDrive > driveEnvelope ? 19 : 11)));
            var targetBed = inHelm ? duckLeft > 0 ? .24f : 1f : 0;
            bedEnvelope += (targetBed - bedEnvelope) * (1 - MathF.Exp(-seconds * (duckLeft > 0 ? 23 : 7)));
            SetLoop(drive, MaxDriveGain * DriveLevel * driveEnvelope, -.33f + driveEnvelope * .83f);
            SetLoop(bed, MaxBedGain * BedLevel * bedEnvelope, 0);
        }
        catch (Exception error) when (error is NoAudioHardwareException or InvalidOperationException)
        {
            Disable(error);
        }
    }

    private static void SetLoop(SoundEffectInstance? voice, float volume, float pitch)
    {
        if (voice is null) return;
        voice.Volume = Math.Clamp(volume, 0, 1);
        voice.Pitch = pitch;
        if (volume > .001f && voice.State == SoundState.Stopped) voice.Play();
        else if (volume <= .001f && voice.State != SoundState.Stopped) voice.Stop();
    }

    private void ReclaimVoices()
    {
        for (var i = voices.Count - 1; i >= 0; i--)
            if (voices[i].Instance.State == SoundState.Stopped) DropVoice(i);
    }

    private void DropVoice(int index)
    {
        var voice = voices[index].Instance;
        voices.RemoveAt(index);
        voice.Dispose();
    }

    private void Silence()
    {
        for (var i = voices.Count - 1; i >= 0; i--) DropVoice(i);
        drive?.Stop();
        bed?.Stop();
        driveEnvelope = bedEnvelope = duckLeft = 0;
        braking = false;
        last.Clear();
    }

    private void Disable(Exception error)
    {
        unavailable = true;
        Console.Error.WriteLine($"Audio unavailable: {error.Message}");
        foreach (var voice in voices) voice.Instance.Dispose();
        voices.Clear();
        drive?.Dispose();
        bed?.Dispose();
        drive = bed = null;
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
        var applied = new DriveSample(1, 0);
        audio.Update(.24f, applied, true, false);
        var persistent = audio.drive;
        for (var i = 0; i < 18; i++) audio.Play(NoticeKind.Beam, i * .12f, false);
        foreach (var kind in new[] { NoticeKind.Shot, NoticeKind.Scan, NoticeKind.Collect, NoticeKind.Break, NoticeKind.Trade })
            audio.Play(kind, 3, false);
        if (audio.voices.Count != ForegroundLimit - 1 || persistent?.State != SoundState.Playing ||
            audio.bed?.State != SoundState.Playing)
        {
            Console.Error.WriteLine($"Mixer saturation: {audio.voices.Count} slots, drive {persistent?.State}, ambience {audio.bed?.State}.");
            return 1;
        }
        audio.Play(NoticeKind.Dock, 3, false);
        if (audio.voices.Count != ForegroundLimit || !audio.voices.Any(item => item.Critical) || audio.duckLeft <= 0)
        {
            Console.Error.WriteLine("The critical berth cue did not get a slot or duck the ambience.");
            return 1;
        }
        var sampleBound = MaxCueGain * ForegroundLimit * Math.Max(audio.cuePeak, audio.brakePeak) +
            MaxDriveGain * audio.drivePeak + MaxBedGain * audio.bedPeak;
        if (sampleBound >= .8f)
        {
            Console.Error.WriteLine($"Peak budget exceeded: {sampleBound:F3}, cue {audio.cuePeak:F3}, brake {audio.brakePeak:F3}.");
            return 1;
        }
        audio.Update(.016f, applied, true, true);
        if (persistent.State != SoundState.Stopped || audio.bed.State != SoundState.Stopped || audio.voices.Count != 0)
        {
            Console.Error.WriteLine("Mute left a foreground or sustained voice playing.");
            return 1;
        }
        audio.Update(.05f, applied, true, false);
        if (persistent.State != SoundState.Playing)
        {
            Console.Error.WriteLine("The persistent drive could not resume after mute.");
            return 1;
        }
        Console.WriteLine($"Started all 13 cues; five regular foreground slots, one reserved critical slot, two persistent loops, and immediate mute verified. Conservative peak budget {20 * Math.Log10(sampleBound):0.0} dBFS before device output.");
        return 0;
    }

    public void Dispose()
    {
        if (!unavailable) Silence();
        drive?.Dispose();
        bed?.Dispose();
        driveSound?.Dispose();
        bedSound?.Dispose();
        brakeSound?.Dispose();
        foreach (var cue in cues.Values) cue.Dispose();
        cues.Clear();
        last.Clear();
        serials.Clear();
    }
}

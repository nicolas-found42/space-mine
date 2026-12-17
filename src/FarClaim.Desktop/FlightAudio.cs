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
    private const float StereoPhase = .085f;       // rad, subtle inter-channel tonal offset
    private const int Rate = AudioSynth.Rate;
    private const int ForegroundLimit = 6;
    private const float MaxCueGain = .215f;
    private const float MaxDriveGain = .54f;
    private const float MaxBedGain = .36f;
    private const float MaxBrakeGain = .19f;
    internal const float MaxMusicGain = .115f;

    private readonly Dictionary<NoticeKind, SoundEffect> cues = [];
    private readonly Dictionary<NoticeKind, SoundEffect> occludedCues = [];
    private readonly Dictionary<ImpactOutcome, (BuiltAudio Normal, BuiltAudio Occluded)> impactCues = [];
    private SoundEffect? holdFullSound;
    private readonly Dictionary<NoticeKind, AudioBufferInfo> cueFormats = [];
    private readonly Dictionary<NoticeKind, AudioBufferInfo> occludedCueFormats = [];
    private readonly Dictionary<(NoticeKind Kind, ImpactOutcome Impact), float> last = [];
    private readonly Dictionary<NoticeKind, int> serials = [];
    private readonly List<(SoundEffectInstance Instance, bool Critical)> voices = new(ForegroundLimit);
    private SoundEffect? driveSound, bedSound, driveOccludedSound, bedOccludedSound, brakeSound, brakeOccludedSound;
    private AudioBufferInfo driveFormat, driveOccludedFormat, bedFormat, bedOccludedFormat, brakeFormat, brakeOccludedFormat;
    private SoundEffectInstance? drive, bed;
    private AmbientScore? ambient;
    private float driveEnvelope, bedEnvelope, duckLeft;
    private float cuePeak, brakePeak, drivePeak, bedPeak;
    private float masterLevel = 1, effectsLevel = 1, driveLevel = 1, bedLevel = 1, musicLevel = 1, uiLevel = 1;
    private bool braking, unavailable, hullOccluded;
    private NoticeKind lastCueKind;
    private ImpactOutcome lastImpactCue;
    private bool lastCueOccluded;
    private float lastCuePan;

    public float MasterLevel { get => masterLevel; set => masterLevel = Level(value); }
    public float EffectsLevel { get => effectsLevel; set => effectsLevel = Level(value); }
    public float DriveLevel { get => driveLevel; set => driveLevel = Level(value); }
    public float BedLevel { get => bedLevel; set => bedLevel = Level(value); }
    public float MusicLevel { get => musicLevel; set => musicLevel = Level(value); }
    public float UiLevel { get => uiLevel; set => uiLevel = Level(value); }
    public bool HullOccluded => hullOccluded;

    private static float Level(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;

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
            CreateImpact(ImpactOutcome.Scrape, .09f, 185, .62f, .93f);
            CreateImpact(ImpactOutcome.Shield, .24f, 670, .76f, .025f);
            CreateImpact(ImpactOutcome.ShieldBreak, .29f, 480, .38f, .23f, doubleClack: true);
            CreateImpact(ImpactOutcome.Hull, .16f, 122, .49f, .64f);
            var holdFull = MakeCue(8123, .25f, 328, .62f, .025f, true);
            holdFullSound = holdFull.Normal.Sound;
            cuePeak = Math.Max(cuePeak, holdFull.Normal.Info.Peak);
            holdFull.Occluded.Sound.Dispose();
            var brake = MakeCue(5191, .19f, 72, .48f, .9f, false);
            brakeSound = brake.Normal.Sound;
            brakeOccludedSound = brake.Occluded.Sound;
            brakeFormat = brake.Normal.Info;
            brakeOccludedFormat = brake.Occluded.Info;
            brakePeak = brake.Normal.Info.Peak;
            var driveBuilt = MakeLoop(1, false);
            driveSound = driveBuilt.Normal.Sound;
            driveOccludedSound = driveBuilt.Occluded.Sound;
            driveFormat = driveBuilt.Normal.Info;
            driveOccludedFormat = driveBuilt.Occluded.Info;
            drivePeak = driveBuilt.Normal.Info.Peak;
            var bedBuilt = MakeLoop(4, true);
            bedSound = bedBuilt.Normal.Sound;
            bedOccludedSound = bedBuilt.Occluded.Sound;
            bedFormat = bedBuilt.Normal.Info;
            bedOccludedFormat = bedBuilt.Occluded.Info;
            bedPeak = bedBuilt.Normal.Info.Peak;
            drive = NewLoop(driveSound);
            bed = NewLoop(bedSound);
            ambient = new AmbientScore();
        }
        catch (Exception error) when (error is NoAudioHardwareException or InvalidOperationException)
        {
            Disable(error);
        }
    }

    private void Create(NoticeKind kind, float length, float pitch, float end, float grain, bool doubleClack = false)
    {
        var built = MakeCue((int)kind + 5151, length, pitch, end, grain, doubleClack);
        cues.Add(kind, built.Normal.Sound);
        occludedCues.Add(kind, built.Occluded.Sound);
        cueFormats.Add(kind, built.Normal.Info);
        occludedCueFormats.Add(kind, built.Occluded.Info);
        cuePeak = Math.Max(built.Normal.Info.Peak, cuePeak);
    }

    private void CreateImpact(ImpactOutcome impact, float length, float pitch, float end, float grain,
        bool doubleClack = false)
    {
        var pair = MakeCue(6200 + (int)impact, length, pitch, end, grain, doubleClack);
        impactCues.Add(impact, pair);
        cuePeak = Math.Max(cuePeak, pair.Normal.Info.Peak);
    }

    public void PlayHoldFull(bool muted)
    {
        if (muted || unavailable || holdFullSound is null || MasterLevel * EffectsLevel <= 0f) return;
        PlayVoice(holdFullSound, MaxCueGain * MasterLevel * EffectsLevel, 0f, 0f, true);
    }

    private static (BuiltAudio Normal, BuiltAudio Occluded) MakeCue(int seed, float length, float pitch, float end,
        float grain, bool doubleClack)
    {
        var samples = Math.Clamp((int)(Rate * length), 1, Rate * MaxCueSeconds);
        var frames = new short[samples * 2];
        // Pitch is heard logarithmically, so a steady glide is a constant ratio per unit time.
        var glide = MathF.Log(end > MinGlide ? Math.Min(end, MaxGlide) : MinGlide);
        var attack = Math.Max(1, (int)(Rate * Math.Min(AttackSeconds, length * 0.25f)));
        var sweep = MathF.Log(Math.Clamp(pitch * 4f, NoiseClosedFloor, NoiseOpen) / NoiseOpen);
        var phase = 0.0;
        var colourL = 0f;
        var colourR = 0f;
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
            var tonalL = (float)Math.Sin(phase) * 0.66f;
            var tonalR = (float)Math.Sin(phase + StereoPhase) * 0.66f;
            if (frequency * 1.5f < Rate * NyquistGuard)
            {
                var overtone = 0.20f * MathF.Pow(1 - ratio, OvertoneDamping);
                tonalL += (float)Math.Sin(phase * 1.5) * overtone;
                tonalR += (float)Math.Sin((phase + StereoPhase) * 1.5 + .06f) * overtone;
            }
            // Broadband energy of an impact narrows as it dissipates: the cutoff slides down over the cue.
            var pole = 1f - MathF.Exp(-MathF.Tau * NoiseOpen * MathF.Exp(sweep * ratio) / Rate);
            var white = rng.NextSingle() * 2 - 1;
            var side = rng.NextSingle() * 2 - 1;
            colourL += pole * (white - colourL);
            colourR += pole * (.74f * white + .67f * side - colourR);
            var ditherL = rng.NextSingle() - rng.NextSingle(); // triangular, +-1 LSB: no quantisation buzz in the tail
            var ditherR = rng.NextSingle() - rng.NextSingle();
            var sampleL = ((tonalL + colourL * NoiseMakeup * grain) * envelope * 9200 + ditherL) / 32768f;
            var sampleR = ((tonalR + colourR * NoiseMakeup * grain) * envelope * 9200 + ditherR) / 32768f;
            frames[i * 2] = ToShort(sampleL);
            frames[i * 2 + 1] = ToShort(sampleR);
        }
        return BuildWithOcclusion(frames);
    }

    private static (BuiltAudio Normal, BuiltAudio Occluded) MakeLoop(int seconds, bool ambience)
    {
        var samples = seconds * Rate;
        var frames = new short[samples * 2];
        for (var i = 0; i < samples; i++)
        {
            var t = Math.Tau * i / Rate;
            float l, r;
            if (ambience)
            {
                var swell = .77 + .13 * Math.Sin(t * .25) + .10 * Math.Cos(t * .5);
                var swellR = .77 + .13 * Math.Sin(t * .25 + .35) + .10 * Math.Cos(t * .5 + .18);
                l = (float)((.025 * Math.Sin(t * 43.25) + .015 * Math.Sin(t * 69.75 + 1.9) + .006 * Math.Sin(t * 115.25)) * swell);
                r = (float)((.025 * Math.Sin(t * 43.25 + .22) + .015 * Math.Sin(t * 69.75 + 2.15) + .006 * Math.Sin(t * 115.25 + .4)) * swellR);
            }
            else
            {
                var swell = .84 + .12 * Math.Sin(t * 5) + .04 * Math.Cos(t * 9);
                var swellR = .84 + .12 * Math.Sin(t * 5 + .25) + .04 * Math.Cos(t * 9 + .14);
                l = (float)((.097 * Math.Sin(t * 66) + .048 * Math.Sin(t * 132 + .3) + .046 * Math.Sin(t * 264) +
                     .014 * Math.Sin(t * 396 + 1.5)) * swell);
                r = (float)((.097 * Math.Sin(t * 66 + .18) + .048 * Math.Sin(t * 132 + .52) + .046 * Math.Sin(t * 264 + .11) +
                     .014 * Math.Sin(t * 396 + 1.72)) * swellR);
            }
            frames[i * 2] = ToShort(l);
            frames[i * 2 + 1] = ToShort(r);
        }
        return BuildWithOcclusion(frames);
    }

    private static (BuiltAudio Normal, BuiltAudio Occluded) BuildWithOcclusion(short[] frames)
    {
        var normal = AudioSynth.Build(frames, out var normalInfo);
        var filtered = AudioSynth.Build(AudioSynth.Occlude(frames), out var filteredInfo);
        return (new BuiltAudio(normal, normalInfo), new BuiltAudio(filtered, filteredInfo));
    }

    private static short ToShort(float sample) =>
        (short)Math.Clamp(MathF.Round(sample * 32768f), short.MinValue, short.MaxValue);

    private static SoundEffectInstance NewLoop(SoundEffect sound)
    {
        var loop = sound.CreateInstance();
        loop.IsLooped = true;
        loop.Volume = 0;
        return loop;
    }

    public void SetMood(AmbientMood mood, float danger = 0f, float industry = 0f) =>
        ambient?.SetMood(mood, danger, industry);

    internal void SetEnvironment(float danger, float industry, bool deepCut, bool insideHull)
    {
        var mood = danger >= .55f ? AmbientMood.HostileAlert
            : deepCut ? AmbientMood.HighHeatDeepCut
            : industry >= .66f ? AmbientMood.IndustrialPort
            : AmbientMood.CalmBelt;
        SetMood(mood, danger, industry);
        SetHullOcclusion(insideHull);
    }

    public void SetHullOcclusion(bool occluded)
    {
        if (unavailable || hullOccluded == occluded) return;
        hullOccluded = occluded;
        try
        {
            if (driveSound is not null && driveOccludedSound is not null)
                drive = ReplaceLoop(drive, occluded ? driveOccludedSound : driveSound);
            if (bedSound is not null && bedOccludedSound is not null)
                bed = ReplaceLoop(bed, occluded ? bedOccludedSound : bedSound);
        }
        catch (Exception error) when (error is NoAudioHardwareException or InvalidOperationException)
        {
            Disable(error);
        }
    }

    private static SoundEffectInstance? ReplaceLoop(SoundEffectInstance? existing, SoundEffect sound)
    {
        if (existing is null) return null;
        var playing = existing.State == SoundState.Playing;
        var volume = existing.Volume;
        var pitch = existing.Pitch;
        existing.Stop();
        existing.Dispose();
        var replacement = NewLoop(sound);
        replacement.Volume = volume;
        replacement.Pitch = pitch;
        if (playing) replacement.Play();
        return replacement;
    }

    public void Play(Signal signal, System.Numerics.Vector2 listener, float time, bool muted, bool playerHit,
        bool occluded = false)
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
        Play(signal.Kind, time, muted, gain * attenuation, pitch, pan, critical,
            spatial && (occluded || hullOccluded), signal.Impact);
    }

    public void Play(NoticeKind kind, float time, bool muted, float gain = 1f, float pitch = 0f, float pan = 0f,
        bool critical = false, bool occluded = false, ImpactOutcome impact = ImpactOutcome.None)
    {
        if (muted || unavailable || !cues.TryGetValue(kind, out var sound)) return;
        var cooldown = kind == NoticeKind.Beam ? BeamCooldown : CueCooldown;
        // A clock that ran backwards (or is not a number) cannot hold a cue muted.
        var cooldownKey = (kind, kind == NoticeKind.Hit ? impact : ImpactOutcome.None);
        if (kind is not (NoticeKind.Dock or NoticeKind.Undock or NoticeKind.Jump) &&
            last.TryGetValue(cooldownKey, out var prior) && time >= prior && time - prior < cooldown)
            return;
        last[cooldownKey] = time;
        var serial = serials.GetValueOrDefault(kind);
        serials[kind] = serial == int.MaxValue ? 0 : serial + 1;
        critical |= kind is NoticeKind.Dock or NoticeKind.Undock or NoticeKind.Jump or NoticeKind.Alert;
        var level = kind is NoticeKind.Beam or NoticeKind.Shot ? .15f : MaxCueGain;
        var detune = (Scatter(kind, serial) - 0.5f) * 2f * DetuneOctaves;
        var useOccluded = occluded && occludedCues.ContainsKey(kind);
        var playSound = useOccluded ? occludedCues[kind] : sound;
        lastImpactCue = ImpactOutcome.None;
        if (kind == NoticeKind.Hit && impactCues.TryGetValue(impact, out var pair))
        {
            playSound = (useOccluded ? pair.Occluded : pair.Normal).Sound;
            lastImpactCue = impact;
        }
        lastCueKind = kind;
        lastCueOccluded = useOccluded;
        lastCuePan = Math.Clamp(pan, -1f, 1f);
        var ui = IsUiCue(kind) ? uiLevel : 1f;
        var volume = level * gain * masterLevel * effectsLevel * ui;
        if (volume > 0f) PlayVoice(playSound, volume, detune + pitch, pan, critical);
    }

    private static bool IsUiCue(NoticeKind kind) =>
        kind is NoticeKind.Info or NoticeKind.Alert or NoticeKind.Trade or NoticeKind.Claim;

    private void PlayVoice(SoundEffect sound, float volume, float pitch, float pan, bool critical)
    {
        try
        {
            ReclaimVoices();
            if (!critical && (voices.Count >= ForegroundLimit || voices.Count(voice => !voice.Critical) >= ForegroundLimit - 1)) return;
            if (voices.Count == ForegroundLimit)
            {
                var victim = 0;
                for (var i = 1; i < voices.Count; i++)
                    if (voices[victim].Critical && !voices[i].Critical ||
                        voices[victim].Critical == voices[i].Critical &&
                        voices[i].Instance.Volume < voices[victim].Instance.Volume)
                        victim = i;
                DropVoice(victim);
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
                if (voices.Count > 0 || driveEnvelope > 0 || bedEnvelope > 0 || ambient is { AnyAudible: true })
                    Silence();
                ambient?.Update(seconds, 0f, true);
                return;
            }
            ReclaimVoices();
            var wantsBrake = inHelm && applied.Brake > .1f;
            if (wantsBrake && !braking && (hullOccluded ? brakeOccludedSound : brakeSound) is { } release)
                PlayVoice(release, MaxBrakeGain * DriveLevel * MasterLevel * applied.Brake, .04f, 0, false);
            braking = wantsBrake;
            duckLeft = Math.Max(0, duckLeft - seconds);
            var targetDrive = inHelm ? Math.Max(applied.Thrust, Math.Max(applied.Reverse, Math.Abs(applied.Strafe))) : 0;
            driveEnvelope += (targetDrive - driveEnvelope) * (1 - MathF.Exp(-seconds * (targetDrive > driveEnvelope ? 19 : 1 / 0.12f)));
            var targetBed = (inHelm ? 1f : hullOccluded ? .42f : 0f) * (duckLeft > 0 ? .24f : 1f);
            bedEnvelope += (targetBed - bedEnvelope) * (1 - MathF.Exp(-seconds * (duckLeft > 0 ? 23 : 7)));
            SetLoop(drive, MaxDriveGain * MasterLevel * DriveLevel * driveEnvelope, -.33f + driveEnvelope * .83f);
            SetLoop(bed, MaxBedGain * MasterLevel * BedLevel * bedEnvelope, 0);
            ambient?.Update(seconds, MasterLevel * MusicLevel * (duckLeft > 0 ? .58f : 1f), false);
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
        ambient?.Silence();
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
        ambient?.Dispose();
        ambient = null;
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

    private readonly record struct BuiltAudio(SoundEffect Sound, AudioBufferInfo Info);

    private static bool DurationMatches(SoundEffect? effect, AudioBufferInfo info)
    {
        if (effect is null || info.Frames <= 0) return false;
        var expected = info.Frames / (double)info.Rate;
        return Math.Abs(effect.Duration.TotalSeconds - expected) < .003;
    }

    internal static int Probe()
    {
        using var audio = new FlightAudio(silent: false);
        if (audio.unavailable || audio.ambient is null)
        {
            Console.Error.WriteLine("48 kHz stereo audio graph did not initialize.");
            return 1;
        }
        if (audio.cues.Count != 13 || audio.occludedCues.Count != 13 || audio.cueFormats.Count != 13 ||
            audio.occludedCueFormats.Count != 13)
        {
            Console.Error.WriteLine($"Loaded {audio.cues.Count}/13 cues and {audio.occludedCues.Count}/13 occluded variants.");
            return 1;
        }
        // 1) Every cue and its hull-occluded variant: 48 kHz stereo, decorrelated channels, low-passed highs.
        foreach (var (kind, cue) in audio.cues)
        {
            if (!audio.cueFormats.TryGetValue(kind, out var normal) || !normal.Is48kStereo ||
                !audio.occludedCueFormats.TryGetValue(kind, out var filtered) || !filtered.Is48kStereo ||
                !DurationMatches(cue, normal) || !DurationMatches(audio.occludedCues[kind], filtered))
            {
                Console.Error.WriteLine($"Cue {kind} is not a 48 kHz stereo buffer.");
                return 1;
            }
            if (normal.SideRatio <= 1e-5f || filtered.SideRatio <= 1e-5f)
            {
                Console.Error.WriteLine($"Cue {kind} has no stereo width (side ratio {normal.SideRatio:G3}/{filtered.SideRatio:G3}).");
                return 1;
            }
            if (filtered.HighBandRms > normal.HighBandRms * .55f + 1e-5f)
            {
                Console.Error.WriteLine($"Occluded cue {kind} did not attenuate highs ({normal.HighBandRms:F5} -> {filtered.HighBandRms:F5}).");
                return 1;
            }
            if (filtered.Peak > normal.Peak * 1.25f + .005f)
            {
                Console.Error.WriteLine($"Occluded cue {kind} overshot its peak ({normal.Peak:F3} -> {filtered.Peak:F3}).");
                return 1;
            }
        }
        var loopFormats = new (string Name, SoundEffect? Sound, SoundEffect? Filtered, AudioBufferInfo Normal, AudioBufferInfo Occluded)[]
        {
            ("drive", audio.driveSound, audio.driveOccludedSound, audio.driveFormat, audio.driveOccludedFormat),
            ("bed", audio.bedSound, audio.bedOccludedSound, audio.bedFormat, audio.bedOccludedFormat),
            ("brake", audio.brakeSound, audio.brakeOccludedSound, audio.brakeFormat, audio.brakeOccludedFormat)
        };
        foreach (var loop in loopFormats)
        {
            if (!loop.Normal.Is48kStereo || !loop.Occluded.Is48kStereo || !DurationMatches(loop.Sound, loop.Normal) ||
                !DurationMatches(loop.Filtered, loop.Occluded))
            {
                Console.Error.WriteLine($"Loop {loop.Name} is not a 48 kHz stereo buffer.");
                return 1;
            }
            if (loop.Normal.SideRatio <= 1e-5f || loop.Occluded.SideRatio <= 1e-5f)
            {
                Console.Error.WriteLine($"Loop {loop.Name} has no stereo width.");
                return 1;
            }
            if (loop.Occluded.HighBandRms > loop.Normal.HighBandRms * .55f + 1e-5f)
            {
                Console.Error.WriteLine($"Occluded loop {loop.Name} did not attenuate highs ({loop.Normal.HighBandRms:F5} -> {loop.Occluded.HighBandRms:F5}).");
                return 1;
            }
        }
        // 2) Four generative ambient stems are present as 48 kHz stereo loops.
        if (audio.ambient.LoadedStemCount != AmbientScore.StemCount)
        {
            Console.Error.WriteLine($"Loaded {audio.ambient.LoadedStemCount}/{AmbientScore.StemCount} ambient stems.");
            return 1;
        }
        for (var i = 0; i < AmbientScore.StemCount; i++)
        {
            var info = audio.ambient.StemFormat((AmbientMood)i);
            if (!info.Is48kStereo || info.SideRatio <= 1e-5f || info.Peak <= .01f || info.Rms <= .001f)
            {
                Console.Error.WriteLine($"Ambient stem {(AmbientMood)i} is not a full 48 kHz stereo buffer.");
                return 1;
            }
        }
        // 3) Play every normal and occluded cue once.
        foreach (var (kind, cue) in audio.cues)
        {
            using var normalVoice = cue.CreateInstance();
            using var filteredVoice = audio.occludedCues[kind].CreateInstance();
            normalVoice.Volume = .3f;
            filteredVoice.Volume = .3f;
            normalVoice.Play();
            filteredVoice.Play();
            if (normalVoice.State != SoundState.Playing || filteredVoice.State != SoundState.Playing)
            {
                Console.Error.WriteLine($"Playback did not start for {kind} (normal or occluded).");
                return 1;
            }
            System.Threading.Thread.Sleep(38);
        }
        foreach (var (outcome, pair) in audio.impactCues)
        {
            audio.Silence();
            audio.Play(new Signal(NoticeKind.Hit, default, default, Banner.Freehold) { Impact = outcome },
                default, 0f, false, true, occluded: true);
            if (!pair.Normal.Info.Is48kStereo || !pair.Occluded.Info.Is48kStereo ||
                audio.lastImpactCue != outcome || !audio.lastCueOccluded ||
                audio.voices.Count != 1 || audio.voices[0].Instance.State != SoundState.Playing)
            {
                Console.Error.WriteLine($"Impact outcome {outcome} did not start its filtered voice.");
                return 1;
            }
        }
        audio.Silence();
        audio.PlayHoldFull(muted: true);
        if (audio.voices.Count != 0) return 1;
        audio.PlayHoldFull(muted: false);
        if (audio.voices.Count != 1 || audio.voices[0].Instance.State != SoundState.Playing)
        {
            Console.Error.WriteLine("Hold full did not play independently of collection.");
            return 1;
        }
        audio.Silence();
        var applied = new DriveSample(1, 0);
        void Advance(float seconds, int steps, bool inHelm = true)
        {
            for (var i = 0; i < steps; i++) audio.Update(seconds, applied, inHelm, false);
        }
        float HighestWeight(AmbientMood except)
        {
            var high = 0f;
            for (var i = 0; i < AmbientScore.StemCount; i++)
                if ((AmbientMood)i != except) high = MathF.Max(high, audio.ambient.WeightOf((AmbientMood)i));
            return high;
        }
        // 4) Ambient crossfades: every mood can lead, stems start, weights stay normalized.
        var moodCases = new (AmbientMood Mood, float Danger, float Industry)[]
        {
            (AmbientMood.CalmBelt, 0f, 0f),
            (AmbientMood.IndustrialPort, 0f, 1f),
            (AmbientMood.HighHeatDeepCut, .4f, .8f),
            (AmbientMood.HostileAlert, 1f, 0f)
        };
        foreach (var (mood, danger, industry) in moodCases)
        {
            audio.SetEnvironment(danger, industry, mood == AmbientMood.HighHeatDeepCut,
                mood == AmbientMood.IndustrialPort);
            if (audio.HullOccluded != (mood == AmbientMood.IndustrialPort))
            {
                Console.Error.WriteLine($"Environment {mood} selected the wrong hull mix.");
                return 1;
            }
            Advance(.4f, 8);
            if (audio.ambient.DominantTarget != mood || audio.ambient.WeightOf(mood) <= HighestWeight(mood) ||
                audio.ambient.StemState(mood) != SoundState.Playing || audio.ambient.WeightSum > 1.001f)
            {
                Console.Error.WriteLine($"Ambient mood {mood} did not lead after crossfade (weight {audio.ambient.WeightOf(mood):F3}, sum {audio.ambient.WeightSum:F3}, state {audio.ambient.StemState(mood)}).");
                return 1;
            }
        }
        audio.SetMood(AmbientMood.CalmBelt, 0f, 0f);
        // 5) Listener-relative stereo panning and hull-occlusion selection.
        audio.Silence();
        audio.SetHullOcclusion(false);
        audio.Play(NoticeKind.Beam, 1f, false, 1f, 0f, -.8f);
        if (audio.voices.Count != 1 || audio.lastCueKind != NoticeKind.Beam || Math.Abs(audio.lastCuePan + .8f) > 1e-4f ||
            Math.Abs(audio.voices[0].Instance.Pan + .8f) > .08f)
        {
            Console.Error.WriteLine("Direct stereo panning did not reach the cue voice.");
            return 1;
        }
        audio.Silence();
        var leftSignal = new Signal(NoticeKind.Shot, new System.Numerics.Vector2(-600, 0),
            new System.Numerics.Vector2(0, 0), Banner.Freehold) { Impact = ImpactOutcome.Hull };
        var listener = new System.Numerics.Vector2(0, 0);
        audio.Play(leftSignal, listener, 5f, false, false);
        if (audio.voices.Count != 1 || audio.lastCuePan > -.80f || audio.lastCuePan < -.83f)
        {
            Console.Error.WriteLine($"Listener-relative pan clamp was {audio.lastCuePan:F3}, expected -0.82.");
            return 1;
        }
        audio.Silence();
        audio.Play(leftSignal, listener, 6f, false, false, true);
        if (!audio.lastCueOccluded || audio.voices.Count != 1)
        {
            Console.Error.WriteLine("Explicit occluded signal play did not select the filtered cue.");
            return 1;
        }
        audio.Silence();
        audio.Update(.24f, applied, true, false);
        var preOccludedDrive = audio.drive;
        audio.SetHullOcclusion(true);
        if (!audio.HullOccluded || audio.drive is null || ReferenceEquals(audio.drive, preOccludedDrive) ||
            audio.drive.State != SoundState.Playing)
        {
            Console.Error.WriteLine("SetHullOcclusion(true) did not swap the sustained loops while playing.");
            return 1;
        }
        audio.Play(leftSignal, listener, 7f, false, false);
        if (!audio.lastCueOccluded)
        {
            Console.Error.WriteLine("Persistent hull occlusion did not select the filtered spatial cue.");
            return 1;
        }
        audio.Silence();
        var occludedDrive = audio.drive;
        audio.SetHullOcclusion(false);
        if (audio.HullOccluded || audio.drive is null || ReferenceEquals(audio.drive, occludedDrive))
        {
            Console.Error.WriteLine("SetHullOcclusion(false) did not restore the unfiltered loops.");
            return 1;
        }
        // 6) Foreground saturation, critical slot, ducking.
        audio.Update(.24f, applied, true, false);
        var persistent = audio.drive;
        for (var i = 0; i < 18; i++) audio.Play(NoticeKind.Beam, i * .12f, false);
        foreach (var kind in new[] { NoticeKind.Shot, NoticeKind.Scan, NoticeKind.Collect, NoticeKind.Break, NoticeKind.Trade })
            audio.Play(kind, 3, false);
        if (audio.voices.Count != ForegroundLimit - 1 || persistent?.State != SoundState.Playing ||
            audio.bed?.State != SoundState.Playing ||
            audio.ambient.StemState(AmbientMood.CalmBelt) != SoundState.Playing)
        {
            Console.Error.WriteLine($"Mixer saturation: {audio.voices.Count} slots, drive {persistent?.State}, ambience {audio.bed?.State}, score {audio.ambient.StemState(AmbientMood.CalmBelt)}.");
            return 1;
        }
        audio.Play(NoticeKind.Dock, 3, false);
        if (audio.voices.Count != ForegroundLimit || !audio.voices.Any(item => item.Critical) || audio.duckLeft <= 0)
        {
            Console.Error.WriteLine("The critical berth cue did not get a slot or duck the ambience.");
            return 1;
        }
        // 7) Conservative peak budget across foreground cues, brake, loops and ambient stems.
        var cueBound = MaxCueGain * ForegroundLimit * audio.cuePeak;
        var brakeBound = MaxBrakeGain * audio.brakePeak;
        var driveBound = MaxDriveGain * audio.drivePeak;
        var bedBound = MaxBedGain * audio.bedPeak;
        var musicBound = MaxMusicGain * audio.ambient.MaxStemPeak;
        var sampleBound = cueBound + brakeBound + driveBound + bedBound + musicBound;
        if (sampleBound >= .8f || audio.ambient.WeightSum > 1.001f)
        {
            Console.Error.WriteLine($"Peak budget exceeded: {sampleBound:F3} (cues {cueBound:F3}, brake {brakeBound:F3}, drive {driveBound:F3}, bed {bedBound:F3}, score {musicBound:F3}, weights {audio.ambient.WeightSum:F3}).");
            return 1;
        }
        // 8) Immediate mute and resume, including loops and every stem.
        audio.Update(.016f, applied, true, true);
        if (persistent?.State != SoundState.Stopped || audio.bed?.State != SoundState.Stopped ||
            audio.voices.Count != 0 || audio.ambient.AnyAudible ||
            audio.ambient.StemState(AmbientMood.CalmBelt) != SoundState.Stopped)
        {
            Console.Error.WriteLine("Mute left a foreground, loop or ambient stem playing.");
            return 1;
        }
        audio.Update(.05f, applied, true, false);
        if (persistent?.State != SoundState.Playing ||
            audio.ambient.StemState(AmbientMood.CalmBelt) != SoundState.Playing)
        {
            Console.Error.WriteLine("The persistent drive or ambient score could not resume after mute.");
            return 1;
        }
        // 9) Granular mix controls clamp and reach the voice and score gains.
        audio.Silence();
        audio.MasterLevel = 2f;
        audio.EffectsLevel = -.4f;
        audio.DriveLevel = 3f;
        audio.BedLevel = 2f;
        audio.MusicLevel = -1f;
        audio.UiLevel = 2f;
        if (audio.MasterLevel != 1f || audio.EffectsLevel != 0f || audio.DriveLevel != 1f ||
            audio.BedLevel != 1f || audio.MusicLevel != 0f || audio.UiLevel != 1f)
        {
            Console.Error.WriteLine("Granular mix levels did not clamp to 0..1.");
            return 1;
        }
        audio.MasterLevel = .8f;
        audio.EffectsLevel = .5f;
        audio.UiLevel = .4f;
        audio.Play(NoticeKind.Info, 10f, false);
        var uiVolume = audio.voices.Count == 1 ? audio.voices[0].Instance.Volume : -1f;
        if (Math.Abs(uiVolume - MaxCueGain * .8f * .5f * .4f) > .002f)
        {
            Console.Error.WriteLine($"UI/radio cue gain was {uiVolume:F3}, expected {MaxCueGain * .8f * .5f * .4f:F3}.");
            return 1;
        }
        audio.Silence();
        audio.Play(NoticeKind.Beam, 11f, false);
        var effectVolume = audio.voices.Count == 1 ? audio.voices[0].Instance.Volume : -1f;
        if (Math.Abs(effectVolume - .15f * .8f * .5f) > .002f)
        {
            Console.Error.WriteLine($"Effects cue gain was {effectVolume:F3}, expected {.15f * .8f * .5f:F3}.");
            return 1;
        }
        audio.Silence();
        audio.MasterLevel = 1f;
        audio.EffectsLevel = 1f;
        audio.MusicLevel = 0f;
        audio.Update(.1f, applied, true, false);
        if (audio.ambient.AnyAudible)
        {
            Console.Error.WriteLine("MusicLevel 0 left the ambient score audible.");
            return 1;
        }
        audio.MusicLevel = 1f;
        audio.UiLevel = 1f;
        audio.Update(.1f, applied, true, false);
        if (audio.ambient.StemState(AmbientMood.CalmBelt) != SoundState.Playing)
        {
            Console.Error.WriteLine("MusicLevel 1 did not restart the ambient score.");
            return 1;
        }
        audio.Silence();
        Console.WriteLine($"Started all 13 base cues and 13 hull-occluded variants, four distinct impact cues and the hold-full cue at 48 kHz stereo; four generative ambient stems crossfade across moods; listener-relative panning, occlusion loop swaps, five regular foreground slots plus one critical slot, two persistent loops, granular mix controls, and immediate mute/resume verified. Conservative peak budget {20 * Math.Log10(sampleBound):0.0} dBFS before device output ({sampleBound:F3} linear).");
        return 0;
    }

    public void Dispose()
    {
        if (!unavailable) Silence();
        ambient?.Dispose();
        ambient = null;
        drive?.Dispose();
        bed?.Dispose();
        driveSound?.Dispose();
        driveOccludedSound?.Dispose();
        bedSound?.Dispose();
        bedOccludedSound?.Dispose();
        brakeSound?.Dispose();
        brakeOccludedSound?.Dispose();
        foreach (var cue in cues.Values) cue.Dispose();
        foreach (var cue in occludedCues.Values) cue.Dispose();
        foreach (var pair in impactCues.Values)
        {
            pair.Normal.Sound.Dispose();
            pair.Occluded.Sound.Dispose();
        }
        impactCues.Clear();
        holdFullSound?.Dispose();
        cues.Clear();
        occludedCues.Clear();
        cueFormats.Clear();
        occludedCueFormats.Clear();
        last.Clear();
        serials.Clear();
    }
}

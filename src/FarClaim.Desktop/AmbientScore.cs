using Microsoft.Xna.Framework.Audio;

namespace FarClaim.Desktop;

public enum AmbientMood
{
    CalmBelt,
    IndustrialPort,
    HighHeatDeepCut,
    HostileAlert
}

internal readonly record struct AudioBufferInfo(int Rate, AudioChannels Channels, int Frames, int Bytes, float Peak,
    float Rms, float SideRatio, float HighBandRms)
{
    public bool Is48kStereo => Rate == AudioSynth.Rate && Channels == AudioChannels.Stereo && Bytes == Frames * 4 &&
        Frames > 0;
}

// Shared 48 kHz stereo buffer plumbing: measurement, occlusion filtering, and SoundEffect construction.
internal static class AudioSynth
{
    internal const int Rate = 48000;
    internal const int Channels = 2;
    internal const int BytesPerFrame = 4;

    internal static SoundEffect Build(short[] frames, out AudioBufferInfo info)
    {
        info = Measure(frames, Rate, AudioChannels.Stereo);
        var bytes = new byte[frames.Length * sizeof(short)];
        for (var i = 0; i < frames.Length; i++)
        {
            var value = frames[i];
            bytes[i * 2] = (byte)value;
            bytes[i * 2 + 1] = (byte)(value >> 8);
        }
        return new SoundEffect(bytes, Rate, AudioChannels.Stereo);
    }

    internal static AudioBufferInfo Measure(short[] frames, int rate = Rate, AudioChannels channels = AudioChannels.Stereo)
    {
        var frameCount = frames.Length / 2;
        var peak = 0f;
        double sumL = 0, sumR = 0, sumSide = 0, sumMid = 0, sumHigh = 0;
        var hpL1 = Biquad.HighPass(1500f, .707f);
        var hpL2 = Biquad.HighPass(1500f, .707f);
        var hpR1 = Biquad.HighPass(1500f, .707f);
        var hpR2 = Biquad.HighPass(1500f, .707f);
        for (var i = 0; i < frameCount; i++)
        {
            var l = frames[i * 2] / 32768f;
            var r = frames[i * 2 + 1] / 32768f;
            peak = MathF.Max(peak, MathF.Max(MathF.Abs(l), MathF.Abs(r)));
            sumL += l * l;
            sumR += r * r;
            var side = l - r;
            var mid = l + r;
            sumSide += side * side;
            sumMid += mid * mid;
            var hpL = hpL2.Process(hpL1.Process(l));
            var hpR = hpR2.Process(hpR1.Process(r));
            sumHigh += hpL * hpL + hpR * hpR;
        }
        if (frameCount == 0) return new AudioBufferInfo(rate, channels, 0, 0, 0, 0, 0, 0);
        var rms = (float)Math.Sqrt((sumL + sumR) / (frameCount * 2));
        var sideRatio = (float)(sumSide / Math.Max(sumMid, 1e-12));
        var highBandRms = (float)Math.Sqrt(sumHigh / (frameCount * 2));
        return new AudioBufferInfo(rate, channels, frameCount, frames.Length * sizeof(short), peak, rms,
            sideRatio, highBandRms);
    }

    // Vacuum / hull-conducted variant: cascaded 12 dB/oct low-pass at 440 Hz, one filter per channel.
    internal static short[] Occlude(short[] frames)
    {
        var output = new short[frames.Length];
        var frameCount = frames.Length / 2;
        var left = Biquad.LowPass(440f, .707f);
        var left2 = Biquad.LowPass(440f, .707f);
        var right = Biquad.LowPass(440f, .707f);
        var right2 = Biquad.LowPass(440f, .707f);
        for (var i = 0; i < frameCount; i++)
        {
            var l = left.Process(left2.Process(frames[i * 2] / 32768f));
            var r = right.Process(right2.Process(frames[i * 2 + 1] / 32768f));
            output[i * 2] = (short)Math.Clamp(MathF.Round(l * 32768f), short.MinValue, short.MaxValue);
            output[i * 2 + 1] = (short)Math.Clamp(MathF.Round(r * 32768f), short.MinValue, short.MaxValue);
        }
        return output;
    }

    private struct Biquad
    {
        private readonly float b0, b1, b2, a1, a2;
        private float x1, x2, y1, y2;

        private Biquad(float b0, float b1, float b2, float a1, float a2)
        {
            this.b0 = b0;
            this.b1 = b1;
            this.b2 = b2;
            this.a1 = a1;
            this.a2 = a2;
            x1 = x2 = y1 = y2 = 0;
        }

        public static Biquad LowPass(float cutoffHz, float q)
        {
            var w0 = MathF.Tau * cutoffHz / Rate;
            var cos = MathF.Cos(w0);
            var alpha = MathF.Sin(w0) / (2f * q);
            var a0 = 1f + alpha;
            return new Biquad(((1f - cos) * .5f) / a0, (1f - cos) / a0, ((1f - cos) * .5f) / a0,
                (-2f * cos) / a0, (1f - alpha) / a0);
        }

        public static Biquad HighPass(float cutoffHz, float q)
        {
            var w0 = MathF.Tau * cutoffHz / Rate;
            var cos = MathF.Cos(w0);
            var alpha = MathF.Sin(w0) / (2f * q);
            var a0 = 1f + alpha;
            return new Biquad(((1f + cos) * .5f) / a0, -(1f + cos) / a0, ((1f + cos) * .5f) / a0,
                (-2f * cos) / a0, (1f - alpha) / a0);
        }

        public float Process(float x)
        {
            var y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1;
            x1 = x;
            y2 = y1;
            y1 = y;
            return y;
        }
    }
}

// Four-stem generative hard-SF dark synth score. Each stem is an 8 second seamless stereo loop, synthesized at
// 48 kHz from periodic partials, rhythm patterns and circularly filtered noise, then crossfaded by mood.
internal sealed class AmbientScore : IDisposable
{
    internal const int StemCount = 4;
    internal const int LoopSeconds = 8;
    internal const float CrossfadeRate = .9f;

    private readonly SoundEffect?[] sounds = new SoundEffect?[StemCount];
    private readonly SoundEffectInstance?[] voices = new SoundEffectInstance?[StemCount];
    private readonly AudioBufferInfo[] formats = new AudioBufferInfo[StemCount];
    private readonly float[] weights = new float[StemCount];
    private readonly float[] targets = new float[StemCount];
    private AmbientMood mood = AmbientMood.CalmBelt;
    private float danger, industry;
    private bool disposed;

    internal AmbientScore()
    {
        try
        {
            var rng = new Random(0x5C0AE);
            for (var i = 0; i < StemCount; i++)
            {
                var frames = AmbientSynth.Render((AmbientMood)i, rng);
                sounds[i] = AudioSynth.Build(frames, out formats[i]);
                voices[i] = sounds[i]!.CreateInstance();
                voices[i]!.IsLooped = true;
                voices[i]!.Volume = 0;
            }
            ComputeTargets();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal int LoadedStemCount
    {
        get
        {
            var count = 0;
            for (var i = 0; i < StemCount; i++)
                if (sounds[i] is not null && voices[i] is not null && formats[i].Is48kStereo) count++;
            return count;
        }
    }

    internal float MaxStemPeak
    {
        get
        {
            var peak = 0f;
            for (var i = 0; i < StemCount; i++) peak = MathF.Max(peak, formats[i].Peak);
            return peak;
        }
    }

    internal float WeightSum
    {
        get
        {
            var sum = 0f;
            for (var i = 0; i < StemCount; i++) sum += weights[i];
            return sum;
        }
    }

    internal bool AnyAudible
    {
        get
        {
            for (var i = 0; i < StemCount; i++)
                if (weights[i] > .0005f || voices[i]?.State == SoundState.Playing) return true;
            return false;
        }
    }

    internal AudioBufferInfo StemFormat(AmbientMood stem) => formats[(int)stem];
    internal float WeightOf(AmbientMood stem) => weights[(int)stem];
    internal float TargetOf(AmbientMood stem) => targets[(int)stem];
    internal SoundState StemState(AmbientMood stem) => voices[(int)stem]?.State ?? SoundState.Stopped;
    internal AmbientMood Mood => mood;

    internal AmbientMood DominantTarget
    {
        get
        {
            var index = 0;
            for (var i = 1; i < StemCount; i++)
                if (targets[i] > targets[index]) index = i;
            return (AmbientMood)index;
        }
    }

    internal void SetMood(AmbientMood nextMood, float nextDanger, float nextIndustry)
    {
        mood = Enum.IsDefined(nextMood) ? nextMood : AmbientMood.CalmBelt;
        danger = float.IsFinite(nextDanger) ? Math.Clamp(nextDanger, 0f, 1f) : 0f;
        industry = float.IsFinite(nextIndustry) ? Math.Clamp(nextIndustry, 0f, 1f) : 0f;
        ComputeTargets();
    }

    private void ComputeTargets()
    {
        float calm, port, heat, hostile;
        var d = danger;
        var ind = industry;
        switch (mood)
        {
            case AmbientMood.CalmBelt:
                calm = 1f - .45f * d;
                port = .16f + .42f * ind;
                heat = .12f + .42f * MathF.Max(d, ind * .5f);
                hostile = .10f + .60f * d;
                break;
            case AmbientMood.IndustrialPort:
                calm = .22f + .30f * (1f - ind);
                port = 1f;
                heat = .18f + .38f * ind + .22f * d;
                hostile = .10f + .68f * d;
                break;
            case AmbientMood.HighHeatDeepCut:
                calm = .10f + .20f * (1f - d);
                port = .14f + .34f * ind;
                heat = 1f + .18f * ind + .12f * d;
                hostile = .14f + .62f * d;
                break;
            default:
                calm = .07f + .12f * (1f - d);
                port = .12f + .28f * ind;
                heat = .16f + .50f * d + .15f * ind;
                hostile = 1f;
                break;
        }
        var sum = calm + port + heat + hostile;
        targets[0] = calm / sum;
        targets[1] = port / sum;
        targets[2] = heat / sum;
        targets[3] = hostile / sum;
    }

    internal void Update(float seconds, float gain, bool muted)
    {
        if (disposed) return;
        for (var i = 0; i < StemCount; i++)
        {
            var voice = voices[i];
            if (voice is null) continue;
            if (muted || gain <= 0f)
            {
                weights[i] = 0f;
                if (voice.State != SoundState.Stopped) voice.Stop();
                continue;
            }
            if (seconds > 0f)
            {
                var step = 1f - MathF.Exp(-seconds * CrossfadeRate);
                weights[i] += (targets[i] - weights[i]) * step;
            }
            var volume = Math.Clamp(gain * weights[i], 0f, 1f);
            voice.Volume = volume;
            voice.Pitch = 0f;
            if (volume > .0004f && voice.State == SoundState.Stopped) voice.Play();
            else if (volume <= .0004f && voice.State != SoundState.Stopped) voice.Stop();
        }
    }

    internal void Silence()
    {
        for (var i = 0; i < StemCount; i++)
        {
            weights[i] = 0f;
            var voice = voices[i];
            if (voice is not null && voice.State != SoundState.Stopped) voice.Stop();
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        for (var i = 0; i < StemCount; i++)
        {
            voices[i]?.Dispose();
            voices[i] = null;
            sounds[i]?.Dispose();
            sounds[i] = null;
            weights[i] = 0f;
        }
    }
}

internal static class AmbientSynth
{
    private const int Rate = AudioSynth.Rate;
    private const int Frames = Rate * AmbientScore.LoopSeconds;
    private const float Tau = MathF.Tau;
    private const float StepEpsilon = 1e-5f;

    private static readonly float[] TargetPeaks = [.20f, .22f, .24f, .25f];

    // Every partial frequency is a multiple of 1/8 Hz, so it completes an integer number of cycles in the 8 s loop.
    internal static short[] Render(AmbientMood mood, Random rng)
    {
        var left = new float[Frames];
        var right = new float[Frames];
        switch (mood)
        {
            case AmbientMood.CalmBelt: RenderCalmBelt(left, right, rng); break;
            case AmbientMood.IndustrialPort: RenderIndustrialPort(left, right, rng); break;
            case AmbientMood.HighHeatDeepCut: RenderHighHeatDeepCut(left, right, rng); break;
            default: RenderHostileAlert(left, right, rng); break;
        }
        return Finish(left, right, TargetPeaks[(int)mood]);
    }

    private static void RenderCalmBelt(float[] left, float[] right, Random rng)
    {
        var washL = PeriodicNoise(rng, 520f, false);
        var washR = PeriodicNoise(rng, 520f, false);
        ReadOnlySpan<float> freqs = [36.75f, 73.375f, 110.125f, 146.875f, 220.125f, 261.625f, 329.875f];
        ReadOnlySpan<float> amps = [.09f, .115f, .08f, .06f, .04f, .028f, .018f];
        ReadOnlySpan<float> phases = [.2f, 1.1f, 2.5f, .7f, 3.4f, 4.1f, 5.2f];
        for (var i = 0; i < Frames; i++)
        {
            var t = i / (float)Rate;
            var swell = .72f + .18f * MathF.Sin(Tau * .125f * t) + .10f * MathF.Sin(Tau * .375f * t + 1.3f);
            var shimmer = .55f + .45f * MathF.Sin(Tau * .25f * t + .4f);
            float l = 0, r = 0;
            for (var j = 0; j < freqs.Length; j++)
            {
                var phase = Tau * freqs[j] * t + phases[j];
                var detune = j < 2 ? .125f : .25f;
                l += amps[j] * MathF.Sin(phase);
                r += amps[j] * MathF.Sin(phase + Tau * detune * t + .14f + .05f * j);
            }
            l = l * swell + washL[i] * .042f * shimmer;
            r = r * swell + washR[i] * .042f * (.35f + .65f * shimmer);
            left[i] = l;
            right[i] = r;
        }
    }

    private static void RenderIndustrialPort(float[] left, float[] right, Random rng)
    {
        var steamL = PeriodicNoise(rng, 2200f, true);
        var steamR = PeriodicNoise(rng, 2200f, true);
        var throbNoise = PeriodicNoise(rng, 300f, false);
        ReadOnlySpan<float> pattern =
        [
            146.875f, 0f, 174.875f, 220.125f, 0f, 293.625f, 220.125f, 146.875f,
            146.875f, 0f, 196.125f, 246.875f, 0f, 293.625f, 246.875f, 174.875f,
            146.875f, 0f, 174.875f, 220.125f, 293.625f, 0f, 220.125f, 174.875f,
            146.875f, 196.125f, 220.125f, 0f, 293.625f, 246.875f, 220.125f, 0f
        ];
        const float stepSeconds = .25f;
        for (var i = 0; i < Frames; i++)
        {
            var t = i / (float)Rate;
            var lowSwell = .75f + .25f * MathF.Sin(Tau * .125f * t);
            var pulse = MathF.Pow(MathF.Max(0f, MathF.Sin(Tau * 1.5f * t)), 8f);
            var l = .10f * MathF.Sin(Tau * 55.125f * t) + .045f * MathF.Sin(Tau * 110.125f * t + .4f);
            var r = .10f * MathF.Sin(Tau * 55.125f * t) + .045f * MathF.Sin(Tau * 110.125f * t + .55f);
            l = l * lowSwell + (.11f * MathF.Sin(Tau * 73.375f * t) + .11f * throbNoise[i]) * pulse;
            r = r * lowSwell + (.11f * MathF.Sin(Tau * 73.375f * t + .08f) + .11f * throbNoise[i]) * pulse;
            var stepPosition = t / stepSeconds;
            var stepIndex = ((int)stepPosition) & 31;
            var frac = stepPosition - MathF.Floor(stepPosition);
            var note = pattern[stepIndex];
            if (note > 0f)
            {
                var env = MathF.Pow(MathF.Max(0f, MathF.Sin(MathF.PI * frac)), 2f) * MathF.Exp(-2.6f * frac);
                var localT = frac * stepSeconds;
                var pan = (stepIndex & 1) == 0 ? .72f : 1.28f;
                l += .085f * env * pan * MathF.Sin(Tau * note * localT);
                r += .085f * env * (2f - pan) * MathF.Sin(Tau * (note + .25f) * localT + .12f);
                l += .024f * env * pan * MathF.Sin(Tau * (note * 2f) * localT + .07f);
                r += .024f * env * (2f - pan) * MathF.Sin(Tau * (note * 2f + .5f) * localT + .31f);
            }
            var steam = .026f * (.35f + .65f * pulse);
            l += steamL[i] * steam;
            r += steamR[i] * steam;
            left[i] = l;
            right[i] = r;
        }
    }

    private static void RenderHighHeatDeepCut(float[] left, float[] right, Random rng)
    {
        var sizzleL = PeriodicNoise(rng, 1700f, true);
        var sizzleR = PeriodicNoise(rng, 1700f, true);
        var pressureNoise = PeriodicNoise(rng, 320f, false);
        for (var i = 0; i < Frames; i++)
        {
            var t = i / (float)Rate;
            var slow = .78f + .22f * MathF.Sin(Tau * .125f * t + .9f);
            var pressure = MathF.Pow(MathF.Max(0f, MathF.Sin(Tau * 2f * t)), 10f);
            var sub = .14f * MathF.Sin(Tau * 36.75f * t) + .10f * MathF.Sin(Tau * 55.125f * t + .2f) +
                .05f * MathF.Sin(Tau * 73.5f * t + 1.1f);
            var subR = .14f * MathF.Sin(Tau * 36.75f * t + .08f) + .10f * MathF.Sin(Tau * 55.125f * t + .34f) +
                .05f * MathF.Sin(Tau * 73.5f * t + 1.24f);
            var l = sub * slow + .05f * MathF.Sin(Tau * 110.125f * t + 2.2f) +
                .045f * MathF.Sin(Tau * 116.875f * t + .6f) + .03f * MathF.Sin(Tau * 146.875f * t + 4.1f);
            var r = subR * slow + .05f * MathF.Sin(Tau * 110.125f * t + 2.45f) +
                .045f * MathF.Sin(Tau * 116.875f * t + .82f) + .03f * MathF.Sin(Tau * 146.875f * t + 4.3f);
            var thump = (.12f * MathF.Sin(Tau * 55.125f * t + .3f) + .15f * pressureNoise[i]) * pressure;
            l += thump * .8f;
            r += thump * .84f;
            var sizzle = .028f * (.5f + .5f * MathF.Sin(Tau * .25f * t + 1.1f)) * (.35f + .65f * pressure);
            l += sizzleL[i] * sizzle;
            r += sizzleR[i] * sizzle;
            left[i] = l;
            right[i] = r;
        }
    }

    private static void RenderHostileAlert(float[] left, float[] right, Random rng)
    {
        var alertL = PeriodicNoise(rng, 1900f, true);
        var alertR = PeriodicNoise(rng, 1900f, true);
        ReadOnlySpan<float> alarm =
        [
            311.125f, 0f, 440.125f, 0f, 466.25f, 0f, 311.125f, 0f,
            440.125f, 0f, 311.125f, 466.25f, 0f, 440.125f, 0f, 0f
        ];
        const float stepSeconds = .125f;
        for (var i = 0; i < Frames; i++)
        {
            var t = i / (float)Rate;
            var tension = .8f + .2f * MathF.Sin(Tau * .25f * t + 2.1f);
            var pulse = MathF.Pow(MathF.Max(0f, MathF.Sin(Tau * 1f * t)), 14f);
            var l = (.08f * MathF.Sin(Tau * 55.125f * t + .5f) + .05f * MathF.Sin(Tau * 73.375f * t + 1.7f)) * tension;
            var r = (.08f * MathF.Sin(Tau * 55.125f * t + .72f) + .05f * MathF.Sin(Tau * 73.375f * t + 1.92f)) * tension;
            var stepPosition = t / stepSeconds;
            var stepIndex = ((int)stepPosition) & 15;
            var frac = stepPosition - MathF.Floor(stepPosition);
            var note = alarm[stepIndex];
            if (note > 0f)
            {
                var env = MathF.Pow(MathF.Max(0f, MathF.Sin(MathF.PI * frac)), 2f) * MathF.Exp(-3.2f * frac);
                var localT = frac * stepSeconds;
                var pan = (stepIndex & 1) == 0 ? 1.15f : .85f;
                l += .065f * env * pan * MathF.Sin(Tau * note * localT);
                r += .065f * env * (2f - pan) * MathF.Sin(Tau * (note + .25f) * localT + .11f);
                l += .025f * env * pan * MathF.Sin(Tau * (note * .5f) * localT + .05f);
                r += .025f * env * (2f - pan) * MathF.Sin(Tau * (note * .5f) * localT + .17f);
            }
            l += alertL[i] * .06f * pulse;
            r += alertR[i] * .06f * pulse;
            left[i] = l;
            right[i] = r;
        }
    }

    // White noise through a one-pole filter, warmed over one full cycle so the loop point is continuous.
    private static float[] PeriodicNoise(Random rng, float cutoffHz, bool highPass)
    {
        var white = new float[Frames];
        for (var i = 0; i < Frames; i++) white[i] = rng.NextSingle() * 2f - 1f;
        var filtered = new float[Frames];
        var pole = 1f - MathF.Exp(-Tau * cutoffHz / Rate);
        var state = 0f;
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < Frames; i++)
            {
                state += pole * (white[i] - state);
                if (pass == 1) filtered[i] = highPass ? white[i] - state : state;
            }
        }
        double energy = 0;
        for (var i = 0; i < Frames; i++) energy += filtered[i] * filtered[i];
        var rms = (float)Math.Sqrt(energy / Frames);
        if (rms > StepEpsilon)
        {
            var scale = 1f / rms;
            for (var i = 0; i < Frames; i++) filtered[i] *= scale;
        }
        return filtered;
    }

    private static short[] Finish(float[] left, float[] right, float targetPeak)
    {
        var peak = 0f;
        for (var i = 0; i < Frames; i++)
            peak = MathF.Max(peak, MathF.Max(MathF.Abs(left[i]), MathF.Abs(right[i])));
        var gain = peak > StepEpsilon ? targetPeak / peak : 0f;
        var output = new short[Frames * 2];
        for (var i = 0; i < Frames; i++)
        {
            output[i * 2] = (short)Math.Clamp(MathF.Round(left[i] * gain * 32768f), short.MinValue, short.MaxValue);
            output[i * 2 + 1] = (short)Math.Clamp(MathF.Round(right[i] * gain * 32768f), short.MinValue, short.MaxValue);
        }
        return output;
    }
}

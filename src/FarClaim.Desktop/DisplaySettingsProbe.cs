using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Settings > Display & Comfort owns the bloom backend now. The probe clicks the real control,
    // checks that each mode builds a working backend, and round-trips the choice through settings.json.
    private void ProbeBloomSetting(Action<string> click)
    {
        var control = hotspots.Single(item => item.Label == "BLOOM");
        if (ForcedBloom is not null)
        {
            if (control.Enabled) throw new InvalidOperationException("FAR_CLAIM_BLOOM did not lock the Settings bloom control.");
            Console.WriteLine($"Bloom setting locked by FAR_CLAIM_BLOOM={ForcedBloom}.");
            return;
        }
        if (settings.BloomMode != 0 || BloomCaption != "BLOOM · OFF")
            throw new InvalidOperationException($"Bloom should default to off, observed {BloomCaption}.");
        string[] expected = ["SOFT", "SHADER", "OFF"];
        foreach (var name in expected)
        {
            click("BLOOM");
            PrepareEmissiveBloom();
            if (BloomCaption != $"BLOOM · {name}" || (emissiveBloom is null) != (name == "OFF"))
                throw new InvalidOperationException($"Bloom {name} built the wrong backend: {BloomCaption}.");
            if (emissiveBloom is { } bloom && !bloom.Probe())
                throw new InvalidOperationException($"Bloom {name} backend failed its readback.");
        }

        var path = Path.Combine(probeDirectory!, "probe.settings.json");
        new GameSettings { BloomMode = 2 }.Save(path);
        if (GameSettings.Load(path).BloomMode != 2) throw new InvalidOperationException("Bloom mode did not round-trip.");
        File.WriteAllText(path, JsonSerializer.Serialize(new { BloomMode = 9 }));
        if (GameSettings.Load(path).BloomMode != 2) throw new InvalidOperationException("Out-of-range bloom mode was not clamped.");
        File.WriteAllText(path, "{}");
        if (GameSettings.Load(path).BloomMode != 0) throw new InvalidOperationException("Older settings did not default bloom off.");
        Console.WriteLine("Bloom setting cycled OFF → SOFT → SHADER → OFF with passing readbacks and persisted through settings.json.");
    }

    // Each filter mode is checked by sending known colours through the real presentation pass and
    // reading the result back: greyscale must equalise channels, contrast must widen the dim-text ratio.
    private void ProbeDisplayFilter(Action<string> click)
    {
        if (settings.DisplayFilter != 0 || PresentationFilter() is not null || DisplayFilterCaption != "FILTER · OFF")
            throw new InvalidOperationException("The display filter should default to off.");
        Color[] swatches = [new(255, 0, 0), Ink.Background, new(96, 108, 118), Ink.Dim];
        using var source = new Texture2D(GraphicsDevice, swatches.Length, 1);
        source.SetData(swatches);
        using var target = new RenderTarget2D(GraphicsDevice, swatches.Length, 1);
        var plain = Contrast(swatches[2], swatches[1]);
        foreach (var name in DisplayFilterNames.Skip(1).Append("OFF"))
        {
            click("DISPLAY FILTER");
            if (DisplayFilterCaption != $"FILTER · {name}")
                throw new InvalidOperationException($"Display filter expected {name}, showed {DisplayFilterCaption}.");
            var effect = PresentationFilter();
            if ((effect is null) != (name == "OFF")) throw new InvalidOperationException($"Display filter {name} did not load.");
            GraphicsDevice.SetRenderTarget(target);
            draw.Batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None,
                RasterizerState.CullNone, effect);
            draw.Batch.Draw(source, new Rectangle(0, 0, swatches.Length, 1), Color.White);
            draw.Batch.End();
            GraphicsDevice.SetRenderTarget(null);
            var result = new Color[swatches.Length];
            target.GetData(result);
            var grey = settings.DisplayFilter is 1 or 3;
            var contrast = settings.DisplayFilter >= 2;
            // Red's luma is 54; contrast maps it through ((54/255 - .06) / .94)^.7 = 71.
            var neutral = result.All(pixel => Math.Abs(pixel.R - pixel.G) <= 2 && Math.Abs(pixel.G - pixel.B) <= 2);
            var ratio = Contrast(result[2], result[1]);
            var correct = name switch
            {
                "OFF" => result.SequenceEqual(swatches),
                _ => neutral == grey && (grey ? Math.Abs(result[0].R - (contrast ? 71 : 54)) <= 3 : result[0].R >= 250 && result[0].G <= 2) &&
                     (contrast ? ratio > plain * 1.3f && Luminance(result[1]) <= Luminance(swatches[1]) : Math.Abs(ratio - plain) < plain * .2f)
            };
            Console.WriteLine($"Display filter {name}: red→{result[0]}, panel→{result[1]}, dim label {plain:0.00}:1→{ratio:0.00}:1.");
            if (!correct) throw new InvalidOperationException($"Display filter {name} produced the wrong colours.");
        }

        var path = Path.Combine(probeDirectory!, "probe.settings.json");
        new GameSettings { DisplayFilter = 3 }.Save(path);
        if (GameSettings.Load(path).DisplayFilter != 3) throw new InvalidOperationException("Display filter did not round-trip.");
        File.WriteAllText(path, JsonSerializer.Serialize(new { DisplayFilter = -4 }));
        if (GameSettings.Load(path).DisplayFilter != 0) throw new InvalidOperationException("Out-of-range display filter was not clamped.");
        // The next cockpit frame is captured through the combined filter; frame 35 switches it off again.
        settings.DisplayFilter = 3;
        captureNext = "153-display-filter-grey-contrast";
    }

    // WCAG 2 relative luminance and contrast ratio.
    private static float Luminance(Color color)
    {
        static float Linear(byte channel)
        {
            var value = channel / 255f;
            return value <= .04045f ? value / 12.92f : MathF.Pow((value + .055f) / 1.055f, 2.4f);
        }
        return .2126f * Linear(color.R) + .7152f * Linear(color.G) + .0722f * Linear(color.B);
    }

    private static float Contrast(Color a, Color b)
    {
        var (light, dark) = (Luminance(a), Luminance(b));
        if (light < dark) (light, dark) = (dark, light);
        return (light + .05f) / (dark + .05f);
    }
}

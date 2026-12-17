using System.Text.Json;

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
}

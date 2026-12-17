using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Heat reads in three bands so the warning comes before the thrust limit, not at it: 70% is HIGH,
    // 90% is CRITICAL with a rim that pulses about 1.5 times a second (steady under reduced motion, and
    // well under the 3 Hz flash limit). The band word is printed too, so colour is never the only cue.
    private const float HeatHigh = 70f;
    private const float HeatCritical = 90f;
    private const int HoldBays = 12;
    private const float HeatRimHz = 1.5f;

    private static int HeatBand(float heat) => heat >= HeatCritical ? 2 : heat >= HeatHigh ? 1 : 0;

    private float HeatRimAlpha(float heat, float time) =>
        HeatBand(heat) < 2 ? 0f : reducedMotion || settings.LowFlash ? .8f : .55f + .45f * MathF.Sin(time * MathF.Tau * HeatRimHz);

    private void DrawHeatGauge(Ship ship, bool thermal, float x, float y)
    {
        const float width = 209;
        var band = HeatBand(ship.Heat);
        var color = thermal || band == 2 ? Ink.Red : band == 1 ? Ink.Mix(Ink.Amber, Ink.Red, .4f) : Ink.Amber;
        Gauge(band switch { 2 => "HEAT · CRITICAL", 1 => "HEAT · HIGH", _ => "HEAT" }, $"{ship.Heat:0}%", x, y, ship.Heat / 100, color);
        var bar = y + 20;
        // Band strip under the bar, with ticks at the two thresholds.
        draw.Rect(x + width * HeatHigh / 100, bar + 12, width * (HeatCritical - HeatHigh) / 100, 2, Ink.Alpha(Ink.Amber, 170));
        draw.Rect(x + width * HeatCritical / 100, bar + 12, width * (100 - HeatCritical) / 100, 2, Ink.Alpha(Ink.Red, 200));
        foreach (var mark in new[] { HeatHigh, HeatCritical })
            draw.Rect(x + width * mark / 100 - .5f, bar - 2, 1, 16, Ink.Alpha(mark == HeatHigh ? Ink.Amber : Ink.Red, 190));
        var rim = HeatRimAlpha(ship.Heat, worldTime);
        if (rim > 0) draw.AaRect(x - 2, bar - 2, width + 4, 15, Ink.Alpha(Ink.Red, (int)(255 * rim)), 1.5f);
    }

    // The hold reads as bays: each of the twelve fills with the colours of what it holds, in load order,
    // and a full bay gets a bright lip. An overloaded hold is outlined in red.
    private void DrawHoldBays(Ship ship, float x, float y)
    {
        const float width = 209;
        const float height = 11;
        const float gap = 2;
        var capacity = Math.Max(1, ship.Capacity);
        var bay = (width + gap) / HoldBays - gap;
        Span<(float From, float To, Color Color)> spans = stackalloc (float, float, Color)[Catalog.Materials.Length];
        var count = 0;
        var start = 0f;
        foreach (var material in Catalog.Materials)
        {
            var share = (float)ship.Cargo[material] / capacity;
            if (share <= 0) continue;
            spans[count++] = (start, Math.Min(1, start + share), Procedural.Materials[(int)material]);
            start += share;
        }
        for (var i = 0; i < HoldBays; i++)
        {
            var left = x + i * (bay + gap);
            float from = (float)i / HoldBays, to = (float)(i + 1) / HoldBays;
            draw.Rect(left, y, bay, height, Ink.Line);
            foreach (var span in spans[..count])
            {
                var a = Math.Max(from, span.From);
                var b = Math.Min(to, span.To);
                if (b <= a) continue;
                draw.Rect(left + (a - from) * HoldBays * bay, y, (b - a) * HoldBays * bay, height, span.Color);
            }
            if (start >= to - 1e-4f) draw.Rect(left, y, bay, 1.5f, Ink.Alpha(Ink.Text, 200));
        }
        if (ship.Cargo.Total > ship.Capacity) draw.AaRect(x - 2, y - 2, width + 4, height + 4, Ink.Red, 1.5f);
    }

    private static int FullBays(Ship ship) => (int)MathF.Floor(ship.Cargo.Total * HoldBays / (float)Math.Max(1, ship.Capacity) + 1e-4f);
}

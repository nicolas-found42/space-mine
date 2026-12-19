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

    private static readonly Vector2 FlightScope = new(119, 798);

    private void DrawFlightDials(Ship ship, Sector sector)
    {
        // Leave the lane below the counters clear for concurrent fault and thermal warnings.
        var at = FlightScope;
        DrawRadar(at, sector, ship);
        var speed = ship.Velocity.Length();
        var heading = CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(ship.Heading)));
        var speedText = $"{speed:000}";
        draw.Head(speedText, 213, 747, TextSizeInside(draw.Display, speedText, 47, 84, 53), Ink.Text);
        draw.Text("U/S", 302, 772, 14, Ink.Dim);
        draw.Center($"HDG {heading:000}", new(594, 822), 15, Ink.Text);
        DrawTrimmed(ship.Name, 214, 805, 128, 16, Ink.Dim);
        DrawTrimmed(DriveMode(ship), 214, 834, 124, 14, Ink.Dim);

        var hull = ship.HitPoints / ship.MaximumHull;
        var shield = ship.MaximumShield == 0 ? 0 : ship.Shield / ship.MaximumShield;
        var hullColor = ImpactGaugeTint(ImpactOutcome.Hull, hull < .3f ? Ink.Red : Ink.Mint);
        var shieldColor = ImpactGaugeTint(ImpactOutcome.Shield, Cyan);
        Ring(70, hull, hullColor);
        Ring(61, shield, shieldColor);
        DrawMark(Mark.Security, new(369, 761), 11, hullColor);
        DrawMark(Mark.Patrol, new(369, 818), 11, shieldColor);
        draw.Text("HULL", 391, 753, 14, hullColor);
        draw.Text("SHIELD", 391, 810, 14, shieldColor);
        var hullReadout = $"{ship.HitPoints:0}/{ship.MaximumHull}";
        var shieldReadout = $"{ship.Shield:0}/{ship.MaximumShield}";
        draw.Text(hullReadout, 359, 775, TextSizeInside(draw.Mono, hullReadout, 21, 116, 28), Ink.Text);
        draw.Text(shieldReadout, 359, 832, TextSizeInside(draw.Mono, shieldReadout, 21, 116, 28), Ink.Text);

        const int meters = 738;
        var headingCenter = new Vector2(594, 780);
        var bow = X(Campaign.Unit(ship.Heading));
        var side = new Vector2(-bow.Y, bow.X);
        draw.Circle(headingCenter, 36, Ink.BorderBright, 2);
        for (var i = 0; i < 12; i++)
        {
            var axis = X(Campaign.Unit(i * MathF.Tau / 12));
            draw.Line(headingCenter + axis * 34, headingCenter + axis * (i % 3 == 0 ? 44 : 39), Ink.Dim, 2);
        }
        draw.Polyline([headingCenter - bow * 15 - side * 13, headingCenter + bow * 22,
            headingCenter - bow * 15 + side * 13, headingCenter], Cyan, 3, true);
        // Bearings use the same world axes as the scope and are separate from the velocity pip.
        var bearing = leadDirection;
        var tint = leadDirection != null ? Ink.Red : Ink.Amber;
        if (bearing == null)
        {
            var destination = LockedGate(ship) ?? CutterTarget?.Position;
            if (destination == null && SortieTaskFor(ship, sector) == SortieTask.Survey)
                destination = sector.Rocks.MinBy(rock => System.Numerics.Vector2.DistanceSquared(rock.Position, ship.Position))?.Position;
            if (destination is { } target && target != ship.Position) bearing = Vector2.Normalize(X(target - ship.Position));
        }
        if (bearing is { } arrow)
        {
            var cross = new Vector2(-arrow.Y, arrow.X);
            var tip = headingCenter + arrow * 36;
            draw.Polyline([tip + arrow * 13 - cross * 8, tip, tip + arrow * 13 + cross * 8], tint, 4);
        }
        if (speed > 1) draw.Circle(headingCenter + X(ship.Velocity) / speed * 32, 4, Ink.Mint, 4);
        var load = ship.Cargo.Total / (float)Math.Max(1, ship.Capacity);
        var heat = HeatBand(ship.Heat);
        var holdColor = load > 1 ? Ink.Red : load == 1 ? Ink.Amber : Cyan;
        var heatColor = heat == 2 ? Ink.Red : heat == 1 ? Ink.Amber : Cyan;
        Counter(meters, 748, ship.Packed.Total == 0 ? "HOLD" : $"HOLD +{ship.Packed.Total} V",
            $"{ship.Cargo.Total}/{ship.Capacity} T", holdColor, Mark.Depot);
        Counter(meters, 795, heat == 2 ? "CRITICAL" : heat == 1 ? "HIGH" : "HEAT",
            $"{ship.Heat:0}%", heatColor, Mark.Core);
        Strip(778, load, holdColor);
        Strip(825, ship.Heat / 100, heatColor);
        if (heat == 2) draw.AaRect(meters - 2, 823, 225, 9, Ink.Alpha(Ink.Red, (int)(255 * HeatRimAlpha(ship.Heat, worldTime))), 2);

        void Ring(float radius, float fraction, Color color)
        {
            const float start = -MathF.PI / 2;
            draw.Circle(at, radius, Ink.Line, 6);
            draw.Arc(at, radius, start, MathF.Tau * Math.Clamp(fraction, 0, 1), color, 6);
        }

        void Strip(int y, float fraction, Color color)
        {
            draw.Rect(meters, y, 221, 5, Ink.Line);
            draw.Rect(meters, y, 221 * Math.Clamp(fraction, 0, 1), 5, color);
            for (var i = 1; i < 10; i++) draw.Rect(meters + i * 22, y, 2, 5, Ink.Background);
        }

        void Counter(int x, int y, string name, string value, Color color, Mark glyph)
        {
            DrawMark(glyph, new(x + 9, y + 13), 9, color);
            draw.Text(name, x + 26, y + 5, TextSizeInside(draw.Mono, name, 16, 97, 21), Ink.Dim);
            draw.Right(value, x + 221, y, TextSizeInside(draw.Mono, value, 21, 95, 27), Ink.Text);
        }
    }
}

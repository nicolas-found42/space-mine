using System.Numerics;
using FarClaim.Core;
using Microsoft.Xna.Framework;
using Vector2 = Microsoft.Xna.Framework.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Heat reads in three bands so the warning comes before the thrust limit, not at it: 70% is high,
    // 90% is critical with a rim that pulses about 1.5 times a second (steady under reduced motion, and
    // well under the 3 Hz flash limit). The band is printed too, so colour is never the only cue.
    private const float HeatHigh = 70f;
    private const float HeatCritical = 90f;
    private const float HeatRimHz = 1.5f;

    private static int HeatBand(float heat) => heat >= HeatCritical ? 2 : heat >= HeatHigh ? 1 : 0;

    private float HeatRimAlpha(float heat, float time) =>
        HeatBand(heat) < 2 ? 0f : reducedMotion || settings.LowFlash ? .8f : .55f + .45f * MathF.Sin(time * MathF.Tau * HeatRimHz);

    private static readonly Vector2 FlightScope = new(102, 802);
    // The pilot plate and the action card share a top and a bottom edge.
    private static readonly Rectangle PilotPlate = new(32, 733, 692, 138);
    private static readonly Rectangle SystemsPlate = new(736, 733, 248, 138);
    private static readonly Rectangle ActionCard = new(996, 733, 412, 138);
    // One warning at a time, in the lane under the shield.
    private static readonly Rectangle WarningLane = new(330, 843, 180, 22);

    // The same plate serves free flight and the expanded cockpit, so opening commands never moves a reading.
    private void DrawInstruments(Ship ship, Sector sector, bool detailed)
    {
        Surface(PilotPlate);
        DrawRadar(FlightScope, sector, ship);
        DrawScopeBearing(ship, sector);

        const int motion = 184;
        var speed = ship.Velocity.Length();
        var rated = Campaign.DescribeFlight(ship.Hull, ship.Fit, ship.Payload).MaximumSpeed;
        draw.Text("SPEED", motion, 747, 14, Ink.Dim);
        draw.Text(DriveMode(ship), motion + 118 - draw.Body.Measure(DriveMode(ship), 14), 747, 14, Ink.Dim);
        var reading = $"{speed:0}";
        draw.Head(reading, motion, 764, 38, Ink.Text);
        draw.Text("u/s", motion + draw.Display.Measure(reading, 38) + 6, 783, 14, Ink.Dim);
        Meter(motion, 813, 118, 4, speed / rated, speed > rated ? Ink.Amber : Ink.Text);
        // A tick marks the fastest speed a berth accepts.
        draw.Rect(motion + 118 * Math.Min(1, Campaign.MaximumDockSpeed / rated), 810, 2, 10, Ink.Mint);
        draw.Text($"HDG {CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(ship.Heading))):000}", motion, 826, 14, Ink.Dim);

        const int health = 336;
        const int stores = 540;
        var hull = ship.HitPoints / ship.MaximumHull;
        var hullTint = hull < .3f || hudBump > .15f ? Ink.Red : hull < .65f ? Ink.Amber : Ink.Mint;
        Gauge("HULL", $"{ship.HitPoints:0}/{ship.MaximumHull}", health, 747, hull, ImpactGaugeTint(ImpactOutcome.Hull, hullTint));
        Gauge("SHIELD", $"{ship.Shield:0}/{ship.MaximumShield}", health, 796,
            ship.MaximumShield == 0 ? 0 : ship.Shield / ship.MaximumShield, ImpactGaugeTint(ImpactOutcome.Shield, Cyan));
        var load = ship.Cargo.Total / (float)Math.Max(1, ship.Capacity);
        Gauge(ship.Packed.Total == 0 ? "HOLD" : $"HOLD +{ship.Packed.Total} V", $"{ship.Cargo.Total}/{ship.Capacity} T", stores, 747, load,
            load > 1 ? Ink.Red : load >= 1 ? Ink.Amber : Ink.Text);
        DrawHeatGauge(ship, stores, 796);

        // The lane shows one thing: a subsystem fault, then a brownout, then an overheated module.
        if (ship.Fault != Subsystem.None) DrawFaultReadout(ship);
        else if (!DrawPowerWarning(ship) && (ship.OverheatMask != 0 || ship.RepairPaste > 0))
            draw.Text(ship.OverheatMask != 0 ? $"{BitOperations.PopCount((uint)ship.OverheatMask)} OVERHEATED" : $"PASTE {ship.RepairPaste}",
                health, 846, 14, ship.OverheatMask != 0 ? Ink.Red : Ink.Dim);
        if (detailed) DrawSystems(ship);
    }

    private const float GaugeWidth = 168;

    private void Gauge(string label, string readout, float x, float y, float amount, Color color)
    {
        if (probeDirectory is not null && draw.Body.Measure(label, 14) + draw.Body.Measure(readout, 16) > GaugeWidth - 6)
            throw new InvalidOperationException($"The cockpit gauge {label} could not fit its reading {readout}.");
        draw.Text(label, x, y, 14, Ink.Dim);
        draw.Right(readout, x + GaugeWidth, y - 2, 16, color == Ink.Red ? Ink.Red : Ink.Text);
        Meter(x, y + 24, GaugeWidth, 8, amount, color);
    }

    // The word stays HEAT in every band. The number, the colour and the two threshold ticks carry the state.
    private void DrawHeatGauge(Ship ship, float x, float y)
    {
        var band = HeatBand(ship.Heat);
        var output = FlightPerformance.ThrustOutput(ship.Heat);
        Gauge("HEAT", $"{ship.Heat:0}%", x, y, ship.Heat / 100, band == 2 || output < .995f ? Ink.Red : band == 1 ? Ink.Amber : Ink.Text);
        foreach (var mark in new[] { HeatHigh, HeatCritical })
            draw.Rect(x + GaugeWidth * mark / 100 - 1, y + 21, 2, 14, mark == HeatHigh ? Ink.Amber : Ink.Red);
        var rim = HeatRimAlpha(ship.Heat, worldTime);
        if (rim > 0) draw.RoundOutline(new((int)x - 4, (int)y + 20, (int)GaugeWidth + 8, 16), 4, Ink.Alpha(Ink.Red, (int)(255 * rim)), 1.5f);
        if (output < .995f) draw.Text($"THRUST LIMITED TO {output:0%}", x, 846, 14, Ink.Red);
        else if (band > 0) draw.Text(band == 2 ? "CRITICAL" : "HIGH", x, 846, 14, band == 2 ? Ink.Red : Ink.Amber);
    }

    // Settings the pilot changes in flight. They matter while commands are open, so they stay out of free flight.
    private void DrawSystems(Ship ship)
    {
        Surface(SystemsPlate);
        const int left = 752;
        const int right = 968;
        var nameSize = Math.Clamp(24 * (right - left) / Math.Max(1, draw.Display.Measure(ship.Name, 24)), 18, 24);
        var fit = draw.Display.Fit(ship.Name, nameSize, right - left);
        draw.Head(fit == ship.Name.Length ? ship.Name : ship.Name[..Math.Max(0, fit - 1)] + "…", left, 743, nameSize, Ink.Text);
        DrawTrimmed(Catalog.Ship(ship.Hull).Name, left, 771, right - left, 14, Ink.Dim);
        var shed = Campaign.Suspended(ship);
        Row(798, "ASSIST", Bind.FlightAssist, flightAssist.ToString().ToUpperInvariant(), Ink.Text);
        Row(820, "POWER", Bind.Power, ship.Fit.Tune.Power.ToString().ToUpperInvariant(), Ink.Text);
        Row(842, "HEAT GUARD", null, shed == HeatGuard.Manual ? "CLEAR" : shed.ToString().ToUpperInvariant(), shed == HeatGuard.Manual ? Ink.Text : Ink.Red);

        void Row(int y, string label, string? bind, string value, Color tint)
        {
            draw.Text(label, left, y, 14, Ink.Dim);
            if (bind is not null && !controllerActive && !ship.Docked)
                draw.Text(Shortcut(bind), left + 86, y, 14, Ink.Faint);
            draw.Right(value, right, y, 14, tint);
        }
    }

    // A chevron on the scope rim points at the locked hostile, or else at the current objective.
    private void DrawScopeBearing(Ship ship, Sector sector)
    {
        var bearing = leadDirection;
        if (bearing == null)
        {
            var destination = GuideToBerth(SortieTaskFor(ship, sector))
                ? System.Numerics.Vector2.Zero : LockedGate(ship) ?? CutterTarget?.Position;
            if (destination == null && SortieTaskFor(ship, sector) == SortieTask.Survey)
                destination = sector.Rocks.MinBy(rock => System.Numerics.Vector2.DistanceSquared(rock.Position, ship.Position))?.Position;
            if (destination is { } target && target != ship.Position) bearing = Vector2.Normalize(X(target - ship.Position));
        }
        if (bearing is not { } arrow) return;
        var cross = new Vector2(-arrow.Y, arrow.X);
        var tip = FlightScope + arrow * 63;
        draw.Polyline([tip - arrow * 6 - cross * 6, tip, tip - arrow * 6 + cross * 6], leadDirection != null ? Ink.Red : Ink.Amber, 3);
    }
}

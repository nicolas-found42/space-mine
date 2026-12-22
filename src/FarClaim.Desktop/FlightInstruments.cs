using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static bool CombatInterrupt(Ship ship) =>
        !ship.Docked && Campaign.SubsystemOffline(ship, Subsystem.Gun);

    private static bool ScanAvailable(Ship ship) => ship.ScanCooldown == 0 && !Campaign.PowerShed(ship, Slot.Scanner);

    private void DrawSurveyAction(Ship ship, Sector sector, bool detailed)
    {
        var rock = sector.Rocks.MinBy(r => System.Numerics.Vector2.DistanceSquared(r.Position, ship.Position));
        var delta = rock == null ? default : rock.Position - ship.Position;
        var bearing = CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(MathF.Atan2(delta.Y, delta.X))));
        var reach = campaign.SurveyReach * FlightPerformance.ThrustOutput(ship.Heat);
        var ready = ScanAvailable(ship);
        var tint = ready ? Ink.Amber : Ink.Dim;
        var cone = campaign.State.DirectionalScan;
        var outside = rock != null && delta.LengthSquared() > reach * reach;
        var turn = cone && rock != null && System.Numerics.Vector2.Dot(delta, Campaign.Unit(ship.Heading)) <
            delta.Length() * MathF.Cos(Campaign.ScanHalfAngle);
        var prompt = Campaign.PowerShed(ship, Slot.Scanner) ? "Scanner unpowered" :
            ship.ScanCooldown > 0 ? $"Scan in {ship.ScanCooldown / (float)Campaign.TicksPerSecond:0.0} s" :
            "Scan for seams";
        var mode = cone ? "CONE" : "360";
        var label = outside ? $"NEAREST ROCK · {MathF.Ceiling(delta.Length() - reach):0} U BEYOND REACH" :
            turn ? $"NEAREST ROCK · TURN TO {bearing:000} DEG" :
            rock == null ? $"SURVEY {mode} · {reach:0} U" :
            $"NEAREST ROCK · {delta.Length():0} OF {reach:0} U · BRG {bearing:000}";
        if (controllerActive && !detailed && ready && !outside && !turn && rock != null)
            label = settings.OnboardingEnabled && !FirstSaleComplete
                ? $"FIRST JOB · BRING HOME {Campaign.FirstSaleTons} T"
                : $"ROCK IN RANGE · {delta.Length():0} U";
        DrawTrimmed(label, 1015, 745, 366, 14, outside ? Ink.Amber : Ink.Dim);
        if (rock != null && reach > 0) Meter(1015, 767, 366, 4, 1 - Math.Min(delta.Length() / reach, 1), outside ? Ink.Red : Ink.Text);
        Control(new(1015, 780, 366, 44), "SURVEY SCAN", () => pendingSurvey = true,
            ready && !ship.Docked && !campaign.State.TacticalPaused && !planningPaused && !RadialOpen,
            style: ControlStyle.Primary, shortcut: ready && !controllerActive ? ScanKey : null,
            visible: controllerActive && ready ? $"Press {ScanKey} · {prompt}" : prompt, accessibleText: ready ? $"Press {ScanKey} to scan" : prompt, yHitOffset: FlightHudOffset,
            disabledReason: ready ? "Return to flight" : prompt);
        draw.Center(MovementHint, new(1198, 836), TextSizeInside(draw.Body, MovementHint, 14, 366, 20), Ink.Dim);
        // The scanner and radar share one world scale and orientation.
        var scope = FlightScope;
        var radius = Math.Min(50, reach / RadarUnitsPerPixel);
        var start = cone ? ship.Heading - Campaign.ScanHalfAngle : 0;
        if (radius > 0)
            draw.Arc(scope, radius, start, cone ? 2 * Campaign.ScanHalfAngle : MathF.Tau, tint, 2);
        if (rock != null && delta.LengthSquared() > 0)
        {
            var point = scope + Vector2.Normalize(X(delta)) * Math.Min(50, delta.Length() / RadarUnitsPerPixel);
            draw.Circle(point, 3, Ink.Background, 4);
            draw.Circle(point, 3, tint, 3);
        }
    }

    private void DrawLocalInstruments(Ship ship)
    {
        if (ship.Docked || RadialOpen || compressedContacts || showHelm) return;
        var center = Project(ship.Position);
        var offline = CombatInterrupt(ship);
        var bow = X(Campaign.Unit(ship.Heading));
        if (offline && !gimbalLeadPresented)
        {
            var point = center + bow * (pilotHit.Width * .5f + 44);
            if (Reserve(Around(point, 16), 3))
            {
                draw.Circle(point, 12, Ink.Background, 5, 24);
                draw.Circle(point, 12, Ink.Red, 2, 24);
                DrawMark(Mark.Lock, point, 7, Ink.Red);
            }
        }
        if (!offline && (mining != null || LockedGate(ship) != null ||
            SortieTaskFor(ship, campaign.Local) != SortieTask.Survey)) return;
        if (!offline)
        {
            var rock = campaign.Local.Rocks.MinBy(r => System.Numerics.Vector2.DistanceSquared(r.Position, ship.Position));
            if (rock != null && rock.Position != ship.Position)
                DrawHeadingArc(center, bow, X(System.Numerics.Vector2.Normalize(rock.Position - ship.Position)));
            return;
        }
        var label = OfflineLabel(ship);
        var width = (int)MathF.Ceiling(draw.Body.Measure(label, 21)) + 52;
        for (var side = 1; side >= -1; side -= 2)
        {
            var at = (int)center.Y + side * (pilotHit.Height / 2 + 64);
            var box = new Rectangle((int)center.X - width / 2, at - 38, width, 76);
            if (!Reserve(box, 6)) continue;
            Fill(box, Instrument);
            Frame(box, Ink.Red, 2);
            draw.Center(label, new(box.Center.X, at - 29), 21, Ink.Red);
            var action = $"Evade with {ThrustKey}";
            draw.Center(action, new(box.Center.X, at + 7), TextSizeInside(draw.Body, action, 17, width - 18, 23), Ink.Text);
            draw.Line(new(center.X, at - side * 38), new(center.X, at - side * 54), Ink.Red, 2);
            presentedFault = label;
            faultAtSight = true;
            return;
        }
    }

    private void DrawHeadingArc(Vector2 center, Vector2 bow, Vector2 bearing)
    {
        const float radius = 66;
        if (!FlightSafe.Contains(Around(center, radius + 8))) return;
        var angle = MathF.Atan2(bow.Y, bow.X);
        var delta = MathHelper.WrapAngle(MathF.Atan2(bearing.Y, bearing.X) - angle);
        var start = angle + Math.Min(delta, 0);
        draw.Arc(center, radius, start, Math.Abs(delta), Ink.Alpha(Ink.Background, 167), 6, 40);
        draw.Arc(center, radius, start, Math.Abs(delta), Ink.Amber, 2, 40);
        draw.Line(center + bow * 54, center + bow * 76, Ink.Text, 3);
        draw.Circle(center + bearing * radius, 6, Ink.Background, 5);
        draw.Circle(center + bearing * radius, 4, Ink.Amber, 4);
    }

    private void DrawSeamTelemetry(Vector2 center, float radius, Rock rock, Color tint)
    {
        var label = CutterBlocked ? CutterLabel : $"{rock.Units} T {ShortMaterial(rock.Material)}";
        var ship = campaign.Flagship;
        var mode = ToolLabel == "BULK" ? "BULK CUT" : ToolLabel;
        var aim = campaign.CutterAim(ActiveTool is 1 or 2 or 3);
        var intake = ship.Fit.CargoGear.Intake(ship, rock.Material);
        var room = intake == 0 && ship.Capacity > ship.Cargo.Total ? "RESERVED" : $"{intake} T FREE";
        var heads = aim.Total > 1 ? $"  {aim.Aligned}/{aim.Total} ON" : "";
        var detail = CutterBlocked ? CutterAdvice : $"{mode}{heads}  ·  {room}";
        var hot = ship.Heat >= Campaign.CutterHeatLimit * .8f;
        if (hot && !CutterBlocked) label += $" · {ship.Heat:0}% HEAT";
        var width = (int)MathF.Ceiling(Math.Max(draw.Body.Measure(label, 21) + 28, draw.Body.Measure(detail, 14) + 28));
        if (mining?.Job == MiningJob.Extracting)
        {
            var work = Campaign.SpallProgress(rock);
            // Keep the approach side open so the gauge never cuts through the beams.
            var start = ship.Heading + MathF.PI + .58f;
            const float sweep = MathF.Tau - 1.16f;
            draw.Arc(center, radius, start, sweep, Ink.Alpha(Ink.Background, 170), 6);
            draw.Arc(center, radius, start, sweep * work, tint, 5);
        }
        var offset = radius + 58;
        ReadOnlySpan<Vector2> anchors = [new(0, offset), new(0, -offset),
            new(width / 2f + offset, 0), new(-width / 2f - offset, 0)];
        foreach (var shift in anchors)
        {
            var at = (int)(center.Y + shift.Y);
            var box = new Rectangle((int)(center.X + shift.X) - width / 2, at - 35, width, 70);
            if (!Reserve(box, 5)) continue;
            var edge = Vector2.Clamp(center, new(box.Left, box.Top), new(box.Right, box.Bottom));
            draw.Line(center + Vector2.Normalize(shift) * radius, edge, tint, 2);
            Fill(box, Instrument);
            draw.Text(label, box.Left + 14, at - 26, 21, hot || CutterBlocked ? Ink.Amber : Ink.Text);
            draw.Text(detail, box.Left + 14, at + 6, 14, Ink.Dim);
            return;
        }
    }
}

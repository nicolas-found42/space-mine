using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static bool CombatInterrupt(Ship ship) =>
        !ship.Docked && Campaign.SubsystemOffline(ship, Subsystem.Gun);

    private static bool ScanAvailable(Ship ship) => ship.ScanCooldown == 0 && !Campaign.PowerShed(ship, Slot.Scanner);

    private void DrawSurveyAction(Ship ship, Sector sector)
    {
        var rock = sector.Rocks.MinBy(r => System.Numerics.Vector2.DistanceSquared(r.Position, ship.Position));
        var delta = rock == null ? default : rock.Position - ship.Position;
        var bearing = CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(MathF.Atan2(delta.Y, delta.X))));
        var reach = campaign.SurveyReach * FlightPerformance.ThrustOutput(ship.Heat);
        var ready = ScanAvailable(ship);
        var tint = ready ? Ink.Amber : Ink.Dim;
        var prompt = Campaign.PowerShed(ship, Slot.Scanner) ? "Scanner unpowered" :
            ship.ScanCooldown > 0 ? $"Scan in {ship.ScanCooldown / (float)Campaign.TicksPerSecond:0.0} s" :
            $"Press {ScanKey} to scan";
        var mode = campaign.State.DirectionalScan ? "CONE" : "360";
        var label = rock == null ? $"SURVEY  {mode}" : $"{mode}   BRG {bearing:000}   {delta.Length():0} U";
        draw.Text(label, 1100, 746, TextSizeInside(draw.Mono, label, 16, 286, 21), Ink.Text);
        Control(new(1099, 771, 290, 48), "SURVEY SCAN", () => pendingSurvey = true,
            ready && !ship.Docked && !campaign.State.TacticalPaused && !planningPaused && !RadialOpen,
            style: ControlStyle.Primary, visible: prompt, accessibleText: prompt, yHitOffset: FlightHudOffset,
            disabledReason: ready ? "Return to flight" : prompt);
        var scope = new Vector2(1053, 781);
        draw.Circle(scope, 31, Ink.Alpha(tint, 130), 2);
        draw.Circle(scope, 17, Ink.Alpha(tint, 105), 2);
        var heading = ship.Heading;
        var start = campaign.State.DirectionalScan ? heading - Campaign.ScanHalfAngle : 0;
        draw.Arc(scope, 34, start, campaign.State.DirectionalScan ? 2 * Campaign.ScanHalfAngle : MathF.Tau, tint, 3);
        draw.Line(scope, scope + X(Campaign.Unit(heading)) * 31, Cyan, 3);
        if (rock != null && reach > 0)
        {
            var at = scope + Vector2.Clamp(X(delta) * (31 / reach), new(-31), new(31));
            if (delta.Length() > reach) at = scope + Vector2.Normalize(X(delta)) * 31;
            draw.Circle(at, 4, tint, 5);
        }
        draw.Circle(scope, 2, Ink.Text, 3);
        draw.Center($"{reach:0} U", new(scope.X, 816), 12, Ink.Dim);
        draw.Text(MovementHint, 1099, 830, TextSizeInside(draw.Mono, MovementHint, 14, 290, 22), Ink.Dim);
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
        var seconds = (ship.FaultTicks + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond;
        var label = $"EVADE  /  {seconds}S";
        var width = (int)MathF.Ceiling(draw.Mono.Measure(label, 16)) + 36;
        for (var side = 1; side >= -1; side -= 2)
        {
            var at = (int)center.Y + side * (pilotHit.Height / 2 + 48);
            var box = new Rectangle((int)center.X - width / 2, at - 17, width, 34);
            if (!Reserve(box, 6)) continue;
            CutFill(box, 7, Ink.Red);
            draw.Center(label, new(box.Center.X, at - 9), 16, Ink.Background);
            draw.Line(new(center.X, at - side * 17), new(center.X, at - side * 34), Ink.Red, 2);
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
        draw.Arc(center, radius, start, Math.Abs(delta), Cyan, 2, 40);
        for (var i = 0; i < 24; i++)
        {
            var axis = X(Campaign.Unit(i * MathF.Tau / 24));
            draw.Line(center + axis * (i % 6 == 0 ? 57 : 62), center + axis * radius,
                i % 6 == 0 ? Ink.Text : Ink.Alpha(Ink.Text, 150), 2);
        }
        draw.Line(center + bow * 54, center + bow * 76, Ink.Text, 3);
        draw.Circle(center + bearing * radius, 6, Ink.Background, 5);
        draw.Circle(center + bearing * radius, 4, Ink.Amber, 4);
    }

    private void DrawSeamTelemetry(Vector2 center, float radius, Rock rock, Color tint)
    {
        var label = CutterBlocked ? CutterLabel : $"{rock.Units} T {ShortMaterial(rock.Material)}";
        var ship = campaign.Flagship;
        var mode = ActiveTool == 0 ? "BULK CUT" : CutModeNames[ActiveTool].Name;
        var detail = $"{mode}  ·  {Math.Max(0, ship.Capacity - ship.Cargo.Total)} T FREE";
        var width = (int)MathF.Ceiling(Math.Max(draw.Mono.Measure(label, 20) + 56, draw.Mono.Measure(detail, 15) + 32));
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
            CutFill(box, 6, Instrument);
            CutOutline(box, 6, tint, 1.5f);
            DrawMark(CutterBlocked ? Mark.Lock : CommodityMarks[(int)rock.Material], new(box.Left + 18, at - 12), 9, tint);
            draw.Text(label, box.Left + 37, at - 24, 20, tint);
            draw.Text(detail, box.Left + 15, at + 5, 15, Ink.Text);
            if (!CutterBlocked && ActiveTool != 3)
                draw.Rect(box.Left + 6, box.Bottom - 4, (width - 12) * Math.Clamp(rock.Fracture / Campaign.Hardness(rock), 0, 1), 4, tint);
            return;
        }
    }
}

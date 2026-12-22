using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Flight-view presentation for the combat simulation from research note 39. Each Presented flag is reset at
// the start of DrawFlight and set when its cue actually reaches the screen, so the helm probe can assert it.
internal sealed partial class FarClaimGame
{
    private bool hostileBoostPresented;
    private bool gimbalLeadPresented;
    private Vector2? leadDirection;
    private bool flakPresented;
    private string? presentedFault;
    private bool faultAtSight;

    private void ResetCombatPresentation()
    {
        hostileBoostPresented = false;
        gimbalLeadPresented = false;
        leadDirection = null;
        flakPresented = false;
        presentedFault = null;
        faultAtSight = false;
    }

    private static string OfflineLabel(Ship ship) =>
        $"{ship.Fault.ToString().ToUpperInvariant()} OFFLINE {(ship.FaultTicks + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond}S";

    // Under the shield gauge: a red strip with a countdown while a subsystem is offline, an amber one while it
    // runs degraded and needs a port.
    private void DrawFaultReadout(Ship ship)
    {
        if (faultAtSight) return;
        var offline = ship.FaultTicks > 0;
        var name = ship.Fault.ToString().ToUpperInvariant();
        var text = offline ? OfflineLabel(ship)
            : $"{name} DEGRADED · PORT";
        DrawWarning(text, offline ? Ink.Red : Ink.Amber);
        presentedFault = text;
    }

    private void DrawWarning(string text, Color tint)
    {
        Fill(WarningLane, tint);
        draw.Center(Trim(text, WarningLane.Width - 10, 14), new(WarningLane.Center.X, WarningLane.Y + 11 - 14 * draw.UiScale * .6f), 14, Ink.Background);
    }

    // Point-defence bursts from the last fifth of a second: a bright tracer to the bolt and a starburst where it
    // was downed, a dim tracer where it was missed.
    private void DrawFlak()
    {
        foreach (var burst in campaign.Flak)
        {
            var age = campaign.State.Tick - burst.Tick;
            if (age is < 0 or > 12 || !ClearFlightBounds(burst.To, 40)) continue;
            var fade = 1f - age / 13f;
            var tint = Procedural.Banners[(int)burst.Banner];
            var from = X(burst.From);
            var to = X(burst.To);
            draw.Line(from, to, Ink.Alpha(Ink.Mix(tint, Ink.Text, .5f), (int)((burst.Killed ? 210 : 110) * fade)), burst.Killed ? 1.8f : 1.1f);
            if (burst.Killed)
                for (var spoke = 0; spoke < 4; spoke++)
                {
                    var arm = Campaign.Unit(spoke * MathF.PI / 4 + burst.Tick);
                    var reach = new Vector2(arm.X, arm.Y) * (6 + 10 * (1 - fade));
                    draw.Line(to - reach, to + reach, Ink.Alpha(Ink.Amber, (int)(220 * fade)), 1.6f);
                }
            flakPresented = true;
        }
    }

    // When a hostile's lead point sits inside the gun's gimbal cone, draw the cone's edges off the bow and a lead
    // pip tied back to the locked hull: shots fired now go to the pip, not straight ahead.
    private void DrawGimbalLock(Ship ship)
    {
        if (manualGunBearing is { } bearing && !ship.Docked)
        {
            var gun = ship.Fit.Gun;
            var cone = Catalog.Gimbal(gun);
            if (cone <= 0) return;
            var offset = Campaign.ManualGunOffset(ship, gun, bearing);
            var p = Project(ship.Position + Campaign.Unit(ship.Heading + offset) * 260);
            if (!FlightSafe.Contains(p.ToPoint())) return;
            var tint = CombatInterrupt(ship) ? Ink.Red : MathF.Abs(offset) >= cone ? Ink.Amber : Ink.Mint;
            draw.Circle(p, 7, Ink.Background, 4, 16);
            draw.Circle(p, 7, tint, 2, 16);
            foreach (var side in new[] { -1f, 1f })
            {
                var edge = Campaign.Unit(ship.Heading + side * cone);
                draw.Dash(Project(ship.Position + edge * 80), Project(ship.Position + edge * 230),
                    Ink.Alpha(tint, 180), 6, 1.4f);
            }
            return;
        }
        if (campaign.AssessGimbal(ship) is not { } held || campaign.Find(held.Target) is not { } target) return;
        var pip = Project(held.Lead);
        var mark = Project(target.Position);
        if (!FlightSafe.Contains(pip.ToPoint())) return;
        var offline = CombatInterrupt(ship);
        var sight = offline ? Ink.Red : Ink.Amber;
        var reach = System.Numerics.Vector2.Distance(ship.Position, held.Lead);
        foreach (var side in new[] { -1f, 1f })
        {
            var edge = Campaign.Unit(ship.Heading + side * held.Cone);
            var from = Project(ship.Position + edge * (reach * .18f));
            var to = Project(ship.Position + edge * (reach * .86f));
            draw.Line(from, to, Ink.Alpha(sight, offline ? 157 : 190), 2);
        }
        draw.Dash(mark, pip, Ink.Alpha(Ink.Red, 150), 5, 1.4f);
        var axis = pip - Project(ship.Position);
        if (axis.LengthSquared() > 1) leadDirection = Vector2.Normalize(axis);
        if (axis.LengthSquared() > 180 * 180)
        {
            var normal = Vector2.Normalize(axis);
            var from = Project(ship.Position) + normal * 52;
            draw.Circle(from, 5, Ink.Background, 5);
            draw.Circle(from, 5, sight, 3);
            var to = pip - normal * 55;
            draw.Dash(from, to, Ink.Alpha(Ink.Background, 180), 15, 4);
            draw.Dash(from, to, offline ? Ink.Text : sight, 15, 2.8f);
            var side = new Vector2(-normal.Y, normal.X);
            var vertex = Vector2.Lerp(from, to, .65f);
            draw.Polyline([vertex - normal * 37 - side * 9, vertex - normal * 22, vertex - normal * 37 + side * 9], sight, 3);
            draw.Polyline([vertex - normal * 14 - side * 8, vertex, vertex - normal * 14 + side * 8], sight, 3);
        }
        for (var i = 0; i < 4; i++)
        {
            var axisTick = X(Campaign.Unit(i * MathHelper.PiOver2));
            draw.Line(pip + axisTick * 18, pip + axisTick * 31, Ink.Background, 6);
            draw.Line(pip + axisTick * 18, pip + axisTick * 31, sight, 3);
        }
        // The inner mark tracks the predicted intercept. The outer jaws stay on the actual hull.
        if (FlightSafe.Contains(Around(mark, 41)))
        {
            for (var i = 0; i < 4; i++)
            {
                var start = MathHelper.PiOver2 * i + .32f;
                draw.Arc(mark, 39, start, MathHelper.PiOver2 - .64f, Ink.Background, 6);
                draw.Arc(mark, 39, start, MathHelper.PiOver2 - .64f, sight, 4);
            }
        }
        draw.Circle(pip, 14, Ink.Background, 5, 24);
        draw.Circle(pip, 14, sight, 2.5f, 24);
        draw.Line(pip - new Vector2(23, 0), pip - new Vector2(8, 0), sight, 2.5f);
        draw.Line(pip + new Vector2(8, 0), pip + new Vector2(23, 0), sight, 2.5f);
        if (offline)
        {
            draw.Line(pip - new Vector2(10, -10), pip + new Vector2(10, -10), sight, 3);
            draw.Line(pip - new Vector2(10, 10), pip + new Vector2(10, 10), sight, 3);
        }
        gimbalLeadPresented = true;
    }

}

using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Flight-view presentation for the combat simulation from research note 39. Each Presented flag is reset at
// the start of DrawFlight and set when its cue actually reaches the screen, so the helm probe can assert it.
internal sealed partial class FarClaimGame
{
    private bool hostileBoostPresented;
    private bool gimbalLeadPresented;
    private bool flakPresented;
    private string? presentedFault;

    private void ResetCombatPresentation()
    {
        hostileBoostPresented = false;
        gimbalLeadPresented = false;
        flakPresented = false;
        presentedFault = null;
    }

    // Under the shield gauge: a red strip with a countdown while a subsystem is offline, an amber one while it
    // runs degraded and needs a port.
    private void DrawFaultReadout(Ship ship)
    {
        var offline = ship.FaultTicks > 0;
        var name = ship.Fault.ToString().ToUpperInvariant();
        var text = offline ? $"{name} OFFLINE {(ship.FaultTicks + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond}S"
            : $"{name} DEGRADED · PORT";
        var strip = new Rectangle(503, 841, 209, 23);
        CutFill(strip, 5, offline ? Ink.Red : Ink.Amber);
        DrawMark(Mark.Warning, new(517, 852), 7, Ink.Background);
        draw.Text(text, 534, 845, 14, Ink.Background);
        presentedFault = text;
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
            var tint = MathF.Abs(offset) >= cone ? Ink.Amber : Ink.Mint;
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
        var reach = System.Numerics.Vector2.Distance(ship.Position, held.Lead);
        foreach (var side in new[] { -1f, 1f })
        {
            var edge = Campaign.Unit(ship.Heading + side * held.Cone);
            draw.Dash(Project(ship.Position + edge * (reach * .3f)), Project(ship.Position + edge * (reach * .7f)),
                Ink.Alpha(Ink.Amber, 120), 6, 1.4f);
        }
        draw.Dash(mark, pip, Ink.Alpha(Ink.Red, 150), 5, 1.4f);
        draw.Circle(pip, 9, Ink.Background, 4, 16);
        draw.Circle(pip, 9, Ink.Amber, 2, 16);
        draw.Line(pip - new Vector2(13, 0), pip - new Vector2(5, 0), Ink.Amber, 2);
        draw.Line(pip + new Vector2(5, 0), pip + new Vector2(13, 0), Ink.Amber, 2);
        gimbalLeadPresented = true;
    }

    // Boost burns a white core well past the normal plume, so a hull closing or escaping at burst reads at a glance.
    private void DrawBoostPlume(Vector2 rear, Vector2 forward, float size, Color tint, bool player)
    {
        var length = size * (reducedMotion ? .6f : 1.05f);
        draw.Line(rear, rear - forward * length, Ink.Alpha(tint, 120), size * .09f);
        draw.Line(rear, rear - forward * (length * .72f), Ink.Alpha(Ink.Text, 190), size * .035f);
        if (!reducedMotion) draw.Glow(rear - forward * (length * .4f), size * 1.2f, Ink.Alpha(tint, 64));
        if (!player) hostileBoostPresented = true;
    }
}

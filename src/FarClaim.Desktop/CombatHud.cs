using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Flight-view presentation for the combat simulation from research note 39. Each Presented flag is reset at
// the start of DrawFlight and set when its cue actually reaches the screen, so the helm probe can assert it.
internal sealed partial class FarClaimGame
{
    private bool hostileBoostPresented;
    private bool gimbalLeadPresented;

    private void ResetCombatPresentation()
    {
        hostileBoostPresented = false;
        gimbalLeadPresented = false;
    }

    // When a hostile's lead point sits inside the gun's gimbal cone, draw the cone's edges off the bow and a lead
    // pip tied back to the locked hull: shots fired now go to the pip, not straight ahead.
    private void DrawGimbalLock(Ship ship)
    {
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

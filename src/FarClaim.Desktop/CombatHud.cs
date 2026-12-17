using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Flight-view presentation for the combat simulation from research note 39. Each Presented flag is reset at
// the start of DrawFlight and set when its cue actually reaches the screen, so the helm probe can assert it.
internal sealed partial class FarClaimGame
{
    private bool hostileBoostPresented;

    private void ResetCombatPresentation()
    {
        hostileBoostPresented = false;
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

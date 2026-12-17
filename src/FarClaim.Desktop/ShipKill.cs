using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Helm-spring impulse for a hull hit; a shield break uses three quarters. The spring clamps the view
    // offset to 4 px and reduced motion skips it entirely.
    private const float ImpactKick = 2.4f;

    private void ShowShipKill(Signal signal, ShipId lost)
    {
        // The lost hull may already be pruned from the campaign, so fall back to the pose recorded before the step.
        var (velocity, radius) = campaign.Find(lost) is { } ship ? (ship.Velocity, Campaign.ShipRadius(ship)) :
            poseBefore.TryGetValue(lost, out var pose) ? (pose.Velocity, pose.Radius) : (Numerics.Zero, 20f);
        effects.ShipKill(X(signal.From), X(velocity), radius, Procedural.Banners[(int)signal.Banner], reducedMotion || settings.LowFlash);
    }
}

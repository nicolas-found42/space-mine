using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Helm-spring impulse for a hull hit; a shield break uses three quarters. The spring clamps the view
    // offset to 4 px and reduced motion skips it entirely.
    private const float ImpactKick = 2.4f;
    private const float MaxSeparationPush = 60f;

    // A Break about a ship names the sections leaving it: one torn off a live hull, or every section a lost
    // hull still carried. Nothing explodes; each section drifts away as a piece of the same hull.
    private void ShowShipKill(Signal signal, ShipId lost)
    {
        // The lost hull is pruned from the campaign within the step, so fall back to the hull recorded before it.
        var body = campaign.Find(lost) ?? (poseBefore.TryGetValue(lost, out var pose) ? pose.Body : null);
        if (body is null || signal.Sections == 0) return;
        var reduced = reducedMotion || settings.LowFlash;
        var size = body.Id == campaign.Flagship.Id ? FlagshipHullScale(body) : Campaign.ShipRadius(body) * 2.7f;
        // A section torn off a live hull also carries the push of the blow that broke it.
        var push = Numerics.Zero;
        if (body.Alive && signal.To != signal.From)
        {
            push = signal.To - signal.From - body.Velocity;
            if (push.Length() > MaxSeparationPush) push = Numerics.Normalize(push) * MaxSeparationPush;
        }
        for (var slot = 0; slot < Campaign.SectionCount; slot++)
        {
            if ((signal.Sections & (1 << slot)) == 0) continue;
            var (image, center) = art.SectionHulk(body.Banner, body.Hull, body.Fit, (HullSection)slot);
            effects.Separate(image, center, X(body.Position), body.Heading, X(body.Velocity + push), body.TurnSpeed, size, reduced);
        }
    }
}

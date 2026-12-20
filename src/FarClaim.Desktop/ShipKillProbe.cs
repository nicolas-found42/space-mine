using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // A lost hull must not explode: its sections separate and drift with the hull's own momentum (live or
    // already pruned), a section torn off a live hull leaves alone, reduced motion keeps them calm, and a big hit
    // must nudge the view away from the shooter by at most 4 px.
    private void ProbeShipKill()
    {
        var ship = campaign.Flagship;
        var saved = (reducedMotion, settings.LowFlash, ship.Velocity, ship.TurnSpeed);
        var ghost = new ShipId(int.MaxValue - 7);
        try
        {
            reducedMotion = settings.LowFlash = false;
            var at = ship.Position + new Numerics(120, -40);
            Signal Breakup(ShipId id, byte sections = Campaign.AllSections) =>
                new(NoticeKind.Break, at, at, Banner.Cinder, Material.Alloy) { Subject = id, Sections = sections };
            (Vector2 Drift, float Spread) Drift()
            {
                var start = effects.HulkCentroid();
                var spread = effects.HulkSpread();
                for (var i = 0; i < 60; i++) effects.Update(1f / 60);
                return (effects.HulkCentroid() - start, effects.HulkSpread() - spread);
            }

            effects.Clear();
            ship.Velocity = new(300, 0);
            ship.TurnSpeed = .4f;
            ShowShipKill(Breakup(ship.Id), ship.Id);
            var (pieces, embers, spin) = (effects.Hulks, effects.Embers, effects.MaxHulkSpin());
            var (drift, spread) = Drift();
            if (pieces != Campaign.SectionCount || embers < pieces || spin <= 0 || drift.X is < 250 or > 330 ||
                MathF.Abs(drift.Y) > 60 || spread <= 4)
                throw new InvalidOperationException($"Hull sections did not drift apart with the ship: {pieces} pieces, " +
                    $"{embers} embers, drift {drift}, spread {spread}.");

            effects.Clear();
            ShowShipKill(Breakup(ship.Id, 1 << (int)HullSection.Engines), ship.Id);
            if (effects.Hulks != 1) throw new InvalidOperationException("A torn engine section left as more than one piece.");

            effects.Clear();
            var lost = new Ship
            {
                Id = ghost, Banner = Banner.Cinder, Hull = Hull.Frigate, Fit = Catalog.DefaultFit(Hull.Frigate),
                Position = at, Velocity = new(0, -200), Sector = ship.Sector
            };
            poseBefore[ghost] = new(at, 0, lost.Velocity, Campaign.ShipRadius(lost), lost);
            ShowShipKill(Breakup(ghost, Campaign.AllSections & ~(1 << (int)HullSection.Port)), ghost);
            var count = effects.Hulks;
            var (pruned, _) = Drift();
            if (count != Campaign.SectionCount - 1 || pruned.Y > -150 || MathF.Abs(pruned.X) > 50)
                throw new InvalidOperationException($"A hull pruned before the draw lost its recorded drift: {count} pieces, {pruned}.");

            reducedMotion = true;
            effects.Clear();
            ship.TurnSpeed = 0;
            ShowShipKill(Breakup(ship.Id), ship.Id);
            if (effects.Hulks != Campaign.SectionCount || effects.Embers > 2 * Campaign.SectionCount || effects.MaxHulkSpin() != 0)
                throw new InvalidOperationException("Reduced motion did not calm the separation.");

            float Kick(ImpactOutcome impact, bool reduced)
            {
                reducedMotion = reduced;
                helmShake = helmShakeVelocity = Vector2.Zero;
                RecordSignalJuice(new(NoticeKind.Hit, ship.Position - new Numerics(30, 0), ship.Position, Banner.Cinder)
                    { Subject = ship.Id, Impact = impact }, true);
                var peak = 0f;
                var first = 0f;
                for (var i = 0; i < 60; i++)
                {
                    UpdateHelmVibration(1f / 60);
                    if (i == 1) first = helmShake.X;
                    peak = MathF.Max(peak, helmShake.Length());
                }
                if (peak > 0 && first <= 0) throw new InvalidOperationException("The impact kick moved toward the shooter.");
                return peak;
            }
            var hull = Kick(ImpactOutcome.Hull, false);
            var shieldBreak = Kick(ImpactOutcome.ShieldBreak, false);
            var shield = Kick(ImpactOutcome.Shield, false);
            var calm = Kick(ImpactOutcome.Hull, true);
            if (hull is < 1.5f or > 4.001f || shieldBreak >= hull || shieldBreak < 1 || shield != 0 || calm != 0)
                throw new InvalidOperationException($"Impact kick out of range: hull {hull}, shield break {shieldBreak}, shield {shield}, reduced {calm}.");
            Console.WriteLine($"Ship kill: {pieces} hull sections drifted {drift.X:0} px in 1 s with the hull and spread {spread:0} px apart, " +
                $"no blast; pruned hull drift {pruned.Y:0}; impact kick {hull:0.0} px hull, {shieldBreak:0.0} px shield break, none when reduced.");
        }
        finally
        {
            (reducedMotion, settings.LowFlash, ship.Velocity, ship.TurnSpeed) = saved;
            poseBefore.Remove(ghost);
            effects.Clear();
            helmShake = helmShakeVelocity = Vector2.Zero;
        }
    }
}

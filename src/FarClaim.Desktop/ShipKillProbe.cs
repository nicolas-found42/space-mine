using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Fragments must leave with the lost hull's drift (live or already pruned), reduced motion must keep
    // them calm, and a big hit must nudge the view away from the shooter by at most 4 px.
    private void ProbeShipKill()
    {
        var ship = campaign.Flagship;
        var saved = (reducedMotion, settings.LowFlash, ship.Velocity);
        var ghost = new ShipId(int.MaxValue - 7);
        try
        {
            reducedMotion = settings.LowFlash = false;
            var at = ship.Position + new Numerics(120, -40);
            Signal Breakup(ShipId id) => new(NoticeKind.Break, at, default, Banner.Cinder, Material.Alloy) { Subject = id };
            Vector2 Drift()
            {
                var start = effects.WreckCentroid();
                for (var i = 0; i < 60; i++) effects.Update(1f / 60);
                return effects.WreckCentroid() - start;
            }

            effects.Clear();
            ship.Velocity = new(300, 0);
            ShowShipKill(Breakup(ship.Id), ship.Id);
            var (pieces, smoke, spin) = (effects.WreckShards, effects.SmokePuffs, effects.MaxShardSpin());
            var drift = Drift();
            if (pieces < 6 || smoke < 5 || spin <= 0 || drift.X is < 190 or > 330 || MathF.Abs(drift.Y) > 50)
                throw new InvalidOperationException($"Hull fragments did not carry the ship's drift: {pieces} shards, {smoke} puffs, drift {drift}.");

            effects.Clear();
            poseBefore[ghost] = new(at, 0, new(0, -200), 33);
            ShowShipKill(Breakup(ghost), ghost);
            var pruned = Drift();
            if (pruned.Y > -120 || MathF.Abs(pruned.X) > 50)
                throw new InvalidOperationException($"A hull pruned before the draw lost its recorded drift: {pruned}.");

            reducedMotion = true;
            effects.Clear();
            ShowShipKill(Breakup(ship.Id), ship.Id);
            if (effects.WreckShards != 4 || effects.SmokePuffs != 3 || effects.MaxShardSpin() != 0)
                throw new InvalidOperationException("Reduced motion did not calm the breakup.");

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
            Console.WriteLine($"Ship kill: {pieces} shards and {smoke} smoke puffs drifted {drift.X:0} px in 1 s with the hull; " +
                $"pruned hull drift {pruned.Y:0}; impact kick {hull:0.0} px hull, {shieldBreak:0.0} px shield break, none when reduced.");
        }
        finally
        {
            (reducedMotion, settings.LowFlash, ship.Velocity) = saved;
            poseBefore.Remove(ghost);
            effects.Clear();
            helmShake = helmShakeVelocity = Vector2.Zero;
        }
    }
}

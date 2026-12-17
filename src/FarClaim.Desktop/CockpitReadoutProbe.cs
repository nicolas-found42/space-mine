using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Final helm-probe frames: cockpit readouts that need a fresh flight scene. The last frame exits.
    private void CockpitReadoutProbe(int frame)
    {
        switch (frame)
        {
            case 73:
                campaign = Campaign.New();
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                var ship = campaign.Flagship;
                ship.Docked = false;
                ship.Velocity = default;
                ProbeHeatAndHold(ship);
                ship.Heat = 93;
                ship.Cargo = new(Ore: ship.Capacity / 4, Ice: ship.Capacity / 6, Alloy: 2);
                captureNext = "155-heat-critical-hold-bays";
                break;
            case 74:
                if (campaign.Flagship.Heat < HeatCritical - 2)
                    throw new InvalidOperationException("The heat capture frame cooled out of the critical band.");
                campaign.Flagship.Heat = 0;
                ProbeIncomingHits();
                captureNext = "156-incoming-hit-arcs";
                break;
            case 75:
                if (incomingHits.Count != 2) throw new InvalidOperationException("Incoming-hit arcs expired before their capture.");
                ProbePlateDensity();
                Navigate(Deck.Settings);
                captureNext = "157-settings-blueprint-plate";
                break;
            case 76:
                Exit();
                break;
        }
    }

    private void ProbeHeatAndHold(Ship ship)
    {
        if (HeatBand(69.9f) != 0 || HeatBand(70) != 1 || HeatBand(89.9f) != 1 || HeatBand(90) != 2 || HeatBand(100) != 2)
            throw new InvalidOperationException("Heat bands are not split at 70% and 90%.");
        var saved = (reducedMotion, settings.LowFlash);
        try
        {
            (reducedMotion, settings.LowFlash) = (false, false);
            var samples = Enumerable.Range(0, 40).Select(i => HeatRimAlpha(95, i / 40f)).ToArray();
            if (HeatRimAlpha(89, 0) != 0 || samples.Min() < .05f || samples.Max() - samples.Min() < .6f)
                throw new InvalidOperationException("The near-limit rim did not pulse above 90% heat.");
            // Count rising crossings of the midline over one second: the pulse must stay under 3 Hz.
            var rises = 0;
            for (var i = 1; i < 200; i++)
                if (HeatRimAlpha(95, (i - 1) / 200f) < .55f && HeatRimAlpha(95, i / 200f) >= .55f) rises++;
            if (rises is < 1 or > 2) throw new InvalidOperationException($"The heat rim pulsed {rises} times a second.");
            reducedMotion = true;
            if (HeatRimAlpha(95, 0) != HeatRimAlpha(95, .37f) || HeatRimAlpha(95, 0) <= 0)
                throw new InvalidOperationException("Reduced motion did not hold the heat rim steady.");
        }
        finally
        {
            (reducedMotion, settings.LowFlash) = saved;
        }
        var cargo = ship.Cargo;
        foreach (var (load, bays) in new[] { (0, 0), (ship.Capacity / 2, HoldBays / 2), (ship.Capacity, HoldBays), (ship.Capacity + 3, HoldBays + 1) })
        {
            ship.Cargo = new(Ore: load);
            if (Math.Min(FullBays(ship), HoldBays + 1) != Math.Min(bays, HoldBays + 1) && !(load > ship.Capacity && FullBays(ship) > HoldBays))
                throw new InvalidOperationException($"{load} t of {ship.Capacity} filled {FullBays(ship)} bays, expected {bays}.");
        }
        ship.Cargo = cargo;
        Console.WriteLine($"Heat bands at 70% and 90% with a {HeatRimHz} Hz rim (steady when reduced); hold reads in {HoldBays} bays.");
    }

    private void ProbeIncomingHits()
    {
        var ship = campaign.Flagship;
        var enemy = campaign.State.Ships.First(item => item.Banner == Banner.Cinder);
        enemy.Sector = enemy.Next = ship.Sector;
        enemy.Docked = false;
        var offset = new Numerics(2600, -400);
        enemy.Position = ship.Position + offset;
        Signal Hit(ShipId? source, Numerics from, ImpactOutcome impact) =>
            new(NoticeKind.Hit, ship.Position + from, ship.Position, Banner.Cinder) { Source = source, Subject = ship.Id, Impact = impact };
        void Record()
        {
            incomingHits.Clear();
            RecordIncomingHit(Hit(enemy.Id, new(20, -3), ImpactOutcome.Hull));
            RecordIncomingHit(Hit(null, new(-14, 14), ImpactOutcome.Shield));
        }

        Record();
        RecordIncomingHit(Hit(enemy.Id, new(20, -3), ImpactOutcome.Shield));
        var inner = FlightSafe;
        inner.Inflate(-IncomingInset, -IncomingInset);
        if (incomingHits.Count != 2 || IncomingArcFor(incomingHits[0]) is not { } shooterArc || IncomingArcFor(incomingHits[1]) is not { } blindArc)
            throw new InvalidOperationException($"Two off-screen sources did not give two arcs ({incomingHits.Count} recorded).");
        if (MathF.Abs(shooterArc.Angle - MathF.Atan2(offset.Y, offset.X)) > .02f || MathF.Abs(shooterArc.Edge.X - inner.Right) > 1 ||
            !incomingHits[0].Heavy)
            throw new InvalidOperationException($"The shooter's arc did not sit on the right edge toward it: angle {shooterArc.Angle}, edge {shooterArc.Edge}.");
        if (MathF.Abs(blindArc.Angle - MathF.Atan2(14, -14)) > .02f || blindArc.Edge.Y < inner.Bottom - 1 && blindArc.Edge.X > inner.Left + 1)
            throw new InvalidOperationException($"The unknown source's arc did not point back along the hit: {blindArc.Edge}.");
        enemy.Position = ship.Position + new Numerics(120, 0);
        if (IncomingArcFor(incomingHits[0]) is not null) throw new InvalidOperationException("A shooter in view still drew an edge arc.");
        enemy.Position = ship.Position + new Numerics(-2400, 0);
        if (IncomingArcFor(incomingHits[0]) is not { } moved || MathF.Abs(MathF.Abs(moved.Angle) - MathF.PI) > .02f)
            throw new InvalidOperationException("The arc did not follow the shooter to the left edge.");
        enemy.Position = ship.Position + offset;
        UpdateIncomingHits(IncomingHitSeconds + .1f);
        if (incomingHits.Count != 0) throw new InvalidOperationException("Incoming-hit arcs did not expire.");
        Record();
        ObserveIncomingHit(new(NoticeKind.Jump, ship.Position, ship.Position, ship.Banner), false);
        if (incomingHits.Count != 0) throw new InvalidOperationException("A jump kept bearings from the old sector.");
        Record();
        Console.WriteLine($"Incoming hits: shooter arc at {shooterArc.Edge.X:0},{shooterArc.Edge.Y:0} toward the shooter, unknown source at " +
            $"{blindArc.Edge.X:0},{blindArc.Edge.Y:0}; none for a shooter in view; follows, expires and clears on jump.");
    }
}

using FarClaim.Core;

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
}

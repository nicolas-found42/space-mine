using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void HelmProbe(int frame)
    {
        void Hold(int ticks, params Keys[] keys)
        {
            navCooldown = 0;
            for (var i = 0; i < ticks; i++)
                ReadInput(1d / Campaign.TicksPerSecond, new KeyboardState(keys), default, true);
        }

        switch (frame)
        {
            case 1:
                campaign = Campaign.New();
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                flightClock.Reset();
                laneLocked = false;
                toastSeconds = 0;
                campaign.Local.Rocks.Clear();
                campaign.Flagship.Position = new(500, 0);
                campaign.Flagship.Heading = 0;
                camera = X(campaign.Flagship.Position);
                Hold(45, Keys.U, Keys.OemComma, Keys.L);
                if (campaign.Flagship.Velocity is not { X: < 0, Y: < 0 } || flightAssist != FlightAssist.Free)
                    throw new InvalidOperationException("Reverse and port jets failed.");
                captureNext = "130-free";
                break;
            case 4:
                Hold(1, Keys.OemPeriod);
                if (campaign.Flagship.DriveOutput.Strafe <= 0) throw new InvalidOperationException("Starboard jet failed.");
                Hold(60, Keys.L);
                if (Math.Abs(campaign.Flagship.Velocity.Y) > 1 || flightAssist != FlightAssist.Course)
                    throw new InvalidOperationException("Course assist did not trim.");
                Console.WriteLine("U, comma, period and L produced reverse, lateral drift and automatic trim.");
                Hold(15, Keys.N, Keys.I);
                if (!campaign.Flagship.DriveOutput.Boosting) throw new InvalidOperationException("Burst failed.");
                Hold(90, Keys.I);
                if (campaign.Flagship.TravelTicks != Campaign.TravelSpool) throw new InvalidOperationException("Travel failed.");
                camera = X(campaign.Flagship.Position);
                captureNext = "131-travel";
                break;
            case 7:
                Hold(360, Keys.Back);
                if (campaign.Flagship.Velocity.Length() > 1) throw new InvalidOperationException("Retro burn failed.");
                Console.WriteLine("Boost into travel and retro stop completed.");
                Exit();
                break;
        }
    }
}

using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private readonly bool helmCapture = Environment.GetEnvironmentVariable("FAR_CLAIM_HELM_CAPTURE") == "1";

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
                Hold(1, Keys.O);
                captureNext = "132-computer";
                break;
            case 10:
                Hold(1, Keys.D1);
                Hold(1, Keys.D0);
                Hold(400);
                if (maneuver != Maneuver.Clockwise) throw new InvalidOperationException("Orbit did not latch.");
                camera = X(campaign.Flagship.Position);
                captureNext = "133-orbit";
                break;
            case 13:
                Hold(1, Keys.D0);
                Hold(1, Keys.OemPlus);
                if (maneuver != Maneuver.Counterclockwise || HoldRange != 175)
                    throw new InvalidOperationException("Orbit reversal or range trim failed.");
                Hold(1, Keys.A);
                if (maneuver != Maneuver.Manual) throw new InvalidOperationException("Pilot override failed.");
                Hold(1, Keys.D8);
                Hold(400);
                Hold(1, Keys.E);
                if (!campaign.Flagship.Docked || showHelm) throw new InvalidOperationException("Berth handoff failed.");
                Console.WriteLine("Orbit, range trim, manual takeover and berth handoff completed.");
                Hold(1);
                Hold(1, Keys.E);
                campaign.Flagship.Position = new(600, 0);
                campaign.Flagship.Heading = MathF.PI;
                campaign.Flagship.Velocity = new(320, 0);
                var rock = Campaign.New().Local.Rocks[0];
                rock.Position = new(870, 0);
                campaign.Local.Rocks.Add(rock);
                camera = X(campaign.Flagship.Position);
                toastSeconds = 0;
                captureNext = "134-brake";
                break;
            case 16:
                Hold(120, Keys.Space);
                if (campaign.Flagship.Position.X >= 710 || campaign.Flagship.Velocity.Length() > 1)
                    throw new InvalidOperationException("Braking prediction failed.");
                campaign.Flagship.Next = campaign.Flagship.Sector = new(2);
                campaign.State.Tick = 10 * Campaign.TicksPerSecond;
                campaign.Local.Rocks.Clear();
                campaign.Flagship.Position = new(0, campaign.Current!.Value.Center(0));
                camera = X(campaign.Flagship.Position);
                flightAssist = FlightAssist.Coast;
                Hold(30, Keys.Q);
                if (campaign.Flagship.Velocity.Y < 40 || campaign.Flagship.ScanCooldown == 0)
                    throw new InvalidOperationException("Survey missed thermal front.");
                captureNext = "135-current";
                break;
            case 19:
                Console.WriteLine("Crossed an active thermal front under survey.");
                Exit();
                break;
        }
    }
}

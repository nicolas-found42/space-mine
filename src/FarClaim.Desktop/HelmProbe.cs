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
                campaign = Campaign.New();
                campaign.Flagship.Docked = true;
                campaign.Of(Banner.Freehold).Credits = 9000;
                campaign.Local.Port!.Stock = new(Alloy: 54, Cells: 50);
                if (!Apply(new Commission(Hull.Escort, Catalog.Home)).Ok) throw new InvalidOperationException("Wing yard failed.");
                var member = campaign.State.Ships[^1];
                if (!Apply(new Recruit(member.Id, member.RequiredCrew)).Ok ||
                    !Apply(new Assign(member.Id, new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: campaign.Flagship.Id))).Ok)
                    throw new InvalidOperationException("Wing assignment failed.");
                Apply(new Dock());
                campaign.Flagship.Position = Campaign.Gate(Catalog.Home, new(1));
                member.Position = campaign.Flagship.Position + new System.Numerics.Vector2(0, 110);
                camera = X(campaign.Flagship.Position);
                Hold(1, Keys.C, Keys.OemOpenBrackets);
                Hold(1, Keys.OemCloseBrackets, Keys.D2);
                if (!campaign.State.Wing.Wide || campaign.State.Wing.Shape != WingShape.Column ||
                    campaign.WingReadiness().Ready != 1) throw new InvalidOperationException("Wing preview failed.");
                toastSeconds = 0;
                captureNext = "136-convoy";
                break;
            case 22:
                Hold(1, Keys.LeftShift, Keys.J);
                if (campaign.Flagship.Sector.Value != 1 || campaign.State.Ships[^1].Sector != campaign.Flagship.Sector)
                    throw new InvalidOperationException("Wing missed the jump.");
                Console.WriteLine("Formation controls and group jump matched the preview.");
                Hold(1, Keys.D5);
                Hold(1, Keys.D7);
                if (reference != Reference.Wing || maneuver != Maneuver.Match)
                    throw new InvalidOperationException("Escort lock failed.");
                campaign = Campaign.New();
                toastSeconds = 0;
                ReleaseHelm();
                var ice = campaign.Local.Rocks[0];
                ice.Material = Material.Ice;
                ice.Units = 18;
                ice.Scanned = true;
                campaign.Local.Rocks.RemoveRange(1, campaign.Local.Rocks.Count - 1);
                campaign.Flagship.Position = campaign.CloudFix(ice).Position;
                Hold(1, Keys.D3);
                Hold(1, Keys.D9);
                if (reference != Reference.Seam || maneuver != Maneuver.Hold)
                    throw new InvalidOperationException("Seam hold failed.");
                Hold(1, Keys.D4);
                Hold(1, Keys.D8);
                Hold(360, Keys.H);
                if (campaign.State.Progress.Condensed != 6 || reference != Reference.Cloud)
                    throw new InvalidOperationException("Ice tracking failed.");
                camera = X(campaign.Flagship.Position);
                captureNext = "137-skim";
                break;
            case 25:
                campaign.Local.Flotsam.Add(new() { Position = new(-900, -800), Units = 1, TicksLeft = 300 });
                Hold(1, Keys.D6, Keys.D8);
                if (reference != Reference.Cargo) throw new InvalidOperationException("Debris lock failed.");
                campaign.Local.Flotsam.Clear();
                Hold(1);
                if (showHelm || maneuver != Maneuver.Manual) throw new InvalidOperationException("Lost contact kept steering.");
                campaign.Local.Rocks.Clear();
                campaign.Flagship.Position = new(600, 0);
                campaign.Flagship.Velocity = new(0, 57);
                flightAssist = FlightAssist.Free;
                campaign.Local.Flotsam.Add(new() { Position = new(890, 0), Units = 1, TicksLeft = 800 });
                var prior = campaign.State.Progress.Collected;
                Hold(1, Keys.D6, Keys.D8);
                Hold(430);
                if (campaign.State.Progress.Collected <= prior || showHelm ||
                    System.Numerics.Vector2.Distance(campaign.Flagship.Velocity, new(0, 57)) > 3)
                    throw new InvalidOperationException($"Recovery missed inbound velocity {campaign.Flagship.Velocity}.");
                Console.WriteLine("Captured selected cargo and resumed drift within 3 u/s.");
                Hold(1, Keys.Tab);
                selectedSector = new(1);
                Hold(1, Keys.R);
                selectedSector = new(3);
                Hold(1);
                if (waypoint?.Value != 1) throw new InvalidOperationException("Waypoint not selected.");
                captureNext = "138-itinerary";
                break;
            case 28:
                Hold(1, Keys.G);
                if (deck != Deck.Cockpit || selectedJump.Value != 1 || claimCourse?.Hops != 2)
                    throw new InvalidOperationException("Itinerary did not lock first gate.");
                foreach (var target in new[] { 1, 3 })
                {
                    campaign.Local.Rocks.Clear();
                    Hold(1, Keys.D2);
                    Hold(1, Keys.D8);
                    Hold(1440);
                    Hold(1, Keys.J);
                    if (campaign.Flagship.Sector.Value != target)
                        throw new InvalidOperationException($"Missed sector {target} at {campaign.Flagship.Position}.");
                }
                if (laneLocked || claimCourse != null) throw new InvalidOperationException("Route did not finish.");
                Console.WriteLine("Matched a wing, tracked ice, released lost cargo and flew both gate approaches via a waypoint.");
                Hold(1, Keys.F10);
                Hold(1, Keys.O);
                if (deck != Deck.Help || !advancedHelm) throw new InvalidOperationException("Flight guide inaccessible.");
                captureNext = "139-guide";
                break;
            case 31:
                Exit();
                break;
        }
    }
}

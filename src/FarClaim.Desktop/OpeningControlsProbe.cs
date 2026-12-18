using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Exercise actual deck changes and inspect what was drawn on the preceding frame.
    private void OpeningControlsProbe(int frame)
    {
        void Pad(Buttons button)
        {
            navCooldown = 0;
            ReadInput(Campaign.StepTime, default, default, true, new GamePadState(default, default, 0, 0, button));
            ReadInput(0, default, default, true, new GamePadState(default, default, 0, 0, (Buttons)0));
        }

        void RequireFocus(string label)
        {
            if (focus < 0 || hotspots[focus].Label != label)
                throw new InvalidOperationException($"Expected focus on {label} in {deck}, got {focus} ({(focus >= 0 ? hotspots[focus].Label : "none")}), controller={controllerActive}.");
        }

        switch (frame)
        {
            case 0:
                modMenu = drillMenu = demoEnded = false;
                setup.Seed = 41702;
                generatedLanes = false;
                systemCount = Catalog.SectorCount;
                driftCount = 0;
                bindings = InputBindings.CreateDefault();
                settings = new GameSettings();
                draw.DrawnStrings = [];
                Navigate(Deck.FirstRun);
                Pad(Buttons.RightShoulder);
                break;
            case 2:
                RequireFocus("FIRST RUN CONTROLLER");
                Pad(Buttons.A);
                break;
            case 4:
                RequireFocus("LAUNCH EXPEDITION");
                Pad(Buttons.DPadUp);
                if (hotspots[focus].Label == "LAUNCH EXPEDITION") throw new InvalidOperationException("Cannot edit chart.");
                Pad(Buttons.RightShoulder);
                RequireFocus("LAUNCH EXPEDITION");
                Pad(Buttons.A);
                break;
            case 6:
                Expect("Press X", "The opening lost the controller survey.");
                Expect("LS up thrust", "The opening lost forward thrust.");
                Expect("LB brake", "The opening lost braking.");
                if (Shown("Q SCAN") || Shown("Q ·")) throw new InvalidOperationException("Keyboard hint leaked onto pad.");
                captureNext = "23-pad-survey";
                break;
            case 7:
                Pad(Buttons.B);
                if (laneLocked) throw new InvalidOperationException("Unrequested gate replaced the opening seam.");
                toastSeconds = 0;
                Pad(Buttons.X);
                break;
            case 8:
                Expect("Hold LT", "The cutter hint did not follow the pad.");
                Expect("closer", "Out-of-range cut gave no approach instruction.");
                if (campaign.State.Progress.Surveyed == 0) throw new InvalidOperationException("Survey did not reach the belt.");
                captureNext = "24-pad-approach";
                break;
            case 9:
                settings.GlyphFamily = "playstation";
                bindings.SwapFlightSticks = true;
                AssignFlightButton(Buttons.LeftTrigger, Buttons.X);
                campaign.Flagship.Cargo = new(Ore: 8);
                break;
            case 11:
                Expect("Hold SQUARE", "Rebound cutter lost the PlayStation glyph.");
                Expect("LS aim", "Swapped aiming stick was mislabeled.");
                Expect("RS up thrust", "Swapped movement stick was mislabeled.");
                Expect("LOAD 4 T MORE", "Partial cargo was diverted into an optional split lesson.");
                captureNext = "25-rebound-pad";
                break;
            case 12:
                ApplyKeyboardScheme(ControlScheme.KeyboardMouse);
                bindings.Set(Bind.Cut, Keys.F);
                bindings.Set(Bind.Fire, Keys.R);
                ReadInput(0, new KeyboardState(Keys.Space), default, true);
                break;
            case 14:
                Expect("Hold F", "The active cut binding was ignored.");
                Expect("LEFT/RIGHT turn", "Strafe keys were advertised as turn.");
                campaign.Flagship.Cargo = new(Ore: Campaign.FirstSaleTons);
                campaign.Flagship.Position = new(100, 0);
                campaign.Flagship.Velocity = default;
                Pad(Buttons.RightShoulder);
                break;
            case 16:
                Expect("CROSS", "Berth should show the flight binding.");
                if (Shown("AIM AT ROCK")) throw new InvalidOperationException("Cutter still requesting aim at berth.");
                Pad(Buttons.A);
                break;
            case 18:
                RequireFocus("SELL HOLD");
                if (campaign.State.Progress.Sold != 0) throw new InvalidOperationException("Docking sold cargo.");
                Pad(Buttons.A);
                break;
            case 20:
                if (!FirstSaleComplete) throw new InvalidOperationException("The confirmed sale was not made.");
                RequireFocus("CHARTERS F3");
                captureNext = "26-sale-next-action";
                break;
            case 21:
                Pad(Buttons.A);
                if (deck != Deck.Charter) throw new InvalidOperationException("Confirm did not open Charters.");
                Pad(Buttons.B);
                break;
            case 23:
                Expect("R1", "Docked station shortcut missing.");
                Expect("L1", "Award shortcut missing.");
                Pad(Buttons.RightShoulder);
                if (deck != Deck.Station) throw new InvalidOperationException("Cannot re-open Station while docked.");
                Pad(Buttons.B);
                Pad(Buttons.LeftShoulder);
                if (deck != Deck.Charter) throw new InvalidOperationException("Cannot reopen reward while docked.");
                campaign.State.Progress.Earned = (1UL << Campaign.WakeAward) | 1;
                campaign.State.Progress.Settled = 0;
                break;
            case 25:
                Pad(Buttons.RightShoulder);
                Pad(Buttons.A);
                break;
            case 27:
                if (focus >= 0 || campaign.State.Progress.Settled != 1)
                    throw new InvalidOperationException("New award inherited the previous grant focus.");
                Pad(Buttons.DPadRight);
                RequireFocus("TAKE CASH");
                Pad(Buttons.RightShoulder);
                Pad(Buttons.A);
                break;
            case 29:
                RequireFocus("TAKE CASH");
                if (campaign.State.Progress.Settled != 1) throw new InvalidOperationException("Review spent the award.");
                Pad(Buttons.DPadRight);
                RequireFocus("TAKE HUB LICENSE");
                Expect("specialization", "Hub reward effect was clipped.");
                captureNext = "27-wake-review";
                Console.WriteLine("First award passed: right enters choices, review focuses cash without spending, right selects license.");
                Console.WriteLine("Opening controls passed: RB launch focus, X survey, LT approach, failed jump, remapped SQUARE, swapped sticks, F cut hint, CROSS dock and sell, Charters focus, R1 station and L1 reward.");
                break;
            case 30:
                campaign = Campaign.New();
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                laneLocked = false;
                flightClock.Reset();
                bindings = InputBindings.CreateDefault();
                settings = new GameSettings();
                cutMode = 0;
                toastSeconds = 0;
                navCooldown = 0;
                var ice = campaign.Local.Rocks[2];
                campaign.Local.Rocks.RemoveAll(rock => rock != ice);
                ice.Scanned = true;
                ice.Position = new(600, 200);
                var ship = campaign.Flagship;
                ship.Fuel = 14;
                ship.Position = campaign.VaporCenter(ice);
                ship.Heading = MathF.Atan2(ship.Position.Y - ice.Position.Y, ship.Position.X - ice.Position.X);
                camera = X(ship.Position);
                for (var tick = 0; tick < 125; tick++)
                    ReadInput(1d / Campaign.TicksPerSecond, default, default, true, new GamePadState(default, default, 1, 0, (Buttons)0));
                break;
            case 32:
                if (campaign.Flagship.Cargo.Ice != 2 || campaign.State.Progress.Condensed != 2)
                    throw new InvalidOperationException($"Bulk trigger skimmed {campaign.Flagship.Cargo.Ice} at tick {campaign.State.Tick}, {deck}, cloud={campaign.BulkCloud()?.Units}, heat={campaign.Flagship.Heat}, cut={cutterHeld}.");
                Expect("Hold LT to skim", "Controller did not show the normal trigger in vapor.");
                Expect("FUEL ICE COLLECTED", "First collection did not explain fuel ice.");
                captureNext = "28-fuel-ice";
                break;
            case 33:
                Pad(Buttons.Y);
                break;
            case 35:
                RequireFocus("CONVERT FUEL ICE");
                captureNext = "29-fuel-options";
                break;
            case 36:
                Pad(Buttons.DPadRight);
                RequireFocus("KEEP IN HOLD");
                Pad(Buttons.A);
                if (deck != Deck.Cockpit || campaign.Flagship.Cargo.Ice != 2 || campaign.Flagship.Fuel != 14)
                    throw new InvalidOperationException("Keeping fuel ice spent cargo or stranded the player.");
                break;
            case 38:
                Pad(Buttons.Y);
                break;
            case 40:
                RequireFocus("CONVERT FUEL ICE");
                Pad(Buttons.A);
                if (campaign.Flagship.Cargo.Ice != 0 || campaign.Flagship.Fuel != 16)
                    throw new InvalidOperationException("Pad fuel conversion did not settle exactly once.");
                Console.WriteLine("Fuel ice passed: LT skimmed 2 t, Y reviewed fuel, Keep preserved cargo, A converted it to 2 fuel.");
                Pad(Buttons.B);
                break;
            case 42:
                navCooldown = 0;
                for (var tick = 0; tick < 123; tick++)
                    ReadInput(1d / Campaign.TicksPerSecond, new KeyboardState(Keys.R), default, true);
                if (campaign.Flagship.Cargo.Ice != 2) throw new InvalidOperationException("R failed to skim in Bulk.");
                break;
            case 44:
                Expect("Hold R to skim", "Keyboard vapor hint ignored Bulk.");
                if (Shown("FUEL ICE COLLECTED")) throw new InvalidOperationException("Repeated first collection tip.");
                ReadInput(0, new KeyboardState(Keys.V), default, true);
                break;
            case 46:
                RequireFocus("CONVERT FUEL ICE");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Flagship.Cargo.Ice != 0 || campaign.Flagship.Fuel != 18)
                    throw new InvalidOperationException("Keyboard conversion failed.");
                Console.WriteLine("R skimmed another 2 t. V and Enter made 2 fuel without repeating the pickup lesson.");
                campaign = Campaign.New();
                campaign.State.Progress.Sold = Campaign.FirstSaleTons;
                campaign.Flagship.Docked = true;
                campaign.Of(Banner.Freehold).Credits = 1200;
                campaign.Local.Port!.Stock = new(Alloy: 12, Cells: 8);
                Navigate(Deck.Help);
                handbookPage = HandbookPage.FirstOrder;
                break;
            case 48:
                Expect("OPEN SHIPYARD", "First order guide requires an optional refit.");
                Expect("OPEN FITTINGS", "Lost the optional fitting comparison.");
                if (!ProbeCommission(Hull.Rig, Catalog.Home).Ok)
                    throw new InvalidOperationException("Could not commission the first order fixture.");
                break;
            case 50:
                Expect("REVIEW SHIP IN FLEET", "First order guide ignored an uncrewed ship.");
                captureNext = "30-first-hire";
                break;
            case 51:
                var guide = hotspots.Single(h => h.Label == "FOLLOW FIRST ORDER STEP" && h.Enabled);
                ProbeClick(guide.Rect.Center.X, guide.Rect.Center.Y);
                break;
            case 53:
                if (deck != Deck.Fleet || selectedShip != campaign.State.Ships[^1].Id ||
                    !hotspots.Any(h => h.Label == "RECRUIT CREW" && h.Enabled))
                    throw new InvalidOperationException("First order did not open the uncrewed hull.");
                Console.WriteLine("Zero refits: Shipyard and optional Fittings available. New hull opened in Fleet with hiring enabled.");
                captureNext = "31-first-hire-fleet";
                break;
            case 54:
                ApplyKeyboardScheme(ControlScheme.KeyboardMouse);
                BeginExpedition();
                ReadInput(Campaign.StepTime * .25, new KeyboardState(Keys.Q), default, true);
                ReadInput(Campaign.StepTime, default, default, true);
                if (campaign.State.Progress.Surveyed == 0)
                    throw new InvalidOperationException("A brief survey press just after launch was lost.");
                toastSeconds = 0;
                settings.UiScalePercent = 130;
                ApplyRuntimeSettings();
                break;
            case 56:
                if (draw.DrawnStrings?.Contains("SPACE brake") != true ||
                    !draw.DrawnStrings.Contains("LEFT/RIGHT turn · W thrust"))
                    throw new InvalidOperationException("Approach clipped the brake hint.");
                captureNext = "32-approach-large";
                break;
            case 57:
                ReadInput(0, default, ProbePointer(310, 420, 0), true);
                captureNext = "32a-pointer";
                break;
            case 58:
                Expect("Mouse steers", "The active pointer scheme still named only keyboard controls.");
                Expect("Hold LMB", "The active pointer scheme lost its cut action.");

                BeginExpedition();
                navCooldown = 0;
                ReadInput(0, new KeyboardState(Keys.Q), default, true);
                Navigate(Deck.Help);
                Navigate(Deck.Cockpit);
                ReadInput(Campaign.StepTime, default, default, true);
                if (campaign.State.Progress.Surveyed != 0)
                    throw new InvalidOperationException("A stale survey escaped the cockpit.");
                navCooldown = 0;
                ReadInput(0, default, default, true, new GamePadState(default, default, 0, 0, Buttons.X));
                ReadInput(Campaign.StepTime, default, default, true);
                if (campaign.State.Progress.Surveyed == 0)
                    throw new InvalidOperationException("A controller survey between simulation steps was lost.");
                Console.WriteLine("Quick survey after launch and between ticks passed, including cancellation across decks.");
                BeginExpedition();
                navCooldown = 0;
                var fineAim = new GamePadState(default, new(.9f, .1f), 0, 0, (Buttons)0);
                for (var i = 0; i < 90; i++) ReadInput(Campaign.StepTime, default, default, true, fineAim);
                if (Math.Abs(campaign.Flagship.Heading + MathF.Atan2(.1f, .9f)) > .01f)
                    throw new InvalidOperationException($"Shallow aim snapped to {campaign.Flagship.Heading} rad.");
                Console.WriteLine($"Shallow stick aim tracked {campaign.Flagship.Heading:F3} rad.");
                BeginExpedition();
                navCooldown = 0;
                bindings.SwapFlightSticks = true;
                settings.InvertAim = true;
                ReadInput(Campaign.StepTime, default, default, true,
                    new GamePadState(new(.04f, .04f), default, 0, 0, (Buttons)0));
                if (campaign.Flagship.TurnSpeed != 0)
                    throw new InvalidOperationException("Idle aim stick drifted.");
                var inverted = new GamePadState(new(.9f, .1f), default, 0, 0, (Buttons)0);
                for (var i = 0; i < 90; i++) ReadInput(Campaign.StepTime, default, default, true, inverted);
                if (Math.Abs(campaign.Flagship.Heading - MathF.Atan2(.1f, .9f)) > .01f)
                    throw new InvalidOperationException("Swapped inverted aim lost its bearing.");
                break;
            case 59:
                campaign = Campaign.New();
                Navigate(Deck.Charter);
                operationsOpen = true;
                operationsTab = 0;
                campaign.State.Opportunities =
                [
                    new() { Id = 1, Sector = Catalog.Home, Material = Material.Cells, Units = 9,
                        RewardPerUnit = 21, Urgency = 90, DeadlineTick = 10800 },
                    new() { Id = 2, Status = OpportunityStatus.Cancelled }
                ];
                captureNext = "33-recovered";
                break;
            case 60:
                Expect("No open supply", "A resolved shortage was still advertised.");
                if (hotspots.Single(h => h.Label == "ACCEPT OPEN OBLIGATION").Enabled)
                    throw new InvalidOperationException("A resolved shortage was actionable.");
                var neighbor = Catalog.Neighbors(Catalog.Home)[0];
                campaign.At(neighbor).Port = new Port
                {
                    Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay,
                    Integrity = 170, Level = 1, SupplySeconds = 4
                };
                campaign.State.Opportunities!.Add(new() { Id = 3, Sector = neighbor, Material = Material.Cells,
                    Units = 7, RewardPerUnit = 20, DeadlineTick = 10800, Revision = 1 });
                campaign.Of(Banner.Freehold).Credits = 99;
                captureNext = "34-lot-short";
                break;
            case 61:
                var blocked = hotspots.Single(h => h.Label == "ACCEPT OPEN OBLIGATION");
                if (blocked.Enabled || blocked.DisabledReason != "Sponsor needs 100 cr for this lot.")
                    throw new InvalidOperationException($"Expected a 100 cr lot refusal, got {blocked.DisabledReason}");
                campaign.Of(Banner.Freehold).Credits = 100;
                break;
            case 62:
                Expect("5 t", "The actionable job lost its lot size.");
                Expect("100 cr", "The actual funding hold was not shown.");
                var accept = hotspots.Single(h => h.Label == "ACCEPT OPEN OBLIGATION" && h.Enabled);
                ProbeClick(accept.Rect.Center.X, accept.Rect.Center.Y);
                if (campaign.FindOpportunity(3) is not { UnitsReserved: 5, HeldCredits: 100 })
                    throw new InvalidOperationException("Accepted the wrong obligation or amount.");
                break;
            case 63:
                if (hotspots.Single(h => h.Label == "ACCEPT OPEN OBLIGATION").Enabled || campaign.Credits != 0)
                    throw new InvalidOperationException("A previous hold funded a second lot.");
                Expect("Accepted: 1", "Closed jobs counted as active.");
                var cancel = hotspots.Single(h => h.Label == "CANCEL ACCEPTED OBLIGATION" && h.Enabled);
                ProbeClick(cancel.Rect.Center.X, cancel.Rect.Center.Y);
                if (campaign.FindOpportunity(3) is not { Status: OpportunityStatus.Cancelled, HeldCredits: 0 } || campaign.Credits != 100)
                    throw new InvalidOperationException("Could not release the accepted obligation.");
                Console.WriteLine("Recovered relay skipped, 99 cr rejected, exact balance held 100 cr for 5 t, cancellation released it.");
                Exit();
                break;
        }
        draw.DrawnStrings?.Clear();
    }
}

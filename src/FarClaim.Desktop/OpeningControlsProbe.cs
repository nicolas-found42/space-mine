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
                denseLanes = false;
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
            case 3:
                RequireFocus("START TRAINING");
                Pad(Buttons.B);
                if (trainingOpen || settings.GuidedCampaign) throw new InvalidOperationException("Could not skip training.");
                settings.OnboardingEnabled = true;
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
                Expect("Scan for seams", "The opening lost the controller survey.");
                Expect("LS steer · RS guns", "The opening lost independent movement and aim.");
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
                Expect("LS guns", "Swapped aiming stick was mislabeled.");
                Expect("RS steer", "Swapped movement stick was mislabeled.");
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
                var cross = new GamePadState(default, default, 0, 0, Buttons.A);
                if (navCooldown <= 0) throw new InvalidOperationException("Expected an active menu transition.");
                ReadInput(Campaign.StepTime, default, default, true, cross);
                if (campaign.Flagship.Docked) throw new InvalidOperationException("Fresh Cross ignored on departure.");
                ReadInput(Campaign.StepTime, default, default, true, cross);
                if (campaign.Flagship.Docked) throw new InvalidOperationException("Held Cross docked again.");
                ReadInput(0, default, default, true, new GamePadState(default, default, 0, 0, (Buttons)0));
                campaign.Flagship.Position = new(100, 0);
                campaign.Flagship.Velocity = default;
                ReadInput(Campaign.StepTime, default, default, true, cross);
                if (deck != Deck.Station) throw new InvalidOperationException("Fresh Cross ignored on return.");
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
                // The controller cursor now snaps to the next primary action after a grant.
                RequireFocus($"REVIEW WAKE AWARD · {Campaign.Charters[Campaign.WakeAward].Name}");
                if (campaign.State.Progress.Settled != 1)
                    throw new InvalidOperationException("Claiming the first grant also spent the Wake award.");
                Pad(Buttons.DPadRight);
                RequireFocus("TAKE CASH");
                Pad(Buttons.RightShoulder);
                Pad(Buttons.A);
                break;
            case 29:
                Expect("CONNECTED FOR VICTORY", "Victory count must be distinct from owned claims.");
                RequireFocus("TAKE CASH");
                if (campaign.State.Progress.Settled != 1) throw new InvalidOperationException("Review spent the award.");
                settings.GuidedCampaign = true;
                focus = -1;
                Pad(Buttons.RightShoulder);
                RequireFocus("TAKE CASH");
                settings.GuidedCampaign = false;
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
                if (draw.DrawnStrings?.Exists(text => text.EndsWith("SPACE brake", StringComparison.Ordinal)) != true ||
                    !draw.DrawnStrings.Exists(text => text.StartsWith("LEFT/RIGHT turn · W thrust", StringComparison.Ordinal)))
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
                var fineAim = new GamePadState(new(.27f, .03f), default, 0, 0, (Buttons)0);
                for (var i = 0; i < 90; i++) ReadInput(Campaign.StepTime, default, default, true, fineAim);
                if (Math.Abs(campaign.Flagship.Heading + MathF.Atan2(.1f, .9f)) > .01f || campaign.Flagship.Velocity.Length() > .01f)
                    throw new InvalidOperationException($"Shallow aim snapped to {campaign.Flagship.Heading} rad.");
                Console.WriteLine($"Shallow stick aim tracked {campaign.Flagship.Heading:F3} rad.");
                BeginExpedition();
                navCooldown = 0;
                bindings.SwapFlightSticks = true;
                settings.InvertThrust = true;
                ReadInput(Campaign.StepTime, default, default, true,
                    new GamePadState(default, new(.04f, .04f), 0, 0, (Buttons)0));
                if (campaign.Flagship.TurnSpeed != 0)
                    throw new InvalidOperationException("Idle aim stick drifted.");
                var inverted = new GamePadState(default, new(.27f, .03f), 0, 0, (Buttons)0);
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
                MovePointer(870, 370);
                Pad(Buttons.A);
                if (campaign.FindOpportunity(1) is not { Status: OpportunityStatus.Open, HeldCredits: 0 })
                    throw new InvalidOperationException("Pointer accepted a disabled supply request.");
                Pad(Buttons.DPadDown);
                var neighbor = campaign.Network.Neighbors(Catalog.Home)[0];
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
                CheckScreenMovement();
                break;
            case 64:
                settings.GlyphFamily = "auto";
                controllerName = "DualSense Wireless Controller";
                detectedFamily = DetectFamily(controllerName, "");
                if (PadLabel(Buttons.A) != "CROSS" || PadLabel(Buttons.X) != "SQUARE" ||
                    DetectFamily("Xbox Wireless Controller", "") != "xbox" ||
                    DetectFamily("Nintendo Switch Pro Controller", "") != "nintendo")
                    throw new InvalidOperationException("Controller family detection failed.");
                Navigate(Deck.FirstRun);
                break;
            case 65:
                Pad(Buttons.RightShoulder);
                RequireFocus("FIRST RUN CONTROLLER");
                // Move left of centre into the gap. A must not select the focused card.
                MovePointer(575, 566);
                Pad(Buttons.A);
                if (deck != Deck.FirstRun) throw new InvalidOperationException("Empty cursor click activated focus.");
                MovePointer(1050, 240);
                captureNext = "35-controller-pointer";
                break;
            case 66:
                var beforeGlyph = settings.GlyphFamily;
                var select = new GamePadState(default, default, 0, 0, Buttons.A);
                ReadInput(0, default, default, true, select);
                ReadInput(0, default, default, true, select);
                if (beforeGlyph == settings.GlyphFamily || settings.GlyphFamily != "playstation" || deck != Deck.FirstRun)
                    throw new InvalidOperationException("Held pointer click did not toggle exactly once.");
                Pad(Buttons.DPadLeft);
                if (menuPointer != null) throw new InvalidOperationException("D-pad failed to restore focus navigation.");
                MovePointer(1020, 420);
                Pad(Buttons.A);
                if (deck != Deck.Setup) throw new InvalidOperationException("Pointer did not select the controller card.");
                ReadInput(0, default, ProbePointer(350, 430, 0), true);
                if (menuPointer != null) throw new InvalidOperationException("Mouse did not reclaim pointer.");
                Console.WriteLine("Left-stick cursor passed empty space, held A, D-pad handoff, card selection and mouse handoff.");
                Pad(Buttons.RightShoulder);
                captureNext = "36-training";
                break;
            case 67:
                if (!trainingOpen || !trainingBeforeLaunch) throw new InvalidOperationException("Training did not open.");
                Pad(Buttons.RightShoulder);
                RequireFocus("START TRAINING");
                Pad(Buttons.A);
                if (deck != Deck.Cockpit || !settings.GuidedCampaign || CurrentLesson() != 0)
                    throw new InvalidOperationException("Guided campaign did not launch.");
                break;
            case 69:
                Pad(Buttons.X);
                if (CurrentLesson() != 1) throw new InvalidOperationException("Survey did not advance the guided campaign.");
                captureNext = "36a-seam-bearing";
                break;
            case 70:
                Expect("gold arrow", "Missing bearing guidance.");
                var seam = GuidedSeam(campaign.Flagship, campaign.Local);
                campaign.Flagship.Position += new System.Numerics.Vector2(120, -130);
                if (seam == null || GuidedSeam(campaign.Flagship, campaign.Local) != seam)
                    throw new InvalidOperationException("A steering correction changed the first seam.");
                Pad(Buttons.Start);
                break;
            case 71:
                Pad(Buttons.Y);
                captureNext = "37-mining-lesson";
                break;
            case 72:
                if (!trainingOpen || lessonIndex != 1) throw new InvalidOperationException("Resume lost current lesson.");
                var savedCampaign = campaign;
                var savedTick = campaign.State.Tick;
                MovePointer(760, 625);
                Pad(Buttons.A);
                if (practice?.Drill.Id != 5) throw new InvalidOperationException("Cannot launch mining practice.");
                Pad(Buttons.B);
                if (!trainingOpen || campaign != savedCampaign || campaign.State.Tick != savedTick || CurrentLesson() != 1)
                    throw new InvalidOperationException("Practice altered live progress.");
                for (var k = 0; k < Lessons.Length; k++)
                {
                    var page = Briefing(k);
                    if (string.IsNullOrEmpty(page.How) || page.Goal.Length == 0 || page.Drill > 0 && !DrillCatalog.Any(d => d.Id == page.Drill))
                        throw new InvalidOperationException($"Incomplete training page {k}.");
                }
                if (LessonMet(23)) throw new InvalidOperationException("Browsing awarded ratification.");
                lessonIndex = 23;
                captureNext = "38-ratification-lesson";
                break;
            case 73:
                Pad(Buttons.B);
                if (deck != Deck.Cockpit || !settings.GuidedCampaign) throw new InvalidOperationException("Cannot resume after practice.");
                var heldView = new GamePadState(default, default, 0, 0, Buttons.Back);
                for (var i = 0; i < 18; i++) ReadInput(Campaign.StepTime, default, default, true, heldView);
                if (!destinationsOpen || menuPointer == null) throw new InvalidOperationException("Hold did not open Command.");
                ReadInput(0, default, default, true, new GamePadState(default, default, 0, 0, (Buttons)0));
                if (!destinationsOpen) throw new InvalidOperationException("Release closed Command.");
                Pad(Buttons.B);
                if (destinationsOpen || deck != Deck.Cockpit) throw new InvalidOperationException("Back did not return to flight.");
                Pad(Buttons.Back);
                if (deck != Deck.Atlas) throw new InvalidOperationException("Tap did not open the Atlas.");
                captureNext = "39-pad-atlas";
                Console.WriteLine("Training passed: controller launch and skip, live survey, Settings resume, drill return, 36 lessons, ratification not awarded for browsing.");
                break;
            case 74:
                Pad(Buttons.Start);
                if (!showControllerBindings) throw new InvalidOperationException("Settings presented keyboard controls first.");
                captureNext = "40-pad-settings";
                break;
            case 76:
                Navigate(Deck.Help);
                handbookPage = HandbookPage.Controller;
                captureNext = "41-pad-guide";
                break;
            case 78:
                settings.GlyphFamily = "nintendo";
                captureNext = "42-switch-guide";
                break;
            case 80:
                settings.GlyphFamily = "xbox";
                captureNext = "43-xbox-guide";
                break;
            case 81:
                settings.GlyphFamily = "playstation";
                OpenTraining();
                break;
            case >= 82 and < 106:
                lessonIndex = frame - 82;
                captureNext = $"44-guide-{lessonIndex:00}";
                break;
            case 106:
                trainingReturn = Deck.Cockpit;
                LeaveTraining(false);
                campaign.Save(Path.Combine(probeDirectory!, "tutorial.save.json"));
                campaign = Campaign.Open(Path.Combine(probeDirectory!, "tutorial.save.json")).Campaign;
                if (CurrentLesson() != 1 || FirstSaleComplete || SecondHullReady || campaign.State.Progress.Delivered != 0)
                    throw new InvalidOperationException("The fresh campaign did not preserve just the survey after reopening.");
                // Continue with the normal dock and trade commands from a controlled berth approach.
                campaign.Flagship.Cargo = new(Ore: Campaign.FirstSaleTons);
                campaign.Flagship.Position = new(100, 0);
                campaign.Flagship.Velocity = default;
                Pad(Buttons.A);
                captureNext = "45-coached-station";
                break;
            case 108:
                Expect("Sell Hold", "No sale instruction at the actual Exchange.");
                RequireFocus("SELL HOLD");
                Pad(Buttons.A);
                if (LessonDestination(35).Label != LessonDestination(8).Label)
                    throw new InvalidOperationException("A locked watch needs the shipyard before fleet orders.");
                if (CurrentLesson() != 6) throw new InvalidOperationException("Confirmed sale did not advance to rewards.");
                break;
            case 110:
                Pad(Buttons.A);
                captureNext = "46-coached-charter";
                break;
            case 112:
                Expect("Claim a reward", "No award objective in Charters.");
                focus = -1;
                var previousBalance = campaign.Credits;
                Pad(Buttons.A);
                if (focus < 0 || !hotspots[focus].PrimaryFocus || campaign.Credits != previousBalance)
                    throw new InvalidOperationException("An unfocused charter confirm must select without spending.");
                campaign.State.Progress.Settled = 1;
                campaign.State.Progress.Earned |= 1;
                Pad(Buttons.RightShoulder);
                RequireFocus("STATION F4");
                Pad(Buttons.A);
                break;
            case 113:
                Pad(Buttons.RightShoulder);
                RequireFocus("SHIPYARD");
                Pad(Buttons.A);
                break;
            case 114:
                Pad(Buttons.RightShoulder);
                RequireFocus("ORDER ON SLIPWAY");
                if (CurrentLesson() != 8) throw new InvalidOperationException("Fitting should be optional.");
                campaign.Of(Banner.Freehold).Credits = 1200;
                campaign.Local.Port!.Stock = new(Alloy: 12, Cells: 8);
                if (!ProbeCommission(Hull.Rig, Catalog.Home).Ok) throw new InvalidOperationException("No hull.");
                Navigate(Deck.Fleet);
                SelectShip(campaign.State.Ships[^1]);
                captureNext = "47-coached-fleet";
                break;
            case 116:
                Expect("Hire crew", "No crew objective on the hiring screen.");
                Pad(Buttons.RightShoulder);
                RequireFocus("RECRUIT CREW");
                var hireCost = campaign.QuoteCrewHire(Catalog.Home, 1).Cost;
                Expect($"HIRE 1 CREW · {hireCost} CR", "Hire price not shown.");
                var beforeHire = campaign.Credits;
                Pad(Buttons.A);
                if (beforeHire - campaign.Credits != hireCost) throw new InvalidOperationException("Hire price changed.");
                if (CurrentLesson() != 10) throw new InvalidOperationException("Hiring did not advance to dispatch.");
                break;
            case 117:
                captureNext = "48-exchange-focus";
                break;
            case 118:
                RequireFocus("EXCHANGE SETTLEMENT");
                Pad(Buttons.RightShoulder);
                RequireFocus("EXCHANGE SETTLEMENT");
                Pad(Buttons.A);
                break;
            case 120:
                Pad(Buttons.RightShoulder);
                RequireFocus("TRANSMIT ORDER");
                Pad(Buttons.A);
                if (campaign.Find(selectedShip)?.Order is not { Duty: Duty.Mine, SettleAtExchange: true })
                    throw new InvalidOperationException("First assignment missed the selected buyer.");
                var home = campaign.Local.Port!;
                home.Facilities |= Facilities.Refinery;
                home.Stock = new(Ore: 1);
                if (!MissionStep(11).Contains("Deliver 2 t")) throw new InvalidOperationException("Missing input advice.");
                home.Stock = new(Ore: 2);
                if (!MissionStep(11).Contains("Inputs stocked")) throw new InvalidOperationException("Overstock advice.");
                Console.WriteLine("Guided dispatch passed: charter focus only, price matches hire debit, Exchange before transmit, active sale order, 1 t versus 2 t refinery stock.");
                settings.TrackedLesson = 17;
                if (CurrentLesson() != 17) throw new InvalidOperationException("Side goal did not track.");
                campaign.State.Progress.Condensed = 1;
                if (CurrentLesson() != 10) throw new InvalidOperationException("Side goal did not return to dispatch.");
                campaign.State.Progress.Treaties = 1;
                if (LessonMet(18)) throw new InvalidOperationException("One treaty met a two-treaty path.");
                campaign.State.Progress.Treaties = 2;
                if (!LessonMet(18)) throw new InvalidOperationException("Two treaties failed to qualify.");
                campaign.State.RatificationPath = RatificationPath.Logistics;
                if (LessonMet(18)) throw new InvalidOperationException("Treaties met a logistics path.");
                Console.WriteLine("Guided save passed: stable seam, station and yard focus, survey restored, berth fixture sold, charter prompt, commissioned fixture hired, dispatch prompt, optional goal return and path-specific qualification.");
                campaign.State.RatificationPath = RatificationPath.SevenClaim;
                settings.TrackedLesson = -1;
                Pad(Buttons.Y);
                if (!trainingOpen || lessonIndex != 10) throw new InvalidOperationException("Deck shortcut did not recover dispatch.");
                break;
            case 121:
                Pad(Buttons.Y);
                if (!fieldNotes) throw new InvalidOperationException("No field notes.");
                break;
            case >= 122 and < 146:
                lessonIndex = frame - 122;
                captureNext = $"49-field-{lessonIndex:00}";
                break;
            case 146:
                Pad(Buttons.B);
                if (fieldNotes || !trainingOpen) throw new InvalidOperationException("Notes closed the campaign lesson.");
                Pad(Buttons.B);
                if (deck != Deck.Fleet || !settings.GuidedCampaign) throw new InvalidOperationException("Lost fleet on return.");
                var ledger = campaign.State.Progress;
                ledger.Delivered = 100;
                ledger.Smelted = 1;
                if (CurrentLesson() != 7) throw new InvalidOperationException("Skipped fitting after the first refinery batch.");
                ledger.Refit = 1;
                if (CurrentLesson() != 12) throw new InvalidOperationException("Expected first flight to the frontier.");
                Navigate(Deck.Station);
                service = ServicePage.Exchange;
                commodity = Material.Ore;
                campaign.Flagship.Cargo = default;
                break;
            case 147:
                Pad(Buttons.RightShoulder);
                RequireFocus($"SELECT {MaterialLabel(Material.Alloy)}");
                Pad(Buttons.A);
                var log = campaign.State.Progress;
                log.Condensed = 0;
                log.VisitedMask = 3;
                log.FieldPorts = 1;
                if (LessonMet(14)) throw new InvalidOperationException("Building a port is not proof of fuel delivery.");
                campaign.State.RatificationRecord = new(campaign.State.Tick, RatificationPath.SevenClaim,
                    log.Delivered, 0, 0, 0, null);
                if (CurrentLesson() != 24) throw new InvalidOperationException("Victory dropped company operations.");
                settings.TrackedLesson = 15;
                if (CurrentLesson() != 15) throw new InvalidOperationException("Victory dropped outstanding freight.");
                log.TradeProfit = 900;
                if (LessonMet(15)) throw new InvalidOperationException("Mining sales are not freight receipts.");
                log.HaulDeliveries = 1;
                settings.TrackedLesson = 16;
                if (CurrentLesson() != 16) throw new InvalidOperationException("Victory dropped extraction.");
                log.Assayed = 1;
                settings.TrackedLesson = 17;
                if (CurrentLesson() != 17) throw new InvalidOperationException("Victory dropped fuel work.");
                log.Condensed = 1;
                settings.TrackedLesson = 19;
                if (CurrentLesson() != 19) throw new InvalidOperationException("Victory dropped defense.");
                log.RaidsWon = 1;
                if (CurrentLesson() != 24 || !LessonMet(23)) throw new InvalidOperationException("Lost charter after remaining skills.");
                campaign.State.TradeReports = [new TradeReport()];
                if (LessonMet(24) || CurrentLesson() != 25)
                    throw new InvalidOperationException("Publishing skipped freight or blocked discovery.");
                campaign.State.InsurancePolicies = [new InsurancePolicy { Beneficiary = Banner.Freehold }];
                if (LessonMet(24)) throw new InvalidOperationException("A policy is not a delivery receipt.");
                campaign.State.InsurancePolicies = null;
                campaign.State.TradeReports = null;
                menuPointer = new(190, 780);
                OpenPendingEnding();
                if (deck != Deck.Ending || menuPointer != null)
                    throw new InvalidOperationException("Victory must take focus from the old console.");
                ContinueAfterEnding();
                break;
            case >= 148 and < 166:
                lessonIndex = 24 + (frame - 148) / 3;
                switch ((frame - 148) % 3)
                {
                    case 0:
                        OpenTraining();
                        lessonIndex = 24 + (frame - 148) / 3;
                        captureNext = $"50-company-{lessonIndex}";
                        break;
                    case 1:
                        Pad(Buttons.Y);
                        captureNext = $"49-field-{lessonIndex:00}";
                        break;
                    case 2:
                        Pad(Buttons.RightShoulder);
                        RequireFocus(LessonLink);
                        Pad(Buttons.A);
                        if (trainingOpen || (lessonIndex == 28 ? deck != Deck.Fleet || fleetAux != FleetAux.Officers
                            : deck != Deck.Charter || !operationsOpen || operationsTab != lessonIndex - 24))
                            throw new InvalidOperationException($"Wrong destination for {lessonIndex} {deck}, {operationsTab} {operationsOpen}, {fieldNotes}, {focus}, {menuPointer}, {trainingOpen}.");
                        captureNext = $"51-destination-{lessonIndex}";
                        break;
                }
                break;
            case 166:
                campaign.Flagship.Docked = true;
                Navigate(Deck.Station);
                var clockStart = campaign.State.Tick;
                var waitAtPort = new GamePadState(default, default, 0, 1, (Buttons)0);
                ReadInput(Campaign.StepTime, default, default, true, waitAtPort);
                if (campaign.State.Tick - clockStart != 4) throw new InvalidOperationException("Docked wait skipped the clock.");
                captureNext = "52-wait";
                break;
            case 167:
                var fastEnd = campaign.State.Tick;
                ReadInput(Campaign.StepTime, default, default, true, new GamePadState(default, default, 0, 0, (Buttons)0));
                if (campaign.State.Tick - fastEnd != 1) throw new InvalidOperationException("Wait latched on release.");
                campaign.Flagship.Docked = false;
                if (CanWaitAtPort) throw new InvalidOperationException("Wait available in flight.");
                OpenTraining();
                Pad(Buttons.X);
                if (!companyPlan) throw new InvalidOperationException("Cannot reach company plan.");
                captureNext = "53-company-plan";
                break;
            case 168:
                Pad(Buttons.B);
                if (companyPlan || !trainingOpen) throw new InvalidOperationException("Lost lesson from company plan.");
                break;
            case >= 169 and < 187:
                lessonIndex = 30 + (frame - 169) / 3;
                if ((frame - 169) % 3 == 0)
                {
                    OpenTraining();
                    lessonIndex = 30 + (frame - 169) / 3;
                    captureNext = $"54-command-{lessonIndex}";
                }
                else if ((frame - 169) % 3 == 1)
                {
                    Pad(Buttons.Y);
                    captureNext = $"55-notes-{lessonIndex}";
                }
                else
                {
                    Pad(Buttons.RightShoulder);
                    RequireFocus(LessonLink);
                    Pad(Buttons.A);
                    if (trainingOpen || (lessonIndex switch
                    {
                        35 => deck != Deck.Fleet,
                        34 => deck != Deck.Station || service != ServicePage.Facilities || !stationOpenSector,
                        _ => deck != Deck.Charter || !operationsOpen || operationsTab != LessonOperationsTab(lessonIndex)
                    })) throw new InvalidOperationException($"Wrong command destination for {lessonIndex}.");
                    captureNext = $"56-command-destination-{lessonIndex}";
                }
                break;
            case 187:
                Console.WriteLine("Continuous guide passed: deck recovery, field notes, fitting, supplies, later skills after victory.");
                Exit();
                break;
        }

        void MovePointer(float x, float y)
        {
            if (!MapPointBetween(new(x, y), new(0, 0, Width, canvasHeight), viewport, out var target))
                throw new InvalidOperationException("Pointer target outside the canvas.");
            for (var i = 0; i < 150; i++)
            {
                var delta = target - (menuPointer ?? viewport.Center.ToVector2());
                if (delta.Length() < 4) return;
                var stick = Microsoft.Xna.Framework.Vector2.Normalize(new(delta.X, -delta.Y));
                if (delta.Length() < 30) stick *= .45f;
                ReadInput(Campaign.StepTime, default, default, true, new GamePadState(stick, default, 0, 0, (Buttons)0));
            }
            throw new InvalidOperationException($"Left stick did not reach {target} from {menuPointer}.");
        }
        draw.DrawnStrings?.Clear();
    }

    private void CheckScreenMovement()
    {
        bindings.SwapFlightSticks = settings.InvertThrust = false;
        foreach (var heading in new[] { 0f, MathF.PI, .7f, -1.2f })
        {
            BeginExpedition();
            navCooldown = 0;
            campaign.Flagship.Heading = heading;
            var up = new GamePadState(new(0, 1), new(-1, 0), 0, 0, (Buttons)0);
            for (var i = 0; i < 12; i++) ReadInput(Campaign.StepTime, default, default, true, up);
            var velocity = campaign.Flagship.Velocity;
            if (velocity.Y >= -1 || Math.Abs(velocity.X) > .01f)
                throw new InvalidOperationException($"Screen up followed heading {heading}: {velocity}.");
        }
        BeginExpedition();
        navCooldown = 0;
        campaign.Flagship.Heading = 0;
        settings.ShipRelativeMovement = true;
        ReadInput(Campaign.StepTime, default, default, true, new GamePadState(new(0, 1), default, 0, 0, (Buttons)0));
        if (campaign.Flagship.Velocity.X <= 0 || Math.Abs(campaign.Flagship.Velocity.Y) > .01f)
            throw new InvalidOperationException("Nose-relative mode lost forward thrust.");
        settings.ShipRelativeMovement = false;
        BeginExpedition();
        navCooldown = 0;
        var original = campaign.Flagship.Heading;
        var gunOnly = new GamePadState(default, new(0, 1), 0, 0, (Buttons)0);
        for (var i = 0; i < 12; i++) ReadInput(Campaign.StepTime, default, default, true, gunOnly);
        if (manualGunBearing is null || campaign.Flagship.Heading != original)
            throw new InvalidOperationException("Aiming the gun turned the hull.");
        captureNext = "34a-gun-arc";
        Console.WriteLine("Screen up held while aiming guns left from four headings. Ship-relative mode thrust along the nose.");
    }
}

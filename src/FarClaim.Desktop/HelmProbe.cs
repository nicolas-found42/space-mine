using FarClaim.Core;
using Microsoft.Xna.Framework;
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

        void Pad(Buttons buttons, Vector2 left = default, Vector2 right = default) =>
            ReadInput(Campaign.StepTime, default, default, true, new GamePadState(left, right, 0, 0, buttons));

        void Click(string label)
        {
            var button = hotspots.Single(item => item.Label == label && item.Enabled).Rect.Center;
            ReadInput(0, default, ProbePointer(button.X, button.Y, 0), true);
            ReadInput(0, default, ProbePointer(button.X, button.Y, 0, ButtonState.Pressed), true);
        }

        void CheckViewport(int width, int height, bool compact)
        {
            var size = GraphicsDevice.PresentationParameters;
            if (size.BackBufferWidth != width || size.BackBufferHeight != height || CompactWorkspace != compact)
                throw new InvalidOperationException($"Settings layout expected {width}×{height} and compact={compact}, observed " +
                    $"{size.BackBufferWidth}×{size.BackBufferHeight} and compact={CompactWorkspace}.");
            Console.WriteLine($"Settings presentation {size.BackBufferWidth}×{size.BackBufferHeight}; " +
                $"client {Window.ClientBounds.Width}×{Window.ClientBounds.Height}; compact={compact}.");
        }

        switch (frame)
        {
            case 1:
                AccessibleAnnouncementsProbe.Run();
                var summary = DescribeFlightStatus();
                if (!summary.Contains($"Hold {campaign.Flagship.Cargo.Total} of {campaign.Flagship.Capacity} tonnes") ||
                    !summary.Contains($"{campaign.Credits} credits") || !summary.Contains(campaign.Spec(campaign.Flagship.Sector).Name))
                    throw new InvalidOperationException("VoiceOver status omitted position, hold or funds.");
                Console.WriteLine("VoiceOver text pipeline passed against a silent recording sink.");
                if (CompactWorkspace)
                {
                    ResizeProbeWindow(Width, Height);
                    FitViewport();
                }
                campaign = Campaign.Legacy();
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
                var rock = Campaign.Legacy().Local.Rocks[0];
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
                campaign = Campaign.Legacy();
                campaign.Flagship.Docked = true;
                campaign.Of(Banner.Freehold).Credits = 9000;
                campaign.Local.Port!.Stock = new(Alloy: 54, Cells: 50);
                if (!ProbeCommission(Hull.Escort, Catalog.Home).Ok) throw new InvalidOperationException("Wing yard failed.");
                var member = campaign.State.Ships[^1];
                if (!Apply(new Recruit(member.Id, member.RequiredCrew)).Ok ||
                    !Apply(new Assign(member.Id, new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: campaign.Flagship.Id))).Ok)
                    throw new InvalidOperationException("Wing assignment failed.");
                Apply(new Dock());
                campaign.Flagship.Position = campaign.GatePosition(Catalog.Home, new(1));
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
                campaign = Campaign.Legacy();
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
                Pad(Buttons.Start);
                if (deck != Deck.Settings || !controllerActive)
                    throw new InvalidOperationException("Controller Menu did not open Settings.");
                break;
            case 32:
                focus = hotspots.FindIndex(item => item.Label == "MASTER");
                if (focus < 0) throw new InvalidOperationException("Master slider missing from Settings.");
                Pad(0);
                Pad(Buttons.DPadDown);
                if (focus < 0 || hotspots[focus].Label != "THRUSTERS")
                    throw new InvalidOperationException("Controller direction did not move to the next mixer row.");
                Pad(0);
                Pad(Buttons.DPadUp);
                if (focus < 0 || hotspots[focus].Label != "MASTER")
                    throw new InvalidOperationException("Controller direction could not return to Master.");
                Pad(0);
                var level = settings.MasterLevel;
                Pad(Buttons.DPadLeft);
                if (Math.Abs(level - settings.MasterLevel - .05f) > .001f || hotspots[focus].Label != "MASTER")
                    throw new InvalidOperationException("Controller slider adjustment lost focus or changed by the wrong amount.");
                Pad(0);
                settings.UiScalePercent = 100;
                focus = hotspots.FindIndex(item => item.Label == "UI SCALE");
                Pad(Buttons.A);
                Pad(0);
                Pad(Buttons.A);
                if (settings.UiScalePercent != 130)
                    throw new InvalidOperationException("Controller could not activate the enlarged UI setting.");
                if (!showControllerBindings) throw new InvalidOperationException("Controller bindings should open first.");
                Click("KEYBOARD BINDINGS");
                captureNext = "140-settings-scale-130";
                break;
            case 33:
                var page = hotspots.FindIndex(item => item.Label == "KEY BINDING PAGE");
                if (page < 0 || hotspots.Count(item => item.Label.StartsWith("REBIND ", StringComparison.Ordinal)) != 24)
                    throw new InvalidOperationException("Large-text bindings did not reflow and paginate.");
                focus = page;
                Pad(0);
                Pad(Buttons.A);
                if (bindingPage != 1) throw new InvalidOperationException("Controller could not page scaled bindings.");
                break;
            case 34:
                if (hotspots.Count(item => item.Label.StartsWith("REBIND ", StringComparison.Ordinal)) != Math.Min(24, InputBindings.Actions.Length - 24))
                    throw new InvalidOperationException("Bindings were lost across pagination.");
                ProbeBloomSetting(Click);
                ProbeDisplayFilter(Click);
                Pad(0);
                Pad(Buttons.B);
                if (deck != Deck.Help) throw new InvalidOperationException("Controller Back did not return from Settings.");
                Pad(0);
                Pad(Buttons.B);
                if (deck != Deck.Cockpit) throw new InvalidOperationException("Controller Back did not close the handbook.");
                navCooldown = 0;
                var previousMode = cutMode;
                Pad(Buttons.DPadRight);
                if (cutMode != (previousMode + 1) % CutModeNames.Length)
                    throw new InvalidOperationException("Controller did not cycle cutter mode.");
                Pad(0);
                Pad(Buttons.DPadUp);
                if (!laneLocked) throw new InvalidOperationException("Controller did not lock the local gate.");
                Pad(0);
                Pad(0, new Vector2(0, 1), new Vector2(1, 0));
                var drive = campaign.Flagship.DriveOutput;
                if (drive.Thrust + drive.Reverse + Math.Abs(drive.Strafe) <= 0)
                    throw new InvalidOperationException("Controller aim and thrust did not reach the helm.");
                ProbeHeldMouseFire();
                ProbeFlightVerbsAndInputOptions();
                ProbeReboundContextKeys();
                ProbeMouseVelocitySteering();
                ProbeRenderInterpolation();
                ProbeShipKill();
                var normalized = InputBindings.CreateDefault();
                normalized.Set(Bind.Thrust, Keys.A);
                normalized.Set(Bind.Dock, Keys.F12);
                normalized.Normalize();
                if (normalized.Get(Bind.Thrust) != Keys.A || normalized.Get(Bind.Dock) != Keys.E || normalized.FirstConflict() is not null)
                    throw new InvalidOperationException("Custom and corrupted bindings did not normalize to unique supported keys: " +
                        $"thrust {normalized.Get(Bind.Thrust)}, dock {normalized.Get(Bind.Dock)}, {normalized.FirstConflict()}.");
                Console.WriteLine("Controller navigated decks, adjusted audio, reflowed the 130% bindings table, and flew with analog thrust and aim.");
                break;
            case 35:
                settings.DisplayFilter = 0;
                ResizeProbeWindow(1024, 640);
                // This synthetic click runs before the next frame's viewport refresh.
                FitViewport();
                ReadInput(0, default, ProbePointer(320, 510, 0), true);
                OpenSettings();
                break;
            case 36:
                CheckViewport(1024, 640, compact: true);
                if (hotspots.Single(item => item.Label == "UI SCALE").Rect.Height < 60 ||
                    hotspots.Any(item => item.Label == "MASTER"))
                    throw new InvalidOperationException("Compact Settings did not replace the overview with larger single-section controls.");
                Click("SETTINGS AUDIO PAGE");
                if (settingsPage != SettingsPage.Mixer)
                    throw new InvalidOperationException("Mapped pointer could not select the mixer at 1024×640.");
                captureNext = "141-settings-1024x640";
                break;
            case 37:
                var oldLevel = settings.MasterLevel;
                Click("MASTER");
                if (Math.Abs(.5f - settings.MasterLevel) > .04f || settings.MasterLevel == oldLevel)
                    throw new InvalidOperationException("Mapped pointer could not adjust the 1024×640 mixer.");
                focus = hotspots.FindIndex(item => item.Label == "SETTINGS KEYBOARD PAGE");
                Pad(0);
                Pad(Buttons.A);
                if (settingsPage != SettingsPage.Keyboard)
                    throw new InvalidOperationException("Controller could not select bindings in compact Settings.");
                ResizeProbeWindow(1280, 720);
                break;
            case 38:
                CheckViewport(1280, 720, compact: true);
                if (hotspots.Count(item => item.Label.StartsWith("REBIND ", StringComparison.Ordinal)) != Math.Min(24, InputBindings.Actions.Length - 24) ||
                    hotspots.Where(item => item.Label.StartsWith("REBIND ", StringComparison.Ordinal)).Any(item => item.Rect.Height < 45))
                    throw new InvalidOperationException("Compact bindings lost the selected page or failed to enlarge hit targets.");
                Click("KEY BINDING PAGE");
                if (bindingPage != 2 % ((InputBindings.Actions.Length + 23) / 24)) throw new InvalidOperationException("Mapped pointer could not page bindings at 1280×720.");
                captureNext = "142-settings-1280x720";
                break;
            case 39:
                Navigate(Deck.Help);
                handbookPage = HandbookPage.Controls;
                break;
            case 40:
                Click("HANDBOOK SECTION 3");
                if (handbookGroup != 2)
                    throw new InvalidOperationException("Mapped pointer could not switch the compact handbook section.");
                captureNext = "143-handbook-1280x720";
                break;
            case 41:
                ResizeProbeWindow(1920, 1200);
                OpenSettings();
                break;
            case 42:
                CheckViewport(1920, 1200, compact: false);
                if (hotspots.Any(item => item.Label == "SETTINGS AUDIO PAGE") || !hotspots.Any(item => item.Label == "MASTER"))
                    throw new InvalidOperationException("Settings did not restore the wide overview.");
                Click("UI SCALE");
                if (settings.UiScalePercent != 100)
                    throw new InvalidOperationException("Mapped pointer could not adjust the large-window UI scale.");
                captureNext = "144-settings-1920x1200";
                break;
            case 43:
                ApplyCaptureScale();
                campaign.State.Config ??= new CampaignConfig();
                campaign.State.Config.Ironman = true;
                break;
            case 44:
                focus = hotspots.FindIndex(item => item.Label == "SAVE CAMPAIGN");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Right), default, true);
                if (focus < 0 || hotspots[focus] is not { Enabled: false, Label: "LOAD CAMPAIGN", Focusable: true })
                    throw new InvalidOperationException("Keyboard skipped a disabled control with a reason.");
                var ironmanCampaign = campaign;
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (!ReferenceEquals(ironmanCampaign, campaign) || deck != Deck.Settings ||
                    hotspots[focus].Label != "LOAD CAMPAIGN")
                    throw new InvalidOperationException("Keyboard confirm activated a disabled control.");
                captureNext = "145-keyboard-disabled-reason";
                break;
            case 45:
                if (disabledHint is not { Reason: "Manual restore is disabled in Ironman." })
                    throw new InvalidOperationException("The focused disabled control did not present its reason.");
                Console.WriteLine("The keyboard revealed the Ironman restore reason and confirmed the action could not run.");
                Navigate(Deck.Help);
                handbookPage = HandbookPage.Checkout;
                break;
            case 46:
                Click("FIRST ORDER GUIDE");
                if (handbookPage != HandbookPage.FirstOrder)
                    throw new InvalidOperationException("The Wake Check-Out handbook could not open the first order lesson.");
                break;
            case 47:
                if (!hotspots.Any(item => item.Label == "FOLLOW FIRST ORDER STEP" && item.Enabled))
                    throw new InvalidOperationException("The first order lesson did not provide a usable first step.");
                var firstDelivery = new CareerLandmark(campaign.State.Tick, Catalog.Home, campaign.Flagship.Id);
                campaign.State.CareerMilestones = new CareerMilestones(FirstAutonomousDelivery: firstDelivery);
                campaign.State.EconomyLedger =
                [
                    new(firstDelivery.Tick, EconomyEntryKind.SpotTrade, Catalog.Home, Banner.Freehold,
                        EconomyAccount.Vessel, EconomyAccount.Exchange, 0, Material.Ore, 12, campaign.Flagship.Id),
                    new(firstDelivery.Tick, EconomyEntryKind.SpotTrade, Catalog.Home, Banner.Freehold,
                        EconomyAccount.Vessel, EconomyAccount.Exchange, 0, Material.Ore, 99, new ShipId(int.MaxValue))
                ];
                var receipt = FirstOrderReceipt(firstDelivery, "Wake Exchange");
                if (!receipt.Contains("standing order", StringComparison.Ordinal) || !receipt.Contains("12 t", StringComparison.Ordinal) ||
                    receipt.Contains("99 t", StringComparison.Ordinal))
                    throw new InvalidOperationException("The first delivery lesson selected an unrelated receipt.");
                captureNext = "146-first-order-receipt";
                break;
            case 48:
                OpenSettings();
                settingsPage = SettingsPage.Keyboard;
                break;
            case 49:
                bindings.Map[Bind.Thrust] = Keys.K;
                Click("RESET KEY BINDINGS");
                if (bindings.Get(Bind.Thrust) != Keys.K) throw new InvalidOperationException("Reset lost keys before confirmation.");
                Click("RESET KEY BINDINGS");
                if (bindings.Get(Bind.Thrust) != InputBindings.CreateDefault().Get(Bind.Thrust))
                    throw new InvalidOperationException("Keyboard reset failed.");
                Click("CONTROLLER BINDINGS");
                break;
            case 50:
                Click("PAD PRESET");
                Click("FLIGHT BUTTON Survey");
                Click("FLIGHT BUTTON Cut");
                if (FlightKey(Buttons.X) != "LT" || FlightKey(Buttons.LeftTrigger) != "X" ||
                    !FlightDown(new GamePadState(default, default, .3f, 0, Buttons.A), Buttons.X))
                    throw new InvalidOperationException("The controller swap lost the trigger threshold.");
                var profile = Path.Combine(probeDirectory!, "probe.bindings.json");
                bindings.Save(profile);
                var loadedPad = InputBindings.Load(profile);
                if (!loadedPad.SwapFlightSticks || loadedPad.FlightButtons[Buttons.X] != Buttons.LeftTrigger)
                    throw new InvalidOperationException("Flight button profile did not round-trip.");
                loadedPad.FlightButtons[Buttons.X] = Buttons.A;
                loadedPad.Normalize();
                if (loadedPad.FlightButtons[Buttons.X] != Buttons.X)
                    throw new InvalidOperationException("Corrupt flight bindings hid the default survey button.");
                captureNext = "147-controller-buttons";
                break;
            case 51:
                ProbeControllerCapture(Click);
                Click("RESET FLIGHT BUTTONS");
                if (bindings.SwapFlightSticks || FlightKey(Buttons.X) != "X") throw new InvalidOperationException("Flight button reset failed.");
                CloseSettings();
                BeginName(Naming.Search);
                Pad(0);
                Pad(Buttons.DPadRight);
                Pad(Buttons.X);
                Pad(0);
                Pad(Buttons.X);
                Pad(Buttons.Y);
                Pad(Buttons.A);
                if (naming is not null || search != "B") throw new InvalidOperationException("Controller text entry failed.");
                BeginName(Naming.Search);
                Pad(Buttons.X);
                Pad(Buttons.B);
                if (naming is not null || search != "B") throw new InvalidOperationException("Controller cancel committed text.");
                Console.WriteLine("Controller preset, save, invalid profile reset, text entry, erase, commit and cancel passed.");
                break;
            case 52 or 53: CombatProbe(frame); break;
            // The readout probe runs frames 73-323, the campaign ending 324-325 and the campaign arc
            // 326-348; the mouse steering options and the cockpit readouts follow, and the last exits.
            case 349:
                OpenSettings();
                settingsPage = SettingsPage.Keyboard;
                (showControllerBindings, showInputOptions) = (false, true);
                break;
            case 350:
                Click("KEYBOARD SCHEME");
                if (bindings.Get(Bind.TurnLeft) != Keys.A || bindings.SchemeId != ControlScheme.ClassicId)
                    throw new InvalidOperationException("Custom bindings did not cycle back to Classic.");
                Click("GLYPH FAMILY");
                if (PadLabel(Buttons.A) != "CROSS" || FlightKey(Buttons.LeftTrigger) != "L2")
                    throw new InvalidOperationException("PlayStation labels did not follow the glyph setting.");
                Click("GLYPH FAMILY");
                ProbeMouseSteeringControls(Click);
                captureNext = "154-input-options-mouse";
                break;
            case >= 406: PlatformProbe(frame - 406); break;
            case >= 394: ShipSystemsProbe(frame - 394, Click); break;
            case >= 390: PersistenceProbe(frame - 390, Click); break;
            case >= 386: EconomyEndgameProbe(frame - 386, Click); break;
            case >= 355: FleetOrdersProbe(frame - 282, Click); break;
            case >= 351:
                if (frame == 351)
                {
                    (settings.MouseVelocitySteering, settings.MouseSensitivityPercent) = (false, 100);
                    CloseSettings();
                }
                CockpitReadoutProbe(frame - 278);
                break;
            case 324 or 325: ProbeCampaignEnding(frame - 272, Click); break;
            case >= 326: CampaignArcProbe(frame - 253, Click); break;
            case >= 73: ReadoutProbe(frame - 73, Click); break;
            case >= 60: FleetAutonomyProbe(frame, Click); break;
            case >= 54: TacticalOverviewProbe(frame); break;
        }
    }
}

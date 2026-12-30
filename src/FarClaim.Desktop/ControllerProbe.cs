using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void ControllerProbe(int frame)
    {
        void Input(Buttons button = 0, Vector2 stick = default) =>
            ReadInput(Campaign.StepTime, default, default, true, new GamePadState(stick, default, 0, 0, button));
        void Tap(Buttons button)
        {
            Input(button);
            Input();
        }
        void PointTo(string label, int index = 0)
        {
            var center = hotspots.Where(h => h.Label == label).ElementAt(index).Rect.Center.ToVector2();
            var target = FocusPosition(center);
            if (!AdaptiveConsole && !stackedAtlas &&
                !MapPointBetween(center, new(0, 0, Width, canvasHeight), viewport, out target))
                throw new InvalidOperationException($"Off canvas: {label}");
            for (var step = 0; step < 240; step++)
            {
                var delta = target - (menuPointer ?? viewport.Center.ToVector2());
                if (menuPointer != null && delta.Length() < 5 && hotspots.Any(h => h.Label == label && h.Rect.Contains(cursor.ToPoint()))) return;
                var move = delta == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(new(delta.X, -delta.Y));
                Input(stick: delta.Length() > 32 ? move : move * .43f);
            }
            throw new InvalidOperationException($"Cursor missed {label} at {target} from {menuPointer}.");
        }
        switch (frame - 1)
        {
            case 1:
                draw.DrawnStrings = [];
                setup.Seed = 41702;
                settings = new GameSettings { GlyphFamily = "xbox" };
                bindings = InputBindings.CreateDefault();
                Navigate(Deck.FirstRun);
                Input();
                break;
            case 2:
                PointTo("FIRST RUN CONTROLLER");
                captureNext = "picker";
                break;
            case 3:
                Tap(Buttons.A);
                break;
            case 4:
                PointTo("START TRAINING");
                Tap(Buttons.A);
                captureNext = "flight";
                break;
            case 5:
                Expect("Press X", "Missing survey input.");
                Expect("Scan for seams", "Missing survey purpose.");
                navCooldown = 0;
                Tap(Buttons.X);
                captureNext = "survey";
                break;
            case 6:
                Expect("gold arrow", "Missing approach direction.");
                Expect("Hold LT", "Missing cutter input.");
                for (var i = 0; i < 19; i++) Input(Buttons.Back);
                Input();
                if (!destinationsOpen) throw new InvalidOperationException("Command closed on release.");
                captureNext = "command";
                break;
            case 7:
                PointTo("GO TO FLEET");
                Tap(Buttons.A);
                if (!destinationsOpen || deck != Deck.Cockpit) throw new InvalidOperationException("Entered a locked deck.");
                captureNext = "locked";
                break;
            case 8:
                Tap(Buttons.B);
                if (destinationsOpen || deck != Deck.Cockpit) throw new InvalidOperationException("Back did not return to flight.");
                Tap(Buttons.Back);
                break;
            case 9:
                PointTo("STATION F4");
                captureNext = "tab";
                break;
            case 10:
                if (!draw.DrawnStrings!.Contains("STATION")) throw new InvalidOperationException("Station tab lost its name.");
                Tap(Buttons.A);
                if (deck != Deck.Station) throw new InvalidOperationException("Station did not open.");
                campaign.Flagship.Docked = true;
                campaign.Of(Banner.Freehold).Credits = 50000;
                selectedShip = campaign.Flagship.Id;
                service = ServicePage.Fittings;
                slot = Slot.Drive;
                captureNext = "fits";
                break;
            case 11:
                PointTo("MANAGE SHIP");
                Tap(Buttons.A);
                break;
            case 12:
                Tap(Buttons.B);
                if (deck != Deck.Station || shipToolsOpen) throw new InvalidOperationException("Lost fittings on Back.");
                settings.GlyphFamily = "playstation";
                break;
            case 13:
                PointTo("INSTALL", 1);
                captureNext = "preview";
                break;
            case 14:
                if (fittingPreview != Catalog.ModulesForSlot(slot)[2]) throw new InvalidOperationException("Stale pointer preview.");
                Tap(Buttons.A);
                captureNext = "review";
                break;
            case 15:
                Expect("AFTER INSTALL", "No comparison.");
                if (fitReview == null || campaign.Credits != 50000) throw new InvalidOperationException("Spent on review.");
                Tap(Buttons.B);
                if (fitReview != null || deck != Deck.Station || campaign.Credits != 50000)
                    throw new InvalidOperationException("Cancel changed the purchase.");
                break;
            case 16:
                PointTo("INSTALL");
                Tap(Buttons.A);
                break;
            case 17:
                var selected = fitReview ?? throw new InvalidOperationException("No review.");
                var balance = campaign.Credits - campaign.QuoteRefit(selected.Ship, selected.Part).NetCost;
                PointTo("INSTALL PART");
                Input(Buttons.A);
                Input(Buttons.A);
                Input();
                if (selected.Ship.Fit.At(slot) != selected.Part || campaign.Credits != balance || fitReview != null)
                    throw new InvalidOperationException("Held Cross did not install exactly once.");
                captureNext = "installed";
                Console.WriteLine($"Survey, command hold/release, locked Fleet, back, named Station tab, tool return, second-row preview, cancel and held Cross passed. Quoted and paid balance {balance} cr.");
                break;
            case 18:
                if (fittingPreview != null || !Shown("Hull and fittings")) throw new InvalidOperationException("Automatic preview obscured installed fit.");
                Tap(Buttons.RightStick);
                break;
            case 19:
                PointTo("GO TO PILOT");
                Tap(Buttons.A);
                for (var i = 0; i < 19; i++) Input(Buttons.Back);
                Input();
                break;
            case 20:
                PointTo("GO TO COCKPIT CURSOR");
                Tap(Buttons.A);
                if (!cockpitPointerActive || deck != Deck.Cockpit) throw new InvalidOperationException("Cockpit cursor not available.");
                captureNext = "pointer";
                break;
            case 21:
                Tap(Buttons.DPadDown);
                if (menuPointer != null || !PadCursorShown || SnappedPointer() == null)
                    throw new InvalidOperationException("D-pad lost the cockpit cursor.");
                Input(stick: Vector2.UnitX);
                if (menuPointer == null) throw new InvalidOperationException("Cockpit cursor did not unlock.");
                Tap(Buttons.B);
                if (cockpitPointerActive || deck != Deck.Cockpit) throw new InvalidOperationException("Cursor exit leaked into flight.");
                for (var i = 0; i < 19; i++) Input(Buttons.Back);
                Input();
                break;
            case 22:
                Tap(Buttons.DPadUp);
                Tap(Buttons.A);
                if (destinationsOpen || deck != Deck.Atlas) throw new InvalidOperationException("D-pad did not select Atlas.");
                Console.WriteLine("Installed fit, R3, Pilot, cockpit cursor, B return and D-pad Atlas passed.");
                break;
            case 23:
                Tap(Buttons.RightStick);
                break;
            case 24:
                PointTo("GO TO PILOT");
                Tap(Buttons.DPadRight);
                Tap(Buttons.A);
                if (destinationsOpen || deck != Deck.Atlas) throw new InvalidOperationException("Focus did not follow pointer.");
                Tap(Buttons.RightStick);
                break;
            case 25:
                ReadInput(0, new KeyboardState(Keys.Escape), default, true);
                if (destinationsOpen || deck != Deck.Atlas || menuPointer != null) throw new InvalidOperationException("Keyboard handoff failed.");
                Console.WriteLine("Atlas grid handoff and Escape after disconnect passed.");
                Navigate(Deck.Station);
                Input(stick: Vector2.UnitX);
                service = ServicePage.Exchange;
                break;
            case 26:
                PointTo("FREIGHT CONTRACTS");
                Tap(Buttons.A);
                if (!freightBoard) throw new InvalidOperationException("Freight did not open.");
                break;
            case 27:
                Tap(Buttons.B);
                if (deck != Deck.Station || freightBoard) throw new InvalidOperationException("Lost the Exchange on Back.");
                break;
            case 28:
                PointTo("ORDER TOOLS");
                Tap(Buttons.A);
                break;
            case 29:
                PointTo("LIMIT ORDERS");
                Tap(Buttons.A);
                if (!limitOrdersOpen) throw new InvalidOperationException("Orders did not open.");
                break;
            case 30:
                Tap(Buttons.B);
                if (limitOrdersOpen || !orderToolsOpen) throw new InvalidOperationException("Back skipped order tools.");
                break;
            case 31:
                Tap(Buttons.B);
                if (deck != Deck.Station || orderToolsOpen) throw new InvalidOperationException("Lost Exchange on Back.");
                Console.WriteLine("Freight, limit orders and nested Back passed.");
                service = ServicePage.Fittings;
                fullTradeIn = true;
                break;
            case 32:
                PointTo("FULL-CREDIT FIT");
                Tap(Buttons.A);
                break;
            case 33:
                if (fitReview is not { TradeIn: true } || PointerTarget()?.Label != "KEEP CURRENT")
                    throw new InvalidOperationException("Trade-in did not start on Keep current.");
                var originalCredits = campaign.Credits;
                var originalFit = campaign.Flagship.Fit;
                Tap(Buttons.A);
                if (fitReview != null || campaign.Credits != originalCredits || campaign.Flagship.Fit != originalFit)
                    throw new InvalidOperationException("Immediate second press spent credits.");
                Console.WriteLine("Full trade-in defaulted to Keep current and a second press spent nothing.");
                break;
            case 34:
                ProbeControllerDetection();
                ProbeVirtualPad();
                SetControllerPanel(destinations: true);
                Tap(Buttons.X);
                if (ControllerPanelOpen || deck != Deck.Help || handbookPage != HandbookPage.Controller)
                    throw new InvalidOperationException("Command did not open the controller layout.");
                captureNext = "layout-ps5";
                break;
            case 35:
                if (focus < 0 || hotspots[focus].Label != "CONTROLLER GUIDE" || menuPointer != null)
                    throw new InvalidOperationException("Controller layout opened on the wrong tab.");
                Expect("PS5 DUALSENSE · BUTTON LAYOUT", "Missing PS5 layout title.");
                Expect("Detected: DualSense Wireless Controller", "Missing detected controller.");
                Expect("Survey", "Layout lost the survey action.");
                Expect("Menus: select", "Layout lost the menu action.");
                if (!draw.DrawnStrings!.Contains("CROSS") || !draw.DrawnStrings.Contains("CREATE") || draw.DrawnStrings.Contains("VIEW"))
                    throw new InvalidOperationException("PS5 layout drew the wrong button icons.");
                settings.GlyphFamily = "xbox";
                captureNext = "layout-xbox";
                break;
            case 36:
                Expect("XBOX CONTROLLER · BUTTON LAYOUT", "Missing Xbox layout title.");
                Expect("Icons chosen in Settings", "Manual icons were reported as detected.");
                if (!draw.DrawnStrings!.Contains("VIEW") || draw.DrawnStrings.Contains("CROSS"))
                    throw new InvalidOperationException("Xbox layout drew PlayStation icons.");
                settings.GlyphFamily = "auto";
                Navigate(Deck.FirstRun);
                captureNext = "picker-ps5";
                break;
            case 37:
                Expect("DualSense Wireless Controller", "First run did not name the detected controller.");
                if (!draw.DrawnStrings!.Contains("CROSS")) throw new InvalidOperationException("First run kept Xbox icons for a DualSense.");
                Console.WriteLine("Button layout pages drew PS5 and Xbox controllers, and first run named the DualSense.");
                // The cursor shows before any stick input and rests on a choice.
                focus = -1;
                menuPointer = null;
                ReadInput(.016, default, lastMouse, true, new GamePadState(default, default, 0, 0, (Buttons)0));
                controllerActive = true;
                break;
            case 38:
                if (!PadCursorShown || focus < 0 || SnappedPointer() is not { } rest || menuPointer != null)
                    throw new InvalidOperationException($"First run hid the controller cursor. Focus {focus}, pointer {menuPointer}.");
                cursorRest = rest;
                var idle = new GamePadState(default, default, 0, 0, (Buttons)0);
                ReadInput(.016, default, lastMouse, true, new GamePadState(default, default, 0, 0, Buttons.DPadDown));
                ReadInput(.016, default, lastMouse, true, idle);
                if (menuPointer != null || SnappedPointer() is not { } moved || moved == rest)
                    throw new InvalidOperationException("The D-pad did not snap the cursor to the next choice.");
                captureNext = "cursor-snapped";
                break;
            case 39:
                var snapped = SnappedPointer()!.Value;
                for (var i = 0; i < 12; i++)
                    ReadInput(.016, default, lastMouse, true, new GamePadState(new Vector2(.8f, 0), default, 0, 0, (Buttons)0));
                if (menuPointer is not { } free || free.X <= snapped.X + 4 || !PadCursorShown)
                    throw new InvalidOperationException($"The left stick did not free the cursor from {snapped}: {menuPointer}.");
                captureNext = "cursor-free";
                break;
            case 40:
                Console.WriteLine($"Controller cursor rested on a choice at {cursorRest}, snapped with the D-pad and moved freely with the left stick.");
                Navigate(Deck.Atlas);
                layer = ChartLayer.Claims;
                selectedSector = AdjacentSite()?.Id ?? throw new InvalidOperationException("Missing nearby claim site.");
                Input();
                captureNext = "atlas-pad";
                break;
            case 41:
                var caption = FlightPlanCaption();
                if (!caption.Contains("L3 plot course") || !caption.Contains("SQUARE add stop"))
                    throw new InvalidOperationException($"Unexpected Atlas controls: {caption}");
                Tap(Buttons.X);
                if (waypoint != selectedSector) throw new InvalidOperationException("Square did not add a stop.");
                Tap(Buttons.X);
                if (waypoint != null) throw new InvalidOperationException("Square did not clear the stop.");
                Tap(Buttons.LeftStick);
                if (deck != Deck.Cockpit || claimCourse?.Destination != selectedSector)
                    throw new InvalidOperationException("L3 did not plot the selected course.");
                Console.WriteLine("Atlas showed gamepad commands. Square added and cleared a stop. L3 plotted the route.");
                SetControllerPanel(destinations: true);
                break;
            case 42:
                PointTo("BUTTON LAYOUT");
                Tap(Buttons.A);
                if (ControllerPanelOpen || deck != Deck.Help || handbookPage != HandbookPage.Controller)
                    throw new InvalidOperationException("Pointing at Button layout did not open the diagram.");
                Navigate(Deck.Atlas);
                layer = ChartLayer.Claims;
                selectedSector = AdjacentSite()!.Id;
                break;
            case 43:
                PointTo("PLOT CLAIM COURSE");
                Tap(Buttons.A);
                if (deck != Deck.Cockpit || claimCourse is not { Anchor: true } course ||
                    !toast.Contains($"Course set for {campaign.Spec(course.Destination).Name}."))
                    throw new InvalidOperationException($"Missing confirmation of the claim route: {toast}");
                Console.WriteLine("Cross opened Button layout and confirmed a claim route with its destination.");
                captureNext = "course-set";
                break;
            case >= 44:
                ControllerToolsProbe(++controllerToolsFrame);
                break;
        }
        draw.DrawnStrings?.Clear();
    }

    private Vector2 cursorRest;

    private void ProbeControllerDetection()
    {
        settings.GlyphFamily = "auto";
        var names = new (string Name, string Identifier)[]
        {
            ("Xbox Wireless Controller", "030000005e040000130b000005050000"),
            ("DualSense Wireless Controller", "030000004c050000e60c000000010000"), ("", ""), ("", "")
        };
        probePadIdentity = slot => names[slot];
        var reads = new GamePadState[VirtualSlot + 1];
        static GamePadState Idle(Vector2 drift = default) => new(drift, default, 0, 0, (Buttons)0);
        static GamePadState Press(Buttons button) => new(default, default, 0, 0, button);
        void Follow(GamePadState first, GamePadState second, string failure, int slot, string family)
        {
            Array.Clear(reads);
            reads[0] = first;
            reads[1] = second;
            FollowController(reads);
            if (padSlot != slot || PadFamily != family) throw new InvalidOperationException($"{failure} Slot {padSlot}, {PadFamily}.");
        }
        padSlot = -1;
        Array.Clear(padSeen);
        Follow(Idle(), Idle(), "Idle controllers did not start on the first one.", 0, "xbox");
        Follow(Press(Buttons.A), Idle(), "Xbox press lost.", 0, "xbox");
        Follow(Press(Buttons.A), Press(Buttons.A), "Cross on a second controller did not take over.", 1, "playstation");
        if (!GamepadPressed(reads[1], previousSlotState, Buttons.A))
            throw new InvalidOperationException("Xbox A swallowed a new Cross press.");
        if (PadLabel(Buttons.A) != "CROSS" || PadLabel(Buttons.Back) != "CREATE" || controllerName != names[1].Name)
            throw new InvalidOperationException("DualSense prompts did not use PS5 names.");
        Follow(Idle(new Vector2(.35f, 0)), Idle(), "Stick drift on the idle Xbox controller took over.", 1, "playstation");
        Follow(Press(Buttons.A), Idle(), "A on the Xbox controller did not take back the prompts.", 0, "xbox");
        if (PadLabel(Buttons.A) != "A" || PadLabel(Buttons.Back) != "VIEW") throw new InvalidOperationException("Xbox names did not return.");
        Follow(Idle(), new GamePadState(new Vector2(0, .9f), default, 0, 0, (Buttons)0), "A firm left-stick push did not take over.", 1, "playstation");
        Follow(Idle(), default, "Unplugging the active DualSense did not fall back.", 0, "xbox");
        names[1] = ("PS4 Controller", "030000004c050000cc09000000010000");
        Follow(Idle(), Press(Buttons.Y), "DualShock 4 did not take over.", 1, "playstation");
        if (PadLabel(Buttons.Back) != "SHARE" || PadLayoutTitle != "PS4 DUALSHOCK 4")
            throw new InvalidOperationException("DualShock 4 did not show SHARE.");
        settings.GlyphFamily = "playstation";
        if (PadLabel(Buttons.Back) != "CREATE") throw new InvalidOperationException("Manual PlayStation icons should follow the PS5 layout.");
        settings.GlyphFamily = "auto";
        names[1] = ("DualSense Wireless Controller", "030000004c050000e60c000000010000");
        Follow(Idle(), Idle(), "Reconnect setup failed.", 1, "playstation");
        Follow(default, default, "No controller should clear the identity.", -1, "xbox");
        Follow(Idle(), Press(Buttons.A), "Returning DualSense was not detected.", 1, "playstation");
        if (controllerName != names[1].Name) throw new InvalidOperationException("Stale controller name after reconnecting.");
        Console.WriteLine("Detection followed the controller in use: Xbox, DualSense, drift ignored, unplug fallback, DualShock 4 SHARE.");
    }

    private void ProbeVirtualPad()
    {
        var folder = Path.Combine(probeDirectory!, "virtual-pad");
        var scripted = VirtualPad.ForProbe(folder, "DualSense Wireless Controller", "030000004c050000e60c000000010000");
        File.WriteAllText(Path.Combine(folder, "inbox", "000001.json"),
            """{"steps":[{"buttons":["cross","up"],"left":[0.6,0.8],"lt":1,"ms":50},{"ms":50}],"settle_ms":100}""");
        if (!scripted.Advance(1 / 60.0) || !scripted.State.IsButtonDown(Buttons.A) || scripted.State.DPad.Up != ButtonState.Pressed ||
            scripted.State.Triggers.Left < 1 || scripted.State.ThumbSticks.Left.X < .59f)
            throw new InvalidOperationException("Virtual controller did not hold the first step.");
        var frames = 1;
        while (scripted.CaptureName is null && frames < 120)
        {
            scripted.Advance(1 / 60.0);
            frames++;
        }
        if (scripted.CaptureName != "000001" || frames is < 10 or > 16 || scripted.State.IsButtonDown(Buttons.A) || scripted.Advance(1 / 60.0))
            throw new InvalidOperationException($"Virtual controller did not release, settle and stop after {frames} frames.");
        scripted.Captured();
        if (!scripted.Idle || !File.Exists(Path.Combine(scripted.Outbox, "000001.json")) || scripted.Advance(1 / 60.0))
            throw new InvalidOperationException("Virtual controller did not report and wait for the next command.");
        File.WriteAllText(Path.Combine(folder, "inbox", "000002.json"), """{"steps":[{"buttons":["turbo"]}]}""");
        if (scripted.Advance(1 / 60.0) || !File.ReadAllText(Path.Combine(scripted.Outbox, "000002.json")).Contains("Unknown button"))
            throw new InvalidOperationException("Virtual controller accepted an unknown button.");
        File.WriteAllText(Path.Combine(folder, "inbox", "short.json"), """{"steps":[{"left":[0]}]}""");
        if (scripted.Advance(1 / 60.0) || !File.ReadAllText(Path.Combine(scripted.Outbox, "short.json")).Contains("two coordinates"))
            throw new InvalidOperationException("Virtual controller accepted an incomplete stick.");
        File.WriteAllText(Path.Combine(folder, "inbox", "look.json"), """{"settle_ms":0}""");
        if (scripted.Advance(1 / 60.0) || scripted.CaptureName != "look")
            throw new InvalidOperationException("Looking at a paused session advanced the game.");
        scripted.Captured();
        virtualPad = scripted;
        File.WriteAllText(Path.Combine(folder, "inbox", "000003.json"), """{"steps":[{"buttons":["options"],"ms":20}]}""");
        scripted.Advance(1 / 60.0);
        ReadControllers();
        if (padSlot != VirtualSlot || controllerName != scripted.Name || PadLabel(Buttons.Start) != "OPTIONS")
            throw new InvalidOperationException("The virtual DualSense was not detected like a real controller.");
        virtualPad = null;
        Console.WriteLine($"Virtual controller held, released and settled over {frames} frames, rejected an unknown button and was detected as a DualSense.");
    }
}

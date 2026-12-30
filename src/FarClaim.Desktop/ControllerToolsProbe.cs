using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private int controllerToolsFrame;

    private void ControllerToolsProbe(int stage)
    {
        void Input(Buttons button = 0, Vector2 stick = default, float lt = 0, float rt = 0) =>
            ReadInput(Campaign.StepTime, default, default, true, new GamePadState(stick, default, lt, rt, button));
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
        void OpenTools()
        {
            for (var i = 0; i < 19; i++) Input(Buttons.Y);
            Input();
            if (!ControllerPanelOpen || !flightToolsOpen || flightToolsPage != 0)
                throw new InvalidOperationException($"Hold Y did not open Flight tools on page 0: open {ControllerPanelOpen}, tools {flightToolsOpen}, page {flightToolsPage}.");
        }
        void SwitchPage(Buttons shoulder, int expected)
        {
            Input(shoulder);
            Input();
            if (flightToolsPage != expected)
                throw new InvalidOperationException($"Page switch expected {expected}, got {flightToolsPage}.");
        }
        void ClickTool(string label)
        {
            if (!ControllerPanelOpen || !flightToolsOpen)
                throw new InvalidOperationException($"Panel was closed before {label}.");
            PointTo(label);
            Tap(Buttons.A);
            if (ControllerPanelOpen)
                throw new InvalidOperationException($"{label} left the controller panel open.");
        }
        void RequireTool(string label)
        {
            if (!hotspots.Any(h => h.Label == label))
                throw new InvalidOperationException($"Missing controller tool {label}.");
        }
        var ship = campaign.Flagship;
        switch (stage)
        {
            case 1:
                draw.DrawnStrings = [];
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                settings = new GameSettings { GlyphFamily = "xbox" };
                bindings = InputBindings.CreateDefault();
                ApplyRuntimeSettings();
                ApplyPadPreset(PadPresetInfo.Standard);
                Navigate(Deck.Cockpit);
                flightClock.Reset();
                laneLocked = false;
                claimCourse = null;
                toastSeconds = 0;
                navCooldown = 0;
                practice = null;
                ship = campaign.Flagship;
                ship.Docked = false;
                ship.Position = new(500, 0);
                ship.Heading = 0;
                ship.Velocity = default;
                ship.Heat = 0;
                ship.Shield = ship.MaximumShield;
                ship.DashCooldown = 0;
                camera = X(ship.Position);
                campaign.Local.Rocks.Clear();
                controllerDrift = false;
                pendingDash = pendingVent = false;
                pendingDashDirection = 0;
                Input();
                break;
            case 2:
                // A tap still opens Mining operations; only a deliberate hold opens Flight tools.
                Tap(Buttons.Y);
                if (deck != Deck.Command || commandTab != CommandTab.Mining || flightToolsOpen)
                    throw new InvalidOperationException("Tap Y no longer opens Mining operations.");
                Navigate(Deck.Cockpit);
                navCooldown = 0;
                Input();
                break;
            case 3:
                OpenTools();
                captureNext = "tools-flight";
                break;
            case 4:
                if (!draw.DrawnStrings!.Contains("Flight tools"))
                    throw new InvalidOperationException("Flight tools title was not drawn.");
                RequireTool("FLIGHT TOOL DASH FORWARD");
                RequireTool("FLIGHT TOOL VENT HEAT");
                RequireTool("FLIGHT TOOL DRIFT");
                RequireTool("FLIGHT TOOL LAUNCH CUTTER");
                RequireTool("FLIGHT TOOL OPERATE PLANT");
                RequireTool("FLIGHT TOOL FLIGHT COMPUTER");
                RequireTool("FLIGHT TOOLS PAGE CONVOY");
                SwitchPage(Buttons.RightShoulder, 1);
                break;
            case 5:
                RequireTool("FLIGHT TOOL TRACK BERTH");
                RequireTool("FLIGHT TOOL APPROACH");
                RequireTool("FLIGHT TOOL ORBIT");
                RequireTool("FLIGHT TOOL TIGHTEN RANGE");
                captureNext = "tools-helm";
                break;
            case 6:
                SwitchPage(Buttons.RightShoulder, 2);
                break;
            case 7:
                RequireTool("FLIGHT TOOL FORMATION");
                var formation = hotspots.Single(h => h.Label == "FLIGHT TOOL FORMATION");
                if (formation.Enabled || string.IsNullOrEmpty(formation.DisabledReason))
                    throw new InvalidOperationException("Formation should name the missing escort rather than silently reject.");
                RequireTool("FLIGHT TOOL SAVE CAMPAIGN");
                captureNext = "tools-convoy";
                break;
            case 8:
                SwitchPage(Buttons.RightShoulder, 0);
                break;
            case 9:
                RequireTool("FLIGHT TOOL DASH RIGHT");
                ship.Shield = ship.MaximumShield;
                ship.DashCooldown = 0;
                ship.Velocity = default;
                PointTo("FLIGHT TOOL DASH RIGHT");
                // Keep the movement stick fully left while confirming; Dash right must own its direction.
                Input(Buttons.A, stick: new Vector2(-1f, 0f));
                Input(stick: new Vector2(-1f, 0f));
                if (ControllerPanelOpen)
                    throw new InvalidOperationException("Dash right left the controller panel open.");
                if (ship.DashCooldown == 0 || pendingDash || pendingDashDirection != 0 ||
                    ship.Velocity.Y <= 100f || Math.Abs(ship.Velocity.X) > 80f)
                    throw new InvalidOperationException($"Dash right did not own its direction: cooldown {ship.DashCooldown}, pending {pendingDash}, dir {pendingDashDirection}, velocity {ship.Velocity}.");
                break;
            case 10:
                OpenTools();
                break;
            case 11:
                ship.Heat = 90;
                ClickTool("FLIGHT TOOL VENT HEAT");
                if (ship.VentTicks == 0 && ship.Heat >= 90)
                    throw new InvalidOperationException("Vent tool did not start cooling.");
                break;
            case 12:
                OpenTools();
                break;
            case 13:
                ship.Velocity = new(90, 0);
                ClickTool("FLIGHT TOOL DRIFT");
                if (!controllerDrift || !drifting)
                    throw new InvalidOperationException("Drift tool did not latch engine kill.");
                break;
            case 14:
                OpenTools();
                break;
            case 15:
                ClickTool("FLIGHT TOOL DRIFT");
                if (controllerDrift || drifting)
                    throw new InvalidOperationException("Drift tool did not release engine kill.");
                break;
            case 16:
                OpenTools();
                break;
            case 17:
                var bus = ship.Fit.Tune.Power;
                ClickTool("FLIGHT TOOL POWER BUS");
                if (ship.Fit.Tune.Power != NextEnum(bus))
                    throw new InvalidOperationException($"Power tool did not route the bus from {bus}: now {ship.Fit.Tune.Power}.");
                break;
            case 18:
                campaign.State.Tender = null;
                ship.Fit = ship.Fit with { CargoGear = ship.Fit.CargoGear with { Bay = LaunchBay.Collector, Fuel = TankReserve.Deep } };
                ship.Fuel = 20;
                ship.ToolsStowed = false;
                campaign.Local.Rocks.Add(new Rock
                {
                    Id = new(90), Position = ship.Position + new Numerics(100, 0), Scanned = true,
                    Units = 20, Material = Material.Ore, Priority = true
                });
                OpenTools();
                break;
            case 19:
                ClickTool("FLIGHT TOOL LAUNCH CUTTER");
                if (campaign.State.Tender is not { Units: > 0, Material: Material.Ore })
                    throw new InvalidOperationException("Launch cutter tool did not dispatch a cutter.");
                break;
            case 20:
                ship.Fit = ship.Fit with { Plant = Module.Smelter };
                ship.Cargo = new(Ore: 3);
                ship.Heat = 0;
                OpenTools();
                break;
            case 21:
                ClickTool("FLIGHT TOOL OPERATE PLANT");
                if (ship.Cargo.Ore != 0 || ship.Cargo.Alloy != 1)
                    throw new InvalidOperationException($"Operate plant tool left {ship.Cargo.Ore} ore and {ship.Cargo.Alloy} alloy.");
                break;
            case 22:
                OpenTools();
                break;
            case 23:
                ClickTool("FLIGHT TOOL FLIGHT COMPUTER");
                if (!showHelm) throw new InvalidOperationException("Flight computer tool did not open the computer.");
                break;
            case 24:
                OpenTools();
                break;
            case 25:
                SwitchPage(Buttons.RightShoulder, 1);
                break;
            case 26:
                ClickTool("FLIGHT TOOL TRACK BERTH");
                if (reference != Reference.Berth || !showHelm)
                    throw new InvalidOperationException($"Track berth left reference {reference}, helm {showHelm}.");
                break;
            case 27:
                OpenTools();
                break;
            case 28:
                SwitchPage(Buttons.RightShoulder, 1);
                break;
            case 29:
                ClickTool("FLIGHT TOOL APPROACH");
                if (maneuver != Maneuver.Approach)
                    throw new InvalidOperationException("Approach tool did not engage the maneuver.");
                break;
            case 30:
                OpenTools();
                break;
            case 31:
                SwitchPage(Buttons.RightShoulder, 1);
                break;
            case 32:
                var range = HoldRange;
                ClickTool("FLIGHT TOOL WIDEN RANGE");
                if (HoldRange != Math.Min(450, range + 25))
                    throw new InvalidOperationException($"Widen range tool moved {range} to {HoldRange}.");
                break;
            case 33:
                OpenTools();
                break;
            case 34:
                SwitchPage(Buttons.RightShoulder, 1);
                break;
            case 35:
                var narrowed = HoldRange;
                ClickTool("FLIGHT TOOL TIGHTEN RANGE");
                if (HoldRange != Math.Max(100, narrowed - 25))
                    throw new InvalidOperationException($"Tighten range tool moved {narrowed} to {HoldRange}.");
                break;
            case 36:
                OpenTools();
                break;
            case 37:
                ClickTool("FLIGHT TOOL FLIGHT COMPUTER");
                if (showHelm) throw new InvalidOperationException("Flight computer tool did not close the computer.");
                break;
            case 38:
                campaign = Campaign.Legacy();
                campaign.Of(Banner.Freehold).Credits = 9000;
                campaign.Local.Port!.Stock = new(Alloy: 54, Cells: 50);
                if (!ProbeCommission(Hull.Escort, Catalog.Home).Ok) throw new InvalidOperationException("Wing fixture failed to commission an escort.");
                var member = campaign.State.Ships[^1];
                if (!Apply(new Recruit(member.Id, member.RequiredCrew)).Ok ||
                    !Apply(new Assign(member.Id, new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: campaign.Flagship.Id))).Ok)
                    throw new InvalidOperationException("Wing fixture failed to assign the escort.");
                SelectShip(campaign.Flagship);
                ReleaseHelm();
                Navigate(Deck.Atlas);
                Navigate(Deck.Cockpit);
                flightClock.Reset();
                laneLocked = false;
                claimCourse = null;
                toastSeconds = 0;
                navCooldown = 0;
                ship = campaign.Flagship;
                ship.Docked = false;
                ship.Position = new(500, 0);
                ship.Heading = 0;
                ship.Velocity = default;
                member.Sector = Catalog.Home;
                member.Position = ship.Position + new Numerics(0, 110);
                camera = X(ship.Position);
                campaign.Local.Rocks.Clear();
                controllerDrift = false;
                pendingDash = pendingVent = false;
                pendingDashDirection = 0;
                Input();
                break;
            case 39:
                OpenTools();
                break;
            case 40:
                SwitchPage(Buttons.LeftShoulder, 2);
                captureNext = "tools-convoy-escort";
                break;
            case 41:
                var beforeShape = campaign.State.Wing.Shape;
                ClickTool("FLIGHT TOOL FORMATION");
                if (campaign.State.Wing.Shape != NextEnum(beforeShape) || !showHelm)
                    throw new InvalidOperationException($"Formation tool did not cycle {beforeShape}: {campaign.State.Wing.Shape}, helm {showHelm}.");
                break;
            case 42:
                OpenTools();
                break;
            case 43:
                SwitchPage(Buttons.LeftShoulder, 2);
                break;
            case 44:
                ClickTool("FLIGHT TOOL WING HOLD");
                if (campaign.ActiveWingOrder != WingOrder.Hold)
                    throw new InvalidOperationException($"Wing hold tool left order {campaign.ActiveWingOrder}.");
                break;
            case 45:
                OpenTools();
                break;
            case 46:
                SwitchPage(Buttons.LeftShoulder, 2);
                break;
            case 47:
                ClickTool("FLIGHT TOOL RELEASE COMPUTER");
                if (showHelm || reference != Reference.None)
                    throw new InvalidOperationException("Release computer tool left tracking active.");
                break;
            case 48:
                settings = new GameSettings { GlyphFamily = "xbox", ToggleCut = true, ToggleFire = true, StickResponsePercent = 100 };
                bindings = InputBindings.CreateDefault();
                ApplyRuntimeSettings();
                ship = campaign.Flagship;
                ship.Docked = false;
                ship.Position = new(500, 0);
                ship.Heading = 0;
                ship.Velocity = default;
                ship.Heat = 0;
                ship.Shield = ship.MaximumShield;
                ship.FireCooldown = 0;
                campaign.Local.Rocks.Clear();
                campaign.State.Shots.Clear();
                Input();
                var middle = ShapeResponse(.5f);
                settings.StickResponsePercent = 50;
                var fine = ShapeResponse(.5f);
                settings.StickResponsePercent = 150;
                var fast = ShapeResponse(.5f);
                if (!(fine < middle && middle < fast && ShapeResponse(1f) == 1f && ShapeResponse(0f) == 0f))
                    throw new InvalidOperationException($"Stick response curve failed: {fine}, {middle}, {fast}.");
                float MeasureResponse(float percent)
                {
                    settings.StickResponsePercent = (int)percent;
                    ship.Velocity = default;
                    ship.TurnSpeed = 0;
                    ship.Heat = 0;
                    Input(stick: new Vector2(0f, .5f));
                    var speed = ship.Velocity.Length();
                    Input();
                    return speed;
                }
                var standardSpeed = MeasureResponse(100);
                var preciseSpeed = MeasureResponse(50);
                var quickSpeed = MeasureResponse(150);
                if (!(preciseSpeed < standardSpeed && standardSpeed < quickSpeed))
                    throw new InvalidOperationException($"Stick response did not change flight output: {preciseSpeed}, {standardSpeed}, {quickSpeed}.");
                settings.StickResponsePercent = 100;
                CycleStickResponse();
                if (settings.StickResponsePercent != 125) throw new InvalidOperationException("Stick response did not cycle to 125%.");
                settings.StickResponsePercent = 100;
                settings.ToggleCut = settings.ToggleFire = true;
                Input(lt: 1);
                Input();
                if (!cutLatched || !cutterHeld) throw new InvalidOperationException("Toggle cut did not latch after trigger release.");
                Input(lt: 1);
                Input();
                if (cutLatched || cutterHeld) throw new InvalidOperationException("A second cut trigger press did not release the toggle.");
                Input(rt: 1);
                Input();
                for (var i = 0; i < 4; i++) Input();
                if (!fireLatched || campaign.State.Shots.Count == 0 && ship.FireCooldown == 0 && ship.Heat <= 0)
                    throw new InvalidOperationException("Toggle fire did not keep firing after trigger release.");
                Input(Buttons.LeftShoulder);
                Input();
                if (fireLatched || cutLatched)
                    throw new InvalidOperationException("Braking did not release the trigger toggles.");
                var settingsPath = Path.Combine(probeDirectory!, "probe.settings.json");
                settings.ToggleCut = settings.ToggleFire = true;
                settings.Save(settingsPath);
                var loadedSettings = GameSettings.Load(settingsPath);
                if (!loadedSettings.ToggleCut || !loadedSettings.ToggleFire || loadedSettings.StickResponsePercent != 100)
                    throw new InvalidOperationException("Controller comfort settings did not round-trip.");
                Console.WriteLine("Flight tools passed: hold Y opened 3 single-press pages; dash, vent, drift toggle, power, cutter, plant, computer, helm references/manoeuvres/range, formation, wing hold and release worked from the pad.");
                Console.WriteLine("Controller comfort passed: cut/fire trigger toggles latch and release on brake; stick response 50-150% kept full deflection and round-tripped.");
                Exit();
                break;
        }
        draw.DrawnStrings?.Clear();
    }
}

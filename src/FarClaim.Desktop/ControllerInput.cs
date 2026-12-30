using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool controllerActive;
    private Vector2? menuPointer;
    private double cockpitPointerHold;
    private double cockpitToolsHold;
    private bool cockpitPointerActive;

    // Tap Back for Atlas, hold Back for the command grid. Tap Y for Mining operations,
    // hold Y for Flight tools. Holding consumes the release once the panel opens.
    private bool ReadCockpitPointer(GamePadState pad, GamePadState previous, double elapsed)
    {
        if (deck != Deck.Cockpit || !pad.IsConnected || !controllerActive || whatsNewOpen)
        {
            cockpitPointerHold = 0;
            cockpitToolsHold = 0;
            cockpitPointerActive = false;
            return false;
        }
        if (cockpitPointerActive && practice == null)
        {
            cockpitToolsHold = 0;
            if (GamepadPressed(pad, previous, Buttons.B) || GamepadPressed(pad, previous, Buttons.Back))
            {
                cockpitPointerActive = false;
                menuPointer = null;
                cockpitPointerHold = 0;
            }
            else if (!ReadMenuPointer(pad, previous, elapsed))
            {
                var direction = RepeatControllerDirection(pad, elapsed);
                if (direction.Y != 0) MoveFocusVertically(direction.Y);
                else if (direction.X != 0) MoveFocusAcross(direction.X);
                else if (GamepadPressed(pad, previous, Buttons.A)) ActivateFocused();
            }
            return true;
        }
        if (pad.IsButtonDown(Buttons.Back))
        {
            cockpitPointerHold += Math.Clamp(elapsed, 0, .1);
            if (cockpitPointerHold >= .24)
            {
                if (practice == null)
                {
                    SetControllerPanel(destinations: true);
                    return true;
                }
                cockpitPointerActive = true;
                menuPointer ??= viewport.Center.ToVector2();
                ReadMenuPointer(pad, previous, elapsed);
            }
            return true;
        }
        if (previous.IsButtonDown(Buttons.Back))
        {
            if (cockpitPointerHold > 0 && !cockpitPointerActive) Navigate(Deck.Atlas);
            menuPointer = null;
            cockpitPointerActive = false;
            cockpitPointerHold = 0;
            return true;
        }
        if (!cockpitPointerActive && FlightDown(pad, Buttons.Y))
        {
            cockpitToolsHold += Math.Clamp(elapsed, 0, .1);
            if (cockpitToolsHold >= .24)
            {
                SetControllerPanel(tools: true);
                return true;
            }
            return false;
        }
        if (!cockpitPointerActive && FlightDown(previous, Buttons.Y))
        {
            var tapped = cockpitToolsHold > 0 && cockpitToolsHold < .24;
            cockpitToolsHold = 0;
            if (tapped)
            {
                OpenMiningOperations();
                return true;
            }
            return false;
        }
        cockpitToolsHold = 0;
        return false;
    }
    private Point controllerDirection;
    private float controllerRepeat;
    private string ControllerFlightHint =>
        $"{MoveStick} {(settings.ShipRelativeMovement ? "thrust/strafe" : "steer")} · {AimStick} {(settings.ShipRelativeMovement ? "aim" : "guns")} · {FlightKey(Buttons.LeftShoulder)} brake · {FlightKey(Buttons.LeftTrigger)} cut · " +
        $"{FlightKey(Buttons.RightTrigger)} fire · {FlightKey(Buttons.A)} berth · {FlightKey(Buttons.B)} jump · {FlightKey(Buttons.X)} survey";
    private string ControllerDeckHint =>
        $"LS or D-pad cursor · {PadLabel(Buttons.A)} select · {PadLabel(Buttons.B)} back · {PadLabel(Buttons.RightShoulder)} primary · {PadLabel(Buttons.Start)} settings";

    private static bool GamepadPressed(GamePadState pad, GamePadState previous, Buttons button) =>
        pad.IsConnected && pad.IsButtonDown(button) && !previous.IsButtonDown(button);

    private static float stickDeadZone = .18f;
    private static readonly int[] StickDeadZoneSteps = [6, 12, 18, 26, 34];
    private static readonly int[] StickResponseSteps = [50, 75, 100, 125, 150];
    private float rumbleLow;
    private float rumbleHigh;
    private bool rumbleSent;
    private int observedDashCooldown;
    // The last level sent to the motors, kept so probes can check rumble without a physical controller.
    private (float Low, float High) presentedRumble;

    private static float ControllerAxis(float value) =>
        MathF.Abs(value) < stickDeadZone ? 0 : Math.Clamp((value - MathF.Sign(value) * stickDeadZone) / (1 - stickDeadZone), -1f, 1f);

    private void CycleStickDeadZone()
    {
        var next = Array.FindIndex(StickDeadZoneSteps, step => step > settings.StickDeadZonePercent);
        settings.StickDeadZonePercent = StickDeadZoneSteps[next < 0 ? 0 : next];
        stickDeadZone = settings.StickDeadZonePercent / 100f;
        SaveSettingsQuietly();
    }

    private void CycleStickResponse()
    {
        var next = Array.FindIndex(StickResponseSteps, step => step > settings.StickResponsePercent);
        settings.StickResponsePercent = StickResponseSteps[next < 0 ? 0 : next];
        SaveSettingsQuietly();
    }

    // A shaped response keeps full deflection while making smaller tilts finer (50%)
    // or quicker to reach (150%). The default 100% is the original linear axis.
    private float ShapeResponse(float axis)
    {
        var percent = settings.StickResponsePercent;
        if (percent == 100 || axis == 0) return axis;
        return MathF.Sign(axis) * MathF.Pow(MathF.Abs(axis), 100f / percent);
    }

    private Numerics ShapeDemand(float x, float y)
    {
        var length = MathF.Sqrt(x * x + y * y);
        if (length <= 0) return default;
        var shaped = ShapeResponse(length) / length;
        return new Numerics(x * shaped, y * shaped);
    }

    private void AddRumble(float low, float high)
    {
        if (!settings.ControllerRumble) return;
        rumbleLow = Math.Min(1f, rumbleLow + low);
        rumbleHigh = Math.Min(1f, rumbleHigh + high);
    }

    private void RecordSignalRumble(Signal signal, bool playerHit)
    {
        switch (signal.Kind)
        {
            case NoticeKind.Hit when playerHit:
                AddRumble(.55f, .35f);
                break;
            case NoticeKind.Shot when signal.Source == campaign.Flagship.Id:
                AddRumble(0, .16f);
                break;
            case NoticeKind.Break when Microsoft.Xna.Framework.Vector2.DistanceSquared(X(signal.From), X(campaign.Flagship.Position)) < 260 * 260:
                AddRumble(.3f, .25f);
                break;
            case NoticeKind.Jump:
                AddRumble(.4f, .2f);
                break;
        }
    }

    private void UpdateRumble(float dt)
    {
        var ship = campaign.Flagship;
        if (ship.DashCooldown > observedDashCooldown) AddRumble(.5f, .2f);
        observedDashCooldown = ship.DashCooldown;
        var keep = MathF.Exp(-Math.Max(dt, 0f) / .12f);
        rumbleLow *= keep;
        rumbleHigh *= keep;
        var inFlight = deck == Deck.Cockpit && !ship.Docked && !planningPaused;
        var low = inFlight && ship.DriveOutput.Boosting ? Math.Max(rumbleLow, .22f) : rumbleLow;
        var high = inFlight && ship.VentTicks > 0 ? Math.Max(rumbleHigh, .2f) : rumbleHigh;
        if (!settings.ControllerRumble || !inFlight && rumbleLow < .01f && rumbleHigh < .01f) low = high = 0;
        if (low < .01f) low = 0;
        if (high < .01f) high = 0;
        presentedRumble = (low, high);
        ProbeRumble(low, high);
        if (probeDirectory is not null || !IsActive && low + high > 0) return;
        if (low + high <= 0 && !rumbleSent) return;
        if (padSlot is >= 0 and < VirtualSlot) GamePad.SetVibration((PlayerIndex)padSlot, low, high);
        rumbleSent = low + high > 0;
    }

    // Read both sticks without axis clipping. The configured radial dead zone also
    // applies to shallow steering angles and slow pointer movement.
    private GamePadState ReadFlightPad() => ReadControllers();

    private float? manualGunBearing;

    private void ObserveController(GamePadState pad, GamePadState previous, KeyboardState keyboard, MouseState mouse)
    {
        if (virtualPad is not null)
        {
            controllerActive = true;
            return;
        }
        if (!pad.IsConnected || keyboard.GetPressedKeyCount() > 0 || mouse.Position != lastMouse.Position ||
            mouse.ScrollWheelValue != lastMouse.ScrollWheelValue || mouse.LeftButton != lastMouse.LeftButton ||
            mouse.RightButton != lastMouse.RightButton || mouse.MiddleButton != lastMouse.MiddleButton)
            controllerActive = false;
        if (!pad.IsConnected) return;
        if (pad.IsConnected != previous.IsConnected || pad.Buttons != previous.Buttons ||
            pad.DPad != previous.DPad || pad.Triggers != previous.Triggers ||
            ControllerAxis(pad.ThumbSticks.Left.Length()) != 0 ||
            ControllerAxis(pad.ThumbSticks.Right.Length()) != 0)
            controllerActive = true;
    }

    // Work in displayed pixels. The same inverse mapping as the mouse handles
    // letterboxing, stacked charts and multi-column console layouts.
    private bool ReadMenuPointer(GamePadState pad, GamePadState previous, double elapsed)
    {
        if (controllerActive && pad.DPad != default && PointerTarget() is { Focusable: true } originTarget)
            focus = hotspots.IndexOf(originTarget);
        if (!controllerActive || deck == Deck.Cockpit && !ControllerPanelOpen && !cockpitPointerActive && !whatsNewOpen || naming != null ||
            rebindingAction != null || pendingPadSwap != null ||
            pad.DPad != default || pad.IsButtonDown(Buttons.LeftShoulder) || pad.IsButtonDown(Buttons.RightShoulder) ||
            pad.IsButtonDown(Buttons.B) || pad.IsButtonDown(Buttons.Start) || pad.IsButtonDown(Buttons.Back) && !cockpitPointerActive && !ControllerPanelOpen)
        {
            menuPointer = null;
            return false;
        }
        var stick = pad.ThumbSticks.Left;
        var strength = ControllerAxis(stick.Length());
        var screen = GraphicsDevice.PresentationParameters;
        var bounds = stackedAtlas || AdaptiveConsole
            ? new Rectangle(0, 0, screen.BackBufferWidth, screen.BackBufferHeight) : viewport;
        if (bounds.IsEmpty || (menuPointer == null && strength == 0)) return false;
        var position = menuPointer ?? SnappedPointer() ?? bounds.Center.ToVector2();
        if (strength > 0)
        {
            var speed = bounds.Height * (.14f * strength + 1.1f * strength * strength);
            if (strength < .8f && PointerTarget() != null) speed *= .7f;
            position += Vector2.Normalize(new Vector2(stick.X, -stick.Y)) * speed * Math.Clamp((float)elapsed, 0, .05f);
        }
        menuPointer = Vector2.Clamp(position, new(bounds.Left, bounds.Top), new(bounds.Right - 1, bounds.Bottom - 1));
        var inside = TryMapPointer(menuPointer.Value, out cursor);
        if (!GamepadPressed(pad, previous, Buttons.A)) return false;
        if (inside) ActivateAt(cursor);
        return true;
    }

    private Hotspot? PointerTarget()
    {
        if (menuPointer is not { } p || !TryMapPointer(p, out var location)) return null;
        for (var i = hotspots.Count - 1; i >= 0; i--)
            if (hotspots[i].Rect.Contains(location.ToPoint())) return hotspots[i];
        return null;
    }

    // The controller cursor stays on screen wherever a controller points at menus. It rests on the
    // selected choice and the D-pad snaps it between choices. Pushing the left stick frees it.
    private bool PadCursorShown => controllerActive && lastGamepad.IsConnected && naming == null &&
        (deck != Deck.Cockpit || ControllerPanelOpen || cockpitPointerActive || whatsNewOpen);

    private Vector2? SnappedPointer()
    {
        if (focus < 0 || focus >= hotspots.Count) return null;
        var box = hotspots[focus].Rect;
        var center = box.Center.ToVector2();
        // Rest over the leading icon on wide controls, leaving the action name readable.
        if (box.Width >= 150 && hotspots[focus].ChartSector is null) center.X = box.Left + 24;
        if (stackedAtlas || AdaptiveConsole) return FocusPosition(center);
        return MapPointBetween(center, new(0, 0, Width, canvasHeight), viewport, out var origin) ? origin : null;
    }

    private void DrawMenuPointer()
    {
        if (!PadCursorShown) return;
        var free = menuPointer;
        if ((free ?? SnappedPointer()) is not { } p) return;
        var target = free != null ? PointerTarget() : hotspots[focus];
        var pressed = lastGamepad.IsButtonDown(Buttons.A);
        var color = target == null ? Ink.Text : target.Enabled ? Ink.Amber : Ink.Red;
        var radius = Math.Clamp(viewport.Height / 58f, 12, 32) * (pressed ? .75f : 1);
        draw.Begin();
        draw.Circle(p, radius, Ink.Background, 6, 36);
        draw.Circle(p, radius, color, 3, 36);
        draw.Circle(p, 3, Ink.Background, 4);
        draw.Circle(p, 2, color, 3);
        if (target is { Enabled: false })
            draw.Line(p + new Vector2(-8, 8), p + new Vector2(8, -8), color, 3);
        draw.End();
    }

    private Point RepeatControllerDirection(GamePadState pad, double elapsed)
    {
        var stick = pad.ThumbSticks.Left;
        var horizontal = (pad.IsButtonDown(Buttons.DPadRight) ? 1 : 0) - (pad.IsButtonDown(Buttons.DPadLeft) ? 1 : 0);
        var vertical = (pad.IsButtonDown(Buttons.DPadDown) ? 1 : 0) - (pad.IsButtonDown(Buttons.DPadUp) ? 1 : 0);
        if (naming != null && horizontal == 0 && vertical == 0 && stick.LengthSquared() >= .55f * .55f)
        {
            if (MathF.Abs(stick.X) > MathF.Abs(stick.Y)) horizontal = Math.Sign(stick.X);
            else vertical = -Math.Sign(stick.Y);
        }
        var direction = horizontal != 0 ? new Point(horizontal, 0) : new Point(0, vertical);
        if (direction != controllerDirection)
        {
            controllerDirection = direction;
            controllerRepeat = .36f;
            return direction;
        }
        if (direction == Point.Zero) return Point.Zero;
        controllerRepeat -= Math.Clamp((float)elapsed, 0, .25f);
        if (controllerRepeat > 0) return Point.Zero;
        controllerRepeat = .12f;
        return direction;
    }

    // Returns true when a controller command owns the input frame.
    private bool ReadControllerDeck(GamePadState pad, GamePadState previous, double elapsed)
    {
        if (!pad.IsConnected)
        {
            controllerDirection = Point.Zero;
            return false;
        }
        bool Press(Buttons button) => GamepadPressed(pad, previous, button);
        if (Press(Buttons.Start))
        {
            if (deck == Deck.Settings) CloseSettings();
            else OpenSettings();
            return true;
        }
        if (Press(Buttons.Back))
        {
            Navigate(deck == Deck.Atlas ? Deck.Cockpit : Deck.Atlas);
            return true;
        }
        if (deck == Deck.Cockpit)
        {
            controllerDirection = Point.Zero;
            return false;
        }
        if (Press(Buttons.B))
        {
            if (deck == Deck.Station && BackFromStationTools()) return true;
            if (deck == Deck.Settings) CloseSettings();
            else if (deck == Deck.Atlas && postureDraft is not null) postureDraft = null;
            else if (deck == Deck.Atlas && routeDraft is not null) CancelRouteDraft();
            else if (deck == Deck.Atlas && occupiedClaimReview is not null) occupiedClaimReview = null;
            else Navigate(Deck.Cockpit);
            return true;
        }
        if (deck == Deck.Atlas && !ExpandedCommands && routeDraft is null && postureDraft is null && occupiedClaimReview is null)
        {
            if (Press(Buttons.X)) { MarkWaypoint(); return true; }
            if (Press(Buttons.LeftStick)) { PlotFlight(); return true; }
        }
        var direction = RepeatControllerDirection(pad, elapsed);
        if (direction.Y != 0)
        {
            MoveDeckFocusVertically(direction.Y);
            return true;
        }
        if (direction.X != 0)
        {
            var label = focus >= 0 && focus < hotspots.Count ? hotspots[focus].Label : null;
            if (deck == Deck.Settings && IsMixerLabel(label))
                AdjustSettingSlider(label!, direction.X * .05f);
            else if (!MoveChartFocus(direction.X, 0)) MoveFocusAcross(direction.X);
            return true;
        }
        if (Press(Buttons.Y) && CanShowLesson)
        {
            OpenTraining();
            return true;
        }
        if (Press(Buttons.RightShoulder))
        {
            FocusPrimaryAction();
            return true;
        }
        if (Press(Buttons.LeftShoulder))
        {
            FocusCommandWorkspace();
            return true;
        }
        if (Press(Buttons.A))
        {
            if (focus < 0 && settings.GuidedCampaign && deck == Deck.Charter) FocusPrimaryAction();
            else ActivateFocused();
            return true;
        }
        return false;
    }

    private void MoveDeckFocusVertically(int direction)
    {
        if (MoveChartFocus(0, direction)) return;
        // The fitting workspace's staggered rows use reading order to avoid focus traps.
        if (deck == Deck.Station && service == ServicePage.Fittings) MoveFocus(direction);
        else if (deck is Deck.Fleet or Deck.Station or Deck.Settings or Deck.Help) MoveFocusVertically(direction);
        else MoveFocus(direction);
    }

    private int PrimaryActionIndex() => GuidedFocus() ??
        hotspots.FindIndex(item => item is { Enabled: true, PrimaryFocus: true });

    private void FocusPrimaryAction()
    {
        focus = PrimaryActionIndex();
    }

    private void ActivateFocused()
    {
        if (focus >= 0 && focus < hotspots.Count && hotspots[focus].Enabled)
        {
            ProbeActivation(hotspots[focus], controllerActive ? "controller_focus" : "keyboard_focus");
            hotspots[focus].Activate();
        }
    }

    private void ToggleFlightAssist() => flightAssist = flightAssist switch
    {
        FlightAssist.Coast => FlightAssist.Free,
        FlightAssist.Free => FlightAssist.Course,
        _ => FlightAssist.Coast
    };

    private void OpenMiningOperations()
    {
        selectedSector = campaign.Flagship.Sector;
        focusFuelChoice = deck == Deck.Cockpit && campaign.Flagship.Cargo.Ice > 0;
        if (focusFuelChoice || campaign.Flagship.Packed.Total > 0) millPage = MillPage.Press;
        if (focusFuelChoice) fuelTipSeconds = 0;
        commandTab = CommandTab.Mining;
        Navigate(Deck.Command);
    }
}

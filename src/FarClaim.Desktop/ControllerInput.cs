using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool controllerActive;
    private Point controllerDirection;
    private float controllerRepeat;
    private string ControllerFlightHint =>
        $"{(bindings.SwapFlightSticks ? "RS" : "LS")} thrust/strafe · {(bindings.SwapFlightSticks ? "LS" : "RS")} aim · {FlightKey(Buttons.LeftShoulder)} brake · {FlightKey(Buttons.LeftTrigger)} cut · " +
        $"{FlightKey(Buttons.RightTrigger)} fire · {FlightKey(Buttons.A)} berth · {FlightKey(Buttons.B)} jump · {FlightKey(Buttons.X)} survey";
    private const string ControllerDeckHint = "D-pad / LS move · A select · B back · RB primary · Menu Settings";

    private static bool GamepadPressed(GamePadState pad, GamePadState previous, Buttons button) =>
        pad.IsConnected && pad.IsButtonDown(button) && !previous.IsButtonDown(button);

    private static float ControllerAxis(float value) =>
        MathF.Abs(value) < .18f ? 0 : Math.Clamp((value - MathF.Sign(value) * .18f) / .82f, -1f, 1f);

    private void ObserveController(GamePadState pad, GamePadState previous, KeyboardState keyboard, MouseState mouse)
    {
        if (!pad.IsConnected || keyboard.GetPressedKeyCount() > 0 || mouse.Position != lastMouse.Position ||
            mouse.ScrollWheelValue != lastMouse.ScrollWheelValue || mouse.LeftButton != lastMouse.LeftButton ||
            mouse.RightButton != lastMouse.RightButton || mouse.MiddleButton != lastMouse.MiddleButton)
            controllerActive = false;
        if (!pad.IsConnected) return;
        if (pad != previous || ControllerAxis(pad.ThumbSticks.Left.Length()) != 0 ||
            ControllerAxis(pad.ThumbSticks.Right.Length()) != 0)
            controllerActive = true;
    }

    private Point RepeatControllerDirection(GamePadState pad, double elapsed)
    {
        var stick = pad.ThumbSticks.Left;
        var horizontal = (pad.IsButtonDown(Buttons.DPadRight) ? 1 : 0) - (pad.IsButtonDown(Buttons.DPadLeft) ? 1 : 0);
        var vertical = (pad.IsButtonDown(Buttons.DPadDown) ? 1 : 0) - (pad.IsButtonDown(Buttons.DPadUp) ? 1 : 0);
        if (horizontal == 0 && vertical == 0 && stick.LengthSquared() >= .55f * .55f)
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
            if (deck == Deck.Settings) CloseSettings();
            else if (deck == Deck.Atlas && postureDraft is not null) postureDraft = null;
            else if (deck == Deck.Atlas && routeDraft is not null) CancelRouteDraft();
            else if (deck == Deck.Atlas && occupiedClaimReview is not null) occupiedClaimReview = null;
            else Navigate(Deck.Cockpit);
            return true;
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
            ActivateFocused();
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

    private void FocusPrimaryAction()
    {
        var primary = hotspots.FindIndex(item => item is { Enabled: true, PrimaryFocus: true });
        if (primary >= 0) focus = primary;
    }

    private void ActivateFocused()
    {
        if (focus >= 0 && focus < hotspots.Count && hotspots[focus].Enabled)
            hotspots[focus].Activate();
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
        if (campaign.Flagship.Packed.Total > 0) millPage = MillPage.Press;
        commandTab = CommandTab.Mining;
        Navigate(Deck.Command);
    }
}

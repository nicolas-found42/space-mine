using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Flight buttons can swap functions. Deck controls stay fixed, including in the editor.
    private bool showControllerBindings;
    private Buttons? pendingPadSwap;
    private int nameCharacter;
    private const string ControllerAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ 0123456789-.'abcdefghijklmnopqrstuvwxyz";

    private string FlightKey(Buttons action) => bindings.FlightButtons[action] switch
    {
        Buttons.LeftTrigger => "LT", Buttons.RightTrigger => "RT",
        Buttons.LeftStick => "L3", Buttons.RightStick => "R3",
        Buttons.LeftShoulder => "LB", Buttons.RightShoulder => "RB",
        Buttons.DPadUp => "UP", Buttons.DPadDown => "DOWN",
        Buttons.DPadLeft => "LEFT", Buttons.DPadRight => "RIGHT",
        var button => button.ToString()
    };

    private bool FlightDown(GamePadState pad, Buttons action) => bindings.FlightButtons[action] switch
    {
        Buttons.LeftTrigger => pad.Triggers.Left > .22f,
        Buttons.RightTrigger => pad.Triggers.Right > .22f,
        var button => pad.IsButtonDown(button)
    };

    private void ChooseFlightButton(Buttons action)
    {
        if (pendingPadSwap is not { } other)
        {
            pendingPadSwap = action;
            return;
        }
        var map = bindings.FlightButtons;
        (map[action], map[other]) = (map[other], map[action]);
        pendingPadSwap = null;
        SaveBindingsQuietly();
    }

    private void DrawControllerBindings(Rectangle box, bool spacious)
    {
        var left = box.X + 18;
        Section("FLIGHT BUTTONS", left, box.Y + 16, Ink.Amber, Mark.Drive);
        Control(new(box.Right - 668, box.Y + 7, 235, 32), "SWAP FLIGHT STICKS", () =>
        {
            bindings.SwapFlightSticks = !bindings.SwapFlightSticks;
            SaveBindingsQuietly();
        }, selected: bindings.SwapFlightSticks, visible: bindings.SwapFlightSticks ? "STEER WITH LEFT STICK" : "STEER WITH RIGHT STICK");
        Control(new(box.Right - 211, box.Y + 7, 189, 32), "RESET FLIGHT BUTTONS", () =>
        {
            bindings.ResetFlightButtons();
            bindings.SwapFlightSticks = false;
            pendingPadSwap = null;
            SaveBindingsQuietly();
        }, visible: "RESET BUTTONS");
        var instruction = pendingPadSwap is { } action
            ? $"Select another action to exchange {FlightKey(action)} with its button. Select the same row to cancel."
            : "Select two actions to swap buttons. The stick switch exchanges aim and thrust. Menu controls stay fixed.";
        DrawTrimmed(instruction, left, box.Y + 44, box.Width - 36, 13, Ink.Amber);
        var height = spacious ? 63 : 34;
        var width = (box.Width - 46) / 2;
        for (var i = 0; i < InputBindings.FlightActions.Length; i++)
        {
            var (key, label) = InputBindings.FlightActions[i];
            var bounds = new Rectangle(left + i / 7 * (width + 10), box.Y + 68 + i % 7 * height, width, height - 4);
            Control(bounds, $"FLIGHT BUTTON {label}", () => ChooseFlightButton(key),
                selected: pendingPadSwap == key, visible: label, shortcut: FlightKey(key),
                accessibleText: $"{label}, {FlightKey(key)}" + (pendingPadSwap == key ? ", selected for swap" : ""));
        }
    }

    private void EditControllerName(GamePadState pad, GamePadState previous, double elapsed, KeyboardState keyboard)
    {
        var step = pad.IsConnected ? RepeatControllerDirection(pad, elapsed) : Point.Zero;
        nameCharacter = (nameCharacter + step.X + 10 * step.Y + ControllerAlphabet.Length) % ControllerAlphabet.Length;
        if (GamepadPressed(pad, previous, Buttons.B)) naming = null;
        else if (GamepadPressed(pad, previous, Buttons.A)) EditName(new KeyboardState(Keys.Enter));
        else if (GamepadPressed(pad, previous, Buttons.X)) TypeLetter(ControllerAlphabet[nameCharacter]);
        else if (GamepadPressed(pad, previous, Buttons.Y) && lettering.Length > 0) lettering = lettering[..^1];
        else EditName(keyboard);
    }
}

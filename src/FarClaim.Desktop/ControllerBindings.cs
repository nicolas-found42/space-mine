using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Flight actions can take any controller button except Start and View, which stay with the decks.
    // The map remains a permutation of the 14 flight buttons: taking a button hands the old one to the
    // action that held it, so every action always has exactly one button.
    private bool showControllerBindings;
    private Buttons? pendingPadSwap;
    private string padBindingNotice = "";
    private int nameCharacter;
    private const string ControllerAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ 0123456789-.'abcdefghijklmnopqrstuvwxyz";

    private string FlightKey(Buttons action) => PadLabel(bindings.FlightButtons[action]);

    private string PadLabel(Buttons button)
    {
        var playStation = PadFamily == "playstation";
        var nintendo = PadFamily == "nintendo";
        return button switch
        {
            Buttons.Start => playStation ? "OPTIONS" : nintendo ? "+" : "MENU",
            Buttons.Back => playStation ? settings.GlyphFamily == "auto" && dualShock ? "SHARE" : "CREATE" : nintendo ? "-" : "VIEW",
            Buttons.A when nintendo => "B", Buttons.B when nintendo => "A",
            Buttons.X when nintendo => "Y", Buttons.Y when nintendo => "X",
            Buttons.LeftShoulder when nintendo => "L", Buttons.RightShoulder when nintendo => "R",
            Buttons.LeftTrigger when nintendo => "ZL", Buttons.RightTrigger when nintendo => "ZR",
            Buttons.A when playStation => "CROSS", Buttons.B when playStation => "CIRCLE",
            Buttons.X when playStation => "SQUARE", Buttons.Y when playStation => "TRIANGLE",
            Buttons.LeftTrigger => playStation ? "L2" : "LT", Buttons.RightTrigger => playStation ? "R2" : "RT",
            Buttons.LeftShoulder => playStation ? "L1" : "LB", Buttons.RightShoulder => playStation ? "R1" : "RB",
            Buttons.LeftStick => "L3", Buttons.RightStick => "R3",
            Buttons.DPadUp => "UP", Buttons.DPadDown => "DOWN",
            Buttons.DPadLeft => "LEFT", Buttons.DPadRight => "RIGHT",
            _ => button.ToString()
        };
    }

    private bool FlightDown(GamePadState pad, Buttons action) => PadDown(pad, bindings.FlightButtons[action]);

    private static bool PadDown(GamePadState pad, Buttons button) => button switch
    {
        Buttons.LeftTrigger => pad.Triggers.Left > .22f,
        Buttons.RightTrigger => pad.Triggers.Right > .22f,
        _ => pad.IsButtonDown(button)
    };

    private static string FlightLabel(Buttons action) => Array.Find(InputBindings.FlightActions, pair => pair.Button == action).Label;

    // Selecting a row arms it. A controller press then binds that button; selecting a second row
    // (mouse or keyboard) swaps the two rows' buttons; selecting the same row cancels.
    private void ChooseFlightButton(Buttons action)
    {
        if (pendingPadSwap is not { } other)
        {
            pendingPadSwap = action;
            padBindingNotice = "";
            return;
        }
        pendingPadSwap = null;
        if (other == action)
        {
            padBindingNotice = "PAD REBIND CANCELLED";
            return;
        }
        AssignFlightButton(other, bindings.FlightButtons[action]);
    }

    private void AssignFlightButton(Buttons action, Buttons button)
    {
        var map = bindings.FlightButtons;
        var previous = map[action];
        var holder = map.First(pair => pair.Value == button).Key;
        map[holder] = previous;
        map[action] = button;
        ForkSchemeToCustom();
        padBindingNotice = holder == action
            ? $"{FlightLabel(action).ToUpperInvariant()} STAYS ON {PadLabel(button)}"
            : $"{FlightLabel(action).ToUpperInvariant()} → {PadLabel(button)} · {FlightLabel(holder).ToUpperInvariant()} MOVED TO {PadLabel(previous)}";
        SaveGameSettings();
    }

    // Runs before deck navigation while a row is armed, so A, B and the D-pad bind instead of navigating.
    private void CaptureFlightButton(Buttons action, GamePadState pad, GamePadState previous)
    {
        if (GamepadPressed(pad, previous, Buttons.Start))
        {
            pendingPadSwap = null;
            padBindingNotice = "PAD REBIND CANCELLED";
            return;
        }
        if (GamepadPressed(pad, previous, Buttons.Back))
        {
            padBindingNotice = "VIEW IS RESERVED FOR THE ATLAS";
            return;
        }
        foreach (var (button, _) in InputBindings.FlightActions)
        {
            if (!PadDown(pad, button) || PadDown(previous, button)) continue;
            pendingPadSwap = null;
            AssignFlightButton(action, button);
            return;
        }
    }

    private void DrawControllerBindings(Rectangle box, bool spacious)
    {
        var left = box.X + 18;
        var preset = PadPresetInfo.FromId(settings.PadPreset);
        Control(new(box.Right - 474, box.Y + 5, 254, 32), "PAD PRESET", CyclePadPreset,
            style: ControlStyle.Cycle,
            visible: $"PRESET · {preset.Name.ToUpperInvariant()}");
        Control(new(box.Right - 211, box.Y + 5, 193, 32), "RESET FLIGHT BUTTONS", () =>
        {
            bindings.ResetFlightButtons();
            ApplyPadPreset(PadPresetInfo.Standard);
            pendingPadSwap = null;
            padBindingNotice = "FLIGHT BUTTONS RESET";
            SaveGameSettings();
        }, visible: "RESET BUTTONS");
        var instruction = pendingPadSwap is { } action
            ? $"Press a controller button for {FlightLabel(action)} (Start cancels), or select another row to swap with {FlightKey(action)}."
            : padBindingNotice.Length > 0 ? padBindingNotice
            : "Select an action, then press any button; its old action takes the freed one. Start and View stay with the menus.";
        DrawTrimmed(instruction, left, box.Y + 47, box.Width - 36, 13, pendingPadSwap is not null || padBindingNotice.Length > 0 ? Ink.Amber : Ink.Dim);
        var height = spacious ? 63 : 34;
        var width = (box.Width - 46) / 2;
        for (var i = 0; i < InputBindings.FlightActions.Length; i++)
        {
            var (key, label) = InputBindings.FlightActions[i];
            var bounds = new Rectangle(left + i / 7 * (width + 10), box.Y + 70 + i % 7 * height, width, height - 4);
            Control(bounds, $"FLIGHT BUTTON {label}", () => ChooseFlightButton(key),
                selected: pendingPadSwap == key, style: ControlStyle.Item, visible: label, shortcut: FlightKey(key),
                accessibleText: $"{label}, {FlightKey(key)}" + (pendingPadSwap == key ? ", selected for swap" : ""));
            if (pendingPadSwap == key) Frame(bounds, Ink.Amber);
            else draw.Rect(bounds.X, bounds.Bottom + 1, bounds.Width, 1, Ink.Line);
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

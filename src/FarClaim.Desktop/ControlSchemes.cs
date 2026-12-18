using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed record PadPresetInfo(string Id, string Name, bool SwapSticks)
{
    public static readonly PadPresetInfo Standard = new("standard", "Standard", false);
    public static readonly PadPresetInfo Swapped = new("swapped", "Swapped sticks", true);

    public static PadPresetInfo FromId(string? id) => id == Swapped.Id ? Swapped : Standard;
}

internal sealed record ControlScheme(string Id, string Name, IReadOnlyDictionary<string, Keys> KeyMap)
{
    public const string ClassicId = "classic";
    public const string CustomId = "custom";

    public static readonly ControlScheme Classic = new(ClassicId, "Classic", InputBindings.CreateDefault().Map);
    public static readonly ControlScheme KeyboardMouse = new("keyboard-mouse", "Keyboard + mouse",
        new Dictionary<string, Keys>(Classic.KeyMap)
        {
            [Bind.Reverse] = Keys.S,
            [Bind.StrafeLeft] = Keys.A,
            [Bind.StrafeRight] = Keys.D,
            [Bind.TurnLeft] = Keys.Left,
            [Bind.TurnRight] = Keys.Right,
            // These alternates are now primary keys for other actions.
            [Bind.BrakeAlt] = Keys.None,
            [Bind.TurnLeftAlt] = Keys.None,
            [Bind.TurnRightAlt] = Keys.None
        });

    public static ControlScheme? FromId(string? id) =>
        id == KeyboardMouse.Id ? KeyboardMouse : id == ClassicId ? Classic : null;
}

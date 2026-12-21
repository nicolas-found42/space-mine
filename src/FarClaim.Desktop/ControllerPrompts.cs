using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private string detectedFamily = "xbox";
    private string controllerName = "";
    // DualShock 4 shares the PlayStation layout but prints SHARE where a DualSense prints CREATE.
    private bool dualShock;
    private string PadFamily => settings.GlyphFamily == "auto" ? detectedFamily : settings.GlyphFamily;

    // Four SDL slots plus the playtest controller. The game follows whichever controller
    // the player last used, so picking up a second pad switches prompts and rumble to it.
    private const int VirtualSlot = 4;
    private readonly GamePadState[] padReads = new GamePadState[VirtualSlot + 1];
    private readonly GamePadState[] padSeen = new GamePadState[VirtualSlot + 1];
    private int padSlot = -1;
    private GamePadState previousSlotState;
    private VirtualPad? virtualPad;
    private Func<int, (string Name, string Identifier)>? probePadIdentity;

    private static readonly Buttons[] IntentButtons =
    [
        Buttons.A, Buttons.B, Buttons.X, Buttons.Y, Buttons.Start, Buttons.Back, Buttons.BigButton,
        Buttons.LeftShoulder, Buttons.RightShoulder, Buttons.LeftStick, Buttons.RightStick,
        Buttons.DPadUp, Buttons.DPadDown, Buttons.DPadLeft, Buttons.DPadRight
    ];

    // A press, a firm trigger or a deliberate stick push. Small stick drift on an idle pad does not count.
    private static bool Intent(GamePadState now, GamePadState before)
    {
        if (!now.IsConnected) return false;
        foreach (var button in IntentButtons)
            if (GamepadPressed(now, before, button)) return true;
        return now.Triggers.Left > .5f && before.Triggers.Left <= .5f || now.Triggers.Right > .5f && before.Triggers.Right <= .5f ||
            now.ThumbSticks.Left.Length() > .5f && before.ThumbSticks.Left.Length() <= .5f ||
            now.ThumbSticks.Right.Length() > .5f && before.ThumbSticks.Right.Length() <= .5f;
    }

    private GamePadState ReadControllers()
    {
        for (var slot = 0; slot < VirtualSlot; slot++)
            padReads[slot] = virtualPad is not null ? default : GamePad.GetState((PlayerIndex)slot, GamePadDeadZone.None, GamePadDeadZone.None);
        padReads[VirtualSlot] = virtualPad?.State ?? default;
        var followed = FollowController(padReads);
        ProbePads(padReads);
        return followed;
    }

    private GamePadState FollowController(GamePadState[] reads)
    {
        var chosen = padSlot >= 0 && reads[padSlot].IsConnected ? padSlot : -1;
        var reconnected = chosen >= 0 && !padSeen[chosen].IsConnected;
        if (chosen < 0 || !Intent(reads[chosen], padSeen[chosen]))
            for (var slot = 0; slot < reads.Length; slot++)
                if (slot != chosen && Intent(reads[slot], padSeen[slot]))
                {
                    chosen = slot;
                    break;
                }
        if (chosen < 0) chosen = Array.FindIndex(reads, state => state.IsConnected);
        previousSlotState = chosen >= 0 ? padSeen[chosen] : default;
        Array.Copy(reads, padSeen, reads.Length);
        if (chosen != padSlot || reconnected)
        {
            if (rumbleSent && padSlot is >= 0 and < VirtualSlot && probeDirectory is null)
                GamePad.SetVibration((PlayerIndex)padSlot, 0, 0);
            rumbleSent = false;
            padSlot = chosen;
            UpdatePadIdentity();
        }
        return chosen >= 0 ? reads[chosen] : default;
    }

    private (string Name, string Identifier) PadIdentity(int slot)
    {
        if (slot == VirtualSlot) return virtualPad is { } pad ? (pad.Name, pad.Identifier) : ("", "");
        if (probePadIdentity is { } fake) return fake(slot);
        var capabilities = GamePad.GetCapabilities((PlayerIndex)slot);
        return (capabilities.DisplayName ?? "", capabilities.Identifier ?? "");
    }

    private static string DetectFamily(string name, string identifier)
    {
        var model = name.ToLowerInvariant();
        if (model.Contains("dualsense") || model.Contains("dualshock") || model.Contains("dual shock") ||
            model.Contains("playstation") || model.Contains("ps4") || model.Contains("ps5") ||
            identifier.Contains("054c", StringComparison.OrdinalIgnoreCase) ||
            identifier.Contains("4c05", StringComparison.OrdinalIgnoreCase)) return "playstation";
        if (model.Contains("nintendo") || model.Contains("switch") || model.Contains("joy-con") ||
            identifier.Contains("057e", StringComparison.OrdinalIgnoreCase) ||
            identifier.Contains("7e05", StringComparison.OrdinalIgnoreCase)) return "nintendo";
        return "xbox";
    }

    // Sony product IDs 05C4 and 09CC are the two DualShock 4 revisions. SDL GUIDs store them byte-swapped.
    private static bool DetectDualShock(string name, string identifier)
    {
        var model = name.ToLowerInvariant();
        return model.Contains("dualshock") || model.Contains("dual shock") || model.Contains("ps4") ||
            new[] { "05c4", "c405", "09cc", "cc09" }.Any(id => identifier.Contains(id, StringComparison.OrdinalIgnoreCase));
    }

    private void UpdatePadIdentity()
    {
        var (name, identifier) = padSlot >= 0 ? PadIdentity(padSlot) : ("", "");
        controllerName = name;
        detectedFamily = padSlot >= 0 ? DetectFamily(name, identifier) : "xbox";
        dualShock = detectedFamily == "playstation" && DetectDualShock(name, identifier);
    }

    private string GlyphCaption => settings.GlyphFamily == "auto"
        ? $"AUTO · {PadFamily.ToUpperInvariant()}" : PadFamily.ToUpperInvariant();

    private static bool IsPadKey(string key) => key is
        "A" or "B" or "X" or "Y" or "CROSS" or "CIRCLE" or "SQUARE" or "TRIANGLE" or
        "L1" or "R1" or "L2" or "R2" or "LB" or "RB" or "LT" or "RT" or "L" or "R" or "ZL" or "ZR" or
        "L3" or "R3" or "LS" or "RS" or "DPAD" or "UP" or "DOWN" or "LEFT" or "RIGHT" or
        "OPTIONS" or "CREATE" or "SHARE" or "MENU" or "VIEW" or "+" or "-";

    private static int PadKeyWidth(string key) => key switch
    {
        "L1" or "R1" or "L2" or "R2" or "LB" or "RB" or "LT" or "RT" or "ZL" or "ZR" => 34,
        "LS" or "RS" or "L3" or "R3" => 28,
        _ => 24
    };

    // Keep the spoken button names in the control map. Only the visual cap changes.
    private void PadIcon(string key, int x, int y)
    {
        draw.DrawnStrings?.Add(key);
        var width = PadKeyWidth(key);
        var p = new Vector2(x + width / 2, y + 11);
        var ink = Ink.Text;
        void Stroke(float x1, float y1, float x2, float y2, Color color) =>
            draw.Line(p + new Vector2(x1, y1), p + new Vector2(x2, y2), color, 2);
        void Caption(string label, Color color) =>
            draw.Center(label, p - new Vector2(0, 7), 14 / draw.UiScale, color);

        if (key is "UP" or "DOWN" or "LEFT" or "RIGHT" or "DPAD")
        {
            draw.Rect(x + 8, y + 1, 8, 20, Ink.Dim);
            draw.Rect(x + 2, y + 7, 20, 8, Ink.Dim);
            var shift = key switch
            {
                "UP" => new Point(0, -7), "DOWN" => new Point(0, 7),
                "LEFT" => new Point(-7, 0), "RIGHT" => new Point(7, 0), _ => Point.Zero
            };
            draw.Rect(x + 9 + shift.X, y + 8 + shift.Y, 6, 6, key == "DPAD" ? Ink.Background : Ink.Amber);
            return;
        }
        if (key is "L1" or "R1" or "L2" or "R2" or "LB" or "RB" or "LT" or "RT" or "L" or "R" or "ZL" or "ZR")
        {
            var trigger = key is "LT" or "RT" or "L2" or "R2" or "ZL" or "ZR";
            var box = new Rectangle(x + 1, y + (trigger ? 0 : 2), width - 2, trigger ? 22 : 18);
            CutFill(box, 4, Ink.Background);
            CutOutline(box, 4, ink, 1.5f);
            Caption(key, ink);
            return;
        }
        draw.Circle(p, 6, Ink.Background, 12, 24);
        draw.Circle(p, 10, ink, 1.4f, 24);
        switch (key)
        {
            case "CROSS":
                Stroke(-5, -5, 5, 5, Cyan);
                Stroke(5, -5, -5, 5, Cyan);
                break;
            case "CIRCLE": draw.Circle(p, 6, new Color(255, 137, 136), 2, 20); break;
            case "SQUARE": draw.Outline(new(x + 7, y + 6, 10, 10), new Color(255, 160, 212), 2); break;
            case "TRIANGLE":
                Stroke(0, -6, 6, 5, Ink.Mint);
                Stroke(6, 5, -6, 5, Ink.Mint);
                Stroke(-6, 5, 0, -6, Ink.Mint);
                break;
            case "MENU": case "OPTIONS":
                for (var i = -3; i <= 3; i += 3) Stroke(-5, i, 5, i, ink);
                break;
            case "VIEW":
                draw.Outline(new(x + 6, y + 6, 9, 7), ink);
                draw.Outline(new(x + 9, y + 9, 9, 7), ink);
                break;
            case "CREATE": case "SHARE":
                Stroke(-5, -4, -2, 0, ink);
                Stroke(0, -6, 0, -1, ink);
                Stroke(5, -4, 2, 0, ink);
                break;
            default:
                Caption(key, PadFamily == "xbox" ? key switch
                {
                    "A" => Ink.Mint, "B" => new Color(255, 134, 127), "Y" => Ink.Amber, "X" => Cyan, _ => ink
                } : ink);
                break;
        }
    }
}

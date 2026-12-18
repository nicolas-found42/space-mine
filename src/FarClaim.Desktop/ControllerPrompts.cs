using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private string detectedFamily = "xbox";
    private string controllerName = "";
    private string PadFamily => settings.GlyphFamily == "auto" ? detectedFamily : settings.GlyphFamily;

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

    private void UpdatePadIdentity(bool connected)
    {
        if (!connected)
        {
            controllerName = "";
            detectedFamily = "xbox";
            return;
        }
        var pad = GamePad.GetCapabilities(PlayerIndex.One);
        controllerName = pad.DisplayName ?? "";
        detectedFamily = DetectFamily(controllerName, pad.Identifier ?? "");
    }

    private string GlyphCaption => settings.GlyphFamily == "auto"
        ? $"AUTO · {PadFamily.ToUpperInvariant()}" : PadFamily.ToUpperInvariant();

    private static bool IsPadKey(string key) => key is
        "A" or "B" or "X" or "Y" or "CROSS" or "CIRCLE" or "SQUARE" or "TRIANGLE" or
        "L1" or "R1" or "L2" or "R2" or "LB" or "RB" or "LT" or "RT" or "L" or "R" or "ZL" or "ZR" or
        "L3" or "R3" or "LS" or "RS" or "DPAD" or "UP" or "DOWN" or "LEFT" or "RIGHT" or
        "OPTIONS" or "CREATE" or "MENU" or "VIEW" or "+" or "-";

    private static int PadKeyWidth(string key) => key switch
    {
        "L1" or "R1" or "L2" or "R2" or "LB" or "RB" or "LT" or "RT" or "ZL" or "ZR" => 34,
        "LS" or "RS" or "L3" or "R3" => 28,
        _ => 24
    };

    // Keep the spoken button names in the control map. Only the visual cap changes.
    private void PadIcon(string key, int x, int y)
    {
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
            case "CREATE":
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

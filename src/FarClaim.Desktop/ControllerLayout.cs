using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

// The button layout page: a drawn controller in the detected family's shape, with every button
// and what it does in flight and in menus. Rows read top to bottom in the order the buttons sit
// on the pad, and each row's icon matches the icon drawn on the controller.
internal sealed partial class FarClaimGame
{
    private readonly record struct PadRow(string Key, Vector2 Anchor, string Flight, string Menu);

    private string FlightActionOn(Buttons physical) =>
        FlightLabel(bindings.FlightButtons.First(pair => pair.Value == physical).Key);

    private string PadLayoutTitle => PadFamily switch
    {
        "playstation" => dualShock && settings.GlyphFamily == "auto" ? "PS4 DUALSHOCK 4" : "PS5 DUALSENSE",
        "nintendo" => "NINTENDO SWITCH PRO",
        _ => "XBOX CONTROLLER"
    };

    // The outline traced from Xelu's free controller prompts for the family in use. Nintendo pads
    // share the Xbox outline because their buttons sit in the same places.
    private PadOutline CurrentOutline => PadFamily switch
    {
        "playstation" => dualShock && settings.GlyphFamily == "auto" ? PadOutlines.DualShock4 : PadOutlines.DualSense,
        _ => PadOutlines.XboxSeries
    };

    // Anchors are in half-body units from the outline: x from -1 (left grip) to 1, y from -1 (top edge) to 1.
    private (PadRow[] Left, PadRow[] Right) PadLayoutRows(PadOutline outline)
    {
        var at = outline.Anchors;
        var dpad = at["DPad"];
        var move = settings.ShipRelativeMovement ? "Thrust and strafe" : "Steer and move";
        var aim = settings.ShipRelativeMovement ? "Aim and turn" : "Aim guns";
        var swapped = bindings.SwapFlightSticks;
        return (
        [
            new(PadLabel(Buttons.LeftTrigger), at["L2"], FlightActionOn(Buttons.LeftTrigger), "Hold with brake to steady a pulse"),
            new(PadLabel(Buttons.LeftShoulder), at["L1"], FlightActionOn(Buttons.LeftShoulder), "Menus: switch workspace"),
            new(PadLabel(Buttons.Back), at["Back"], "Tap: Atlas · Hold: Command", "Pauses while Command is open"),
            new(PadLabel(Buttons.DPadUp), dpad, FlightActionOn(Buttons.DPadUp), "Menus: step between choices"),
            new(PadLabel(Buttons.DPadLeft), dpad, FlightActionOn(Buttons.DPadLeft), ""),
            new(PadLabel(Buttons.DPadRight), dpad, FlightActionOn(Buttons.DPadRight), ""),
            new(PadLabel(Buttons.DPadDown), dpad, FlightActionOn(Buttons.DPadDown), ""),
            new("LS", at["LS"], swapped ? aim : move, "Menus: move the cursor"),
            new(PadLabel(Buttons.LeftStick), at["LS"], FlightActionOn(Buttons.LeftStick), "Press the left stick in")
        ],
        [
            new(PadLabel(Buttons.RightTrigger), at["R2"], FlightActionOn(Buttons.RightTrigger), "Command: hold to wait faster"),
            new(PadLabel(Buttons.RightShoulder), at["R1"], FlightActionOn(Buttons.RightShoulder), "Menus: main action on the page"),
            new(PadLabel(Buttons.Start), at["Start"], "Settings and pause", "Same in every screen"),
            new(PadLabel(Buttons.Y), at["Y"], FlightActionOn(Buttons.Y), "Naming: erase a letter"),
            new(PadLabel(Buttons.X), at["X"], FlightActionOn(Buttons.X), "Naming: add a letter"),
            new(PadLabel(Buttons.B), at["B"], FlightActionOn(Buttons.B), "Menus: go back"),
            new(PadLabel(Buttons.A), at["A"], FlightActionOn(Buttons.A), "Menus: select"),
            new("RS", at["RS"], swapped ? move : aim, ""),
            new(PadLabel(Buttons.RightStick), at["RS"], FlightActionOn(Buttons.RightStick), "Menus: open Command")
        ]);
    }

    private void DrawPadLayout(Rectangle area)
    {
        var detected = settings.GlyphFamily == "auto";
        Section(PadLayoutTitle + " · BUTTON LAYOUT", area.X + 20, area.Y + 16, Cyan, Mark.Menu);
        var source = !detected ? "Icons chosen in Settings" :
            controllerName.Length > 0 ? $"Detected: {controllerName}" : "Icons follow the controller you use";
        draw.Right(Trim(source, 520, 13), area.Right - 20, area.Y + 17, 13, Ink.Dim);
        var top = area.Y + 50;
        var footer = 34;
        const int rows = 9;
        var rowHeight = Math.Clamp((area.Height - (top - area.Y) - footer) / rows, 26, 58);
        var twoLines = rowHeight >= 44;
        var bodyWidth = Math.Min(area.Width * .36f, (area.Height - 120) * 1.5f);
        var center = new Vector2(area.Center.X, top + rowHeight * rows * .52f + 8);
        var outline = CurrentOutline;
        var half = new Vector2(bodyWidth / 2, bodyWidth / 2 * outline.Aspect);
        var (left, right) = PadLayoutRows(outline);
        DrawPadBody(outline, center, half);
        var columnWidth = (int)(area.Width / 2f - half.X - 64);
        void Column(PadRow[] rows, int x, bool rightSide)
        {
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var y = top + i * rowHeight;
                var iconWidth = PadKeyWidth(row.Key);
                var iconX = rightSide ? x : x + columnWidth - iconWidth;
                var textX = rightSide ? x + iconWidth + 12 : x;
                var textWidth = columnWidth - iconWidth - 12;
                Keycap(row.Key, iconX, y, Ink.Text);
                void Words(string text, int dy, int size, Color tint)
                {
                    var shown = Trim(text, textWidth, size);
                    if (rightSide) draw.Text(shown, textX, y + dy, size, tint);
                    else draw.Right(shown, x + textWidth, y + dy, size, tint);
                    draw.DrawnStrings?.Add(shown);
                }
                Words(row.Flight, 2, 15, Ink.Text);
                if (twoLines && row.Menu.Length > 0) Words(row.Menu, 22, 12, Ink.Dim);
            }
        }
        Column(left, area.X + 20, rightSide: false);
        Column(right, area.Right - 20 - columnWidth, rightSide: true);
        DrawPadButtons(center, half, left.Concat(right));
        var pulse = $"Pulse cut: hold {PadLabel(bindings.FlightButtons[Buttons.LeftTrigger])} and {PadLabel(bindings.FlightButtons[Buttons.LeftShoulder])} together.";
        var menus = $"In menus, point with the left stick and select with {PadLabel(Buttons.A)}. {PadLabel(Buttons.B)} goes back.";
        DrawTrimmed(menus + "  " + pulse, area.X + 20, area.Bottom - footer + 6, area.Width - 40, 14, Ink.Amber);
    }

    private void DrawPadBody(PadOutline outline, Vector2 center, Vector2 half)
    {
        Span<Vector2> points = stackalloc Vector2[256];
        foreach (var stroke in outline.Strokes)
        {
            var count = Math.Min(stroke.Length / 2, points.Length);
            for (var i = 0; i < count; i++) points[i] = center + new Vector2(stroke[i * 2], stroke[i * 2 + 1]) * half;
            draw.AaPolyline(points[..count], Ink.BorderBright, 1.5f);
        }
    }

    // The outline already draws the D-pad arms and stick rims. Button icons sit on their real places.
    private void DrawPadButtons(Vector2 center, Vector2 half, IEnumerable<PadRow> rows)
    {
        foreach (var row in rows)
        {
            if (row.Key is "L3" or "R3" or "UP" or "DOWN" or "LEFT" or "RIGHT") continue;
            var width = PadKeyWidth(row.Key);
            var point = center + row.Anchor * half;
            PadIcon(row.Key, (int)(point.X - width / 2f), (int)(point.Y - 11));
        }
    }
}

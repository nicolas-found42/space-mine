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

    // Anchors are in half-body units: x from -1 (left grip) to 1, y from -1 (top edge) to 1.
    private (PadRow[] Left, PadRow[] Right) PadLayoutRows(Vector2 half)
    {
        var sony = PadFamily == "playstation";
        var leftStick = sony ? new Vector2(-.3f, .22f) : new Vector2(-.6f, -.3f);
        var dpad = sony ? new Vector2(-.6f, -.3f) : new Vector2(-.3f, .22f);
        var face = new Vector2(.6f, -.3f);
        var rightStick = new Vector2(.3f, .22f);
        var view = sony ? new Vector2(-.42f, -.66f) : new Vector2(-.17f, -.36f);
        var menu = sony ? new Vector2(.42f, -.66f) : new Vector2(.17f, -.36f);
        var move = settings.ShipRelativeMovement ? "Thrust and strafe" : "Steer and move";
        var aim = settings.ShipRelativeMovement ? "Aim and turn" : "Aim guns";
        var swapped = bindings.SwapFlightSticks;
        // Space the four-button clusters by pixels so the 24 px icons never touch.
        var across = new Vector2(27 / half.X, 0);
        var down = new Vector2(0, 25 / half.Y);
        return (
        [
            new(PadLabel(Buttons.LeftTrigger), new(-.62f, -1.13f), FlightActionOn(Buttons.LeftTrigger), "Hold with brake to steady a pulse"),
            new(PadLabel(Buttons.LeftShoulder), new(-.62f, -.9f), FlightActionOn(Buttons.LeftShoulder), "Menus: switch workspace"),
            new(PadLabel(Buttons.Back), view, "Tap: Atlas · Hold: Command", "Pauses while Command is open"),
            new(PadLabel(Buttons.DPadUp), dpad - down, FlightActionOn(Buttons.DPadUp), "Menus: step between choices"),
            new(PadLabel(Buttons.DPadLeft), dpad - across, FlightActionOn(Buttons.DPadLeft), ""),
            new(PadLabel(Buttons.DPadRight), dpad + across, FlightActionOn(Buttons.DPadRight), ""),
            new(PadLabel(Buttons.DPadDown), dpad + down, FlightActionOn(Buttons.DPadDown), ""),
            new("LS", leftStick, swapped ? aim : move, "Menus: move the cursor"),
            new(PadLabel(Buttons.LeftStick), leftStick, FlightActionOn(Buttons.LeftStick), "Press the left stick in")
        ],
        [
            new(PadLabel(Buttons.RightTrigger), new(.62f, -1.13f), FlightActionOn(Buttons.RightTrigger), "Command: hold to wait faster"),
            new(PadLabel(Buttons.RightShoulder), new(.62f, -.9f), FlightActionOn(Buttons.RightShoulder), "Menus: main action on the page"),
            new(PadLabel(Buttons.Start), menu, "Settings and pause", "Same in every screen"),
            new(PadLabel(Buttons.Y), face - down, FlightActionOn(Buttons.Y), "Naming: erase a letter"),
            new(PadLabel(Buttons.X), face - across, FlightActionOn(Buttons.X), "Naming: add a letter"),
            new(PadLabel(Buttons.B), face + across, FlightActionOn(Buttons.B), "Menus: go back"),
            new(PadLabel(Buttons.A), face + down, FlightActionOn(Buttons.A), "Menus: select"),
            new("RS", rightStick, swapped ? move : aim, ""),
            new(PadLabel(Buttons.RightStick), rightStick, FlightActionOn(Buttons.RightStick), "Menus: open Command")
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
        var half = new Vector2(bodyWidth / 2, bodyWidth * .3f);
        var (left, right) = PadLayoutRows(half);
        DrawPadBody(center, half);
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

    private void DrawPadBody(Vector2 center, Vector2 half)
    {
        ReadOnlySpan<Vector2> shape =
        [
            new(-.5f, -.8f), new(.5f, -.8f), new(.72f, -.86f), new(.86f, -.78f), new(.95f, -.55f), new(1f, -.2f),
            new(1f, .25f), new(.96f, .7f), new(.86f, .95f), new(.72f, .98f), new(.6f, .85f), new(.5f, .55f),
            new(.38f, .45f), new(-.38f, .45f), new(-.5f, .55f), new(-.6f, .85f), new(-.72f, .98f), new(-.86f, .95f),
            new(-.96f, .7f), new(-1f, .25f), new(-1f, -.2f), new(-.95f, -.55f), new(-.86f, -.78f), new(-.72f, -.86f)
        ];
        Span<Vector2> outline = stackalloc Vector2[shape.Length];
        for (var i = 0; i < shape.Length; i++) outline[i] = center + shape[i] * half;
        draw.AaPolyline(outline, Ink.BorderBright, 2, closed: true);
        foreach (var side in new[] { -1f, 1f })
        {
            var shoulder = center + new Vector2(side * .62f, -.86f) * half;
            draw.AaRect(new Rectangle((int)(shoulder.X - half.X * .2f), (int)shoulder.Y - 3, (int)(half.X * .4f), 5), Ink.Border, 1.5f);
        }
        if (PadFamily == "playstation")
        {
            // Touch pad between the two small menu buttons, and the light bar along its upper edge.
            var pad = new Rectangle((int)(center.X - half.X * .3f), (int)(center.Y - half.Y * .78f), (int)(half.X * .6f), (int)(half.Y * .5f));
            draw.AaRect(pad, Ink.Border, 1.5f);
            draw.Rect(pad.X + 6, pad.Y - 4, pad.Width - 12, 2, Ink.Alpha(Cyan, 120));
            draw.AaCircle(center + new Vector2(0, .3f) * half, 7, Ink.Border, 1.5f, 20);
        }
        else draw.AaCircle(center + new Vector2(0, -.62f) * half, 10, Ink.Border, 1.5f, 24);
    }

    private void DrawPadButtons(Vector2 center, Vector2 half, IEnumerable<PadRow> rows)
    {
        foreach (var row in rows)
        {
            if (row.Key is "LS" or "RS")
            {
                var stick = center + row.Anchor * half;
                draw.AaCircle(stick, half.X * .12f, Ink.BorderBright, 2, 32);
                draw.AaCircle(stick, half.X * .07f, Ink.Border, 1.5f, 24);
                continue;
            }
            if (row.Key is "L3" or "R3") continue;
            var width = PadKeyWidth(row.Key);
            var point = center + row.Anchor * half;
            if (row.Key is "UP" or "DOWN" or "LEFT" or "RIGHT")
            {
                // One cross for the whole D-pad, with the pressed arm lit in each row's own icon.
                if (row.Key != "UP") continue;
                var hub = point + new Vector2(0, 25);
                var arm = new Rectangle((int)hub.X - 9, (int)hub.Y - 30, 18, 60);
                var bar = new Rectangle((int)hub.X - 30, (int)hub.Y - 9, 60, 18);
                CutFill(arm, 3, Ink.Background);
                CutFill(bar, 3, Ink.Background);
                CutOutline(arm, 3, Ink.BorderBright, 1.5f);
                CutOutline(bar, 3, Ink.BorderBright, 1.5f);
                CutFill(new((int)hub.X - 8, (int)hub.Y - 8, 16, 16), 0, Ink.Background);
                continue;
            }
            PadIcon(row.Key, (int)(point.X - width / 2f), (int)(point.Y - 11));
        }
    }
}

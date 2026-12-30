using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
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
    // Each side lists the buttons under that hand. The two small centre buttons get labels above the pad,
    // and a stick's click shares its stick's row, so every callout stays short.
    private (PadRow[] Left, PadRow[] Right, PadRow[] Center) PadLayoutRows(PadOutline outline)
    {
        var at = outline.Anchors;
        var dpad = at["DPad"];
        // Each D-pad row points at its own arm, a tenth of the body's half-width from the centre.
        var across = new Vector2(.1f, 0);
        var down = new Vector2(0, .1f / outline.Aspect);
        var move = settings.ShipRelativeMovement ? "Thrust and strafe" : "Steer and move";
        var aim = settings.ShipRelativeMovement ? "Aim and turn" : "Aim guns";
        var swapped = bindings.SwapFlightSticks;
        string Click(Buttons stick, string menu) => $"{PadLabel(stick)}: {FlightActionOn(stick)} · {menu}";
        return (
        [
            new(PadLabel(Buttons.LeftTrigger), at["L2"], FlightActionOn(Buttons.LeftTrigger), "Hold with brake for pulse"),
            new(PadLabel(Buttons.LeftShoulder), at["L1"], FlightActionOn(Buttons.LeftShoulder), "Menus: switch workspace"),
            new(PadLabel(Buttons.DPadUp), dpad - down, FlightActionOn(Buttons.DPadUp), "Menus: move cursor"),
            new(PadLabel(Buttons.DPadLeft), dpad - across, FlightActionOn(Buttons.DPadLeft), ""),
            new(PadLabel(Buttons.DPadRight), dpad + across, FlightActionOn(Buttons.DPadRight), ""),
            new(PadLabel(Buttons.DPadDown), dpad + down, FlightActionOn(Buttons.DPadDown), ""),
            new("LS", at["LS"], swapped ? aim : move, Click(Buttons.LeftStick, "Menus: cursor"))
        ],
        [
            new(PadLabel(Buttons.RightTrigger), at["R2"], FlightActionOn(Buttons.RightTrigger), "Command: fast forward"),
            new(PadLabel(Buttons.RightShoulder), at["R1"], FlightActionOn(Buttons.RightShoulder), "Menus: focus main action"),
            new(PadLabel(Buttons.Y), at["Y"], FlightActionOn(Buttons.Y), "Menus: current lesson"),
            new(PadLabel(Buttons.X), at["X"], FlightActionOn(Buttons.X), "Atlas: add stop"),
            new(PadLabel(Buttons.B), at["B"], FlightActionOn(Buttons.B), "Menus: go back"),
            new(PadLabel(Buttons.A), at["A"], FlightActionOn(Buttons.A), "Menus: select"),
            new("RS", at["RS"], swapped ? move : aim, Click(Buttons.RightStick, "Menus: Command"))
        ],
        [
            new(PadLabel(Buttons.Back), at["Back"], "Tap: Atlas · Hold: Command", ""),
            new(PadLabel(Buttons.Start), at["Start"], "Settings and pause", "")
        ]);
    }

    private void DrawPadLayout(Rectangle area)
    {
        var detected = settings.GlyphFamily == "auto";
        Section(PadLayoutTitle + " · BUTTON LAYOUT", area.X + 20, area.Y + 16);
        var source = !detected ? "Icons chosen in Settings" :
            controllerName.Length > 0 ? $"Detected: {controllerName}" : "Icons follow the controller you use";
        draw.Right(Trim(source, 520, 13), area.Right - 20, area.Y + 17, 13, Ink.Dim);
        const int footer = 34;
        var top = area.Y + 52;
        var bottom = area.Bottom - footer - 6;
        var outline = CurrentOutline;
        var (left, right, middle) = PadLayoutRows(outline);
        // The pad takes the middle of the page: labels for the centre buttons above it, then the
        // shoulder labels, then the body. Side columns keep room for their words.
        var columnWidth = (int)Math.Clamp(area.Width * .24f, 220, 330);
        var compact = bottom - top < 280;
        var centerStrip = compact ? 28 : 34;
        const int shoulders = 34;
        var bodyWidth = Math.Min(area.Width - 2 * (columnWidth + 20 + 56),
            (bottom - top - centerStrip - shoulders) / outline.Aspect / 1.04f);
        var half = new Vector2(bodyWidth / 2, bodyWidth / 2 * outline.Aspect);
        var center = new Vector2(area.Center.X, top + centerStrip + shoulders + half.Y);
        var rowHeight = Math.Min(52, (bottom - top) / Math.Max(left.Length, right.Length));
        DrawPadBody(outline, center, half);

        void Column(PadRow[] rows, int x, bool rightSide)
        {
            var side = rightSide ? 1 : -1;
            var bend = center.X + side * (half.X + 18);
            // Each label sits level with its button where it can, nudged apart just enough to keep its
            // rows from touching, so the callouts stay short and never cross.
            rows = [.. rows.OrderBy(row => PadButtonPoint(row, center, half).Point.Y)];
            var ys = rows.Select(row => (int)PadButtonPoint(row, center, half).Point.Y - 11).ToArray();
            for (var i = 0; i < ys.Length; i++) ys[i] = Math.Max(ys[i], i == 0 ? top : ys[i - 1] + rowHeight);
            for (var i = ys.Length - 1; i >= 0; i--)
                ys[i] = Math.Max(top + i * rowHeight, Math.Min(ys[i], i == ys.Length - 1 ? bottom - rowHeight + 4 : ys[i + 1] - rowHeight));
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var y = ys[i];
                var iconWidth = PadKeyWidth(row.Key);
                var start = new Vector2(rightSide ? x - 8 : x + columnWidth + 8, y + 11);
                var (target, reach) = PadButtonPoint(row, center, half);
                var knee = new Vector2(bend, start.Y);
                var end = target + Vector2.Normalize(knee - target) * reach;
                draw.AaLine(start, knee, Ink.Border, 1.25f);
                draw.AaLine(knee, end, Ink.Border, 1.25f);
                draw.Circle(end, 1.5f, Ink.BorderBright, 3, 12);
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
                Words(row.Flight, 1, compact ? 15 : 17, Ink.Text);
                if (row.Menu.Length > 0) Words(row.Menu, compact ? 18 : 22, compact ? 12 : 14, Ink.Dim);
            }
        }
        Column(left, area.X + 20, rightSide: false);
        Column(right, area.Right - 20 - columnWidth, rightSide: true);

        // The two small centre buttons: labels above the pad, a straight drop to each button.
        foreach (var row in middle)
        {
            var (target, reach) = PadButtonPoint(row, center, half);
            var rightSide = target.X > center.X;
            var iconWidth = PadKeyWidth(row.Key);
            var y = top;
            var shown = Trim(row.Flight, (int)(half.X + columnWidth / 2f) - iconWidth - 30, 15);
            var textWidth = draw.Body.Measure(shown, 15);
            var labelX = rightSide ? (int)center.X + 14 : (int)(center.X - 14 - iconWidth - 8 - textWidth);
            var drop = new Vector2(Math.Clamp(target.X, labelX + 4, labelX + iconWidth + 8 + textWidth - 4), y + 28);
            draw.AaLine(drop, new Vector2(drop.X, target.Y - reach), Ink.Border, 1.25f);
            draw.Circle(new Vector2(drop.X, target.Y - reach), 1.5f, Ink.BorderBright, 3, 12);
            Keycap(row.Key, labelX, y, Ink.Text);
            draw.Text(shown, labelX + iconWidth + 8, y + 2, 15, Ink.Text);
            draw.DrawnStrings?.Add(shown);
        }
        DrawPadButtons(center, half, left.Concat(right).Concat(middle));
        var pulse = $"Pulse cut: hold {FlightKey(Buttons.LeftTrigger)} and {FlightKey(Buttons.LeftShoulder)}.";
        var tools = $"Hold {FlightKey(Buttons.Y)} in flight for Flight tools: helm computer, escorts, drift, dash, vent and power.";
        var menus = $"Left stick or D-pad points. {PadLabel(Buttons.A)} selects. {PadLabel(Buttons.B)} backs. Click the left stick to plot in Atlas.";
        DrawTrimmed(menus + "  " + tools + "  " + pulse, area.X + 20, area.Bottom - footer + 6, area.Width - 40, 14, Ink.Dim);
    }

    private Texture2D? padOutlineTexture;
    private (PadOutline? Outline, int Width, int Height) padOutlineSize;

    private void DrawPadBody(PadOutline outline, Vector2 center, Vector2 half)
    {
        // Rasterise at the output scale so the lines stay sharp when the canvas is drawn larger.
        var scale = Math.Max(1, draw.RasterScale);
        var width = (int)MathF.Round(half.X * 2 * scale) + PadOutlineRaster.Margin * 2;
        var height = (int)MathF.Round(half.Y * 2 * scale) + PadOutlineRaster.Margin * 2;
        if (padOutlineTexture is not { IsDisposed: false } || padOutlineSize != (outline, width, height))
        {
            padOutlineTexture?.Dispose();
            var alpha = PadOutlineRaster.Render(outline, width, height, 2f * scale, 44);
            // The UI batch blends straight alpha, so white at each alpha tints to the line colour.
            var pixels = new Color[alpha.Length];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color((byte)255, (byte)255, (byte)255, alpha[i]);
            padOutlineTexture = new Texture2D(GraphicsDevice, width, height);
            padOutlineTexture.SetData(pixels);
            padOutlineSize = (outline, width, height);
        }
        draw.Sprite(padOutlineTexture, new Vector2(MathF.Round(center.X), MathF.Round(center.Y)), (float)width / scale, (float)height / scale, 0, Ink.Mix(Ink.BorderBright, Cyan, .38f));
    }

    // Where a row's button sits on the drawing, and how far its callout stops short of the centre.
    // Bumper and trigger labels stack in one column over the middle of the shoulder.
    private (Vector2 Point, float Reach) PadButtonPoint(PadRow row, Vector2 center, Vector2 half)
    {
        var at = CurrentOutline.Anchors;
        var anchor = row.Anchor;
        var bumper = anchor == at["L1"] || anchor == at["R1"];
        var trigger = anchor == at["L2"] || anchor == at["R2"];
        if (bumper || trigger)
        {
            var side = anchor.X < 0 ? "L" : "R";
            var lowest = at[side + "1"].Y - 24 / half.Y;
            anchor = new((at[side + "1"].X + at[side + "2"].X) / 2, bumper ? at[side + "1"].Y : Math.Min(anchor.Y, lowest));
        }
        var point = center + anchor * half;
        var reach = bumper || trigger ? PadKeyWidth(row.Key) / 2f + 3 :
            row.Key is "UP" or "DOWN" or "LEFT" or "RIGHT" ? 2 : 13;
        return (new(MathF.Round(point.X), MathF.Round(point.Y)), reach);
    }

    // The outline already draws the D-pad arms and stick rims. Button icons sit on their real places,
    // each on a small cut-out so the drawing never runs through a label.
    private void DrawPadButtons(Vector2 center, Vector2 half, IEnumerable<PadRow> rows)
    {
        foreach (var row in rows)
        {
            if (row.Key is "L3" or "R3" or "UP" or "DOWN" or "LEFT" or "RIGHT") continue;
            var width = PadKeyWidth(row.Key);
            var (point, reach) = PadButtonPoint(row, center, half);
            var x = (int)(point.X - width / 2f);
            var y = (int)point.Y - 11;
            if (reach > 13) Fill(new Rectangle(x - 2, y - 2, width + 4, 26), Ink.Background);
            else draw.Circle(point, 6.5f, Ink.Background, 13, 28);
            PadIcon(row.Key, x, y);
        }
    }
}

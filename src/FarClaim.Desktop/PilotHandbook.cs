using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly (string Heading, (string[] Keys, string Text)[] Rows)[] Handbook =
    [
        ("FLIGHT", [
            (["W", "UP"], "Thrust · release to coast"), (["A", "D", "LEFT", "RIGHT"], "Rotate the hull"),
            (["SPACE", "S", "DOWN"], "Brake and settle for docking"),
            (["MOUSE"], "Cursor aim is active over flight by default"),
            (["SHIFT"], "Hold to aim with cursor when steering is off"),
            (["L"], "Cycle flight assist (coast / free / course)"),
            (["E", "B"], "Dock or release / cycle power")]),
        ("MINING & COMBAT", [
            (["Q", "H"], "Survey / skim an ice cloud"), (["R", "LMB"], "Quick-cut with the selected mode"),
            (["F", "RMB"], "Fire on hostile craft"),
            (["Z", "T"], "Precision trace / strip cut with loss"),
            (["X", "SPACE"], "Core pulse · hold both to steady"), (["RMB HOLD"], "Open quick-cut radial mode wheel"),
            (["G", "Y", "K"], "Tender / drone cut / operate fitted plant")]),
        ("NAVIGATION & COMMAND", [
            (["C", "J"], "Lock gate / jump in range"), (["WHEEL", "TAB"], "Zoom / open sector atlas"),
            (["P"], "Pause in Atlas / resume"),
            (["V"], "Mining operations"),
            (["F1", "F2", "F3", "F4"], "Pilot / fleet / charters / station"),
            (["F5", "F8", "F10"], "Save / restore / handbook"),
            (["ESC"], "Settings · back to previous deck"), (["ENTER"], "Activate focused control")])
    ];

    private bool advancedHelm;
    private static readonly (string Heading, (string[] Keys, string Text)[] Rows)[] HelmHandbook =
    [
        ("MANEUVERING", [
            (["U", ",", "."], "Reverse / slide left or right"),
            (["L"], "Coast / free drift / trim slip"),
            (["N", "I"], "Burst on shields / hold for travel"),
            (["BACK"], "Hold to turn and stop"),
            (["Q", "SPACE"], "Read current / brake against it")]),
        ("FLIGHT COMPUTER", [
            (["O"], "Open / release tracking"),
            (["1", "2", "3"], "Berth / gate / seam"),
            (["4", "5", "6"], "Surveyed ice / ally / cargo"),
            (["7", "8", "9"], "Match velocity / approach / hold"),
            (["0", "-", "+"], "Orbit or reverse / trim radius"),
            (["W", "A", "D"], "Steer to take over")]),
        ("FLIGHT PLAN & CONVOY", [
            (["R", "G"], "Atlas · add stop / plot course"),
            (["2", "8", "J"], "Track gate, approach, jump"),
            (["1", "8", "E"], "Approach and dock"),
            (["4", "8", "H"], "Track ice and skim"),
            (["[", "]"], "Formation / spacing"),
            (["SHIFT", "J"], "Jump all escorts"),
            (["CTRL", "J"], "Jump ready escorts")])
    ];

    private void DrawHelp()
    {
        Heading("Pilot handbook", "Campaign paused. Esc opens Settings · F10 returns to the handbook.");
        Control(new(1005, 133, 388, 47), "TOGGLE FLIGHT GUIDE", () => advancedHelm = !advancedHelm,
            style: ControlStyle.Primary, glyph: Mark.Pilot, shortcut: "O",
            visible: advancedHelm ? "BASIC CONTROLS" : "ADVANCED FLIGHT");
        if (WideHandbook)
        {
            Surface(new(38, 212, 438, 430), Cyan);
            Surface(new(490, 212, 438, 430), Cyan);
            Surface(new(942, 212, 438, 430), Cyan);
            DrawHandbookGroup(0, 58, 236, 398, wide: true);
            DrawHandbookGroup(1, 510, 236, 398, wide: true);
            DrawHandbookGroup(2, 962, 236, 398, wide: true);
        }
        else
        {
            Surface(new(38, 218, 1364, 583), Cyan);
            DrawHandbookGroup(0, 65, 236, 398, wide: true);
            DrawHandbookGroup(1, 512, 236, 398, wide: true);
            DrawHandbookGroup(2, 960, 236, 398, wide: true);
        }
        var footer = advancedHelm
            ? "Advanced flight guide · O switches back to the basic control table · F10 closes the handbook."
            : "Gamepad: left stick thrust/strafe · right stick aim · LT cut · RT fire · A berth · B jump · X scan · Settings [Esc] rebinds keys.";
        draw.Text(Trim(footer, 960, 13), 42, WideHandbook ? 644 : 812, 13, Ink.Dim);
    }

    private int DrawHandbookGroup(int index, int left, int row, int width, bool wide)
    {
        var (heading, entries) = (advancedHelm ? HelmHandbook : Handbook)[index];
        draw.Text(heading, left, row, 15, Cyan);
        draw.Rect(left, row + 21, width, 1, Ink.Line);
        row += 29;
        foreach (var (keys, description) in entries)
        {
            var x = left;
            foreach (var key in keys)
            {
                Keycap(key, x, row, Ink.Amber);
                x += KeyWidth(key) + 6;
            }
            var labelX = left + (wide ? 171 : 196);
            var available = width - (labelX - left);
            var size = wide ? 14 : 15;
            var fit = draw.Mono.Fit(description, size, available);
            if (fit >= description.Length)
                draw.Text(description, labelX, row + 3, size, Ink.Text);
            else
            {
                var space = description.AsSpan(0, fit).LastIndexOf(' ');
                if (space > 0) fit = space;
                draw.Text(description.AsSpan(0, fit), labelX, row, size, Ink.Text);
                DrawTrimmed(description.AsSpan(fit).TrimStart(), labelX, row + 15, available, size, Ink.Text);
            }
            row += wide ? 30 : 25;
        }
        return row + 8;
    }
}

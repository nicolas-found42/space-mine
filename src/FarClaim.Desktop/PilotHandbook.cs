using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly (string Heading, (string[] Keys, string Text)[] Rows)[] Handbook =
    [
        ("FLIGHT", [
            (["W", "UP"], "Thrust · release to coast"), (["A", "D", "LEFT", "RIGHT"], "Rotate the hull"),
            (["SPACE", "S", "DOWN"], "Brake and settle for docking"), (["SHIFT"], "Turn toward cursor while held"),
            (["E", "B"], "Dock or release / cycle power")]),
        ("MINING & COMBAT", [
            (["Q", "H"], "Survey / skim an ice cloud"), (["R", "LMB"], "Cut a seam · fly near debris to collect"),
            (["F", "RMB"], "Fire on hostile craft"), (["Z", "K"], "Precision-cut / operate the fitted plant"),
            (["G", "Y", "T"], "Tender / drone cut / strip with loss"),
            (["X", "SPACE"], "Pulse core · hold both to steady")]),
        ("NAVIGATION & COMMAND", [
            (["C", "J"], "Lock gate / jump in range"), (["WHEEL", "TAB"], "Zoom / open sector atlas"),
            (["P"], "Pause in Atlas / resume"),
            (["V", "F6"], "Mining / command"),
            (["F1", "F2", "F3", "F4"], "Pilot / fleet / charters / station"),
            (["F5", "F8", "F10"], "Save / restore / handbook"), (["ESC", "ENTER"], "Back / activate focused control")])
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
        Heading("Pilot handbook", "Campaign paused. Atlas keeps time paused across the command decks.");
        Control(new(1005, 133, 388, 47), "TOGGLE FLIGHT GUIDE", () => advancedHelm = !advancedHelm,
            style: ControlStyle.Primary, glyph: Mark.Pilot, shortcut: "O",
            visible: advancedHelm ? "BASIC CONTROLS" : "ADVANCED FLIGHT");
        if (WideHandbook)
        {
            Surface(new(38, 212, 512, 430), Cyan);
            Surface(new(562, 212, 394, 430), Cyan);
            DrawHandbookGroup(0, 55, 235, 476, wide: true);
            DrawHandbookGroup(1, 55, 411, 476, wide: true);
            DrawHandbookGroup(2, 578, 235, 361, wide: true);
            DrawFlightSettings(new(967, 212, 438, 430), compact: true);
        }
        else
        {
            Surface(new(38, 218, 775, 583), Cyan);
            var row = 232;
            for (var i = 0; i < Handbook.Length; i++)
                row = DrawHandbookGroup(i, 65, row, 716, wide: false);
            DrawFlightSettings(new(830, 218, 574, 583), compact: false);
        }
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

    private void DrawFlightSettings(Rectangle box, bool compact)
    {
        Surface(box, Ink.Amber);
        var left = box.X + (compact ? 18 : 27);
        var right = box.Right - (compact ? 18 : 28);
        var width = right - left;
        var top = box.Y + (compact ? 65 : 87);
        var step = compact ? 42 : 62;
        var height = compact ? 32 : 45;
        draw.Head("Flight settings", left, box.Y + 23, 36, Ink.Text);
        Control(new(left, top, width, height), "REDUCED MOTION", () => reducedMotion = !reducedMotion,
            selected: reducedMotion, style: ControlStyle.Toggle, visible: reducedMotion ? "REDUCED MOTION ON" : "REDUCED MOTION OFF");
        Control(new(left, top + step, width, height), "CURSOR STEERING", () => mouseSteering = !mouseSteering,
            selected: mouseSteering, style: ControlStyle.Toggle, visible: mouseSteering ? "CURSOR STEERING ON" : "CURSOR STEERING OFF");
        Control(new(left, top + step * 2, width, height), "SOUND", () => muted = !muted,
            selected: !muted, style: ControlStyle.Toggle, glyph: Mark.Radio, visible: muted ? "SOUND MUTED" : "SOUND ON");
        var sliderWidth = (width - 15) / 2;
        var mixer = top + step * 3;
        DrawMixSlider(new(left, mixer, sliderWidth, 43), "DRIVE", audio.DriveLevel, value => audio.DriveLevel = value);
        DrawMixSlider(new(right - sliderWidth, mixer, sliderWidth, 43), "AMBIENCE", audio.BedLevel, value => audio.BedLevel = value);
        const string navigation = "Arrows move · Enter activates · PgDn jumps to button";
        var navigationSize = compact ? 11 : 13;
        if (probeDirectory is not null && draw.Mono.Measure(navigation, navigationSize) > width)
            throw new InvalidOperationException("The handbook navigation guide does not fit beneath the mixer.");
        draw.Text(navigation, left, mixer + (compact ? 51 : 62), navigationSize, Ink.Text);
        DrawTrimmed("Shift + Left/Right adjusts the focused level.", left, mixer + (compact ? 71 : 87), width, 14, Ink.Dim);
        var storage = saveProtection switch
        {
            SaveProtection.Unreadable => "F5 REPLACES THE UNREADABLE SAVE",
            SaveProtection.NewerVersion => "CAMPAIGN NEEDS A NEWER BUILD",
            _ => $"NEXT GENERATION IN {Math.Max(0, 90 - autosave):0} s · F5 SAVES NOW"
        };
        var safe = saveProtection == SaveProtection.None;
        var accent = safe ? Ink.Mint : Ink.Red;
        var card = mixer + (compact ? 98 : 129);
        Surface(new(left, card, width, compact ? 65 : 77), accent);
        Section(safe ? "AUTO SAVE READY" : "AUTO SAVE PROTECTED", left + 15, card + 13, accent, safe ? Mark.Check : Mark.Warning);
        DrawTrimmed(storage, left + 39, card + 40, width - 61, 13, Ink.Dim);
        Control(new(left, box.Bottom - (compact ? 52 : 84), width, compact ? 37 : 45), "BACK TO PILOT [ESC]", () => Navigate(Deck.Cockpit),
            style: ControlStyle.Primary, glyph: Mark.Pilot);
    }

    private void DrawMixSlider(Rectangle box, string label, float level, Action<float> set)
    {
        Control(box, label, () =>
        {
            if (pointerActivation)
                set(Math.Clamp((cursor.X - box.X - 12) / (box.Width - 22), 0, 1));
            else
                set(level >= 1 ? .55f : level > 0 ? 0 : 1);
        }, visible: "");
        draw.Text(label, box.X + 12, box.Y + 6, 13, Ink.Dim);
        draw.Right($"{level:P0}", box.Right - 12, box.Y + 6, 13, Cyan);
        Segments(box.X + 12, box.Y + 28, box.Width - 22, 6, level, Cyan, 20);
    }
}

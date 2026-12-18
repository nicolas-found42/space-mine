using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum ControlStyle { Secondary, Tab, Primary, Hazard, Toggle }

    private enum Mark
    {
        None, Pilot, Atlas, Fleet, Station, Charter, Menu, Lock, Radio, Warning, Check, Credits,
        Ore, Silica, Ice, Alloy, Cells, Relics, Exchange, Refinery, Depot, Yard, Battery, Relay,
        Standby, Mine, Haul, Patrol, Assault, Escort, Salvage, Found,
        Passage, Prospect, Transit, Industry, Security, Diplomacy, Drive, Scanner, Plant, Core, Gun
    }

    private static readonly Color Instrument = new(8, 14, 24, 234);
    private static Color Cyan => Ink.ColorblindMode == 0 ? new(117, 211, 244) : Ink.Cyan;
    private static readonly Mark[] CommodityMarks = [Mark.Ore, Mark.Silica, Mark.Ice, Mark.Alloy, Mark.Cells, Mark.Relics];
    private static readonly Mark[] FacilityMarks = [Mark.Exchange, Mark.Refinery, Mark.Depot, Mark.Yard, Mark.Battery, Mark.Relay];
    private static readonly Mark[] DutyMarks = [Mark.Standby, Mark.Mine, Mark.Haul, Mark.Patrol, Mark.Assault, Mark.Escort, Mark.Salvage, Mark.Found];
    private static readonly Mark[] BranchMarks = [Mark.Passage, Mark.Prospect, Mark.Transit, Mark.Industry, Mark.Security, Mark.Diplomacy];
    private static readonly Mark[] SlotMarks = [Mark.Drive, Mark.Mine, Mark.Depot, Mark.Core, Mark.Scanner, Mark.Patrol, Mark.Gun, Mark.Plant];

    private void CutFill(Rectangle box, int cut, Color fill)
    {
        cut = Math.Clamp(cut, 0, Math.Min(box.Width, box.Height) / 2);
        draw.Rect(box.X, box.Y + cut, box.Width, box.Height - 2 * cut, fill);
        for (var i = 0; i < cut; i++)
        {
            var inset = cut - i;
            draw.Rect(box.X, box.Y + i, box.Width - inset, 1, fill);
            draw.Rect(box.X + inset, box.Bottom - 1 - i, box.Width - inset, 1, fill);
        }
    }

    private void CutOutline(Rectangle box, int cut, Color tint, float weight = 1)
    {
        cut = Math.Clamp(cut, 0, Math.Min(box.Width, box.Height) / 2);
        draw.Polyline([
            new(box.X, box.Y), new(box.Right - cut, box.Y), new(box.Right, box.Y + cut),
            new(box.Right, box.Bottom), new(box.X + cut, box.Bottom), new(box.X, box.Bottom - cut)
        ], tint, weight, closed: true);
    }

    private void Surface(Rectangle box, Color? tint = null, bool grid = false)
    {
        var shadow = box;
        shadow.Offset(0, 5);
        CutFill(shadow, 12, Ink.Shadow);
        CutFill(box, 12, Ink.PanelBottom);
        draw.GradRect(box.X + 1, box.Y + 1, box.Width - 14, Math.Min(96, box.Height - 14),
            Ink.Alpha(Ink.BorderBright, 60), Color.Transparent);
        var light = new Rectangle(box.X + 8, box.Y + 5, box.Width - 16, box.Height - 10);
        if (light.Width > 0 && light.Height > 0)
            draw.SurfaceSheen(light, Ink.Mix(Color.White, tint ?? Cyan, .32f));
        CutOutline(box, 12, Ink.Mix(Ink.Border, tint ?? Ink.Dim, .22f));
        draw.Rect(box.X + 1, box.Y + 1, box.Width - 16, 2, Ink.Alpha(tint ?? Cyan, tint is null ? 49 : 180));
        draw.Line(new(box.Right - 20, box.Bottom), new(box.Right, box.Bottom), Ink.Alpha(tint ?? Cyan, 150), 2);
        draw.Line(new(box.Right, box.Bottom - 11), new(box.Right, box.Bottom), Ink.Alpha(tint ?? Cyan, 150), 2);
        if (grid) DrawGrid(new(box.X + 13, box.Y + 13, box.Width - 26, box.Height - 26), tint ?? Cyan, 28);
    }

    private void DrawGrid(Rectangle box, Color tint, int pitch)
    {
        var stroke = Ink.Alpha(tint, 18);
        for (var x = box.X; x < box.Right; x += pitch)
            draw.Rect(x, box.Y, 1, box.Height, stroke);
        for (var y = box.Y; y < box.Bottom; y += pitch)
            draw.Rect(box.X, y, box.Width, 1, stroke);
    }

    private void Section(string title, int x, int y, Color tint, Mark mark)
    {
        DrawMark(mark, new(x + 8, y + 8), 7, tint);
        draw.Text(title, x + 24, y, 15, tint);
    }

    private void StatusTag(string label, Rectangle box, Color tint, Mark mark = Mark.None)
    {
        CutFill(box, 4, Ink.Mix(Instrument, tint, .16f));
        CutOutline(box, 4, Ink.Alpha(tint, 136));
        var iconWidth = mark == Mark.None ? 0 : 20;
        if (iconWidth > 0) DrawMark(mark, new(box.X + 11, box.Center.Y), 5, tint);
        draw.Center(Trim(label, box.Width - 12 - iconWidth, 13),
            new(box.Center.X + iconWidth / 2f, box.Center.Y - 7), 13, tint);
    }

    private const int KeyTextSize = 14;

    private bool UsingPadIcons => controllerActive || deck == Deck.FirstRun ||
        deck == Deck.Help && handbookPage == HandbookPage.Controller ||
        deck == Deck.Settings && showControllerBindings;

    private int KeyWidth(string key) => UsingPadIcons && IsPadKey(key) ? PadKeyWidth(key) : Math.Max(24, (int)MathF.Ceiling(draw.Mono.Measure(key, KeyTextSize)) + 12);

    private void Keycap(string key, int x, int y, Color tint)
    {
        if (UsingPadIcons && IsPadKey(key))
        {
            PadIcon(key, x, y);
            draw.DrawnStrings?.Add(key);
            return;
        }
        var width = KeyWidth(key);
        CutFill(new(x, y, width, 22), 3, Ink.Background);
        CutOutline(new(x, y, width, 22), 3, Ink.Alpha(tint, 160));
        draw.Rect(x + 4, y + 19, width - 5, 2, Ink.Alpha(tint, 105));
        var size = Math.Min(KeyTextSize, 16 / draw.UiScale);
        draw.Center(key, new(x + width / 2f, y + 10 - size * draw.UiScale / 2), size, tint);
    }

    private void Segments(float x, float y, float width, float height, float fraction, Color tint, int count = 12)
    {
        draw.SegmentedBar(x, y, width, height, fraction, tint, Ink.Line, count, tint == Ink.Red);
    }

    private void Metric(Rectangle box, string label, string value, Color tint, float? fraction = null)
    {
        draw.Rect(box.X, box.Y, box.Width, 1, Ink.Alpha(tint, 94));
        var compact = box.Height <= 52;
        draw.Text(label, box.X, box.Y + (compact ? 4 : 7), compact ? 12 : 13, Ink.Dim);
        var preferred = compact ? 21f : 27f;
        var size = Math.Min(preferred, preferred * box.Width / Math.Max(1, draw.Display.Measure(value, preferred)));
        draw.Head(value, box.X, box.Y + (compact ? 17 : 21), size, tint);
        if (fraction is { } fill) Segments(box.X, box.Bottom - 5, box.Width, 5, fill, tint, 10);
    }

    private (Rectangle Box, string Reason)? disabledHint;

    private void Control(Rectangle box, string label, Action action, bool enabled = true, bool selected = false,
        ControlStyle style = ControlStyle.Secondary, Mark glyph = Mark.None, string? shortcut = null, Color? tint = null,
        string? visible = null, int yHitOffset = 0, bool primaryFocus = false, string? disabledReason = null, string? accessibleText = null,
        bool pending = false, bool rewardChoice = false)
    {
        var hit = box;
        hit.Offset(0, yHitOffset);
        var hovered = (!controllerActive || menuPointer != null) && hit.Contains(cursor.ToPoint());
        var keyedHit = HasKeyboardFocus(hit, label);
        var hover = enabled && hovered;
        var keyed = enabled && keyedHit;
        var pressed = hover && lastMouse.LeftButton == ButtonState.Pressed;
        var accent = style == ControlStyle.Hazard ? Ink.Red : tint ?? (style == ControlStyle.Primary || selected ? Ink.Amber : Cyan);
        var lit = enabled && (style == ControlStyle.Primary || selected && style != ControlStyle.Toggle && visible != "");
        var baseTone = style == ControlStyle.Tab ? Ink.Inset : Ink.Raised;
        var fill = !enabled ? Ink.Inset : lit ? Ink.Mix(accent, pressed ? Ink.Background : Ink.Text,
            pressed ? .22f : hover ? .42f : .06f) : Ink.Mix(baseTone, accent,
            // Pressed stops at .28: at .36 the amber label of a pressed toggle fell to 4.1:1 against its fill.
            pressed ? .28f : selected ? .17f : hover || keyed ? .23f : style == ControlStyle.Hazard ? .15f : .04f);
        var edge = keyedHit ? Color.White : !enabled ? Ink.Line : hover || selected || lit ? accent : Ink.Border;
        var foreground = !enabled ? Ink.Dim : lit ? Ink.Background :
            style == ControlStyle.Hazard || selected ? accent : Ink.Text;
        var keyTone = lit ? Ink.Text : foreground;
        var corner = box.Height >= 38 ? 7 : 4;
        CutFill(box, corner, fill);
        if (enabled)
        {
            draw.GradRect(box.X + 1, box.Y + 1, box.Width - corner - 2, box.Height - corner - 2,
                Ink.Alpha(lit ? Color.White : Cyan, pressed ? 0 : lit ? 68 : 23), Color.Transparent);
            draw.Rect(box.X + corner, box.Bottom - 3, box.Width - corner, 3, Ink.Alpha(Ink.Background, 85));
        }
        CutOutline(box, corner, edge, keyedHit ? 2 : 1);
        if (keyedHit)
        {
            var focus = box;
            focus.Inflate(-4, -4);
            draw.CornerBrackets(focus, foreground, 6);
        }
        if (style == ControlStyle.Hazard && enabled)
            for (var n = 0; n < 3; n++)
                draw.Line(new(box.X + 4 + n * 4, box.Bottom - 9), new(box.X + 8 + n * 4, box.Bottom - 14), Ink.Alpha(accent, 150), 2);

        var text = visible ?? label;
        var drawn = text;
        if (enabled && primaryFocus && label != "FIRST RUN CONTROLLER")
        {
            // The shoulder selects a control. Only show a confirm glyph on the focused button.
            shortcut = controllerActive ? (keyed ? PadLabel(Buttons.A) : null)
                : InputBindings.KeyLabel(bindings.Get(keyed ? Bind.Activate : Bind.PrimaryFocus));
        }
        if (shortcut is null && text.EndsWith(']') && text.LastIndexOf(" [", StringComparison.Ordinal) is var start && start >= 0)
        {
            shortcut = text[(start + 2)..^1];
            text = text[..start];
        }
        if (controllerActive && !(deck == Deck.Settings && !showControllerBindings && settingsPage == SettingsPage.Keyboard))
        {
            if (shortcut == "ESC") shortcut = PadLabel(Buttons.B);
            else if (shortcut is not null && !IsPadKey(shortcut) && shortcut != "?") shortcut = null;
            if (enabled && deck != Deck.Cockpit && (keyed || hover) && shortcut is null && text.Length > 0)
                shortcut = PadLabel(Buttons.A);
        }
        var left = box.X + 6;
        var right = box.Right - 6;
        var stateMark = !enabled && !selected && box.Width >= 75 ? Mark.Lock : glyph;
        if (stateMark != Mark.None)
        {
            DrawMark(stateMark, new(left + 10, box.Center.Y), 7, foreground);
            left += 19;
        }
        if (shortcut is not null && text.Length == 0)
            Keycap(shortcut, box.Center.X - KeyWidth(shortcut) / 2, box.Center.Y - 11, keyTone);
        else if (shortcut is not null && box.Width >= KeyWidth(shortcut) + 31)
        {
            right -= KeyWidth(shortcut);
            Keycap(shortcut, right, box.Center.Y - 11, keyTone);
            right -= 5;
        }
        if (style == ControlStyle.Toggle)
        {
            right -= 33;
            var track = new Rectangle(right, box.Center.Y - 7, 32, 14);
            ZoneToggle(track, selected, foreground);
            right -= 5;
        }
        if (style == ControlStyle.Tab && text.Length > 0)
        {
            var size = TextSizeInside(draw.Display, text, 22, right - left, box.Height - 4);
            draw.Head(text, (left + right - draw.Display.Measure(text, size)) / 2, box.Center.Y - size * draw.UiScale * .57f, size, foreground);
        }
        else
        {
            var preferred = style == ControlStyle.Primary ? 17 : 15;
            var area = Math.Max(1, right - left);
            var fontSize = TextSizeInside(draw.Mono, text, preferred, area, box.Height - 4);
            if (fontSize * draw.UiScale < 12)
            {
                var fitted = Math.Max(12 / draw.UiScale, TextSizeInside(draw.Display, text, 21, area, box.Height - 4));
                var end = draw.Display.Fit(text, fitted, area);
                var caption = end == text.Length ? text : end >= 3 ? text[..(end - 2)] + ".." : "";
                drawn = caption;
                draw.Head(caption, (left + right - draw.Display.Measure(caption, fitted)) / 2,
                    box.Center.Y - fitted * draw.UiScale * .57f, fitted, foreground);
            }
            else draw.Center(text, new((left + right) / 2f, box.Center.Y - fontSize * draw.UiScale * .55f + (pressed ? 1 : 0)),
                fontSize, foreground);
        }
        if (pending) DrawPendingMark(box);
        // Probes audit every screen they visit for disabled controls that cannot say why.
        if (!enabled && string.IsNullOrWhiteSpace(disabledReason) && probeDirectory is not null)
            reasonlessDisabled.Add($"{deck} · {label}");
        var spoken = accessibleText ?? (string.IsNullOrWhiteSpace(visible) ? label : visible);
        nextHotspots.Add(new(hit, label, action, enabled, primaryFocus, DisabledReason: disabledReason,
            AccessibleText: pending ? spoken + " · PENDING, NOT TRANSMITTED" : spoken, Pending: pending, RewardChoice: rewardChoice));
        if (!enabled && (hovered || keyedHit) && !string.IsNullOrWhiteSpace(disabledReason))
            disabledHint = (hit, disabledReason);
        else if (hover && HoverDescription(accessibleText ?? label, drawn) is { } description)
            hoverHint = (hit, description);
    }

    private readonly HashSet<string> reasonlessDisabled = [];
    private (Rectangle Box, string Text)? hoverHint;
    private Rectangle hoverDwellBox;
    private int hoverDwellFrames;
    // About 0.4 s of steady pointer rest before a description appears, so sweeping across a
    // row of controls does not flash a tooltip on each one.
    private const int HoverHintDelayFrames = 24;

    // A control earns a hover description only when its full name says more than the caption
    // drawn on it: glyph-only or shortened captions, and captions trimmed to fit the box.
    private static string? HoverDescription(string description, string drawn)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        var full = description.Trim();
        var shown = drawn.Trim();
        if (string.Equals(full, shown, StringComparison.OrdinalIgnoreCase)) return null;
        // A caption that already contains the whole name (plus a count or state) needs no repeat.
        return shown.Contains(full, StringComparison.OrdinalIgnoreCase) ? null : full;
    }

    private void AdvanceHoverDwell()
    {
        if (hoverHint is { } previous)
        {
            hoverDwellFrames = previous.Box == hoverDwellBox ? hoverDwellFrames + 1 : 1;
            hoverDwellBox = previous.Box;
        }
        else hoverDwellFrames = 0;
        hoverHint = null;
    }

    private float TextSizeInside(AtlasFont font, string text, float nominal, float width, float height) =>
        Math.Max(1, Math.Min(Math.Min(nominal, height / draw.UiScale),
            nominal * width / Math.Max(1, font.Measure(text, nominal))));

    private void PresentDisabledReason(int width, int height)
    {
        if (width < 100 || height < 80) return;
        (Rectangle Box, string Reason, bool Disabled) hint;
        if (disabledHint is { } blocked && hotspots.Any(item => item.Rect == blocked.Box && item.DisabledReason == blocked.Reason))
            hint = (blocked.Box, blocked.Reason, true);
        else if (hoverHint is { } hovered && hoverDwellFrames >= HoverHintDelayFrames &&
            hotspots.Any(item => item.Rect == hovered.Box && item.Enabled))
            hint = (hovered.Box, hovered.Text, false);
        else return;
        var logical = hint.Box.Center.ToVector2();
        Vector2 anchor;
        if (stackedAtlas || AdaptiveConsole)
            anchor = FocusPosition(logical);
        else if (!MapPointBetween(logical, new(0, 0, Width, canvasHeight), viewport, out anchor)) return;

        const int textHeight = 15;
        var label = hint.Disabled ? hint.Reason.ToUpperInvariant() : hint.Reason;
        var maxWidth = width - 16;
        var panelWidth = Math.Clamp((int)MathF.Ceiling(draw.Mono.Measure(label, textHeight)) + 48,
            Math.Min(148, maxWidth), maxWidth);
        var lines = new List<string>();
        var remaining = label.AsSpan();
        while (!remaining.IsEmpty)
        {
            var fit = Math.Max(1, draw.Mono.Fit(remaining, textHeight, panelWidth - 48));
            if (fit < remaining.Length && remaining[..fit].LastIndexOf(' ') is var space && space > 0) fit = space;
            lines.Add(remaining[..fit].ToString());
            remaining = remaining[fit..].TrimStart();
        }
        var pitch = (int)MathF.Ceiling(draw.Mono.LineHeight(textHeight));
        var panelHeight = lines.Count * pitch + 12;
        var x = Math.Clamp((int)anchor.X - panelWidth / 2, 8, width - panelWidth - 8);
        var y = (int)anchor.Y + 22;
        if (y + panelHeight > height - 6) y = Math.Max(6, (int)anchor.Y - 22 - panelHeight);
        var strip = new Rectangle(x, y, panelWidth, panelHeight);
        draw.Begin();
        var tone = hint.Disabled ? Ink.Amber : Cyan;
        CutFill(strip, 4, Ink.Mix(Instrument, tone, .16f));
        CutOutline(strip, 4, Ink.Alpha(tone, 210));
        DrawMark(hint.Disabled ? Mark.Lock : Mark.Scanner, new(strip.X + 16, strip.Center.Y), 6, tone);
        for (var i = 0; i < lines.Count; i++)
            draw.Text(lines[i], strip.X + 30, strip.Y + 6 + i * pitch, textHeight, tone);
        draw.End();
    }

    private void ZoneToggle(Rectangle track, bool active, Color tint)
    {
        CutFill(track, 3, Ink.Background);
        CutOutline(track, 3, active ? tint : Ink.Border);
        draw.Rect(active ? track.Right - 13 : track.Left + 3, track.Y + 3, 10, track.Height - 6, active ? tint : Ink.Faint);
    }

    private void DrawMark(Mark mark, Vector2 p, float r, Color color)
    {
        var weight = Math.Max(1.35f, r * .19f);
        void Stroke(ReadOnlySpan<(int X, int Y)> points, bool closed = false)
        {
            Vector2 At((int X, int Y) v) => p + new Vector2(v.X, v.Y) * (r / 4);
            for (var i = 1; i < points.Length; i++) draw.Line(At(points[i - 1]), At(points[i]), color, weight);
            if (closed) draw.Line(At(points[^1]), At(points[0]), color, weight);
        }
        void Ring(float scale) => draw.Circle(p, r * scale, color, weight, 14);

        switch (mark)
        {
            case Mark.Pilot:
            case Mark.Passage: Stroke([(-4, 3), (0, -4), (4, 3), (0, 1)], true); break;
            case Mark.Atlas: Ring(.9f); Stroke([(-4, 2), (0, -2), (4, 1)]); break;
            case Mark.Fleet: Stroke([(-4, 3), (-2, -1), (0, 3)]); Stroke([(0, 3), (2, -1), (4, 3)]); Stroke([(-2, 0), (0, -4), (2, 0)]); break;
            case Mark.Station: Stroke([(-4, 0), (-2, -3), (2, -3), (4, 0), (2, 3), (-2, 3)], true); Stroke([(0, -3), (0, 3)]); break;
            case Mark.Charter: Stroke([(-3, 4), (-3, -4), (3, -4), (3, 4), (0, 2)], true); Stroke([(-1, -1), (1, -1)]); break;
            case Mark.Menu: Stroke([(-4, -3), (4, -3)]); Stroke([(-4, 0), (4, 0)]); Stroke([(-4, 3), (4, 3)]); break;
            case Mark.Lock: Stroke([(-3, -1), (3, -1), (3, 4), (-3, 4)], true); Stroke([(-2, -1), (-2, -3), (0, -4), (2, -3), (2, -1)]); break;
            case Mark.Radio: Stroke([(-4, 1), (-2, 1), (0, -2), (0, 4), (-2, 2), (-4, 2)], true); Stroke([(2, -3), (4, 0), (4, 2), (2, 4)]); break;
            case Mark.Warning: Stroke([(-4, 4), (0, -4), (4, 4)], true); Stroke([(0, -1), (0, 1)]); break;
            case Mark.Check: Stroke([(-4, 0), (-1, 3), (4, -3)]); break;
            case Mark.Credits: Ring(.95f); Stroke([(2, -2), (-2, -2), (-2, 2), (2, 2)]); break;
            case Mark.Ore: Stroke([(-4, 1), (-2, -2), (1, -4), (4, -1), (3, 3), (-1, 4)], true); Stroke([(-2, -2), (0, 0), (4, -1)]); break;
            case Mark.Silica: Stroke([(-4, 3), (1, -4), (4, 1), (2, 4)], true); Stroke([(1, -4), (2, 4)]); break;
            case Mark.Ice:
                Stroke([(0, -4), (3, -1), (3, 2), (0, 4), (-3, 2), (-3, -1)], true);
                Stroke([(1, -2), (-1, 0), (1, 0), (-1, 2)]);
                break;
            case Mark.Alloy: Stroke([(-4, 1), (-1, -2), (4, -2), (4, 2), (1, 3), (-4, 3)], true); Stroke([(-4, 1), (1, 1), (4, -2)]); break;
            case Mark.Cells: Stroke([(-3, -2), (3, -2), (3, 4), (-3, 4)], true); Stroke([(-1, -4), (1, -4)]); Stroke([(1, -1), (-1, 1), (1, 1), (-1, 3)]); break;
            case Mark.Relics: Ring(1); Stroke([(0, -2), (2, 0), (0, 2), (-2, 0)], true); break;
            case Mark.Exchange: Stroke([(-4, -2), (4, -2), (2, -4)]); Stroke([(4, 2), (-4, 2), (-2, 4)]); break;
            case Mark.Refinery: Stroke([(-4, 4), (-4, 0), (-1, 0), (-1, -4), (2, -4), (2, 0), (4, 0), (4, 4)], true); break;
            case Mark.Depot: Stroke([(-4, -3), (4, -3), (4, 3), (-4, 3)], true); Stroke([(-4, -1), (0, 1), (4, -1)]); break;
            case Mark.Yard: Stroke([(-4, 4), (-4, -4), (4, -4), (4, 4)]); Stroke([(0, -4), (0, 1), (2, 2)]); break;
            case Mark.Battery: Stroke([(-4, 4), (4, 4)]); Stroke([(-3, 4), (-2, 0), (2, 0), (3, 4)]); Stroke([(0, 0), (2, -4), (4, -4)]); break;
            case Mark.Relay: Stroke([(-3, 4), (3, 4)]); Stroke([(0, 4), (0, -2)]); draw.Arc(p, r, -.84f * MathF.PI, .68f * MathF.PI, color, weight, 8); break;
            case Mark.Standby: Stroke([(-2, -3), (-2, 3)]); Stroke([(2, -3), (2, 3)]); break;
            case Mark.Mine:
            case Mark.Prospect: Stroke([(-4, 4), (3, -3)]); Stroke([(-3, -2), (-1, -4), (3, -3), (4, 1)]); break;
            case Mark.Haul:
            case Mark.Transit: Stroke([(-4, -2), (0, -2), (0, -4), (4, 0), (0, 4), (0, 2), (-4, 2)], true); break;
            case Mark.Patrol: Stroke([(-4, -3), (4, -3), (3, 1), (0, 4), (-3, 1)], true); break;
            case Mark.Assault: Stroke([(-4, -4), (4, 4)]); Stroke([(4, -4), (-4, 4)]); Ring(.76f); break;
            case Mark.Escort: Stroke([(-4, -1), (0, -4), (4, -1), (0, 4)], true); Stroke([(-2, 0), (0, 2), (2, 0)]); break;
            case Mark.Salvage: Stroke([(-4, -3), (-4, 1), (-2, 4), (2, 4), (4, 1), (4, -3)]); Stroke([(-4, -1), (-2, -1)]); Stroke([(2, -1), (4, -1)]); break;
            case Mark.Found: Stroke([(-4, 4), (4, 4)]); Stroke([(0, 4), (0, -4), (4, -2), (0, 0)]); break;
            case Mark.Industry: Stroke([(-4, 4), (-4, -2), (-1, 0), (-1, -2), (2, 0), (2, -4), (4, -4), (4, 4)], true); break;
            case Mark.Security: Ring(1); Stroke([(-2, 0), (-1, 2), (3, -2)]); break;
            case Mark.Diplomacy: Stroke([(-4, -3), (0, -3), (1, -1), (-1, 1), (-4, 1)], true); Stroke([(0, -1), (4, -1), (4, 3), (0, 3), (-1, 1)]); break;
            case Mark.Drive: Stroke([(-4, -3), (1, -3), (4, 0), (1, 3), (-4, 3), (-2, 0)], true); break;
            case Mark.Scanner: Ring(.85f); Stroke([(0, 0), (3, -3)]); break;
            case Mark.Plant: Stroke([(1, -4), (-3, 1), (0, 1), (-1, 4), (3, -1), (0, -1)], true); break;
            case Mark.Core: Ring(.95f); Ring(.4f); break;
            case Mark.Gun: Stroke([(-4, -2), (4, -2), (4, 0), (0, 0), (-2, 4), (-4, 4)], true); break;
        }
    }
}

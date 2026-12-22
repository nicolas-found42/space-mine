using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Item is a row in a vertical list: its label starts at the left and it has no box until it is picked.
    private enum ControlStyle { Secondary, Tab, Item, Primary, Hazard, Toggle, Cycle }

    private enum Mark
    {
        None, Pilot, Atlas, Fleet, Station, Charter, Menu, Lock, Radio, Warning, Check, Credits,
        Ore, Silica, Ice, Alloy, Cells, Relics, Exchange, Refinery, Depot, Yard, Battery, Relay,
        Standby, Mine, Haul, Patrol, Assault, Escort, Salvage, Found,
        Passage, Prospect, Transit, Industry, Security, Diplomacy, Drive, Scanner, Plant, Core, Gun
    }

    private static readonly Color Instrument = new(18, 21, 24, 232);
    private static Color Cyan => Ink.Cyan;
    private static readonly Mark[] CommodityMarks = [Mark.Ore, Mark.Silica, Mark.Ice, Mark.Alloy, Mark.Cells, Mark.Relics];
    private static readonly Mark[] FacilityMarks = [Mark.Exchange, Mark.Refinery, Mark.Depot, Mark.Yard, Mark.Battery, Mark.Relay];

    // Every surface and control shares one corner.
    private const float Corner = 4;

    private void Fill(Rectangle box, Color fill) => draw.Round(box, Corner, fill);

    private void Frame(Rectangle box, Color tint, float weight = 1) => draw.RoundOutline(box, Corner, tint, weight);

    private void Surface(Rectangle box, Color? tint = null)
    {
        Fill(box, Ink.Panel);
        if (tint is { } warning) Frame(box, warning);
    }

    // Opens over a live screen, so it hides what is beneath it and takes its clicks.
    private void Popover(Rectangle box)
    {
        nextHotspots.RemoveAll(hotspot => box.Intersects(hotspot.Rect));
        draw.CoverText(box);
        Fill(box, new Color(Ink.Panel, 255));
        Frame(box, Ink.Border);
    }

    // Titles stay neutral; only a warning colours its heading.
    private void Section(string title, int x, int y, Color? warning = null) =>
        draw.Head(title, x, y - 2, 20, warning ?? Ink.Text);

    // A state or a cost is text, never a box, so it cannot be taken for a button. The anchor runs from 0 at the left to 1 at the right.
    private void StatusTag(string label, Rectangle box, Color tint, float anchor = .5f)
    {
        var text = Trim(label, box.Width, 16);
        draw.Text(text, box.X + (box.Width - draw.Body.Measure(text, 16)) * anchor, box.Center.Y - 16 * draw.UiScale * .6f, 16, tint);
    }

    private const int KeyTextSize = 14;

    private bool UsingPadIcons => controllerActive || deck == Deck.FirstRun ||
        deck == Deck.Help && handbookPage == HandbookPage.Controller ||
        deck == Deck.Settings && showControllerBindings;

    private int KeyWidth(string key) => UsingPadIcons && IsPadKey(key) ? PadKeyWidth(key) : CapWidth(key);

    // Key caps have a fixed height, so their letters stop growing at 16 px.
    private float KeyCapSize => Math.Min(KeyTextSize, 16 / draw.UiScale);

    private int CapWidth(string key) => Math.Max(24, (int)MathF.Ceiling(draw.Body.Measure(key, KeyCapSize)) + 12);

    private void Keycap(string key, int x, int y, Color tint)
    {
        if (UsingPadIcons && IsPadKey(key))
        {
            PadIcon(key, x, y);
            return;
        }
        KeyCap(key, x, y, KeyWidth(key), tint);
    }

    // A keyboard or mouse key, whichever device is in use.
    private Rectangle KeyCap(string key, int x, int y, int limit, Color? tone = null)
    {
        var tint = tone ?? Ink.Text;
        var size = KeyCapSize;
        var box = new Rectangle(x, y, Math.Min(limit, CapWidth(key)), 22);
        draw.RoundOutline(box, 3, Ink.Alpha(tint, 130));
        draw.Center(Trim(key, box.Width - 6, size), new(box.Center.X, box.Center.Y - size * draw.UiScale * .6f), size, tint);
        return box;
    }

    // One quiet bar for every quantity: a track and a fill.
    private void Meter(float x, float y, float width, float height, float fraction, Color tint) =>
        draw.Bar(x, y, width, height, fraction, tint, Ink.Select);

    private void Metric(Rectangle box, string label, string value, Color tint, float? fraction = null)
    {
        var compact = box.Height <= 52;
        draw.Text(label, box.X, box.Y + (compact ? 0 : 3), 14, Ink.Dim);
        var preferred = compact ? 22f : 24f;
        var size = Math.Min(preferred, preferred * box.Width / Math.Max(1, draw.Display.Measure(value, preferred)));
        draw.Head(value, box.X, box.Y + (compact ? 16 : 21), size, tint == Ink.Red || tint == Ink.Amber && fraction is not null ? tint : Ink.Text);
        if (fraction is { } fill) Meter(box.X, box.Bottom - 4, box.Width, 4, fill, tint == Ink.Text ? Ink.Dim : tint);
    }

    private (Rectangle Box, string Reason)? disabledHint;

    private void Control(Rectangle box, string label, Action action, bool enabled = true, bool selected = false,
        ControlStyle style = ControlStyle.Secondary, string? shortcut = null,
        string? visible = null, int yHitOffset = 0, bool primaryFocus = false, string? disabledReason = null, string? accessibleText = null,
        bool pending = false, bool rewardChoice = false)
    {
        var hit = box;
        hit.Offset(0, yHitOffset);
        var hovered = (!controllerActive || menuPointer != null) && hit.Contains(cursor.ToPoint());
        var keyedHit = HasKeyboardFocus(hit, label);
        var hover = enabled && hovered;
        var keyed = enabled && keyedHit;
        var pressed = hover && (menuPointer != null ? lastGamepad.IsButtonDown(Buttons.A) : lastMouse.LeftButton == ButtonState.Pressed);
        var accent = style == ControlStyle.Hazard ? Ink.Red : Ink.Amber;
        var tab = style == ControlStyle.Tab;
        var toggle = style == ControlStyle.Toggle;
        var item = style == ControlStyle.Item;
        var primary = style == ControlStyle.Primary;
        var solid = enabled && primary;
        Color fill;
        if (solid) fill = Ink.Mix(accent, pressed ? Ink.Background : Ink.Text, pressed ? .18f : hover ? .28f : 0);
        else if (!enabled) fill = tab || item ? Color.Transparent : Ink.Inset;
        else if (tab || item && !selected) fill = hover ? Ink.Alpha(Ink.Raised, 150) : Color.Transparent;
        else
        {
            var rest = selected && !toggle ? Ink.Select : Ink.Raised;
            fill = style == ControlStyle.Hazard ? Ink.Mix(rest, accent, hover ? .2f : .06f)
                : pressed ? Ink.Mix(rest, Ink.Background, .25f) : hover ? Ink.Mix(rest, Ink.Text, .1f) : rest;
        }
        var foreground = !enabled ? Ink.Faint : solid ? Ink.Background : style == ControlStyle.Hazard ? accent :
            tab || item ? selected || hover || keyed ? Ink.Text : Ink.Dim : Ink.Text;
        if (fill.A != 0) Fill(box, fill);
        // A button on a raised row still needs an edge of its own.
        if (!solid && !tab && !item) Frame(box, enabled ? style == ControlStyle.Hazard ? Ink.Mix(Ink.Border, accent, .45f) : Ink.Border : Ink.Line);
        if (selected && enabled && !toggle && !solid)
        {
            if (tab) draw.Rect(box.X + 6, box.Bottom - 3, box.Width - 12, 3, accent);
            else if (!item) Frame(box, accent);
        }
        if (keyedHit)
        {
            var focus = box;
            focus.Inflate(2, 2);
            draw.RoundOutline(focus, Corner + 2, Ink.Text, 2);
        }

        var text = visible ?? label;
        var drawn = text;
        if (enabled && primaryFocus && label != "FIRST RUN CONTROLLER")
        {
            // The shoulder selects a control. Only show a confirm glyph on the focused button.
            // A caption that names its own key keeps it, and the focus key only matters to someone already on the keyboard.
            shortcut = controllerActive ? (keyed ? PadLabel(Buttons.A) : null)
                : text.EndsWith(']') || !keyed && focus < 0 ? null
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
        if (text.EndsWith("  >", StringComparison.Ordinal))
        {
            text = drawn = text[..^3];
            style = ControlStyle.Cycle;
        }
        // The switch already shows which way it is set.
        if (toggle && (text.EndsWith(" ON", StringComparison.Ordinal) || text.EndsWith(" OFF", StringComparison.Ordinal)))
            text = drawn = text[..text.LastIndexOf(' ')].TrimEnd(' ', '·', ':');
        const int pad = 12;
        // A tab has no edge to keep clear of, so a narrow one gives its width to the word.
        var inset = Math.Min(pad, box.Width / (tab ? 20 : 8));
        var left = box.X + inset;
        var right = box.Right - inset;
        // The words matter more than the reminder of their key.
        if (shortcut is not null && text.Length > 0 && !tab &&
            draw.Display.Measure(text, SmallestText / draw.UiScale) > right - left - KeyWidth(shortcut) - 8) shortcut = null;
        if (shortcut is not null && text.Length == 0)
            Keycap(shortcut, box.Center.X - KeyWidth(shortcut) / 2, box.Center.Y - 11, foreground);
        else if (shortcut is not null && box.Width >= KeyWidth(shortcut) + 31)
        {
            var key = KeyWidth(shortcut);
            // A tab reads as a word with its key beside it; a button keeps its key at the edge.
            var at = tab ? Math.Min(right - key, (int)((left + right + Math.Min(right - left, draw.Display.Measure(text, 20)) + 8 - key) / 2))
                : right - key;
            Keycap(shortcut, at, box.Center.Y - 11, foreground);
            right = at - 8;
            if (tab) left = Math.Max(left, right - (int)MathF.Ceiling(draw.Display.Measure(text, 20)) - 1);
        }
        if (toggle)
        {
            right -= 34;
            ZoneToggle(new(right, box.Center.Y - 9, 34, 18), selected, enabled);
            right -= 8;
        }
        if (style == ControlStyle.Cycle)
        {
            // The chevron says a press moves on to the next value.
            var tip = new Vector2(right, box.Center.Y);
            draw.Line(tip - new Vector2(5, 5), tip, foreground, 1.5f);
            draw.Line(tip - new Vector2(5, -5), tip, foreground, 1.5f);
            right -= 14;
        }
        if (style == ControlStyle.Cycle && text.IndexOf(" · ", StringComparison.Ordinal) is > 0 and var divide &&
            draw.Body.Measure(text, 16) + 12 <= right - left)
        {
            // "UI SCALE · 100%" reads as a name on the left and its value on the right.
            var y = box.Center.Y - 16 * draw.UiScale * .6f;
            draw.Text(text[..divide], left, y, 16, enabled ? Ink.Dim : foreground);
            draw.Right(text[(divide + 3)..], right, y, 16, foreground);
        }
        else if (text is "<" or ">")
        {
            var reach = text == "<" ? -5 : 5;
            var tip = new Vector2(box.Center.X + reach / 2f, box.Center.Y);
            draw.Line(tip - new Vector2(reach, 5), tip, foreground, 1.5f);
            draw.Line(tip - new Vector2(reach, -5), tip, foreground, 1.5f);
        }
        else if (text.Length > 0)
        {
            var area = Math.Max(1, right - left);
            var font = tab ? draw.Display : draw.Body;
            var size = TextSizeInside(font, text, tab ? 20 : 16, area, box.Height - 2);
            var caption = text;
            if (font.Measure(text, size) > area + 1)
            {
                // The condensed face buys room before a caption has to be cut.
                font = draw.Display;
                size = TextSizeInside(font, text, 18, area, box.Height - 2);
                if (font.Measure(text, size) > area + 1)
                    caption = drawn = text[..Math.Max(0, font.Fit(text, size, area - font.Measure("…", size)))].TrimEnd() + "…";
            }
            var x = toggle || item || style == ControlStyle.Cycle ? left : (left + right - font.Measure(caption, size)) / 2;
            var y = box.Center.Y - size * draw.UiScale * .6f;
            if (font == draw.Body) draw.Text(caption, x, y, size, foreground);
            else draw.Head(caption, x, y, size, foreground);
        }
        if (pending && !primary) DrawPendingMark(box);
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

    // Captions and hints are drawn over the finished frame, so they have to grow with the window themselves.
    private float OverlayScale => stackedAtlas || AdaptiveConsole ? 1 : Math.Max(1, viewport.Width / (float)Width);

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

        var scale = OverlayScale;
        var textHeight = 15 * scale;
        var pad = (int)(12 * scale);
        var label = hint.Reason;
        var maxWidth = width - 16;
        var panelWidth = Math.Clamp((int)MathF.Ceiling(draw.Body.Measure(label, textHeight)) + pad * 2,
            Math.Min(80, maxWidth), maxWidth);
        var lines = new List<string>();
        var remaining = label.AsSpan();
        while (!remaining.IsEmpty)
        {
            var fit = Math.Max(1, draw.Body.Fit(remaining, textHeight, panelWidth - pad * 2));
            if (fit < remaining.Length && remaining[..fit].LastIndexOf(' ') is var space && space > 0) fit = space;
            lines.Add(remaining[..fit].ToString());
            remaining = remaining[fit..].TrimStart();
        }
        var pitch = (int)MathF.Ceiling(draw.Body.LineHeight(textHeight));
        var panelHeight = lines.Count * pitch + pad;
        var x = Math.Clamp((int)anchor.X - panelWidth / 2, 8, width - panelWidth - 8);
        var drop = (int)(22 * scale);
        var y = (int)anchor.Y + drop;
        if (y + panelHeight > height - 6) y = Math.Max(6, (int)anchor.Y - drop - panelHeight);
        var strip = new Rectangle(x, y, panelWidth, panelHeight);
        draw.Begin();
        Fill(strip, Ink.Raised);
        Frame(strip, Ink.BorderBright);
        for (var i = 0; i < lines.Count; i++)
            draw.Text(lines[i], strip.X + pad, strip.Y + pad / 2 + i * pitch, textHeight, Ink.Text);
        draw.End();
    }

    private void ZoneToggle(Rectangle track, bool active, bool enabled = true)
    {
        draw.Round(track, track.Height / 2f, active ? enabled ? Ink.Amber : Ink.Border : Ink.Inset);
        if (!active) draw.RoundOutline(track, track.Height / 2f, enabled ? Ink.BorderBright : Ink.Border);
        var knob = new Rectangle(active ? track.Right - track.Height + 3 : track.X + 3, track.Y + 3, track.Height - 6, track.Height - 6);
        draw.Round(knob, knob.Height / 2f, active ? Ink.Background : enabled ? Ink.Dim : Ink.Border);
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

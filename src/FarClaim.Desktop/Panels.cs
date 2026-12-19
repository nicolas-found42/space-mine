// Left out: reasons on disabled buttons (Button's signature has no slot for them).
using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private const int CommandAlertBottom = 109;
    private const int CorridorClaimGoal = 7;
    private static readonly Rectangle CommandAlertRow = new(0, 84, Width, CommandAlertBottom - 84);
    private readonly record struct HomeAlert(string Heading, string? Defence);
    private static readonly (Deck Deck, string Label, string Key, string Binding, int Width, Mark Icon)[] CommandTabs =
    [
        (Deck.Cockpit, "PILOT", "F1", Bind.Pilot, 104, Mark.Pilot), (Deck.Atlas, "ATLAS", "TAB", Bind.Atlas, 116, Mark.Atlas),
        (Deck.Fleet, "FLEET", "F2", Bind.Fleet, 104, Mark.Fleet), (Deck.Station, "STATION", "F4", Bind.Station, 124, Mark.Station),
        (Deck.Charter, "CHARTERS", "F3", Bind.Charters, 134, Mark.Charter)
    ];

    private void DrawTop()
    {
        draw.GradRect(0, 0, Width, 84, Ink.PanelTop, Ink.Background);
        draw.Rect(0, 83, Width, 1, Ink.BorderBright);
        var sector = Catalog.Sector(campaign.Flagship.Sector);
        var seal = new Vector2(48, 41);
        draw.Glow(seal, 86, Ink.Alpha(Ink.Amber, 28));
        draw.Circle(seal, 23, Ink.Alpha(Ink.Amber, 115));
        draw.Arc(seal, 27, 2.2f, 3.3f, Ink.Amber, 2);
        draw.Line(seal + new Vector2(-22, 16), seal + new Vector2(23, -17), Ink.Amber, 1);
        Glyph(Banner.Freehold, seal, 12, Ink.Amber);
        draw.Head("FAR CLAIM", 87, 14, TextSizeInside(draw.Display, "FAR CLAIM", 28, 117, 38), Ink.Text);
        Control(new(210, 12, 112, 37), "SETTINGS ESC", OpenSettings, selected: deck == Deck.Settings,
            style: ControlStyle.Tab, glyph: Mark.None,
            shortcut: controllerActive ? PadLabel(Buttons.Start) : Shortcut(Bind.Back), visible: controllerActive ? "MENU" : "SETTINGS");
        draw.Rect(89, 60, 5, 5, Ink.Mint);
        draw.Text(Trim($"{sector.Mark} · {sector.Name.ToUpperInvariant()}", 214, 13), 101, 55, 13, Ink.Dim);
        var log = campaign.State.Progress;
        var x = 330;
        foreach (var item in CommandTabs)
        {
            var current = item.Deck;
            var lockedReason = current switch
            {
                Deck.Fleet => FleetLockReason,
                Deck.Charter => CharterLockReason,
                _ => null
            };
            var locked = lockedReason is not null;
            var tab = new Rectangle(x, 22, item.Width, 39);
            var label = $"{item.Label} {item.Key}";
            var shortcut = controllerActive
                ? current == Deck.Atlas ? PadLabel(Buttons.Back) : HasKeyboardFocus(tab, label) && !locked ? PadLabel(Buttons.A) : null
                : Shortcut(item.Binding);
            Control(tab, label, () =>
            {
                if (current == Deck.Station) OpenLocalStation();
                else Navigate(current);
            }, !locked, deck == current, ControlStyle.Tab, controllerActive && shortcut != null ? Mark.None : item.Icon, shortcut: shortcut, visible: item.Label,
                disabledReason: lockedReason);
            if (!locked && current == Deck.Charter && charterPulseLeft > 0 && settings.OnboardingEnabled)
            {
                var pulse = reducedMotion || settings.LowFlash ? .35f : (MathF.Sin(worldTime * 7.4f) + 1f) * .5f;
                var pulseBox = new Rectangle(x, 22, item.Width, 39);
                draw.Glow(new Vector2(pulseBox.Center.X, pulseBox.Center.Y), 96 + pulse * 42,
                    Ink.Alpha(Ink.Amber, (int)(34 + pulse * 88)));
                CutOutline(pulseBox, 7, Ink.Alpha(Ink.Amber, (int)(70 + pulse * 150)), 1.4f + pulse * .8f);
            }
            var signal = current switch
            {
                Deck.Charter when (log.Earned & ~log.Settled) != 0 => Ink.Amber,
                Deck.Fleet when campaign.State.Ships.Any(s => s.Banner == Banner.Freehold && s.Alive && FleetAlert(s)) => Ink.Red,
                Deck.Station when campaign.Flagship.Docked => Cyan,
                _ => Color.Transparent
            };
            if (signal.A != 0) draw.Circle(new(x + item.Width - 9, 22), 3.5f, signal, 3, 12);
            x += item.Width + 8;
        }
        var claims = ribbonClaims;
        var localRelayOffline = campaign.Local.Port is { Owner: Banner.Freehold } localPort &&
            localPort.Has(Facility.Relay) && !campaign.Supplied(campaign.Flagship.Sector);
        var linkAlert = ribbonClaimLossSeconds > 0 || claims == 0 && localRelayOffline;
        var corridorStatus = linkAlert ? localRelayOffline ? "RELAY OFFLINE" : "GROUP SHRANK" : "SUPPLIED GROUP";
        draw.Rect(960, 18, 1, 47, Ink.Line);
        draw.Text(corridorStatus, 975, 19, 12, linkAlert ? Ink.Amber : Ink.Dim);
        draw.Text($"{claims}/{CorridorClaimGoal}", 975, 37, 15, linkAlert ? Ink.Amber : Ink.Text);
        Segments(1018, 43, 55, 6, claims / (float)CorridorClaimGoal, Ink.Amber, CorridorClaimGoal);
        draw.Rect(1088, 18, 1, 47, Ink.Line);
        const int cycleLeft = 1102;
        const int creditLeft = 1231;
        var cycle = $"CYC {campaign.State.Tick / Campaign.TicksPerSecond:0000}";
        if (planningPaused && IsPlanningConsole)
        {
            var pausedCycle = $"PAUSED · {cycle}";
            draw.Text(pausedCycle, cycleLeft, 15, RibbonTextSize(pausedCycle, creditLeft - cycleLeft - 7, 12), Ink.Amber);
            Control(new(1100, 34, 123, 31), "RESUME CAMPAIGN", TogglePlanningPause, selected: true,
                style: ControlStyle.Tab, shortcut: controllerActive ? null : Shortcut(Bind.Pause), visible: "RESUME");
        }
        else
        {
            if (CanWaitAtPort)
            {
                var fast = controllerActive ? lastGamepad.Triggers.Right > .8f : lastKeyboard.IsKeyDown(Keys.RightShift);
                var wait = fast ? "TIME ×4" : $"HOLD {WaitKey} ×4";
                draw.Text(wait, cycleLeft, 17, RibbonTextSize(wait, creditLeft - cycleLeft - 7, 12), fast ? Ink.Amber : Cyan);
            }
            draw.Text(cycle, cycleLeft, 38, RibbonTextSize(cycle, creditLeft - cycleLeft - 7, 14), Ink.Dim);
        }
        DrawMark(Mark.Credits, new(1322, 29), 8, Ink.Amber);
        DrawRibbonCredits(campaign.Credits, creditLeft, 1308, 17, 22, Ink.Amber);
        if (creditDeltaSeconds > 0)
            DrawRibbonCredits(creditDelta, creditLeft, 1329, 47, 13, creditDelta > 0 ? Ink.Mint : Ink.Red, showSign: true);
        Control(new(1350, 22, 58, 40), "F10", () => Navigate(Deck.Help), true, deck == Deck.Help,
            ControlStyle.Tab, shortcut: controllerActive ? "?" : Shortcut(Bind.Handbook), visible: "");
        draw.Center("HELP", new(1379, 65), 12, Ink.Dim);
        DrawCommandAlert();
    }

    private float RibbonTextSize(string text, int width, float preferred) =>
        Math.Min(preferred, preferred * width / Math.Max(1, draw.Mono.Measure(text, preferred)));

    private void DrawRibbonCredits(long credits, int left, int right, int y, float size, Color tone, bool showSign = false)
    {
        var label = showSign ? $"{credits:+#,0;-#,0;0} CR" : $"{credits:N0} CR";
        var width = right - left;
        if (draw.Mono.Measure(label, 13) > width)
        {
            var magnitude = Math.Abs(credits);
            var (scale, suffix) = magnitude >= 1_000_000_000 ? (1_000_000_000d, "B") :
                magnitude >= 1_000_000 ? (1_000_000d, "M") : (1_000d, "K");
            var sign = credits < 0 ? "-" : showSign ? "+" : "";
            label = $"{sign}{magnitude / scale:0.#}{suffix} CR";
        }
        draw.Right(label, right, y, RibbonTextSize(label, width, size), tone);
    }

    private void DrawCommandAlert()
    {
        var homeAlert = HomeDefenceAlert();
        var radio = campaign.State.Log.FirstOrDefault(message => message.IsUrgent() &&
            !(toastSeconds > 0 && message.Text == toast) &&
            !message.IsStale(campaign.State.Tick, 30 * Campaign.TicksPerSecond));
        if (homeAlert is null && radio.IsBlank())
        {
            DrawMissionStrip();
            return;
        }

        draw.Rect(CommandAlertRow.X, CommandAlertRow.Y, CommandAlertRow.Width, CommandAlertRow.Height,
            Ink.Mix(Instrument, Ink.Red, .11f));
        draw.Rect(0, CommandAlertRow.Bottom - 1, Width, 1, Ink.Alpha(Ink.Red, 142));
        DrawMark(Mark.Warning, new(43, CommandAlertRow.Center.Y), 7, Ink.Red);
        var messageStart = 61;
        var alertRight = Width - 36;
        if (CanShowLesson)
        {
            alertRight -= 328;
            DrawGuideButton(alertRight + 12, 315, CurrentLesson());
        }
        var textSize = portraitConsole ? 19 : 15;
        var textY = portraitConsole ? 87 : 89;
        if (homeAlert is { } alert)
        {
            var titleWidth = Math.Clamp((int)MathF.Ceiling(draw.Mono.Measure(alert.Heading, textSize)) + 18, 303, 473);
            var homeAction = new Rectangle(61 + titleWidth, 84, 210, CommandAlertRow.Height);
            DrawTrimmed(alert.Heading, 61, textY, titleWidth - 8, textSize, Ink.Red);
            Control(homeAction, alert.Defence is null ? "OPEN HOME IN ATLAS" : "REVIEW HOME DEFENCE", OpenHomeDefence,
                shortcut: "F7", tint: Ink.Red, style: ControlStyle.Tab);
            messageStart = homeAction.Right + 17;
            if (alert.Defence is { } defence)
            {
                DrawTrimmed(defence, messageStart, textY, alertRight - messageStart, textSize, Ink.Text);
                return;
            }
        }
        if (!radio.IsBlank())
        {
            var age = radio.Age(campaign.State.Tick) / Campaign.TicksPerSecond;
            var stamp = age == 0 ? "RADIO" : $"RADIO / {age}S AGO";
            draw.Text(stamp, messageStart, 89, 13, Ink.Dim);
            var body = messageStart + (int)draw.Mono.Measure(stamp, 13) + 12;
            DrawTrimmed(NamedRadioText(radio), body, 89, alertRight - body, 13, Ink.Text);
        }
    }

    private static string NamedRadioText(Radio radio)
    {
        const string prefix = "Sector ";
        var text = radio.TextOrEmpty();
        if (!text.StartsWith(prefix, StringComparison.Ordinal)) return text;
        var separator = text.IndexOf(' ', prefix.Length);
        if (separator < 0 || !int.TryParse(text.AsSpan(prefix.Length, separator - prefix.Length), out var number) ||
            number <= 0 || !Catalog.TrySector(new(number - 1), out var sector) || sector is null)
            return text;
        return sector.Name + text[separator..];
    }

    private HomeAlert? HomeDefenceAlert()
    {
        if (campaign.At(Catalog.Home).Port is not { } port) return null;
        var name = Catalog.Sector(Catalog.Home).Name.ToUpperInvariant();
        if (port.Owner != Banner.Freehold)
            return new($"{name} HELD BY {Catalog.Faction(port.Owner).ShortName.ToUpperInvariant()}", null);

        var attackers = 0;
        long? nextStrike = null;
        var underSiege = false;
        foreach (var ship in campaign.State.Ships)
        {
            if (!ship.Alive || ship.Docked || ship.Sector != Catalog.Home || ship.TransitSeconds > 0 ||
                ship.Withdrawal is not null || ship.Crew < ship.RequiredCrew ||
                ship.Order is not { Duty: Duty.Assault } order || order.Source != Catalog.Home ||
                campaign.Between(ship.Banner, port.Owner) != Relation.War) continue;
            attackers++;
            if (ship.Assault is not { } strike || strike.Target != Catalog.Home) continue;
            underSiege = true;
            if (!strike.Interrupted && (nextStrike is null || strike.DueAt < nextStrike)) nextStrike = strike.DueAt;
        }
        if (attackers == 0) return null;

        var threat = attackers == 1 ? "1 HOSTILE SHIP" : $"{attackers} HOSTILE SHIPS";
        if (!underSiege) return new($"HOSTILE FORCE APPROACHING {name}", threat);
        var heading = $"{name} UNDER SIEGE · {port.Integrity}/{port.MaximumIntegrity}";
        if (nextStrike is not { } due) return new(heading, threat);
        var seconds = Math.Max(0, Math.Ceiling((due - campaign.State.Tick) / (double)Campaign.TicksPerSecond));
        return new(heading, $"{threat} · NEXT STRIKE {seconds:0} S");
    }

    private void OpenHomeDefence()
    {
        if (campaign.At(Catalog.Home).Port?.Owner != Banner.Freehold)
        {
            ChooseAtlasLayer(ChartLayer.Claims);
            SelectChartSector(Catalog.Home);
            Navigate(Deck.Atlas);
            if (stackedAtlas && !atlasDossier) SetAtlasDossier(true);
            return;
        }

        var defender = campaign.State.Ships.FirstOrDefault(ship => ship.Alive && ship.Banner == Banner.Freehold &&
            ship.Id != campaign.State.Flagship && ship.Sector == Catalog.Home && ship.TransitSeconds == 0 &&
            ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital && ship.Crew >= ship.RequiredCrew &&
            ship.Withdrawal is null && ship.Posting is null && ship.Shipment is null && ship.Freight is null &&
            ship.Order.Duty != Duty.Assault);
        if (defender is null)
        {
            selectedSector = Catalog.Home;
            service = ServicePage.Facilities;
            Navigate(Deck.Station);
            return;
        }

        Navigate(Deck.Fleet);
        SelectShip(defender);
        fleetFilter = FleetFilter.All;
        fleetOffset = Array.IndexOf(OwnedFleet(), defender);
        showCrewPostings = false;
        orderDuty = Duty.Patrol;
        orderStart = orderEnd = Catalog.Home;
    }

    private void Illustration(Microsoft.Xna.Framework.Graphics.Texture2D image, Rectangle area, int opacity) =>
        draw.Batch.Draw(image, area, IllustrationSource(image, area), Ink.Alpha(Color.White, opacity));

    // Centre crop that covers `area`; proportional, so it holds for plates baked at any density.
    private static Rectangle IllustrationSource(Microsoft.Xna.Framework.Graphics.Texture2D image, Rectangle area)
    {
        var scale = Math.Max(area.Width / (float)image.Width, area.Height / (float)image.Height);
        var w = Math.Min(image.Width, (int)MathF.Round(area.Width / scale));
        var h = Math.Min(image.Height, (int)MathF.Round(area.Height / scale));
        return new((image.Width - w) / 2, (image.Height - h) / 2, w, h);
    }

    private void DrawDeck()
    {
        var scene = deck switch
        {
            Deck.Fleet or Deck.Station => BlueprintHangarArt,
            Deck.Charter => BlueprintMiningArt,
            Deck.Command when commandTab == CommandTab.Mining => BlueprintMiningArt,
            _ => BlueprintWakeArt
        };
        var area = new Rectangle(0, 84, Width, canvasHeight - 84);
        Illustration(scene, area, reducedMotion ? 164 : (int)MathHelper.SmoothStep(110, 164, deckBlend));
        draw.HorizGradRect(area, Ink.Alpha(Ink.Background, 237), Ink.Alpha(Ink.Background, 52));
        draw.GradRect(0, 84, Width, 137, Ink.Alpha(Ink.Background, 130), Ink.Alpha(Ink.Background, 44));
        switch (deck)
        {
            case Deck.Atlas: DrawAtlas(); break;
            case Deck.Fleet: DrawFleet(); break;
            case Deck.Station: DrawServices(); break;
            case Deck.Charter: DrawCharters(); break;
            case Deck.Command: DrawCommandDeck(); break;
            case Deck.Help: DrawHelp(); break;
            case Deck.Settings: DrawSettings(); break;
            case Deck.Recovery: DrawRecovery(); break;
            case Deck.Ending: DrawEnding(); break;
        }
    }

    private void DrawRecovery()
    {
        if (campaign.State.Progress.LastRecovery is not { } recovery) return;
        var loss = Catalog.Sector(recovery.LostAt).Name;
        var refuge = Catalog.Sector(recovery.Refuge).Name;
        Surface(new(359, 235, 722, 458), Ink.Red);
        CutFill(new(386, 257, 668, 149), 8, Ink.Mix(Instrument, Ink.Red, .15f));
        for (var stripe = 0; stripe < 11; stripe++)
        {
            var x = 401 + stripe * 9;
            draw.Line(new(x, 270), new(x + 7, 259), Ink.Alpha(Ink.Red, 135), 2);
        }
        Section("DISTRESS TUG DISPATCHED", 403, 276, Ink.Red, Mark.Warning);
        var shipSize = Math.Min(48, 48 * 393 / Math.Max(1, draw.Display.Measure(recovery.LostShip, 48)));
        draw.Head(recovery.LostShip, 402, 311, shipSize, Ink.Text);
        StatusTag("VESSEL LOST", new(403, 377, 164, 29), Ink.Red, Mark.Warning);
        var loaner = campaign.Flagship;
        var center = new Vector2(942, 327);
        draw.Circle(center, 45, Ink.Alpha(Cyan, 131), 1.2f);
        draw.Line(center - new Vector2(63, 0), center + new Vector2(63, 0), Ink.Alpha(Cyan, 84));
        DrawShipAssembly(loaner, center, 117, 0, detail: true);
        draw.Center("LOANER · " + Catalog.Ship(loaner.Hull).Name.ToUpperInvariant(), new(942, 383), 13, Ink.Mint);
        Metric(new(403, 432, 296, 60), "LOSS SECTOR", loss, Ink.Text);
        Metric(new(721, 432, 315, 60), "CARGO ABOARD AT LOSS", $"{recovery.CargoAboard:N0} T", Ink.Red);
        draw.Head(refuge, 403, 518, 31, Ink.Text);
        Label(loaner.Docked ? "RECOVERY BERTH" : "RECOVERY SECTOR", 403, 564, Ink.Mint);
        draw.Right($"BALANCE {campaign.Credits:N0} CR", 1035, 564, 15, Ink.Text);
        Control(new(403, 611, 633, 42), campaign.Flagship.Docked ? "GO TO STATION [ENTER]" : "RETURN TO FLIGHT [ENTER]",
            AcceptRecovery, selected: true, style: ControlStyle.Primary, glyph: Mark.Station);
    }

    private void DrawToast()
    {
        if (deck == Deck.Cockpit && CombatInterrupt(campaign.Flagship) && lockedGateCuePresented &&
            toast.StartsWith("Lane locked · ", StringComparison.Ordinal)) return;
        if (toastGood && toastTrade && deck == Deck.Cockpit && (nearestHostile != null || showHelm)) return;
        if (toastSeconds <= 0 || deck == Deck.Cockpit && ClaimCourseInterrupted &&
            toast.StartsWith("Lane clear.", StringComparison.Ordinal)) return;
        var box = ToastBounds();
        var tint = ToastTint;
        var opacity = reducedMotion ? 1 : Math.Clamp(toastSeconds / .24f, 0, 1);
        // Keep the text and backing readable through the last frame of the notification.
        CutFill(box, 8, Instrument);
        CutOutline(box, 8, Ink.Fade(tint, opacity));
        DrawMark(toastGood ? Mark.Radio : Mark.Warning, new(box.X + 15, box.Center.Y), 7, Ink.Fade(tint, opacity));
        var line = Trim(toast, box.Width - 48, 17);
        draw.Center(line, new(box.Center.X + 10, box.Center.Y - 8), 17, Ink.Text);
    }

    private Rectangle ToastBounds()
    {
        var width = Math.Clamp((int)MathF.Ceiling(draw.Mono.Measure(toast, 17)) + 54, 282, Width - 76);
        return deck == Deck.Cockpit
            ? new((Width - width) / 2, 705 + FlightHudOffset, width, 25)
            : new((Width - width) / 2, canvasHeight - 48, width, 36);
    }

    private void RectPanel(Rectangle rect) => Surface(rect);

    private void Button(Rectangle box, string label, Action action, bool enabled = true, bool selected = false,
        Mark glyph = Mark.None, string? disabledReason = null) =>
        Control(box, label, action, enabled, selected, glyph: glyph, disabledReason: disabledReason);

    private void TabButton(Rectangle box, string label, Action action, bool enabled, bool selected,
        string? disabledReason = null) =>
        Control(box, label, action, enabled, selected, ControlStyle.Tab, disabledReason: disabledReason);

    private void Heading(string title, string caption)
    {
        draw.Head(title, 38, 109, TextSizeInside(draw.Display, title, 54, 1030, 58), Ink.Text);
        draw.Rect(40, 168, 52, 2, Ink.Amber);
        DrawTrimmed(caption, 41, 176, 1339, 16, Ink.Dim);
    }

    private void Label(string text, float x, float y, Color? color = null) => draw.Text(text, x, y, 15, color ?? Ink.Dim);

    private string Trim(string text, float width, float size)
    {
        if (draw.Mono.Measure(text, size) <= width) return text;
        var length = Math.Max(1, draw.Mono.Fit(text, size, width - draw.Mono.Measure("…", size)));
        return text[..Math.Min(length, text.Length)] + "…";
    }

    private void Glyph(Banner banner, Vector2 point, float radius, Color color, float stroke = 1)
    {
        switch (banner)
        {
            case Banner.Freehold:
                draw.Line(point + new Vector2(-radius, -radius * .77f), point, color, Math.Max(1.7f * stroke, radius / 4.8f));
                draw.Line(point, point + new Vector2(-radius, radius * .77f), color, Math.Max(1.7f * stroke, radius / 4.8f));
                draw.Line(point + new Vector2(0, -radius * .77f), point + new Vector2(radius, 0), color, Math.Max(1.7f * stroke, radius / 4.8f));
                draw.Line(point + new Vector2(radius, 0), point + new Vector2(0, radius * .77f), color, Math.Max(1.7f * stroke, radius / 4.8f));
                break;
            case Banner.Meridian:
                draw.Line(point + new Vector2(0, -radius), point + new Vector2(0, radius), color, 2 * stroke);
                for (var i = -1; i <= 1; i++)
                    draw.Line(point + new Vector2(-radius, i * radius * .65f), point + new Vector2(radius, i * radius * .65f), color, 2 * stroke);
                break;
            case Banner.Cinder:
                draw.Line(point + new Vector2(-radius, radius), point + new Vector2(0, -radius), color, 2.3f * stroke);
                draw.Line(point + new Vector2(0, -radius), point + new Vector2(radius, radius), color, 2.3f * stroke);
                draw.Line(point + new Vector2(-radius, radius), point + new Vector2(radius, radius), color, 2.3f * stroke);
                break;
            case Banner.Vesper:
                draw.Circle(point, radius, color, 2 * stroke, 24);
                draw.Circle(point, radius * .45f, color, 1.4f * stroke, 12);
                break;
        }
    }
}

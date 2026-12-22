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
        if (!ExpandedCommands)
        {
            DrawQuietHeader();
            return;
        }
        draw.Rect(0, 0, Width, 84, Ink.Background);
        draw.Rect(0, 83, Width, 1, Ink.Line);
        DrawCommandToggle();
        Control(new(CommandToggle.Right + 4, 17, 88, 50), "SETTINGS ESC", OpenSettings, selected: deck == Deck.Settings,
            style: ControlStyle.Tab, shortcut: controllerActive ? PadLabel(Buttons.Start) : null, visible: controllerActive ? "MENU" : "SETTINGS",
            accessibleText: $"Settings · {Shortcut(Bind.Back)}");
        DrawDeckTabs();
        var claims = ribbonClaims;
        var localRelayOffline = campaign.Local.Port is { Owner: Banner.Freehold } localPort &&
            localPort.Has(Facility.Relay) && !campaign.Supplied(campaign.Flagship.Sector);
        var linkAlert = ribbonClaimLossSeconds > 0 || claims == 0 && localRelayOffline;
        var corridorStatus = linkAlert ? localRelayOffline ? "RELAY OFFLINE" : "GROUP SHRANK" : "SUPPLIED GROUP";
        draw.Text(corridorStatus, 975, 22, 13, linkAlert ? Ink.Amber : Ink.Dim);
        draw.Text($"{claims}/{CorridorClaimGoal}", 975, 40, 16, linkAlert ? Ink.Amber : Ink.Text);
        Meter(1010, 48, 70, 4, claims / (float)CorridorClaimGoal, Ink.Amber);
        const int cycleLeft = 1102;
        const int creditLeft = 1231;
        var cycle = $"CYCLE {campaign.State.Tick / Campaign.TicksPerSecond}";
        if (planningPaused && IsPlanningConsole)
        {
            var pausedCycle = $"PAUSED · {cycle}";
            draw.Text(pausedCycle, cycleLeft, 15, RibbonTextSize(pausedCycle, creditLeft - cycleLeft - 7, 12), Ink.Amber);
            Control(new(1100, 34, 123, 31), "RESUME CAMPAIGN", TogglePlanningPause, selected: true,
                style: ControlStyle.Tab, shortcut: controllerActive ? null : Shortcut(Bind.Pause), visible: "RESUME");
        }
        else
        {
            if (CanWaitAtPort && deck != Deck.Cockpit)
            {
                var fast = controllerActive ? lastGamepad.Triggers.Right > .8f : lastKeyboard.IsKeyDown(Keys.RightShift);
                var wait = fast ? "TIME ×4" : $"HOLD {WaitKey} ×4";
                draw.Text(wait, cycleLeft, 17, RibbonTextSize(wait, creditLeft - cycleLeft - 7, 12), fast ? Ink.Amber : Ink.Dim);
            }
            // The cockpit keeps its tactics tab here.
            if (deck != Deck.Cockpit)
                draw.Text(cycle, cycleLeft, 40, RibbonTextSize(cycle, creditLeft - cycleLeft - 7, 14), Ink.Dim);
        }
        DrawRibbonCredits(campaign.Credits, creditLeft, 1336, 28, 21, Ink.Text);
        if (creditDeltaSeconds > 0)
            DrawRibbonCredits(creditDelta, creditLeft, 1336, 54, 14, creditDelta > 0 ? Ink.Mint : Ink.Red, showSign: true);
        Control(new(1346, 12, 66, 60), "F10", () => Navigate(Deck.Help), true, deck == Deck.Help,
            ControlStyle.Tab, visible: "HELP", accessibleText: $"Help · {Shortcut(Bind.Handbook)}");
        DrawCommandAlert();
    }

    private float RibbonTextSize(string text, int width, float preferred) =>
        Math.Min(preferred, preferred * width / Math.Max(1, draw.Body.Measure(text, preferred)));

    private void DrawRibbonCredits(long credits, int left, int right, int y, float size, Color tone, bool showSign = false)
    {
        var label = showSign ? $"{credits:+#,0;-#,0;0} CR" : $"{credits:N0} CR";
        var width = right - left;
        if (draw.Body.Measure(label, 13) > width)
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
        // Larger text grows from the middle of the strip, so it stays level with the button beside it.
        int Level(int size) => (int)MathF.Round(CommandAlertRow.Center.Y + 1 - size * draw.UiScale * .6f);
        var textY = Level(textSize);
        if (homeAlert is { } alert)
        {
            var titleWidth = Math.Clamp((int)MathF.Ceiling(draw.Body.Measure(alert.Heading, textSize)) + 18, 303, 473);
            var homeAction = new Rectangle(61 + titleWidth, CommandAlertRow.Y + 3, (int)(210 * draw.UiScale), CommandAlertRow.Height - 3);
            DrawTrimmed(alert.Heading, 61, textY, titleWidth - 8, textSize, Ink.Red);
            Control(homeAction, alert.Defence is null ? "OPEN HOME IN ATLAS" : "REVIEW HOME DEFENCE", OpenHomeDefence,
                shortcut: "F7", style: ControlStyle.Tab);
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
            draw.Text(stamp, messageStart, Level(13), 13, Ink.Dim);
            var body = messageStart + (int)draw.Body.Measure(stamp, 13) + 12;
            DrawTrimmed(DisplayStatus(NamedRadioText(radio)), body, Level(13), alertRight - body, 13, Ink.Text);
        }
    }

    private string NamedRadioText(Radio radio)
    {
        const string prefix = "Sector ";
        var text = radio.TextOrEmpty();
        if (!text.StartsWith(prefix, StringComparison.Ordinal)) return text;
        var separator = text.IndexOf(' ', prefix.Length);
        if (separator < 0 || !int.TryParse(text.AsSpan(prefix.Length, separator - prefix.Length), out var number) ||
            number <= 0 || number > Catalog.SectorCount)
            return text;
        return campaign.Spec(new(number - 1)).Name + text[separator..];
    }

    private HomeAlert? HomeDefenceAlert()
    {
        if (campaign.At(Catalog.Home).Port is not { } port) return null;
        var name = campaign.Spec(Catalog.Home).Name.ToUpperInvariant();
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

    private void DrawDeck()
    {
        // Decks without the ribbon own the whole canvas.
        var top = deck is Deck.Ending or Deck.Recovery ? 0 : 84;
        draw.Rect(0, top, Width, canvasHeight - top, Ink.Background);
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
        var loss = campaign.Spec(recovery.LostAt).Name;
        var refuge = campaign.Spec(recovery.Refuge).Name;
        Surface(new(359, 235, 722, 458));
        draw.Text("DISTRESS TUG DISPATCHED", 403, 276, 17, Ink.Dim);
        draw.Rect(403, 418, 633, 1, Ink.Line);
        var shipSize = Math.Min(48, 48 * 393 / Math.Max(1, draw.Display.Measure(recovery.LostShip, 48)));
        draw.Head(recovery.LostShip, 402, 311, shipSize, Ink.Text);
        Label("VESSEL LOST", 403, 381, Ink.Red);
        var loaner = campaign.Flagship;
        var center = new Vector2(942, 327);
        DrawShipAssembly(loaner, center, 117, 0, detail: true);
        draw.Center("LOANER · " + Catalog.Ship(loaner.Hull).Name.ToUpperInvariant(), new(942, 383), 13, Ink.Dim);
        Metric(new(403, 432, 296, 60), "LOSS SECTOR", loss, Ink.Text);
        Metric(new(721, 432, 315, 60), "CARGO ABOARD AT LOSS", $"{recovery.CargoAboard:N0} T", Ink.Red);
        draw.Head(refuge, 403, 518, 31, Ink.Text);
        Label(loaner.Docked ? "RECOVERY BERTH" : "RECOVERY SECTOR", 403, 564);
        draw.Right($"BALANCE {campaign.Credits:N0} CR", 1035, 564, 15, Ink.Text);
        Control(new(403, 611, 633, 42), campaign.Flagship.Docked ? "GO TO STATION [ENTER]" : "RETURN TO FLIGHT [ENTER]",
            AcceptRecovery, selected: true, style: ControlStyle.Primary);
    }

    private bool ToastVisible => toastSeconds > 0 && (deck != Deck.Cockpit ||
        !(CombatInterrupt(campaign.Flagship) && lockedGateCuePresented && toast.StartsWith("Lane locked · ", StringComparison.Ordinal)) &&
        !(toastGood && toastTrade && (nearestHostile != null || showHelm)) &&
        !(ClaimCourseInterrupted && toast.StartsWith("Lane clear.", StringComparison.Ordinal)));

    private void DrawToast()
    {
        if (!ToastVisible) return;
        var box = ToastBounds();
        var tint = ToastTint;
        var opacity = reducedMotion ? 1 : Math.Clamp(toastSeconds / .24f, 0, 1);
        // Keep the text and backing readable through the last frame of the notification.
        Fill(box, Instrument);
        Frame(box, toastGood ? Ink.Fade(Ink.Border, opacity) : Ink.Fade(tint, opacity));
        var line = Trim(toast, box.Width - 24, 16);
        draw.Center(line, new(box.Center.X, box.Center.Y - 16 * draw.UiScale * .6f), 16, Ink.Text);
    }

    private Rectangle ToastBounds()
    {
        var width = Math.Clamp((int)MathF.Ceiling(draw.Body.Measure(toast, 16)) + 32, 200, Width - 76);
        return deck == Deck.Cockpit
            ? new((Width - width) / 2, 692 + FlightHudOffset, width, 30)
            : new((Width - width) / 2, canvasHeight - 48, width, 36);
    }

    private void Button(Rectangle box, string label, Action action, bool enabled = true, bool selected = false,
        string? disabledReason = null) =>
        Control(box, label, action, enabled, selected, disabledReason: disabledReason);

    private void Fact(float x, float y, float width, string label, string value, Color? tone = null)
    {
        draw.Text(label, x, y, 15, Ink.Dim);
        draw.Right(Trim(value, width - draw.Body.Measure(label, 15) - 12, 15), x + width, y, 15, tone ?? Ink.Text);
    }

    // Shows a value and moves to the next one when pressed.
    private void Cycler(Rectangle box, string label, Action action, bool enabled = true, bool selected = false,
        string? disabledReason = null) =>
        Control(box, label, action, enabled, selected, ControlStyle.Cycle, disabledReason: disabledReason);

    private void TabButton(Rectangle box, string label, Action action, bool enabled, bool selected,
        string? disabledReason = null) =>
        Control(box, label, action, enabled, selected, ControlStyle.Tab, disabledReason: disabledReason);

    private void Heading(string title, string caption, int captionWidth = 1339)
    {
        draw.Head(title, 38, 120, TextSizeInside(draw.Display, title, 38, 1030, 51), Ink.Text);
        DrawTrimmed(caption, 38, 172, captionWidth, 16, Ink.Dim);
    }

    private void Label(string text, float x, float y, Color? color = null) => draw.Text(text, x, y, 15, color ?? Ink.Dim);

    private string Trim(string text, float width, float size)
    {
        if (draw.Body.Measure(text, size) <= width) return text;
        var length = Math.Max(1, draw.Body.Fit(text, size, width - draw.Body.Measure("…", size)));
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

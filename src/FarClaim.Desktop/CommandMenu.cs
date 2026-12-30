using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool commandMenuOpen;
    private Rectangle CommandToggle => new(26, 17, (controllerActive ? 140 : 96) + (settings.UiScalePercent - 100), 50);
    private bool ExpandedCommands => commandMenuOpen || campaign.State.TacticalPaused || fleetOutlinerExpanded ||
        flightTacticsExpanded && deck == Deck.Cockpit;

    private void ToggleCommands()
    {
        var wasOpen = ExpandedCommands;
        flightTacticsExpanded = fleetOutlinerExpanded = false;
        commandMenuOpen = !wasOpen;
        radialPinned = false;
    }

    private void DrawCommandToggle()
    {
        var open = ExpandedCommands;
        var box = CommandToggle;
        void Select()
        {
            var paused = campaign.State.TacticalPaused;
            ToggleCommands();
            if (paused) Apply(new SetTacticalPause(false));
        }
        Control(box, "COMMAND MENU", Select, selected: open, style: ControlStyle.Tab, visible: campaign.State.TacticalPaused ? "RESUME" : open ? "CLOSE" : "COMMAND",
            accessibleText: campaign.State.TacticalPaused ? "Resume tactics and close commands" : open ? "Close command menu" : "Open decks, settings and fleet commands");
    }

    // The closed strip retains destination shortcuts and time-critical alerts. All input
    // paths use the same controls as the expanded strip, including accessibility actions.
    private void DrawQuietHeader()
    {
        var ship = campaign.Flagship;
        var sector = campaign.Spec(ship.Sector);
        var cockpit = deck == Deck.Cockpit;
        var linkAlert = ribbonClaimLossSeconds > 0 || ribbonClaims == 0 &&
            campaign.Local.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Relay) && !campaign.Supplied(ship.Sector);
        if (!cockpit)
        {
            draw.Rect(0, 0, Width, 84, Ink.Background);
            draw.Rect(0, 83, Width, 1, Ink.Line);
        }
        if (controllerActive && CanOpenDestinations)
            Control(CommandToggle, "COMMAND MENU", () => SetControllerPanel(destinations: true),
                visible: "COMMAND", shortcut: PadLabel(Buttons.RightStick), style: ControlStyle.Tab,
                accessibleText: "Command. Choose a destination.");
        else DrawCommandToggle();
        if (cockpit)
        {
            if (controllerActive && !linkAlert)
            {
                var help = cockpitPointerActive
                    ? $"{PadLabel(Buttons.A)} select    {PadLabel(Buttons.B)} fly"
                    : $"Tap {PadLabel(Buttons.Back)} atlas · Hold {PadLabel(Buttons.Back)} command · Hold {FlightKey(Buttons.Y)} tools";
                DrawTrimmed(help, 493, 32, 446, 17, Ink.Text);
            }
            var atlas = new Rectangle(CommandToggle.Right + 12, 17, 268, 50);
            Control(atlas, "ATLAS TAB", () => Navigate(Deck.Atlas), style: ControlStyle.Tab,
                visible: sector.Name, shortcut: controllerActive ? null : Shortcut(Bind.Atlas),
                accessibleText: $"Atlas · {sector.Name}");
        }
        else
        {
            if (controllerActive && !linkAlert)
            {
                PadIcon(PadLabel(Buttons.B), 212, 31);
                Label("BACK", 248, 34, Ink.Text);
            }
            DrawDeckTabs();
        }
        if (planningPaused && IsPlanningConsole)
        {
            Control(new(961, 19, 160, 45), "RESUME CAMPAIGN", TogglePlanningPause, shortcut: Shortcut(Bind.Pause), visible: "RESUME");
            DrawTrimmed($"CYCLE {campaign.State.Tick / Campaign.TicksPerSecond}", 1138, 34, 92, 14, Ink.Dim);
        }
        else if (CanWaitAtPort)
        {
            var fast = controllerActive ? lastGamepad.Triggers.Right > .8f : lastKeyboard.IsKeyDown(Keys.RightShift);
            DrawTrimmed(fast ? "TIME ×4" : $"HOLD {WaitKey} ×4", 1006, 34, 196, 15, fast ? Ink.Amber : Ink.Dim);
        }

        else if (controllerActive && !cockpit)
        {
            PadIcon("LS", 993, 30);
            Label("POINT", 1029, 34, Ink.Text);
            PadIcon(PadLabel(Buttons.A), 1103, 30);
            Label("SELECT", 1136, 34, Ink.Text);
        }

        if (!cockpit || creditDeltaSeconds > 0)
        {
            var left = cockpit ? 955 : 1230;
            var right = cockpit ? 1166 : 1402;
            if (cockpit)
            {
                var plate = (int)MathF.Ceiling(MathF.Max(draw.Body.Measure($"{campaign.Credits:N0} CR", 21),
                    draw.Body.Measure($"{creditDelta:+#,0;-#,0;0} CR", 14))) + 24;
                plate = Math.Min(plate, right - left + 24);
                Fill(new(right + 12 - plate, 12, plate, 58), Instrument);
            }
            DrawRibbonCredits(campaign.Credits, left, right, creditDeltaSeconds > 0 ? 18 : 28, 21, Ink.Text);
            if (creditDeltaSeconds > 0)
                DrawRibbonCredits(creditDelta, left, right, 46, 14, creditDelta > 0 ? Ink.Mint : Ink.Red, showSign: true);
        }
        if (linkAlert)
        {
            var left = cockpit ? 640 : 193;
            if (cockpit) Fill(new(left, 22, 130, 39), Instrument);
            DrawTrimmed(ribbonClaims == 0 ? "RELAY OFFLINE" : "GROUP SHRANK", left + 6, 34, 118, 14, Ink.Amber);
        }
        DrawCommandAlert();
    }

    // Both header states place the decks in the same slots, so opening the menu never moves them.
    private void DrawDeckTabs()
    {
        var x = 330;
        foreach (var item in CommandTabs)
        {
            var reason = DeckLock(item.Deck);
            var box = new Rectangle(x, 12, item.Width, 60);
            var label = $"{item.Label} {item.Key}";
            Control(box, label, () => SwitchDeck(item.Deck), reason is null, deck == item.Deck, ControlStyle.Tab,
                shortcut: controllerActive && deck != Deck.Cockpit && item.Deck == Deck.Atlas ? PadLabel(Buttons.Back) : null,
                visible: item.Label, disabledReason: reason, accessibleText: $"{item.Label} · {Shortcut(item.Binding)}");
            var signal = DeckSignal(item.Deck);
            if (item.Deck == Deck.Charter && charterPulseLeft > 0 && settings.OnboardingEnabled && reason is null) signal = Ink.Amber;
            if (signal.A != 0) Dot(new(box.Center.X + draw.Display.Measure(item.Label, 20) / 2 + 9, box.Center.Y), 3.5f, signal);
            x += item.Width + 8;
        }
    }

    private string? DeckLock(Deck target) => target switch
    {
        Deck.Fleet => FleetLockReason,
        Deck.Charter => CharterLockReason,
        _ => null
    };

    private Color DeckSignal(Deck target) => target switch
    {
        Deck.Charter when (campaign.State.Progress.Earned & ~campaign.State.Progress.Settled) != 0 => Ink.Amber,
        Deck.Fleet when campaign.State.Ships.Any(s => s.Banner == Banner.Freehold && s.Alive && FleetAlert(s)) => Ink.Red,
        Deck.Station when campaign.Flagship.Docked => Cyan,
        _ => Color.Transparent
    };

    private void SwitchDeck(Deck target)
    {
        commandMenuOpen = false;
        if (target == Deck.Station) OpenLocalStation();
        else Navigate(target);
    }
}

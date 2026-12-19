using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool commandMenuOpen;
    private static readonly Rectangle CommandToggle = new(27, 16, 165, 50);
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
        CutFill(box, 12, Instrument);
        void Select()
        {
            var paused = campaign.State.TacticalPaused;
            ToggleCommands();
            if (paused) Apply(new SetTacticalPause(false));
        }
        Control(box, "COMMAND MENU", Select, selected: open, style: ControlStyle.Tab,
            glyph: Mark.Menu, visible: campaign.State.TacticalPaused ? "RESUME" : open ? "CLOSE" : "COMMAND",
            accessibleText: campaign.State.TacticalPaused ? "Resume tactics and close commands" : open ? "Close command menu" : "Open decks, settings and fleet commands");
    }

    // The closed strip retains destination shortcuts and time-critical alerts. All input
    // paths use the same controls as the expanded strip, including accessibility actions.
    private void DrawQuietHeader()
    {
        var ship = campaign.Flagship;
        var sector = Catalog.Sector(ship.Sector);
        var cockpit = deck == Deck.Cockpit;
        if (!cockpit)
        {
            draw.Rect(0, 0, Width, 84, Ink.Background);
            draw.Rect(0, 83, Width, 1, Ink.Line);
        }
        DrawCommandToggle();
        if (cockpit)
        {
            var atlas = new Rectangle(201, 16, 268, 50);
            CutFill(atlas, 12, Instrument);
            Control(atlas, "ATLAS TAB", () => Navigate(Deck.Atlas), style: ControlStyle.Tab, glyph: Mark.Atlas,
                visible: sector.Name, shortcut: controllerActive ? PadLabel(Buttons.Back) : Shortcut(Bind.Atlas),
                accessibleText: $"Atlas · {sector.Name}");
        }
        else
        {
            var x = 330;
            foreach (var item in CommandTabs)
            {
                var reason = DeckLock(item.Deck);
                var box = new Rectangle(x, 12, item.Width, 60);
                var label = $"{item.Label} {item.Key}";
                var keyed = HasKeyboardFocus(box, label);
                var hover = (!controllerActive || menuPointer != null) && box.Contains(cursor.ToPoint());
                var selected = deck == item.Deck;
                var tone = selected || hover || keyed ? Ink.Amber : Ink.Dim;
                if (selected || hover || keyed)
                {
                    CutFill(box, 14, Ink.Inset);
                    CutOutline(box, 14, keyed ? Ink.Text : tone, 2);
                }
                var at = box.Center.ToVector2();
                DrawMark(item.Icon, at - new Vector2(0, 10), 11, tone);
                var text = hover || keyed ? controllerActive ? PadLabel(Buttons.A) : Shortcut(item.Binding) : item.Label;
                draw.Center(text, at + new Vector2(0, 8), 14, tone);
                var signal = DeckSignal(item.Deck);
                if (signal.A != 0) draw.Circle(at + new Vector2(22, -16), 4, signal, 4);
                nextHotspots.Add(new(box, label, () => SwitchDeck(item.Deck), reason == null,
                    DisabledReason: reason, AccessibleText: $"{item.Label} · {Shortcut(item.Binding)}"));
                if (reason != null && (hover || keyed)) disabledHint = (box, reason);
                x += item.Width + 8;
            }
        }
        if (planningPaused && IsPlanningConsole)
        {
            Control(new(961, 19, 160, 45), "RESUME CAMPAIGN", TogglePlanningPause,
                glyph: Mark.Standby, shortcut: Shortcut(Bind.Pause), visible: "RESUME");
            draw.Text($"CYC {campaign.State.Tick / Campaign.TicksPerSecond:0000}", 1138, 34, 14, Ink.Dim);
        }
        else if (CanWaitAtPort)
        {
            var fast = controllerActive ? lastGamepad.Triggers.Right > .8f : lastKeyboard.IsKeyDown(Keys.RightShift);
            DrawTrimmed(fast ? "TIME ×4" : $"HOLD {WaitKey} ×4", 1006, 34, 196, 15, fast ? Ink.Amber : Ink.Dim);
        }

        if (!cockpit || creditDeltaSeconds > 0)
        {
            var left = cockpit ? 955 : 1230;
            var right = cockpit ? 1166 : 1402;
            if (cockpit) CutFill(new(left - 8, 12, right - left + 16, 64), 9, Instrument);
            DrawRibbonCredits(campaign.Credits, left, right, creditDeltaSeconds > 0 ? 15 : 27, 24, Ink.Text);
            if (creditDeltaSeconds > 0)
                DrawRibbonCredits(creditDelta, left, right, 46, 15, creditDelta > 0 ? Ink.Mint : Ink.Red, showSign: true);
        }
        if (ribbonClaimLossSeconds > 0 || ribbonClaims == 0 &&
            campaign.Local.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Relay) && !campaign.Supplied(ship.Sector))
        {
            var left = cockpit ? 640 : 193;
            CutFill(new(left, 22, 130, 39), 6, Instrument);
            DrawTrimmed(ribbonClaims == 0 ? "RELAY OFFLINE" : "GROUP SHRANK", left + 6, 34, 118, 14, Ink.Amber);
        }
        DrawCommandAlert();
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

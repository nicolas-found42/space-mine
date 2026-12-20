using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool CanOpenDestinations => deck is Deck.Atlas or Deck.Command or Deck.Fleet or Deck.Station or Deck.Charter &&
        !ExpandedCommands && !whatsNewOpen && naming == null && practice == null;
    private bool destinationsOpen;
    private sealed record FitReview(Ship Ship, Module Part, bool TradeIn);
    private FitReview? fitReview;
    private bool ControllerPanelOpen => destinationsOpen || fitReview != null;

    // Panels own the entire canvas, even over a split Atlas or a zoomed station.
    // Drop the previous hit list immediately, before another update can use it.
    private void SetControllerPanel(bool destinations = false, FitReview? review = null)
    {
        destinationsOpen = destinations;
        fitReview = review;
        cockpitPointerHold = 0;
        cockpitPointerActive = false;
        menuPointer = null;
        focus = -1;
        controllerDirection = Point.Zero;
        hotspots.Clear();
        FitViewport();
        if (ControllerPanelOpen && controllerActive)
        {
            // Start beside the text on Field guide or Keep current.
            var initial = destinations ? new Vector2(829, 489) : new Vector2(569, 678);
            MapPointBetween(initial, new(0, 0, Width, Height), viewport, out var start);
            menuPointer = start;
            TryMapPointer(menuPointer.Value, out cursor);
        }
    }

    private void ReadControllerPanel(GamePadState pad, GamePadState previous, double elapsed,
        KeyboardState keyboard, MouseState mouse, bool onCanvas)
    {
        bool Press(Keys key) => keyboard.IsKeyDown(key) && lastKeyboard.IsKeyUp(key);
        if (GamepadPressed(pad, previous, Buttons.B) || destinationsOpen && GamepadPressed(pad, previous, Buttons.RightStick) ||
            Press(Keys.Escape) || Press(bindings.Get(Bind.Back)))
        {
            SetControllerPanel();
            return;
        }
        if (destinationsOpen && GamepadPressed(pad, previous, Buttons.X))
        {
            OpenControllerLayout();
            return;
        }
        if (ReadMenuPointer(pad, previous, elapsed)) return;
        if (onCanvas && mouse.LeftButton == ButtonState.Pressed && lastMouse.LeftButton == ButtonState.Released)
        {
            ActivateAt(cursor);
            return;
        }
        var direction = RepeatControllerDirection(pad, elapsed);
        if (direction.Y != 0 || Press(Keys.Up) || Press(Keys.Down))
            MoveFocusVertically(direction.Y != 0 ? direction.Y : Press(Keys.Down) ? 1 : -1);
        else if (direction.X != 0 || Press(Keys.Left) || Press(Keys.Right))
            MoveFocusAcross(direction.X != 0 ? direction.X : Press(Keys.Right) ? 1 : -1);
        else if (GamepadPressed(pad, previous, Buttons.A) || Press(Keys.Enter) || Press(bindings.Get(Bind.Activate)))
            ActivateFocused();
    }

    private void DrawControllerPanel()
    {
        draw.Rect(0, 0, Width, Height, Ink.Alpha(Ink.Background, 194));
        Surface(new(96, 68, 1248, 764), Cyan);
        Section(fitReview == null ? "COMMAND   /   PAUSED" : "STATION   /   FITTINGS   /   PAUSED", 155, 119, Cyan, Mark.Menu);
        DrawRibbonCredits(campaign.Credits, 977, 1282, 115, 24, Ink.Text);
        if (fitReview is { } review) DrawFitReview(review);
        else DrawDestinations();
        draw.Rect(154, 737, 1132, 1, Ink.Border);
        if (controllerActive)
        {
            void Hint(int x, string key, string text)
            {
                PadIcon(key, x, 766);
                DrawTrimmed(text, x + 41, 767, 223, 18, Ink.Text);
            }
            Hint(156, "LS", "Move cursor");
            Hint(451, "DPAD", "Move focus");
            Hint(749, PadLabel(Buttons.A), "Select");
            Hint(1041, PadLabel(Buttons.B), "Go back");
        }
        else Label("Arrow keys to move   ·   Enter to select   ·   Esc to go back", 155, 768, Ink.Text);
    }

    private void OpenControllerLayout()
    {
        SetControllerPanel();
        handbookPage = HandbookPage.Controller;
        Navigate(Deck.Help);
    }

    private void DrawDestinations()
    {
        draw.Head("Where do you want to go?", 151, 154, 47, Ink.Text);
        var ship = campaign.Flagship;
        DrawTrimmed($"{ship.Name}   /   {campaign.Spec(ship.Sector).Name}   /   {(ship.Docked ? "Docked" : "In flight")}   /   {ship.Cargo.Total} of {ship.Capacity} t aboard",
            156, 219, 1120, 18, Ink.Dim);

        void Tile(int index, string title, string detail, Mark icon, Action open, string? locked = null)
        {
            var box = new Rectangle(154 + index % 3 * 382, 271 + index / 3 * 151, 366, 135);
            var label = $"GO TO {title.ToUpperInvariant()}";
            var hot = HasKeyboardFocus(box, label) || (!controllerActive || menuPointer != null) && box.Contains(cursor.ToPoint());
            nextHotspots.Add(new(box, label, () => { SetControllerPanel(); open(); }, locked == null,
                DisabledReason: locked, AccessibleText: $"{title}. {detail}"));
            draw.Rect(box.X, box.Y, box.Width, box.Height,
                hot ? Ink.Mix(Ink.Raised, Cyan, .16f) : locked == null ? Ink.Raised : Ink.Inset);
            if (hot)
            {
                draw.AaRect(box.X, box.Y, box.Width, box.Height, Ink.Amber, 2);
                if (locked != null) disabledHint = (box, locked);
                else PadIcon(PadLabel(Buttons.A), box.Right - 45, box.Y + 30);
            }
            var accent = locked != null ? Ink.Dim : hot ? Ink.Amber : Cyan;
            draw.Rect(box.Left, box.Top, 4, box.Height, accent);
            DrawMark(locked != null ? Mark.Lock : icon, new(box.X + 39, box.Y + 44), 16, accent);
            draw.Head(title, box.X + 74, box.Y + 22, TextSizeInside(draw.Display, title, 33, 232, 43), Ink.Text);
            DrawTrimmed(detail, box.X + 23, box.Y + 85, 322, 17, hot ? Ink.Text : Ink.Dim);
        }
        Tile(0, "Pilot", "Fly your ship", Mark.Pilot, () => Navigate(Deck.Cockpit));
        Tile(1, "Atlas", "Plan a route", Mark.Atlas, () => Navigate(Deck.Atlas));
        Tile(2, "Station", "Trade and change parts", Mark.Station, OpenLocalStation);
        Tile(3, "Mining", "Manage tools and cargo", Mark.Mine, OpenMiningOperations);
        Tile(4, "Field guide", "See your next task", Mark.Radio, () => OpenTraining());
        Tile(5, "Fleet", "Assign ships and crew", Mark.Fleet, () => Navigate(Deck.Fleet), FleetLockReason);
        Tile(6, "Charters", "Find work and rewards", Mark.Charter, () => Navigate(Deck.Charter), CharterLockReason);
        if (deck != Deck.Cockpit)
            Tile(7, "More commands", "Expand the command bar", Mark.Menu, ToggleCommands);
        else Tile(7, "Cockpit cursor", "Point at flight controls", Mark.Scanner, () =>
        {
            Navigate(Deck.Cockpit);
            cockpitPointerActive = true;
            menuPointer = viewport.Center.ToVector2();
        });
        Tile(8, "Settings", "Controls, audio and display", Mark.Menu, OpenSettings);
        if (controllerActive)
            Control(new(1030, 160, 254, 48), "BUTTON LAYOUT", OpenControllerLayout,
                glyph: Mark.Menu, shortcut: PadLabel(Buttons.X), visible: "Button layout");
    }

    private void DrawFitReview(FitReview review)
    {
        var (ship, part, tradeIn) = review;
        var offer = campaign.QuoteRefit(ship, part);
        var plan = offer.Plan;
        var exchange = new InstallDesign(ship.Sector, ship.Hull, plan, [ship.Id]);
        var quote = tradeIn ? campaign.QuoteDesign(exchange) : default;
        var cost = tradeIn ? quote.NetCost : offer.NetCost;
        var reason = tradeIn ? quote.Blocker : offer.Blocker;
        var spec = Catalog.Part(part);
        var old = ship.Fit.At(spec.Slot);
        var before = Campaign.DescribeFlight(ship.Hull, ship.Fit, ship.Payload);
        var after = Campaign.DescribeFlight(ship.Hull, plan, ship.Payload);
        var title = $"Fit {spec.Name}?";
        draw.Head(title, 151, 158, TextSizeInside(draw.Display, title, 49, 1120, 61), Ink.Text);
        DrawTrimmed($"{ship.Name}   /   {spec.Effect}", 155, 231, 1120, 20, Cyan);
        Section("WHAT CHANGES", 155, 299, Ink.Dim, Mark.Drive);
        Section("NOW", 618, 299, Ink.Dim, Mark.Pilot);
        Section("AFTER INSTALL", 954, 299, Ink.Amber, Mark.Check);
        void Row(int y, string name, string from, string to)
        {
            draw.Rect(155, y - 9, 1128, 1, Ink.Line);
            DrawTrimmed(name, 156, y, 440, 19, Ink.Text);
            DrawTrimmed(from, 619, y, 310, 19, Ink.Dim);
            DrawTrimmed(to, 955, y, 327, 19, from == to ? Ink.Dim : Ink.Amber);
        }
        Row(346, spec.Slot.ToString(), old is { } previous ? Catalog.Part(previous).Name : "Empty", spec.Name);
        Row(395, "Power used / available", $"{Catalog.Draw(ship.Fit)} / {Catalog.Part(ship.Fit.Core).Rating}", $"{Catalog.Draw(plan)} / {Catalog.Part(plan.Core).Rating}");
        if (spec.Slot == Slot.Drive)
            Row(444, "Acceleration", $"{before.ColdAcceleration:0.#} u/s^2", $"{after.ColdAcceleration:0.#} u/s^2");
        else if (spec.Slot == Slot.Hold)
            Row(444, "Cargo capacity", $"{ship.Capacity} t", $"{Catalog.Ship(ship.Hull).EffectiveCargoCapacity(spec)} t");
        else
            Row(444, $"{spec.Slot} rating", old is { } fitted ? $"{Catalog.Part(fitted).Rating}" : "—", $"{spec.Rating}");
        Row(493, "Heat at full thrust", $"{before.ThrustHeatPerSecond:+0.#;-0.#;0}%/s", $"{after.ThrustHeatPerSecond:+0.#;-0.#;0}%/s");
        Row(542, "Credits", $"{campaign.Credits:N0} cr", $"{(long)campaign.Credits - cost:N0} cr");
        var note = tradeIn ? "Full trade-in" : offer.FromSpares ? "From yard spares" :
            offer.ToSpares ? "Old part goes to yard spares" : old == null ? "New part" : "Market trade-in";
        DrawTrimmed(reason ?? $"{note}   ·   {(cost < 0 ? "Refund" : "Cost")} {Math.Abs((long)cost):N0} cr", 155, 592, 1126, 19, reason == null ? Ink.Text : Ink.Red);
        Control(new(155, 647, 497, 62), "KEEP CURRENT", () => SetControllerPanel(), glyph: Mark.Pilot);
        Control(new(676, 647, 609, 62), "INSTALL PART", () =>
        {
            SetControllerPanel();
            if (tradeIn) Apply(exchange);
            else Apply(new Equip(ship.Id, part));
        }, reason == null, glyph: Mark.Check, disabledReason: reason,
            accessibleText: $"Install {spec.Name} on {ship.Name}. Balance {(long)campaign.Credits - cost:N0} credits.");
    }
}

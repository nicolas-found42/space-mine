using FarClaim.Core;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly (string Heading, (string[] Keys, string Text)[] Rows)[] Handbook =
    [
        ("FLIGHT", [
            ([Bind.Thrust, Bind.ThrustAlt], "Thrust · release to coast"), ([Bind.TurnLeft, Bind.TurnRight, Bind.TurnLeftAlt, Bind.TurnRightAlt], "Rotate the hull"),
            ([Bind.Brake, Bind.BrakeAlt, Bind.BrakeArrow], "Brake and settle for docking"),
            (["MOUSE"], "Move the pointer over flight to aim"),
            ([Bind.CursorAim], "Hold to aim with cursor when steering is off"),
            ([Bind.FlightAssist], "Cycle flight assist (coast / free / course)"),
            ([Bind.Dock, Bind.Power], "Dock or release / cycle power")]),
        ("MINING & COMBAT", [
            ([Bind.Scan, Bind.Skim], "Survey / force skim fuel ice"), ([Bind.Cut, "LMB"], "Bulk cuts rock or skims vapor"),
            ([Bind.Fire, "RMB"], "Fire on hostile craft"),
            ([Bind.Precision, Bind.Strip], "Precision trace / strip cut with loss"),
            ([Bind.Pulse, Bind.Brake], "Core pulse · hold both to steady"), (["MMB HOLD"], "Open quick-cut radial mode wheel"),
            ([Bind.Tender, Bind.Cutter, Bind.Plant], "Tender / drone cut / operate fitted plant")]),
        ("NAVIGATION & COMMAND", [
            ([Bind.Gate, Bind.Jump], "Lock gate / jump in range"), (["WHEEL", Bind.Atlas], "Zoom / open sector atlas"),
            ([Bind.Pause], "Pause in Atlas / resume"),
            ([Bind.Operations], "Mining / fuel ice conversion"),
            ([Bind.Pilot, Bind.Fleet, Bind.Charters, Bind.Station], "Pilot / fleet / charters / station"),
            ([Bind.Save, Bind.Restore, Bind.Handbook], "Save / restore / handbook"),
            ([Bind.Back], "Settings · back to previous deck"), ([Bind.Activate], "Activate focused control")])
    ];

    private bool advancedHelm;
    private static readonly (string Heading, (string[] Keys, string Text)[] Rows)[] HelmHandbook =
    [
        ("MANEUVERING", [
            ([Bind.Reverse, Bind.StrafeLeft, Bind.StrafeRight], "Reverse / slide left or right"),
            ([Bind.FlightAssist], "Coast / free drift / trim slip"),
            ([Bind.Boost, Bind.Travel], "Burst on shields / hold for travel"),
            ([Bind.Retro], "Hold to turn and stop"),
            ([Bind.Drift, Bind.Dash], "Hold to kill the drive / dash sideways"),
            ([Bind.Vent], "Vent heat · shields and guns drop for 1.5 s"),
            ([Bind.Scan, Bind.Brake], "Read current / brake against it")]),
        ("FLIGHT COMPUTER", [
            ([Bind.HelpGuide], "Open / release tracking"),
            ([Bind.TrackBerth, Bind.TrackGate, Bind.TrackSeam], "Berth / gate / seam"),
            ([Bind.TrackIce, Bind.TrackWing, Bind.TrackCargo], "Surveyed ice / ally / cargo"),
            ([Bind.MatchVelocity, Bind.Approach, Bind.HoldStation], "Match velocity / approach / hold"),
            ([Bind.Orbit, Bind.RangeIn, Bind.RangeOut], "Orbit or reverse / trim radius"),
            ([Bind.Thrust, Bind.TurnLeft, Bind.TurnRight], "Steer to take over")]),
        ("FLIGHT PLAN & CONVOY", [
            ([Bind.AtlasWaypoint, Bind.AtlasPlot], "Atlas · add stop / plot course"),
            ([Bind.TrackGate, Bind.Approach, Bind.Jump], "Track gate, approach, jump"),
            ([Bind.TrackBerth, Bind.Approach, Bind.Dock], "Approach and dock"),
            ([Bind.TrackIce, Bind.Approach, Bind.Skim], "Track ice and skim"),
            ([Bind.Formation, Bind.Spacing], "Formation / spacing"),
            (["SHIFT", Bind.Jump], "Jump all escorts"),
            (["CTRL", Bind.Jump], "Jump ready escorts")])
    ];

    private static readonly (string Heading, (string[] Keys, string Text)[] Rows)[] PhysicsHandbook =
    [
        ("MOMENTUM & ASSIST", [
            ([Bind.Brake], "Heavier ships take longer to stop. Check the brake distance before docking."),
            ([Bind.Reverse, Bind.Retro], "Reverse thrust / turn and brake"),
            ([Bind.Drift], "Cut the drive and turn while drifting."),
            ([Bind.FlightAssist], "Coast slows you gradually. Free preserves drift. Course trims sideways slip.")]),
        ("HEAT & PREDICTION", [
            ([Bind.Fire], "Sustained fire builds heat. Output falls above 80% heat."),
            ([Bind.Boost], "Boost spends shield charge for extra thrust and builds heat."),
            ([Bind.Vent], "Venting drops shields and disables guns for 1.5 seconds."),
            ([Bind.Brake], "Compare stopping distance with the drift warning before an impact.")]),
        ("HELM COMPUTER", [
            ([Bind.HelpGuide], "Open the flight computer."),
            ([Bind.TrackBerth, Bind.TrackGate, Bind.TrackSeam], "Track a berth, gate or seam."),
            ([Bind.TrackIce, Bind.TrackWing, Bind.TrackCargo], "Track ice, a wing ally or cargo."),
            ([Bind.MatchVelocity, Bind.Approach, Bind.HoldStation], "Match velocity, approach or hold."),
            ([Bind.Orbit, Bind.RangeIn, Bind.RangeOut], "Orbit, tighten or widen the radius."),
            ([Bind.Thrust, Bind.TurnLeft, Bind.TurnRight], "Steer manually to take over.")])
    ];

    private enum HandbookPage { Controls, Checkout, Controller, Physics, FirstOrder, WhatsNew }
    private HandbookPage handbookPage;
    private int handbookGroup;

    private (string Heading, (string[] Keys, string Text)[] Rows)[] ControllerHandbook =>
    [
        ("FLY THE SHIP", [
            ([bindings.SwapFlightSticks ? "RS" : "LS", bindings.SwapFlightSticks ? "LS" : "RS"], settings.ShipRelativeMovement ? "Thrust and strafe / aim and turn" : "Steer and move / aim guns within their arc"),
            ([FlightKey(Buttons.LeftShoulder), FlightKey(Buttons.RightShoulder)], "Brake / shield boost"),
            ([FlightKey(Buttons.LeftStick), FlightKey(Buttons.RightStick)], "Spool travel / turn and stop"),
            ([FlightKey(Buttons.A), FlightKey(Buttons.B)], "Berth / jump through the locked gate"),
            ([FlightKey(Buttons.DPadUp), FlightKey(Buttons.DPadDown)], "Lock nearest gate / cycle flight assist")]),
        ("CUT & NAVIGATE", [
            ([FlightKey(Buttons.X)], "Survey an aimed rock"),
            ([FlightKey(Buttons.LeftTrigger), FlightKey(Buttons.RightTrigger)], "Use the selected tool / fire gun"),
            ([FlightKey(Buttons.DPadLeft), FlightKey(Buttons.DPadRight)], "Cycle mining mode"),
            ([FlightKey(Buttons.LeftTrigger), FlightKey(Buttons.LeftShoulder)], "Pulse mode · hold both to steady"),
            ([FlightKey(Buttons.Y), PadLabel(Buttons.Back)], "Mining operations / Atlas"),
            ([PadLabel(Buttons.Start)], "Open or close Settings")]),
        ("OPERATE A DECK", [
            (["DPAD", "LS"], "Step through controls / point the cursor"),
            ([PadLabel(Buttons.Back)], "Hold for the cockpit cursor. Tap for Atlas."),
            ([PadLabel(Buttons.A), PadLabel(Buttons.B)], "Activate / go back"),
            ([PadLabel(Buttons.LeftShoulder), PadLabel(Buttons.RightShoulder)], "Workspace / focus primary action"),
            (["LEFT", "RIGHT"], "Adjust a focused mixer slider"),
            ([PadLabel(Buttons.X), PadLabel(Buttons.Y)], "Naming · add chosen letter / erase")])
    ];

    private string Shortcut(string action) => InputBindings.KeyLabel(bindings.Get(action));

    private void DrawHelp()
    {
        var hint = controllerActive ? ControllerDeckHint :
            $"Campaign paused. {Shortcut(Bind.Back)} returns to flight · {Shortcut(Bind.HelpGuide)} switches flight guides.";
        Heading("Pilot handbook", hint);
        Control(new(38, 210, 260, 37), "CONTROL GUIDE", () => handbookPage = HandbookPage.Controls,
            selected: handbookPage == HandbookPage.Controls, glyph: Mark.Pilot, visible: "FLIGHT CONTROLS");
        Control(new(314, 210, 260, 37), "CHECKOUT GUIDE", () => handbookPage = HandbookPage.Checkout,
            selected: handbookPage == HandbookPage.Checkout, glyph: Mark.Check, visible: "WAKE CHECK-OUT");
        Control(new(590, 210, 260, 37), "CONTROLLER GUIDE", () => handbookPage = HandbookPage.Controller,
            selected: handbookPage == HandbookPage.Controller, glyph: Mark.Menu, visible: "CONTROLLER");
        Control(new(866, 210, 260, 37), "PHYSICS GUIDE", () => handbookPage = HandbookPage.Physics,
            selected: handbookPage == HandbookPage.Physics, glyph: Mark.Drive, visible: "SHIP PHYSICS");
        if (handbookPage == HandbookPage.Controls)
            Control(new(1142, 210, 260, 37), "TOGGLE FLIGHT GUIDE", ToggleFlightGuide,
                style: ControlStyle.Primary, glyph: Mark.Pilot, shortcut: controllerActive ? null : Shortcut(Bind.HelpGuide),
                visible: advancedHelm ? "BASIC FLIGHT" : "ADVANCED FLIGHT");

        if (handbookPage is HandbookPage.Checkout or HandbookPage.FirstOrder)
            Control(new(1142, 210, 260, 37), "FIRST ORDER GUIDE", () => handbookPage = HandbookPage.FirstOrder,
                selected: handbookPage == HandbookPage.FirstOrder, glyph: Mark.Fleet, visible: "OUTFIT & FIRST ORDER");
        Control(new(1180, 118, 222, 40), "WHAT'S NEW GUIDE", () => handbookPage = HandbookPage.WhatsNew,
            selected: handbookPage == HandbookPage.WhatsNew, glyph: Mark.Charter, visible: "WHAT'S NEW");
        if (handbookPage == HandbookPage.WhatsNew)
        {
            DrawWhatsNewPage();
            return;
        }
        if (handbookPage == HandbookPage.FirstOrder)
        {
            DrawFirstOrderGuide();
            return;
        }
        if (handbookPage == HandbookPage.Checkout)
        {
            DrawCheckoutGuide();
            return;
        }
        var sections = handbookPage switch
        {
            HandbookPage.Controller => ControllerHandbook,
            HandbookPage.Physics => PhysicsHandbook,
            _ => advancedHelm ? HelmHandbook : Handbook
        };
        if (CompactWorkspace)
        {
            for (var index = 0; index < sections.Length; index++)
            {
                var group = index;
                Control(new(38 + index * 456, 258, 452, 40), $"HANDBOOK SECTION {index + 1}",
                    () => handbookGroup = group, selected: handbookGroup == index, visible: sections[index].Heading);
            }
            var area = new Rectangle(38, 309, 1364, canvasHeight - 367);
            Surface(area, Cyan);
            DrawHandbookGroup(sections[handbookGroup], area.X + 22, area.Y + 10, area.Width - 44, spacious: true);
            return;
        }
        for (var index = 0; index < sections.Length; index++)
        {
            var box = new Rectangle(38 + 456 * index, 260, 452, (WideHandbook ? 645 : 838) - 260);
            Surface(box, Cyan);
            DrawHandbookGroup(sections[index], box.X + 17, box.Y + 16, box.Width - 34);
        }
    }

    private void ToggleFlightGuide()
    {
        handbookPage = HandbookPage.Controls;
        advancedHelm = !advancedHelm;
    }

    private void DrawHandbookGroup((string Heading, (string[] Keys, string Text)[] Rows) section,
        int left, int row, int width, bool spacious = false)
    {
        if (!spacious)
        {
            draw.Text(section.Heading, left, row, 15, Cyan);
            draw.Rect(left, row + 22, width, 1, Ink.Line);
            row += 30;
        }
        var keyColumn = spacious ? 285 : 186;
        var keySize = spacious ? 18 : 13;
        var bodySize = spacious ? 19 : 14;
        foreach (var (keys, description) in section.Rows)
        {
            var tags = keys.Where(key => !bindings.Map.TryGetValue(key, out var value) || value != Keys.None)
                .Select(key => bindings.Map.ContainsKey(key) ? Shortcut(key) : key);
            var caption = string.Join(" / ", tags);
            if (handbookPage == HandbookPage.Controller)
            {
                var at = left;
                foreach (var key in keys)
                {
                    Keycap(key, at, row, Ink.Text);
                    at += KeyWidth(key) + 12;
                }
            }
            else DrawTrimmed(caption, left, row, keyColumn - 12, keySize, Ink.Amber);
            row += Math.Max(spacious ? WideHandbook ? 32 : 47 : 33,
                DrawGuideParagraph(description, left + keyColumn, row, width - keyColumn, bodySize, Ink.Text) + 5);
        }
    }

    private int DrawGuideParagraph(string text, int x, int y, int width, int size, Color tone)
    {
        var remaining = text.AsSpan();
        var line = (int)MathF.Ceiling(draw.Mono.LineHeight(size));
        var rows = 0;
        while (!remaining.IsEmpty)
        {
            var fit = Math.Max(1, draw.Mono.Fit(remaining, size, width));
            if (fit < remaining.Length && remaining[..fit].LastIndexOf(' ') is var space && space > 0) fit = space;
            draw.Text(remaining[..fit], x, y + rows * line, size, tone);
            remaining = remaining[fit..].TrimStart();
            rows++;
        }
        return rows * line;
    }

    private void DrawCheckoutGuide()
    {
        var current = CheckoutStep;
        const int left = 55;
        Surface(new(38, 260, 756, 383), Cyan);
        Surface(new(808, 260, 594, 383), Ink.Amber);
        Section("FIRST SORTIE", left, 278, Cyan, Mark.Pilot);
        Section("NEXT INVESTMENT", 828, 278, Ink.Amber, Mark.Station);
        var rows = new (string Title, string Detail)[]
        {
            ("Survey the starter belt", "Use Survey to reveal nearby seams. One pulse can scan several rocks."),
            ("Cut and recover cargo", "Cut a surveyed seam. Fly slowly near the freed cargo to collect it."),
            ($"Load {Campaign.FirstSaleTons} t for the Exchange", "Bulk cuts are enough. Trace and Pulse are optional mining techniques."),
            ("Sell at an open Exchange", $"Brake before docking. Open Station → Exchange → Sell Hold and sell {Campaign.FirstSaleTons} t."),
            ("Commission or crew a second ship", "Order a ship in Shipyard. After launch, hire its crew in Fleet.")
        };
        for (var i = 0; i < rows.Length; i++)
        {
            var y = 311 + i * 62;
            var done = CheckoutDone(i + 1);
            var status = done ? "DONE" : i + 1 == current ? "NOW" : "LATER";
            draw.Text(status, left, y, 12, done ? Ink.Mint : i + 1 == current ? Ink.Amber : Ink.Dim);
            draw.Text(rows[i].Title, left + 88, y, 16, Ink.Text);
            DrawTrimmed(rows[i].Detail, left + 88, y + 23, 621, 13, Ink.Dim);
        }
        DrawGuideParagraph("Refining · Ore makes alloy. Two tonnes of fuel ice make one cell for relays and ships.", 828, 311, 549, 15, Ink.Text);
        DrawGuideParagraph("Hauling · After the first sale, review Cash at the Wake for a funded spot lot or array fitting.", 828, 380, 549, 15, Ink.Text);
        DrawGuideParagraph("Security · Add an escort or patrol before sending crews into contested lanes.", 828, 449, 549, 15, Ink.Text);
        var currentNeeds = campaign.EvaluateSideObjectives();
        if (currentNeeds.Count > 0)
        {
            draw.Text(currentNeeds[0].Title.ToUpperInvariant(), 828, 520, 15, Ink.Amber);
            DrawGuideParagraph(currentNeeds[0].Hint, 828, 550, 549, 14, Ink.Dim);
        }
    }
    private void DrawFirstOrderGuide()
    {
        var box = new Rectangle(38, 260, 1364, 380);
        Surface(box, Cyan);
        Section("AFTER THE FIRST SALE", 60, 282, Cyan, Mark.Fleet);
        const int left = 60;
        var width = box.Width - 44;
        if (campaign.State.CareerMilestones?.FirstAutonomousDelivery is { } delivery)
        {
            draw.Head("First crew delivery received", left, 323, 35, Ink.Mint);
            var port = Catalog.Sector(delivery.Sector).Name;
            DrawGuideParagraph(FirstOrderReceipt(delivery, port), left, 386, width, 19, Ink.Text);
            DrawGuideParagraph("A crew transfer completes when cargo is unloaded into a depot or Exchange. " +
                "Open Fleet to review current assignments, delivered tonnage, and any halt for low fuel, wages or storage.", left, 469, width, 17, Ink.Dim);
            return;
        }

        var ship = OwnedFleet().Where(ship => ship.Id != campaign.Flagship.Id)
            .OrderByDescending(ship => ship.Order.Duty is Duty.Mine or Duty.Haul or Duty.Salvage)
            .ThenByDescending(ship => ship.Crew >= ship.RequiredCrew).FirstOrDefault();
        Action next = () => handbookPage = HandbookPage.Checkout;
        var actionLabel = "WAKE CHECK-OUT";
        string? disabled = null;
        var title = "Fund the first outfit";
        var explanation = $"Sell {Campaign.FirstSaleTons} t at the Exchange, then use the proceeds for Fittings or a crew contract.";
        if (FirstSaleComplete && ship is null)
        {
            title = "Get a second hull";
            explanation = "Order a ship in the Shipyard. Keep enough credits for hiring and wages. Once it launches, " +
                "open Fleet and select the new ship to hire its crew. Fitting your flagship first is optional.";
            if (campaign.State.Progress.Refit == 0)
                Control(new(left + 504, 543, 380, 52), "OPEN FITTINGS", () =>
                {
                    SelectShip(campaign.Flagship);
                    service = ServicePage.Fittings;
                    OpenLocalStation();
                }, campaign.Flagship.Docked, glyph: Mark.Yard,
                    disabledReason: campaign.Flagship.Docked ? null : "Dock to compare fittings.");
            actionLabel = "OPEN SHIPYARD";
            next = () =>
            {
                service = ServicePage.Shipyard;
                OpenLocalStation();
            };
            if (!campaign.Flagship.Docked) disabled = "Berth at a station with a shipyard.";
        }
        else if (FirstSaleComplete && ship is not null)
        {
            var running = ship.Order.Duty is Duty.Mine or Duty.Haul or Duty.Salvage;
            var needsCrew = ship.Crew < ship.RequiredCrew;
            title = needsCrew ? $"Crew {ship.Name}" : running ? $"Follow {ship.Name}'s delivery" : $"Draft {ship.Name}'s first order";
            explanation = needsCrew
                ? $"Select Hire {ship.RequiredCrew - ship.Crew} Crew in Fleet. Keep enough credits for wages, then review and transmit the order."
                : running
                    ? $"{ship.Order.Duty} from {Catalog.Sector(ship.Order.Source).Name} to {Catalog.Sector(ship.Order.Destination).Name}. " +
                      $"{DisplayStatus(ship.Status)}. A delivery counts when the receiver unloads the physical cargo."
                    : "The Fleet draft suggests an ore-mining run to Wake Exchange. Review the work sector and receiving port, " +
                      "then transmit the order. Cargo unloading pays the crew and updates delivered tonnage.";
            next = () => OpenFirstWorkOrder(ship);
            actionLabel = running || needsCrew ? "REVIEW SHIP IN FLEET" : "REVIEW MINING DRAFT";
            disabled = FleetLockReason;
        }
        draw.Head(title, left, 323, TextSizeInside(draw.Display, title, 35, width, 52), Ink.Text);
        DrawGuideParagraph(explanation, left, 386, width, 19, Ink.Dim);
        Control(new(left, 543, 480, 52), "FOLLOW FIRST ORDER STEP", next, disabled is null,
            style: ControlStyle.Primary, glyph: Mark.Fleet, visible: actionLabel, primaryFocus: true, disabledReason: disabled);
    }

    private string FirstOrderReceipt(CareerLandmark delivery, string port)
    {
        var carrier = delivery.Carrier is { } shipId && campaign.Find(shipId) is { } ship ? ship.Name : "Your crew";
        var entry = delivery.Carrier is null ? null : campaign.RecentEconomyEntries(delivery.Sector).LastOrDefault(item =>
            item.Tick == delivery.Tick && item.Ship == delivery.Carrier &&
            item.Actor == Banner.Freehold && item.From == EconomyAccount.Vessel &&
            item.To is EconomyAccount.Exchange or EconomyAccount.Depot && item.Units > 0);
        if (entry is null) return $"{carrier} completed the first recorded delivery at {port}.";
        var source = entry.Kind == EconomyEntryKind.FreightDelivery ? "freight contract" : "standing order";
        var destination = entry.To == EconomyAccount.Exchange ? "Exchange stock" : "depot stock";
        return $"{carrier} fulfilled a {source} at {port}, moving {entry.Units} t of {entry.Material} from its hold into {destination}.";
    }

    private void OpenFirstWorkOrder(Ship ship)
    {
        SelectShip(ship);
        fleetAux = FleetAux.None;
        fleetFilter = FleetFilter.All;
        if (ship.Order.Duty == Duty.Standby)
        {
            orderDuty = Duty.Mine;
            orderStart = campaign.State.Sectors.FirstOrDefault(sector => sector.Id != Catalog.Home &&
                campaign.Charted(sector.Id) && campaign.CanPilotJump(Catalog.Home, sector.Id) &&
                sector.Rocks.Any(rock => rock.Units > 0 && rock.Material == Material.Ore) &&
                (sector.Controller is not { } controller || campaign.Between(ship.Banner, controller) != Relation.War))?.Id ?? Catalog.Home;
            orderEnd = Catalog.Home;
            orderMaterial = Material.Ore;
            sellFleetCargo = true;
            prospectNearby = false;
            miningPick = MiningPick.Grade;
            refineReturn = false;
        }
        Navigate(Deck.Fleet);
    }

}

using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

// Controller parity panel: hold Y (Triangle) in flight to open it. Every action is a single,
// non-simultaneous press on a named tile, and the same path works with the cursor or D-pad.
internal sealed partial class FarClaimGame
{
    private static readonly string[] FlightToolsTabs = ["FLIGHT", "HELM", "CONVOY"];

    // Requested flight pulses wait for the next simulation step after the panel closes.
    private bool pendingDash;
    private bool pendingVent;
    private int pendingDashDirection;
    private bool cutLatched;
    private bool fireLatched;
    private bool controllerDrift;

    private void CycleFlightToolsPage(int change)
    {
        flightToolsPage = (flightToolsPage + change + FlightToolsTabs.Length) % FlightToolsTabs.Length;
        menuPointer = null;
        focus = -1;
        controllerDirection = Point.Zero;
    }

    private void DrawFlightTools()
    {
        draw.Head("Flight tools", 151, 154, 47, Ink.Text);
        var ship = campaign.Flagship;
        var pageHint = $"{PadLabel(Buttons.LeftShoulder)}/{PadLabel(Buttons.RightShoulder)} pages";
        var subtitle = flightToolsPage switch
        {
            0 => $"Single-press flight systems · {pageHint}",
            1 => $"Flight computer · {pageHint}",
            _ => $"Escorts and ship tools · {pageHint}"
        };
        DrawTrimmed(subtitle, 156, 219, 1120, 18, Ink.Dim);

        const int columns = 4;
        const int gap = 12;
        var width = (1248 - gap * (columns - 1)) / columns;
        void Tile(int index, string key, string title, string detail, Mark icon, Action action,
            bool enabled = true, string? reason = null, bool selected = false)
        {
            var box = new Rectangle(154 + index % columns * (width + gap), 271 + index / columns * 151, width, 135);
            var label = $"FLIGHT TOOL {key}";
            var hot = HasKeyboardFocus(box, label) || (!controllerActive || menuPointer != null) && box.Contains(cursor.ToPoint());
            nextHotspots.Add(new(box, label, () => { SetControllerPanel(); action(); }, enabled,
                DisabledReason: reason, AccessibleText: $"{title}. {detail}"));
            Fill(box, hot ? Ink.Select : enabled ? Ink.Raised : Ink.Inset);
            if (hot)
            {
                Frame(box, Ink.Amber, 2);
                if (reason != null) disabledHint = (box, reason);
                else PadIcon(PadLabel(Buttons.A), box.Right - 45, box.Y + 30);
            }
            else if (selected) Frame(box, Ink.Amber, 2);
            DrawMark(reason != null ? Mark.Lock : icon, new(box.X + 37, box.Y + 40), 14, reason != null ? Ink.Dim : Ink.Text);
            var titleSize = TextSizeInside(draw.Display, title, 28, width - 88, 42);
            draw.Head(title, box.X + 70, box.Y + 25, titleSize, reason != null ? Ink.Dim : Ink.Text);
            DrawTrimmed(detail, box.X + 22, box.Y + 85, width - 44, 15, Ink.Dim);
            if (selected) draw.Rect(box.X + 22, box.Y + 67, 28, 3, Ink.Amber);
        }

        if (flightToolsPage == 0)
        {
            var dockedReason = ship.Docked ? "Undock to use flight systems." : null;
            Tile(0, "DASH FORWARD", "DASH FORWARD", "Burst along the nose · shield cost", Mark.Drive, () =>
            {
                pendingDash = true;
                pendingDashDirection = 0;
            }, !ship.Docked, dockedReason);
            Tile(1, "DASH LEFT", "DASH LEFT", "Burst to port · shield cost", Mark.Drive, () =>
            {
                pendingDash = true;
                pendingDashDirection = -1;
            }, !ship.Docked, dockedReason);
            Tile(2, "DASH RIGHT", "DASH RIGHT", "Burst to starboard · shield cost", Mark.Drive, () =>
            {
                pendingDash = true;
                pendingDashDirection = 1;
            }, !ship.Docked, dockedReason);
            Tile(3, "VENT HEAT", "VENT HEAT", "Drop shields to cool quickly", Mark.Battery, () => pendingVent = true,
                !ship.Docked, dockedReason);
            Tile(4, "DRIFT", "DRIFT", controllerDrift ? "Engine kill ON · brake or tap again" : "Kill the drive; brake cancels",
                Mark.Standby, () => controllerDrift = !controllerDrift, !ship.Docked, dockedReason, selected: controllerDrift);
            var nextBus = NextEnum(ship.Fit.Tune.Power);
            Tile(5, "POWER BUS", "POWER BUS", $"{ship.Fit.Tune.Power} → {nextBus}", Mark.Core,
                () => Apply(new RoutePower(ship.Id, nextBus)));
            Tile(6, "LAUNCH CUTTER", "LAUNCH CUTTER", "Send the cutter to the marked seam", Mark.Mine,
                () => Apply(new LaunchCutter()));
            Tile(7, "LAUNCH TENDER", "LAUNCH TENDER", "Fetch cargo or debris in range", Mark.Haul,
                () => Apply(new LaunchTender()));
            var plant = ship.Fit.Plant == Module.Fractionator ? Material.Ice : Material.Ore;
            Tile(8, "OPERATE PLANT", "OPERATE PLANT",
                ship.Fit.Plant == Module.Fractionator ? "Fractionate fuel ice" : "Run the fitted plant",
                Mark.Plant, () => Apply(new ServicePlant(plant)));
            Tile(9, "FLIGHT COMPUTER", "FLIGHT COMPUTER",
                showHelm ? (reference == Reference.None ? "Open · choose a track on HELM" : $"Tracking {reference} · tap to close")
                    : "Track a target and fly a maneuver",
                Mark.Scanner, ToggleFlightComputer, !ship.Docked, dockedReason, selected: showHelm);
            var atlasReason = practice == null || practice.Drill.Id == 16 ? null : "Leave the drill to open the Atlas.";
            Tile(10, "PAUSE AND PLAN", "PAUSE & PLAN", "Open the Atlas with the clock paused", Mark.Atlas, () =>
            {
                Navigate(Deck.Atlas);
                SetPlanningPause(true);
            }, atlasReason == null, atlasReason);
            var handbookReason = practice == null ? null : "Leave the drill to open the handbook.";
            Tile(11, "PILOT HANDBOOK", "PILOT HANDBOOK", "Controls, checklists and ship physics", Mark.Radio,
                () => Navigate(Deck.Help), handbookReason == null, handbookReason);
        }
        else if (flightToolsPage == 1)
        {
            var helmReason = ship.Docked ? "Undock to use the flight computer." :
                reference == Reference.None ? "Choose a track reference first." : null;
            void Track(int index, Reference target, string key, string title, string detail, Mark icon) =>
                Tile(index, key, title, detail, icon, () => SelectHelmReference(target),
                    !ship.Docked, ship.Docked ? "Undock to use the flight computer." : null, selected: reference == target);
            Track(0, Reference.Berth, "TRACK BERTH", "TRACK BERTH", "Track the local berth and approach", Mark.Station);
            Track(1, Reference.Gate, "TRACK GATE", "TRACK GATE", "Lock and track a jump gate", Mark.Transit);
            Track(2, Reference.Seam, "TRACK SEAM", "TRACK SEAM", "Track the aimed or nearest seam", Mark.Mine);
            Track(3, Reference.Cloud, "TRACK ICE", "TRACK ICE", "Track a surveyed fuel ice cloud", Mark.Ice);
            Track(4, Reference.Wing, "TRACK SHIP", "TRACK SHIP", "Track a wing escort", Mark.Escort);
            Track(5, Reference.Cargo, "TRACK CARGO", "TRACK CARGO", "Track loose cargo", Mark.Salvage);
            Tile(6, "MATCH VELOCITY", "MATCH VELOCITY", "Match the reference velocity", Mark.Pilot,
                () => SelectHelmManeuver(Maneuver.Match), helmReason == null, helmReason,
                selected: reference != Reference.None && maneuver == Maneuver.Match);
            Tile(7, "APPROACH", "APPROACH", "Close on the reference with clearance", Mark.Escort,
                () => SelectHelmManeuver(Maneuver.Approach), helmReason == null, helmReason,
                selected: reference != Reference.None && maneuver == Maneuver.Approach);
            Tile(8, "HOLD STATION", "HOLD STATION", "Hold station at the current range", Mark.Relay,
                () => SelectHelmManeuver(Maneuver.Hold), helmReason == null, helmReason,
                selected: reference != Reference.None && maneuver == Maneuver.Hold);
            var orbiting = maneuver is Maneuver.Clockwise or Maneuver.Counterclockwise;
            Tile(9, "ORBIT", "ORBIT", orbiting ? $"{maneuver} · tap to reverse" : "Orbit the reference · tap to reverse",
                Mark.Patrol, ToggleHelmOrbit, helmReason == null, helmReason, selected: orbiting);
            Tile(10, "TIGHTEN RANGE", "TIGHTEN RANGE", $"{HoldRange} u → {Math.Max(100, HoldRange - 25)} u", Mark.Scanner,
                () => AdjustHelmRange(-1), helmReason == null, helmReason);
            Tile(11, "WIDEN RANGE", "WIDEN RANGE", $"{HoldRange} u → {Math.Min(450, HoldRange + 25)} u", Mark.Scanner,
                () => AdjustHelmRange(1), helmReason == null, helmReason);
        }
        else
        {
            var wing = campaign.State.Wing;
            var wingReason = campaign.WingReadiness().Total == 0
                ? "Assign an escort to the flagship in Fleet first." : null;
            Tile(0, "FORMATION", "FORMATION", $"{wing.Shape} → {NextEnum(wing.Shape)}", Mark.Fleet, () =>
            {
                if (Apply(new FormWing(NextEnum(wing.Shape), wing.Wide)).Ok) showHelm = true;
            }, wingReason == null, wingReason);
            Tile(1, "SPACING", "SPACING", $"{wing.Spacing} u → {(wing.Wide ? 100 : 160)} u", Mark.Fleet, () =>
            {
                if (Apply(new FormWing(wing.Shape, !wing.Wide)).Ok) showHelm = true;
            }, wingReason == null, wingReason);
            Tile(2, "JUMP ALL", "JUMP ALL", "Jump every ready escort together", Mark.Transit,
                () => JumpFromHelm(Departure.Together), wingReason == null, wingReason);
            Tile(3, "JUMP READY", "JUMP READY", "Jump ready escorts only", Mark.Transit,
                () => JumpFromHelm(Departure.Ready), wingReason == null, wingReason);
            Tile(4, "WING ATTACK", "WING ATTACK", "Order the wing to attack", Mark.Assault,
                () => IssueWingOrder(WingOrder.Attack), wingReason == null, wingReason,
                selected: campaign.ActiveWingOrder == WingOrder.Attack);
            Tile(5, "WING COVER", "WING COVER", "Order the wing to cover", Mark.Security,
                () => IssueWingOrder(WingOrder.Cover), wingReason == null, wingReason,
                selected: campaign.ActiveWingOrder == WingOrder.Cover);
            Tile(6, "WING REGROUP", "WING REGROUP", "Call the wing back in", Mark.Escort,
                () => IssueWingOrder(WingOrder.Regroup), wingReason == null, wingReason,
                selected: campaign.ActiveWingOrder == WingOrder.Regroup);
            Tile(7, "WING HOLD", "WING HOLD", "Hold the current wing position", Mark.Standby,
                () => IssueWingOrder(WingOrder.Hold), wingReason == null, wingReason,
                selected: campaign.ActiveWingOrder == WingOrder.Hold);
            Tile(8, "RELEASE COMPUTER", "RELEASE COMPUTER", showHelm ? "Close the flight computer" : "Flight computer is closed",
                Mark.Scanner, ReleaseHelm, showHelm, showHelm ? null : "Flight computer is already closed.");
            Tile(9, "SAVE CAMPAIGN", "SAVE CAMPAIGN", "Write the current campaign", Mark.Check,
                () => Save(announce: true), practice == null, practice == null ? null : "Saves are unavailable in a drill.");
            var drillReason = practice == null ? null : "Leave the drill to open operations.";
            Tile(10, "MINING OPERATIONS", "MINING OPERATIONS", "Tools, cargo and fuel ice", Mark.Mine,
                OpenMiningOperations, drillReason == null, drillReason);
            Tile(11, "FIELD GUIDE", "FIELD GUIDE", "Open the current lesson", Mark.Radio,
                () => OpenTraining(), practice == null, practice == null ? null : "Leave the drill to open the guide.");
        }

        for (var i = 0; i < FlightToolsTabs.Length; i++)
        {
            var index = i;
            Control(new(872 + i * 178, 151, 170, 44), $"FLIGHT TOOLS PAGE {FlightToolsTabs[i]}", () =>
            {
                flightToolsPage = index;
                menuPointer = null;
                focus = -1;
            }, selected: flightToolsPage == i, style: ControlStyle.Tab, visible: FlightToolsTabs[i]);
        }
    }
}

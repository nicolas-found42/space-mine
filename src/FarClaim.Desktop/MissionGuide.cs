using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawFirstMission()
    {
        Surface(new(186, 128, 1068, 644), Cyan);
        Section("GUIDED CAMPAIGN    /    NEEDLE'S WAKE", 248, 182, Cyan, Mark.Pilot);
        draw.Head("First shift at Wake Exchange", 244, 225, 46, Ink.Text);
        DrawGuideParagraph("Bring 12 tonnes of cargo home. The Exchange pays for the ore you sell. Use those credits to put your first crew to work.",
            248, 305, 928, 19, Ink.Text);
        draw.Rect(248, 398, 940, 1, Ink.Line);
        Section("FIRST OBJECTIVE", 248, 429, Ink.Amber, Mark.Charter);
        DrawGuideParagraph(Briefing(0).How, 248, 468, 928, 18, Ink.Text);
        DrawGuideParagraph("This is your campaign. Your ship, credits and choices carry forward. Turn guidance off or back on in Settings.",
            248, 568, 928, 16, Ink.Dim);
        Control(new(248, 658, 330, 56), "SKIP TUTORIAL", () => LeaveTraining(true),
            shortcut: controllerActive ? PadLabel(Buttons.B) : Shortcut(Bind.Back));
        Control(new(612, 658, 576, 56), "START TRAINING", () => LeaveTraining(false),
            primaryFocus: true, glyph: Mark.Pilot, style: ControlStyle.Primary, visible: "START GUIDED CAMPAIGN");
    }

    private string MissionProgress(int index)
    {
        var p = campaign.State.Progress;
        return index switch
        {
            3 => $"{TonsToLoad} t left to load",
            5 => $"{p.Sold}/{Campaign.FirstSaleTons} t sold",
            10 or 21 => $"{p.Delivered}/{(index == 10 ? 1 : 100)} t delivered",
            14 or 22 => $"{ribbonClaims}/{(index == 14 ? 2 : CorridorClaimGoal)} linked",
            20 => $"{campaign.AssessCorridor().Crewed}/5 crewed",
            23 when p.Won => "Charter ratified",
            23 => $"Hold {p.CampaignHolds}/{campaign.QuoteRatification(campaign.State.RatificationPath).HoldSeconds} s",
            _ => Briefing(index).Goal
        };
    }

    // The same objective is visible at the helm and while working in the destination console.
    // Derive each step from the world so a reload, an early purchase or a lost relay is reflected.
    private string MissionStep(int index)
    {
        var ship = campaign.Flagship;
        var port = campaign.Local.Port;
        var p = campaign.State.Progress;
        var terms = campaign.QuoteRatification(campaign.State.RatificationPath);
        if (campaign.State.Revocation != null) return "Charter revoked. Review the ending in Charters.";
        if (deck == Deck.Cockpit && ship.Docked && index is 12 or 13 or 16 or 17)
            return $"Release clamps with {DockKey} to fly.";
        if (deck == Deck.Cockpit && controllerActive && index is 9 or 10 or 20 or 21)
            return $"Hold {PadLabel(Buttons.Back)}. Point LS at Fleet. Press {PadLabel(Buttons.A)}.";
        return index switch
        {
            0 => $"Return to Pilot. Press {ScanKey} to survey the belt.",
            1 => $"Pilot · Aim the nose at a seam. Hold {CutKey} in Bulk.",
            2 => "Pilot · Fly slowly through the loose pieces.",
            3 => $"Collect {TonsToLoad} t more. Survey another rock if needed.",
            4 => $"Brake with {BrakeKey} in the home ring. Press {DockKey} to dock.",
            5 when ship.Packed.Total > 0 => "Exchange · Unpack the cargo before selling.",
            5 => "Station · Choose Exchange, review the price and Sell Hold.",
            6 when deck != Deck.Charter => ship.Docked && controllerActive && deck == Deck.Cockpit
                ? $"Press {BrakeKey} for Charters. Review the Wake reward." : "Open Charters and select Passage.",
            6 when charterRewardAward == Campaign.WakeAward => "Choose a reward. Cash helps pay for the next hull.",
            6 => "Select Review Wake Award or redeem the next award.",
            7 => "Station · Fittings · Compare cost, mass and capacity.",
            8 when port?.Build is { Buyer: Banner.Freehold } => "Yard busy. Check inputs and let construction finish.",
            8 when !ship.Docked => $"Dock with {DockKey} at a friendly shipyard.",
            8 when deck == Deck.Station && service == ServicePage.Shipyard => "Queue a Wren rig. Keep credits for hiring.",
            8 => "Open Station and select Shipyard to build a miner.",
            9 when deck == Deck.Station && service == ServicePage.Shipyard => "Choose Manage on the completed hull to hire crew.",
            9 when selectedShip == ship.Id => "Fleet · Select the new hull in the registry.",
            9 => "Fleet · Hire crew for the new ship. Check wages.",
            10 when campaign.State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold && s.Order.Duty == Duty.Mine)
                => "Miner dispatched. Check its status and wait for cargo.",
            10 => "Fleet · Mine ore at Wake. Set Exchange. Transmit Order.",
            11 when port?.Has(Facility.Refinery) != true => "Station · Facilities · Build a refinery at home.",
            11 when port.Integrity <= 0 => "Repair the station to restart its refinery.",
            11 when Campaign.DepotSpendable(port, Material.Ore, PortSupplyPriority.Industry) >= 2 ||
                Campaign.DepotSpendable(port, Material.Ice, PortSupplyPriority.Industry) >= 2 =>
                "Inputs stocked. Watch refinery output and storage.",
            11 => "Deliver 2 t of ore or ice to the refinery depot.",
            12 => $"Plot a nearby lane in Atlas. Fly to the gate. Jump with {(controllerActive ? FlightKey(Buttons.B) : Shortcut(Bind.Jump))}.",
            13 => "Station · Facilities · Check relay costs at a new site.",
            14 => "Atlas · Routes · Supply the dark relay with cells.",
            15 => "Compare prices in Atlas or transmit a Haul order.",
            16 => $"Select Trace. Aim at a rich seam and hold {CutKey}.",
            17 => $"Brake in a vapor ring. Hold {CutKey} clear of rock.",
            18 when campaign.State.RatificationPath != RatificationPath.SevenClaim => terms.Requirement,
            18 => $"Capture a hull, defeat a hostile or sign treaties ({p.Treaties}/2).",
            19 => "Protect a relay or board a disabled hostile hull.",
            20 => "Order more hulls at a yard. Hire crews in Fleet.",
            21 => "Check idle orders and routes in Fleet. Keep delivering.",
            22 when campaign.AssessCorridor().Claims > ribbonClaims => "Atlas · Routes · Restore fuel or clear contested links.",
            22 => "Extend a connected lane. Build and supply a relay.",
            23 when p.Won => "Charter ratified. Review your campaign in Charters.",
            23 when p.RequiresCorridorProof && p.CorridorProof == null => "Charters · Security · Pledge a corridor proof.",
            23 when p.CorridorProof is { } proof && !campaign.CorridorCertified() => DescribeCorridorProof(proof),
            _ => "Defend the links and keep all seven relays supplied."
        };
    }

    // Focus never executes an order. Confirmation is always a separate press.
    private string GuidedDispatchTarget => orderDuty != Duty.Mine ? "MINE"
        : !sellFleetCargo && DraftModeForDuty == OrderMode.Recurring ? "EXCHANGE SETTLEMENT"
        : "TRANSMIT ORDER";

    private int GuidedFocus()
    {
        if (!settings.GuidedCampaign || practice != null || deck is not (Deck.Station or Deck.Fleet or Deck.Charter or Deck.Atlas))
            return -1;
        var next = CurrentLesson();
        string? target = next switch
        {
            5 => deck != Deck.Station ? "STATION F4" : service == ServicePage.Exchange ? "SELL HOLD" : "EXCHANGE",
            6 when deck != Deck.Charter => "CHARTERS F3",
            8 when deck != Deck.Station => "STATION F4",
            8 => service == ServicePage.Shipyard ? "ORDER ON SLIPWAY" : "SHIPYARD",
            9 when deck == Deck.Station && service == ServicePage.Shipyard &&
                campaign.Local.Port?.LastLaunchedHull is { } id && campaign.Find(id) is { Alive: true } ship => $"MANAGE {ship.Name}",
            9 => deck == Deck.Fleet ? "RECRUIT CREW" : "FLEET F2",
            10 => deck == Deck.Fleet ? GuidedDispatchTarget : "FLEET F2",
            11 or 13 when deck != Deck.Station => "STATION F4",
            11 or 13 when service != ServicePage.Facilities => "FACILITIES",
            12 or 14 or 22 when deck != Deck.Atlas => "ATLAS TAB",
            23 => deck == Deck.Charter ? "SECURITY" : "CHARTERS F3",
            _ => null
        };
        return target == null ? -1 : hotspots.FindIndex(h => h.Enabled && h.Label == target);
    }

    private void DrawMissionStrip()
    {
        if (!settings.GuidedCampaign || practice != null || deck is not (Deck.Station or Deck.Fleet or Deck.Charter or Deck.Atlas)) return;
        var index = CurrentLesson();
        draw.Rect(0, 84, Width, 25, Instrument);
        DrawMark(Mark.Pilot, new(43, CommandAlertRow.Center.Y), 7, Ink.Amber);
        DrawTrimmed($"{index + 1:00}  {Lessons[index]}", 62, 88, 284, 15, Ink.Amber);
        DrawTrimmed(MissionStep(index), 350, 88, 700, 15, Ink.Text);
        var primary = GuidedFocus();
        var canFocus = primary >= 0 || hotspots.Exists(h => h.Enabled && h.PrimaryFocus);
        var hint = controllerActive && canFocus
            ? $"{PadLabel(Buttons.RightShoulder)} focus next · {PadLabel(Buttons.A)} confirm"
            : MissionProgress(index);
        DrawTrimmed(hint, 1054, 88, 355, 14, Cyan);
    }
}

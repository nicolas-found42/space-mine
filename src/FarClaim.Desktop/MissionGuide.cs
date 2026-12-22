using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawFirstMission()
    {
        Surface(new(186, 128, 1068, 644));
        Label("GUIDED CAMPAIGN", 248, 186);
        draw.Head("First shift at Wake Exchange", 244, 225, 46, Ink.Text);
        DrawGuideParagraph("Bring 12 tonnes of cargo home. The Exchange pays for the ore you sell. Use those credits to put your first crew to work.",
            248, 305, 928, 19, Ink.Text);
        draw.Rect(248, 398, 940, 1, Ink.Line);
        Section("FIRST OBJECTIVE", 248, 429);
        DrawGuideParagraph(Briefing(0).How, 248, 468, 928, 18, Ink.Text);
        DrawGuideParagraph(controllerActive
            ? $"Menus: move the left stick to point, {PadLabel(Buttons.A)} to select. {PadLabel(Buttons.RightShoulder)} highlights a suggested action. {PadLabel(Buttons.Start)} then {PadLabel(Buttons.Y)} opens your current lesson."
            : "This is your campaign. Your ship, credits and choices carry forward. Open Settings → Tutorial for help.",
            248, 568, 928, 16, Ink.Dim);
        Control(new(248, 658, 330, 56), "SKIP TUTORIAL", () => LeaveTraining(true),
            shortcut: controllerActive ? PadLabel(Buttons.B) : Shortcut(Bind.Back));
        Control(new(612, 658, 576, 56), "START TRAINING", () => LeaveTraining(false),
            primaryFocus: true, style: ControlStyle.Primary, visible: "START GUIDED CAMPAIGN");
    }

    private string MissionProgress(int index)
    {
        var p = campaign.State.Progress;
        return index switch
        {
            3 => $"{TonsToLoad} t left to load",
            5 => $"{p.Sold}/{Campaign.FirstSaleTons} t sold",
            10 or 21 => $"{p.Delivered}/{(index == 10 ? 1 : 100)} t delivered",
            14 => $"{ribbonClaims}/2 linked",
            22 => $"{ribbonClaims}/{CorridorClaimGoal} linked · Hold {p.CampaignHolds}/{campaign.QuoteRatification(campaign.State.RatificationPath).HoldSeconds}s",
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
        if (deck == Deck.Cockpit && ship.Docked && index is 13 or 16 or 17)
            return $"Release clamps with {DockKey} to fly.";
        if (deck == Deck.Cockpit && controllerActive && (index is 9 or 10 or 21 || index == 20 && UncrewedShip() != null))
            return $"Hold {PadLabel(Buttons.Back)}. Point at Fleet. Press {PadLabel(Buttons.A)}.";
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
            7 when service == ServicePage.Fittings && deck == Deck.Station && campaign.Find(selectedShip) is { } fitting =>
                $"Hold · Fit a Pannier on {fitting.Name} for extra cargo space.",
            7 => "Fittings · Check the ship name. Fit a Pannier under Hold.",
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
            11 when NeedsRefineryCash =>
                $"Need {campaign.FacilityBuildPrice(Catalog.Home, Facility.Refinery) - campaign.Credits} cr more. Redeem Charters or wait for crew sales.",
            11 when port?.Has(Facility.Refinery) != true && campaign.Local.Id == Catalog.Home =>
                $"Facilities · Refinery costs {campaign.FacilityBuildPrice(Catalog.Home, Facility.Refinery)} cr. Select Build.",
            11 when port?.Has(Facility.Refinery) != true => "Return to Wake. Build a refinery under Facilities.",
            11 when port.Integrity <= 0 => "Repair the station to restart its refinery.",
            11 when Campaign.DepotSpendable(port, Material.Ore, PortSupplyPriority.Industry) >= 2 ||
                Campaign.DepotSpendable(port, Material.Ice, PortSupplyPriority.Industry) >= 2 =>
                "Inputs stocked. Watch refinery output and storage.",
            11 => "Deliver 2 t of ore or ice to the refinery depot.",
            12 => DepartureStep(),
            13 when port == null && campaign.AssessAnchor(ship.Sector) is { Ready: false } =>
                "Station · Locate Anchor. Fly to its marker and brake.",
            13 when port?.Owner == Banner.Freehold => DepartureStep(),
            13 => "Station · Facilities · Check relay costs at a new site.",
            14 when ship.Sector != Catalog.Home && ship.Cargo.Cells > 0 => ship.Docked
                ? "Exchange · Flux cells · Store spare cells to power this relay."
                : $"Dock with {DockKey}. Store your spare cells in the new depot.",
            14 when ship.Sector != Catalog.Home && port is { Owner: Banner.Freehold, Stock.Cells: > 0 } &&
                campaign.Local.Controller != Banner.Freehold && ship.Docked =>
                $"Hold for {Campaign.ClaimThresholdSeconds} s after charging. Check progress in Atlas.",
            14 or 15 when LowRelay() is { } receiver && CellCarrier(receiver.Id) is { } hauler =>
                $"{hauler.Name} → {campaign.Spec(receiver.Id).Name} · {hauler.Status}",
            14 or 15 when NeedsRelayIce && IceWorker() is { } miner =>
                IsStalled(miner) ? $"{miner.Name} · {miner.Status}" :
                    $"Ice order active · Wake {campaign.At(Catalog.Home).Port!.Stock.Cells}/{DepotHaulReserve + 1} cells. Wait or hire a hauler.",
            14 or 15 when deck == Deck.Fleet && IsSupplyDraft => "Check ship and route. Transmit replaces its current job.",
            14 or 15 when NeedsRelayIce => $"Wake has {campaign.At(Catalog.Home).Port!.Stock.Cells}/{DepotHaulReserve + 1} cells. See Field Notes for an ice order.",
            14 => "Company Plan · Draft a cell haul. Hire a Wren if all are busy.",
            15 => "Fleet · Haul cells or complete a freight contract.",
            16 or 17 => MiningLessonStep(index),
            18 when campaign.State.RatificationPath != RatificationPath.SevenClaim => terms.Requirement,
            18 when TradePartner() is { } partner =>
                $"Open lesson · Review {Catalog.Faction(partner).ShortName} trade ({p.Treaties}/2) or defeat a hostile.",
            18 => $"Atlas · Foreign port · Review Trade ({p.Treaties}/2) or defeat a hostile.",
            19 => "Fleet · Choose a crew, set Patrol and transmit the order.",
            20 when UncrewedShip() is { } hull => $"Fleet · Hire crew for {hull.Name}. Assign a job.",
            20 when campaign.At(Catalog.Home).Port?.Build != null => "Watch the Wake slipway. Wait for launch, then hire in Fleet.",
            20 when campaign.Credits < Catalog.Ship(Hull.Rig).Price =>
                $"Wren costs {Catalog.Ship(Hull.Rig).Price} cr. Sell ore, wait for buyers or redeem awards.",
            20 when ship.Sector != Catalog.Home && (deck != Deck.Station || selectedSector != Catalog.Home) =>
                "Field Notes · Open Wake Shipyard to order a ship remotely.",
            20 => $"Wake Shipyard · Order another Wren ({campaign.AssessCorridor().Crewed}/5 crewed).",
            21 => "Check idle orders and routes in Fleet. Keep delivering.",
            22 when deck == Deck.Fleet && IsSupplyDraft && campaign.Find(selectedShip)?.Order != FleetOrderDraft() =>
                "Check destination and previous job. Transmit starts the new order.",
            23 when campaign.State.RatificationRecord != null => "Keep flying. Review lessons or stop guidance at any time.",
            22 or 23 when RelayCrisis => deck == Deck.Fleet
                ? "Crisis · Check the price or defend with Tactical Steel."
                : "Hold drains cells 50% faster. Fleet · Corridor Crisis.",
            22 when WakeNeedsMaintenance => "Wake at 60% output. Company Plan · Supply upkeep.",
            22 when LowRelay() is { Port.Stock.Cells: <= 2 } relay && CellCarrier(relay.Id) is { } carrier =>
                $"{carrier.Name} → {campaign.Spec(relay.Id).Name} · {carrier.Status}",
            22 when LowRelay() is { Port.Stock.Cells: <= 2 } low =>
                $"{campaign.Spec(low.Id).Name} has {Counted(low.Port.Stock.Cells, "cell")}. See Field Notes for supply.",
            22 when campaign.AssessCorridor().Claims > ribbonClaims => "Atlas · Routes · Check hostiles, fuel and missing links.",
            22 when AcquisitionTarget() is { } market => $"Atlas · {campaign.Spec(market.Id).Name} · Embassy · Acquire Port.",
            22 => "Extend a connected lane. Build and supply a relay.",
            23 when p.RequiresCorridorProof && p.CorridorProof == null => "Charters · Security · Pledge Reserve Endurance.",
            23 when p.CorridorProof is { } proof && !campaign.CorridorCertified() => DescribeCorridorProof(proof),
            24 when HasMarketReport && UninsuredCarrier is { } carrier =>
                $"{carrier.Name} · Open lesson now · Freight · Review and bind hull cover.",
            24 when HasMarketReport && WorkingCarrier is { } working =>
                working.Id == ship.Id ? "Freight office · Load at origin and deliver at destination."
                    : $"{working.Name} · Insured · Let crew deliver before the deadline.",
            24 when HasMarketReport => "Open lesson · Freight office · Sign a funded job, then insure it.",
            24 => "Charters · Company Operations · Freight · Publish a cells report.",
            25 => "Discovery · Verify a site or start extraction research.",
            26 => "Industry · Train one skilled worker at Wake for 60 cr.",
            27 => "Diplomacy · Configure a limit for purchases.",
            28 => "Fleet · Command · Officers · Review and confirm a posting.",
            29 => "Frontier · Select an open-sector ambition for 100 cr.",
            30 when campaign.State.TechnologyProjects?.Any(t => t.Active) == true => "Research running. Keep the lab supplied and let time pass.",
            30 => "Discovery · Review research cost, then start extraction research.",
            31 => "Freight · Review and sign the two-period cells agreement.",
            32 when campaign.State.PhaseFive?.Reconstructions?.LastOrDefault() is { } work =>
                $"Reconstruction funded · {work.CompletedWork}/{work.TotalWork} · Let time pass.",
            32 => "People · Plan Reconstruction in Place at Wake for 150 cr.",
            33 => "Frontier · Wait for your sponsored project to finish.",
            34 => "Facilities · Open Sector · Finish three stages at one port.",
            35 => "Fleet · Check the previous job. Transmit a patrol or escort.",
            _ => "Defend the links and keep all seven relays supplied."
        };
    }

    private bool WakeNeedsMaintenance => campaign.At(Catalog.Home).Port is
        { Owner: Banner.Freehold, Processing.UpkeepThrottled: true } home &&
        (home.Stock.Silica == 0 || home.Stock.Alloy == 0 || home.Processing.UpkeepUnfunded);

    private bool RelayCrisis => campaign.ActiveCorridorCrisis is
        { Kind: CorridorCrisisKind.RatificationStressTest, Resolved: false, SecondsLeft: > 0 };

    private string MiningLessonStep(int index)
    {
        var rock = LessonRock(index);
        if (rock == null) return NextBelt(index) is { } belt
            ? $"Atlas · Fly to {campaign.Spec(belt.Id).Name} for a fresh belt." : "Explore another belt in Atlas.";
        if (!rock.Scanned) return $"Approach the gold marker and press {ScanKey} to survey.";
        var cycle = controllerActive ? FlightKey(Buttons.DPadRight) : "Tool strip";
        if (index == 16)
        {
            if (cutMode != 3) return $"{cycle} · Cycle to Pulse for a two-stage core split.";
            if (campaign.AimedRock() == null) return "Aim the nose at the core. Approach until brackets turn green.";
            return $"Hold {BrakeKey} + {CutKey} through both stages · {rock.NotchTicks}/{Campaign.SplitTicks}";
        }
        if (cutMode != 4) return $"{cycle} · Cycle to Skim. Follow the moving ice cloud.";
        if (campaign.NearbyCloud() == null) return $"Fly inside the vapor ring. Brake with {BrakeKey}.";
        return Campaign.ScoopBlocker(campaign.Flagship) ?? $"Hold {BrakeKey} + {CutKey} in the ring for one second.";
    }

    private bool NeedsRefineryCash => campaign.At(Catalog.Home).Port is { Owner: Banner.Freehold } home &&
        !home.Has(Facility.Refinery) && campaign.Credits < campaign.FacilityBuildPrice(Catalog.Home, Facility.Refinery);

    private Ship? UncrewedShip() => campaign.State.Ships.FirstOrDefault(s => s.Alive && s.Banner == Banner.Freehold &&
        s.Id != campaign.Flagship.Id && s.Crew < s.RequiredCrew);

    private Sector? AcquisitionTarget() => campaign.State.Sectors.Where(s =>
        s.Port is { Owner: not Banner.Freehold } port && campaign.Charted(s.Id) && !campaign.IsDeadspace(s.Id) &&
        campaign.Between(Banner.Freehold, port.Owner) != Relation.War && s.HostileSeconds <= 0 &&
        campaign.GetCommercialInfluence(s.Id) >= 100 && BordersFreehold(s.Id))
        .MaxBy(s => s.Port!.Has(Facility.Relay) ? s.Port.Stock.Cells : -1);

    private bool BordersFreehold(SectorId sector)
    {
        foreach (var neighbor in campaign.Network.Neighbors(sector))
            if (campaign.At(neighbor).Port?.Owner == Banner.Freehold) return true;
        return false;
    }

    private string DepartureStep()
    {
        var ship = campaign.Flagship;
        if (ship.Docked)
        {
            var kit = Catalog.Station(Facility.Relay);
            var cargo = AvailableConstructionCargo(ship);
            if (!cargo.Covers(kit.Cost) || cargo.Cells == kit.Cost.Cells)
                return $"Withdraw {kit.Cost.Alloy} alloy and {kit.Cost.Cells + 5} cells. Aboard {cargo.Alloy} and {cargo.Cells}.";
            if (campaign.Credits < kit.Price) return $"Keep {kit.Price} cr for a relay. Earn cash or redeem awards.";
            if (controllerActive && deck == Deck.Atlas)
                return $"{PadLabel(Buttons.RightShoulder)} finds the next claim step. {PadLabel(Buttons.A)} selects it.";
            return $"Undock with {DockKey} from Pilot. Open Atlas and pick an empty site.";
        }
        if (laneLocked) return $"Fly to the gate. Press {(controllerActive ? FlightKey(Buttons.B) : Shortcut(Bind.Jump))} to jump.";
        return "Atlas · Claims · Pick a nearby empty dot. Plot Claim Course.";
    }

    private string? LoadKitFocus()
    {
        if (deck != Deck.Station) return "STATION F4";
        if (service != ServicePage.Exchange) return "EXCHANGE";
        var kit = Catalog.Station(Facility.Relay);
        var cargo = AvailableConstructionCargo(campaign.Flagship);
        var mat = cargo.Alloy < kit.Cost.Alloy ? Material.Alloy : Material.Cells;
        if (mat == Material.Cells && cargo.Cells > kit.Cost.Cells) return campaign.Credits >= kit.Price ? "DEPART BERTH" : "CHARTERS F3";
        if (commodity != mat) return $"SELECT {MaterialLabel(mat)}";
        var need = (mat == Material.Alloy ? kit.Cost.Alloy : kit.Cost.Cells + 5) - cargo[mat];
        var lot = need >= 5 ? 5 : 1;
        if (maxMarketLot || marketQuantity != lot) return $"{lot}T";
        return "WITHDRAW";
    }

    // Focus never executes an order. Confirmation is always a separate press.
    private string GuidedDispatchTarget => orderDuty != Duty.Mine ? "MINE"
        : !sellFleetCargo && DraftModeForDuty == OrderMode.Recurring ? "EXCHANGE SETTLEMENT"
        : "TRANSMIT ORDER";

    private bool IsSupplyDraft => !sellFleetCargo && (orderDuty == Duty.Mine && orderMaterial is Material.Ice or Material.Silica or Material.Ore ||
        orderDuty == Duty.Haul && orderMaterial == Material.Cells);

    private static string RegistryLabel(Ship ship) => $"{ship.Name.ToUpperInvariant()} / {ship.Crew}/{ship.RequiredCrew}";

    private int? GuidedFocus()
    {
        if (!CanShowLesson) return null;
        var next = CurrentLesson();
        if (deck == Deck.Charter && !operationsOpen && !campaign.CanFileRatification &&
            (charterRewardAward == Campaign.WakeAward || next == 12 && campaign.Credits < Catalog.Station(Facility.Relay).Price) &&
            charterRewardAward >= 0 && !campaign.CharterRewardSettled(charterRewardAward))
            return FirstRewardChoice(hotspots);
        string? target = next switch
        {
            28 when deck != Deck.Fleet => "FLEET F2",
            28 when fleetAux != FleetAux.Officers => fleetAux == FleetAux.None ? "FLEET COMMAND" : "OFFICERS",
            28 when reviewingCaptain != null => "CONFIRM CAPTAIN TRANSFER",
            28 when campaign.State.Governance?.Officers.Any(o => o.Role == OfficerRole.Captain) == true => "REVIEW CAPTAIN TRANSFER",
            28 => $"CAPTAIN · {Campaign.OfficerRecruitCost} CR",
            24 when HasMarketReport && UninsuredCarrier == null => deck == Deck.Station && freightBoard &&
                WorkingCarrier == null ? "SIGN FREIGHT CONTRACT" : GuideButton,
            35 when deck == Deck.Fleet && orderDuty is Duty.Patrol or Duty.Escort => "TRANSMIT ORDER",
            34 when deck == Deck.Fleet && IsSupplyDraft && campaign.Find(selectedShip)?.Order != FleetOrderDraft() =>
                "TRANSMIT ORDER",
            34 when deck == Deck.Station && service == ServicePage.Facilities && stationOpenSector &&
                selectedSector == ConstructionPort().Id => ConstructionFocus(),
            34 or 35 => GuideButton,
            >= 24 when deck != Deck.Charter => "CHARTERS F3",
            >= 24 when !operationsOpen => "COMPANY OPERATIONS",
            >= 24 when operationsTab != LessonOperationsTab(next) => OperationsTabs[LessonOperationsTab(next)],
            30 => campaign.State.TechnologyProjects?.Any(t => t.Active) == true ? GuideButton : "START EXTRACTION RESEARCH",
            31 => "SIGN 2-PERIOD CELLS AGREEMENT",
            32 => campaign.State.PhaseFive?.Reconstructions is { Count: > 0 } ? GuideButton : "PLAN RECONSTRUCTION IN PLACE",
            33 => GuideButton,
            24 => HasMarketReport ? "BIND HAULER POLICY" : "PUBLISH CELLS REPORT",
            25 => campaign.DiscoverySites.Any(s => s.Status == DiscoveryStatus.Reported) ? "VERIFY SITE" : "LAUNCH PROBE",
            26 => "TRAIN SKILLED WORKER",
            27 => "CONFIGURE PURCHASES DELEGATION",
            29 => "SELECT OPEN-SECTOR AMBITION",
            5 => deck != Deck.Station ? "STATION F4" : service == ServicePage.Exchange ? "SELL HOLD" : "EXCHANGE",
            6 when deck != Deck.Charter => "CHARTERS F3",
            7 when deck != Deck.Station => "STATION F4",
            7 => service != ServicePage.Fittings ? "FITTINGS" : slot != Slot.Hold ? "HOLD" : "INSTALL",
            8 when deck != Deck.Station => "STATION F4",
            8 => service == ServicePage.Shipyard ? "ORDER ON SLIPWAY" : "SHIPYARD",
            9 or 20 when deck == Deck.Station && service == ServicePage.Shipyard &&
                campaign.At(selectedSector).Port?.LastLaunchedHull is { } id &&
                campaign.Find(id) is { Alive: true } ship && ship.Crew < ship.RequiredCrew => $"MANAGE {ship.Name}",
            9 or 20 when deck == Deck.Fleet && UncrewedShip() is { } recruit && selectedShip != recruit.Id =>
                RegistryLabel(recruit),
            9 => deck == Deck.Fleet ? "RECRUIT CREW" : "FLEET F2",
            10 => deck == Deck.Fleet ? GuidedDispatchTarget : "FLEET F2",
            11 when NeedsRefineryCash && (campaign.State.Progress.Earned & ~campaign.State.Progress.Settled) != 0 =>
                deck == Deck.Charter ? null : "CHARTERS F3",
            11 or 13 when deck != Deck.Station => "STATION F4",
            11 or 13 when service != ServicePage.Facilities => "FACILITIES",
            11 => "BUILD REFINERY",
            12 when campaign.Flagship.Docked && deck != Deck.Atlas => LoadKitFocus(),
            14 when campaign.Flagship.Docked && campaign.Flagship.Sector != Catalog.Home && campaign.Flagship.Cargo.Cells > 0 =>
                deck != Deck.Station ? "STATION F4" : service != ServicePage.Exchange ? "EXCHANGE" :
                commodity != Material.Cells ? $"SELECT {MaterialLabel(Material.Cells)}" : !maxMarketLot ? "MAX" : "STORE",
            14 or 15 when deck == Deck.Fleet && IsSupplyDraft =>
                campaign.Find(selectedShip)?.Order == FleetOrderDraft() ? GuideButton : "TRANSMIT ORDER",
            14 or 15 when NeedsRelayIce => GuideButton,
            14 when campaign.Flagship.Cargo.Cells == 0 => GuideButton,
            15 => deck == Deck.Fleet ? "AUTO-SUPPLY LOCAL RELAY" : "FLEET F2",
            18 when deck == Deck.Atlas && postureDraft is { Target: Relation.Trade, Embassy: false } => "AUTHORIZE",
            18 when TradePartner() != null => GuideButton,
            18 when deck != Deck.Atlas => "ATLAS TAB",
            18 when campaign.At(selectedSector).Port is { Owner: not Banner.Freehold } other &&
                campaign.Between(Banner.Freehold, other.Owner) == Relation.Neutral => "REVIEW TRADE",
            20 when UncrewedShip() != null => deck == Deck.Fleet ? "RECRUIT CREW" : "FLEET F2",
            20 when campaign.Flagship.Sector != Catalog.Home && (deck != Deck.Station || selectedSector != Catalog.Home) => GuideButton,
            20 when deck != Deck.Station => "STATION F4",
            20 => service == ServicePage.Shipyard ? "ORDER ON SLIPWAY" : "SHIPYARD",
            21 when deck != Deck.Fleet => "FLEET F2",
            22 when deck == Deck.Fleet && IsSupplyDraft && campaign.Find(selectedShip)?.Order != FleetOrderDraft() =>
                "TRANSMIT ORDER",
            22 or 23 when campaign.State.RatificationRecord == null && RelayCrisis => deck == Deck.Fleet ? "INDUSTRIAL LEVERAGE" : "FLEET F2",
            22 when WakeNeedsMaintenance => GuideButton,
            12 or 14 or 22 when deck != Deck.Atlas => "ATLAS TAB",
            22 when LowRelay()?.Port?.Stock.Cells <= 2 => GuideButton,
            22 when postureDraft is { Embassy: true } => "ACQUIRE PORT · INFLUENCE 100/100",
            22 when AcquisitionTarget() is { } port => port.Id == selectedSector ? "OPEN EMBASSY" : campaign.Spec(port.Id).Name,
            12 or 22 when layer != ChartLayer.Claims => "CLAIMS",
            12 or 22 when IsOpenClaimAnchor(campaign.At(selectedSector)) && selectedSector != campaign.Flagship.Sector => "PLOT CLAIM COURSE",
            12 or 22 when AdjacentSite() is { } site => campaign.Spec(site.Id).Name,
            23 when campaign.State.RatificationRecord != null => GuideButton,
            23 when deck != Deck.Charter => "CHARTERS F3",
            23 when campaign.CanFileRatification => "CLAIM BLUEPRINT",
            23 when operationsOpen => "BACK TO CHARTERS",
            23 when branch != Branch.Security => "SECURITY",
            23 when charterRewardAward >= 0 && !campaign.CharterRewardSettled(charterRewardAward) => null,
            23 when campaign.State.Progress.CorridorProof == null => "PLEDGE RESERVE ENDURANCE",
            23 => GuideButton,
            _ => null
        };
        // A missing or blocked recommendation must never focus a different purchase.
        if (target == null) return null;
        var found = hotspots.FindIndex(h => h.Enabled && h.Label == target);
        return found >= 0 ? found : hotspots.FindIndex(h => h.Label == GuideButton);
    }

    private const string GuideButton = "OPEN CURRENT LESSON";

    private string CurrentLessonTitle(int index) =>
        index == 23 && campaign.State.RatificationRecord != null ? "Training complete" : $"{index + 1:00}  {Lessons[index]}";

    private void DrawGuideButton(int x, int width, int index)
    {
        var name = CurrentLessonTitle(index);
        var key = controllerActive ? KeyWidth(PadLabel(Buttons.Y)) + 8 : 0;
        Control(new(x, 84, width, 25), GuideButton, () => OpenTraining(), style: ControlStyle.Item, visible: "", accessibleText: name);
        var title = Trim(name, width - 14 - key, 15);
        draw.Text(title, x + 4, 88, 15, Ink.Text);
        if (key > 0) Keycap(PadLabel(Buttons.Y), x + 12 + (int)draw.Body.Measure(title, 15), 85, Ink.Text);
    }

    private void DrawMissionStrip()
    {
        var helm = deck == Deck.Cockpit && showHelmLessonStrip;
        if (!CanShowLesson && !helm) return;
        var index = CurrentLesson();
        draw.Rect(0, 84, Width, 25, Instrument);
        if (helm) DrawTrimmed(CurrentLessonTitle(index), 40, 88, 300, 15, Ink.Text);
        else DrawGuideButton(36, 306, index);
        var step = MissionStep(index);
        DrawTrimmed(step, 350, 88, 700, RibbonTextSize(step, 700, 15), Ink.Text);
        if (helm)
        {
            var keys = controllerActive ? $"{PadLabel(Buttons.Start)} then {PadLabel(Buttons.Y)}" : $"{Shortcut(Bind.Back)} then Tutorial";
            DrawTrimmed($"{keys} for details", 1054, 88, 355, 14, Ink.Dim);
            ProbeStrip(CurrentLessonTitle(index), step, $"{keys} for details");
            return;
        }
        var canFocus = PrimaryActionIndex() >= 0;
        var hint = !controllerActive ? MissionProgress(index) : canFocus
            ? $"{PadLabel(Buttons.Y)} lesson · {PadLabel(Buttons.RightShoulder)} focus · {PadLabel(Buttons.A)} confirm"
            : $"{PadLabel(Buttons.Y)} lesson · LS cursor · {PadLabel(Buttons.A)} select";
        DrawTrimmed(hint, 1054, 88, 355, RibbonTextSize(hint, 355, 14), Ink.Dim);
        ProbeStrip(CurrentLessonTitle(index), step, hint);
    }
}

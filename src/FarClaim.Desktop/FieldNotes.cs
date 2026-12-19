using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool fieldNotes;
    private bool CanShowLesson => settings.GuidedCampaign && practice == null &&
        deck is Deck.Station or Deck.Fleet or Deck.Charter or Deck.Atlas;

    // The two pages share lessonIndex. Notes explain a decision, never award a milestone.
    private (string Concept, string Try, string Check) FieldNote(int index)
    {
        var p = campaign.State.Progress;
        var ship = campaign.Flagship;
        var home = campaign.At(Catalog.Home).Port;
        var relay = Catalog.Station(Facility.Relay);
        var cargo = AvailableConstructionCargo(ship);
        var terms = campaign.QuoteRatification(campaign.State.RatificationPath);
        return index switch
        {
            0 => ("Your ship is the small craft in the centre. A tonne (t) measures cargo. Credits (cr) pay for supplies.",
                $"Turn toward a rock. Let go and watch your speed. Hold {BrakeKey} until it falls. Use {ScanKey} to reveal the contents of nearby rocks.",
                $"You surveyed {p.Surveyed} rocks. A survey finds material. It does not put it in your ship."),
            1 => ("The mining beam goes straight out of the nose. The stick for guns cannot turn it.",
                $"Come closer until the brackets thicken. Brake. Turn in place and hold {CutKey}. If you cut a hole, turn toward a solid edge. Rest when hot.",
                $"{p.HandMined} t mined by hand. Check that the rock breaks and pieces drift away."),
            2 => ("The tractor is an automatic pickup. Farther pieces stay in space even after you break the rock.",
                "Pass slowly over one loose piece. Look at the cargo gauge before and after. If it stays still, get closer or make room.",
                $"{p.Collected} t collected. Your ship now carries {ship.Payload} t."),
            3 => ("One sale can take several trips. Your hold is the storage space aboard this ship.",
                "Try a second rock. Watch the temperature and leave braking room. Ore can earn credits now or become building materials later.",
                $"{p.Sold} t sold. You still need to load {TonsToLoad} t for the first sale."),
            4 => ("Docking ties the ship to a station. Passing through the ring at speed is unsafe.",
                $"Approach the ring, brake and wait for the dock prompt. Use {DockKey} once. If the station screen opens, you made it.",
                ship.Docked ? "Docked. Read the port name before trading." : "Still in flight. Check both speed and distance."),
            5 => ("Exchange sells to other people. Store puts goods in your own depot. Withdraw loads them back onto the ship.",
                "Compare the bid with your cargo. Sell Hold trades the load. A buyer with too little money or space can refuse it. Check Atlas markets for another buyer.",
                $"You have {campaign.Credits} cr. Sold {p.Sold} t so far. A change in the balance confirms payment."),
            6 => ("Charters are milestones. Unfiled means you can still claim a reward. Some rewards use the same budget.",
                "Select Passage. Review the Wake award. Cash pays wages now. A blueprint changes what you can build. A freight offer requires a delivery. Read the terms before choosing.",
                "Check the settled stamp. Later, redeem other earned awards to fund expansion."),
            7 => ("Fittings change one ship. A design saves a combination for later. Heavier parts slow acceleration and can exceed the core's power budget.",
                "Dock. Select your pilot ship in Fittings. Compare Hold modules. A Pannier frame gives room for building supplies. Check the power and credit totals before fitting.",
                $"Installed changes recorded: {p.Refit}. Keep cash for the next payday."),
            8 => ("A shipyard consumes depot alloy and credits. A slipway is a construction slot. A queued order is not yet a ship.",
                "Order a Wren. If it stalls, check the required material and deliver it to this depot. For a replacement fleet, squadrons can order reinforcements from saved designs.",
                $"Commissioned {p.Commissioned}. Watch for launch and a new entry in Fleet."),
            9 => ("Crew fly the ship. Officers improve a crew or station. Neither replaces the other.",
                "Select the new ship in Fleet. Check the hire price and recurring wages. Later, try a captain on a miner or a station chief at your refinery. Review their task and posting.",
                $"Crew hired: {p.CrewHired}. An uncrewed ship cannot work. A crew on standby still needs orders."),
            10 => ("The work sector is where the ship mines. The receiver is where it unloads. A draft waits for your approval.",
                "Pick Mine, Ore and Wake for both stops. Select Exchange to earn money. Transmit once. A ship waiting on a buyer may need a different port or a switch to Depot.",
                $"Crew delivered {p.Delivered} t. Check the receipt. Selling makes money while depot delivery builds stock."),
            11 => ("A refinery makes alloy from ore and flux cells from fuel ice. A depot is your warehouse. Market stock belongs to the seller.",
                "Build the refinery at Wake. Send a miner to bring ice to the Wake depot. Switch the cargo to ore when alloy runs low. Keep another ship selling for wages.",
                $"Wake depot now has {home?.Stock.Ore ?? 0} ore, {home?.Stock.Ice ?? 0} ice, {home?.Stock.Alloy ?? 0} alloy and {home?.Stock.Cells ?? 0} cells."),
            12 => ("Relays claim sectors for your company. Seven connected, powered claims can win the campaign. Dots are sectors. Lines are jump lanes. A gate takes you one hop. You need fuel and a route through friendly or accessible space.",
                $"Before leaving, withdraw {relay.Cost.Alloy} alloy and more than {relay.Cost.Cells} cells. In Atlas choose a neighbouring empty dot and Plot Claim Course. Undock and fly to the gate.",
                $"Aboard and available: {cargo.Alloy} alloy, {cargo.Cells} cells. Keep {relay.Price} cr for construction."),
            13 => ("The Freehold is your company. A relay claims its sector and links it to neighbouring relays. Empty sites and occupied ports work differently.",
                $"At a vacant site build with {relay.Cost.Alloy} alloy, {relay.Cost.Cells} cells and {relay.Price} cr. At an occupied site review the Embassy. Peaceful neighbours build influence. At 100, try Acquire Port.",
                "Check ownership in Atlas. An acquired port may still need a relay. Inspect Facilities."),
            14 when ship.Cargo.Cells > 0 && ship.Sector != Catalog.Home => ("A finished relay still needs power. Ship fuel pays for jumps. Depot cells charge the relay.",
                "Dock at the new station. Select Flux cells in Exchange, choose Max and Store. Storage still works if trading is offline. Leave the cells there and watch for the link.",
                $"Stored locally: {campaign.Local.Port?.Stock.Cells ?? 0} cells. Hold the sector for {Campaign.ClaimThresholdSeconds} seconds after charging. Check Atlas for progress."),
            22 or 23 when RelayCrisis => ("During the hold, relays drain 50% faster. A rival also jams one relay for three seconds each minute. If links fail the hold can fall back to zero.",
                "In Fleet, check Corridor Crisis. Tactical Steel uses defenses already in place. Industrial Leverage settles with a treaty, stock or credits. Check the price before committing.",
                "The crisis panel closes on resolution. Refill low depots in Company Plan. Recheck the two pledged recharges in Security."),
            22 when WakeNeedsMaintenance => ("A level II or III refinery can slow to 60% output even with plenty of ice. The port needs money, one alloy and one silica every 120 seconds.",
                "Open Company Plan. Send a miner for the missing material. Store it at Wake instead of selling it. Check the previous order first. Wake Shipyard shows the upkeep bill.",
                $"Wake depot · {home!.Stock.Silica} silica, {home.Stock.Alloy} alloy. Next upkeep in {Math.Max(1, 120 - home.Processing.UpkeepSeconds)} s. Keep a miner on ice."),
            14 or 15 or 22 when NeedsRelayIce && IceWorker() is { } worker =>
                ($"{worker.Name} is already assigned to bring ice to Wake. Check its status before replacing the order. A refinery needs two tonnes of ice per cell.",
                $"Open Company Plan. Keep one crew selling ore. Hire a spare Wren to haul cells. Wait in a docked console with {WaitKey}. Expand Wake under Facilities if demand outpaces its refinery.",
                $"{worker.Name} · {worker.Status}. Wake has {home?.Stock.Ice ?? 0} ice and {home?.Stock.Cells ?? 0} cells. A donor needs at least {DepotHaulReserve + 1} cells to send one."),
            14 => ("Fuel in the ship pays for jumps. Cells in a depot power the relay. A dark relay breaks the route beyond it.",
                "Dock at the relay. Open Exchange and Store flux cells. Use Atlas Routes to check supply and inbound shipments. Check reserve floors if the depot will not release stock.",
                $"Connected now: {ribbonClaims} of seven. Keep cells in a second linked depot after its first recharge."),
            14 or 15 or 22 when NeedsRelayIce => ("A hauler leaves ten cells with its donor. Wake needs more ice to make spare cells. Its refinery turns two tonnes of ice into one cell.",
                "Open the ice draft above. Check which miner would change jobs. Transmit Order sends ice to the depot instead of earning money. Let a load arrive, then check Wake’s stock.",
                $"Wake has {home?.Stock.Cells ?? 0} cells and {home?.Stock.Ice ?? 0} ice. Above {DepotHaulReserve} cells, try a haul. Use Company Plan to draft more mining and supply orders."),
            15 => ("Haul carries your stock. A contract carries a customer's goods to a named buyer before a deadline. Collateral holds some of your money.",
                "Open a cell haul draft and check the receiver. If no draft is ready, wait for an empty crewed ship or set Haul in Fleet. Transmit and wait for unloading. A mining sale does not count.",
                $"Haul deliveries: {p.HaulDeliveries}. Trade profit: {p.TradeProfit} cr. Check the margin after travel and crew costs."),
            16 => ("Bulk breaks rock. Trace follows valuable seams. Pulse splits a core. Different tools can recover different resources from the same rock.",
                "Scan a fresh rock. Switch to Trace and follow a rich vein. Try Pulse on a core. In Mining, inspect deep deposits and mark a seam before placing a bore at a relay.",
                $"Assay count: {p.Assayed}. Cores split: {p.CoresSplit}. Check what entered the hold."),
            17 => ("A scanned ice rock has a moving vapor cloud. The cutter can collect ice there without shattering the rock.",
                $"Enter the cloud slowly with space in the hold. Brake below {Campaign.SkimSpeed} u/s. Hold the cutter in Skim for a second. Mining lets you choose fuel or cargo.",
                $"Condensed {p.Condensed} t. Ice converted aboard cannot also be delivered to the refinery."),
            18 => ("The Charter Office lists victory paths. A trade treaty opens access. It does not give you the other port. War risks your ships and closes trade.",
                "Open a trade review here or under Company Operations → Diplomacy. Check costs and routes before authorizing. In a battle, face the target and fire in bursts. Use the gun reticle to check aim.",
                $"{terms.Name} · {terms.Requirement} Treaties signed: {p.Treaties}. Hostiles defeated: {p.Defeated}."),
            19 => ("A contested relay has enemies nearby. Adding cells alone cannot clear it. A battery protects a station. A patrol protects the sector.",
                "Select a crewed ship in Fleet. Choose Patrol at your relay or Escort for a hauler. Check its weapons and transmit. Review drone and wing orders. Board a disabled hostile with spare crew.",
                $"Raids won: {p.RaidsWon}. Captures: {p.Captures}. Check shields, hull, repair costs and retreat routes."),
            20 => ("A fleet needs a mix of jobs. More ships increase payroll. Idle crews cost money. Damaged ships need a path to repairs.",
                "Use the yard and Fleet again. Keep one miner earning cash, one feeding fuel ice to the refinery and a hauler delivering cells. Check fuel and assign protection.",
                $"{campaign.AssessCorridor().Crewed} of five crewed. Compare recurring income with wages before adding another hull."),
            21 => ("Every completed fleet delivery counts. A planned shipment or your own cargo does not. A full receiver can stall the entire chain.",
                "Inspect a stalled ship. Check stock, reserve, fuel, buyer access and space in that order. Compare recurring orders with Deliver Once. Check the new receipt after a change.",
                $"{p.Delivered} t delivered by crew. Review company policies and doctrine before committing operational data."),
            22 => ("Victory counts a single connected group. A gap can cut off several sectors. Check supply, enemy presence and adjacency separately.",
                "At 100 influence, acquire peaceful neighbours through their Embassy. Stock dark ports using Company Plan. Expand Wake to process ice faster. Watch crisis alerts for extra drain.",
                $"Currently linked: {ribbonClaims}/7. Current hold: {p.CampaignHolds}/{terms.HoldSeconds} seconds."),
            24 when HasMarketReport && !LessonMet(24) && WorkingCarrier is { } carrier =>
                ($"{carrier.Name} has a timed freight contract. Hull loss only. From 200 cr declared value, subtract 20 cr deductible. The payout cannot exceed the insurance reserve, including your premium.",
                UninsuredCarrier != null ? "Review the premium and maximum payout under Freight. Choose Bind Hauler Policy before delivery. Check the policy and watch the ship in the freight office."
                    : carrier.Id == campaign.Flagship.Id ? "Use the freight office to load at the supplier. Fly to the buyer, dock and deliver the reserved lot before the deadline."
                    : $"The crew handles pickup and delivery. Let time run. Hold {WaitKey} in Station while docked to speed up. Check the deadline in the freight office.",
                "A successful delivery pays the contract and returns the bond. A late delivery can cost the bond. Hull insurance will not reimburse it."),
            24 when HasMarketReport && !LessonMet(24) =>
                ("Your report records a price. A contract reserves one shipment. A repeating agreement or a depot haul cannot be insured here.",
                "Open the freight office. Check carrier, cost and deadline. Sign a contract, then reopen this lesson immediately to insure it. A crew handles the trip. Your own ship needs manual pickup and delivery.",
                "No offer? Visit more buyers, keep a crewed ship fueled with free space and check again as depots run low. A funded request needs an accessible supplier with stock."),
            24 => ("A report records a price at a point in time. Agreements commit you to repeat deliveries. A missed deadline puts collateral at risk.",
                "Charters → Company Operations → Freight. Publish a cells report. Compare it with current prices before acting. Check the payment, deadline and route before accepting a job.",
                "Look for the report and its age. Insurance covers a named risk on a signed freight contract. Check the premium and what counts as a claim before binding a policy."),
            25 => ("A probe creates a lead. Verification reveals choices. Claiming a site can reserve it for work or transfer the find.",
                "Open Discovery in Company Operations. Launch a probe if there is no lead. Verify the site. Read the outcome before claiming it. If it says Reserved, choose Work Site.",
                "Check remaining units and artifact custody before relocating a find. Starting extraction research also counts. Inspect the lab, resources and project before committing."),
            26 => ("Civilian buyers pay from their own fund. A queued order reserves money while waiting for stock. Workers and maintenance keep local production running.",
                "Company Operations → Industry. Keep Wake supplied. Train one skilled worker for 60 credits. Check employment and the local fund before ordering cells for civilian supply.",
                "Check skilled workers and filled orders. Deliver missing cells before an order expires. Watch waste and wear. A foreign commission or a joint project also ties up materials."),
            27 => ("A treaty governs access between companies. An embargo can cut off your own supply. A delegation limits what your staff may spend.",
                "Company Operations → Diplomacy. Review dependence on imported cells. Configure purchases to cap spending at 200 credits and protect 100 credits.",
                "Check the response before trusting a budget. Review standing and obligations before choosing a sponsor. Mediation and restitution can help after a dispute."),
            28 => ("A captain leads a ship. A station chief runs a port. Experience goes with the officer, so a transfer can weaken an old assignment.",
                $"Fleet → Command → Officers. Recruit a captain for {Campaign.OfficerRecruitCost} credits if needed. Review and confirm a posting on a ship. Assigning a chief to an owned port also counts.",
                "Check the posting and loyalty. Company Operations → People handles civilians. Reserve housing before evacuation, dispatch transport and review reconstruction at the affected settlement."),
            29 => ("Ratification keeps your company in open play. A new ambition commits resources to a longer project. Resolve emergencies before expanding.",
                "Company Operations → Frontier. Check settlements and keep 100 credits spare. Select an open-sector ambition. While time runs, it spends one funded credit per second for one point of work.",
                "Contain incidents before they spread. A stripper needs service and unloading. A drydock reserves inputs. A paired gate needs both ends and access rights for crossings."),
            30 => ResearchNote(),
            31 => ("A repeating agreement funds demand. Each period reserves payment. A carrier must still deliver the material.",
                "Open Freight. Review the two-period cells agreement. It needs two owned ports and 40 credits for each period. Sign once. Check Fleet for a matching haul from Wake.",
                "Check the booked count and the actual receipts separately. A blocked lane can leave a funded delivery outstanding."),
            32 when campaign.State.PhaseFive?.Reconstructions?.LastOrDefault() is { } works =>
                ($"Rebuilding {Catalog.Sector(works.Sector).Name} · {works.CompletedWork}/{works.TotalWork} work done. Housing comes before power, repairs, returning workers and production.",
                "Let time pass. Keep an eye on your routes and wait for the completion notice. The work is funded. You do not need another schedule.",
                "Check the completed schedule in People, then inspect prosperity and essential cover in Industry."),
            32 => ("Rebuilding in place restores services and housing. Evacuation instead needs transport and reserved housing at another port.",
                "Under People, choose Plan Reconstruction in Place. This funds 150 credits at Wake. Wait for the crew to finish. There is no need to report displacement.",
                "If people must leave, check housing and transport before reserving seats. After departure, compare arrivals with assignments."),
            33 when FinishedAmbition is { } project => (AmbitionReceipt(project),
                "You chose the project in Frontier. Each second it spent one credit from its own budget. No extra order was needed. Construction uses a different budget and needs your approval at each stage.",
                $"The project still holds {project.FundedCredits} cr. Check Frontier for the regional winners and losers."),
            33 => ("Sponsoring a project commits cash. Work takes time. The charter stays ratified while your region changes.",
                "In Frontier, each second of work spends one funded credit and adds one point. If a project stalls, check its funding and the reason shown. Check incidents before expanding.",
                "A completed project names winners and losers. Contain a shortage or storm before it spreads. Purging affects the selected sector."),
            34 => ConstructionNote(),
            35 => ("Repelling a raid is different from ordering protection. A patrol watches sectors. An escort follows another ship.",
                "Review the Fleet draft. Pick a crewed ship you can spare. Patrol the same sector twice to hold it, or set two ends to alternate. Transmit replaces the old job. An escort also counts.",
                "Confirm the live order. Check shields, weapons and fuel. In battle turn the nose for fixed guns and aim rotating weapons inside their arc. Fire in bursts. Board disabled ships with spare crew."),
            _ => ("The hold and the proof are separate. Reserve Endurance witnesses two actual relay recharges. Frontier Delivery tracks two cells from a specific depot.",
                "In Charters choose Security. Pledge once. For reserves, stock both ports and wait. For delivery, withdraw the pledged cells at the source, store them at the destination and wait for a recharge.",
                campaign.State.RatificationRecord != null ? "Continue Playing keeps the same company. File the reward and explore Open Sector projects, crises and paired gates." : MissionStep(23))
        };
    }

    private Ship? IceWorker() => campaign.State.Ships.FirstOrDefault(s => s.Alive && s.Banner == Banner.Freehold &&
        s.Id != campaign.Flagship.Id && s.Order is { Duty: Duty.Mine, Material: Material.Ice, SettleAtExchange: false } &&
        s.Order.Destination == Catalog.Home && s.Crew >= s.RequiredCrew);

    private Ship? CellCarrier(SectorId at) => campaign.State.Ships.FirstOrDefault(s => s.Alive &&
        s.Banner == Banner.Freehold && s.Id != campaign.Flagship.Id && s.Crew >= s.RequiredCrew &&
        s.Order is { Duty: Duty.Haul, Material: Material.Cells, SettleAtExchange: false } && s.Order.Destination == at);

    private bool NeedsRelayIce => campaign.At(Catalog.Home).Port is { Owner: Banner.Freehold } home &&
        home.Has(Facility.Refinery) && !campaign.State.Sectors.Any(s =>
            s.Port is { Owner: Banner.Freehold, Stock.Cells: > DepotHaulReserve });

    private Sector? LowRelay() => campaign.State.Sectors
        .Where(s => s.Port is { Owner: Banner.Freehold } p && p.Has(Facility.Relay))
        .MinBy(s => s.Port!.Stock.Cells * 20 + s.Port.SupplySeconds);

    // Prepare ordinary editable orders. Only the Fleet screen can transmit them.
    private (Ship Ship, Order Order)? SupplyDraft()
    {
        if (LowRelay() is { } low && CellCarrier(low.Id) is { } active)
            return (active, active.Order);
        if (!NeedsRelayIce && LowRelay() is { } destination && SuggestRelaySupply(destination).Plan is { } haul)
            return (haul.Ship, haul.Order);
        if (!NeedsRelayIce) return null;
        return MineDraft(Material.Ice, false);
    }

    private Sector? AdjacentSite() => campaign.State.Sectors.FirstOrDefault(s => IsOpenClaimAnchor(s) &&
        campaign.Charted(s.Id) && BordersFreehold(s.Id) && campaign.CanPilotJump(campaign.Flagship.Sector, s.Id));

    // Open an existing screen with the relevant item selected. No order, pledge,
    // purchase or treaty is made by reading a note or following its link.
    private (string Label, Action Visit) LessonDestination(int index)
    {
        var ship = campaign.Flagship;
        (string, Action) Station(ServicePage page, SectorId sector) =>
            ($"{Catalog.Sector(sector).Mark} · {page.ToString().ToUpperInvariant()}", () =>
            {
                selectedSector = sector;
                service = page;
                if (page == ServicePage.Fittings)
                {
                    SelectShip(ship);
                    SelectSlot(Slot.Hold, ship.Fit.Hold);
                }
                Navigate(Deck.Station);
            });
        (string, Action) Chart(SectorId sector, ChartLayer chart, bool embassy = false) =>
            ($"{Catalog.Sector(sector).Name} · {(embassy ? "Embassy" : chart)}", () =>
            {
                ChooseAtlasLayer(chart);
                Navigate(Deck.Atlas);
                SelectChartSector(sector);
                if (embassy && campaign.At(sector).Port is { Owner: not Banner.Freehold } port)
                    OpenEmbassy(sector, port.Owner);
            });

        if (index == 34)
        {
            var build = Station(ServicePage.Facilities, ConstructionPort().Id);
            return (build.Item1, () => { build.Item2(); stationOpenSector = true; });
        }
        if (index is 28 or 35 && CharterLockReason == null && FleetLockReason != null)
            return Station(ServicePage.Shipyard, Catalog.Home);
        if (index == 35 && FleetLockReason == null)
        {
            var guard = campaign.State.Ships.Where(CanSuggestWorker)
                .OrderBy(s => s.Order.Duty != Duty.Standby)
                .ThenBy(s => s.Hull is not (Hull.Escort or Hull.Frigate or Hull.Capital))
                .ThenByDescending(s => s.Id.Value).FirstOrDefault();
            if (guard == null || LessonMet(35)) return ("FLEET", () => Navigate(Deck.Fleet));
            return ("PATROL DRAFT", () => ReviewWork(guard, new Order(Duty.Patrol, Catalog.Home, Catalog.Home)));
        }
        if (index == 28 && FleetLockReason == null) return ("OFFICERS", () =>
        {
            Navigate(Deck.Fleet);
            fleetAux = FleetAux.Officers;
        });
        if (index == 24 && HasMarketReport && !LessonMet(24) && UninsuredCarrier == null)
            return ("FREIGHT OFFICE", () => OpenFreightOffice(WorkingCarrier));
        if (index >= 24 && CharterLockReason == null)
        {
            var tab = LessonOperationsTab(index);
            return (OperationsTabs[tab], () =>
            {
                Navigate(Deck.Charter);
                operationsOpen = true;
                operationsTab = tab;
            });
        }
        if (index is 22 or 23 && RelayCrisis && FleetLockReason == null)
            return ("FLEET · CRISIS", () => Navigate(Deck.Fleet));
        if (index is 6 or 23 && CharterLockReason == null) return (index == 6 ? "PASSAGE" : "SECURITY", () =>
        {
            branch = index == 6 ? Branch.Passage : Branch.Security;
            operationsOpen = charterCouncilOpen = false;
            charterRewardAward = -1;
            Navigate(Deck.Charter);
        });
        if (index is 16 or 17 && LessonRock(index) == null && NextBelt(index) is { } belt)
            return Chart(belt.Id, ChartLayer.Claims);
        if (index == 7) return Station(ServicePage.Fittings, ship.Sector);
        if (index == 8 || index == 20 && UncrewedShip() == null) return Station(ServicePage.Shipyard, Catalog.Home);
        if (index == 14 && ship.Docked && ship.Sector != Catalog.Home && ship.Cargo.Cells > 0)
            return Station(ServicePage.Exchange, ship.Sector);
        if (index == 11) return Station(ServicePage.Facilities, Catalog.Home);
        if (index is 5 or 12 && ship.Docked) return Station(ServicePage.Exchange, ship.Sector);
        if (index == 13 && campaign.Local.Port == null) return Station(ServicePage.Facilities, ship.Sector);
        if ((index == 15 || index == 14 && ship.Cargo.Cells == 0 ||
            index == 22 && LowRelay()?.Port?.Stock.Cells <= 2) && FleetLockReason == null && SupplyDraft() is { } draft)
            return (draft.Order.Duty == Duty.Mine ? "ICE DRAFT" : "CELL HAUL DRAFT", () => ReviewWork(draft.Ship, draft.Order));
        if (index is 9 or 10 or 15 or 19 or 20 or 21 && FleetLockReason == null) return ("FLEET", () =>
        {
            Navigate(Deck.Fleet);
            if (index is 9 or 20 && UncrewedShip() is { } hull) SelectShip(hull);
        });
        if (index == 18 && TradePartner() is { } partner)
            return ($"{Catalog.Faction(partner).ShortName} TRADE", () => ReviewTrade(partner));
        if (index is 13 or 22 && AcquisitionTarget() is { } market) return Chart(market.Id, ChartLayer.Claims, true);
        if (index is 14 or 22 && campaign.State.Sectors.FirstOrDefault(s =>
            s.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Relay) && !campaign.Supplied(s.Id)) is { } dark)
            return Chart(dark.Id, ChartLayer.Routes);
        if (index is 12 or 13 or 22)
        {
            var frontier = AdjacentSite();
            return Chart(frontier?.Id ?? ship.Sector, ChartLayer.Claims);
        }
        if (index == 14) return Chart(ship.Sector, ChartLayer.Routes);
        return ("PILOT", () => Navigate(Deck.Cockpit));
    }

    private const string LessonLink = "OPEN LESSON DESTINATION";

    private void DrawLessonLink(Rectangle box)
    {
        var showPlan = CanReviewCompany && (lessonIndex is 14 or 15 && campaign.Flagship.Cargo.Cells == 0 &&
            (NeedsRelayIce && IceWorker() != null || !NeedsRelayIce && SupplyDraft() == null) ||
            lessonIndex == 22 && !RelayCrisis && (WakeNeedsMaintenance ||
                LowRelay() is { Port.Stock.Cells: <= 2 } low && (CellCarrier(low.Id) != null || SupplyDraft() == null)));
        var destination = LessonDestination(lessonIndex);
        Control(box, LessonLink, () =>
        {
            if (showPlan) { ToggleCompanyPlan(); return; }
            LeaveTraining(false);
            destination.Visit();
        }, glyph: Mark.Pilot, tint: Cyan, visible: showPlan ? "OPEN COMPANY PLAN" : $"OPEN {destination.Label}",
            shortcut: controllerActive ? PadLabel(Buttons.RightShoulder) : null);
    }

    private void DrawFieldNotes()
    {
        var page = FieldNote(lessonIndex);
        Surface(new(104, 72, 1232, 750), Cyan);
        Section($"FIELD NOTES    /    {lessonIndex + 1:00} OF {Lessons.Length}", 152, 116, Cyan, Mark.Pilot);
        draw.Head(Lessons[lessonIndex], 150, 154, 42, Ink.Text);
        DrawLessonLink(new(823, 137, 453, 56));
        Section("WHAT IT MEANS", 152, 238, Ink.Amber, Mark.Pilot);
        DrawGuideParagraph(page.Concept, 154, 275, 1115, 18, Ink.Text);
        Section("TRY IT IN YOUR CAMPAIGN", 152, 389, Cyan, Mark.Pilot);
        DrawGuideParagraph(page.Try, 154, 426, 1115, 18, Ink.Text);
        Section("CHECK YOUR RESULT", 152, 563, Ink.Mint, Mark.Check);
        DrawGuideParagraph(page.Check, 154, 601, 1115, 17, Ink.Text);
        Control(new(151, 730, 265, 53), "PREVIOUS NOTE", () => lessonIndex--, lessonIndex > 0,
            disabledReason: lessonIndex > 0 ? null : "ALREADY AT THE FIRST NOTE");
        Control(new(438, 730, 265, 53), "NEXT NOTE", () => lessonIndex++, lessonIndex + 1 < Lessons.Length,
            disabledReason: lessonIndex + 1 < Lessons.Length ? null : "NO MORE NOTES");
        Control(new(729, 730, 550, 53), "BACK TO LESSON", () => { fieldNotes = false; focus = -1; },
            style: ControlStyle.Primary, primaryFocus: true, shortcut: controllerActive ? PadLabel(Buttons.B) : null);
    }
}

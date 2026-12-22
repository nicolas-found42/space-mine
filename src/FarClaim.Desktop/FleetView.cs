using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle FleetCommandAction = new(548, 139, 160, 40);
    private enum FleetFilter { All, Industry, Combat, Alerts }
    private enum FleetAux { None, Officers, Squadrons, Overheat, Tactics, Company, Tenders }
    private FleetFilter fleetFilter;
    private FleetAux fleetAux;
    private OrderMode draftOrderMode;
    private int draftOrderTons;
    private Hull squadronDraftHull = Hull.Escort;
    private int squadronDraftCount = 2;
    private int fleetSquadronOffset;
    private OfficerId? reviewingCaptain;
    private ShipId? reviewingCaptainShip;
    private OfficerTrait draftCaptainTrait = OfficerTrait.PrecisionCutter;
    private OfficerTrait draftChiefTrait = OfficerTrait.ChiefMetallurgist;
    private static readonly Rectangle[] FleetFilterTabs = [new(59, 270, 56, 28), new(121, 270, 114, 28), new(241, 270, 88, 28), new(335, 270, 78, 28)];
    private static readonly string[] FleetFilterLabels = ["ALL", "TRADE/MINE", "COMBAT", "ALERTS"];
    private const string OriginStockStatus = "Origin stock ";

    private bool FleetMatches(Ship ship) => fleetFilter switch
    {
        FleetFilter.Alerts => FleetAlert(ship),
        FleetFilter.Combat => ship.Order.Duty is Duty.Patrol or Duty.Assault or Duty.Escort || ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital,
        FleetFilter.Industry => ship.Order.Duty is Duty.Mine or Duty.Haul or Duty.Salvage || ship.Hull is Hull.Miner or Hull.Hauler or Hull.Dredger or Hull.Lighter or Hull.Surveyor,
        _ => true
    };

    private static bool AtStockTarget(Ship ship) => ship.Voyage == Voyage.Waiting && ship.Order is { Duty: Duty.Haul, StockTarget: > 0 } &&
        ship.Status.StartsWith("Holding ", StringComparison.Ordinal) && ship.Status.Contains(" stock target · ", StringComparison.Ordinal);

    private static bool IsStalled(Ship ship) => ship.Voyage == Voyage.Waiting &&
        !AtStockTarget(ship) && !Campaign.ExpectedAutonomyWait(ship);

    private static bool WaitingForDepotRoom(Ship ship) => ship.Voyage == Voyage.Waiting && IsCargoDuty(ship.Order.Duty) &&
        !ship.Order.SettleAtExchange && (ship.Status.StartsWith("Depot has no free space · ", StringComparison.Ordinal) ||
            ship.Status.Contains(" depot limit · ", StringComparison.Ordinal));

    private static bool FleetAlert(Ship ship) => ship.Posting is null && IsStalled(ship) ||
        ship.Withdrawal is not null || ship.HitPoints < ship.MaximumHull * .65f;

    private string StandingOrderStatus(Ship ship) => ship.Voyage != Voyage.Departing ? ship.Status :
        planningPaused ? "Order accepted · starts on resume" : "Order accepted · crew preparing";

    // The order lifecycle reported beside the selected ship. Stages follow the
    // physical trip: awaiting stock or room, reserved, loading, in transit,
    // unloading and delivered; blocked or cancelled states stay explicit.
    private static string FleetOrderLifecycle(Ship ship, bool routeBlocked, bool stockBlocked, bool depotWaiting,
        bool atStockTarget)
    {
        if (ship.Withdrawal is not null) return "WITHDRAWAL";
        if (ship.Freight is { } contract)
            return contract.Phase == FreightPhase.Loaded
                ? ship.TransitSeconds > 0 ? "IN TRANSIT" : ship.Sector == contract.Terms.Destination ? "UNLOADING" : "LOADED"
                : ship.TransitSeconds > 0 ? "IN TRANSIT · TO FREIGHT" : "LOADING FREIGHT";
        if (ship.Shipment is not null)
            return ship.TransitSeconds > 0 ? "IN TRANSIT"
                : ship.Sector == ship.Shipment.Destination ? "UNLOADING"
                : ship.Sector == ship.Shipment.Origin ? "LOADING" : "RESERVED";
        if (routeBlocked) return "BLOCKED · ROUTE";
        if (stockBlocked) return "AWAITING STOCK";
        if (atStockTarget) return "RESERVED · STOCK TARGET";
        if (depotWaiting) return "AWAITING SPACE";
        if (ship.Voyage == Voyage.Delivering) return "UNLOADING";
        if (ship.Voyage == Voyage.Waiting) return "WAITING";
        if (ship.Voyage == Voyage.Working) return "WORKING";
        if (ship.Voyage == Voyage.Idle) return ship.Order.Duty == Duty.Standby ? "IDLE" : "READY";
        return "PLANNING";
    }

    private OrderMode DraftModeForDuty => orderDuty switch
    {
        Duty.Haul when draftOrderMode is OrderMode.DeliverOnce or OrderMode.SellAboveReserve => draftOrderMode,
        Duty.Mine when draftOrderMode == OrderMode.MineUntilFull => draftOrderMode,
        _ => OrderMode.Recurring
    };

    private Order FleetOrderDraft()
    {
        var mode = DraftModeForDuty;
        var refine = DraftRefines;
        return new(orderDuty, orderStart, mode == OrderMode.MineUntilFull ? orderStart : orderEnd, orderMaterial,
            !refine && (mode == OrderMode.SellAboveReserve || mode != OrderMode.MineUntilFull && sellFleetCargo),
            orderDuty == Duty.Mine && prospectNearby, orderDuty == Duty.Haul && mode == OrderMode.Recurring && !refine ? deliveryStockTarget : 0,
            orderDuty == Duty.Escort ? orderWard : null, new(mode, mode is OrderMode.DeliverOnce or OrderMode.SellAboveReserve ? draftOrderTons : 0),
            orderDuty == Duty.Mine ? miningPick : MiningPick.Grade, refine);
    }

    private void AdvanceFleetAutonomy(Ship ship)
    {
        draftOrderMode = (orderDuty, DraftModeForDuty) switch
        {
            (Duty.Haul, OrderMode.Recurring) => OrderMode.DeliverOnce,
            (Duty.Haul, OrderMode.DeliverOnce) => OrderMode.SellAboveReserve,
            (Duty.Mine, OrderMode.Recurring) => OrderMode.MineUntilFull,
            _ => OrderMode.Recurring
        };
        draftOrderTons = draftOrderMode == OrderMode.DeliverOnce ? Math.Min(10, ship.Capacity) :
            draftOrderMode == OrderMode.SellAboveReserve ? 10 : 0;
    }

    private static string OrderModeLabel(OrderMode mode) => mode switch
    {
        OrderMode.DeliverOnce => "DELIVER ONCE",
        OrderMode.SellAboveReserve => "SELL ABOVE RESERVE",
        OrderMode.MineUntilFull => "MINE UNTIL FULL",
        _ => "REPEAT ORDER"
    };

    private void DrawFleet()
    {
        var fleet = OwnedFleet();
        var listing = fleetFilter == FleetFilter.All ? fleet : fleet.Where(FleetMatches).ToArray();
        var crisis = campaign.ActiveCorridorCrisis;
        var crisisActive = crisis is { Resolved: false };
        var visibleRows = crisisActive ? 5 : FleetVisibleRows;
        var maxOffset = Math.Max(0, listing.Length - visibleRows);
        fleetOffset = Math.Clamp(fleetOffset, 0, maxOffset);
        var ship = campaign.Find(selectedShip);
        if (ship is null || !ship.Alive || ship.Banner != Banner.Freehold) { ship = campaign.Flagship; SelectShip(ship); }
        Heading("Fleet operations", "Register, route and maintain your commissioned ships.");
        Metric(new(748, 132, 139, 61), "ACTIVE HULLS", $"{fleet.Length:N0}", Ink.Text);
        Metric(new(916, 132, 139, 61), "CREWED", $"{fleet.Count(value => value.Crew >= value.RequiredCrew):N0}", Cyan);
        Metric(new(1084, 132, 139, 61), "DELIVERED", $"{campaign.State.Progress.Delivered:N0} T", Ink.Mint);
        var alerts = fleet.Count(FleetAlert);
        Metric(new(1252, 132, 139, 61), "ALERTS", $"{alerts:N0}", alerts == 0 ? Ink.Dim : Ink.Amber);
        Control(FleetCommandAction, "FLEET COMMAND",
            () => fleetAux = fleetAux == FleetAux.None ? FleetAux.Officers : FleetAux.None,
            true, fleetAux != FleetAux.None, visible: fleetAux != FleetAux.None ? "CLOSE TOOLS" : "FLEET COMMAND");
        Surface(new(38, 218, 400, 625));
        Surface(new(455, 218, 950, 625));
        draw.Head("Active registry", 59, 231, 33, Ink.Text);
        draw.Right($"{(listing.Length == 0 ? 0 : fleetOffset + 1)}-{Math.Min(listing.Length, fleetOffset + visibleRows)} OF {listing.Length}",
            417, 246, 13, Ink.Dim);
        draw.Right("Hull", RegistryHull, 303, 13, Ink.Dim);
        draw.Right("Fuel", RegistryFuel, 303, 13, Ink.Dim);
        draw.Right("Hold", RegistryHold, 303, 13, Ink.Dim);
        var y = FirstRegistryCard.Y;
        foreach (var item in listing.Skip(fleetOffset).Take(visibleRows))
        {
            DrawRegistryCard(item, item.Id == ship.Id, y);
            y += RegistryPitch;
        }
        ScrollBar(new(425, FirstRegistryCard.Y, 6, visibleRows * RegistryPitch - 2), fleetOffset, visibleRows, listing.Length,
            value => fleetOffset = value, "SCROLL REGISTRY");
        if (listing.Length == 0)
            Label("No vessels match this filter.", 60, 332);
        for (var n = 0; n < FleetFilterLabels.Length; n++)
        {
            var filter = (FleetFilter)n;
            Control(FleetFilterTabs[n], FleetFilterLabels[n], () =>
            {
                fleetFilter = filter;
                fleetOffset = 0;
                if (campaign.Find(selectedShip) is { } active && FleetMatches(active)) return;
                if (OwnedFleet().FirstOrDefault(FleetMatches) is { } replacement) SelectShip(replacement);
            }, true, fleetFilter == filter, ControlStyle.Tab);
        }
        if (maxOffset > 0)
        {
            var pageStep = crisisActive ? 5 : 7;
            Button(new(59, 788, 172, 35), "PREVIOUS", () => fleetOffset = Math.Max(0, fleetOffset - pageStep), fleetOffset > 0,
                disabledReason: "ALREADY AT THE FIRST PAGE");
            Button(new(241, 788, 177, 35), "MORE", () => fleetOffset = Math.Min(maxOffset, fleetOffset + pageStep), fleetOffset < maxOffset,
                disabledReason: "NO MORE ENTRIES");
        }

        var owner = ship.Id == campaign.State.Flagship;
        if (!crisisActive && listing.Length <= 5)
        {
            if (!owner) DrawRouteTemplates(ship);
            else
            {
                draw.Rect(60, 586, 358, 1, Ink.Line);
                Section("FLEET READINESS", 60, 602, Ink.Text);
                var idle = fleet.Count(h => h != campaign.Flagship && h.Order.Duty == Duty.Standby);
                var wing = campaign.WingReadiness();
                var local = fleet.Count(h => h.Sector == campaign.Flagship.Sector && h.TransitSeconds == 0);
                Metric(new(60, 640, 162, 65), "LOCAL HULLS", $"{local} / {fleet.Length}", Ink.Text,
                    local / (float)fleet.Length);
                Metric(new(246, 640, 162, 65), "ON STANDBY", $"{idle}", idle > 0 ? Ink.Amber : Ink.Text);
                Metric(new(60, 728, 162, 65), "ESCORTS READY", $"{wing.Ready} / {wing.Total}", Ink.Mint,
                    wing.Ready / (float)Math.Max(1, wing.Total));
                Metric(new(246, 728, 162, 65), "FORMATION", campaign.State.Wing.Shape.ToString().ToUpperInvariant(), Ink.Amber);
            }
        }
        if (crisisActive && crisis is { } activeCrisis) DrawCorridorCrisisPanel(activeCrisis);
        var repair = campaign.QuoteRepair(ship);
        if (showCrewPostings && !owner)
        {
            DrawCrewPostings(ship);
            return;
        }
        draw.Head(Trim(ship.Name, 470, 36), 489, 236, 36, Ink.Text);
        DrawShipAssembly(ship, new(1303, 279), 112, 0, true);
        DrawTrimmed($"{Catalog.Ship(ship.Hull).Name} · {campaign.Spec(ship.Sector).Name} · FC-{ship.Id.Value:000}", 489, 282, 470, 15, Ink.Dim);
        if (!owner)
        {
            var postingUnlocked = campaign.State.Progress.Delivered >= 18 || ship.Posting is not null;
            Button(new(985, 240, 220, 34), "REGIONAL POSTINGS", () => showCrewPostings = true,
                postingUnlocked, disabledReason: postingUnlocked ? null : "DELIVER 18 T OR HOLD A POSTING");
            var withdrawal = ship.Withdrawal;
            if (withdrawal is { Phase: WithdrawalPhase.AtYard })
            {
                var resume = campaign.CanResumeDuty(ship);
                var resumeBlocker = ship.HitPoints < .9f * ship.MaximumHull ? "REPAIR HULL TO 90%" : null;
                Button(new(985, 282, 220, 34), resume ? "RESUME STANDING ORDER" : "RELEASE TO STANDBY",
                    () => Apply(new ResumeDuty(ship.Id, !resume)), ship.HitPoints >= .9f * ship.MaximumHull, resume,
                    disabledReason: resumeBlocker);
            }
            else if ((withdrawal is null || withdrawal.Phase is WithdrawalPhase.YardLost or WithdrawalPhase.WaitingForLane) &&
                campaign.FindWithdrawalYard(ship, withdrawal?.Yard) is { } yard)
            {
                var withdrawBlocker = ship.Crew < ship.RequiredCrew ? $"NEED {ship.RequiredCrew - ship.Crew} CREW" : null;
                Button(new(985, 282, 220, 34), $"{(withdrawal is null ? "WITHDRAW TO" : "REROUTE TO")} {campaign.Spec(yard).Mark}",
                    () => Apply(new Withdraw(ship.Id, yard)), ship.Crew >= ship.RequiredCrew,
                    disabledReason: withdrawBlocker);
            }
        }
        var peaceBlocker = campaign.AssaultAwaitingWar(ship);
        var haulOrigin = ship.Order.Duty == Duty.Haul ? campaign.At(ship.Order.Source).Port : null;
        var routeBlocker = BlockedHaulPort(ship);
        var depotWaiting = WaitingForDepotRoom(ship);
        var unchangedBlockedDraft = routeBlocker is not null && orderDuty == Duty.Haul &&
            orderStart == ship.Order.Source && orderEnd == ship.Order.Destination;
        var stockBlocked = routeBlocker is null && haulOrigin is not null && ship.Voyage == Voyage.Waiting &&
            ship.Status.StartsWith(OriginStockStatus, StringComparison.Ordinal);
        var orderPending = ship.Voyage == Voyage.Departing;
        var depotOrigin = haulOrigin?.Owner == ship.Banner;
        var status = ship.Withdrawal is not null ? ship.Status :
            peaceBlocker is { } atPeace ? $"Staged for assault · {campaign.HouseName(atPeace)} is at peace" :
            routeBlocker is { } blockedAt ? DescribeBlockedHaulPort(blockedAt) :
            stockBlocked ? $"{campaign.Spec(ship.Order.Source).Name} {(depotOrigin ? "depot" : "Exchange")} stock {ship.Status[OriginStockStatus.Length..]}" +
                InboundSuffix(ship.Order.Source, ship.Order.Material, depotOrigin ? StockPool.Depot : StockPool.Exchange, true) :
            AtStockTarget(ship) ? $"{campaign.Spec(ship.Order.Destination).Name} · Active stock target met ({ship.Order.StockTarget} T)" :
            depotWaiting ? $"{campaign.Spec(ship.Order.Destination).Name} · {ship.Status[..ship.Status.IndexOf(" · ", StringComparison.Ordinal)]}" :
            StandingOrderStatus(ship);
        if (ship.Id != campaign.Flagship.Id || ship.Order.Duty != Duty.Standby)
            status = $"{FleetOrderLifecycle(ship, routeBlocker is not null, stockBlocked, depotWaiting, AtStockTarget(ship))} · {status}";
        var warning = peaceBlocker is not null || routeBlocker is not null || FleetAlert(ship);
        var statusTone = ship.HitPoints < ship.MaximumHull * .3f ? Ink.Red : warning ? Ink.Amber :
            orderPending ? Cyan : Ink.Mint;
        status = DisplayStatus(status);
        Dot(new(494, 336), 4, statusTone);
        // Long waiting reasons (origin, reserve and inbound) step down a size before trimming.
        var statusSize = draw.Body.Measure(status, 17) <= 600 ? 17 : 14;
        DrawTrimmed(status, 508, statusSize == 17 ? 325 : 327, 600, statusSize, warning || statusTone == Ink.Red ? statusTone : Ink.Text);
        Metric(new(489, 386, 205, 48), "CREW", $"{ship.Crew}/{ship.RequiredCrew}", ship.Crew < ship.RequiredCrew ? Ink.Amber : Ink.Text,
            ship.Crew / (float)ship.RequiredCrew);
        var fuel = ship.Fuel / 23f;
        Metric(new(714, 386, 205, 48), "FUEL", owner ? "HELM" : $"{ship.Fuel} HOPS", ship.Fuel == 0 ? Ink.Red : fuel < .2f ? Ink.Amber : Ink.Text,
            owner ? null : fuel);
        Metric(new(939, 386, 205, 48), "HOLD", $"{ship.Cargo.Total}/{ship.Capacity} T", Ink.Text,
            ship.Cargo.Total / (float)ship.Capacity);
        var hull = ship.HitPoints / ship.MaximumHull;
        Metric(new(1164, 386, 205, 48), "HULL", $"{ship.HitPoints:0}/{ship.MaximumHull}", hull < .3f ? Ink.Red : hull < .65f ? Ink.Amber : Ink.Text, hull);
        var net = campaign.LifetimeNet(ship);
        DrawTrimmed($"{ship.Deliveries:N0} {(ship.Deliveries == 1 ? "DELIVERY" : "DELIVERIES")} · {ship.TonsDelivered:N0} T", 489, 443, 205, 14, Ink.Dim);
        DrawTrimmed($"NET PROFIT {net:+#,0;-#,0;0} CR", 714, 443, 205, 14, net < 0 ? Ink.Red : Ink.Dim);
        DrawTrimmed($"CREW PAY {campaign.CycleCrewPay(ship):N0} CR/CYCLE", 939, 443, 205, 14, Ink.Dim);
        DrawFieldStores(ship, 1164, 443);
        var deliveryAt = ship.Shipment?.Destination ?? ship.Order.Destination;
        var deliverySpec = campaign.Spec(deliveryAt);
        var depotDelivery = !owner && routeBlocker is null && IsCargoDuty(ship.Order.Duty) &&
            !(ship.Shipment?.Sale ?? ship.Order.SettleAtExchange) && campaign.At(deliveryAt).Port?.Owner == ship.Banner;
        if (ship.Withdrawal is { Phase: WithdrawalPhase.AtYard } && ship.HitPoints < ship.MaximumHull && repair.Blocker is { } reason)
            DrawTrimmed(reason, 508, 350, 580, 15, Ink.Dim);
        else if (routeBlocker is not null)
            Label("Change the port for this order, or restore access.", 508, 350, Ink.Dim);
        else if (ship.Shipment is { } itemShipment)
        {
            var settlement = itemShipment.Sale ? $"{itemShipment.Payout:N0} CR ON DELIVERY" : "DEPOT STOCK · NO PAYOUT";
            DrawTrimmed($"{itemShipment.Units} T → {deliverySpec.Name} · {settlement}", 508, 350, 580, 15, Ink.Dim);
        }
        else if (ship.Freight is { } contract)
            Label($"CONTRACT {contract.Id.Value} · {contract.Terms.Units} T → {campaign.Spec(contract.Terms.Destination).Name}", 508, 350, Ink.Dim);
        else if (ship.Order.Ward is { } ward)
            Label($"WARD {campaign.Find(ward)?.Name ?? "LOST"}  /  {WardReadout(campaign.AssessWard(ship))}", 508, 350, Ink.Dim);
        else if (ship.Assault is { } assault)
        {
            var time = (int)Math.Ceiling(Math.Max(0, assault.DueAt - campaign.State.Tick) / (double)Campaign.TicksPerSecond);
            Label(assault.Interrupted ? $"ASSAULT INTERRUPTED · SHIELD BREAK · RETRY IN {time}s" :
                $"ASSAULT WINDING · {campaign.Spec(assault.Target).Name} · STRIKE IN {time}s", 508, 350, Ink.Dim);
        }
        else if (ship.Order.Duty == Duty.Standby && ship.LastOneOffDelivery is { } deliveryReceipt)
        {
            var settlement = deliveryReceipt.Payout > 0 ? $"{deliveryReceipt.Payout:N0} CR" : "DEPOT STOCK";
            DrawTrimmed($"{campaign.Spec(deliveryReceipt.Source).Mark} → {campaign.Spec(deliveryReceipt.Destination).Mark} · {settlement}",
                508, 350, 580, 15, Ink.Dim);
        }
        else if (stockBlocked)
        {
            var material = MaterialLabel(ship.Order.Material);
            DrawTrimmed(depotOrigin ? $"Add {material} above the depot reserve, or choose another origin." :
                $"Choose an Exchange with {material} in stock.", 508, 350, 580, 15, Ink.Dim);
        }
        else if (AtStockTarget(ship))
            Label("Hauler waits until the receiving depot needs more stock.", 508, 350, Ink.Dim);
        else if (depotWaiting)
            Label("Crew retries delivery when the depot has room.", 508, 350, Ink.Dim);
        else if (depotDelivery)
            DrawTrimmed($"{deliverySpec.Name} depot · Unpaid stock. Sell at Exchange pays for new loads.",
                508, 350, 580, 15, Ink.Dim);
        else if (ship.SuspendedOrder is { } suspendedOrder && ship.Order.Duty != Duty.Standby)
            DrawTrimmed($"TEMPORARY ORDER · RESUMES {suspendedOrder.Duty.ToString().ToUpperInvariant()} · " +
                $"{campaign.Spec(suspendedOrder.Source).Name} → {campaign.Spec(suspendedOrder.Destination).Name}",
                508, 350, 580, 15, Ink.Dim);
        else if (!owner && IsCargoDuty(ship.Order.Duty) && campaign.At(deliveryAt).Port is { } destination &&
            (ship.Order.SettleAtExchange || destination.Owner != ship.Banner))
            DrawTrimmed($"{deliverySpec.Name} Exchange · Proceeds depend on buyer demand.", 508, 350, 580, 15, Ink.Dim);
        else if (ship.ProspectingSector is { } belt && belt != ship.Order.Source)
            Label($"PROSPECTING / {campaign.Spec(belt).Name}", 508, 350, Ink.Dim);
        else if (!owner && orderDuty != Duty.Standby)
        {
            var missing = ship.RequiredCrew - ship.Crew;
            if (missing > 0)
            {
                var quote = campaign.QuoteCrewHire(ship.Sector, missing);
                DrawTrimmed(quote.Count == 0 ? "Bring the ship to a yard to hire crew."
                    : $"Hire {missing} for {quote.Cost:N0} cr to activate this order.", 508, 350, 580, 15, Ink.Dim);
            }
            else if (orderDuty == Duty.Haul && orderStart == orderEnd)
                Label("Select two different ports for this haul.", 508, 350, Ink.Dim);
            else if (ship.Order.Duty == Duty.Standby)
                Label(orderDuty switch
                {
                    Duty.Patrol => "Review the watch sectors, then transmit the patrol.",
                    Duty.Assault => "Review the target sector, then transmit the assault order.",
                    _ => "Review the work sector and destination, then transmit the order."
                }, 508, 350, Ink.Dim);
        }
        SectorId? stockView = stockBlocked ? ship.Order.Source : depotDelivery ? deliveryAt : null;
        if (routeBlocker is { } routeAt)
            Control(new(1108, 330, 261, 34), "VIEW ROUTE BLOCKER", () =>
            {
                selectedSector = routeAt;
                ChooseAtlasLayer(ChartLayer.Routes);
                Navigate(Deck.Atlas);
            }, style: unchangedBlockedDraft ? ControlStyle.Primary : ControlStyle.Secondary,
                glyph: Mark.Atlas, primaryFocus: unchangedBlockedDraft);
        else if (stockView is { } stockAt && ship.Withdrawal is null && ship.Freight is null)
            Control(new(1108, 330, 261, 34), stockBlocked ? "VIEW ORIGIN STOCK" : "VIEW DELIVERY DEPOT", () =>
            {
                selectedSector = stockAt;
                commodity = stockBlocked ? ship.Order.Material : ship.Shipment?.Material ?? ship.Order.Material;
                service = ServicePage.Exchange;
                Navigate(Deck.Station);
            }, glyph: Mark.Depot);
        draw.Rect(489, 467, 880, 1, Ink.Line);
        if (fleetAux != FleetAux.None)
        {
            DrawFleetAuxPanel(ship, owner);
            return;
        }
        Section(owner ? "Under your command" : "STANDING ORDERS", 489, 484, Ink.Text);
        var orderDraft = FleetOrderDraft();
        var pending = orderDraft != ship.Order;
        var orderLabel = pending ? "DRAFT" : "LIVE";
        var mode = orderDraft.Autonomy.Mode;
        var draftDestination = campaign.At(orderDraft.Destination).Port;
        var exchangeRequired = draftDestination is not null && draftDestination.Owner != ship.Banner;
        var willSell = mode != OrderMode.MineUntilFull && (exchangeRequired || orderDraft.SettleAtExchange);
        var draftBlocker = draftDestination is null ? "NO STATION AT DELIVERY SECTOR" :
            willSell && !draftDestination.Has(Facility.Exchange) ? "DESTINATION EXCHANGE NOT BUILT" : null;
        if (owner)
        {
            Label("You fly the flagship yourself, so it takes no standing orders.", 489, 515, Ink.Dim);
            Label("Order another hull at a shipyard to hire a crew that follows orders.", 489, 537, Ink.Dim);
            Control(new(489, 574, 283, 42), "OPEN SHIPYARD", () => { service = ServicePage.Shipyard; selectedSector = campaign.Flagship.Sector; Navigate(Deck.Station); }, style: ControlStyle.Primary);
        }
        else
        {
            if (pending) draw.Text("PENDING", 498 + draw.Display.Measure("Standing orders", 20), 486, 14, Ink.Amber);
            if (orderDuty is Duty.Haul or Duty.Mine)
            {
                Control(new(1165, 477, 204, 32), OrderModeLabel(mode), () => AdvanceFleetAutonomy(ship), true);
                if (mode != OrderMode.Recurring)
                {
                    var preview = campaign.PreviewAutonomy(ship, orderDraft);
                    var bounds = preview.MinArrivalSeconds >= 0
                        ? preview.MinArrivalSeconds == preview.MaxArrivalSeconds ? $"ETA {preview.MinArrivalSeconds}s"
                        : $"ETA {preview.MinArrivalSeconds}-{preview.MaxArrivalSeconds}s" : "ETA OPEN";
                    var fuelNote = preview.FuelShortfall > 0 ? $" · NEED {preview.ReplacementCells} CELL" : "";
                    var tempNote = mode == OrderMode.DeliverOnce &&
                        (ship.SuspendedOrder is not null || ship.Order.Duty != Duty.Standby && ship.Order != orderDraft)
                        ? "TEMP · RESTORES STANDING · " : "";
                    var info = preview.Blocker ?? (mode == OrderMode.MineUntilFull
                        ? $"{tempNote}{preview.Achievable} T AT BELT · {preview.CompetingCommitments} COMMITTED · {bounds}{fuelNote}"
                        : $"{tempNote}{preview.Achievable} T · {preview.Receiving} T ROOM · {preview.CompetingCommitments} COMMITTED · {bounds}{fuelNote}");
                    DrawRightTrimmed(info, 1151, 486, 440, 14, preview.Blocker is null ? Ink.Dim : Ink.Amber);
                }
                else
                {
                    var route = campaign.PreviewOrder(ship.Id, orderDraft);
                    var detail = draftBlocker ?? (willSell ? $"{orderLabel} · SELL AT EXCHANGE" : $"{orderLabel} · STORE IN DEPOT");
                    if (draftBlocker is null && route.Condition == RouteCondition.Ready)
                        detail += $" · {route.CompetingCommitments} COMMITTED" +
                            (route.FuelShortfall > 0 ? $" · NEED {route.ReplacementCells} CELL" : "");
                    DrawRightTrimmed(detail, 1151, 486, 440, 14, draftBlocker is not null ? Ink.Amber : Ink.Dim);
                }
            }
            else if (IsCargoDuty(orderDuty))
                draw.Right(draftBlocker ?? (willSell ? $"{orderLabel} · SELL AT EXCHANGE FOR CREDITS" : $"{orderLabel} · STORE IN DEPOT WITHOUT PAYOUT"),
                    1369, 486, 14, draftBlocker is not null ? Ink.Amber : Ink.Dim);
            else if (orderDuty == Duty.Patrol && orderStart == Catalog.Home && orderEnd == Catalog.Home &&
                !(ship.Order.Duty == Duty.Patrol && ship.Order.Source == Catalog.Home && ship.Order.Destination == Catalog.Home) &&
                HomeDefenceAlert() is { Defence: not null })
                draw.Right("DRAFT · HOME DEFENCE PATROL", 1369, 486, 14, Ink.Dim);
            var visibleDuties = Catalog.Duties.Where(duty => duty != Duty.Found).ToArray();
            var x = 489;
            foreach (var item in visibleDuties)
            {
                var pick = item;
                Control(new(x, 516, 118, 36), item.ToString().ToUpperInvariant(), () => orderDuty = pick, true, orderDuty == item,
                    ControlStyle.Tab, DutyMarks[(int)item], pending: orderDuty == item && item != ship.Order.Duty);
                x += 127;
            }
            Fill(OrderFields, Ink.Raised);
            if (orderDuty == Duty.Assault) DrawAssaultTarget(ship);
            else if (orderDuty == Duty.Patrol)
            {
                Label("FIRST WATCH SECTOR", 505, 567);
                CycleSector(505, 590, orderStart, id => orderStart = id);
                Label("SECOND WATCH SECTOR", 797, 567);
                CycleSector(797, 590, orderEnd, id => orderEnd = id);
                Label(orderStart == orderEnd ? "Holds in the selected sector." : "Alternates between the two sectors.", 505, 638);
            }
            else
            {
                var pickup = orderDuty == Duty.Haul ? campaign.At(orderStart).Port : null;
                var pickupTitle = pickup is null ? "WORK SECTOR / ORIGIN" :
                    !campaign.Accessible(ship.Banner, orderStart) ? "ORIGIN PORT CLOSED" : pickup.Owner == ship.Banner
                    ? $"DEPOT STOCK · {pickup.Stock[orderMaterial]} T" : $"EXCHANGE STOCK · {pickup.MarketStock[orderMaterial]} T";
                Label(pickupTitle, 505, 567);
                Label(mode == OrderMode.MineUntilFull ? "RETENTION" : "DELIVERY / RETURN PORT", 797, 567);
                Label(orderDuty == Duty.Escort ? "ESCORT WARD" : "COMMODITY", 1089, 567);
                CycleSector(505, 590, orderStart, id => orderStart = id);
                if (mode == OrderMode.MineUntilFull)
                    DrawTrimmed("HOLD CARGO AT THE BELT", 797, 599, 264, 16, Ink.Text);
                else CycleSector(797, 590, orderEnd, id => orderEnd = id);
                if (orderDuty == Duty.Escort)
                    Button(new(1089, 590, 264, 34), orderWard is { } wardId ? campaign.Find(wardId)?.Name ?? "WARD LOST" : "LANE SCREEN",
                        () => CycleWard(ship), orderWard is not null || fleet.Any(candidate => campaign.CanEscortWard(ship, candidate)),
                        disabledReason: "NO LIVING FREIGHTER OR FLAGSHIP TO ESCORT");
                else CycleMaterial(1089, 590, orderMaterial, material => orderMaterial = material);
            }
            var captured = ship.Id;
            var needsCrew = ship.Crew < ship.RequiredCrew;
            var modeCanTransmit = mode != OrderMode.SellAboveReserve || campaign.At(orderStart).Port?.Owner == ship.Banner;
            var quantityFits = mode != OrderMode.DeliverOnce || draftOrderTons is > 0 && draftOrderTons <= ship.Capacity;
            var canTransmit = ship.Withdrawal is null && ship.Posting is null && modeCanTransmit && quantityFits &&
                (orderDuty == Duty.Standby || !needsCrew && (orderDuty != Duty.Haul || orderStart != orderEnd));
            var transmitBlocker = ship.Withdrawal is not null ? "FINISH WITHDRAWAL" :
                ship.Posting is not null ? "FINISH POSTING" :
                needsCrew ? $"NEED {ship.RequiredCrew - ship.Crew} CREW" :
                !modeCanTransmit ? "PICK AN OWNED ORIGIN DEPOT" :
                !quantityFits ? "QUANTITY MUST FIT IN HOLD" :
                orderDuty == Duty.Haul && orderStart == orderEnd ? "PICK TWO DIFFERENT PORTS" : null;
            // A pointer edit and keyboard confirmation may arrive before the next draw.
            Control(new(489, 678, 283, 42), "TRANSMIT ORDER", () => Apply(new Assign(captured, FleetOrderDraft())),
                canTransmit, style: unchangedBlockedDraft ? ControlStyle.Secondary : ControlStyle.Primary,
                primaryFocus: !unchangedBlockedDraft && !needsCrew && canTransmit,
                disabledReason: canTransmit ? null : transmitBlocker, pending: pending);
            var hire = campaign.QuoteCrewHire(ship.Sector, ship.RequiredCrew - ship.Crew);
            Control(new(787, 678, 283, 42), "RECRUIT CREW", () =>
            {
                if (Apply(new Recruit(captured, ship.RequiredCrew)).Ok && !pointerActivation && ship.Crew >= ship.RequiredCrew)
                    focusOrderAfterRecruit = true;
            },
                needsCrew, glyph: Mark.Fleet, visible: hire.Count > 0 ? $"HIRE {hire.Count} CREW · {hire.Cost:N0} CR" : null,
                primaryFocus: needsCrew, disabledReason: needsCrew ? null : "CREW COMPLEMENT FULL");
            var helmBlocker = HelmBlocker(ship);
            Control(new(1086, 678, 283, 42), "TAKE HELM", () => Apply(new SwitchFlagship(captured)),
                campaign.Flagship.Docked, disabledReason: helmBlocker);
            if (!canTransmit && transmitBlocker is not null) DrawTrimmed(transmitBlocker, 489, 725, 283, 14, Ink.Dim);
            if (helmBlocker is not null)
                DrawTrimmed(helmBlocker, 1086, 725, 283, 14, Ink.Dim);
        }
        var id = ship.Id;
        if (!owner)
        {
            var fuelBlocker = FuelTransferBlocker(ship);
            Control(new(935, 758, 211, 38), "DELIVER ONE FUEL CELL", () => Apply(new DeliverFuel(id)),
                fuelBlocker is null, glyph: Mark.Cells, visible: fuelBlocker ?? $"TRANSFER CELL · +{HopsPerFuelCell} HOPS",
                disabledReason: fuelBlocker);
            var canEditSettlement = IsCargoDuty(orderDuty) && mode is not (OrderMode.SellAboveReserve or OrderMode.MineUntilFull);
            var settlementBlocker =
                mode is OrderMode.SellAboveReserve or OrderMode.MineUntilFull ? "THIS MODE SETS THE SETTLEMENT" : null;
            if (IsCargoDuty(orderDuty))
            {
            Control(new(797, 628, 130, 32), "DEPOT SETTLEMENT", () => sellFleetCargo = false,
                canEditSettlement && !exchangeRequired, !willSell, ControlStyle.Tab, Mark.Depot, visible: "DEPOT",
                disabledReason: exchangeRequired ? "FOREIGN BUYER NEEDS EXCHANGE SETTLEMENT" : settlementBlocker);
            Control(new(931, 628, 130, 32), "EXCHANGE SETTLEMENT", () => { sellFleetCargo = true; refineReturn = false; },
                canEditSettlement, willSell, ControlStyle.Tab, Mark.Exchange, visible: "EXCHANGE",
                disabledReason: settlementBlocker);
            }
            if (orderDuty == Duty.Mine)
            {
                Control(new(505, 628, 264, 32), prospectNearby ? "BELTS / PROSPECT NEARBY" : "BELTS / FIXED SOURCE",
                    () => prospectNearby = !prospectNearby, true, prospectNearby, visible: prospectNearby ? "PROSPECT" : "FIXED BELT");
                DrawMiningPick();
            }
            else if (mode is OrderMode.DeliverOnce or OrderMode.SellAboveReserve)
            {
                var floor = mode == OrderMode.DeliverOnce ? 1 : 0;
                var limit = mode == OrderMode.DeliverOnce ? Math.Min(ship.Capacity, OrderAutonomy.MaximumTons) : OrderAutonomy.MaximumTons;
                var label = mode == OrderMode.DeliverOnce ? "QUANTITY" : $"{orderMaterial.ToString().ToUpperInvariant()} RESERVE";
                Control(new(1089, 628, 34, 32), "LESS", () => draftOrderTons = Math.Max(floor, draftOrderTons - 1),
                    draftOrderTons > floor, visible: "-", disabledReason: "AT THE MINIMUM QUANTITY");
                var amount = $"{label} · {draftOrderTons} T";
                draw.Center(Trim(amount, 180, 15), new(1221, 635), 15, Ink.Text);
                Control(new(1319, 628, 34, 32), "MORE", () => draftOrderTons = Math.Min(limit, draftOrderTons + 1),
                    draftOrderTons < limit, visible: "+", disabledReason: "AT THE MAXIMUM QUANTITY");
            }
            else if (orderDuty == Duty.Haul)
            {
                Control(new(1089, 628, 130, 32), "STOCK TARGET",
                    () =>
                    {
                        refineReturn = false;
                        deliveryStockTarget = deliveryStockTarget switch { 0 => 15, 15 => 30, 30 => 60, 60 => 90, _ => 0 };
                    },
                    true, deliveryStockTarget > 0 && !DraftRefines, visible: deliveryStockTarget > 0 && !DraftRefines ? $"TARGET / {deliveryStockTarget} T" : "TARGET / NONE");
                DrawRefineReturn();
            }
        }
        var repairLabel = repair.Alloy > 0 ? $"REPAIR {repair.Price:N0} CR / {repair.Alloy} T ALLOY" :
            repair.Price > 0 ? $"REPAIR HULL / {repair.Price:N0} CR" : "REPAIR HULL";
        Control(new(489, 758, 211, 38), repairLabel, () => Apply(new Repair(id, repair.Price, repair.Alloy)), repair.Blocker is null,
            glyph: Mark.Yard, disabledReason: repair.Blocker);
        Control(new(712, 758, 211, 38), "REFIT SHIP", () => { selectedSector = ship.Sector; service = ServicePage.Fittings; Navigate(Deck.Station); }, glyph: Mark.Core);
        Control(new(1158, 758, 211, 38), peaceBlocker is null ? "LOCATE ON ATLAS" : "REVIEW DIPLOMACY", () =>
        {
            selectedSector = ship.Sector;
            Navigate(Deck.Atlas);
            if (campaign.AssaultAwaitingWar(ship) is not { } banner) return;
            ChooseAtlasLayer(ChartLayer.Markets);
            OpenPostureReview(ship.Sector, banner, Relation.War);
        }, style: peaceBlocker is null ? ControlStyle.Secondary : ControlStyle.Primary,
            glyph: peaceBlocker is null ? Mark.Atlas : Mark.Diplomacy);
        if (!owner) DrawHaulFuelPlan(ship);
    }

    private SectorId? BlockedHaulPort(Ship ship)
    {
        if (ship.Order.Duty != Duty.Haul || ship.Shipment is not null || ship.Freight is not null ||
            ship.Withdrawal is not null || ship.Posting is not null) return null;
        if (!campaign.Accessible(ship.Banner, ship.Order.Source)) return ship.Order.Source;
        return campaign.Accessible(ship.Banner, ship.Order.Destination) ? null : ship.Order.Destination;
    }

    private string DescribeBlockedHaulPort(SectorId at)
    {
        var name = campaign.Spec(at).Name;
        return campaign.At(at).Port is { } port
            ? $"{name} closed to Freehold · Held by {Catalog.Faction(port.Owner).ShortName}"
            : $"{name} has no port for this haul";
    }

    private void DrawAssaultTarget(Ship ship)
    {
        Label("ASSAULT TARGET SECTOR", 797, 567);
        CycleSector(797, 590, orderStart, id => orderStart = id);
        if (campaign.At(orderStart).Port is not { } target || target.Owner == ship.Banner)
        {
            Label("No rival port in this sector.", 505, 567, Ink.Text);
            Label("The crew holds position on arrival.", 505, 592);
            return;
        }
        var hostile = campaign.Between(ship.Banner, target.Owner) == Relation.War;
        draw.Head(campaign.HouseName(target.Owner), 505, 565, 20, Ink.Text);
        DrawTrimmed(hostile ? "At war" : "At peace", 505, 594, 276, 15, hostile ? Ink.Red : Ink.Amber);
        DrawTrimmed(hostile ? "The crew engages in siege range." : "The crew stages until you declare war.", 505, 616, 276, 15, Ink.Dim);
    }

    private static bool IsCargoDuty(Duty duty) => duty is Duty.Mine or Duty.Haul or Duty.Salvage;

    private string? HelmBlocker(Ship ship)
    {
        var flagship = campaign.Flagship;
        if (!flagship.Docked) return "DOCK THE FLAGSHIP FIRST";
        if (ship.Sector != flagship.Sector) return "RENDEZVOUS IN THE SAME SECTOR";
        if (ship.TransitSeconds > 0) return "WAIT FOR LANE ARRIVAL";
        if (ship.Crew < ship.RequiredCrew) return "RECRUIT THE FULL CREW";
        if (ship.Shipment is not null || ship.Freight is not null) return "FINISH THE CARGO COMMITMENT";
        return ship.Withdrawal is not null || ship.Posting is not null ? "CLOSE THE ACTIVE ASSIGNMENT" : null;
    }

    private static readonly Rectangle FirstRegistryCard = new(59, 322, 360, 42);
    private const int RegistryPitch = 45;
    private const int RegistryHull = 312, RegistryFuel = 356, RegistryHold = 409;
    private static readonly Rectangle OrderFields = new(489, 556, 880, 110);

    private void DrawRightTrimmed(string text, float right, float y, float maxWidth, float size, Color color) =>
        draw.Right(Trim(text, (int)maxWidth, size), right, y, size, color);

    private void DrawRegistryCard(Ship ship, bool selected, int y)
    {
        var helm = ship.Id == campaign.State.Flagship;
        var alert = FleetAlert(ship);
        var tone = alert ? Ink.Amber : Ink.Dim;
        var status = helm ? "HELM" : ship.Posting is not null ? "POSTING" : ship.Withdrawal is not null ? "REPAIR" :
            AtStockTarget(ship) ? "TARGET MET" :
            WaitingForDepotRoom(ship) ? "DEPOT WAIT" :
            ship.Voyage == Voyage.Waiting ? "STALLED" :
            ship.Voyage == Voyage.InLane ? "IN LANE" : ship.Order.Duty.ToString().ToUpperInvariant();
        var box = FirstRegistryCard;
        box.Y = y;
        var label = helm ? ship.Name.ToUpperInvariant() + " / HELM" : RegistryLabel(ship);
        Control(box, label, () => SelectShip(ship), true, selected, ControlStyle.Item, visible: "");
        if (selected)
        {
            Fill(box, Ink.Select);
            Frame(box, Ink.Amber);
        }
        else draw.Rect(box.X, box.Bottom + 1, box.Width, 1, Ink.Line);
        draw.Sprite(art.Model(ship), new(83, y + 21), 38, 38, 0, Color.White);
        DrawTrimmed(ship.Name, 109, y + 3, 162, 15, Ink.Text);
        DrawTrimmed($"{ship.Hull} · {status}", 109, y + 22, 162, 13, tone);
        var hull = ship.HitPoints / ship.MaximumHull;
        draw.Right($"{hull * 100:0}%", RegistryHull, y + 12, 14, hull < .3f ? selected ? Ink.Mix(Ink.Red, Ink.Text, .2f) : Ink.Red : hull < .65f ? Ink.Amber : Ink.Text);
        draw.Right(helm ? "–" : $"{ship.Fuel}", RegistryFuel, y + 12, 14, helm ? Ink.Dim : ship.Fuel == 0 ? selected ? Ink.Mix(Ink.Red, Ink.Text, .2f) : Ink.Red : ship.Fuel < 5 ? Ink.Amber : Ink.Text);
        draw.Right($"{ship.Cargo.Total}/{ship.Capacity}", RegistryHold, y + 12, 14, ship.Cargo.Total == 0 ? Ink.Dim : Ink.Text);
    }

    private void CycleWard(Ship escort)
    {
        var candidates = OwnedFleet().Where(ship => campaign.CanEscortWard(escort, ship)).ToArray();
        var index = Array.FindIndex(candidates, ship => ship.Id == orderWard) + 1;
        orderWard = index < candidates.Length ? candidates[index].Id : null;
    }

    private static string WardReadout(WardCoverage coverage) => coverage.Condition switch
    {
        WardCondition.Ready => "SHIELD LINK READY",
        WardCondition.InTransit => "RENDEZVOUS IN TRANSIT",
        WardCondition.OutOfRange => "OUTSIDE SHIELD RANGE",
        WardCondition.ShieldEmpty => "ESCORT SHIELDS DEPLETED",
        WardCondition.Recovering => $"LINK RECOVERS IN {coverage.RecoverySeconds}s",
        _ => "UNAVAILABLE"
    };

    private void CycleSector(int x, int y, SectorId id, Action<SectorId> set)
    {
        Button(new(x, y, 34, 34), "<", () => set(new((id.Value + Catalog.SectorCount - 1) % Catalog.SectorCount)));
        draw.Center(campaign.Spec(id).Name, new(x + 132, y + 7), 16, Ink.Text);
        Button(new(x + 230, y, 34, 34), ">", () => set(new((id.Value + 1) % Catalog.SectorCount)));
    }

    private void CycleMaterial(int x, int y, Material current, Action<Material> set)
    {
        Button(new(x, y, 34, 34), "<", () => set((Material)(((int)current + Catalog.Materials.Length - 1) % Catalog.Materials.Length)));
        draw.Center(MaterialLabel(current), new(x + 132, y + 7), 16, Ink.Text);
        Button(new(x + 230, y, 34, 34), ">", () => set((Material)(((int)current + 1) % Catalog.Materials.Length)));
    }

    private readonly record struct RouteTemplate(string Name, Order? Order, string? Blocker, float Burn, float Production);

    private void DrawRouteTemplates(Ship ship)
    {
        draw.Rect(60, 586, 358, 1, Ink.Line);
        Section("ROUTE TEMPLATES", 60, 602, Ink.Text);
        draw.Right("One press sends the order", 418, 604, 13, Ink.Dim);
        var production = EstimatedCellsPerMinute();
        var baseline = ship.Withdrawal is not null ? "FINISH WITHDRAWAL" :
            ship.Posting is not null ? "FINISH POSTING" :
            ship.Crew < ship.RequiredCrew ? $"NEED {ship.RequiredCrew - ship.Crew} CREW" : null;
        var templates = new[]
        {
            BuildRouteTemplate("AUTO-SUPPLY LOCAL RELAY", ship, baseline, OriginalRouteTemplate(ship, 0), production),
            BuildRouteTemplate("MINE BELT -> REFINERY", ship, baseline, OriginalRouteTemplate(ship, 1), production),
            BuildRouteTemplate("ESCORT HAULER", ship, baseline, OriginalRouteTemplate(ship, 2), production)
        };
        var y = 634;
        foreach (var template in templates)
        {
            var capture = template;
            var enabled = capture.Blocker is null && capture.Order is not null;
            Control(new(60, y, 360, 34), capture.Name, () =>
            {
                if (capture.Order is { } order) TransmitRouteTemplate(ship, order);
            }, enabled, ship.Order == capture.Order && capture.Order is not null,
                visible: capture.Name.Replace("->", "→"),
                disabledReason: capture.Blocker);
            var badge = capture.Order is null ? capture.Blocker ?? "NO ROUTE" :
                $"Burns {capture.Burn:0.00} cells/min · refineries make {capture.Production:0.00}";
            DrawTrimmed(badge, 61, y + 38, 357, 13, Ink.Dim);
            y += 64;
        }
    }

    private RouteTemplate BuildRouteTemplate(string name, Ship ship, string? baseline, (Order? Order, string? Blocker) offer, float production)
    {
        var blocker = baseline ?? offer.Blocker;
        var order = offer.Order;
        if (blocker is null && order is not null && ship.Order == order) blocker = "ORDER ACTIVE";
        var burn = order is { } activeOrder ? RouteCellsPerMinute(ship, activeOrder) : 0f;
        return new(name, order, blocker, burn, production);
    }

    private (Order? Order, string? Blocker) OriginalRouteTemplate(Ship ship, int which) => which switch
    {
        0 => BuildRelaySupplyTemplate(ship),
        1 => BuildMineTemplate(ship),
        _ => BuildEscortHaulerTemplate(ship)
    };

    private (Order? Order, string? Blocker) BuildRelaySupplyTemplate(Ship ship)
    {
        var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        SectorId? bestOrigin = null;
        SectorId? bestDest = null;
        var bestHops = int.MaxValue;
        var anyRelay = false;
        var anyDonor = false;
        foreach (var destination in campaign.State.Sectors)
        {
            if (destination.Port is not { Owner: Banner.Freehold, Integrity: > 0 } target || !target.Has(Facility.Relay)) continue;
            anyRelay = true;
            if (campaign.AvailableCapacity(destination.Id, false) == 0) continue;
            foreach (var origin in campaign.State.Sectors)
            {
                if (origin.Id == destination.Id || origin.Port is not { Owner: Banner.Freehold, Stock.Cells: > DepotHaulReserve }) continue;
                anyDonor = true;
                if (!campaign.FindLane(origin.Id, destination.Id, Banner.Freehold, false, out _, out var outbound) ||
                    !campaign.FindLane(start, origin.Id, ship.Banner, false, out _, out var approach)) continue;
                var hops = outbound + approach;
                if (hops >= bestHops) continue;
                bestHops = hops;
                bestOrigin = origin.Id;
                bestDest = destination.Id;
            }
        }
        if (bestOrigin is { } originId && bestDest is { } destinationId)
            return (new Order(Duty.Haul, originId, destinationId, Material.Cells, StockTarget: RelayStockTarget), null);
        return (null, !anyRelay ? "NO OWNED RELAY" : !anyDonor ? $"NO DEPOT CELLS ABOVE {DepotHaulReserve} T" : "NO SAFE CELL ROUTE");
    }

    private (Order? Order, string? Blocker) BuildMineTemplate(Ship ship)
    {
        SectorId? refinery = null;
        foreach (var sector in campaign.State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold, Integrity: > 0 } port && port.Has(Facility.Refinery))
            {
                refinery = sector.Id;
                if (sector.Id == ship.Sector) break;
            }
        if (refinery is null)
            foreach (var sector in campaign.State.Sectors)
                if (sector.Port is { Integrity: > 0 } foreign && foreign.Has(Facility.Refinery) &&
                    campaign.Accessible(Banner.Freehold, sector.Id))
                {
                    refinery = sector.Id;
                    break;
                }
        if (refinery is not { } destination) return (null, "NO ACCESSIBLE REFINERY");
        var destPort = campaign.At(destination).Port!;
        var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        SectorId? bestBelt = null;
        var bestMaterial = Material.Ore;
        var bestHops = int.MaxValue;
        foreach (var sector in campaign.State.Sectors)
        {
            if (sector.Id == destination || sector.Rocks.Count == 0) continue;
            var spec = campaign.Spec(sector.Id);
            var material = spec.Ore is Material.Ore or Material.Ice ? spec.Ore :
                spec.Trace is Material.Ore or Material.Ice ? spec.Trace : Material.Ore;
            if (!sector.Rocks.Any(rock => rock.Material == material && rock.Units > 0)) continue;
            if (!campaign.FindLane(sector.Id, destination, Banner.Freehold, false, out _, out var outbound) ||
                !campaign.FindLane(start, sector.Id, ship.Banner, false, out _, out var approach)) continue;
            var hops = outbound + approach + (destPort.Stock[material] < 2 ? -1 : 0);
            if (hops >= bestHops) continue;
            bestHops = hops;
            bestBelt = sector.Id;
            bestMaterial = material;
        }
        if (bestBelt is { } source)
            return (new Order(Duty.Mine, source, destination, bestMaterial), null);
        return (null, "NO REACHABLE BELT OUTSIDE REFINERY SECTOR");
    }

    private (Order? Order, string? Blocker) BuildEscortHaulerTemplate(Ship ship)
    {
        if (ship.Hull is not (Hull.Escort or Hull.Frigate or Hull.Capital))
            return (null, "SELECT AN ESCORT HULL");
        Ship? ward = null;
        var bestScore = int.MaxValue;
        foreach (var candidate in campaign.State.Ships)
        {
            if (!candidate.Alive || candidate.Banner != Banner.Freehold || candidate.Id == ship.Id) continue;
            var score = candidate.Hull is Hull.Hauler or Hull.Lighter && candidate.Order.Duty == Duty.Haul ? 0 :
                candidate.Hull is Hull.Hauler or Hull.Lighter ? 1 :
                candidate.Order.Duty == Duty.Haul ? 2 : 3;
            if (score >= bestScore || !campaign.CanEscortWard(ship, candidate)) continue;
            bestScore = score;
            ward = candidate;
        }
        if (ward is null) return (null, "NO HAULER TO ESCORT");
        var sector = ward.TransitSeconds > 0 ? ward.Next : ward.Sector;
        return (new Order(Duty.Escort, sector, sector, Material.Ore, Ward: ward.Id), null);
    }

    private float RouteCellsPerMinute(Ship ship, Order order)
    {
        var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        var hops = 0;
        if (order.Duty == Duty.Escort && order.Ward is { } wardId && campaign.Find(wardId) is { } ward)
        {
            if (ward.Order.Duty == Duty.Haul && HaulRoundTrip(ward.Banner, ward.Order.Source, ward.Order.Destination) is { } trip)
                hops = trip;
            else
            {
                var wardSector = ward.TransitSeconds > 0 ? ward.Next : ward.Sector;
                hops = start != wardSector && campaign.FindLane(start, wardSector, ship.Banner, true, out _, out var leg) ? leg : 2;
                hops = Math.Max(1, hops) * 2;
            }
        }
        else if (order.Source != order.Destination)
        {
            if (!campaign.FindLane(order.Source, order.Destination, ship.Banner, false, out _, out var outbound) ||
                !campaign.FindLane(order.Destination, order.Source, ship.Banner, false, out _, out var inbound)) return 0f;
            hops = outbound + inbound;
        }
        if (hops <= 0) return 0f;
        var travel = Math.Clamp(9 - (int)(Catalog.Part(ship.Fit.Drive).Rating * ship.Fit.Tune.Thrust()) / 65 + ship.Cargo.Total / 29, 4, 10);
        var cycleSeconds = hops * travel + (order.Duty is Duty.Haul or Duty.Mine ? 12f : 0f);
        var cellsPerCycle = hops / (float)HopsPerFuelCell;
        return cellsPerCycle * 60f / cycleSeconds;
    }

    private float EstimatedCellsPerMinute()
    {
        var total = 0f;
        foreach (var sector in campaign.State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !port.Has(Facility.Refinery)) continue;
            if (port.Stock[Material.Ice] < 2) continue;
            total += 0.25f * Math.Max(1, port.Level) * 1.25f * 60f;
        }
        return total;
    }

    private void LoadOrderDraft(Order order)
    {
        orderDuty = order.Duty;
        orderStart = order.Source;
        orderEnd = order.Destination;
        orderMaterial = order.Material;
        sellFleetCargo = order.SettleAtExchange;
        prospectNearby = order.ProspectNearby;
        miningPick = order.Pick;
        refineReturn = order.Refine;
        deliveryStockTarget = order.StockTarget;
        orderWard = order.Ward;
        draftOrderMode = order.Autonomy.Mode;
        draftOrderTons = order.Autonomy.Tons;
    }

    private void TransmitRouteTemplate(Ship ship, Order order)
    {
        LoadOrderDraft(order);
        Apply(new Assign(ship.Id, order));
    }

    private void DrawFleetAuxPanel(Ship ship, bool owner)
    {
        var tabs = new[]
        {
            (FleetAux.None, "ORDERS", Mark.Transit), (FleetAux.Officers, "OFFICERS", Mark.Charter),
            (FleetAux.Squadrons, "SQUADRONS", Mark.Fleet), (FleetAux.Overheat, "OVERHEAT", Mark.Core),
            (FleetAux.Tactics, "TACTICS", Mark.Battery), (FleetAux.Company, "COMPANY", Mark.Station),
            (FleetAux.Tenders, "TENDERS", Mark.Depot)
        };
        for (var i = 0; i < tabs.Length; i++)
        {
            var (tab, title, glyph) = tabs[i];
            Control(new(489 + i * 126, 478, 120, 34), title, () => fleetAux = tab,
                true, fleetAux == tab, ControlStyle.Tab, glyph);
        }
        switch (fleetAux)
        {
            case FleetAux.Officers: DrawFleetOfficers(ship); break;
            case FleetAux.Squadrons: DrawFleetSquadrons(ship); break;
            case FleetAux.Overheat: DrawFleetOverheat(ship); break;
            case FleetAux.Tactics: DrawFleetTactics(ship); break;
            case FleetAux.Company: DrawCompanyDoctrine(ship); break;
            case FleetAux.Tenders: DrawFleetTenders(); break;
        }
    }

    private void DrawFleetOfficers(Ship ship)
    {
        var gov = campaign.State.Governance ?? new CompanyGovernance();
        var hireBlocker = campaign.Credits < Campaign.OfficerRecruitCost
            ? $"NEED {Campaign.OfficerRecruitCost} CR" : null;
        Control(new(489, 526, 227, 36), $"CAPTAIN · {Campaign.OfficerRecruitCost} CR", () =>
            Apply(new RecruitOfficer($"Capt. {gov.NextOfficerId + 1}", OfficerRole.Captain, draftCaptainTrait)),
            hireBlocker is null, glyph: Mark.Charter, disabledReason: hireBlocker);
        Control(new(724, 526, 196, 36), HumanName(draftCaptainTrait), () => draftCaptainTrait = draftCaptainTrait switch
        {
            OfficerTrait.PrecisionCutter => OfficerTrait.ConvoyRunner,
            OfficerTrait.ConvoyRunner => OfficerTrait.GunneryChief,
            OfficerTrait.GunneryChief => OfficerTrait.SiegeBreaker,
            _ => OfficerTrait.PrecisionCutter
        });
        Control(new(929, 526, 228, 36), $"STATION CHIEF · {Campaign.OfficerRecruitCost} CR", () =>
            Apply(new RecruitOfficer($"Chief {gov.NextOfficerId + 1}", OfficerRole.StationChief, draftChiefTrait)),
            hireBlocker is null, glyph: Mark.Industry, disabledReason: hireBlocker);
        Control(new(1165, 526, 204, 36), HumanName(draftChiefTrait), () =>
            draftChiefTrait = draftChiefTrait == OfficerTrait.ChiefMetallurgist ? OfficerTrait.Quartermaster : OfficerTrait.ChiefMetallurgist);
        DrawTrimmed($"DATA {gov.OperationalData} · RESPEC DEBT {gov.RespecDebt} · AUTHORITY {gov.CharterAuthority} · POLICY {gov.Policy}",
            489, 574, 880, 13, Ink.Dim);
        var oy = 602;
        if (gov.Officers.Count > 5)
        {
            fleetOfficerOffset = Math.Clamp(fleetOfficerOffset, 0, gov.Officers.Count - 5);
            Control(new(1130, 568, 112, 25), "PREVIOUS", () => fleetOfficerOffset = Math.Max(0, fleetOfficerOffset - 5),
                fleetOfficerOffset > 0, disabledReason: "ALREADY AT THE FIRST OFFICERS");
            Control(new(1250, 568, 119, 25), "NEXT", () => fleetOfficerOffset += 5, fleetOfficerOffset + 5 < gov.Officers.Count,
                disabledReason: "NO MORE OFFICERS");
        }
        if (gov.Officers.Count == 0)
        {
            draw.Card(new(489, oy, 880, 46), Ink.Raised);
            Label("No officers recruited yet.", 503, oy + 14, Ink.Dim);
            return;
        }
        for (var i = fleetOfficerOffset; i < Math.Min(gov.Officers.Count, fleetOfficerOffset + 5); i++)
        {
            var o = gov.Officers[i];
            var loyaltyTint = o.Loyalty < 30 ? Ink.Red : o.Loyalty >= 70 ? Ink.Mint : Ink.Amber;
            draw.Card(new(489, oy - 3, 278, 36), Ink.Raised);
            var posting = o.AssignedShip is { } hull ? campaign.Find(hull)?.Name : o.AssignedSector is { } station
                ? campaign.Spec(station).Name : null;
            DrawTrimmed($"{o.Name} L{o.Level} · {o.Loyalty}% loyalty · {o.Trait}", 500, oy + 1, 256, 12,
                o.Loyalty < 30 ? Ink.Red : Ink.Text);
            var qualified = o.QualifyingDeliveries;
            var detail = o.Role == OfficerRole.Captain
                ? $"{posting ?? "Available"} · M {qualified.Mining} / F {qualified.Freight} / S {qualified.Salvage}"
                : $"{posting ?? "Available"} · {o.Xp} XP";
            DrawTrimmed(detail, 500, oy + 16, 256, 13, loyaltyTint);
            var assignBlocker = o.Role == OfficerRole.StationChief && campaign.At(selectedSector).Port is not { Owner: Banner.Freehold }
                ? "SELECT AN OWNED PORT" : null;
            var pendingTransfer = reviewingCaptain == o.Id && reviewingCaptainShip == ship.Id;
            var postingLabel = o.Role == OfficerRole.StationChief ? "ASSIGN TO PORT" :
                pendingTransfer ? "CONFIRM CAPTAIN TRANSFER" : "REVIEW CAPTAIN TRANSFER";
            Control(new(777, oy, 250, 30), postingLabel, () =>
            {
                if (o.Role == OfficerRole.StationChief) Apply(new AssignOfficer(o.Id, Sector: selectedSector));
                else if (pendingTransfer)
                {
                    Apply(new AssignOfficer(o.Id, Ship: ship.Id));
                    reviewingCaptain = null;
                    reviewingCaptainShip = null;
                }
                else
                {
                    reviewingCaptain = o.Id;
                    reviewingCaptainShip = ship.Id;
                }
            }, assignBlocker is null, pendingTransfer, glyph: Mark.Fleet, disabledReason: assignBlocker);
            var bonusBlocker = campaign.Credits < 100 ? "NEED 100 CR" : null;
            Control(new(1037, oy, 155, 30), "BONUS 100 CR", () => Apply(new RewardOfficer(o.Id, 100)),
                bonusBlocker is null, glyph: Mark.Credits, disabledReason: bonusBlocker);
            Control(new(1200, oy, 169, 30), "RETURN TO ROSTER", () => Apply(new AssignOfficer(o.Id)), posting is not null, glyph: Mark.Fleet,
                disabledReason: "NO ACTIVE ASSIGNMENT TO END");
            oy += 40;
        }
        var certification = Campaign.CertificateFor(ship.Order.Duty);
        if (ship.Id != campaign.State.Flagship && certification is { } need)
            Control(new(489, 805, 342, 29), ship.RequiresCaptainCertificate ? $"CERTIFIED {need} ONLY" : $"REQUIRE {need} CERTIFICATION",
                () => Apply(new SetCertifiedDuty(ship.Id, !ship.RequiresCaptainCertificate)), true, ship.RequiresCaptainCertificate, ControlStyle.Toggle);
        if (reviewingCaptainShip == ship.Id && reviewingCaptain is { } captainId && campaign.FindOfficer(captainId) is { } candidate)
        {
            var preview = campaign.PreviewCaptainTransfer(candidate, ship).Split(". ", 2);
            DrawTrimmed(preview[0], 842, 802, 526, 13, Ink.Amber);
            if (preview.Length == 2) DrawTrimmed(preview[1], 842, 819, 526, 13, Ink.Text);
            if (candidate.DeliveryHistory?.LastOrDefault() is { } delivery)
                DrawTrimmed($"Latest qualifying delivery · {delivery.Units} T at {campaign.Spec(delivery.Destination).Mark}",
                    859, 574, 262, 13, Ink.Dim);
        }
        else
        {
            DrawTrimmed("M/F/S: mining, freight, salvage deliveries", 842, 802, 526, 13, Ink.Dim);
            DrawTrimmed($"{Campaign.CaptainCertificationDeliveries} deliveries of {Campaign.CaptainCertificationMinimumTons} t each to qualify.",
                842, 819, 526, 13, Ink.Dim);
        }
    }

    private void DrawFleetSquadrons(Ship ship)
    {
        var autoRes = campaign.State.AutoResumeWithdrawals;
        Control(new(489, 526, 432, 34),
            autoRes ? "AUTO-RESUME WITHDRAWALS: ON" : "AUTO-RESUME WITHDRAWALS: OFF",
            () => Apply(new SetAutoResumeWithdrawals(!autoRes)), true, autoRes, ControlStyle.Toggle);
        var homeYard = campaign.At(ship.Sector).Port is { Owner: Banner.Freehold } hp && hp.Has(Facility.Shipyard)
            ? ship.Sector : campaign.State.Sectors.FirstOrDefault(sector =>
                sector.Port is { Owner: Banner.Freehold, Integrity: > 0 } port && port.Has(Facility.Shipyard))?.Id ?? Catalog.Home;
        var hasYard = campaign.At(homeYard).Port is { Owner: Banner.Freehold, Integrity: > 0 } yp && yp.Has(Facility.Shipyard);
        var yardBlocker = hasYard ? null : "NEED AN OWNED SHIPYARD";
        var order = ship.Order.Duty == Duty.Standby ? new Order(Duty.Patrol, homeYard, homeYard) : ship.Order;
        Control(new(929, 526, 222, 34), $"HULL · {Catalog.Ship(squadronDraftHull).Name}", () =>
            squadronDraftHull = NextEnum(squadronDraftHull), true, glyph: Mark.Fleet);
        Control(new(1159, 526, 210, 34), $"TARGET · {squadronDraftCount} HULLS", () =>
            squadronDraftCount = squadronDraftCount % 12 + 1, true);
        Control(new(489, 567, 432, 34), $"CREATE {order.Duty} SQUADRON · {campaign.Spec(homeYard).Mark}", () =>
            Apply(new CreateSquadron($"Wing {campaign.State.NextSquadronId + 1}", homeYard,
                order, squadronDraftHull, squadronDraftCount)), yardBlocker is null, glyph: Mark.Fleet, disabledReason: yardBlocker);
        DrawTrimmed($"{campaign.Spec(order.Source).Name} → {campaign.Spec(order.Destination).Name}",
            933, 578, 435, 13, Ink.Dim);
        var y = 615;
        var snap = campaign.GetOutlinerSnapshot();
        if (snap.Squadrons.Count == 0)
        {
            draw.Card(new(489, y, 880, 46), Ink.Raised);
            Label("No squadrons defined yet.", 503, y + 14, Ink.Dim);
            return;
        }
        if (snap.Squadrons.Count > 4)
        {
            fleetSquadronOffset = Math.Clamp(fleetSquadronOffset, 0, snap.Squadrons.Count - 4);
            Control(new(489, 790, 213, 30), "PREVIOUS SQUADRONS", () => fleetSquadronOffset = Math.Max(0, fleetSquadronOffset - 4),
                fleetSquadronOffset > 0, disabledReason: "ALREADY AT THE FIRST SQUADRONS");
            Control(new(710, 790, 213, 30), "NEXT SQUADRONS", () => fleetSquadronOffset += 4,
                fleetSquadronOffset + 4 < snap.Squadrons.Count, disabledReason: "NO MORE SQUADRONS");
        }
        for (var i = fleetSquadronOffset; i < Math.Min(snap.Squadrons.Count, fleetSquadronOffset + 4); i++)
        {
            var squad = snap.Squadrons[i];
            var ready = squad.ActiveMembers >= squad.TargetCount;
            draw.Card(new(489, y - 3, 336, 36), Ink.Raised);
            DrawTrimmed($"{squad.Name} ({squad.ActiveMembers}/{squad.TargetCount} +{squad.Queued}) · {squad.Duty}",
                500, y + 4, 314, 13, Ink.Text);
            var assignBlocker = ship.Id == campaign.State.Flagship ? "FLAGSHIP IS MANUAL" : null;
            Control(new(835, y, 244, 30), "ASSIGN SHIP", () => Apply(new AssignToSquadron(squad.Id, ship.Id)),
                assignBlocker is null, glyph: Mark.Fleet, disabledReason: assignBlocker);
            Control(new(1089, y, 176, 30), "REINFORCE", () => Apply(new ReinforceSquadron(squad.Id)),
                true, glyph: Mark.Yard);
            Control(new(1273, y, 96, 30), "CLONE", () => Apply(new CloneSquadron(squad.Id)), true, glyph: Mark.Fleet,
                accessibleText: $"Clone {squad.Name} and queue its hulls");
            y += 42;
        }
    }

    private void DrawFleetOverheat(Ship ship)
    {
        var gunType = Campaign.WeaponDamageType(ship.Fit.Gun);
        DrawTrimmed($"SHIP {ship.Name} · PASTE {ship.RepairPaste} · GUN {Catalog.Part(ship.Fit.Gun).Name} DMG {Campaign.DamageTag(ship.Fit.Gun)} · SHIELD ×{Campaign.DamageMultiplier(gunType, true):0.00} · HULL ×{Campaign.DamageMultiplier(gunType, false):0.00}",
            489, 528, 880, 13, Ink.Amber);
        var slots = new[] { Slot.Drive, Slot.Beam, Slot.Shield, Slot.Gun };
        var oy = 562;
        var phase = reducedMotion ? 0f : worldTime * 24f;
        foreach (var sl in slots)
        {
            var s = sl;
            var ovh = Campaign.IsOverheated(ship, s);
            var wear = Campaign.GetModuleWear(ship, s);
            var burned = Campaign.IsModuleBurnedOut(ship, s);
            var stateColor = burned ? Ink.Red : ovh ? Ink.Amber : Ink.Mint;
            draw.Card(new(489, oy - 3, 640, 38), Ink.Raised);
            draw.Text($"{s.ToString().ToUpperInvariant()}  WEAR {wear:0}%", 502, oy + 2, 13, burned ? Ink.Red : ovh ? Ink.Amber : Ink.Text);
            draw.Bar(502, oy + 22, 606, 6, wear / 100f, burned ? Ink.Red : wear > 60f ? Ink.Amber : Ink.Mint, Ink.Line);
            var toggleLabel = burned ? "BURNED OUT" : ovh ? "OVERHEATING (+45%)" : "ENABLE OVERHEAT";
            Control(new(1139, oy, 230, 34), toggleLabel, () => Apply(new ToggleOverheat(ship.Id, s)), !burned, ovh,
                glyph: Mark.Core, disabledReason: burned ? "BURNED OUT · REPAIR AT YARD OR PASTE" : null);
            oy += 44;
        }
        var pasteBlocker = !campaign.CanServiceAtYard(ship) ? "DOCK AT A SERVICE YARD" :
            campaign.Credits < Campaign.RepairPastePrice ? $"NEED {Campaign.RepairPastePrice} CR" : null;
        Control(new(489, 742, 424, 38), $"BUY PASTE ({Campaign.RepairPastePrice} CR)",
            () => Apply(new BuyRepairPaste(ship.Id, 1)), pasteBlocker is null, glyph: Mark.Cells, disabledReason: pasteBlocker);
        var applyBlocker = ship.RepairPaste <= 0 ? "NO REPAIR PASTE" :
            (ship.ModuleWear?.Max() ?? 0f) <= 0 ? "NO MODULE WEAR" : null;
        Control(new(929, 742, 440, 38), "APPLY PASTE (-50%)",
            () => Apply(new ApplyRepairPaste(ship.Id)), applyBlocker is null, glyph: Mark.Yard, disabledReason: applyBlocker);
        DrawTrimmed("OVERHEAT +45% OUTPUT · +14 WEAR/S · +6 HEAT/S · BURNED OUT AT 100%", 489, 792, 880, 13, Ink.Dim);
    }

    private void DrawCorridorCrisisPanel(CorridorCrisisSummary crisis)
    {
        var terms = campaign.CrisisTerms(selectedSector);
        var cost = terms?.Cost ?? 0;
        var leverageBlocker = cost > campaign.Credits ? $"NEED {cost - campaign.Credits:N0} CR" : null;
        var tacticalSector = campaign.QuoteTacticalCrisisSector();
        var tacticalBlocker = tacticalSector is not null ? null : "NEED ESCORT, BATTERY, OR PRISM/STASIS HULL";
        Section("CORRIDOR CRISIS", 60, 602, Ink.Red, Mark.Warning);
        draw.Card(new(60, 628, 360, 68), Ink.Raised);
        var warning = crisis.Kind switch
        {
            CorridorCrisisKind.RatificationStressTest => "Hold drains relays 50% faster",
            CorridorCrisisKind.CinderRaiderSurge => "Raiding wings jam a supply lane",
            _ => "Meridian transit tariff"
        };
        DrawTrimmed($"{warning} · {crisis.SecondsLeft}s", 72, 636, 336, 13, Ink.Red);
        var state = campaign.State.CorridorCrises!;
        string MarkOf(int id) => id >= 0 && id < Catalog.SectorCount ? campaign.Spec(new(id)).Mark : "—";
        var area = state.JammedSector >= 0 ? $"Jamming · {MarkOf(state.JammedSector)}" :
            $"Lane · {MarkOf(state.TargetSectorA)} to {MarkOf(state.TargetSectorB)}";
        DrawTrimmed(area, 259, 603, 159, 13, Ink.Text);
        var payment = terms is { Cells: > 0 } quota
            ? $"{campaign.Spec(new(quota.Sector)).Name} · {quota.Cells} cells + {quota.Alloy} alloy"
            : cost > 0 ? $"Concession · {cost} cr" : "Treaty covers the concession";
        DrawTrimmed(payment, 72, 661, 336, 14, Ink.Text);
        Control(new(60, 702, 360, 32), "TACTICAL STEEL", () =>
            Apply(new RespondToCrisis(CorridorCrisisResponse.TacticalSteel, tacticalSector, 0)),
            tacticalBlocker is null, glyph: Mark.Battery, disabledReason: tacticalBlocker);
        var price = cost > 0 ? $"{cost:N0} CR" : terms is { Cells: > 0 } ? "QUOTA" : "TREATY";
        Control(new(60, 740, 360, 32), "INDUSTRIAL LEVERAGE", () =>
        {
            if (terms == null || terms != campaign.CrisisTerms(selectedSector))
            {
                Toast("Crisis terms changed. Review the cost again.", false);
                return;
            }
            Apply(new RespondToCrisis(CorridorCrisisResponse.IndustrialLeverage, selectedSector, cost));
        }, leverageBlocker is null && terms != null, visible: $"INDUSTRIAL LEVERAGE · {price}",
            glyph: Mark.Exchange, disabledReason: leverageBlocker);
    }

}

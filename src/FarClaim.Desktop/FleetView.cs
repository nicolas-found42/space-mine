using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum FleetFilter { All, Industry, Combat, Alerts }
    private FleetFilter fleetFilter;
    private static readonly string[] FleetFilterLabels = ["ALL", "TRADE/MINE", "COMBAT", "ALERTS"];
    private const string OriginStockStatus = "Origin stock ";

    private bool FleetMatches(Ship ship) => fleetFilter switch
    {
        FleetFilter.Alerts => FleetAlert(ship),
        FleetFilter.Combat => ship.Order.Duty is Duty.Patrol or Duty.Assault or Duty.Escort || ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital,
        FleetFilter.Industry => ship.Order.Duty is Duty.Mine or Duty.Haul or Duty.Salvage || ship.Hull is Hull.Miner or Hull.Hauler,
        _ => true
    };

    private static bool AtStockTarget(Ship ship) => ship.Voyage == Voyage.Waiting && ship.Order is { Duty: Duty.Haul, StockTarget: > 0 } &&
        ship.Status.StartsWith("Holding ", StringComparison.Ordinal) && ship.Status.Contains(" stock target · ", StringComparison.Ordinal);

    private static bool IsStalled(Ship ship) => ship.Voyage == Voyage.Waiting && !AtStockTarget(ship);

    private static bool WaitingForDepotRoom(Ship ship) => ship.Voyage == Voyage.Waiting && IsCargoDuty(ship.Order.Duty) &&
        !ship.Order.SettleAtExchange && (ship.Status.StartsWith("Depot has no free space · ", StringComparison.Ordinal) ||
            ship.Status.Contains(" depot limit · ", StringComparison.Ordinal));

    private static bool FleetAlert(Ship ship) => ship.Posting is null && IsStalled(ship) ||
        ship.Withdrawal is not null || ship.HitPoints < ship.MaximumHull * .65f;

    private string StandingOrderStatus(Ship ship) => ship.Voyage != Voyage.Departing ? ship.Status :
        planningPaused ? "Order accepted · starts on resume" : "Order accepted · crew preparing";

    private void DrawFleet()
    {
        var fleet = OwnedFleet();
        var listing = fleetFilter == FleetFilter.All ? fleet : fleet.Where(FleetMatches).ToArray();
        var maxOffset = Math.Max(0, listing.Length - FleetVisibleRows);
        fleetOffset = Math.Clamp(fleetOffset, 0, maxOffset);
        var ship = campaign.Find(selectedShip);
        if (ship is null || !ship.Alive || ship.Banner != Banner.Freehold) { ship = campaign.Flagship; SelectShip(ship); }
        Heading("Fleet operations", "Register, route and maintain your commissioned ships.");
        Metric(new(725, 132, 147, 61), "ACTIVE HULLS", $"{fleet.Length:N0}", Ink.Text);
        Metric(new(896, 132, 147, 61), "CREWED", $"{fleet.Count(value => value.Crew >= value.RequiredCrew):N0}", Cyan);
        Metric(new(1066, 132, 153, 61), "DELIVERED", $"{campaign.State.Progress.Delivered:N0} T", Ink.Mint);
        var alerts = fleet.Count(FleetAlert);
        Metric(new(1242, 132, 161, 61), "ALERTS", $"{alerts:N0}", alerts == 0 ? Ink.Dim : Ink.Amber);
        Surface(new(38, 218, 400, 625), Cyan);
        Surface(new(455, 218, 950, 625), Ink.Amber);
        draw.Head("Active registry", 59, 231, 33, Ink.Text);
        draw.Right($"{(listing.Length == 0 ? 0 : fleetOffset + 1)}-{Math.Min(listing.Length, fleetOffset + FleetVisibleRows)} OF {listing.Length}",
            417, 246, 12, Ink.Dim);
        var y = 304;
        foreach (var item in listing.Skip(fleetOffset).Take(FleetVisibleRows))
        {
            DrawRegistryCard(item, item.Id == ship.Id, y);
            y += 47;
        }
        if (listing.Length == 0)
            Label("No vessels match this filter.", 60, 322);
        for (var n = 0; n < FleetFilterLabels.Length; n++)
        {
            var filter = (FleetFilter)n;
            Control(new(59 + n * 90, 274, 86, 24), FleetFilterLabels[n], () =>
            {
                fleetFilter = filter;
                fleetOffset = 0;
                if (campaign.Find(selectedShip) is { } active && FleetMatches(active)) return;
                if (OwnedFleet().FirstOrDefault(FleetMatches) is { } replacement) SelectShip(replacement);
            }, true, fleetFilter == filter, ControlStyle.Tab);
        }
        if (maxOffset > 0)
        {
            Button(new(59, 788, 172, 35), "PREVIOUS", () => fleetOffset = Math.Max(0, fleetOffset - 7), fleetOffset > 0);
            Button(new(241, 788, 177, 35), "MORE", () => fleetOffset = Math.Min(maxOffset, fleetOffset + 7), fleetOffset < maxOffset);
        }

        if (listing.Length <= 5)
        {
            Section("FLEET READINESS", 60, 602, Cyan, Mark.Fleet);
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
        var owner = ship.Id == campaign.State.Flagship;
        var repair = campaign.QuoteRepair(ship);
        if (showCrewPostings && !owner)
        {
            DrawCrewPostings(ship);
            return;
        }
        draw.Head(Trim(ship.Name, 418, 42), 485, 242, 42, Ink.Text);
        var hullPlate = new Rectangle(1220, 240, 159, 133);
        Surface(hullPlate, Cyan, grid: true);
        DrawShipAssembly(ship, new(1300, 302), 137, 0, true);
        DrawTrimmed($"FC-{ship.Id.Value:000} / {Catalog.Ship(ship.Hull).Name.ToUpperInvariant()} / {Catalog.Sector(ship.Sector).Name}", 489, 301, 420, 15, Ink.Amber);
        if (!owner)
        {
            Button(new(922, 244, 284, 34), "REGIONAL POSTINGS", () => showCrewPostings = true,
                campaign.State.Progress.Delivered >= 18 || ship.Posting is not null);
            var withdrawal = ship.Withdrawal;
            if (withdrawal is { Phase: WithdrawalPhase.AtYard })
            {
                var resume = campaign.CanResumeDuty(ship);
                Button(new(922, 297, 284, 34), resume ? "RESUME STANDING ORDER" : "RELEASE TO STANDBY",
                    () => Apply(new ResumeDuty(ship.Id, !resume)), ship.HitPoints >= .9f * ship.MaximumHull, resume);
            }
            else if ((withdrawal is null || withdrawal.Phase == WithdrawalPhase.YardLost) && campaign.FindWithdrawalYard(ship) is { } yard)
                Button(new(922, 297, 284, 34), $"WITHDRAW TO {Catalog.Sector(yard).Mark}",
                    () => Apply(new Withdraw(ship.Id, yard)), ship.Crew >= ship.RequiredCrew);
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
        var status = peaceBlocker is { } atPeace ? $"Staged for assault · {Catalog.Faction(atPeace).Name} is at peace" :
            routeBlocker is { } blockedAt ? DescribeBlockedHaulPort(blockedAt) :
            stockBlocked ? $"{Catalog.Sector(ship.Order.Source).Name} {(depotOrigin ? "depot" : "Exchange")} stock {ship.Status[OriginStockStatus.Length..]}" :
            AtStockTarget(ship) ? $"{Catalog.Sector(ship.Order.Destination).Name} · Active stock target met ({ship.Order.StockTarget} T)" :
            depotWaiting ? $"{Catalog.Sector(ship.Order.Destination).Name} · {ship.Status[..ship.Status.IndexOf(" · ", StringComparison.Ordinal)]}" :
            StandingOrderStatus(ship);
        var warning = peaceBlocker is not null || routeBlocker is not null || FleetAlert(ship);
        var statusTone = ship.HitPoints < ship.MaximumHull * .3f ? Ink.Red : warning ? Ink.Amber :
            orderPending ? Cyan : Ink.Mint;
        CutFill(new(489, 333, 716, 32), 5, Ink.Mix(Instrument, statusTone, .13f));
        DrawMark(warning ? Mark.Warning : orderPending ? Mark.Radio : Mark.Check, new(505, 349), 7, statusTone);
        DrawTrimmed(status, 522, 340, 668, 15, statusTone);
        Metric(new(489, 377, 149, 49), "CREW", $"{ship.Crew}/{ship.RequiredCrew}", Ink.Mint,
            ship.Crew / (float)ship.RequiredCrew);
        Metric(new(654, 377, 149, 49), "FUEL", owner ? "HELM" : $"{ship.Fuel} HOPS", Ink.Amber,
            owner ? null : ship.Fuel / 23f);
        Metric(new(819, 377, 149, 49), "HOLD", $"{ship.Cargo.Total}/{ship.Capacity} T", Cyan,
            ship.Cargo.Total / (float)ship.Capacity);
        Metric(new(984, 377, 149, 49), "HULL", $"{ship.HitPoints:0}/{ship.MaximumHull}", statusTone,
            ship.HitPoints / ship.MaximumHull);
        DrawTrimmed($"{ship.Deliveries:N0} DELIVERIES", 1154, 382, 220, 13, Ink.Dim);
        DrawTrimmed($"{ship.TonsDelivered:N0} T · {ship.LifetimeMargin:+#,0;-#,0;0} CR NET", 1154, 404, 220, 13, Ink.Text);
        var deliveryAt = ship.Shipment?.Destination ?? ship.Order.Destination;
        var deliverySpec = Catalog.Sector(deliveryAt);
        var depotDelivery = !owner && routeBlocker is null && IsCargoDuty(ship.Order.Duty) &&
            !(ship.Shipment?.Sale ?? ship.Order.SettleAtExchange) && campaign.At(deliveryAt).Port?.Owner == ship.Banner;
        if (ship.Withdrawal is { Phase: WithdrawalPhase.AtYard } && ship.HitPoints < ship.MaximumHull && repair.Blocker is { } reason)
            DrawTrimmed(reason, 489, 436, 850, 15, Ink.Amber);
        else if (routeBlocker is not null)
            Label("Change the port for this order, or restore access.", 489, 436, Ink.Amber);
        else if (ship.Shipment is { } itemShipment)
        {
            var settlement = itemShipment.Sale ? $"{itemShipment.Payout:N0} CR ON DELIVERY" : "DEPOT STOCK · NO PAYOUT";
            DrawTrimmed($"{itemShipment.Units} T → {deliverySpec.Name} · {settlement}", 489, 436, 608, 15, Ink.Mint);
        }
        else if (ship.Freight is { } contract)
            Label($"CONTRACT {contract.Id.Value} · {contract.Terms.Units} T → {Catalog.Sector(contract.Terms.Destination).Name}", 489, 436, Ink.Mint);
        else if (ship.Order.Ward is { } ward)
            Label($"WARD {campaign.Find(ward)?.Name ?? "LOST"}  /  {WardReadout(campaign.AssessWard(ship))}", 489, 436, Ink.Mint);
        else if (ship.Assault is { } assault)
        {
            var time = (int)Math.Ceiling(Math.Max(0, assault.DueAt - campaign.State.Tick) / (double)Campaign.TicksPerSecond);
            Label(assault.Interrupted ? $"ASSAULT INTERRUPTED · SHIELD BREAK · RETRY IN {time}s" :
                $"ASSAULT WINDING · {Catalog.Sector(assault.Target).Name} · STRIKE IN {time}s", 489, 436, Ink.Amber);
        }
        else if (stockBlocked)
        {
            var material = Campaign.MaterialName(ship.Order.Material);
            DrawTrimmed(depotOrigin ? $"Add {material} above the depot reserve, or choose another origin." :
                $"Choose an Exchange with {material} in stock.", 489, 436, 608, 15, Ink.Amber);
        }
        else if (AtStockTarget(ship))
            Label("Hauler waits until the receiving depot needs more stock.", 489, 436, Ink.Mint);
        else if (depotWaiting)
            Label("Crew retries delivery when the depot has room.", 489, 436, Ink.Amber);
        else if (depotDelivery)
            DrawTrimmed($"{deliverySpec.Name} depot · Unpaid stock. Sell at Exchange pays for new loads.",
                489, 436, 608, 14, Ink.Amber);
        else if (!owner && IsCargoDuty(ship.Order.Duty) && campaign.At(deliveryAt).Port is { } destination &&
            (ship.Order.SettleAtExchange || destination.Owner != ship.Banner))
            DrawTrimmed($"{deliverySpec.Name} Exchange · Proceeds depend on buyer demand.", 489, 436, 850, 15, Ink.Mint);
        else if (ship.ProspectingSector is { } belt && belt != ship.Order.Source)
            Label($"PROSPECTING / {Catalog.Sector(belt).Name}", 489, 436, Ink.Mint);
        else if (!owner && orderDuty != Duty.Standby)
        {
            var missing = ship.RequiredCrew - ship.Crew;
            if (missing > 0) Label($"Hire {missing} at the current yard wage to activate this order.", 489, 436, Ink.Amber);
            else if (orderDuty == Duty.Haul && orderStart == orderEnd)
                Label("Select two different ports for this haul.", 489, 436, Ink.Amber);
            else if (ship.Order.Duty == Duty.Standby)
                Label(orderDuty switch
                {
                    Duty.Patrol => "Review the watch sectors, then transmit the patrol.",
                    Duty.Assault => "Review the target sector, then transmit the assault order.",
                    _ => "Review the work sector and destination, then transmit the order."
                }, 489, 436, Ink.Amber);
        }
        SectorId? stockView = stockBlocked ? ship.Order.Source : depotDelivery ? deliveryAt : null;
        if (routeBlocker is { } routeAt)
            Control(new(1103, 431, 264, 29), "VIEW ROUTE BLOCKER", () =>
            {
                selectedSector = routeAt;
                ChooseAtlasLayer(ChartLayer.Routes);
                Navigate(Deck.Atlas);
            }, style: unchangedBlockedDraft ? ControlStyle.Primary : ControlStyle.Secondary,
                glyph: Mark.Atlas, primaryFocus: unchangedBlockedDraft);
        else if (stockView is { } stockAt && ship.Withdrawal is null && ship.Freight is null)
            Control(new(1103, 431, 264, 29), stockBlocked ? "VIEW ORIGIN STOCK" : "VIEW DELIVERY DEPOT", () =>
            {
                selectedSector = stockAt;
                commodity = stockBlocked ? ship.Order.Material : ship.Shipment?.Material ?? ship.Order.Material;
                service = ServicePage.Exchange;
                Navigate(Deck.Station);
            }, glyph: Mark.Depot);
        draw.Rect(488, 467, 881, 1, Ink.Line);
        if (owner)
        {
            var bay = new Rectangle(488, 475, 881, 258);
            Illustration(art.Hangar, bay, 255);
            draw.HorizGradRect(bay, Ink.Background, Color.Transparent);
            draw.HorizGradRect(new(bay.X, bay.Y, 495, bay.Height), Ink.Background, Color.Transparent);
        }
        Section(owner ? "FLAGSHIP  /  SHIPYARD" : "STANDING ORDERS", 489, 491, Ink.Amber, Mark.Charter);
        var draftDestination = campaign.At(orderEnd).Port;
        var exchangeRequired = draftDestination is not null && draftDestination.Owner != ship.Banner;
        var willSell = exchangeRequired || sellFleetCargo;
        if (owner)
        {
            Label("This ship is under manual control.", 489, 530, Ink.Text);
            Label("Commission a hull for crewed orders.", 489, 551, Ink.Text);
            Control(new(489, 586, 297, 45), "OPEN SHIPYARD", () => { service = ServicePage.Shipyard; selectedSector = campaign.Flagship.Sector; Navigate(Deck.Station); }, style: ControlStyle.Primary, glyph: Mark.Yard);
        }
        else
        {
            Keycap("PGUP", 674, 486, Cyan);
            draw.Text("FOCUS DUTY", 736, 491, 13, Ink.Dim);
            if (IsCargoDuty(orderDuty))
            {
                var exchangeMissing = willSell && draftDestination is not null && !draftDestination.Has(Facility.Exchange);
                var delivery = draftDestination is null ? "NO STATION AT DELIVERY SECTOR" :
                    exchangeMissing ? "DRAFT · DESTINATION EXCHANGE NOT BUILT" : willSell ? "DRAFT · SELL AT EXCHANGE FOR CREDITS" :
                    "DRAFT · STORE IN DEPOT WITHOUT PAYOUT";
                draw.Right(delivery, 1354, 492, 14, draftDestination is null || exchangeMissing ? Ink.Amber : Cyan);
            }
            else if (orderDuty == Duty.Patrol && orderStart == Catalog.Home && orderEnd == Catalog.Home &&
                !(ship.Order.Duty == Duty.Patrol && ship.Order.Source == Catalog.Home && ship.Order.Destination == Catalog.Home) &&
                HomeDefenceAlert() is { Defence: not null })
                draw.Right("DRAFT · HOME DEFENCE PATROL", 1354, 492, 14, Ink.Amber);
            var visibleDuties = Catalog.Duties.Where(duty => duty != Duty.Found).ToArray();
            var x = 488;
            foreach (var item in visibleDuties)
            {
                var pick = item;
                Control(new(x, 524, 118, 40), item.ToString().ToUpperInvariant(), () => orderDuty = pick, true, orderDuty == item,
                    ControlStyle.Tab, DutyMarks[(int)item]);
                x += 124;
            }
            CutFill(new(480, 577, 891, 86), 7, Ink.Mix(Instrument, Cyan, .09f));
            if (orderDuty == Duty.Assault) DrawAssaultTarget(ship);
            else if (orderDuty == Duty.Patrol)
            {
                Label("FIRST WATCH SECTOR", 489, 587, Ink.Amber);
                CycleSector(488, 615, orderStart, id => orderStart = id);
                DrawMark(Mark.Transit, new(768, 634), 8, Cyan);
                Label("SECOND WATCH SECTOR", 789, 587, Ink.Amber);
                CycleSector(788, 615, orderEnd, id => orderEnd = id);
                Label(orderStart == orderEnd ? "HOLDS IN THE SELECTED SECTOR" : "ALTERNATES BETWEEN SECTORS", 1089, 623, Ink.Text);
            }
            else
            {
                var pickup = orderDuty == Duty.Haul ? campaign.At(orderStart).Port : null;
                var pickupTitle = pickup is null ? "WORK SECTOR / ORIGIN" :
                    !campaign.Accessible(ship.Banner, orderStart) ? "ORIGIN PORT CLOSED" : pickup.Owner == ship.Banner
                    ? $"DEPOT STOCK · {pickup.Stock[orderMaterial]} T" : $"EXCHANGE STOCK · {pickup.MarketStock[orderMaterial]} T";
                Label(pickupTitle, 489, 587);
                Label("DELIVERY / RETURN PORT", 789, 587);
                DrawMark(Mark.Transit, new(768, 634), 8, Cyan);
                DrawMark(Mark.Transit, new(1069, 634), 8, Cyan);
                Label(orderDuty == Duty.Escort ? "ESCORT WARD" : "COMMODITY", 1090, 587);
                CycleSector(488, 615, orderStart, id => orderStart = id);
                CycleSector(788, 615, orderEnd, id => orderEnd = id);
                if (orderDuty == Duty.Escort)
                    Button(new(1089, 615, 264, 39), orderWard is { } wardId ? campaign.Find(wardId)?.Name ?? "WARD LOST" : "LANE SCREEN",
                        () => CycleWard(ship), orderWard is not null || fleet.Any(candidate => campaign.CanEscortWard(ship, candidate)));
                else CycleMaterial(1089, 615, orderMaterial, material => orderMaterial = material);
            }
            var captured = ship.Id;
            var needsCrew = ship.Crew < ship.RequiredCrew;
            var canTransmit = ship.Withdrawal is null && ship.Posting is null && (orderDuty == Duty.Standby ||
                !needsCrew && (orderDuty != Duty.Haul || orderStart != orderEnd));
            Control(new(489, 677, 271, 44), "TRANSMIT ORDER", () => Apply(new Assign(captured, new(orderDuty, orderStart, orderEnd, orderMaterial, sellFleetCargo, orderDuty == Duty.Mine && prospectNearby, orderDuty == Duty.Haul ? deliveryStockTarget : 0, orderDuty == Duty.Escort ? orderWard : null))),
                canTransmit, style: unchangedBlockedDraft ? ControlStyle.Secondary : ControlStyle.Primary,
                glyph: Mark.Radio, primaryFocus: !unchangedBlockedDraft && !needsCrew && canTransmit);
            Control(new(775, 677, 271, 44), "RECRUIT CREW", () =>
            {
                if (Apply(new Recruit(captured, ship.RequiredCrew)).Ok && !pointerActivation && ship.Crew >= ship.RequiredCrew)
                    focusOrderAfterRecruit = true;
            },
                needsCrew, glyph: Mark.Fleet, visible: needsCrew ? $"HIRE {ship.RequiredCrew - ship.Crew} CREW" : null,
                primaryFocus: needsCrew);
            var helmBlocker = HelmBlocker(ship);
            Control(new(1062, 677, 271, 44), "TAKE HELM", () => Apply(new SwitchFlagship(captured)),
                campaign.Flagship.Docked, style: helmBlocker is null ? ControlStyle.Primary : ControlStyle.Secondary,
                glyph: helmBlocker is null ? Mark.Pilot : Mark.Lock);
            if (helmBlocker is not null)
                DrawTrimmed(helmBlocker, 1063, 659, 267, 12, Ink.Amber);
        }
        var id = ship.Id;
        if (!owner)
        {
            var fuelBlocker = FuelTransferBlocker(ship);
            Control(new(489, 729, 271, 28), "DELIVER ONE FUEL CELL", () => Apply(new DeliverFuel(id)),
                fuelBlocker is null, glyph: Mark.Cells, visible: fuelBlocker ?? $"TRANSFER CELL · +{HopsPerFuelCell} HOPS");
            var canEditSettlement = IsCargoDuty(orderDuty);
            Control(new(775, 729, 132, 28), "DEPOT SETTLEMENT", () => sellFleetCargo = false,
                canEditSettlement && !exchangeRequired, !willSell, ControlStyle.Tab, Mark.Depot, visible: "DEPOT");
            Control(new(914, 729, 132, 28), "EXCHANGE SETTLEMENT", () => sellFleetCargo = true,
                canEditSettlement, willSell, ControlStyle.Tab, Mark.Exchange, visible: "EXCHANGE");
            if (orderDuty == Duty.Mine)
                Button(new(1062, 729, 271, 28), prospectNearby ? "BELTS / PROSPECT NEARBY" : "BELTS / FIXED SOURCE",
                    () => prospectNearby = !prospectNearby, true, prospectNearby);
            else if (orderDuty == Duty.Haul)
                Control(new(1062, 729, 271, 28), "STOCK TARGET",
                    () => deliveryStockTarget = deliveryStockTarget switch { 0 => 15, 15 => 30, 30 => 60, 60 => 90, _ => 0 },
                    true, deliveryStockTarget > 0, visible: deliveryStockTarget > 0 ? $"DRAFT TARGET / {deliveryStockTarget} T" : "DRAFT TARGET / NONE");
        }
        var repairLabel = repair.Alloy > 0 ? $"REPAIR {repair.Price:N0} CR / {repair.Alloy} T ALLOY" :
            repair.Price > 0 ? $"REPAIR HULL / {repair.Price:N0} CR" : "REPAIR HULL";
        Control(new(488, 765, 271, 43), repairLabel, () => Apply(new Repair(id, repair.Price, repair.Alloy)), repair.Blocker is null, glyph: Mark.Yard);
        Control(new(775, 765, 271, 43), "REFIT SHIP", () => { selectedSector = ship.Sector; service = ServicePage.Fittings; Navigate(Deck.Station); }, glyph: Mark.Core);
        Control(new(1062, 765, 271, 43), peaceBlocker is null ? "LOCATE ON ATLAS" : "REVIEW DIPLOMACY", () =>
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
        var name = Catalog.Sector(at).Name;
        return campaign.At(at).Port is { } port
            ? $"{name} closed to Freehold · Held by {Catalog.Faction(port.Owner).ShortName}"
            : $"{name} has no port for this haul";
    }

    private void DrawAssaultTarget(Ship ship)
    {
        Label("ASSAULT TARGET SECTOR", 789, 587, Ink.Amber);
        CycleSector(788, 615, orderStart, id => orderStart = id);
        if (campaign.At(orderStart).Port is not { } target || target.Owner == ship.Banner)
        {
            Label("NO RIVAL PORT AT TARGET", 489, 587);
            DrawTrimmed("Crew holds in this sector.", 489, 622, 282, 14, Ink.Text);
            return;
        }
        var hostile = campaign.Between(ship.Banner, target.Owner) == Relation.War;
        Section(Catalog.Faction(target.Owner).Name.ToUpperInvariant(), 489, 584, hostile ? Ink.Red : Ink.Amber, Mark.Station);
        DrawTrimmed(hostile ? "Engages in siege range." : "Stages on arrival.", 489, 620, 282, 14, Ink.Text);
        if (!hostile) DrawTrimmed("Requires war to engage.", 489, 639, 282, 13, Ink.Dim);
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

    private void DrawRegistryCard(Ship ship, bool selected, int y)
    {
        var helm = ship.Id == campaign.State.Flagship;
        var alert = FleetAlert(ship);
        var tone = alert ? Ink.Amber : selected ? Cyan : Ink.Dim;
        var status = helm ? "HELM" : ship.Posting is not null ? "POSTING" : ship.Withdrawal is not null ? "REPAIR" :
            AtStockTarget(ship) ? "TARGET MET" :
            WaitingForDepotRoom(ship) ? "DEPOT WAIT" :
            ship.Voyage == Voyage.Waiting ? "STALLED" :
            ship.Voyage == Voyage.InLane ? "IN LANE" : ship.Order.Duty.ToString().ToUpperInvariant();
        var box = new Rectangle(59, y, 360, 43);
        var label = ship.Name.ToUpperInvariant() + (helm ? " / HELM" : $" / {ship.Crew}/{ship.RequiredCrew}");
        Control(box, label, () => SelectShip(ship), true, selected, tint: tone, visible: "");
        draw.Sprite(art.Ship(ship.Banner, ship.Hull), new(83, y + 22), 44, 44, 0, Color.White);
        DrawTrimmed(ship.Name, 109, y + 3, 159, 15, Ink.Text);
        DrawMark(DutyMarks[(int)ship.Order.Duty], new(118, y + 31), 6, tone);
        DrawTrimmed($"{ship.Hull.ToString().ToUpperInvariant()} · {status}", 133, y + 23, 168, 12, tone);
        Segments(311, y + 8, 95, 5, ship.HitPoints / ship.MaximumHull, alert ? Ink.Amber : Ink.Mint, 8);
        Segments(311, y + 18, 95, 5, helm ? 0 : ship.Fuel / 23f, Ink.Amber, 8);
        Segments(311, y + 28, 95, 5, ship.Cargo.Total / (float)ship.Capacity, Cyan, 8);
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
        Button(new(x, y, 34, 39), "<", () => set(new((id.Value + Catalog.SectorCount - 1) % Catalog.SectorCount)));
        draw.Center(Catalog.Sector(id).Name, new(x + 132, y + 10), 15, Ink.Text);
        Button(new(x + 230, y, 34, 39), ">", () => set(new((id.Value + 1) % Catalog.SectorCount)));
    }

    private void CycleMaterial(int x, int y, Material current, Action<Material> set)
    {
        Button(new(x, y, 34, 39), "<", () => set((Material)(((int)current + Catalog.Materials.Length - 1) % Catalog.Materials.Length)));
        draw.Center(Campaign.MaterialName(current), new(x + 128, y + 10), 15, Ink.Text);
        Button(new(x + 230, y, 34, 39), ">", () => set((Material)(((int)current + 1) % Catalog.Materials.Length)));
    }
}

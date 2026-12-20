using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Mark[] ServiceMarks = [Mark.Exchange, Mark.Refinery, Mark.Yard, Mark.Core];
    private static readonly int[] MarketLots = [1, 5, 10, 20];
    private bool maxMarketLot;
    private Module? fittingPreview;
    private const int FittingRows = 3;
    private int fittingPage;
    private bool fittingKitsOpen;
    private bool stationOpenSector;
    private int limitOrderLot = 5;
    private static readonly int[] LimitOrderLots = [5, 10, 20];

    private void SelectSlot(Slot mount, Module? part)
    {
        slot = mount;
        fittingPage = 0;
        var modules = Catalog.ModulesForSlot(mount);
        for (var i = 0; i < modules.Length; i++)
            if (modules[i] == part) fittingPage = i / FittingRows;
    }

    private bool orderToolsOpen;
    private bool shipToolsOpen;

    private bool BackFromStationTools()
    {
        if (service == ServicePage.Exchange)
        {
            if (freightBoard) freightBoard = false;
            else if (limitOrdersOpen) limitOrdersOpen = false;
            else if (exchangeLedgerOpen) exchangeLedgerOpen = false;
            else if (orderToolsOpen) CloseOrderTools();
            else return false;
        }
        else if (service == ServicePage.Fittings && workshopShip == null)
        {
            if (powerPriorityOpen) powerPriorityOpen = false;
            else if (fittingKitsOpen) fittingKitsOpen = false;
            else if (shipToolsOpen) shipToolsOpen = false;
            else return false;
        }
        else return false;
        focus = hotspots.FindIndex(h => h.Label == (service == ServicePage.Exchange ? "ORDER TOOLS" : "MANAGE SHIP"));
        return true;
    }

    private void CloseOrderTools()
    {
        orderToolsOpen = exchangeLedgerOpen = limitOrdersOpen = false;
    }

    private void DrawServices()
    {
        var sector = campaign.At(selectedSector);
        var ship = campaign.Flagship;
        var port = sector.Port;
        var docked = ship.Docked && ship.Sector == sector.Id && campaign.Accessible(ship.Banner, sector.Id);
        var local = ship.Sector == sector.Id;
        var accent = port is null ? Ink.Amber : Procedural.Banners[(int)port.Owner];
        var subtitle = port is null ? "Orbital construction site" :
            $"{campaign.HouseLabel(port.Owner)} · LEVEL {port.Level}";
        Heading(PortName(sector.Id), subtitle);
        if (port is not null)
        {
            var frame = Procedural.Frame(sector.Id, port);
            draw.Sprite(art.Station(port.FrameOrigin ?? port.Owner, frame), new(499, 144), 66, 66, 0, Color.White);
            Glyph(port.Owner, new(556, 144), 13, accent);
            draw.Text(frame.ToString().ToUpperInvariant(), 581, 136, 12, accent);
            StatusTag(docked ? "BERTH SECURE" : "REMOTE RECORD",
                new(468, 179, 199, 24), docked ? Ink.Mint : accent, Mark.Station);
        }
        var x = 705;
        foreach (var page in Enum.GetValues<ServicePage>())
        {
            var current = page;
            Control(new(x, 143, 163, 40), page.ToString().ToUpperInvariant(), () =>
            {
                CloseOrderTools();
                shipToolsOpen = false;
                service = current;
                if (portraitConsole) FitViewport();
            }, true, current == service,
                ControlStyle.Tab, ServiceMarks[(int)page], tint: accent);
            x += 172;
        }
        if (ExpandedFittingView)
        {
            var selected = campaign.Find(selectedShip) ?? ship;
            Surface(ExpandedFittingSource, accent);
            DrawExpandedFittingControls(selected);
            DrawFittingBlueprint(selected);
            DrawStationExit(docked, accent);
            return;
        }
        Surface(new(38, 218, 957, 625), accent);
        Surface(new(1011, 218, 394, 625), accent);
        switch (service)
        {
            case ServicePage.Exchange: DrawExchange(sector, docked); break;
            case ServicePage.Facilities: DrawFacilities(sector, local); break;
            case ServicePage.Shipyard: DrawYard(sector); break;
            case ServicePage.Fittings: DrawFittings(); break;
        }
        if (service == ServicePage.Shipyard && port is not null && port.Has(Facility.Shipyard) &&
            (port.Owner == Banner.Freehold || campaign.IsHostedYard(sector.Id) || port.Build?.Buyer == Banner.Freehold))
            DrawYardSummary(sector.Id, port);
        else if (service == ServicePage.Fittings)
        {
            var outfitted = campaign.Find(selectedShip) ?? ship;
            if (fittingKitsOpen) DrawFittingKits(outfitted);
            else if (powerPriorityOpen) DrawPowerPriority(outfitted);
            else if (workshopShip == outfitted) DrawDraftPreview(outfitted);
            else DrawExchangePartner(outfitted);
        }
        else if (service == ServicePage.Exchange && !freightBoard)
            DrawExchangeOrders(sector, docked);
        else if (service == ServicePage.Facilities && port is { Owner: Banner.Freehold } ownedPort)
            DrawHubDirectorate(sector, ownedPort);
        else if (port is not null)
            DrawPortTelemetry(sector, port);
        else
        {
            draw.Head("Port summary", 1034, 245, 34, Ink.Text);
            StatusTag("UNBUILT ANCHOR", new(1035, 300, 199, 24), Ink.Amber, Mark.Found);
            if (campaign.AssessAnchor(sector.Id) is { } approach)
            {
                Metric(new(1035, 335, 162, 60), "ANCHOR RANGE", $"{approach.Distance}/{Campaign.AnchorRange} U",
                    approach.InRange ? Ink.Mint : Ink.Amber, approach.Distance / (float)Campaign.AnchorRange);
                Metric(new(1218, 335, 163, 60), "DRIFT", $"{approach.Speed}/{Campaign.AnchorSpeed} U/S",
                    approach.BelowSpeedLimit ? Ink.Mint : Ink.Amber, approach.Speed / (float)Campaign.AnchorSpeed);
                Control(new(1035, 400, 346, 38), "LOCATE ANCHOR", () =>
                {
                    constructionAnchor = sector.Id;
                    laneLocked = false;
                    claimCourse = null;
                    Navigate(Deck.Cockpit);
                }, style: ControlStyle.Primary, glyph: Mark.Found, primaryFocus: !approach.Ready);
            }
            else Label("Carry alloy and cells into this sector.", 1035, 345);
        }
        DrawStationExit(docked, accent);
    }

    private void DrawStationExit(bool docked, Color accent)
    {
        var action = ExpandedFittingView ? new Rectangle(1112, 768, 270, 43) : new Rectangle(1035, 768, 346, 43);
        if (docked)
            Control(action, "DEPART BERTH", () => { if (Apply(new Dock()).Ok) Navigate(Deck.Cockpit); },
                style: ControlStyle.Secondary, glyph: Mark.Transit, tint: accent,
                shortcut: controllerActive ? null : Shortcut(Bind.Dock));
        else
            Control(action, "RETURN TO FLIGHT", () => Navigate(Deck.Cockpit), glyph: Mark.Pilot);
    }

    private void DrawExpandedFittingControls(Ship ship)
    {
        foreach (var hardpoint in Catalog.Slots)
        {
            var mount = hardpoint;
            var button = new Rectangle(605 + (int)mount * 98, 272, 93, 36);
            Control(button, mount.ToString().ToUpperInvariant(), () =>
            {
                SelectSlot(mount, ship.Fit.At(mount));
                fittingPreview = null;
            }, true, slot == mount, ControlStyle.Tab, SlotMarks[(int)mount]);
            if (ship.Fit.At(mount) is not null) draw.Rect(button.Right - 10, button.Y + 5, 4, 4, Ink.Mint);
        }
        var installed = ship.Fit.At(slot);
        var usable = Catalog.Ship(ship.Hull).SupportsSlot(slot) &&
            Catalog.Modules.Any(module => Catalog.Part(module).Slot == slot && module != installed);
        Control(new(1112, 470, 270, 42), "COMPARE NEXT MODULE", () =>
        {
            var options = Catalog.Modules.Where(module => Catalog.Part(module).Slot == slot && module != installed).ToArray();
            var index = fittingPreview is { } selected ? Array.IndexOf(options, selected) : -1;
            fittingPreview = options[(index + 1) % options.Length];
            SelectSlot(slot, fittingPreview);
        }, usable, glyph: Mark.Core,
            disabledReason: !Catalog.Ship(ship.Hull).SupportsSlot(slot) ? "THIS HULL HAS NO SUCH SOCKET" :
                "NO OTHER MODULE FOR THIS SOCKET");
        if (fittingPreview is not null)
            Control(new(1112, 518, 270, 31), "CLEAR COMPARISON", () => fittingPreview = null);
    }

    private void DrawExchange(Sector sector, bool docked)
    {
        if (freightBoard)
        {
            DrawFreightBoard(sector.Id, docked);
            return;
        }
        draw.Head(docked && campaign.Flagship.Packed.Total > 0 ? "Exchange" : "Commodity exchange", 59, 245, 35, Ink.Text);
        var relief = ReliefWaitingAt(sector.Id);
        Control(new(753, 247, 205, 39), "FREIGHT CONTRACTS", () => { freightBoard = true; incomingRelief = false; freightOfferIndex = 0; },
            style: relief ? ControlStyle.Primary : ControlStyle.Secondary, glyph: relief ? Mark.Charter : Mark.None,
            visible: relief ? "RELIEF HAUL" : null);
        if (sector.Port is not { } port)
        {
            Label("This anchor does not have an exchange.", 61, 310);
            return;
        }
        const int stockRight = 360, incoming = 440, priceCenter = 585, depotRight = 755, cargoRight = 889;
        Label("COMMODITY", 64, 298);
        draw.Right("PORT", stockRight, 298, 15, Ink.Dim);
        draw.Center("INBOUND", new(incoming, 298), 15, Ink.Dim);
        draw.Center("BID / ASK", new(priceCenter, 298), 15, Ink.Dim);
        draw.Right("DEPOT", depotRight, 298, 15, Ink.Dim);
        draw.Right("YOUR SHIP", cargoRight, 298, 15, Ink.Dim);

        void Stock(int right, int top, int units, int capacity, Color text, Color tint)
        {
            var amount = $"{units} T";
            draw.Right(amount, right, top + 8, TextSizeInside(draw.Mono, amount, 17, 91, 22), text);
            if (units <= 0 || capacity <= 0) return;
            draw.Rect(right - 80, top + 33, 80, 3, Ink.Line);
            draw.Rect(right - 80, top + 33, Math.Clamp(80f * units / capacity, 1, 80), 3, tint);
        }

        var ship = campaign.Flagship;
        var y = 326;
        foreach (var material in Catalog.Materials)
        {
            var current = material;
            var inv = campaign.Inventory(sector.Id, material);
            var quote = campaign.Market(sector.Id, material);
            if (commodity == material && port.Has(Facility.Exchange))
                DrawAskTrace(new(484, 247, 237, 39), sector.Id, material, quote.Ask);
            var box = new Rectangle(60, y - 2, 906, 42);
            var tint = Procedural.Materials[(int)material];
            var selected = commodity == material;
            var focused = box.Contains(cursor.ToPoint());
            var background = selected ? Ink.Mix(Instrument, tint, .14f) :
                focused ? Ink.Raised : Ink.PanelBottom;
            draw.Rect(box.X, box.Y, box.Width, box.Height, background);
            if (selected) draw.Rect(box.X, box.Y, 4, box.Height, tint);
            draw.Rect(61, y + 40, 904, 1, Ink.Line);
            DrawMark(CommodityMarks[(int)material], new(77, y + 20), 10, tint);
            DrawTrimmed(MaterialLabel(material), 99, y + 8, 180, 18, selected ? tint : Ink.Text);
            Stock(stockRight, y, inv.OnHand, port.MarketCapacity, Ink.Text, tint);
            if (inv.Inbound > 0) StatusTag($"+{inv.Inbound} T", new(incoming - 48, y + 7, 96, 27), Ink.Mint);
            else draw.Center("—", new(incoming, y + 10), 15, Ink.Dim);
            if (port.Has(Facility.Exchange))
            {
                draw.Right($"{quote.Bid}", priceCenter - 11, y + 10, 16, Ink.Mint);
                draw.Center("/", new(priceCenter, y + 10), 15, Ink.Dim);
                draw.Text($"{quote.Ask}", priceCenter + 13, y + 10, 16, Ink.Text);
            }
            else draw.Center("—", new(priceCenter, y + 10), 15, Ink.Dim);
            Stock(depotRight, y, inv.Private, port.WarehouseCapacity, Ink.Dim, tint);
            Stock(cargoRight, y, ship.Cargo[material], ship.Capacity, Cyan, Cyan);
            var label = $"SELECT {MaterialLabel(material)}";
            if (selected) DrawMark(Mark.Check, new(925, y + 20), 12, tint);
            if (HasKeyboardFocus(box, label)) CutOutline(box, 5, Ink.Text, 2);
            nextHotspots.Add(new(box, label, () => commodity = current, true,
                AccessibleText: $"{MaterialLabel(material)} · {inv.OnHand} tonnes at port · {inv.Private} in depot · {ship.Cargo[material]} aboard"));
            y += 45;
        }
        var tradePanel = new Rectangle(59, 601, 909, 178);
        draw.Rect(tradePanel.X, tradePanel.Y, tradePanel.Width, tradePanel.Height, Ink.Inset);
        draw.Rect(tradePanel.X, tradePanel.Y, tradePanel.Width, 1, Ink.BorderBright);
        var tintSelected = Procedural.Materials[(int)commodity];
        DrawMark(CommodityMarks[(int)commodity], new(83, 626), 12, tintSelected);
        draw.Head(MaterialLabel(commodity), 108, 608, 30, Ink.Text);
        draw.Right("SPOT TRADE", 425, 618, 15, Cyan);
        var market = port.Has(Facility.Exchange);
        var holdFree = Math.Max(0, ship.Capacity - ship.Cargo.Total);
        if (docked && ship.Packed.Total > 0)
        {
            var feed = ship.Packed[commodity] > 0 ? commodity : Catalog.Materials.First(m => ship.Packed[m] > 0);
            var shortfall = ship.Packed[feed] - holdFree;
            Control(new(314, 247, 157, 39), shortfall > 0 ? $"FREE {shortfall} T" : $"UNPACK {ship.Packed[feed]} T",
                () =>
                {
                    if (Apply(new PressOre(feed, true)).Ok) commodity = feed;
                }, shortfall <= 0, glyph: CommodityMarks[(int)feed],
                disabledReason: shortfall > 0 ? $"FREE {shortfall} T OF HOLD SPACE TO UNPACK" : null);
        }
        var reserved = ship.Freight is { Phase: FreightPhase.Loaded } freight && freight.Terms.Material == commodity ? freight.Terms.Units : 0;
        var movable = Math.Max(0, ship.Cargo[commodity] - reserved);
        var buyQuantity = maxMarketLot ? MaximumMarketPurchase(sector.Id, port, holdFree) : marketQuantity;
        var buyer = campaign.QuoteBuyer(sector.Id, commodity, maxMarketLot ? movable : marketQuantity);
        var sellQuantity = maxMarketLot ? buyer.ExecutableUnits : marketQuantity;
        var ownDepot = docked && port.Owner == Banner.Freehold;
        var depotRoom = ownDepot ? campaign.AvailableCapacity(sector.Id, market: false) : 0;
        var storeQuantity = maxMarketLot ? Math.Min(movable, depotRoom) : marketQuantity;
        var accessibleStock = Campaign.DepotSpendable(port, commodity, PortSupplyPriority.Market);
        var withdrawQuantity = maxMarketLot ? Math.Min(holdFree, accessibleStock) : marketQuantity;
        var sale = campaign.TradeQuote(sector.Id, commodity, -sellQuantity);
        var buy = campaign.TradeQuote(sector.Id, commodity, buyQuantity);
        var buyBlocker = !docked ? "DOCK HERE TO TRADE" : !market ? "EXCHANGE OFFLINE" :
            holdFree < buyQuantity || holdFree == 0 ? $"HOLD SPACE {holdFree} T" :
            port.MarketStock[commodity] < buyQuantity || port.MarketStock[commodity] == 0 ? $"STOCK {port.MarketStock[commodity]} T" :
            buy > campaign.Credits || buyQuantity == 0 ? $"BUYING FUNDS {campaign.Credits:N0} CR" :
            (long)port.Funds + buy > int.MaxValue ? "PORT TREASURY FULL" : null;
        var canSell = docked && market && sellQuantity > 0 && movable >= sellQuantity && buyer.ExecutableUnits >= sellQuantity
            && (long)campaign.Credits + sale <= int.MaxValue;
        var canStore = ownDepot && storeQuantity > 0 && movable >= storeQuantity && depotRoom >= storeQuantity;
        var canWithdraw = ownDepot && withdrawQuantity > 0 && holdFree >= withdrawQuantity && accessibleStock >= withdrawQuantity;
        var relaySupply = docked && commodity == Material.Cells && NeedsRelaySupply(port);
        var canSellHold = docked && market && HasSellableCargo(sector.Id, ship);
        var primary = relaySupply && canStore ? "STORE" :
            relaySupply && buyBlocker is null ? "BUY" :
            canSellHold ? "SELL HOLD" :
            buyBlocker is null ? "BUY" :
            canStore ? "STORE" :
            canWithdraw ? "WITHDRAW" : null;
        for (var i = 0; i < MarketLots.Length; i++)
        {
            var lot = MarketLots[i];
            Control(new(446 + 103 * i, 609, 99, 34), $"{lot}T", () => { marketQuantity = lot; maxMarketLot = false; },
                true, !maxMarketLot && marketQuantity == lot, ControlStyle.Tab);
        }
        Control(new(858, 609, 103, 34), "MAX", () => maxMarketLot = true, true, maxMarketLot, ControlStyle.Tab);
        Control(new(74, 729, 429, 43), "BUY", () => Apply(new Exchange(commodity, buyQuantity)),
            buyBlocker is null && buyQuantity > 0, style: primary == "BUY" ? ControlStyle.Primary : ControlStyle.Secondary,
            glyph: Mark.Haul, tint: Cyan, visible: buyBlocker is not null ? "BUY LOCKED" : $"BUY {buyQuantity}T · {buy} CR",
            accessibleText: buyBlocker is null ? $"Buy {buyQuantity} tonnes of {MaterialLabel(commodity)} for {buy} credits. Balance {campaign.Credits - buy:N0}." : "Buy lot",
            primaryFocus: primary == "BUY",
            disabledReason: buyBlocker ?? (buyQuantity <= 0 ? "SELECT A LOT TO BUY" : null));
        var sellBlocker = !docked ? "DOCK HERE TO TRADE" : !market ? "EXCHANGE OFFLINE" :
            sellQuantity <= 0 ? "SELECT A LOT TO SELL" : movable < sellQuantity ? $"HOLD HAS {movable} T AVAILABLE" :
            buyer.ExecutableUnits < sellQuantity ? "BUYER CANNOT TAKE THIS LOT" : "TRADE TREASURY LIMIT";
        Control(new(524, 729, 429, 43), "SELL", () => Apply(new Exchange(commodity, -sellQuantity)), canSell,
            glyph: Mark.Exchange, tint: Ink.Mint, visible: !canSell ? "SELL LOCKED" : $"SELL {sellQuantity}T · {sale} CR",
            accessibleText: canSell ? $"Sell {sellQuantity} tonnes of {MaterialLabel(commodity)} for {sale} credits. Balance {(long)campaign.Credits + sale:N0}." : "Sell lot",
            disabledReason: sellBlocker);
        if (!exchangeLedgerOpen && !limitOrdersOpen)
        {
            DrawCargoBay(ship);
            Section("DEPOT", 1035, 565, Cyan, Mark.Depot);
            var lotLabel = maxMarketLot ? "MAX" : $"{marketQuantity} T";
            draw.Right($"{MaterialLabel(commodity)}  /  {lotLabel}", 1380, 565, 16, Ink.Text);
            Control(new(1035, 490, 346, 49), "SELL HOLD", () => Apply(new TradeHold()),
                canSellHold, style: primary == "SELL HOLD" ? ControlStyle.Primary : ControlStyle.Secondary, glyph: Mark.Depot, tint: Ink.Amber,
                accessibleText: "Sell hold. Sell all available cargo at live prices.",
                primaryFocus: primary == "SELL HOLD",
                disabledReason: !docked ? "DOCK HERE TO TRADE" : !market ? "EXCHANGE OFFLINE" : "NO UNRESERVED CARGO TO SELL");
            Control(new(1035, 604, 169, 43), "STORE", () => Apply(new Store(commodity, -storeQuantity)),
                canStore, style: primary == "STORE" ? ControlStyle.Primary : ControlStyle.Secondary,
                visible: maxMarketLot ? $"STORE {storeQuantity} T" : null, primaryFocus: primary == "STORE",
                disabledReason: !ownDepot ? "DOCK AT AN OWNED DEPOT" : storeQuantity <= 0 ? "SELECT A LOT TO STORE" :
                    depotRoom < storeQuantity ? "DEPOT SPACE INSUFFICIENT" : "HOLD HAS NOTHING TO STORE");
            Control(new(1212, 604, 169, 43), "WITHDRAW", () => Apply(new Store(commodity, withdrawQuantity)),
                canWithdraw, style: primary == "WITHDRAW" ? ControlStyle.Primary : ControlStyle.Secondary,
                visible: maxMarketLot ? $"WITHDRAW {withdrawQuantity} T" : null, primaryFocus: primary == "WITHDRAW",
                disabledReason: !ownDepot ? "DOCK AT AN OWNED DEPOT" : withdrawQuantity <= 0 ? "NO UNRESERVED STOCK AVAILABLE" :
                    ownDepot && accessibleStock < withdrawQuantity ? "DEPOT PRIORITY RESERVES THIS STOCK" : $"HOLD SPACE {holdFree} T");
        }
        // Both previews end with the treasury balance the trade would leave, so a lot can be
        // judged against wages and refits without doing the arithmetic.
        void Outcome(int x, string action, int tons, long balance, string? reason)
        {
            draw.Rect(x, 651, 429, 1, Ink.Line);
            if (reason != null)
            {
                DrawMark(Mark.Lock, new(x + 13, 686), 9, Ink.Amber);
                DrawTrimmed($"{action} · {reason}", x + 35, 677, 390, 16, Ink.Amber);
                return;
            }
            var after = ship.Cargo[commodity] + tons;
            var color = tons > 0 ? Cyan : Ink.Mint;
            DrawMark(tons > 0 ? Mark.Haul : Mark.Exchange, new(x + 13, 671), 9, color);
            DrawTrimmed($"{action} {Math.Abs(tons)} T   /   SHIP {ship.Cargo[commodity]} → {after} T", x + 35, 661, 390, 16, Ink.Text);
            var total = $"{campaign.Credits:N0} → {balance:N0} CR";
            DrawTrimmed(total, x + 34, 684, 387, 24, color);
        }
        Outcome(74, "BUY", buyQuantity, campaign.Credits - buy, buyBlocker);
        Outcome(524, "SELL LOT", -sellQuantity, (long)campaign.Credits + sale, canSell ? null : sellBlocker);
        draw.Rect(511, 656, 1, 63, Ink.Line);
        var forecast = campaign.ForecastSupply(sector.Id, commodity, StockPool.Depot);
        var exchangeNote = relaySupply && primary == "SELL HOLD" && buy > campaign.Credits
            ? $"SELL HOLD · ALL SELLABLE CARGO · {buy - campaign.Credits:N0} CR SHORT FOR CELLS"
            : relaySupply ? RelaySupplyTicketNote(movable, market) :
            primary == "WITHDRAW" ? $"WITHDRAW {withdrawQuantity} T FROM DEPOT · NO CHARGE" :
            primary == "STORE" ? $"STORE {storeQuantity} T IN DEPOT · NO PAYOUT" :
            canSellHold ? "SELL HOLD · ALL SELLABLE CARGO AT LIVE PRICES" :
            docked ? $"EXCHANGE SALE · {DescribeBuyer(buyer)}" : "Dock here to trade or transfer cargo.";
        var assayIntake = commodity == Material.Relics ? campaign.OpenAssayIntake(sector.Id) : 0;
        if (assayIntake > 0)
            exchangeNote = $"ASSAY OFFICE · PREMIUM ON FIRST {assayIntake} T OF RELICS · LIVE BID INCLUDES PREMIUM";
        if (docked && ship.Packed.Total > 0 && !relaySupply)
            exchangeNote = $"SEALED {ship.Packed.Total} T · UNPACK BEFORE SALE";
        var noteTone = relaySupply ? Ink.Amber : canSellHold || primary is "WITHDRAW" or "STORE" ? Cyan :
            docked && buyer.Status != BuyerStatus.Open ? Ink.Amber : Ink.Dim;
        DrawTrimmed(exchangeNote, 64, 790, ownDepot ? 586 : 890, 15, noteTone);
        if (ownDepot)
            draw.Right($"DEPOT ROOM {depotRoom} T  ·  HOLD ROOM {holdFree} T", 959, 790, 12, Cyan);
        Label($"{DescribeSupply(forecast)} · LAST MINUTE {forecast.Delivered} T IN / {forecast.Consumed} T USED",
            64, 813, forecast.Condition is SupplyCondition.Shortfall or SupplyCondition.Delayed ? Ink.Amber : Ink.Dim);
    }

    private static bool NeedsRelaySupply(Port port) =>
        port is { Owner: Banner.Freehold, Integrity: > 0, Stock.Cells: 0 } && port.Has(Facility.Relay);

    private static string RelaySupplyTicketNote(int cellsAboard, bool market) => cellsAboard > 0
        ? "RELAY SUPPLY · STORE CELLS IN DEPOT TO RECHARGE"
        : market ? "RELAY SUPPLY · BUY CELLS, THEN STORE IN DEPOT"
        : "RELAY SUPPLY · BRING FLUX CELLS TO THIS DEPOT";

    private void SelectFluxCellTicket()
    {
        CloseOrderTools();
        commodity = Material.Cells;
        marketQuantity = 1;
        maxMarketLot = false;
        service = ServicePage.Exchange;
    }

    private bool HasSellableCargo(SectorId at, Ship ship)
    {
        foreach (var material in Catalog.Materials)
        {
            var reserved = ship.Freight is { Phase: FreightPhase.Loaded } freight && freight.Terms.Material == material
                ? freight.Terms.Units : 0;
            if (ship.Cargo[material] <= reserved) continue;
            var access = campaign.QuoteBuyer(at, material, 1);
            if (access.ExecutableUnits > 0 && (long)campaign.Credits + access.ExecutableValue <= int.MaxValue) return true;
        }
        return false;
    }

    private int MaximumMarketPurchase(SectorId sector, Port port, int freeHold)
    {
        if (!port.Has(Facility.Exchange)) return 0;
        var limit = Math.Min(freeHold, port.MarketStock[commodity]);
        var budget = Math.Min(campaign.Credits, int.MaxValue - port.Funds);
        var lower = 0;
        while (lower < limit)
        {
            var middle = lower + (limit - lower + 1) / 2;
            var quote = campaign.TradeQuote(sector, commodity, middle);
            if (quote > 0 && quote <= budget) lower = middle;
            else limit = middle - 1;
        }
        return lower;
    }

    private static string DescribeBuyer(BuyerQuote buyer) => buyer.Status switch
    {
        BuyerStatus.Open => $"BUYER LIMIT {buyer.ExecutableUnits} T / {buyer.ExecutableValue} CR",
        BuyerStatus.Closed => "EXCHANGE CLOSED BY WAR",
        BuyerStatus.CapacityCommitted => "BUYER STORAGE COMMITTED",
        BuyerStatus.Unfunded => "BUYER HAS NO FREE FUNDS",
        _ => "NO EXCHANGE AT THIS PORT"
    };

    private static string DescribeSupply(SupplyForecast forecast)
    {
        var stock = $"DEPOT {forecast.Stock} T";
        if (forecast.YardDemand > 0)
            return $"{stock} · YARD NEEDS {forecast.YardDemand} T" +
                (forecast.ArrivalSeconds is { } arrival ? $" · ETA {arrival}s" : "");
        return forecast.Condition switch
        {
            SupplyCondition.Shortfall => $"{stock} · SHORT {forecast.Shortfall} T" +
                (forecast.ArrivalSeconds is { } eta ? $" / ETA {eta}s" : " / NO CONFIRMED ETA"),
            SupplyCondition.Delayed => $"{stock} · {forecast.Inbound} T DELAYED",
            _ when forecast.ArrivalSeconds is { } eta => $"{stock} · +{forecast.Inbound} T IN · {eta}s",
            SupplyCondition.Observing => $"{stock} · AWAITING USAGE",
            _ => $"{stock} · {forecast.Protected} T PROTECTED"
        };
    }

    private void DrawFacilities(Sector sector, bool local)
    {
        draw.Head("Orbital facilities", 59, 245, 35, Ink.Text);
        var port = sector.Port;
        var accessBlocker = port is { Owner: not Banner.Freehold } ? "FOREIGN PORT" : port is { Integrity: <= 0 } ? "REPAIR STATION" : null;
        if (port is null)
        {
            Label("Build with carried hull alloy, flux cells, and credits.", 61, 282);
            var anchor = campaign.AssessAnchor(sector.Id);
            accessBlocker = campaign.IsDeadspace(sector.Id) ? "NO STABLE ANCHOR" :
                !local ? "REACH THIS SECTOR" : anchor is not { InRange: true } ? "APPROACH ANCHOR" :
                !anchor.Value.BelowSpeedLimit ? "BRAKE AT ANCHOR" : null;
        }
        var carrier = campaign.Flagship;
        var unreserved = AvailableConstructionCargo(carrier);
        var materialStock = (port?.Stock ?? default) + (local && (port is null || carrier.Docked) ? unreserved : default);
        var y = 314;
        foreach (var facility in Catalog.Facilities)
        {
            var item = facility;
            var spec = Catalog.Station(item);
            var installed = port?.Has(item) ?? false;
            var price = campaign.FacilityBuildPrice(sector.Id, item);
            var online = installed && port?.Integrity > 0 && (item != Facility.Relay || campaign.Supplied(sector.Id));
            var tint = online ? Ink.Mint : installed ? Ink.Amber : Cyan;
            CutFill(new(60, y - 9, 907, 62), 5, Ink.Mix(Instrument, tint, .07f));
            draw.Rect(60, y - 9, 901, 1, Ink.Line);
            DrawMark(FacilityMarks[(int)item], new(89, y + 21), 17, tint);
            draw.Head(spec.Name, 119, y - 1, 27, Ink.Text);
            DrawTrimmed(spec.Effect, 119, y + 33, item is Facility.Refinery or Facility.Relay ? 405 : 538, 13, Ink.Dim);
            if (!installed)
            {
                StatusTag($"{spec.Cost.Alloy} ALLOY", new(409, y + 3, 111, 28), materialStock.Alloy >= spec.Cost.Alloy ? Ink.Mint : Ink.Red, Mark.Alloy);
                StatusTag($"{spec.Cost.Cells} CELLS", new(531, y + 3, 111, 28), materialStock.Cells >= spec.Cost.Cells ? Ink.Mint : Ink.Red, Mark.Cells);
                StatusTag($"{price} CR", new(653, y + 3, 111, 28), campaign.Credits >= price ? Ink.Mint : Ink.Red, Mark.Credits);
            }
            if (item == Facility.Refinery)
            {
                if (installed && port is { Integrity: > 0, Owner: not Banner.Freehold } &&
                    (local || campaign.State.TollBatch?.Port == sector.Id))
                {
                    DrawTrimmed("2 ORE→1 ALLOY · 2 ICE→1 CELL", 534, y + 34, 240, 12, tint);
                    DrawTollRefining(sector.Id, 534, y + 1);
                }
                else if (installed && port is { Integrity: > 0 }) DrawRefineryInputs(sector.Id, port, y);
                else DrawTrimmed(port is { Owner: not Banner.Freehold } ? "2 ORE→1 ALLOY · 2 ICE→1 CELL" :
                    "ORE→ALLOY · ICE→CELL · SILICA→KIT", 534, y + 34, 240, 12, tint);
            }
            if (item == Facility.Relay && !installed)
                draw.Text("STORE EXTRA CELLS TO POWER THE RELAY", 526, y + 34, 12, Ink.Amber);
            if (item == Facility.Relay && installed && port is { } relay)
            {
                DrawTrimmed($"{relay.SupplySeconds} S CHARGE · {relay.Stock.Cells} T DEPOT CELLS", 534, y + 34, 241, 13, tint);
                if (local && carrier.Docked && NeedsRelaySupply(relay))
                {
                    Control(new(534, y + 1, 236, 27), "OPEN FLUX CELLS", SelectFluxCellTicket,
                        style: ControlStyle.Primary, glyph: Mark.Cells, primaryFocus: true);
                }
                else if (local && NeedsRelaySupply(relay))
                    Control(new(534, y + 1, 236, 27), "DOCK TO SUPPLY [F1]", () => Navigate(Deck.Cockpit),
                        style: ControlStyle.Primary, glyph: Mark.Station);
            }
            var shortOnMaterials = !materialStock.Covers(spec.Cost);
            var materialBlocker = !shortOnMaterials ? null : local && !carrier.Docked && port is { } existingPort &&
                (existingPort.Stock + unreserved).Covers(spec.Cost) ? "DOCK TO USE HOLD" : "NEED MATERIALS";
            var blocker = accessBlocker ?? materialBlocker ?? (campaign.Credits < price ? "NEED CREDITS" : null);
            var canBuild = !installed && blocker is null;
            var deployRelay = canBuild && port is null && item == Facility.Relay;
            var status = online ? "ONLINE" : installed ? "OFFLINE" : blocker ?? "BUILD";
            var action = canBuild && item == Facility.Refinery ? "BUILD REFINERY" : status;
            Control(new(783, y + 3, 183, 39), action, () => Apply(new Construct(sector.Id, item)),
                canBuild, installed, style: deployRelay ? ControlStyle.Primary : ControlStyle.Secondary,
                glyph: FacilityMarks[(int)item], tint: tint, primaryFocus: deployRelay, visible: status,
                disabledReason: installed ? "ALREADY INSTALLED" : blocker);
            y += 71;
        }
        if (port is { } existing)
        {
            var cost = Campaign.UpgradeCost(existing.Level);
            Surface(new(59, 757, 908, 62), Ink.Amber);
            Section(existing.Level >= 3 ? "STATION AT MAXIMUM LEVEL" : $"PORT EXPANSION · LV {existing.Level} → LV {existing.Level + 1}",
                72, 767, Ink.Amber, Mark.Found);
            if (existing.Level < 3)
                Label($"{cost.Alloy} ALLOY + {cost.Cells} CELLS · {Campaign.UpgradePrice(existing.Level)} CR · +110 T STORAGE",
                    96, 793, Ink.Dim);
            Control(new(783, 766, 183, 46), "EXPAND PORT", () => Apply(new Upgrade(sector.Id)),
                existing.Owner == Banner.Freehold && existing.Level < 3, style: ControlStyle.Primary,
                disabledReason: existing.Owner != Banner.Freehold ? "FREEHOLD STATION REQUIRED" : "STATION AT MAXIMUM LEVEL");
        }
        else Label("The build uses its cells. Store extra cells in the new depot to power the relay.", 63, 780, Ink.Amber);
    }

    private Hull yardPreview;

    private void DrawYard(Sector sector)
    {
        draw.Head("Order on slipway", 59, 245, 35, Ink.Text);
        var specialists = yardPreview >= Hull.Surveyor;
        Control(new(610, 243, 161, 42), "STANDARD", () => yardPreview = Hull.Rig,
            selected: !specialists, style: ControlStyle.Tab);
        Control(new(780, 243, 185, 42), "SPECIALISTS", () => yardPreview = Hull.Surveyor,
            selected: specialists, style: ControlStyle.Tab);
        var y = 315;
        var port = sector.Port;
        var hosted = campaign.IsHostedYard(sector.Id);
        var yard = port is not null && port.Has(Facility.Shipyard);
        foreach (var hull in Catalog.Hulls)
        {
            if ((hull >= Hull.Surveyor) != specialists) continue;
            var current = hull;
            var spec = Catalog.Ship(hull);
            CutFill(new(61, y - 8, 910, 63), 6, Ink.Mix(Instrument, Cyan, .09f));
            if (yard && port!.Build == null)
                Control(new(66, y - 7, 83, 61), $"PREVIEW {spec.Name.ToUpperInvariant()}", () => yardPreview = current,
                    selected: hull == yardPreview, style: ControlStyle.Tab, visible: "");
            DrawGrid(new(66, y - 7, 83, 61), Cyan, 16);
            draw.Sprite(art.Ship(Banner.Freehold, hull), new(108, y + 23), 74, 74, 0, Color.White);
            draw.Head(spec.Name, 158, y - 1, 27, Ink.Text);
            var mounts = Catalog.Mounts(hull);
            draw.Text($"{mounts.Guns} GUN · {mounts.Cutters} CUT · {mounts.Utilities} UTIL", 159, y + 33, 12, Cyan);
            DrawYardStat(365, y, "HULL", spec.HullPoints, 340, Ink.Mint);
            DrawYardStat(448, y, "HOLD", Catalog.CargoCapacity(hull, Catalog.DefaultFit(hull)), 150, Cyan);
            DrawYardStat(531, y, "CREW", spec.Crew, 8, Ink.Dim);
            if (yard) DrawYardCrewCost(sector.Id, spec.Crew, y);
            DrawMark(Mark.Alloy, new(622, y + 8), 6, Ink.Dim);
            DrawMark(Mark.Cells, new(673, y + 8), 6, Ink.Mint);
            var bill = campaign.QuoteHullInputs(hull);
            Label(bill.Alloy.ToString(), 634, y, Ink.Text);
            Label(bill.Cells.ToString(), 686, y, Ink.Text);
            draw.Right($"{spec.Price:N0} CR", 756, y + 29, 15, Ink.Amber);
            var canLayKeel = port is { Build: null } && port.Has(Facility.Shipyard) &&
                (port.Owner == Banner.Freehold || hosted && campaign.Flagship.Docked && campaign.Flagship.Sector == sector.Id) &&
                (current != Hull.Frigate || port.Level >= 2) && (current != Hull.Capital || port.Level >= 3);
            var requiredTier = current == Hull.Capital ? 3 : current == Hull.Frigate ? 2 : 1;
            var lockMessage = port is null ? "NO PORT" :
                !port.Has(Facility.Shipyard) ? "NO SHIPYARD" :
                port.Owner != Banner.Freehold && !(hosted && campaign.Flagship.Docked && campaign.Flagship.Sector == sector.Id) ? "DOCK AT HOST YARD" :
                port.Level < requiredTier ? $"NEEDS LV {requiredTier} YARD" :
                port.Build is not null ? "SLIPWAY OCCUPIED" : "ORDER ON SLIPWAY";
            Control(new(783, y + 7, 181, 42), lockMessage, () =>
            {
                Apply(new QueueHull(current, sector.Id));
            }, canLayKeel, glyph: Mark.Yard,
                style: canLayKeel ? ControlStyle.Primary : ControlStyle.Secondary,
                disabledReason: canLayKeel ? null : lockMessage);
            if (specialists)
            {
                var role = hull switch
                {
                    Hull.Surveyor => "Far-field array and a torch drive for fast surveys. Light hull and a small hold.",
                    Hull.Dredger => "Bore resonator for hard seams. A flux spindle keeps the cutter cool.",
                    _ => "Haul beam for loose cargo. Pannier racks carry heavy loads at the cost of agility."
                };
                DrawTrimmed(role, 80, y + 66, 861, 15, Ink.Dim);
            }
            y += specialists ? 133 : 69;
        }
        if (yard && port!.Build == null)
            Label("SELECT A HULL IMAGE TO INSPECT ITS STOCK FIT", 64, 726, Cyan);
        DrawTrimmed(hosted ? "Dock before ordering. Recruit the new crew in Fleet." :
            "Frigates need level II yards and capitals need level III. Recruit crew in Fleet.", 64, 761, 698, 14, Ink.Dim);
        if (yard) DrawYardCrewPool(sector.Id);
        Button(new(783, 765, 181, 42), "OPEN FLEET", () => Navigate(Deck.Fleet), true, true);
    }

    private void DrawYardStat(int x, int y, string label, int value, int scale, Color tint)
    {
        draw.Text(label, x, y, 11, Ink.Dim);
        draw.Text(value.ToString(), x, y + 15, 15, Ink.Text);
        Segments(x, y + 36, 70, 5, (float)value / scale, tint, 6);
    }

    private readonly Ship yardModel = new();

    private void DrawYardSummary(SectorId at, Port port)
    {
        draw.Head(port.Owner == Banner.Freehold ? "Build berth" : "Host shipyard", 1034, 245, 34, Ink.Text);
        var work = campaign.GetYardWorkStatus(at);
        var yard = work.Assessment;
        if (yard.Project is not { } project)
        {
            var berth = new Rectangle(1035, 306, 346, 333);
            Surface(berth, Cyan, grid: true);
            var fit = Catalog.DefaultFit(yardPreview);
            var spec = Catalog.Ship(yardPreview);
            yardModel.Banner = Banner.Freehold;
            yardModel.Hull = yardPreview;
            yardModel.Fit = fit;
            DrawShipAssembly(yardModel, new(1208, 425), 227, -.27f, true, engineering: true);
            draw.Center(spec.Name.ToUpperInvariant(), new(1208, 542), 19, Ink.Mint);
            var mounts = Catalog.Mounts(yardPreview);
            draw.Center($"{mounts.Guns}× {Catalog.Part(fit.Gun).Name} · {mounts.Cutters}× {Catalog.Part(fit.Beam).Name}",
                new(1208, 574), 13, Ink.Text);
            draw.Center($"{mounts.Utilities} UTILITY MOUNTS", new(1208, 331), 13, Cyan);
            draw.Center($"{Catalog.CargoCapacity(yardPreview, fit)} T HOLD  /  {spec.Mass} T MASS  /  {spec.Crew} CREW",
                new(1208, 600), 13, Ink.Dim);
        }
        else
        {
            Surface(new(1035, 306, 346, 156), Cyan, grid: true);
            draw.Head(Catalog.Ship(project.Hull).Name, 1048, 316, 27, Ink.Text);
            var slipway = new Rectangle(1166, 333, 194, 93);
            DrawSlipway(slipway);
            if (project.Design is { } design)
            {
                yardModel.Banner = project.Buyer;
                yardModel.Hull = project.Hull;
                yardModel.Fit = design;
                DrawShipAssembly(yardModel, new(1263, 380), 112, 0, true, engineering: true);
                Label($"CUSTOM × {project.ExtraCopies + 1}", 1048, 352, Ink.Amber);
                Label($"{project.Price:N0} CR", 1048, 375, Ink.Amber);
            }
            else
                draw.Sprite(art.Ship(project.Buyer, project.Hull), new(1263, 380), 118, 118, 0, Ink.Mix(Color.White, Cyan, .32f));
            var waiting = project.Phase == YardPhase.AwaitingFunding;
            DrawYardAssemblyMask(work, new(1205, 339, 116, 81));
            DrawYardGantry(slipway, work);
            var workColor = work.ToolsRunning ? Ink.Mint : Ink.Amber;
            Label($"{project.Work}/{project.WorkTarget} WORK", 1048, 400, workColor);
            Segments(1048, 437, 320, 7, work.WorkFraction, workColor, 18);
            StatusTag($"{project.Materials.Alloy - yard.Missing.Alloy}/{project.Materials.Alloy} ALLOY",
                new(1035, 579, 162, 29), yard.Missing.Alloy > 0 ? Ink.Red : Ink.Mint, Mark.Alloy);
            StatusTag($"{project.Materials.Cells - yard.Missing.Cells}/{project.Materials.Cells} CELLS",
                new(1217, 579, 164, 29), yard.Missing.Cells > 0 ? Ink.Red : Ink.Mint, Mark.Cells);
            if (yard.MissingCredits > 0)
                Label($"FUNDING SHORT {yard.MissingCredits} CR", 1035, 621, Ink.Red);
            DrawTrimmed(YardWorkers(work), 1035, 476, 346, 14, work.ToolsRunning ? Ink.Mint : Ink.Amber);
            var status = work.ToolsRunning
                ? $"{yard.WorkPerSecond} WORK/S · ABOUT {(int)Math.Ceiling((double)(project.WorkTarget - project.Work) / yard.WorkPerSecond)} S LEFT"
                : YardSupplyHint(at, work);
            DrawTrimmed(status, 1035, 498, 346, 13, Ink.Dim);
            if (waiting && project.Buyer == Banner.Freehold)
            {
                if (project.StagedInputs.Total > 0)
                    DrawTrimmed($"{project.StagedInputs.Total} T RESERVED FROM LIMIT FILLS", 1035, 514, 346, 12, Ink.Mint);
                Control(new(1035, 531, 346, 35), "CANCEL UNFUNDED ORDER", () => Apply(new CancelHull(at, project.Id)),
                    style: ControlStyle.Hazard, glyph: Mark.Warning);
            }
            else if (!waiting)
            {
                DrawTrimmed(work.UpkeepLimited ? YardSupplyHint(at, work) : "MATERIALS COMMITTED TO THE HULL",
                    1035, 526, 346, 13, work.UpkeepLimited ? Ink.Amber : Ink.Dim);
                if (project.Buyer == Banner.Freehold && project.ExtraCopies > 0)
                    Button(new(1035, 622, 346, 41), $"CANCEL {project.ExtraCopies} UNSTARTED", () => Apply(new CancelHull(at, project.Id)));
            }
            if (project.Buyer == Banner.Freehold && work.ShortUnits > 0 &&
                (waiting || project.ExtraCopies == 0))
                Control(new(1035, 645, 346, 26), "PLAN YARD SUPPLY", () => OpenYardSupplyFromAtlas(at, work),
                    glyph: Mark.Haul);
        }
        if (port.LastLaunchedHull is { } id && campaign.Find(id) is { Alive: true, Banner: Banner.Freehold } ship)
            Button(new(1035, 675, 346, 39), $"MANAGE {ship.Name}",
                () => { SelectShip(ship); Navigate(Deck.Fleet); });
        DrawStationUpkeep(port, 286);
        Control(new(1035, 720, 346, 34), "COMPLETE KITS",
            () => { fittingKitsOpen = true; service = ServicePage.Fittings; }, true, false,
            glyph: Mark.Core, visible: "BUY & FIT COMPLETE KITS");
    }

    private void DrawSlipway(Rectangle box)
    {
        Vector2 At(float x, float y) => new(box.Left + x * box.Width, box.Top + y * box.Height);
        var steel = Ink.Mix(Ink.Border, Cyan, .48f);
        draw.Polyline([At(.12f, .10f), At(.88f, .10f), At(.98f, .25f), At(.98f, .74f),
            At(.88f, .90f), At(.12f, .90f), At(.02f, .74f), At(.02f, .25f)], steel, 1.3f, closed: true);
        draw.Dash(At(.07f, .50f), At(.93f, .50f), Ink.Alpha(Cyan, 125), 13);
        for (var rail = 0; rail < 2; rail++)
        {
            var y = rail == 0 ? .23f : .77f;
            var inner = rail == 0 ? .30f : .70f;
            draw.Line(At(.06f, y), At(.94f, y), Ink.Alpha(Cyan, 105), 3);
            for (var bracket = 0; bracket < 5; bracket++)
            {
                var x = .14f + bracket * .18f;
                draw.Line(At(x, y), At(x + .028f, inner), steel, 1.6f);
            }
            draw.Line(At(.08f, inner), At(.13f, inner), Ink.Amber, 1.5f);
            draw.Line(At(.87f, inner), At(.92f, inner), Ink.Amber, 1.5f);
        }
    }

    private void DrawFittings()
    {
        var ship = campaign.Find(selectedShip) ?? campaign.Flagship;
        fittingPreview = null;
        if (workshopShip == ship)
        {
            DrawWorkshop(ship);
            return;
        }
        var modules = Catalog.ModulesForSlot(slot);
        var pages = (modules.Length + FittingRows - 1) / FittingRows;
        if (fittingPage >= pages) fittingPage = 0;
        if (pages > 1)
        {
            var action = fittingPage == pages - 1 ? "BACK TO FIRST" : "NEXT MODULES";
            Control(new(514, 242, 212, 43), $"{action}  {fittingPage + 1}/{pages}",
                () => fittingPage = (fittingPage + 1) % pages);
        }
        var title = $"Outfitting   /   {ship.Name}";
        var width = pages > 1 ? 439 : 663;
        var size = Math.Min(35, width * 35 / draw.Display.Measure(title, 35));
        draw.Head(title, 59, 245 + (35 - size) / 2, size, Ink.Text);
        Control(new(736, 242, 228, 43), "SHIP DESIGNER", () => StartDesign(ship),
            shortcut: "PGDN", primaryFocus: true);
        var atYard = ship.Sector == selectedSector && campaign.CanServiceAtYard(ship);
        var x = 59;
        foreach (var group in Catalog.Slots)
        {
            var current = group;
            var frame = new Rectangle(x, 310, 107, 38);
            Control(frame, group.ToString().ToUpperInvariant(), () => SelectSlot(current, ship.Fit.At(current)), true, slot == group,
                ControlStyle.Tab, SlotMarks[(int)group]);
            if (ship.Fit.At(group) is not null) draw.Rect(frame.Right - 12, frame.Y + 6, 4, 4, Ink.Mint);
            x += 113;
        }
        var cargo = ship.Payload;
        if (controllerActive)
        {
            Label("Choose Compare to see what changes.", 62, 373, Ink.Amber);
            Label("You only pay when you select Install part.", 62, 397);
        }
        else
        {
            var drawRating = Catalog.Draw(ship.Fit);
            var power = Catalog.Part(ship.Fit.Core).Rating;
            var fitted = Campaign.DescribeFlight(ship.Hull, ship.Fit, cargo);
            Label($"CURRENT  ·  LOADED {fitted.LoadedMass:0.#} T  ·  POWER {drawRating}/{power}  ·  SLOTS {Catalog.Ship(ship.Hull).Slots}", 62, 375, Ink.Amber);
            Label($"ACCEL {fitted.ColdAcceleration:0} U/S^2   TURN {fitted.TurnRate * 180 / MathF.PI:0} DEG/S   " +
                $"BRAKE {fitted.BrakeSeconds:0.00} S   COOL NET HEAT {fitted.ThrustHeatPerSecond:+0;-0;0}%/S", 62, 399);
        }
        if (slot == Slot.Plant && !Catalog.Ship(ship.Hull).SupportsSlot(slot))
            StatusTag("NO PLANT MOUNT", new(790, 369, 173, 27), Ink.Amber, Mark.Lock);
        else
            Control(new(790, 369, 173, 27), fullTradeIn ? "FULL TRADE-IN" : "MARKET TRADE-IN",
                () => fullTradeIn = !fullTradeIn, selected: fullTradeIn, style: ControlStyle.Tab, glyph: Mark.Exchange);
        DrawPowerPriorityToggle();
        var y = 434;
        var start = fittingPage * FittingRows;
        ScrollBar(new(973, 426, 6, FittingRows * 102 - 6), start, FittingRows, modules.Length,
            value => fittingPage = (value + FittingRows - 1) / FittingRows, "SCROLL MODULES");
        var page = modules.Slice(start, Math.Min(FittingRows, modules.Length - start));
        // Keep the installed fit visible on controller until a row is targeted.
        // This is only a comparison. Installation still runs through the command handler below.
        for (var i = 0; i < page.Length; i++)
        {
            var installed = ship.Fit.At(slot) == page[i];
            var label = installed ? "INSTALLED" : fullTradeIn ? "FULL-CREDIT FIT" : "INSTALL";
            if (HasKeyboardFocus(new(801, y + i * 102 + 7, 159, 44), label) ||
                (menuPointer != null || !controllerActive && focus < 0) &&
                new Rectangle(60, y + i * 102 - 8, 906, 96).Contains(cursor.ToPoint()))
            {
                fittingPreview = page[i];
                break;
            }
            if (!controllerActive && !installed && Catalog.Ship(ship.Hull).SupportsSlot(slot)) fittingPreview ??= page[i];
        }
        foreach (var module in page)
        {
            var spec = Catalog.Part(module);
            var current = module;
            var installed = ship.Fit.At(slot) == module;
            var offer = campaign.QuoteRefit(ship, module);
            var plan = offer.Plan;
            var newDraw = Catalog.Draw(plan);
            var newPower = Catalog.Part(plan.Core).Rating;
            var predicted = Campaign.DescribeFlight(ship.Hull, plan, cargo);
            var control = new Rectangle(801, y + 7, 159, 44);
            var row = new Rectangle(60, y - 8, 906, 96);
            var label = installed ? "INSTALLED" : fullTradeIn ? "FULL-CREDIT FIT" : "INSTALL";
            var inspecting = fittingPreview == module && !installed;
            draw.Rect(row.X, row.Y, row.Width, row.Height,
                Ink.Mix(Instrument, inspecting ? Ink.Amber : installed ? Ink.Mint : Cyan, inspecting ? .1f : .045f));
            if (inspecting) draw.Rect(row.X, row.Y, 4, row.Height, Ink.Amber);
            else draw.Rect(61, y - 8, 899, 1, Ink.Line);
            DrawMark(SlotMarks[(int)slot], new(83, y + 22), 11, installed ? Ink.Mint : Cyan);
            draw.Head(spec.Name, 108, y + 1, 29, Ink.Text);
            DrawTrimmed(spec.Effect, 108, y + 41, 294, 14, Ink.Dim);
            var powerTint = newDraw > newPower ? Ink.Red : inspecting ? Cyan : Ink.Dim;
            DrawMark(Mark.Core, new(429, y + 21), 10, powerTint);
            Segments(453, y + 16, 147, 10, newDraw / (float)Math.Max(1, newPower), powerTint, 12);
            DrawTrimmed($"{newDraw}/{newPower} POWER", 614, y + 10, 170, 16, powerTint);
            var exchange = new InstallDesign(ship.Sector, ship.Hull, plan, [ship.Id]);
            var designQuote = fullTradeIn && !installed ? campaign.QuoteDesign(exchange) : default;
            var price = fullTradeIn && !installed ? designQuote.NetCost : offer.NetCost;
            var refitBlocker = fullTradeIn && !installed ? designQuote.Blocker : offer.Blocker;
            DrawTrimmed(installed ? "IN SERVICE" : SparePriceLabel(offer, fullTradeIn, price) ?? (price < 0 ? $"REFUND {-price:N0} CR" : ship.Fit.At(slot) is null ?
                $"INSTALL PRICE {price:N0} CR" : fullTradeIn ? $"FULL CREDIT · {price:N0} CR" : $"AFTER TRADE-IN {price:N0} CR"),
                418, y + 38, 366, 17, installed ? Ink.Mint : Ink.Text);
            if (!installed && atYard && refitBlocker == null)
                DrawTrimmed($"{(long)campaign.Credits - price:N0} CR LEFT", control.Left, y + 58, control.Width, 15, Ink.Mint);
            if (inspecting && slot is Slot.Drive or Slot.Core or Slot.Hold)
            {
                var motion = $"{predicted.LoadedMass:0.#} T  ·  BRAKE {predicted.BrakeSeconds:0.00} S  ·  TURN {MathHelper.ToDegrees(predicted.TurnRate):0} DEG/S";
                DrawTrimmed(motion, 418, y + 67, 372, 14, Ink.Text);
            }
            if (slot == Slot.Gun)
            {
                var damageType = Campaign.WeaponDamageType(current);
                DrawTrimmed($"DMG {Campaign.DamageTag(current)} · SHIELD ×{Campaign.DamageMultiplier(damageType, true):0.00} · HULL ×{Campaign.DamageMultiplier(damageType, false):0.00}",
                    418, y + 66, 366, 12, Ink.Amber);
            }
            if (!installed && atYard && refitBlocker is { } blocker)
            {
                var shortfall = (long)price - campaign.Credits;
                var reason = newDraw > newPower ? $"POWER +{newDraw - newPower} OVER" :
                    shortfall > 0 ? $"{shortfall:N0} CR SHORT" : "CHECK FIT";
                var alert = new Rectangle(control.Left, y + 56, control.Width, 25);
                CutFill(alert, 5, Ink.Mix(Ink.Background, Ink.Red, .18f));
                draw.Center(reason, new(alert.Center.X, alert.Y + 4), 14, Ink.Red);
                const float blockerWidth = 341;
                var fit = draw.Mono.Fit(blocker, 12, blockerWidth);
                if (fit < blocker.Length && blocker.AsSpan(0, fit).LastIndexOf(' ') is var boundary && boundary > 0) fit = boundary;
                draw.Text(blocker.AsSpan(0, fit), 64, y + 58, 12, Ink.Red);
                if (fit < blocker.Length)
                    DrawTrimmed(blocker.AsSpan(fit).TrimStart(), 64, y + 74, blockerWidth, 12, Ink.Red);
            }
            Control(control, label, () =>
            {
                if (controllerActive) SetControllerPanel(review: new(ship, current, fullTradeIn));
                else if (fullTradeIn) Apply(exchange);
                else Apply(new Equip(ship.Id, current));
            }, atYard && !installed && refitBlocker is null,
                installed, inspecting ? ControlStyle.Primary : ControlStyle.Secondary, installed ? Mark.Check : SlotMarks[(int)slot],
                visible: controllerActive && !installed ? "COMPARE" : inspecting && atYard && refitBlocker == null && !fullTradeIn ? "CONFIRM FIT" : label,
                accessibleText: installed ? $"Installed {spec.Name}" : $"{(controllerActive ? "Compare" : label)} {spec.Name}. {price:N0} credits.",
                disabledReason: installed ? "MODULE ALREADY INSTALLED" : atYard ? refitBlocker : "DOCK AT AN AVAILABLE SHIPYARD");
            y += 102;
        }
        DrawSparePool(ship);
        Control(new(60, 765, 202, 42), "MANAGE SHIP", () => shipToolsOpen = !shipToolsOpen,
            selected: shipToolsOpen, style: ControlStyle.Tab, glyph: Mark.Menu,
            visible: shipToolsOpen ? "CLOSE TOOLS" : "MANAGE SHIP");
        if (campaign.CanUndoRefit(ship.Id))
            Control(new(271, 765, 146, 42), "UNDO REFIT", () => Apply(new UndoRefit(ship.Id)));
        if (shipToolsOpen)
        {
            Control(new(427, 765, 156, 42), "KIT TEMPLATES",
                () => { fittingKitsOpen = !fittingKitsOpen; powerPriorityOpen = false; fittingPreview = null; },
                selected: fittingKitsOpen, glyph: Mark.Core);
            Button(new(593, 765, 163, 42), "DESIGNS", () => { StartDesign(ship); bench = Bench.Library; });
            Button(new(766, 765, 198, 42), "SELECT SHIP", () => Navigate(Deck.Fleet));
        }
        else if (!atYard) DrawTrimmed("Dock at an available service yard.", 432, 778, 528, 16, Ink.Red);
    }

    private readonly record struct FittingKit(string Name, Hull Hull, Module? Drive, Module? Beam, Module? Hold,
        Module? Core, Module? Scanner, Module? Shield, Module? Gun, string Modules);

    private static readonly FittingKit[] CompleteKits =
    [
        new("Miner Kit", Hull.Miner, Module.Torch, Module.DeepBeam, Module.ExpandedRack, Module.FluxCore, null, Module.Bulwark, null,
            "DRIVE SPINDLE TORCH · BEAM BORE RESONATOR · HOLD PANNIER FRAME · CORE FLUX SPINDLE · SHIELD BULWARK RING"),
        new("Hauler Kit", Hull.Hauler, Module.Torch, null, Module.ShieldedRack, Module.FluxCore, null, Module.Bulwark, null,
            "DRIVE SPINDLE TORCH · HOLD ARMORED VAULT · CORE FLUX SPINDLE · SHIELD BULWARK RING"),
        new("Escort Kit", Hull.Escort, Module.VectorDrive, null, null, Module.FluxCore, null, Module.Bulwark, Module.ArcLance,
            "DRIVE VECTOR LATTICE · CORE FLUX SPINDLE · SHIELD BULWARK RING · GUN ARC LANCE")
    ];

    private static Fitting ApplyKit(Fitting fit, FittingKit kit)
    {
        var target = fit;
        if (kit.Drive is { } drive) target = target with { Drive = drive };
        if (kit.Beam is { } beam) target = target with { Beam = beam };
        if (kit.Hold is { } hold) target = target with { Hold = hold };
        if (kit.Core is { } core) target = target with { Core = core };
        if (kit.Scanner is { } scanner) target = target with { Scanner = scanner };
        if (kit.Shield is { } shield) target = target with { Shield = shield };
        if (kit.Gun is { } gun) target = target with { Gun = gun };
        return target;
    }

    private void DrawFittingKits(Ship ship)
    {
        draw.Head("Complete kits", 1034, 245, 34, Ink.Text);
        Control(new(1035, 288, 346, 32), "BACK TO HULL PLATE", () => fittingKitsOpen = false, glyph: Mark.Core);
        var shipOk = ship is { Alive: true, Banner: Banner.Freehold };
        var atYard = shipOk && ship.Sector == selectedSector && campaign.CanServiceAtYard(ship);
        var yardBlocker = !shipOk ? "SELECT A FREEHOLD SHIP" :
            ship.Sector != selectedSector ? "SELECT SHIP AT THIS YARD" :
            ship.Id == campaign.State.Flagship && !ship.Docked ? "DOCK THE FLAGSHIP" : "DOCK AT A SERVICE SHIPYARD";
        var y = 334;
        foreach (var kit in CompleteKits)
        {
            var target = ApplyKit(ship.Fit, kit);
            string? pre = !shipOk ? "SELECT A FREEHOLD SHIP" :
                ship.Hull != kit.Hull ? $"SELECT {Catalog.Ship(kit.Hull).Name.ToUpperInvariant()}" :
                !atYard ? yardBlocker : null;
            if (pre is null && ship.Fit == target) pre = "KIT INSTALLED";
            var quote = pre is null ? campaign.QuoteDesign(new InstallDesign(selectedSector, ship.Hull, target, [ship.Id])) : default;
            var blocker = pre ?? quote.Blocker;
            var cost = quote.NetCost;
            var tint = blocker is null ? Cyan : ship.Hull != kit.Hull ? Ink.Dim : Ink.Amber;
            CutFill(new(1035, y, 346, 106), 6, Ink.Mix(Instrument, tint, .08f));
            draw.Rect(1035, y, 338, 1, Ink.Line);
            draw.Text($"{kit.Name.ToUpperInvariant()} · {Catalog.Ship(kit.Hull).Name.ToUpperInvariant()}", 1047, y + 8, 15, Ink.Text);
            DrawTrimmed(kit.Modules, 1047, y + 29, 322, 11, Ink.Dim);
            var priceText = ship.Fit == target ? "IN SERVICE" :
                cost < 0 ? $"REFUND {-cost:N0} CR" : $"NET COST {cost:N0} CR";
            DrawTrimmed(blocker ?? priceText, 1047, y + 48, 322, 13, blocker is null ? Ink.Mint : Ink.Amber);
            Control(new(1047, y + 68, 322, 32), $"BUY & FIT {kit.Name.ToUpperInvariant()}",
                () => Apply(new InstallDesign(selectedSector, ship.Hull, target, [ship.Id])), blocker is null,
                style: ControlStyle.Primary, glyph: Mark.Core, disabledReason: blocker);
            y += 114;
        }
        DrawTrimmed("One refit command installs the full kit. Trade-ins credit automatically.", 1035, 678, 346, 12, Ink.Dim);
        DrawTrimmed($"TARGET FC-{ship.Id.Value:000} · {ship.Name} · {Catalog.Ship(ship.Hull).Name}", 1035, 704, 346, 13,
            shipOk ? Ink.Amber : Ink.Red);
    }

    private void DrawHubDirectorate(Sector sector, Port port)
    {
        var openSector = campaign.State.Progress.Won;
        var frontierCrisis = campaign.State.Endgame is { FrontierCrisis: true, CrisisDefeated: false };
        var crisisDesk = openSector || frontierCrisis;
        draw.Head(stationOpenSector && crisisDesk ? openSector ? "Open sector" : "Frontier crisis" : "Hub directorate",
            1034, 245, crisisDesk ? 26 : 34, Ink.Text);
        if (crisisDesk)
            Control(new(1225, 246, 156, 32), stationOpenSector ? "HUB OPS" : openSector ? "OPEN SECTOR" : "CRISIS DESK",
                () => stationOpenSector = !stationOpenSector, true, stationOpenSector, ControlStyle.Tab, Mark.Found);
        if (stationOpenSector && crisisDesk)
        {
            DrawOpenSectorPanel(sector, port);
            return;
        }
        var bonus = campaign.EvaluateSupplyLineBonus(sector.Id);
        Label($"{campaign.Spec(sector.Id).Name} · {port.Specialization.ToString().ToUpperInvariant()} HUB", 1035, 286, Ink.Text);
        DrawTrimmed($"SUPPLY CHAIN {bonus.ConnectedSpecializedHubs} HUBS · TIER {bonus.PartTier} · +{MathF.Round((bonus.HullMultiplier - 1f) * 100)}%",
            1035, 308, 346, 12, Ink.Mint);
        var y = 332;
        foreach (var sp in new[] { HubSpecialization.Industrial, HubSpecialization.Bastion, HubSpecialization.Sensor, HubSpecialization.Logistics })
        {
            var spec = sp;
            var active = port.Specialization == spec;
            var blocker = active ? "ALREADY SPECIALIZED" :
                !port.Has(Facility.Relay) ? "NEEDS RELAY" :
                campaign.Credits < Campaign.HubSpecCredits || port.Stock.Alloy < Campaign.HubSpecAlloy
                    ? $"NEEDS {Campaign.HubSpecCredits} CR / {Campaign.HubSpecAlloy} ALLOY" : null;
            Control(new(1035, y, 346, 30), $"{spec.ToString().ToUpperInvariant()} HUB · {Campaign.HubSpecCredits} CR",
                () => Apply(new SetHubSpecialization(sector.Id, spec)), blocker is null, active,
                glyph: Mark.Industry, disabledReason: blocker);
            y += 36;
        }
        var core = port.IsCoreDepot;
        var coreBlocker = !port.Has(Facility.Depot) ? "NEEDS DEPOT" : null;
        Control(new(1035, 482, 346, 30), core ? "CORE DEPOT · ACTIVE" : "DESIGNATE CORE DEPOT",
            () => Apply(new DesignateCoreDepot(sector.Id, !core)), coreBlocker is null, core,
            glyph: Mark.Depot, disabledReason: coreBlocker);
        var armed = port.ReinforcementArmed;
        var armBlocker = !port.Has(Facility.Relay) ? "NEEDS RELAY" : null;
        Control(new(1035, 518, 346, 30), armed ? "SIEGE REINFORCEMENT · ARMED" : "ARM SIEGE REINFORCEMENT",
            () => Apply(new ArmReinforcement(sector.Id, !armed)), armBlocker is null, armed,
            glyph: Mark.Battery, disabledReason: armBlocker);
        var hubNote = port.ReinforcedSeconds > 0 ? $"REINFORCED WINDOW {port.ReinforcedSeconds}s REMAINING" :
            port.Specialization == HubSpecialization.Bastion ? "BASTION ARMS SIEGE REINFORCEMENT" :
            port.Specialization == HubSpecialization.Industrial ? "-25% REFINERY BATCH TIME WITH RELAY SUPPLY" :
            port.Specialization == HubSpecialization.Logistics ? "FEEDER THROUGHPUT 3 T PER MATERIAL AND CYCLE" :
            "HUB BONUS APPLIES TO CONNECTED YARDS";
        DrawTrimmed(hubNote, 1035, 554, 346, 12, port.ReinforcedSeconds > 0 ? Ink.Amber : Ink.Dim);
        var commitments = campaign.Inventory(sector.Id, Material.Ore);
        DrawTrimmed($"DEPOT {port.Stock.Total}/{port.WarehouseCapacity} T · EXCHANGE {port.MarketStock.Total}/{port.MarketCapacity} T",
            1035, 571, 346, 12, Ink.Dim);
        DrawTrimmed($"TREASURY {port.Funds:N0} CR · HOLDS {commitments.ReservedFunds + (long)commitments.PaidEscrow:N0} CR",
            1035, 587, 346, 12, Ink.Dim);
        DrawTrimmed($"THROUGHPUT {port.IndustrialCycles:N0} T MADE · {port.MarketVolume:N0} T TRADED",
            1035, 603, 346, 12, Ink.Dim);
        DrawStationUpkeep(port, 619);
        DrawPortSupplyPriorities(sector.Id, port);
        if (port.Has(Facility.Battery)) DrawStationBattery(sector.Id, port, 681);
    }

    private void DrawPortSupplyPriorities(SectorId sector, Port port)
    {
        var selected = port.Processing.SupplyPriority;
        var reserve = campaign.ForecastSupply(sector, Material.Cells, StockPool.Depot).Protected;
        var label = selected is { } activePriority
            ? $"{activePriority.ToString().ToUpperInvariant()} FIRST · {reserve} T CELLS PROTECTED"
            : "DEPOT SUPPLY · STANDARD ALLOCATION";
        DrawTrimmed(label, 1035, 635, 346, 12, Ink.Dim);
        var x = 1035;
        foreach (var priority in Enum.GetValues<PortSupplyPriority>())
        {
            var active = selected == priority;
            var caption = priority == PortSupplyPriority.Industry ? "INDUSTRY" : priority.ToString().ToUpperInvariant();
            Control(new(x, 651, 84, 26), caption, () => Apply(new SetPortSupplyPriority(sector, active ? null : priority)),
                selected: active, style: ControlStyle.Tab);
            x += 87;
        }
    }

    private void DrawStationUpkeep(Port port, int y)
    {
        var cost = campaign.StationUpkeepCost(port);
        if (cost == 0) return;
        var processing = port.Processing;
        var status = processing.UpkeepUnfunded ? "FUNDS SHORT · 60% OUTPUT" : processing.UpkeepThrottled
            ? "ALLOY / SILICA SHORT · 60% OUTPUT" : $"DUE IN {Math.Max(1, 120 - processing.UpkeepSeconds)}S";
        DrawTrimmed($"UPKEEP {cost} CR + 1 ALLOY + 1 SILICA · {status}", 1035, y, 346, 12,
            processing.UpkeepThrottled ? Ink.Amber : Ink.Dim);
    }

    private SectorId? megaprojectGateSelection;

    private void DrawOpenSectorPanel(Sector sector, Port port)
    {
        var eg = campaign.State.Endgame ?? new EndgameState();
        var crisisActive = eg.Crisis != CrisisKind.None;
        draw.Card(new(1035, 288, 346, 58), Ink.CardTop, Ink.Inset, Ink.Border,
            crisisActive ? Ink.Red : Ink.Dim, 3);
        Label(crisisActive ? $"CRISIS: {eg.Crisis} STAGE {eg.CrisisStage}/4 ({eg.SituationProgress}%)" : "CRISIS: DORMANT",
            1047, 297, crisisActive ? Ink.Red : Ink.Dim);
        Label($"APPROACH: {eg.Approach} · {(eg.CrisisDefeated ? "DEFEATED" : "OPEN SECTOR")}", 1047, 321, Ink.Dim);
        var won = campaign.State.Progress.Won;
        var triggerBlocker = eg.Crisis != CrisisKind.None && !eg.CrisisDefeated ? "CRISIS ACTIVE" : null;
        if (won)
            Control(new(1035, 358, 168, 32), "TRIGGER FLUX STORM",
                () => Apply(new TriggerCrisis(CrisisKind.FluxStorm, sector.Id)), triggerBlocker is null,
                glyph: Mark.Warning, disabledReason: triggerBlocker);
        var purgeBlocker = eg.AffectedSectors.Contains(sector.Id.Value) ? null : "SECTOR UNAFFECTED";
        Control(new(1212, 358, 169, 32), "PURGE SECTOR",
            () => Apply(new CounterCrisisSector(sector.Id)), purgeBlocker is null,
            glyph: Mark.Security, disabledReason: purgeBlocker);
        var nextApproach = NextEnum(eg.Approach);
        var approachBlocker = eg.Crisis == CrisisKind.None || eg.CrisisDefeated ? "NO ACTIVE CRISIS" : null;
        Control(new(1035, 398, 346, 32), $"APPROACH: {eg.Approach} -> {nextApproach}",
            () => Apply(new SetCrisisApproach(nextApproach)), approachBlocker is null,
            glyph: Mark.Found, disabledReason: approachBlocker);
        var affected = campaign.Network.Neighbors(sector.Id).ToArray()
            .Where(neighbor => eg.AffectedSectors.Contains(neighbor.Value))
            .Select(neighbor => campaign.Spec(neighbor).Name);
        var nearby = string.Join(" · ", affected);
        DrawTrimmed(nearby.Length == 0 ? "NO AFFECTED NEIGHBORING SECTORS" : $"AFFECTED NEIGHBORS · {nearby}",
            1035, 446, 346, 13, nearby.Length > 0 ? Ink.Amber : Ink.Dim);
        if (!won) return;
        Section("MEGASTRUCTURES", 1035, 473, Cyan, Mark.Industry);
        var gate = campaign.MegastructureAt(MegastructureKind.JumpGatePair, sector.Id);
        var endpoints = campaign.State.Sectors
            .Where(candidate => candidate.Id != sector.Id && campaign.Charted(candidate.Id) &&
                candidate.Port is { Owner: Banner.Freehold, Integrity: > 0 } &&
                campaign.MegastructureAt(MegastructureKind.JumpGatePair, candidate.Id)?.LinkedSector != sector.Id)
            .OrderBy(candidate => campaign.Linked(sector.Id, candidate.Id))
            .ThenBy(candidate => candidate.Id.Value).Select(candidate => candidate.Id).ToArray();
        var link = gate?.LinkedSector ?? (megaprojectGateSelection is { } preferred && endpoints.Contains(preferred)
            ? preferred : endpoints.Length > 0 ? endpoints[0] : (SectorId?)null);
        var megaBlocker = campaign.Credits < Campaign.MegastructureStageCredits
            ? $"NEED {Campaign.MegastructureStageCredits} CR"
            : !port.Stock.Covers(Campaign.MegastructureStageCost) ? "NEED 25 ALLOY / 15 CELLS" : null;
        var gateBlocker = gate is { Complete: true } ? "CONSTRUCTION COMPLETE" :
            link is not { } destination || campaign.At(destination).Port is not { Owner: Banner.Freehold, Integrity: > 0 }
                ? "NEED A SECOND FREEHOLD PORT" : megaBlocker;
        Control(new(1035, 499, 346, 31), link is { } paired ? $"PAIRED PORT · {campaign.Spec(paired).Name}" : "SELECT PAIRED PORT",
            () => megaprojectGateSelection = endpoints[(Array.IndexOf(endpoints, link!.Value) + 1) % endpoints.Length],
            gate is null && endpoints.Length > 1, glyph: Mark.Atlas,
            disabledReason: gate is not null ? "JUMP GATE ALREADY BUILT" : "NEED A SECOND FREEHOLD PORT");
        Control(new(1035, 536, 346, 31), $"JUMP GATE PAIR · {gate?.Stage ?? 0}/3",
            () => Apply(new AdvanceMegastructure(MegastructureKind.JumpGatePair, sector.Id, link)),
            gateBlocker is null, glyph: Mark.Transit, disabledReason: gateBlocker);
        var gateStatus = link is { } endpoint && campaign.HasJumpGateLink(sector.Id, endpoint)
            ? "ACTIVE · DIRECT JUMP · HALF DRIVE RECHARGE"
            : "DIRECT JUMPS UNLOCK WHEN THE LINK IS COMPLETE";
        DrawTrimmed(gateStatus, 1035, 574, 346, 11, Ink.Dim);

        var stripper = campaign.MegastructureAt(MegastructureKind.DeepCoreStripper, sector.Id);
        var stripperBlocker = stripper is { Complete: true } ? "CONSTRUCTION COMPLETE" : megaBlocker;
        Control(new(1035, 596, 346, 31), $"DEEP-CORE STRIPPER · {stripper?.Stage ?? 0}/3",
            () => Apply(new AdvanceMegastructure(MegastructureKind.DeepCoreStripper, sector.Id)),
            stripperBlocker is null, glyph: Mark.Mine, disabledReason: stripperBlocker);
        var drydock = campaign.MegastructureAt(MegastructureKind.GrandDrydock, sector.Id);
        var drydockBlocker = drydock is { Complete: true } ? "CONSTRUCTION COMPLETE" :
            !port.Has(Facility.Shipyard) ? "NEED AN OPERATIONAL SHIPYARD" : megaBlocker;
        Control(new(1035, 634, 346, 31), $"GRAND DRYDOCK · {drydock?.Stage ?? 0}/3",
            () => Apply(new AdvanceMegastructure(MegastructureKind.GrandDrydock, sector.Id)),
            drydockBlocker is null, glyph: Mark.Yard, disabledReason: drydockBlocker);
        DrawTrimmed("Completed drydock adds 50% shipyard throughput.", 1035, 672, 346, 11, Ink.Dim);
        DrawTrimmed($"{Campaign.MegastructureStageCredits} CR + 25 Alloy + 15 Cells per stage at this port.",
            1035, 693, 346, 11, Ink.Dim);
    }

    private bool exchangeLedgerOpen;
    private bool limitOrdersOpen;
    private bool fullTradeIn;

    private void DrawCargoBay(Ship ship)
    {
        var center = new Vector2(1208, 353);
        draw.Circle(center, 98, Ink.Alpha(Cyan, 90), 2);
        draw.Arc(center, 98, -MathHelper.PiOver2, MathHelper.TwoPi * Math.Clamp(ship.Cargo.Total /
            (float)Math.Max(1, ship.Capacity), 0, 1), Cyan, 7, 72);
        DrawShipAssembly(ship, center, 165, -.24f, true, engineering: true);
        draw.Center($"YOUR SHIP   {ship.Cargo.Total} / {ship.Capacity} T", new(1208, 457), 19, Cyan);
    }

    private void DrawOrderTools(bool docked)
    {
        var active = campaign.State.Strategic?.LimitOrders.Count(order => order.UnitsRemaining > 0) ?? 0;
        Control(new(1035, 672, 346, 37), "ORDER TOOLS", () => orderToolsOpen = !orderToolsOpen,
            selected: orderToolsOpen, style: ControlStyle.Tab, glyph: Mark.Menu,
            visible: orderToolsOpen ? "CLOSE ORDER TOOLS" : active > 0 ? $"ORDERS & LEDGER  ({active})" : "ORDERS & LEDGER");
        if (orderToolsOpen)
        {
            Control(new(1035, 716, 202, 37), "LIMIT ORDERS", () => limitOrdersOpen = true, glyph: Mark.Exchange);
            Control(new(1244, 716, 137, 37), "LEDGER", () => exchangeLedgerOpen = true, glyph: Mark.Charter);
        }
        else if (!docked) DrawTrimmed("Dock here to transfer cargo.", 1035, 733, 346, 14, Ink.Dim);
    }

    private void DrawExchangeOrders(Sector sector, bool docked)
    {
        if (!exchangeLedgerOpen && !limitOrdersOpen)
        {
            if (sector.Port != null) DrawOrderTools(docked);
            return;
        }
        Control(new(1260, 245, 121, 32), "BALANCES",
            () => { exchangeLedgerOpen = false; limitOrdersOpen = false; }, glyph: Mark.Exchange);
        if (exchangeLedgerOpen)
        {
            DrawEconomyLedger(sector.Id);
            return;
        }
        draw.Head("Limit orders", 1034, 243, 30, Ink.Text);
        draw.Text("DEFERRED  /  DEPOT", 1035, 275, 13, Ink.Dim);
        var port = sector.Port;
        var exchange = port?.Has(Facility.Exchange) == true;
        var quote = campaign.Market(sector.Id, commodity);
        var history = campaign.GetPriceHistory(sector.Id, commodity);
        CutFill(new(1035, 292, 346, 62), 6, Ink.Mix(Instrument, Ink.Amber, .08f));
        Label($"{MaterialLabel(commodity)} · {campaign.Spec(sector.Id).Name}", 1047, 302, Ink.Text);
        Label(port is null ? "NO PORT" : !exchange ? "EXCHANGE OFFLINE" :
            $"ASK {quote.Ask} / BID {quote.Bid} · {history.Count} SAMPLES", 1047, 330, exchange ? Ink.Mint : Ink.Amber);
        Label("LOT", 1035, 372, Ink.Amber);
        for (var i = 0; i < LimitOrderLots.Length; i++)
        {
            var lot = LimitOrderLots[i];
            Control(new(1095 + i * 90, 366, 82, 32), $"{lot}T", () => limitOrderLot = lot, true,
                limitOrderLot == lot, ControlStyle.Tab);
        }
        var blocker = port is null ? "NO PORT" : !exchange ? "EXCHANGE OFFLINE" :
            port.Owner != Banner.Freehold ? "LIMIT FILLS REQUIRE A FREEHOLD DEPOT" :
            quote.Ask <= 0 || quote.Bid <= 0 ? "NO LIVE QUOTE" : null;
        var lotUnits = limitOrderLot;
        Control(new(1035, 408, 346, 38), $"BUY LIMIT {lotUnits}T @ {quote.Ask}",
            () => Apply(new PlaceLimitOrder(sector.Id, commodity, true, Math.Max(1, quote.Ask), lotUnits)),
            blocker is null, glyph: Mark.Exchange, disabledReason: blocker);
        Control(new(1035, 452, 346, 38), $"SELL LIMIT {lotUnits}T @ {quote.Bid}",
            () => Apply(new PlaceLimitOrder(sector.Id, commodity, false, Math.Max(1, quote.Bid), lotUnits)),
            blocker is null, glyph: Mark.Exchange, disabledReason: blocker);
        Section("ACTIVE LIMIT ORDERS", 1035, 508, Ink.Amber, Mark.Exchange);
        var orders = campaign.State.Strategic?.LimitOrders ?? [];
        var shown = 0;
        var ry = 540;
        for (var i = orders.Count - 1; i >= 0 && shown < 5; i--)
        {
            var order = orders[i];
            if (order.UnitsRemaining <= 0) continue;
            var local = order.Sector == sector.Id;
            draw.Card(new(1035, ry - 2, 346, 30), Ink.CardTop, Ink.Inset, Ink.Border, local ? Ink.Mint : Ink.Dim, 3);
            var line = $"{(order.IsBuy ? "BUY" : "SELL")} {order.UnitsRemaining}T {ShortMaterial(order.Material)} @ {order.LimitPrice} CR · {campaign.Spec(order.Sector).Mark}";
            DrawTrimmed(line, 1047, ry + 5, 268, 12, local ? Ink.Text : Ink.Dim);
            var id = order.Id;
            Control(new(1324, ry - 2, 52, 29), $"CANCEL ORDER {id}", () => Apply(new CancelLimitOrder(id)),
                style: ControlStyle.Hazard, visible: "×");
            ry += 36;
            shown++;
        }
        if (shown == 0) Label("No standing limit orders.", 1035, 550);
        var nextLocal = orders.FirstOrDefault(order => order.Sector == sector.Id && order.UnitsRemaining > 0);
        if (nextLocal is not null)
        {
            var possible = campaign.PreviewLimitFill(nextLocal);
            DrawTrimmed(possible > 0 ? $"IF QUOTE HOLDS · UP TO {possible} T NEXT CYCLE" : "WAITING FOR STOCK, FUNDS OR A BETTER QUOTE",
                1035, 719, 346, 12, possible > 0 ? Ink.Mint : Ink.Dim);
        }
        DrawWrapped("Buy fills reserve missing inputs for the active hull project.", 1035, 739, 346, 12, Ink.Dim);
    }

    private void DrawEconomyLedger(SectorId at)
    {
        draw.Head("Ledger", 1034, 245, 29, Ink.Text);
        DrawCivicAccount(at, 288);
        var y = 372;
        foreach (var entry in campaign.RecentEconomyEntries(at).Take(9))
        {
            var movement = entry.Material is { } material ? $"{entry.Units} T {ShortMaterial(material)}" : $"{entry.Credits:N0} CR";
            var label = entry.Kind switch
            {
                EconomyEntryKind.SpotTrade => "EXCHANGE TRADE",
                EconomyEntryKind.StationUpkeep => "STATION UPKEEP",
                EconomyEntryKind.FreightReservation => "FREIGHT RESERVED",
                EconomyEntryKind.FreightPickup => "FREIGHT PICKUP",
                EconomyEntryKind.FreightDelivery => "FREIGHT DELIVERED",
                EconomyEntryKind.FreightRelease => "FREIGHT RELEASED",
                EconomyEntryKind.FeedstockConsumed => "MATERIAL USED",
                EconomyEntryKind.ProductMade => "OUTPUT MADE",
                EconomyEntryKind.CivilianDemand => "CIVILIAN PURCHASE",
                EconomyEntryKind.FeederTransfer => "DEPOT FEEDER",
                EconomyEntryKind.WreckRecovery => "HULL SALVAGE",
                EconomyEntryKind.YardFunding => "YARD FUNDING",
                EconomyEntryKind.DepotTransfer => "DEPOT TRANSFER",
                EconomyEntryKind.CrewPay => "CREW PAY",
                EconomyEntryKind.StationConstruction => "CONSTRUCTION",
                EconomyEntryKind.CrewRecruitment => "CREW RECRUITMENT",
                EconomyEntryKind.VesselRepair => "VESSEL REPAIR",
                EconomyEntryKind.SeamRenewal => "SEAM RENEWED",
                EconomyEntryKind.Services => "SERVICE FEE",
                _ => "REFIT"
            };
            DrawTrimmed($"{label} · {movement}", 1038, y, 339, 14, Ink.Text);
            DrawTrimmed($"{entry.From} → {entry.To} · T+{entry.Tick / Campaign.TicksPerSecond}s", 1038, y + 17, 339, 12, Ink.Dim);
            y += 42;
        }
        if (y == 372) Label("No transactions recorded at this port.", 1035, 381, Ink.Dim);
    }

    private void DrawPortTelemetry(Sector sector, Port port)
    {
        draw.Head("Port telemetry", 1034, 245, 34, Ink.Text);
        Metric(new(1035, 302, 162, 61), "DEPOT", $"{port.Stock.Total}/{port.WarehouseCapacity} T", Ink.Mint,
            (float)port.Stock.Total / port.WarehouseCapacity);
        Metric(new(1218, 302, 163, 61), "EXCHANGE", $"{port.MarketStock.Total}/{port.MarketCapacity} T", Cyan,
            (float)port.MarketStock.Total / port.MarketCapacity);
        var commitments = campaign.Inventory(sector.Id, Material.Ore);
        Metric(new(1035, 383, 161, 62), "TREASURY", $"{port.Funds:N0} CR", Ink.Amber);
        Metric(new(1218, 383, 163, 62), "PAYMENT HOLDS", $"{commitments.ReservedFunds + (long)commitments.PaidEscrow:N0} CR", Ink.Text);
        DrawTrimmed($"THROUGHPUT  {port.IndustrialCycles:N0} T MADE  /  {port.MarketVolume:N0} T TRADED", 1035, 454, 346, 12, Ink.Dim);
        for (var i = 0; i < Catalog.Materials.Length; i++)
        {
            var material = Catalog.Materials[i];
            var y = 488 + i * 28;
            var tint = Procedural.Materials[i];
            DrawMark(CommodityMarks[i], new(1045, y + 8), 7, tint);
            Label(MaterialLabel(material), 1062, y, tint);
            Segments(1208, y + 7, 91, 5, port.Stock[material] / (float)port.WarehouseCapacity, tint, 10);
            draw.Right($"{port.Stock[material],3} T", 1379, y, 15, Ink.Text);
        }
        if (port.Has(Facility.Battery)) DrawStationBattery(sector.Id, port, 654);
    }

    private void DrawStationBattery(SectorId sector, Port port, int y)
    {
        var defense = campaign.AssessBattery(sector);
        var strike = defense.NextStrikeSeconds is { } due ? $" · STRIKE IN {due}S" :
            defense.Interrupted > 0 ? " · STRIKE INTERRUPTED" : "";
        DrawTrimmed($"{defense.Cells}/{defense.Supply.Stock} CELLS READY · {defense.PossibleShots} SHOTS ({Campaign.BatteryCellsPerShot} PER)",
            1035, y, 345, 12, Ink.Dim);
        DrawTrimmed($"{defense.Threats} ASSAULTERS{strike}", 1035, y + 17, 345, 13,
            defense.Cells == 0 ? Ink.Red : Ink.Amber);
        var supply = defense.Supply.ArrivalSeconds is { } eta ? $"{defense.Supply.Inbound} CELLS BOOKED · ETA {eta}S" :
            defense.DeliveryBlocker ?? "";
        DrawTrimmed(supply, 1035, y + 36, 345, 12, defense.Supply.ArrivalSeconds is null ? Ink.Dim : Ink.Mint);
        var fire = defense.Policy == BatteryPolicy.FireWhenReady;
        Control(new(1035, y + 53, 346, 28), fire ? "BATTERY · FIRE WHEN READY" : "BATTERY · HOLD FOR ASSAULTS",
            () => Apply(new SetBatteryPolicy(sector, fire ? BatteryPolicy.HoldForAssaults : BatteryPolicy.FireWhenReady)),
            port.Owner == Banner.Freehold, glyph: Mark.Battery,
            disabledReason: port.Owner == Banner.Freehold ? null : "FOREIGN PORT");
    }

    private void DrawFittingBlueprint(Ship ship)
    {
        var expanded = ExpandedFittingView;
        var current = ship.Fit;
        var preview = fittingPreview is { } module && Catalog.Part(module).Slot == slot && current.At(slot) != module
            ? Catalog.Part(module) : null;
        var offered = fittingPreview is { } candidate && preview is not null ? campaign.QuoteRefit(ship, candidate).Plan : current;
        var cargo = ship.Cargo.Total;
        var before = Campaign.DescribeFlight(ship.Hull, current, ship.Payload);
        var after = preview is null ? before : Campaign.DescribeFlight(ship.Hull, offered, ship.Payload);
        var tint = Procedural.Banners[(int)ship.Banner];

        draw.Head(preview == null ? "Hull and fittings" : "Fit preview", expanded ? 605 : 1034, expanded ? 228 : 245, 34, Ink.Text);
        var plate = expanded ? new Rectangle(605, 322, 477, 455) : new Rectangle(1035, 296, 346, 265);
        Surface(plate, Cyan, grid: true);
        Label(Catalog.Ship(ship.Hull).Name.ToUpperInvariant(), plate.Left + 14, plate.Top + 14, tint);
        if (preview != null && !expanded)
            draw.Right("NOT INSTALLED", plate.Right - 14, plate.Top + 14, 14, Ink.Amber);
        var center = new Vector2(plate.Center.X, plate.Center.Y + 3);
        var assembly = expanded ? 408 : 254;
        draw.Glow(center, plate.Width, Ink.Alpha(Cyan, 66));
        draw.CornerBrackets(new(plate.Left + 10, plate.Top + 10, plate.Width - 20, plate.Height - 20),
            Ink.Alpha(Cyan, 148), 9, 1);
        for (var i = 0; i < 4; i++)
            draw.Arc(center, assembly * .417f, -.23f + i * MathHelper.PiOver2, .46f, Ink.Alpha(Cyan, 175), 2, 12);
        var axis = new Vector2(assembly * .518f, 0);
        draw.Circle(center, assembly * .417f, Ink.Alpha(Cyan, 64), 1.2f);
        draw.Dash(center - axis, center + axis, Ink.Alpha(Cyan, 108), 13);
        DrawShipAssembly(ship, center, assembly, 0, true, engineering: true, proposedFit: preview is null ? null : offered);
        var sockets = EquipmentSockets(ship);
        var weapons = WeaponSockets(ship);
        var locus = slot switch
        {
            Slot.Drive => DrivePortsFor(ship).RearStarboard,
            Slot.Beam => weapons.Tool,
            Slot.Hold => sockets.Cargo,
            Slot.Scanner => sockets.Scanner,
            Slot.Gun => weapons.Gun,
            Slot.Shield => new Vector2(0, -.15f),
            Slot.Plant => PlantSocket,
            _ => Vector2.Zero
        };
        var bank = Catalog.Mounts(ship);
        var linked = slot switch { Slot.Gun => bank.Guns, Slot.Beam => bank.Cutters, _ => 1 };
        Vector2 Socket(int index)
        {
            var offset = slot switch
            {
                Slot.Gun => bank.GunOffset(index) / 3.55f,
                Slot.Beam => bank.CutterOffset(index) / FlagshipHullScale(ship),
                _ => 0f
            };
            return center + (locus + new Vector2(0, offset)) * assembly;
        }
        var hardpoint = Socket(linked - 1);
        var supported = Catalog.Ship(ship.Hull).SupportsSlot(slot);
        var label = !supported ? "NO MOUNT ON THIS HULL" : current.At(slot) is { } installed
            ? $"{Catalog.Part(installed).Name.ToUpperInvariant()} · INSTALLED" : "EMPTY PLANT BAY";
        if (supported)
        {
            var elbow = new Vector2(plate.Right - 105, plate.Bottom - 37);
            var guide = preview is null ? Cyan : Ink.Amber;
            draw.Line(hardpoint, elbow, guide, 1.3f);
            draw.Line(elbow, new(plate.Right - 21, elbow.Y), guide, 1.3f);
            for (var i = 0; i < linked; i++)
            {
                var socket = Socket(i);
                var frame = Around(socket, linked > 1 ? expanded ? 14 : 9 : 18);
                draw.CornerBrackets(frame, Ink.Background, 7, 4);
                draw.CornerBrackets(frame, guide, 7, 2);
            }
        }
        var shownFit = preview is null ? label : $"PROPOSED · {preview.Name.ToUpperInvariant()}";
        if (linked > 1) shownFit = $"{linked}× LINKED · {shownFit}";
        DrawTrimmed(shownFit, plate.Left + 14, plate.Bottom - 27, plate.Width - 30, 13,
            supported && preview is null ? Cyan : Ink.Amber);
        if (slot == Slot.Gun && offered.At(Slot.Gun) is { } shownGun)
        {
            var gunType = Campaign.WeaponDamageType(shownGun);
            DrawTrimmed($"DMG {Campaign.DamageTag(shownGun)} · SH ×{Campaign.DamageMultiplier(gunType, true):0.00} · HL ×{Campaign.DamageMultiplier(gunType, false):0.00}",
                plate.Left + 14, plate.Bottom - 46, plate.Width - 30, 12, Ink.Amber);
        }

        if (expanded)
        {
            Section(slot.ToString().ToUpperInvariant(), 1111, 328, Cyan, SlotMarks[(int)slot]);
            DrawTrimmed(label, 1111, 359, 271, 14, Ink.Text);
            if (preview is not null)
            {
                DrawTrimmed(preview.Name.ToUpperInvariant(), 1111, 409, 271, 14, Ink.Amber);
                DrawTrimmed(preview.Effect, 1111, 433, 271, 13, Ink.Text);
            }
        }

        var left = expanded ? 1111 : 1035;
        var top = expanded ? 556 : 577;
        var width = 1381 - left;
        if (!expanded && preview != null)
        {
            var existing = current.At(slot) is { } item ? Catalog.Part(item).Name : "Empty";
            DrawTrimmed($"NOW   {existing}", left, top, width, 16, Ink.Text);
            DrawTrimmed($"FIT   {preview.Name}", left, top + 24, width, 16, Ink.Amber);
            void Compare(int row, string key, string oldValue, string newValue, Color tone)
            {
                var y = top + 55 + row * 31;
                draw.Rect(left, y - 4, width, 1, Ink.Line);
                draw.Text(key, left, y, 14, Ink.Dim);
                draw.Right(oldValue, left + 202, y, 15, Ink.Text);
                draw.Text("→", left + 218, y, 15, Ink.Dim);
                draw.Right(newValue, 1380, y, 15, tone);
            }
            var rating = Catalog.Part(offered.Core).Rating;
            var demand = Catalog.Draw(offered);
            Compare(0, "POWER", $"{Catalog.Draw(current)}/{Catalog.Part(current.Core).Rating}", $"{demand}/{rating}", demand > rating ? Ink.Red : Cyan);
            Compare(1, "ACCEL U/S^2", $"{before.ColdAcceleration:0}", $"{after.ColdAcceleration:0}", after.ColdAcceleration < before.ColdAcceleration ? Ink.Amber : Cyan);
            Compare(2, "HEAT %/S", $"{before.ThrustHeatPerSecond:+0;-0;0}", $"{after.ThrustHeatPerSecond:+0;-0;0}", after.ThrustHeatPerSecond > before.ThrustHeatPerSecond ? Ink.Amber : Cyan);
            var room = Catalog.Ship(ship.Hull).EffectiveCargoCapacity(Catalog.Part(offered.Hold));
            Compare(3, "HOLD T", $"{cargo}/{ship.Capacity}", $"{cargo}/{room}", room < cargo ? Ink.Red : Cyan);
            return;
        }
        var half = (width - 18) / 2;
        var rightMetric = left + half + 18;
        var power = Catalog.Part(offered.Core).Rating;
        var drawPower = Catalog.Draw(offered);
        Metric(new(left, top, half, 56), "POWER BUDGET", $"{drawPower}/{power}", drawPower > power ? Ink.Red : Cyan,
            (float)drawPower / Math.Max(1, power));
        var capacity = Catalog.Ship(ship.Hull).EffectiveCargoCapacity(Catalog.Part(offered.Hold));
        Metric(new(rightMetric, top, half, 56), "HOLD", $"{cargo}/{capacity} T", cargo > capacity ? Ink.Red : Ink.Mint,
            cargo / (float)Math.Max(1, capacity));
        var acceleration = after.ColdAcceleration - before.ColdAcceleration;
        var heat = after.ThrustHeatPerSecond - before.ThrustHeatPerSecond;
        var thermalInk = after.ThrustHeatPerSecond > 0 ? Ink.Amber : Cyan;
        draw.Text("NET THRUST HEAT", left, top + 72, 13, Ink.Dim);
        draw.Right($"{after.ThrustHeatPerSecond:+0;-0;0}%/S ({heat:+0;-0;0})", 1381, top + 72, 13, thermalInk);
        var thermalSpan = width * .5f;
        var thermalCenter = left + thermalSpan;
        var thermalOffset = thermalSpan * Math.Clamp(after.ThrustHeatPerSecond / 20f, -1, 1);
        draw.Rect(left, top + 91, width, 6, Ink.Line);
        draw.Rect(thermalCenter + Math.Min(0, thermalOffset), top + 91, Math.Abs(thermalOffset), 6, thermalInk);
        draw.Rect(thermalCenter - 1, top + 89, 2, 10, Ink.Dim);
        DrawTrimmed($"ACCEL {after.ColdAcceleration:0} U/S^2 ({acceleration:+0;-0;0}) · MASS {after.LoadedMass:0.#} T",
            left, top + 115, width, 13, acceleration < 0 ? Ink.Red : acceleration > 0 ? Ink.Mint : Ink.Text);
        DrawTrimmed($"TURN {MathHelper.ToDegrees(after.TurnRate):0} DEG/S · BRAKE {after.BrakeSeconds:0.00} S", left, top + 140, width, 13, Ink.Dim);
        if (preview is not null)
        {
            var powerNow = Catalog.Draw(current) / (float)Math.Max(1, Catalog.Part(current.Core).Rating);
            draw.Rect(left + (half - 2) * Math.Clamp(powerNow, 0, 1), top + 48, 2, 10, Ink.Text);
            var holdNow = cargo / (float)Math.Max(1, ship.Capacity);
            draw.Rect(rightMetric + (half - 2) * Math.Clamp(holdNow, 0, 1), top + 48, 2, 10, Ink.Text);
            var thermalNow = thermalSpan * Math.Clamp(before.ThrustHeatPerSecond / 20f, -1, 1);
            draw.Rect(thermalCenter + thermalNow - 1, top + 88, 2, 12, Ink.Text);
            Label("WHITE TICK · CURRENT FIT", left, top + 162, Ink.Dim);
        }
    }

    private void DrawWrapped(string text, float x, float y, float maxWidth, float size, Color color)
    {
        var line = text.AsSpan();
        var count = draw.Mono.Fit(line, size, maxWidth);
        if (count >= line.Length)
        {
            draw.Text(line, x, y + 8, size, color);
            return;
        }
        var split = line[..count].LastIndexOf(' ');
        if (split > 0) count = split;
        draw.Text(line[..count], x, y, size, color);
        draw.Text(Trim(line[count..].TrimStart().ToString(), maxWidth, size), x, y + size * 1.35f, size, color);
    }
}

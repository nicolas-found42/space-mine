using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawServices()
    {
        var sector = campaign.At(selectedSector);
        var ship = campaign.Flagship;
        var port = sector.Port;
        var docked = ship.Docked && ship.Sector == sector.Id && campaign.Accessible(ship.Banner, sector.Id);
        var local = ship.Sector == sector.Id;
        var subtitle = port is null ? "Unchartered anchor. A local ship can deploy a construction kit." :
            $"{Catalog.Faction(port.Owner).Name}  ·  LEVEL {port.Level}  ·  {(docked ? "BERTH SECURE" : "REMOTE RECORD")}";
        Heading(PortName(sector.Id), subtitle);
        var x = 705;
        foreach (var page in Enum.GetValues<ServicePage>())
        {
            var current = page;
            TabButton(new(x, 143, 163, 40), page.ToString().ToUpperInvariant(), () => service = current, true, current == service);
            x += 172;
        }
        RectPanel(new(38, 218, 957, 625));
        RectPanel(new(1011, 218, 394, 625));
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
            draw.Head("Hull and fittings", 1034, 240, 34, Ink.Text);
            draw.SectionRule(1034, 282, 348, Catalog.Ship(outfitted.Hull).Name.ToUpperInvariant(), Ink.Amber);
            var bay = new Rectangle(1035, 306, 346, 326);
            draw.Card(bay, Ink.Inset, Ink.PanelBottom, Ink.Border);
            draw.CornerBrackets(bay, Ink.Cyan, 9, 1);
            var bayCenter = new Vector2(bay.Center.X, bay.Center.Y);
            draw.Line(new(bay.Left + 16, bayCenter.Y), new(bay.Right - 16, bayCenter.Y), Ink.Alpha(Ink.Line, 120));
            draw.Line(new(bayCenter.X, bay.Top + 16), new(bayCenter.X, bay.Bottom - 16), Ink.Alpha(Ink.Line, 120));
            draw.Circle(bayCenter, 112, Ink.Alpha(Ink.Line, 150), 1.2f, 48);
            draw.Circle(bayCenter, 64, Ink.Alpha(Ink.Cyan, 58), 1f, 36);
            draw.Glow(bayCenter, 240, Ink.Alpha(Ink.Cyan, 36));
            draw.Glow(bayCenter, 145, Ink.Alpha(Ink.Amber, 28));
            DrawShipAssembly(outfitted, bayCenter, 232, -.21f, true);
            var fitDesc = Campaign.DescribeFlight(outfitted.Hull, outfitted.Fit, outfitted.Cargo.Total);
            draw.KpiTile(new(1035, 644, 168, 56), "LOADED MASS", $"{fitDesc.LoadedMass:0.#} T", Ink.Text);
            draw.KpiTile(new(1213, 644, 168, 56), "CARGO HOLD", $"{outfitted.Cargo.Total}/{outfitted.Capacity} T",
                Ink.Amber, (float)outfitted.Cargo.Total / Math.Max(1, outfitted.Capacity), Ink.Amber);
        }
        else if (port is not null)
        {
            draw.Head("Port summary", 1034, 240, 34, Ink.Text);
            draw.SectionRule(1034, 281, 348, "PORT TELEMETRY", Ink.Amber);
            draw.Card(new(1035, 302, 346, 58), Ink.CardTop, Ink.Inset, Ink.Border);
            Label($"DEPOT {port.Stock.Total}/{port.WarehouseCapacity} T", 1046, 310, Ink.Text);
            draw.Right($"EXCHANGE {port.MarketStock.Total}/{port.MarketCapacity} T", 1370, 311, 13, Ink.Dim);
            draw.SegmentedBar(1046, 336, 324, 7, (float)port.Stock.Total / Math.Max(1, port.WarehouseCapacity), Ink.Mint, Ink.Line, 12);

            var commitments = campaign.Inventory(sector.Id, Material.Ore);
            var holds = commitments.ReservedFunds + (long)commitments.PaidEscrow;
            draw.KpiTile(new(1035, 368, 169, 52), "TREASURY", $"{port.Funds:N0} CR", Ink.Amber);
            draw.KpiTile(new(1212, 368, 169, 52), "PAYMENT HOLDS", $"{holds:N0} CR", Ink.Cyan);
            Label($"INDUSTRIAL OUTPUT", 1036, 430, Ink.Dim);
            draw.Right($"{port.IndustrialCycles:N0} T", 1380, 430, 14, Ink.Text);
            Label($"EXCHANGE VOLUME", 1036, 454, Ink.Dim);
            draw.Right($"{port.MarketVolume:N0} T", 1380, 454, 14, Ink.Text);

            draw.SectionRule(1034, 482, 348, "DEPOT INVENTORY", Ink.Mint);
            var barMax = Math.Max(24, port.WarehouseCapacity / 4);
            for (var i = 0; i < Catalog.Materials.Length; i++)
            {
                var material = Catalog.Materials[i];
                var rowY = 504 + i * 25;
                var matColor = Procedural.Materials[i];
                var stock = port.Stock[material];
                draw.Rect(1035, rowY + 3, 4, 13, matColor);
                Label(Campaign.MaterialName(material).ToUpperInvariant(), 1045, rowY, matColor);
                draw.SegmentedBar(1196, rowY + 6, 114, 5, (float)stock / barMax, matColor, Ink.Line, 6);
                draw.Right($"{stock,3} T", 1380, rowY, 15, stock > 0 ? Ink.Text : Ink.Faint);
            }
            if (port.Has(Facility.Battery))
            {
                var defense = campaign.AssessBattery(sector.Id);
                var outlook = defense.NextStrikeSeconds is { } strike ? $" · STRIKE IN {strike}s" :
                    defense.Interrupted > 0 ? " · STRIKE INTERRUPTED" :
                    defense.Supply.ArrivalSeconds is { } eta ? $" · CELLS ETA {eta}s" : "";
                draw.Card(new(1035, 666, 346, 28), Ink.CardTop, Ink.Inset,
                    defense.Cells == 0 ? Ink.Alpha(Ink.Red, 145) : Ink.Border, defense.Cells == 0 ? Ink.Red : Ink.Amber, 3);
                DrawTrimmed($"{defense.Cells} CELLS · {defense.Threats} ASSAULTERS{outlook}", 1045, 672, 326, 13,
                    defense.Cells == 0 ? Ink.Red : Ink.Amber);
                var fire = defense.Policy == BatteryPolicy.FireWhenReady;
                Button(new(1035, 701, 346, 36), fire ? "BATTERY · FIRE WHEN READY" : "BATTERY · HOLD FOR ASSAULTS",
                    () => Apply(new SetBatteryPolicy(sector.Id, fire ? BatteryPolicy.HoldForAssaults : BatteryPolicy.FireWhenReady)),
                    port.Owner == Banner.Freehold);
            }
        }
        else
        {
            draw.Head("Port summary", 1034, 245, 34, Ink.Text);
            Label("NO ORBITAL BUILT", 1035, 307, Ink.Amber);
            if (campaign.AssessAnchor(sector.Id) is { } approach)
            {
                Label($"ANCHOR {approach.Distance} U · WITHIN {Campaign.AnchorRange} U TO BUILD", 1035, 345, approach.InRange ? Ink.Mint : Ink.Amber);
                Label($"DRIFT {approach.Speed} U/S · LIMIT {Campaign.AnchorSpeed} U/S", 1035, 373, approach.BelowSpeedLimit ? Ink.Dim : Ink.Amber);
                Button(new(1035, 400, 346, 38), "LOCATE ANCHOR", () =>
                {
                    constructionAnchor = sector.Id;
                    Navigate(Deck.Cockpit);
                });
            }
            else Label("Carry alloy and cells into this sector.", 1035, 345);
        }
        if (docked)
            Button(new(1035, 768, 346, 43), "DEPART BERTH [E]", () => { if (Apply(new Dock()).Ok) Navigate(Deck.Cockpit); }, true, true);
        else
            Button(new(1035, 768, 346, 43), "RETURN TO FLIGHT", () => Navigate(Deck.Cockpit), true, true);
    }

    private void DrawExchange(Sector sector, bool docked)
    {
        if (freightBoard)
        {
            DrawFreightBoard(sector.Id, docked);
            return;
        }
        draw.Head("Commodity exchange", 59, 240, 35, Ink.Text);
        Button(new(753, 247, 205, 39), "FREIGHT CONTRACTS", () => { freightBoard = true; freightOfferIndex = 0; });
        if (sector.Port is not { } port)
        {
            Label("This anchor does not have an exchange.", 61, 310);
            return;
        }
        draw.Card(new(60, 302, 906, 30), Ink.Inset, Ink.PanelBottom, Ink.Border);
        var labels = new (string Name, int X)[] { ("COMMODITY", 72), ("EXCHANGE", 290), ("INBOUND", 414),
            ("BID / ASK", 534), ("DEPOT / SHIP", 665) };
        foreach (var pair in labels) Label(pair.Name, pair.X, 310, Ink.Amber);
        var ship = campaign.Flagship;
        var y = 345;
        for (var i = 0; i < Catalog.Materials.Length; i++)
        {
            var material = Catalog.Materials[i];
            var current = material;
            var inv = campaign.Inventory(sector.Id, material);
            var quote = campaign.Market(sector.Id, material);
            var box = new Rectangle(60, y - 2, 906, 46);
            var matColor = Procedural.Materials[i];
            var isSelected = commodity == material;
            draw.Card(box, isSelected ? Ink.AmberFillBottom : i % 2 == 0 ? Ink.CardTop : Ink.CardBottom,
                Ink.Inset, isSelected ? Ink.Amber : Ink.Border, matColor, 4);
            Label(Campaign.MaterialName(material), 74, y + 11, matColor);
            Label($"{inv.OnHand} T", 290, y + 11, inv.OnHand > 0 ? Ink.Text : Ink.Faint);
            Label($"+{inv.Inbound} T", 414, y + 11, inv.Inbound > 0 ? Ink.Mint : Ink.Dim);
            Label(port.Has(Facility.Exchange) ? $"{quote.Bid} / {quote.Ask}" : "—", 534, y + 11, Ink.Text);
            Label($"{inv.Private} / {ship.Cargo[material]} T", 665, y + 11, Ink.Dim);
            Button(new(807, y + 2, 150, 36), isSelected ? "SELECTED" : "SELECT", () => commodity = current, true, isSelected);
            y += 52;
        }
        draw.Card(new(60, 668, 906, 162), Ink.CardTop, Ink.Inset, Ink.Border);
        var sale = campaign.TradeQuote(sector.Id, commodity, -marketQuantity);
        var buy = campaign.TradeQuote(sector.Id, commodity, marketQuantity);
        var market = port.Has(Facility.Exchange);
        draw.Rect(61, 669, 4, 160, Procedural.Materials[(int)commodity]);
        Label($"{marketQuantity} T   /   {Campaign.MaterialName(commodity).ToUpperInvariant()}", 74, 690, Ink.Text);
        Button(new(446, 682, 116, 34), "1 TON", () => marketQuantity = 1, true, marketQuantity == 1);
        Button(new(572, 682, 116, 34), "5 TONS", () => marketQuantity = 5, true, marketQuantity == 5);
        Button(new(698, 682, 116, 34), "10 TONS", () => marketQuantity = 10, true, marketQuantity == 10);
        Button(new(824, 682, 137, 34), "20 TONS", () => marketQuantity = 20, true, marketQuantity == 20);
        Button(new(64, 736, 174, 37), $"BUY {buy} CR", () => Apply(new Exchange(commodity, marketQuantity)), docked && market);
        Button(new(247, 736, 174, 37), $"SELL {sale} CR", () => Apply(new Exchange(commodity, -marketQuantity)), docked && market);
        Button(new(430, 736, 178, 37), "SELL HOLD", () => Apply(new TradeHold()), docked && market && ship.Cargo.Total > 0, true);
        Button(new(617, 736, 166, 37), "STORE", () => Apply(new Store(commodity, -marketQuantity)), docked && port.Owner == Banner.Freehold);
        Button(new(792, 736, 168, 37), "WITHDRAW", () => Apply(new Store(commodity, marketQuantity)), docked && port.Owner == Banner.Freehold);
        var buyer = campaign.QuoteBuyer(sector.Id, commodity, marketQuantity);
        var forecast = campaign.ForecastSupply(sector.Id, commodity, StockPool.Depot);
        Label(docked ? DescribeBuyer(buyer) : "Dock here to trade or transfer cargo.", 74, 785,
            docked && buyer.Status != BuyerStatus.Open ? Ink.Amber : Ink.Dim);
        Label($"{DescribeSupply(forecast)} · LAST MINUTE {forecast.Delivered} T IN / {forecast.Consumed} T USED",
            74, 807, forecast.Condition is SupplyCondition.Shortfall or SupplyCondition.Delayed ? Ink.Amber : Ink.Dim);
    }

    private static string DescribeBuyer(BuyerQuote buyer) => buyer.Status switch
    {
        BuyerStatus.Open => $"BUYER TAKES {buyer.ExecutableUnits} T / {buyer.ExecutableValue} CR",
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
            _ => $"{stock} · {forecast.Protected} T RESERVED FROM LISTING"
        };
    }

    private void DrawFacilities(Sector sector, bool local)
    {
        draw.Head("Orbital facilities", 59, 240, 35, Ink.Text);
        draw.SectionRule(59, 282, 906, "STATION MODULES", Ink.Amber);
        var port = sector.Port;
        var buildable = port is { Owner: Banner.Freehold } || port is null && local && campaign.AssessAnchor(sector.Id) is { Ready: true };
        var y = 314;
        foreach (var facility in Catalog.Facilities)
        {
            var item = facility;
            var spec = Catalog.Station(item);
            var installed = port?.Has(item) ?? false;
            var accent = installed ? Ink.Mint : buildable ? Ink.Amber : Ink.Line;
            draw.Card(new(59, y - 6, 907, 62), installed ? Ink.CardTop : Ink.CardBottom, Ink.Inset,
                installed ? Ink.Alpha(Ink.Mint, 130) : Ink.Border, accent, 3);
            draw.Head(spec.Name, 73, y - 1, 26, Ink.Text);
            Label(spec.Effect, 73, y + 32, Ink.Dim);
            Label($"{spec.Cost.Alloy} ALLOY + {spec.Cost.Cells} CELLS", 490, y + 8, Ink.Text);
            draw.Right($"{spec.Price:N0} CR", 754, y + 8, 16, Ink.Amber);
            Button(new(783, y + 3, 183, 39), installed ? "ONLINE" : "BUILD", () => Apply(new Construct(sector.Id, item)),
                !installed && buildable, installed);
            y += 71;
        }
        if (port is { } existing)
        {
            var cost = Campaign.UpgradeCost(existing.Level);
            draw.Card(new(59, 760, 712, 56), Ink.CardTop, Ink.Inset, Ink.Border, existing.Level >= 3 ? Ink.Mint : Ink.Amber, 3);
            Label(existing.Level >= 3 ? "STATION AT MAXIMUM LEVEL" :
                $"EXPANSION / {cost.Alloy} ALLOY + {cost.Cells} CELLS / {Campaign.UpgradePrice(existing.Level):N0} CR", 74, 780, Ink.Text);
            Button(new(783, 766, 183, 46), "EXPAND PORT", () => Apply(new Upgrade(sector.Id)),
                existing.Owner == Banner.Freehold && existing.Level < 3, true);
        }
        else
        {
            draw.Card(new(59, 764, 907, 46), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
            Label("Start with a relay to establish control. Add cells to keep the claim powered.", 74, 779, Ink.Amber);
        }
    }

    private void DrawYard(Sector sector)
    {
        draw.Head("Commission a hull", 59, 240, 35, Ink.Text);
        draw.SectionRule(59, 282, 906, "SHIPYARD KEELS", Ink.Amber);
        var y = 315;
        var port = sector.Port;
        var hosted = campaign.IsHostedYard(sector.Id);
        foreach (var hull in Catalog.Hulls)
        {
            var current = hull;
            var spec = Catalog.Ship(hull);
            var starter = port?.Owner == Banner.Freehold && current == Hull.Miner && campaign.State.Progress.Commissioned == 0;
            var canLayKeel = port is { Build: null } && port.Has(Facility.Shipyard) &&
                (port.Owner == Banner.Freehold || hosted && campaign.Flagship.Docked && campaign.Flagship.Sector == sector.Id) &&
                (current != Hull.Frigate || port.Level >= 2) && (current != Hull.Capital || port.Level >= 3);
            draw.Card(new(59, y - 6, 907, 62), Ink.CardTop, Ink.Inset,
                canLayKeel ? Ink.BorderBright : Ink.Border, canLayKeel ? Ink.Amber : Ink.Line, 3);
            draw.Card(new(71, y - 1, 66, 52), Ink.Inset, Ink.Background, Ink.Border);
            draw.Glow(new(104, y + 25), 54, Ink.Alpha(Ink.Amber, 34));
            draw.Sprite(art.Ship(Banner.Freehold, hull), new(104, y + 25), 54, 54, 0, Color.White);
            draw.Head(spec.Name, 152, y - 1, 28, Ink.Text);
            Label($"CREW {spec.Crew}   HOLD {spec.Cargo} T   HULL {spec.HullPoints}", 153, y + 34, Ink.Dim);
            Label($"{spec.Materials.Alloy} ALLOY / {spec.Materials.Cells} CELLS", 488, y + 5, Ink.Text);
            draw.Right($"{spec.Price:N0} CR", 756, y + 30, 16, Ink.Amber);
            Button(new(783, y + 7, 181, 42), starter ? "COMMISSION" : "ORDER BUILD", () =>
            {
                if (!starter) Apply(new QueueHull(current, sector.Id));
                else if (Apply(new Commission(current, sector.Id)).Ok) SelectShip(campaign.State.Ships[^1]);
            }, canLayKeel);
            y += 69;
        }
        draw.Card(new(59, 760, 710, 52), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Cyan, 3);
        DrawTrimmed(hosted ? "Dock at this yard to order a hull. Recruit the new crew from Fleet." :
            "Frigates need level II. Capitals need level III. Recruit new crew from Fleet.", 74, 777, 680, 14, Ink.Dim);
        Button(new(783, 765, 181, 42), "OPEN FLEET", () => Navigate(Deck.Fleet), true, true);
    }

    private void DrawYardSummary(SectorId at, Port port)
    {
        draw.Head(port.Owner == Banner.Freehold ? "Build berth" : "Host shipyard", 1034, 240, 34, Ink.Text);
        draw.SectionRule(1034, 281, 348, "CONSTRUCTION STATUS", Ink.Amber);
        var yard = campaign.AssessYard(at);
        if (yard.Project is not { } project)
        {
            draw.Card(new(1035, 304, 346, 56), Ink.CardTop, Ink.Inset, Ink.Alpha(Ink.Mint, 140), Ink.Mint, 3);
            draw.Badge(1050, 319, "IDLE", Ink.Mint, true);
            Label("BERTH AVAILABLE", 1110, 322, Ink.Mint);
        }
        else
        {
            var waiting = project.Phase == YardPhase.AwaitingFunding;
            draw.Card(new(1035, 304, 346, 206), Ink.CardTop, Ink.Inset,
                waiting ? Ink.Alpha(Ink.Amber, 160) : Ink.Alpha(Ink.Mint, 140), waiting ? Ink.Amber : Ink.Mint, 3);
            draw.Head(Catalog.Ship(project.Hull).Name, 1050, 314, 27, Ink.Text);
            draw.BadgeRight(1368, 318, waiting ? "AWAITING" : "BUILDING", waiting ? Ink.Amber : Ink.Mint, true);
            if (!waiting)
            {
                Label($"{project.Work}/{project.WorkTarget} WORK COMPLETE", 1050, 360, Ink.Text);
                draw.SegmentedBar(1050, 386, 316, 8, (float)project.Work / Math.Max(1, project.WorkTarget), Ink.Mint, Ink.Line, 12);
            }
            if (yard.Missing.Total > 0)
                Label($"MISSING {yard.Missing.Alloy} T ALLOY / {yard.Missing.Cells} T CELLS", 1050, 408, Ink.Amber);
            if (yard.MissingCredits > 0)
                Label($"MISSING {yard.MissingCredits} CR", 1050, 434, Ink.Amber);
            var status = yard.Condition switch
            {
                YardCondition.AccessClosed => "HOST ACCESS CLOSED · BUILD PAUSED",
                YardCondition.HaltedBySiege => "CONSTRUCTION PAUSED BY SIEGE",
                YardCondition.Damaged => "REPAIR THE YARD TO RESUME",
                YardCondition.RegistryFull => "FINISHED · REGISTRY FULL",
                YardCondition.TreasuryFull => "TREASURY AT ITS CREDIT LIMIT",
                YardCondition.Working when !waiting && yard.WorkPerSecond > 0 =>
                    $"{yard.WorkPerSecond} WORK/S · ABOUT {(int)Math.Ceiling((double)(project.WorkTarget - project.Work) / yard.WorkPerSecond)}s LEFT",
                YardCondition.Working => "FUNDING AVAILABLE",
                _ => "AWAITING FUNDING"
            };
            DrawTrimmed(status, 1050, 472, 316, 14, waiting ? Ink.Amber : Ink.Dim);
            if (waiting && project.Buyer == Banner.Freehold)
                Button(new(1035, 524, 346, 41), "CANCEL UNFUNDED ORDER", () => Apply(new CancelHull(at, project.Id)));
            else if (!waiting)
            {
                draw.Card(new(1035, 524, 346, 38), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Mint, 3);
                Label("MATERIALS COMMITTED TO THE HULL", 1050, 535, Ink.Dim);
            }
        }
        if (port.LastLaunchedHull is { } id && campaign.Find(id) is { Alive: true, Banner: Banner.Freehold } ship)
            Button(new(1035, 675, 346, 39), $"MANAGE {ship.Name}",
                () => { SelectShip(ship); Navigate(Deck.Fleet); });
    }

    private void DrawFittings()
    {
        var ship = campaign.Find(selectedShip) ?? campaign.Flagship;
        draw.Head($"Outfitting / {ship.Name}", 59, 240, 35, Ink.Text);
        var atYard = ship.Sector == selectedSector && campaign.CanServiceAtYard(ship);
        var x = 59;
        foreach (var group in Catalog.Slots)
        {
            var current = group;
            TabButton(new(x, 304, 107, 38), group.ToString().ToUpperInvariant(), () => slot = current, true, slot == group);
            x += 113;
        }
        var drawRating = Catalog.Draw(ship.Fit);
        var power = Catalog.Part(ship.Fit.Core).Rating;
        var cargo = ship.Cargo.Total;
        var fitted = Campaign.DescribeFlight(ship.Hull, ship.Fit, cargo);
        draw.Card(new(59, 354, 903, 62), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
        Label($"CURRENT  ·  LOADED {fitted.LoadedMass:0.#} T  ·  POWER {drawRating}/{power}  ·  SLOTS {Catalog.Ship(ship.Hull).Slots}", 74, 362, Ink.Amber);
        Label($"ACCEL {fitted.ColdAcceleration:0} U/S^2   TURN {fitted.TurnRate * 180 / MathF.PI:0} DEG/S   " +
            $"BRAKE {fitted.BrakeSeconds:0.00} S   COOL NET HEAT {fitted.ThrustHeatPerSecond:+0;-0;0}%/S", 74, 388, Ink.Text);
        var y = 434;
        foreach (var module in Catalog.Modules)
        {
            var spec = Catalog.Part(module);
            if (spec.Slot != slot) continue;
            var current = module;
            var installed = ship.Fit.At(slot) == module;
            var offer = campaign.QuoteRefit(ship, module);
            var plan = offer.Plan;
            var newDraw = Catalog.Draw(plan);
            var newPower = Catalog.Part(plan.Core).Rating;
            var predicted = Campaign.DescribeFlight(ship.Hull, plan, cargo);
            var cardAccent = installed ? Ink.Amber : offer.Blocker is not null ? Ink.Red : Ink.Cyan;
            draw.Card(new(59, y - 6, 903, 96), installed ? Ink.AmberFillBottom : Ink.CardTop, Ink.Inset,
                installed ? Ink.Amber : Ink.Border, cardAccent, 3);
            draw.Head(spec.Name, 74, y, 28, Ink.Text);
            Label(spec.Effect, 74, y + 38, Ink.Dim);
            Label($"LOADED {predicted.LoadedMass:0.#} T  /  POWER {newDraw}/{newPower}  /  HEAT {spec.Heat:+0;-0;0}", 418, y + 6,
                newDraw > newPower ? Ink.Red : Ink.Text);
            var price = offer.NetCost;
            Label(installed ? "IN SERVICE" : price < 0 ? $"REFUND {-price:N0} CR" : $"AFTER TRADE-IN {price:N0} CR",
                418, y + 34, installed ? Ink.Mint : Ink.Amber);
            if (!installed && slot is Slot.Drive or Slot.Hold or Slot.Core)
                Label($"ACCEL {predicted.ColdAcceleration:0} U/S^2   BRAKE {predicted.BrakeSeconds:0.00} S   COOL NET HEAT {predicted.ThrustHeatPerSecond:+0;-0;0}%/S",
                    418, y + 54, Ink.Dim);
            if (!installed && atYard && offer.Blocker is { } blocker)
                DrawTrimmed(blocker, 74, y + 67, 712, 13, Ink.Red);
            Button(new(801, y + 7, 159, 44), installed ? "INSTALLED" : "INSTALL", () => Apply(new Equip(ship.Id, current)),
                atYard && !installed && offer.Blocker is null, installed);
            y += 102;
        }
        var footerText = atYard ? "Cool thrust at current load. Brake time to 10% speed, thrust released." :
            "Bring this ship to an available service yard. The flagship must dock.";
        draw.Card(new(59, 756, 398, 52), Ink.CardTop, Ink.Inset, Ink.Border, atYard ? Ink.Cyan : Ink.Red, 3);
        DrawWrapped(footerText, 72, 764, 374, 13, atYard ? Ink.Dim : Ink.Red);
        if (campaign.CanUndoRefit(ship.Id))
            Button(new(468, 765, 146, 42), "UNDO REFIT", () => Apply(new UndoRefit(ship.Id)), true, false);
        Button(new(622, 765, 153, 42), "SAVE DOCTRINE", () => Apply(new SaveFitDoctrine($"{Catalog.Ship(ship.Hull).Name} Spec", ship.Hull, ship.Fit)), true, false);
        Button(new(783, 765, 181, 42), "SELECT SHIP", () => Navigate(Deck.Fleet));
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

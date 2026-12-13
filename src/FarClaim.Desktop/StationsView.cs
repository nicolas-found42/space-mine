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
            Button(new(x, 143, 163, 40), page.ToString().ToUpperInvariant(), () => service = current, true, current == service);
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
            if (workshopShip == outfitted) DrawDraftPreview(outfitted);
            else
            {
                draw.Head("Hull and fittings", 1034, 245, 34, Ink.Text);
                Label(Catalog.Ship(outfitted.Hull).Name, 1035, 304, Ink.Amber);
                DrawShipAssembly(outfitted, new(1204, 493), 254, -.21f, true);
                Label($"MASS {Campaign.DescribeFlight(outfitted.Hull, outfitted.Fit, outfitted.Cargo.Total).LoadedMass:0.#} T", 1035, 654);
                Label($"HOLD {outfitted.Cargo.Total}/{outfitted.Capacity} T", 1035, 682);
            }
        }
        else if (port is not null)
        {
            draw.Head("Port summary", 1034, 245, 34, Ink.Text);
            Label($"DEPOT {port.Stock.Total}/{port.WarehouseCapacity} T", 1035, 306);
            Bar(1035, 331, 345, 4, (float)port.Stock.Total / port.WarehouseCapacity, Ink.Mint);
            Label($"EXCHANGE STOCK {port.MarketStock.Total}/{port.MarketCapacity} T", 1035, 344);
            Label($"TREASURY {port.Funds:N0} CR", 1035, 375);
            var commitments = campaign.Inventory(sector.Id, Material.Ore);
            Label($"PAYMENT HOLDS {commitments.ReservedFunds + (long)commitments.PaidEscrow:N0} CR", 1035, 404);
            Label($"INDUSTRIAL OUTPUT {port.IndustrialCycles:N0} T", 1035, 434);
            Label($"EXCHANGE VOLUME {port.MarketVolume:N0} T", 1035, 464);
            for (var i = 0; i < Catalog.Materials.Length; i++)
            {
                var material = Catalog.Materials[i];
                Label(Campaign.MaterialName(material).ToUpperInvariant(), 1035, 510 + i * 27, Procedural.Materials[i]);
                draw.Right($"{port.Stock[material],3} T", 1379, 510 + i * 27, 15, Ink.Text);
            }
            if (port.Has(Facility.Battery))
            {
                var defense = campaign.AssessBattery(sector.Id);
                var outlook = defense.NextStrikeSeconds is { } strike ? $" · STRIKE IN {strike}s" :
                    defense.Interrupted > 0 ? " · STRIKE INTERRUPTED" :
                    defense.Supply.ArrivalSeconds is { } eta ? $" · CELLS ETA {eta}s" : "";
                DrawTrimmed($"{defense.Cells} CELLS · {defense.Threats} ASSAULTERS{outlook}", 1035, 674, 345, 13,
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
        draw.Head("Commodity exchange", 59, 245, 35, Ink.Text);
        Button(new(753, 247, 205, 39), "FREIGHT CONTRACTS", () => { freightBoard = true; freightOfferIndex = 0; });
        if (sector.Port is not { } port)
        {
            Label("This anchor does not have an exchange.", 61, 310);
            return;
        }
        var labels = new (string Name, int X)[] { ("COMMODITY", 64), ("EXCHANGE", 290), ("INBOUND", 414),
            ("BID / ASK", 534), ("DEPOT / SHIP", 665) };
        foreach (var pair in labels) Label(pair.Name, pair.X, 311, Ink.Amber);
        var ship = campaign.Flagship;
        var y = 348;
        foreach (var material in Catalog.Materials)
        {
            var current = material;
            var inv = campaign.Inventory(sector.Id, material);
            var quote = campaign.Market(sector.Id, material);
            var box = new Rectangle(60, y - 2, 906, 47);
            if (commodity == material) draw.Box(box, Ink.Raised);
            draw.Rect(61, y + 44, 904, 1, Ink.Line);
            Label(Campaign.MaterialName(material), 65, y + 11, Procedural.Materials[(int)material]);
            Label($"{inv.OnHand} T", 290, y + 11, Ink.Text);
            Label($"+{inv.Inbound} T", 414, y + 11, inv.Inbound > 0 ? Ink.Mint : Ink.Dim);
            Label(port.Has(Facility.Exchange) ? $"{quote.Bid} / {quote.Ask}" : "—", 534, y + 11);
            Label($"{inv.Private} / {ship.Cargo[material]} T", 665, y + 11);
            Button(new(807, y + 2, 150, 36), commodity == material ? "SELECTED" : "SELECT", () => commodity = current, true, commodity == material);
            y += 52;
        }
        draw.Rect(61, 673, 904, 1, Ink.Border);
        var sale = campaign.TradeQuote(sector.Id, commodity, -marketQuantity);
        var buy = campaign.TradeQuote(sector.Id, commodity, marketQuantity);
        var market = port.Has(Facility.Exchange);
        Label($"{marketQuantity} T   /   {Campaign.MaterialName(commodity).ToUpperInvariant()}", 64, 690, Ink.Text);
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
        Label(docked ? DescribeBuyer(buyer) : "Dock here to trade or transfer cargo.", 64, 790,
            docked && buyer.Status != BuyerStatus.Open ? Ink.Amber : Ink.Dim);
        Label($"{DescribeSupply(forecast)} · LAST MINUTE {forecast.Delivered} T IN / {forecast.Consumed} T USED",
            64, 813, forecast.Condition is SupplyCondition.Shortfall or SupplyCondition.Delayed ? Ink.Amber : Ink.Dim);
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
        draw.Head("Orbital facilities", 59, 245, 35, Ink.Text);
        var port = sector.Port;
        var buildable = port is { Owner: Banner.Freehold } || port is null && local && campaign.AssessAnchor(sector.Id) is { Ready: true };
        var y = 314;
        foreach (var facility in Catalog.Facilities)
        {
            var item = facility;
            var spec = Catalog.Station(item);
            var installed = port?.Has(item) ?? false;
            draw.Rect(61, y - 9, 903, 1, Ink.Line);
            draw.Head(spec.Name, 61, y + 1, 27, Ink.Text);
            Label(spec.Effect, 62, y + 36);
            Label($"{spec.Cost.Alloy} ALLOY + {spec.Cost.Cells} CELLS", 490, y + 10);
            draw.Right($"{spec.Price} CR", 754, y + 10, 16, Ink.Amber);
            Button(new(783, y + 3, 183, 39), installed ? "ONLINE" : "BUILD", () => Apply(new Construct(sector.Id, item)),
                !installed && buildable, installed);
            y += 71;
        }
        if (port is { } existing)
        {
            var cost = Campaign.UpgradeCost(existing.Level);
            Label(existing.Level >= 3 ? "STATION AT MAXIMUM LEVEL" :
                $"EXPANSION / {cost.Alloy} ALLOY + {cost.Cells} CELLS / {Campaign.UpgradePrice(existing.Level)} CR", 63, 780);
            Button(new(783, 766, 183, 46), "EXPAND PORT", () => Apply(new Upgrade(sector.Id)),
                existing.Owner == Banner.Freehold && existing.Level < 3, true);
        }
        else Label("Start with a relay to establish control. Add cells to keep the claim powered.", 63, 780, Ink.Amber);
    }

    private void DrawYard(Sector sector)
    {
        draw.Head("Commission a hull", 59, 245, 35, Ink.Text);
        var y = 315;
        var port = sector.Port;
        var hosted = campaign.IsHostedYard(sector.Id);
        foreach (var hull in Catalog.Hulls)
        {
            var current = hull;
            var spec = Catalog.Ship(hull);
            draw.Rect(61, y - 8, 903, 1, Ink.Line);
            draw.Sprite(art.Ship(Banner.Freehold, hull), new(107, y + 26), 64, 64, 0, Color.White);
            draw.Head(spec.Name, 159, y + 1, 29, Ink.Text);
            Label($"CREW {spec.Crew}   HOLD {spec.Cargo} T   HULL {spec.HullPoints}", 160, y + 37);
            Label($"{spec.Materials.Alloy} ALLOY / {spec.Materials.Cells} CELLS", 488, y + 6);
            draw.Right($"{spec.Price:N0} CR", 756, y + 31, 16, Ink.Amber);
            var starter = port?.Owner == Banner.Freehold && current == Hull.Miner && campaign.State.Progress.Commissioned == 0;
            var canLayKeel = port is { Build: null } && port.Has(Facility.Shipyard) &&
                (port.Owner == Banner.Freehold || hosted && campaign.Flagship.Docked && campaign.Flagship.Sector == sector.Id) &&
                (current != Hull.Frigate || port.Level >= 2) && (current != Hull.Capital || port.Level >= 3);
            Button(new(783, y + 7, 181, 42), starter ? "COMMISSION" : "ORDER BUILD", () =>
            {
                if (!starter) Apply(new QueueHull(current, sector.Id));
                else if (Apply(new Commission(current, sector.Id)).Ok) SelectShip(campaign.State.Ships[^1]);
            }, canLayKeel);
            y += 69;
        }
        Label(hosted ? "Dock at this yard to order a hull. Recruit the new crew from Fleet." :
            "Frigates need level II. Capitals need level III. Recruit new crew from Fleet.", 64, 771);
        Button(new(783, 765, 181, 42), "OPEN FLEET", () => Navigate(Deck.Fleet), true, true);
    }

    private void DrawYardSummary(SectorId at, Port port)
    {
        draw.Head(port.Owner == Banner.Freehold ? "Build berth" : "Host shipyard", 1034, 245, 34, Ink.Text);
        var yard = campaign.AssessYard(at);
        if (yard.Project is not { } project)
            Label("BERTH AVAILABLE", 1035, 317, Ink.Mint);
        else
        {
            draw.Head(Catalog.Ship(project.Hull).Name, 1035, 308, 27, Ink.Text);
            if (project.Design is not null)
                Label($"CUSTOM  /  {project.ExtraCopies + 1} LEFT  /  {project.Price:N0} CR EACH", 1035, 341, Ink.Amber);
            var waiting = project.Phase == YardPhase.AwaitingFunding;
            if (!waiting)
            {
                Label($"{project.Work}/{project.WorkTarget} WORK COMPLETE", 1035, 366);
                Bar(1035, 393, 346, 6, (float)project.Work / project.WorkTarget, Ink.Mint);
            }
            if (yard.Missing.Total > 0)
                Label($"MISSING {yard.Missing.Alloy} T ALLOY / {yard.Missing.Cells} T CELLS", 1035, 414, Ink.Amber);
            if (yard.MissingCredits > 0)
                Label($"MISSING {yard.MissingCredits} CR", 1035, 440, Ink.Amber);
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
            Label(status, 1035, 478, waiting ? Ink.Amber : Ink.Dim);
            if (waiting && project.Buyer == Banner.Freehold)
                Button(new(1035, 518, 346, 41), "CANCEL UNFUNDED ORDER", () => Apply(new CancelHull(at, project.Id)));
            else if (!waiting)
                Label("MATERIALS COMMITTED TO THE HULL", 1035, 526, Ink.Dim);
        }
        if (port.LastLaunchedHull is { } id && campaign.Find(id) is { Alive: true, Banner: Banner.Freehold } ship)
            Button(new(1035, 675, 346, 39), $"MANAGE {ship.Name}",
                () => { SelectShip(ship); Navigate(Deck.Fleet); });
    }

    private void DrawFittings()
    {
        var ship = campaign.Find(selectedShip) ?? campaign.Flagship;
        if (workshopShip == ship)
        {
            DrawWorkshop(ship);
            return;
        }
        draw.Head($"Outfitting / {ship.Name}", 59, 245, 35, Ink.Text);
        Button(new(736, 242, 228, 43), "SHIP DESIGNER", () => StartDesign(ship), true, true);
        var atYard = ship.Sector == selectedSector && campaign.CanServiceAtYard(ship);
        var x = 59;
        foreach (var group in Catalog.Slots)
        {
            var current = group;
            Button(new(x, 310, 107, 38), group.ToString().ToUpperInvariant(), () => slot = current, true, slot == group);
            x += 113;
        }
        var drawRating = Catalog.Draw(ship.Fit);
        var power = Catalog.Part(ship.Fit.Core).Rating;
        var cargo = ship.Cargo.Total;
        var fitted = Campaign.DescribeFlight(ship.Hull, ship.Fit, cargo);
        Label($"CURRENT  ·  LOADED {fitted.LoadedMass:0.#} T  ·  POWER {drawRating}/{power}  ·  SLOTS {Catalog.Ship(ship.Hull).Slots}", 62, 375, Ink.Amber);
        Label($"ACCEL {fitted.ColdAcceleration:0} U/S^2   TURN {fitted.TurnRate * 180 / MathF.PI:0} DEG/S   " +
            $"BRAKE {fitted.BrakeSeconds:0.00} S   COOL NET HEAT {fitted.ThrustHeatPerSecond:+0;-0;0}%/S", 62, 399);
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
            draw.Rect(62, y - 9, 899, 1, Ink.Line);
            draw.Head(spec.Name, 62, y + 1, 29, Ink.Text);
            Label(spec.Effect, 64, y + 41);
            Label($"LOADED {predicted.LoadedMass:0.#} T  /  POWER {newDraw}/{newPower}  /  HEAT {spec.Heat:+0;-0;0}", 418, y + 9,
                newDraw > newPower ? Ink.Red : Ink.Dim);
            var price = offer.NetCost;
            Label(installed ? "IN SERVICE" : price < 0 ? $"REFUND {-price:N0} CR" : $"AFTER TRADE-IN {price:N0} CR",
                418, y + 40, Ink.Amber);
            if (!installed && slot is Slot.Drive or Slot.Hold or Slot.Core)
                Label($"ACCEL {predicted.ColdAcceleration:0} U/S^2   BRAKE {predicted.BrakeSeconds:0.00} S   COOL NET HEAT {predicted.ThrustHeatPerSecond:+0;-0;0}%/S",
                    418, y + 59);
            if (!installed && atYard && offer.Blocker is { } blocker) Label(blocker, 64, y + 77, Ink.Red);
            Button(new(801, y + 7, 159, 44), installed ? "INSTALLED" : "INSTALL", () => Apply(new Equip(ship.Id, current)),
                atYard && !installed && offer.Blocker is null, installed);
            y += 102;
        }
        Label(atYard ? "Cool thrust · brake to 10% speed" :
            "Service yard required · dock the helm", 63, 778, atYard ? Ink.Dim : Ink.Red);
        if (campaign.CanUndoRefit(ship.Id))
            Button(new(468, 765, 146, 42), "UNDO REFIT", () => Apply(new UndoRefit(ship.Id)), true, false);
        Button(new(622, 765, 153, 42), "DESIGNS", () => { StartDesign(ship); bench = Bench.Library; });
        Button(new(783, 765, 181, 42), "SELECT SHIP", () => Navigate(Deck.Fleet));
    }
}

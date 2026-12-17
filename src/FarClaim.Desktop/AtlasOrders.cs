using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum RouteField { Origin, Destination }
    private sealed record RouteDraft(ShipId Ship, Order Order, SectorId OriginalSelection, RouteField Field,
        bool RelaySupply = false);
    private static readonly Duty[] DraftDuties = [Duty.Mine, Duty.Haul, Duty.Patrol, Duty.Escort, Duty.Assault];
    private RouteDraft? routeDraft;
    private OrderRoutePreview routePreview;
    private bool atlasDeskOpen;
    private bool atlasDeskOrders;
    private Material atlasLimitMaterial = Material.Ore;
    private bool atlasLimitBuy = true;
    private int atlasLimitPrice = 1;
    private int atlasLimitUnits = 5;
    private SectorId atlasLimitSector = new(-1);

    private void ChooseAtlasLayer(ChartLayer next)
    {
        if (next != ChartLayer.Routes) CancelRouteDraft();
        postureDraft = null;
        occupiedClaimReview = null;
        atlasDeskOpen = false;
        layer = next;
    }

    private int ActiveAtlasLimitOrders()
    {
        var orders = campaign.State.Strategic?.LimitOrders;
        if (orders is null) return 0;
        var active = 0;
        for (var i = 0; i < orders.Count; i++)
            if (orders[i].UnitsRemaining > 0) active++;
        return active;
    }

    private void ToggleAtlasDesk()
    {
        atlasDeskOpen = !atlasDeskOpen;
        if (atlasDeskOpen) SyncAtlasDeskSector(selectedSector);
    }

    private void ResetAtlasLimitTicket()
    {
        atlasDeskOpen = true;
        atlasDeskOrders = true;
        atlasLimitSector = selectedSector;
        atlasLimitMaterial = commodity;
        atlasLimitBuy = true;
        atlasLimitUnits = 5;
        SyncAtlasLimitPrice();
    }

    private void SyncAtlasDeskSector(SectorId sector)
    {
        if (atlasLimitSector == sector) return;
        atlasLimitSector = sector;
        SyncAtlasLimitPrice();
    }

    private void SyncAtlasLimitPrice()
    {
        if (!Campaign.Valid(atlasLimitSector)) return;
        var quote = atlasBoard.Telemetry.Market(atlasLimitSector, atlasLimitMaterial).Quote;
        atlasLimitPrice = Math.Max(1, atlasLimitBuy ? quote.Ask : quote.Bid);
    }

    private void AdjustAtlasLimitPrice(int delta) =>
        atlasLimitPrice = Math.Clamp(atlasLimitPrice + delta, 1, 999_999);

    private void AdjustAtlasLimitUnits(int delta) =>
        atlasLimitUnits = Math.Clamp(atlasLimitUnits + delta, 1, 200);

    private void DrawAtlasDesk(Sector sector, int idx, bool validIdx, Port? port)
    {
        Control(new(1035, 390, 171, 28), "PROBES & INTEL", () =>
        {
            atlasDeskOrders = false;
            SyncAtlasDeskSector(sector.Id);
        }, true, !atlasDeskOrders, ControlStyle.Tab, Mark.Scanner);
        Control(new(1212, 390, 172, 28), "LIMIT ORDERS", ResetAtlasLimitTicket,
            true, atlasDeskOrders, ControlStyle.Tab, Mark.Exchange);
        if (atlasDeskOrders)
            DrawAtlasLimitOrderTicket(sector);
        else
            DrawAtlasIntelPanel(sector, idx, validIdx, port);
    }

    private void DrawAtlasIntelPanel(Sector sector, int idx, bool validIdx, Port? port)
    {
        var exp = campaign.State.Exploration;
        Section("PROBES & INTEL", 1036, 422, Cyan, Mark.Scanner);
        var foreign = port?.Owner ?? sector.Controller;
        if (foreign is { } owner && owner != Banner.Freehold)
            draw.Right($"INTEL {campaign.GetIntelTier(owner)} · {campaign.GetBannerIntel(owner)}",
                1383, 423, 12, AtlasBoard.BannerColor(owner));

        Control(new(1036, 444, 347, 30), $"LAUNCH SCAN PROBE · {campaign.ScanProbePrice} CR",
            () => Apply(new LaunchScanProbe(sector.Id)), true, style: ControlStyle.Primary,
            glyph: Mark.Scanner, tint: campaign.Credits >= campaign.ScanProbePrice ? null : Ink.Amber);

        var anomaly = exp?.Anomalies.Find(a => !a.Resolved && a.Sector == sector.Id);
        var y = 478;
        if (anomaly is not null)
        {
            draw.Text($"{anomaly.Kind} · EXCAVATION {anomaly.StagesDone}/{anomaly.StagesTotal}", 1036, y, 13, Ink.Text);
            var hasShip = campaign.State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold && s.Sector == sector.Id);
            draw.Right(hasShip ? "SITE CREWED" : "NO SHIP HERE", 1383, y + 1, 11, hasShip ? Ink.Mint : Ink.Amber);
            Button(new(1036, y + 17, 113, 24), "SALVAGE",
                () => Apply(new ResolveAnomaly(anomaly.Id, AnomalyChoice.SalvageMaterials)));
            Button(new(1154, y + 17, 113, 24), "DATA",
                () => Apply(new ResolveAnomaly(anomaly.Id, AnomalyChoice.ExtractData)));
            Button(new(1272, y + 17, 111, 24), "RELIC",
                () => Apply(new ResolveAnomaly(anomaly.Id, AnomalyChoice.StabilizeRelic)));
            y += 45;
        }
        else
        {
            draw.Text("NO ACTIVE ANOMALY SIGNAL", 1036, y, 12, Ink.Dim);
            y += 18;
        }

        var deepY = Math.Max(y + 4, 496);
        Section("DEEP SURVEY", 1036, deepY, Cyan, Mark.Found);
        var homeRelay = port is { Owner: Banner.Freehold } home && home.Has(Facility.Relay);
        var tap = sector.Deposit;
        if (tap is not null)
        {
            draw.Text($"BORE #{tap.Anchor.Value} · {tap.Remaining} T {ShortMaterial(tap.Feed)} · BIN {tap.Stored}/{Deposit.BinSize}",
                1036, deepY + 20, 12, Ink.Text);
            if (tap.Nest)
            {
                Control(new(1036, deepY + 40, 170, 28), "PROTECT NEST",
                    () => Apply(new WorkDeposit(sector.Id, tap.Anchor, TapAction.Preserve)), homeRelay,
                    glyph: Mark.None, disabledReason: "Requires a Freehold relay in this sector.");
                Control(new(1212, deepY + 40, 171, 28), "CLEAR NEST",
                    () => Apply(new WorkDeposit(sector.Id, tap.Anchor, TapAction.Clear)), homeRelay,
                    glyph: Mark.None, disabledReason: "Requires a Freehold relay in this sector.");
            }
            else
            {
                var ready = homeRelay && tap.Remaining > 0;
                var reason = !homeRelay ? "Requires a Freehold relay in this sector." : "The bore is spent.";
                Control(new(1036, deepY + 38, 113, 24), "CAREFUL",
                    () => Apply(new WorkDeposit(sector.Id, tap.Anchor, TapAction.Careful)),
                    ready, tap.Mode == TapMode.Careful, ControlStyle.Tab, disabledReason: reason);
                Control(new(1153, deepY + 38, 112, 24), "RUSH",
                    () => Apply(new WorkDeposit(sector.Id, tap.Anchor, TapAction.Rush)),
                    ready, tap.Mode == TapMode.Rush, ControlStyle.Tab, disabledReason: reason);
                Control(new(1269, deepY + 38, 114, 24), "STOP",
                    () => Apply(new WorkDeposit(sector.Id, tap.Anchor, TapAction.Stop)),
                    ready, tap.Mode == TapMode.Idle, ControlStyle.Tab, disabledReason: reason);
                var room = campaign.AvailableCapacity(sector.Id, false);
                var drainBlock = !homeRelay ? "Requires a Freehold relay in this sector." :
                    tap.Stored == 0 ? "Bore bin is empty." : "No depot space for the drain.";
                Control(new(1036, deepY + 64, 347, 24), $"DRAIN TO DEPOT · {room} T FREE",
                    () => Apply(new WorkDeposit(sector.Id, tap.Anchor, TapAction.Collect)),
                    homeRelay && tap.Stored > 0 && room > 0, disabledReason: drainBlock);
            }
        }
        else
        {
            var marked = sector.Rocks.Find(r => r.Priority && r.Scanned && !r.Bored);
            var status = !homeRelay ? "REQUIRES A FREEHOLD RELAY IN THIS SECTOR" :
                marked is null ? "MARK A SCANNED SEAM IN MINING (V)" :
                $"SEAM #{marked.Id.Value} · {marked.Grade}G · {marked.Units} T {ShortMaterial(marked.Material)}";
            draw.Text(status, 1036, deepY + 20, 12, homeRelay && marked is not null ? Ink.Mint : Ink.Amber);
            draw.Text("SURVEY CONSUMES 1 ALLOY + 1 CELL", 1036, deepY + 36, 12, Ink.Dim);
            var boreBlock = !homeRelay ? "Requires a Freehold relay in this sector." : "Mark a scanned seam in Mining (V).";
            Control(new(1036, deepY + 58, 347, 28), "BORE MARKED SEAM",
                () => Apply(new WorkDeposit(sector.Id, marked?.Id ?? default, TapAction.Survey)),
                homeRelay && marked is not null, glyph: Mark.Found, disabledReason: boreBlock);
        }
    }

    private void DrawAtlasLimitOrderTicket(Sector sector)
    {
        SyncAtlasDeskSector(sector.Id);
        var orders = campaign.State.Strategic?.LimitOrders;
        var totalActive = 0;
        ExchangeLimitOrder? latest = null;
        if (orders is not null)
            for (var i = 0; i < orders.Count; i++)
            {
                var order = orders[i];
                if (order.UnitsRemaining <= 0) continue;
                totalActive++;
                if (order.Sector == sector.Id) latest = order;
            }

        var bulletin = atlasBoard.Telemetry.Market(sector.Id, atlasLimitMaterial);
        var quote = bulletin.Quote;
        var terms = bulletin.Open ? $"ASK {quote.Ask} / BID {quote.Bid}{(bulletin.Reading.Live ? "" : " · LAST")}" : "NO QUOTE";
        DrawTrimmed($"{ShortMaterial(atlasLimitMaterial)} · {terms}", 1036, 423, 280, 13, Ink.Text);
        draw.Right($"{totalActive} ACTIVE", 1383, 423, 13, totalActive > 0 ? Ink.Mint : Ink.Dim);
        var nextMaterial = Catalog.Materials[((int)atlasLimitMaterial + 1) % Catalog.Materials.Length];
        Control(new(1036, 442, 347, 26), $"MATERIAL · {ShortMaterial(atlasLimitMaterial)}", () =>
        {
            atlasLimitMaterial = nextMaterial;
            SyncAtlasLimitPrice();
        }, glyph: CommodityMarks[(int)atlasLimitMaterial], tint: Procedural.Materials[(int)atlasLimitMaterial]);

        Control(new(1036, 472, 170, 26), "BUY", () =>
        {
            atlasLimitBuy = true;
            SyncAtlasLimitPrice();
        }, true, atlasLimitBuy, ControlStyle.Tab);
        Control(new(1213, 472, 170, 26), "SELL", () =>
        {
            atlasLimitBuy = false;
            SyncAtlasLimitPrice();
        }, true, !atlasLimitBuy, ControlStyle.Tab);

        Button(new(1036, 502, 56, 26), "-10", () => AdjustAtlasLimitPrice(-10));
        Button(new(1096, 502, 44, 26), "-1", () => AdjustAtlasLimitPrice(-1));
        draw.Center($"LIMIT {atlasLimitPrice} CR", new(1206, 508), 14, Ink.Text);
        Button(new(1272, 502, 44, 26), "+1", () => AdjustAtlasLimitPrice(1));
        Button(new(1320, 502, 56, 26), "+10", () => AdjustAtlasLimitPrice(10));

        Button(new(1036, 532, 56, 26), "-5", () => AdjustAtlasLimitUnits(-5));
        Button(new(1096, 532, 44, 26), "-1", () => AdjustAtlasLimitUnits(-1));
        draw.Center($"UNITS {atlasLimitUnits} T", new(1206, 538), 14, Ink.Text);
        Button(new(1272, 532, 44, 26), "+1", () => AdjustAtlasLimitUnits(1));
        Button(new(1320, 532, 56, 26), "+5", () => AdjustAtlasLimitUnits(5));

        var exchange = sector.Port is { Owner: Banner.Freehold, Integrity: > 0 } port && port.Has(Facility.Exchange);
        var side = atlasLimitBuy ? "BUY" : "SELL";
        Control(new(1036, 562, 347, 30), $"PLACE {side} LIMIT · {atlasLimitUnits} T @ {atlasLimitPrice} CR",
            () => Apply(new PlaceLimitOrder(sector.Id, atlasLimitMaterial, atlasLimitBuy, atlasLimitPrice, atlasLimitUnits)),
            exchange, style: ControlStyle.Primary, glyph: Mark.Exchange,
            disabledReason: "Requires a working Freehold exchange and depot.");

        var status = !exchange ? "REQUIRES A WORKING FREEHOLD EXCHANGE" :
            latest is null ? "NO ACTIVE LIMIT ORDERS IN THIS SECTOR" :
            $"#{latest.Id} {(latest.IsBuy ? "BUY" : "SELL")} {latest.UnitsRemaining}T {ShortMaterial(latest.Material)} @ {latest.LimitPrice}";
        var tone = !exchange ? Ink.Amber : latest is not null ? Ink.Mint : Ink.Dim;
        DrawTrimmed(status, 1036, 598, latest is null ? 347 : 239, 12, tone);
        if (latest is { } active)
            Control(new(1275, 594, 108, 24), "CANCEL LIMIT", () => Apply(new CancelLimitOrder(active.Id)),
                style: ControlStyle.Hazard);
        if (latest is { } standing)
        {
            var possible = campaign.PreviewLimitFill(standing);
            DrawTrimmed(possible > 0 ? $"IF QUOTE HOLDS · UP TO {possible} T NEXT CYCLE" : "NO FILL AT CURRENT STOCK, FUNDS AND LIMIT",
                1036, 622, 347, 12, possible > 0 ? Ink.Mint : Ink.Dim);
        }
    }

    private void SelectChartSector(SectorId at)
    {
        if (!campaign.Charted(at)) return;
        if (routeDraft is { RelaySupply: true }) return;
        if (selectedSector != at)
        {
            postureDraft = null;
            occupiedClaimReview = null;
        }
        selectedSector = at;
        if (atlasDeskOpen) SyncAtlasDeskSector(at);
        if (routeDraft is not { } draft) return;
        var order = draft.Field == RouteField.Origin
            ? draft.Order with { Source = at }
            : draft.Order with { Destination = at };
        routeDraft = draft with { Order = order, Field = RouteField.Destination };
    }

    private void OpenRouteDraft()
    {
        var candidates = OwnedFleet().Where(ship => ship.Id != campaign.Flagship.Id).ToArray();
        if (candidates.Length == 0)
        {
            Toast("Commission another ship to plot a standing order.", false);
            return;
        }
        var ship = candidates.FirstOrDefault(ship => ship.Id == selectedShip) ?? candidates[0];
        routeDraft = DraftFor(ship, selectedSector);
    }

    private RouteDraft DraftFor(Ship ship, SectorId original)
    {
        var order = Array.IndexOf(DraftDuties, ship.Order.Duty) >= 0 ? ship.Order
            : new Order(ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital ? Duty.Patrol :
                ship.Hull == Hull.Hauler ? Duty.Haul : Duty.Mine, ship.Sector, original, commodity);
        return new(ship.Id, order, original, RouteField.Origin);
    }

    private void CancelRouteDraft()
    {
        if (routeDraft is not { } draft) return;
        selectedSector = draft.OriginalSelection;
        routeDraft = null;
    }

    private void CycleDraftShip(RouteDraft draft)
    {
        var candidates = OwnedFleet().Where(ship => ship.Id != campaign.Flagship.Id).ToArray();
        if (candidates.Length == 0) { CancelRouteDraft(); return; }
        var next = (Array.FindIndex(candidates, item => item.Id == draft.Ship) + 1) % candidates.Length;
        routeDraft = DraftFor(candidates[next], draft.OriginalSelection);
    }

    private void DrawDraftPath()
    {
        if (routeDraft is not { } draft) return;
        routePreview = campaign.PreviewOrder(draft.Ship, draft.Order);
        if (routePreview.CommittedHop is { } next && campaign.Find(draft.Ship) is { } ship)
            draw.Dash(MapPoint(ship.Sector), MapPoint(next), Ink.Alpha(Ink.Dim, 181), 9f, 2.3f);
        DrawDraftLeg(routePreview.Start, routePreview.Approach, Ink.Amber);
        DrawDraftLeg(draft.Order.Source, routePreview.Transfer, Ink.Mint);
    }

    private void DrawDraftLeg(SectorId start, ReadOnlySpan<SectorId> path, Color color)
    {
        foreach (var next in path)
        {
            draw.Dash(MapPoint(start), MapPoint(next), Ink.Alpha(color, 195), 16f, 2.1f);
            start = next;
        }
    }

    private void DrawRouteDraft(RouteDraft draft)
    {
        if (draft.RelaySupply)
        {
            DrawRelaySupplyDraft(draft);
            return;
        }
        var ship = campaign.Find(draft.Ship);
        var order = draft.Order;
        draw.Head("Plot fleet order", 1035, 240, 33, Ink.Text);
        draw.SectionRule(1035, 279, 349, "DISPATCH CONSOLE", Ink.Amber);
        Button(new(1035, 298, 349, 38), ship is null ? "CHOOSE SHIP" : $"SHIP · {ship.Name}", () => CycleDraftShip(draft));
        Button(new(1035, 345, 168, 35), order.Duty.ToString().ToUpperInvariant(), () =>
        {
            var next = DraftDuties[(Array.IndexOf(DraftDuties, order.Duty) + 1) % DraftDuties.Length];
            routeDraft = draft with { Order = order with { Duty = next, StockTarget = next == Duty.Haul ? order.StockTarget : 0 } };
        });
        if (order.Duty is Duty.Haul or Duty.Mine)
            Button(new(1214, 345, 170, 35), ShortMaterial(order.Material),
                () => routeDraft = draft with { Order = order with { Material = Catalog.Materials[((int)order.Material + 1) % Catalog.Materials.Length] } });
        Button(new(1035, 400, 349, 39), $"ORIGIN · {Catalog.Sector(order.Source).Name}",
            () => routeDraft = draft with { Field = RouteField.Origin }, true, draft.Field == RouteField.Origin);
        Button(new(1035, 450, 349, 39), $"DESTINATION · {Catalog.Sector(order.Destination).Name}",
            () => routeDraft = draft with { Field = RouteField.Destination }, true, draft.Field == RouteField.Destination);
        Label(draft.Field == RouteField.Origin ? "CHOOSE AN ORIGIN ON THE MAP" : "CHOOSE A DESTINATION ON THE MAP", 1036, 507, Ink.Amber);
        if (order.Duty is Duty.Haul or Duty.Mine)
        {
            var foreign = campaign.At(order.Destination).Port is { Owner: not Banner.Freehold };
            Button(new(1035, 535, 349, 31), foreign ? "FOREIGN BUYER · EXCHANGE" :
                order.SettleAtExchange ? "DELIVER TO EXCHANGE" : "DELIVER TO DEPOT",
                () => routeDraft = draft with { Order = order with { SettleAtExchange = !order.SettleAtExchange } }, !foreign);
        }

        var condition = routePreview.Condition switch
        {
            RouteCondition.Ready => routePreview.NextHops == 0 ? $"ON STATION · {routePreview.Fuel} FUEL ABOARD" :
                $"{routePreview.NextHops} HOPS · USE {routePreview.NextHops}/{routePreview.Fuel} FUEL",
            RouteCondition.WaitingForFuel => $"NEEDS {routePreview.NextHops} FUEL · CARRIES {routePreview.Fuel}",
            RouteCondition.WaitingForLane => "ROUTE WAITS FOR A SAFE LANE",
            RouteCondition.MissingPort => "ROUTE WAITS FOR ACCESSIBLE PORTS",
            RouteCondition.MissingCrew => "RECRUIT THE REQUIRED CREW",
            _ => "SELECT TWO DIFFERENT PORTS TO HAUL"
        };
        var liveApproach = atlasBoard.Telemetry.IsLive(routePreview.Start) && atlasBoard.Telemetry.IsLive(order.Source) &&
            atlasBoard.Telemetry.IsLive(order.Destination) && routePreview.Approach.All(atlasBoard.Telemetry.IsLive) &&
            routePreview.Transfer.All(atlasBoard.Telemetry.IsLive);
        if (!liveApproach && routePreview.Condition is not (RouteCondition.Invalid or RouteCondition.MissingCrew))
            condition = "PLANNED ROUTE · TRAFFIC UNVERIFIED";
        draw.Text(condition, 1036, 604, 14, liveApproach && routePreview.Condition == RouteCondition.Ready ? Ink.Mint : Ink.Amber);
        if (routePreview.CommittedHop is { } next)
            DrawTrimmed($"COMMITTED HOP · {Catalog.Sector(next).Name}", 1036, 628, 347, 14, Ink.Dim);
        if (order.Duty == Duty.Haul && (ship?.Cargo[order.Material] > 0 || atlasBoard.Telemetry.IsLive(order.Source)) &&
            campaign.FindAlternateBuyer(draft.Ship, order, atlasBoard.Telemetry.IsLive) is { } buyer)
        {
            if (ship?.Shipment is { Sale: true } booked)
                Label($"CURRENT BOOKING {booked.Payout} CR", 1036, 649, Ink.Dim);
            var hops = buyer.HopChange is { } change ? $" · {change:+0;-0;0} HOPS" : "";
            DrawTrimmed($"ALT {buyer.Net} CR NET · {buyer.Cost} CR BUY{hops}", 1036, 668, 347, 13, Ink.Dim);
            Button(new(1035, 690, 349, 33),
                $"PLOT {Catalog.Sector(buyer.Destination).Mark} · {buyer.Units} T",
                () => routeDraft = draft with { Order = order with { Destination = buyer.Destination, SettleAtExchange = true } });
        }
        else
        {
            Label("APPROACH", 1036, 677, Ink.Amber);
            draw.Right("STANDING ROUTE", 1384, 677, 15, Ink.Mint);
        }
        Control(new(1035, 756, 143, 44), "CANCEL", CancelRouteDraft, shortcut: "ESC");
        Button(new(1190, 756, 194, 44), "TRANSMIT ORDER", () => TransmitRouteDraft(draft), routePreview.CanTransmit, true);
    }

    private void TransmitRouteDraft(RouteDraft draft)
    {
        if (!Apply(new Assign(draft.Ship, draft.Order)).Ok) return;
        if (campaign.Find(draft.Ship) is { } assigned) SelectShip(assigned);
        routeDraft = null;
    }
}

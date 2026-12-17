using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private const int RelayStockTarget = 15;
    // The standing haul order leaves the last ten tons of cells in an owned depot.
    private const int DepotHaulReserve = 10;
    private readonly record struct RelaySupplyPlan(Ship Ship, Order Order, int Hops, int Available);

    private static Load AvailableConstructionCargo(Ship carrier) => carrier.Freight is { Phase: FreightPhase.Loaded } freight
        ? carrier.Cargo.Add(freight.Terms.Material, -freight.Terms.Units) : carrier.Cargo;

    private static bool CanDraftRelayCarrier(Ship ship) =>
        ship is { Alive: true, Banner: Banner.Freehold, Freight: null, Shipment: null, Posting: null, Withdrawal: null } &&
        ship.Crew >= ship.RequiredCrew && ship.Cargo.Total == 0;

    private (RelaySupplyPlan? Plan, string? Blocker) SuggestRelaySupply(Sector destination)
    {
        if (destination.Port is not { Integrity: > 0 })
            return (null, "Repair the relay before arranging supply.");
        if (campaign.AvailableCapacity(destination.Id, market: false) == 0)
            return (null, "No room in the receiving depot.");

        RelaySupplyPlan? best = null;
        var stocked = false;
        foreach (var origin in campaign.State.Sectors)
        {
            if (origin.Id == destination.Id || origin.Port is not { Owner: Banner.Freehold, Stock.Cells: > DepotHaulReserve } depot)
                continue;
            stocked = true;
            if (!campaign.FindLane(origin.Id, destination.Id, Banner.Freehold, false, out _, out var delivery))
                continue;
            foreach (var ship in campaign.State.Ships)
            {
                if (ship.Id == campaign.Flagship.Id || !CanDraftRelayCarrier(ship)) continue;
                var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
                if (!campaign.FindLane(start, origin.Id, ship.Banner, false, out _, out var pickup)) continue;
                var hops = pickup + delivery;
                if (hops > ship.Fuel || best is { } prior && !PreferSupplyCarrier(ship, hops, prior)) continue;
                var order = new Order(Duty.Haul, origin.Id, destination.Id, Material.Cells, StockTarget: RelayStockTarget);
                best = new(ship, order, hops, depot.Stock.Cells - DepotHaulReserve);
            }
        }
        if (best is not null) return (best, null);
        if (!stocked) return (null, $"No donor depot above the {DepotHaulReserve} T reserve.");
        if (!campaign.State.Ships.Any(ship => ship.Id != campaign.Flagship.Id && CanDraftRelayCarrier(ship)))
            return (null, "Needs a crewed ship with an empty hold.");
        return (null, "No safe, fueled route to this relay.");
    }

    private static bool PreferSupplyCarrier(Ship candidate, int hops, RelaySupplyPlan prior)
    {
        var idle = candidate.Order.Duty == Duty.Standby;
        var priorIdle = prior.Ship.Order.Duty == Duty.Standby;
        return idle != priorIdle ? idle : hops < prior.Hops;
    }

    private static string SupplyHops(int hops) => $"{hops} FUEL {(hops == 1 ? "HOP" : "HOPS")}";

    private void DrawRelayRecovery(Sector sector, Port port)
    {
        var ship = campaign.Flagship;
        var here = ship.Sector == sector.Id;
        var cellsAboard = AvailableConstructionCargo(ship).Cells;
        if (here && ship.Docked && (cellsAboard > 0 || port.Has(Facility.Exchange) && port.MarketStock.Cells > 0))
        {
            Control(new(1035, 665, 349, 32), "OPEN FLUX CELL TICKET", () =>
            {
                SelectFluxCellTicket();
                Navigate(Deck.Station);
            }, style: ControlStyle.Primary, glyph: Mark.Cells, primaryFocus: true);
        }
        else if (cellsAboard > 0)
        {
            Label("FLUX CELLS ABOARD · DOCK TO STORE", 1036, 667, Ink.Amber);
        }
        else
        {
            Control(new(1035, 665, 349, 32), "FIND FLUX CELLS", OpenFluxCellMarkets,
                style: ControlStyle.Primary, glyph: Mark.Cells, primaryFocus: true);
        }
    }

    private void OpenFluxCellMarkets()
    {
        var current = campaign.Flagship.Sector;
        SectorId? seller = null;
        var bestAsk = int.MaxValue;
        var bestHops = int.MaxValue;
        foreach (var sector in campaign.State.Sectors)
        {
            if (sector.Port is not { MarketStock.Cells: > 0 } port || !port.Has(Facility.Exchange) ||
                !campaign.Accessible(Banner.Freehold, sector.Id)) continue;
            var hops = 0;
            if (sector.Id != current && !campaign.FindLane(current, sector.Id, Banner.Freehold, false, out _, out hops)) continue;
            var ask = campaign.TradeQuote(sector.Id, Material.Cells, 1);
            if (ask <= 0 || ask > bestAsk || ask == bestAsk && hops >= bestHops) continue;
            seller = sector.Id;
            bestAsk = ask;
            bestHops = hops;
        }

        commodity = Material.Cells;
        ChooseAtlasLayer(ChartLayer.Markets);
        if (seller is not { } market)
        {
            Toast("No reachable exchange has flux cells in stock.", false);
            return;
        }
        SelectChartSector(market);
        if (bestAsk > campaign.Credits)
            Toast($"One flux cell costs {bestAsk:N0} CR · {bestAsk - campaign.Credits:N0} CR short.", false);
    }

    private bool ValidateRelaySupply(ShipId carrier, Order order)
    {
        if (campaign.Find(carrier) is not { } ship || ship.Id == campaign.Flagship.Id || !CanDraftRelayCarrier(ship) ||
            campaign.At(order.Source).Port is not { Owner: Banner.Freehold, Stock.Cells: > DepotHaulReserve } ||
            campaign.At(order.Destination).Port is not { Owner: Banner.Freehold, Integrity: > 0 } target ||
            !target.Has(Facility.Relay) || campaign.AvailableCapacity(order.Destination, market: false) == 0)
            return false;
        var route = campaign.PreviewOrder(carrier, order);
        return route.Condition == RouteCondition.Ready && route.Approach.Length + route.Transfer.Length <= ship.Fuel;
    }

    private int DrawRelaySupplyOffer(Sector destination, int y)
    {
        var (plan, blocker) = SuggestRelaySupply(destination);
        if (plan is not { } offer)
        {
            Label("No cell hauler assigned.", 1036, y);
            DrawTrimmed(blocker ?? "", 1036, y + 23, 347, 14, Ink.Amber);
            return y + 56;
        }

        DrawTrimmed($"{offer.Ship.Name} · {SupplyHops(offer.Hops)} TO DELIVER", 1036, y, 347, 14, Cyan);
        DrawTrimmed($"{Catalog.Sector(offer.Order.Source).Name} depot · {offer.Available} T above reserve",
            1036, y + 23, 347, 13, Ink.Dim);
        Control(new(1035, y + 46, 349, 33), "DRAFT CELL HAUL", () =>
        {
            if (!ValidateRelaySupply(offer.Ship.Id, offer.Order))
            {
                Toast("The supply plan changed. Review the updated relay.", false);
                return;
            }
            routeDraft = new(offer.Ship.Id, offer.Order, destination.Id, RouteField.Origin, RelaySupply: true);
        }, style: ControlStyle.Primary, glyph: Mark.Cells, primaryFocus: true);
        return y + 93;
    }

    private void DrawRelaySupplyDraft(RouteDraft draft)
    {
        var order = draft.Order;
        var ship = campaign.Find(draft.Ship);
        var source = campaign.At(order.Source).Port;
        var inbound = campaign.Inventory(order.Destination, Material.Cells);
        var canSend = ValidateRelaySupply(draft.Ship, order);
        draw.Head("Relay supply order", 1035, 245, 33, Ink.Text);
        DrawTrimmed(ship?.Name ?? "CARRIER UNAVAILABLE", 1036, 297, 347, 18, Cyan);
        DrawTrimmed(ship is null ? "Select another supply plan." :
            $"ACTIVE ORDER · {ship.Order.Duty.ToString().ToUpperInvariant()}", 1036, 325, 347, 14, Ink.Dim);

        Surface(new(1035, 357, 349, 66), Cyan);
        Section("PICKUP DEPOT", 1048, 367, Cyan, Mark.Depot);
        DrawTrimmed(Catalog.Sector(order.Source).Name, 1048, 394, 215, 16, Ink.Text);
        draw.Right($"{Math.Max(0, (source?.Stock.Cells ?? 0) - DepotHaulReserve)} T AVAILABLE", 1372, 394, 13, Ink.Mint);
        DrawMark(Mark.Transit, new(1206, 438), 8, Cyan);

        Surface(new(1035, 453, 349, 68), Ink.Amber);
        Section("DELIVER FLUX CELLS", 1048, 463, Ink.Amber, Mark.Cells);
        DrawTrimmed(Catalog.Sector(order.Destination).Name, 1048, 491, 190, 16, Ink.Text);
        draw.Right($"{order.StockTarget} T STOCK TARGET", 1372, 491, 13, Ink.Amber);

        Label($"{inbound.Private} T IN DEPOT · {inbound.PrivateInbound} T BOOKED", 1036, 546, Cyan);
        Label("Unpaid transfer between owned depots.", 1036, 574, Ink.Dim);
        if (canSend)
        {
            var hops = routePreview.Approach.Length + routePreview.Transfer.Length;
            Label($"{SupplyHops(hops)} TO DELIVER · {routePreview.Fuel} ABOARD", 1036, 607, Ink.Mint);
            Label("Transmit to replace the active order.", 1036, 643, Ink.Amber);
            if (ship is not null && HaulRoundTrip(ship.Banner, order.Source, order.Destination) is { } roundTrip)
            {
                var cellYield = campaign.FuelHopsPerCell(ship, order.Source);
                Label($"{roundTrip} HOPS ROUND TRIP · +{cellYield} PER SOURCE CELL", 1036, 681, Cyan);
                Label($"AUTO-REFUEL AT {campaign.RefuelAt(ship)} HOPS OR LESS", 1036, 708, Ink.Dim);
            }
        }
        else
            Label("Plan changed · cancel to review.", 1036, 607, Ink.Amber);

        Control(new(1035, 756, 111, 44), "CANCEL", CancelRouteDraft, shortcut: "ESC");
        Control(new(1157, 756, 227, 44), "TRANSMIT ORDER", () =>
        {
            if (!ValidateRelaySupply(draft.Ship, order))
            {
                Toast("The supply plan changed. Cancel to review the relay.", false);
                return;
            }
            TransmitRouteDraft(draft);
        }, canSend, style: ControlStyle.Primary, primaryFocus: true,
            disabledReason: canSend ? null : "PLAN CHANGED · CANCEL TO REVIEW");
    }
}

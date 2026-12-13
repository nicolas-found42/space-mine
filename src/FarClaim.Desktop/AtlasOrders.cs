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

    private void ChooseAtlasLayer(ChartLayer next)
    {
        if (next != ChartLayer.Routes) CancelRouteDraft();
        postureDraft = null;
        occupiedClaimReview = null;
        layer = next;
    }

    private void SelectChartSector(SectorId at)
    {
        if (routeDraft is { RelaySupply: true }) return;
        if (selectedSector != at)
        {
            postureDraft = null;
            occupiedClaimReview = null;
        }
        selectedSector = at;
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
        draw.Text(condition, 1036, 604, 14, routePreview.Condition == RouteCondition.Ready ? Ink.Mint : Ink.Amber);
        if (routePreview.CommittedHop is { } next)
            DrawTrimmed($"COMMITTED HOP · {Catalog.Sector(next).Name}", 1036, 628, 347, 14, Ink.Dim);
        if (order.Duty == Duty.Haul && campaign.FindAlternateBuyer(draft.Ship, order) is { } buyer)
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

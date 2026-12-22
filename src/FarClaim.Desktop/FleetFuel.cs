using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // These are the existing RunOrder and SupplyCrewShip limits, shown in lane hops.
    private const int HopsPerFuelCell = 12;
    private const int CellTransferRange = 310;
    private const int OwnedBerthTransferRange = 410;

    private int? HaulRoundTrip(Banner banner, SectorId source, SectorId destination)
    {
        if (source == destination || !campaign.Accessible(banner, source) || !campaign.Accessible(banner, destination) ||
            !campaign.FindLane(source, destination, banner, false, out _, out var outbound) ||
            !campaign.FindLane(destination, source, banner, false, out _, out var back)) return null;
        return outbound + back;
    }

    private string? FuelTransferBlocker(Ship ship)
    {
        var pilot = campaign.Flagship;
        if (ship.TransitSeconds > 0) return "WAIT FOR LANE ARRIVAL";
        if (ship.Sector != pilot.Sector) return "REACH THE SAME SECTOR";
        if (ship.Fuel > HopsPerFuelCell) return $"TANK ABOVE {HopsPerFuelCell} HOPS";
        if (AvailableConstructionCargo(pilot).Cells <= 0) return "NEED 1 FREE FLUX CELL";

        var sharedBerth = pilot.Docked && campaign.Local.Port is { Owner: Banner.Freehold } &&
            ship.Position.LengthSquared() < OwnedBerthTransferRange * OwnedBerthTransferRange;
        if (!sharedBerth && Numerics.DistanceSquared(pilot.Position, ship.Position) > CellTransferRange * CellTransferRange)
            return $"CLOSE WITHIN {CellTransferRange} U";
        return null;
    }

    private void DrawHaulFuelPlan(Ship ship)
    {
        var draft = orderDuty == Duty.Haul;
        if (!draft && ship.Order.Duty != Duty.Haul) return;
        var source = draft ? orderStart : ship.Order.Source;
        var destination = draft ? orderEnd : ship.Order.Destination;
        var trip = HaulRoundTrip(ship.Banner, source, destination);

        var sameRoute = ship.Order.Duty == Duty.Haul && ship.Order.Source == source && ship.Order.Destination == destination;
        var heading = sameRoute ? "ACTIVE HAUL" : "DRAFT HAUL";
        var preference = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        var first = preference == destination ? destination : source;
        var second = first == source ? destination : source;
        var firstCells = campaign.At(first).Port is { } firstDepot && firstDepot.Owner == ship.Banner ? firstDepot.Stock.Cells : -1;
        var secondCells = campaign.At(second).Port is { } secondDepot && secondDepot.Owner == ship.Banner ? secondDepot.Stock.Cells : -1;
        var useSecond = firstCells < 0 || firstCells == 0 && secondCells > 0;
        var depot = useSecond ? second : first;
        var cells = useSecond ? secondCells : firstCells;
        if (ship is { Fuel: 0, TransitSeconds: 0 } && campaign.At(ship.Sector).Port is { } current &&
            current.Owner == ship.Banner)
        {
            depot = ship.Sector;
            cells = current.Stock.Cells;
        }

        var tripReadout = trip is { } hops ? $"{hops} HOPS ROUND TRIP" : "ROUND TRIP UNAVAILABLE";
        var reserve = campaign.RefuelAt(ship);
        var cellYield = cells >= 0 ? campaign.FuelHopsPerCell(ship, depot) : HopsPerFuelCell;
        DrawTrimmed($"{heading} · {tripReadout} · {ship.Fuel} IN TANK · REFUELS AT {reserve} · +{cellYield} PER CELL",
            489, 813, 640, 14, cells == 0 || trip is null || trip > ship.Fuel ? Ink.Amber : Ink.Dim);
        if (cells >= 0)
            DrawFuelDepotAction(new(1158, 804, 211, 30), depot, cells);
        else
            draw.Right("REFUEL AT AN ACCESSIBLE EXCHANGE", 1369, 813, 14, Ink.Dim);
    }

    private void DrawFuelDepotAction(Rectangle bounds, SectorId depot, int cells)
    {
        Control(bounds, "REVIEW FUEL DEPOT", () =>
        {
            selectedSector = depot;
            SelectFluxCellTicket();
            Navigate(Deck.Station);
        }, glyph: Mark.Cells, tint: cells == 0 ? Ink.Amber : Cyan,
            visible: $"VIEW {campaign.Spec(depot).Mark} FUEL DEPOT · {cells} T");
    }
}

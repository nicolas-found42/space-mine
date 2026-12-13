namespace FarClaim.Core;

public readonly record struct Itinerary(SectorId Next, int Hops, int ToStop, int? WingFuel);

public sealed partial class Campaign
{
    // Use the same screened lanes as standing orders. The estimate never spends or reserves stock.
    public Itinerary? PlotFlight(SectorId destination, SectorId? stop = null)
    {
        var ship = Flagship;
        var from = ship.Sector;
        if (stop == from || stop == destination) stop = null;
        if (!FindLane(from, stop ?? destination, ship.Banner, false, out var next, out var first)) return null;
        var total = first;
        if (stop is { } via)
        {
            if (!FindLane(via, destination, ship.Banner, false, out _, out var last)) return null;
            total += last;
        }
        int? reserve = null;
        foreach (var other in State.Ships)
            if (WingMember(other) && other.Sector == from && other.TransitSeconds == 0)
                reserve = Math.Min(reserve ?? int.MaxValue, other.Fuel);
        return new(next, total, first, reserve);
    }
}

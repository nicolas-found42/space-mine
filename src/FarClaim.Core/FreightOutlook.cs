namespace FarClaim.Core;

// Read-only view of a signed freight contract for chart and dossier readouts: the time left before
// the deadline, the carrier's estimated arrival and the first condition that would stop delivery.
public readonly record struct FreightOutlook(int RemainingSeconds, int? ArrivalSeconds, string? Blocker);

public sealed partial class Campaign
{
    public FreightOutlook? AssessFreight(Ship ship)
    {
        if (ship.Freight is not { } job) return null;
        var terms = job.Terms;
        var remaining = (int)Math.Ceiling(Math.Max(0, job.Deadline - State.Tick) / (double)TicksPerSecond);
        var from = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        string? blocker = null;
        if (At(terms.Destination).Port?.Owner != terms.Receiver || !Accessible(ship.Banner, terms.Destination))
            blocker = "DESTINATION CLOSED";
        else if (job.Phase == FreightPhase.AwaitingPickup &&
                 (At(terms.Supplier).Port?.Owner != terms.OriginOwner || !Accessible(ship.Banner, terms.Supplier)))
            blocker = "SUPPLIER CLOSED";
        else if (job.Phase == FreightPhase.AwaitingPickup && ship.Cargo.Total > ship.Capacity - terms.Units)
            blocker = "HOLD FULL";
        else
        {
            var hops = 0;
            var routed = job.Phase != FreightPhase.AwaitingPickup ||
                FindLane(from, terms.Supplier, ship.Banner, false, out _, out hops);
            var pickup = job.Phase == FreightPhase.AwaitingPickup ? terms.Supplier : from;
            if (!routed || !FindLane(pickup, terms.Destination, ship.Banner, false, out _, out var onward))
                blocker = "ROUTE CLOSED";
            else if (hops + onward > ship.Fuel) blocker = "FUEL SHORT";
            else if (FreightArrival(ship, job) is null) blocker = "WILL MISS DEADLINE";
        }
        return new(remaining, blocker is null ? FreightArrival(ship, job) : null, blocker);
    }
}

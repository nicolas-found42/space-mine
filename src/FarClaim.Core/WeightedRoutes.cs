namespace FarClaim.Core;

// Research note 04: route choice used a breadth-first search, so every lane cost
// the same and a queued chokepoint, a tariff or a contested sector never moved a
// convoy onto an equally short or slightly longer alternative. Routes are now a
// deterministic Dijkstra over lane seconds plus observed queue delay, transit
// tolls and threat, all in seconds. Equal costs settle the lower sector id first,
// so the choice is stable. Hops still counts the lanes on the chosen path.
public sealed partial class Campaign
{
    // A lane crossing for a typical hull; the same for every lane, so with no
    // queue, toll or threat the cheapest path is a fewest-hops path.
    public const int RouteHopSeconds = 8;
    // A credit of toll weighs one second.
    public const int RouteSecondsPerTollCredit = 1;
    // Entering a sector with live hostiles, or held by a faction at war, when a
    // route is allowed to cross it at all.
    public const int RouteHostileSeconds = 24;
    public const int RouteWarSeconds = 12;

    private long laneWaitStamp = -1;
    private CampaignState? laneWaitState;
    private readonly Dictionary<int, int> laneWaiters = [];

    // Ships queued for each narrow lane, counted once per tick.
    private int LaneWaiters(int key)
    {
        if (laneWaitStamp != State.Tick || !ReferenceEquals(laneWaitState, State))
        {
            laneWaitStamp = State.Tick;
            laneWaitState = State;
            laneWaiters.Clear();
            foreach (var ship in State.Ships)
                if (ship.Alive && ship.LaneWaitSeconds > 0)
                    laneWaiters[ship.LaneWaitKey] = laneWaiters.GetValueOrDefault(ship.LaneWaitKey) + 1;
        }
        return laneWaiters.GetValueOrDefault(key);
    }

    // Expected seconds before a new departure gets a narrow-lane slot: whole
    // intervals already claimed by this window's departures and the queue.
    public int LaneQueueDelaySeconds(SectorId from, SectorId to)
    {
        if (!IsNarrowLane(from, to)) return 0;
        var claimed = LaneSlotsUsed(from, to) + LaneWaiters(LaneKey(from, to));
        return claimed / NarrowLaneSlots * LaneSlotIntervalSeconds;
    }

    // Seconds to cross from one sector into a neighbour for this banner.
    public int LaneStepCost(SectorId from, SectorId to, Banner banner) => LaneStepCost(from, to, banner, null);

    private int LaneStepCost(SectorId from, SectorId to, Banner banner, ProposedPosture? proposal)
    {
        var cost = RouteHopSeconds + LaneQueueDelaySeconds(from, to);
        if (banner == Banner.Freehold) cost += MeridianTransitDuty(from, to) * RouteSecondsPerTollCredit;
        var sector = At(to);
        if (sector.HostileSeconds > 0 && sector.Controller != banner) cost += RouteHostileSeconds;
        if (sector.Controller is { } controller && RelationFor(banner, controller, proposal) == Relation.War ||
            sector.Port is { } port && RelationFor(banner, port.Owner, proposal) == Relation.War)
            cost += RouteWarSeconds;
        return cost;
    }

    // Total weighted seconds of the cheapest route, or -1 when none is open.
    public int RouteCost(SectorId from, SectorId target, Banner banner, bool dangerous)
    {
        Span<SectorId> path = stackalloc SectorId[Catalog.SectorCount];
        if (!FindLane(from, target, banner, dangerous, path, out _, out var hops)) return -1;
        var cost = 0;
        var at = from;
        for (var i = 0; i < hops; i++)
        {
            cost += EdgeStepCost(at, path[i], banner);
            at = path[i];
        }
        return cost;
    }
}

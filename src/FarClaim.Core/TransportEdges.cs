namespace FarClaim.Core;

public enum TransportEdgeKind { Lane, Gate }

// Typed transport edges shared by routing, preview and flow history. Only a completed gate
// pair between two owned, intact Freehold ports qualifies; ordinary lanes keep their costs.
public readonly record struct TransportEdge(SectorId From, SectorId To, TransportEdgeKind Kind, int TravelSeconds, int Fuel);

public sealed partial class Campaign
{
    public const int GateTravelSeconds = 3;
    public const int GateHopFuel = 1;

    public bool IsOperationalGateBetween(SectorId a, SectorId b)
    {
        if (a == b || !Valid(a) || !Valid(b) || !Charted(a) || !Charted(b)) return false;
        if (State.Endgame is not { } endgame) return false;
        if (At(a).Port is not { Owner: Banner.Freehold, Integrity: > 0 } || At(b).Port is not { Owner: Banner.Freehold, Integrity: > 0 })
            return false;
        foreach (var project in endgame.Megastructures)
            if (project is { Kind: MegastructureKind.JumpGatePair, Complete: true, LinkedSector: { } linked } &&
                (project.Sector == a && linked == b || project.Sector == b && linked == a))
                return true;
        return false;
    }

    public bool IsGateCrossing(SectorId from, SectorId to, Banner banner) =>
        banner == Banner.Freehold && IsOperationalGateBetween(from, to);

    public IEnumerable<TransportEdge> TransportEdgesFrom(SectorId from, Banner banner)
    {
        if (!Valid(from) || !Charted(from)) yield break;
        foreach (var lane in Network.Lanes)
        {
            var neighbor = lane.A == from ? lane.B : lane.B == from ? lane.A : new SectorId(-1);
            if (neighbor.Value < 0 || !Charted(neighbor)) continue;
            yield return new(from, neighbor, TransportEdgeKind.Lane, RouteHopSeconds, 1);
        }
        if (State.Endgame is not null)
            foreach (var project in State.Endgame.Megastructures)
            {
                if (project is not { Kind: MegastructureKind.JumpGatePair, Complete: true, LinkedSector: { } linked }) continue;
                SectorId? peer = project.Sector == from ? linked : linked == from ? project.Sector : null;
                if (peer is not { } destination || !IsGateCrossing(from, destination, banner)) continue;
                yield return new(from, destination, TransportEdgeKind.Gate, GateTravelSeconds, GateHopFuel);
            }
    }

    private bool HasOperationalGateForRoute()
    {
        if (State.Endgame is not { } endgame) return false;
        foreach (var project in endgame.Megastructures)
            if (project is { Kind: MegastructureKind.JumpGatePair, Complete: true, LinkedSector: { } linked } &&
                IsOperationalGateBetween(project.Sector, linked))
                return true;
        return false;
    }

    public static int GateFlowKey(SectorId a, SectorId b) => -(LaneKey(a, b) + 1);

    public bool IsGateHop(SectorId from, SectorId to)
    {
        if (from == to || !Valid(from) || !Valid(to)) return false;
        return IsOperationalGateBetween(from, to);
    }

    private int EdgeStepCost(SectorId from, SectorId to, Banner banner, ProposedPosture? proposal = null)
    {
        if (IsGateCrossing(from, to, banner))
            return GateTravelSeconds + SectorHazardSeconds(to, banner, proposal);
        return LaneStepCost(from, to, banner, proposal);
    }

    private int SectorHazardSeconds(SectorId to, Banner banner, ProposedPosture? proposal)
    {
        var cost = 0;
        var sector = At(to);
        if (sector.HostileSeconds > 0 && sector.Controller != banner) cost += RouteHostileSeconds;
        if (sector.Controller is { } controller && RelationFor(banner, controller, proposal) == Relation.War ||
            sector.Port is { } port && RelationFor(banner, port.Owner, proposal) == Relation.War)
            cost += RouteWarSeconds;
        return cost;
    }

    private int EdgeTravelSeconds(Ship ship, SectorId from, SectorId to)
    {
        if (IsGateCrossing(from, to, ship.Banner))
            return Math.Max(1, CompanyTransitTime(ship, GateTravelSeconds));
        return LaneTravelSeconds(ship);
    }

    private int PathTravelSeconds(Ship ship, SectorId from, IReadOnlyList<SectorId> path, int offset = 0)
    {
        var total = 0;
        var at = from;
        for (var i = offset; i < path.Count; i++)
        {
            total += EdgeTravelSeconds(ship, at, path[i]);
            at = path[i];
        }
        return total;
    }
}

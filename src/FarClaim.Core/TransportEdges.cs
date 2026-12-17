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
                return PhaseFiveGateRouteBlocker(a, b, Banner.Freehold) is null;
        return false;
    }

    public string? PhaseFiveGateRouteBlocker(SectorId a, SectorId b, Banner banner, Material? cargo = null)
    {
        var gate = State.PhaseFive?.Gates?.Find(g => g.A == a && g.B == b || g.A == b && g.B == a);
        if (gate is null) return null;
        if (gate.Blockade) return "Gate is blockaded.";
        if (gate.Charge <= 0) return "Gate is drained of charge.";
        if (gate.IntegrityA <= 0 || gate.IntegrityB <= 0) return "A gate endpoint is damaged.";
        if (banner != Banner.Freehold &&
            gate.Access?.Any(c => c.Active && c.Partner == banner &&
                (c.Covered is null || cargo is null || c.Covered == cargo)) != true)
            return $"No access contract for {Catalog.Faction(banner).Name} covering {(cargo is { } m ? m.ToString() : "this cargo")}.";
        return null;
    }

    public bool IsGateCrossing(SectorId from, SectorId to, Banner banner)
    {
        if (!IsOperationalGateBetween(from, to)) return false;
        if (banner == Banner.Freehold) return PhaseFiveGateRouteBlocker(from, to, banner) is null;
        var gate = State.PhaseFive?.Gates?.Find(g => g.A == from && g.B == to || g.A == to && g.B == from);
        return gate?.Access?.Any(c => c.Active && c.Partner == banner) == true &&
            PhaseFiveGateRouteBlocker(from, to, banner) is null;
    }

    // Ordinary routed traffic consumes the same single toll, charge and access terms as an explicit booking.
    public bool TryPhaseFiveOrdinaryGateTraffic(Ship ship, SectorId from, SectorId to, out string? blocker)
    {
        blocker = null;
        var gate = State.PhaseFive?.Gates?.Find(g => g.A == from && g.B == to || g.A == to && g.B == from);
        if (gate is null) return true; // gates not yet transitioned to operator costs keep legacy behavior
        Material? cargo = ship.Freight?.Terms.Material ??
            (ship.Cargo.Ore > 0 ? Material.Ore : ship.Cargo.Cells > 0 ? Material.Cells :
             ship.Cargo.Alloy > 0 ? Material.Alloy : ship.Cargo.Ice > 0 ? Material.Ice :
             ship.Cargo.Relics > 0 ? Material.Relics : ship.Cargo.Silica > 0 ? Material.Silica : null);
        blocker = PhaseFiveGateRouteBlocker(from, to, ship.Banner, cargo);
        if (blocker is not null) return false;
        var actor = ship.Banner;
        if (Of(actor).Credits < gate.Toll)
        {
            blocker = $"Gate toll needs {gate.Toll} cr; crossing refused without charge.";
            return false;
        }
        if (gate.Charge < 1)
        {
            blocker = "Gate is drained of charge.";
            return false;
        }
        var partner = gate.Access?.Find(c => c.Active && c.Partner == actor);
        var share = actor == Banner.Freehold ? 0 : (partner?.TollSharePercent ?? 0) * gate.Toll / 100;
        Of(actor).Credits -= gate.Toll;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + gate.Toll - share);
        if (share > 0 && actor != Banner.Freehold)
            Of(actor).Credits = checked(Of(actor).Credits + share);
        gate.Charge -= 1;
        gate.LastSlotTick = State.Tick;
        gate.CumulativeToll += gate.Toll;
        gate.CumulativeTraffic += 1;
        gate.OwnerRevenue += gate.Toll - share;
        gate.ForeignRevenue += share;
        if (actor != Banner.Freehold && partner is not null) partner.Used += 1;
        (gate.History ??= []).Add($"t{State.Tick}: routed crossing {from.Value}-{to.Value} ship {ship.Id.Value} toll {gate.Toll} cr");
        return true;
    }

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

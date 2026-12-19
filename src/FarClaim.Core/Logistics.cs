using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    private const int ShipmentExpirySeconds = 130;
    private const string CrewShortfall = "Crew shortfall · recruit at a yard";
    private readonly List<Ship>[] sectorFleets = Enumerable.Range(0, Catalog.SectorCount).Select(_ => new List<Ship>(24)).ToArray();
    private readonly HashSet<ShipId> priorityPacketShips = [];

    private void UpdateEconomy()
    {
        if (observer is not null)
            Observe("economy", "start", "", "strategic", "", "", $"credits={Credits}", "");
        // Normal creation appends ascending IDs. Restored or fixture registries
        // can differ, so make scarce stock and concurrent siege ties canonical.
        for (var index = 1; index < State.Ships.Count; index++)
        {
            if (State.Ships[index - 1].Id.Value <= State.Ships[index].Id.Value) continue;
            State.Ships.Sort(static (left, right) => left.Id.Value.CompareTo(right.Id.Value));
            break;
        }
        var clock = State.Tick / TicksPerSecond;
        if (State.LatestFreightId != 0)
            foreach (var ship in State.Ships) ExpireFreight(ship);
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not null) OperatePort(sector, clock);
            StepDeposit(sector);
            if (Charted(sector.Id) && clock % 9 == sector.Id.Value % 9 && sector.Rocks.Count < MaximumRocks - (sector.Lift?.Pieces ?? 0)) AddRock(sector, generated: true);
            if (sector.Id != Flagship.Sector && sector.Flotsam.Count != 0)
            {
                foreach (var flotsam in sector.Flotsam)
                {
                    flotsam.TicksLeft -= TicksPerSecond;
                    if (flotsam.TicksLeft <= 0 && flotsam.Units > 0)
                        RecordEconomy(EconomyEntryKind.Destruction, sector.Id, Banner.Freehold,
                            EconomyAccount.Debris, EconomyAccount.Consumed, material: flotsam.Material, units: flotsam.Units);
                }
                if (sector.Flotsam.RemoveAll(static item => item.TicksLeft <= 0) > 0)
                    flotsamGridDirty = true;
            }
        }
        priorityPacketShips.Clear();
        // Ships already queueing for a narrow-lane departure slot run first so
        // longer waits keep their place ahead of new arrivals.
        var shipsList = State.Ships;
        var anyLaneWait = false;
        for (var i = 0; i < shipsList.Count; i++)
            if (shipsList[i].LaneWaitSeconds > 0) { anyLaneWait = true; break; }
        var laneOrder = anyLaneWait
            ? shipsList.OrderBy(static ship => ship.LaneWaitSeconds > 0 ? 0 : 1)
                .ThenByDescending(static ship => ship.LaneWaitSeconds).ThenBy(static ship => ship.Id.Value).ToList()
            : shipsList;
        var anyPriority = false;
        var flagship = State.Flagship;
        foreach (var ship in laneOrder)
        {
            if (ship.Id == flagship || ship.Posting is null || !HasPacketPriority(ship)) continue;
            anyPriority = true;
            priorityPacketShips.Add(ship.Id);
            if (ship.LaneWaitSeconds > 0 && !ship.Status.StartsWith("Departure queue", StringComparison.Ordinal))
            {
                ship.LaneWaitSeconds = 0;
                ship.LaneWaitKey = 0;
            }
            RunOrder(ship, clock);
        }
        foreach (var ship in laneOrder)
            if (ship.Alive && ship.Id != flagship && (!anyPriority || !priorityPacketShips.Contains(ship.Id)))
            {
                if (ship.LaneWaitSeconds > 0 && !ship.Status.StartsWith("Departure queue", StringComparison.Ordinal))
                {
                    ship.LaneWaitSeconds = 0;
                    ship.LaneWaitKey = 0;
                }
                RunOrder(ship, clock);
            }
        AccrueDutyCrewPay();
        AccrueFieldStores();
        foreach (var ships in sectorFleets) ships.Clear();
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.TransitSeconds == 0)
                sectorFleets[ship.Sector.Value].Add(ship);
        foreach (var sector in State.Sectors)
        {
            var fleets = sectorFleets[sector.Id.Value];
            var quiet = fleets.Count == 0 && sector.Port is null && sector.HostileSeconds == 0 &&
                sector.LastBattle == -10000 && sector.Controller is null && sector.ControlSeconds == 0 &&
                sector.Jurisdiction.LastPortOwner is null && sector.Jurisdiction.ControlAccumulator == 0f &&
                sector.Jurisdiction.JammingPressure == 0f;
            if (quiet) continue;
            ResolveConflict(sector, fleets, clock);
            ResolveClaim(sector, clock);
        }
        StepFrontierFounding();
        if (clock % 4 == 0) RunRivals(clock);
        State.Ships.RemoveAll(static ship => !ship.Alive);
        EvaluateVictory();
        if (observer is not null)
            Observe("economy", "end", "", "strategic", "", "", "", $"credits={Credits};ships={State.Ships.Count};tick={State.Tick}");
    }

    private ActionResult OrderShip(ShipId id, Order order, bool temporary = false)
    {
        if (!Valid(order.Source) || !Valid(order.Destination) || !Enum.IsDefined(order.Duty) ||
            !Enum.IsDefined(order.Material) || Find(id) is not { Banner: Banner.Freehold, Alive: true } ship ||
            id == State.Flagship)
            return ActionResult.Reject("Select a crew ship and valid route endpoints.");
        if (!order.Autonomy.ValidFor(order) ||
            order.Autonomy.Mode == OrderMode.DeliverOnce && order.Autonomy.Tons > ship.Capacity)
            return ActionResult.Reject("Set an autonomy mode and quantity this hull can carry.");
        if (order.Autonomy.Mode == OrderMode.SellAboveReserve && At(order.Source).Port?.Owner != ship.Banner)
            return ActionResult.Reject("Sell above reserve needs an owned origin depot.");
        if (order.Duty != Duty.Standby && ship.Crew < ship.RequiredCrew)
            return ActionResult.Reject($"{ship.Name} needs {ship.RequiredCrew - ship.Crew} more crew.");
        if (ship.Withdrawal is not null)
            return ActionResult.Reject("Finish the withdrawal and resume crew duty before reassigning it.");
        if (ship.Posting is not null)
            return ActionResult.Reject("Finish the regional posting before reassigning its retained order.");
        if (order.Duty == Duty.Haul && order.Source == order.Destination)
            return ActionResult.Reject("Haul orders need different endpoints.");
        if (order.StockTarget is < 0 or > 250 || order.StockTarget > 0 && order.Duty != Duty.Haul)
            return ActionResult.Reject("Set a haul stock target from 1 to 250 t, or choose bulk freight.");
        if (order.Duty == Duty.Found)
            return ActionResult.Reject("Deploy a frontier station from the flagship's construction hold.");
        if (RefineRouteBlocker(ship.Banner, order) is { } refineBlocker)
            return ActionResult.Reject(refineBlocker);
        if (order.Ward is { } ward && (order.Duty != Duty.Escort || !CanEscort(ship) || !CanWard(ship, Find(ward))))
            return ActionResult.Reject("Name a living Freehold freighter or flagship for a crewed armed escort.");
        if (ship.Order == order) return ActionResult.Reject("That standing order is already active.");
        // A one-off delivery or an explicitly temporary assignment suspends the
        // existing standing order instead of replacing it. It is restored once
        // the temporary assignment settles.
        var suspendedOverride = order.Duty != Duty.Standby &&
            (temporary || order.Autonomy.Mode == OrderMode.DeliverOnce);
        var previousOrder = ship.Order;
        if (suspendedOverride && previousOrder.Duty != Duty.Standby && previousOrder != order)
            ship.SuspendedOrder ??= previousOrder;
        else if (!suspendedOverride)
            ship.SuspendedOrder = null;
        if (ship.Freight is { } job) ReleaseFreight(ship, job, FreightOutcome.Cancelled);
        if (ship.Shipment is not null)
        {
            ship.Shipment = null;
            ship.Status = "Reassigned. Cargo retained for delivery.";
        }
        // Older saves may already have a watch. Remember it before a
        // reassignment so the guide never asks the player to undo that order.
        if (order.Duty is Duty.Patrol or Duty.Escort || previousOrder.Duty is Duty.Patrol or Duty.Escort)
            State.Progress.WatchPosted = true;
        SetStandingOrder(ship, order);
        ship.CrewUnpaid = false;
        ship.ProspectingSector = null;
        ship.OutboundWatch = false;
        ship.WatchSeconds = 0;
        if (ship.TransitSeconds == 0) ship.Voyage = Voyage.Departing;
        var notice = ship.SuspendedOrder is { } suspended
            ? $" Standing {suspended.Duty.ToString().ToLowerInvariant()} order suspended until this assignment settles."
            : string.Empty;
        return ActionResult.Accept($"{ship.Name} / {order.Duty}: {Catalog.Sector(order.Source).Name} → {Catalog.Sector(order.Destination).Name}.{notice}");
    }

    private static void SetStandingOrder(Ship ship, Order order)
    {
        if (ship.Order == order) return;
        ship.Order = order;
        ship.CrewUnpaid = false;
        ship.UnpaidOrder = null;
        ship.Assault = null;
    }

    public bool FindLane(SectorId from, SectorId target, Banner banner, bool dangerous, out SectorId first, out int hops) =>
        FindLane(from, target, banner, dangerous, Span<SectorId>.Empty, out first, out hops);

    private bool FindLane(SectorId from, SectorId target, Banner banner, bool dangerous,
        Span<SectorId> path, out SectorId first, out int hops, ProposedPosture? proposal = null,
        bool coveredDeparture = false)
    {
        first = from;
        hops = 0;
        if (!Charted(from) || !Charted(target)) return false;
        if (from == target) return true;
        // Dijkstra over weighted lane seconds (see WeightedRoutes.cs), guided by
        // the fewest remaining hops at the cheapest hop cost, which never
        // overestimates. Each step settles the open sector with the lowest
        // estimate, lower sector id first on ties.
        Span<int> previous = stackalloc int[Catalog.SectorCount];
        Span<int> cost = stackalloc int[Catalog.SectorCount];
        Span<int> estimate = stackalloc int[Catalog.SectorCount];
        Span<bool> settled = stackalloc bool[Catalog.SectorCount];
        Span<int> heapVertex = stackalloc int[Catalog.SectorCount * 4];
        Span<int> heapKey = stackalloc int[Catalog.SectorCount * 4];
        previous.Fill(-1);
        cost.Fill(int.MaxValue);
        previous[from.Value] = from.Value;
        cost[from.Value] = 0;
        var hasGate = HasOperationalGateForRoute();
        for (var i = 0; i < Catalog.SectorCount; i++)
            estimate[i] = hasGate ? 0 : Math.Max(0, Network.HopDistance(new(i), target)) * RouteHopSeconds;
        var heapCount = 0;
        heapVertex[heapCount] = from.Value;
        heapKey[heapCount] = estimate[from.Value];
        heapCount++;
        while (heapCount > 0)
        {
            var at = heapVertex[0];
            var atKey = heapKey[0];
            heapCount--;
            if (heapCount > 0)
            {
                var v = heapVertex[heapCount];
                var k = heapKey[heapCount];
                var pos = 0;
                while (true)
                {
                    var child = pos * 2 + 1;
                    if (child >= heapCount) break;
                    if (child + 1 < heapCount &&
                        (heapKey[child + 1] < heapKey[child] ||
                         heapKey[child + 1] == heapKey[child] && heapVertex[child + 1] < heapVertex[child]))
                        child++;
                    if (k < heapKey[child] || k == heapKey[child] && v < heapVertex[child]) break;
                    heapVertex[pos] = heapVertex[child];
                    heapKey[pos] = heapKey[child];
                    pos = child;
                }
                heapVertex[pos] = v;
                heapKey[pos] = k;
            }
            if (settled[at]) continue;
            if (atKey != cost[at] + estimate[at]) continue;
            if (at == target.Value) break;
            settled[at] = true;
            var current = new SectorId(at);
            var ordered = Network.OrderedNeighbors(current);
            for (var ni = 0; ni < ordered.Length; ni++)
            {
                var neighbor = ordered[ni];
                if (!Charted(neighbor) || settled[neighbor.Value]) continue;
                var sector = At(neighbor);
                if (!dangerous && !(coveredDeparture && current == from) && (sector.Controller is { } controller && RelationFor(banner, controller, proposal) == Relation.War ||
                    sector.Port is { } port && RelationFor(banner, port.Owner, proposal) == Relation.War ||
                    sector.HostileSeconds > 0 && sector.Controller != banner) && !Screened(banner, neighbor)) continue;
                var step = cost[at] + LaneStepCost(current, neighbor, banner, proposal);
                if (step >= cost[neighbor.Value]) continue;
                cost[neighbor.Value] = step;
                previous[neighbor.Value] = at;
                if (heapCount == heapVertex.Length) continue;
                var key = step + estimate[neighbor.Value];
                var pos = heapCount++;
                while (pos > 0)
                {
                    var parent = (pos - 1) >> 1;
                    if (heapKey[parent] < key || heapKey[parent] == key && heapVertex[parent] < neighbor.Value) break;
                    heapVertex[pos] = heapVertex[parent];
                    heapKey[pos] = heapKey[parent];
                    pos = parent;
                }
                heapVertex[pos] = neighbor.Value;
                heapKey[pos] = key;
            }
            if (State.Endgame is not null)
            {
                foreach (var project in State.Endgame.Megastructures)
                {
                    if (project is not { Kind: MegastructureKind.JumpGatePair, Complete: true, LinkedSector: { } linked }) continue;
                    SectorId? peer = project.Sector == current ? linked : linked == current ? project.Sector : null;
                    if (peer is not { } destination || !IsGateCrossing(current, destination, banner)) continue;
                    if (!Charted(destination) || settled[destination.Value]) continue;
                    var sector = At(destination);
                    if (!dangerous && !(coveredDeparture && current == from) && (sector.Controller is { } controller && RelationFor(banner, controller, proposal) == Relation.War ||
                        sector.Port is { } port && RelationFor(banner, port.Owner, proposal) == Relation.War ||
                        sector.HostileSeconds > 0 && sector.Controller != banner) && !Screened(banner, destination)) continue;
                    var step = cost[at] + GateTravelSeconds + SectorHazardSeconds(destination, banner, proposal);
                    if (step >= cost[destination.Value]) continue;
                    cost[destination.Value] = step;
                    previous[destination.Value] = at;
                    if (heapCount == heapVertex.Length) continue;
                    var key = step + estimate[destination.Value];
                    var pos = heapCount++;
                    while (pos > 0)
                    {
                        var parent = (pos - 1) >> 1;
                        if (heapKey[parent] < key || heapKey[parent] == key && heapVertex[parent] < destination.Value) break;
                        heapVertex[pos] = heapVertex[parent];
                        heapKey[pos] = heapKey[parent];
                        pos = parent;
                    }
                    heapVertex[pos] = destination.Value;
                    heapKey[pos] = key;
                }
            }
        }
        if (previous[target.Value] < 0) return false;
        var back = target;
        while (back != from)
        {
            if (!path.IsEmpty) path[hops] = back;
            hops++;
            first = back;
            back = new(previous[back.Value]);
        }
        if (!path.IsEmpty) path[..hops].Reverse();
        return true;
    }

    private bool Screened(Banner banner, SectorId sector)
    {
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Banner == banner && ship.TransitSeconds == 0 && ship.Sector == sector && ship.Withdrawal is null &&
                ship.Order is { Duty: Duty.Escort, Ward: null } && ship.Order.Source != ship.Order.Destination)
                return true;
        return false;
    }

    private ActionResult SupplyCrewShip(ShipId id)
    {
        var pilot = Flagship;
        if (Find(id) is not { Banner: Banner.Freehold, Alive: true } ship || id == pilot.Id ||
            ship.TransitSeconds != 0 || ship.Sector != pilot.Sector)
            return ActionResult.Reject("Reach the stranded Freehold ship in the same sector.");
        var coBerth = pilot.Docked && Local.Port is { Owner: Banner.Freehold } && ship.Position.LengthSquared() < 410 * 410;
        if (!coBerth && Vector2.DistanceSquared(pilot.Position, ship.Position) > 310 * 310)
            return ActionResult.Reject("Close within 310 u to transfer a fuel cell.");
        if (UncommittedCargo(pilot, Material.Cells) == 0 || ship.Fuel > 12)
            return ActionResult.Reject("The hold needs a cell and the target needs tank space.");
        pilot.Cargo = pilot.Cargo.Add(Material.Cells, -1);
        TrackProofDischarge(pilot, pilot.Sector, Material.Cells, 1, intoDepot: false);
        ship.Fuel += 12;
        return ActionResult.Accept($"Transferred one flux cell to {ship.Name} / 12 lane hops.");
    }

    private bool Move(Ship ship, SectorId destination, bool dangerous = false, bool coveredDeparture = false)
    {
        if (ship.Sector == destination) return true;
        if (!FindLane(ship.Sector, destination, ship.Banner, dangerous, Span<SectorId>.Empty, out var hop, out _,
            coveredDeparture: coveredDeparture))
        {
            WaitForBookedRoute(ship, "No safe lane · escort or reroute");
            return false;
        }
        if (ship.Fuel == 0)
        {
            WaitForBookedRoute(ship, "Out of fuel · deliver a flux cell");
            return false;
        }
        var gate = IsGateCrossing(ship.Sector, hop, ship.Banner);
        if (gate && !TryPhaseFiveOrdinaryGateTraffic(ship, ship.Sector, hop, out var gateBlocker))
        {
            WaitForBookedRoute(ship, gateBlocker ?? "Gate crossing refused · no toll charged");
            return false;
        }
        var duty = !gate && ship.Banner == Banner.Freehold && ship.Payload > 0 ? MeridianTransitDuty(ship.Sector, hop) : 0;
        if (duty > Credits)
        {
            WaitForBookedRoute(ship, $"Meridian customs · need {duty} cr, screen or reroute the lane");
            return false;
        }
        if (ship.Id != State.Flagship && !TryReserveLaneSlot(ship, ship.Sector, hop, State.Tick / TicksPerSecond))
        {
            WaitForBookedRoute(ship, DescribeLaneQueue(ship));
            return false;
        }
        CollectMeridianTransitDuty(duty, ship.Sector);
        ship.Fuel--;
        if (ship.Shipment is { RecordSoloRun: true } shipment)
            ship.Shipment = shipment with { FuelHops = shipment.FuelHops + 1 };
        ship.Next = hop;
        var laneSeconds = LaneTravelSeconds(ship);
        var limping = ship.Withdrawal is not null && IsLoadedConvoy(ship) && ship.HitPoints < .9f * ship.MaximumHull;
        var crossingSeconds = gate ? Math.Max(1, CompanyTransitTime(ship, GateTravelSeconds)) : limping ? laneSeconds + (laneSeconds + 1) / 2 : laneSeconds;
        ship.TransitSeconds = crossingSeconds;
        ship.Voyage = Voyage.InLane;
        ship.Status = $"{(gate ? "Gate transit" : limping ? "Limping" : "In lane")} to {Catalog.Sector(hop).Name}" + (duty > 0 ? $" · {duty} cr Meridian dues" : "");
        return false;
    }

    private int LaneTravelSeconds(Ship ship) =>
        CompanyTransitTime(ship, Math.Clamp(9 - (int)(Catalog.Part(ship.Fit.Drive).Rating * ship.Fit.Tune.Thrust()) / 65 +
            ship.Cargo.Total / 29, 4, 10));

    private static void Wait(Ship ship, string status)
    {
        ship.Voyage = Voyage.Waiting;
        ship.Status = status;
    }

    private void RunOrder(Ship ship, long clock)
    {
        if (ship.TransitSeconds > 0)
        {
            if (--ship.TransitSeconds != 0) return;
            var from = ship.Sector;
            ship.Sector = ship.Next;
            ship.Position = Gate(ship.Sector, from) * 0.9f;
            ship.ActiveTicks = 0;
            ship.Velocity = default;
            WitnessBorderArrival(ship, from);
        }
        if (ship.Fuel <= RefuelAt(ship) && At(ship.Sector).Port is { } fuelPort && Accessible(ship.Banner, ship.Sector) &&
            (fuelPort.Owner == ship.Banner ? fuelPort.Stock.Cells : fuelPort.MarketStock.Cells) > 0)
        {
            if (fuelPort.Owner == ship.Banner)
            {
                fuelPort.Stock = fuelPort.Stock.Add(Material.Cells, -1);
                RecordStockFlow(fuelPort, Material.Cells, StockPool.Depot, -1);
                ship.Fuel = Math.Min(24, ship.Fuel + FuelHopsPerCell(ship, ship.Sector));
            }
            else if (ExchangeAt(ship, ship.Sector, Material.Cells, 1).Ok)
            {
                ship.Cargo = ship.Cargo.Add(Material.Cells, -1);
                ship.Fuel += 12;
            }
        }
        if (ship.Crew < ship.RequiredCrew)
        {
            Wait(ship, CrewShortfall);
            return;
        }
        if (ship.Withdrawal is { } withdrawal)
        {
            RunWithdrawal(ship, withdrawal);
            return;
        }
        if (ship.Posting is { } posting)
        {
            RunPosting(ship, posting, clock);
            return;
        }
        if (ship.Freight is { } freight)
        {
            RunFreight(ship, freight);
            return;
        }
        if (ship.Shipment is { } shipment)
        {
            Carry(ship, shipment, clock);
            return;
        }
        if (SuspendedCaptainDuty(ship) is { } certificate)
        {
            Wait(ship, $"Standing order waits for {certificate} certification");
            return;
        }
        if (ship.Order.Duty == Duty.Mine && ship.Cargo.Total > 0 && ContinueReturningKit(ship, clock)) return;
        switch (ship.Order.Duty)
        {
            case Duty.Standby:
                ship.Voyage = Voyage.Idle;
                ship.Status = ship.CrewUnpaid ? "Crew unpaid · standing down at berth" :
                    ship.LastOneOffDelivery is { } completed ? $"Delivered once · {completed.Units} t {MaterialName(completed.Material)}" :
                    ship.Cargo.Total == 0 ? "Standing by" : $"Standing by with {ship.Cargo.Total} t";
                break;
            case Duty.Mine:
                MineOrder(ship, clock);
                break;
            case Duty.Haul:
                HaulOrder(ship, clock);
                break;
            case Duty.Found:
                FoundOrder(ship, clock);
                break;
            case Duty.Salvage:
                SalvageOrder(ship);
                break;
            case Duty.Patrol:
            case Duty.Escort:
                if (ship.Order.Ward is { } ward) RunNamedEscort(ship, ward);
                else RunWatch(ship);
                break;
            default:
                if (!Move(ship, ship.Order.Source, true)) break;
                ship.Voyage = Voyage.Working;
                ship.Status = ship.Order.Duty == Duty.Assault ? "Prosecuting orbital claim" : "Holding the lane";
                break;
        }
    }

    private readonly string?[] patrolStatusCache = new string?[Catalog.SectorCount];
    private readonly string?[] escortStatusCache = new string?[Catalog.SectorCount];

    private void RunWatch(Ship ship)
    {
        var destination = ship.OutboundWatch ? ship.Order.Destination : ship.Order.Source;
        if (!Move(ship, destination, true)) return;
        ship.Voyage = Voyage.Working;
        var hunted = HuntStatus(ship, destination);
        if (hunted is not null) ship.Status = hunted;
        else
        {
            var cache = ship.Order.Duty == Duty.Escort ? escortStatusCache : patrolStatusCache;
            var label = cache[destination.Value] ??= ship.Order.Duty == Duty.Escort
                ? $"Screening traffic at {Catalog.Sector(destination).Name}"
                : $"On patrol at {Catalog.Sector(destination).Name}";
            if (ship.Status != label) ship.Status = label;
        }
        if (ship.Order.Source == ship.Order.Destination) return;
        if (++ship.WatchSeconds < 12) return;
        ship.WatchSeconds = 0;
        ship.OutboundWatch = !ship.OutboundWatch;
    }

    private void MineOrder(Ship ship, long clock)
    {
        var waitWhenFull = ship.Order.Autonomy.Mode == OrderMode.MineUntilFull;
        if (waitWhenFull && ship.Cargo.Total >= ship.Capacity)
        {
            Wait(ship, $"Hold full · waiting at {Catalog.Sector(ship.Sector).Name} for new orders");
            return;
        }
        if (!waitWhenFull && (ship.Cargo.Total >= DispatchAt(ship) ||
            ship.Sector == ship.Order.Destination && ship.Cargo.Total > 0 && ship.Voyage == Voyage.Delivering))
        {
            DepositMine(ship, clock);
            return;
        }
        var source = ship.ProspectingSector ?? ship.Order.Source;
        var rock = MiningTarget(source, ship);
        var accessible = MiningGroundAccessible(ship, source);
        var sampling = false;
        if (!waitWhenFull && (rock is null || !accessible) && ship.Order.ProspectNearby && ship.Fit.Scanner == Module.SurveyArray &&
            PostedSurveyAt(ship.Order.Destination) is { } bulletin && bulletin.Trace == ship.Order.Material &&
            MiningGroundAccessible(ship, bulletin.Site) && FindLane(ship.Sector, bulletin.Site, ship.Banner, false, out _, out var approach) &&
            FindLane(bulletin.Site, ship.Order.Destination, ship.Banner, false, out _, out var returnLeg) && approach + returnLeg <= ship.Fuel)
        {
            source = bulletin.Site;
            rock = At(source).Rocks.Find(item => item.Id == bulletin.Seam && item.Scanned && item.TraceRemaining > 0);
            sampling = rock is not null;
            accessible = true;
        }
        if ((rock is null || !accessible) && ship.Order.ProspectNearby)
        {
            if (!waitWhenFull && ship.Cargo.Total != 0)
            {
                DepositMine(ship, clock);
                return;
            }

            var alternative = FindProspectingBelt(ship);
            if (alternative is { } belt)
            {
                ship.ProspectingSector = belt;
                source = belt;
                accessible = true;
                rock = MiningTarget(belt, ship);
            }
        }
        if (!accessible)
        {
            Wait(ship, "No safe mining lane · escort or reroute");
            return;
        }
        if (!Move(ship, source)) return;
        var sector = At(source);
        if (rock is null)
        {
            if (!waitWhenFull && ship.Cargo.Total != 0) DepositMine(ship, clock);
            else Wait(ship, ship.Order.ProspectNearby
                ? $"No reachable {MaterialName(ship.Order.Material)} seams"
                : $"No {MaterialName(ship.Order.Material)} seam · set a new belt or enable prospecting");
            return;
        }
        var amount = sampling ? 1 : Math.Min(Math.Min(rock.Units, ship.Capacity - ship.Cargo.Total),
            CompanyCrewCut(ship));
        var material = sampling ? ship.Order.Material : rock.Material;
        // Topping up a hold the depot only partly took continues the paid trip.
        if (ship.Cargo.Total == 0) ship.TripWagesPaid = false;
        ship.Cargo = ship.Cargo.Add(material, amount);
        if (sampling) rock.TraceRemaining--;
        Extract(sector, rock, amount, ship.Position);
        ship.Voyage = Voyage.Working;
        ship.Status = $"{(sampling ? "Sampling" : "Cutting")} {MaterialName(material)} · {ship.Cargo.Total}/{ship.Capacity} t";
    }

    private Rock? MiningTarget(SectorId at, Ship ship)
    {
        if (ship.Order.Pick == MiningPick.Bulk) return BulkMiningTarget(at, ship);
        Rock? richest = null;
        foreach (var rock in At(at).Rocks)
        {
            if (rock.Material != ship.Order.Material) continue;
            if (rock.Priority && ship.Banner == Banner.Freehold) return rock;
            if (richest is null || rock.Grade > richest.Grade) richest = rock;
        }
        return richest;
    }

    private bool MiningGroundAccessible(Ship ship, SectorId at)
    {
        var sector = At(at);
        return (sector.Port is null || !Hostile(ship.Banner, sector.Port.Owner)) &&
            (sector.Controller is null || !Hostile(ship.Banner, sector.Controller.Value)) &&
            FindLane(ship.Sector, at, ship.Banner, false, out _, out _);
    }

    private SectorId? FindProspectingBelt(Ship ship)
    {
        SectorId? choice = null;
        var bestScore = int.MinValue;
        foreach (var sector in State.Sectors)
        {
            var returnHops = 0;
            if (!MiningGroundAccessible(ship, sector.Id) ||
                !FindLane(ship.Order.Source, sector.Id, ship.Banner, false, out _, out var searchHops) || searchHops > ship.Fit.CargoGear.SearchHops(ship.Deliveries) ||
                !FindLane(ship.Sector, sector.Id, ship.Banner, false, out _, out var outward) ||
                ship.Order.Autonomy.Mode != OrderMode.MineUntilFull &&
                    !FindLane(sector.Id, ship.Order.Destination, ship.Banner, false, out _, out returnHops) ||
                outward + returnHops > ship.Fuel)
                continue;
            var fuelExpense = outward + returnHops;
            var units = 0;
            foreach (var rock in sector.Rocks)
                if (rock.Material == ship.Order.Material)
                    units += rock.Units;
            if (units == 0) continue;
            var score = Math.Min(units, ship.Capacity) - fuelExpense * 7 - searchHops * 5;
            if (score <= bestScore) continue;
            choice = sector.Id;
            bestScore = score;
        }
        return choice;
    }

    private void DepositMine(Ship ship, long clock)
    {
        ship.Voyage = Voyage.Delivering;
        var to = ship.Order.Destination;
        if (At(to).Port is not { } port || !Accessible(ship.Banner, to))
        {
            Wait(ship, "Delivery port inaccessible");
            return;
        }
        Material? blockedCargo = null;
        foreach (var material in Catalog.Materials)
        {
            if (ship.Cargo[material] == 0) continue;
            blockedCargo ??= material;
            var amount = Math.Min(ship.Cargo[material], Receiving(ship, to, material, port));
            if (amount == 0) continue;
            if (Book(ship, ship.Sector, to, material, amount, 0, clock))
            {
                Carry(ship, ship.Shipment!, clock);
                return;
            }
        }
        Wait(ship, blockedCargo is { } cargo ? DeliveryBlocker(ship, to, cargo, port) : "Hold is empty");
    }

    private void HaulOrder(Ship ship, long clock)
    {
        if (ship.Order.Refine)
        {
            RefineOrder(ship, clock);
            return;
        }
        var from = ship.Order.Source;
        var exact = ship.Order.Autonomy.Mode == OrderMode.DeliverOnce ? ship.Order.Autonomy.Tons : 0;
        var to = ship.Order.Destination;
        var material = ship.Order.Material;
        if (At(from).Port is not { } source || At(to).Port is not { } target ||
            !Accessible(ship.Banner, from) || !Accessible(ship.Banner, to))
        {
            Wait(ship, "Route needs two accessible ports");
            return;
        }
        if (ship.Order.Autonomy.Mode == OrderMode.SellAboveReserve && source.Owner != ship.Banner)
        {
            Wait(ship, "Origin reserve requires a Freehold depot");
            return;
        }
        if (!FindLane(from, to, ship.Banner, false, out _, out _))
        {
            Wait(ship, "No safe lane · escort or reroute");
            return;
        }
        var aboard = ship.Cargo[material];
        if (aboard > 0 && aboard >= exact)
        {
            var intake = Receiving(ship, to, material, target);
            var cargo = exact > 0 ? exact : Math.Min(aboard, intake);
            if (cargo <= intake && Book(ship, ship.Sector, to, material, cargo, 0, clock))
                Carry(ship, ship.Shipment!, clock);
            else Wait(ship, exact > intake ? $"Deliver once needs {exact} t intake · {intake} t available" :
                DeliveryBlocker(ship, to, material, target));
            return;
        }
        var remaining = Receiving(ship, to, material, target);
        var loadMinimum = Math.Max(1, Math.Min(9, ship.Order.StockTarget / 3));
        if (ship.Order.StockTarget > 0 && remaining < loadMinimum)
        {
            var sellsToMarket = target.Owner != ship.Banner || ship.Order.SettleAtExchange;
            var gap = StockGap(ship, Inventory(to, material), sellsToMarket);
            var status = gap < loadMinimum
                ? $"Holding {Catalog.Sector(to).Name} stock target · {ship.Order.StockTarget} t"
                : $"Destination accepts {remaining} t · needs {loadMinimum} t to load";
            Wait(ship, status);
            return;
        }
        if (!Move(ship, from)) return;
        var sourceLoad = source.Owner == ship.Banner ? source.Stock : source.MarketStock;
        var stockFloor = HaulSourceFloor(ship.Banner, source, ship.Order);
        var holdRoom = ship.Capacity - ship.Cargo.Total;
        var originStock = sourceLoad[material];
        var sourceAvailable = Math.Max(0, originStock - stockFloor);
        var amount = exact > 0 ? exact - aboard : Math.Min(Math.Min(holdRoom, sourceAvailable), remaining);
        if (exact > 0 && (amount > holdRoom || amount > sourceAvailable || exact > remaining))
        {
            Wait(ship, $"Deliver once needs {exact} t · {aboard} aboard / {sourceAvailable} at origin / {remaining} intake");
            return;
        }
        if (amount == 0)
        {
            var status = holdRoom == 0 ? $"Hold full · {ship.Cargo.Total}/{ship.Capacity} t" :
                originStock <= stockFloor ? $"Origin stock {originStock} t · reserve {stockFloor} t" :
                DeliveryBlocker(ship, to, material, target);
            Wait(ship, status);
            return;
        }
        var buyCost = 0;
        while (amount > 0)
        {
            var settleUnits = exact > 0 ? exact : amount;
            buyCost = source.Owner == ship.Banner ? 0 : MarketCost(from, source, material, amount, true, ship.Banner);
            var payout = target.Owner == ship.Banner && !ship.Order.SettleAtExchange ? 0 : MarketCost(to, target, material, settleUnits, false, ship.Banner);
            if (Of(ship.Banner).Credits >= buyCost && payout <= FreeFunds(to) && (buyCost == 0 || payout > buyCost || target.Owner == ship.Banner))
                break;
            amount = exact > 0 ? 0 : amount - 1;
        }
        if (amount == 0)
        {
            Wait(ship, "Quote has no workable margin or funds");
            return;
        }
        if (!Book(ship, from, to, material, exact > 0 ? exact : amount, buyCost, clock))
        {
            Wait(ship, "Destination cannot reserve space or funds");
            return;
        }
        if (source.Owner == ship.Banner)
        {
            source.Stock = source.Stock.Add(material, -amount);
            RecordStockFlow(source, material, StockPool.Depot, -amount);
            ship.Cargo = ship.Cargo.Add(material, amount);
            TrackProofPickup(ship, from, material, amount);
        }
        else if (!ExchangeAt(ship, from, material, amount).Ok)
        {
            ship.Shipment = null;
            Wait(ship, "Origin will not release cargo");
            return;
        }
        ship.TripWagesPaid = false;
        Carry(ship, ship.Shipment!, clock);
    }

    private string DeliveryBlocker(Ship ship, SectorId at, Material material, Port receiver)
    {
        var sells = receiver.Owner != ship.Banner || ship.Order.SettleAtExchange;
        var stock = Inventory(at, material);
        if (StockGap(ship, stock, sells) == 0)
            return "Destination stock target met · raise it or change ports";
        if (sells)
        {
            if (!receiver.Has(Facility.Exchange)) return "No exchange at destination · choose another port";
            if (MarketIntake(at, material) == 0) return "Exchange intake full · buyer accepts 0 t";
            return "Exchange cannot fund this load · choose another buyer";
        }

        var remedy = receiver.Has(Facility.Depot) ? "withdraw stock or reroute" : "add a depot or reroute";
        return AvailableCapacity(at, false) == 0
            ? $"Depot has no free space · {remedy}"
            : $"{MaterialName(material)} depot limit · {remedy}";
    }

    private int Receiving(Ship ship, SectorId at, Material material, Port receiver) => Receiving(ship, ship.Order, at, material, receiver);

    private int Receiving(Ship ship, Order order, SectorId at, Material material, Port receiver)
    {
        var market = receiver.Owner != ship.Banner || order.SettleAtExchange;
        var inventory = Inventory(at, material);
        var target = StockGap(order, inventory, market);
        if (market) return Math.Min(MarketIntake(at, material), target);
        var committed = inventory.Private + inventory.PrivateInbound;
        var room = AvailableCapacity(at, false);
        var cap = 76 + receiver.Level * 18 + (receiver.Has(Facility.Depot) ? 88 : 0);
        return Math.Min(target, Math.Min(room, Math.Max(0, cap - committed)));
    }

    private static int StockGap(Ship ship, StockPosition inventory, bool market) => StockGap(ship.Order, inventory, market);

    private static int StockGap(Order order, StockPosition inventory, bool market)
    {
        if (order.Duty != Duty.Haul || order.StockTarget == 0) return int.MaxValue;
        var committed = market ? inventory.OnHand + inventory.PublicInbound : inventory.Private + inventory.PrivateInbound;
        return Math.Max(0, order.StockTarget - committed);
    }

    private bool Book(Ship ship, SectorId from, SectorId to, Material material, int amount, int buyCost, long clock)
    {
        if (amount <= 0 || At(to).Port is not { } receiver || amount > Receiving(ship, to, material, receiver) ||
            Hostile(ship.Banner, receiver.Owner)) return false;
        var sale = receiver.Owner != ship.Banner || ship.Order.SettleAtExchange;
        var payout = sale ? MarketCost(to, receiver, material, amount, false, ship.Banner) : 0;
        if (sale && (!receiver.Has(Facility.Exchange) || payout > FreeFunds(to))) return false;
        ship.Shipment = new Shipment(from, to, receiver.Owner, material, amount, buyCost, payout, clock, sale)
        {
            RecordSoloRun = WantsSoloRunReceipt(ship)
        };
        return true;
    }

    private void Carry(Ship ship, Shipment shipment, long clock)
    {
        var target = At(shipment.Destination).Port;
        if (target is null || target.Owner != shipment.Receiver || Hostile(ship.Banner, shipment.Receiver) ||
            clock - shipment.BookedAt > ShipmentExpirySeconds)
        {
            ship.Shipment = null;
            Wait(ship, "Reservation released · cargo remains aboard");
            return;
        }
        if (!Move(ship, shipment.Destination)) return;
        var room = shipment.Sale ? target.MarketCapacity - target.MarketStock.Total : target.WarehouseCapacity - target.Stock.Total;
        if (room < shipment.Units || target.Funds < shipment.Payout ||
            ship.Cargo[shipment.Material] < shipment.Units)
        {
            ship.Shipment = null;
            Wait(ship, "Delivery conditions changed · cargo remains aboard");
            return;
        }
        ship.Shipment = null;
        RecordLaneFreight(shipment.Origin, shipment.Destination, shipment.Units, ship.Banner);
        ship.Cargo = ship.Cargo.Add(shipment.Material, -shipment.Units);
        if (shipment.Sale)
        {
            target.MarketStock = target.MarketStock.Add(shipment.Material, shipment.Units);
            PulseFlow(shipment.Destination, shipment.Material, -shipment.Units / MarketDepth(target, TargetStock(target, shipment.Material)));
            RecordBilateralTrade(ship.Banner, shipment.Receiver, shipment.Payout);
        }
        else
            target.Stock = target.Stock.Add(shipment.Material, shipment.Units);
        TrackProofDischarge(ship, shipment.Destination, shipment.Material, shipment.Units, intoDepot: !shipment.Sale);
        RecordStockFlow(target, shipment.Material, shipment.Sale ? StockPool.Exchange : StockPool.Depot, shipment.Units);
        target.Funds -= shipment.Payout;
        target.MarketVolume += shipment.Payout == 0 ? 0 : shipment.Units;
        Of(ship.Banner).Credits += shipment.Payout;
        RecordEconomy(EconomyEntryKind.SpotTrade, shipment.Destination, ship.Banner, EconomyAccount.Exchange,
            EconomyAccount.Faction, shipment.Payout, ship: ship.Id);
        RecordEconomy(shipment.Sale ? EconomyEntryKind.SpotTrade : EconomyEntryKind.DepotTransfer,
            shipment.Destination, ship.Banner, EconomyAccount.Vessel,
            shipment.Sale ? EconomyAccount.Exchange : EconomyAccount.Depot,
            material: shipment.Material, units: shipment.Units, ship: ship.Id);
        RecordFirstAutonomousDelivery(ship, shipment.Destination);
        RecordSoloRunShipment(ship, shipment, clock);
        RecordCharterSquadronDelivery(ship, shipment.Units);
        Of(ship.Banner).Shipped += shipment.Units;
        ship.Deliveries++;
        EmitFact(SettlementFactKind.FreightDelivered, $"delivery:{ship.Id.Value}",
            $"carry:{ship.Id.Value}:{ship.Deliveries}", actor: ship.Id.Value.ToString(),
            receiver: shipment.Destination.Value.ToString(), beneficiary: ship.Banner,
            quantity: shipment.Units, cost: shipment.Payout, ship: ship.Id, origin: shipment.Origin,
            destination: shipment.Destination, material: shipment.Material,
            detail: $"sale={shipment.Sale};buy={shipment.BuyCost};duty={ship.Order.Duty}");
        var haulDuty = ship.Order.Duty == Duty.Haul;
        if (ship.Order.Duty == Duty.Mine && ship.Cargo.Total == 0) ship.ProspectingSector = null;
        ship.TonsDelivered += shipment.Units;
        var margin = shipment.Payout - shipment.BuyCost;
        ship.LifetimeMargin += margin;
        RecordRouteDelivery(ship, shipment.Origin, shipment.Destination, shipment.Units, margin);
        if (ship.Banner == Banner.Freehold)
        {
            State.Progress.Delivered += shipment.Units;
            CreditCaptainDelivery(ship, ship.Order.Duty, shipment.Destination, shipment.Units);
            CreditOfficerTask(ship, TaskForDuty(ship.Order.Duty),
                $"delivery:{ship.Id.Value}:{ship.Deliveries}:{shipment.Origin.Value}:{shipment.Destination.Value}",
                shipment.Units, $"Delivered {shipment.Units} t {MaterialName(shipment.Material)} to {Catalog.Sector(shipment.Destination).Name}");
            AwardOperationalData(Math.Clamp(shipment.Units / 8, 1, 8));
            if (haulDuty) State.Progress.HaulDeliveries++;
            if (shipment.Sale) State.Progress.TradeProfit += margin;
        }
        var oneOffOrder = ship.Order.Autonomy.Mode == OrderMode.DeliverOnce;
        var configuredSource = ship.Order.Source;
        var paidCrew = ChargeDeliveryCrewPay(ship);
        ship.TripWagesPaid = paidCrew && ship.Cargo.Total > 0;
        if (paidCrew)
        {
            ship.Voyage = Voyage.Delivering;
            ship.Status = $"Unloaded {shipment.Units} t of {MaterialName(shipment.Material)}";
        }
        else
        {
            ship.Voyage = Voyage.Idle;
            ship.Status = $"Unloaded {shipment.Units} t · crew unpaid · standing down";
        }
        if (oneOffOrder)
        {
            ship.LastOneOffDelivery = new(configuredSource, shipment.Destination, shipment.Material, shipment.Units, shipment.Payout, State.Tick);
            var suspended = ship.SuspendedOrder;
            if (suspended is { } next && paidCrew && next.Duty != Duty.Standby &&
                IsRestoredOrderValid(ship) && ship.Crew >= ship.RequiredCrew && next.Autonomy.ValidFor(next))
            {
                ship.SuspendedOrder = null;
                ship.Order = next;
                ship.UnpaidOrder = null;
                ship.Voyage = Voyage.Idle;
                ship.Status = $"Delivered once · {shipment.Units} t {MaterialName(shipment.Material)} · resumed {next.Duty.ToString().ToLowerInvariant()} duty";
                Report($"{ship.Name} resumed {next.Duty.ToString().ToLowerInvariant()} standing order after the one-off delivery.", NoticeKind.Info);
            }
            else
            {
                if (suspended is { } leftover && leftover.Duty != Duty.Standby && paidCrew)
                    Report($"{ship.Name} could not resume the suspended {suspended.Value.Duty.ToString().ToLowerInvariant()} order · standing by.", NoticeKind.Alert);
                if (suspended is not null && !paidCrew) ship.SuspendedOrder = suspended;
                else ship.SuspendedOrder = null;
                ship.Order = Order.StandbyAt(ship.Sector);
                ship.UnpaidOrder = paidCrew ? null : ship.Order;
                ship.Voyage = Voyage.Idle;
                ship.Status = $"Delivered once · {shipment.Units} t {MaterialName(shipment.Material)}" +
                    (paidCrew ? string.Empty : " · crew unpaid");
            }
        }
        if (ship.Banner == Banner.Freehold && ship.Deliveries is 1 or 5 or 15)
            Report($"{ship.Name}: {ship.Status}.", NoticeKind.Trade);
    }

    private void SalvageOrder(Ship ship)
    {
        if (ship.Cargo.Total >= ship.Capacity * 2 / 3 ||
            ship.Cargo.Total > 0 && !At(ship.Order.Source).Flotsam.Any(static item => !item.Towed))
        {
            DepositMine(ship, State.Tick / TicksPerSecond);
            return;
        }
        if (!Move(ship, ship.Order.Source)) return;
        var debris = At(ship.Sector).Flotsam;
        var item = debris.Find(static cargo => !cargo.Towed);
        if (item == null)
        {
            Wait(ship, "No salvage in the sector");
            return;
        }
        var amount = Math.Min(item.Units, ship.Capacity - ship.Cargo.Total);
        ship.Cargo = ship.Cargo.Add(item.Material, amount);
        if (amount > 0 && ship.Banner == Banner.Freehold) RecordFirstCareerSalvage(ship.Sector);
        item.Units -= amount;
        if (item.Units > 0) item.Body = null;
        if (item.Units == 0) debris.Remove(item);
        ship.Voyage = Voyage.Working;
        ship.Status = "Recovering drift cargo";
    }

    private void FoundOrder(Ship ship, long clock)
    {
        var at = ship.Order.Source;
        if (FinishFrontierFounding(ship, at, clock)) return;
        if (At(at).Port is not null)
        {
            ReturnFounder(ship, clock);
            return;
        }
        if (!Move(ship, at)) return;
        var result = Build(ship.Banner, at, Facility.Relay, ship);
        if (!result.Ok)
        {
            Wait(ship, result.Message);
            return;
        }
        var port = At(at).Port!;
        var cells = Math.Min(3, ship.Cargo.Cells);
        ship.Cargo = ship.Cargo.Add(Material.Cells, -cells);
        port.Stock = port.Stock.Add(Material.Cells, cells);
        SetStandingOrder(ship, new(Duty.Mine, at, ship.Order.Destination, Catalog.Sector(at).Ore));
        ship.Status = "Frontier relay founded";
    }
}

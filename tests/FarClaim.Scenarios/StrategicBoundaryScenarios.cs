using FarClaim.Core;
using FarClaim.Scenarios;

internal static class StrategicBoundaryScenarios
{
    private static readonly SectorId Frontier = new(4);
    private const int Second = Campaign.TicksPerSecond;

    public static void Run()
    {
        CompetingHaulersUseStableIds();
        IndustryArrivalCaptureAndExpiryBoundaries();
        FrameCadencePreservesBoundaryResults();
    }

    private static void CompetingHaulersUseStableIds()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var source = game.Local.Port!;
        var receiving = game.At(Frontier);
        receiving.Port = new() { Owner = Banner.Freehold, Integrity = 170, Facilities = Facilities.Depot };
        source.Stock = new(Ore: 11, Alloy: 40);
        game.Of(Banner.Freehold).Credits = 4500;
        var candidates = new ShipId[2];
        for (var i = 0; i < candidates.Length; i++)
        {
            Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
            var carrier = game.State.Ships[^1];
            candidates[i] = carrier.Id;
            Check.Give(game, new Recruit(carrier.Id, carrier.RequiredCrew));
            Check.Give(game, new Assign(carrier.Id, new(Duty.Haul, Catalog.Home, Frontier,
                Material.Ore, StockTarget: 5)));
        }
        var reversed = Campaign.Deserialize(game.Serialize());
        reversed.State.Ships.Reverse();
        var money = Check.Money(game);
        Check.Tick(game, Second);
        Check.Tick(reversed, Second);

        foreach (var outcome in new[] { game, reversed })
        {
            var winner = outcome.Find(candidates[0])!;
            var waiter = outcome.Find(candidates[1])!;
            Check.That(winner.Shipment is { Material: Material.Ore, Units: 5 } &&
                waiter.Shipment is null && winner.Cargo.Ore == 5 && waiter.Cargo.Ore == 0 &&
                outcome.At(Catalog.Home).Port!.Stock.Ore == 6 && outcome.ReservedCapacity(Frontier, false) == 5 &&
                Check.Money(outcome) == money,
                $"Conflicting haul allocations changed the stock, cash or stable winner: {winner.Id.Value} {winner.Status} / " +
                $"{waiter.Id.Value} {waiter.Status}. Depot {outcome.At(Catalog.Home).Port!.Stock.Ore}t.");
        }
        Console.WriteLine($"  competing hauls: FC-{candidates[0].Value} reserved 5 of 7 usable t in either registry order, 2 usable t remain.");
    }

    private static void IndustryArrivalCaptureAndExpiryBoundaries()
    {
        var (continuous, carrier, attacker) = CreateBoundaryFixture(expiresOnArrival: false);
        var money = Check.Money(continuous);
        var credits = continuous.Credits;
        var resumed = Campaign.Deserialize(continuous.Serialize());
        var checkpoints = new HashSet<long> { Second - 1, Second, Second + 1, 2 * Second - 1, 2 * Second, 2 * Second + 1 };
        while (continuous.State.Tick < 2 * Second + 2)
        {
            if (checkpoints.Contains(resumed.State.Tick)) resumed = Campaign.Deserialize(resumed.CaptureSave().Bytes);
            Advance(continuous);
            Advance(resumed);
            AssertSameTick(continuous, resumed, carrier, attacker);

            if (continuous.State.Tick == Second)
            {
                var port = continuous.At(Frontier).Port!;
                var ship = continuous.Find(carrier)!;
                var phase = BoundaryEntries(continuous, Second);
                var refinement = Array.IndexOf(phase, EconomyEntryKind.ProductMade);
                var delivery = Array.IndexOf(phase, EconomyEntryKind.FreightDelivery);
                var debit = Array.LastIndexOf(phase, EconomyEntryKind.FeedstockConsumed);
                Check.That(refinement >= 0 && refinement < delivery && delivery < debit && port.Stock.Ore == 0 &&
                    port.Stock.Alloy == 1 && port.Stock.Cells == 4 && port.SupplySeconds > 0 &&
                    port.Owner == Banner.Freehold && ship.Cargo.Cells == 0 &&
                    ship.LastFreight is { Outcome: FreightOutcome.Delivered, At: Second } &&
                    continuous.Credits == credits + 20 && Check.Money(continuous) == money,
                    $"Ordered refinery / physical arrival / relay debit failed: {Projection(continuous, carrier, attacker)}.");
                Console.WriteLine($"  strategic tick {Second}: refinery commits, freight delivers 5 t / 20 cr, relay burns 1 t.");
            }

            if (continuous.State.Tick == 2 * Second)
            {
                var port = continuous.At(Frontier).Port!;
                Check.That(port.Owner == Banner.Cinder && port.Stock.Cells == 4 && port.SupplySeconds == 0 &&
                    continuous.Find(carrier)!.Deliveries == 1 && Check.Money(continuous) == money,
                    $"The due assault did not capture after the last settled delivery: {Projection(continuous, carrier, attacker)}.");
                Console.WriteLine($"  strategic tick {2 * Second}: Cinder captures the port, retaining 4 t and clearing charge.");
            }
        }
        var duplicate = continuous.Execute(new DeliverFreight(new FreightId(1)));
        Check.That(!duplicate.Ok && continuous.Find(carrier)!.Deliveries == 1 && Check.Money(continuous) == money,
            "A terminal freight transfer settled a second time.");

        var (expired, late, _) = CreateBoundaryFixture(expiresOnArrival: true);
        var expiredMoney = Check.Money(expired);
        Check.Tick(expired, Second - 1);
        expired = Campaign.Deserialize(expired.CaptureSave().Bytes);
        Advance(expired);
        var lateShip = expired.Find(late)!;
        Check.That(lateShip.Sector == Frontier && lateShip.Cargo.Cells == 5 && lateShip.Deliveries == 0 && lateShip.Freight is null &&
            lateShip.LastFreight is { Outcome: FreightOutcome.Expired, At: Second } &&
            expired.At(Frontier).Port is { Funds: 100, Stock.Cells: 0 } &&
            expired.ReservedCapacity(Frontier, false) == 0 && Check.Money(expired) == expiredMoney,
            "The arrival on its exact expiry tick consumed an expired reservation or lost real cargo.");
        Console.WriteLine($"  expiry tie at tick {Second}: releases 20 cr before arrival, 5 t remains aboard.");
    }

    private static void FrameCadencePreservesBoundaryResults()
    {
        const int ticks = 130;
        var (fixture, carrier, attacker) = CreateBoundaryFixture(expiresOnArrival: false);
        var bytes = fixture.Serialize();
        var commands = new Dictionary<long, Command[]> { [Second - 1] = [new SetPortSupplyPriority(Frontier, PortSupplyPriority.Survival)] };
        var hashes = new string[ticks + 1];
        var results = new List<ActionResult>();
        while (fixture.State.Tick < ticks)
        {
            ApplyDueCommands(fixture, commands, results);
            Advance(fixture);
            hashes[fixture.State.Tick] = fixture.Digest();
        }

        foreach (var (hertz, stall) in new[] { (30, false), (60, false), (120, false), (60, true) })
        {
            var candidate = Campaign.Deserialize(bytes);
            var actualResults = new List<ActionResult>();
            var clock = new FlightClock();
            for (var frame = 0; candidate.State.Tick < ticks && frame < ticks * 3; frame++)
            {
                var elapsed = stall && frame == 55 ? 0.4 : 1.0 / hertz;
                var steps = clock.Advance(elapsed);
                while (steps-- > 0 && candidate.State.Tick < ticks)
                {
                    ApplyDueCommands(candidate, commands, actualResults);
                    Advance(candidate);
                    Check.That(candidate.Digest() == hashes[candidate.State.Tick],
                        $"First {hertz}Hz {(stall ? "stall" : "cadence")} divergence at {candidate.State.Tick}: " +
                        Projection(candidate, carrier, attacker));
                }
            }
            Check.That(candidate.State.Tick == ticks && results.Count == 1 && results[0].Ok &&
                actualResults.SequenceEqual(results) &&
                (stall ? Math.Abs(clock.DiscardedSeconds - (0.4 - 8.0 / Second)) < 1e-9 : clock.DiscardedSeconds == 0),
                $"{hertz}Hz cadence changed command results or discarded simulation time: {clock.DiscardedSeconds:F6}s.");
            if (stall)
                Console.WriteLine($"  strategic cadence: 30/60/120 Hz and one 400 ms stall match through tick {ticks}; " +
                    $"{clock.DiscardedSeconds:F6}s discarded by the cap.");
        }
    }

    private static (Campaign Game, ShipId Carrier, ShipId Attacker) CreateBoundaryFixture(bool expiresOnArrival)
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        var home = game.Local.Port!;
        home.Stock = new(Alloy: 40, Cells: 30);
        home.Level = 3;
        home.Integrity = home.MaximumIntegrity;
        game.Of(Banner.Freehold).Credits = 12000;
        Check.Give(game, new Commission(Hull.Capital, Catalog.Home));
        var carrier = game.State.Ships[^1];
        Check.Give(game, new Recruit(carrier.Id, carrier.RequiredCrew));
        var attacker = game.State.Ships.First(ship => ship.Banner == Banner.Cinder && ship.Hull == Hull.Escort);
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id && ship.Id != carrier.Id && ship.Id != attacker.Id);
        var frontier = game.At(Frontier);
        frontier.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Refinery | Facilities.Relay,
            Integrity = 8, Funds = 80, Stock = new(Ore: 2) };
        frontier.Port.Processing.AlloyWork = 0.99f;
        frontier.Port.Processing.RepairWork = 0.01f;
        carrier.Sector = Catalog.Home;
        carrier.Next = Frontier;
        carrier.TransitSeconds = 1;
        carrier.Fuel = 20;
        carrier.Cargo = new(Cells: 5);
        carrier.Freight = new(new(1), new(Catalog.Home, Frontier, Banner.Freehold, Banner.Freehold, Material.Cells, 5, 10, 20, 43),
            expiresOnArrival ? Second : 3 * Second, FreightPhase.Loaded);
        game.State.LatestFreightId = 1;
        attacker.Sector = Frontier;
        attacker.Next = Frontier;
        attacker.TransitSeconds = 0;
        attacker.Order = new(Duty.Assault, Frontier, Frontier);
        attacker.Assault = new(Frontier, Banner.Freehold, 2 * Second);
        attacker.Docked = false;
        attacker.Fuel = 20;
        return (game, carrier.Id, attacker.Id);
    }

    private static void ApplyDueCommands(Campaign game, Dictionary<long, Command[]> commands, List<ActionResult> results)
    {
        if (!commands.TryGetValue(game.State.Tick, out var due)) return;
        foreach (var command in due) results.Add(game.Execute(command));
    }

    private static void Advance(Campaign game)
    {
        game.Step();
        game.ClearSignals();
    }

    private static EconomyEntryKind[] BoundaryEntries(Campaign game, long tick) => game.RecentEconomyEntries(Frontier)
        .Where(entry => entry.Tick == tick).Reverse().Select(entry => entry.Kind).ToArray();

    private static void AssertSameTick(Campaign expected, Campaign observed, ShipId carrier, ShipId attacker)
    {
        Check.That(expected.State.Tick == observed.State.Tick && expected.Digest() == observed.Digest(),
            $"First save-boundary divergence at tick {expected.State.Tick}. " +
            $"Baseline: {Projection(expected, carrier, attacker)}. Restored: {Projection(observed, carrier, attacker)}.");
    }

    private static string Projection(Campaign game, ShipId carrier, ShipId attacker)
    {
        var port = game.At(Frontier).Port!;
        var vessel = game.Find(carrier);
        var threat = game.Find(attacker);
        return $"port {port.Owner}, {port.Integrity} hull, {port.Stock.Ore} Ore, {port.Stock.Alloy} Alloy, " +
            $"{port.Stock.Cells} Cells, {port.SupplySeconds}s charge, {port.Funds} funds, reserve {game.ReservedCapacity(Frontier, false)}, " +
            $"carrier FC-{carrier.Value} {vessel?.Sector.Value} {vessel?.Cargo.Cells} Cells {vessel?.LastFreight?.Outcome}, " +
            $"attacker FC-{attacker.Value} due {threat?.Assault?.DueAt}, credits {game.Credits}, " +
            $"phase [{string.Join(", ", BoundaryEntries(game, game.State.Tick))}]";
    }
}

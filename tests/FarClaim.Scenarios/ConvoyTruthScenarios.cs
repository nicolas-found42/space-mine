using System.Numerics;
using System.Reflection;
using FarClaim.Core;

namespace FarClaim.Scenarios;

// Research note 07, persona scenario `convoy-truth`: two repeated routes share too little headroom, the
// game is saved between pickup and arrival, and separate forks fill the destination, cut the primary lane
// (with and without an alternate), and lose the loaded carrier before resuming from the saved transit.
internal static class ConvoyTruthScenarios
{
    private static readonly SectorId Destination = new(6);
    private static readonly SectorId Primary = new(3);   // 0 → 1 → 3 → 6 is the first lane found
    private static readonly SectorId Alternate = new(4); // 0 → 1 → 4 → 6 is the detour

    public static void Run()
    {
        var (game, carrier, waiting) = SharedHeadroom();
        var saved = game.Serialize();
        var money = Credits(game);

        var baseline = Resume(saved);
        Check.Tick(game, 30 * Campaign.TicksPerSecond);
        Check.Tick(baseline, 30 * Campaign.TicksPerSecond);
        Check.That(game.Digest() == baseline.Digest(), "Resuming the saved transit diverged from the uninterrupted run.");
        Check.That(Ore(game) == 7 && game.Find(carrier)!.Deliveries == 1 && game.Find(waiting)!.Deliveries == 0 &&
            game.Inventory(Destination, Material.Ore).Inbound == 0 && Credits(game) == money,
            $"The saved transit did not deliver exactly once: {Ore(game)} t, deliveries {game.Find(carrier)!.Deliveries}/{game.Find(waiting)!.Deliveries}, " +
            $"inbound {game.Inventory(Destination, Material.Ore).Inbound}, credits {money} → {Credits(game)}.");

        // Fork 1: the destination fills while the lot is in the lane. The cargo stays aboard and the blocker names capacity.
        var full = Resume(saved);
        var port = full.At(Destination).Port!;
        port.Stock = new(Silica: port.WarehouseCapacity);
        Check.Tick(full, 30 * Campaign.TicksPerSecond);
        var held = full.Find(carrier)!;
        var occupied = held.Status;
        Check.That(held.Cargo.Ore == 7 && Ore(full) == 0 && port.Stock.Total <= port.WarehouseCapacity &&
            occupied.Contains("space", StringComparison.Ordinal) && Credits(full) == money,
            $"A full destination lost or overfilled the lot: aboard {held.Cargo.Ore} t, delivered {Ore(full)} t, '{occupied}'.");
        port.Stock = new(Silica: port.WarehouseCapacity - 7);
        Check.Tick(full, 30 * Campaign.TicksPerSecond);
        Check.That(Ore(full) == 7 && full.Find(carrier)!.Cargo.Ore == 0 && full.Find(carrier)!.Deliveries == 1,
            "Freeing the destination did not let the held lot settle once.");

        // Fork 2: the primary lane is cut by war; the carrier takes the alternate and delivers once.
        var detour = Resume(saved);
        AtWar(detour, Primary);
        var visited = new HashSet<int>();
        for (var i = 0; i < 40 * Campaign.TicksPerSecond; i++)
        {
            Check.Tick(detour, 1);
            visited.Add(detour.Find(carrier)!.Sector.Value);
        }
        Check.That(visited.Contains(Alternate.Value) && !visited.Contains(Primary.Value),
            $"The carrier did not take the alternate lane: visited {string.Join(", ", visited.Order())}.");
        Check.That(Ore(detour) == 7 && detour.Find(carrier)!.Deliveries == 1 && Credits(detour) == money,
            $"The alternate lane did not deliver once: {Ore(detour)} t, deliveries {detour.Find(carrier)!.Deliveries}, " +
            $"credits {money} → {Credits(detour)}, '{detour.Find(carrier)!.Status}'.");

        // Fork 3: both lanes are cut. The cargo persists and the blocker names the missing path, not capacity.
        var cut = Resume(saved);
        AtWar(cut, Primary);
        AtWar(cut, Alternate);
        Check.Tick(cut, 30 * Campaign.TicksPerSecond);
        var stranded = cut.Find(carrier)!;
        var missing = stranded.Status;
        Check.That(stranded.Cargo.Ore == 7 && Ore(cut) == 0 && missing.Contains("lane", StringComparison.OrdinalIgnoreCase) &&
            missing != occupied && Credits(cut) == money,
            $"A cut route lost cargo or reused the capacity message: aboard {stranded.Cargo.Ore} t, delivered {Ore(cut)} t, " +
            $"credits {money} → {Credits(cut)}, '{missing}' vs '{occupied}'.");

        // Fork 4: the loaded carrier is destroyed in the lane through the real damage path. Its lot becomes
        // accounted salvage and loss, the reservation is released, and the waiting ship reuses it once.
        var lost = Resume(saved);
        var wreck = lost.Find(carrier)!;
        Destroy(lost, wreck);
        var destruction = (lost.State.EconomyLedger ?? []).Where(entry => entry.Ship == carrier &&
            entry is { Kind: EconomyEntryKind.Destruction, Material: Material.Ore }).ToList();
        Check.That(!wreck.Alive && wreck.Shipment is null && wreck.Cargo.Total == 0 &&
            destruction.Sum(entry => entry.Units) == 7 && destruction.Any(entry => entry.To == EconomyAccount.Debris) &&
            lost.Inventory(Destination, Material.Ore).Inbound == 0,
            $"The lost lot was not accounted for or its reservation stayed held: {destruction.Sum(entry => entry.Units)} t recorded.");
        Check.Tick(lost, 60 * Campaign.TicksPerSecond);
        Check.That(Ore(lost) == 7 && lost.Find(waiting)!.Deliveries == 1,
            $"The released capacity was not reused exactly once: {Ore(lost)} t, '{lost.Find(waiting)!.Status}'.");
        Check.World(lost);

        Console.WriteLine($"  Convoy truth: one booking for 7 t of headroom, saved mid-transit, baseline delivered once with parity; " +
            $"full destination held the lot ('{occupied}'), war on the primary lane detoured, no lane held the lot ('{missing}'), " +
            "a destroyed carrier left 7 t of salvage and loss and the waiting hauler reused the released capacity.");
    }

    // Crew wages leave the tracked accounts, so add back what has been paid.
    // Crew wages now pay into civic accounts, so circulating money alone is conserved.
    private static long Credits(Campaign game) => Check.Money(game);

    private static int Ore(Campaign game) => game.At(Destination).Port!.Stock.Ore;

    private static Campaign Resume(byte[] saved) => Campaign.Deserialize(saved);

    private static (Campaign Game, ShipId Carrier, ShipId Waiting) SharedHeadroom()
    {
        var game = Campaign.Legacy();
        game.State.Ships.RemoveAll(ship => ship.Banner != Banner.Freehold);
        var sector = game.At(Destination);
        sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.None, Funds = 1000 };
        sector.Port.Stock = new(Silica: sector.Port.WarehouseCapacity - 7);
        game.Local.Port!.Stock = new(Ore: 80, Alloy: 24, Cells: 70);
        game.Of(Banner.Freehold).Credits = 5000;
        var haulers = new List<Ship>();
        for (var i = 0; i < 2; i++)
        {
            Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
            var ship = game.State.Ships[^1];
            Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
            Check.Give(game, new Assign(ship.Id, new(Duty.Haul, Catalog.Home, Destination, Material.Ore)));
            haulers.Add(ship);
        }
        for (var i = 0; i < 20 * Campaign.TicksPerSecond && !haulers.Any(ship => ship.TransitSeconds > 0); i++)
            Check.Tick(game, 1);
        var booked = haulers.Where(ship => ship.Shipment is not null).ToList();
        Check.That(booked.Count == 1 && booked[0] is { Shipment.Units: 7, Cargo.Ore: 7, TransitSeconds: > 0 } &&
            game.Inventory(Destination, Material.Ore).Inbound == 7,
            "Two repeated routes did not share 7 t of headroom as one in-lane booking.");
        var waiting = haulers.Single(ship => ship.Shipment is null);
        Check.That(waiting.Cargo.Total == 0 && waiting.Status.Contains("space", StringComparison.Ordinal),
            $"The second hauler spent booked capacity or hid the reason: '{waiting.Status}'.");
        return (game, booked[0].Id, waiting.Id);
    }

    // A sector is cut when it holds a port of a banner at war with the Freehold.
    private static void AtWar(Campaign game, SectorId sector)
    {
        var port = game.At(sector).Port ??= new() { Owner = Banner.Cinder, Facilities = Facilities.Exchange };
        game.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == port.Owner).Status = Relation.War;
    }

    private static void Destroy(Campaign game, Ship ship)
    {
        var damage = typeof(Campaign).GetMethod("Damage", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The campaign damage path was not found.");
        damage.Invoke(game, [ship, 100_000, ship.Position, Banner.Cinder, null, ImpactOutcome.None, false, DamageType.Kinetic, 0f, Vector2.Zero]);
    }
}

using System.Diagnostics;
using FarClaim.Core;

namespace FarClaim.Scenarios;

// Research notes 16 (seed matrix and soak) and 08 (rival expansion verification): run the rival and campaign
// soak across many seeds and check the invariants at every phase. `--soak [count] [--seed n]` runs it outside
// the default scenario list; count defaults to 32. Each seed reports its own line so a failure names the seed
// to reproduce with --seed.
internal static class SeedSoak
{
    public const int DefaultSeeds = 32;
    private const int Phases = 12;
    private const int PhaseSeconds = 40;
    private const int ForkPhase = 5;
    private const int LongPhases = 180; // 7,200 one-second economic cycles per seed
    private const int LongForkPhase = 60;

    // The three RivalSoak seeds come first, so the soak always contains the fixed regression set.
    private static readonly int[] FixedSeeds = [41702, 17731, 50693];

    public sealed record SeedResult(int Seed, bool Passed, long Ticks, int Ports, int InitialPorts, int Shipped, int Losses,
        string Digest, double Milliseconds, string? Failure, double PriceIndex = 0, double QuoteDeviation = 0);

    public static IReadOnlyList<int> Seeds(int count)
    {
        var seeds = new List<int>(count);
        seeds.AddRange(FixedSeeds.Take(count));
        // A fixed LCG gives the same published list on every host.
        var state = 0x5EED_50A6u;
        while (seeds.Count < count)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            var seed = (int)(state >> 1);
            if (!seeds.Contains(seed)) seeds.Add(seed);
        }
        return seeds;
    }

    public static int Run(string[] args)
    {
        var count = DefaultSeeds;
        int? only = null;
        var longRun = false;
        var rest = args;
        if (rest is ["--long", ..]) { longRun = true; rest = rest[1..]; }
        if (rest is [var countText, ..] && !countText.StartsWith("--", StringComparison.Ordinal))
        {
            if (!int.TryParse(countText, out count) || count is < 1 or > 4096)
                throw new ArgumentException("Use --soak [--long] [count 1-4096] [--seed n].");
            rest = rest[1..];
        }
        if (rest is ["--seed", var seedText])
        {
            if (!int.TryParse(seedText, out var picked)) throw new ArgumentException("Use a signed integer soak seed.");
            only = picked;
        }
        else if (rest.Length != 0) throw new ArgumentException("Use --soak [--long] [count 1-4096] [--seed n].");

        var seeds = only is { } single ? [single] : Seeds(count);
        var phases = longRun ? LongPhases : Phases;
        var forkPhase = longRun ? LongForkPhase : ForkPhase;
        Console.WriteLine($"Seed soak: {seeds.Count} seed(s), {phases} phases of {PhaseSeconds} s ({phases * PhaseSeconds} s), save fork at phase {forkPhase + 1}.");
        Console.WriteLine("seed         result  ticks    ports  shipped  losses  digest            ms      price   deviation");
        var failed = 0;
        var total = Stopwatch.StartNew();
        foreach (var seed in seeds)
        {
            var result = RunSeed(seed, phases, forkPhase);
            if (!result.Passed) failed++;
            Console.WriteLine($"{result.Seed,-12} {(result.Passed ? "PASS" : "FAIL"),-6}  {result.Ticks,-8} {result.Ports,2}/{result.InitialPorts,-2}  " +
                $"{result.Shipped,7}  {result.Losses,6}  {result.Digest[..Math.Min(16, result.Digest.Length)],-16}  {result.Milliseconds,6:F0}  " +
                $"{result.PriceIndex,7:F1}  {result.QuoteDeviation,9:F1}" +
                (result.Failure is null ? "" : $"\n  {result.Failure}"));
        }
        Console.WriteLine($"{seeds.Count - failed}/{seeds.Count} soak seeds passed in {total.Elapsed.TotalSeconds:F1} s.");
        return failed == 0 ? 0 : 1;
    }

    // The default scenario list runs one seed beyond the fixed three so the harness itself stays covered.
    public static void Sample()
    {
        var seed = Seeds(FixedSeeds.Length + 1)[^1];
        var result = RunSeed(seed);
        Check.That(result.Passed, $"Soak seed {seed} failed: {result.Failure}");
        Console.WriteLine($"  seed={seed} ports={result.Ports}/{result.InitialPorts} shipped={result.Shipped} losses={result.Losses}; the forked save matched every later phase.");
    }

    public static SeedResult RunSeed(int seed, int phases = Phases, int forkPhase = ForkPhase)
    {
        var time = Stopwatch.StartNew();
        Campaign? game = null;
        var initialPorts = 0;
        try
        {
            game = Campaign.New(seed);
            initialPorts = game.State.Sectors.Count(sector => sector.Port is not null);
            var start = Check.Money(game) + game.State.EconomyCreditsConsumed - game.State.EconomyCreditsSourced;
            var originAudit = game.AuditEconomy();
            var input = new FlightInput(0, 0, true, false, false, false);
            Campaign? fork = null;
            var transit = new Dictionary<ShipId, (int Seconds, SectorId From, SectorId To)>();
            var shippedBefore = RivalShipped(game);
            var priceTotal = 0d;
            var deviationTotal = 0d;
            var quotePhases = 0;
            var folder = Directory.CreateTempSubdirectory("farclaim-soak-");
            try
            {
                for (var phase = 0; phase < phases; phase++)
                {
                    var destinations = new HashSet<SectorId>();
                    for (var second = 0; second < PhaseSeconds; second++)
                    {
                        Check.Tick(game, Campaign.TicksPerSecond, input);
                        if (fork is not null) Check.Tick(fork, Campaign.TicksPerSecond, input);
                        // One-second whole-world credit conservation, every economy cycle.
                        var expected = game.WorldCredits() + game.State.EconomyCreditsConsumed - game.State.EconomyCreditsSourced;
                        Check.That(expected == originAudit.OriginCredits,
                            $"phase {phase + 1} second {second + 1}: whole-world credits drifted to {expected:N0} from {originAudit.OriginCredits:N0}.");
                        if (fork is not null)
                        {
                            var forkExpected = fork.WorldCredits() + fork.State.EconomyCreditsConsumed - fork.State.EconomyCreditsSourced;
                            Check.That(forkExpected == originAudit.OriginCredits,
                                $"phase {phase + 1} second {second + 1}: resumed campaign credits drifted to {forkExpected:N0}.");
                            Check.That(fork.Credits == game.Credits && fork.State.Progress.CampaignHolds == game.State.Progress.CampaignHolds &&
                                fork.State.Tick == game.State.Tick, $"phase {phase + 1} second {second + 1}: resumed campaign diverged.");
                        }
                        // Check consecutive strategic ticks. A regular shuttle can be back on
                        // the same lane with the same countdown after a whole phase.
                        foreach (var ship in game.State.Ships)
                        {
                            if (!ship.Alive || ship.TransitSeconds <= 0)
                            {
                                transit.Remove(ship.Id);
                                continue;
                            }
                            if (transit.TryGetValue(ship.Id, out var before) && before == (ship.TransitSeconds, ship.Sector, ship.Next))
                                throw new InvalidOperationException($"phase {phase + 1}: {ship.Name} did not advance between sectors {ship.Sector.Value} and {ship.Next.Value}.");
                            transit[ship.Id] = (ship.TransitSeconds, ship.Sector, ship.Next);
                        }
                        destinations.Clear();
                        foreach (var founder in game.State.Ships.Where(ship => ship.Alive && ship.Order.Duty == Duty.Found))
                            Check.That(destinations.Add(founder.Order.Source), $"phase {phase + 1}: two founders reserved sector {founder.Order.Source.Value}.");
                    }

                    // Bounds: no negative credits, stock, cargo or fuel, and reservations within capacity.
                    Check.World(game);
                    var balances = Check.Money(game);
                    Check.That(balances + game.State.EconomyCreditsConsumed - game.State.EconomyCreditsSourced == start,
                        $"phase {phase + 1}: currency drifted to {balances + game.State.EconomyCreditsConsumed - game.State.EconomyCreditsSourced:N0} from {start:N0}.");
                    var audit = game.AuditEconomy();
                    Check.That(audit.CreditsConserved && audit.LedgerValid && audit.Failure is null,
                        $"phase {phase + 1}: economy audit failed: {audit.Failure}");
                    Check.That(audit.MaterialHoldings.Values.All(units => units >= 0),
                        $"phase {phase + 1}: physical commodities went negative.");
                    var (phasePrice, phaseDeviation) = QuoteMetrics(game);
                    Check.That(double.IsFinite(phasePrice) && phasePrice > 0 &&
                        double.IsFinite(phaseDeviation) && phaseDeviation >= 0,
                        $"phase {phase + 1}: no live exchange quotes for the market stability sample.");
                    priceTotal += phasePrice;
                    deviationTotal += phaseDeviation;
                    quotePhases++;

                    // References: CaptureSave runs the full save validator, which rejects orphaned orders,
                    // contracts, wards and projects before anything is written.
                    var snapshot = game.CaptureSave();
                    Check.That(Campaign.Deserialize(snapshot.Bytes).Digest() == game.Digest(),
                        $"phase {phase + 1}: the snapshot did not round-trip.");

                    // Stalled economy: rival haulers keep shipping every three phases.
                    if (phase % 3 == 2)
                    {
                        var shipped = RivalShipped(game);
                        Check.That(shipped > shippedBefore, $"phase {phase + 1}: rival shipping stalled at {shipped:N0} t.");
                        shippedBefore = shipped;
                    }

                    // Determinism through a real save: publish to a slot, reopen it and run the copy alongside.
                    if (phase == forkPhase)
                    {
                        var slot = Path.Combine(folder.FullName, "campaign.json");
                        game.Save(slot);
                        var reopened = Campaign.Open(slot);
                        Check.That(!reopened.Recovered && reopened.Generation == 1 && reopened.Campaign.Digest() == game.Digest(),
                            $"phase {phase + 1}: the published save reopened as a different state.");
                        fork = reopened.Campaign;
                    }
                    else if (fork is not null)
                        Check.That(fork.Digest() == game.Digest(),
                            $"phase {phase + 1}: the campaign resumed from the phase {forkPhase + 1} save diverged from the uninterrupted run.");
                }
            }
            finally { folder.Delete(recursive: true); }

            var factions = game.State.Factions.Skip(1).ToArray();
            var ports = game.State.Sectors.Count(sector => sector.Port is not null);
            Check.That(game.State.Sectors.Sum(sector => sector.Port?.IndustrialCycles ?? 0) > 100, "industry starved.");
            Check.That(factions.Sum(faction => faction.Shipped) > 150, "rivals shipped under 150 t.");
            Check.That(quotePhases == phases, "A soak phase skipped its market stability sample.");
            var priceIndex = priceTotal / quotePhases;
            var deviation = deviationTotal / quotePhases;
            return new(seed, true, game.State.Tick, ports, initialPorts, factions.Sum(f => f.Shipped), factions.Sum(f => f.Losses),
                game.Digest(), time.Elapsed.TotalMilliseconds, null, priceIndex, deviation);
        }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException or IOException)
        {
            var factions = game?.State.Factions.Skip(1).ToArray() ?? [];
            return new(seed, false, game?.State.Tick ?? 0, game?.State.Sectors.Count(sector => sector.Port is not null) ?? 0,
                initialPorts, factions.Sum(f => f.Shipped), factions.Sum(f => f.Losses), "", time.Elapsed.TotalMilliseconds,
                $"tick {game?.State.Tick ?? 0:N0}: {error.Message}");
        }
    }

    private static int RivalShipped(Campaign game) => game.State.Factions.Skip(1).Sum(faction => faction.Shipped);

    // Observable price index (mean live exchange ask) and median absolute quote
    // deviation from the cross-sector median. Both are simulation-time snapshots.
    private static (double Index, double Deviation) QuoteMetrics(Campaign game)
    {
        var quotes = new List<double>();
        foreach (var sector in game.State.Sectors)
        {
            if (sector.Port is not { } port || !port.Has(Facility.Exchange) || !game.Charted(sector.Id)) continue;
            foreach (var material in Catalog.Materials)
            {
                var quote = game.Market(sector.Id, material);
                if (quote.Ask > 0) quotes.Add(quote.Ask);
            }
        }
        if (quotes.Count == 0) return (0, 0);
        quotes.Sort();
        var median = quotes[quotes.Count / 2];
        var deviations = quotes.Select(value => Math.Abs(value - median)).OrderBy(value => value).ToArray();
        return (quotes.Average(), deviations[deviations.Length / 2]);
    }
}

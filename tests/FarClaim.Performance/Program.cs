using System.Diagnostics;
using System.Globalization;
using FarClaim.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length > 0 && args[0] == "--batch")
{
    RunBatch(args);
    return;
}

const int ticks = 22 * Campaign.TicksPerSecond;
var coldOnly = args.Contains("--cold");
var localOnly = args.Contains("--local-only");
Measure("Combined load", () =>
{
    var game = SimulationLoad.Create();
    if (localOnly) game.State.Ships.RemoveAll(s => s.Sector != Catalog.Home);
    return game;
}, coldOnly);
if (!coldOnly && !args.Contains("--combined")) Measure("New campaign", () => Campaign.New(41702));

static void RunBatch(string[] args)
{
    var games = 100;
    var workers = 5;
    var ticks = 22 * Campaign.TicksPerSecond;
    var seed = 41702;
    var report = (string?)null;
    var warmups = 10;
    for (var i = 1; i < args.Length; i++)
    {
        if (i + 1 >= args.Length) break;
        var value = args[++i];
        switch (args[i - 1])
        {
            case "--games": int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out games); break;
            case "--workers": int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out workers); break;
            case "--ticks": int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ticks); break;
            case "--seed": int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out seed); break;
            case "--warmups": int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out warmups); break;
            case "--report": report = value; break;
        }
    }
    games = Math.Max(1, games);
    workers = Math.Clamp(workers, 1, 32);
    ticks = Math.Max(1, ticks);
    var elapsed = new double[games];
    var digests = new string[games];
    var brake = new FlightInput(0, 0, true, false, false, false);
    for (var warm = 0; warm < Math.Max(0, warmups); warm++)
    {
        var warmGame = SimulationLoad.Create(seed);
        for (var tick = 0; tick < ticks; tick++)
        {
            warmGame.Step(brake);
            warmGame.ClearSignals();
        }
    }
    var process = Process.GetCurrentProcess();
    var cpuBefore = process.TotalProcessorTime;
    var wall = Stopwatch.StartNew();
    Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = workers }, index =>
    {
        var game = SimulationLoad.Create(seed + index);
        var start = Stopwatch.GetTimestamp();
        for (var tick = 0; tick < ticks; tick++)
        {
            game.Step(brake);
            game.ClearSignals();
        }
        elapsed[index] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        digests[index] = game.Digest();
    });
    wall.Stop();
    var cpu = process.TotalProcessorTime - cpuBefore;
    var sorted = elapsed.Order().ToArray();
    var median = sorted[sorted.Length / 2];
    var mean = elapsed.Average();
    var distinct = digests.Distinct(StringComparer.Ordinal).Count();
    Console.WriteLine($"Batch: {games} games, {workers} workers, {ticks} ticks/game, seed {seed}");
    Console.WriteLine($"Wall {wall.Elapsed.TotalMilliseconds:F1} ms, process CPU {cpu.TotalMilliseconds:F1} ms, median {median:F2} ms/game, mean {mean:F2} ms/game, p95 {sorted[(int)Math.Ceiling(sorted.Length * .95) - 1]:F2} ms/game");
    Console.WriteLine($"Throughput {games / Math.Max(.001, wall.Elapsed.TotalSeconds):F1} games/s, {distinct} distinct digests");
    if (report is not null)
        File.WriteAllLines(report, new[]
        {
            $"games={games}", $"workers={workers}", $"ticks={ticks}", $"seed={seed}",
            $"wall_ms={wall.Elapsed.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture)}",
            $"cpu_ms={cpu.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture)}",
            $"median_ms={median.ToString("F2", CultureInfo.InvariantCulture)}",
            $"mean_ms={mean.ToString("F2", CultureInfo.InvariantCulture)}",
            $"p95_ms={sorted[(int)Math.Ceiling(sorted.Length * .95) - 1].ToString("F2", CultureInfo.InvariantCulture)}",
            $"throughput_games_per_s={(games / Math.Max(.001, wall.Elapsed.TotalSeconds)).ToString("F1", CultureInfo.InvariantCulture)}",
            $"distinct_digests={distinct}"
        });
}

static void Measure(string name, Func<Campaign> create, bool coldOnly = false)
{
    var warmups = coldOnly ? 0 : 45;
    var runs = coldOnly ? 1 : 9;
    Console.WriteLine(name);
    var brake = new FlightInput(0, 0, true, false, false, false);
    var times = new double[runs];
    var samples = new double[runs * ticks];
    string? expected = null;
    for (var run = -warmups; run < runs; run++)
    {
        var game = create();
        if (run == 0) Console.WriteLine($"World {game.State.Sectors.Count} sectors, {game.State.Ships.Count} ships");
        var elapsed = new double[ticks];
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < ticks; i++)
        {
            var tick = Stopwatch.GetTimestamp();
            game.Step(brake);
            game.ClearSignals();
            elapsed[i] = Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
        }
        var total = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        var digest = game.Digest();
        expected ??= digest;
        if (digest != expected || game.State.Tick != ticks)
            throw new InvalidOperationException($"{name} diverged at tick {game.State.Tick}. Expected {expected}, got {digest}.");
        // Retain the original measurement window to show the cost of tiered compilation.
        if (run + warmups is >= 10 and < 19) Console.WriteLine($"Early {run + warmups - 9} {total:F3} ms");
        if (run == -warmups) Console.WriteLine($"First {total:F3} ms");
        if (run < 0) continue;
        times[run] = total;
        elapsed.CopyTo(samples, run * ticks);
        Console.WriteLine($"Run {run + 1} {total:F3} ms, {allocated} B");
        for (var i = 0; i < ticks; i++)
            if (elapsed[i] > 20) Console.WriteLine($"  Tick {i + 1} took {elapsed[i]:F3} ms");
    }
    Console.WriteLine($"Digest {expected}");
    Array.Sort(times);
    Console.WriteLine($"Median {times[runs / 2]:F3} ms for {ticks} ticks");
    Report("All", samples);
    Report("Ordinary", samples.Where((_, i) => (i + 1) % Campaign.TicksPerSecond != 0));
    Report("Economy", samples.Where((_, i) => (i + 1) % Campaign.TicksPerSecond == 0));
}

static void Report(string label, IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    double P(double p) => sorted[(int)Math.Ceiling(p * sorted.Length) - 1];
    Console.WriteLine($"{label} ({sorted.Length}) mean {sorted.Average():F4} p50 {P(.5):F4} p95 {P(.95):F4} p99 {P(.99):F4} max {sorted[^1]:F4} ms");
}

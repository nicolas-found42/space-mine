using System.Diagnostics;
using System.Globalization;
using FarClaim.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const int ticks = 22 * Campaign.TicksPerSecond;
const int warmups = 10;
const int runs = 9;
Measure("Combined load", () => SimulationLoad.Create());
Measure("New campaign", () => Campaign.New());

static void Measure(string name, Func<Campaign> create)
{
    Console.WriteLine(name);
    var brake = new FlightInput(0, 0, true, false, false, false);
    var times = new double[runs];
    var samples = new double[runs * ticks];
    string? expected = null;
    for (var run = -warmups; run < runs; run++)
    {
        var game = create();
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

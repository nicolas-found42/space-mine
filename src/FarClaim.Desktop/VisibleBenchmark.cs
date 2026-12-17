using System.Diagnostics;
using System.Globalization;
using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private readonly bool benchmarkProbe;
    private readonly bool hiddenBenchmark;
    private readonly List<double> drawCalls = new(5000);
    private readonly List<double> frameAllocations = new(5000);
    private readonly List<double> textureSwitches = new(5000);
    private long lastFrameAllocated = -1;
    private readonly List<double> frameIntervals = new(5000);
    private readonly List<double> updateTimes = new(5000);
    private readonly List<double> ordinaryTicks = new(3600);
    private readonly List<double> economyTicks = new(60);
    private readonly List<(long Tick, int Ships)> benchmarkFrames = new(5000);
    private long saveCaptureTick = -1;
    private long warmStarted;
    private long benchmarkStarted;
    private long lastBenchmarkDraw;
    private int benchmarkSeconds = 60;
    private long nextBursts = 30;
    private long particlesRequested;
    private double benchmarkSaveMs;
    private double benchmarkPublishMs;
    private bool benchmarkSaved;
    private int peakParticles, peakDrawnParticles;

    private void RunBenchmarkFrame(double elapsed)
    {
        var start = Stopwatch.GetTimestamp();
        if (warmStarted == 0)
        {
            if (int.TryParse(Environment.GetEnvironmentVariable("FAR_CLAIM_BENCHMARK_SECONDS"), out var duration) &&
                duration is >= 3 and <= 120) benchmarkSeconds = duration;
            ResetBenchmarkCampaign();
            campaign.CaptureSave();
            warmStarted = Stopwatch.GetTimestamp();
            captureNext = "visible-load-start";
            return;
        }
        if (benchmarkStarted == 0)
        {
            if (Stopwatch.GetElapsedTime(warmStarted, start).TotalSeconds < 2)
            {
                RunTicks(elapsed, new(0, 0, true, false, false, false));
                return;
            }
            ResetBenchmarkCampaign();
            renderSamples.Clear();
            benchmarkStarted = start;
        }

        var goal = benchmarkSeconds * Campaign.TicksPerSecond;
        if (campaign.State.Tick >= nextBursts)
        {
            for (var i = 0; i < 67; i++)
            {
                var point = new Numerics((i % 12 - 6) * 97, (i / 12 - 2) * 94);
                effects.Receive(new(NoticeKind.Break, point, default, (Banner)(i % 4), Material.Alloy), false);
            }
            particlesRequested += 2010;
            nextBursts += 30;
        }
        if (campaign.State.Tick < goal)
            RunTicks(elapsed, new(0, 0, true, false, false, false), goal - (int)campaign.State.Tick);

        if (!benchmarkSaved && campaign.State.Tick >= goal / 2)
        {
            saveCaptureTick = campaign.State.Tick;
            var began = Stopwatch.GetTimestamp();
            Save(announce: false);
            benchmarkSaveMs = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            benchmarkSaved = true;
        }
        updateTimes.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        var seconds = Stopwatch.GetElapsedTime(benchmarkStarted, start).TotalSeconds;
        if (seconds < benchmarkSeconds || campaign.State.Tick < goal && seconds < benchmarkSeconds + 15) return;

        var settings = GraphicsDevice.PresentationParameters;
        var displayMode = hiddenBenchmark ? "Hidden" : "Visible";
        var presentMode = hiddenBenchmark ? "VSync disabled" : "VSync requested";
        Console.WriteLine($"{displayMode} DesktopGL benchmark {settings.BackBufferWidth}×{settings.BackBufferHeight}; {presentMode}. " +
            $"Elapsed {seconds:0.00}s; {campaign.State.Tick}/{goal} ticks, {economyTicks.Count} strategic phases, " +
            $"discarded {flightClock.DiscardedSeconds * 1000:0.0} ms. Scene raster {sceneScale}×.");
        Console.WriteLine($"Initial 250 local + 70 remote; {campaign.State.Ships.Count} remain, " +
            $"{campaign.State.Progress.Delivered} t delivered, {campaign.State.Factions.Sum(faction => faction.Losses)} vessels lost, " +
            $"{campaign.State.Sectors.Count(sector => sector.Id != Catalog.Home && sector.LastBattle > 0)} remote battle sectors, " +
            $"{particlesRequested:N0} requested particles, {peakParticles:N0} peak active, {peakDrawnParticles:N0} peak drawn, " +
            $"save capture {benchmarkSaveMs:0.00} ms, publish {benchmarkPublishMs:0.00} ms.");
        WriteBenchmarkSeries("Draw-start interval", frameIntervals);
        WriteBenchmarkSeries("Update CPU", updateTimes);
        WriteBenchmarkSeries("Draw CPU", renderSamples);
        WriteBenchmarkSeries("Draw calls", drawCalls, "calls");
        WriteBenchmarkSeries("Texture switches", textureSwitches, "binds");
        WriteBenchmarkSeries("Main-thread allocation per frame", frameAllocations, "bytes");
        Console.WriteLine($"Budget comparison: {frameIntervals.Count(ms => ms > 1000d / 60):N0}/{frameIntervals.Count:N0} " +
            $"draw-start intervals exceeded 16.67 ms; {drawCalls.Count(calls => calls > 32):N0}/{drawCalls.Count:N0} " +
            "frames exceeded 32 draw calls. Draw-start intervals measure app submission cadence.");
        WriteBenchmarkSeries("Tactical step with no strategic phase", ordinaryTicks);
        WriteBenchmarkSeries("Tactical step with strategic phase", economyTicks);
        WriteBenchmarkPhases(goal);
        PrintFlightLayout();
        Console.WriteLine($"Final digest {campaign.Digest()}.");
        if (campaign.State.Tick != goal || campaign.State.Progress.Delivered == 0 || !benchmarkSaved || lastSavedTick < goal / 2 ||
            !campaign.State.Sectors.Any(sector => sector.Id != Catalog.Home && sector.LastBattle > 0))
            ProbeExitCode = 1;
        Exit();
    }

    private void ResetBenchmarkCampaign()
    {
        campaign = SimulationLoad.Create();
        camera = X(campaign.Flagship.Position);
        selectedSector = Catalog.Home;
        effects.Clear();
        flightClock.Reset();
        desiredZoom = zoom = .66f;
    }

    private void OnBenchmarkDraw(long began)
    {
        if (benchmarkStarted == 0) return;
        peakParticles = Math.Max(peakParticles, effects.ActiveParticles);
        peakDrawnParticles = Math.Max(peakDrawnParticles, effects.DrawnParticles);
        if (lastBenchmarkDraw > 0) frameIntervals.Add(Stopwatch.GetElapsedTime(lastBenchmarkDraw, began).TotalMilliseconds);
        lastBenchmarkDraw = began;
    }

    private void RecordPresentationMetrics()
    {
        if (benchmarkStarted == 0) return;
        var metrics = GraphicsDevice.Metrics;
        benchmarkFrames.Add((campaign.State.Tick, campaign.State.Ships.Count));
        drawCalls.Add(metrics.DrawCount);
        textureSwitches.Add(metrics.TextureCount);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        if (lastFrameAllocated >= 0) frameAllocations.Add(allocated - lastFrameAllocated);
        lastFrameAllocated = allocated;
    }

    private void WriteBenchmarkPhases(int goal)
    {
        // Keep timing and I/O out of the measured loop. The first draw has no preceding interval.
        if (benchmarkFrames.Count != renderSamples.Count || benchmarkFrames.Count != drawCalls.Count ||
            benchmarkFrames.Count != frameIntervals.Count + 1)
            throw new InvalidDataException("Benchmark frame metrics lost alignment.");
        using var report = File.CreateText(Path.Combine(probeDirectory!, "battle-phases.csv"));
        report.WriteLine("tick,ships,phase,draw_cpu_ms,preceding_draw_interval_ms,draw_calls");
        var phases = new Dictionary<string, List<double>>();
        for (var i = 0; i < benchmarkFrames.Count; i++)
        {
            var (tick, ships) = benchmarkFrames[i];
            var phase = tick >= saveCaptureTick && tick < saveCaptureTick + Campaign.TicksPerSecond ? "save" :
                tick >= goal * 3 / 4 ? "aftermath" : ships >= 288 ? "peak" : "battle";
            if (!phases.TryGetValue(phase, out var samples)) phases[phase] = samples = [];
            samples.Add(renderSamples[i]);
            var interval = i == 0 ? "" : frameIntervals[i - 1].ToString("F5", CultureInfo.InvariantCulture);
            report.WriteLine(FormattableString.Invariant($"{tick},{ships},{phase},{renderSamples[i]:F5},{interval},{drawCalls[i]}"));
        }
        foreach (var (phase, samples) in phases) WriteBenchmarkSeries($"Draw CPU {phase}", samples);
    }

    private void RecordBenchmarkStep(long start)
    {
        if (benchmarkStarted == 0) return;
        var values = campaign.State.Tick % Campaign.TicksPerSecond == 0 ? economyTicks : ordinaryTicks;
        values.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    private void WriteBenchmarkSeries(string name, List<double> samples, string unit = "ms")
    {
        if (samples.Count == 0) return;
        File.WriteAllLines(Path.Combine(probeDirectory!, name.ToLowerInvariant().Replace(' ', '-') + ".csv"),
            samples.Select(sample => sample.ToString("F5", CultureInfo.InvariantCulture)));
        var sorted = samples.Order().ToArray();
        double At(double percentile) => sorted[(int)Math.Floor((sorted.Length - 1) * percentile)];
        Console.WriteLine($"{name}: {sorted.Length:N0} samples, p50 {At(.5):0.00} {unit} / p95 {At(.95):0.00} {unit} / " +
            $"p99 {At(.99):0.00} {unit} / max {sorted[^1]:0.00} {unit}.");
    }
}

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FarClaim.Scenarios;

internal sealed record Scenario(string Id, string Name, Action Run, string[] Tags, string Fixtures, bool Exclusive = false, int Weight = 1);

internal sealed class ScenarioRunOptions
{
    public List<string> Only { get; } = [];
    public List<string> Include { get; } = [];
    public List<string> Exclude { get; } = [];
    public List<string> Tags { get; } = [];
    public List<string> ExcludeTags { get; } = [];
    public List<string> Ids { get; } = [];
    public bool List { get; set; }
    public bool DryRun { get; set; }
    public bool Help { get; set; }
    public string WorkersText { get; set; } = "auto";
    public int? RequestedWorkers { get; set; }
    public string? TimingReport { get; set; }
    public string? RerunFailed { get; set; }
    public int Slow { get; set; } = 5;
    public string[] RawArgs { get; set; } = [];

    public static ScenarioRunOptions Parse(string[] args)
    {
        var options = new ScenarioRunOptions { RawArgs = args.ToArray() };
        for (var i = 0; i < args.Length; i++)
        {
            var option = args[i];
            string Value() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{option} requires a value. Use --help for scenario options.");
            switch (option)
            {
                case "--help" or "-h":
                    options.Help = true;
                    break;
                case "--list":
                    options.List = true;
                    break;
                case "--dry-run":
                    options.DryRun = true;
                    break;
                case "--only":
                    options.Only.Add(NonEmpty(option, Value()));
                    break;
                case "--include":
                    options.Include.Add(NonEmpty(option, Value()));
                    break;
                case "--exclude":
                    options.Exclude.Add(NonEmpty(option, Value()));
                    break;
                case "--tag":
                    options.Tags.Add(NonEmpty(option, Value()));
                    break;
                case "--exclude-tag":
                    options.ExcludeTags.Add(NonEmpty(option, Value()));
                    break;
                case "--id":
                    foreach (var id in NonEmpty(option, Value()).Split(','))
                    {
                        var trimmed = id.Trim();
                        if (trimmed.Length == 0) throw new ArgumentException("--id contains an empty scenario ID.");
                        options.Ids.Add(trimmed);
                    }
                    break;
                case "--workers":
                    var workers = NonEmpty(option, Value());
                    if (workers.Equals("auto", StringComparison.OrdinalIgnoreCase))
                    {
                        options.WorkersText = "auto";
                        options.RequestedWorkers = null;
                    }
                    else if (int.TryParse(workers, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count is >= 1 and <= 256)
                    {
                        options.RequestedWorkers = count;
                        options.WorkersText = count.ToString(CultureInfo.InvariantCulture);
                    }
                    else throw new ArgumentException("--workers expects auto or an integer from 1 to 256.");
                    break;
                case "--timing-report":
                    options.TimingReport = NonEmpty(option, Value());
                    break;
                case "--rerun-failed":
                    options.RerunFailed = NonEmpty(option, Value());
                    break;
                case "--slow":
                    if (!int.TryParse(NonEmpty(option, Value()), NumberStyles.None, CultureInfo.InvariantCulture, out var slow) || slow is < 1 or > 100)
                        throw new ArgumentException("--slow expects an integer from 1 to 100.");
                    options.Slow = slow;
                    break;
                default:
                    throw new ArgumentException($"Unknown scenario option '{option}'. Use --help for scenario options.");
            }
        }
        if (options.List && options.DryRun)
            throw new ArgumentException("Use either --list or --dry-run, not both.");
        if (options.RerunFailed is not null && (options.Only.Count > 0 || options.Include.Count > 0 || options.Ids.Count > 0 || options.Tags.Count > 0))
            throw new ArgumentException("--rerun-failed selects failed IDs from a report; it cannot be combined with --only, --include, --id or --tag.");
        if (options.TimingReport is not null && (options.List || options.DryRun))
            throw new ArgumentException("--timing-report requires running scenarios; it cannot be combined with --list or --dry-run.");
        return options;
    }

    private static string NonEmpty(string option, string value) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException($"{option} requires a non-empty value.") : value;
}

internal sealed record ScenarioSelection(
    IReadOnlyList<Scenario> Scenarios,
    string? RerunOf,
    bool Stale,
    string[] StaleReasons,
    string CatalogFingerprint);

internal sealed class ScenarioResultReport
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string[] Tags { get; set; } = [];
    public string Fixtures { get; set; } = "";
    public bool Exclusive { get; set; }
    public string Outcome { get; set; } = "not-run";
    public double? DurationMs { get; set; }
    public double? StartedMs { get; set; }
    public double? EndedMs { get; set; }
    public int? Worker { get; set; }
    public string? Error { get; set; }
}

internal sealed class ScenarioSelectionReport
{
    public string[] Only { get; set; } = [];
    public string[] Include { get; set; } = [];
    public string[] Exclude { get; set; } = [];
    public string[] Tags { get; set; } = [];
    public string[] ExcludeTags { get; set; } = [];
    public string[] Ids { get; set; } = [];
    public string? RerunOf { get; set; }
    public int Count { get; set; }
    public bool Stale { get; set; }
    public string[] StaleReasons { get; set; } = [];
}

internal sealed class ScenarioTimingPhases
{
    public double SelectionMs { get; set; }
    public double ExecutionMs { get; set; }
    public double FinalizeMs { get; set; }
    public double ScenarioSumMs { get; set; }
    public double ScenarioMaxMs { get; set; }
}

internal sealed class ScenarioSlowReport
{
    public string Id { get; set; } = "";
    public string Outcome { get; set; } = "";
    public double DurationMs { get; set; }
    public int? Worker { get; set; }
}

internal sealed class ScenarioTimingReport
{
    public int SchemaVersion { get; set; } = 1;
    public string Tool { get; set; } = "FarClaim.Scenarios";
    public string StartedAt { get; set; } = "";
    public string FinishedAt { get; set; } = "";
    public string[] Arguments { get; set; } = [];
    public string CatalogFingerprint { get; set; } = "";
    public string RequestedWorkers { get; set; } = "";
    public int Workers { get; set; }
    public double ProcessUptimeMs { get; set; }
    public double WallMs { get; set; }
    public double SelectionMs { get; set; }
    public double ExecutionMs { get; set; }
    public double FinalizeMs { get; set; }
    public string? Revision { get; set; }
    public bool Complete { get; set; }
    public string? IncompleteReason { get; set; }
    public ScenarioSelectionReport Selection { get; set; } = new();
    public ScenarioTimingPhases Timing { get; set; } = new();
    public List<ScenarioResultReport> Scenarios { get; set; } = [];
    public List<ScenarioSlowReport> Slowest { get; set; } = [];
}

internal static class ScenarioRunner
{
    private static readonly JsonSerializerOptions ReportJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string Usage =>
        """
        Scenario runner options:
          --list                       List selected scenarios with stable IDs, tags, fixtures and execution mode.
          --dry-run                    Print the scheduling plan and required fixtures without running scenarios.
          --only TEXT                  Include scenarios whose name contains TEXT (case-insensitive, legacy filter).
          --include TEXT               Include scenarios whose stable ID or name contains TEXT.
          --exclude TEXT               Exclude scenarios whose stable ID or name contains TEXT.
          --id ID[,ID...]              Include exact stable scenario IDs.
          --tag TAG                    Include scenarios carrying TAG (repeatable).
          --exclude-tag TAG            Exclude scenarios carrying TAG.
          --workers N|auto             Parallel worker limit, 1-256, or auto (default: auto, bounded by CPU count and 16).
          --timing-report FILE         Write versioned JSON timings, outcomes, workers and phase timings to FILE.
          --rerun-failed FILE          Select the failed scenario IDs from an earlier timing report; flags stale reports.
          --slow N                     Number of slowest scenarios to print (default 5).
          --help                       Show this help.
        Independent parallel-safe scenarios run in the worker pool (heaviest known hints first); exclusive scenarios
        run alone afterwards. Writable test state uses an isolated temporary root removed on completion or cancellation.
        Existing modes --soak, --matrix, --record, --inspect-playtest-save and --interrupt-save are unchanged.
        """;

    public static ScenarioSelection Select(IReadOnlyList<Scenario> catalog, ScenarioRunOptions options)
    {
        var fingerprint = CatalogFingerprint(catalog);
        var stale = new List<string>();
        var allTags = catalog.SelectMany(scenario => scenario.Tags).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in options.ExcludeTags)
            if (!allTags.Contains(tag))
                throw new ArgumentException($"Unknown tag '{tag}'. Available tags: {string.Join(", ", allTags.OrderBy(value => value, StringComparer.Ordinal))}.");
        foreach (var text in options.Exclude)
            if (!catalog.Any(scenario => MatchesText(scenario, text)))
                throw new ArgumentException($"--exclude filter '{text}' matched no scenarios.");
        List<Scenario> selected;
        if (options.RerunFailed is not null)
        {
            if (!File.Exists(options.RerunFailed))
                throw new ArgumentException($"Timing report '{options.RerunFailed}' was not found.");
            string reportText;
            try { reportText = File.ReadAllText(options.RerunFailed); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new ArgumentException($"Cannot read timing report '{options.RerunFailed}': {error.Message}");
            }
            JsonDocument document;
            try { document = JsonDocument.Parse(reportText); }
            catch (JsonException error) { throw new ArgumentException($"Timing report '{options.RerunFailed}' is not valid JSON: {error.Message}"); }
            using (document)
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("schemaVersion", out var versionElement) ||
                    !versionElement.TryGetInt32(out var version) || version != 1)
                    throw new ArgumentException($"Timing report '{options.RerunFailed}' has an unsupported or missing schemaVersion (expected 1).");
                if (!root.TryGetProperty("scenarios", out var scenarioArray) || scenarioArray.ValueKind != JsonValueKind.Array)
                    throw new ArgumentException($"Timing report '{options.RerunFailed}' has no scenarios array.");
                if (!root.TryGetProperty("catalogFingerprint", out var reportFingerprintElement) ||
                    reportFingerprintElement.ValueKind != JsonValueKind.String)
                    stale.Add("report is missing catalogFingerprint");
                else if (!string.Equals(reportFingerprintElement.GetString(), fingerprint, StringComparison.Ordinal))
                    stale.Add($"catalog changed since report (report {Short(reportFingerprintElement.GetString())}, current {Short(fingerprint)})");

                var failedIds = new List<(string Id, string? Name)>();
                foreach (var entry in scenarioArray.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object ||
                        !entry.TryGetProperty("outcome", out var outcomeElement) ||
                        outcomeElement.ValueKind != JsonValueKind.String ||
                        !entry.TryGetProperty("id", out var idElement) ||
                        idElement.ValueKind != JsonValueKind.String)
                        throw new ArgumentException($"Timing report '{options.RerunFailed}' contains a scenario entry without an id and outcome.");
                    if (outcomeElement.GetString() != "failed") continue;
                    var id = idElement.GetString() ?? "";
                    var name = entry.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String
                        ? nameElement.GetString() : null;
                    failedIds.Add((id, name));
                }
                if (failedIds.Count == 0)
                    throw new ArgumentException($"Timing report '{options.RerunFailed}' has no failed scenarios to rerun.");

                var catalogById = catalog.ToDictionary(scenario => scenario.Id, StringComparer.Ordinal);
                var chosen = new List<Scenario>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (id, reportedName) in failedIds)
                {
                    if (!catalogById.TryGetValue(id, out var scenario))
                        throw new ArgumentException($"Stale selection: failed scenario ID '{id}' from report '{options.RerunFailed}' is not in the current catalog.");
                    if (!seen.Add(id)) continue;
                    if (reportedName is not null && !string.Equals(reportedName, scenario.Name, StringComparison.Ordinal))
                        stale.Add($"scenario '{id}' name changed from '{reportedName}' to '{scenario.Name}'");
                    chosen.Add(scenario);
                }
                selected = chosen;
            }
        }
        else
        {
            var catalogIds = catalog.Select(scenario => scenario.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var id in options.Ids)
                if (!catalogIds.Contains(id))
                    throw new ArgumentException($"Unknown scenario ID '{id}'. Use --list to see stable IDs.");
            foreach (var tag in options.Tags)
                if (!allTags.Contains(tag))
                    throw new ArgumentException($"Unknown tag '{tag}'. Available tags: {string.Join(", ", allTags.OrderBy(value => value, StringComparer.Ordinal))}.");
            foreach (var text in options.Only)
                if (!catalog.Any(scenario => scenario.Name.Contains(text, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException($"--only filter '{text}' matched no scenarios.");
            foreach (var text in options.Include)
                if (!catalog.Any(scenario => MatchesText(scenario, text)))
                    throw new ArgumentException($"--include filter '{text}' matched no scenarios.");

            var hasPositive = options.Only.Count + options.Include.Count + options.Ids.Count + options.Tags.Count > 0;
            IEnumerable<Scenario> query = catalog;
            if (hasPositive)
                query = query.Where(scenario =>
                    options.Only.Any(text => scenario.Name.Contains(text, StringComparison.OrdinalIgnoreCase)) ||
                    options.Include.Any(text => MatchesText(scenario, text)) ||
                    options.Ids.Contains(scenario.Id, StringComparer.Ordinal) ||
                    options.Tags.Any(tag => scenario.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)));
            selected = query.ToList();
        }
        selected = selected.Where(scenario =>
            !options.Exclude.Any(text => MatchesText(scenario, text)) &&
            !options.ExcludeTags.Any(tag => scenario.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))).ToList();
        if (selected.Count == 0)
            throw new ArgumentException("Selection matched no scenarios. Use --list or --dry-run to inspect IDs, tags and filters.");
        return new ScenarioSelection(selected, options.RerunFailed, stale.Count > 0, stale.ToArray(), fingerprint);
    }

    public static string CatalogFingerprint(IReadOnlyList<Scenario> catalog)
    {
        var builder = new StringBuilder();
        foreach (var scenario in catalog)
        {
            builder.Append(scenario.Id).Append('\0')
                .Append(scenario.Name).Append('\0')
                .Append(scenario.Exclusive ? "1" : "0").Append('\0')
                .Append(scenario.Fixtures).Append('\0')
                .Append(scenario.Weight).Append('\0')
                .Append(string.Join(",", scenario.Tags)).Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }

    public static int Run(string[] args, IReadOnlyList<Scenario> catalog, DateTimeOffset startedAt, Stopwatch runnerWatch,
        TextWriter stdout, TextWriter stderr)
    {
        var options = ScenarioRunOptions.Parse(args);
        if (options.Help)
        {
            stdout.WriteLine(Usage);
            return 0;
        }
        var selectionWatch = Stopwatch.StartNew();
        var selection = Select(catalog, options);
        selectionWatch.Stop();
        foreach (var reason in selection.StaleReasons)
            stderr.WriteLine($"STALE selection: {reason}");
        if (options.List)
        {
            PrintList(selection, catalog.Count, stdout);
            return 0;
        }
        var selected = selection.Scenarios;
        var requestedWorkers = options.RequestedWorkers ?? Math.Min(Math.Min(Environment.ProcessorCount, 16), selected.Count);
        var workers = Math.Max(1, Math.Min(requestedWorkers, selected.Count));
        var segments = BuildSegments(selected, workers > 1);
        if (options.DryRun)
        {
            PrintDryRun(selection, catalog.Count, segments, options, workers, stdout);
            return 0;
        }

        var results = new ScenarioResultReport[selected.Count];
        for (var i = 0; i < selected.Count; i++)
            results[i] = ResultFor(selected[i]);
        var outputLock = new object();
        var executionWatch = new Stopwatch();
        var cancelled = false;
        var originalOut = Console.Out;
        var routing = new RoutingTextWriter(originalOut);
        Console.SetOut(routing);
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            if (cancellation.IsCancellationRequested)
            {
                eventArgs.Cancel = false;
                return;
            }
            eventArgs.Cancel = true;
            cancellation.Cancel();
            stderr.WriteLine("Cancellation requested; stopping pending scenarios and writing an incomplete report...");
        };
        Console.CancelKeyPress += cancelHandler;
        using var tempScope = IsolatedTempRoot.Create();
        tempScope.Enable();
        try
        {
            executionWatch.Start();
            foreach (var segment in segments)
            {
                if (cancellation.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }
                if (segment.Exclusive || workers == 1 || segment.Items.Count == 1)
                {
                    foreach (var item in segment.Items)
                    {
                        if (cancellation.IsCancellationRequested)
                        {
                            cancelled = true;
                            break;
                        }
                        RunScenario(item.Index, item.Scenario, 0, results, executionWatch, outputLock, stdout, stderr);
                    }
                    if (cancelled) break;
                }
                else
                {
                    var next = -1;
                    var workerCount = Math.Min(workers, segment.Items.Count);
                    Exception? workerFailure = null;
                    var threads = new Thread[workerCount];
                    for (var worker = 0; worker < workerCount; worker++)
                    {
                        var workerId = worker;
                        threads[worker] = new Thread(() =>
                        {
                            try
                            {
                                while (!cancellation.IsCancellationRequested)
                                {
                                    var position = Interlocked.Increment(ref next);
                                    if (position >= segment.Items.Count) break;
                                    var item = segment.Items[position];
                                    RunScenario(item.Index, item.Scenario, workerId, results, executionWatch, outputLock, stdout, stderr);
                                }
                            }
                            catch (Exception error)
                            {
                                Interlocked.CompareExchange(ref workerFailure, error, null);
                            }
                        }) { IsBackground = true, Name = $"scenario-worker-{workerId}" };
                        threads[worker].Start();
                    }
                    foreach (var thread in threads) thread.Join();
                    if (workerFailure is not null)
                        throw new InvalidOperationException("A scenario worker failed.", workerFailure);
                }
            }
            if (cancellation.IsCancellationRequested)
                cancelled = true;
            executionWatch.Stop();
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
            Console.SetOut(originalOut);
            try { tempScope.Cleanup(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                stderr.WriteLine($"Warning: could not remove isolated temp root {tempScope.Root}: {error.Message}");
            }
        }
        var complete = !cancelled && results.All(result => result.Outcome is "passed" or "failed");
        var incompleteReason = complete ? null : cancelled
            ? "cancelled before the run completed"
            : "runner stopped before all selected scenarios ran";
        var passed = results.Count(result => result.Outcome == "passed");
        var failed = results.Count(result => result.Outcome == "failed");
        var slowest = results
            .Where(result => result.DurationMs is not null)
            .OrderByDescending(result => result.DurationMs)
            .ThenBy(result => result.Id, StringComparer.Ordinal)
            .Take(options.Slow)
            .ToList();
        if (slowest.Count > 0)
        {
            stdout.WriteLine($"Slowest {slowest.Count}:");
            foreach (var result in slowest)
                stdout.WriteLine($"  {result.DurationMs,8:F1} ms  {result.Outcome,-7} {result.Id}");
        }
        if (!complete)
            stdout.WriteLine($"Run incomplete: {incompleteReason}. {results.Count(result => result.Outcome == "not-run")} scenario(s) not run.");
        stdout.WriteLine($"{passed}/{selected.Count} scenarios passed.");
        if (options.TimingReport is not null)
        {
            var wallMs = runnerWatch.Elapsed.TotalMilliseconds;
            var sumMs = results.Where(result => result.DurationMs is not null).Sum(result => result.DurationMs ?? 0);
            var maxMs = results.Where(result => result.DurationMs is not null).Select(result => result.DurationMs ?? 0).DefaultIfEmpty(0).Max();
            var report = new ScenarioTimingReport
            {
                StartedAt = startedAt.ToString("O", CultureInfo.InvariantCulture),
                FinishedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                Arguments = options.RawArgs,
                CatalogFingerprint = selection.CatalogFingerprint,
                RequestedWorkers = options.WorkersText,
                Workers = workers,
                ProcessUptimeMs = Math.Round(ProcessUptimeMs(), 3),
                WallMs = Math.Round(wallMs, 3),
                SelectionMs = Math.Round(selectionWatch.Elapsed.TotalMilliseconds, 3),
                ExecutionMs = Math.Round(executionWatch.Elapsed.TotalMilliseconds, 3),
                FinalizeMs = Math.Round(Math.Max(0, wallMs - selectionWatch.Elapsed.TotalMilliseconds - executionWatch.Elapsed.TotalMilliseconds), 3),
                Revision = TryRevision(),
                Complete = complete,
                IncompleteReason = incompleteReason,
                Selection = new ScenarioSelectionReport
                {
                    Only = options.Only.ToArray(),
                    Include = options.Include.ToArray(),
                    Exclude = options.Exclude.ToArray(),
                    Tags = options.Tags.ToArray(),
                    ExcludeTags = options.ExcludeTags.ToArray(),
                    Ids = options.Ids.ToArray(),
                    RerunOf = options.RerunFailed,
                    Count = selected.Count,
                    Stale = selection.Stale,
                    StaleReasons = selection.StaleReasons
                },
                Timing = new ScenarioTimingPhases
                {
                    SelectionMs = Math.Round(selectionWatch.Elapsed.TotalMilliseconds, 3),
                    ExecutionMs = Math.Round(executionWatch.Elapsed.TotalMilliseconds, 3),
                    FinalizeMs = Math.Round(Math.Max(0, wallMs - selectionWatch.Elapsed.TotalMilliseconds - executionWatch.Elapsed.TotalMilliseconds), 3),
                    ScenarioSumMs = Math.Round(sumMs, 3),
                    ScenarioMaxMs = Math.Round(maxMs, 3)
                },
                Scenarios = results.ToList(),
                Slowest = slowest.Select(result => new ScenarioSlowReport
                {
                    Id = result.Id,
                    Outcome = result.Outcome,
                    DurationMs = result.DurationMs ?? 0,
                    Worker = result.Worker
                }).ToList()
            };
            WriteReport(options.TimingReport, report, stdout);
        }
        if (!complete) return 130;
        return failed == 0 ? 0 : 1;
    }

    private static void RunScenario(int index, Scenario scenario, int worker,
        ScenarioResultReport[] results, Stopwatch executionWatch, object outputLock, TextWriter stdout, TextWriter stderr)
    {
        var startedMs = executionWatch.Elapsed.TotalMilliseconds;
        var watch = Stopwatch.StartNew();
        string? error = null;
        string diagnostics;
        using (var capture = RoutingTextWriter.Capture())
        {
            try { scenario.Run(); }
            catch (Exception failure) { error = failure.ToString(); }
            capture.Flush();
            diagnostics = capture.Writer.ToString();
        }
        watch.Stop();
        var durationMs = watch.Elapsed.TotalMilliseconds;
        var result = results[index];
        result.Outcome = error is null ? "passed" : "failed";
        result.DurationMs = Math.Round(durationMs, 3);
        result.StartedMs = Math.Round(startedMs, 3);
        result.EndedMs = Math.Round(executionWatch.Elapsed.TotalMilliseconds, 3);
        result.Worker = worker;
        result.Error = error;
        lock (outputLock)
        {
            if (diagnostics.Length > 0) stdout.Write(diagnostics);
            if (error is null)
            {
                stdout.WriteLine($"PASS {scenario.Name} [{durationMs:F0} ms]");
            }
            else
            {
                stderr.WriteLine($"FAIL {scenario.Name}\n{error}");
            }
        }
    }

    private static ScenarioResultReport ResultFor(Scenario scenario) => new()
    {
        Id = scenario.Id,
        Name = scenario.Name,
        Tags = scenario.Tags,
        Fixtures = scenario.Fixtures,
        Exclusive = scenario.Exclusive,
        Outcome = "not-run"
    };

    private static List<PlanSegment> BuildSegments(IReadOnlyList<Scenario> selected, bool parallel)
    {
        var segments = new List<PlanSegment>();
        if (parallel)
        {
            var normal = new List<PlanItem>();
            var exclusive = new List<PlanItem>();
            for (var i = 0; i < selected.Count; i++)
            {
                if (selected[i].Exclusive) exclusive.Add(new PlanItem(i, selected[i]));
                else normal.Add(new PlanItem(i, selected[i]));
            }
            if (normal.Count > 0)
            {
                normal = normal.OrderByDescending(item => item.Scenario.Weight).ThenBy(item => item.Index).ToList();
                segments.Add(new PlanSegment(false, normal));
            }
            foreach (var item in exclusive)
                segments.Add(new PlanSegment(true, [item]));
            return segments;
        }
        var visible = new List<PlanItem>();
        void FlushVisible()
        {
            if (visible.Count == 0) return;
            segments.Add(new PlanSegment(false, visible.ToList()));
            visible.Clear();
        }
        for (var i = 0; i < selected.Count; i++)
        {
            var scenario = selected[i];
            if (scenario.Exclusive)
            {
                FlushVisible();
                segments.Add(new PlanSegment(true, [new PlanItem(i, scenario)]));
            }
            else visible.Add(new PlanItem(i, scenario));
        }
        FlushVisible();
        return segments;
    }

    private static void PrintList(ScenarioSelection selection, int catalogCount, TextWriter stdout)
    {
        stdout.WriteLine("ID\tNAME\tTAGS\tFIXTURES\tEXECUTION");
        foreach (var scenario in selection.Scenarios)
            stdout.WriteLine($"{scenario.Id}\t{scenario.Name}\t{string.Join(",", scenario.Tags)}\t{scenario.Fixtures}\t{(scenario.Exclusive ? "exclusive" : "parallel-safe")}");
        var fixtureSummary = string.Join(", ", selection.Scenarios
            .GroupBy(scenario => scenario.Fixtures)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Key}={group.Count()}"));
        stdout.WriteLine($"{selection.Scenarios.Count} scenario(s) listed of {catalogCount} catalog scenarios.");
        stdout.WriteLine($"Required fixtures: {fixtureSummary}. Fixtures are self-created in isolated temp directories unless in-memory; no external files are required beyond the built .NET 10 Release runner.");
    }

    private static void PrintDryRun(ScenarioSelection selection, int catalogCount, List<PlanSegment> segments,
        ScenarioRunOptions options, int workers, TextWriter stdout)
    {
        stdout.WriteLine($"Dry run: {selection.Scenarios.Count} selected of {catalogCount}; workers {options.WorkersText} -> {workers}; {segments.Count} execution segment(s); nothing was executed.");
        var fixtureSummary = string.Join(", ", selection.Scenarios
            .GroupBy(scenario => scenario.Fixtures)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Key}={group.Count()}"));
        stdout.WriteLine($"Required fixtures: {fixtureSummary}.");
        for (var segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
        {
            var segment = segments[segmentIndex];
            var mode = segment.Exclusive ? "exclusive" : "parallel";
            var segmentWorkers = segment.Exclusive ? 1 : workers;
            foreach (var item in segment.Items)
                stdout.WriteLine($"PLAN segment={segmentIndex + 1} mode={mode} workers={segmentWorkers} id={item.Scenario.Id} fixtures={item.Scenario.Fixtures} name={item.Scenario.Name}");
        }
    }

    private static void WriteReport(string path, ScenarioTimingReport report, TextWriter stdout)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(report, ReportJson);
        File.WriteAllText(fullPath, json + "\n");
        stdout.WriteLine($"Timing report: {fullPath}");
    }

    private static bool MatchesText(Scenario scenario, string text) =>
        scenario.Id.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        scenario.Name.Contains(text, StringComparison.OrdinalIgnoreCase);

    private static string Short(string? fingerprint) =>
        string.IsNullOrEmpty(fingerprint) ? "<none>" : fingerprint[..Math.Min(12, fingerprint.Length)];

    private static double ProcessUptimeMs()
    {
        try { return Math.Max(0, (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds); }
        catch (Exception) { return 0; }
    }

    private static string? TryRevision()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("git", ["rev-parse", "HEAD"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(1000);
            if (process.ExitCode != 0 || output.Length == 0) return null;
            using var status = Process.Start(new ProcessStartInfo("git", ["status", "--porcelain=v1", "--untracked-files=no"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (status is null) return output;
            var changed = status.StandardOutput.ReadToEnd();
            status.WaitForExit(1000);
            return status.ExitCode == 0 && changed.Length > 0 ? output + "-dirty" : output;
        }
        catch (Exception) { return null; }
    }

    private sealed record PlanItem(int Index, Scenario Scenario);
    private sealed record PlanSegment(bool Exclusive, List<PlanItem> Items);

    private sealed class RoutingTextWriter(TextWriter fallback) : TextWriter
    {
        private static readonly AsyncLocal<TextWriter?> Current = new();
        public override Encoding Encoding => fallback.Encoding;
        private TextWriter Target => Current.Value ?? fallback;

        public override void Write(char value) => Target.Write(value);
        public override void Write(string? value) => Target.Write(value);
        public override void Write(char[] buffer, int index, int count) => Target.Write(buffer, index, count);
        public override void WriteLine() => Target.WriteLine();
        public override void WriteLine(string? value) => Target.WriteLine(value);
        public override void Flush() => Target.Flush();

        public static CaptureScope Capture() => new(new StringWriter(CultureInfo.InvariantCulture));

        public sealed class CaptureScope : IDisposable
        {
            private readonly TextWriter? previous;
            public StringWriter Writer { get; }
            public CaptureScope(StringWriter writer)
            {
                Writer = writer;
                previous = Current.Value;
                Current.Value = writer;
            }
            public void Flush() => Writer.Flush();
            public void Dispose() => Current.Value = previous;
        }
    }

    private sealed class IsolatedTempRoot : IDisposable
    {
        private readonly string? previousTmp;
        private readonly string? previousTemp;
        private readonly string? previousTmpWindows;
        public string Root { get; }

        private IsolatedTempRoot(string root, string? tmp, string? temp, string? tmpWindows)
        {
            Root = root;
            previousTmp = tmp;
            previousTemp = temp;
            previousTmpWindows = tmpWindows;
        }

        public static IsolatedTempRoot Create()
        {
            var basePath = Path.GetTempPath();
            var root = Path.Combine(basePath, "farclaim-run-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return new IsolatedTempRoot(root,
                Environment.GetEnvironmentVariable("TMPDIR"),
                Environment.GetEnvironmentVariable("TEMP"),
                Environment.GetEnvironmentVariable("TMP"));
        }

        public void Enable()
        {
            Environment.SetEnvironmentVariable("TMPDIR", Root);
            if (OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("TEMP", Root);
                Environment.SetEnvironmentVariable("TMP", Root);
            }
        }

        public void Cleanup()
        {
            Restore("TMPDIR", previousTmp);
            if (OperatingSystem.IsWindows())
            {
                Restore("TEMP", previousTemp);
                Restore("TMP", previousTmpWindows);
            }
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }

        private static void Restore(string name, string? value) => Environment.SetEnvironmentVariable(name, value);
        public void Dispose()
        {
            Restore("TMPDIR", previousTmp);
            if (OperatingSystem.IsWindows())
            {
                Restore("TEMP", previousTemp);
                Restore("TMP", previousTmpWindows);
            }
        }
    }
}

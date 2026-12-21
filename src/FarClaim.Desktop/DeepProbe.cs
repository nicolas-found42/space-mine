using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using StbImageWriteSharp;

namespace FarClaim.Desktop;

// A passive session recorder for human playtests. The game thread only stamps and serializes small records
// and copies a downscaled frame now and then; a background thread encodes, writes and flushes. Every record
// carries `t`, microseconds since the session started on one monotonic clock (Stopwatch). The manifest is
// written as "running" at start and replaced atomically when the session is sealed, so an interrupted
// session is recognizable and can be sealed afterwards with SealInterrupted.
internal sealed class DeepProbe
{
    public const string Schema = "far-claim-deep-probe/1";
    // The launcher redirects the game's stdout and stderr here before the game starts, so it may already exist.
    public const string LauncherLog = "launcher.log";
    public const int ScreenWidth = 640;
    public const double ScreenHertz = 5;
    private const long FrameInterval = (long)(1_000_000 / ScreenHertz);
    public const int ScreenQuality = 70;
    private const int FrameQueueLimit = 6;
    private const long RecordQueueByteLimit = 64L << 20;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(500);

    public enum Stream { Controller, KeyboardMouse, Screen, Ui, Events, State, Timing, Clock }

    private static readonly string[] StreamFiles =
        ["controller.ndjson", "keyboard_mouse.ndjson", "screen.ndjson", "ui.ndjson", "events.ndjson", "state.ndjson", "timing.ndjson", "clock.ndjson"];

    private readonly record struct Record(Stream Stream, byte[] Bytes);
    private sealed record Frame(long T, long Sequence, long GameFrame, long Tick, int Width, int Height, int SourceWidth,
        int SourceHeight, string Deck, double ReadbackMilliseconds, byte[] Pixels);

    private readonly string directory;
    private readonly long origin = Stopwatch.GetTimestamp();
    private readonly DateTime originUtc = DateTime.UtcNow;
    private readonly ConcurrentQueue<Record> records = new();
    private readonly ConcurrentQueue<Frame> frames = new();
    private readonly AutoResetEvent wake = new(false);
    private readonly Thread writer;
    private readonly FileStream[] files = new FileStream[StreamFiles.Length];
    private readonly long[] written = new long[StreamFiles.Length];
    private readonly long[] dropped = new long[StreamFiles.Length];
    private readonly FileStream video;
    private readonly ArrayBufferWriter<byte> buffer = new(512);
    private readonly Utf8JsonWriter json;
    private readonly JsonObject manifest;
    private readonly object sealLock = new();
    private readonly object writeLock = new();
    private readonly ConcurrentBag<byte[]> pixelPool = [];
    private long queuedBytes;
    private int queuedFrames;
    private long framesCaptured;
    private long framesDropped;
    private long framesWritten;
    private long videoBytes;
    private long nextFrameAt;
    private long frameSequence;
    private volatile bool stopping;
    private bool sealedSession;
    private readonly List<string> writerErrors = [];

    public string Directory => directory;
    public JsonObject Manifest => manifest;
    public long FramesDropped => Interlocked.Read(ref framesDropped);

    private DeepProbe(string directory, JsonObject manifest)
    {
        this.directory = directory;
        this.manifest = manifest;
        json = new Utf8JsonWriter(buffer, new JsonWriterOptions { SkipValidation = true });
        try
        {
            for (var i = 0; i < StreamFiles.Length; i++)
                files[i] = new FileStream(Path.Combine(directory, StreamFiles[i]), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 16);
            video = new FileStream(Path.Combine(directory, "screen.mjpeg"), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 18);
        }
        catch
        {
            foreach (var file in files) file?.Dispose();
            throw;
        }
        writer = new Thread(WriteLoop) { IsBackground = true, Name = "Far Claim deep probe writer", Priority = ThreadPriority.BelowNormal };
    }

    // Returns null and reports to stderr when the session folder cannot be created; play continues unrecorded.
    public static DeepProbe? TryStart(string directory, Action<JsonObject> describe)
    {
        DeepProbe? probe = null;
        try
        {
            directory = Path.GetFullPath(directory);
            if (System.IO.Directory.Exists(directory) && System.IO.Directory.EnumerateFileSystemEntries(directory).Any(entry => Path.GetFileName(entry) != LauncherLog))
                throw new IOException($"Probe session folder is not empty: {directory}");
            System.IO.Directory.CreateDirectory(directory);
            var manifest = new JsonObject { ["schema"] = Schema, ["status"] = "running" };
            probe = new DeepProbe(directory, manifest);
            manifest["session_id"] = Path.GetFileName(directory);
            manifest["started_utc"] = probe.originUtc.ToString("O");
            manifest["clock"] = new JsonObject
            {
                ["domain"] = "System.Diagnostics.Stopwatch (monotonic; on macOS the uptime clock, which pauses while the Mac sleeps)",
                ["unit"] = "t = integer microseconds since session start",
                ["stopwatch_frequency_hz"] = Stopwatch.Frequency,
                ["origin_stopwatch_ticks"] = probe.origin,
                ["origin_utc"] = probe.originUtc.ToString("O"),
                ["anchors"] = "clock.ndjson"
            };
            manifest["build"] = DescribeBuild();
            manifest["screen"] = new JsonObject
            {
                ["file"] = "screen.mjpeg", ["index"] = "screen.ndjson", ["codec"] = "baseline JPEG frames concatenated (MJPEG)",
                ["target_hz"] = ScreenHertz, ["max_width"] = ScreenWidth, ["jpeg_quality"] = ScreenQuality
            };
            describe(manifest);
            probe.WriteManifest();
            probe.writer.Start();
            probe.Anchor(0, 0, "start");
            return probe;
        }
        // Any failure here leaves the game running unrecorded rather than stopping play.
        catch (Exception error)
        {
            if (probe is not null && !probe.writer.IsAlive) probe.CloseFiles();
            Console.Error.WriteLine($"FarClaim deep probe disabled: {error.Message}");
            return null;
        }
    }

    private static JsonObject DescribeBuild()
    {
        var game = typeof(DeepProbe).Assembly;
        var version = game.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var plus = version.IndexOf('+');
        return new JsonObject
        {
            ["informational_version"] = version,
            ["git_revision"] = plus >= 0 ? version[(plus + 1)..] : null,
#if FAR_CLAIM_PLAYTEST
            ["playtest_build"] = true,
#else
            ["playtest_build"] = false,
#endif
#if DEBUG
            ["configuration"] = "Debug",
#else
            ["configuration"] = "Release",
#endif
            ["framework"] = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            ["os"] = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            ["architecture"] = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
            ["binaries"] = new JsonObject
            {
                ["FarClaim.Desktop.dll"] = HashFile(game.Location),
                ["FarClaim.Core.dll"] = HashFile(typeof(FarClaim.Core.Campaign).Assembly.Location)
            }
        };
    }

    // Int128 keeps the product exact: with a 1 GHz Stopwatch a long overflows after about 2.5 hours.
    public long Now() => (long)((Int128)(Stopwatch.GetTimestamp() - origin) * 1_000_000 / Stopwatch.Frequency);

    // Serialize on the calling thread; fill writes the record's remaining properties.
    // A record either reaches the queue before Seal sets stopping, and is then drained, or is refused after it.
    public void Write(Stream stream, string kind, long frame, long tick, Action<Utf8JsonWriter>? fill = null)
    {
        lock (writeLock)
        {
            if (stopping) return;
            WriteLocked(stream, kind, frame, tick, fill);
        }
    }

    private void WriteLocked(Stream stream, string kind, long frame, long tick, Action<Utf8JsonWriter>? fill)
    {
        buffer.ResetWrittenCount();
        json.Reset(buffer);
        json.WriteStartObject();
        json.WriteNumber("t", Now());
        json.WriteNumber("f", frame);
        json.WriteNumber("k", tick);
        json.WriteString("e", kind);
        fill?.Invoke(json);
        json.WriteEndObject();
        json.Flush();
        var bytes = new byte[buffer.WrittenCount + 1];
        buffer.WrittenSpan.CopyTo(bytes);
        bytes[^1] = (byte)'\n';
        if (Interlocked.Add(ref queuedBytes, bytes.Length) > RecordQueueByteLimit)
        {
            Interlocked.Add(ref queuedBytes, -bytes.Length);
            Interlocked.Increment(ref dropped[(int)stream]);
            return;
        }
        records.Enqueue(new(stream, bytes));
    }

    public void Anchor(long frame, long tick, string reason) => Write(Stream.Clock, "anchor", frame, tick, AnchorFields(reason));

    private static Action<Utf8JsonWriter> AnchorFields(string reason) => w =>
    {
        w.WriteNumber("stopwatch_ticks", Stopwatch.GetTimestamp());
        w.WriteString("utc", DateTime.UtcNow.ToString("O"));
        w.WriteString("reason", reason);
    };

    // True when a frame is due. A due frame that cannot be queued is counted as dropped, before any GPU work.
    public bool FrameDue(long now)
    {
        if (stopping || now < nextFrameAt) return false;
        // Keep a steady 5 Hz phase; after a stall (hidden window, breakpoint) restart the phase instead of bursting.
        nextFrameAt += FrameInterval;
        if (nextFrameAt <= now) nextFrameAt = now + FrameInterval;
        if (Volatile.Read(ref queuedFrames) < FrameQueueLimit) return true;
        Interlocked.Increment(ref framesDropped);
        return false;
    }

    // Frame pixel buffers are reused so steady capture allocates nothing on the large object heap.
    public byte[] RentFrameBuffer(int length)
    {
        while (pixelPool.TryTake(out var pooled))
            if (pooled.Length == length) return pooled;
        return new byte[length];
    }

    public void SubmitFrame(long t, long gameFrame, long tick, int width, int height, int sourceWidth, int sourceHeight,
        string deck, double readbackMilliseconds, byte[] rgba)
    {
        lock (writeLock)
        {
            if (stopping) return;
            Interlocked.Increment(ref queuedFrames);
            Interlocked.Increment(ref framesCaptured);
            frames.Enqueue(new(t, frameSequence++, gameFrame, tick, width, height, sourceWidth, sourceHeight, deck, readbackMilliseconds, rgba));
        }
        wake.Set();
    }

    private void WriteLoop()
    {
        var encoder = new ImageWriter();
        var jpeg = new MemoryStream(1 << 16);
        var lastFlush = Stopwatch.GetTimestamp();
        while (true)
        {
            var finishing = stopping;
            wake.WaitOne(100);
            try
            {
                while (records.TryDequeue(out var record))
                {
                    Interlocked.Add(ref queuedBytes, -record.Bytes.Length);
                    files[(int)record.Stream].Write(record.Bytes);
                    written[(int)record.Stream]++;
                }
                while (frames.TryDequeue(out var frame))
                {
                    Interlocked.Decrement(ref queuedFrames);
                    var began = Stopwatch.GetTimestamp();
                    jpeg.SetLength(0);
                    encoder.WriteJpg(frame.Pixels, frame.Width, frame.Height, ColorComponents.RedGreenBlueAlpha, jpeg, ScreenQuality);
                    if (pixelPool.Count < FrameQueueLimit + 2) pixelPool.Add(frame.Pixels);
                    // The file position, not a running total, locates the frame: after a failed write the stream's
                    // position still says where the next image will land.
                    var offset = video.Position;
                    video.Write(jpeg.GetBuffer(), 0, (int)jpeg.Length);
                    // The JPEG reaches the file before its index line can, so a killed process never leaves an
                    // index entry pointing past the end of screen.mjpeg.
                    video.Flush();
                    videoBytes = video.Position;
                    var encode = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                    var line = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                    {
                        t = frame.T, f = frame.GameFrame, k = frame.Tick, e = "frame", seq = frame.Sequence, offset,
                        bytes = jpeg.Length, w = frame.Width, h = frame.Height, src_w = frame.SourceWidth, src_h = frame.SourceHeight,
                        deck = frame.Deck, readback_ms = Math.Round(frame.ReadbackMilliseconds, 3), encode_ms = Math.Round(encode, 3)
                    }) + "\n");
                    files[(int)Stream.Screen].Write(line);
                    written[(int)Stream.Screen]++;
                    framesWritten++;
                }
                if (finishing || Stopwatch.GetElapsedTime(lastFlush) >= FlushInterval)
                {
                    video.Flush();
                    foreach (var file in files) file.Flush();
                    lastFlush = Stopwatch.GetTimestamp();
                }
            }
            // The writer never throws: an exception on this thread would reach the crash handler and end play.
            catch (Exception error)
            {
                AddWriterError(error);
                if (error is ObjectDisposedException) return;
            }
            if (finishing && records.IsEmpty && frames.IsEmpty) return;
        }
    }

    // Stop recording, drain everything to disk, hash the files and replace the manifest. Safe to call from
    // the game thread, an exit handler or a crash handler; only the first call has an effect, and it never throws.
    // If the writer cannot drain in time, the manifest stays "running" with the requested status, so the
    // launcher seals the session from disk after the process ends.
    public void Seal(string status, int? exitCode, Action<JsonObject>? describe = null, string? error = null)
    {
        lock (sealLock)
        {
            if (sealedSession) return;
            sealedSession = true;
            try { SealLocked(status, exitCode, describe, error); }
            catch (Exception failure) { Console.Error.WriteLine($"FarClaim deep probe could not seal {directory}: {failure.Message}"); }
        }
    }

    private void SealLocked(string status, int? exitCode, Action<JsonObject>? describe, string? error)
    {
        try { describe?.Invoke(manifest); }
        catch (Exception failure) { manifest["seal_describe_error"] = failure.Message; }
        // A crash handler runs while the crashing thread still holds the locks it held at the throw, which can
        // include writeLock. Wait for it only briefly; stopping is volatile, so setting it unlocked still stops
        // new records, at the cost of possibly losing one that was being queued.
        var locked = Monitor.TryEnter(writeLock, TimeSpan.FromSeconds(2));
        try
        {
            if (locked) WriteLocked(Stream.Clock, "anchor", -1, -1, AnchorFields("seal"));
            else manifest["write_lock_timeout"] = true;
            stopping = true;
        }
        finally { if (locked) Monitor.Exit(writeLock); }
        wake.Set();
        if (error != null) manifest["error"] = error;
        var drained = Thread.CurrentThread != writer && writer.Join(TimeSpan.FromSeconds(10));
        if (!drained)
        {
            manifest["writer_timeout"] = true;
            manifest["seal_requested"] = status;
            manifest["exit_code"] = exitCode;
            WriteManifest();
            return;
        }
        CloseFiles();
        manifest["status"] = status;
        manifest["exit_code"] = exitCode;
        manifest["ended_utc"] = DateTime.UtcNow.ToString("O");
        manifest["duration_s"] = Math.Round(Now() / 1e6, 3);
        manifest["sealed_by"] = "game";
        var screen = (JsonObject)manifest["screen"]!;
        screen["frames_captured"] = Interlocked.Read(ref framesCaptured);
        screen["frames_written"] = framesWritten;
        screen["frames_dropped_queue_full"] = Interlocked.Read(ref framesDropped);
        screen["bytes"] = videoBytes;
        var streams = new JsonObject();
        for (var i = 0; i < StreamFiles.Length; i++)
            streams[StreamFiles[i]] = new JsonObject { ["records"] = written[i], ["dropped_queue_full"] = Interlocked.Read(ref dropped[i]) };
        manifest["streams"] = streams;
        manifest["events_dropped_total"] = dropped.Sum();
        lock (writerErrors)
            if (writerErrors.Count > 0) manifest["writer_errors"] = new JsonArray(writerErrors.Select(e => (JsonNode)e!).ToArray());
        manifest["files"] = HashSession(directory);
        WriteManifest();
    }

    private void CloseFiles()
    {
        foreach (var file in files.Append(video))
        {
            if (file is null) continue;
            try { file.Flush(flushToDisk: true); file.Dispose(); }
            catch (Exception failure) { AddWriterError(failure); }
        }
    }

    private void AddWriterError(Exception error)
    {
        lock (writerErrors) if (writerErrors.Count < 20) writerErrors.Add($"{error.GetType().Name}: {error.Message}");
    }

    private void WriteManifest() => WriteManifest(directory, manifest);

    private static void WriteManifest(string directory, JsonObject manifest)
    {
        var path = Path.Combine(directory, "manifest.json");
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, manifest, new JsonSerializerOptions { WriteIndented = true });
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }

    private static JsonObject HashSession(string directory)
    {
        var hashes = new JsonObject();
        foreach (var path in System.IO.Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            // The launcher keeps appending to its log after the game seals, so a hash of it would go stale.
            if (name is "manifest.json" or "manifest.json.tmp" or LauncherLog) continue;
            hashes[name] = new JsonObject { ["bytes"] = new FileInfo(path).Length, ["sha256"] = HashFile(path) };
        }
        return hashes;
    }

    // Null when the file is missing or cannot be read.
    public static string? HashFile(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexStringLower(SHA256.HashData(stream));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // Seal a session whose process ended without sealing (killed, native crash, power loss). Drops a trailing
    // partial line from each NDJSON stream, cuts screen.ndjson back to frames wholly inside screen.mjpeg and
    // screen.mjpeg back to the last indexed frame, counts what is left and records the launcher's exit status.
    // Lines that do not parse are kept and counted. Returns false when the manifest is already sealed.
    public static bool SealInterrupted(string directory, int exitCode)
    {
        directory = Path.GetFullPath(directory);
        var path = Path.Combine(directory, "manifest.json");
        if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject manifest) throw new InvalidDataException("manifest.json is not an object.");
        if ((string?)manifest["status"] != "running") return false;
        var streams = new JsonObject();
        var trimmed = new JsonObject();
        var mjpeg = Path.Combine(directory, "screen.mjpeg");
        var mjpegLength = File.Exists(mjpeg) ? new FileInfo(mjpeg).Length : 0;
        long lastT = 0, videoEnd = 0, frameCount = 0;
        var indexed = false;
        foreach (var name in StreamFiles)
        {
            var file = Path.Combine(directory, name);
            if (!File.Exists(file)) continue;
            var cut = TrimPartialLine(file);
            if (name == "screen.ndjson") indexed = true;
            long count = 0, unparsable = 0, position = 0, keepBytes = -1;
            foreach (var line in File.ReadLines(file))
            {
                var lineStart = position;
                position += Encoding.UTF8.GetByteCount(line) + 1;
                JsonDocument record;
                try { record = JsonDocument.Parse(line); }
                catch (JsonException) { count++; unparsable++; continue; }
                using (record)
                {
                    var root = record.RootElement;
                    if (root.ValueKind != JsonValueKind.Object) { count++; unparsable++; continue; }
                    if (name == "screen.ndjson")
                    {
                        // A frame whose location cannot be read cannot be trusted, nor can any after it.
                        var end = root.TryGetProperty("offset", out var offset) && offset.TryGetInt64(out var start) &&
                            root.TryGetProperty("bytes", out var bytes) && bytes.TryGetInt64(out var size) && start >= 0 && size >= 0
                            ? start + size : long.MaxValue;
                        // Offsets only grow, so the first frame past the end of the video starts the cut.
                        if (end > mjpegLength) { keepBytes = lineStart; break; }
                        frameCount++;
                        videoEnd = end;
                    }
                    count++;
                    if (root.TryGetProperty("t", out var t) && t.TryGetInt64(out var value)) lastT = Math.Max(lastT, value);
                }
            }
            if (keepBytes >= 0)
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Write);
                cut += stream.Length - keepBytes;
                stream.SetLength(keepBytes);
            }
            if (cut > 0) trimmed[name] = cut;
            streams[name] = new JsonObject { ["records"] = count, ["dropped_queue_full"] = null };
            if (unparsable > 0) ((JsonObject)streams[name]!)["unparsable_lines"] = unparsable;
        }
        // Without its index the video cannot be checked, so it is kept whole.
        if (indexed && mjpegLength > videoEnd)
        {
            trimmed["screen.mjpeg"] = mjpegLength - videoEnd;
            using var stream = new FileStream(mjpeg, FileMode.Open, FileAccess.Write);
            stream.SetLength(videoEnd);
        }
        manifest["status"] = "interrupted";
        manifest["exit_code"] = exitCode;
        manifest["sealed_by"] = "launcher";
        manifest["ended_utc"] = null;
        manifest["last_record_t"] = lastT;
        manifest["duration_s"] = Math.Round(lastT / 1e6, 3);
        manifest["streams"] = streams;
        manifest["trimmed_partial_bytes"] = trimmed;
        manifest["note"] = manifest["writer_timeout"] is not null
            ? "The game asked to seal this session but its writer did not drain within 10 s. Records still queued then were " +
              "lost, possibly more than the last 0.5 s, and drop counters are unknown (null)."
            : "The game did not seal this session. In-memory records from the last flush interval (up to 0.5 s) " +
              "were lost and drop counters are unknown (null).";
        if (manifest["screen"] is JsonObject screen) { screen["frames_written"] = frameCount; screen["bytes"] = indexed ? videoEnd : mjpegLength; }
        // The campaign keeps its last autosave; record which one, without reading the simulation.
        if ((string?)manifest["save"]?["path"] is { } save && File.Exists(save))
            manifest["save_at_end"] = DescribeSaveFile(save);
        manifest["files"] = HashSession(directory);
        WriteManifest(directory, manifest);
        return true;
    }

    // The save file as it is on disk, read without touching the simulation.
    public static JsonObject DescribeSaveFile(string save) => new()
    {
        ["when"] = "end", ["path"] = save, ["bytes"] = new FileInfo(save).Length, ["sha256"] = HashFile(save),
        ["written_utc"] = File.GetLastWriteTimeUtc(save).ToString("O")
    };

    private static long TrimPartialLine(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite);
        var length = stream.Length;
        if (length == 0) return 0;
        var end = length;
        var one = new byte[1];
        while (end > 0)
        {
            stream.Position = end - 1;
            stream.ReadExactly(one);
            if (one[0] == (byte)'\n') break;
            end--;
        }
        if (end == length) return 0;
        stream.SetLength(end);
        return length - end;
    }
}

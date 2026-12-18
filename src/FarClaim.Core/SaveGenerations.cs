using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FarClaim.Core;

// One immutable numbered save beside a slot. Readable is false when the file is truncated, unparsable,
// fails validation or no longer matches its own stamped digest; Problem then says why.
public sealed record SaveGeneration(long Number, long Tick, string Digest, string Path, bool Readable, string? Problem);

// The stamp written ahead of the envelope: {"Generation":n,"Tick":t,"Digest":"…","Version":…,"State":…}.
// Readers that predate it skip the three unknown properties, so stamped files stay loadable by older builds
// and the save version does not change.
internal readonly record struct SaveStamp(long Generation, long Tick, string Digest);

public sealed partial class Campaign
{
    // Each slot keeps its primary, the .bak copy of the previous primary, and this many numbered generations.
    public const int SaveGenerationsKept = 3;
    private const int SaveStampBytes = 512;

    // A primary with no readable stamp was written by an older build or by hand, so it ranks above every
    // stamped file: it is the last thing anyone published to the slot.
    private const long UnstampedPrimaryRank = long.MaxValue;

    public static bool HasSave(string path) => File.Exists(path) || File.Exists(path + ".bak") ||
        GenerationFiles(Path.GetFullPath(path)).Any();

    public static string SaveGenerationPath(string path, long number) => Path.GetFullPath(path) + ".g" + number;

    // Newest first. Every file is read and validated, so call this when a player opens the list, not per frame.
    public static IReadOnlyList<SaveGeneration> ListSaveGenerations(string path)
    {
        var list = new List<SaveGeneration>();
        foreach (var (number, file) in GenerationFiles(Path.GetFullPath(path)).OrderByDescending(entry => entry.Number))
        {
            SaveStamp? stamp;
            string? problem = null;
            try
            {
                var valid = TryRead(file, out _, out var bytes, out problem);
                stamp = valid ? ReadHeaderStamp(bytes!) : ReadStampFromFile(file);
                if (!valid) problem ??= "Unreadable.";
                else if (stamp?.Generation != number) problem = "Its stamp names another generation.";
            }
            catch (Exception error) when (error is NewerCampaignSaveException or DataPackMismatchException)
            {
                stamp = ReadStampFromFile(file);
                problem = error.Message;
            }
            list.Add(new(number, stamp?.Tick ?? -1, stamp?.Digest ?? "", file, problem is null, problem));
        }
        return list;
    }

    // Opens one numbered generation. Saving afterwards publishes a new, higher number, so restoring an
    // older generation never overwrites the newer ones still on disk.
    public static LoadResult OpenSaveGeneration(string path, long number)
    {
        var file = SaveGenerationPath(path, number);
        if (!File.Exists(file)) throw new InvalidDataException($"Generation {number} is no longer on disk.");
        if (!TryRead(file, out var campaign, out var bytes, out var problem))
            throw new InvalidDataException($"Generation {number} is unreadable. {problem}");
        if (ReadHeaderStamp(bytes!)?.Generation != number)
            throw new InvalidDataException($"Generation {number} carries another generation's stamp.");
        return new(campaign!, file, false, number);
    }

    // Tries the slot's candidates newest first and returns the first that validates. Recovered is set when a
    // newer candidate was skipped, and Skipped names it for the player.
    private static LoadResult OpenNewestGeneration(string path)
    {
        var file = Path.GetFullPath(path);
        var candidates = new List<(long Rank, int Order, string Path, long Generation)>();
        if (File.Exists(file))
        {
            var stamp = ReadStampFromFile(file);
            candidates.Add((stamp?.Generation ?? UnstampedPrimaryRank, 0, file, stamp?.Generation ?? 0));
        }
        foreach (var (number, generation) in GenerationFiles(file)) candidates.Add((number, 1, generation, number));
        var backup = file + ".bak";
        if (File.Exists(backup))
        {
            var stamp = ReadStampFromFile(backup);
            candidates.Add((stamp?.Generation ?? -1, 2, backup, stamp?.Generation ?? 0));
        }
        if (candidates.Count == 0) throw new InvalidDataException("No readable primary or backup campaign was found.");
        candidates.Sort((a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : a.Order.CompareTo(b.Order));

        var newest = candidates[0];
        foreach (var candidate in candidates)
        {
            if (!TryRead(candidate.Path, out var campaign, out var bytes, out _)) continue;
            if (candidate.Order == 1 && ReadHeaderStamp(bytes!)?.Generation != candidate.Generation) continue;
            var recovered = candidate.Rank < newest.Rank;
            var skipped = !recovered ? null : newest.Rank == UnstampedPrimaryRank ? "the primary save" :
                $"generation {newest.Generation}";
            return new(campaign!, candidate.Path, recovered, candidate.Generation, skipped);
        }
        throw new InvalidDataException("No readable primary or backup campaign was found.");
    }

    private static IEnumerable<(long Number, string Path)> GenerationFiles(string file)
    {
        var directory = Path.GetDirectoryName(file)!;
        if (!Directory.Exists(directory)) yield break;
        var prefix = Path.GetFileName(file) + ".g";
        foreach (var candidate in Directory.EnumerateFiles(directory, prefix + "*"))
        {
            var suffix = Path.GetFileName(candidate)[prefix.Length..];
            if (suffix.Length is > 0 and <= 18 && suffix.All(char.IsAsciiDigit) && suffix[0] != '0' &&
                long.TryParse(suffix, out var number))
                yield return (number, candidate);
        }
    }

    // The next number is one past anything the slot has stamped, so numbers only ever increase, even after a
    // player restores an older generation.
    private static long NextSaveGeneration(string file, byte[]? previous, SaveStamp? header, SaveStamp? backupStamp)
    {
        var highest = 0L;
        foreach (var (number, _) in GenerationFiles(file)) highest = Math.Max(highest, number);
        // Even a damaged primary can carry a number beyond the short ranking header.
        if (previous is not null && ReadStamp(previous) is { } primary) highest = Math.Max(highest, primary.Generation);
        if (header is { } current) highest = Math.Max(highest, current.Generation);
        if (backupStamp is { } backup) highest = Math.Max(highest, backup.Generation);
        return highest + 1;
    }

    private static byte[] StampSave(CampaignSnapshot snapshot, long generation)
    {
        var body = snapshot.Bytes;
        if (body.Length < 2 || body[0] != (byte)'{') throw new InvalidDataException("Campaign snapshot is not an object.");
        var digest = Convert.ToHexString(SHA256.HashData(body));
        var prefix = Encoding.UTF8.GetBytes($"{{\"Generation\":{generation},\"Tick\":{snapshot.Tick},\"Digest\":\"{digest}\",");
        var stamped = new byte[prefix.Length + body.Length - 1];
        prefix.CopyTo(stamped, 0);
        body.AsSpan(1).CopyTo(stamped.AsSpan(prefix.Length));
        if (stamped.Length > MaximumSaveBytes) throw new InvalidDataException("Campaign is too large to save.");
        return stamped;
    }

    // Writes the stamped bytes under their committed generation name, then drops the oldest beyond the limit.
    // The name is only taken by a complete, flushed file: a crash leaves at most a stray .pending file.
    private static void PublishGeneration(string file, long generation, byte[] stamped)
    {
        var target = file + ".g" + generation;
        var pending = Path.Combine(Path.GetDirectoryName(file)!, $".farclaim-{Guid.NewGuid():N}.generation");
        try
        {
            WriteExact(pending, stamped);
            File.Move(pending, target, overwrite: false);
        }
        finally
        {
            if (File.Exists(pending)) File.Delete(pending);
        }
        foreach (var (_, stale) in GenerationFiles(file).OrderByDescending(entry => entry.Number).Skip(SaveGenerationsKept))
        {
            try { File.Delete(stale); }
            catch (IOException) { } // A reader holding the file open keeps it until the next save prunes again.
            catch (UnauthorizedAccessException) { }
        }
    }

    // A stamped file must decode to the tick and digest it was published with. This catches damage that still
    // parses, such as a changed digit inside the state.
    private static string? CheckStamp(ReadOnlySpan<byte> bytes, Campaign campaign)
    {
        if (ReadStamp(bytes) is not { } stamp)
        {
            using var document = JsonDocument.Parse(bytes.ToArray());
            var root = document.RootElement;
            return root.TryGetProperty("Generation", out _) || root.TryGetProperty("Digest", out _) ||
                root.TryGetProperty("Tick", out _) ? "Incomplete generation stamp." : null;
        }
        if (stamp.Tick != campaign.State.Tick) return $"Stamped tick {stamp.Tick:N0}, state tick {campaign.State.Tick:N0}.";
        return stamp.Digest == campaign.Digest() ? null : "Contents differ from its saved digest.";
    }

    private static SaveStamp? ReadHeaderStamp(byte[] bytes) =>
        ReadStamp(bytes.AsSpan(0, Math.Min(bytes.Length, SaveStampBytes)));

    private static SaveStamp? ReadStampFromFile(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, bufferSize: 1);
            Span<byte> header = stackalloc byte[SaveStampBytes];
            var count = file.ReadAtLeast(header, header.Length, false);
            return ReadStamp(header[..count]);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static SaveStamp? ReadStamp(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var reader = new Utf8JsonReader(bytes, isFinalBlock: false, default);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;
            long? generation = null, tick = null;
            string? digest = null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1)
            {
                if (reader.ValueTextEquals("Generation"u8))
                    generation = reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var g) ? g : null;
                else if (reader.ValueTextEquals("Tick"u8))
                    tick = reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var t) ? t : null;
                else if (reader.ValueTextEquals("Digest"u8))
                    digest = reader.Read() && reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                else break; // The stamp only ever precedes Version and State.
            }
            return generation is > 0 && tick is >= 0 && digest is { Length: 64 } ? new(generation.Value, tick.Value, digest) : null;
        }
        catch (JsonException) { return null; }
        catch (InvalidOperationException) { return null; }
    }
}

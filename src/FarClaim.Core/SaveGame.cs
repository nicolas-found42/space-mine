using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace FarClaim.Core;

// Generation is the stamped number of the file that loaded (0 for an unstamped save). Skipped names the newer
// candidate that failed to load when Recovered is set.
public readonly record struct LoadResult(Campaign Campaign, string Path, bool Recovered, long Generation = 0, string? Skipped = null);
internal enum SaveBoundary { PendingPrimaryFlushed, PendingBackupFlushed, BackupPublished, PrimaryPublished }
public sealed class CampaignSnapshot
{
    internal CampaignSnapshot(long tick, byte[] bytes) { Tick = tick; Bytes = bytes; }
    public long Tick { get; }
    internal byte[] Bytes { get; }
}
public sealed class NewerCampaignSaveException(int version)
    : IOException($"This campaign uses save version {version}. Open it with a newer Far Claim build.");

public sealed record ReplayCheckpoint(long Tick, ShipId Flagship, SectorId Sector, int Credits, Load HomeStock, string Digest)
{
    public static ReplayCheckpoint Snapshot(Campaign game) => new(game.State.Tick, game.Flagship.Id,
        game.Flagship.Sector, game.Credits, game.At(Catalog.Home).Port?.Stock ?? default, game.Digest());
}

public sealed record ReplaySegment(int Ticks, FlightInput Input, Command[] Commands, string? Capture = null,
    ActionResult[]? Results = null, ReplayCheckpoint? Checkpoint = null)
{
    public void VerifyResult(int index, ActionResult actual, long tick)
    {
        if (Results is null)
        {
            if (!actual.Ok) throw new InvalidDataException($"Rejected {Commands[index]} at tick {tick}: {actual.Message}");
            return;
        }
        if (Results[index] != actual)
            throw new InvalidDataException($"Command {index + 1} at tick {tick} ({Commands[index]}): expected {Results[index]}, observed {actual}.");
    }

    public void VerifyCheckpoint(Campaign game)
    {
        if (Checkpoint is null) return;
        var observed = ReplayCheckpoint.Snapshot(game);
        if (observed != Checkpoint)
        {
            var field = observed.Tick != Checkpoint.Tick ? $"Tick ({observed.Tick} != {Checkpoint.Tick})" :
                observed.Flagship != Checkpoint.Flagship ? $"Flagship ({observed.Flagship.Value} != {Checkpoint.Flagship.Value})" :
                observed.Sector != Checkpoint.Sector ? $"Sector ({observed.Sector.Value} != {Checkpoint.Sector.Value})" :
                observed.Credits != Checkpoint.Credits ? $"Credits ({observed.Credits} != {Checkpoint.Credits})" :
                observed.HomeStock != Checkpoint.HomeStock ? $"HomeStock ({observed.HomeStock} != {Checkpoint.HomeStock})" :
                $"Digest ({observed.Digest[..12]} != {Checkpoint.Digest[..12]})";
            throw new InvalidDataException($"Replay mismatch at {Capture}: first divergent field {field}.");
        }
    }
}
public sealed record ReplayRecording(int Seed, ReplaySegment[] Segments, string FinalDigest, int Version = 0,
    byte[]? TickProof = null)
{
    public const int CurrentVersion = 2;
    public const int ProofSize = sizeof(ulong);
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    public void Write(string path)
    {
        using var writer = File.Create(path);
        JsonSerializer.Serialize(writer, this, Options);
    }

    public static ReplayRecording Read(string path)
    {
        using var reader = File.OpenRead(path);
        var replay = JsonSerializer.Deserialize<ReplayRecording>(reader, Options) ??
            throw new InvalidDataException("Replay recording is empty.");
        if (replay.Version is < 0 or > CurrentVersion || replay.Segments is null ||
            replay.Segments.Any(segment => segment is null || segment.Ticks < 0 || segment.Commands is null ||
                segment.Commands.Any(command => command is null) ||
                segment.Results is { } results && results.Length != segment.Commands.Length ||
                segment.Checkpoint is not null && (segment.Capture is null || segment.Ticks != 0)) ||
            replay.TickProof is { } checks && checks.LongLength != replay.Segments.Sum(segment => (long)segment.Ticks) * ProofSize)
            throw new InvalidDataException("Replay version, segment data or tick proof are invalid.");
        return replay;
    }

    public void VerifyTick(Campaign campaign, int segment)
    {
        if (TickProof is not { } checks) return;
        var tick = campaign.State.Tick;
        if (tick < 1 || tick > checks.Length / ProofSize)
            throw new InvalidDataException($"Replay ran past its tick proof at tick {tick:N0}.");
        var expected = BinaryPrimitives.ReadUInt64LittleEndian(checks.AsSpan((int)(tick - 1) * ProofSize, ProofSize));
        var actual = campaign.ReplayHash();
        if (expected != actual)
            throw new InvalidDataException($"Replay first diverged at tick {tick:N0}, segment {segment + 1:N0}, " +
                $"{campaign.Spec(campaign.Flagship.Sector).Name} / {campaign.Credits:N0} cr. Expected {expected:X16}, observed {actual:X16}.");
    }
}

public readonly record struct ReplayFrame(FlightInput Input, IReadOnlyList<Command>? Commands = null);

public sealed partial class Campaign
{
    // Version 13 stores the actual sector descriptions and positions alongside the lane graph.
    private const int SaveVersion = 13;
    private const int MaximumSaveBytes = 12 * 1024 * 1024;
    private static readonly JsonSerializerOptions SaveOptions = new()
    {
        IncludeFields = true,
        IgnoreReadOnlyProperties = true,
        MaxDepth = 32
    };

    private sealed record Envelope(int Version, CampaignState State);

    public byte[] Serialize()
    {
        TrimEconomyLedger();
        return JsonSerializer.SerializeToUtf8Bytes(new Envelope(SaveVersion, State), SaveOptions);
    }

    public string Digest()
    {
        TrimEconomyLedger();
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        HashEnvelope(hash);
        return Convert.ToHexString(hash);
    }

    private void HashEnvelope(Span<byte> hash)
    {
        using var buffer = new HashBuffer();
        using (var writer = new Utf8JsonWriter(buffer))
            JsonSerializer.Serialize(writer, new Envelope(SaveVersion, State), SaveOptions);
        buffer.Finish(hash);
    }

    // Feed completed UTF-8 chunks directly to SHA-256. A campaign never has to
    // retain a save-sized buffer between replay ticks or digest checks.
    private sealed class HashBuffer : IBufferWriter<byte>, IDisposable
    {
        private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private byte[] bytes = ArrayPool<byte>.Shared.Rent(16 * 1024);

        public void Advance(int count) => hash.AppendData(bytes.AsSpan(0, count));
        public void Finish(Span<byte> destination) => hash.GetHashAndReset(destination);
        public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            if (sizeHint > bytes.Length)
            {
                var larger = ArrayPool<byte>.Shared.Rent(sizeHint);
                ArrayPool<byte>.Shared.Return(bytes, clearArray: true);
                bytes = larger;
            }
            return bytes;
        }

        public void Dispose()
        {
            hash.Dispose();
            ArrayPool<byte>.Shared.Return(bytes, clearArray: true);
        }
    }

    // Names the first differing field by entity for fixtures and replay diagnosis. Both
    // campaigns are read without side effects; identical state returns "identical".
    public static string FirstDivergentField(Campaign expected, Campaign observed)
    {
        var left = JsonSerializer.SerializeToNode(expected.State, SaveOptions);
        var right = JsonSerializer.SerializeToNode(observed.State, SaveOptions);
        return DiffNode(left, right, "$") ?? "identical";
    }

    private static string? DiffNode(System.Text.Json.Nodes.JsonNode? left, System.Text.Json.Nodes.JsonNode? right, string path)
    {
        if (ReferenceEquals(left, right)) return null;
        if (left is null || right is null)
            return $"{path}: {(left?.ToJsonString() ?? "null")} != {(right?.ToJsonString() ?? "null")}";
        if (left is System.Text.Json.Nodes.JsonObject lo && right is System.Text.Json.Nodes.JsonObject ro)
        {
            foreach (var property in lo)
            {
                if (!ro.TryGetPropertyValue(property.Key, out var other) || other is null)
                {
                    if (property.Value is not null)
                        return $"{path}.{property.Key}: {property.Value.ToJsonString()} != missing";
                    continue;
                }
                if (DiffNode(property.Value, other, $"{path}.{property.Key}") is { } diff) return diff;
            }
            foreach (var property in ro)
                if (!lo.ContainsKey(property.Key) && property.Value is not null)
                    return $"{path}.{property.Key}: missing != {property.Value.ToJsonString()}";
            return null;
        }
        if (left is System.Text.Json.Nodes.JsonArray la && right is System.Text.Json.Nodes.JsonArray ra)
        {
            if (la.Count != ra.Count) return $"{path}.Count: {la.Count} != {ra.Count}";
            for (var i = 0; i < la.Count; i++)
                if (DiffNode(la[i], ra[i], $"{path}[{i}]") is { } diff) return diff;
            return null;
        }
        if (left.ToJsonString() == right.ToJsonString()) return null;
        return $"{path}: {left.ToJsonString()} != {right.ToJsonString()}";
    }

    public ulong ReplayHash()
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        HashEnvelope(hash);
        return BinaryPrimitives.ReadUInt64LittleEndian(hash);
    }

    public void Replay(IEnumerable<ReplayFrame> frames)
    {
        foreach (var frame in frames)
        {
            if (frame.Commands is not null)
                foreach (var command in frame.Commands) Execute(command);
            Step(frame.Input);
            ClearSignals();
        }
    }

    public static Campaign Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty || bytes.Length > MaximumSaveBytes) throw new InvalidDataException("Save size is invalid.");
        Envelope? envelope;
        try
        {
            RejectNewerVersion(ReadSaveVersion(bytes, complete: true));
            envelope = JsonSerializer.Deserialize<Envelope>(bytes, SaveOptions);
        }
        catch (JsonException error) { throw new InvalidDataException("Save file is unreadable.", error); }
        RejectNewerVersion(envelope?.Version);
        if (envelope is not { Version: > 0 and <= SaveVersion, State: not null })
            throw new InvalidDataException("Save version is unsupported.");
        RequireDataPack(envelope.State);
        Migrate(envelope.State, envelope.Version);
        Validate(envelope.State);
        return new(envelope.State);
    }

    public void Save(string path) => PublishSave(path, CaptureSave(), null);

    internal void Save(string path, Action<SaveBoundary>? observe) => PublishSave(path, CaptureSave(), observe);

    public CampaignSnapshot CaptureSave()
    {
        Validate(State);
        var bytes = Serialize();
        if (bytes.Length > MaximumSaveBytes) throw new InvalidDataException("Campaign is too large to save.");
        return new(State.Tick, bytes);
    }

    public static void PublishSave(string path, CampaignSnapshot snapshot) => PublishSave(path, snapshot, null);

    private static void PublishSave(string path, CampaignSnapshot snapshot, Action<SaveBoundary>? observe)
    {
        var file = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(file)!;
        Directory.CreateDirectory(directory);
        var backup = file + ".bak";
        SaveStamp? backupStamp = null;
        if (File.Exists(backup))
        {
            using var priorBackup = File.OpenRead(backup);
            backupStamp = CheckVersionHeader(priorBackup);
        }
        var hasPrevious = TryRead(file, out _, out var previous);
        var header = hasPrevious ? ReadHeaderStamp(previous!) : ReadStampFromFile(file);
        var generation = NextSaveGeneration(file, previous, header, backupStamp);
        var stamped = StampSave(snapshot, generation);

        var pending = Path.Combine(directory, $".farclaim-{Guid.NewGuid():N}.pending");
        var pendingBackup = pending + ".bak";
        try
        {
            WriteExact(pending, stamped);
            observe?.Invoke(SaveBoundary.PendingPrimaryFlushed);
            if (hasPrevious)
            {
                WriteExact(pendingBackup, previous!);
                observe?.Invoke(SaveBoundary.PendingBackupFlushed);
                File.Move(pendingBackup, backup, overwrite: true);
                observe?.Invoke(SaveBoundary.BackupPublished);
            }
            File.Move(pending, file, overwrite: true);
            observe?.Invoke(SaveBoundary.PrimaryPublished);
            PublishGeneration(file, generation, stamped);
        }
        finally
        {
            if (File.Exists(pending)) File.Delete(pending);
            if (File.Exists(pendingBackup)) File.Delete(pendingBackup);
        }
    }

    private static void WriteExact(string path, byte[] bytes)
    {
        using var writer = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        writer.Write(bytes);
        writer.Flush(flushToDisk: true);
    }

    // Loads the newest readable of the primary, the numbered generations and the backup (SaveGenerations.cs).
    public static LoadResult Open(string path) => OpenNewestGeneration(path);

    private static bool TryRead(string path, out Campaign? campaign, out byte[]? bytes) =>
        TryRead(path, out campaign, out bytes, out _);

    private static bool TryRead(string path, out Campaign? campaign, out byte[]? bytes, out string? problem)
    {
        campaign = null;
        bytes = null;
        problem = null;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length is < 1 or > MaximumSaveBytes)
            {
                CheckVersionHeader(file);
                problem = file.Length < 1 ? "The file is empty." : "The file is too large.";
                return false;
            }
            bytes = new byte[checked((int)file.Length)];
            file.ReadExactly(bytes);
            campaign = Deserialize(bytes);
            problem = CheckStamp(bytes, campaign);
            if (problem is null) return true;
            campaign = null;
            return false;
        }
        catch (DataPackMismatchException) { throw; }
        catch (NewerCampaignSaveException) { throw; }
        catch (IOException error) { problem = error.Message; return false; }
        catch (InvalidDataException error) { problem = error.Message; return false; }
        catch (UnauthorizedAccessException error) { problem = error.Message; return false; }
    }

    private static SaveStamp? CheckVersionHeader(Stream file)
    {
        // Far Claim writes the version before its state. Inspect the header even when the payload is oversized.
        Span<byte> header = stackalloc byte[4096];
        var count = file.ReadAtLeast(header, header.Length, false);
        try
        {
            var version = ReadSaveVersion(header[..count], complete: false);
            if (version is null && count < file.Length && file.Length <= MaximumSaveBytes)
            {
                var bytes = new byte[checked((int)file.Length)];
                header[..count].CopyTo(bytes);
                file.ReadExactly(bytes.AsSpan(count));
                version = ReadSaveVersion(bytes, complete: true);
            }
            RejectNewerVersion(version);
        }
        catch (JsonException) { } // A malformed header is treated as corruption by the ordinary reader.
        return ReadStamp(header[..Math.Min(count, SaveStampBytes)]);
    }

    private static int? ReadSaveVersion(ReadOnlySpan<byte> bytes, bool complete)
    {
        var reader = new Utf8JsonReader(bytes, complete, default);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;
        while (reader.Read())
        {
            if (reader is { TokenType: JsonTokenType.PropertyName, CurrentDepth: 1 } && reader.ValueTextEquals("Version"u8))
                return reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var version)
                    ? version : null;
        }
        return null;
    }

    private static void RejectNewerVersion(int? version)
    {
        if (version is { } number && number > SaveVersion) throw new NewerCampaignSaveException(number);
    }

    private static bool Nonnegative(Load load) => load.Ore is >= 0 and <= 10000 && load.Silica is >= 0 and <= 10000 &&
        load.Ice is >= 0 and <= 10000 && load.Alloy is >= 0 and <= 10000 &&
        load.Cells is >= 0 and <= 10000 && load.Relics is >= 0 and <= 10000;

    private static bool Finite(Vector2 position) => float.IsFinite(position.X) && float.IsFinite(position.Y);

    private static bool ValidPressure(MarketPressure entry, int range, long tick) =>
        entry.Tick >= 0 && entry.Tick <= tick && double.IsFinite(entry.Pressure) && Math.Abs(entry.Pressure) <= range;

    private static bool ValidTelemetry(CampaignTelemetry? telemetry)
    {
        if (telemetry is null || telemetry.Sectors is not { Length: Catalog.SectorCount } ||
            telemetry.Vessels is not { Length: MaximumShips } || telemetry.VesselCount is < 0 or > MaximumShips ||
            telemetry.Diplomacy?.Length != Catalog.Banners.Length * Catalog.Banners.Length)
            return false;

        foreach (var sector in telemetry.Sectors)
            if (sector.PeakRocks is < 0 or > MaximumRocks) return false;
        return true;
    }

    // Older saves shared the same envelope and simply lack fields added later; restore their defaults
    // before validation so removed courier/warrant/victory-track payloads cannot destabilise a load.
    private static void Migrate(CampaignState state, int version)
    {
        // Older saves shared the same envelope and simply lack fields added later.
        if (version < 10)
        {
            if (state.Strategic is { } strategy)
            {
                if (strategy.WarExhaustion is not { Length: 4 }) strategy.WarExhaustion = new int[4];
                if (strategy.TruceUntilTick is not { Length: 4 }) strategy.TruceUntilTick = new long[4];
                strategy.VassalTributePercent ??= [];
                strategy.CommercialInfluence ??= [];
                strategy.RaiderHeat ??= [];
                strategy.LimitOrders ??= [];
                strategy.PriceHistory ??= [];
                strategy.MoonDrillSectors ??= [];
            }
            if (state.Endgame is { } endgame)
            {
                endgame.AffectedSectors ??= [];
                endgame.Megastructures ??= [];
            }
        }
        if (version < 12) MigrateToVersion12(state);
        if (version <= 12 && state.Sectors is { Count: 12 } && Catalog.SectorCount > 12)
            MigrateClassicTwelveSectorWorld(state);
    }

    // Saves written before the 100-sector catalog contain only the twelve classic sectors.
    // Rebuild the appended frontier deterministically from the same seed, keeping every saved
    // classic sector, ship, ledger entry and claim untouched.
    private static void MigrateClassicTwelveSectorWorld(CampaignState state)
    {
        var seed = state.Seed == 0 ? 41702 : state.Seed;
        var fresh = Campaign.Legacy(seed);
        var oldCount = state.Sectors.Count;
        var oldTelemetry = state.Telemetry.Sectors;
        var telemetry = new SectorTelemetry[Catalog.SectorCount];
        if (oldTelemetry is not null)
            Array.Copy(oldTelemetry, telemetry, Math.Min(oldTelemetry.Length, oldCount));
        var nextRock = Math.Max(1, state.NextRock);
        for (var i = oldCount; i < Catalog.SectorCount; i++)
        {
            var sector = fresh.State.Sectors[i];
            foreach (var rock in sector.Rocks)
                rock.Id = new(nextRock++);
            state.Sectors.Add(sector);
            telemetry[i] = fresh.State.Telemetry.Sectors[i];
        }
        state.NextRock = nextRock;
        state.Telemetry.Sectors = telemetry;
        if (state.Config is not { } config) return;
        // A smaller chart is deliberate. Adding visible descendants of an omitted root
        // would disconnect it, even though the original save was perfectly reachable.
        if (config.Uncharted is { Count: > 0 })
        {
            for (var id = oldCount; id < Catalog.SectorCount; id++)
            {
                config.Uncharted.Add(id);
                state.Sectors[id].Rocks.Clear();
            }
        }
        if (config.Lanes is { } lanes)
        {
            // Keep the exact original graph, including any ties between routes.
            if (lanes.Any(l => (uint)l.A >= oldCount || (uint)l.B >= oldCount))
                throw new InvalidDataException("Invalid classic lane endpoint.");
            foreach (var (a, b) in Catalog.Lanes)
                if (a.Value >= oldCount || b.Value >= oldCount)
                    lanes.Add(new(a.Value, b.Value));
        }
    }

    // Version 12 adds only nullable/defaulted state. Historical records keep their original
    // meaning; nothing is inferred by name and newly measured windows begin at migration.
    private static void MigrateToVersion12(CampaignState state)
    {
        if (state.Facts is { } facts)
        {
            facts.NextFactId = Math.Max(0, facts.NextFactId);
            facts.Recent ??= [];
            facts.RecentKeys ??= [];
            facts.LastSequence ??= new(StringComparer.Ordinal);
        }
        if (state.CharterRewards is { } rewards)
        {
            rewards.Claims ??= [];
            rewards.DeliveredFreightIds ??= [];
        }
    }

    private static bool ValidStrategic(StrategicDiplomacyState? strategy, long tick)
    {
        if (strategy is null) return true;
        if (!strategy.HasValidFrontierState(tick)) return false;
        if (strategy.MoonDrillSectors is null || strategy.MoonDrillSectors.Any(s => !Valid(new(s))) ||
            strategy.MoonDrillSectors.Distinct().Count() != strategy.MoonDrillSectors.Count)
            return false;
        if (strategy.WarExhaustion is not { Length: 4 } || strategy.TruceUntilTick is not { Length: 4 })
            return false;
        if (strategy.WarExhaustion.Any(value => value is < 0 or > 100) ||
            strategy.TruceUntilTick.Any(value => value < 0))
            return false;
        if (strategy.VassalTributePercent is null ||
            strategy.VassalTributePercent.Any(pair => !Enum.IsDefined((Banner)pair.Key) || pair.Key == (int)Banner.Freehold ||
                pair.Value is < 0 or > 100))
            return false;
        if (strategy.CommercialInfluence is null ||
            strategy.CommercialInfluence.Any(pair => !Valid(new(pair.Key)) || pair.Value is < 0 or > 100))
            return false;
        if (strategy.RaiderHeat is null ||
            strategy.RaiderHeat.Any(pair => !Valid(new(pair.Key)) || !float.IsFinite(pair.Value) || pair.Value is < 0 or > 100))
            return false;
        if (strategy.NextLimitOrderId < 0 || strategy.LimitOrders is null ||
            strategy.LimitOrders.Any(order => order is null ||
                !Valid(order.Sector) || !Enum.IsDefined(order.Material) ||
                order.LimitPrice <= 0 || order.UnitsRemaining < 0 || order.Id <= 0 || order.Id > strategy.NextLimitOrderId))
            return false;
        if (strategy.PriceHistory is null ||
            strategy.PriceHistory.Any(pair => string.IsNullOrEmpty(pair.Key) || pair.Value is null ||
                pair.Value.Any(quote => quote <= 0)))
            return false;
        return true;
    }

    private static bool ValidEndgame(EndgameState? endgame)
    {
        if (endgame is null) return true;
        if (!Enum.IsDefined(endgame.Crisis) || !Enum.IsDefined(endgame.Approach))
            return false;
        if (endgame.CrisisStage is < 0 or > 4 || endgame.SituationProgress is < 0 or > 100)
            return false;
        if (endgame.AffectedSectors is null ||
            endgame.AffectedSectors.Any(id => !Valid(new(id))) ||
            endgame.AffectedSectors.Distinct().Count() != endgame.AffectedSectors.Count)
            return false;
        if (endgame.Megastructures is null ||
            endgame.Megastructures.Any(project => project is null ||
                !Enum.IsDefined(project.Kind) || !Valid(project.Sector) ||
                project.LinkedSector is { } linked && (!Valid(linked) || linked == project.Sector) ||
                project.Stage is < 0 or > 3 || project.Kind == MegastructureKind.JumpGatePair && project.LinkedSector is null) ||
            endgame.Megastructures.Select(p => (p.Kind, p.Sector)).Distinct().Count() != endgame.Megastructures.Count)
            return false;
        return true;
    }

    private static void RequireDataPack(CampaignState state)
    {
        if (state.DataPack != Catalog.ActivePack?.Fingerprint) throw new DataPackMismatchException(state.DataPack);
    }

    private static void Validate(CampaignState state)
    {
        RequireDataPack(state);
        if (!Enum.IsDefined(state.Wing.Shape) || !Finite(state.Wing.Anchor))
            throw new InvalidDataException("Invalid escort formation.");
        if (state.PulseTarget is { Value: <= 0 } || !float.IsFinite(state.PulseEnergy) ||
            state.PulseEnergy is < 0 or >= 100 || (state.PulseTarget is null) != (state.PulseEnergy == 0) ||
            state.Progress.DroneMined < 0 || state.Progress.Condensed < 0 || state.Progress.Residue < 0 || state.Progress.CoresSplit < 0)
            throw new InvalidDataException("Invalid mining progress.");
        if (state.Tick < 0 || state.Random == 0 || state.NextYardProject < 1 || state.LatestFreightId < 0 || state.NextFitDoctrineId < 0 ||
            state.Sectors is not { Count: Catalog.SectorCount } || state.Factions is not { Count: 4 } ||
            state.Diplomacy is not { Count: 6 } || state.Ships is not { Count: > 0 and <= MaximumShips } ||
            state.Log is not { Count: <= 10 } || state.Shots is not { Count: <= ShotLimit } ||
            state.Progress?.Ratification is null || !ValidTelemetry(state.Telemetry))
            throw new InvalidDataException("Save has invalid campaign counts.");

        ValidateGovernance(state);
        ValidateDepotTenders(state);
        ValidateFleetOrders(state);
        if (!ValidCivicAccounts(state))
            throw new InvalidDataException("Invalid civic account totals.");
        if (!ValidFieldStores(state))
            throw new InvalidDataException("Invalid field stores.");
        ValidateShipSystems(state);
        if (!ValidCareerState(state) || !ValidCampaignArc(state) || !ValidRelief(state) || !ValidStanding(state) || !ValidSensorKits(state) || !ValidTollBatch(state) || !ValidSpareParts(state) || !ValidRenewingDeposits(state) || !IsValidEconomyLedger(state) || !ValidExpedition(state) || !ValidSettlementFacts(state.Facts, state) || !ValidCompanyRecord(state.CompanyRecord, state) || !ValidSensorNetwork(state) || !ValidRelicLab(state) || !ValidOpportunitySystems(state) || !ValidRequisitions(state) || !ValidCommercialSystems(state) || !ValidDiscoverySystems(state) || !ValidInstitutions(state) || !ValidPhaseTwoSystems(state) || !ValidPhaseThreeSystems(state) || !ValidPhaseFourSystems(state) || !ValidPhaseFiveSystems(state))
            throw new InvalidDataException("Invalid campaign progress, transactions or exploration data.");
        if (!ValidStrategic(state.Strategic, state.Tick))
            throw new InvalidDataException("Invalid strategic state.");
        if (!ValidEndgame(state.Endgame))
            throw new InvalidDataException("Invalid endgame state.");
        if (state.NextRaiderFleetId < 0 || state.NextRaiderSpawnTick < 0 ||
            state.RaiderFleets is { } raiderFleets && (raiderFleets.Count > RaiderFleetMaximum ||
                raiderFleets.Any(fleet => fleet is null || fleet.Id <= 0 || fleet.Id > state.NextRaiderFleetId ||
                    fleet.Id > int.MaxValue || !Enum.IsDefined(fleet.Banner) || fleet.Banner == Banner.Freehold ||
                    !Valid(fleet.Sector) || !Valid(fleet.Next) || fleet.TransitSeconds is < 0 or > RaiderFleetLaneSeconds ||
                    !Valid(fleet.Target) || fleet.Hull < 0 || fleet.MaximumHull <= 0 || fleet.Hull > fleet.MaximumHull ||
                    fleet.Loot < 0 || fleet.NextMoveTick < 0 || fleet.NextRaidTick < 0 ||
                    fleet.SpawnedTick < 0 || fleet.SpawnedTick > state.Tick) ||
                raiderFleets.Select(fleet => fleet.Id).Distinct().Count() != raiderFleets.Count))
            throw new InvalidDataException("Invalid raider flotilla state.");
        if (state.SectorFocusTargets is { } focus &&
            (focus.Count > Catalog.SectorCount ||
             focus.Any(pair => !Valid(new(pair.Key)) || pair.Value.Value < 1 || pair.Value.Value >= state.NextShip)))
            throw new InvalidDataException("Invalid focus targets.");
        if (state.Bookmarks is { } bookmarks &&
            (bookmarks.Count > 128 ||
             bookmarks.Any(bookmark => bookmark is null || bookmark.Id <= 0 || !Valid(bookmark.Sector) ||
                 string.IsNullOrWhiteSpace(bookmark.Label) || bookmark.Label.Length > 32 || !Finite(bookmark.Position)) ||
             bookmarks.Select(bookmark => bookmark.Id).Distinct().Count() != bookmarks.Count))
            throw new InvalidDataException("Invalid tactical bookmarks.");
        var rockIds = new HashSet<RockId>();
        var yardIds = new HashSet<YardProjectId>();
        for (var i = 0; i < state.Sectors.Count; i++)
        {
            var sector = state.Sectors[i];
            if (sector is null || sector.Id.Value != i || sector.Controller is { } banner && !Enum.IsDefined(banner) ||
                sector.DrillSurfaceStock is < 0 or > DrillBinCapacity ||
                sector.CivilianSpend < 0 || sector.ControlSeconds is < 0 or > Campaign.MaximumClaimStrength || sector.HostileSeconds is < 0 or > 30 ||
                sector.Jurisdiction is null || sector.Jurisdiction.SupplyGraceSeconds is < 0 or > Campaign.ClaimSupplyGraceSeconds + 1 ||
                sector.Jurisdiction.SoleHoldSeconds is < 0 or > 3600 || sector.TradePressure is not { Count: <= 6 } || !ValidPressure(sector.LaborPressure, 2, state.Tick) ||
                sector.Rocks is not { Count: <= MaximumRocks } || sector.Flotsam is not { Count: <= MaximumDebris })
                throw new InvalidDataException("Save has invalid sector state.");
            foreach (var (material, pressure) in sector.TradePressure)
                if (!Enum.IsDefined(material) || !ValidPressure(pressure, 1, state.Tick))
                    throw new InvalidDataException("Save has invalid exchange pressure.");
            if (sector.Port is { } port && (!Enum.IsDefined(port.Owner) || !Enum.IsDefined(port.BatteryPolicy) || port.Level is < 1 or > 3 ||
                port.FrameOrigin is { } origin && !Enum.IsDefined(origin) ||
                (port.Facilities & ~(Facilities.Exchange | Facilities.Shipyard | Facilities.Depot | Facilities.Refinery |
                    Facilities.Battery | Facilities.Relay)) != 0 || port.Funds < 0 || port.HubEvidence < 0 ||
                !Nonnegative(port.Stock) || !Nonnegative(port.MarketStock) || (port.Stock.Total > port.WarehouseCapacity || port.MarketStock.Total > port.MarketCapacity) || port.Integrity is < 1 ||
                port.Integrity > port.MaximumIntegrity || port.SupplySeconds is < 0 or > 20 ||
                port.Processing is null || port.Processing.LastRefinedAt < -1 || port.Processing.LastRefinedAt > state.Tick ||
                !ValidStockHistory(port.Processing.StockHistory, state.Tick)))
                throw new InvalidDataException("Save has invalid port state.");
            if (sector.Port?.Build is { } build &&
                (!sector.Port.Has(Facility.Shipyard) || !Enum.IsDefined(build.Buyer) ||
                build.Buyer != sector.Port.Owner && build.Buyer != Banner.Freehold ||
                build.Id.Value < 1 || build.Id.Value >= state.NextYardProject || !yardIds.Add(build.Id) ||
                !Enum.IsDefined(build.Hull) || !Enum.IsDefined(build.Phase) || build.Price <= 0 || !Nonnegative(build.Materials) ||
                build.ExtraCopies is < 0 or > 9 || build.ExtraCopies > 0 && build.Design is null ||
                build.Design is { } plan && (DesignBlocker(build.Hull, plan) is not null ||
                    build.Price != DesignPrice(build.Hull, plan)) ||
                build.BlueprintME is < 0 or > 10 || build.BlueprintTE is < 0 or > 20 ||
                build.ReservedCopyRuns < 0 || build.ReservedCopyRuns > build.ExtraCopies + 1 ||
                build.ReservedCopyRuns > 0 && (build.Buyer != Banner.Freehold || build.BlueprintME != CopyMaterialEfficiency ||
                    build.BlueprintTE != CopyTimeEfficiency || state.Exploration?.Blueprints.Any(b => b.Hull == build.Hull) != true) ||
                build.Materials != HullInputs(build.Hull, build.Design, build.BlueprintME) ||
                build.WorkTarget != HullWork(build.Hull, build.Design, build.BlueprintTE) ||
                build.WorkTarget is < 1 or > 1000 || build.Work < 0 || build.Work > build.WorkTarget ||
                (build.Phase == YardPhase.AwaitingFunding && build.Work != 0) ||
                (build.Phase == YardPhase.ReadyToLaunch && build.Work != build.WorkTarget)))
                throw new InvalidDataException("Save has an invalid yard project.");
            if (sector.Deposit is { } tap && !ValidDeposit(state, tap))
                throw new InvalidDataException("Invalid deep deposit.");
            if (sector.Lift is { } lift && (lift.Started < 0 || lift.Started > state.Tick ||
                state.Strategic?.MoonDrillSectors.Contains(i) != true) ||
                sector.Rocks.Count(r => r is { Priority: true }) > 1)
                throw new InvalidDataException("Invalid lunar lift or mining probe.");
            foreach (var rock in sector.Rocks)
                if (rock is null || !Finite(rock.Position) || rock.Id.Value <= 0 || rock.Id.Value >= state.NextRock ||
                    !rockIds.Add(rock.Id) || (rock.Priority || rock.Lunar || rock.Bored) && !rock.Scanned ||
                    rock.CondenseTicks is < 0 or >= TicksPerSecond ||
                    rock.CondenseTicks != 0 && (!rock.Scanned || rock.Material != Material.Ice) ||
                    rock.NotchTicks is < 0 or >= SplitTicks || rock.Units <= 0 || rock.Grade is < 1 or > 4 || rock.TraceRemaining is < 0 or > 4 || !float.IsFinite(rock.Fracture) ||
                    rock.Body is { } body && (!body.Valid() || body.Extent > 210 || !body.Fits(rock)) ||
                    rock.Spoil is < 0 or > RockBody.Size * RockBody.Size || rock.Spoil > 0 && rock.Body == null ||
                    rock.SpoilShape is { } spoil && (rock.Body is not { } bored || spoil.Length != RockBody.Size ||
                        spoil.Where((bits, y) => bits >= 1u << RockBody.Size || (bits & bored.Rows[y]) != 0).Any()) ||
                    !Finite(rock.VaporOffset) || rock.VaporOffset.LengthSquared() > 1e6f ||
                    rock.AnchorCell is { } anchor && (rock.NotchTicks == 0 || rock.Body == null || anchor < 0 ||
                        !rock.Body.Solid(anchor % RockBody.Size, anchor / RockBody.Size)) ||
                    rock.Radius is < 1 or > 100 || !Enum.IsDefined(rock.Material))
                    throw new InvalidDataException("Save has invalid asteroid state.");
            foreach (var debris in sector.Flotsam)
                if (debris is null || !Finite(debris.Position) || !Finite(debris.Velocity) ||
                    debris.Body is { } shape && !shape.Valid() || debris.Units < 1 || debris.TicksLeft is < 1 or > 3600 || !Enum.IsDefined(debris.Material))
                    throw new InvalidDataException("Save has invalid salvage state.");
        }
        for (var i = 0; i < state.Factions.Count; i++)
            if (state.Factions[i] is not { Credits: >= 0 } faction || faction.Banner != (Banner)i)
                throw new InvalidDataException("Save has invalid balances.");
        if (!FactionProfile.Valid(state.Factions)) throw new InvalidDataException("Invalid house profile or repeated flag color.");
        var relations = new HashSet<(Banner, Banner)>();
        foreach (var pair in state.Diplomacy)
            if (pair is null || !Enum.IsDefined(pair.A) || !Enum.IsDefined(pair.B) || pair.A >= pair.B ||
                !Enum.IsDefined(pair.Status) || pair.TradeVolume is < 0 or > 100000 || !relations.Add((pair.A, pair.B)))
                throw new InvalidDataException("Save has invalid diplomacy.");

        var ships = new HashSet<ShipId>();
        var freight = new HashSet<FreightId>();
        var freightBuyers = new HashSet<SectorId>();
        var freightSuppliers = new HashSet<SectorId>();
        var flagship = false;
        if (state.Progress.LastRecovery is { } recovery && (recovery.At < 0 || recovery.At > state.Tick ||
            !Valid(recovery.LostAt) || !Valid(recovery.Refuge) || recovery.LostShip is not { Length: > 0 and <= 45 } ||
            recovery.CargoAboard is < 0 or > 60000))
            throw new InvalidDataException("Save has an invalid flagship recovery.");
        if (state.Progress.CorridorProof is { } proof && (!Enum.IsDefined(proof.Offer.Mode) || !Valid(proof.Offer.First) ||
            !Valid(proof.Offer.Second) || proof.Offer.First == proof.Offer.Second || proof.InHold is < 0 or > ProofLot ||
            proof.InDepot is < 0 or > ProofLot || proof.InHold + proof.InDepot > ProofLot ||
            proof.Carrier is { } courier && (courier.Value < 1 || courier.Value >= state.NextShip) ||
            proof.InHold > 0 && (proof.Carrier is not { } id ||
                !state.Ships.Any(ship => ship is not null && ship.Id == id && ship.Alive && ship.Cargo.Cells >= proof.InHold))))
            throw new InvalidDataException("Save has invalid proof cargo or endpoints.");
        foreach (var ship in state.Ships)
        {
            if (ship is null || ship.Id.Value <= 0 || ship.Id.Value >= state.NextShip || !ships.Add(ship.Id) ||
                !Enum.IsDefined(ship.Banner) || !Enum.IsDefined(ship.Hull) || !Enum.IsDefined(ship.Order.Duty) ||
                !Enum.IsDefined(ship.Order.Material) || !ship.Order.Autonomy.ValidFor(ship.Order) ||
                ship.Order.StockTarget is < 0 or > 250 ||
                ship.Order.StockTarget > 0 && ship.Order.Duty != Duty.Haul || !Enum.IsDefined(ship.Voyage) || !Valid(ship.Sector) ||
                ship.ToolsChangeTick < 0 || ship.ToolsChangeTick > state.Tick ||
                ship.WagesPaid < 0 || ship.CrewPaySeconds is < 0 or >= CrewPayIntervalSeconds ||
                ship.UnpaidOrder is { } unpaid && (!ship.CrewUnpaid || !Valid(unpaid.Source) || !Valid(unpaid.Destination) ||
                    !Enum.IsDefined(unpaid.Duty) || !Enum.IsDefined(unpaid.Material) || !unpaid.Autonomy.ValidFor(unpaid) ||
                    unpaid.StockTarget is < 0 or > 250 ||
                    unpaid.StockTarget > 0 && unpaid.Duty != Duty.Haul ||
                    unpaid.Ward is { } escort && (unpaid.Duty != Duty.Escort || escort == ship.Id ||
                        escort.Value < 1 || escort.Value >= state.NextShip)) ||
                ship.SuspendedOrder is { } suspended && (ship.Id == state.Flagship || !Valid(suspended.Source) ||
                    !Valid(suspended.Destination) || suspended.Duty == Duty.Standby || !Enum.IsDefined(suspended.Duty) ||
                    !Enum.IsDefined(suspended.Material) || !suspended.Autonomy.ValidFor(suspended) ||
                    suspended.StockTarget is < 0 or > 250 || suspended.StockTarget > 0 && suspended.Duty != Duty.Haul ||
                    suspended.Duty == Duty.Found ||
                    suspended.Ward is { } relief && (suspended.Duty != Duty.Escort || relief == ship.Id ||
                        relief.Value < 1 || relief.Value >= state.NextShip)) ||
                ship.LaneWaitSeconds < 0 || ship.LaneWaitKey < 0 ||
                ship.LaneWaitKey >= Catalog.SectorCount * Catalog.SectorCount ||
                ship.WardReadyTick < 0 || ship.Order.Ward is { } ward &&
                (ship.Order.Duty != Duty.Escort || ward == ship.Id || ward.Value < 1 || ward.Value >= state.NextShip) ||
                ship.Assault is { } siege && (ship.Order.Duty != Duty.Assault || !Valid(siege.Target) ||
                    !Enum.IsDefined(siege.Owner) || siege.DueAt < 0) ||
                ship.Withdrawal is { } withdrawal && (ship.Id == state.Flagship || !Valid(withdrawal.Yard) || !Valid(withdrawal.Hop) ||
                    !Enum.IsDefined(withdrawal.Phase) || withdrawal.ReadyAt < 0 || ship.Assault is not null) ||
                !Valid(ship.Next) || ship.ProspectingSector is { } prospect && !Valid(prospect) || !Valid(ship.Order.Source) || !Valid(ship.Order.Destination) ||
                !Finite(ship.Position) || !Finite(ship.Velocity) || !float.IsFinite(ship.Heading) ||
                !float.IsFinite(ship.TurnSpeed) || !float.IsFinite(ship.Heat) || !float.IsFinite(ship.HitPoints) ||
                ship.TravelTicks is < 0 or > TravelSpool || ship.DashCooldown is < 0 or > DashRecharge ||
                ship.VentTicks is < 0 or > VentDuration || ship.PointDefenceCooldown is < 0 or > PointDefenceRecharge ||
                !Enum.IsDefined(ship.Fault) || ship.FaultTicks is < 0 or > FaultMaximumTicks ||
                ship.Fault == Subsystem.None && (ship.FaultTicks != 0 || ship.FaultLasting) ||
                ship.Fault != Subsystem.None && ship.FaultTicks == 0 && !ship.FaultLasting || !float.IsFinite(ship.Shield) || ship.TransitSeconds is < 0 or > 20 ||
                ship.Fuel is < 0 or > 24 || !Nonnegative(ship.Cargo) || ship.Name is not { Length: > 0 and <= 45 } ||
                ship.Crew < 0 || ship.Crew > Catalog.Ship(ship.Hull).Crew || !ValidSections(ship))
                throw new InvalidDataException("Save has invalid ship state.");
            if (ship.Freight is { } contract && (contract.Id.Value < 1 || contract.Id.Value > state.LatestFreightId ||
                !freight.Add(contract.Id) || !ValidFreightTerms(contract.Terms) || contract.Deadline <= state.Tick ||
                !Enum.IsDefined(contract.Phase) || ship.Shipment is not null || !freightBuyers.Add(contract.Terms.Destination) ||
                contract.Phase == FreightPhase.AwaitingPickup && !freightSuppliers.Add(contract.Terms.Supplier) ||
                contract.Phase == FreightPhase.Loaded && ship.Cargo[contract.Terms.Material] < contract.Terms.Units))
                throw new InvalidDataException("Save has an invalid freight commitment.");
            if (ship.LastOneOffDelivery is { } delivery && (!Valid(delivery.Source) || !Valid(delivery.Destination) ||
                delivery.Source == delivery.Destination || !Enum.IsDefined(delivery.Material) || delivery.Units is < 1 or > OrderAutonomy.MaximumTons ||
                delivery.Payout < 0 || delivery.At < 0 || delivery.At > state.Tick))
                throw new InvalidDataException("Save has an invalid one-off delivery receipt.");
            if (ship.LastFreight is { } receipt && (receipt.Id.Value < 1 || receipt.Id.Value > state.LatestFreightId ||
                !ValidFreightTerms(receipt.Terms) || !Enum.IsDefined(receipt.Outcome) || receipt.At < 0 || receipt.At > state.Tick))
                throw new InvalidDataException("Save has an invalid freight receipt.");
            if (ship.Posting is { } posting && (ship.Id == state.Flagship || ship.Withdrawal is not null || ship.Freight is not null ||
                !Enum.IsDefined(posting.Offer.Duty) || !Valid(posting.Offer.Source) || !Valid(posting.Offer.Depot) ||
                posting.Offer.Source == posting.Offer.Depot || posting.Until < 0 || !Enum.IsDefined(posting.Offer.Material) ||
                posting.Offer.Hops is < 1 or > 24 || posting.Offer.Seconds is < 1 or > 90 || posting.Offer.SamplePay is < 0 or > 65 ||
                (posting.Offer.RequiredCertificate is { } postingCertificate && !Enum.IsDefined(postingCertificate)) ||
                posting.Offer.Duty == PostingDuty.AssayTender && posting.Offer.Survey is null ||
                posting.SampleAboard && (posting.Filed || ship.Cargo[posting.Offer.Material] == 0)))
                throw new InvalidDataException("Save has an invalid crew posting.");
            if (ship.LastPosting is { } service && (!Enum.IsDefined(service.Duty) || !Enum.IsDefined(service.Outcome) ||
                service.At < 0 || service.At > state.Tick)) throw new InvalidDataException("Save has an invalid service result.");
            if (DesignBlocker(ship.Hull, ship.Fit) is not null ||
                ship.ModuleWear is { } wear && (wear.Length != 8 || wear.Any(value => !float.IsFinite(value) || value is < 0 or > 100)))
                throw new InvalidDataException("Save has invalid tuning or module wear.");
            if (ship.Packed != default && (ship.Id != state.Flagship || !Nonnegative(ship.Packed) ||
                ship.Packed.Ore > 8 || ship.Packed.Ice > 8 || ship.Packed.Silica > 8 ||
                ship.Packed.Alloy != 0 || ship.Packed.Cells != 0 || ship.Packed.Relics != 0))
                throw new InvalidDataException("Invalid compressed cargo.");
            if (ship.Cargo.Total > ship.Capacity || ship.HitPoints > ship.MaximumHull || ship.Shield < 0 ||
                ship.Shield > ship.MaximumShield || ship.Heat is < 0 or > 100)
                throw new InvalidDataException("Save has an invalid ship capacity.");
            if (ship.Shipment is { } shipment && (!Valid(shipment.Origin) || !Valid(shipment.Destination) ||
                shipment.FuelHops is < 0 or > ShipmentExpirySeconds || shipment.WaitingSeconds is < 0 or > ShipmentExpirySeconds + 1 ||
                !Enum.IsDefined(shipment.Receiver) || !Enum.IsDefined(shipment.Material) || shipment.Units <= 0 ||
                ship.Cargo[shipment.Material] < shipment.Units || shipment.BuyCost < 0 || shipment.Payout < 0))
                throw new InvalidDataException("Save has an invalid shipment.");
            if (ship.Id == state.Flagship && ship.Alive && ship.Banner == Banner.Freehold) flagship = true;
        }
        if (state.Sectors.SelectMany(s => s.Flotsam).Count(item => item.Towed) > 1)
            throw new InvalidDataException("Multiple cargo tethers.");
        if (state.Exploration?.VaneSource is { } source && !Valid(source))
            throw new InvalidDataException("Unknown salvage origin.");
        foreach (var squad in state.Squadrons ?? [])
            if (squad is null || !Enum.IsDefined(squad.Crest) ||
                squad.LeadOfficer is { Value: <= 0 } lead && (state.Governance is null || lead.Value > state.Governance.NextOfficerId ||
                    !state.Governance.Officers.Any(o => o is not null && o.Id == lead)) ||
                squad.Replacements?.Any(pair => !squad.TargetHulls.ContainsKey(pair.Key) ||
                DesignBlocker(pair.Key, pair.Value) is not null) == true)
                throw new InvalidDataException("Save has invalid squadron replacements.");
        var designs = new HashSet<FitDoctrineId>();
        foreach (var design in state.FitDoctrines ?? [])
            if (design is null || design.Id.Value < 1 || design.Id.Value > state.NextFitDoctrineId ||
                !designs.Add(design.Id) || !Enum.IsDefined(design.Tag) || string.IsNullOrWhiteSpace(design.Name) || design.Name.Length > 32 ||
                DesignBlocker(design.Hull, design.Fit) is not null)
                throw new InvalidDataException("Save has an invalid ship design.");
        var undoShips = new HashSet<ShipId>();
        var maxSwap = Catalog.Modules.Sum(module => Catalog.Part(module).Price) + 8 * 35 +
            Catalog.ModulesForSlot(Slot.Gun).ToArray().Max(module => Catalog.Part(module).Price);
        foreach (var undo in state.RefitUndo ?? [])
            if (undo is null || !undoShips.Add(undo.Ship) || !Valid(undo.Yard) ||
                undo.Ship.Value < 1 || undo.Ship.Value >= state.NextShip || !undo.PreviousFit.IsCoherent() ||
                !undo.PreviousFit.Frame.Valid() || !undo.PreviousFit.CargoGear.Valid() || !undo.PreviousFit.Rigs.Valid() || !undo.PreviousFit.CrewPlan.Valid() || !undo.PreviousFit.Paintwork.Valid() || !undo.PreviousFit.Tune.Valid() ||
                Math.Abs((long)undo.NetCost) > maxSwap || undo.AtTick < 0 || undo.AtTick > state.Tick)
                throw new InvalidDataException("Save has an invalid refit history.");
        if (state.Tender is { } trip && (!Valid(trip.Sector) || !Finite(trip.Start) ||
            trip.Bay is not (LaunchBay.Pod or LaunchBay.Collector) || !Enum.IsDefined(trip.Material) ||
            trip.Target is { } target && (target.Value <= 0 || target.Value >= state.NextRock ||
                trip.Units > 4 || trip.Bay != LaunchBay.Collector) ||
            trip.Units < 1 || trip.Units > (trip.Bay == LaunchBay.Pod ? 12 : 8) || trip.Departed < 0 ||
            trip.Departed > state.Tick || trip.Duration is <= 0 or > 60 * TicksPerSecond ||
            state.Tick - trip.Departed >= trip.Duration || trip.Carrier.Value < 1 || trip.Carrier.Value >= state.NextShip))
            throw new InvalidDataException("Invalid tender flight.");
        if (!flagship) throw new InvalidDataException("Save has no live Freehold flagship.");
        foreach (var shot in state.Shots)
            if (shot is null || !Enum.IsDefined(shot.Banner) || !Finite(shot.Position) || !Finite(shot.Velocity) ||
                !Fitting.Fits(Slot.Gun, shot.Emitter) || shot.Damage <= 0 || shot.TicksLeft is < 1 or > 90)
                throw new InvalidDataException("Save has invalid projectile state.");
    }

    // Section wear is five finite fractions; a torn-off section needs a wear record and the keel never leaves a live hull.
    private static bool ValidSections(Ship ship) =>
        (ship.Wear is null || ship.Wear.Length == SectionCount && Array.TrueForAll(ship.Wear, w => w is >= 0 and <= 1)) &&
        (ship.Severed & ~AllSections) == 0 && (ship.Severed == 0 || ship.Wear is not null) && !ship.Lost(HullSection.Keel);
}

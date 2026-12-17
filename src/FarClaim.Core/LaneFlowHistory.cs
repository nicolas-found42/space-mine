using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Rolling lane throughput for the historical freight-flow layer. Only completed
// deliveries add tonnage; cargo lost, released or destroyed contributes nothing.
public sealed class LaneFlowSample
{
    public long Bucket { get; set; }
    public int Tons { get; set; }
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int, List<LaneFlowSample>>? LaneFreightHistory { get; set; }
}

public sealed partial class Campaign
{
    public const int LaneFlowWindowSeconds = 60;
    public const int LaneFlowBucketSeconds = 5;
    public const int LaneFlowBucketCount = 12;
    private const int LaneFlowScaleTons = 24;

    internal void RecordLaneFreight(SectorId from, SectorId target, int units, Banner banner)
    {
        if (units <= 0 || from == target) return;
        Span<SectorId> path = stackalloc SectorId[Catalog.SectorCount];
        if (!FindLane(from, target, banner, false, path, out _, out var hops)) return;
        var bucket = State.Tick / TicksPerSecond / LaneFlowBucketSeconds;
        var history = State.LaneFreightHistory ??= [];
        var previous = from;
        for (var i = 0; i < hops; i++)
        {
            var next = path[i];
            var gate = IsGateCrossing(previous, next, banner);
            AddLaneFlow(history, gate ? GateFlowKey(previous, next) : LaneKey(previous, next), bucket, units);
            previous = next;
        }
    }

    private static void AddLaneFlow(Dictionary<int, List<LaneFlowSample>> history, int key, long bucket, int units)
    {
        if (!history.TryGetValue(key, out var samples))
        {
            samples = [];
            history[key] = samples;
        }
        if (samples.Count == 0 || samples[^1].Bucket != bucket)
        {
            if (samples.Count == LaneFlowBucketCount) samples.RemoveAt(0);
            samples.Add(new LaneFlowSample { Bucket = bucket });
        }
        samples[^1].Tons += units;
    }

    public int LaneDeliveredTons(SectorId a, SectorId b) => FlowDeliveredTons(LaneKey(a, b));

    public int GateDeliveredTons(SectorId a, SectorId b) => FlowDeliveredTons(GateFlowKey(a, b));

    private int FlowDeliveredTons(int key)
    {
        if (State.LaneFreightHistory is not { } history || !history.TryGetValue(key, out var samples))
            return 0;
        var oldest = State.Tick / TicksPerSecond / LaneFlowBucketSeconds - LaneFlowBucketCount + 1;
        var total = 0;
        foreach (var sample in samples)
            if (sample.Bucket >= oldest) total += sample.Tons;
        return total;
    }

    public static int LaneFlowBand(int tons) => tons switch
    {
        <= 0 => 0,
        <= 4 => 1,
        <= 12 => 2,
        <= LaneFlowScaleTons => 3,
        _ => 4
    };

    public static float LaneFlowWidth(int tons) => 1.4f + 4.2f * (Math.Clamp(tons, 0, LaneFlowScaleTons * 2) / (float)(LaneFlowScaleTons * 2));
}

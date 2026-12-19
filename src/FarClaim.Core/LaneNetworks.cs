using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

public readonly record struct LaneLink(int A, int B);

public sealed partial class CampaignConfig
{
    // Null keeps the classic chart, so existing saves and replays read the same lanes. A list is a lane network
    // generated from the seed at setup (research note 18, procedural galaxy) and saved with the campaign.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<LaneLink>? Lanes { get; set; }

    // Bumped whenever the saved lane list changes, so cached route tables know they are stale (research note 02).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LaneRevision { get; set; }
}

// An immutable lane graph with its route tables. Research note 02: build a stable shortest-path table and reuse it
// by topology revision, so ordinary route queries never rebuild the network. The classic chart is one shared
// instance; a generated chart builds one per campaign and keeps it until the saved revision changes.
public sealed class LaneNetwork
{
    public const int MinimumLanes = Catalog.SectorCount - 1;
    public const int MaximumLanes = Catalog.SectorCount * 3;
    private const int Count = Catalog.SectorCount;

    public static readonly LaneNetwork Classic = new(Catalog.Lanes, null, 0);

    private readonly bool[] adjacency = new bool[Count * Count];
    private readonly int[] hops = new int[Count * Count];
    private readonly int[] nextHop = new int[Count * Count];
    private readonly SectorId[][] neighbors = new SectorId[Count][];
    private readonly Vector2[][] gates = new Vector2[Count][];
    private readonly int[] orderedOffsets = new int[Count + 1];
    private readonly SectorId[] orderedNeighbors;

    // The saved list this network was built from (null for the classic chart) and its revision.
    internal List<LaneLink>? Source { get; }
    public int Revision { get; }
    public bool Generated => Source is not null;
    public (SectorId A, SectorId B)[] Lanes { get; }
    // Lane hops from home to the farthest reachable sector (at least 1); the frontier gradient's full scale.
    public int HomeEccentricity { get; }

    private LaneNetwork((SectorId A, SectorId B)[] lanes, List<LaneLink>? source, int revision, SectorSpec[]? specs = null)
    {
        Lanes = lanes;
        Source = source;
        Revision = revision;
        var degrees = new int[Count];
        foreach (var (a, b) in lanes)
        {
            if (adjacency[a.Value * Count + b.Value]) continue;
            adjacency[a.Value * Count + b.Value] = adjacency[b.Value * Count + a.Value] = true;
            degrees[a.Value]++;
            degrees[b.Value]++;
        }
        // Preserve the saved lane list's endpoint order for deterministic route ties.
        var orderedCounts = new int[Count];
        foreach (var (a, b) in lanes)
        {
            orderedCounts[a.Value]++;
            orderedCounts[b.Value]++;
        }
        for (var i = 0; i < Count; i++) orderedOffsets[i + 1] = orderedOffsets[i] + orderedCounts[i];
        orderedNeighbors = new SectorId[orderedOffsets[Count]];
        var orderedCursor = new int[Count];
        Array.Copy(orderedOffsets, orderedCursor, Count);
        foreach (var (a, b) in lanes)
        {
            orderedNeighbors[orderedCursor[a.Value]++] = b;
            orderedNeighbors[orderedCursor[b.Value]++] = a;
        }

        // Neighbours ascend by id, which is also the order the classic lane list visits them in.
        for (var i = 0; i < Count; i++)
        {
            var list = new List<SectorId>(degrees[i]);
            for (var j = 0; j < Count; j++)
                if (adjacency[i * Count + j]) list.Add(new(j));
            neighbors[i] = [.. list];
            gates[i] = [.. list.Select(to => Campaign.Gate(new(i), to, specs))];
        }
        // All-pairs hop counts and first hops by breadth-first search, lower id first on ties.
        Array.Fill(hops, -1);
        Array.Fill(nextHop, -1);
        var queue = new int[Count];
        for (var start = 0; start < Count; start++)
        {
            var row = start * Count;
            hops[row + start] = 0;
            nextHop[row + start] = start;
            var head = 0;
            var tail = 0;
            queue[tail++] = start;
            while (head < tail)
            {
                var current = queue[head++];
                foreach (var next in neighbors[current])
                {
                    if (hops[row + next.Value] >= 0) continue;
                    hops[row + next.Value] = hops[row + current] + 1;
                    nextHop[row + next.Value] = current == start ? next.Value : nextHop[row + current];
                    queue[tail++] = next.Value;
                }
            }
        }
        var farthest = 1;
        for (var i = 0; i < Count; i++) farthest = Math.Max(farthest, hops[Catalog.Home.Value * Count + i]);
        HomeEccentricity = farthest;
    }

    public bool Connected(SectorId a, SectorId b) =>
        (uint)a.Value < Count && (uint)b.Value < Count && adjacency[a.Value * Count + b.Value];

    public int HopDistance(SectorId a, SectorId b) =>
        (uint)a.Value < Count && (uint)b.Value < Count ? hops[a.Value * Count + b.Value] : -1;

    public ReadOnlySpan<SectorId> Neighbors(SectorId id) =>
        (uint)id.Value < Count ? neighbors[id.Value] : ReadOnlySpan<SectorId>.Empty;

    internal ReadOnlySpan<SectorId> OrderedNeighbors(SectorId id) =>
        (uint)id.Value < Count
            ? orderedNeighbors.AsSpan(orderedOffsets[id.Value], orderedOffsets[id.Value + 1] - orderedOffsets[id.Value])
            : ReadOnlySpan<SectorId>.Empty;

    internal Vector2[] GatesOf(SectorId id) => (uint)id.Value < Count ? gates[id.Value] : [];

    // First lane of a fewest-hop route from the cached table.
    public bool TryNextHop(SectorId from, SectorId to, out SectorId next)
    {
        next = from;
        if ((uint)from.Value >= Count || (uint)to.Value >= Count || hops[from.Value * Count + to.Value] < 0) return false;
        next = new(nextHop[from.Value * Count + to.Value]);
        return true;
    }

    // True when every sector reaches every other, ignoring the listed exclusions.
    public bool Reaches(IReadOnlyCollection<int> excluded)
    {
        var seen = new HashSet<int> { Catalog.Home.Value };
        var queue = new Queue<SectorId>();
        queue.Enqueue(Catalog.Home);
        while (queue.TryDequeue(out var current))
            foreach (var neighbor in neighbors[current.Value])
                if (!excluded.Contains(neighbor.Value) && seen.Add(neighbor.Value)) queue.Enqueue(neighbor);
        return seen.Count == Count - excluded.Count;
    }

    // Null when the saved list is not a valid connected chart.
    public static LaneNetwork? Build(List<LaneLink>? lanes, int revision, SectorSpec[]? specs = null)
    {
        if (lanes is null) return Classic;
        if (lanes.Count is < MinimumLanes or > MaximumLanes || revision < 0) return null;
        var pairs = new HashSet<(int, int)>();
        foreach (var lane in lanes)
            if ((uint)lane.A >= Count || (uint)lane.B >= Count || lane.A == lane.B ||
                !pairs.Add((Math.Min(lane.A, lane.B), Math.Max(lane.A, lane.B)))) return null;
        var network = new LaneNetwork([.. lanes.Select(l => (new SectorId(Math.Min(l.A, l.B)), new SectorId(Math.Max(l.A, l.B))))
            .OrderBy(l => l.Item1.Value).ThenBy(l => l.Item2.Value)], lanes, revision, specs);
        return network.Reaches([]) ? network : null;
    }

    internal static bool Cross(Vector2[] p, int a, int b, int c, int d)
    {
        if (a == c || a == d || b == c || b == d) return false;
        static float Side(Vector2 o, Vector2 x, Vector2 y) => (x.X - o.X) * (y.Y - o.Y) - (x.Y - o.Y) * (y.X - o.X);
        return Side(p[a], p[b], p[c]) * Side(p[a], p[b], p[d]) < 0 && Side(p[c], p[d], p[a]) * Side(p[c], p[d], p[b]) < 0;
    }


}

public sealed partial class Campaign
{
    private LaneNetwork? laneNetwork;

    // The campaign's lane graph. The cached tables are reused until the saved lane list or its revision changes.
    public LaneNetwork Network
    {
        get
        {
            if (State.Config?.Lanes is not { } lanes) return LaneNetwork.Classic;
            if (laneNetwork is { } cached && ReferenceEquals(cached.Source, lanes) && cached.Revision == State.Config.LaneRevision)
                return cached;
            return laneNetwork = LaneNetwork.Build(lanes, State.Config.LaneRevision, State.Config.Geography) ??
                throw new InvalidOperationException("The campaign's lane network is invalid.");
        }
    }

    public bool Linked(SectorId a, SectorId b) => Network.Connected(a, b);

    public SectorSpec Spec(SectorId id) => State.Config?.Geography is { } specs
        ? specs[id.Value] : Catalog.Sector(id);

    public Vector2 GatePosition(SectorId from, SectorId to) => Gate(from, to, State.Config?.Geography);
}

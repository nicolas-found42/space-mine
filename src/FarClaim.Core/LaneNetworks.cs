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

    private LaneNetwork((SectorId A, SectorId B)[] lanes, List<LaneLink>? source, int revision)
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
            gates[i] = [.. list.Select(to => Campaign.Gate(new(i), to))];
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
    public static LaneNetwork? Build(List<LaneLink>? lanes, int revision)
    {
        if (lanes is null) return Classic;
        if (lanes.Count is < MinimumLanes or > MaximumLanes || revision < 0) return null;
        var pairs = new HashSet<(int, int)>();
        foreach (var lane in lanes)
            if ((uint)lane.A >= Count || (uint)lane.B >= Count || lane.A == lane.B ||
                !pairs.Add((Math.Min(lane.A, lane.B), Math.Max(lane.A, lane.B)))) return null;
        var network = new LaneNetwork([.. lanes.Select(l => (new SectorId(Math.Min(l.A, l.B)), new SectorId(Math.Max(l.A, l.B))))
            .OrderBy(l => l.Item1.Value).ThenBy(l => l.Item2.Value)], lanes, revision);
        return network.Reaches([]) ? network : null;
    }

    // A connected, non-crossing lane network over the catalog's sector positions, fixed by the seed.
    // Classic inner-chart lanes stay present so legacy routes and the minimum 7-sector core keep working.
    private static readonly Dictionary<int, (int A, int B)[]> GeneratedCache = [];
    private static readonly object GeneratedGate = new();

    public static List<LaneLink> Generate(int seed)
    {
        (int A, int B)[] edges;
        lock (GeneratedGate)
        {
            if (!GeneratedCache.TryGetValue(seed, out edges!))
            {
                edges = GenerateEdges(seed);
                GeneratedCache[seed] = edges;
            }
        }
        return [.. edges.Select(e => new LaneLink(e.A, e.B))];
    }

    private static (int A, int B)[] GenerateEdges(int seed)
    {
        var count = Count;
        var random = new Random(unchecked(seed * 7919 + 104729));
        var points = new Vector2[count];
        for (var i = 0; i < count; i++) points[i] = Catalog.Sector(new(i)).Map;

        var chosen = new List<(int A, int B)>();
        var chosenSet = new HashSet<(int A, int B)>();
        var degree = new int[count];
        var parent = new int[count];
        for (var i = 0; i < count; i++) parent[i] = i;
        int Find(int x)
        {
            while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
            return x;
        }
        void Take(int a, int b)
        {
            if (a > b) (a, b) = (b, a);
            if (a == b || !chosenSet.Add((a, b))) return;
            chosen.Add((a, b));
            degree[a]++;
            degree[b]++;
            var ra = Find(a);
            var rb = Find(b);
            if (ra != rb) parent[ra] = rb;
        }

        // Seed with the classic inner lanes; this also guarantees the fixed starting ports have a 7-sector core.
        var planar = new List<(int A, int B)>();
        foreach (var lane in Catalog.ClassicLanes)
        {
            var a = lane.A.Value;
            var b = lane.B.Value;
            Take(a, b);
            planar.Add((Math.Min(a, b), Math.Max(a, b)));
        }

        // Candidate edges from each sector to a bounded nearest-neighbour set keep generation cheap at 100 sectors.
        var candidates = new List<(int A, int B, float Weight)>(count * 12);
        var seenCandidate = new HashSet<long>();
        for (var a = 0; a < count; a++)
        {
            var nearest = Enumerable.Range(0, count)
                .Where(b => b != a)
                .OrderBy(b => Vector2.DistanceSquared(points[a], points[b]))
                .ThenBy(b => b)
                .Take(12);
            foreach (var b in nearest)
            {
                var lo = Math.Min(a, b);
                var hi = Math.Max(a, b);
                if (!seenCandidate.Add(((long)lo * count) + hi)) continue;
                var weight = Vector2.Distance(points[lo], points[hi]) * (.85f + .3f * (float)random.NextDouble());
                candidates.Add((lo, hi, weight));
            }
        }
        candidates.Sort((x, y) => x.Weight != y.Weight ? x.Weight.CompareTo(y.Weight) : (x.A * count + x.B).CompareTo(y.A * count + y.B));

        bool CrossesAny((int A, int B) edge)
        {
            foreach (var other in planar)
                if (Cross(points, edge.A, edge.B, other.A, other.B)) return true;
            return false;
        }

        foreach (var lane in candidates)
        {
            if (chosenSet.Contains((lane.A, lane.B)) || degree[lane.A] >= 6 || degree[lane.B] >= 6) continue;
            if (CrossesAny((lane.A, lane.B))) continue;
            var ra = Find(lane.A);
            var rb = Find(lane.B);
            if (ra != rb)
            {
                Take(lane.A, lane.B);
                planar.Add((lane.A, lane.B));
            }
        }
        // Connect any remaining components with shortest candidates (rare fallback for degenerate clouds).
        if (Find(0) is var root0 && Enumerable.Range(1, count - 1).Any(i => Find(i) != root0))
        {
            var all = new List<(int A, int B, float Weight)>();
            for (var a = 0; a < count; a++)
            for (var b = a + 1; b < count; b++)
                all.Add((a, b, Vector2.Distance(points[a], points[b])));
            all.Sort((x, y) => x.Weight != y.Weight ? x.Weight.CompareTo(y.Weight) : (x.A * count + x.B).CompareTo(y.A * count + y.B));
            foreach (var lane in all)
            {
                if (Find(lane.A) == Find(lane.B)) continue;
                Take(lane.A, lane.B);
                if (Enumerable.Range(0, count).All(i => Find(i) == Find(0))) break;
            }
        }

        var target = Math.Min(MaximumLanes, count + 12 + random.Next(9));
        foreach (var lane in candidates)
        {
            if (chosen.Count >= target) break;
            if (chosenSet.Contains((lane.A, lane.B)) || degree[lane.A] >= 6 || degree[lane.B] >= 6) continue;
            if (CrossesAny((lane.A, lane.B))) continue;
            Take(lane.A, lane.B);
            planar.Add((lane.A, lane.B));
        }

        return [.. chosen.OrderBy(l => l.A).ThenBy(l => l.B)];
    }

    private static bool Cross(Vector2[] p, int a, int b, int c, int d)
    {
        if (a == c || a == d || b == c || b == d) return false;
        static float Side(Vector2 o, Vector2 x, Vector2 y) => (x.X - o.X) * (y.Y - o.Y) - (x.Y - o.Y) * (y.X - o.X);
        return Side(p[a], p[b], p[c]) * Side(p[a], p[b], p[d]) < 0 && Side(p[c], p[d], p[a]) * Side(p[c], p[d], p[b]) < 0;
    }

    private static float SegmentDistance(Vector2 point, Vector2 a, Vector2 b)
    {
        var along = b - a;
        var t = Math.Clamp(Vector2.Dot(point - a, along) / along.LengthSquared(), 0, 1);
        return Vector2.Distance(point, a + along * t);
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
            return laneNetwork = LaneNetwork.Build(lanes, State.Config.LaneRevision) ??
                throw new InvalidOperationException("The campaign's lane network is invalid.");
        }
    }

    public bool Linked(SectorId a, SectorId b) => Network.Connected(a, b);

    // A campaign whose lanes are known before its belts are seeded, so rocks keep clear of the right gates.
    private static Campaign New(int seed, List<LaneLink>? lanes)
    {
        if (lanes is null) return New(seed);
        var game = new Campaign(new() { Seed = seed, Random = MixSeed(seed), Config = new() { Seed = seed, Lanes = [.. lanes] } });
        game.Populate();
        return game;
    }
}

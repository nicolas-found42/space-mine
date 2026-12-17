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
    public const int MaximumLanes = 30;
    private const int Count = Catalog.SectorCount;

    public static readonly LaneNetwork Classic = new(Catalog.Lanes, null, 0);

    private readonly bool[] adjacency = new bool[Count * Count];
    private readonly int[] hops = new int[Count * Count];
    private readonly int[] nextHop = new int[Count * Count];
    private readonly SectorId[][] neighbors = new SectorId[Count][];
    private readonly Vector2[][] gates = new Vector2[Count][];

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

    // A connected, non-crossing lane network over the catalog's sector positions, fixed by the seed. Sector
    // placement stays the catalog's: names, biomes, ports and every gate position keep their stable IDs, so only the
    // lanes between them change.
    public static List<LaneLink> Generate(int seed)
    {
        var random = new Random(unchecked(seed * 7919 + 104729));
        var points = Enumerable.Range(0, Count).Select(i => Catalog.Sector(new(i)).Map).ToArray();
        var candidates = new List<(int A, int B, float Weight)>();
        for (var a = 0; a < Count; a++)
        for (var b = a + 1; b < Count; b++)
            candidates.Add((a, b, Vector2.Distance(points[a], points[b]) * (.85f + .3f * (float)random.NextDouble())));
        candidates.Sort((x, y) => x.Weight != y.Weight ? x.Weight.CompareTo(y.Weight) : (x.A * Count + x.B).CompareTo(y.A * Count + y.B));

        // Greedy non-crossing graph: shortest first, never across an accepted lane or through another sector.
        var planar = new List<(int A, int B, float Weight)>();
        foreach (var lane in candidates)
        {
            if (planar.Any(other => Cross(points, lane.A, lane.B, other.A, other.B))) continue;
            var through = false;
            for (var k = 0; k < Count && !through; k++)
                through = k != lane.A && k != lane.B && SegmentDistance(points[k], points[lane.A], points[lane.B]) < .045f;
            if (!through) planar.Add(lane);
        }

        // A spanning tree of that graph guarantees every sector is reachable; extra lanes add loops.
        var root = Enumerable.Range(0, Count).ToArray();
        int Find(int x) => root[x] == x ? x : root[x] = Find(root[x]);
        var degrees = new int[Count];
        var chosen = new List<(int A, int B)>();
        void Take(int a, int b)
        {
            chosen.Add((a, b));
            degrees[a]++;
            degrees[b]++;
            root[Find(a)] = Find(b);
        }
        foreach (var lane in planar)
            if (Find(lane.A) != Find(lane.B)) Take(lane.A, lane.B);
        // The filters above keep a planar point set connected; this fallback only guards against a degenerate one.
        foreach (var lane in candidates)
            if (Find(lane.A) != Find(lane.B)) Take(lane.A, lane.B);

        var target = 15 + random.Next(5);
        foreach (var lane in planar)
        {
            if (chosen.Count >= target) break;
            if (chosen.Contains((lane.A, lane.B)) || degrees[lane.A] >= 4 || degrees[lane.B] >= 4) continue;
            Take(lane.A, lane.B);
        }
        // Home always opens onto two lanes so the first sortie has a choice of neighbour.
        foreach (var lane in planar)
        {
            if (degrees[Catalog.Home.Value] >= 2) break;
            if ((lane.A == Catalog.Home.Value || lane.B == Catalog.Home.Value) && !chosen.Contains((lane.A, lane.B)))
                Take(lane.A, lane.B);
        }
        return [.. chosen.OrderBy(l => l.A).ThenBy(l => l.B).Select(l => new LaneLink(l.A, l.B))];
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

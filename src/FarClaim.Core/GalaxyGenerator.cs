using System.Numerics;

namespace FarClaim.Core;

// The indices used for ports and scripted objectives are roles, not geographic locations.
// Assign them only after the visible graph has been built.
internal static class GalaxyGenerator
{
    private const int Count = Catalog.SectorCount;
    private static readonly Vector2 AtlasSize = new(918, 510);
    private static readonly string[] Prefixes = ["Amber", "Brass", "Cairn", "Dawn", "Ember", "Frost", "Gale", "Hush",
        "Iron", "Jade", "Kite", "Lumen", "Mist", "Nova", "Opal", "Pale", "Quartz", "Rust", "Salt", "Thorn",
        "Umber", "Violet", "Wren", "Yarrow", "Zenith"];
    private static readonly string[] Suffixes = ["Arch", "Bank", "Crown", "Deep", "Edge", "Fall", "Gulf", "Haze",
        "Isle", "Jaws", "Key", "Loch", "Moon", "Nest", "Orbit", "Pass", "Rift", "Shoal", "Tide", "Vale"];
    private static readonly Material[] Minerals = [Material.Ore, Material.Ice, Material.Silica, Material.Relics];

    public static CampaignConfig Create(int seed, int systems, int drift, bool dense)
    {
        if (systems is < 9 or > Count || drift < 0 || drift > systems - 7)
            throw new ArgumentOutOfRangeException(nameof(systems));
        var core = systems - drift;
        var random = new Random(unchecked(seed * 7919 + 104729));
        var points = Place(new Random(unchecked(seed * 3571 + 127)));
        var links = Connect(points, core, systems, dense);
        var ids = AssignPorts(links, core, systems, random);
        var chart = new CampaignConfig
        {
            Seed = seed,
            Geography = Describe(points, ids, random),
            Lanes = links.Select(l => new LaneLink(ids[l.A], ids[l.B])).ToList(),
            Uncharted = [.. ids[systems..]],
            DeadspaceSectors = [.. ids[core..systems]]
        };
        return chart;
    }

    private static Vector2[] Place(Random random)
    {
        // Select the best of several random sites using the Atlas target and label
        // footprint as the unit of separation. Early sites spread out small charts.
        var points = new Vector2[Count];
        for (var i = 0; i < Count; i++)
        {
            var best = 0f;
            for (var attempt = 0; attempt < 32 || best < 1 && attempt < 512; attempt++)
            {
                var candidate = new Vector2(25 + 868 * random.NextSingle(), 21 + 458 * random.NextSingle());
                var nearest = float.PositiveInfinity;
                for (var j = 0; j < i; j++)
                {
                    var delta = Vector2.Abs(candidate - points[j]);
                    nearest = Math.Min(nearest, Math.Max(delta.X / 39, delta.Y / 50));
                    if (nearest <= best) break;
                }
                if (nearest <= best) continue;
                best = nearest;
                points[i] = candidate;
            }
            if (best < 1) return Fallback(random);
        }
        return points;
    }

    // Bound generation time even for a seed that packs the remaining space too tightly.
    private static Vector2[] Fallback(Random random)
    {
        var cells = Enumerable.Range(0, 13 * 8).ToArray();
        random.Shuffle(cells.AsSpan());
        var points = new Vector2[Count];
        for (var i = 0; i < Count; i++)
        {
            var x = (cells[i] % 13 + .35f + .30f * random.NextSingle()) / 13;
            var y = (cells[i] / 13 + .42f + .16f * random.NextSingle()) / 8;
            points[i] = new Vector2(x, y) * AtlasSize;
        }
        return points;
    }

    private static List<LaneLink> Connect(Vector2[] points, int core, int systems, bool dense)
    {
        var links = new List<LaneLink>();
        var degree = new int[Count];
        void Join(int a, int b)
        {
            links.Add(new(a, b));
            degree[a]++;
            degree[b]++;
        }

        // Prim's insertion order gives a connected prefix of every size. Reserve the
        // last arrivals for transit-only sectors so no claim depends on a passage.
        var distance = new float[systems];
        Array.Fill(distance, float.PositiveInfinity);
        var parent = new int[systems];
        for (var step = 1; step < systems; step++)
        {
            var next = step;
            for (var i = step; i < systems; i++)
            {
                var d = Vector2.DistanceSquared(points[step - 1], points[i]);
                if (d < distance[i]) { parent[i] = step - 1; distance[i] = d; }
                if (distance[i] < distance[next]) next = i;
            }
            Join(parent[next], step);
            (points[step], points[next]) = (points[next], points[step]);
            distance[next] = distance[step];
            parent[next] = parent[step];
        }

        var candidates = new List<(float Distance, int A, int B)>();
        for (var a = 0; a < systems; a++)
        for (var b = a + 1; b < systems; b++)
            candidates.Add((Vector2.DistanceSquared(points[a], points[b]), a, b));
        candidates.Sort();
        var budget = systems * (dense ? 7 : 4) / 10;
        bool CanJoin(int a, int b)
        {
            foreach (var l in links)
                if ((l.A == a && l.B == b) || (l.A == b && l.B == a) ||
                    LaneNetwork.Cross(points, a, b, l.A, l.B)) return false;
            return true;
        }
        // Give passages a way out, then prefer local shortcuts around long detours
        // over closing triangles where there is already a two-hop alternative.
        for (var i = core; i < systems; i++)
            foreach (var (_, a, b) in candidates)
                if (degree[i] < 2 && (a == i || b == i) && CanJoin(a, b))
                {
                    Join(a, b);
                    break;
                }
        var neighbors = Enumerable.Range(0, systems).Select(_ => new HashSet<int>()).ToArray();
        foreach (var (a, b) in links)
        {
            neighbors[a].Add(b);
            neighbors[b].Add(a);
        }
        var localReach = 1_400_000f / systems;
        for (var pass = 0; pass < 2; pass++)
        foreach (var (lengthSquared, a, b) in candidates)
        {
            if (budget == 0 || pass == 0 && lengthSquared > localReach) break;
            if (degree[a] >= 5 || degree[b] >= 5 || neighbors[a].Contains(b) ||
                pass == 0 && neighbors[a].Overlaps(neighbors[b]) || !CanJoin(a, b)) continue;
            Join(a, b);
            neighbors[a].Add(b);
            neighbors[b].Add(a);
            budget--;
        }

        // Hidden slots are leaves. They cannot change visible degrees or offer shortcuts.
        for (var i = systems; i < Count; i++)
        {
            var nearest = 0;
            for (var j = 1; j < i; j++)
                if (Vector2.DistanceSquared(points[i], points[j]) < Vector2.DistanceSquared(points[i], points[nearest]))
                    nearest = j;
            Join(i, nearest);
        }
        return links;
    }

    private static int[] AssignPorts(List<LaneLink> links, int core, int systems, Random random)
    {
        var adjacent = Enumerable.Range(0, Count).Select(_ => new List<int>()).ToArray();
        foreach (var (a, b) in links)
        {
            if (a >= core || b >= core) continue;
            adjacent[a].Add(b);
            adjacent[b].Add(a);
        }
        var ids = new int[Count];
        Array.Fill(ids, -1);
        var home = Enumerable.Range(0, core).Where(i => adjacent[i].Count >= 2)
            .MinBy(i => Math.Abs(adjacent[i].Count - 3));
        ids[home] = 0;
        ids[adjacent[home][0]] = 1;
        ids[adjacent[home][1]] = 4;
        // Reserve a nearby mining site before rivals choose their capitals.
        if (adjacent[home].Count > 2) ids[adjacent[home][2]] = 2;
        foreach (var (a, b) in links)
        {
            if (a >= systems || b >= systems || a < core && b < core) continue;
            adjacent[a].Add(b);
            adjacent[b].Add(a);
        }
        // Maximize the minimum distance to a previous starting fleet.
        var hops = Enumerable.Repeat(int.MaxValue, Count).ToArray();
        var capitals = new[] { 5, 8, 9 };
        random.Shuffle(capitals.AsSpan());
        var origin = home;
        var separation = Math.Max(2, (int)MathF.Sqrt(core) / 2);
        foreach (var capital in capitals)
        {
            var queue = new Queue<int>();
            queue.Enqueue(origin);
            hops[origin] = 0;
            while (queue.TryDequeue(out var node))
                foreach (var next in adjacent[node])
                    if (hops[next] > hops[node] + 1)
                    {
                        hops[next] = hops[node] + 1;
                        queue.Enqueue(next);
                    }
            origin = Enumerable.Range(0, core).Where(i => ids[i] < 0)
                .MaxBy(i => (adjacent[home].Contains(i) ? 0 : 1, Math.Min(hops[i], separation),
                    adjacent[i].Count >= 2, hops[i]));
            ids[origin] = capital;
        }
        var remaining = Enumerable.Range(0, Count).Except(ids).ToArray();
        random.Shuffle(remaining.AsSpan());
        var index = 0;
        for (var i = 0; i < Count; i++)
            if (ids[i] < 0) ids[i] = remaining[index++];
        return ids;
    }

    private static SectorSpec[] Describe(Vector2[] points, int[] ids, Random random)
    {
        var names = Enumerable.Range(0, Prefixes.Length * Suffixes.Length).ToArray();
        random.Shuffle(names.AsSpan());
        var resources = Minerals.ToArray();
        random.Shuffle(resources.AsSpan());
        var specs = new SectorSpec[Count];
        for (var i = 0; i < Count; i++)
        {
            var id = ids[i];
            var first = Prefixes[names[i] % Prefixes.Length];
            var last = Suffixes[names[i] / Prefixes.Length];
            var point = points[i] / AtlasSize;
            var region = (point.X < .5f ? 0 : 1) + (point.Y < .5f ? 0 : 2);
            var ore = random.Next(2) == 0 ? resources[region] : resources[random.Next(4)];
            var trace = resources[random.Next(4)];
            if (id == 1) ore = Material.Silica;
            if (id == 2) ore = Material.Ice;
            if (id == 0)
            {
                ore = random.Next(2) == 0 ? Material.Ore : Material.Ice;
                trace = ore == Material.Ice ? Material.Ore : Material.Ice;
            }
            while (trace == ore) trace = resources[random.Next(4)];
            var biome = (Biome)random.Next(5);
            specs[id] = new($"{first} {last}", $"{first[0]}{last[0]}", biome, point, ore, trace,
                $"{biome} belt with {Campaign.MaterialName(ore).ToLowerInvariant()} and traces of {Campaign.MaterialName(trace).ToLowerInvariant()}.");
        }
        return specs;
    }
}

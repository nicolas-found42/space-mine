using System.Numerics;

namespace FarClaim.Core;

public sealed record SetDirectionalScan(bool Enabled) : Command;
public sealed record RemoveBookmark(int Id) : Command;
public readonly record struct BerthIntercept(Vector2 Position, float Seconds, bool SafeSpeed);

public sealed partial class Campaign
{
    public const float ScanHalfAngle = MathF.PI / 6;
    public float SurveyReach => Flagship.Fit.ScanRadius() * (State.DirectionalScan ? 1.6f : 1);
    private ActionResult SelectSurveyMode(bool enabled)
    {
        State.DirectionalScan = enabled;
        return ActionResult.Accept(enabled ? "Directional survey · 60-degree arc ahead, 60% more reach." : "Full-circle survey restored.");
    }

    private static readonly int[] FixedStartingSectors = [0, 4, 5, 8, 9];
    private static readonly int[] InnerCoreConnectors = [1, 3];

    private static bool IsExclusionEligible(int id) =>
        (uint)id < Catalog.SectorCount && !FixedStartingSectors.Contains(id);

    // Stable catalog IDs preserve replay and save compatibility. Smaller charts prune only
    // unoccupied systems, retaining a connected graph including every starting station.
    public static CampaignConfig GenerateChart(int seed, int systems, int deadspace, bool generated = false)
    {
        if (systems is < 9 or > Catalog.SectorCount || deadspace < 0 || deadspace > systems - 7)
            throw new ArgumentOutOfRangeException(nameof(systems));
        var config = new CampaignConfig { Seed = seed };
        LaneNetwork network;
        if (generated)
        {
            config.Lanes = LaneNetwork.Generate(seed);
            network = LaneNetwork.Build(config.Lanes, 0) ?? throw new InvalidOperationException("Generated chart was disconnected.");
        }
        else network = LaneNetwork.Classic;

        var random = new Random(seed);
        var coreTarget = systems - deadspace;
        var keep = new HashSet<int>(FixedStartingSectors);
        foreach (var id in InnerCoreConnectors) keep.Add(id);
        // The inner core is connected on both the classic and seeded lane charts.
        var frontier = new List<int>();
        var inFrontier = new bool[Catalog.SectorCount];
        void AddFrontier(int id)
        {
            if ((uint)id >= (uint)Catalog.SectorCount || keep.Contains(id) || inFrontier[id]) return;
            inFrontier[id] = true;
            frontier.Add(id);
        }
        foreach (var id in keep)
            foreach (var neighbor in network.Neighbors(new(id)))
                AddFrontier(neighbor.Value);
        while (keep.Count < coreTarget && frontier.Count > 0)
        {
            var pick = random.Next(frontier.Count);
            var id = frontier[pick];
            frontier[pick] = frontier[^1];
            frontier.RemoveAt(frontier.Count - 1);
            inFrontier[id] = false;
            if (!keep.Add(id)) continue;
            foreach (var neighbor in network.Neighbors(new(id)))
                AddFrontier(neighbor.Value);
        }
        if (keep.Count != coreTarget)
            throw new InvalidOperationException("No connected chart supports this expedition.");

        var deadspaceIds = new List<int>(deadspace);
        if (deadspace > 0)
        {
            var pool = Enumerable.Range(0, Catalog.SectorCount)
                .Where(id => !keep.Contains(id) && IsExclusionEligible(id)).ToList();
            random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pool));
            while (deadspaceIds.Count < deadspace)
            {
                var found = false;
                for (var i = 0; i < pool.Count; i++)
                {
                    var candidate = pool[i];
                    if (deadspaceIds.Contains(candidate)) continue;
                    var attached = false;
                    foreach (var neighbor in network.Neighbors(new(candidate)))
                        if (keep.Contains(neighbor.Value) || deadspaceIds.Contains(neighbor.Value)) { attached = true; break; }
                    if (!attached) continue;
                    deadspaceIds.Add(candidate);
                    found = true;
                    break;
                }
                if (!found) throw new InvalidOperationException("No chart passage supports this expedition.");
            }
        }
        for (var id = 0; id < Catalog.SectorCount; id++)
            if (!keep.Contains(id) && !deadspaceIds.Contains(id)) config.Uncharted.Add(id);
        config.DeadspaceSectors.AddRange(deadspaceIds);
        return config;
    }

    public bool Charted(SectorId id) => Valid(id) && State.Config?.Uncharted.Contains(id.Value) != true;

    private static bool ValidConfig(CampaignConfig c)
    {
        if (c.SecurityRadius is < 0 or > 2 || c.RivalCount is < 0 or > 3 || !float.IsFinite(c.CrisisStrength) || c.CrisisStrength is < .5f or > 2f ||
            !float.IsFinite(c.AsteroidRichness) || c.AsteroidRichness is < .5f or > 2 ||
            !float.IsFinite(c.RivalAggression) || c.RivalAggression is < 0 or > 2 ||
            c.Uncharted is null || c.DeadspaceSectors is null) return false;
        var excluded = c.Uncharted.Concat(c.DeadspaceSectors).ToList();
        var network = LaneNetwork.Build(c.Lanes, c.LaneRevision);
        return network != null && c.LaneRevision >= 0 && excluded.Count <= Catalog.SectorCount - 7 &&
            excluded.All(IsExclusionEligible) &&
            excluded.Distinct().Count() == excluded.Count && network.Reaches(c.Uncharted);
    }

    private static bool ValidExpedition(CampaignState state)
    {
        if (state.Config is { } c && (c.Seed != state.Seed || !ValidConfig(c) ||
            c.Uncharted.Any(id => state.Sectors[id]?.Port is not null || state.Ships.Any(s => s?.Sector.Value == id))))
            return false;
        if (state.Exploration is not { } exp) return true;
        if (exp.Relics is null || exp.Relics.Any(r => !Enum.IsDefined(r)) ||
            exp.Relics.Distinct().Count() != exp.Relics.Count || exp.RelicTriumphCooldownUntil < 0 ||
            exp.BannerIntel is not { Length: 4 } || exp.BannerIntel.Any(n => n is < 0 or > 100) ||
            exp.Anomalies is null || exp.Blueprints is null || exp.NextAnomalyId < 0) return false;
        var ids = new HashSet<int>();
        var sites = new HashSet<SectorId>();
        foreach (var a in exp.Anomalies)
            if (a is null || !Valid(a.Sector) || !Enum.IsDefined(a.Kind) || a.Id <= 0 ||
                a.Id > exp.NextAnomalyId || !ids.Add(a.Id) || a.StagesTotal is < 1 or > 3 ||
                a.StagesDone < 0 || a.StagesDone > a.StagesTotal || a.Resolved != (a.StagesDone == a.StagesTotal) ||
                !a.Resolved && !sites.Add(a.Sector)) return false;
        var hulls = new HashSet<Hull>();
        return exp.Blueprints.All(bp => bp != null && Enum.IsDefined(bp.Hull) && hulls.Add(bp.Hull) &&
            bp.MaterialEfficiency is >= 0 and <= 10 && bp.TimeEfficiency is >= 0 and <= 20 &&
            (bp.IsOriginal ? bp.RunsRemaining == -1 : bp.RunsRemaining >= 0));
    }

    private ActionResult DeleteBookmark(int id) =>
        State.Bookmarks?.RemoveAll(b => b.Id == id) == 1
            ? ActionResult.Accept("Navigation fix removed.") : ActionResult.Reject("Select an existing navigation fix.");

    public static BerthIntercept? PredictBerth(Vector2 position, Vector2 velocity)
    {
        var speed2 = velocity.LengthSquared();
        var approach = -Vector2.Dot(position, velocity);
        var gap = position.LengthSquared() - BerthRadius * BerthRadius;
        var discriminant = approach * approach - speed2 * gap;
        if (speed2 < 1 || gap <= 0 || approach <= 0 || discriminant < 0) return null;
        var seconds = gap / (approach + MathF.Sqrt(discriminant));
        return new(position + velocity * seconds, seconds, speed2 <= MaximumDockSpeed * MaximumDockSpeed);
    }
}

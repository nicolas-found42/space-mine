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

    // Stable catalog IDs preserve replay and save compatibility. Smaller charts prune only
    // unoccupied systems, retaining a connected graph including every starting station.
    public static CampaignConfig GenerateChart(int seed, int systems, int deadspace, bool generated = false)
    {
        if (systems is < 9 or > Catalog.SectorCount || deadspace < 0 || deadspace > systems - 7)
            throw new ArgumentOutOfRangeException(nameof(systems));
        var config = new CampaignConfig { Seed = seed };
        var network = LaneNetwork.Classic;
        var random = new Random(seed);
        int[] choices = [1, 2, 3, 6, 7, 10, 11];
        random.Shuffle(choices.AsSpan());
        var excluded = new List<int>();
        var omitted = Catalog.SectorCount - systems;
        bool Select(int offset)
        {
            if (excluded.Count == omitted + deadspace) return true;
            for (int i = offset; i < choices.Length; i++)
            {
                excluded.Add(choices[i]);
                if (network.Reaches(excluded) && Select(i + 1)) return true;
                excluded.RemoveAt(excluded.Count - 1);
            }
            return false;
        }
        // A narrow chart may need another graph to keep all starting ports reachable.
        for (var attempt = 0; ; attempt++)
        {
            if (generated)
            {
                config.Lanes = LaneNetwork.Generate(unchecked(seed + attempt * 7919));
                network = LaneNetwork.Build(config.Lanes, 0)!;
            }
            if (Select(0)) break;
            if (!generated || attempt >= 63) throw new InvalidOperationException("No connected chart supports this expedition.");
        }
        config.Uncharted.AddRange(excluded.Take(omitted));
        config.DeadspaceSectors.AddRange(excluded.Skip(omitted));
        return config;
    }

    public bool Charted(SectorId id) => Valid(id) && State.Config?.Uncharted.Contains(id.Value) != true;

    private static bool ValidConfig(CampaignConfig c)
    {
        if (c.SecurityRadius is < 0 or > 2 || c.RivalCount is < 0 or > 3 || !float.IsFinite(c.CrisisStrength) || c.CrisisStrength is < .5f or > 2f ||
            !float.IsFinite(c.AsteroidRichness) || c.AsteroidRichness is < .5f or > 2 ||
            !float.IsFinite(c.RivalAggression) || c.RivalAggression is < 0 or > 2 ||
            c.Uncharted is null || c.DeadspaceSectors is null || c.Uncharted.Count > 3) return false;
        var excluded = c.Uncharted.Concat(c.DeadspaceSectors).ToList();
        var network = LaneNetwork.Build(c.Lanes, c.LaneRevision);
        return network != null && c.LaneRevision >= 0 && excluded.Count <= Catalog.SectorCount - 7 &&
            excluded.All(i => i is 1 or 2 or 3 or 6 or 7 or 10 or 11) &&
            excluded.Distinct().Count() == excluded.Count && network.Reaches(c.Uncharted) && network.Reaches(excluded);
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

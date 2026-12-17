namespace FarClaim.Core;

public readonly record struct YardWorkStatus(YardAssessment Assessment, bool UpkeepLimited,
    int UpkeepCreditsNeeded, Load UpkeepMissing, Material? ShortMaterial, int ShortUnits)
{
    public float WorkFraction => Assessment.Project is { WorkTarget: > 0 } project
        ? Math.Clamp(project.Work / (float)project.WorkTarget, 0f, 1f) : 0f;
    public bool ToolsRunning => Assessment is { Project.Phase: YardPhase.Building, WorkPerSecond: > 0,
        Condition: YardCondition.Working };
}

public sealed partial class Campaign
{
    public YardWorkStatus GetYardWorkStatus(SectorId at)
    {
        var assessment = AssessYard(at);
        if (assessment.Project is null || At(at).Port is not { } port) return new(assessment, false, 0, default, null, 0);
        var low = UpkeepOutputFactor(port, port.Processing, Facility.Shipyard) < 1f;
        var upkeepCreditsNeeded = low ? Math.Max(0, StationUpkeepCost(port) - FreeFunds(at)) : 0;
        var upkeepMissing = low ? new Load(
            Alloy: Math.Max(0, UpkeepAlloyPerCycle - DepotSpendable(port, Material.Alloy, PortSupplyPriority.Industry)),
            Silica: Math.Max(0, UpkeepSilicaPerCycle - DepotSpendable(port, Material.Silica, PortSupplyPriority.Industry))) : default;
        var shortage = assessment.Missing.Total > 0 ? assessment.Missing : upkeepMissing;
        Material? shortMaterial = null;
        var units = 0;
        foreach (var material in Catalog.Materials)
        {
            var missing = shortage[material];
            if (missing <= units) continue;
            shortMaterial = material;
            units = missing;
        }
        return new(assessment, low, upkeepCreditsNeeded, upkeepMissing, shortMaterial, units);
    }
}

using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static int LessonOperationsTab(int lesson) => lesson switch
    {
        30 => 1, 31 => 0, 32 => 4, 33 => 5, _ => lesson - 24
    };

    private (string, string, string) ResearchNote()
    {
        var research = campaign.State.TechnologyProjects?.FirstOrDefault(t => t.Active);
        var quote = campaign.QuoteTechnologyProject(TechnologyField.Extraction, Hull.Rig, Catalog.Home);
        return ("Research uses credits and operational data from your fleet. A supplied lab turns a project into technology and a prototype run.",
            research != null
                ? $"Keep {Catalog.Sector(research.Lab).Name} supplied. Wait for the unlock. About {Math.Max(0, research.ReadyTick - campaign.State.Tick) / Campaign.TicksPerSecond}s left if power holds."
                : $"Open Discovery. Start Extraction Research at Wake for {quote.Cost} credits and {quote.Data} data. You have {campaign.State.Governance?.OperationalData ?? 0} data. {quote.Blocker}",
            "Look for the unlock. Extraction improves yield. A prototype run lets a yard build one hull. Check licenses and materials before committing to production.");
    }

    private Sector ConstructionPort()
    {
        var project = campaign.State.Endgame?.Megastructures.OrderByDescending(m => m.Stage)
            .FirstOrDefault(m => campaign.At(m.Sector).Port is { Owner: Banner.Freehold, Integrity: > 0 });
        return project == null ? campaign.At(Catalog.Home) : campaign.At(project.Sector);
    }

    private (string, string, string) ConstructionNote()
    {
        var sector = ConstructionPort();
        var stock = sector.Port?.Stock ?? default;
        var stage = campaign.State.Endgame?.Megastructures.Where(m => m.Sector == sector.Id).Max(m => (int?)m.Stage) ?? 0;
        return ($"{Catalog.Sector(sector.Id).Name} · Stage {stage}/3 · {stock.Alloy} alloy · {stock.Cells} cells. Each stage costs {Campaign.MegastructureStageCredits} credits, 25 alloy and 15 cells from this depot.",
            "Open Facilities. In Open Sector choose one project three times. A Grand Drydock speeds up a shipyard. For supplies use Company Plan, Mine Ore and Mine Ice. Check the old job before transmitting.",
            "A gate links two owned ports. The first stage fixes the other end. A deep-core stripper mines a finite deposit. In Frontier, survey it, unload the buffer and service the machine.");
    }
}

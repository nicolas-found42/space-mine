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
                ? $"Keep {campaign.Spec(research.Lab).Name} supplied. Wait for the unlock. About {Math.Max(0, research.ReadyTick - campaign.State.Tick) / Campaign.TicksPerSecond}s left if power holds."
                : $"Open Discovery. Start Extraction Research at Wake for {quote.Cost} credits and {quote.Data} data. You have {campaign.State.Governance?.OperationalData ?? 0} data. {quote.Blocker}",
            "Look for the unlock. Extraction improves yield. A prototype run lets a yard build one hull. Check licenses and materials before committing to production.");
    }

    // The sponsored work often finishes while the pilot is on another lesson.
    private PhaseFiveVictoryProject? FinishedAmbition =>
        campaign.State.PhaseFive?.VictoryProjects?.Where(p => p.Complete).MaxBy(p => p.CompletedTick);

    private static string AmbitionReceipt(PhaseFiveVictoryProject project) =>
        $"{project.Name} finished in the background. Your sponsorship paid {project.SpentCredits} cr for {project.Progress}/{project.Required} work.";

    private Sector ConstructionPort()
    {
        var project = campaign.State.Endgame?.Megastructures.OrderByDescending(m => m.Stage)
            .FirstOrDefault(m => campaign.At(m.Sector).Port is { Owner: Banner.Freehold, Integrity: > 0 });
        return project == null ? campaign.At(Catalog.Home) : campaign.At(project.Sector);
    }

    private string ConstructionFocus()
    {
        var build = campaign.State.Endgame?.Megastructures
            .Where(m => m.Sector == selectedSector).MaxBy(m => m.Stage);
        var kind = build?.Kind ?? (campaign.At(selectedSector).Port?.Has(Facility.Shipyard) == true
            ? MegastructureKind.GrandDrydock : MegastructureKind.DeepCoreStripper);
        var label = kind switch
        {
            MegastructureKind.GrandDrydock => "GRAND DRYDOCK",
            MegastructureKind.DeepCoreStripper => "DEEP-CORE STRIPPER",
            _ => "JUMP GATE PAIR"
        };
        return $"{label} · {build?.Stage ?? 0}/3";
    }

    private (string, string, string) ConstructionNote()
    {
        var sector = ConstructionPort();
        var stock = sector.Port?.Stock ?? default;
        var stage = campaign.State.Endgame?.Megastructures.Where(m => m.Sector == sector.Id).Max(m => (int?)m.Stage) ?? 0;
        var receipt = stage == 0 && FinishedAmbition is { } project ? AmbitionReceipt(project) + " " : "";
        return ($"{receipt}{campaign.Spec(sector.Id).Name} · Stage {stage}/3 · {stock.Alloy} alloy · {Counted(stock.Cells, "cell")}. Each stage costs {Campaign.MegastructureStageCredits} credits, 25 alloy and 15 cells from this depot.",
            "Facilities → Open Sector. Pick one project three times. A drydock speeds up a yard. Short at Wake? In Company Plan use Mine Ore for alloy or Mine Ice for cells. Haulers leave only ten cells.",
            "A gate links two owned ports. The first stage fixes the other end. A deep-core stripper mines a finite deposit. In Frontier, survey it, unload the buffer and service the machine.");
    }
}

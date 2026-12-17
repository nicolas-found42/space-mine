using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private Campaign? observedYardCampaign;
    private (SectorId Sector, YardProjectId Project, YardCondition Condition, YardPhase Phase, bool Limited)? observedYardWork;

    private void UpdateYardWorkCue()
    {
        if (observedYardCampaign != campaign)
        {
            observedYardCampaign = campaign;
            observedYardWork = null;
        }

        if (deck != Deck.Atlas && (deck != Deck.Station || service != ServicePage.Shipyard))
        {
            observedYardWork = null;
            return;
        }

        var work = campaign.GetYardWorkStatus(selectedSector);
        if (work.Assessment.Project is not { Buyer: Banner.Freehold } project)
        {
            observedYardWork = null;
            return;
        }
        var next = (Sector: selectedSector, Project: project.Id, work.Assessment.Condition, project.Phase, Limited: work.ToolsRunning && work.UpkeepLimited);
        if (observedYardWork is { } prior && prior.Sector == next.Sector && prior.Project == next.Project &&
            (prior.Condition != next.Condition || prior.Phase != next.Phase || prior.Limited != next.Limited))
            audio.Play(work.ToolsRunning && !work.UpkeepLimited ? NoticeKind.Claim : NoticeKind.Alert, worldTime, muted, .55f);
        observedYardWork = next;
    }

    private static string YardWorkers(YardWorkStatus work) => work.Assessment.Condition switch
    {
        YardCondition.MissingInputs => "WORK CREW WAITING FOR MATERIALS",
        YardCondition.MissingFunds => "WORK CREW WAITING FOR FUNDS",
        YardCondition.TreasuryFull => "WORK CREW WAITING FOR TREASURY SPACE",
        YardCondition.AccessClosed => "WORK CREW STOOD DOWN · ACCESS CLOSED",
        YardCondition.HaltedBySiege => "WORK CREW IN SHELTER",
        YardCondition.Damaged => "WORK CREW WAITING FOR YARD REPAIRS",
        YardCondition.RegistryFull => "LAUNCH CREW WAITING FOR REGISTRY SPACE",
        YardCondition.Working when work.ToolsRunning && work.UpkeepLimited => "WORK CREW ON REDUCED THROUGHPUT",
        YardCondition.Working when work.ToolsRunning => "WORK CREW ASSEMBLING FRAME",
        YardCondition.Working => "WORK CREW PREPARING SLIPWAY",
        _ => "SLIPWAY STANDBY"
    };

    private string YardSupplyHint(SectorId at, YardWorkStatus work)
    {
        var blocker = work.Assessment.Condition switch
        {
            YardCondition.HaltedBySiege => "CLEAR HOSTILES TO RESUME",
            YardCondition.Damaged => "RESTORE STATION INTEGRITY TO RESUME",
            YardCondition.AccessClosed => "RESTORE PORT ACCESS TO RESUME",
            YardCondition.MissingFunds => $"{work.Assessment.MissingCredits:N0} CR SHORT",
            YardCondition.RegistryFull => "NO FLEET REGISTRY SLOTS",
            _ => null
        };
        if (blocker is not null) return blocker;
        var funding = work.Assessment.Missing;
        var inputs = funding.Total > 0 ? funding : work.UpkeepMissing;
        if (inputs.Total > 0)
        {
            var materials = Catalog.Materials
                .Where(material => inputs[material] > 0)
                .Select(material => $"{inputs[material]} T {Campaign.MaterialName(material).ToUpperInvariant()}" +
                    InboundSuffix(at, material, StockPool.Depot));
            var department = funding.Total > 0 ? "DEPOT NEEDS" : "UPKEEP NEEDS";
            return $"{department} {string.Join(" / ", materials)}";
        }
        if (work.UpkeepCreditsNeeded > 0) return $"UPKEEP TREASURY SHORT {work.UpkeepCreditsNeeded:N0} CR";
        if (work.UpkeepLimited) return "UPKEEP STOCKED · AWAITING NEXT CYCLE";
        return work.Assessment.Project?.Phase == YardPhase.AwaitingFunding ? "INPUTS AVAILABLE" : "INPUTS COMMITTED";
    }

    private void OpenYardSupplyFromAtlas(SectorId id, YardWorkStatus work)
    {
        var port = campaign.At(id).Port;
        SelectChartSector(id);
        if (work.ShortMaterial is { } material && port is { Owner: Banner.Freehold } && port.Has(Facility.Exchange))
        {
            Navigate(Deck.Atlas);
            ResetAtlasLimitTicket();
            atlasLimitMaterial = material;
            atlasLimitUnits = Math.Clamp(work.ShortUnits, 1, 200);
            SyncAtlasLimitPrice();
            return;
        }
        service = work.ShortUnits > 0 ? ServicePage.Exchange : ServicePage.Shipyard;
        freightBoard = work.ShortUnits > 0;
        incomingRelief = freightBoard;
        freightOfferIndex = 0;
        Navigate(Deck.Station);
    }

    private void DrawYardAssemblyMask(YardWorkStatus work, Rectangle frame)
    {
        if (work.WorkFraction >= 1f) return;
        var complete = (int)MathF.Round(frame.Width * work.WorkFraction);
        var unfinished = new Rectangle(frame.X + complete, frame.Y, frame.Width - complete, frame.Height);
        draw.Box(unfinished, Ink.Alpha(Instrument, 177));
        draw.Dash(new(unfinished.Left, unfinished.Top), new(unfinished.Left, unfinished.Bottom),
            Ink.Alpha(work.ToolsRunning ? Cyan : Ink.Amber, 140), 8f, 1.2f);
    }

    private void DrawYardGantry(Rectangle rail, YardWorkStatus work)
    {
        var progress = work.WorkFraction;
        var travel = work.ToolsRunning && !reducedMotion && !planningPaused
            ? 2.1f * MathF.Sin(worldTime * (.8f + work.Assessment.WorkPerSecond * .44f))
            : 0;
        var x = rail.Left + 39 + progress * (rail.Width - 78) + travel;
        var active = work.ToolsRunning && !planningPaused;
        var tint = active && !work.UpkeepLimited ? Cyan : Ink.Amber;
        var top = rail.Y + rail.Height * .23f;
        var bottom = rail.Y + rail.Height * .77f;
        draw.Line(new(x, top), new(x, bottom), Ink.Alpha(tint, 140), 2);
        draw.Rect(x - 8, top - 3, 16, 6, tint);
        draw.Rect(x - 8, bottom - 3, 16, 6, tint);
        draw.Circle(new(x, rail.Center.Y), 4, tint, 1.5f, 8);
        if (active && !reducedMotion && !settings.LowFlash)
            draw.Glow(new(x, rail.Center.Y), 12 + MathF.Abs(travel) * 4, Ink.Alpha(tint, 90));
    }

    private bool DrawAtlasYardWork(SectorId id, Port port, int y)
    {
        if (port.Build is not { Buyer: Banner.Freehold }) return false;
        var work = campaign.GetYardWorkStatus(id);
        var project = work.Assessment.Project!;
        var color = work.ToolsRunning ? Ink.Mint : Ink.Amber;
        DrawTrimmed($"{Catalog.Ship(project.Hull).Name.ToUpperInvariant()} · {project.Work}/{project.WorkTarget} WORK",
            1036, y, 347, 13, color);
        DrawTrimmed(YardSupplyHint(id, work), 1036, y + 18, 347, 12, Ink.Dim);
        return true;
    }
}

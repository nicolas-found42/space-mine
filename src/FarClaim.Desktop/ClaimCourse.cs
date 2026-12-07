using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private readonly record struct ClaimCourse(SectorId Destination, int Hops);
    private ClaimCourse? claimCourse;

    private static bool IsUnchartedAnchor(Sector sector) => sector is { Port: null, Controller: null };

    private static bool IsOpenClaimAnchor(Sector sector) => IsUnchartedAnchor(sector) && sector.HostileSeconds <= 0;

    private bool ClaimCourseInterrupted => claimCourse is { } course && !IsOpenClaimAnchor(campaign.At(course.Destination));

    private (SectorId Destination, int Hops)? AlternateClaimAnchor()
    {
        var ship = campaign.Flagship;
        (SectorId Destination, int Hops)? best = null;
        var bestExtendsCorridor = false;
        foreach (var sector in campaign.State.Sectors)
        {
            if (sector.Id == ship.Sector || !IsOpenClaimAnchor(sector) ||
                !campaign.FindLane(ship.Sector, sector.Id, ship.Banner, false, out _, out var hops))
                continue;

            var extendsCorridor = NeighboringHomeLink(sector.Id) is not null;
            if (best is { } previous && (bestExtendsCorridor && !extendsCorridor ||
                bestExtendsCorridor == extendsCorridor && previous.Hops <= hops))
                continue;
            best = (sector.Id, hops);
            bestExtendsCorridor = extendsCorridor;
        }
        return best;
    }

    private SectorId? NeighboringHomeLink(SectorId sector)
    {
        foreach (var lane in Catalog.Lanes)
        {
            if (lane.A == sector && atlasBoard.CorridorReachable[lane.B.Value]) return lane.B;
            if (lane.B == sector && atlasBoard.CorridorReachable[lane.A.Value]) return lane.A;
        }
        return null;
    }

    private bool UpdateClaimCourse(SectorId destination)
    {
        var ship = campaign.Flagship;
        if (!IsOpenClaimAnchor(campaign.At(destination)) ||
            !campaign.FindLane(ship.Sector, destination, ship.Banner, false, out var next, out var hops))
        {
            claimCourse = null;
            laneLocked = false;
            ChooseAtlasLayer(ChartLayer.Claims);
            SelectChartSector(destination);
            Navigate(Deck.Atlas);
            if (!atlasPaused) ToggleAtlasPause();
            Toast($"{Catalog.Sector(destination).Name} claim course unavailable. Review Atlas.", false);
            return false;
        }
        if (hops == 0)
        {
            claimCourse = null;
            laneLocked = false;
            constructionAnchor = destination;
            return true;
        }

        claimCourse = new(destination, hops);
        constructionAnchor = null;
        selectedJump = next;
        laneLocked = true;
        return true;
    }
}

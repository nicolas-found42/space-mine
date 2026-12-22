using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private readonly record struct ClaimCourse(SectorId Destination, int Hops, bool Anchor = true, SectorId? Via = null);
    private ClaimCourse? claimCourse;

    private static bool IsUnchartedAnchor(Sector sector) => sector is { Port: null, Controller: null };

    private static bool IsOpenClaimAnchor(Sector sector) => IsUnchartedAnchor(sector) && sector.HostileSeconds <= 0;

    private bool ClaimCourseInterrupted => claimCourse is { Anchor: true } course && !IsOpenClaimAnchor(campaign.At(course.Destination));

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
        foreach (var lane in campaign.Network.Lanes)
        {
            if (lane.A == sector && atlasBoard.CorridorReachable[lane.B.Value]) return lane.B;
            if (lane.B == sector && atlasBoard.CorridorReachable[lane.A.Value]) return lane.A;
        }
        return null;
    }

    private SectorId? waypoint;

    private string PlotKey => controllerActive ? PadLabel(Buttons.LeftStick) : Shortcut(Bind.AtlasPlot);
    private string WaypointKey => controllerActive ? PadLabel(Buttons.X) : Shortcut(Bind.AtlasWaypoint);

    private string FlightPlanCaption()
    {
        var here = selectedSector == campaign.Flagship.Sector;
        var tip = here ? $"{PlotKey} clear course" : $"{PlotKey} plot course";
        var stop = waypoint is { } via ? $"{WaypointKey} clear {campaign.Spec(via).Mark}" : $"{WaypointKey} add stop";
        if (campaign.PlotFlight(selectedSector, waypoint) is not { } route)
            return $"No safe course   ·   {stop}";
        var fuel = route.WingFuel is { } tank ? $"   ·   Wing {tank} fuel / {route.ToStop} needed" : "";
        var duty = campaign.Flagship.Payload > 0 && route.Hops > 0
            ? campaign.MeridianTransitDuty(campaign.Flagship.Sector, route.Next) : 0;
        var customs = duty > 0 ? $"   ·   Next crossing customs {duty} CR" : "";
        return $"{tip} · {Counted(route.Hops, "hop")}   ·   {stop}{fuel}{customs}";
    }

    private void MarkWaypoint()
    {
        if (waypoint == selectedSector || selectedSector == campaign.Flagship.Sector)
        {
            waypoint = null;
            Toast("Stop removed.", true);
            return;
        }
        if (campaign.PlotFlight(selectedSector) is not { } route)
        {
            Toast("No safe course to this stop.", false);
            return;
        }
        waypoint = selectedSector;
        var sector = campaign.At(selectedSector);
        var stock = sector.Port is { Owner: Banner.Freehold } port ? $"{port.Stock.Cells} depot cells" : "no Freehold depot";
        Toast($"Via {campaign.Spec(selectedSector).Name} · {Counted(route.Hops, "hop")} · {stock}. Select destination and press {PlotKey}.", true);
    }

    private void PlotFlight()
    {
        if (selectedSector == campaign.Flagship.Sector)
        {
            waypoint = null;
            claimCourse = null;
            laneLocked = false;
            constructionAnchor = null;
            Toast("Course cleared.", true);
            return;
        }
        var via = waypoint == selectedSector ? null : waypoint;
        if (!RefreshCourse(new(selectedSector, 0, false, via))) return;
        if (practice is { Drill.Id: 16 } run) run.CourseJumps = 0;
        Navigate(Deck.Cockpit);
        var hint = controllerActive ? $"Fly to each gate. {FlightKey(Buttons.B)} jumps." : "Use 2 then 8 to approach each gate. J jumps.";
        Toast($"Course to {campaign.Spec(selectedSector).Name}. {hint}", true);
    }

    private bool RefreshCourse(ClaimCourse course)
    {
        if (course.Anchor) return UpdateClaimCourse(course.Destination);
        var via = course.Via == campaign.Flagship.Sector ? null : course.Via;
        if (campaign.PlotFlight(course.Destination, via) is not { } route)
        {
            claimCourse = null;
            laneLocked = false;
            Navigate(Deck.Atlas);
            SetPlanningPause(true);
            SelectChartSector(course.Destination);
            waypoint = via;
            Toast("No safe lane. Check the course in Atlas.", false);
            return false;
        }
        constructionAnchor = null;
        laneLocked = route.Hops > 0;
        claimCourse = laneLocked ? course with { Hops = route.Hops, Via = via } : null;
        if (laneLocked) selectedJump = route.Next;
        else Toast($"Arrived in {campaign.Spec(course.Destination).Name}.", true);
        if (course.Via != via)
            Toast($"Reached waypoint. {Counted(route.Hops, "hop")} left. Check escort fuel before jumping.", true);
        return true;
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
            SetPlanningPause(true);
            Toast($"{campaign.Spec(destination).Name} claim course unavailable. Review Atlas.", false);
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

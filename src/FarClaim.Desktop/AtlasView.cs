using System.Globalization;
using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle[] AtlasLayerControls =
        [new(1008, 142, 92, 39), new(1102, 142, 92, 39), new(1196, 142, 102, 39), new(1300, 142, 105, 39)];
    private readonly AtlasBoard atlasBoard = new();
    private ProductionOverlay? atlasProduction;
    private static readonly Rectangle AtlasPauseControl = new(764, 186, 237, 27);
    private static readonly Rectangle AtlasNarrowPauseControl = new(515, 142, 235, 31);

    private static readonly Rectangle AtlasPlot = new(38, 218, 960, 590);
    private readonly List<Rectangle> atlasForeground = new(48);
    private readonly HashSet<SectorId> atlasCorridorLinks = [];
    private readonly List<SectorId> atlasDepartures = [];
    private int departurePage;
    private int atlasLayoutChecks;
    private bool MapMarkerHasFocus => focus >= 0 && focus < hotspots.Count && hotspots[focus].ChartSector is not null;

    private bool CompactChart => campaign.State.Config?.Geography is not null ||
        Catalog.SectorCount - (campaign.State.Config?.Uncharted.Count ?? 0) > 20;
    private SectorId? chartHighlight;

    // Older large saves stored closely spaced positions. Move their screen markers
    // to the nearest unused cell, without changing the bearings of their gates.
    private static readonly Lazy<Vector2[]> LegacyMarkers = new(() =>
    {
        var free = (from x in Enumerable.Range(0, 19) from y in Enumerable.Range(0, 9)
                    select new Vector2(81 + 48 * x, 275 + 55 * y)).ToList();
        var positions = new Vector2[Catalog.SectorCount];
        for (var i = 0; i < positions.Length; i++)
        {
            var map = Catalog.Sector(new(i)).Map;
            var ideal = new Vector2(60 + map.X * 918, 252 + map.Y * 510);
            positions[i] = free.MinBy(point => Vector2.DistanceSquared(ideal, point));
            free.Remove(positions[i]);
        }
        return positions;
    });

    private Vector2 MapPoint(SectorId id)
    {
        if (CompactChart && campaign.State.Config?.Geography is null) return LegacyMarkers.Value[id.Value];
        var point = campaign.Spec(id).Map;
        return CompactChart ? new(60 + point.X * 918, 252 + point.Y * 510)
            : new(71 + point.X * 920, 234 + point.Y * 565);
    }

    private void DrawAtlas()
    {
        atlasBoard.Refresh(campaign, selectedSector, commodity, layer == ChartLayer.Claims);
        atlasProduction = layer == ChartLayer.Production ? campaign.BuildProductionOverlay(commodity) : null;
        atlasForeground.Clear();
        atlasCorridorLinks.Clear();
        atlasDepartures.Clear();

        var caption = campaign.State.Progress.Won
            ? $"THE FAR CLAIM RATIFIED  /  {ribbonClaims} IN SUPPLIED GROUP"
            : layer switch
            {
                ChartLayer.Routes => "Track active cargo corridors, transit flow, and stalled ships.",
                ChartLayer.Markets => "Compare exchange spreads, stock depth, and lane arbitrage.",
                ChartLayer.Production => "Compare commodity surpluses, deficits, throughput and downstream demand.",
                _ => "Choose a sector to inspect its supply and plot a course."
            };
        if (routeDraft is null && postureDraft is null && occupiedClaimReview is null &&
            (selectedSector != campaign.Flagship.Sector || waypoint != null || claimCourse != null))
            caption = FlightPlanCaption();
        if (!landscapeConsole) Heading("Sector atlas", caption);
        Control(stackedAtlas ? AtlasNarrowPauseControl : AtlasPauseControl, "ATLAS PLANNING PAUSE", TogglePlanningPause,
            selected: planningPaused, style: ControlStyle.Tab, glyph: Mark.Standby, shortcut: "P",
            visible: planningPaused ? "RESUME CAMPAIGN" : "PAUSE CAMPAIGN");
        var layerShortcuts = routeDraft is null && postureDraft is null;
        Control(AtlasLayerControls[0], "CLAIMS", () => ChooseAtlasLayer(ChartLayer.Claims), true, layer == ChartLayer.Claims,
            ControlStyle.Tab, shortcut: layerShortcuts ? "1" : null);
        Control(AtlasLayerControls[1], "ROUTES", () => ChooseAtlasLayer(ChartLayer.Routes), true, layer == ChartLayer.Routes,
            ControlStyle.Tab, shortcut: layerShortcuts ? "2" : null);
        Control(AtlasLayerControls[2], "MARKETS", () => ChooseAtlasLayer(ChartLayer.Markets), true, layer == ChartLayer.Markets,
            ControlStyle.Tab, shortcut: layerShortcuts ? "3" : null);
        Control(AtlasLayerControls[3], "OUTPUT", () => ChooseAtlasLayer(ChartLayer.Production), true, layer == ChartLayer.Production,
            ControlStyle.Tab, shortcut: layerShortcuts ? "4" : null);
        if (!stackedAtlas && !WideAtlas && layerShortcuts) DrawMapFocusHint(992, 148);
        if (stackedAtlas)
            Control(new(764, 142, 237, 39), atlasDossier ? "ENLARGE CHART" : "INSPECT SECTOR",
                () => SetAtlasDossier(!atlasDossier), style: ControlStyle.Primary, glyph: atlasDossier ? Mark.Atlas : Mark.Scanner);
        var selected = campaign.At(selectedSector);
        Surface(new(38, 218, 960, 625), Cyan);
        if (!directDossier) DrawDossierSurface(selected);
        var grid = new Rectangle(62, 232, 914, 550);
        Illustration(art.Wake, grid, CompactChart ? 25 : 62);
        // Match the normalized sector coordinates even though the plot is wider than it is tall.
        for (var i = 0; i <= 9; i++)
        {
            var x = 71 + i * 92;
            var y = 234 + i * 56.5f;
            draw.Rect(x, 234, 1, 546, Ink.Alpha(Cyan, 33));
            draw.Rect(71, y, 904, 1, Ink.Alpha(Cyan, 33));
        }

        if (layer == ChartLayer.Claims)
        {
            foreach (var sector in campaign.State.Sectors)
            {
                if (sector.Controller is not { } owner) continue;
                var spot = MapPoint(sector.Id);
                var tint = AtlasBoard.BannerColor(owner);
                var supplied = campaign.Supplied(sector.Id);
                var level = sector.Port?.Level ?? 1;
                var auraSize = 186f + level * 26f;
                var glowAlpha = supplied ? 69 + level * 8 : 38;
                draw.Glow(spot, auraSize, Ink.Alpha(tint, glowAlpha));
                if (supplied)
                    draw.Circle(spot, 40f + level * 2f, Ink.Alpha(tint, 78), 1f, 48);
            }
            DrawTerritoryBorders();
        }

        chartHighlight = null;
        if (!CompactChart) DrawChartScale();
        var flagshipSector = campaign.Flagship.Sector;
        var contestPhase = reducedMotion ? 0f : worldTime * AtlasBoard.ContestDashSpeedPx;
        var navPhase = reducedMotion ? 0f : worldTime * AtlasBoard.NavDashSpeedPx;
        var showDepartures = layer == ChartLayer.Claims && selectedSector == flagshipSector &&
            !laneLocked && routeDraft is null && claimCourse is null;
        for (var i = 0; i < atlasBoard.LaneCount; i++)
        {
            var lane = atlasBoard.Lanes[i];
            if (!campaign.Charted(lane.A) || !campaign.Charted(lane.B)) continue;
            var a = campaign.At(lane.A);
            var b = campaign.At(lane.B);
            var start = MapPoint(lane.A);
            var stop = MapPoint(lane.B);
            var common = a.Controller.HasValue && a.Controller == b.Controller ? a.Controller : null;
            var tint = common is { } owner ? Ink.Alpha(AtlasBoard.BannerColor(owner), 184) : Ink.Alpha(Ink.Dim, CompactChart ? 135 : 180);

            if (layer == ChartLayer.Claims && common is { } corridorOwner)
            {
                var link = AtlasBoard.BannerColor(corridorOwner);
                draw.Line(start, stop, Ink.Alpha(link, 30), 59);
                draw.Line(start, stop, Ink.Alpha(link, 39), 37);
                var bothSupplied = campaign.HasUncontestedSupply(lane.A) && campaign.HasUncontestedSupply(lane.B);
                if (bothSupplied)
                {
                    draw.Line(start, stop, Ink.Alpha(AtlasBoard.BannerColor(corridorOwner), 38), 16f);
                    if (corridorOwner == Banner.Freehold && atlasBoard.IsCorridorLane(lane.A, lane.B))
                    {
                        var axis = Vector2.Normalize(stop - start);
                        var offset = new Vector2(-axis.Y, axis.X) * 3;
                        draw.Line(start + offset, stop + offset, Ink.Alpha(Ink.Amber, 145), 1.7f);
                        draw.Line(start - offset, stop - offset, Ink.Alpha(Ink.Amber, 145), 1.7f);
                        draw.Dash(start, stop, Ink.Alpha(Ink.Amber, 186), 21, 1.5f, navPhase);
                        if (probeDirectory is not null)
                        {
                            atlasCorridorLinks.Add(lane.A);
                            atlasCorridorLinks.Add(lane.B);
                        }
                    }
                }
            }

            draw.Line(start, stop, Ink.Alpha(Ink.Background, 162), 5f);
            var firstReading = atlasBoard.Telemetry.Read(lane.A);
            var secondReading = atlasBoard.Telemetry.Read(lane.B);
            if (firstReading is { Live: true, Contested: true } || secondReading is { Live: true, Contested: true })
                draw.Dash(start, stop, Ink.Alpha(Ink.Red, 185), 12f, 2f, contestPhase);
            else if (layer != ChartLayer.Claims && (!firstReading.Live || !secondReading.Live))
                draw.Dash(start, stop, Ink.Alpha(tint, 95), 7f, 1.25f);
            else
                draw.Line(start, stop, tint, common is not null ? 2.4f : CompactChart ? 1.35f : 2f);

            if (showDepartures && (lane.A == flagshipSector || lane.B == flagshipSector))
            {
                var destination = lane.A == flagshipSector ? lane.B : lane.A;
                if (campaign.CanPilotJump(flagshipSector, destination) &&
                    !firstReading.Contested && !secondReading.Contested)
                {
                    atlasDepartures.Add(destination);
                    var outbound = lane.A == flagshipSector;
                    draw.Line(start, stop, Ink.Alpha(Cyan, 54), 13f);
                    draw.Line(start, stop, Cyan, 4f);
                    DrawLaneDirection(outbound ? start : stop, outbound ? stop : start, Cyan);
                }
            }

            var isLockedLane = laneLocked && ((lane.A == flagshipSector && lane.B == selectedJump)
                || (lane.B == flagshipSector && lane.A == selectedJump));
            if (isLockedLane)
            {
                var from = lane.A == flagshipSector ? start : stop;
                var to = lane.A == flagshipSector ? stop : start;
                DrawLaneDirection(from, to, Ink.Amber);
                draw.Line(from, to, Ink.Alpha(Ink.Amber, 62), 6f);
                draw.Dash(from, to, Ink.Alpha(Ink.Amber, 210), 14f, 1.8f, navPhase);
            }
            else if (atlasBoard.LaneOnSelectedPath[i])
            {
                var from = atlasBoard.LaneSelectedForward[i] ? start : stop;
                var to = atlasBoard.LaneSelectedForward[i] ? stop : start;
                DrawLaneDirection(from, to, Cyan);
                draw.Dash(from, to, Cyan, 12f, 2.5f, navPhase);
            }
        }

        if (campaign.State.Endgame?.Megastructures is { } projects)
            foreach (var paired in projects)
            {
                if (paired is not { Kind: MegastructureKind.JumpGatePair, Complete: true, LinkedSector: { } destination } ||
                    !campaign.HasJumpGateLink(paired.Sector, destination)) continue;
                var selectedLink = laneLocked && (paired.Sector == flagshipSector && destination == selectedJump ||
                    destination == flagshipSector && paired.Sector == selectedJump);
                draw.Dash(MapPoint(paired.Sector), MapPoint(destination), selectedLink ? Ink.Amber : Ink.Alpha(Cyan, 175),
                    7f, 2.3f, navPhase);
            }

        if (routeDraft is not null) DrawDraftPath();
        else if (layer == ChartLayer.Routes) DrawRouteLines();
        else if (layer == ChartLayer.Markets) DrawMarketArbitrageLanes();

        // Clickable interrupted lanes: an assigned lane whose ship is stalled
        // exposes a map hotspot that selects the responsible hull and reason.
        if (layer is ChartLayer.Routes or ChartLayer.Claims && routeDraft is null)
        {
            foreach (var ship in campaign.State.Ships)
            {
                if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == campaign.Flagship.Id || !IsStalled(ship))
                    continue;
                if (ship.TransitSeconds != 0 || !campaign.Charted(ship.Sector)) continue;
                var destination = ship.Shipment?.Destination ?? ship.Order.Destination;
                if (destination == ship.Sector) destination = ship.Order.Source;
                if (destination == ship.Sector || !campaign.Charted(destination)) continue;
                var hop = campaign.FindLane(ship.Sector, destination, ship.Banner, false, out var first, out _)
                    ? first : destination;
                if (hop == ship.Sector || !campaign.Charted(hop)) continue;
                var startPt = MapPoint(ship.Sector);
                var stopPt = MapPoint(hop);
                var middle = (startPt + stopPt) * .5f;
                draw.Circle(middle, 9f, Ink.Alpha(Ink.Red, 190), 1.6f, 14);
                draw.Line(middle - new Vector2(3.5f, 0), middle + new Vector2(3.5f, 0), Ink.Red, 1.6f);
                draw.Line(middle - new Vector2(0, 3.5f), middle + new Vector2(0, 3.5f), Ink.Red, 1.6f);
                nextHotspots.Add(new(new Rectangle((int)middle.X - 17, (int)middle.Y - 17, 34, 34),
                    $"INTERRUPTED LANE · {ship.Name}", () => FocusAtlasShip(ship), true));
            }
        }

        if (layer == ChartLayer.Claims && campaign.State.Progress.CorridorProof is { } proof)
        {
            var path = campaign.CorridorProofRoute(proof.Offer);
            for (var i = 1; i < path.Count; i++)
                draw.Dash(MapPoint(path[i - 1]), MapPoint(path[i]), Ink.Amber, 14, 3, navPhase);
        }
        if (layer == ChartLayer.Routes) DrawLaneRiskPatterns();
        if (layer == ChartLayer.Routes && routeDraft is null) DrawFreightContractLines(navPhase);
        if (layer == ChartLayer.Routes)
            draw.Text("LANE WIDTH · FULFILLED T / 60s · RING RESERVED · DOT LOADED · HATCH RAID RISK", 64, 773, 11, Ink.Dim);
        foreach (var sector in campaign.State.Sectors)
            if (campaign.Charted(sector.Id)) DrawMapSector(sector);
        // Physical raider flotillas are visible on the chart with their size and
        // whether they are in transit, so a player can intercept or screen them. They are placed after the
        // sectors, in the first corner beside the point where the cross and label clear every drawn mark.
        if (campaign.RaiderFleets is { Count: > 0 } raiders && layer is ChartLayer.Claims or ChartLayer.Routes)
        {
            foreach (var raider in raiders)
            {
                var at = MapPoint(raider.Position);
                var raiderLabel = $"RAIDER {raider.Hull}/{raider.MaximumHull}";
                var labelWidth = draw.Mono.Measure(raiderLabel, 11);
                var (marker, labelAt) = PlaceRaider(at, labelWidth);
                draw.Circle(marker, 8f, Ink.Alpha(Ink.Red, 220), 1.7f, 12);
                draw.Line(marker + new Vector2(-4, 0), marker + new Vector2(4, 0), Ink.Red, 1.7f);
                draw.Line(marker + new Vector2(0, -4), marker + new Vector2(0, 4), Ink.Red, 1.7f);
                if (labelAt is { } placedLabel) DrawAtlasLabel(raiderLabel, placedLabel, 11, Ink.Red);
            }
        }
        if (CompactChart)
        {
            var at = chartHighlight ?? selectedSector;
            var detail = campaign.Spec(at);
            var role = at == campaign.Flagship.Sector ? "YOU" : campaign.IsDeadspace(at) ? "PASSAGE" : detail.Biome.ToString();
            DrawTrimmed($"{detail.Mark}   {detail.Name}    /    {role}    /    {ShortMaterial(detail.Ore)} + {ShortMaterial(detail.Trace)}",
                250, 229, 540, 15, Cyan);
            if (atlasLens == AtlasLens.Standard && layer == ChartLayer.Claims)
                draw.Text("1 LINK = 1 JUMP", 834, 230, 13, Ink.Dim);
            else
                DrawMapSectorSubLabel(campaign.At(at), at.Value, atlasBoard.IsValidSector(at.Value), new(883, 229));
        }
        if (atlasLens != AtlasLens.Standard)
            draw.Text($"LENS · {LensName}", 56, 220, 12, Ink.Amber);
        if (probeDirectory is not null) atlasLayoutChecks++;
        DrawAtlasFooter();
        if (directDossier) dossierHotspotStart = nextHotspots.Count;
        else DrawSectorInspector(selected);
    }

    private void DrawChartScale()
    {
        // The atlas is a graph. Geometric line length does not determine the number of jumps.
        for (var i = 4; i <= 8; i += 2)
        {
            var x = 71 + i * 92;
            draw.Rect(x - 19, 232, 38, 19, Ink.Background);
            draw.Text($"{i / 10f:0.0}", x - 13, 235, 12, Ink.Dim);
        }
        var start = new Vector2(82, 261);
        var end = start + new Vector2(92, 0);
        draw.Line(start, end, Cyan, 2);
        draw.Circle(start, 5, Cyan, 3);
        draw.Circle(end, 5, Cyan, 3);
        draw.Text("0.1 GRID", 193, 252, 15, Cyan);
        DrawTrimmed("1 LINK = 1 JUMP", 82, 283, 201, 16, Ink.Text);
        CheckAtlasMark(new Rectangle(62, 251, 223, 70));
    }

    private void DrawLaneDirection(Vector2 from, Vector2 to, Color tint)
    {
        var axis = Vector2.Normalize(to - from);
        var side = new Vector2(-axis.Y, axis.X);
        var tip = Vector2.Lerp(from, to, .54f);
        draw.Circle(tip - axis * 5, 11, Ink.Background, 13);
        draw.Polyline([tip - axis * 15 + side * 9, tip, tip - axis * 15 - side * 9], tint, 4);
    }

    private void DrawWideAtlasHeading()
    {
        var caption = planningPaused ? "Campaign paused" : campaign.State.Progress.Won
            ? $"Ratified · {ribbonClaims} in group"
            : layer switch
            {
                ChartLayer.Routes => "Freight and delays",
                ChartLayer.Markets => "Prices and stock",
                ChartLayer.Production => "Surplus and throughput",
                _ => "Relay supply and links"
            };
        var x = consoleToolbar.Left + 2;
        var y = consoleToolbar.Top;
        draw.Begin();
        draw.Head("Sector atlas", x, y, 29, Ink.Text);
        draw.Rect(x, y + 31, 31, 1, Ink.Amber);
        DrawTrimmed(caption, x, y + 38, consoleToolbar.Width - 4, 14, planningPaused ? Ink.Amber : Ink.Dim);
        if (routeDraft is null && postureDraft is null)
        {
            var pause = sideControls[4].Destination;
            DrawMapFocusHint(pause.Right, pause.Bottom + 14);
        }
        draw.End();
    }

    private void DrawMapSector(Sector sector)
    {
        var id = sector.Id;
        var idx = id.Value;
        var validIdx = atlasBoard.IsValidSector(idx);
        var position = MapPoint(id);
        var spec = campaign.Spec(id);
        var selected = id == selectedSector;
        var controller = sector.Controller;
        var portOwner = sector.Port?.Owner;
        var distinctOwner = portOwner is not null && controller != portOwner;
        var tint = controller is { } owner ? AtlasBoard.BannerColor(owner) : Ink.Dim;
        var hotspotRect = CompactChart ? new Rectangle((int)position.X - 19, (int)position.Y - 18, 38, 49)
            : new Rectangle((int)position.X - 36, (int)position.Y - 20, 72, 63);
        var hovered = hotspotRect.Contains(cursor.ToPoint());
        var keyed = HasKeyboardFocus(hotspotRect, spec.Name);
        var spot = CompactChart ? new Rectangle((int)position.X - 13, (int)position.Y - 13, 26, 26)
            : new Rectangle((int)position.X - 19, (int)position.Y - 19, 38, 38);
        if (hovered || keyed) chartHighlight = id;

        CheckAtlasMark(spot);
        var halo = controller.HasValue ? tint : Procedural.Biomes[(int)spec.Biome];
        var quiet = CompactChart && !selected && !keyed && !hovered && controller is null &&
            sector.Port is null && id != waypoint && id != campaign.Flagship.Sector && !campaign.IsDeadspace(id);
        if (quiet)
        {
            draw.Glow(position, 44, Ink.Alpha(halo, 175));
            draw.Circle(position, 4, halo, 3);
            draw.Circle(position, 1.5f, Ink.Text, 3);
        }
        else
        {
            draw.Glow(position, selected ? 100 : 68, Ink.Alpha(halo, selected ? 205 : 116));
            draw.Sprite(art.Planet(spec.Biome), position, spot.Width, spot.Height, idx * .42f, Color.White);
            draw.Circle(position, spot.Width / 2f, Ink.Alpha(halo, hovered || selected ? 255 : 161), controller.HasValue ? 2.3f : 1.3f);
        }
        if (controller.HasValue || distinctOwner)
        {
            draw.Circle(position, 13, Ink.Alpha(Ink.Background, 192), 7);
            draw.Circle(position, 5, Ink.Background, 11);
        }
        if (keyed) draw.Circle(position, 23, Cyan, 2);
        if (sector.Port is { } port)
            for (var tier = 0; tier < Math.Clamp(port.Level, 1, 3); tier++)
                draw.Rect(spot.Left + 6 + tier * 7, spot.Bottom - 4, 5, 2, tint);
        if (selected && CompactChart)
        {
            draw.CornerBrackets(new((int)position.X - 19, (int)position.Y - 18, 38, 34), Ink.Amber, 8);
        }
        else if (selected)
        {
            DrawNodeCollar(position, 32, Ink.Amber, 3);
            draw.Circle(position, 23, Ink.Amber, 1.5f);
            draw.Polyline([position + new Vector2(-5, -31), position + new Vector2(0, -26),
                position + new Vector2(5, -31)], Ink.Amber, 2);
        }
        else if (hovered) DrawNodeCollar(position, 28f, Ink.Alpha(Ink.Text, 110), 1.1f);

        if (laneLocked && id == selectedJump && id != campaign.Flagship.Sector && campaign.CanPilotJump(campaign.Flagship.Sector, id))
            DrawLockBrackets(position, 23f, Ink.Amber);

        if (validIdx) DrawMapSectorRing(sector, idx, position);

        var governmentMark = distinctOwner ? position - new Vector2(10, 0) : position;
        if (controller is { } banner) Glyph(banner, governmentMark, distinctOwner ? 8.5f : 9.5f, tint);
        else if (!quiet)
        {
            draw.Line(governmentMark - new Vector2(5, 0), governmentMark + new Vector2(5, 0), tint, 1.5f);
            draw.Line(governmentMark - new Vector2(0, 5), governmentMark + new Vector2(0, 5), tint, 1.5f);
        }
        if (distinctOwner && portOwner is { } tenant)
        {
            draw.Line(position - new Vector2(0, 12), position + new Vector2(0, 12), Ink.Border, 1.1f);
            Glyph(tenant, position + new Vector2(10, 0), 8.5f, AtlasBoard.BannerColor(tenant));
        }

        var signal = atlasBoard.Telemetry.Read(sector.Id);
        if (signal.Live && signal.Contested)
            DrawNodeCollar(position, 34, Ink.Alpha(Ink.Red, 205), 2);
        else if (!signal.Live && signal.Contested)
            DrawNodeCollar(position, 34, Ink.Alpha(Ink.Amber, 130), 1);
        var standing = AssessStanding(sector, out var contender);
        DrawNodeStanding(position, standing, contender);

        var nameTint = selected ? Ink.Amber : keyed || hovered ? Cyan : quiet ? Ink.Dim : Ink.Text;
        if (CompactChart)
        {
            var here = id == campaign.Flagship.Sector;
            if (!selected && (here || id == waypoint))
                draw.Circle(position, 17, here ? Ink.Amber : Cyan, 3);
            if (campaign.IsDeadspace(id))
                draw.Line(position - new Vector2(10, 10), position + new Vector2(10, 10), Ink.Amber, 2);
            DrawAtlasLabel(here ? "YOU" : id == waypoint ? "VIA" : spec.Mark, position + new Vector2(0, 14),
                13, here ? Ink.Amber : id == waypoint ? Cyan : nameTint);
        }
        else
        {
            if (id == waypoint && id != campaign.Flagship.Sector)
                DrawAtlasLabel("VIA", new(position.X, position.Y - 49), 13, Cyan);
            if (id == campaign.Flagship.Sector)
                DrawAtlasLabel(campaign.Flagship.Docked ? "YOU · DOCK" : "YOU ARE HERE",
                    new(position.X, position.Y - 49f), 13f, Ink.Amber);
            DrawAtlasLabel(spec.Name, position + new Vector2(0, 25f), 15f, nameTint);
            DrawMapSectorSubLabel(sector, idx, validIdx, position + new Vector2(0, 25 + MathF.Ceiling(draw.Mono.LineHeight(15))));
        }

        if (routeDraft is not { RelaySupply: true })
            nextHotspots.Add(new(hotspotRect, spec.Name, atlasBoard.GetSectorAction(this, id), true, ChartSector: id,
                AccessibleText: StandingText(standing, contender) is { } standingText ? $"{spec.Name} · {standingText}" : null));
    }

    private bool MoveChartFocus(int xDirection, int yDirection)
    {
        if (deck != Deck.Atlas || !MapMarkerHasFocus) return false;
        var origin = FocusPosition(hotspots[focus]);
        var best = float.PositiveInfinity;
        var next = -1;
        var nextIsMarker = false;
        for (var i = 0; i < hotspots.Count; i++)
        {
            var candidate = hotspots[i];
            var marker = candidate.ChartSector is not null;
            if (!candidate.Enabled || nextIsMarker && !marker) continue;
            var delta = FocusPosition(candidate) - origin;
            var ahead = xDirection * delta.X + yDirection * delta.Y;
            if (ahead <= 3) continue;
            var across = yDirection * delta.X - xDirection * delta.Y;
            var score = ahead * ahead + 2f * across * across;
            if (marker == nextIsMarker && score >= best) continue;
            best = score;
            next = i;
            nextIsMarker = marker;
        }
        if (next >= 0) focus = next;
        return true;
    }

    private void DrawNodeCollar(Vector2 position, float space, Color tint, float weight)
    {
        draw.Arc(position, space, -.60f, 1.20f, tint, weight, 10);
        draw.Arc(position, space, MathF.PI - .60f, 1.20f, tint, weight, 10);
    }

    private void DrawNodeProgress(Vector2 position, float space, float fraction, Color tint, float weight)
    {
        var length = Math.Clamp(fraction, 0, 1) * 2.40f;
        if (length <= 0) return;
        draw.Arc(position, space, -.60f, Math.Min(1.20f, length), tint, weight, 10);
        if (length > 1.20f) draw.Arc(position, space, MathF.PI - .60f, length - 1.20f, tint, weight, 10);
    }

    private void DrawAtlasLabel(ReadOnlySpan<char> label, Vector2 position, float size, Color tint)
    {
        var width = draw.Mono.Measure(label, size);
        var left = position.X - width / 2;
        CheckAtlasMark(new((int)MathF.Floor(left), (int)MathF.Floor(position.Y),
            (int)MathF.Ceiling(width), (int)MathF.Ceiling(draw.Mono.LineHeight(size))));
        if (size == 15 && tint == Ink.Amber)
        {
            CutFill(new((int)left - 6, (int)position.Y - 1, (int)width + 12, (int)MathF.Ceiling(size * draw.UiScale) + 2), 4, Ink.Amber);
            tint = Ink.Background;
        }
        else draw.Rect(left - 2, position.Y, width + 4, size + 1, Ink.Alpha(Ink.Background, 208));
        draw.Text(label, left, position.Y, size, tint);
    }

    private static readonly (int Side, int Rise)[] RaiderCorners = [(1, -1), (-1, -1), (1, 1), (-1, 1)];
    private static readonly int[] RaiderReaches = [24, 40, 58];

    // The first spot beside a flotilla where its cross and label clear every drawn mark. Without one the
    // cross stays at the first corner and drops its label.
    private (Vector2 Marker, Vector2? Label) PlaceRaider(Vector2 at, float labelWidth)
    {
        var lineHeight = (int)MathF.Ceiling(draw.Mono.LineHeight(11));
        foreach (var reach in RaiderReaches)
        foreach (var (side, rise) in RaiderCorners)
        {
            var spot = at + new Vector2(side, rise) * reach;
            var place = spot + new Vector2((13 + labelWidth / 2) * side, -7);
            var cross = new Rectangle((int)spot.X - 9, (int)spot.Y - 9, 18, 18);
            var text = new Rectangle((int)MathF.Floor(place.X - labelWidth / 2), (int)MathF.Floor(place.Y),
                (int)MathF.Ceiling(labelWidth), lineHeight);
            if (AtlasSpaceFree(cross) && AtlasSpaceFree(text)) return (spot, place);
        }
        return (at + new Vector2(RaiderCorners[0].Side, RaiderCorners[0].Rise) * RaiderReaches[0], null);
    }

    private bool AtlasSpaceFree(Rectangle bounds) =>
        AtlasPlot.Contains(bounds) && !atlasForeground.Exists(mark => mark.Intersects(bounds));

    // Marks are recorded in play too, so later markers can be placed clear of them; probes also fail on overlap.
    private void CheckAtlasMark(Rectangle bounds)
    {
        if (probeDirectory is null)
        {
            atlasForeground.Add(bounds);
            return;
        }
        if (!AtlasPlot.Contains(bounds))
            throw new InvalidOperationException($"An atlas marker or label left the plot bounds {AtlasPlot}: {bounds}.");
        foreach (var mark in atlasForeground)
            if (mark.Intersects(bounds))
                throw new InvalidOperationException($"An atlas marker or label {bounds} crossed the mark at {mark}.");
        atlasForeground.Add(bounds);
    }

    private void DrawRouteLines()
    {
        var phaseLoaded = reducedMotion ? 0f : worldTime * AtlasBoard.RouteFlowSpeedLoadedPx;
        var phaseAssault = reducedMotion ? 0f : worldTime * AtlasBoard.RouteFlowSpeedAssaultPx;
        var phaseEmpty = reducedMotion ? 0f : worldTime * AtlasBoard.RouteFlowSpeedEmptyPx;

        Span<char> pillBuf = stackalloc char[20];
        for (var laneIdx = 0; laneIdx < atlasBoard.LaneCount; laneIdx++)
        {
            var lane = atlasBoard.Lanes[laneIdx];
            var pointA = MapPoint(lane.A);
            var pointB = MapPoint(lane.B);
            var deltaAB = pointB - pointA;
            var lenSq = deltaAB.LengthSquared();
            if (!(lenSq > 1e-4f)) continue;
            var len = MathF.Sqrt(lenSq);

            for (var dir = 0; dir < 2; dir++)
            {
                var fromId = dir == 0 ? lane.A : lane.B;
                var toId = dir == 0 ? lane.B : lane.A;
                var startPt = dir == 0 ? pointA : pointB;
                var endPt = dir == 0 ? pointB : pointA;
                var axis = (endPt - startPt) / len;
                var right = new Vector2(-axis.Y, axis.X);
                var edgeBase = (laneIdx * 2 + dir) * AtlasBoard.BannerSlotCount;
                var touchesSelected = fromId == selectedSector || toId == selectedSector;
                var slot = 0;
                var hadActive = false;

                for (var b = 0; b < AtlasBoard.BannerSlotCount; b++)
                {
                    var flow = atlasBoard.Flows[edgeBase + b];
                    if (flow.ShipCount == 0) continue;
                    hadActive = true;

                    var lateral = AtlasBoard.LaneTrackBaseOffsetPx + slot * AtlasBoard.LaneTrackStepPx;
                    slot++;
                    var side = right * lateral;
                    var p0 = startPt + side + axis * AtlasBoard.NodeClearancePx;
                    var p1 = endPt + side - axis * AtlasBoard.NodeClearancePx;
                    if (Vector2.Dot(p1 - p0, axis) <= 12f) continue;

                    var loaded = flow.LoadedCount > 0 || flow.CargoTons > 0;
                    var assault = flow.AssaultCount > 0;
                    var delivered = campaign.LaneDeliveredTons(fromId, toId);
                    // Width is the trailing fulfilled tonnage over the 60 s window;
                    // lost cargo never contributes to this historical count.
                    var width = delivered > 0 ? Campaign.LaneFlowWidth(delivered) : loaded || assault ? 1.8f : 1.15f;
                    if (assault) width = Math.Max(width, 2.2f);
                    var baseTint = AtlasBoard.BannerColor((Banner)b);
                    var tint = assault ? Ink.Mix(baseTint, Ink.Red, 0.45f) : baseTint;
                    var alpha = assault ? 230 : loaded ? (touchesSelected ? 235 : 190) : (touchesSelected ? 128 : 74);
                    var step = assault ? 11f : loaded ? 14f : 16f;
                    var phase = assault ? phaseAssault : loaded ? phaseLoaded : phaseEmpty;

                    draw.Dash(p0, p1, Ink.Alpha(tint, alpha), step, width, phase);

                    var tip = Vector2.Lerp(p0, p1, 0.63f);
                    var wingLen = loaded || assault ? AtlasBoard.ArrowLengthPx : 6.5f;
                    var wingHalf = loaded || assault ? AtlasBoard.ArrowHalfWidthPx : 3.2f;
                    var arrowWidth = loaded || assault ? MathF.Max(1.8f, width * 0.85f) : 1.2f;
                    var arrowColor = Ink.Alpha(tint, Math.Min(255, alpha + 25));
                    draw.Line(tip - axis * wingLen + right * wingHalf, tip, arrowColor, arrowWidth);
                    draw.Line(tip - axis * wingLen - right * wingHalf, tip, arrowColor, arrowWidth);

                    if (touchesSelected && len > 115f && (flow.CargoTons > 0 || flow.ShipCount > 1))
                    {
                        var w = new AtlasBoard.SpanWriter(pillBuf);
                        if (flow.CargoTons > 0)
                        {
                            w.Append(flow.CargoTons);
                            w.Append('t');
                            if (flow.ShipCount > 1)
                            {
                                w.Append('·');
                                w.Append(flow.ShipCount);
                            }
                        }
                        else
                        {
                            w.Append(flow.ShipCount);
                            w.Append('x');
                        }
                        var badgePos = Vector2.Lerp(p0, p1, 0.38f) + right * 9f;
                        DrawMapPill(badgePos, w.Span, 11f, tint);
                    }
                }
                var historical = campaign.LaneDeliveredTons(fromId, toId);
                if (!hadActive && historical > 0)
                {
                    var h0 = startPt + axis * AtlasBoard.NodeClearancePx;
                    var h1 = endPt - axis * AtlasBoard.NodeClearancePx;
                    if (Vector2.Dot(h1 - h0, axis) > 12f)
                    {
                        var hColor = touchesSelected ? Ink.Mint : Ink.Alpha(Ink.Mint, 165);
                        var hWidth = Campaign.LaneFlowWidth(historical);
                        draw.Line(h0, h1, Ink.Alpha(hColor, 32), hWidth + 4f);
                        draw.Dash(h0, h1, hColor, 15f, hWidth, phaseLoaded);
                        var hTip = Vector2.Lerp(h0, h1, 0.7f);
                        draw.Line(hTip - axis * AtlasBoard.ArrowLengthPx + right * AtlasBoard.ArrowHalfWidthPx, hTip, hColor, 1.8f);
                        draw.Line(hTip - axis * AtlasBoard.ArrowLengthPx - right * AtlasBoard.ArrowHalfWidthPx, hTip, hColor, 1.8f);
                        if (touchesSelected && len > 105f)
                        {
                            var hw = new AtlasBoard.SpanWriter(pillBuf);
                            hw.Append(historical);
                            hw.Append("t/60s");
                            DrawMapPill(Vector2.Lerp(h0, h1, 0.5f) + right * 9f, hw.Span, 10f, hColor);
                        }
                    }
                }
            }
        }
    }

    private void DrawSectorInspector(Sector sector)
    {
        if (postureDraft is { } posture && posture.Market == sector.Id &&
            (sector.Port?.Owner == posture.Banner || posture.ViaEnvoy && posture.Target == Relation.Trade))
        {
            DrawPostureReview(posture);
            return;
        }
        postureDraft = null;
        if (occupiedClaimReview == sector.Id && sector.Port is { Owner: not Banner.Freehold } held)
        {
            DrawOccupiedClaimReview(sector, held);
            return;
        }
        occupiedClaimReview = null;
        if (routeDraft is { } draft)
        {
            DrawRouteDraft(draft);
            return;
        }
        var id = sector.Id;
        var idx = id.Value;
        var validIdx = atlasBoard.IsValidSector(idx);
        var spec = campaign.Spec(id);
        var port = sector.Port;
        var hops = validIdx ? atlasBoard.Hops[idx] : -1;
        var here = id == campaign.Flagship.Sector;
        var claimFrontierFull = layer == ChartLayer.Claims && port is { Owner: not Banner.Freehold } &&
            !campaign.State.Sectors.Any(IsUnchartedAnchor);
        var pledge = layer == ChartLayer.Claims && campaign.State.Progress is { Won: false, CorridorProof: { } proof } &&
            (proof.Offer.First == id || proof.Offer.Second == id) ? proof : null;
        var pledgeNeedsRecovery = pledge is not null && !campaign.ProofEndpointsInCorridor(pledge.Offer);

        draw.Head(spec.Name, 1035, 245, Math.Min(38, 304 * 38 / Math.Max(1, draw.Display.Measure(spec.Name, 38))), Ink.Text);
        if ((port?.Owner ?? sector.Controller) is { } crest)
            Glyph(crest, new(1370, 270), 13, AtlasBoard.BannerColor(crest));

        Span<char> lineBuf = stackalloc char[64];
        var biomeWriter = new AtlasBoard.SpanWriter(lineBuf);
        biomeWriter.AppendUpperEnum(spec.Biome);
        biomeWriter.Append("  /  ");
        biomeWriter.Append(spec.Mark);
        draw.Text(biomeWriter.Span, 1036, 297, 15, Ink.Amber);

        DrawDistanceTag(id, idx, validIdx, hops);
        if (layer == ChartLayer.Routes)
        {
            var reading = atlasBoard.Telemetry.Read(id);
            var routeSignal = reading.Live ? "TRAFFIC SIGNAL LIVE" :
                reading.Contested ? "LAST SIGNAL CONTESTED" : "TRAFFIC UNVERIFIED";
            DrawTrimmed(routeSignal, 1036, 367, 344, 11, reading.Live ? Ink.Mint : Ink.Amber);
        }

        if (port is not null && sector.Controller != port.Owner)
        {
            var control = sector.Controller is { } banner ? $"CONTROL {Catalog.Faction(banner).ShortName}" : "CLAIM PENDING";
            DrawTrimmed($"PORT {Catalog.Faction(port.Owner).ShortName} · {control}", 1036, 325, 274, 13, Ink.Text);
            var accessible = campaign.Accessible(Banner.Freehold, id);
            draw.Right(accessible ? "OPEN" : "CLOSED", 1383, 326, 13, accessible ? Ink.Mint : Ink.Red);
        }
        else
        {
            DrawTrimmed(port is null ? "UNCHARTERED ANCHOR" : campaign.HouseLabel(port.Owner), 1036, 325, 265, 13, Ink.Dim);
            DrawPortAccessTag(id, port);
        }

        if (pledgeNeedsRecovery && sector.HostileSeconds == 0)
        {
            var status = port is { Owner: Banner.Freehold } && port.Has(Facility.Relay) ?
                "PLEDGED RELAYS DISCONNECTED" : "PLEDGED RELAY LOST";
            DrawTrimmed(status, 1036, 353, 190, 14, Ink.Amber);
        }
        else DrawClaimStatusLine(sector, idx, validIdx, port);
        var activeOrders = ActiveAtlasLimitOrders();
        Control(new(1234, 342, 149, 27), "PROBES / ORDERS", ToggleAtlasDesk, true, atlasDeskOpen,
            ControlStyle.Tab, Mark.Scanner,
            visible: activeOrders > 0 ? $"PROBES / ORDERS · {activeOrders}" : "PROBES / ORDERS");
        draw.Rect(1035, 384, 349, 1, Ink.Line);

        var previewDepartures = !atlasDeskOpen && here && layer == ChartLayer.Claims && atlasDepartures.Count > 0 &&
            expandedPort != id && port is { Owner: Banner.Freehold } && port.Build?.Buyer != Banner.Freehold &&
            campaign.GetClaimBreach(id) is null;
        if (atlasDeskOpen)
            DrawAtlasDesk(sector, idx, validIdx, port);
        else if (layer == ChartLayer.Markets)
            DrawInspectorMarkets(sector, idx, validIdx);
        else if (layer == ChartLayer.Routes)
        {
            var contractShip = campaign.State.Ships.FirstOrDefault(ship => ship is { Alive: true, Banner: Banner.Freehold, Freight: { } freight } &&
                (freight.Terms.Supplier == id || freight.Terms.Destination == id));
            if (routeRecordOpen) DrawRouteRecords(sector);
            else if (contractShip?.Freight is { } freight) DrawFreightRoute(contractShip, freight);
            else if (port is { Owner: Banner.Freehold } && port.Has(Facility.Relay)) DrawSectorMovements(sector);
            else DrawInspectorRoutes(sector, idx, validIdx);
        }
        else if (layer == ChartLayer.Production)
            DrawInspectorProduction(sector, idx, validIdx);
        else
            DrawInspectorClaims(sector, idx, validIdx, spec, port, hops);

        if (previewDepartures) DrawDepartureChoices();
        draw.Rect(1035, 620, 349, 1, Ink.Line);

        if (port is { Owner: not Banner.Freehold } foreign)
        {
            var status = campaign.Between(Banner.Freehold, foreign.Owner);
            var postureLabel = status switch
            {
                Relation.War => "WAR POSTURE",
                Relation.Trade => "TRADE POSTURE",
                _ => "NEUTRAL POSTURE"
            };
            var postureEffect = status switch
            {
                Relation.War => "PORTS CLOSED · HOSTILE",
                Relation.Trade => foreign.Has(Facility.Exchange) ? "EXCHANGE ACCESS" : "NO LOCAL EXCHANGE",
                _ => "STANDARD ACCESS"
            };
            Label(postureLabel, 1036, 629, status == Relation.War ? Ink.Red : Ink.Mint);
            draw.Right(postureEffect, 1383, 630, 13, status == Relation.War ? Ink.Red : Ink.Dim);
            if (claimFrontierFull)
                DrawTrimmed("TRADE RETAINS PORT OWNERSHIP", 1036, 646, 347, 12, Ink.Dim);
            Control(new(1035, 658, 203, 36), "REVIEW TRADE",
                () => OpenPostureReview(id, foreign.Owner, Relation.Trade), status != Relation.Trade,
                disabledReason: "ALREADY TRADING WITH THIS PORT'S OWNER");
            Button(new(1249, 658, 135, 36), status == Relation.War ? "REVIEW TRUCE" : "REVIEW WAR",
                () => OpenPostureReview(id, foreign.Owner, status == Relation.War ? Relation.Neutral : Relation.War));
        }
        else
        {
            if (layer == ChartLayer.Claims && port is { Owner: Banner.Freehold } && port.Has(Facility.Relay))
            {
                if (sector.Id != Catalog.Home && sector.Controller == Banner.Freehold && campaign.Supplied(id) &&
                    campaign.At(Catalog.Home).Port is { Owner: Banner.Freehold } && !campaign.Supplied(Catalog.Home))
                    Control(new(1035, 622, 349, 29), "REVIEW HOME RELAY", () =>
                    {
                        SelectChartSector(Catalog.Home);
                        ChooseAtlasLayer(ChartLayer.Routes);
                    }, glyph: Mark.Relay);
                Control(new(1035, 658, 349, 36), "VIEW SUPPLY ROUTES", () => ChooseAtlasLayer(ChartLayer.Routes),
                    glyph: Mark.Haul, primaryFocus: true);
            }
            else DrawInspectorCorridorBlock(sector, idx, validIdx, port);
        }

        if (layer == ChartLayer.Routes)
        {
            Button(new(1035, 709, 220, 42), "PLOT FLEET ORDER", OpenRouteDraft);
            DrawRouteRecordToggle();
        }
        else if (claimFrontierFull && !here)
        {
            Control(new(1035, 709, 220, 42), "REVIEW CLAIM OPTIONS", () => OpenOccupiedClaimReview(id),
                style: ControlStyle.Primary, glyph: Mark.Atlas, primaryFocus: true, visible: "CLAIM OPTIONS");
            Control(new(1264, 709, 120, 42), "OPEN STATION RECORD",
                () => { service = ServicePage.Exchange; Navigate(Deck.Station); }, visible: "PORT RECORD");
        }
        else if (port?.Build is { Buyer: Banner.Freehold } && campaign.GetYardWorkStatus(id) is { ShortUnits: > 0 } shortage)
        {
            Control(new(1035, 709, 173, 42), "OPEN STATION RECORD",
                () => { service = ServicePage.Exchange; Navigate(Deck.Station); }, glyph: Mark.Station, visible: "STATION RECORD");
            Control(new(1215, 709, 169, 42), "PLAN YARD SUPPLY", () => OpenYardSupplyFromAtlas(id, shortage),
                glyph: Mark.Haul, visible: "YARD SUPPLY");
        }
        else
            Button(new(1035, 709, 349, 42), port is null ? "ANCHOR / CONSTRUCTION" : "OPEN STATION RECORD",
                () => { service = port is null ? ServicePage.Facilities : ServicePage.Exchange; Navigate(Deck.Station); });

        var routeAction = new Rectangle(1035, 771, 349, 42);
        if (previewDepartures)
        {
            DrawMark(Mark.Transit, new(1051, 789), 11, Cyan);
            DrawTrimmed("CYAN LANES   /   ONE JUMP", 1079, 779, 302, 16, Cyan);
        }
        else if (layer == ChartLayer.Claims && here && port is { Owner: not Banner.Freehold })
        {
            if (AlternateClaimAnchor() is { } alternate)
            {
                var name = campaign.Spec(alternate.Destination).Name.ToUpperInvariant();
                DrawTrimmed($"ANCHOR OCCUPIED · ALTERNATE {alternate.Hops} {(alternate.Hops == 1 ? "HOP" : "HOPS")}",
                    1037, 752, 344, 13, Ink.Amber);
                Control(routeAction, $"REVIEW {name}", () => SelectChartSector(alternate.Destination),
                    style: ControlStyle.Primary, glyph: Mark.Atlas, primaryFocus: true);
            }
            else if (claimFrontierFull)
            {
                Label("NO UNCHARTERED ANCHORS", 1037, 752, Ink.Amber);
                Control(routeAction, "REVIEW CLAIM OPTIONS", () => OpenOccupiedClaimReview(id),
                    style: ControlStyle.Primary, glyph: Mark.Atlas, primaryFocus: true);
            }
            else
                Control(routeAction, "NO SAFE COURSE TO AN ANCHOR", () => { }, enabled: false,
                    disabledReason: "NO ANCHOR IS REACHABLE FROM THIS SECTOR");
        }
        else if (layer == ChartLayer.Claims && !here && IsOpenClaimAnchor(sector))
        {
            Control(routeAction, hops > 0 ? "PLOT CLAIM COURSE" : "NO SAFE COURSE", () =>
            {
                if (!UpdateClaimCourse(id)) return;
                Navigate(Deck.Cockpit);
                if (controllerActive)
                {
                    var shortfall = Catalog.Station(Facility.Relay).Price - campaign.Credits;
                    var next = shortfall > 0 ? $"Relay still needs {shortfall:N0} cr." : "Build the relay on arrival.";
                    Toast($"Course set for {campaign.Spec(id).Name}. {next}", true);
                }
            }, hops > 0, style: ControlStyle.Primary, glyph: Mark.Passage, primaryFocus: hops > 0,
                disabledReason: hops > 0 ? null : "NO SAFE COURSE TO THAT ANCHOR");
        }
        else
        {
            if (layer == ChartLayer.Claims && port is { Owner: not Banner.Freehold })
            {
                var occupation = claimFrontierFull ? "ANCHOR OCCUPIED · NO UNCHARTERED SITES" : "ANCHOR OCCUPIED";
                DrawTrimmed(occupation, 1037, 752, 344, 13, Ink.Amber);
            }
            var connected = campaign.CanPilotJump(campaign.Flagship.Sector, id);
            var jumpLabel = campaign.HasJumpGateLink(campaign.Flagship.Sector, id)
                ? "LOCK PAIRED JUMP GATE"
                : atlasBoard.GetJumpButtonLabel(connected, here, laneLocked && id == selectedJump, hops);
            if (!connected && !here && campaign.PlotFlight(id, waypoint) is { } route)
                Control(routeAction, $"FLY COURSE · {route.Hops} HOPS", PlotFlight, shortcut: PlotKey, glyph: Mark.Transit);
            else Button(routeAction, jumpLabel, () =>
            {
                LockLane(id);
                Navigate(Deck.Cockpit);
            }, connected, connected, disabledReason: here ? "THE FLAGSHIP IS ALREADY IN THIS SECTOR" :
                "NO JUMP LANE OR CHARTED COURSE FROM THE FLAGSHIP'S SECTOR");
        }
        if (pledgeNeedsRecovery)
            Button(new(1035, 817, 349, 24), "REVIEW PLEDGE", () => { branch = Branch.Security; Navigate(Deck.Charter); }, selected: true);
        else if (pledge is not null)
        {
            DrawTrimmed(DescribeCorridorProof(pledge), 1036, 815, 347, 12, Ink.Mint);
            DrawTrimmed(CorridorProofNextAction(pledge), 1036, 830, 347, 11, Ink.Amber);
        }
        else if (layer == ChartLayer.Claims && campaign.PostedSurveyAt(id) is { } bulletin)
            DrawTrimmed($"ASSAY BULLETIN · {campaign.Spec(bulletin.Site).Name} / {ShortMaterial(bulletin.Trace)}",
                1036, 826, 347, 12, Ink.Mint);
        else if (port is { Owner: not Banner.Freehold } embassyPort)
            DrawInspectorEmbassy(embassyPort.Owner);
    }

    private void DrawInspectorProduction(Sector sector, int idx, bool validIdx)
    {
        Section($"PRODUCTION · {ShortMaterial(commodity)}", 1036, 422, Cyan, Mark.Industry);
        var overlay = atlasProduction;
        var row = overlay?.Sectors.FirstOrDefault(item => item.Sector == sector.Id);
        if (row is null)
        {
            Label("NO STATION IN THIS SECTOR", 1036, 446, Ink.Dim);
            return;
        }
        var tone = row.Status.StartsWith("DEFICIT", StringComparison.Ordinal) ? Ink.Amber :
            row.Status.StartsWith("SURPLUS", StringComparison.Ordinal) ? Ink.Mint : Cyan;
        DrawTrimmed(row.Status, 1036, 446, 235, 13, tone);
        draw.Right($"TARGET {row.Target} T", 1383, 447, 12, Ink.Dim);
        DrawTrimmed($"STOCK {row.OnHand} T · SURPLUS {row.Surplus} · DEFICIT {row.Deficit}", 1036, 466, 347, 12, Ink.Text);
        DrawTrimmed($"LAST {overlay!.WindowSeconds}s · +{row.DeliveredPerMinute} IN / -{row.ConsumedPerMinute} OUT",
            1036, 486, 347, 12, Ink.Dim);
        DrawTrimmed($"THROUGHPUT {row.ThroughputPerMinute}/MIN · NET {row.NetPerMinute:+#;-#;0}/MIN",
            1036, 506, 347, 12, Cyan);
        DrawTrimmed($"RECIPE · {row.Dependency}", 1036, 526, 347, 12, Ink.Amber);
        draw.Rect(1035, 548, 349, 1, Ink.Line);
        draw.Text("DOWNSTREAM DEPENDENCIES", 1036, 556, 12, Ink.Dim);
        var y = 576;
        foreach (var dependency in overlay.Downstream.Take(3))
        {
            draw.Text("· " + dependency, 1036, y, 12, Ink.Text);
            y += 17;
        }
        if (overlay.Downstream.Count > 3)
            draw.Text($"+{overlay.Downstream.Count - 3} MORE IN STATION RECORD", 1036, y, 11, Ink.Dim);
        if (sector.Port is { } stationPort && stationPort.Processing.StockHistory.Count > 0)
        {
            var historyY = Math.Min(700, Math.Max(y + 18, 640));
            draw.Rect(1035, historyY - 6, 349, 1, Ink.Line);
            draw.Text($"STATION RECORD · RECENT 5s BUCKETS", 1036, historyY, 11, Ink.Dim);
            historyY += 15;
            foreach (var sample in stationPort.Processing.StockHistory.Skip(Math.Max(0, stationPort.Processing.StockHistory.Count - 3)))
            {
                var inFlow = sample.DepotDelivered[commodity] + sample.ExchangeDelivered[commodity];
                var outFlow = sample.DepotConsumed[commodity] + sample.ExchangeConsumed[commodity];
                DrawTrimmed($"BUCKET {sample.Bucket} · +{inFlow} IN / -{outFlow} OUT", 1036,
                    historyY, 347, 11, Ink.Dim);
                historyY += 13;
            }
        }
    }

    private void DrawMarketArbitrageLanes()
    {
        var phase = reducedMotion ? 0f : worldTime * AtlasBoard.ArbitrageFlowSpeedPx;
        var maxMargin = Math.Max(1, atlasBoard.MaxLaneMargin);
        Span<char> buf = stackalloc char[16];
        for (var i = 0; i < atlasBoard.LaneCount; i++)
        {
            var arb = atlasBoard.LaneArbitrage[i];
            if (arb.Margin <= 0) continue;
            var startPt = MapPoint(arb.From);
            var endPt = MapPoint(arb.To);
            var delta = endPt - startPt;
            var lenSq = delta.LengthSquared();
            if (!(lenSq > 1e-4f)) continue;
            var len = MathF.Sqrt(lenSq);
            var axis = delta / len;
            var right = new Vector2(-axis.Y, axis.X);
            var p0 = startPt + right * 5f + axis * AtlasBoard.NodeClearancePx;
            var p1 = endPt + right * 5f - axis * AtlasBoard.NodeClearancePx;
            if (Vector2.Dot(p1 - p0, axis) <= 12f) continue;

            var strength = Math.Clamp(arb.Margin / (float)maxMargin, 0.25f, 1f);
            var color = Ink.Mix(Ink.Amber, Ink.Mint, strength);
            var width = 1.4f + 1.8f * strength;
            draw.Dash(p0, p1, Ink.Alpha(color, (int)(135 + 100 * strength)), 13f, width, phase);

            var tip = Vector2.Lerp(p0, p1, 0.64f);
            draw.Line(tip - axis * AtlasBoard.ArrowLengthPx + right * AtlasBoard.ArrowHalfWidthPx, tip, color, 2f);
            draw.Line(tip - axis * AtlasBoard.ArrowLengthPx - right * AtlasBoard.ArrowHalfWidthPx, tip, color, 2f);

            if (len > 105f)
            {
                var w = new AtlasBoard.SpanWriter(buf);
                w.Append('+');
                w.Append(arb.Margin);
                w.Append('c');
                DrawMapPill(Vector2.Lerp(p0, p1, 0.43f) + right * 11f, w.Span, 11f, color);
            }
        }
    }

    private void DrawMapSectorRing(Sector sector, int idx, Vector2 position)
    {
        if (layer == ChartLayer.Claims)
        {
            if (sector.Port is null) return;
            if (sector.Controller is null)
            {
                DrawNodeCollar(position, 25f, Ink.Alpha(Ink.Line, 150), 1.6f);
                if (atlasBoard.HoldRatio[idx] > 0f)
                    DrawNodeProgress(position, 25f, atlasBoard.HoldRatio[idx], Ink.Amber, 2.2f);
            }
            else if (!campaign.Supplied(sector.Id))
            {
                DrawNodeCollar(position, 25f, Ink.Red, 2.2f);
            }
            else
            {
                var supplyRatio = atlasBoard.SupplyRatio[idx];
                var ringColor = Ink.Heat(1f - supplyRatio);
                DrawNodeCollar(position, 25f, Ink.Alpha(Ink.Line, 120), 1.4f);
                DrawNodeProgress(position, 25f, Math.Max(0.08f, supplyRatio), ringColor, 2.1f);
            }

            if (sector.Controller == Banner.Freehold && !atlasBoard.CorridorReachable[idx])
                DrawNodeCollar(position, 31f, Ink.Alpha(Ink.Amber, 185), 1.3f);
        }
        else if (layer == ChartLayer.Markets)
        {
            if (!atlasBoard.HasExchange[idx]) return;
            if (!atlasBoard.ExchangeAccessible[idx])
            {
                DrawNodeCollar(position, 25f, Ink.Alpha(Ink.Red, 155), 1.6f);
                return;
            }
            var heatColor = atlasBoard.PriceRange > 0 ? Ink.Heat(atlasBoard.PriceHeat[idx]) : Ink.Amber;
            DrawNodeCollar(position, 25f, Ink.Alpha(Ink.Line, 130), 1.4f);
            var stockFrac = atlasBoard.MarketStockRatio[idx];
            if (stockFrac > 0f)
                DrawNodeProgress(position, 25f, stockFrac, heatColor, 2.2f);

            var badgeOffsetY = sector.HostileSeconds > 0 ? 10f : -18f;
            if (sector.Id == atlasBoard.BestBuySector && atlasBoard.GlobalBestMargin > 0)
            {
                DrawNodeCollar(position, 30f, Ink.Alpha(Ink.Mint, 195), 1.6f);
                DrawMapPill(new(position.X + 35f, position.Y + badgeOffsetY), "BUY", 11f, Ink.Mint);
            }
            else if (sector.Id == atlasBoard.BestSellSector && atlasBoard.GlobalBestMargin > 0)
            {
                DrawNodeCollar(position, 30f, Ink.Alpha(Ink.Amber, 195), 1.6f);
                DrawMapPill(new(position.X + 36f, position.Y + badgeOffsetY), "SELL", 11f, Ink.Amber);
            }
        }
        else if (layer == ChartLayer.Routes)
        {
            if (atlasBoard.WaitingFreehold[idx] > 0)
            {
                DrawNodeCollar(position, 26f, Ink.Alpha(Ink.Red, 210), 2.1f);
            }
            else if (atlasBoard.SectorActivity[idx] > 0)
            {
                var frac = 1f - MathF.Exp(-atlasBoard.SectorActivity[idx] / 6f);
                DrawNodeProgress(position, 25f, frac, Ink.Alpha(Ink.Mint, 185), 2f);
            }
        }
        else if (layer == ChartLayer.Production)
        {
            var row = atlasProduction?.Sectors.FirstOrDefault(item => item.Sector == sector.Id);
            if (row is null) return;
            if (row.Status.StartsWith("DEFICIT", StringComparison.Ordinal))
                DrawNodeCollar(position, 26f, Ink.Alpha(row.OnHand == 0 ? Ink.Red : Ink.Amber, 210), 2.1f);
            else if (row.Surplus > 0)
                DrawNodeCollar(position, 26f, Ink.Alpha(Ink.Mint, 195), 1.8f);
            if (row.Sector == selectedSector) DrawNodeCollar(position, 31f, Ink.Amber, 1.4f);
            var pill = row.Status.StartsWith("DEFICIT", StringComparison.Ordinal) ? "DEFICIT" :
                row.Status.StartsWith("SURPLUS", StringComparison.Ordinal) ? "SURPLUS" : "EVEN";
            DrawMapPill(new(position.X + 34f, position.Y + (sector.HostileSeconds > 0 ? 10f : -18f)), pill, 10f,
                pill == "DEFICIT" ? Ink.Amber : pill == "SURPLUS" ? Ink.Mint : Ink.Dim);
        }
    }

    private void DrawMapSectorSubLabel(Sector sector, int idx, bool validIdx, Vector2 labelPos)
    {
        Span<char> buf = stackalloc char[32];
        var w = new AtlasBoard.SpanWriter(buf);
        if (atlasLens != AtlasLens.Standard)
        {
            var reading = campaign.GetAtlasLensReading(sector.Id, atlasLens);
            DrawAtlasLabel(reading.Label, labelPos, 12, reading.Intensity > .5f ? Ink.Mint : Cyan);
            return;
        }
        if (campaign.IsDeadspace(sector.Id))
        {
            DrawAtlasLabel("DEADSPACE", labelPos, 12, Ink.Amber);
            return;
        }

        if (layer == ChartLayer.Production)
        {
            var row = atlasProduction?.Sectors.FirstOrDefault(item => item.Sector == sector.Id);
            if (row is null) { DrawAtlasLabel("—", labelPos, 12f, Ink.Faint); return; }
            if (row.NetPerMinute > 0) w.Append('+');
            w.Append(row.NetPerMinute);
            w.Append("/m · ");
            w.Append(row.OnHand);
            w.Append('t');
            DrawAtlasLabel(w.Span, labelPos, 12f, row.NetPerMinute > 0 ? Ink.Mint : row.NetPerMinute < 0 ? Ink.Amber : Ink.Dim);
        }
        else if (layer == ChartLayer.Markets)
        {
            var bulletin = atlasBoard.Telemetry.Market(sector.Id, commodity);
            if (!bulletin.Reading.Live)
            {
                if (bulletin is { Exchange: true, Open: true })
                {
                    w.Append(bulletin.Quote.Bid);
                    w.Append('/');
                    w.Append(bulletin.Quote.Ask);
                    w.Append("c · LAST");
                    DrawAtlasLabel(w.Span, labelPos, 12, Ink.Amber);
                }
                else DrawAtlasLabel("—", labelPos, 12, Ink.Faint);
                return;
            }
            if (!validIdx || !atlasBoard.HasExchange[idx])
            {
                DrawAtlasLabel("—", labelPos, 13f, Ink.Faint);
                return;
            }
            if (!atlasBoard.ExchangeAccessible[idx])
            {
                DrawAtlasLabel("CLOSED · WAR", labelPos, 12f, Ink.Red);
                return;
            }
            w.Append(atlasBoard.MarketBid[idx]);
            w.Append('/');
            w.Append(atlasBoard.MarketAsk[idx]);
            w.Append("c · ");
            w.Append(atlasBoard.MarketOnHand[idx]);
            w.Append('t');
            var color = atlasBoard.PriceRange > 0 ? Ink.Heat(atlasBoard.PriceHeat[idx]) : Ink.Amber;
            DrawAtlasLabel(w.Span, labelPos, 12f, color);
        }
        else if (layer == ChartLayer.Routes)
        {
            if (!validIdx) return;
            var parked = atlasBoard.ParkedShips[idx];
            var inbound = atlasBoard.InboundShips[idx];
            var waiting = atlasBoard.WaitingFreehold[idx];
            if (waiting > 0)
            {
                w.Append(parked);
                w.Append(" SHP · ");
                w.Append(waiting);
                w.Append(" WAIT");
                DrawAtlasLabel(w.Span, labelPos, 12f, Ink.Red);
            }
            else if (inbound > 0)
            {
                w.Append(parked);
                w.Append(" SHP · +");
                w.Append(inbound);
                w.Append(" IN");
                DrawAtlasLabel(w.Span, labelPos, 12f, Ink.Mint);
            }
            else if (parked > 0)
            {
                w.Append(parked);
                w.Append(parked == 1 ? " SHIP" : " SHIPS");
                DrawAtlasLabel(w.Span, labelPos, 12f, Ink.Mint);
            }
        }
        else
        {
            var signal = atlasBoard.Telemetry.Read(sector.Id);
            if (signal.Contested)
            {
                if (signal.Live)
                {
                    w.Append("CONTEST ");
                    w.Append(sector.HostileSeconds);
                    w.Append('s');
                    DrawAtlasLabel(w.Span, labelPos, 12f, Ink.Red);
                }
                else DrawAtlasLabel("LAST CONTESTED", labelPos, 12f, Ink.Amber);
                return;
            }
            if (sector.Port is not { } port)
            {
                DrawAtlasLabel("UNCHARTERED", labelPos, 12f, Ink.Faint);
                return;
            }
            if (sector.Controller is null)
            {
                w.Append("HOLD ");
                w.Append(Math.Clamp(AtlasBoard.ToWhole(sector.ControlSeconds), 0, AtlasBoard.ClaimHoldTargetSeconds));
                w.Append('/');
                w.Append(AtlasBoard.ClaimHoldTargetSeconds);
                DrawAtlasLabel(w.Span, labelPos, 12f, Ink.Amber);
            }
            else if (!campaign.Supplied(sector.Id))
            {
                DrawAtlasLabel("RELAY DRY", labelPos, 12f, Ink.Red);
            }
            else if (sector.Controller == Banner.Freehold && validIdx && !atlasBoard.CorridorReachable[idx])
            {
                w.Append("ISOLATED · LV");
                w.Append(port.Level);
                DrawAtlasLabel(w.Span, labelPos, 12f, Ink.Amber);
            }
            else
            {
                var supply = AtlasBoard.ToWhole(port.SupplySeconds);
                w.Append("LV");
                w.Append(port.Level);
                w.Append(" · ");
                w.Append(supply);
                w.Append('s');
                DrawAtlasLabel(w.Span, labelPos, 12f, supply < AtlasBoard.LowSupplyWarningSeconds ? Ink.Amber : Ink.Mint);
            }
        }
    }

    private void DrawAtlasFooter()
    {
        if (layer is ChartLayer.Markets or ChartLayer.Production)
        {
            draw.Text(layer == ChartLayer.Production ? "OUTPUT" : "COMMODITY", 64, 802, 12, Ink.Dim);
            for (var i = 0; i < Catalog.Materials.Length; i++)
            {
                var material = Catalog.Materials[i];
                Control(new(142 + i * 96, 789, 91, 35), ShortMaterial(material),
                    atlasBoard.GetMaterialAction(this, material), true, material == commodity,
                    ControlStyle.Tab, CommodityMarks[i], tint: Procedural.Materials[i]);
            }
            if (layer == ChartLayer.Production && atlasProduction is { } production)
            {
                Span<char> prodBuf = stackalloc char[72];
                var pw = new AtlasBoard.SpanWriter(prodBuf);
                pw.Append("STOCK ");
                pw.Append(production.TotalOnHand);
                pw.Append("t · SURPLUS ");
                pw.Append(production.TotalSurplus);
                pw.Append("t · DEFICIT ");
                pw.Append(production.TotalDeficit);
                pw.Append('t');
                draw.Text(pw.Span, 732, 791, 14, production.TotalDeficit > 0 ? Ink.Amber : Ink.Mint);
                pw = new AtlasBoard.SpanWriter(prodBuf);
                pw.Append("THROUGHPUT ");
                pw.Append(production.TotalThroughputPerMinute);
                pw.Append("/MIN · NET ");
                if (production.TotalNetPerMinute > 0) pw.Append('+');
                pw.Append(production.TotalNetPerMinute);
                pw.Append("/MIN · ");
                pw.Append(production.WindowSeconds);
                pw.Append("s WINDOW");
                DrawTrimmed(pw.Span, 732, 812, 350, 12, Cyan);
                return;
            }

            Span<char> buf = stackalloc char[72];
            var w = new AtlasBoard.SpanWriter(buf);
            if (atlasBoard.GlobalBestMargin > 0
                && Campaign.Valid(atlasBoard.BestBuySector)
                && Campaign.Valid(atlasBoard.BestSellSector))
            {
                w.Append(campaign.Spec(atlasBoard.BestBuySector).Mark);
                w.Append(" → ");
                w.Append(campaign.Spec(atlasBoard.BestSellSector).Mark);
                w.Append("  +");
                w.Append(atlasBoard.GlobalBestMargin);
                w.Append(" CR/T");
                draw.Text(w.Span, 732, 791, 14, Ink.Mint);
            }
            else
            {
                draw.Text(atlasBoard.LiveMarkets < 2 ? "NO LIVE PRICE PAIR" : "NO PROFITABLE BID / ASK", 732, 791, 14, Ink.Dim);
            }

            w = new AtlasBoard.SpanWriter(buf);
            w.Append("LIVE STOCK ");
            w.Append(atlasBoard.TotalMarketOnHand);
            w.Append("t (+");
            w.Append(atlasBoard.TotalMarketInbound);
            w.Append("t IN)");
            DrawTrimmed(w.Span, 732, 812, 235, 12, Ink.Dim);
            return;
        }

        var legendX = 64;
        var spacing = layer == ChartLayer.Routes ? 152 : 170;
        Span<char> legBuf = stackalloc char[28];
        foreach (var banner in Catalog.Banners)
        {
            var b = (int)banner;
            var color = AtlasBoard.BannerColor(banner);
            Glyph(banner, new(legendX + 10, 808), 8, color);
            var w = new AtlasBoard.SpanWriter(legBuf);
            w.Append(Catalog.Faction(banner).ShortName);
            if (layer == ChartLayer.Claims && (uint)b < AtlasBoard.BannerSlotCount)
            {
                w.Append(' ');
                w.Append(atlasBoard.BannerSectorCounts[b]);
            }
            draw.Text(w.Span, legendX + 26, 799, 15, Ink.Dim);
            legendX += spacing;
        }

        Span<char> rightBuf = stackalloc char[48];
        var rw = new AtlasBoard.SpanWriter(rightBuf);
        if (layer == ChartLayer.Routes)
        {
            if (atlasBoard.TotalWaitingFreehold > 0)
            {
                rw.Append(atlasBoard.TotalWaitingFreehold);
                rw.Append(" WAIT · ");
                rw.Append(atlasBoard.TotalCargoInMotion);
                rw.Append("t FLOW");
                draw.Right(rw.Span, 978, 799, 14, Ink.Red);
            }
            else
            {
                rw.Append(atlasBoard.ActiveRouteShips);
                rw.Append(" ACTIVE · ");
                rw.Append(atlasBoard.TotalCargoInMotion);
                rw.Append("t IN MOTION");
                draw.Right(rw.Span, 978, 799, 14, Ink.Mint);
            }
            draw.Right("WIDTH = DELIVERED T / 60S · LOST CARGO EXCLUDED", 978, 814, 11, Ink.Dim);
        }
        else if (!stackedAtlas || !atlasDossier) DrawHomeLinkTally(978, 799, 14);
    }

    private void DrawHomeLinkTally(int right, int y, int size)
    {
        Span<char> buffer = stackalloc char[48];
        var label = new AtlasBoard.SpanWriter(buffer);
        label.Append(atlasBoard.HomeLinkedClaims);
        label.Append(" HOME-LINKED");
        if (atlasBoard.ContestedCount > 0)
        {
            label.Append(" · ");
            label.Append(atlasBoard.ContestedCount);
            label.Append(" CONTEST");
        }
        var tone = atlasBoard.ContestedCount > 0 ? Ink.Red
            : atlasBoard.HomeLinkedClaims >= Catalog.SectorCount ? Ink.Mint : Ink.Amber;
        draw.Right(label.Span, right, y, size, tone);
    }

    private void DrawMapFocusHint(int right, int y)
    {
        if (controllerActive)
        {
            var padKey = MapMarkerHasFocus ? PadLabel(Microsoft.Xna.Framework.Input.Buttons.A) : PadLabel(Microsoft.Xna.Framework.Input.Buttons.LeftShoulder);
            Keycap(padKey, right - KeyWidth(padKey), y, Cyan);
            draw.Right(MapMarkerHasFocus ? "SELECT" : "FOCUS MAP", right - KeyWidth(padKey) - 7, y + 4, 13, Ink.Dim);
            return;
        }
        if (MapMarkerHasFocus)
        {
            var enter = right - (int)MathF.Ceiling(draw.Mono.Measure("SELECT", 13)) - 6 - KeyWidth("ENTER");
            var move = enter - 13;
            var arrows = move - (int)MathF.Ceiling(draw.Mono.Measure("MOVE", 13)) - 6 - KeyWidth("ARROWS");
            Keycap("ARROWS", arrows, y, Cyan);
            draw.Right("MOVE", move, y + 4, 13, Ink.Dim);
            Keycap("ENTER", enter, y, Cyan);
            draw.Right("SELECT", right, y + 4, 13, Ink.Dim);
            return;
        }
        var key = right - KeyWidth("PGUP");
        draw.Right("FOCUS MAP", key - 7, y + 4, 13, Ink.Dim);
        Keycap("PGUP", key, y, Cyan);
    }

    private void DrawDistanceTag(SectorId id, int idx, bool validIdx, int hops)
    {
        Span<char> buf = stackalloc char[32];
        var w = new AtlasBoard.SpanWriter(buf);
        Color color;
        if (id == campaign.Flagship.Sector)
        {
            w.Append("FLAGSHIP HERE");
            color = Ink.Amber;
        }
        else if (hops == 1)
        {
            var locked = laneLocked && id == selectedJump;
            w.Append(locked ? "1 HOP · LOCKED" : "1 HOP · DIRECT");
            color = locked ? Ink.Amber : Ink.Mint;
        }
        else if (hops > 1 && validIdx && Campaign.Valid(atlasBoard.FirstHop[idx]))
        {
            w.Append(hops);
            w.Append(" HOPS · VIA ");
            w.Append(campaign.Spec(atlasBoard.FirstHop[idx]).Mark);
            color = Ink.Dim;
        }
        else
        {
            w.Append("NO LANE");
            color = Ink.Red;
        }
        draw.Right(w.Span, 1383, 298, 13, color);
    }

    private void DrawPortAccessTag(SectorId id, Port? port)
    {
        if (port is null)
        {
            draw.Right("NO ORBITAL", 1383, 326, 13, Ink.Faint);
            return;
        }
        Span<char> buf = stackalloc char[28];
        var w = new AtlasBoard.SpanWriter(buf);
        w.Append("LV ");
        w.Append(port.Level);
        if (port.Owner == Banner.Freehold)
        {
            w.Append(" · FREEHOLD");
            draw.Right(w.Span, 1383, 326, 13, Ink.Mint);
        }
        else if (campaign.Accessible(Banner.Freehold, id))
        {
            w.Append(" · OPEN PORT");
            draw.Right(w.Span, 1383, 326, 13, Ink.Mint);
        }
        else
        {
            w.Append(" · EMBARGO");
            draw.Right(w.Span, 1383, 326, 13, Ink.Red);
        }
    }

    private void DrawClaimStatusLine(Sector sector, int idx, bool validIdx, Port? port)
    {
        Span<char> buf = stackalloc char[48];
        var w = new AtlasBoard.SpanWriter(buf);
        Color color;
        if (atlasBoard.Telemetry.Read(sector.Id) is { Live: true, Contested: true })
        {
            var localBanner = port?.Owner ?? sector.Controller ?? Banner.Freehold;
            var hostile = campaign.State.Ships.FirstOrDefault(ship => ship.Alive && ship.Sector == sector.Id &&
                ship.TransitSeconds == 0 && campaign.Between(localBanner, ship.Banner) == Relation.War);
            w.Append(hostile is { } contact ? Catalog.Faction(contact.Banner).ShortName : "HOSTILE SIGNAL");
            w.Append(" · ");
            w.Append(AtlasBoard.ToWhole(sector.HostileSeconds));
            w.Append("s CONTESTED");
            color = Ink.Red;
        }
        else if (sector.Controller is null)
        {
            if (port is not null)
            {
                w.Append("CLAIM PENDING · ");
                w.Append(Math.Clamp(AtlasBoard.ToWhole(sector.ControlSeconds), 0, AtlasBoard.ClaimHoldTargetSeconds));
                w.Append('/');
                w.Append(AtlasBoard.ClaimHoldTargetSeconds);
                w.Append(" HOLD");
                color = Ink.Amber;
            }
            else
            {
                w.Append("NO REGISTERED CLAIM");
                color = Ink.Dim;
            }
        }
        else if (!campaign.Supplied(sector.Id))
        {
            var (status, tone) = RelayStatus(sector);
            w.Append(status);
            color = tone;
        }
        else if (sector.Controller == Banner.Freehold && validIdx && !atlasBoard.CorridorReachable[idx])
        {
            w.Append("ISOLATED · ");
            w.Append(port is not null ? AtlasBoard.ToWhole(port.SupplySeconds) : 0);
            w.Append("s BUFFER");
            color = Ink.Amber;
        }
        else
        {
            w.Append(sector.Controller == Banner.Freehold ? "CORRIDOR · " : "SUPPLIED · ");
            w.Append(port is not null ? AtlasBoard.ToWhole(port.SupplySeconds) : 0);
            w.Append("s BUFFER");
            color = Ink.Mint;
        }
        var size = Math.Min(14f, 190 * 14 / Math.Max(1, draw.Mono.Measure(w.Span, 14)));
        DrawTrimmed(w.Span, 1036, 353, 190, Math.Max(12 / draw.UiScale, size), color);
    }

    private void DrawInspectorMarkets(Sector sector, int idx, bool validIdx)
    {
        var bulletinAtPort = atlasBoard.Telemetry.Market(sector.Id, commodity);
        if (bulletinAtPort.Reading.Live && !bulletinAtPort.Exchange)
        {
            DrawTrimmed("NO EXCHANGE INSTALLED", 1036, 396, 347, 13, Ink.Amber);
            var coverageLabel = bulletinAtPort.Reading.Source == RelayObservation.Local ? "LOCAL LIVE" : "RELAY LIVE";
            DrawTrimmed(coverageLabel, 1036, 421, 347, 12, Ink.Mint);
            return;
        }

        Label("GOOD", 1036, 396, Ink.Amber);
        draw.Right("SELL/BUY", 1264, 396, 14, Ink.Amber);
        draw.Right("STOCK + IN", 1383, 396, 14, Ink.Amber);

        Span<char> buf = stackalloc char[32];
        var y = 420;
        for (var i = 0; i < Catalog.Materials.Length; i++)
        {
            var material = Catalog.Materials[i];
            var materialLabel = ShortMaterial(material);
            var rowBox = new Rectangle(1034, y - 3, 350, 25);
            var isSelected = material == commodity;
            var hovered = rowBox.Contains(cursor.ToPoint());
            var matColor = AtlasBoard.MaterialColor(material);
            if (isSelected)
            {
                draw.Box(rowBox, Ink.Raised);
                draw.Outline(rowBox, Ink.Alpha(matColor, 172));
            }
            else if (hovered)
            {
                draw.Box(rowBox, Ink.Alpha(Ink.Raised, 145));
            }
            if (HasKeyboardFocus(rowBox, materialLabel)) draw.Outline(rowBox, Ink.Text);

            var bulletin = atlasBoard.Telemetry.Market(sector.Id, material);
            var quote = bulletin.Quote;
            DrawMark(CommodityMarks[i], new(1051, y + 9), 6, matColor);
            draw.Text(materialLabel, 1065, y + 1, 15, matColor);

            var w = new AtlasBoard.SpanWriter(buf);
            if (bulletin.Exchange && bulletin.Open)
            {
                w.Append(quote.Bid);
                w.Append('/');
                w.Append(quote.Ask);
            }
            else w.Append("—");
            var priceColor = isSelected && validIdx && atlasBoard.ExchangeAccessible[idx]
                ? (sector.Id == atlasBoard.BestBuySector ? Ink.Mint : sector.Id == atlasBoard.BestSellSector ? Ink.Amber : Ink.Text)
                : Ink.Text;
            draw.Right(w.Span, 1264, y + 1, 15, priceColor);

            w = new AtlasBoard.SpanWriter(buf);
            if (bulletin is { Exchange: true, Open: true })
            {
                w.Append(bulletin.Stock);
                w.Append(" +");
                w.Append(bulletin.Inbound);
            }
            else w.Append("—");
            draw.Right(w.Span, 1381, y + 1, 15, bulletin.Stock > 0 ? Ink.Text : Ink.Faint);

            nextHotspots.Add(new(rowBox, materialLabel, atlasBoard.GetMaterialAction(this, material), true));
            y += 28;
        }

        var reading = atlasBoard.Telemetry.Read(sector.Id);
        if (!reading.Live)
        {
            var stale = reading.ObservedAt is { } heard
                ? $"LAST REPORT · {(campaign.State.Tick - heard) / Campaign.TicksPerSecond}S OLD" : "NO MARKET REPORT RECEIVED";
            DrawTrimmed(stale, 1036, 584, 347, 12, Ink.Amber);
            DrawTrimmed("Visit the sector or restore relay coverage.", 1036, 603, 347, 12, Ink.Dim);
            return;
        }
        var buyer = campaign.QuoteBuyer(sector.Id, commodity, marketQuantity);
        var forecast = campaign.ForecastSupply(sector.Id, commodity, StockPool.Depot);
        var buyerLine = buyer.Status == BuyerStatus.Open ? $"PORT BUYS {buyer.ExecutableUnits} T / {buyer.ExecutableValue} CR" : DescribeBuyer(buyer);
        if (buyer.LeadingRival is { } rival)
            buyerLine = buyer.Status == BuyerStatus.Open
                ? $"PORT BUYS {buyer.ExecutableUnits} T · {buyer.RivalInbound} T RIVAL IN / {Catalog.Faction(rival).ShortName} LEADS"
                : $"{buyerLine} · {buyer.RivalInbound} T RIVAL IN";
        DrawTrimmed(buyerLine, 1036, 586, 347, 12, buyer.Status == BuyerStatus.Open ? Ink.Text : Ink.Amber);
        var source = reading.Source == RelayObservation.Local ? "LOCAL" : "RELAY";
        DrawTrimmed($"{source} LIVE · {DescribeSupply(forecast)}", 1036, 603, 347, 12,
            forecast.Condition is SupplyCondition.Shortfall or SupplyCondition.Delayed ? Ink.Amber : Ink.Dim);
    }

    private void FocusAtlasShip(Ship ship)
    {
        selectedShip = ship.Id;
        if (campaign.Charted(ship.Sector) && ship.Sector != selectedSector)
            SelectChartSector(ship.Sector);
        Toast($"{ship.Name} · {StandingOrderStatus(ship)}", !IsStalled(ship), trade: false);
    }

    private static string AtlasPlayerStatus(Ship ship) => DisplayStatus(ship.Status);

    private void DrawInspectorRoutes(Sector sector, int idx, bool validIdx)
    {
        Label("TRAFFIC", 1036, 396, Ink.Amber);
        Span<char> headBuf = stackalloc char[48];
        var hw = new AtlasBoard.SpanWriter(headBuf);
        if (validIdx)
        {
            hw.Append(atlasBoard.ParkedShips[idx]);
            hw.Append(" HERE · ");
            hw.Append(atlasBoard.InboundShips[idx]);
            hw.Append(" IN · ");
            hw.Append(atlasBoard.OutboundShips[idx]);
            hw.Append(" OUT");
            var headColor = atlasBoard.WaitingFreehold[idx] > 0 ? Ink.Red : Ink.Dim;
            draw.Right(hw.Span, 1383, 397, 13, headColor);
        }

        var count = atlasBoard.InspectorShipCount;
        if (count == 0)
        {
            Label("No registered movements.", 1036, 428);
            return;
        }

        var shown = Math.Min(count, AtlasBoard.MaxInspectorTrafficRows);
        var y = 422;
        Span<char> tagBuf = stackalloc char[32];
        for (var i = 0; i < shown; i++)
        {
            var ship = atlasBoard.InspectorShips[i];
            var bannerColor = AtlasBoard.BannerColor(ship.Banner);
            DrawTrimmed(ship.Name.AsSpan(), 1036, y, 205f, 14f, bannerColor);

            var tw = new AtlasBoard.SpanWriter(tagBuf);
            Color tagColor;
            if (AtStockTarget(ship))
            {
                tw.Append("TARGET MET");
                tagColor = Ink.Mint;
            }
            else if (IsStalled(ship))
            {
                tw.Append("WAITING");
                tagColor = Ink.Red;
            }
            else if (ship.TransitSeconds > 0 && ship.Next == sector.Id)
            {
                tw.Append("IN ");
                tw.Append(AtlasBoard.ToWhole(ship.TransitSeconds));
                tw.Append("s · ");
                tw.Append(AtlasBoard.ToWhole(ship.Cargo.Total));
                tw.Append('t');
                tagColor = Ink.Mint;
            }
            else if (ship.TransitSeconds > 0 && ship.Sector == sector.Id)
            {
                tw.Append("OUT ");
                tw.Append(AtlasBoard.ToWhole(ship.TransitSeconds));
                tw.Append("s · ");
                tw.Append(AtlasBoard.ToWhole(ship.Cargo.Total));
                tw.Append('t');
                tagColor = Ink.Amber;
            }
            else
            {
                tw.AppendUpperEnum(ship.Order.Duty);
                tw.Append(' ');
                tw.Append(AtlasBoard.ToWhole(ship.Cargo.Total));
                tw.Append('/');
                tw.Append(AtlasBoard.ToWhole(ship.Capacity));
                tw.Append('t');
                tagColor = ship.Banner == Banner.Freehold && ship.Fuel <= 1 ? Ink.Amber : Ink.Dim;
            }
            draw.Right(tw.Span, 1383, y, 13, tagColor);

            var peaceBlocker = campaign.AssaultAwaitingWar(ship);
            var statusColor = peaceBlocker is not null ? Ink.Amber : IsStalled(ship) ? Ink.Red : Ink.Faint;
            if (ship.Id == selectedShip)
            {
                draw.Rect(1035, y - 4, 349, 2, Ink.Alpha(Cyan, 190));
                draw.Rect(1035, y + 23, 349, 2, Ink.Alpha(Cyan, 190));
            }
            nextHotspots.Add(new(new Rectangle(1035, (int)y - 4, 349, 27), $"TRAFFIC · {ship.Name}",
                () => FocusAtlasShip(ship), true));
            DrawTrimmed(peaceBlocker is not null ? "Assault staged · at peace" : StandingOrderStatus(ship),
                1036, y + 15f, 347f, 12f, statusColor);
            y += 30;
        }

        if (count > shown)
        {
            var mw = new AtlasBoard.SpanWriter(headBuf);
            mw.Append('+');
            mw.Append(count - shown);
            mw.Append(" more ships in or bound for sector");
            draw.Text(mw.Span, 1036, 603, 12, Ink.Dim);
        }
    }

    private SectorId? expandedPort;

    // These preview the same uncontested lanes highlighted on the plot. Keep them away from
    // the lock/plot button, so a second click on a preview cannot commit the course.
    private void DrawDepartureChoices()
    {
        var pages = (atlasDepartures.Count + 1) / 2;
        departurePage %= pages;
        var size = pages == 1 ? 170 : 141;
        for (var i = 0; i < 2 && departurePage * 2 + i < atlasDepartures.Count; i++)
        {
            var destination = atlasDepartures[departurePage * 2 + i];
            var name = campaign.Spec(destination).Name;
            Control(new(1035 + i * (size + 8), 572, size, 40), $"INSPECT {name}",
                atlasBoard.GetSectorAction(this, destination), glyph: Mark.Scanner, tint: Cyan,
                visible: name, accessibleText: $"Inspect {name}, one jump away");
        }
        if (pages > 1)
            Control(new(1333, 572, 51, 40), "MORE LANES", () => departurePage = (departurePage + 1) % pages,
                visible: $"{departurePage + 1}/{pages}");
    }

    private void DrawInspectorClaims(Sector sector, int idx, bool validIdx, SectorSpec spec, Port? port, int hops)
    {
        var y = 396;
        if (layer == ChartLayer.Markets)
        {
            draw.Text("NO EXCHANGE INSTALLED", 1036, y, 14, Ink.Amber);
            draw.Right("BUILD IN STATION", 1383, y + 1, 12, Ink.Dim);
            y += 22;
        }

        Label("BELT", 1036, y, Ink.Amber);
        Span<char> buf = stackalloc char[64];
        if (validIdx)
        {
            var rocks = atlasBoard.RockCount[idx];
            var scanned = atlasBoard.ScannedRockCount[idx];
            var w = new AtlasBoard.SpanWriter(buf);
            w.Append(scanned);
            w.Append('/');
            w.Append(rocks);
            w.Append(" SURVEYED · ");
            w.Append(atlasBoard.OreUnits[idx]);
            w.Append(" T");
            draw.Right(w.Span, 1383, y + 1, 13, rocks > 0 && scanned == rocks ? Ink.Mint : Ink.Dim);
        }

        var beltWriter = new AtlasBoard.SpanWriter(buf);
        beltWriter.Append(MaterialLabel(spec.Ore));
        beltWriter.Append(" / ");
        beltWriter.Append(MaterialLabel(spec.Trace));
        draw.Text(beltWriter.Span, 1036, y + 22, 15, Ink.Text);

        if (validIdx)
        {
            if (atlasBoard.FlotsamCount[idx] > 0)
            {
                var fw = new AtlasBoard.SpanWriter(buf);
                fw.Append(atlasBoard.FlotsamCount[idx]);
                fw.Append(" DEBRIS");
                draw.Right(fw.Span, 1383, y + 23, 13, Ink.Mint);
            }
            else if (atlasBoard.TraceUnits[idx] > 0)
            {
                var tw = new AtlasBoard.SpanWriter(buf);
                tw.Append(atlasBoard.TraceUnits[idx]);
                tw.Append(" T TRACE");
                draw.Right(tw.Span, 1383, y + 23, 13, Ink.Amber);
            }
        }

        if (port is not null)
        {
            var gY = y + 52;
            var intRatio = validIdx ? atlasBoard.IntegrityRatio[idx] : 1f;
            var w = new AtlasBoard.SpanWriter(buf);
            w.Append("STATION LV ");
            w.Append(port.Level);
            w.Append(" INTEGRITY");
            draw.Text(w.Span, 1036, gY, 13, Ink.Dim);
            w = new AtlasBoard.SpanWriter(buf);
            w.Append(AtlasBoard.ToWhole(port.Integrity));
            w.Append('/');
            w.Append(AtlasBoard.ToWhole(port.MaximumIntegrity));
            draw.Right(w.Span, 1383, gY, 13, Ink.Text);
            Segments(1036, gY + 17, 347, 6, intRatio, Ink.Heat(1f - intRatio), 18);

            gY += 32;
            var supRatio = validIdx ? atlasBoard.SupplyRatio[idx] : 0f;
            var holdRatio = validIdx ? atlasBoard.HoldRatio[idx] : 0f;
            var grace = sector.Jurisdiction.SupplyGraceSeconds;
            draw.Text(grace > 0 ? $"SUPPLY GRACE {grace}/{Campaign.ClaimSupplyGraceSeconds}s" : "RELAY BUFFER / HOLD",
                1036, gY, 13, grace > 0 ? Ink.Amber : Ink.Dim);
            w = new AtlasBoard.SpanWriter(buf);
            w.Append(AtlasBoard.ToWhole(port.SupplySeconds));
            w.Append("s · ");
            w.Append(Math.Clamp(AtlasBoard.ToWhole(sector.ControlSeconds), 0, AtlasBoard.ClaimHoldTargetSeconds));
            w.Append('/');
            w.Append(AtlasBoard.ClaimHoldTargetSeconds);
            draw.Right(w.Span, 1383, gY, 13, campaign.Supplied(sector.Id) ? Ink.Text : Ink.Red);
            Segments(1036, gY + 17, 215, 6, supRatio, Ink.Heat(1f - supRatio), 12);
            Segments(1261, gY + 17, 122, 6, holdRatio, holdRatio >= 1f ? Ink.Mint : Ink.Amber, 7);

            gY += 32;
            var details = expandedPort == sector.Id;
            Control(new(1035, gY, 347, 28), "PORT DETAILS",
                () => expandedPort = details ? null : sector.Id, selected: details,
                style: ControlStyle.Tab, glyph: Mark.Station,
                visible: details ? "HIDE PORT DETAILS" : "STORAGE & FACILITIES");
            if (details)
            {
                gY += 32;
                var percent = validIdx ? atlasBoard.OccupancyRatio[idx] : 0f;
                draw.Text($"{port.Occupied}/{port.Capacity} T", 1036, gY, 13, Ink.Text);
                Segments(1036, gY + 17, 125, 6, percent, Ink.Heat(percent * .9f), 10);
                foreach (var facility in Catalog.Facilities)
                {
                    var i = (int)facility;
                    var online = port.Has(facility) && port.Integrity > 0;
                    var chip = new Rectangle(1174 + i * 35, gY, 30, 26);
                    CutFill(chip, 4, online ? Ink.Raised : Instrument);
                    CutOutline(chip, 4, online ? Ink.Alpha(Ink.Mint, 115) : Ink.Border);
                    DrawMark(FacilityMarks[i], chip.Center.ToVector2(), 8, online ? Ink.Mint : Ink.Faint);
                }
            }
            if (gY + 63 <= 620 && DrawAtlasYardWork(sector.Id, port, gY + 34)) return;
            if (gY + 49 <= 620 && campaign.GetClaimBreach(sector.Id) is { } breach)
                DrawTrimmed($"TRADE INTERRUPTED · {breach.ConvoyName} / {breach.ScreenName}", 1036, gY + 34, 346, 13, Ink.Red);
            else if (gY + 49 <= 620)
            {
                draw.Text("TREASURY", 1036, gY + 34, 13, Ink.Dim);
                draw.Right($"{port.Funds:N0} CR", 1383, gY + 34, 13, Ink.Amber);
            }
            return;
        }

        var emptyY = y + 58;
        var relay = Catalog.Station(Facility.Relay);
        draw.Text("CLAIM RELAY CONSTRUCTION", 1036, emptyY, 15, Ink.Amber);
        draw.Text($"{relay.Cost.Alloy} T ALLOY · {relay.Cost.Cells} T CELLS · {relay.Price:N0} CR",
            1036, emptyY + 25, 14, Ink.Text);

        if (validIdx)
        {
            var w = new AtlasBoard.SpanWriter(buf);
            w.Append(atlasBoard.ParkedShips[idx]);
            w.Append(" SHIPS LOCAL");
            if (atlasBoard.HostileShips[idx] > 0)
            {
                w.Append(" · ");
                w.Append(atlasBoard.HostileShips[idx]);
                w.Append(" HOSTILE");
            }
            draw.Text(w.Span, 1036, emptyY + 54, 14, atlasBoard.HostileShips[idx] > 0 ? Ink.Red : Ink.Dim);
        }

        if (sector.Id == campaign.Flagship.Sector)
        {
            if (campaign.AssessAnchor(sector.Id) is { Ready: true })
                draw.Text("FLAGSHIP IN ANCHOR RANGE", 1036, emptyY + 82, 13, Ink.Mint);
            else draw.Text("APPROACH THE ANCHOR IN FLIGHT", 1036, emptyY + 82, 13, Ink.Amber);
        }
        else if (hops > 0 && validIdx && Campaign.Valid(atlasBoard.FirstHop[idx]))
        {
            var w = new AtlasBoard.SpanWriter(buf);
            w.Append("APPROACH IN ");
            w.Append(hops);
            w.Append(hops == 1 ? " HOP VIA " : " HOPS VIA ");
            w.Append(campaign.Spec(atlasBoard.FirstHop[idx]).Name);
            DrawTrimmed(w.Span, 1036, emptyY + 82, 347f, 13f, Ink.Dim);
        }
        var cargo = AvailableConstructionCargo(campaign.Flagship);
        DrawTrimmed($"IN HOLD · {cargo.Alloy} T ALLOY · {cargo.Cells} T CELLS", 1036, emptyY + 106, 347, 13, Cyan);
        if (campaign.Credits < relay.Price)
            Label($"BUILD FUNDING SHORT · {relay.Price - campaign.Credits:N0} CR", 1036, emptyY + 127, Ink.Amber);
        if (layer == ChartLayer.Claims)
        {
            var spareCells = Math.Max(0, cargo.Cells - relay.Cost.Cells);
            var supply = spareCells == 0 ? "POWER · BRING EXTRA CELLS TO STORE" :
                $"POWER · {spareCells} T SPARE AFTER BUILD";
            DrawTrimmed(supply, 1036, emptyY + 148, 347, 13, spareCells == 0 ? Ink.Amber : Ink.Mint);
        }
    }

    private void DrawInspectorCorridorBlock(Sector sector, int idx, bool validIdx, Port? port)
    {
        var connected = ribbonClaims;
        var holds = campaign.State.Progress.CampaignHolds;
        var reachedGoal = connected >= CorridorClaimGoal;

        draw.Text("LARGEST SUPPLIED GROUP", 1036, 629, 13, Ink.Amber);
        Span<char> buf = stackalloc char[40];
        var w = new AtlasBoard.SpanWriter(buf);
        w.Append(connected);
        w.Append('/');
        w.Append(CorridorClaimGoal);
        draw.Right(w.Span, 1383, 629, 14, reachedGoal ? Ink.Mint : Ink.Text);

        var frac = Math.Clamp(connected / (float)CorridorClaimGoal, 0f, 1f);
        draw.Bar(1036, 653, 135, 5, frac, reachedGoal ? Ink.Mint : Ink.Amber, Ink.Line);
        w = new AtlasBoard.SpanWriter(buf);
        w.Append("HOLD ");
        w.Append(holds);
        w.Append('/');
        w.Append(campaign.QuoteRatification(campaign.State.RatificationPath).HoldSeconds);
        w.Append("S FINAL HOLD");
        draw.Right(w.Span, 1383, 648, 12, Ink.Dim);

        if (layer == ChartLayer.Routes && port is not null && NeedsRelaySupply(port))
        {
            DrawRelayRecovery(sector, port);
        }
        else if (port is not null && !campaign.Supplied(sector.Id))
        {
            draw.Text("SUPPLY CELLS TO RESTORE RELAY CLAIM", 1036, 667, 13, Ink.Red);
        }
        else if (port is not null && sector.Controller == Banner.Freehold && validIdx && !atlasBoard.CorridorReachable[idx])
        {
            var note = campaign.Supplied(Catalog.Home) ? "CLAIM AN ADJACENT SECTOR TO LINK HOME" :
                "RESTORE THE HOME RELAY TO REOPEN LINKS";
            draw.Text(note, 1036, 667, 13, Ink.Amber);
        }
        else if (validIdx && atlasBoard.WaitingFreehold[idx] > 0)
        {
            w = new AtlasBoard.SpanWriter(buf);
            w.Append(atlasBoard.WaitingFreehold[idx]);
            w.Append(" FREEHOLD SHIP(S) WAITING — CHECK FLEET");
            draw.Text(w.Span, 1036, 667, 13, Ink.Red);
        }
        else if (port is null)
        {
            var link = NeighboringHomeLink(sector.Id);
            var note = sector.HostileSeconds > 0 ? "CONTESTED · CLAIM ON HOLD" : link is { } neighbor
                ? $"LINK ON CLAIM · VIA {campaign.Spec(neighbor).Name.ToUpperInvariant()}"
                : "ISOLATED CLAIM · LINK AN ADJACENT SECTOR";
            DrawTrimmed(note, 1036, 667, 347, 13, link is not null && sector.HostileSeconds == 0 ? Ink.Mint : Ink.Amber);
        }
        else if (sector.Controller is null)
        {
            draw.Text("HOLDING RELAY UNTIL CLAIM RATIFIES", 1036, 667, 13, Ink.Amber);
        }
        else
        {
            draw.Text("LINKED TO HOME CORRIDOR · SUPPLY NOMINAL", 1036, 667, 13, Ink.Mint);
        }
    }

    private void DrawLockBrackets(Vector2 center, float radius, Color color)
    {
        const float span = 0.42f;
        for (var i = 0; i < 4; i++)
        {
            var start = i * MathF.PI * 0.5f + MathF.PI * 0.25f - span * 0.5f;
            draw.Arc(center, radius, start, span, Ink.Alpha(color, 215), 2f, 6);
        }
    }

    private void DrawMapPill(Vector2 center, ReadOnlySpan<char> text, float size, Color tint)
    {
        var width = (int)MathF.Ceiling(draw.Mono.Measure(text, size)) + 10;
        var height = (int)MathF.Ceiling(size) + 5;
        var box = new Rectangle((int)center.X - width / 2, (int)center.Y - height / 2, width, height);
        draw.Box(box, Ink.Alpha(Ink.Background, 228));
        draw.Outline(box, Ink.Alpha(tint, 155));
        draw.Center(text, new(box.Center.X, box.Top + 2f), size, tint);
    }

    private void DrawTrimmed(ReadOnlySpan<char> text, float x, float y, float maxWidth, float size, Color color)
    {
        var fit = draw.Mono.Fit(text, size, maxWidth);
        if (fit >= text.Length)
        {
            draw.Text(text, x, y, size, color);
            return;
        }
        var ellipsisWidth = draw.Mono.Measure("…", size);
        var clipped = draw.Mono.Fit(text, size, MathF.Max(0f, maxWidth - ellipsisWidth));
        Span<char> buf = stackalloc char[128];
        var count = Math.Min(clipped, buf.Length - 1);
        text[..count].CopyTo(buf);
        buf[count] = '…';
        draw.Text(buf[..(count + 1)], x, y, size, color);
    }

    private sealed class AtlasBoard
    {
        public const int BannerSlotCount = 4;
        public const int ClaimHoldTargetSeconds = 16;
        public const float HealthySupplySeconds = 120f;
        public const int LowSupplyWarningSeconds = 35;
        public const float NodeClearancePx = 30f;
        public const float LaneTrackBaseOffsetPx = 6f;
        public const float LaneTrackStepPx = 4.5f;
        public const float RouteLoadScaleTons = 35f;
        public const float ArrowLengthPx = 9f;
        public const float ArrowHalfWidthPx = 4.5f;
        public const float RouteFlowSpeedLoadedPx = 28f;
        public const float RouteFlowSpeedAssaultPx = 44f;
        public const float RouteFlowSpeedEmptyPx = 14f;
        public const float ContestDashSpeedPx = 20f;
        public const float NavDashSpeedPx = 22f;
        public const float ArbitrageFlowSpeedPx = 24f;
        public const int MaxInspectorTrafficRows = 6;

        public readonly record struct LanePair(SectorId A, SectorId B);

        public struct DirectedFlow
        {
            public int ShipCount;
            public int LoadedCount;
            public int AssaultCount;
            public int CargoTons;
        }

        public struct LaneSpread
        {
            public SectorId From;
            public SectorId To;
            public int Margin;
        }

        public ref struct SpanWriter
        {
            private readonly Span<char> buffer;
            private int length;

            public SpanWriter(Span<char> buffer)
            {
                this.buffer = buffer;
                length = 0;
            }

            public ReadOnlySpan<char> Span => buffer[..length];

            public void Append(char c)
            {
                if (length < buffer.Length) buffer[length++] = c;
            }

            public void Append(ReadOnlySpan<char> text)
            {
                var count = Math.Min(text.Length, buffer.Length - length);
                text[..count].CopyTo(buffer[length..]);
                length += count;
            }

            public void AppendUpperEnum<TEnum>(TEnum value) where TEnum : struct, Enum
            {
                if (Enum.TryFormat(value, buffer[length..], out var written))
                {
                    for (var i = 0; i < written; i++)
                        buffer[length + i] = char.ToUpperInvariant(buffer[length + i]);
                    length += written;
                }
            }

            public void Append(int value)
            {
                if (value.TryFormat(buffer[length..], out var written, default, CultureInfo.InvariantCulture))
                    length += written;
            }

            public void AppendGrouped(long value)
            {
                if (value.TryFormat(buffer[length..], out var written, "N0", CultureInfo.InvariantCulture))
                    length += written;
            }
        }

        public LanePair[] Lanes = Array.Empty<LanePair>();
        public int LaneCount;
        public bool[] LaneOnSelectedPath = Array.Empty<bool>();
        public bool[] LaneSelectedForward = Array.Empty<bool>();
        public DirectedFlow[] Flows = Array.Empty<DirectedFlow>();
        public LaneSpread[] LaneArbitrage = Array.Empty<LaneSpread>();

        public int SectorCount;
        public int[] Hops = Array.Empty<int>();
        public SectorId[] FirstHop = Array.Empty<SectorId>();
        public int[] Parent = Array.Empty<int>();
        public int[] AvoidCost = Array.Empty<int>();
        public int[] BfsQueue = Array.Empty<int>();

        public bool[] CorridorReachable = Array.Empty<bool>();
        public float[] IntegrityRatio = Array.Empty<float>();
        public float[] SupplyRatio = Array.Empty<float>();
        public float[] HoldRatio = Array.Empty<float>();
        public float[] OccupancyRatio = Array.Empty<float>();
        public int[] RockCount = Array.Empty<int>();
        public int[] ScannedRockCount = Array.Empty<int>();
        public int[] OreUnits = Array.Empty<int>();
        public int[] TraceUnits = Array.Empty<int>();
        public int[] FlotsamCount = Array.Empty<int>();
        public readonly int[] BannerSectorCounts = new int[BannerSlotCount];
        public int HomeLinkedClaims;
        public int ContestedCount;

        public int[] ParkedShips = Array.Empty<int>();
        public int[] InboundShips = Array.Empty<int>();
        public int[] OutboundShips = Array.Empty<int>();
        public int[] WaitingFreehold = Array.Empty<int>();
        public int[] HostileShips = Array.Empty<int>();
        public int[] SectorActivity = Array.Empty<int>();
        public int ActiveRouteShips;
        public int TotalCargoInMotion;
        public int TotalWaitingFreehold;

        public Ship[] InspectorShips = new Ship[32];
        public int[] InspectorShipPriority = new int[32];
        public int InspectorShipCount;

        public bool[] HasExchange = Array.Empty<bool>();
        public bool[] ExchangeAccessible = Array.Empty<bool>();
        public int[] MarketAsk = Array.Empty<int>();
        public int[] MarketBid = Array.Empty<int>();
        public int[] MarketOnHand = Array.Empty<int>();
        public int[] MarketInbound = Array.Empty<int>();
        public float[] MarketStockRatio = Array.Empty<float>();
        public float[] PriceHeat = Array.Empty<float>();
        public int PriceRange;
        public SectorId BestBuySector = new(-1);
        public SectorId BestSellSector = new(-1);
        public int BestBuyAsk;
        public int BestSellBid;
        public int GlobalBestMargin;
        public int MaxLaneMargin;
        public int LiveMarkets;
        public int TotalMarketOnHand;
        public int TotalMarketInbound;
        public SectorId SelectedExportTarget = new(-1);
        public int SelectedExportMargin;
        public SectorId SelectedImportSource = new(-1);
        public int SelectedImportMargin;

        private Action?[] sectorActions = Array.Empty<Action?>();
        private Action?[] materialActions = Array.Empty<Action?>();
        private int cachedHopsLabel = -1;
        private string cachedHopsText = "";

        public bool IsValidSector(int index) => (uint)index < (uint)SectorCount;

        public bool IsCorridorLane(SectorId a, SectorId b) =>
            IsValidSector(a.Value) && IsValidSector(b.Value) && CorridorReachable[a.Value] && CorridorReachable[b.Value];

        public static Color BannerColor(Banner banner)
        {
            var i = (int)banner;
            return (uint)i < (uint)Procedural.Banners.Length ? Procedural.Banners[i] : Ink.Faint;
        }

        public static Color MaterialColor(Material material)
        {
            var i = (int)material;
            return (uint)i < (uint)Procedural.Materials.Length ? Procedural.Materials[i] : Ink.Dim;
        }

        public static int ToWhole(float value) => float.IsFinite(value) ? (int)MathF.Round(value) : 0;
        public static int ToWhole(int value) => value;

        public Action GetSectorAction(FarClaimGame owner, SectorId id)
        {
            var idx = id.Value;
            if (!IsValidSector(idx)) return () => owner.SelectChartSector(id);
            if (sectorActions.Length < SectorCount) Array.Resize(ref sectorActions, SectorCount);
            return sectorActions[idx] ??= () => owner.SelectChartSector(id);
        }

        public Action GetMaterialAction(FarClaimGame owner, Material material)
        {
            var idx = (int)material;
            if ((uint)idx >= (uint)Catalog.Materials.Length) return () => owner.commodity = material;
            if (materialActions.Length < Catalog.Materials.Length)
                Array.Resize(ref materialActions, Catalog.Materials.Length);
            return materialActions[idx] ??= () => owner.commodity = material;
        }

        public string GetJumpButtonLabel(bool connected, bool sameSector, bool isLocked, int hops)
        {
            if (connected) return isLocked ? "LANE LOCKED / RETURN TO FLIGHT" : "LOCK LANE / RETURN TO FLIGHT";
            if (sameSector) return "FLAGSHIP IN SECTOR";
            if (hops > 1)
            {
                if (cachedHopsLabel != hops)
                {
                    cachedHopsLabel = hops;
                    cachedHopsText = $"ADJACENT ONLY ({hops} HOPS AWAY)";
                }
                return cachedHopsText;
            }
            return "NO DIRECT LANE FROM FLAGSHIP";
        }

        public readonly RelayTelemetry Telemetry = new();

        public void Refresh(Campaign campaign, SectorId selectedSector, Material commodity, bool claims)
        {
            Telemetry.Refresh(campaign);
            EnsureCapacity(campaign.Network.Lanes.Length);
            CaptureLanes(campaign.Network);
            ComputeNavigation(campaign, campaign.Flagship.Sector, selectedSector, claims && IsOpenClaimAnchor(campaign.At(selectedSector)));
            ComputeClaims(campaign);
            ComputeRoutes(campaign, selectedSector);
            ComputeMarkets(campaign, selectedSector, commodity);
        }

        private void EnsureCapacity(int lc)
        {
            var sc = Math.Max(1, Catalog.SectorCount);
            if (SectorCount != sc)
            {
                SectorCount = sc;
                Hops = new int[sc];
                FirstHop = new SectorId[sc];
                Parent = new int[sc];
                AvoidCost = new int[sc];
                BfsQueue = new int[sc];
                CorridorReachable = new bool[sc];
                IntegrityRatio = new float[sc];
                SupplyRatio = new float[sc];
                HoldRatio = new float[sc];
                OccupancyRatio = new float[sc];
                RockCount = new int[sc];
                ScannedRockCount = new int[sc];
                OreUnits = new int[sc];
                TraceUnits = new int[sc];
                FlotsamCount = new int[sc];
                ParkedShips = new int[sc];
                InboundShips = new int[sc];
                OutboundShips = new int[sc];
                WaitingFreehold = new int[sc];
                HostileShips = new int[sc];
                SectorActivity = new int[sc];
                HasExchange = new bool[sc];
                ExchangeAccessible = new bool[sc];
                MarketAsk = new int[sc];
                MarketBid = new int[sc];
                MarketOnHand = new int[sc];
                MarketInbound = new int[sc];
                MarketStockRatio = new float[sc];
                PriceHeat = new float[sc];
            }

            if (Lanes.Length < lc)
            {
                Lanes = new LanePair[lc];
                LaneOnSelectedPath = new bool[lc];
                LaneSelectedForward = new bool[lc];
                Flows = new DirectedFlow[lc * 2 * BannerSlotCount];
                LaneArbitrage = new LaneSpread[lc];
            }
            LaneCount = lc;
        }

        private void CaptureLanes(LaneNetwork network)
        {
            var i = 0;
            foreach (var lane in network.Lanes)
            {
                if (i < Lanes.Length) Lanes[i] = new(lane.A, lane.B);
                i++;
            }
            LaneCount = i;
        }

        private void ComputeNavigation(Campaign campaign, SectorId start, SectorId selected, bool claimRoute)
        {
            Array.Fill(Hops, -1);
            Array.Fill(FirstHop, new SectorId(-1));
            Array.Fill(Parent, -1);
            Array.Fill(AvoidCost, int.MaxValue);
            Array.Clear(LaneOnSelectedPath, 0, LaneCount);
            Array.Clear(LaneSelectedForward, 0, LaneCount);

            if (!IsValidSector(start.Value)) return;

            var head = 0;
            var tail = 0;
            Hops[start.Value] = 0;
            AvoidCost[start.Value] = 0;
            BfsQueue[tail++] = start.Value;

            while (head < tail)
            {
                var u = BfsQueue[head++];
                var nextDist = Hops[u] + 1;
                for (var i = 0; i < LaneCount; i++)
                {
                    var lane = Lanes[i];
                    var v = lane.A.Value == u ? lane.B.Value : lane.B.Value == u ? lane.A.Value : -1;
                    if (!IsValidSector(v)) continue;
                    var penalty = campaign.Accessible(Banner.Freehold, new(v)) ? 0 : 1;
                    var candAvoid = AvoidCost[u] + penalty;
                    if (Hops[v] == -1)
                    {
                        Hops[v] = nextDist;
                        AvoidCost[v] = candAvoid;
                        Parent[v] = u;
                        FirstHop[v] = u == start.Value ? new(v) : FirstHop[u];
                        if (tail < BfsQueue.Length) BfsQueue[tail++] = v;
                    }
                    else if (Hops[v] == nextDist && candAvoid < AvoidCost[v])
                    {
                        AvoidCost[v] = candAvoid;
                        Parent[v] = u;
                        FirstHop[v] = u == start.Value ? new(v) : FirstHop[u];
                    }
                }
            }

            if (selected == start || !IsValidSector(selected.Value)) return;
            if (claimRoute)
            {
                var banner = campaign.Flagship.Banner;
                if (!campaign.FindLane(start, selected, banner, false, out var first, out var hops))
                {
                    Hops[selected.Value] = -1;
                    return;
                }
                Hops[selected.Value] = hops;
                FirstHop[selected.Value] = first;
                MarkPathLane(start, first);
                for (var at = first; at != selected &&
                    campaign.FindLane(at, selected, banner, false, out var next, out _); at = next)
                    MarkPathLane(at, next);
                return;
            }
            var cur = selected.Value;
            var guard = SectorCount;
            while (cur != start.Value && guard-- > 0)
            {
                var prev = Parent[cur];
                if (!IsValidSector(prev)) break;
                MarkPathLane(new(prev), new(cur));
                cur = prev;
            }
        }

        private void MarkPathLane(SectorId from, SectorId to)
        {
            for (var i = 0; i < LaneCount; i++)
            {
                var lane = Lanes[i];
                if (lane.A == from && lane.B == to || lane.A == to && lane.B == from)
                {
                    LaneOnSelectedPath[i] = true;
                    LaneSelectedForward[i] = lane.A == from;
                    return;
                }
            }
        }

        private void ComputeClaims(Campaign campaign)
        {
            Array.Clear(CorridorReachable);
            Array.Clear(IntegrityRatio);
            Array.Clear(SupplyRatio);
            Array.Clear(HoldRatio);
            Array.Clear(OccupancyRatio);
            Array.Clear(RockCount);
            Array.Clear(ScannedRockCount);
            Array.Clear(OreUnits);
            Array.Clear(TraceUnits);
            Array.Clear(FlotsamCount);
            Array.Clear(BannerSectorCounts);
            HomeLinkedClaims = 0;
            ContestedCount = 0;

            foreach (var sector in campaign.State.Sectors)
            {
                var idx = sector.Id.Value;
                if (!IsValidSector(idx)) continue;
                if (sector.Controller is { } owner && (uint)(int)owner < BannerSlotCount)
                    BannerSectorCounts[(int)owner]++;
                if (Telemetry.Read(sector.Id).Contested) ContestedCount++;

                HoldRatio[idx] = Math.Clamp((float)sector.ControlSeconds / ClaimHoldTargetSeconds, 0f, 1f);
                if (sector.Port is { } port)
                {
                    IntegrityRatio[idx] = Math.Clamp((float)port.Integrity / MathF.Max(1f, (float)port.MaximumIntegrity), 0f, 1f);
                    SupplyRatio[idx] = Math.Clamp((float)port.SupplySeconds / HealthySupplySeconds, 0f, 1f);
                    OccupancyRatio[idx] = Math.Clamp((float)port.Occupied / MathF.Max(1f, (float)port.Capacity), 0f, 1f);
                }

                var rocks = 0;
                var scanned = 0;
                var ore = 0;
                var trace = 0;
                foreach (var rock in sector.Rocks)
                {
                    rocks++;
                    if (rock.Scanned) scanned++;
                    ore += ToWhole(rock.Units);
                    trace += ToWhole(rock.TraceRemaining);
                }
                RockCount[idx] = rocks;
                ScannedRockCount[idx] = scanned;
                OreUnits[idx] = ore;
                TraceUnits[idx] = trace;

                var debris = 0;
                foreach (var _ in sector.Flotsam) debris++;
                FlotsamCount[idx] = debris;
            }

            var homeIdx = Catalog.Home.Value;
            if (!IsValidSector(homeIdx) || campaign.At(Catalog.Home).Controller != Banner.Freehold ||
                !campaign.HasUncontestedSupply(Catalog.Home)) return;
            var head = 0;
            var tail = 0;
            CorridorReachable[homeIdx] = true;
            BfsQueue[tail++] = homeIdx;
            while (head < tail)
            {
                var u = BfsQueue[head++];
                for (var i = 0; i < LaneCount; i++)
                {
                    var lane = Lanes[i];
                    var v = lane.A.Value == u ? lane.B.Value : lane.B.Value == u ? lane.A.Value : -1;
                    if (!IsValidSector(v) || CorridorReachable[v]) continue;
                    if (campaign.At(new(v)).Controller != Banner.Freehold || !campaign.HasUncontestedSupply(new(v))) continue;
                    CorridorReachable[v] = true;
                    if (tail < BfsQueue.Length) BfsQueue[tail++] = v;
                }
            }
            HomeLinkedClaims = tail;
        }

        private void ComputeRoutes(Campaign campaign, SectorId selectedSector)
        {
            Array.Clear(Flows, 0, LaneCount * 2 * BannerSlotCount);
            Array.Clear(ParkedShips);
            Array.Clear(InboundShips);
            Array.Clear(OutboundShips);
            Array.Clear(WaitingFreehold);
            Array.Clear(HostileShips);
            Array.Clear(SectorActivity);
            ActiveRouteShips = 0;
            TotalCargoInMotion = 0;
            TotalWaitingFreehold = 0;
            InspectorShipCount = 0;

            var flagshipId = campaign.Flagship.Id;
            foreach (var ship in campaign.State.Ships)
            {
                if (!ship.Alive || ship.Banner != Banner.Freehold && !Telemetry.IsLive(ship.Sector)) continue;
                var secIdx = ship.Sector.Value;
                var inTransit = ship.TransitSeconds > 0;
                if (IsValidSector(secIdx))
                {
                    if (!inTransit)
                    {
                        ParkedShips[secIdx]++;
                        SectorActivity[secIdx]++;
                    }
                    else
                    {
                        OutboundShips[secIdx]++;
                        SectorActivity[secIdx]++;
                    }
                    if (ship.Banner == Banner.Freehold && IsStalled(ship))
                    {
                        WaitingFreehold[secIdx]++;
                        TotalWaitingFreehold++;
                    }
                    if (ship.Banner != Banner.Freehold && campaign.Between(Banner.Freehold, ship.Banner) == Relation.War)
                        HostileShips[secIdx]++;
                }

                if (inTransit && IsValidSector(ship.Next.Value))
                {
                    InboundShips[ship.Next.Value]++;
                    SectorActivity[ship.Next.Value]++;
                }

                var relevantToInspector = ship.Sector == selectedSector
                    || (inTransit && ship.Next == selectedSector)
                    || ship.Shipment?.Destination == selectedSector;
                if (relevantToInspector)
                    AddInspectorShip(campaign, ship, selectedSector, inTransit);

                if (ship.Id == flagshipId || ship.Order.Duty is Duty.Standby or Duty.Patrol) continue;
                var source = ship.Sector;
                var dest = inTransit ? ship.Next : ship.Shipment?.Destination ?? ship.ProspectingSector ?? ship.Order.Source;
                if (source == dest || !campaign.FindLane(source, dest, ship.Banner, ship.Order.Duty == Duty.Assault, out var hop, out _))
                    continue;

                var directedEdge = FindDirectedEdge(source, hop);
                var bannerSlot = (int)ship.Banner;
                if (directedEdge < 0 || (uint)bannerSlot >= BannerSlotCount) continue;

                ref var flow = ref Flows[directedEdge * BannerSlotCount + bannerSlot];
                flow.ShipCount++;
                var cargo = ship.Shipment is { } shipment ? ToWhole(shipment.Units) : ToWhole(ship.Cargo.Total);
                if (ship.Shipment is not null || cargo > 0) flow.LoadedCount++;
                if (ship.Order.Duty == Duty.Assault) flow.AssaultCount++;
                flow.CargoTons += cargo;
                ActiveRouteShips++;
                TotalCargoInMotion += cargo;
            }

            SortInspectorShips();
        }

        private int FindDirectedEdge(SectorId from, SectorId to)
        {
            for (var i = 0; i < LaneCount; i++)
            {
                var lane = Lanes[i];
                if (lane.A == from && lane.B == to) return i * 2;
                if (lane.B == from && lane.A == to) return i * 2 + 1;
            }
            return -1;
        }

        private void AddInspectorShip(Campaign campaign, Ship ship, SectorId selectedSector, bool inTransit)
        {
            if (InspectorShipCount == InspectorShips.Length)
            {
                var nextSize = InspectorShips.Length * 2;
                Array.Resize(ref InspectorShips, nextSize);
                Array.Resize(ref InspectorShipPriority, nextSize);
            }
            var priority = 40;
            if (ship.Banner == Banner.Freehold && IsStalled(ship)) priority = 0;
            else if (inTransit && ship.Next == selectedSector) priority = 10;
            else if (ship.Shipment?.Destination == selectedSector) priority = 15;
            else if (inTransit && ship.Sector == selectedSector) priority = 20;
            else if (ship.Banner == Banner.Freehold) priority = 25;
            else if (campaign.Between(Banner.Freehold, ship.Banner) == Relation.War) priority = 5;

            InspectorShips[InspectorShipCount] = ship;
            InspectorShipPriority[InspectorShipCount] = priority;
            InspectorShipCount++;
        }

        private void SortInspectorShips()
        {
            for (var i = 1; i < InspectorShipCount; i++)
            {
                var ship = InspectorShips[i];
                var prio = InspectorShipPriority[i];
                var j = i - 1;
                while (j >= 0 && (InspectorShipPriority[j] > prio
                    || (InspectorShipPriority[j] == prio && InspectorShips[j].Id.Value > ship.Id.Value)))
                {
                    InspectorShips[j + 1] = InspectorShips[j];
                    InspectorShipPriority[j + 1] = InspectorShipPriority[j];
                    j--;
                }
                InspectorShips[j + 1] = ship;
                InspectorShipPriority[j + 1] = prio;
            }
        }

        private void ComputeMarkets(Campaign campaign, SectorId selectedSector, Material commodity)
        {
            Array.Clear(HasExchange);
            Array.Clear(ExchangeAccessible);
            Array.Clear(MarketAsk);
            Array.Clear(MarketBid);
            Array.Clear(MarketOnHand);
            Array.Clear(MarketInbound);
            Array.Clear(MarketStockRatio);
            Array.Clear(PriceHeat);
            Array.Clear(LaneArbitrage, 0, LaneCount);

            BestBuySector = new(-1);
            BestSellSector = new(-1);
            BestBuyAsk = int.MaxValue;
            BestSellBid = int.MinValue;
            GlobalBestMargin = 0;
            MaxLaneMargin = 0;
            LiveMarkets = 0;
            TotalMarketOnHand = 0;
            TotalMarketInbound = 0;
            SelectedExportTarget = new(-1);
            SelectedExportMargin = 0;
            SelectedImportSource = new(-1);
            SelectedImportMargin = 0;

            var minMid = int.MaxValue;
            var maxMid = int.MinValue;
            var fallbackBuySector = new SectorId(-1);
            var fallbackBuyAsk = int.MaxValue;

            foreach (var sector in campaign.State.Sectors)
            {
                var idx = sector.Id.Value;
                if (!IsValidSector(idx)) continue;
                var bulletin = Telemetry.Market(sector.Id, commodity);
                if (!bulletin.Reading.Live || !bulletin.Exchange) continue;

                HasExchange[idx] = true;
                var open = bulletin.Open;
                ExchangeAccessible[idx] = open;
                var ask = bulletin.Quote.Ask;
                var bid = bulletin.Quote.Bid;
                var onHand = bulletin.Stock;
                var inbound = bulletin.Inbound;
                MarketAsk[idx] = ask;
                MarketBid[idx] = bid;
                MarketOnHand[idx] = onHand;
                MarketInbound[idx] = inbound;
                MarketStockRatio[idx] = Math.Clamp(onHand / MathF.Max(1f, sector.Port?.MarketCapacity ?? 1), 0f, 1f);

                if (!open) continue;
                LiveMarkets++;
                TotalMarketOnHand += onHand;
                TotalMarketInbound += inbound;

                var mid = ask + bid;
                if (mid < minMid) minMid = mid;
                if (mid > maxMid) maxMid = mid;

                if (onHand > 0 && ask < BestBuyAsk)
                {
                    BestBuyAsk = ask;
                    BestBuySector = sector.Id;
                }
                if (ask < fallbackBuyAsk)
                {
                    fallbackBuyAsk = ask;
                    fallbackBuySector = sector.Id;
                }
                if (bid > BestSellBid)
                {
                    BestSellBid = bid;
                    BestSellSector = sector.Id;
                }
            }

            if (!Campaign.Valid(BestBuySector) && Campaign.Valid(fallbackBuySector))
            {
                BestBuySector = fallbackBuySector;
                BestBuyAsk = fallbackBuyAsk;
            }

            PriceRange = maxMid > minMid ? maxMid - minMid : 0;
            for (var i = 0; i < SectorCount; i++)
            {
                if (!HasExchange[i] || !ExchangeAccessible[i]) continue;
                PriceHeat[i] = PriceRange > 0
                    ? Math.Clamp((MarketAsk[i] + MarketBid[i] - minMid) / (float)PriceRange, 0f, 1f)
                    : 0.5f;
            }

            if (Campaign.Valid(BestBuySector) && Campaign.Valid(BestSellSector)
                && BestBuySector != BestSellSector
                && IsValidSector(BestBuySector.Value) && MarketOnHand[BestBuySector.Value] > 0)
            {
                GlobalBestMargin = Math.Max(0, BestSellBid - BestBuyAsk);
            }

            for (var i = 0; i < LaneCount; i++)
            {
                var lane = Lanes[i];
                var a = lane.A.Value;
                var b = lane.B.Value;
                if (!IsValidSector(a) || !IsValidSector(b)) continue;
                if (!HasExchange[a] || !HasExchange[b] || !ExchangeAccessible[a] || !ExchangeAccessible[b]) continue;

                var marginAB = MarketOnHand[a] > 0 ? MarketBid[b] - MarketAsk[a] : 0;
                var marginBA = MarketOnHand[b] > 0 ? MarketBid[a] - MarketAsk[b] : 0;
                if (marginAB >= marginBA && marginAB > 0)
                {
                    LaneArbitrage[i] = new LaneSpread { From = lane.A, To = lane.B, Margin = marginAB };
                    if (marginAB > MaxLaneMargin) MaxLaneMargin = marginAB;
                }
                else if (marginBA > 0)
                {
                    LaneArbitrage[i] = new LaneSpread { From = lane.B, To = lane.A, Margin = marginBA };
                    if (marginBA > MaxLaneMargin) MaxLaneMargin = marginBA;
                }
            }

            var sel = selectedSector.Value;
            if (!IsValidSector(sel) || !HasExchange[sel] || !ExchangeAccessible[sel]) return;
            for (var i = 0; i < SectorCount; i++)
            {
                if (i == sel || !HasExchange[i] || !ExchangeAccessible[i]) continue;
                if (MarketOnHand[sel] > 0)
                {
                    var exp = MarketBid[i] - MarketAsk[sel];
                    if (exp > SelectedExportMargin)
                    {
                        SelectedExportMargin = exp;
                        SelectedExportTarget = new(i);
                    }
                }
                if (MarketOnHand[i] > 0)
                {
                    var imp = MarketBid[sel] - MarketAsk[i];
                    if (imp > SelectedImportMargin)
                    {
                        SelectedImportMargin = imp;
                        SelectedImportSource = new(i);
                    }
                }
            }
        }
    }
    private (string Text, Color Tone) RelayStatus(Sector sector)
    {
        if (sector.HostileSeconds > 0) return ("CONTESTED / HOSTILE ACTIVITY", Ink.Red);
        if (sector.Port is not { } port || !port.Has(Facility.Relay)) return ("NO RELAY BUILT", Ink.Dim);
        if (port.Integrity <= 0) return ("RELAY OFFLINE / HULL DISABLED", Ink.Red);
        if (!campaign.Supplied(sector.Id))
            return port.Stock.Cells == 0 ? ("RELAY OFFLINE / OUT OF CELLS", Ink.Red) : ("RELAY RECHARGING", Ink.Amber);
        if (port.Stock.Cells == 0) return ("RELAY RUNNING ON RESERVE", Ink.Amber);
        return sector.Controller == port.Owner ? ("SUPPLIED RELAY", Ink.Mint) : ("RELAY REGISTERING CLAIM", Ink.Amber);
    }

    private bool IsRelayFreighter(Ship ship, SectorId at) =>
        ship.Banner == Banner.Freehold && (ship.Shipment is { Material: Material.Cells, Sale: false } cargo && cargo.Destination == at ||
            ship.Order is { Duty: Duty.Haul, Material: Material.Cells, SettleAtExchange: false } order && order.Destination == at);

    private void DrawSectorMovements(Sector sector)
    {
        var ownedRelay = sector.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Relay);
        var id = sector.Id;
        const int firstCarrierRow = 442;
        var y = firstCarrierRow;
        if (ownedRelay)
        {
            Label("FLUX CELLS TO DEPOT", 1036, 411, Ink.Amber);
            var stock = campaign.Inventory(id, Material.Cells);
            draw.Right($"{stock.Private} T · +{stock.PrivateInbound} BOOKED", 1381, 412, 13, Ink.Mint);
            foreach (var ship in campaign.State.Ships)
            {
                if (!ship.Alive || ship.Id == campaign.Flagship.Id || !IsRelayFreighter(ship, id)) continue;
                var freighter = ship;
                Button(new(1036, y, 345, 29), $"OPEN ORDER / {freighter.Name}", () =>
                {
                    SelectShip(freighter);
                    Navigate(Deck.Fleet);
                });
                Label(Trim(StandingOrderStatus(ship), 345, 15), 1036, y + 30, IsStalled(ship) ? Ink.Amber : Ink.Dim);
                y += 52;
                if (y >= 546) break;
            }
            var charge = sector.Port!.SupplySeconds;
            Label(charge > 0 ? $"RELAY CHARGE · {charge} S" : "RELAY CHARGE · EMPTY", 1036,
                y == firstCarrierRow ? 435 : y, charge > 0 ? Ink.Mint : Ink.Amber);
            y = y == firstCarrierRow ? DrawRelaySupplyOffer(sector, 462) : y + 23;
            Label("OTHER MOVEMENTS", 1036, y + 3, Ink.Amber);
            y += 27;
        }
        else Label("SECTOR MOVEMENTS", 1036, 411, Ink.Amber);

        var first = y;
        foreach (var ship in campaign.State.Ships)
        {
            if (y + 18 > 620) break;
            if (!ship.Alive || (ownedRelay && IsRelayFreighter(ship, id)) ||
                ship.Sector != id && (ship.TransitSeconds == 0 || ship.Next != id) && ship.Shipment?.Destination != id)
                continue;
            Label(Trim($"{ship.Name} / {StandingOrderStatus(ship)}", 345, 15), 1036, y, Procedural.Banners[(int)ship.Banner]);
            y += 27;
        }
        if (y == first) Label("No other movements.", 1036, y);
    }

}

using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Territory borders on the Claims layer. Each map point belongs to the nearest sector within
// TerritoryReach, so neighbouring sectors held by one controller merge into a single region and
// the border is traced as one continuous outline per controller instead of a glow per node.
internal sealed partial class FarClaimGame
{
    private const int TerritoryCell = 8;
    private const float TerritoryReach = 128f;
    private static readonly Rectangle TerritoryArea = new(62, 232, 914, 550);
    private static readonly int TerritoryColumns = TerritoryArea.Width / TerritoryCell + 1;
    private static readonly int TerritoryRows = TerritoryArea.Height / TerritoryCell + 1;
    private Campaign? territoryCampaign;
    private sbyte[] TerritoryNearest = [];
    private readonly Banner?[] territoryControllers = new Banner?[Catalog.SectorCount];
    private readonly List<(Banner Banner, Vector2 A, Vector2 B)> territorySegments = [];
    private readonly List<(Banner Banner, Rectangle Area)> territoryFill = [];
    private bool territoryTraced;

    private sbyte[] BuildTerritoryNearest()
    {
        var nearest = new sbyte[TerritoryColumns * TerritoryRows];
        for (var row = 0; row < TerritoryRows; row++)
        for (var column = 0; column < TerritoryColumns; column++)
        {
            var point = TerritoryCorner(column, row);
            var best = -1;
            var bestDistance = TerritoryReach;
            for (var sector = 0; sector < Catalog.SectorCount; sector++)
            {
                if (!campaign.Charted(new(sector))) continue;
                var distance = Vector2.Distance(point, MapPoint(new SectorId(sector)));
                if (distance > bestDistance) continue;
                best = sector;
                bestDistance = distance;
            }
            // Edge corners stay open so every outline closes inside the chart frame.
            var edge = row == 0 || column == 0 || row == TerritoryRows - 1 || column == TerritoryColumns - 1;
            nearest[row * TerritoryColumns + column] = (sbyte)(edge ? -1 : best);
        }
        return nearest;
    }

    private static Vector2 TerritoryCorner(int column, int row) =>
        new(TerritoryArea.X + column * TerritoryCell, TerritoryArea.Y + row * TerritoryCell);

    internal IReadOnlyList<(Banner Banner, Vector2 A, Vector2 B)> TerritoryBorders()
    {
        if (territoryCampaign != campaign)
        {
            TerritoryNearest = BuildTerritoryNearest();
            territoryCampaign = campaign;
            territoryTraced = false;
        }
        var changed = !territoryTraced;
        foreach (var sector in campaign.State.Sectors)
        {
            if (territoryControllers[sector.Id.Value] == sector.Controller) continue;
            territoryControllers[sector.Id.Value] = sector.Controller;
            changed = true;
        }
        if (changed) TraceTerritory();
        return territorySegments;
    }

    // Marching squares over each controller's ownership mask, with edge midpoints as vertices.
    private void TraceTerritory()
    {
        territoryTraced = true;
        territorySegments.Clear();
        territoryFill.Clear();
        foreach (var banner in Catalog.Banners)
        {
            if (Array.IndexOf(territoryControllers, banner) < 0) continue;
            for (var row = 0; row < TerritoryRows; row++)
            for (var column = 0; column < TerritoryColumns; column++)
            {
                if (!Owns(column, row, banner)) continue;
                var from = column;
                while (column + 1 < TerritoryColumns && Owns(column + 1, row, banner)) column++;
                territoryFill.Add((banner, new(TerritoryArea.X + from * TerritoryCell - TerritoryCell / 2,
                    TerritoryArea.Y + row * TerritoryCell - TerritoryCell / 2, (column - from + 1) * TerritoryCell, TerritoryCell)));
            }
            for (var row = 0; row + 1 < TerritoryRows; row++)
            for (var column = 0; column + 1 < TerritoryColumns; column++)
            {
                var mask = (Owns(column, row, banner) ? 8 : 0) | (Owns(column + 1, row, banner) ? 4 : 0) |
                    (Owns(column + 1, row + 1, banner) ? 2 : 0) | (Owns(column, row + 1, banner) ? 1 : 0);
                if (mask is 0 or 15) continue;
                var origin = TerritoryCorner(column, row);
                var half = TerritoryCell / 2f;
                var top = origin + new Vector2(half, 0);
                var right = origin + new Vector2(TerritoryCell, half);
                var bottom = origin + new Vector2(half, TerritoryCell);
                var left = origin + new Vector2(0, half);
                switch (mask)
                {
                    case 1 or 14: territorySegments.Add((banner, left, bottom)); break;
                    case 2 or 13: territorySegments.Add((banner, bottom, right)); break;
                    case 3 or 12: territorySegments.Add((banner, left, right)); break;
                    case 4 or 11: territorySegments.Add((banner, top, right)); break;
                    case 6 or 9: territorySegments.Add((banner, top, bottom)); break;
                    case 7 or 8: territorySegments.Add((banner, left, top)); break;
                    case 5:
                        territorySegments.Add((banner, left, top));
                        territorySegments.Add((banner, bottom, right));
                        break;
                    case 10:
                        territorySegments.Add((banner, top, right));
                        territorySegments.Add((banner, left, bottom));
                        break;
                }
            }
        }
    }

    private bool Owns(int column, int row, Banner banner) =>
        TerritoryNearest[row * TerritoryColumns + column] is var sector and >= 0 && territoryControllers[sector] == banner;

    // A flat wash and one border per controller.
    private void DrawTerritory()
    {
        var borders = TerritoryBorders();
        foreach (var (banner, area) in territoryFill) draw.Box(area, Ink.Alpha(AtlasBoard.BannerColor(banner), 26));
        foreach (var (banner, a, b) in borders) draw.Line(a, b, Ink.Alpha(AtlasBoard.BannerColor(banner), 170), 1.5f);
    }
}

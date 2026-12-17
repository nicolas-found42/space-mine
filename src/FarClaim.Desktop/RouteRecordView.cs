using FarClaim.Core;

namespace FarClaim.Desktop;

// Research note 01: the Atlas Routes inspector can show each route's record for
// the selected sector, so the player can see which route deserves investment.
internal sealed partial class FarClaimGame
{
    private const int MaxRouteRecordRows = 6;
    private bool routeRecordOpen;

    private void DrawRouteRecordToggle() =>
        Control(new(1264, 709, 120, 42), "ROUTE RECORD", () => routeRecordOpen = !routeRecordOpen, true, routeRecordOpen,
            glyph: Mark.Haul, visible: "RECORD",
            accessibleText: routeRecordOpen ? "Show traffic in and out of the sector" : "Show deliveries, losses and margin for routes through the sector");

    private void DrawRouteRecords(Sector sector)
    {
        var records = campaign.RouteRecordsAt(sector.Id);
        Label("ROUTE RECORD", 1036, 396, Ink.Amber);
        draw.Right(records.Count == 1 ? "1 ROUTE" : $"{records.Count} ROUTES", 1383, 397, 13, Ink.Dim);
        if (records.Count == 0)
        {
            Label("No completed or lost runs yet.", 1036, 428);
            DrawTrimmed("Deliveries, losses and margin appear here.", 1036, 450, 347, 12, Ink.Faint);
            return;
        }
        var y = 422;
        foreach (var record in records.Take(MaxRouteRecordRows))
        {
            var from = Catalog.Sector(record.Source).Name;
            var to = Catalog.Sector(record.Destination).Name;
            DrawTrimmed($"{from} → {to}", 1036, y, 270, 14, record.Source == sector.Id ? Ink.Text : Ink.Dim);
            draw.Right(record.Deliveries == 1 ? "1 RUN" : $"{record.Deliveries} RUNS", 1383, y + 1, 13, Ink.Mint);
            var margin = record.Margin switch { > 0 => $"+{record.Margin:N0}", < 0 => $"{record.Margin:N0}", _ => "0" };
            DrawTrimmed($"{record.Tons:N0} T · {record.Losses} LOST ({record.LossPercent}%)", 1036, y + 15, 220, 12,
                record.Losses > 0 ? Ink.Red : Ink.Faint);
            draw.Right($"MARGIN {margin} CR", 1383, y + 15, 12, record.Margin < 0 ? Ink.Amber : Ink.Faint);
            y += 30;
        }
        if (records.Count > MaxRouteRecordRows)
            draw.Text($"+{records.Count - MaxRouteRecordRows} more routes through this sector", 1036, 603, 12, Ink.Dim);
    }
}

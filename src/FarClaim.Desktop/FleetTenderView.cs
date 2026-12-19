using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private int tenderIndex;
    private int tenderRouteIndex;
    private SectorId tenderDraftHome = Catalog.Home;
    private SectorId tenderDraftDestination = Catalog.Home;
    private readonly HashSet<SectorId> tenderDraftRoutes = [];
    private int tenderCellReserve = 4;
    private int tenderGoodsReserve = 4;
    private Material tenderMaterial;
    private int tenderUnits = 6;

    private void DrawFleetTenders()
    {
        var groups = campaign.State.TenderGroups;
        var group = groups is { Count: > 0 } ? groups[Math.Clamp(tenderIndex, 0, groups.Count - 1)] : null;
        var depots = campaign.State.Sectors.Where(sector => sector.Port is { Owner: Banner.Freehold, Integrity: > 0 } port &&
            port.Has(Facility.Depot)).Select(sector => sector.Id).ToArray();
        DrawTrimmed("CREATE DEPOT TENDER GROUP", 489, 526, 430, 15, Ink.Text);
        Control(new(489, 551, 430, 34), $"HOME · {Catalog.Sector(tenderDraftHome).Name}", () =>
        {
            tenderDraftHome = NextTenderDepot(depots, tenderDraftHome);
            tenderDraftRoutes.Clear();
        }, depots.Length > 0, glyph: Mark.Depot,
            disabledReason: depots.Length > 0 ? null : "NO OWNED DEPOT TO HOST A TENDER");
        var allowed = depots.Where(at => campaign.TenderRouteHops(tenderDraftHome, at) is not null).ToArray();
        var candidate = allowed.Contains(tenderDraftDestination) ? tenderDraftDestination : allowed.FirstOrDefault(tenderDraftHome);
        Control(new(489, 592, 274, 34), $"ROUTE · {Catalog.Sector(candidate).Name}", () =>
            tenderDraftDestination = NextTenderDepot(allowed, candidate), allowed.Length > 0, glyph: Mark.Transit,
            disabledReason: allowed.Length > 0 ? null : "NO REACHABLE ROUTE FROM HOME DEPOT");
        var included = tenderDraftRoutes.Contains(candidate);
        Control(new(771, 592, 148, 34), included ? "REMOVE" : "ADD ROUTE", () =>
        {
            if (!tenderDraftRoutes.Remove(candidate)) tenderDraftRoutes.Add(candidate);
        }, allowed.Length > 0 && (included || tenderDraftRoutes.Count < 6), included, ControlStyle.Tab,
            disabledReason: allowed.Length == 0 ? "NO REACHABLE ROUTE FROM HOME DEPOT" :
                !included && tenderDraftRoutes.Count >= 6 ? "SIX ROUTE LIMIT REACHED" : null);
        Control(new(489, 635, 208, 34), $"CELL RESERVE · {tenderCellReserve} T",
            () => tenderCellReserve = (tenderCellReserve + 4) % 52, glyph: Mark.Cells);
        Control(new(705, 635, 214, 34), $"CARGO RESERVE · {tenderGoodsReserve} T",
            () => tenderGoodsReserve = (tenderGoodsReserve + 4) % 52, glyph: Mark.Depot);
        var routes = tenderDraftRoutes.OrderBy(id => id.Value).ToArray();
        var routeNames = string.Join(", ", routes.Select(id => Catalog.Sector(id).Mark));
        DrawTrimmed(routes.Length == 0 ? "Add an owned depot within three legal hops." : $"Permitted: {routeNames}",
            489, 678, 430, 12, Ink.Dim);
        var creationBlocker = routes.Length == 0 ? "ADD A PERMITTED ROUTE" : groups is { Count: >= 8 } ? "REGISTER FULL" : null;
        Control(new(489, 705, 430, 34), "ESTABLISH GROUP", () =>
        {
            var number = (groups?.Count ?? 0) + 1;
            if (Apply(new EstablishTenderGroup($"Depot Tender {number}", tenderDraftHome, routes, tenderCellReserve, tenderGoodsReserve)).Ok)
            {
                tenderIndex = number - 1;
                tenderRouteIndex = 0;
                tenderDraftRoutes.Clear();
            }
        }, creationBlocker is null, glyph: Mark.Fleet, disabledReason: creationBlocker);
        DrawTrimmed("Load return fuel before departure. Each hop costs 1 cell.", 489, 751, 430, 12, Ink.Dim);
        DrawTrimmed("Groups keep separate loads and return to their depots.", 489, 772, 430, 12, Ink.Dim);

        if (group is null || groups is null)
        {
            DrawTrimmed("No depot tender groups yet.", 940, 527, 429, 15, Ink.Dim);
            return;
        }

        DrawTrimmed($"{group.Name} · {Catalog.Sector(group.Home).Mark} HOME", 940, 526, 429, 15, Ink.Text);
        Control(new(1243, 550, 126, 34), "NEXT GROUP", () =>
        {
            tenderIndex = (Array.IndexOf(groups.ToArray(), group) + 1) % groups.Count;
            tenderRouteIndex = 0;
        }, groups.Count > 1, disabledReason: groups.Count > 1 ? null : "ONLY ONE TENDER GROUP");
        var destination = group.Destinations[Math.Clamp(tenderRouteIndex, 0, group.Destinations.Length - 1)];
        Control(new(940, 550, 295, 34), $"TO · {Catalog.Sector(destination).Name}", () =>
            tenderRouteIndex = (tenderRouteIndex + 1) % group.Destinations.Length, group.Destinations.Length > 1, glyph: Mark.Transit,
            disabledReason: group.Destinations.Length > 1 ? null : "ONLY ONE ROUTE FOR THIS GROUP");
        Control(new(940, 592, 224, 34), $"LOAD · {tenderMaterial}", () => tenderMaterial = NextEnum(tenderMaterial), glyph: Mark.Depot);
        Control(new(1172, 592, 197, 34), $"CARGO · {tenderUnits} T", () => tenderUnits = tenderUnits % Campaign.TenderHold + 1);
        var blocker = campaign.TenderDeliveryBlocker(group, destination, tenderMaterial, tenderUnits, out var fuel);
        if (group.Voyage is { } trip)
        {
            var position = campaign.DepotTenderStatus(group, trip);
            DrawTrimmed($"#{trip.Order} · {trip.Phase} · {position} · {trip.Units} T {trip.Material} · {trip.Fuel} FUEL",
                940, 637, 429, 13, trip.Next == trip.Current ? Ink.Amber : Cyan);
            Control(new(940, 660, 429, 32), "RECALL TO HOME", () => Apply(new RecallTenderGroup(group.Id)),
                trip.Phase == DepotTenderPhase.Outbound, glyph: Mark.Depot,
                disabledReason: trip.Phase == DepotTenderPhase.Outbound ? null : "TENDER IS NOT OUTBOUND");
        }
        else
        {
            DrawTrimmed(blocker ?? $"{fuel} CELLS ROUND TRIP · {group.ReserveCells} T CELL RESERVE · {group.ReserveGoods} T CARGO RESERVE",
                940, 637, 429, 12, blocker is null ? Cyan : Ink.Amber);
            Control(new(940, 660, 429, 32), "DISPATCH DEPOT TENDER", () =>
                Apply(new OrderTenderDelivery(group.Id, destination, tenderMaterial, tenderUnits)), blocker is null, glyph: Mark.Transit,
                disabledReason: blocker);
        }

        DrawTrimmed("ORDER HISTORY", 940, 706, 429, 12, Ink.Dim);
        var y = 726;
        foreach (var receipt in group.History.TakeLast(4).Reverse())
        {
            DrawTrimmed($"#{receipt.Order} · {receipt.Event} · {receipt.Units} T {receipt.Material} · {Catalog.Sector(receipt.Destination).Mark}",
                940, y, 429, 12, Ink.Text);
            y += 19;
        }
    }

    private static SectorId NextTenderDepot(SectorId[] depots, SectorId current) =>
        depots[(Array.IndexOf(depots, current) + 1) % depots.Length];
}

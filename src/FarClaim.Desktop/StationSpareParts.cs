using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Research note 35: an owned yard keeps the upgrade parts it pulls, and fits them again before buying new.
    private static string? SparePriceLabel(RefitOffer offer, bool fullTradeIn, int price) =>
        fullTradeIn ? null :
        offer.FromSpares ? price < 0 ? $"FROM YARD SPARES · REFUND {-price:N0} CR" : "FROM YARD SPARES · NO CHARGE" :
        offer.ToSpares ? $"OLD PART TO SPARES · {price:N0} CR" : null;

    private void DrawSparePool(Ship ship)
    {
        if (ship.Banner != Banner.Freehold || campaign.At(ship.Sector).Port is not { } port || !Campaign.KeepsSpares(port))
            return;
        var spares = port.SpareParts ?? [];
        var names = spares.Count == 0 ? "EMPTY · REMOVED UPGRADES ARE KEPT HERE" :
            string.Join(" · ", spares.GroupBy(module => module).Select(group =>
                group.Count() > 1 ? $"{Catalog.Part(group.Key).Name.ToUpperInvariant()} ×{group.Count()}" : Catalog.Part(group.Key).Name.ToUpperInvariant()));
        DrawTrimmed($"YARD SPARES {spares.Count}/{Campaign.SparePartsCap}  ·  {names}", 62, 734, 898, 12, Ink.Dim);
    }
}

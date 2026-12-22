using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Recruiting the hull's complement at this yard: cost at today's labor pressure, amber when it outruns rested hands.
    private const int YardCrewRight = 565;

    private void DrawYardCrewCost(SectorId at, int crew, int y)
    {
        var quote = campaign.QuoteCrewHire(at, crew);
        if (quote.Count == 0) return;
        draw.Right($"HIRE {quote.Cost} CR", YardCrewRight, y + 33, 13, crew > quote.Rested ? Ink.Amber : Ink.Dim);
    }

    private void DrawYardCrewPool(SectorId at)
    {
        var quote = campaign.QuoteCrewHire(at, 1);
        if (quote.Count == 0) return;
        DrawTrimmed($"CREW POOL {quote.Rested}/{quote.Pool} RESTED HANDS · NEXT HIRE {quote.Cost} CR · WAGES RISE AS THE POOL DRAINS",
            64, 785, 698, 14, quote.Rested == 0 ? Ink.Amber : Ink.Dim);
    }
}

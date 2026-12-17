using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Foreign refinery row: hand the flagship's ore over for a toll, then collect the alloy on a later dock.
    private void DrawTollRefining(SectorId at, int x, int y)
    {
        if (campaign.State.TollBatch is { } batch)
        {
            var ship = campaign.Flagship;
            var text = batch.Port != at ? $"TOLL BATCH AT {Catalog.Sector(batch.Port).Name.ToUpperInvariant()}" :
                campaign.TollSecondsLeft > 0 ? $"TOLL BATCH · {batch.Alloy} T ALLOY IN {campaign.TollSecondsLeft}s" :
                ship.Capacity - ship.Payload < batch.Alloy ? $"CLEAR {batch.Alloy} T HOLD TO COLLECT" :
                $"DOCK TO COLLECT {batch.Alloy} T ALLOY";
            DrawTrimmed(text, x, y + 5, 240, 12, Ink.Amber);
            return;
        }
        var quote = campaign.QuoteTollRefining(at);
        var label = quote.Ore >= 2 ? $"TOLL {quote.Ore} T · {quote.Toll} CR" : "TOLL REFINE ORE";
        Control(new(x, y, 236, 27), label, () => Apply(new TollRefine(at)), quote.Blocker is null,
            style: ControlStyle.Secondary, glyph: Mark.Refinery, disabledReason: quote.Blocker,
            accessibleText: quote.Ore >= 2
                ? $"Toll refine {quote.Ore} tonnes of ore into {quote.Alloy} tonnes of alloy for {quote.Toll} credits"
                : "Toll refine ore");
    }
}

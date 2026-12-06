using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool showCrewPostings;

    private void DrawCrewPostings(Ship ship)
    {
        draw.Head($"{ship.Name} / postings", 489, 245, 34, Ink.Text);
        Button(new(1079, 260, 270, 38), "BACK TO STANDING ORDER", () => showCrewPostings = false);
        if (ship.Posting is { } posting)
        {
            var offer = posting.Offer;
            var remaining = Math.Max(0, (posting.Until - campaign.State.Tick + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond);
            Label($"{PostingName(offer.Duty).ToUpperInvariant()} · {remaining}s LEFT IN TERM", 490, 329, Ink.Amber);
            Label($"{Catalog.Sector(offer.Source).Name} → {Catalog.Sector(offer.Depot).Name}", 490, 365, Ink.Text);
            DrawTrimmed(ship.Status, 490, 421, 820, 15, ship.Voyage == Voyage.Waiting ? Ink.Amber : Ink.Dim);
            Label($"RETAINED ORDER / {ship.Order.Duty.ToString().ToUpperInvariant()}", 490, 464);
            Button(new(490, 545, 354, 42), "CLOSE POSTING AND RESUME", () => Apply(new EndPosting(ship.Id)),
                remaining == 0 && ship.TransitSeconds == 0 && ship.Shipment is null && !posting.SampleAboard);
            return;
        }
        if (ship.LastPosting is { } receipt)
            Label($"LAST POSTING / {PostingName(receipt.Duty).ToUpperInvariant()} · {receipt.Outcome.ToString().ToUpperInvariant()}", 490, 321, Ink.Mint);
        var y = 365;
        foreach (var duty in Enum.GetValues<PostingDuty>())
        {
            draw.Head(PostingName(duty), 490, y, 28, Ink.Text);
            var offer = campaign.QuotePosting(ship.Id, duty);
            if (offer is { } terms)
            {
                var source = Catalog.Sector(terms.Source).Name;
                var depot = Catalog.Sector(terms.Depot).Name;
                DrawTrimmed($"{source} → {depot} · {terms.Hops} FUEL HOPS · {terms.Seconds}s TERM", 490, y + 49, 598, 13, Ink.Amber);
                Label(duty == PostingDuty.AssayTender ? $"Verified sample pays {terms.SamplePay} cr from the depot treasury." :
                    "This Tern loads before ordinary carriers drawing the same stock.", 490, y + 92);
                Button(new(1101, y + 45, 248, 39), "ACCEPT POSTING", () => Apply(new TakePosting(ship.Id, terms)), true, true);
            }
            else Label(duty == PostingDuty.AssayTender ? "Requires a free crew with a Far-field array and a known trace seam." :
                "Requires an available Tern and a reachable depot short of cells.", 490, y + 49);
            y += 152;
        }
    }

    private static string PostingName(PostingDuty duty) => duty == PostingDuty.AssayTender ? "Assay tender" : "Packet carrier";
}

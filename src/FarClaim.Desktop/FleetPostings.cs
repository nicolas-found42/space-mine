using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool showCrewPostings;

    private void DrawCrewPostings(Ship ship)
    {
        draw.Head($"{ship.Name} / postings", 489, 240, 34, Ink.Text);
        draw.SectionRule(489, 282, 881, "REGIONAL DISPATCH", Ink.Amber);
        Button(new(1079, 260, 270, 38), "BACK TO STANDING ORDER", () => showCrewPostings = false);
        if (ship.Posting is { } posting)
        {
            var offer = posting.Offer;
            var remaining = Math.Max(0, (posting.Until - campaign.State.Tick + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond);
            draw.Card(new(489, 314, 860, 198), Ink.CardTop, Ink.CardBottom, Ink.Border, Ink.Amber, 3);
            draw.BadgeRight(1334, 326, "POSTING ACTIVE", Ink.Amber, true);
            Label($"{PostingName(offer.Duty).ToUpperInvariant()} · {remaining}s LEFT IN TERM", 506, 328, Ink.Amber);
            draw.Head($"{Catalog.Sector(offer.Source).Name} -> {Catalog.Sector(offer.Depot).Name}", 506, 360, 26, Ink.Text);
            draw.SegmentedBar(506, 396, 824, 6, Math.Clamp(1f - remaining / (float)Math.Max(1, offer.Seconds), 0f, 1f), Ink.Amber, Ink.Line, 12);
            DrawTrimmed(ship.Status, 506, 418, 820, 15, ship.Voyage == Voyage.Waiting ? Ink.Amber : Ink.Dim);
            Label($"RETAINED ORDER / {ship.Order.Duty.ToString().ToUpperInvariant()}", 506, 462, Ink.Mint);
            Button(new(490, 545, 354, 42), "CLOSE POSTING AND RESUME", () => Apply(new EndPosting(ship.Id)),
                remaining == 0 && ship.TransitSeconds == 0 && ship.Shipment is null && !posting.SampleAboard);
            return;
        }
        if (ship.LastPosting is { } receipt)
        {
            draw.Card(new(489, 310, 860, 34), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Mint, 3);
            Label($"LAST POSTING / {PostingName(receipt.Duty).ToUpperInvariant()} · {receipt.Outcome.ToString().ToUpperInvariant()}", 504, 319, Ink.Mint);
        }
        var y = 365;
        foreach (var duty in Enum.GetValues<PostingDuty>())
        {
            var offer = campaign.QuotePosting(ship.Id, duty);
            var available = offer is { };
            draw.Card(new(489, y - 8, 876, 132), Ink.CardTop, Ink.CardBottom, available ? Ink.BorderBright : Ink.Border,
                available ? Ink.Amber : Ink.Line, 3);
            draw.Head(PostingName(duty), 506, y, 28, available ? Ink.Text : Ink.Dim);
            if (offer is { } terms)
            {
                var source = Catalog.Sector(terms.Source).Name;
                var depot = Catalog.Sector(terms.Depot).Name;
                draw.BadgeRight(1349, y + 4, $"{terms.Seconds}s TERM", Ink.Mint);
                DrawTrimmed($"{source} → {depot} · {terms.Hops} FUEL HOPS", 506, y + 48, 578, 14, Ink.Amber);
                Label(duty == PostingDuty.AssayTender ? $"Verified sample pays {terms.SamplePay} cr from the depot treasury." :
                    "This Tern loads before ordinary carriers drawing the same stock.", 506, y + 88, Ink.Dim);
                Button(new(1101, y + 45, 248, 39), "ACCEPT POSTING", () => Apply(new TakePosting(ship.Id, terms)), true, true);
            }
            else
            {
                draw.BadgeRight(1349, y + 4, "UNAVAILABLE", Ink.Faint);
                Label(duty == PostingDuty.AssayTender ? "Requires a free crew with a Far-field array and a known trace seam." :
                    "Requires an available Tern and a reachable depot short of cells.", 506, y + 49, Ink.Dim);
            }
            y += 152;
        }
    }

    private static string PostingName(PostingDuty duty) => duty == PostingDuty.AssayTender ? "Assay tender" : "Packet carrier";
}

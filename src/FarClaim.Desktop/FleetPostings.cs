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
            Segments(490, 398, 852, 7, remaining / (float)Math.Max(1, offer.Seconds), Ink.Amber, 24);
            Section($"RETAINED ORDER / {ship.Order.Duty.ToString().ToUpperInvariant()}", 490, 464, Cyan, DutyMarks[(int)ship.Order.Duty]);
            Label(offer.Duty == PostingDuty.AssayTender ? $"VERIFIED ASSAY PAYS {offer.SamplePay:N0} CR" :
                "PRIORITY LOADING FOR FLUX CELLS", 490, 493, Ink.Mint);
            var blocker = remaining > 0 ? $"TERM ENDS IN {remaining}S" :
                ship.TransitSeconds > 0 ? "WAIT FOR LANE ARRIVAL" : ship.Shipment is not null ? "DELIVER THE RESERVED LOT" :
                posting.SampleAboard && !posting.Filed ? "DELIVER THE ASSAY SAMPLE" : null;
            if (blocker is not null) Section(blocker, 490, 514, Ink.Amber, Mark.Lock);
            Control(new(490, 545, 354, 42), "CLOSE POSTING AND RESUME", () => Apply(new EndPosting(ship.Id)),
                blocker is null, style: ControlStyle.Primary, glyph: Mark.Transit, disabledReason: blocker);
            return;
        }
        if (ship.LastPosting is { } receipt)
            Label($"LAST POSTING / {PostingName(receipt.Duty).ToUpperInvariant()} · {receipt.Outcome.ToString().ToUpperInvariant()}", 490, 321, Ink.Mint);
        var y = 365;
        foreach (var duty in Enum.GetValues<PostingDuty>())
        {
            Surface(new(480, y - 15, 892, 139), duty == PostingDuty.AssayTender ? Cyan : Ink.Amber);
            DrawMark(duty == PostingDuty.AssayTender ? Mark.Prospect : Mark.Haul, new(506, y + 16), 12, Ink.Amber);
            draw.Head(PostingName(duty), 530, y, 28, Ink.Text);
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

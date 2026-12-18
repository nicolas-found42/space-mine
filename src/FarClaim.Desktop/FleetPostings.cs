using FarClaim.Core;
using Microsoft.Xna.Framework;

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
            DrawTrimmed(DisplayStatus(ship.Status), 490, 421, 820, 15, ship.Voyage == Voyage.Waiting ? Ink.Amber : Ink.Dim);
            Segments(490, 398, 852, 7, remaining / (float)Math.Max(1, offer.Seconds), Ink.Amber, 24);
            var retained = posting.Retained ?? ship.Order;
            Section($"RETAINED ORDER / {retained.Duty.ToString().ToUpperInvariant()}", 490, 464, Cyan, DutyMarks[(int)retained.Duty]);
            Label(offer.Duty switch
            {
                PostingDuty.AssayTender => $"VERIFIED ASSAY PAYS {offer.SamplePay:N0} CR",
                PostingDuty.Escort => $"ESCORT TERM PAYS {offer.SamplePay:N0} CR · WARD {PostingWardName(offer)}",
                _ => "PRIORITY LOADING FOR FLUX CELLS"
            }, 490, 493, Ink.Mint);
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
        var offers = campaign.PostingChoices(ship.Id);
        Label(offers.Count switch
        {
            0 => "NO POSTING OPEN FOR THIS CREW",
            1 => "ONE POSTING OPEN · NO SECOND OFFER WITHIN REACH",
            _ => "CHOOSE ONE OF TWO POSTINGS"
        }, 490, 300, offers.Count == 0 ? Ink.Dim : Ink.Amber);
        for (var i = 0; i < offers.Count; i++)
        {
            var terms = offers[i];
            Surface(new(480, y - 15, 892, 139), PostingTint(terms.Duty));
            DrawMark(PostingMark(terms.Duty), new(506, y + 16), 12, Ink.Amber);
            draw.Head($"{PostingName(terms.Duty)} · {Catalog.Sector(terms.Depot).Name}", 530, y, 28, Ink.Text);
            var source = Catalog.Sector(terms.Source).Name;
            var depot = Catalog.Sector(terms.Depot).Name;
            DrawTrimmed($"{source} → {depot} · {terms.Hops} FUEL HOPS · {terms.Seconds}s TERM", 490, y + 49, 598, 13, Ink.Amber);
            Label(PostingTerms(terms), 490, y + 92);
            Button(new(1101, y + 45, 248, 39), $"ACCEPT OFFER {i + 1}", () => Apply(new TakePosting(ship.Id, terms)), true, true);
            y += 152;
        }
        if (offers.Count == Campaign.PostingChoiceCount) return;
        Surface(new(480, y - 15, 892, 139), Ink.Dim);
        draw.Head(offers.Count == 0 ? "No posting open" : "No second posting", 530, y, 28, Ink.Dim);
        var line = y + 49;
        foreach (var duty in Enum.GetValues<PostingDuty>())
        {
            DrawTrimmed($"{PostingName(duty).ToUpperInvariant()} · {PostingRequirement(duty)}", 490, line, 860, 12, Ink.Dim);
            line += 22;
        }
    }

    private static string PostingName(PostingDuty duty) => duty switch
    {
        PostingDuty.AssayTender => "Assay tender",
        PostingDuty.Escort => "Escort",
        _ => "Packet carrier"
    };

    private static Color PostingTint(PostingDuty duty) => duty switch
    {
        PostingDuty.AssayTender => Cyan,
        PostingDuty.Escort => Ink.Red,
        _ => Ink.Amber
    };

    private static Mark PostingMark(PostingDuty duty) => duty switch
    {
        PostingDuty.AssayTender => Mark.Prospect,
        PostingDuty.Escort => Mark.Escort,
        _ => Mark.Haul
    };

    private string PostingWardName(PostingOffer offer) =>
        offer.Ward is { } ward ? campaign.Find(ward)?.Name ?? "lost" : "none";

    private string PostingTerms(PostingOffer terms) => terms.Duty switch
    {
        PostingDuty.AssayTender => $"Verified sample pays {terms.SamplePay} cr from the depot treasury.",
        PostingDuty.Escort => $"Shield {PostingWardName(terms)} on its haul; the depot pays {terms.SamplePay} cr for a full term.",
        _ => "This Tern loads before ordinary carriers drawing the same stock."
    };

    private static string PostingRequirement(PostingDuty duty) => duty switch
    {
        PostingDuty.AssayTender => "Requires a free crew with a Far-field array and a known trace seam.",
        PostingDuty.Escort => "Requires a free armed crew and an unescorted hauler bound for a funded relay depot.",
        _ => "Requires an available Tern and a reachable depot short of cells."
    };
}

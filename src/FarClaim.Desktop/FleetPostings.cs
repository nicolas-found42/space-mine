using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool showCrewPostings;

    private void DrawCrewPostings(Ship ship)
    {
        draw.Head($"{ship.Name} postings", 489, 236, 36, Ink.Text);
        Button(new(1129, 240, 240, 36), "BACK TO STANDING ORDER", () => showCrewPostings = false);
        if (ship.Posting is { } posting)
        {
            var offer = posting.Offer;
            var remaining = Math.Max(0, (posting.Until - campaign.State.Tick + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond);
            Section($"{PostingName(offer.Duty)} · {campaign.Spec(offer.Source).Name} → {campaign.Spec(offer.Depot).Name}", 489, 306, Ink.Text);
            draw.Right($"{remaining}s left in term", 1369, 307, 15, Ink.Dim);
            DrawTrimmed(DisplayStatus(ship.Status), 489, 350, 880, 15, ship.Voyage == Voyage.Waiting ? Ink.Amber : Ink.Dim);
            Meter(489, 337, 880, 4, remaining / (float)Math.Max(1, offer.Seconds), Ink.Amber);
            var retained = posting.Retained ?? ship.Order;
            Label($"Resumes {retained.Duty.ToString().ToLowerInvariant()} afterwards.", 489, 396);
            Label(offer.Duty switch
            {
                PostingDuty.AssayTender => $"VERIFIED ASSAY PAYS {offer.SamplePay:N0} CR",
                PostingDuty.Escort => $"ESCORT TERM PAYS {offer.SamplePay:N0} CR · WARD {PostingWardName(offer)}",
                _ => "PRIORITY LOADING FOR FLUX CELLS"
            }, 489, 420);
            var blocker = remaining > 0 ? $"TERM ENDS IN {remaining}S" :
                ship.TransitSeconds > 0 ? "WAIT FOR LANE ARRIVAL" : ship.Shipment is not null ? "DELIVER THE RESERVED LOT" :
                posting.SampleAboard && !posting.Filed ? "DELIVER THE ASSAY SAMPLE" : null;
            if (blocker is not null) Label(blocker, 859, 465);
            Control(new(489, 454, 354, 42), "CLOSE POSTING AND RESUME", () => Apply(new EndPosting(ship.Id)),
                blocker is null, style: ControlStyle.Primary, disabledReason: blocker);
            return;
        }
        if (ship.LastPosting is { } receipt)
            Label($"LAST POSTING / {PostingName(receipt.Duty).ToUpperInvariant()} · {receipt.Outcome.ToString().ToUpperInvariant()}", 489, 308);
        var y = 360;
        var offers = campaign.PostingChoices(ship.Id);
        Label(offers.Count switch
        {
            0 => "NO POSTING OPEN FOR THIS CREW",
            1 => "ONE POSTING OPEN · NO SECOND OFFER WITHIN REACH",
            _ => "CHOOSE ONE OF TWO POSTINGS"
        }, 489, 284);
        for (var i = 0; i < offers.Count; i++)
        {
            var terms = offers[i];
            draw.Rect(489, y - 16, 880, 1, Ink.Line);
            draw.Head($"{PostingName(terms.Duty)} · {campaign.Spec(terms.Depot).Name}", 489, y, 24, Ink.Text);
            var source = campaign.Spec(terms.Source).Name;
            var depot = campaign.Spec(terms.Depot).Name;
            DrawTrimmed($"{source} → {depot} · {terms.Hops} FUEL HOPS · {terms.Seconds}s TERM", 489, y + 36, 598, 15, Ink.Dim);
            Label(PostingTerms(terms), 489, y + 60, Ink.Text);
            Button(new(1129, y + 22, 240, 40), $"ACCEPT OFFER {i + 1}", () => Apply(new TakePosting(ship.Id, terms)));
            y += 116;
        }
        if (offers.Count == Campaign.PostingChoiceCount) return;
        draw.Rect(489, y - 16, 880, 1, Ink.Line);
        draw.Head(offers.Count == 0 ? "No posting open" : "No second posting", 489, y, 24, Ink.Text);
        var line = y + 36;
        foreach (var duty in Enum.GetValues<PostingDuty>())
        {
            DrawTrimmed($"{PostingName(duty).ToUpperInvariant()} · {PostingRequirement(duty)}", 489, line, 880, 15, Ink.Dim);
            line += 24;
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

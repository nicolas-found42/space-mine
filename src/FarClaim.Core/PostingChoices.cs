namespace FarClaim.Core;

// Research note 09: offer a crew a choice of two postings instead of one
// fixed quote per duty. The first offer is the best open posting of any duty
// the crew can serve; the second prefers another duty, then another depot,
// so the two cards are a real choice of where the ship spends its time.
public sealed partial class Campaign
{
    public const int PostingChoiceCount = 2;

    public IReadOnlyList<PostingOffer> PostingChoices(ShipId id)
    {
        var ranked = new List<(PostingOffer Offer, int Priority, int Order)>();
        foreach (var duty in Enum.GetValues<PostingDuty>())
            foreach (var (offer, priority) in PostingCandidates(id, duty))
                ranked.Add((offer, priority, ranked.Count));
        if (ranked.Count == 0) return [];
        // Highest priority first; the fixed enumeration order breaks ties.
        ranked.Sort((left, right) => left.Priority != right.Priority
            ? right.Priority.CompareTo(left.Priority)
            : left.Order.CompareTo(right.Order));
        var first = ranked[0].Offer;
        var second = ranked.Skip(1).Select(item => item.Offer)
            .OrderBy(offer => offer.Duty == first.Duty ? 1 : 0)
            .ThenBy(offer => offer.Depot == first.Depot ? 1 : 0)
            .Cast<PostingOffer?>()
            .FirstOrDefault();
        return second is { } other ? [first, other] : [first];
    }
}

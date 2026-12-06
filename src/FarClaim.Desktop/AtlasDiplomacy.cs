using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private const int RoutesPerReviewPage = 4;
    private sealed record PostureDraft(SectorId Market, Banner Banner, Relation Target, Material Commodity,
        PostureReview Review, long RefreshedAt, int Page = 0);
    private PostureDraft? postureDraft;

    private void OpenPostureReview(SectorId market, Banner banner, Relation target)
    {
        var review = campaign.ReviewPosture(banner, target, market, commodity);
        postureDraft = new(market, banner, target, commodity, review, campaign.State.Tick);
    }

    private void DrawPostureReview(PostureDraft draft)
    {
        if (campaign.State.Tick >= draft.RefreshedAt + Campaign.TicksPerSecond)
        {
            var current = campaign.ReviewPosture(draft.Banner, draft.Target, draft.Market, draft.Commodity);
            draft = draft with { Review = current, RefreshedAt = campaign.State.Tick };
            postureDraft = draft;
        }
        var review = draft.Review;
        var terms = review.Terms;
        var closing = draft.Target == Relation.War;
        draw.Head(draft.Target switch { Relation.War => "Declare war", Relation.Trade => "Open trade", _ => "Call a truce" },
            1035, 245, 34, Ink.Text);
        Label(Catalog.Faction(draft.Banner).Name, 1036, 297);
        Label($"ENVOY FEE {terms.Fee:N0} CR", 1036, 329, closing ? Ink.Red : Ink.Amber);
        if (terms.Rebate > 0) draw.Right($"REBATE {terms.Rebate:N0} CR", 1383, 330, 13, Ink.Mint);
        if (terms.Blocker is { } blocker) DrawTrimmed(blocker, 1036, 355, 346, 13, Ink.Amber);
        draw.Rect(1035, 384, 349, 1, Ink.Line);

        if (closing)
            Label("PORTS CLOSED TO FREEHOLD", 1036, 399, Ink.Red);
        else if (review.ProposedMarket.Ask > 0)
        {
            Label($"{ShortMaterial(draft.Commodity)}  BID / ASK", 1036, 399, Ink.Amber);
            var before = review.CurrentMarket;
            var after = review.ProposedMarket;
            var previous = campaign.Between(Banner.Freehold, draft.Banner) == Relation.War ? "CLOSED" : $"{before.Bid}/{before.Ask}";
            draw.Right($"{previous} → {after.Bid}/{after.Ask}", 1383, 400, 13, Ink.Text);
        }
        if (draft.Target == Relation.Trade) Label($"{review.ContinuingRoutes} ROUTES RETAIN ACCESS", 1036, 425);
        Label($"{review.Routes.Count} STANDING ORDERS CHANGE", 1036, 452, Ink.Amber);

        var lastPage = Math.Max(0, (review.Routes.Count - 1) / RoutesPerReviewPage);
        var page = Math.Min(lastPage, draft.Page);
        if (page > 0) Button(new(1276, 444, 45, 28), "‹", () => postureDraft = draft with { Page = page - 1 });
        if (page < lastPage) Button(new(1339, 444, 45, 28), "›", () => postureDraft = draft with { Page = page + 1 });
        var offset = page * RoutesPerReviewPage;
        for (var i = 0; i < RoutesPerReviewPage && offset + i < review.Routes.Count; i++)
        {
            var impact = review.Routes[offset + i];
            var y = 480 + i * 45;
            var reason = impact.ReleasesBooking ? "BOOKING RELEASES · CARGO STAYS ABOARD" :
                impact.LosesPort ? "PORT ACCESS LOST" :
                impact.After.Condition == RouteCondition.WaitingForLane ? "SAFE ROUTE BLOCKED" :
                impact.Before.NextHops != impact.After.NextHops ? $"NEXT LEG {impact.Before.NextHops} → {impact.After.NextHops} HOPS" :
                $"CORRIDOR {impact.Before.Transfer.Length} → {impact.After.Transfer.Length} HOPS";
            var ship = campaign.Find(impact.Ship);
            if (ship is null) continue;
            DrawTrimmed(ship.Name, 1036, y, impact.After.CommittedHop is null ? 344 : 246, 14, Ink.Text);
            if (impact.After.CommittedHop is { } hop)
                draw.Right($"LOCKED {Catalog.Sector(hop).Mark}", 1383, y + 1, 11, Ink.Dim);
            DrawTrimmed(reason, 1036, y + 19, 344, 12, closing ? Ink.Amber : Ink.Dim);
        }

        Button(new(1035, 709, 164, 42), "CANCEL", () => postureDraft = null);
        Button(new(1210, 709, 174, 42), closing ? "CONFIRM WAR" : "AUTHORIZE", () =>
        {
            if (Apply(new SetRelation(draft.Banner, draft.Target, terms.Fee)).Ok) postureDraft = null;
            else OpenPostureReview(draft.Market, draft.Banner, draft.Target);
        }, terms.Blocker is null, !closing);
    }
}

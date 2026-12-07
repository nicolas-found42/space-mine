using FarClaim.Core;
using Microsoft.Xna.Framework;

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
        if (stackedAtlas && !atlasDossier) SetAtlasDossier(true);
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
        var other = Procedural.Banners[(int)draft.Banner];
        Glyph(draft.Banner, new(1371, 267), 13, other);
        draw.Text(Catalog.Faction(draft.Banner).Name.ToUpperInvariant(), 1036, 289, 15, other);
        Glyph(Banner.Freehold, new(1046, 326), 8, Ink.Amber);
        DrawTrimmed($"FREEHOLD  {campaign.Between(Banner.Freehold, draft.Banner)} → {draft.Target}".ToUpperInvariant(),
            1064, 317, 318, 14, closing ? Ink.Red : Ink.Text);
        Label($"ENVOY FEE {terms.Fee:N0} CR", 1036, 344, closing ? Ink.Red : Ink.Amber);
        if (terms.Rebate > 0) draw.Right($"REBATE {terms.Rebate:N0} CR", 1383, 345, 13, Ink.Mint);
        if (terms.Blocker is { } blocker) DrawTrimmed(blocker, 1036, 368, 346, 13, Ink.Amber);
        draw.Rect(1035, 384, 349, 1, Ink.Line);

        if (closing)
            Label("PORTS CLOSED TO FREEHOLD", 1036, 399, Ink.Red);
        else if (review.ProposedMarket.Ask > 0)
        {
            Section($"{ShortMaterial(draft.Commodity)} BID / ASK", 1036, 394,
                Procedural.Materials[(int)draft.Commodity], CommodityMarks[(int)draft.Commodity]);
            var before = review.CurrentMarket;
            var after = review.ProposedMarket;
            var previous = campaign.Between(Banner.Freehold, draft.Banner) == Relation.War ? "CLOSED" : $"{before.Bid}/{before.Ask}";
            draw.Right($"{previous} → {after.Bid}/{after.Ask}", 1383, 395, 13, Ink.Text);
            var scale = Math.Max(1, Math.Max(before.Ask, after.Ask));
            var openNow = campaign.Between(Banner.Freehold, draft.Banner) != Relation.War;
            Segments(1036, 416, 168, 5, openNow ? before.Ask / (float)scale : 0, Ink.Faint, 10);
            Segments(1216, 416, 168, 5, after.Ask / (float)scale, Ink.Mint, 10);
        }
        else if (draft.Target == Relation.Trade && campaign.At(draft.Market).Port is { } tradePort &&
                 !tradePort.Has(Facility.Exchange))
            Label("NO EXCHANGE AT THIS PORT", 1036, 399, Ink.Amber);
        if (draft.Target == Relation.Trade) Label($"{review.ContinuingRoutes} ROUTES RETAIN ACCESS", 1036, 425);
        if (closing)
        {
            var staged = campaign.State.Ships.Count(ship => ship.Banner == Banner.Freehold && campaign.AssaultAwaitingWar(ship) == draft.Banner);
            if (staged > 0) Label($"STAGED ASSAULTS CLEARED TO ENGAGE · {staged}", 1036, 425, Ink.Red);
        }
        Label($"{review.Routes.Count} STANDING ROUTE CHANGES", 1036, 452, Ink.Amber);

        var lastPage = Math.Max(0, (review.Routes.Count - 1) / RoutesPerReviewPage);
        var page = Math.Min(lastPage, draft.Page);
        if (page > 0) Button(new(1276, 444, 45, 28), "‹", () => postureDraft = draft with { Page = page - 1 });
        if (page < lastPage) Button(new(1339, 444, 45, 28), "›", () => postureDraft = draft with { Page = page + 1 });
        var offset = page * RoutesPerReviewPage;
        if (review.Routes.Count == 0)
        {
            var relationTint = closing ? Ink.Red : Ink.Mint;
            Surface(new(1035, 479, 349, 183), relationTint, grid: true);
            Glyph(Banner.Freehold, new(1093, 555), 26, Ink.Amber);
            Glyph(draft.Banner, new(1327, 555), 26, other);
            draw.Dash(new(1135, 555), new(1284, 555), relationTint, 13, 2);
            draw.Center("NO STANDING ROUTES AFFECTED", new(1209, 614), 13, Ink.Dim);
        }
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
            draw.Sprite(art.Ship(ship.Banner, ship.Hull), new(1051, y + 15), 25, 25, 0, Color.White);
            DrawTrimmed(ship.Name, 1070, y, impact.After.CommittedHop is null ? 310 : 212, 14, Ink.Text);
            if (impact.After.CommittedHop is { } hop)
                draw.Right($"LOCKED {Catalog.Sector(hop).Mark}", 1383, y + 1, 11, Ink.Dim);
            DrawTrimmed(reason, 1070, y + 19, 310, 12, closing ? Ink.Amber : Ink.Dim);
        }

        if (draft.Target == Relation.Trade)
            DrawTrimmed($"{Catalog.Faction(draft.Banner).Name.ToUpperInvariant()} RETAINS ITS PORTS", 1036, 675, 346, 13, Ink.Dim);
        if (closing)
        {
            var berthReleases = WarReleasesCurrentBerth(draft.Banner);
            if (berthReleases)
                DrawTrimmed("CONFIRMING WAR RELEASES YOUR BERTH", 1036, 668, 346, 13, Ink.Red);
            if (ProspectingClosure(draft.Banner) is { } closure)
                DrawTrimmed(closure, 1036, berthReleases ? 687 : 679, 346, 12, Ink.Amber);
        }
        Control(new(1035, 709, 132, 42), "CANCEL", () => postureDraft = null, shortcut: "ESC");
        Control(new(1176, 709, 208, 42), closing ? "CONFIRM WAR" : "AUTHORIZE", () =>
        {
            var berthReleases = closing && WarReleasesCurrentBerth(draft.Banner);
            if (Apply(new SetRelation(draft.Banner, draft.Target, terms.Fee)).Ok)
            {
                postureDraft = null;
                if (berthReleases && !campaign.Flagship.Docked) Toast("War confirmed · berth released.", true);
            }
            else OpenPostureReview(draft.Market, draft.Banner, draft.Target);
        }, terms.Blocker is null, style: closing ? ControlStyle.Hazard : ControlStyle.Primary,
            glyph: closing ? Mark.Warning : Mark.Diplomacy, primaryFocus: true);
    }

    private bool WarReleasesCurrentBerth(Banner owner) => campaign.Flagship.Docked && campaign.Local.Port?.Owner == owner;

    private string? ProspectingClosure(Banner owner)
    {
        string? single = null;
        var count = 0;
        foreach (var ship in campaign.State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == campaign.Flagship.Id ||
                ship.Order is not { Duty: Duty.Mine, ProspectNearby: true } || ship.Crew < ship.RequiredCrew ||
                ship.Withdrawal is not null || ship.Posting is not null || ship.ProspectingSector is not { } site ||
                site == ship.Order.Source) continue;
            var belt = campaign.At(site);
            if (belt.Port?.Owner != owner && belt.Controller != owner) continue;
            if (count++ == 0) single = $"{ship.Name.ToUpperInvariant()} LOSES {Catalog.Sector(site).Name.ToUpperInvariant()} BELT ACCESS";
        }
        return count > 1 ? $"{count} PROSPECTING SHIPS LOSE BELT ACCESS" : single;
    }
}

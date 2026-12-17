using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private const int RoutesPerReviewPage = 4;
    private sealed record PostureDraft(SectorId Market, Banner Banner, Relation Target, Material Commodity,
        PostureReview Review, long RefreshedAt, int Page = 0);
    private readonly record struct BeltClosure(string CrewAndBelt, string Warning);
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
        var berthReleases = closing && WarReleasesCurrentBerth(draft.Banner);
        var beltClosure = closing ? ProspectingClosure(draft.Banner) : null;
        Ship? stagedShip = null;
        var stagedCount = 0;
        if (closing)
            foreach (var ship in campaign.State.Ships)
            {
                if (ship.Banner != Banner.Freehold || campaign.AssaultAwaitingWar(ship) != draft.Banner) continue;
                stagedCount++;
                if (stagedShip is null || stagedShip.Sector != draft.Market && ship.Sector == draft.Market)
                    stagedShip = ship;
            }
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
        if (stagedCount > 0) Label($"STAGED ASSAULTS CLEARED TO ENGAGE · {stagedCount}", 1036, 425, Ink.Red);
        Label($"{review.Routes.Count} ASSIGNED CARGO ROUTE CHANGES", 1036, 452, Ink.Amber);

        var lastPage = Math.Max(0, (review.Routes.Count - 1) / RoutesPerReviewPage);
        var page = Math.Min(lastPage, draft.Page);
        if (page > 0) Button(new(1276, 444, 45, 28), "‹", () => postureDraft = draft with { Page = page - 1 });
        if (page < lastPage) Button(new(1339, 444, 45, 28), "›", () => postureDraft = draft with { Page = page + 1 });
        var offset = page * RoutesPerReviewPage;
        var showOperations = review.Routes.Count == 0 && (stagedShip is not null || berthReleases || beltClosure is not null);
        if (showOperations)
            DrawWarOperations(stagedShip, berthReleases, beltClosure);
        else if (review.Routes.Count == 0)
        {
            var relationTint = closing ? Ink.Red : Ink.Mint;
            Surface(new(1035, 479, 349, 183), relationTint, grid: true);
            Glyph(Banner.Freehold, new(1093, 555), 26, Ink.Amber);
            Glyph(draft.Banner, new(1327, 555), 26, other);
            draw.Dash(new(1135, 555), new(1284, 555), relationTint, 13, 2);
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
        if (closing && !showOperations)
        {
            if (berthReleases)
                DrawTrimmed("CONFIRMING WAR RELEASES YOUR BERTH", 1036, 668, 346, 13, Ink.Red);
            if (beltClosure is { } closedBelt)
                DrawTrimmed(closedBelt.Warning, 1036, berthReleases ? 687 : 679, 346, 12, Ink.Amber);
        }
        Control(new(1035, 709, 86, 42), "CANCEL", () => postureDraft = null, shortcut: "ESC");
        DrawCeasefireControl(new(1125, 709, 132, 42), draft.Banner, compact: true);
        Control(new(1261, 709, 123, 42), closing ? "CONFIRM WAR" : "AUTHORIZE", () =>
        {
            var releaseOnConfirm = closing && WarReleasesCurrentBerth(draft.Banner);
            if (Apply(new SetRelation(draft.Banner, draft.Target, terms.Fee)).Ok)
            {
                postureDraft = null;
                if (releaseOnConfirm && !campaign.Flagship.Docked) Toast("War confirmed · berth released.", true);
            }
            else OpenPostureReview(draft.Market, draft.Banner, draft.Target);
        }, terms.Blocker is null, style: closing ? ControlStyle.Hazard : ControlStyle.Primary,
            glyph: closing ? Mark.Warning : Mark.Diplomacy, primaryFocus: true);
    }

    private CeasefireTerms DrawCeasefireControl(Rectangle box, Banner banner, bool compact = false)
    {
        var terms = campaign.QuoteCeasefire(banner);
        var label = "BORDER CEASEFIRE (60S)";
        var visible = terms.Blocker is null
            ? (compact ? $"CEASEFIRE · {terms.Fee} CR" : $"BORDER CEASEFIRE (60S) · {terms.Fee} CR")
            : terms.CooldownSeconds > 0 ? $"CEASEFIRE · {terms.CooldownSeconds}S" : "CEASEFIRE LOCKED";
        Control(box, label, () =>
        {
            if (Apply(new Ceasefire(banner, terms.Fee)).Ok) postureDraft = null;
        }, terms.Blocker is null, style: ControlStyle.Secondary, glyph: Mark.Diplomacy, visible: visible,
            disabledReason: terms.Blocker);
        return terms;
    }

    private void DrawInspectorCeasefire(Banner banner)
    {
        var terms = campaign.QuoteCeasefire(banner);
        var visible = terms.Blocker is null
            ? $"BORDER CEASEFIRE (60S) · {terms.Fee} CR"
            : terms.CooldownSeconds > 0 ? $"CEASEFIRE · {terms.CooldownSeconds}S" : "CEASEFIRE · NOT AT WAR";
        Control(new(1035, 817, 349, 24), "BORDER CEASEFIRE (60S)", () =>
            {
                if (Apply(new Ceasefire(banner, terms.Fee)).Ok) postureDraft = null;
            }, terms.Blocker is null, style: ControlStyle.Secondary, glyph: Mark.Diplomacy, visible: visible,
            disabledReason: terms.Blocker);
    }

    private void DrawWarOperations(Ship? stagedShip, bool berthReleases, BeltClosure? beltClosure)
    {
        var count = (stagedShip is null ? 0 : 1) + (berthReleases ? 1 : 0) + (beltClosure is null ? 0 : 1);
        var panel = new Rectangle(1035, 479, 349, 40 + count * 56);
        Surface(panel, Ink.Red, grid: true);
        Section("EFFECTS ON CONFIRMATION", 1047, 492, Ink.Red, Mark.Warning);
        var y = 519;
        if (stagedShip is not null)
        {
            DrawWarOperationRow(y, $"ENGAGES AT {Catalog.Sector(stagedShip.Sector).Name.ToUpperInvariant()}",
                stagedShip.Name, Ink.Red, Mark.Assault);
            y += 56;
        }
        if (berthReleases)
        {
            DrawWarOperationRow(y, "CONFIRMING WAR RELEASES YOUR BERTH", Catalog.Sector(campaign.Flagship.Sector).Name,
                Ink.Red, Mark.Station);
            y += 56;
        }
        if (beltClosure is { } closedBelt)
            DrawWarOperationRow(y, "BELT ACCESS CLOSES", closedBelt.CrewAndBelt, Ink.Amber, Mark.Mine);
    }

    private void DrawWarOperationRow(int y, string label, string detail, Color tone, Mark mark)
    {
        var row = new Rectangle(1046, y, 327, 47);
        CutFill(row, 5, Ink.Mix(Instrument, tone, .11f));
        DrawMark(mark, new(row.X + 16, row.Center.Y), 8, tone);
        DrawTrimmed(label, row.X + 34, row.Y + 6, row.Width - 45, 13, tone);
        DrawTrimmed(detail, row.X + 34, row.Y + 25, row.Width - 45, 13, Ink.Text);
    }

    private bool WarReleasesCurrentBerth(Banner owner) => campaign.Flagship.Docked && campaign.Local.Port?.Owner == owner;

    private BeltClosure? ProspectingClosure(Banner owner)
    {
        Ship? firstCrew = null;
        var firstSite = default(SectorId);
        var count = 0;
        foreach (var ship in campaign.State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == campaign.Flagship.Id ||
                ship.Order is not { Duty: Duty.Mine, ProspectNearby: true } || ship.Crew < ship.RequiredCrew ||
                ship.Withdrawal is not null || ship.Posting is not null || ship.ProspectingSector is not { } site ||
                site == ship.Order.Source) continue;
            var belt = campaign.At(site);
            if (belt.Port?.Owner != owner && belt.Controller != owner) continue;
            if (count++ == 0)
            {
                firstCrew = ship;
                firstSite = site;
            }
        }
        if (count > 1) return new($"{count} prospecting ships", $"{count} PROSPECTING SHIPS LOSE BELT ACCESS");
        if (firstCrew is null) return null;
        var name = Catalog.Sector(firstSite).Name;
        return new($"{firstCrew.Name} · {name}", $"{firstCrew.Name.ToUpperInvariant()} LOSES {name.ToUpperInvariant()} BELT ACCESS");
    }
}

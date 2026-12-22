using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private const int RoutesPerReviewPage = 4;
    private sealed record PostureDraft(SectorId Market, Banner Banner, Relation Target, Material Commodity,
        PostureReview Review, long RefreshedAt, int Page = 0, bool Embassy = false, bool Operations = false, bool Warrant = false, bool ViaEnvoy = false);
    private readonly record struct BeltClosure(string CrewAndBelt, string Warning);
    private PostureDraft? postureDraft;

    private Banner? TradePartner()
    {
        if (campaign.State.RatificationPath != RatificationPath.SevenClaim) return null;
        foreach (var pair in campaign.State.Diplomacy)
            if (pair.A == Banner.Freehold && pair.Status == Relation.Neutral)
                return pair.B;
        return null;
    }

    // A fleet may still negotiate even when its last exchange has fallen.
    private void ReviewTrade(Banner partner)
    {
        var market = campaign.State.Sectors.FirstOrDefault(s => s.Port?.Owner == partner && campaign.Charted(s.Id));
        Navigate(Deck.Atlas);
        ChooseAtlasLayer(ChartLayer.Claims);
        SelectChartSector(market?.Id ?? campaign.Flagship.Sector);
        OpenPostureReview(selectedSector, partner, Relation.Trade, viaEnvoy: market == null);
    }

    private void OpenPostureReview(SectorId market, Banner banner, Relation target, bool viaEnvoy = false)
    {
        var review = campaign.ReviewPosture(banner, target, market, commodity);
        postureDraft = new(market, banner, target, commodity, review, campaign.State.Tick, ViaEnvoy: viaEnvoy);
        if (stackedAtlas && !atlasDossier) SetAtlasDossier(true);
    }

    private void OpenEmbassy(SectorId market, Banner banner)
    {
        OpenPostureReview(market, banner, campaign.Between(Banner.Freehold, banner));
        postureDraft = postureDraft! with { Embassy = true };
    }

    private void DrawPostureReview(PostureDraft draft)
    {
        if (draft.Warrant)
        {
            DrawClaimWarrant(draft);
            return;
        }
        if (draft.Embassy)
        {
            if (draft.Operations) DrawBorderOperations(draft);
            else DrawEmbassy(draft);
            return;
        }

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
        var was = campaign.Between(Banner.Freehold, draft.Banner);
        draw.Head(draft.Target switch { Relation.War => "Declare war", Relation.Trade => "Open trade", _ => "Call a truce" },
            1035, 238, 32, Ink.Text);
        DrawBannerName(draft.Banner, 1036, 283);
        InspectorFact(320, "Relations", $"{was} → {draft.Target}", closing ? Ink.Red : Ink.Text);
        InspectorFact(344, "Envoy fee", $"{terms.Fee:N0} CR", Ink.Text);
        if (terms.Rebate > 0) InspectorFact(368, "Rebate", $"{terms.Rebate:N0} CR", Ink.Mint);
        else if (terms.Blocker is { } blocker) DrawTrimmed(blocker, 1036, 368, 346, 14, Ink.Amber);
        draw.Rect(1035, 396, 349, 1, Ink.Line);

        if (closing) DrawTrimmed($"{Catalog.Faction(draft.Banner).ShortName} ports close to Freehold.", 1036, 408, 346, 15, Ink.Red);
        else if (review.ProposedMarket.Ask > 0 && atlasBoard.Telemetry.IsLive(draft.Market))
        {
            var before = review.CurrentMarket;
            var after = review.ProposedMarket;
            var previous = was == Relation.War ? "CLOSED" : $"{before.Bid}/{before.Ask}";
            InspectorFact(408, $"{ShortMaterial(draft.Commodity)} bid / ask", $"{previous} → {after.Bid}/{after.Ask}", Ink.Text);
        }
        else if (draft.Target == Relation.Trade)
            Label(campaign.At(draft.Market).Port is { } tradePort && !tradePort.Has(Facility.Exchange)
                ? "NO EXCHANGE AT THIS PORT" : "PRICE IMPACT AWAITS A LIVE QUOTE", 1036, 408);
        if (draft.Target == Relation.Trade) InspectorFact(432, "Routes that keep access", $"{review.ContinuingRoutes}", Ink.Text);
        if (stagedCount > 0) InspectorFact(432, "Staged assaults cleared", $"{stagedCount}", Ink.Red);
        InspectorFact(456, "Cargo routes changed", $"{review.Routes.Count}", review.Routes.Count > 0 ? Ink.Amber : Ink.Text);

        var lastPage = Math.Max(0, (review.Routes.Count - 1) / RoutesPerReviewPage);
        var page = Math.Min(lastPage, draft.Page);
        if (page > 0) Button(new(1276, 662, 48, 30), "‹", () => postureDraft = draft with { Page = page - 1 });
        if (page < lastPage) Button(new(1336, 662, 48, 30), "›", () => postureDraft = draft with { Page = page + 1 });
        var offset = page * RoutesPerReviewPage;
        var showOperations = review.Routes.Count == 0 && (stagedShip is not null || berthReleases || beltClosure is not null);
        if (showOperations)
            DrawWarOperations(stagedShip, berthReleases, beltClosure);
        for (var i = 0; i < RoutesPerReviewPage && offset + i < review.Routes.Count; i++)
        {
            var impact = review.Routes[offset + i];
            var y = 488 + i * 44;
            var reason = impact.ReleasesBooking ? "BOOKING RELEASES · CARGO STAYS ABOARD" :
                impact.LosesPort ? "PORT ACCESS LOST" :
                impact.After.Condition == RouteCondition.WaitingForLane ? "SAFE ROUTE BLOCKED" :
                impact.Before.NextHops != impact.After.NextHops ? $"NEXT LEG {impact.Before.NextHops} → {impact.After.NextHops} HOPS" :
                $"CORRIDOR {impact.Before.Transfer.Length} → {impact.After.Transfer.Length} HOPS";
            var ship = campaign.Find(impact.Ship);
            if (ship is null) continue;
            draw.Sprite(art.Model(ship), new(1051, y + 15), 25, 25, 0, Color.White);
            DrawTrimmed(ship.Name, 1074, y, impact.After.CommittedHop is null ? 310 : 200, 15, Ink.Text);
            if (impact.After.CommittedHop is { } hop)
                draw.Right($"Locked to {campaign.Spec(hop).Mark}", 1383, y + 1, 13, Ink.Dim);
            DrawTrimmed(reason, 1074, y + 19, 310, 13, closing ? Ink.Amber : Ink.Dim);
        }

        if (draft.Target == Relation.Trade)
            DrawTrimmed($"{campaign.HouseName(draft.Banner)} keeps its ports.", 1036, 672, 230, 14, Ink.Dim);
        if (closing && !showOperations)
        {
            if (berthReleases)
                DrawTrimmed("CONFIRMING WAR RELEASES YOUR BERTH", 1036, 664, page < lastPage || page > 0 ? 230 : 346, 14, Ink.Red);
            if (beltClosure is { } closedBelt)
                DrawTrimmed(closedBelt.Warning, 1036, berthReleases ? 684 : 672, page < lastPage || page > 0 ? 230 : 346, 14, Ink.Amber);
        }
        Control(new(1035, 709, 168, 42), "CANCEL", () => postureDraft = null, shortcut: "ESC");
        if (was == Relation.War) DrawCeasefireControl(new(1035, 761, 349, 38), draft.Banner);
        Control(new(1213, 709, 171, 42), closing ? "CONFIRM WAR" : "AUTHORIZE", () =>
        {
            var releaseOnConfirm = closing && WarReleasesCurrentBerth(draft.Banner);
            if (Apply(new SetRelation(draft.Banner, draft.Target, terms.Fee)).Ok)
            {
                postureDraft = null;
                if (releaseOnConfirm && !campaign.Flagship.Docked) Toast("War confirmed · berth released.", true);
            }
            else OpenPostureReview(draft.Market, draft.Banner, draft.Target, draft.ViaEnvoy);
        }, terms.Blocker is null, style: closing ? ControlStyle.Hazard : ControlStyle.Primary,
            primaryFocus: true, disabledReason: terms.Blocker);
    }

    private void DrawBannerName(Banner banner, int x, int y)
    {
        var tint = AtlasBoard.BannerColor(banner);
        Glyph(banner, new(x + 8, y + 10), 8, tint);
        DrawTrimmed(campaign.HouseName(banner), x + 24, y, 230, 16, tint);
    }

    // One label and one value per line across the atlas inspector.
    private void InspectorFact(int y, string label, string value, Color tone)
    {
        draw.Text(label, 1036, y, 15, Ink.Dim);
        draw.Right(Trim(value, (int)(336 - draw.Body.Measure(label, 15)), 15), 1383, y, 15, tone);
    }

    private CeasefireTerms DrawCeasefireControl(Rectangle box, Banner banner)
    {
        var terms = campaign.QuoteCeasefire(banner);
        var label = "BORDER CEASEFIRE (60S)";
        var visible = terms.Blocker is null
            ? $"60s ceasefire · {terms.Fee} CR"
            : terms.CooldownSeconds > 0 ? $"CEASEFIRE · {terms.CooldownSeconds}S" : "60s ceasefire";
        Control(box, label, () =>
        {
            if (Apply(new Ceasefire(banner, terms.Fee)).Ok) postureDraft = null;
        }, terms.Blocker is null, style: ControlStyle.Secondary, glyph: Mark.Diplomacy, visible: visible,
            disabledReason: terms.Blocker);
        return terms;
    }

    private void DrawInspectorEmbassy(Banner banner)
    {
        var dossier = campaign.RivalIntelligence(banner);
        Control(new(1035, 817, 349, 24), "OPEN EMBASSY", () => OpenEmbassy(selectedSector, banner),
            style: ControlStyle.Secondary, glyph: Mark.Diplomacy,
            visible: dossier.WarWarningSeconds is { } warning ? $"BORDER ULTIMATUM · {warning}S" : "EMBASSY · TREATIES AND INTEL");
    }

    private void DrawEmbassy(PostureDraft draft)
    {
        var dossier = campaign.RivalIntelligence(draft.Banner);
        var relation = campaign.Between(Banner.Freehold, draft.Banner);
        var color = AtlasBoard.BannerColor(draft.Banner);
        var risk = campaign.AssessLaneRaid(draft.Market);
        var influence = campaign.GetCommercialInfluence(draft.Market);
        draw.Head("Embassy", 1035, 238, 32, Ink.Text);
        var standing = campaign.StandingWith(draft.Banner);
        DrawBannerName(draft.Banner, 1036, 283);
        draw.Right(relation.ToString(), 1383, 284, 15, relation == Relation.War ? Ink.Red : Ink.Dim);
        InspectorFact(318, "Standing", standing <= Campaign.StandingEmbargo ? $"{standing} · EMBARGO" : $"{standing:+0;-0;0}",
            standing <= Campaign.StandingEmbargo ? Ink.Red : standing > 0 ? Ink.Mint : standing < 0 ? Ink.Amber : Ink.Text);
        var terms = campaign.QuoteStanding(draft.Banner);
        InspectorFact(340, "Supplier preference", $"{terms.SupplierPreferencePercent:+0;-0;0}%", Ink.Text);
        InspectorFact(362, "Bond · transit discount", $"{terms.CollateralPerUnit} cr/t · {terms.TransitDiscountPercent:+0;-0;0}%", Ink.Text);
        InspectorFact(384, "War exhaustion", $"{dossier.Exhaustion}%", Ink.Text);
        var alarmed = dossier.WarWarningSeconds is not null || risk.WarningSeconds is not null;
        var pressure = dossier.WarWarningSeconds is { } warning
            ? $"BORDER ULTIMATUM · REVIEW IN {warning}S"
            : risk.WarningSeconds is { } attack ? $"RAIDER STRIKE IN {attack}S"
            : $"{terms.PreviousIncident.TrimEnd('.')} · raider heat {risk.Heat:0}/100";
        DrawTrimmed(pressure, 1036, 406, 346, 14, alarmed ? Ink.Red : Ink.Dim);
        draw.Rect(1035, 430, 349, 1, Ink.Line);
        Section("RIVAL INTEL", 1036, 440, Ink.Text);
        draw.Right($"{dossier.Intel}/100 · {dossier.Tier}", 1383, 441, 15, Ink.Dim);
        var fleet = dossier.ActiveHulls is { } count ? $"ACTIVE HULLS {count}" : "HULL COUNT UNVERIFIED";
        var funds = dossier.Treasury is { } treasury ? $"{treasury:N0} CR IN TREASURY" : "TREASURY UNVERIFIED";
        DrawTrimmed($"{fleet} · {funds}", 1036, 466, 346, 14, Ink.Dim);
        if (dossier.Founding is { } founding)
        {
            var (headline, blocker) = DescribeRivalFounding(founding, campaign.State.Tick);
            DrawTrimmed(headline, 1036, 485, 346, 14,
                founding.Project is { Phase: FoundingPhase.Reserved or FoundingPhase.Commissioning } ? Ink.Amber : Ink.Dim);
            if (blocker is not null) DrawTrimmed(blocker, 1036, 504, 346, 14, Ink.Dim);
        }
        else DrawTrimmed($"FRONTIER PLANS · NEED INTEL {Campaign.FoundingIntel}/100", 1036, 485, 346, 14, Ink.Dim);
        Control(new(1035, 528, 349, 34), $"LAUNCH INTEL PROBE · {ProbeCost()}",
            () => Apply(new LaunchScanProbe(draft.Market)), campaign.CanLaunchScanProbe,
            disabledReason: $"NEED {campaign.ScanProbePrice} CR");

        if (relation == Relation.War)
        {
            DrawCeasefireControl(new(1035, 568, 170, 34), draft.Banner);
            Control(new(1214, 568, 170, 34), "ENFORCE STATUS QUO · 180S TRUCE",
                () => Apply(new EnforceStatusQuo(draft.Banner)), dossier.Exhaustion >= 100,
                visible: "Force 180s truce", disabledReason: "Requires 100% rival war exhaustion.");
        }
        if (dossier.TributePercent > 0)
            DrawTrimmed($"SUBCONTRACTOR PACT · {dossier.TributePercent}% TRIBUTE", 1036, 616, 346, 14, Ink.Mint);
        else
            Control(new(1035, 608, 349, 34), "OFFER SUBCONTRACTOR PACT · 15%",
                () => Apply(new OfferVassalage(draft.Banner, 15)), relation == Relation.Trade || dossier.Exhaustion >= 80,
                glyph: Mark.Diplomacy, disabledReason: "Requires Trade or 80% rival war exhaustion.");

        var port = campaign.At(draft.Market);
        var canAcquire = relation != Relation.War && port.HostileSeconds == 0 && influence >= 100 && !campaign.IsDeadspace(draft.Market);
        Control(new(1035, 648, 349, 34), $"ACQUIRE PORT · INFLUENCE {influence}/100", () =>
        {
            if (Apply(new TriggerCommercialFlip(draft.Market)).Ok) postureDraft = null;
        }, canAcquire, glyph: Mark.Station, disabledReason: "Requires 100 influence and a clear, non-hostile anchor.");
        Control(new(1035, 709, 111, 42), "BACK TO SECTOR", () => postureDraft = null, shortcut: "ESC", visible: "BACK");
        Control(new(1154, 709, 111, 42), "BORDER OPERATIONS", () => postureDraft = draft with { Operations = true },
            glyph: Mark.Passage, visible: "BORDER OPS");
        Control(new(1273, 709, 111, 42), "REVIEW WARRANT", () => postureDraft = draft with { Warrant = true },
            glyph: Mark.Found, visible: "WARRANT");
        DrawWrapped(terms.NextOpportunity, 1036, 761, 346, 14, Ink.Dim);
        DrawWrapped(campaign.StandingRecoveryAction(draft.Banner), 1036, 799, 346, 14, Ink.Dim);
    }

    private void DrawBorderOperations(PostureDraft draft)
    {
        draw.Head("Border operations", 1035, 238, 32, Ink.Text);
        DrawBannerName(draft.Banner, 1036, 283);
        var relation = campaign.Between(Banner.Freehold, draft.Banner);
        if (relation == Relation.War)
        {
            Section("LIMITED WAR OBJECTIVE", 1036, 333, Ink.Amber, Mark.Assault);
            DrawTrimmed($"{BorderAim.WindowSeconds}s to earn a truce · expiry -{BorderAim.FailurePenalty} standing", 1036, 366, 346, 15, Ink.Dim);
            if (campaign.GetBorderAim(draft.Banner) is { } aim)
            {
                var objective = aim.Kind == BorderAimKind.RelayOffline ? "RELAY OFFLINE" : "SCREENED ARRIVALS";
                DrawTrimmed($"{objective} · {aim.Progress}/{aim.Target}", 1036, 409, 346, 15, Ink.Text);
                var remaining = aim.Complete ? "TRUCE READY · 180s" : $"{aim.SecondsLeft(campaign.State.Tick)}s left";
                DrawTrimmed($"{campaign.Spec(aim.Port).Name} · {remaining}", 1036, 437, 346, 15, Ink.Dim);
                Control(new(1035, 473, 349, 35), "SETTLE OBJECTIVE", () => Apply(new SettleBorderAim(draft.Banner)),
                    aim.Complete, glyph: Mark.Diplomacy, disabledReason: "The objective remains open.");
                Control(new(1035, 517, 349, 35), $"WITHDRAW · -{BorderAim.WithdrawalPenalty} STANDING", () => Apply(new WithdrawBorderAim(draft.Banner)),
                    glyph: Mark.Check);
            }
            else
            {
                var screen = campaign.FindBorderScreenPort(draft.Market);
                var relay = campaign.At(draft.Market).Port?.Has(Facility.Relay) == true;
                Control(new(1035, 425, 349, 36), "KEEP THIS RIVAL RELAY OFFLINE FOR 20S",
                    () => Apply(new SetBorderAim(draft.Banner, draft.Market, BorderAimKind.RelayOffline)),
                    relay, glyph: Mark.Relay, disabledReason: "Select a rival port with an installed relay.");
                Control(new(1035, 479, 349, 36), "SCREEN TWO LOADED CONVOY ARRIVALS",
                    () => { if (screen is { } at) Apply(new SetBorderAim(draft.Banner, at, BorderAimKind.ScreenedPassages)); },
                    screen is not null, glyph: Mark.Escort, disabledReason: "Requires an adjacent Freehold port.",
                    visible: screen is { } site ? $"SCREEN TWO ARRIVALS · {campaign.Spec(site).Mark}" : null);
            }
        }
        else
        {
            Section("BONDED PASSAGE", 1036, 333, Cyan, Mark.Passage);
            DrawTrimmed($"Neutral passage protects the approach from raiders.", 1036, 366, 346, 15, Ink.Dim);
            DrawTrimmed($"Arrive within 90s · {Campaign.PassageServiceFee} cr fee · balance returned.", 1036, 393, 346, 15, Ink.Dim);
            DrawTrimmed("Loss, diversion or missing cargo forfeits the bond.", 1036, 420, 346, 15, Ink.Dim);
            var candidates = campaign.State.Ships.Where(ship => ship.Banner == Banner.Freehold &&
                (ship.Order.Destination == draft.Market && ship.Order.Duty == Duty.Haul ||
                 ship.Freight is { Phase: FreightPhase.Loaded } job && job.Terms.Destination == draft.Market))
                .OrderBy(ship => ship.Id.Value).ToArray();
            var page = Math.Clamp(draft.Page, 0, Math.Max(0, candidates.Length - 1));
            if (candidates.Length > 0)
            {
                var ship = candidates[page];
                if (page > 0) Button(new(1276, 450, 45, 28), "‹", () => postureDraft = draft with { Page = page - 1 });
                if (page + 1 < candidates.Length) Button(new(1339, 450, 45, 28), "›", () => postureDraft = draft with { Page = page + 1 });
                DrawTrimmed(ship.Name, 1036, 456, 225, 15, Ink.Text);
                var terms = campaign.QuoteBondedPassage(ship.Id, draft.Market);
                Control(new(1035, 494, 349, 36), $"POST PASSAGE BOND · {terms.Bond} CR",
                    () => Apply(new CharterBondedPassage(ship.Id, draft.Market)), terms.Blocker is null,
                    glyph: Mark.Credits, disabledReason: terms.Blocker);
                if (terms.Blocker is { } blocker) DrawTrimmed(blocker, 1036, 546, 346, 14, Ink.Amber);
            }
            else
                DrawTrimmed("No loaded Freehold freighter is bound for this port.", 1036, 486, 346, 15, Ink.Amber);
        }
        Control(new(1035, 709, 349, 42), "BACK TO EMBASSY",
            () => postureDraft = draft with { Operations = false, Page = 0 });
    }

    private void DrawWarOperations(Ship? stagedShip, bool berthReleases, BeltClosure? beltClosure)
    {
        var count = (stagedShip is null ? 0 : 1) + (berthReleases ? 1 : 0) + (beltClosure is null ? 0 : 1);
        var panel = new Rectangle(1035, 479, 349, 40 + count * 56);
        Fill(panel, Ink.Raised);
        Section("EFFECTS ON CONFIRMATION", 1047, 492, Ink.Text);
        var y = 519;
        if (stagedShip is not null)
        {
            DrawWarOperationRow(y, $"ENGAGES AT {campaign.Spec(stagedShip.Sector).Name.ToUpperInvariant()}",
                stagedShip.Name, Ink.Red);
            y += 56;
        }
        if (berthReleases)
        {
            DrawWarOperationRow(y, "CONFIRMING WAR RELEASES YOUR BERTH", campaign.Spec(campaign.Flagship.Sector).Name,
                Ink.Red);
            y += 56;
        }
        if (beltClosure is { } closedBelt)
            DrawWarOperationRow(y, "BELT ACCESS CLOSES", closedBelt.CrewAndBelt, Ink.Amber);
    }

    private void DrawWarOperationRow(int y, string label, string detail, Color tone)
    {
        draw.Rect(1047, y, 325, 1, Ink.Line);
        DrawTrimmed(label, 1047, y + 7, 325, 14, tone);
        DrawTrimmed(detail, 1047, y + 28, 325, 14, Ink.Text);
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
        var name = campaign.Spec(firstSite).Name;
        return new($"{firstCrew.Name} · {name}", $"{firstCrew.Name.ToUpperInvariant()} LOSES {name.ToUpperInvariant()} BELT ACCESS");
    }
}

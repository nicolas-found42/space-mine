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
        else if (review.ProposedMarket.Ask > 0 && atlasBoard.Telemetry.IsLive(draft.Market))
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
        else if (draft.Target == Relation.Trade)
            Label("PRICE IMPACT AWAITS A LIVE QUOTE", 1036, 399, Ink.Amber);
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
            else OpenPostureReview(draft.Market, draft.Banner, draft.Target, draft.ViaEnvoy);
        }, terms.Blocker is null, style: closing ? ControlStyle.Hazard : ControlStyle.Primary,
            glyph: closing ? Mark.Warning : Mark.Diplomacy, primaryFocus: true, disabledReason: terms.Blocker);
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
        draw.Head("Embassy", 1035, 245, 34, Ink.Text);
        Glyph(draft.Banner, new(1371, 267), 13, color);
        var standing = campaign.StandingWith(draft.Banner);
        DrawTrimmed(Catalog.Faction(draft.Banner).Name.ToUpperInvariant(), 1036, 290, 210, 15, color);
        draw.Right(standing <= Campaign.StandingEmbargo ? $"STANDING {standing} · EMBARGO" : $"STANDING {standing:+0;-0;0}",
            1382, 291, 13, standing <= Campaign.StandingEmbargo ? Ink.Red : standing > 0 ? Ink.Mint : standing < 0 ? Ink.Amber : Ink.Dim);
        DrawTrimmed($"{relation.ToString().ToUpperInvariant()} · WAR EXHAUSTION {dossier.Exhaustion}%", 1036, 312, 346, 13, Ink.Text);
        var terms = campaign.QuoteStanding(draft.Banner);
        DrawTrimmed($"PREF {terms.SupplierPreferencePercent:+0;-0;0}% · BOND {terms.CollateralPerUnit}/T · " +
            $"TRANSIT {terms.TransitDiscountPercent:+0;-0;0}% · {(terms.TenderEligible ? "TENDERS OPEN" : "TENDERS CLOSED")}",
            1036, 329, 346, 11, Ink.Dim);
        DrawTrimmed($"LAST · {terms.PreviousIncident}", 1036, 344, 346, 11, Ink.Amber);
        var pressure = dossier.WarWarningSeconds is { } warning
            ? $"BORDER ULTIMATUM · REVIEW IN {warning}S"
            : risk.WarningSeconds is { } attack ? $"RAIDER STRIKE IN {attack}S" : $"LOCAL RAIDER HEAT {risk.Heat:0}/100";
        DrawTrimmed(pressure, 1036, 359, 346, 12, dossier.WarWarningSeconds is not null || risk.WarningSeconds is not null ? Ink.Red : Ink.Dim);
        draw.Rect(1035, 377, 349, 1, Ink.Line);
        Section($"RIVAL INTEL {dossier.Intel}/100 · {dossier.Tier}", 1036, 394, Cyan, Mark.Diplomacy);

        var fleet = dossier.ActiveHulls is { } count ? $"ACTIVE HULLS {count}" : "HULL COUNT UNVERIFIED";
        var funds = dossier.Treasury is { } treasury ? $"{treasury:N0} CR IN TREASURY" : "TREASURY UNVERIFIED";
        DrawTrimmed($"{fleet} · {funds}", 1036, 423, 346, 12, Ink.Dim);
        if (dossier.Founding is { } founding)
        {
            var (headline, blocker) = DescribeRivalFounding(founding, campaign.State.Tick);
            DrawTrimmed(headline, 1036, 440, 346, 11,
                founding.Project is { Phase: FoundingPhase.Reserved or FoundingPhase.Commissioning } ? Ink.Amber : Ink.Dim);
            if (blocker is not null) DrawTrimmed(blocker, 1036, 455, 346, 11, Ink.Dim);
        }
        else DrawTrimmed($"FRONTIER PLANS · NEED INTEL {Campaign.FoundingIntel}/100", 1036, 446, 346, 12, Ink.Faint);
        Control(new(1035, 473, 349, 34), $"LAUNCH INTEL PROBE · {ProbeCost()}",
            () => Apply(new LaunchScanProbe(draft.Market)), campaign.CanLaunchScanProbe, glyph: Mark.Scanner,
            disabledReason: $"NEED {campaign.ScanProbePrice} CR");

        if (relation == Relation.War)
        {
            DrawCeasefireControl(new(1035, 526, 349, 34), draft.Banner);
            Control(new(1035, 568, 349, 34), "ENFORCE STATUS QUO · 180S TRUCE",
                () => Apply(new EnforceStatusQuo(draft.Banner)), dossier.Exhaustion >= 100,
                glyph: Mark.Diplomacy, disabledReason: "Requires 100% rival war exhaustion.");
        }
        if (dossier.TributePercent > 0)
            DrawTrimmed($"SUBCONTRACTOR PACT · {dossier.TributePercent}% TRIBUTE", 1036, 614, 346, 12, Ink.Mint);
        else
            Control(new(1035, 609, 349, 34), "OFFER SUBCONTRACTOR PACT · 15%",
                () => Apply(new OfferVassalage(draft.Banner, 15)), relation == Relation.Trade || dossier.Exhaustion >= 80,
                glyph: Mark.Diplomacy, disabledReason: "Requires Trade or 80% rival war exhaustion.");

        var port = campaign.At(draft.Market);
        var canAcquire = relation != Relation.War && port.HostileSeconds == 0 && influence >= 100 && !campaign.IsDeadspace(draft.Market);
        Control(new(1035, 650, 349, 34), $"ACQUIRE PORT · INFLUENCE {influence}/100", () =>
        {
            if (Apply(new TriggerCommercialFlip(draft.Market)).Ok) postureDraft = null;
        }, canAcquire, glyph: Mark.Station, disabledReason: "Requires 100 influence and a clear, non-hostile anchor.");
        Control(new(1035, 709, 103, 42), "BACK TO SECTOR", () => postureDraft = null, shortcut: "ESC", visible: "BACK");
        Control(new(1145, 709, 115, 42), "BORDER OPERATIONS", () => postureDraft = draft with { Operations = true },
            glyph: Mark.Passage, visible: "BORDER OPS");
        Control(new(1267, 709, 117, 42), "REVIEW WARRANT", () => postureDraft = draft with { Warrant = true },
            glyph: Mark.Found, visible: "WARRANT");
        DrawWrapped($"OUTLOOK · {terms.NextOpportunity}", 1036, 763, 346, 12, Ink.Dim);
        DrawWrapped($"RECOVERY · {campaign.StandingRecoveryAction(draft.Banner)}", 1036, 800, 346, 12, Ink.Dim);
    }

    private void DrawBorderOperations(PostureDraft draft)
    {
        draw.Head("Border operations", 1035, 245, 31, Ink.Text);
        var color = AtlasBoard.BannerColor(draft.Banner);
        DrawTrimmed(Catalog.Faction(draft.Banner).Name.ToUpperInvariant(), 1036, 290, 346, 15, color);
        var relation = campaign.Between(Banner.Freehold, draft.Banner);
        if (relation == Relation.War)
        {
            Section("LIMITED WAR OBJECTIVE", 1036, 333, Ink.Amber, Mark.Assault);
            DrawTrimmed($"{BorderAim.WindowSeconds}s to earn a truce · expiry -{BorderAim.FailurePenalty} standing", 1036, 366, 346, 13, Ink.Dim);
            if (campaign.GetBorderAim(draft.Banner) is { } aim)
            {
                var objective = aim.Kind == BorderAimKind.RelayOffline ? "RELAY OFFLINE" : "SCREENED ARRIVALS";
                DrawTrimmed($"{objective} · {aim.Progress}/{aim.Target}", 1036, 409, 346, 13, Ink.Text);
                var remaining = aim.Complete ? "TRUCE READY · 180s" : $"{aim.SecondsLeft(campaign.State.Tick)}s left";
                DrawTrimmed($"{Catalog.Sector(aim.Port).Name} · {remaining}", 1036, 437, 346, 13, Ink.Dim);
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
                    visible: screen is { } site ? $"SCREEN TWO ARRIVALS · {Catalog.Sector(site).Mark}" : null);
            }
        }
        else
        {
            Section("BONDED PASSAGE", 1036, 333, Cyan, Mark.Passage);
            DrawTrimmed($"Neutral passage protects the approach from raiders.", 1036, 366, 346, 13, Ink.Dim);
            DrawTrimmed($"Arrive within 90s · {Campaign.PassageServiceFee} cr fee · balance returned.", 1036, 393, 346, 13, Ink.Dim);
            DrawTrimmed("Loss, diversion or missing cargo forfeits the bond.", 1036, 420, 346, 13, Ink.Dim);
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
                DrawTrimmed(ship.Name, 1036, 458, 225, 13, Ink.Text);
                var terms = campaign.QuoteBondedPassage(ship.Id, draft.Market);
                Control(new(1035, 494, 349, 36), $"POST PASSAGE BOND · {terms.Bond} CR",
                    () => Apply(new CharterBondedPassage(ship.Id, draft.Market)), terms.Blocker is null,
                    glyph: Mark.Credits, disabledReason: terms.Blocker);
                if (terms.Blocker is { } blocker) DrawTrimmed(blocker, 1036, 550, 346, 12, Ink.Amber);
            }
            else
                DrawTrimmed("No loaded Freehold freighter is bound for this port.", 1036, 486, 346, 13, Ink.Amber);
        }
        Control(new(1035, 709, 349, 42), "BACK TO EMBASSY",
            () => postureDraft = draft with { Operations = false, Page = 0 });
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

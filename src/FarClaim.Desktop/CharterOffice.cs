using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool focusWakeChoices;
    private static int FirstRewardChoice(List<Hotspot> controls) =>
        controls.FindIndex(item => item.Enabled && item.RewardChoice);

    private int charterRewardAward = -1;
    private CorridorOffer? charterProofDraft;
    private bool charterCouncilOpen;

    private void DrawCharters()
    {
        DrawCharterBackdrop();
        Heading("Charter office", "Earned commissions fund the next sortie, ship, or station.");
        Control(new(1118, 108, 272, 40), operationsOpen ? "BACK TO CHARTERS" : "COMPANY OPERATIONS",
            () => operationsOpen = !operationsOpen, true, operationsOpen, glyph: Mark.Charter);
        if (operationsOpen) { DrawOperationsDesk(); return; }
        Surface(new(38, 218, 311, 625), Ink.Amber);
        Surface(new(366, 218, 1039, 625), Ink.Amber);
        DrawCharterBlueprintGeometry(new Rectangle(52, 228, 285, 603), 12, 0.05f, false);
        DrawCharterBlueprintGeometry(new Rectangle(378, 228, 1015, 603), 22, 0.09f, false);
        var log = campaign.State.Progress;
        Span<int> pendingBranch = stackalloc int[8];
        var pendingCount = 0;
        for (var i = 0; i < Math.Min(64, Campaign.Charters.Count); i++)
        {
            var charter = Campaign.Charters[i];
            if (charter.Branch != branch) continue;
            var bit = 1UL << i;
            if ((log.Earned & bit) == 0 || campaign.CharterRewardSettled(i)) continue;
            if (pendingCount < pendingBranch.Length) pendingBranch[pendingCount++] = i;
        }
        if (pendingCount == 0) charterRewardAward = -1;
        else if (charterRewardAward < 0 || !pendingBranch[..pendingCount].Contains(charterRewardAward))
            charterRewardAward = pendingBranch[0];
        var compact = log.Won || branch == Branch.Security || pendingCount > 0;
        var charterScene = new Rectangle(378, 228, 1015, compact ? 79 : 191);
        DrawCharterTopographicPlate(charterScene);
        draw.HorizGradRect(charterScene, Ink.Alpha(Ink.Background, 224), Color.Transparent);
        var branches = Enum.GetValues<Branch>();
        int remaining = 0, rewards = 0;
        var y = 257;
        foreach (var item in branches)
        {
            var current = item;
            var total = 0;
            var filed = 0;
            var ready = 0;
            for (var i = 0; i < Math.Min(64, Campaign.Charters.Count); i++)
            {
                if (Campaign.Charters[i].Branch != item) continue;
                total++;
                var flag = 1UL << i;
                if (item == branch && (log.Settled & flag) == 0)
                {
                    remaining++;
                    rewards += Campaign.Charters[i].Reward;
                }
                if (campaign.CharterRewardSettled(i)) filed++;
                else if ((log.Earned & flag) != 0) ready++;
            }
            var row = new Rectangle(60, y, 267, 46);
            Control(row, item.ToString().ToUpperInvariant(), () => branch = current, true, branch == item,
                ControlStyle.Tab, BranchMarks[(int)item]);
            draw.Right($"{filed}/{total}", 313, y + 8, 12, branch == item ? Ink.Background : Ink.Dim);
            Segments(223, y + 30, 91, 4, filed / (float)Math.Max(1, total), Ink.Mint, Math.Max(1, total));
            if (ready > 0) draw.Circle(new(row.Right - 7, row.Y + 2), 3.7f, Ink.Amber, 3, 12);
            y += 55;
        }
        draw.Rect(60, 607, 266, 1, Ink.Line);
        var corridor = campaign.AssessCorridor();
        var ratification = campaign.QuoteRatification(campaign.State.RatificationPath);
        Label("CONNECTED FOR VICTORY", 61, 630, Ink.Amber);
        draw.Head($"{corridor.Connected} / {CorridorClaimGoal} sectors", 61, 654, 32, Ink.Text);
        Segments(61, 694, 265, 7, corridor.Connected / (float)CorridorClaimGoal, Ink.Amber, CorridorClaimGoal);
        DrawTrimmed(log.Won ? $"RECORDED HOLD {corridor.Hold}/{ratification.HoldSeconds} S"
            : $"{corridor.Claims - corridor.Supplied} DARK · HOLD {corridor.Hold}/{ratification.HoldSeconds} S", 61, 713, 265, 13, Ink.Dim);
        Segments(61, 736, 265, 6, corridor.Hold / (float)ratification.HoldSeconds, Ink.Mint, 18);
        if (campaign.RevocationSecondsLeft is { } review)
        {
            Label($"CHARTER REVIEW · REVOKED IN {review / 60}:{review % 60:00}", 61, 758, Ink.Red);
            DrawTrimmed($"Supply a claim or hold {Campaign.RevocationCreditFloor} cr.", 61, 780, 265, 13, Ink.Text);
        }
        else if (campaign.State.Revocation is not null)
            Label("CHARTER REVOKED · RATIFICATION CLOSED", 61, 758, Ink.Red);
        var pending = log.Earned & ~log.Settled;
        var canRedeem = pending != 0;
        var canFile = campaign.CanFileRatification;
        var funding = canRedeem && !canFile ? campaign.QuoteCharterFunding() : default;
        var next = canRedeem && !canFile ? PendingCommission(pending, funding.Reserve, funding.HomeTreasury) : null;
        var wakeAward = next == Campaign.Charters[Campaign.WakeAward];
        var action = canFile ? "CLAIM BLUEPRINT" : wakeAward ? "REVIEW WAKE AWARD" : "REDEEM NEXT AWARD";
        var actionIdentity = next is null ? action : $"{action} · {next.Name}";
        Control(new(61, 760, 265, 48), actionIdentity,
            () =>
            {
                if (canFile) Apply(new ChooseCharterReward(Campaign.RatificationAward, CharterRewardKind.Blueprint, 0));
                else if (wakeAward)
                {
                    branch = Branch.Passage;
                    charterRewardAward = Campaign.WakeAward;
                    focusWakeChoices = true;
                    charterCouncilOpen = false;
                }
                else RedeemDisplayedCommission(next);
            }, canFile || next is not null,
            style: log.Won && !canFile ? ControlStyle.Secondary : ControlStyle.Primary, glyph: Mark.Charter,
            visible: action, primaryFocus: canFile || next is not null,
            disabledReason: campaign.State.Revocation is not null ? "CHARTER REVOKED"
                : !canRedeem ? "NO AWARD EARNED YET · DELIVER A CHARTER GOAL"
                : "CHARTER FUNDS EXHAUSTED");
        if (canFile) DrawTrimmed("FRIGATE · OR CHOOSE HUB IN SECURITY", 61, 813, 265, 12, Ink.Amber);
        else if (canRedeem)
        {
            DrawTrimmed(next is { } item ? $"{item.Name} · {item.Reward:N0} CR BASE" : "CHARTER FUNDS EXHAUSTED",
                61, 813, 265, 12, Ink.Amber);
            if (funding.Reserve == 0 && funding.HomeTreasury > 0)
                DrawTrimmed($"HOME BACKING {funding.HomeTreasury:N0} CR", 61, 829, 265, 11, Ink.Dim);
        }
        DrawMark(BranchMarks[(int)branch], new(416, 264), 14, Ink.Amber);
        draw.Head(branch.ToString(), 441, 244, 36, Ink.Text);
        if (log.Won) DrawRatificationSeal(canFile);
        if (branch == Branch.Transit && !log.Won && campaign.State.FirstSoloRun is { } run)
        {
            var source = Catalog.Sector(run.Source).Mark;
            var destination = Catalog.Sector(run.Destination).Mark;
            DrawTrimmed($"FIRST SOLO RUN · {source} → {destination} · {run.Units} T {run.Material.ToString().ToUpperInvariant()}",
                398, 283, 624, 13, Ink.Mint);
            DrawTrimmed($"{run.BookedSeconds} S · {run.FuelHops} FUEL HOPS · {run.WaitingSeconds} S WAIT · {run.Margin:+0;-0;0} CR BEFORE WAGES",
                398, 300, 950, 12, Ink.Dim);
            Control(new(1135, 239, 235, 32), "REVIEW FLEET ORDERS", () =>
            {
                if (campaign.Find(run.Ship) is { Alive: true } carrier) SelectShip(carrier);
                Navigate(Deck.Fleet);
            }, true, glyph: Mark.Fleet);
        }
        if (branch == Branch.Passage && campaign.CouncilUnlocked && !log.Won)
        {
            Control(new(1003, 240, 367, 35), charterCouncilOpen ? "BACK TO PASSAGE CHARTERS" : "FLAGSHIP COUNCIL",
                () => charterCouncilOpen = !charterCouncilOpen, true, glyph: Mark.Charter);
            if (charterCouncilOpen)
            {
                DrawFlagshipCouncil();
                return;
            }
        }
        if (branch == Branch.Security)
        {
            Label(log.Won ? "Recorded proof qualified. Current claims are shown at left." :
                Trim(corridor.Status, 971, 15), 398, 288, Ink.Mint);
            if (!log.Won)
            {
                var nextPath = NextEnum(campaign.State.RatificationPath);
                Control(new(965, 239, 405, 38), $"VICTORY PATH · {ratification.Name.ToUpperInvariant()}",
                    () => Apply(new SelectRatificationPath(nextPath)), log.CampaignHolds == 0,
                    glyph: Mark.Charter, disabledReason: log.CampaignHolds > 0 ? "PATH LOCKED DURING HOLD" : null);
            }
        }
        if (!compact)
        {
            Metric(new(399, 326, 175, 62), "UNFILED", $"{remaining}", Cyan);
            Metric(new(601, 326, 232, 62), "BASE REWARDS LEFT", $"{rewards:N0} CR", Ink.Amber);
        }
        y = charterScene.Bottom + 13;
        for (var i = 0; i < Campaign.Charters.Count; i++)
        {
            var charter = Campaign.Charters[i];
            if (charter.Branch != branch) continue;
            if (i >= 64) break; // award masks are 64 bits wide; a shift past that would alias charter 0
            var mask = 1UL << i;
            var claimed = campaign.CharterRewardSettled(i);
            var earned = (log.Earned & mask) != 0 || i == Campaign.RatificationAward && canFile;
            var opened = earned || charter.IsPrerequisiteSatisfied(log.Earned);
            var selectedReward = earned && !claimed && i == charterRewardAward;
            var tint = claimed ? Ink.Mint : earned ? Ink.Amber : opened ? Cyan : Ink.Dim;
            var dossier = new Rectangle(394, y - 8, 978, 71);
            CutFill(dossier, 6, Ink.Mix(Instrument, tint, selectedReward ? .24f : opened && !claimed ? .19f : .035f));
            CutOutline(dossier, 6, Ink.Alpha(tint, selectedReward ? 235 : opened && !claimed ? 194 : 55), selectedReward ? 2 : 1);
            DrawMark(claimed ? Mark.Check : opened ? BranchMarks[(int)branch] : Mark.Lock, new(421, y + 23), 12, tint);
            // Leave two readable lines for the requirement inside each 71 px row.
            var titleSize = TextSizeInside(draw.Display, charter.Name, 27, 350, 27);
            draw.Head(charter.Name, 450, y - 5, titleSize, opened ? Ink.Text : Ink.Dim);
            if (i == Campaign.RatificationAward)
            {
                DrawTrimmed("7 connected relays · 5 crewed hulls · 100 t delivered · physical proof",
                    450, y + 24, 715, Math.Min(16, 17 / draw.UiScale), Ink.Text);
                DrawTrimmed(ratification.Requirement, 450, y + 43, 715, Math.Min(16, 17 / draw.UiScale), Ink.Dim);
            }
            else DrawCharterRequirement(charter.Requirement, y + 25);
            StatusTag(claimed ? "FILED" : earned ? "CHOOSE REWARD" : opened ? "OPEN" : "LOCKED",
                new(1195, y, 160, 26), tint, claimed ? Mark.Check : opened ? Mark.None : Mark.Lock);
            var reward = claimed ? "SETTLED" : earned ? (i == Campaign.WakeAward ? "4 OPTIONS" : "2 OPTIONS") :
                i == Campaign.WakeAward ? $"{charter.Reward:N0} CR BASE" :
                charter.Reward > 0 ? $"{charter.Reward:N0} CR" : "CAMPAIGN";
            var rewardSize = opened ? 21 : 18;
            draw.Head(reward, 1355 - draw.Display.Measure(reward, rewardSize), y + 31, rewardSize,
                claimed ? Ink.Mint : opened ? Ink.Amber : Ink.Text);
            if (!opened && charter.Prerequisite >= 0 && charter.Prerequisite < Campaign.Charters.Count)
            {
                var prerequisite = Campaign.Charters[charter.Prerequisite];
                DrawTrimmed($"REQUIRES {prerequisite.Branch.ToString().ToUpperInvariant()} · {prerequisite.Name}",
                    812, y + 5, 359, 14, Ink.Dim);
            }
            else if (opened && !earned && CharterReadout(i, log, ratification.HoldSeconds) is { } progress)
            {
                draw.Right($"{progress.Value}/{progress.Target}", 1170, y + 1, 12, Cyan);
                Segments(1058, y + 22, 112, 5, progress.Value / (float)progress.Target, Cyan, 10);
            }
            if (opened && !earned && !log.Won) CharterDeskLink(i, y);
            else if (earned && !claimed)
            {
                if (selectedReward)
                    DrawTrimmed("SELECTED · REWARD TRAYS BELOW", 812, y + 5, 359, 12, Ink.Amber);
                else
                    DrawTrimmed(i == Campaign.WakeAward ? "CHOOSE A GRANT OR WAKE SERVICE" : "CHOOSE A REWARD", 812, y + 5, 359, 12, Ink.Dim);
                var awardIndex = i;
                nextHotspots.Add(new(dossier, $"REWARD OPTIONS · {charter.Name}", () => charterRewardAward = awardIndex, true));
            }
            y += 78;
        }
        if (pendingCount > 0 && charterRewardAward >= 0)
            DrawCharterRewardTray(charterRewardAward);
        else if (log.Won)
        {
            if (log.CorridorProof is { Offer: var completed })
            {
                var mode = completed.Mode == CorridorEvidence.ReserveEndurance ? "RESERVE ENDURANCE" : "FRONTIER DELIVERY";
                DrawTrimmed($"{mode} · {Catalog.Sector(completed.First).Name} / {Catalog.Sector(completed.Second).Name}",
                    398, 770, 974, 15, Ink.Mint);
            }
            if (canFile) Label("VICTORY RECORDED · CHOOSE YOUR REWARD IN SECURITY", 398, 797, Ink.Amber);
            else if (campaign.State.RatificationRecord is { } record)
                DrawCareerPostcard(record, ratification);
            else Label("RATIFICATION FILED · FLIGHT OPERATIONS REMAIN OPEN", 398, 797, Ink.Mint);
        }
        else if (branch == Branch.Security) DrawCorridorProof();
    }

    private void RedeemDisplayedCommission(Charter? displayed)
    {
        if (displayed is null) return;
        var progress = campaign.State.Progress;
        var funding = campaign.QuoteCharterFunding();
        var pending = PendingCommission(progress.Earned & ~progress.Settled, funding.Reserve, funding.HomeTreasury);
        if (pending != displayed)
        {
            Toast("Another charter is ready. Review the next award before filing.", false);
            return;
        }

        for (var award = 0; award < Campaign.Charters.Count; award++)
        {
            if (Campaign.Charters[award] != pending) continue;
            foreach (var offer in campaign.QuoteCharterRewards(award))
                if (offer.Kind == CharterRewardKind.Cash)
                {
                    Apply(new ChooseCharterReward(award, offer.Kind, offer.Cash));
                    return;
                }
        }
    }

    private void DrawRatificationSeal(bool canFile)
    {
        var box = new Rectangle(1003, 233, 367, 66);
        var tint = canFile ? Ink.Amber : Ink.Mint;
        CutFill(box, 7, Ink.Mix(Instrument, tint, .17f));
        CutOutline(box, 7, Ink.Alpha(tint, 194));
        var seal = new Vector2(box.Left + 32, box.Center.Y);
        draw.Circle(seal, 21, Ink.Alpha(tint, 160), 1.3f);
        draw.Circle(seal, 16, Ink.Alpha(tint, 104), 1.2f);
        DrawMark(canFile ? Mark.Charter : Mark.Check, seal, 10, tint);
        draw.Head("The Far Claim ratified", box.Left + 63, box.Top + 8, 29, Ink.Text);
        draw.Text(canFile ? "VICTORY RECORDED · REWARD READY" : "REWARD CLAIMED", box.Left + 65, box.Top + 44, 13, tint);
    }

    private void DrawCharterRequirement(string requirement, int y)
    {
        var size = Math.Min(19, 18 / draw.UiScale);
        const int width = 715;
        var fit = draw.Mono.Fit(requirement, size, width);
        if (fit >= requirement.Length)
        {
            draw.Text(requirement, 450, y, size, Ink.Text);
            return;
        }
        var end = requirement.AsSpan(0, fit).LastIndexOf(' ');
        if (end > 0 && !requirement.AsSpan(end + 1).Contains(' '))
            end = requirement.AsSpan(0, draw.Mono.Fit(requirement, size, width * .78f)).LastIndexOf(' ');
        if (end > 0) fit = end;
        draw.Text(requirement.AsSpan(0, fit), 450, y, size, Ink.Text);
        DrawTrimmed(requirement.AsSpan(fit).TrimStart(), 450, y + 19, width, size, Ink.Text);
    }

    private (int Value, int Target)? CharterReadout(int charter, Ledger log, int holdSeconds) => charter switch
    {
        0 => (log.Surveyed, 1), 1 => (log.Collected, 8), Campaign.WakeAward => (log.Sold, Campaign.FirstSaleTons),
        3 => (log.Refit, 1), 8 => (campaign.CompletedCareerFreight, 3), 10 => (log.TradeProfit, 500),
        11 when campaign.CompletedSquadronTons > 0 => (campaign.CompletedSquadronTons, 120),
        11 => (log.Delivered, 250),
        14 when campaign.CompletedFeederTons > 0 => (campaign.CompletedFeederTons, 24), 12 => (log.Smelted, 6), 19 => (log.Treaties, 1), Campaign.RatificationAward => (log.CampaignHolds, holdSeconds),
        _ => null
    };

    private static Charter? PendingCommission(ulong pending, int reserve, int backing)
    {
        Charter? cheapest = null;
        for (var i = 0; i < Math.Min(64, Campaign.Charters.Count); i++)
        {
            if ((pending & (1UL << i)) == 0) continue;
            var charter = Campaign.Charters[i];
            if (charter.Reward <= reserve) return charter;
            if (cheapest is null || charter.Reward < cheapest.Reward) cheapest = charter;
        }
        return cheapest is { } fallback && fallback.Reward <= (long)reserve + backing ? fallback : null;
    }

    private void DrawCorridorProof()
    {
        var progress = campaign.State.Progress;
        var canChoose = campaign.CanPledgeCorridorProof();
        var delivery = campaign.QuoteCorridorProof(CorridorEvidence.FrontierDelivery);
        var reserves = campaign.QuoteCorridorProof(CorridorEvidence.ReserveEndurance);
        if (!canChoose || delivery is not { } lot || reserves is not { } endurance)
        {
            if (progress.CorridorProof is { } retained)
            {
                Label($"PLEDGED · {ProofEndpoints(retained.Offer)}", 398, 753, Ink.Text);
                var (description, tint) = CorridorProofStatus(retained);
                Label(description, 398, 782, tint);
            }
            return;
        }
        if (charterProofDraft is { } draft)
        {
            DrawCustomCorridorProof(draft, lot);
            return;
        }
        var x = 398;
        foreach (var offer in new[] { lot, endurance })
        {
            var deliveryMode = offer.Mode == CorridorEvidence.FrontierDelivery;
            CutFill(new(x - 2, 732, 473, 75), 6, Ink.Mix(Instrument, Ink.Amber, .08f));
            Control(new(x, 740, 469, 36), deliveryMode ? "PLEDGE FRONTIER DELIVERY" : "PLEDGE RESERVE ENDURANCE",
                () => Apply(new PledgeCorridor(offer.Mode, offer.First, offer.Second)), canChoose,
                progress.CorridorProof?.Offer == offer, ControlStyle.Tab, deliveryMode ? Mark.Haul : Mark.Relay,
                disabledReason: canChoose ? null : "CORRIDOR PROOF CANNOT BE PLEDGED NOW");
            Label(ProofEndpoints(offer), x, 783);
            x += 497;
        }
        if (progress.CorridorProof is { } proof)
        {
            var (description, tint) = CorridorProofStatus(proof);
            DrawTrimmed($"PLEDGED · {ProofEndpoints(proof.Offer)} · {description}", 398, 816, 746, 13, tint);
        }
        Control(new(1150, 807, 222, 31), "CHOOSE RELAYS",
            () => charterProofDraft = progress.CorridorProof?.Offer ?? lot, true, glyph: Mark.Relay);
    }

    private void DrawCustomCorridorProof(CorridorOffer draft, CorridorOffer fallback)
    {
        var relays = campaign.CorridorProofRelays();
        if (!relays.Contains(draft.First) || !relays.Contains(draft.Second)) draft = fallback;
        static SectorId NextRelay(IReadOnlyList<SectorId> cycle, SectorId current, SectorId other)
        {
            var index = Array.IndexOf(cycle.ToArray(), current);
            var next = cycle[(index + 1) % cycle.Count];
            return next == other ? cycle[(index + 2) % cycle.Count] : next;
        }
        var mode = draft.Mode == CorridorEvidence.FrontierDelivery ? "FRONTIER DELIVERY" : "RESERVE ENDURANCE";
        Control(new(398, 733, 260, 34), mode,
            () => charterProofDraft = draft with { Mode = NextEnum(draft.Mode) }, true, glyph: Mark.Relay);
        Control(new(670, 733, 340, 34), $"FIRST · {Catalog.Sector(draft.First).Name.ToUpperInvariant()}",
            () => charterProofDraft = draft with { First = NextRelay(relays, draft.First, draft.Second) }, true);
        Control(new(1022, 733, 348, 34), $"SECOND · {Catalog.Sector(draft.Second).Name.ToUpperInvariant()}",
            () => charterProofDraft = draft with { Second = NextRelay(relays, draft.Second, draft.First) }, true);
        DrawTrimmed(ProofEndpoints(draft), 398, 776, 650, 14, Ink.Dim);
        Control(new(1120, 788, 248, 35), "PLEDGE SELECTED PROOF",
            () =>
            {
                Apply(new PledgeCorridor(draft.Mode, draft.First, draft.Second));
                charterProofDraft = null;
            }, true, glyph: Mark.Charter, style: ControlStyle.Primary);
        Control(new(898, 788, 210, 35), "BACK TO SUGGESTIONS", () => charterProofDraft = null, true);
    }

    private static string ProofEndpoints(CorridorOffer offer)
    {
        var first = Catalog.Sector(offer.First).Name;
        var second = Catalog.Sector(offer.Second).Name;
        return offer.Mode == CorridorEvidence.FrontierDelivery ? $"2 cells / {first} → {second}" : $"Recharge {first} and {second}";
    }

    private static string DescribeCorridorProof(CorridorProof proof) => proof.Offer.Mode switch
    {
        CorridorEvidence.ReserveEndurance => $"RESERVE ENDURANCE · {(proof.FirstRecharged ? 1 : 0) + (proof.SecondRecharged ? 1 : 0)}/2 RECHARGES",
        _ when proof.SecondRecharged => "FRONTIER DELIVERY · RECHARGE WITNESSED",
        _ when proof.InDepot >= 2 => "FRONTIER DELIVERY · AWAITING RELAY RECHARGE",
        _ when proof.InHold > 0 => $"FRONTIER DELIVERY · {proof.InHold} T ABOARD",
        _ => "FRONTIER DELIVERY · LOAD THE WITNESS LOT"
    };

    private (string Description, Color Tint) CorridorProofStatus(CorridorProof proof)
    {
        if (campaign.ProofEndpointsInCorridor(proof.Offer)) return (DescribeCorridorProof(proof), Ink.Mint);
        var canReplace = campaign.QuoteCorridorProof(proof.Offer.Mode) is not null;
        return (canReplace ? "RESTORE RELAYS OR PLEDGE AGAIN" : "RESTORE PLEDGED RELAYS", Ink.Amber);
    }

    private void DrawCharterBackdrop()
    {
        var cover = new Rectangle(0, 84, Width, Math.Max(1, canvasHeight - 84));
        draw.Rect(cover.X, cover.Y, cover.Width, cover.Height, Ink.Alpha(Ink.Background, 247));
        draw.GradRect(cover.X, cover.Y, cover.Width, cover.Height,
            Ink.Alpha(Ink.PanelTop, 140), Ink.Alpha(Ink.Background, 118));
        DrawCharterBlueprintGeometry(new Rectangle(20, 198, Width - 40, Math.Max(120, canvasHeight - 222)),
            16, 0.06f, false);
    }

    private void DrawCharterTopographicPlate(Rectangle scene)
    {
        draw.Box(scene, Ink.Alpha(Ink.Inset, 240));
        draw.Outline(scene, Ink.Alpha(Cyan, 46));
        DrawCharterBlueprintGeometry(new Rectangle(scene.X + 1, scene.Y + 1, scene.Width - 2, scene.Height - 2),
            48, 0.16f, true);
    }

    private void DrawCharterBlueprintGeometry(Rectangle area, int alpha, float pulseSpeed, bool plate)
    {
        if (area.Width < 8 || area.Height < 8) return;
        var gridTint = Ink.Alpha(Cyan, Math.Max(5, alpha / 3));
        var gridStep = plate ? 34 : 46;
        for (var x = area.Left; x < area.Right; x += gridStep) draw.Rect(x, area.Top, 1, area.Height, gridTint);
        for (var y = area.Top; y < area.Bottom; y += gridStep) draw.Rect(area.Left, y, area.Width, 1, gridTint);

        const int samples = 72;
        Span<Vector2> path = stackalloc Vector2[samples];
        var drift = reducedMotion ? 0f : worldTime * pulseSpeed * 10f;
        for (var layer = 0; layer < 5; layer++)
        {
            var baseY = area.Top + area.Height * (0.12f + layer * 0.19f);
            var amp = area.Height * (0.05f + layer * 0.012f);
            for (var i = 0; i < samples; i++)
            {
                var t = i / (samples - 1f);
                var x = area.Left + area.Width * t;
                var wave = MathF.Sin(t * (5.2f + layer * 0.8f) + layer * 1.9f + drift * 0.045f) +
                           0.42f * MathF.Sin(t * (11.7f - layer * 0.6f) - drift * 0.03f + layer);
                path[i] = new(x, Math.Clamp(baseY + wave * amp, area.Top + 1f, area.Bottom - 1f));
            }
            var tint = layer % 2 == 0 ? Cyan : Ink.Amber;
            draw.Polyline(path, Ink.Alpha(tint, alpha + (layer == 2 ? 8 : 0)), layer == 2 ? 1.6f : 1.1f);
        }

        var marginX = Math.Min(38f, area.Width * .05f);
        var marginY = Math.Min(26f, area.Height * .08f);
        var left = area.Left + marginX;
        var top = area.Top + marginY;
        var plotW = Math.Max(1f, area.Width - marginX * 2);
        var plotH = Math.Max(1f, area.Height - marginY * 2);
        Vector2 MapOf(SectorId id)
        {
            var map = Catalog.Sector(id).Map;
            return new(left + map.X * plotW, top + map.Y * plotH);
        }

        var laneIndex = 0;
        foreach (var lane in campaign.Network.Lanes)
        {
            var pa = MapOf(lane.A);
            var pb = MapOf(lane.B);
            var a = campaign.At(lane.A);
            var b = campaign.At(lane.B);
            var relayCorridor = a.Controller == Banner.Freehold && b.Controller == Banner.Freehold &&
                campaign.Supplied(lane.A) && campaign.Supplied(lane.B);
            if (!relayCorridor)
            {
                draw.Line(pa, pb, Ink.Alpha(Cyan, Math.Max(5, alpha - 6)), plate ? 1.1f : .9f);
                laneIndex++;
                continue;
            }
            var axis = pb - pa;
            var length = axis.Length();
            if (!(length > 1f)) { laneIndex++; continue; }
            axis /= length;
            var offset = new Vector2(-axis.Y, axis.X) * (plate ? 3.2f : 2.2f);
            draw.Line(pa + offset, pb + offset, Ink.Alpha(Ink.Amber, alpha + 35), 1.4f);
            draw.Line(pa - offset, pb - offset, Ink.Alpha(Ink.Amber, alpha + 35), 1.4f);
            var phase = reducedMotion ? 0f : (worldTime * (18f + (laneIndex % 3) * 5f)) % 24f;
            draw.Dash(pa, pb, Ink.Alpha(Ink.Amber, alpha + 70), 14f, 1.6f, phase);
            if (!reducedMotion || plate)
            {
                var frac = reducedMotion ? (0.25f + laneIndex * .17f) % 1f : (worldTime * .28f + laneIndex * .11f) % 1f;
                var pulse = Vector2.Lerp(pa, pb, frac);
                draw.Glow(pulse, plate ? 24f : 16f, Ink.Alpha(Ink.Amber, alpha + 40));
                draw.Circle(pulse, plate ? 2.5f : 1.8f, Ink.Alpha(Ink.Text, alpha + 120), 1.2f, 8);
            }
            laneIndex++;
        }
        foreach (var sector in campaign.State.Sectors)
        {
            var point = MapOf(sector.Id);
            var dominated = sector.Controller ?? sector.Port?.Owner;
            var color = dominated is { } banner && banner != Banner.Freehold ? AtlasBoard.BannerColor(banner)
                : dominated == Banner.Freehold ? Ink.Amber : Cyan;
            draw.Circle(point, plate ? 4.2f : 2.6f, Ink.Alpha(color, alpha + 45), 1.2f, 12);
            if (dominated == Banner.Freehold && campaign.Supplied(sector.Id))
                draw.Circle(point, plate ? 7.5f : 4.6f, Ink.Alpha(Ink.Amber, alpha + 30), 1f, 16);
        }
    }

    private static Mark CharterRewardMark(CharterRewardKind kind) => kind switch
    {
        CharterRewardKind.Cash => Mark.Credits,
        CharterRewardKind.Blueprint => Mark.Yard,
        CharterRewardKind.Officer => Mark.Fleet,
        CharterRewardKind.Probes => Mark.Scanner,
        CharterRewardKind.HubLicense => Mark.Station,
        _ => Mark.Charter
    };

    private void DrawCharterRewardTray(int award)
    {
        if (award < 0 || award >= Campaign.Charters.Count) return;
        var charter = Campaign.Charters[award];
        var offers = campaign.QuoteCharterRewards(award);
        if (award == Campaign.WakeAward)
        {
            DrawWakeAwardTray(offers);
            return;
        }
        draw.Rect(394, 711, 978, 1, Ink.Line);
        Label($"CHARTER REWARD · {charter.Name.ToUpperInvariant()} · CHOOSE ONE OF {offers.Count}", 398, 720, Ink.Amber);
        var count = Math.Min(2, offers.Count);
        if (count == 0) return;
        var width = count == 1 ? 978 : 481;
        for (var i = 0; i < count; i++)
        {
            var offer = offers[i];
            var x = 398 + (count == 1 ? 0 : i * 497);
            var tint = offer.Blocker is not null ? Ink.Dim : i == 0 ? Ink.Amber : Ink.Mint;
            var card = new Rectangle(x - 3, 741, width, 86);
            CutFill(card, 7, Ink.Mix(Instrument, tint, .08f));
            CutOutline(card, 7, Ink.Alpha(tint, offer.Blocker is null ? 185 : 80));
            var selected = offer;
            Control(new(x, 747, width - 12, 34), offer.Label, () =>
                    Apply(new ChooseCharterReward(award, selected.Kind, selected.Cash)),
                offer.Blocker is null, style: i == 0 ? ControlStyle.Primary : ControlStyle.Secondary,
                glyph: CharterRewardMark(offer.Kind), rewardChoice: true, disabledReason: offer.Blocker);
            var detail = offer.Blocker ?? (offer.Cash > 0
                ? $"{offer.Cash:N0} CR · PAID ON FILING"
                : $"{offer.Kind.ToString().ToUpperInvariant()} · GRANTED ON FILING");
            DrawTrimmed(detail, x, 788, width - 16, 13, offer.Blocker is null ? Ink.Dim : Ink.Amber);
            if (offer.Blocker is null)
                DrawTrimmed(offer.Kind == CharterRewardKind.Cash
                    ? "CREDITS TO FREEHOLD TREASURY" : "TANGIBLE ASSET · NO CASH PAYOUT",
                    x, 807, width - 16, 12, Ink.Faint);
        }
    }
    private void DrawWakeAwardTray(IReadOnlyList<CharterRewardOffer> grants)
    {
        draw.Rect(394, 711, 978, 1, Ink.Line);
        Label("CASH AT THE WAKE · CHOOSE ONE REWARD", 398, 720, Ink.Amber);
        for (var index = 0; index < grants.Count; index++)
        {
            var grant = grants[index];
            var x = 398 + 247 * index;
            Control(new(x, 746, 238, 34), index == 0 ? "TAKE CASH" : "TAKE HUB LICENSE",
                () => Apply(new ChooseCharterReward(Campaign.WakeAward, grant.Kind, grant.Cash)),
                grant.Blocker is null, glyph: CharterRewardMark(grant.Kind), rewardChoice: true,
                disabledReason: grant.Blocker);
            DrawGuideParagraph(grant.Blocker ?? grant.Label, x, 786, 237, 13,
                grant.Blocker is null ? Ink.Dim : Ink.Amber);
        }

        for (var index = 0; index < 2; index++)
        {
            var use = index == 0 ? AwardUse.SurveyArray : AwardUse.SpotFreight;
            var offer = campaign.QuoteWakeAward(use);
            var x = 892 + 247 * index;
            Control(new(x, 746, 238, 34), index == 0 ? "FIT FAR-FIELD ARRAY" : "TAKE SPOT FREIGHT",
                () => Apply(new FileCharter(Campaign.WakeAward, use, offer.Terms)),
                offer.Blocker is null, glyph: index == 0 ? Mark.Scanner : Mark.Haul, rewardChoice: true,
                disabledReason: offer.Blocker);
            var balance = offer.Payout - offer.Cost;
            var detail = offer.Blocker ?? (offer.Buyer is { } buyer
                ? $"{offer.Quantity}T {offer.Material} → {Catalog.Sector(buyer).Name}"
                : Catalog.Part(Module.SurveyArray).Effect.ToUpperInvariant());
            DrawTrimmed(detail, x, 790, 237, 13, offer.Blocker is null ? Ink.Dim : Ink.Amber);
            if (offer.Blocker is null)
                DrawTrimmed(offer.Buyer is null ? $"NET {balance:+0;-0;0} CR AFTER GRANT"
                    : $"NET {balance:+0;-0;0} CR · BID {offer.BuyerValue} CR", x, 810, 237, 12, Ink.Dim);
        }
    }

    private void DrawFlagshipCouncil()
    {
        Label("LICENSES FOLLOW THE WORK YOU COMPLETE", 398, 340, Ink.Dim);
        var x = 398;
        foreach (var license in Enum.GetValues<CouncilLicense>())
        {
            var offer = campaign.QuoteCouncilLicense(license);
            var box = new Rectangle(x, 372, 470, 180);
            CutFill(box, 7, Instrument);
            CutOutline(box, 7, Ink.Alpha(Ink.Amber, 120));
            draw.Head(offer.Name, x + 18, 386, 28, Ink.Text);
            DrawTrimmed(offer.Benefit, x + 18, 426, 434, 15, Ink.Dim);
            Control(new(x + 18, 459, 434, 38), offer.Issued ? "LICENSE ISSUED" : "ISSUE LICENSE",
                () => Apply(new ChooseCouncilLicense(license)), !offer.Issued && offer.Blocker is null,
                glyph: license == CouncilLicense.SurveyAuthority ? Mark.Scanner : Mark.Haul,
                disabledReason: offer.Issued ? "LICENSE ALREADY ISSUED" : offer.Blocker);
            if (offer.Blocker is { } blocker)
                DrawTrimmed(blocker, x + 18, 513, 434, 14, Ink.Amber);
            x += 502;
        }
    }

    private void DrawCareerPostcard(RatificationRecord record, RatificationTerms ratification)
    {
        var scored = record.Grade is { } grade ? $"GRADE {grade} · SCORE {record.Score:N0} · " : "";
        DrawTrimmed($"{scored}{ElapsedLabel(record.Tick)} · SEED {campaign.State.Seed} · {ratification.Name.ToUpperInvariant()} · " +
            $"{record.Delivered} T DELIVERED · {record.FreightContracts} CONTRACTS · {record.HullLosses} HULLS LOST",
            398, 797, 974, 15, Ink.Mint);
        if (record.Milestones is not { } milestones) return;
        var outcomes = new List<string>();
        if (milestones.FirstSalvage is { } salvage) outcomes.Add($"SALVAGE {Catalog.Sector(salvage.Sector).Mark}");
        if (milestones.FirstAutonomousDelivery is { } delivery) outcomes.Add($"FIRST CREW DELIVERY {Catalog.Sector(delivery.Sector).Mark}");
        if (milestones.LastBottleneckResolved is { } bottleneck) outcomes.Add($"PRESSURE CLEARED {Catalog.Sector(bottleneck.Sector).Mark}");
        if (milestones.LargestHullLost is { } loss) outcomes.Add($"LARGEST LOSS {Catalog.Ship(loss.Hull).Name}");
        DrawTrimmed(string.Join(" · ", outcomes), 398, 820, 974, 13, Ink.Dim);
    }

}

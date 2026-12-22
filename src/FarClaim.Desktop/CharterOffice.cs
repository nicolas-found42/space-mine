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
        if (operationsOpen) Heading("Company operations", "Contracts, research, industry and relations that run beside your charters.");
        else Heading("Charter office", "Earned commissions fund the next sortie, ship, or station.");
        Control(new(1165, 121, 240, 40), operationsOpen ? "BACK TO CHARTERS" : "COMPANY OPERATIONS",
            () => operationsOpen = !operationsOpen, true);
        if (operationsOpen) { DrawOperationsDesk(); return; }
        Surface(new(38, 218, 311, 625));
        Surface(new(366, 218, 1039, 625));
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
        var titleClear = !log.Won && branch != Branch.Security && !(branch == Branch.Passage && campaign.CouncilUnlocked) &&
            !(branch == Branch.Transit && campaign.State.FirstSoloRun is not null);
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
            Control(row, item.ToString().ToUpperInvariant(), () => branch = current, true, branch == item, ControlStyle.Item);
            draw.Right($"{filed}/{total}", 313, y + 15, 14, ready > 0 ? Ink.Amber : Ink.Dim);
            y += 55;
        }
        draw.Rect(60, 607, 266, 1, Ink.Line);
        var corridor = campaign.AssessCorridor();
        var ratification = campaign.QuoteRatification(campaign.State.RatificationPath);
        Label("CONNECTED FOR VICTORY", 61, 628);
        draw.Head($"{corridor.Connected} / {CorridorClaimGoal} sectors", 61, 650, 30, Ink.Text);
        Meter(61, 694, 265, 6, corridor.Connected / (float)CorridorClaimGoal, Ink.Amber);
        DrawTrimmed(log.Won ? $"RECORDED HOLD {corridor.Hold}/{ratification.HoldSeconds} S"
            : $"{corridor.Claims - corridor.Supplied} DARK · HOLD {corridor.Hold}/{ratification.HoldSeconds} S", 61, 713, 265, 13, Ink.Dim);
        Meter(61, 736, 265, 6, corridor.Hold / (float)ratification.HoldSeconds, Ink.Mint);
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
        if (canFile) DrawTrimmed("FRIGATE · OR CHOOSE HUB IN SECURITY", 61, 813, 265, 13, Ink.Amber);
        else if (canRedeem)
        {
            DrawTrimmed(next is { } item ? $"{item.Name} · {item.Reward:N0} CR BASE" : "CHARTER FUNDS EXHAUSTED",
                61, 813, 265, 13, Ink.Amber);
            if (funding.Reserve == 0 && funding.HomeTreasury > 0)
                DrawTrimmed($"HOME BACKING {funding.HomeTreasury:N0} CR", 61, 829, 265, 13, Ink.Dim);
        }
        draw.Head(branch.ToString(), 398, 242, 30, Ink.Text);
        if (log.Won) DrawRatificationSeal(canFile);
        if (branch == Branch.Transit && !log.Won && campaign.State.FirstSoloRun is { } run)
        {
            var source = campaign.Spec(run.Source).Mark;
            var destination = campaign.Spec(run.Destination).Mark;
            DrawTrimmed($"FIRST SOLO RUN · {source} → {destination} · {run.Units} T {run.Material.ToString().ToUpperInvariant()}",
                398, 283, 624, 13, Ink.Mint);
            DrawTrimmed($"{run.BookedSeconds} S · {run.FuelHops} FUEL HOPS · {run.WaitingSeconds} S WAIT · {run.Margin:+0;-0;0} CR BEFORE WAGES",
                398, 300, 950, 13, Ink.Dim);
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
        if (titleClear) draw.Right($"{remaining} UNFILED · {rewards:N0} CR BASE REWARDS LEFT", 1370, 254, 15, Ink.Dim);
        y = titleClear ? 304 : 320;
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
            var dossier = new Rectangle(388, y - 8, 990, 70);
            if (selectedReward || opened && !claimed) Fill(dossier, Ink.Raised);
            else draw.Rect(dossier.X, dossier.Bottom, dossier.Width, 1, Ink.Line);
            if (selectedReward) Frame(dossier, Ink.Amber);
            draw.Head(charter.Name, 404, y - 3, TextSizeInside(draw.Display, charter.Name, 24, 400, 27), opened ? Ink.Text : Ink.Dim);
            if (i == Campaign.RatificationAward)
            {
                DrawTrimmed("7 connected relays · 5 crewed hulls · 100 t delivered · physical proof",
                    404, y + 22, 740, 14, Ink.Text);
                DrawTrimmed(ratification.Requirement, 404, y + 40, 740, 14, Ink.Dim);
            }
            else DrawCharterRequirement(charter.Requirement, y + 24, opened ? Ink.Text : Ink.Dim);
            // The right-hand column always answers two questions: what it pays, and what to do about it.
            var reward = claimed ? "SETTLED" : earned ? (i == Campaign.WakeAward ? "4 OPTIONS" : "2 OPTIONS") :
                i == Campaign.WakeAward ? $"{charter.Reward:N0} CR BASE" :
                charter.Reward > 0 ? $"{charter.Reward:N0} CR" : "CAMPAIGN";
            draw.Head(reward, 1364 - draw.Display.Measure(reward, 20), y - 3, 20, claimed || !opened ? Ink.Dim : Ink.Text);
            if (claimed || earned || !opened)
                draw.Right(claimed ? "FILED" : earned ? "CHOOSE REWARD" : "LOCKED", 1364, y + 32, 14,
                    claimed ? Ink.Mint : earned ? Ink.Amber : Ink.Dim);
            if (!opened && charter.Prerequisite >= 0 && charter.Prerequisite < Campaign.Charters.Count)
            {
                var prerequisite = Campaign.Charters[charter.Prerequisite];
                var needs = Trim($"Needs {prerequisite.Branch} · {prerequisite.Name}", 330, 14);
                draw.Right(needs, 1160, y + 3, 14, Ink.Dim);
            }
            else if (opened && !earned && CharterReadout(i, log, ratification.HoldSeconds) is { } progress)
            {
                draw.Right($"{progress.Value}/{progress.Target}", 1160, y + 2, 14, Ink.Text);
                Meter(1000, y + 9, 110, 4, progress.Value / (float)progress.Target, Ink.Amber);
            }
            if (opened && !earned && !log.Won) CharterDeskLink(i, y);
            else if (earned && !claimed)
            {
                draw.Right(selectedReward ? "Selected · choose below" : i == Campaign.WakeAward ? "Choose a grant or Wake service" : "Choose a reward",
                    1160, y + 3, 14, Ink.Dim);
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
                DrawTrimmed($"{mode} · {campaign.Spec(completed.First).Name} / {campaign.Spec(completed.Second).Name}",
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
        Fill(box, Ink.Mix(Instrument, tint, .17f));
        draw.Head("The Far Claim ratified", box.Left + 16, box.Top + 8, 24, Ink.Text);
        draw.Text(canFile ? "VICTORY RECORDED · REWARD READY" : "REWARD CLAIMED", box.Left + 16, box.Top + 40, 14, tint);
    }

    private void DrawCharterRequirement(string requirement, int y, Color tint)
    {
        const int size = 14;
        const int width = 740;
        var fit = draw.Body.Fit(requirement, size, width);
        if (fit >= requirement.Length)
        {
            draw.Text(requirement, 404, y, size, tint);
            return;
        }
        var end = requirement.AsSpan(0, fit).LastIndexOf(' ');
        if (end > 0 && !requirement.AsSpan(end + 1).Contains(' '))
            end = requirement.AsSpan(0, draw.Body.Fit(requirement, size, width * .78f)).LastIndexOf(' ');
        if (end > 0) fit = end;
        draw.Text(requirement.AsSpan(0, fit), 404, y - 2, size, tint);
        DrawTrimmed(requirement.AsSpan(fit).TrimStart(), 404, y + 15, width, size, tint);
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
            Control(new(x, 740, 469, 36), deliveryMode ? "PLEDGE FRONTIER DELIVERY" : "PLEDGE RESERVE ENDURANCE",
                () => Apply(new PledgeCorridor(offer.Mode, offer.First, offer.Second)), canChoose,
                progress.CorridorProof?.Offer == offer,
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
        Control(new(670, 733, 340, 34), $"FIRST · {campaign.Spec(draft.First).Name.ToUpperInvariant()}",
            () => charterProofDraft = draft with { First = NextRelay(relays, draft.First, draft.Second) }, true);
        Control(new(1022, 733, 348, 34), $"SECOND · {campaign.Spec(draft.Second).Name.ToUpperInvariant()}",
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

    private string ProofEndpoints(CorridorOffer offer)
    {
        var first = campaign.Spec(offer.First).Name;
        var second = campaign.Spec(offer.Second).Name;
        return offer.Mode == CorridorEvidence.FrontierDelivery ? $"2 cells / {first} → {second}" : $"Recharge {first} and {second}";
    }

    private string DescribeCorridorProof(CorridorProof proof) => proof.Offer.Mode switch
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
        Label($"CHARTER REWARD · {charter.Name.ToUpperInvariant()} · CHOOSE ONE OF {offers.Count}", 398, 718);
        var count = Math.Min(2, offers.Count);
        if (count == 0) return;
        var width = count == 1 ? 978 : 481;
        for (var i = 0; i < count; i++)
        {
            var offer = offers[i];
            var x = 398 + (count == 1 ? 0 : i * 497);
            var card = new Rectangle(x - 3, 741, width, 86);
            Fill(card, Ink.Raised);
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
                    x, 807, width - 16, 13, Ink.Dim);
        }
    }
    private void DrawWakeAwardTray(IReadOnlyList<CharterRewardOffer> grants)
    {
        draw.Rect(394, 711, 978, 1, Ink.Line);
        Label("CASH AT THE WAKE · CHOOSE ONE REWARD", 398, 718);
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
                ? $"{offer.Quantity}T {offer.Material} → {campaign.Spec(buyer).Name}"
                : Catalog.Part(Module.SurveyArray).Effect.ToUpperInvariant());
            DrawTrimmed(detail, x, 790, 237, 13, offer.Blocker is null ? Ink.Dim : Ink.Amber);
            if (offer.Blocker is null)
                DrawTrimmed(offer.Buyer is null ? $"NET {balance:+0;-0;0} CR AFTER GRANT"
                    : $"NET {balance:+0;-0;0} CR · BID {offer.BuyerValue} CR", x, 810, 237, 13, Ink.Dim);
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
            Fill(box, Ink.Raised);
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
        if (milestones.FirstSalvage is { } salvage) outcomes.Add($"SALVAGE {campaign.Spec(salvage.Sector).Mark}");
        if (milestones.FirstAutonomousDelivery is { } delivery) outcomes.Add($"FIRST CREW DELIVERY {campaign.Spec(delivery.Sector).Mark}");
        if (milestones.LastBottleneckResolved is { } bottleneck) outcomes.Add($"PRESSURE CLEARED {campaign.Spec(bottleneck.Sector).Mark}");
        if (milestones.LargestHullLost is { } loss) outcomes.Add($"LARGEST LOSS {Catalog.Ship(loss.Hull).Name}");
        DrawTrimmed(string.Join(" · ", outcomes), 398, 820, 974, 13, Ink.Dim);
    }
}

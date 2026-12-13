using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawCharters()
    {
        Heading("Charter office", "Earned commissions fund the next sortie, ship, or station.");
        Surface(new(38, 218, 311, 625), Ink.Amber);
        Surface(new(366, 218, 1039, 625), Ink.Amber);
        var log = campaign.State.Progress;
        var wakePending = branch == Branch.Passage && (log.Earned & ~log.Settled & (1UL << Campaign.WakeAward)) != 0;
        var compact = log.Won || branch == Branch.Security || wakePending;
        var charterScene = new Rectangle(378, 228, 1015, compact ? 79 : 191);
        Illustration(art.Wake, charterScene, 206);
        var mining = new Rectangle(charterScene.Right - 2 * charterScene.Height, charterScene.Y,
            2 * charterScene.Height, charterScene.Height);
        Illustration(art.Mining, mining, 255);
        draw.HorizGradRect(charterScene, Ink.Background, Color.Transparent);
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
                if ((log.Settled & flag) != 0) filed++;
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
        Label("LARGEST SUPPLIED GROUP", 61, 630, Ink.Amber);
        draw.Head($"{corridor.Connected} / {CorridorClaimGoal} sectors", 61, 654, 32, Ink.Text);
        Segments(61, 694, 265, 7, corridor.Connected / (float)CorridorClaimGoal, Ink.Amber, CorridorClaimGoal);
        DrawTrimmed(log.Won ? $"RECORDED PROOF · HOLD {corridor.Hold}/30"
            : $"{corridor.Supplied}/{corridor.Claims} SUPPLIED · HOLD {corridor.Hold}/30", 61, 713, 265, 14, Ink.Dim);
        Segments(61, 736, 265, 6, corridor.Hold / 30f, Ink.Mint, 15);
        var pending = log.Earned & ~log.Settled;
        var canRedeem = pending != 0;
        var canFile = campaign.CanFileRatification;
        var funding = canRedeem && !canFile ? campaign.QuoteCharterFunding() : default;
        var next = canRedeem && !canFile ? PendingCommission(pending, funding.Reserve, funding.HomeTreasury) : null;
        var action = canFile ? "FILE RATIFICATION" : "REDEEM NEXT AWARD";
        var actionIdentity = next is null ? action : $"{action} · {next.Name}";
        Control(new(61, 760, 265, 48), actionIdentity,
            () =>
            {
                if (canFile) Apply(new FileRatification());
                else RedeemDisplayedCommission(next);
            }, canFile || canRedeem,
            style: log.Won && !canFile ? ControlStyle.Secondary : ControlStyle.Primary, glyph: Mark.Charter,
            visible: action, primaryFocus: canFile || canRedeem);
        if (!canFile && canRedeem)
        {
            DrawTrimmed(next is { } item ? $"{item.Name} · {item.Reward:N0} CR BASE" : "CHARTER FUNDS EXHAUSTED",
                61, 813, 265, 12, Ink.Amber);
            if (funding.Reserve == 0 && funding.HomeTreasury > 0)
                DrawTrimmed($"HOME BACKING {funding.HomeTreasury:N0} CR", 61, 829, 265, 11, Ink.Dim);
        }
        DrawMark(BranchMarks[(int)branch], new(416, 264), 14, Ink.Amber);
        draw.Head(branch.ToString(), 441, 244, 36, Ink.Text);
        if (log.Won) DrawRatificationSeal(canFile);
        if (branch == Branch.Security)
            Label(log.Won ? "Recorded proof qualified. Current claims are shown at left." :
                Trim(corridor.Status, 971, 15), 398, 288, Ink.Mint);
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
            var claimed = (log.Settled & mask) != 0;
            var earned = (log.Earned & mask) != 0 || i == 22 && canFile;
            var opened = earned || charter.IsPrerequisiteSatisfied(log.Earned);
            var tint = claimed ? Ink.Mint : earned ? Ink.Amber : opened ? Cyan : Ink.Dim;
            var dossier = new Rectangle(394, y - 8, 978, 71);
            CutFill(dossier, 6, Ink.Mix(Instrument, tint, opened && !claimed ? .19f : .035f));
            CutOutline(dossier, 6, Ink.Alpha(tint, opened && !claimed ? 194 : 55));
            DrawMark(claimed ? Mark.Check : opened ? BranchMarks[(int)branch] : Mark.Lock, new(421, y + 23), 12, tint);
            draw.Head(charter.Name, 450, y - 1, 27, opened ? Ink.Text : Ink.Dim);
            DrawCharterRequirement(charter.Requirement, y + 28);
            StatusTag(claimed ? "FILED" : earned ? "READY TO FILE" : opened ? "OPEN" : "LOCKED",
                new(1195, y, 160, 26), tint, claimed ? Mark.Check : opened ? Mark.None : Mark.Lock);
            var reward = i == Campaign.WakeAward ? $"{charter.Reward:N0} CR BASE" :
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
            else if (opened && !earned && CharterReadout(i, log) is { } progress)
            {
                draw.Right($"{progress.Value}/{progress.Target}", 1170, y + 1, 12, Cyan);
                Segments(1058, y + 22, 112, 5, progress.Value / (float)progress.Target, Cyan, 10);
            }
            y += 78;
        }
        if (log.Won)
        {
            if (log.CorridorProof is { Offer: var completed })
            {
                var mode = completed.Mode == CorridorEvidence.ReserveEndurance ? "RESERVE ENDURANCE" : "FRONTIER DELIVERY";
                DrawTrimmed($"{mode} · {Catalog.Sector(completed.First).Name} / {Catalog.Sector(completed.Second).Name}",
                    398, 770, 974, 15, Ink.Mint);
            }
            Label(canFile ? "PHYSICAL PROOF COMPLETE · FILE THE CHARTER" :
                "RATIFICATION FILED · FLIGHT OPERATIONS REMAIN OPEN", 398, 797, canFile ? Ink.Amber : Ink.Mint);
        }
        else if (wakePending)
            DrawWakeAward();
        else if (branch == Branch.Security) DrawCorridorProof();
    }

    private void RedeemDisplayedCommission(Charter? displayed)
    {
        var progress = campaign.State.Progress;
        var funding = campaign.QuoteCharterFunding();
        var pending = PendingCommission(progress.Earned & ~progress.Settled, funding.Reserve, funding.HomeTreasury);
        if (pending == displayed) Apply(new ClaimContract());
        else Toast("Another charter is ready. Review the next award before filing.", false);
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
        draw.Head(canFile ? "Ratification ready" : "The Far Claim ratified", box.Left + 63, box.Top + 8, 29, Ink.Text);
        draw.Text(canFile ? "PROOF QUALIFIED" : "CORRIDOR CHARTER SEALED", box.Left + 65, box.Top + 44, 13, tint);
    }

    private void DrawCharterRequirement(string requirement, int y)
    {
        const float size = 19;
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
        DrawTrimmed(requirement.AsSpan(fit).TrimStart(), 450, y + 17, width, size, Ink.Text);
    }

    private static (int Value, int Target)? CharterReadout(int charter, Ledger log) => charter switch
    {
        0 => (log.Surveyed, 1), 1 => (log.Collected, 8), Campaign.WakeAward => (log.Sold, Campaign.FirstSaleTons),
        3 => (log.Refit, 1), 8 => (log.Delivered, 18), 9 => (log.HaulDeliveries, 4), 10 => (log.TradeProfit, 500),
        11 => (log.Delivered, 210), 12 => (log.Smelted, 6), 19 => (log.Treaties, 1), 22 => (log.CampaignHolds, 30),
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
        var x = 398;
        foreach (var offer in new[] { lot, endurance })
        {
            var deliveryMode = offer.Mode == CorridorEvidence.FrontierDelivery;
            CutFill(new(x - 2, 732, 473, 75), 6, Ink.Mix(Instrument, Ink.Amber, .08f));
            Control(new(x, 740, 469, 36), deliveryMode ? "PLEDGE FRONTIER DELIVERY" : "PLEDGE RESERVE ENDURANCE",
                () => Apply(new PledgeCorridor(offer.Mode, offer.First, offer.Second)), canChoose,
                progress.CorridorProof?.Offer == offer, ControlStyle.Tab, deliveryMode ? Mark.Haul : Mark.Relay);
            Label(ProofEndpoints(offer), x, 783);
            x += 497;
        }
        if (progress.CorridorProof is { } proof)
        {
            var (description, tint) = CorridorProofStatus(proof);
            DrawTrimmed($"PLEDGED · {ProofEndpoints(proof.Offer)} · {description}", 398, 816, 974, 13, tint);
        }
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

    private void DrawWakeAward()
    {
        draw.Rect(394, 711, 978, 1, Ink.Line);
        Label("CASH AT THE WAKE · CHOOSE HOW TO FILE", 398, 721, Ink.Amber);
        var x = 398;
        foreach (var use in Enum.GetValues<AwardUse>())
        {
            var offer = campaign.QuoteWakeAward(use);
            var caption = use switch
            {
                AwardUse.Cash => $"TAKE {offer.Payout} CR",
                AwardUse.SurveyArray => "FIT FAR-FIELD ARRAY",
                _ => "BUY SPOT FREIGHT"
            };
            CutFill(new(x - 3, 740, 318, 85), 7, Ink.Mix(Instrument, Ink.Amber, .08f));
            var icon = use == AwardUse.Cash ? Mark.Credits : use == AwardUse.SurveyArray ? Mark.Scanner : Mark.Haul;
            Control(new(x, 747, 312, 33), caption, () => Apply(new FileCharter(Campaign.WakeAward, use, offer.Terms)),
                offer.Blocker is null, use == AwardUse.Cash, use == AwardUse.Cash ? ControlStyle.Primary : ControlStyle.Tab, icon);
            if (offer.Blocker is { } blocker)
            {
                var count = draw.Mono.Fit(blocker, 13, 308);
                var line = blocker.AsSpan();
                if (count < line.Length)
                {
                    var gap = line[..count].LastIndexOf(' ');
                    if (gap > 0) count = gap;
                    draw.Text(line[count..].TrimStart(), x, 805, 13, Ink.Amber);
                }
                draw.Text(line[..count], x, 786, 13, Ink.Amber);
            }
            else
            {
                var remainder = campaign.Credits + offer.Payout - offer.Cost;
                var detail = use switch
                {
                    AwardUse.Cash => $"{remainder} cr after filing",
                    AwardUse.SurveyArray => $"{offer.Cost} cr after trade-in",
                    _ => $"{offer.Quantity} t {Campaign.MaterialName(offer.Material!.Value)} · {offer.Cost} cr"
                };
                draw.Text(detail, x, 786, 13, Ink.Dim);
                if (use == AwardUse.SurveyArray)
                    draw.Text($"{offer.Discount} cr discount · {remainder} cr left", x, 805, 13, Ink.Dim);
                else if (offer.Buyer is { } buyer)
                    draw.Text($"{Catalog.Sector(buyer).Name} bids {offer.BuyerValue} cr", x, 805, 13, Ink.Dim);
            }
            x += 331;
        }
    }
}

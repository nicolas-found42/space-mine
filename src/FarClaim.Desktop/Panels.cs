// Panels.cs: top bar, shared widgets, charter office, handbook and fleet panel.
// Was shallow: Trim guessed length from the width of "W"; charter masks shifted past 64 bits; a disabled autosave
// (after an unreadable save) was invisible once its toast expired.
// Now: Trim cuts at the measured glyph boundary (AtlasFont.Fit); charters beyond bit 63 are not shown rather than
// aliased; the handbook shows seconds to the next autosave, or that autosave is off and how to restore it.
// Behaviour changes: trimmed labels may keep one or two more characters; one new handbook line.
// Left out: reasons on disabled buttons (Button's signature has no slot for them).
using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawTop()
    {
        draw.GradRect(0, 0, Width, 84, Ink.PanelTop, Ink.Background);
        draw.Rect(0, 83, Width, 1, Ink.Border);
        draw.HorizGradRect(new(0, 82, 420, 2), Ink.Alpha(Ink.Amber, 130), Color.Transparent);
        draw.Glow(new(50, 42), 54, Ink.Alpha(Ink.Amber, 48));
        Glyph(Banner.Freehold, new(50, 42), 13, Ink.Amber);
        draw.Head("FAR CLAIM", 76, 22, 44, Ink.Shadow);
        draw.Head("FAR CLAIM", 75, 20, 44, Ink.Text);
        var items = new (Deck Deck, string Label, int Width)[]
        {
            (Deck.Cockpit, "PILOT F1", 104), (Deck.Atlas, "ATLAS TAB", 116), (Deck.Fleet, "FLEET F2", 104),
            (Deck.Station, "STATION F4", 124), (Deck.Charter, "CHARTERS F3", 134), (Deck.Command, "COMMAND F6", 138)
        };
        var x = 330;
        foreach (var item in items)
        {
            var current = item.Deck;
            TabButton(new(x, 22, item.Width, 39), item.Label, () =>
            {
                if (current == Deck.Station) selectedSector = campaign.Flagship.Sector;
                Navigate(current);
            }, true, deck == current);
            x += item.Width + 8;
        }
        draw.Card(new(1134, 15, 208, 54), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 2);
        draw.Right($"{campaign.Credits:N0} CR", 1332, 22, 22, Ink.Amber);
        draw.Right($"{Catalog.Sector(campaign.Flagship.Sector).Mark} / CYCLE {campaign.State.Tick / 60:0000}", 1332, 49, 13, Ink.Dim);
        Button(new(1350, 22, 58, 40), "F10", () => Navigate(Deck.Help), true, deck == Deck.Help);
    }

    private void DrawDeck()
    {
        var opacity = reducedMotion ? 232 : (int)MathHelper.SmoothStep(190, 232, deckBlend);
        var top = deck == Deck.Recovery ? 0 : 84;
        draw.Box(new(0, top, Width, Height - top), Ink.Alpha(Ink.Background, opacity));
        draw.Vignette(Width, Height, Ink.Alpha(Color.White, 160));
        switch (deck)
        {
            case Deck.Atlas: DrawAtlas(); break;
            case Deck.Fleet: DrawFleet(); break;
            case Deck.Station: DrawServices(); break;
            case Deck.Charter: DrawCharters(); break;
            case Deck.Command: DrawCommandDeck(); break;
            case Deck.Help: DrawHelp(); break;
            case Deck.Recovery: DrawRecovery(); break;
        }
    }

    private void DrawRecovery()
    {
        if (campaign.State.Progress.LastRecovery is not { } recovery) return;
        var loss = Catalog.Sector(recovery.LostAt).Name;
        var refuge = Catalog.Sector(recovery.Refuge).Name;
        var panel = new Rectangle(359, 235, 722, 458);
        RectPanel(panel);
        draw.Card(new(panel.X + 20, panel.Y + 18, panel.Width - 40, 26), Ink.Alpha(Ink.Red, 42), Ink.Inset, Ink.Alpha(Ink.Red, 150), Ink.Red, 4);
        draw.HazardStrip(new(panel.X + 24, panel.Y + 19, panel.Width - 48, 24), Ink.Alpha(Ink.Red, 110));
        draw.Text("EMERGENCY TELEMETRY · DISTRESS TUG", 392, 258, 13, Ink.Text);
        draw.Head(Trim($"{recovery.LostShip} was lost", 621, 40), 400, 304, 40, Ink.Text);
        draw.KpiTile(new(400, 368, 308, 62), "LAST KNOWN SECTOR", loss.ToUpperInvariant(), Ink.Red);
        draw.KpiTile(new(724, 368, 314, 62), "CARGO ABOARD AT LOSS", $"{recovery.CargoAboard:N0} T", Ink.Amber);
        draw.SectionRule(400, 454, 638, "SAFE HARBOR TRANSFER", Ink.Mint);
        draw.Head(refuge, 401, 482, 34, Ink.Text);
        draw.Card(new(400, 534, 638, 44), Ink.CardTop, Ink.Inset, Ink.Alpha(Ink.Mint, 130), Ink.Mint, 3);
        Label($"LOANER WREN READY · TREASURY {campaign.Credits:N0} CR", 416, 548, Ink.Mint);
        Button(new(403, 611, 633, 42), campaign.Flagship.Docked ? "GO TO STATION [ENTER]" : "RETURN TO FLIGHT [ENTER]",
            AcceptRecovery, selected: true);
    }

    private void DrawToast()
    {
        if (toastSeconds <= 0) return;
        var box = ToastBounds();
        var accent = toastGood ? Ink.Mint : Ink.Red;
        draw.Box(new(box.X + 2, box.Y + 3, box.Width, box.Height), Ink.Shadow);
        draw.GradRect(box, Ink.CardTop, Ink.Inset);
        draw.Outline(box, Ink.Alpha(accent, toastGood ? 145 : 210));
        draw.Rect(box.X + 1, box.Y + 1, 3, Math.Max(0, box.Height - 2), accent);
        draw.CornerBrackets(box, accent, 6, 1);
        draw.Center(Trim(toast, box.Width - 28, 17), new(box.Center.X + 1, box.Center.Y - 8), 17, toastGood ? Ink.Text : Ink.Red);
    }

    private Rectangle ToastBounds()
    {
        var width = Math.Clamp((int)MathF.Ceiling(draw.Mono.Measure(toast, 17)) + 54, 282, Width - 76);
        return deck == Deck.Cockpit
            ? new((Width - width) / 2, 705, width, 25)
            : new((Width - width) / 2, 852, width, 36);
    }

    private void RectPanel(Rectangle rect) =>
        draw.BevelPanel(rect, Ink.PanelTop, Ink.PanelBottom, Ink.Border, Ink.BorderBright, corners: true, grid: true, shadow: true);

    private void Button(Rectangle box, string label, Action action, bool enabled = true, bool selected = false)
    {
        var hover = box.Contains(cursor.ToPoint());
        var keyed = HasKeyboardFocus(box, label);
        var activeLift = enabled && (hover || keyed);
        var top = selected ? Ink.AmberFillTop : activeLift ? Ink.CyanFillTop : enabled ? Ink.BtnFillTop : Ink.Inset;
        var bottom = selected ? Ink.AmberFillBottom : activeLift ? Ink.CyanFillBottom : enabled ? Ink.BtnFillBottom : Ink.Inset;
        var border = keyed && enabled ? Ink.Text : selected ? Ink.Amber : activeLift ? Ink.Cyan : enabled ? Ink.BorderBright : Ink.Alpha(Ink.Border, 130);
        var tone = !enabled ? Ink.Faint : selected ? Ink.Amber : activeLift ? Ink.Text : Ink.Dim;

        if (enabled || selected)
        {
            draw.GradRect(box, top, bottom);
            draw.Rect(box.X + 1, box.Y + 1, Math.Max(0, box.Width - 2), 1,
                selected ? Ink.Alpha(Ink.Amber, 95) : activeLift ? Ink.Alpha(Ink.Cyan, 85) : Ink.Bevel);
            if (selected) draw.Rect(box.X + 1, box.Y + 1, 3, Math.Max(0, box.Height - 2), Ink.Amber);
        }
        else draw.Box(box, Ink.Inset);

        draw.Outline(box, border);
        if (selected || activeLift) draw.CornerBrackets(box, selected ? Ink.Amber : Ink.Text, 5, 1);
        draw.Center(Trim(label, box.Width - 12, 15), new(box.Center.X, box.Center.Y - 8), 15, tone);
        nextHotspots.Add(new(box, label, action, enabled));
    }

    private void TabButton(Rectangle box, string label, Action action, bool enabled = true, bool selected = false)
    {
        var hover = box.Contains(cursor.ToPoint());
        var keyed = HasKeyboardFocus(box, label);
        var activeLift = enabled && (hover || keyed);
        var top = selected ? Ink.AmberFillTop : activeLift ? Ink.CyanFillTop : Ink.CardBottom;
        var bottom = selected ? Ink.AmberFillBottom : activeLift ? Ink.CyanFillBottom : Ink.Inset;
        var border = keyed && enabled ? Ink.Text : selected ? Ink.Alpha(Ink.Amber, 210) : activeLift ? Ink.Cyan : Ink.Border;
        var tone = !enabled ? Ink.Faint : selected ? Ink.Text : activeLift ? Ink.Text : Ink.Dim;

        draw.GradRect(box, top, bottom);
        draw.Outline(box, border);
        if (selected)
        {
            draw.Rect(box.X + 1, box.Y + 1, Math.Max(0, box.Width - 2), 1, Ink.Alpha(Ink.Amber, 110));
            draw.Rect(box.X + 2, box.Bottom - 3, Math.Max(0, box.Width - 4), 2, Ink.Amber);
        }
        else if (activeLift)
        {
            draw.Rect(box.X + 2, box.Bottom - 2, Math.Max(0, box.Width - 4), 1, Ink.Cyan);
        }
        draw.Center(Trim(label, box.Width - 10, 15), new(box.Center.X, box.Center.Y - 8), 15, tone);
        nextHotspots.Add(new(box, label, action, enabled));
    }

    private void Heading(string title, string caption)
    {
        draw.Rect(38, 120, 4, 46, Ink.Amber);
        draw.Head(title, 52, 112, 52, Ink.Text);
        draw.Text(caption, 53, 176, 16, Ink.Dim);
    }

    private void Label(string text, float x, float y, Color? color = null) => draw.Text(text, x, y, 15, color ?? Ink.Dim);

    private string Trim(string text, float width, float size)
    {
        if (draw.Mono.Measure(text, size) <= width) return text;
        var length = Math.Max(1, draw.Mono.Fit(text, size, width - draw.Mono.Measure("…", size)));
        return text[..Math.Min(length, text.Length)] + "…";
    }

    private void Glyph(Banner banner, Vector2 point, float radius, Color color)
    {
        switch (banner)
        {
            case Banner.Freehold:
                draw.Line(point + new Vector2(-radius, -radius * .77f), point, color, Math.Max(1.7f, radius / 4.8f));
                draw.Line(point, point + new Vector2(-radius, radius * .77f), color, Math.Max(1.7f, radius / 4.8f));
                draw.Line(point + new Vector2(0, -radius * .77f), point + new Vector2(radius, 0), color, Math.Max(1.7f, radius / 4.8f));
                draw.Line(point + new Vector2(radius, 0), point + new Vector2(0, radius * .77f), color, Math.Max(1.7f, radius / 4.8f));
                break;
            case Banner.Meridian:
                draw.Line(point + new Vector2(0, -radius), point + new Vector2(0, radius), color, 2);
                for (var i = -1; i <= 1; i++)
                    draw.Line(point + new Vector2(-radius, i * radius * .65f), point + new Vector2(radius, i * radius * .65f), color, 2);
                break;
            case Banner.Cinder:
                draw.Line(point + new Vector2(-radius, radius), point + new Vector2(0, -radius), color, 2.3f);
                draw.Line(point + new Vector2(0, -radius), point + new Vector2(radius, radius), color, 2.3f);
                draw.Line(point + new Vector2(-radius, radius), point + new Vector2(radius, radius), color, 2.3f);
                break;
            case Banner.Vesper:
                draw.Circle(point, radius, color, 2, 24);
                draw.Circle(point, radius * .45f, color, 1.4f, 12);
                break;
        }
    }

    private void DrawCharters()
    {
        Heading("Charter office", "Earned commissions fund the next sortie, ship, or station.");
        RectPanel(new(38, 218, 311, 625));
        RectPanel(new(366, 218, 1039, 625));
        draw.SectionRule(60, 234, 267, "BRANCHES", Ink.Amber);
        var branches = Enum.GetValues<Branch>();
        var y = 257;
        foreach (var item in branches)
        {
            var current = item;
            Button(new(60, y, 267, 46), item.ToString().ToUpperInvariant(), () => branch = current, true, branch == item);
            y += 55;
        }
        var corridor = campaign.AssessCorridor();
        draw.Card(new(60, 616, 267, 128), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
        Label("CORRIDOR CONTROL", 72, 626, Ink.Amber);
        draw.Head($"{corridor.Connected} / 7 sectors", 72, 646, 30, Ink.Text);
        draw.SegmentedBar(72, 681, 243, 6, corridor.Connected / 7f, corridor.Connected >= 7 ? Ink.Mint : Ink.Amber, Ink.Line, 7);
        Label($"{corridor.Supplied}/{corridor.Claims} supplied", 72, 694, Ink.Dim);
        draw.Right($"{corridor.Hold}/30 hold", 315, 694, 14, corridor.Hold >= 30 ? Ink.Mint : Ink.Dim);
        draw.SegmentedBar(72, 718, 243, 5, corridor.Hold / 30f, corridor.Hold >= 30 ? Ink.Mint : Ink.Cyan, Ink.Line, 10);
        var log = campaign.State.Progress;
        var canRedeem = (log.Earned & ~log.Settled) != 0;
        var canFile = campaign.CanFileRatification;
        Button(new(61, 760, 265, 48), canFile ? "FILE RATIFICATION" : "REDEEM NEXT AWARD",
            () => Apply(canFile ? new FileRatification() : new ClaimContract()), canFile || canRedeem, canFile || canRedeem);
        if (!canFile && canRedeem && campaign.QuoteCharterFunding() is { Reserve: 0 } funding)
            DrawTrimmed(funding.HomeTreasury > 0 ? $"HOME BACKING {funding.HomeTreasury:N0} CR" : "CHARTER FUNDS EXHAUSTED",
                61, 819, 265, 13, Ink.Amber);
        draw.Head(branch.ToString(), 395, 238, 36, Ink.Text);
        if (branch == Branch.Security)
        {
            draw.BadgeRight(1372, 246, "ENDGAME CORRIDOR", Ink.Mint, true);
            Label(Trim(corridor.Status, 971, 15), 398, 282, Ink.Mint);
        }
        else draw.SectionRule(395, 283, 977, "COMMISSIONS", Ink.Dim);
        y = 314;
        for (var i = 0; i < Campaign.Charters.Count; i++)
        {
            var charter = Campaign.Charters[i];
            if (charter.Branch != branch) continue;
            if (i >= 64) break; // award masks are 64 bits wide; a shift past that would alias charter 0
            var mask = 1UL << i;
            var claimed = (log.Settled & mask) != 0;
            var earned = (log.Earned & mask) != 0;
            var opened = charter.Prerequisite == -1 || (log.Earned & (1UL << charter.Prerequisite)) != 0;
            var tint = claimed ? Ink.Mint : earned ? Ink.Amber : opened ? Ink.Cyan : Ink.Faint;
            var cardRect = new Rectangle(394, y, 978, 68);
            draw.Card(cardRect, earned ? Ink.AmberFillBottom : Ink.CardTop, Ink.CardBottom,
                earned ? Ink.Alpha(Ink.Amber, 165) : Ink.Border, tint, 3);
            draw.Head(charter.Name, 408, y + 6, 26, opened ? Ink.Text : Ink.Dim);
            Label(charter.Requirement, 408, y + 40, opened ? Ink.Dim : Ink.Faint);
            var statusTag = claimed ? "FILED" : earned ? "EARNED" : opened ? "OPEN" : "LOCKED";
            draw.BadgeRight(1358, y + 8, statusTag, tint, earned || claimed);
            var reward = i == Campaign.WakeAward ? $"{charter.Reward:N0} CR BASE" :
                charter.Reward > 0 ? $"{charter.Reward:N0} CR" : "CAMPAIGN";
            draw.Right(reward, 1358, y + 40, 15, earned ? Ink.Amber : tint);
            y += 76;
        }
        if (log.Won)
        {
            draw.Card(new(394, 756, 978, 66), Ink.CardTop, Ink.Inset, Ink.Amber, Ink.Mint, 4);
            if (log.CorridorProof is { Offer: var completed })
            {
                var mode = completed.Mode == CorridorEvidence.ReserveEndurance ? "RESERVE ENDURANCE" : "FRONTIER DELIVERY";
                DrawTrimmed($"{mode} · {Catalog.Sector(completed.First).Name} / {Catalog.Sector(completed.Second).Name}",
                    408, 768, 946, 15, Ink.Mint);
            }
            Label("THE FAR CLAIM RATIFIED / KEEP FLYING", 408, 795, Ink.Amber);
        }
        else if (branch == Branch.Passage && (log.Earned & ~log.Settled & (1UL << Campaign.WakeAward)) != 0)
            DrawWakeAward();
        else if (branch == Branch.Security) DrawCorridorProof();
    }

    private void DrawCorridorProof()
    {
        var progress = campaign.State.Progress;
        var canChoose = campaign.CanPledgeCorridorProof();
        var delivery = campaign.QuoteCorridorProof(CorridorEvidence.FrontierDelivery);
        var reserves = campaign.QuoteCorridorProof(CorridorEvidence.ReserveEndurance);
        draw.SectionRule(394, 710, 978, "CORRIDOR VERIFICATION PROOF", Ink.Amber);
        if (!canChoose || delivery is not { } lot || reserves is not { } endurance)
        {
            if (progress.CorridorProof is { } retained)
            {
                draw.Card(new(394, 738, 978, 72), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Mint, 3);
                Label($"PLEDGED · {ProofEndpoints(retained.Offer)}", 410, 750, Ink.Text);
                var (description, tint) = CorridorProofStatus(retained);
                Label(description, 410, 779, tint);
            }
            return;
        }
        var x = 398;
        foreach (var offer in new[] { lot, endurance })
        {
            var deliveryMode = offer.Mode == CorridorEvidence.FrontierDelivery;
            Button(new(x, 740, 469, 36), deliveryMode ? "PLEDGE FRONTIER DELIVERY" : "PLEDGE RESERVE ENDURANCE",
                () => Apply(new PledgeCorridor(offer.Mode, offer.First, offer.Second)), canChoose,
                progress.CorridorProof?.Offer == offer);
            Label(ProofEndpoints(offer), x, 783, Ink.Dim);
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
        draw.SectionRule(394, 712, 978, "CASH AT THE WAKE · CHOOSE HOW TO FILE", Ink.Amber);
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
            Button(new(x, 747, 312, 33), caption, () => Apply(new FileCharter(Campaign.WakeAward, use, offer.Terms)),
                offer.Blocker is null, use == AwardUse.Cash);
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

    private void DrawHelp()
    {
        Heading("Pilot handbook", "The campaign pauses while this panel is open.");
        RectPanel(new(38, 218, 775, 583));
        RectPanel(new(830, 218, 574, 583));
        draw.Head("Flight and command", 65, 240, 34, Ink.Text);
        draw.SectionRule(65, 281, 720, "CONTROL BINDINGS", Ink.Amber);
        var controls = new (string Key, string Text)[]
        {
            ("W / UP", "Thrust · release to coast"),
            ("A D / LEFT RIGHT", "Rotate the hull"),
            ("SPACE / S / DOWN", "Brake and settle for docking"),
            ("Q", "Survey nearby rock and reveal better yields"),
            ("R / LEFT MOUSE", "Cut aligned rock · fly near debris to collect"),
            ("F / RIGHT MOUSE", "Fire on hostile craft"),
            ("Z", "Cut slowly to recover scanned trace minerals"),
            ("SHIFT", "Turn toward cursor while held"),
            ("E", "Dock or release clamps"),
            ("C / J", "Lock nearest gate / jump within its ring"),
            ("WHEEL / TAB", "Zoom / sector atlas"),
            ("F2 / F3 / F4", "Fleet / charters / dock services"),
            ("F5 / F8", "Save / restore campaign")
        };
        var row = 304;
        for (var i = 0; i < controls.Length; i++)
        {
            var entry = controls[i];
            if (i % 2 == 0) draw.Box(new(62, row - 3, 726, 31), Ink.Alpha(Ink.CardTop, 110));
            draw.Keycap(68, row + 1, entry.Key, Ink.Amber, 40f);
            Label(entry.Text, 275, row + 4, Ink.Text);
            row += 35;
        }
        draw.Head("Flight settings", 855, 240, 34, Ink.Text);
        draw.SectionRule(855, 281, 521, "ACCESSIBILITY & AUDIO", Ink.Cyan);
        Button(new(857, 305, 519, 45), reducedMotion ? "REDUCED MOTION ON" : "REDUCED MOTION OFF", () => reducedMotion = !reducedMotion, true, reducedMotion);
        Button(new(857, 367, 519, 45), mouseSteering ? "CURSOR STEERING ON" : "CURSOR STEERING OFF", () => mouseSteering = !mouseSteering, true, mouseSteering);
        Button(new(857, 429, 519, 45), muted ? "SOUND MUTED" : "SOUND ON", () => muted = !muted, true, !muted);
        Button(new(857, 491, 252, 43), $"DRIVE {audio.DriveLevel:P0}", () => audio.DriveLevel = NextMixLevel(audio.DriveLevel));
        Button(new(1124, 491, 252, 43), $"AMBIENCE {audio.BedLevel:P0}", () => audio.BedLevel = NextMixLevel(audio.BedLevel));
        draw.Card(new(857, 550, 519, 64), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Cyan, 2);
        Label("Up/Down steps through controls.", 870, 560, Ink.Dim);
        Label("Left/Right moves across a row. Enter selects.", 870, 586, Ink.Dim);
        var storage = saveProtection switch
        {
            SaveProtection.Unreadable => "AUTO SAVE OFF · F5 REPLACES THE UNREADABLE SAVE",
            SaveProtection.NewerVersion => "AUTO SAVE OFF · CAMPAIGN NEEDS A NEWER BUILD",
            _ => $"AUTO SAVE IN {Math.Max(0, 90 - autosave):0} s  ·  F5 SAVES NOW"
        };
        var saveColor = saveProtection == SaveProtection.None ? Ink.Mint : Ink.Red;
        draw.Card(new(857, 628, 519, 46), Ink.CardTop, Ink.Inset, Ink.Border, saveColor, 3);
        Label(Trim(storage, 490, 14), 870, 642, saveProtection == SaveProtection.None ? Ink.Dim : Ink.Red);
        draw.SectionRule(857, 691, 519, "RETURN TO BRIDGE", Ink.Amber);
        Button(new(857, 717, 519, 45), "BACK TO PILOT [ESC]", () => Navigate(Deck.Cockpit), true, true);
    }

    private static float NextMixLevel(float level) => level >= 1 ? .55f : level > 0 ? 0 : 1;

    private void DrawFleet()
    {
        var fleet = OwnedFleet();
        var maxOffset = Math.Max(0, fleet.Length - FleetVisibleRows);
        fleetOffset = Math.Clamp(fleetOffset, 0, maxOffset);
        var ship = campaign.Find(selectedShip);
        if (ship is null || !ship.Alive || ship.Banner != Banner.Freehold) { ship = campaign.Flagship; SelectShip(ship); }
        Heading("Fleet operations", $"{fleet.Length} commissioned · {fleet.Count(value => value.Crew >= value.RequiredCrew)} crewed · {campaign.State.Progress.Delivered} t delivered");
        RectPanel(new(38, 218, 400, 625));
        RectPanel(new(455, 218, 950, 625));
        draw.Head("Active registry", 59, 240, 34, Ink.Text);
        draw.SectionRule(59, 281, 360, $"{fleet.Length} SHIPS", Ink.Amber);
        var y = 304;
        foreach (var item in fleet.Skip(fleetOffset).Take(FleetVisibleRows))
        {
            var next = item;
            var flag = item.Id == campaign.State.Flagship ? " / HELM" : $" / {item.Crew}/{item.RequiredCrew}";
            var rowBox = new Rectangle(59, y, 360, 43);
            Button(rowBox, item.Name.ToUpperInvariant() + flag, () => SelectShip(next), true, item.Id == ship.Id);
            var pipColor = item.Id == campaign.State.Flagship ? Ink.Amber
                : item.Voyage == Voyage.Waiting || item.HitPoints < item.MaximumHull * 0.5f ? Ink.Red
                : item.Order.Duty == Duty.Standby ? Ink.Faint : Ink.Mint;
            draw.Rect(rowBox.X + 7, rowBox.Y + 13, 3, rowBox.Height - 26, pipColor);
            y += 47;
        }
        if (maxOffset > 0)
        {
            Button(new(59, 788, 172, 35), "PREVIOUS", () => fleetOffset = Math.Max(0, fleetOffset - 7), fleetOffset > 0);
            Button(new(241, 788, 177, 35), "MORE", () => fleetOffset = Math.Min(maxOffset, fleetOffset + 7), fleetOffset < maxOffset);
        }

        var owner = ship.Id == campaign.State.Flagship;
        var repair = campaign.QuoteRepair(ship);
        if (showCrewPostings && !owner)
        {
            DrawCrewPostings(ship);
            return;
        }
        draw.Head(ship.Name, 485, 240, 40, Ink.Text);
        var bay = new Rectangle(1218, 242, 152, 136);
        draw.Card(bay, Ink.Inset, Ink.PanelBottom, Ink.Border);
        draw.CornerBrackets(bay, Ink.Amber, 7, 1);
        draw.Glow(new(1294, 310), 124, Ink.Alpha(Ink.Amber, 42));
        draw.Sprite(art.Ship(ship.Banner, ship.Hull), new(1294, 310), 128, 128, -.2f, Color.White);
        Label($"{Catalog.Ship(ship.Hull).Name.ToUpperInvariant()}  /  {Catalog.Sector(ship.Sector).Name}", 489, 294, Ink.Amber);
        if (!owner)
        {
            Button(new(922, 244, 284, 34), "REGIONAL POSTINGS", () => showCrewPostings = true,
                campaign.State.Progress.Delivered >= 18 || ship.Posting is not null);
            var withdrawal = ship.Withdrawal;
            if (withdrawal is { Phase: WithdrawalPhase.AtYard })
            {
                var resume = campaign.CanResumeDuty(ship);
                Button(new(922, 297, 284, 34), resume ? "RESUME STANDING ORDER" : "RELEASE TO STANDBY",
                    () => Apply(new ResumeDuty(ship.Id, !resume)), ship.HitPoints >= .9f * ship.MaximumHull, resume);
            }
            else if ((withdrawal is null || withdrawal.Phase == WithdrawalPhase.YardLost) && campaign.FindWithdrawalYard(ship) is { } yard)
                Button(new(922, 297, 284, 34), $"WITHDRAW TO {Catalog.Sector(yard).Mark}",
                    () => Apply(new Withdraw(ship.Id, yard)), ship.Crew >= ship.RequiredCrew);
        }
        var peaceBlocker = campaign.AssaultAwaitingWar(ship);
        var status = peaceBlocker is { } atPeace
            ? $"Staged for assault · {Catalog.Faction(atPeace).Name} is at peace" : ship.Status;
        Label(Trim(status, 710, 16), 489, 326, peaceBlocker is not null ? Ink.Amber : ship.Voyage == Voyage.Waiting ? Ink.Red : Ink.Text);

        draw.KpiTile(new(489, 354, 172, 52), "CREW COMPLEMENT", $"{ship.Crew}/{ship.RequiredCrew}",
            ship.Crew >= ship.RequiredCrew ? Ink.Mint : Ink.Amber, (float)ship.Crew / Math.Max(1, ship.RequiredCrew),
            ship.Crew >= ship.RequiredCrew ? Ink.Mint : Ink.Amber);
        draw.KpiTile(new(669, 354, 172, 52), "FUEL RESERVE", $"{ship.Fuel} HOPS",
            ship.Fuel <= 1 ? Ink.Red : Ink.Text, Math.Clamp(ship.Fuel / 12f, 0f, 1f), ship.Fuel <= 1 ? Ink.Red : Ink.Cyan);
        draw.KpiTile(new(849, 354, 172, 52), "CARGO HOLD", $"{ship.Cargo.Total}/{ship.Capacity} T",
            Ink.Text, (float)ship.Cargo.Total / Math.Max(1, ship.Capacity), Ink.Amber);
        var hullRatio = ship.HitPoints / Math.Max(1f, ship.MaximumHull);
        draw.KpiTile(new(1029, 354, 172, 52), "HULL INTEGRITY", $"{ship.HitPoints:0}/{ship.MaximumHull}",
            hullRatio < 0.5f ? Ink.Red : Ink.Mint, hullRatio, hullRatio < 0.5f ? Ink.Red : Ink.Mint);

        Label($"DELIVERIES {ship.Deliveries}  ·  DELIVERED {ship.TonsDelivered} T  ·  MARGIN {ship.LifetimeMargin:N0} CR", 489, 413, Ink.Dim);
        string? note = null;
        var noteColor = Ink.Mint;
        if (ship.Withdrawal is { Phase: WithdrawalPhase.AtYard } && ship.HitPoints < ship.MaximumHull && repair.Blocker is { } reason)
        {
            note = reason;
            noteColor = Ink.Amber;
        }
        else if (ship.Shipment is { } itemShipment)
            note = $"RESERVED {itemShipment.Units} T → {Catalog.Sector(itemShipment.Destination).Name}   {itemShipment.Payout:N0} CR";
        else if (ship.Freight is { } contract)
            note = $"CONTRACT {contract.Id.Value} · {contract.Terms.Units} T → {Catalog.Sector(contract.Terms.Destination).Name}";
        else if (ship.Order.Ward is { } ward)
            note = $"WARD {campaign.Find(ward)?.Name ?? "LOST"}  /  {WardReadout(campaign.AssessWard(ship))}";
        else if (ship.Assault is { } assault)
        {
            var time = (int)Math.Ceiling(Math.Max(0, assault.DueAt - campaign.State.Tick) / (double)Campaign.TicksPerSecond);
            note = assault.Interrupted ? $"ASSAULT INTERRUPTED · SHIELD BREAK · RETRY IN {time}s" :
                $"ASSAULT WINDING · {Catalog.Sector(assault.Target).Name} · STRIKE IN {time}s";
            noteColor = Ink.Amber;
        }
        else if (ship.ProspectingSector is { } belt && belt != ship.Order.Source)
            note = $"PROSPECTING / {Catalog.Sector(belt).Name}";
        else if (!owner && orderDuty != Duty.Standby)
        {
            var missing = ship.RequiredCrew - ship.Crew;
            if (missing > 0) { note = $"Recruit {missing} to activate this order."; noteColor = Ink.Amber; }
            else if (orderDuty == Duty.Haul && orderStart == orderEnd)
            { note = "Select two different ports for this haul."; noteColor = Ink.Amber; }
            else if (ship.Order.Duty == Duty.Standby)
            { note = "Review the work sector and destination, then transmit the order."; noteColor = Ink.Amber; }
        }
        if (note is not null)
        {
            draw.Card(new(489, 438, 881, 25), Ink.CardTop, Ink.Inset, Ink.Alpha(noteColor, 120), noteColor, 3);
            DrawTrimmed(note, 501, 443, 856, 14, noteColor);
        }
        draw.SectionRule(488, 480, 882, "STANDING ORDERS", Ink.Amber);
        if (owner)
        {
            Label("You hold this ship's controls. Commission another hull to automate it.", 489, 530);
            Button(new(489, 586, 297, 45), "OPEN SHIPYARD", () => { service = ServicePage.Shipyard; selectedSector = campaign.Flagship.Sector; Navigate(Deck.Station); });
        }
        else
        {
            var visibleDuties = Catalog.Duties.Where(duty => duty != Duty.Found).ToArray();
            var x = 488;
            foreach (var item in visibleDuties)
            {
                var pick = item;
                Button(new(x, 524, 118, 40), item.ToString().ToUpperInvariant(), () => orderDuty = pick, true, orderDuty == item);
                x += 124;
            }
            Label("WORK SECTOR / ORIGIN", 489, 587);
            Label("DELIVERY / RETURN PORT", 789, 587);
            Label(orderDuty == Duty.Escort ? "ESCORT WARD" : "COMMODITY", 1090, 587);
            CycleSector(488, 615, orderStart, id => orderStart = id);
            CycleSector(788, 615, orderEnd, id => orderEnd = id);
            if (orderDuty == Duty.Escort)
                Button(new(1089, 615, 264, 39), orderWard is { } wardId ? campaign.Find(wardId)?.Name ?? "WARD LOST" : "LANE SCREEN",
                    () => CycleWard(ship), orderWard is not null || fleet.Any(candidate => campaign.CanEscortWard(ship, candidate)));
            else CycleMaterial(1089, 615, orderMaterial, material => orderMaterial = material);
            var captured = ship.Id;
            Button(new(489, 677, 271, 44), "TRANSMIT ORDER", () => Apply(new Assign(captured, new(orderDuty, orderStart, orderEnd, orderMaterial, sellFleetCargo, orderDuty == Duty.Mine && prospectNearby, orderDuty == Duty.Haul ? deliveryStockTarget : 0, orderDuty == Duty.Escort ? orderWard : null))),
                ship.Withdrawal is null && ship.Posting is null && (orderDuty == Duty.Standby || ship.Crew >= ship.RequiredCrew &&
                    (orderDuty != Duty.Haul || orderStart != orderEnd)), true);
            Button(new(775, 677, 271, 44), "RECRUIT CREW", () => Apply(new Recruit(captured, ship.RequiredCrew)), ship.Crew < ship.RequiredCrew);
            Button(new(1062, 677, 271, 44), "TAKE HELM", () => Apply(new SwitchFlagship(captured)), campaign.Flagship.Docked);
        }
        var id = ship.Id;
        if (!owner)
        {
            Button(new(489, 729, 271, 28), "DELIVER ONE FUEL CELL", () => Apply(new DeliverFuel(id)),
                campaign.Flagship.Cargo.Cells > 0 && ship.Sector == campaign.Flagship.Sector && ship.TransitSeconds == 0);
            Button(new(775, 729, 271, 28), sellFleetCargo ? "SELL AT EXCHANGE" : "STORE AT OWN DEPOT",
                () => sellFleetCargo = !sellFleetCargo, orderDuty is Duty.Mine or Duty.Haul or Duty.Salvage);
            if (orderDuty == Duty.Mine)
                Button(new(1062, 729, 271, 28), prospectNearby ? "BELTS / PROSPECT NEARBY" : "BELTS / FIXED SOURCE",
                    () => prospectNearby = !prospectNearby, true, prospectNearby);
            else if (orderDuty == Duty.Haul)
                Button(new(1062, 729, 271, 28), deliveryStockTarget > 0 ? $"STOCK TARGET / {deliveryStockTarget} T" : "STOCK TARGET / BULK",
                    () => deliveryStockTarget = deliveryStockTarget switch { 0 => 15, 15 => 30, 30 => 60, 60 => 90, _ => 0 },
                    true, deliveryStockTarget > 0);
        }
        var repairLabel = repair.Alloy > 0 ? $"REPAIR {repair.Price:N0} CR / {repair.Alloy} T ALLOY" :
            repair.Price > 0 ? $"REPAIR HULL / {repair.Price:N0} CR" : "REPAIR HULL";
        Button(new(488, 765, 271, 43), repairLabel, () => Apply(new Repair(id, repair.Price, repair.Alloy)), repair.Blocker is null);
        Button(new(775, 765, 271, 43), "REFIT SHIP", () => { selectedSector = ship.Sector; service = ServicePage.Fittings; Navigate(Deck.Station); });
        Button(new(1062, 765, 271, 43), peaceBlocker is null ? "LOCATE ON ATLAS" : "REVIEW DIPLOMACY", () =>
        {
            selectedSector = ship.Sector;
            Navigate(Deck.Atlas);
            if (campaign.AssaultAwaitingWar(ship) is not { } banner) return;
            ChooseAtlasLayer(ChartLayer.Markets);
            OpenPostureReview(ship.Sector, banner, Relation.War);
        });
    }

    private void CycleWard(Ship escort)
    {
        var candidates = OwnedFleet().Where(ship => campaign.CanEscortWard(escort, ship)).ToArray();
        var index = Array.FindIndex(candidates, ship => ship.Id == orderWard) + 1;
        orderWard = index < candidates.Length ? candidates[index].Id : null;
    }

    private static string WardReadout(WardCoverage coverage) => coverage.Condition switch
    {
        WardCondition.Ready => "SHIELD LINK READY",
        WardCondition.InTransit => "RENDEZVOUS IN TRANSIT",
        WardCondition.OutOfRange => "OUTSIDE SHIELD RANGE",
        WardCondition.ShieldEmpty => "ESCORT SHIELDS DEPLETED",
        WardCondition.Recovering => $"LINK RECOVERS IN {coverage.RecoverySeconds}s",
        _ => "UNAVAILABLE"
    };

    private void CycleSector(int x, int y, SectorId id, Action<SectorId> set)
    {
        draw.Card(new(x + 36, y, 192, 39), Ink.Inset, Ink.PanelBottom, Ink.Border);
        Button(new(x, y, 34, 39), "<", () => set(new((id.Value + Catalog.SectorCount - 1) % Catalog.SectorCount)));
        draw.Center(Trim(Catalog.Sector(id).Name, 178, 15), new(x + 132, y + 10), 15, Ink.Text);
        Button(new(x + 230, y, 34, 39), ">", () => set(new((id.Value + 1) % Catalog.SectorCount)));
    }

    private void CycleMaterial(int x, int y, Material current, Action<Material> set)
    {
        draw.Card(new(x + 36, y, 192, 39), Ink.Inset, Ink.PanelBottom, Ink.Border);
        Button(new(x, y, 34, 39), "<", () => set((Material)(((int)current + Catalog.Materials.Length - 1) % Catalog.Materials.Length)));
        draw.Center(Trim(Campaign.MaterialName(current), 178, 15), new(x + 132, y + 10), 15, Procedural.Materials[(int)current]);
        Button(new(x + 230, y, 34, 39), ">", () => set((Material)(((int)current + 1) % Catalog.Materials.Length)));
    }
}

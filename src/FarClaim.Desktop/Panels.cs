// Left out: reasons on disabled buttons (Button's signature has no slot for them).
using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly (Deck Deck, string Label, string Key, int Width, Mark Icon)[] CommandTabs =
    [
        (Deck.Cockpit, "PILOT", "F1", 104, Mark.Pilot), (Deck.Atlas, "ATLAS", "TAB", 116, Mark.Atlas),
        (Deck.Fleet, "FLEET", "F2", 104, Mark.Fleet), (Deck.Station, "STATION", "F4", 124, Mark.Station),
        (Deck.Charter, "CHARTERS", "F3", 134, Mark.Charter)
    ];

    private void DrawTop()
    {
        draw.Rect(0, 0, Width, 84, Ink.Alpha(Ink.Background, 251));
        draw.Rect(0, 83, Width, 1, Ink.Border);
        var sector = Catalog.Sector(campaign.Flagship.Sector);
        CutOutline(new(29, 18, 54, 48), 8, Ink.Amber, 2);
        Glyph(Banner.Freehold, new(57, 42), 12, Ink.Amber);
        draw.Head("FAR CLAIM", 97, 10, 37, Ink.Text);
        draw.Rect(100, 60, 5, 5, Ink.Mint);
        draw.Text(Trim($"{sector.Mark} · {sector.Name.ToUpperInvariant()}", 214, 13), 113, 55, 13, Ink.Dim);
        var log = campaign.State.Progress;
        var x = 330;
        foreach (var item in CommandTabs)
        {
            var current = item.Deck;
            Control(new(x, 22, item.Width, 39), $"{item.Label} {item.Key}", () =>
            {
                if (current == Deck.Station) selectedSector = campaign.Flagship.Sector;
                Navigate(current);
            }, true, deck == current, ControlStyle.Tab, item.Icon, shortcut: item.Key, visible: item.Label);
            var signal = current switch
            {
                Deck.Charter when (log.Earned & ~log.Settled) != 0 => Ink.Amber,
                Deck.Fleet when campaign.State.Ships.Any(s => s.Banner == Banner.Freehold && s.Alive &&
                    (s.Voyage == Voyage.Waiting || s.HitPoints < s.MaximumHull * .65f)) => Ink.Red,
                Deck.Station when campaign.Flagship.Docked => Cyan,
                _ => Color.Transparent
            };
            if (signal.A != 0) draw.Circle(new(x + item.Width - 9, 22), 3.5f, signal, 3, 12);
            x += item.Width + 8;
        }
        var claims = ribbonClaims;
        draw.Rect(960, 18, 1, 47, Ink.Line);
        draw.Text("CORRIDOR", 975, 19, 12, Ink.Dim);
        draw.Text($"{claims}/7", 975, 37, 15, Ink.Text);
        Segments(1010, 43, 63, 6, claims / 7f, Ink.Amber, 7);
        draw.Rect(1088, 18, 1, 47, Ink.Line);
        draw.Text($"CYC {campaign.State.Tick / 60:0000}", 1102, 38, 14, Ink.Dim);
        DrawMark(Mark.Credits, new(1322, 29), 8, Ink.Amber);
        draw.Right($"{campaign.Credits:N0} CR", 1308, 17, 22, Ink.Amber);
        if (creditDeltaSeconds > 0 && !reducedMotion)
            draw.Right($"{creditDelta:+#,0;-#,0;0} CR", 1329, 47, 13, creditDelta > 0 ? Ink.Mint : Ink.Red);
        Control(new(1350, 22, 58, 40), "F10", () => Navigate(Deck.Help), true, deck == Deck.Help,
            ControlStyle.Tab, shortcut: "F10", visible: "");
        draw.Center("MENU", new(1379, 65), 12, Ink.Dim);
    }

    private void DrawDeck()
    {
        var opacity = reducedMotion ? 224 : (int)MathHelper.SmoothStep(185, 224, deckBlend);
        draw.Box(new(0, 84, Width, Height - 84), Ink.Alpha(Ink.Background, opacity));
        switch (deck)
        {
            case Deck.Atlas: DrawAtlas(); break;
            case Deck.Fleet: DrawFleet(); break;
            case Deck.Station: DrawServices(); break;
            case Deck.Charter: DrawCharters(); break;
            case Deck.Help: DrawHelp(); break;
            case Deck.Recovery: DrawRecovery(); break;
        }
    }

    private void DrawRecovery()
    {
        if (campaign.State.Progress.LastRecovery is not { } recovery) return;
        var loss = Catalog.Sector(recovery.LostAt).Name;
        var refuge = Catalog.Sector(recovery.Refuge).Name;
        Surface(new(359, 235, 722, 458), Ink.Red);
        Section("DISTRESS TUG DISPATCHED", 403, 276, Ink.Red, Mark.Warning);
        draw.Head(recovery.LostShip, 402, 311, 48, Ink.Text);
        StatusTag("VESSEL LOST", new(403, 377, 164, 29), Ink.Red, Mark.Warning);
        Metric(new(403, 432, 296, 60), "LOSS SECTOR", loss, Ink.Text);
        Metric(new(721, 432, 315, 60), "CARGO ABOARD AT LOSS", $"{recovery.CargoAboard:N0} T", Ink.Red);
        draw.Head(refuge, 403, 518, 31, Ink.Text);
        Label($"RECOVERY BERTH · LOANER WREN READY · {campaign.Credits:N0} CR", 403, 564, Ink.Mint);
        Control(new(403, 611, 633, 42), campaign.Flagship.Docked ? "GO TO STATION [ENTER]" : "RETURN TO FLIGHT [ENTER]",
            AcceptRecovery, selected: true, style: ControlStyle.Primary, glyph: Mark.Station);
    }

    private void DrawToast()
    {
        if (toastSeconds <= 0) return;
        var box = ToastBounds();
        var tint = toastGood ? Cyan : Ink.Red;
        Surface(box, tint);
        DrawMark(toastGood ? Mark.Radio : Mark.Warning, new(box.X + 15, box.Center.Y), 7, tint);
        var line = Trim(toast, box.Width - 48, 17);
        draw.Center(line, new(box.Center.X + 10, box.Center.Y - 8), 17, Ink.Text);
    }

    private Rectangle ToastBounds()
    {
        var width = Math.Clamp((int)MathF.Ceiling(draw.Mono.Measure(toast, 17)) + 54, 282, Width - 76);
        return deck == Deck.Cockpit
            ? new((Width - width) / 2, 705, width, 25)
            : new((Width - width) / 2, 852, width, 36);
    }

    private void RectPanel(Rectangle rect) => Surface(rect);

    private void Button(Rectangle box, string label, Action action, bool enabled = true, bool selected = false) =>
        Control(box, label, action, enabled, selected);

    private void Heading(string title, string caption)
    {
        draw.Head(title, 38, 109, 54, Ink.Text);
        draw.Rect(40, 168, 52, 2, Ink.Amber);
        draw.Text(caption, 41, 176, 16, Ink.Dim);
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
        var branches = Enum.GetValues<Branch>();
        var y = 257;
        foreach (var item in branches)
        {
            var current = item;
            Button(new(60, y, 267, 46), item.ToString().ToUpperInvariant(), () => branch = current, true, branch == item);
            y += 55;
        }
        draw.Rect(60, 607, 266, 1, Ink.Line);
        var corridor = campaign.AssessCorridor();
        Label("CORRIDOR CONTROL", 61, 630, Ink.Amber);
        draw.Head($"{corridor.Connected} / 7 sectors", 61, 654, 32, Ink.Text);
        Label($"{corridor.Supplied}/{corridor.Claims} supplied", 61, 696);
        Label($"{corridor.Hold} / 30 hold ticks", 61, 721);
        var log = campaign.State.Progress;
        var canRedeem = (log.Earned & ~log.Settled) != 0;
        var canFile = campaign.CanFileRatification;
        Button(new(61, 760, 265, 48), canFile ? "FILE RATIFICATION" : "REDEEM NEXT AWARD",
            () => Apply(canFile ? new FileRatification() : new ClaimContract()), canFile || canRedeem, canFile || canRedeem);
        if (!canFile && canRedeem && campaign.QuoteCharterFunding() is { Reserve: 0 } funding)
            DrawTrimmed(funding.HomeTreasury > 0 ? $"HOME BACKING {funding.HomeTreasury:N0} CR" : "CHARTER FUNDS EXHAUSTED",
                61, 819, 265, 13, Ink.Amber);
        draw.Head(branch.ToString(), 395, 244, 36, Ink.Text);
        if (branch == Branch.Security) Label(Trim(corridor.Status, 971, 15), 398, 288, Ink.Mint);
        y = 320;
        for (var i = 0; i < Campaign.Charters.Count; i++)
        {
            var charter = Campaign.Charters[i];
            if (charter.Branch != branch) continue;
            if (i >= 64) break; // award masks are 64 bits wide; a shift past that would alias charter 0
            var mask = 1UL << i;
            var claimed = (log.Settled & mask) != 0;
            var earned = (log.Earned & mask) != 0;
            var opened = charter.Prerequisite == -1 || (log.Earned & (1UL << charter.Prerequisite)) != 0;
            var tint = claimed ? Ink.Mint : earned ? Ink.Amber : opened ? Ink.Dim : Ink.Faint;
            draw.Rect(394, y - 10, 978, 1, Ink.Line);
            draw.Head(charter.Name, 398, y + 1, 27, opened ? Ink.Text : Ink.Dim);
            Label(charter.Requirement, 398, y + 38);
            draw.Right(claimed ? "FILED" : earned ? "EARNED" : opened ? "OPEN" : "LOCKED", 1355, y + 8, 15, tint);
            var reward = i == Campaign.WakeAward ? $"{charter.Reward:N0} CR BASE" :
                charter.Reward > 0 ? $"{charter.Reward:N0} CR" : "CAMPAIGN";
            draw.Right(reward, 1355, y + 37, 15, tint);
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
            Label("THE FAR CLAIM RATIFIED / KEEP FLYING", 398, 797, Ink.Amber);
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
            Button(new(x, 740, 469, 36), deliveryMode ? "PLEDGE FRONTIER DELIVERY" : "PLEDGE RESERVE ENDURANCE",
                () => Apply(new PledgeCorridor(offer.Mode, offer.First, offer.Second)), canChoose,
                progress.CorridorProof?.Offer == offer);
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
        draw.Head("Flight and command", 65, 244, 36, Ink.Text);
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
        var row = 308;
        foreach (var entry in controls)
        {
            Label(entry.Key, 66, row, Ink.Amber);
            Label(entry.Text, 275, row);
            row += 35;
        }
        draw.Head("Flight settings", 855, 244, 36, Ink.Text);
        Button(new(857, 305, 519, 45), reducedMotion ? "REDUCED MOTION ON" : "REDUCED MOTION OFF", () => reducedMotion = !reducedMotion);
        Button(new(857, 367, 519, 45), mouseSteering ? "CURSOR STEERING ON" : "CURSOR STEERING OFF", () => mouseSteering = !mouseSteering);
        Button(new(857, 429, 519, 45), muted ? "SOUND MUTED" : "SOUND ON", () => muted = !muted);
        Button(new(857, 491, 252, 43), $"DRIVE {audio.DriveLevel:P0}", () => audio.DriveLevel = NextMixLevel(audio.DriveLevel));
        Button(new(1124, 491, 252, 43), $"AMBIENCE {audio.BedLevel:P0}", () => audio.BedLevel = NextMixLevel(audio.BedLevel));
        Label("Up/Down steps through controls.", 858, 563);
        Label("Left/Right moves across a row. Enter selects.", 858, 591);
        var storage = saveProtection switch
        {
            SaveProtection.Unreadable => "AUTO SAVE OFF · F5 REPLACES THE UNREADABLE SAVE",
            SaveProtection.NewerVersion => "AUTO SAVE OFF · CAMPAIGN NEEDS A NEWER BUILD",
            _ => $"AUTO SAVE IN {Math.Max(0, 90 - autosave):0} s  ·  F5 SAVES NOW"
        };
        Label(storage, 858, 639, saveProtection == SaveProtection.None ? Ink.Dim : Ink.Red);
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
        draw.Head("Active registry", 59, 246, 35, Ink.Text);
        var y = 304;
        foreach (var item in fleet.Skip(fleetOffset).Take(FleetVisibleRows))
        {
            var next = item;
            var flag = item.Id == campaign.State.Flagship ? " / HELM" : $" / {item.Crew}/{item.RequiredCrew}";
            Button(new(59, y, 360, 43), item.Name.ToUpperInvariant() + flag, () => SelectShip(next), true, item.Id == ship.Id);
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
        draw.Head(ship.Name, 485, 242, 42, Ink.Text);
        draw.Sprite(art.Ship(ship.Banner, ship.Hull), new(1292, 310), 145, 145, 0, Color.White);
        Label($"{Catalog.Ship(ship.Hull).Name.ToUpperInvariant()}  /  {Catalog.Sector(ship.Sector).Name}", 489, 301, Ink.Amber);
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
        Label(Trim(status, 720, 18), 489, 335, peaceBlocker is not null ? Ink.Amber : ship.Voyage == Voyage.Waiting ? Ink.Red : Ink.Text);
        Label($"CREW {ship.Crew}/{ship.RequiredCrew}   FUEL {ship.Fuel} HOPS   HOLD {ship.Cargo.Total}/{ship.Capacity} T   HULL {ship.HitPoints:0}/{ship.MaximumHull}", 489, 372);
        Label($"DELIVERIES {ship.Deliveries}    DELIVERED {ship.TonsDelivered} T    MARGIN {ship.LifetimeMargin:N0} CR", 489, 405);
        if (ship.Withdrawal is { Phase: WithdrawalPhase.AtYard } && ship.HitPoints < ship.MaximumHull && repair.Blocker is { } reason)
            DrawTrimmed(reason, 489, 436, 850, 15, Ink.Amber);
        else if (ship.Shipment is { } itemShipment)
            Label($"RESERVED {itemShipment.Units} T → {Catalog.Sector(itemShipment.Destination).Name}   {itemShipment.Payout:N0} CR", 489, 436, Ink.Mint);
        else if (ship.Freight is { } contract)
            Label($"CONTRACT {contract.Id.Value} · {contract.Terms.Units} T → {Catalog.Sector(contract.Terms.Destination).Name}", 489, 436, Ink.Mint);
        else if (ship.Order.Ward is { } ward)
            Label($"WARD {campaign.Find(ward)?.Name ?? "LOST"}  /  {WardReadout(campaign.AssessWard(ship))}", 489, 436, Ink.Mint);
        else if (ship.Assault is { } assault)
        {
            var time = (int)Math.Ceiling(Math.Max(0, assault.DueAt - campaign.State.Tick) / (double)Campaign.TicksPerSecond);
            Label(assault.Interrupted ? $"ASSAULT INTERRUPTED · SHIELD BREAK · RETRY IN {time}s" :
                $"ASSAULT WINDING · {Catalog.Sector(assault.Target).Name} · STRIKE IN {time}s", 489, 436, Ink.Amber);
        }
        else if (ship.ProspectingSector is { } belt && belt != ship.Order.Source)
            Label($"PROSPECTING / {Catalog.Sector(belt).Name}", 489, 436, Ink.Mint);
        else if (!owner && orderDuty != Duty.Standby)
        {
            var missing = ship.RequiredCrew - ship.Crew;
            if (missing > 0) Label($"Recruit {missing} to activate this order.", 489, 436, Ink.Amber);
            else if (orderDuty == Duty.Haul && orderStart == orderEnd)
                Label("Select two different ports for this haul.", 489, 436, Ink.Amber);
            else if (ship.Order.Duty == Duty.Standby)
                Label("Review the work sector and destination, then transmit the order.", 489, 436, Ink.Amber);
        }
        draw.Rect(488, 467, 881, 1, Ink.Line);
        Label("STANDING ORDERS", 489, 491, Ink.Amber);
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
        Button(new(x, y, 34, 39), "<", () => set(new((id.Value + Catalog.SectorCount - 1) % Catalog.SectorCount)));
        draw.Center(Catalog.Sector(id).Name, new(x + 132, y + 10), 15, Ink.Text);
        Button(new(x + 230, y, 34, 39), ">", () => set(new((id.Value + 1) % Catalog.SectorCount)));
    }

    private void CycleMaterial(int x, int y, Material current, Action<Material> set)
    {
        Button(new(x, y, 34, 39), "<", () => set((Material)(((int)current + Catalog.Materials.Length - 1) % Catalog.Materials.Length)));
        draw.Center(Campaign.MaterialName(current), new(x + 128, y + 10), 15, Ink.Text);
        Button(new(x + 230, y, 34, 39), ">", () => set((Material)(((int)current + 1) % Catalog.Materials.Length)));
    }
}

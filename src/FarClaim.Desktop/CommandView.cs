using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal enum CommandTab { Tactics, HubsOfficers, ExploreIntel, DiplomacyMarket, EndgameGalaxy }

internal sealed partial class FarClaimGame
{
    private CommandTab commandTab = CommandTab.Tactics;
    private OverviewTab overviewTab = OverviewTab.Mining;
    private bool overviewSortFrozen;
    private AtlasLens atlasLens = AtlasLens.Standard;

    private void DrawCommandDeck()
    {
        Heading("Command & operations", "Manage squadrons, overheating, combined-arms tactics, hubs, officers, exploration, diplomacy, and endgame.");

        var tabs = new (CommandTab Tab, string Label, int Width)[]
        {
            (CommandTab.Tactics, "TACTICS & FLEET", 168),
            (CommandTab.HubsOfficers, "HUBS & OFFICERS", 172),
            (CommandTab.ExploreIntel, "EXPLORE & INTEL", 172),
            (CommandTab.DiplomacyMarket, "DIPLOMACY & MKT", 178),
            (CommandTab.EndgameGalaxy, "ENDGAME & GALAXY", 184)
        };
        var tx = 41;
        foreach (var t in tabs)
        {
            var tab = t.Tab;
            Button(new(tx, 206, t.Width, 34), t.Label, () => commandTab = tab, true, commandTab == tab);
            tx += t.Width + 8;
        }

        switch (commandTab)
        {
            case CommandTab.Tactics: DrawCommandTactics(); break;
            case CommandTab.HubsOfficers: DrawCommandHubsOfficers(); break;
            case CommandTab.ExploreIntel: DrawCommandExploreIntel(); break;
            case CommandTab.DiplomacyMarket: DrawCommandDiplomacyMarket(); break;
            case CommandTab.EndgameGalaxy: DrawCommandEndgameGalaxy(); break;
        }
    }

    private void DrawCommandTactics()
    {
        var ship = campaign.Find(selectedShip) ?? campaign.Flagship;
        var sector = ship.Sector;

        // Left: Squadrons & Auto-Resume (F1)
        RectPanel(new(41, 254, 434, 578));
        draw.Head("SQUADRONS & WITHDRAWAL", 62, 272, 24, Ink.Amber);
        var autoRes = campaign.State.AutoResumeWithdrawals;
        Button(new(62, 312, 392, 34),
            autoRes ? "AUTO-RESUME WITHDRAWALS: ON" : "AUTO-RESUME WITHDRAWALS: OFF",
            () => Apply(new SetAutoResumeWithdrawals(!autoRes)), true, autoRes);

        var homeYard = campaign.At(sector).Port is { Owner: Banner.Freehold } hp && hp.Has(Facility.Shipyard) ? sector : Catalog.Home;
        Button(new(62, 356, 392, 34), "CREATE PATROL SQUADRON (2x ESCORT)",
            () => Apply(new CreateSquadron($"Wing {(campaign.State.Squadrons?.Count ?? 0) + 1}", homeYard,
                new Order(Duty.Patrol, homeYard, homeYard), Hull.Escort, 2)), true, false);

        var y = 408;
        var snap = campaign.GetOutlinerSnapshot();
        if (snap.Squadrons.Count == 0)
            Label("No squadrons defined yet.", 62, y);
        else
        {
            for (var i = 0; i < Math.Min(snap.Squadrons.Count, 5); i++)
            {
                var sq = snap.Squadrons[i];
                draw.Text($"{sq.Name} ({sq.ActiveMembers}/{sq.TargetCount} +{sq.Queued})", 62, y + 6, 14, Ink.Text);
                Button(new(258, y, 82, 30), "ASSIGN", () => Apply(new AssignToSquadron(sq.Id, ship.Id)), ship.Id != campaign.State.Flagship, false);
                Button(new(348, y, 106, 30), "REINFORCE", () => Apply(new ReinforceSquadron(sq.Id)), true, false);
                y += 40;
            }
        }

        // Middle: Per-Module Overheating & Repair Paste (F3)
        RectPanel(new(492, 254, 444, 578));
        draw.Head("OVERHEAT & REPAIR PASTE", 513, 272, 24, Ink.Amber);
        Label($"SHIP: {ship.Name} ({Catalog.Ship(ship.Hull).Name})  ·  PASTE: {ship.RepairPaste}", 513, 308, Ink.Text);
        var slots = new[] { Slot.Drive, Slot.Beam, Slot.Shield, Slot.Gun };
        var oy = 342;
        foreach (var sl in slots)
        {
            var s = sl;
            var ovh = Campaign.IsOverheated(ship, s);
            var wear = Campaign.GetModuleWear(ship, s);
            var burned = Campaign.IsModuleBurnedOut(ship, s);
            draw.Text($"{s.ToString().ToUpperInvariant()}  WEAR {wear:0}%", 513, oy + 7, 14, burned ? Ink.Red : ovh ? Ink.Amber : Ink.Text);
            Button(new(720, oy, 194, 32), burned ? "BURNED OUT" : ovh ? "OVERHEATING (+45%)" : "ENABLE OVERHEAT",
                () => Apply(new ToggleOverheat(ship.Id, s)), !burned, ovh);
            oy += 44;
        }
        Button(new(513, 536, 194, 36), $"BUY PASTE ({Campaign.RepairPastePrice} CR)",
            () => Apply(new BuyRepairPaste(ship.Id, 1)), campaign.CanServiceAtYard(ship), false);
        Button(new(720, 536, 194, 36), "APPLY PASTE (-50%)",
            () => Apply(new ApplyRepairPaste(ship.Id)), ship.RepairPaste > 0, false);

        var dmgType = Campaign.WeaponDamageType(ship.Fit.Gun);
        Label($"FITTED GUN: {Catalog.Part(ship.Fit.Gun).Name} ({dmgType})", 513, 594, Ink.Dim);
        Label($"VS SHIELDS: {Campaign.DamageMultiplier(dmgType, true):0.00}x  /  VS HULL: {Campaign.DamageMultiplier(dmgType, false):0.00}x", 513, 618, Ink.Mint);

        // Right: Combined-Arms Fleet Roles & Tactical Command (F4)
        RectPanel(new(953, 254, 452, 578));
        draw.Head("COMBINED-ARMS TACTICS", 974, 272, 24, Ink.Amber);
        var paused = campaign.State.TacticalPaused;
        Button(new(974, 312, 410, 34), paused ? "TACTICAL PAUSE: ENGAGED" : "TACTICAL PAUSE: LIVE",
            () => Apply(new SetTacticalPause(!paused)), true, paused);

        Label($"DOCTRINE: {ship.Doctrine}", 974, 362, Ink.Text);
        var nextDoc = (TargetingDoctrine)(((int)ship.Doctrine + 1) % Enum.GetValues<TargetingDoctrine>().Length);
        Button(new(974, 386, 410, 34), $"CYCLE DOCTRINE -> {nextDoc}",
            () => Apply(new SetShipDoctrine(ship.Id, nextDoc, ship.Role, ship.Drones)), true, false);

        Label($"FLEET ROLE: {ship.Role}", 974, 436, Ink.Text);
        var nextRole = (FleetRole)(((int)ship.Role + 1) % Enum.GetValues<FleetRole>().Length);
        Button(new(974, 460, 410, 34), $"CYCLE ROLE -> {nextRole}",
            () => Apply(new SetShipDoctrine(ship.Id, ship.Doctrine, nextRole, ship.Drones)), true, false);

        Label($"UTILITY DRONES: {ship.Drones}", 974, 510, Ink.Text);
        var nextDrone = (DroneMode)(((int)ship.Drones + 1) % Enum.GetValues<DroneMode>().Length);
        Button(new(974, 534, 410, 34), $"CYCLE DRONES -> {nextDrone}",
            () => Apply(new SetShipDoctrine(ship.Id, ship.Doctrine, ship.Role, nextDrone)), true, false);

        var focusId = campaign.GetFocusTarget(sector);
        var hostile = campaign.State.Ships.Find(s => s.Alive && s.Sector == sector && campaign.Between(Banner.Freehold, s.Banner) == Relation.War);
        Label(focusId is { } fid && campaign.Find(fid) is { } fs ? $"FOCUS TARGET: {fs.Name}" : "FOCUS TARGET: NONE", 974, 588, Ink.Amber);
        Button(new(974, 616, 200, 34), "FOCUS HOSTILE",
            () => { if (hostile is not null) Apply(new SetFocusTarget(sector, hostile.Id)); }, hostile is not null, false);
        Button(new(1184, 616, 200, 34), "CLEAR FOCUS",
            () => Apply(new SetFocusTarget(sector, null)), focusId is not null, false);
    }

    private void DrawCommandHubsOfficers()
    {
        var sector = selectedSector;
        var port = campaign.At(sector).Port;
        var owned = port is { Owner: Banner.Freehold };

        // Left: Sector Hub Specialization, Core/Feeder & Siege Reinforcement (F5)
        RectPanel(new(41, 254, 434, 578));
        draw.Head("HUBS & REINFORCEMENT", 62, 272, 24, Ink.Amber);
        Label($"SECTOR: {Catalog.Sector(sector).Name}  ({(owned ? port!.Specialization.ToString() : "NOT OWNED")})", 62, 308, Ink.Text);
        var bonus = campaign.EvaluateSupplyLineBonus(sector);
        Label($"SUPPLY CHAIN: {bonus.ConnectedSpecializedHubs} HUBS · TIER {bonus.PartTier} · +{MathF.Round((bonus.HullMultiplier - 1f) * 100)}%", 62, 332, Ink.Mint);

        var hy = 366;
        foreach (var sp in new[] { HubSpecialization.Industrial, HubSpecialization.Bastion, HubSpecialization.Sensor, HubSpecialization.Logistics })
        {
            var spec = sp;
            var active = owned && port!.Specialization == spec;
            Button(new(62, hy, 392, 34), $"SPECIALIZE: {spec.ToString().ToUpperInvariant()} ({Campaign.HubSpecCredits} CR)",
                () => Apply(new SetHubSpecialization(sector, spec)), owned && port!.Has(Facility.Relay) && !active, active);
            hy += 42;
        }
        Button(new(62, 544, 392, 34), owned && port!.IsCoreDepot ? "CORE DEPOT: ACTIVE" : "DESIGNATE CORE DEPOT",
            () => Apply(new DesignateCoreDepot(sector, !(port?.IsCoreDepot ?? false))), owned && port!.Has(Facility.Depot), owned && port!.IsCoreDepot);
        Button(new(62, 588, 392, 34), owned && port!.ReinforcementArmed ? "SIEGE REINFORCEMENT: ARMED" : "ARM SIEGE REINFORCEMENT",
            () => Apply(new ArmReinforcement(sector, !(port?.ReinforcementArmed ?? false))), owned && port!.Has(Facility.Relay), owned && port!.ReinforcementArmed);
        if (owned && port!.ReinforcedSeconds > 0)
            Label($"REINFORCED WINDOW: {port.ReinforcedSeconds}s REMAINING", 62, 636, Ink.Amber);

        // Middle: Named Officers & Loyalty (F6)
        RectPanel(new(492, 254, 444, 578));
        draw.Head("OFFICERS & LOYALTY", 513, 272, 24, Ink.Amber);
        var gov = campaign.Governance;
        Button(new(513, 312, 198, 34), $"CAPTAIN ({Campaign.OfficerRecruitCost} CR)",
            () => Apply(new RecruitOfficer($"Capt. {gov.NextOfficerId + 1}", OfficerRole.Captain, OfficerTrait.PrecisionCutter)), true, false);
        Button(new(720, 312, 194, 34), $"CHIEF ({Campaign.OfficerRecruitCost} CR)",
            () => Apply(new RecruitOfficer($"Chief {gov.NextOfficerId + 1}", OfficerRole.StationChief, OfficerTrait.ChiefMetallurgist)), true, false);

        var oy = 362;
        if (gov.Officers.Count == 0)
            Label("No officers recruited yet.", 513, oy);
        else
        {
            for (var i = 0; i < Math.Min(gov.Officers.Count, 6); i++)
            {
                var o = gov.Officers[i];
                draw.Text($"{o.Name} L{o.Level} · LOY {o.Loyalty}%", 513, oy + 6, 13, o.Loyalty < 30 ? Ink.Red : Ink.Text);
                Button(new(718, oy, 94, 28), "ASSIGN", () =>
                    Apply(o.Role == OfficerRole.Captain
                        ? new AssignOfficer(o.Id, Ship: selectedShip.Value > 0 ? selectedShip : campaign.Flagship.Id)
                        : new AssignOfficer(o.Id, Sector: sector)), true, false);
                Button(new(818, oy, 96, 28), "BONUS 100", () => Apply(new RewardOfficer(o.Id, 100)), true, false);
                oy += 38;
            }
        }

        // Right: Doctrine Tree, Respec Debt, Operating Policies & Directives (F6)
        RectPanel(new(953, 254, 452, 578));
        draw.Head("DOCTRINES & DIRECTIVES", 974, 272, 24, Ink.Amber);
        Label($"DATA: {gov.OperationalData}  ·  RESPEC DEBT: {gov.RespecDebt}  ·  AUTH: {gov.CharterAuthority}", 974, 306, Ink.Mint);

        var dy = 336;
        foreach (var br in Enum.GetValues<DoctrineBranch>())
        {
            var branch = br;
            var rank = campaign.GetDoctrineRank(branch);
            draw.Text($"{branch.ToString().ToUpperInvariant()} RANK {rank}/5", 974, dy + 6, 13, Ink.Text);
            Button(new(1190, dy, 194, 30), $"UNLOCK ({100 * (rank + 1)} DATA)",
                () => Apply(new UnlockDoctrineRank(branch)), rank < 5 && gov.RespecDebt == 0 && gov.OperationalData >= 100 * (rank + 1), false);
            dy += 36;
        }
        Button(new(974, 486, 410, 32), "RESPEC DOCTRINES (50% XP DEBT)", () => Apply(new RespecDoctrines()), true, false);

        var nextPol = (OperatingPolicy)(((int)gov.Policy + 1) % Enum.GetValues<OperatingPolicy>().Length);
        Button(new(974, 530, 410, 34), $"POLICY: {gov.Policy} -> {nextPol}", () => Apply(new SetOperatingPolicy(nextPol)), true, false);

        Label("CHARTER DIRECTIVES (20 AUTHORITY):", 974, 580, Ink.Amber);
        Button(new(974, 606, 410, 34), "EMERGENCY OVERCLOCK (+40 YARD WORK)",
            () => Apply(new IssueDirective(ExecutiveDirective.EmergencyOverclock, sector)), gov.CharterAuthority >= Campaign.DirectiveAuthorityCost, false);
        Button(new(974, 648, 410, 34), "REQUISITION CONVOY (+12 ALLOY, +6 CELLS)",
            () => Apply(new IssueDirective(ExecutiveDirective.RequisitionConvoy, sector)), gov.CharterAuthority >= Campaign.DirectiveAuthorityCost, false);
        Button(new(974, 690, 410, 34), "DEEP-SCAN SWEEP (SURVEY ALL SEAMS)",
            () => Apply(new IssueDirective(ExecutiveDirective.DeepScanSweep, sector)), gov.CharterAuthority >= Campaign.DirectiveAuthorityCost, false);
    }

    private void DrawCommandExploreIntel()
    {
        var sector = selectedSector;
        var exp = campaign.Exploration;

        // Left: Probes & Anomalies
        RectPanel(new(41, 254, 434, 578));
        draw.Head("PROBES & EXCAVATIONS", 62, 272, 24, Ink.Amber);
        Button(new(62, 312, 392, 36), $"LAUNCH SCAN PROBE AT {Catalog.Sector(sector).Name} ({Campaign.ProbeCostCredits} CR)",
            () => Apply(new LaunchScanProbe(sector)), true, false);

        var ay = 366;
        var activeAnoms = exp.Anomalies.FindAll(a => !a.Resolved);
        if (activeAnoms.Count == 0)
            Label("No active anomalies. Launch a probe to triangulate sites.", 62, ay);
        else
        {
            for (var i = 0; i < Math.Min(activeAnoms.Count, 4); i++)
            {
                var a = activeAnoms[i];
                draw.Text($"{a.Kind} @ {Catalog.Sector(a.Sector).Name} ({a.StagesDone}/{a.StagesTotal})", 62, ay, 13, Ink.Text);
                Button(new(62, ay + 20, 126, 28), "SALVAGE", () => Apply(new ResolveAnomaly(a.Id, AnomalyChoice.SalvageMaterials)), true, false);
                Button(new(195, ay + 20, 126, 28), "DATA", () => Apply(new ResolveAnomaly(a.Id, AnomalyChoice.ExtractData)), true, false);
                Button(new(328, ay + 20, 126, 28), "RELIC", () => Apply(new ResolveAnomaly(a.Id, AnomalyChoice.StabilizeRelic)), true, false);
                ay += 62;
            }
        }

        // Middle: Blueprints ME/TE Research
        RectPanel(new(492, 254, 444, 578));
        draw.Head("BLUEPRINT ME / TE RESEARCH", 513, 272, 24, Ink.Amber);
        Label($"COST: {Campaign.BlueprintResearchCredits} CR + {Campaign.BlueprintResearchData} DATA", 513, 306, Ink.Dim);
        var by = 340;
        foreach (var h in Enum.GetValues<Hull>())
        {
            var hull = h;
            var (matScale, workScale) = campaign.BlueprintEfficiencyFor(hull);
            draw.Text(Trim($"{Catalog.Ship(hull).Name}: M{matScale:0.00} T{workScale:0.00}", 220, 13), 513, by + 6, 13, Ink.Text);
            Button(new(742, by, 82, 30), "+ME", () => Apply(new ResearchBlueprint(hull, true)), true, false);
            Button(new(832, by, 82, 30), "+TE", () => Apply(new ResearchBlueprint(hull, false)), true, false);
            by += 44;
        }

        // Right: Relics & Graded Rival Intel
        RectPanel(new(953, 254, 452, 578));
        draw.Head("RELICS & RIVAL INTEL", 974, 272, 24, Ink.Amber);
        var ry = 314;
        if (exp.Relics.Count == 0)
            Label("No collectible Relics recovered yet.", 974, ry);
        else
        {
            foreach (var r in exp.Relics)
            {
                var relic = r;
                Button(new(974, ry, 410, 34), $"TRIUMPH: {relic.ToString().ToUpperInvariant()}",
                    () => Apply(new ActivateRelicTriumph(relic)), campaign.State.Tick >= exp.RelicTriumphCooldownUntil, false);
                ry += 42;
            }
        }

        var iy = 520;
        draw.Head("RIVAL INTEL TIERS (0-100)", 974, iy, 20, Ink.Amber);
        iy += 34;
        foreach (var b in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper })
        {
            var score = campaign.GetBannerIntel(b);
            var tier = campaign.GetIntelTier(b);
            draw.Text($"{Catalog.Faction(b).Name}: {score}/100 ({tier})", 974, iy, 14, Ink.Text);
            Bar(974, iy + 22, 410, 6, score / 100f, Ink.Mint);
            iy += 44;
        }
    }

    private void DrawCommandDiplomacyMarket()
    {
        var sector = selectedSector;
        var strat = campaign.Strategic;

        // Left: Claim Warrants, War Exhaustion, Vassals & Commercial Flip
        RectPanel(new(41, 254, 668, 578));
        draw.Head("STRUCTURED DIPLOMACY & INFLUENCE", 62, 272, 24, Ink.Amber);
        Button(new(62, 312, 300, 34), $"CLAIM WARRANT ({Campaign.ClaimWarrantCost} CR)",
            () => Apply(new FileClaimWarrant(sector)), true, false);
        var inf = campaign.GetCommercialInfluence(sector);
        Button(new(374, 312, 314, 34), $"COMMERCIAL FLIP ({inf}/100)",
            () => Apply(new TriggerCommercialFlip(sector)), inf >= 100, false);

        var dy = 368;
        foreach (var b in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper })
        {
            var banner = b;
            var exh = strat.WarExhaustion[(int)banner];
            var rel = campaign.Between(Banner.Freehold, banner);
            var isVassal = strat.VassalTributePercent.ContainsKey((int)banner);
            draw.Text($"{Catalog.Faction(banner).Name} [{rel}] · WAR EXH {exh}%{(isVassal ? " · VASSAL" : "")}", 62, dy, 14, Ink.Text);
            Button(new(62, dy + 24, 298, 32), "ENFORCE STATUS QUO (100% EXH)",
                () => Apply(new EnforceStatusQuo(banner)), rel == Relation.War && exh >= 100, false);
            Button(new(374, dy + 24, 314, 32), "OFFER VASSALAGE (15% TRIBUTE)",
                () => Apply(new OfferVassalage(banner, 15)), !isVassal, isVassal);
            dy += 74;
        }

        // Right: Limit Orders, Price History, Couriers & Moon Drills
        RectPanel(new(726, 254, 679, 578));
        draw.Head("EXCHANGE ORDERS, COURIERS & DRILLS", 747, 272, 24, Ink.Amber);
        var q = campaign.Market(sector, commodity);
        var hist = campaign.GetPriceHistory(sector, commodity);
        Label($"{Catalog.Sector(sector).Name} {commodity}: ASK {q.Ask} / BID {q.Bid} · HISTORY SAMPLES: {hist.Count}", 747, 308, Ink.Text);
        Button(new(747, 340, 310, 34), $"STANDING BUY LIMIT 5t @ {q.Ask}",
            () => Apply(new PlaceLimitOrder(sector, commodity, true, q.Ask, 5)), true, false);
        Button(new(1070, 340, 314, 34), $"STANDING SELL LIMIT 5t @ {q.Bid}",
            () => Apply(new PlaceLimitOrder(sector, commodity, false, q.Bid, 5)), true, false);

        Button(new(747, 392, 637, 34), $"INSTALL PASSIVE MOON DRILL AT {Catalog.Sector(sector).Name} ({Campaign.MoonDrillCost} CR)",
            () => Apply(new InstallMoonDrill(sector)), true, false);

        var dest = Catalog.Neighbors(sector).Length > 0 ? Catalog.Neighbors(sector)[0] : Catalog.Home;
        Button(new(747, 442, 637, 34), $"POST COLLATERAL COURIER (5t {commodity}, 60 CR REWARD, 150 CR ESCROW)",
            () => Apply(new PostCollateralCourier(sector, dest, commodity, 5, 60, 150)), sector != dest, false);

        var heat = campaign.GetSectorRaiderHeat(sector);
        Label($"LANE RAIDER HEAT AT {Catalog.Sector(sector).Name}: {heat:0}/100", 747, 496, heat > 50 ? Ink.Red : Ink.Mint);
        Bar(747, 520, 637, 8, heat / 100f, heat > 50 ? Ink.Red : Ink.Amber);
    }

    private void DrawCommandEndgameGalaxy()
    {
        var sector = selectedSector;
        var eg = campaign.Endgame;
        var eval = campaign.EvaluateVictoryTracks();

        // Left: Frontier Crisis & Multi-Stage Megastructures (F9)
        RectPanel(new(41, 254, 434, 578));
        draw.Head("CRISIS & MEGASTRUCTURES", 62, 272, 24, Ink.Amber);
        Label(eg.Crisis == CrisisKind.None ? "CRISIS: DORMANT" : $"CRISIS: {eg.Crisis} STAGE {eg.CrisisStage}/4 ({eg.SituationProgress}%)", 62, 306, eg.Crisis == CrisisKind.None ? Ink.Dim : Ink.Red);
        Button(new(62, 336, 190, 32), "TRIGGER FLUX STORM", () => Apply(new TriggerCrisis(CrisisKind.FluxStorm, sector)), eg.Crisis == CrisisKind.None, false);
        Button(new(262, 336, 192, 32), "PURGE SECTOR", () => Apply(new CounterCrisisSector(sector)), eg.AffectedSectors.Contains(sector.Value), false);

        var nextApp = (SituationApproach)(((int)eg.Approach + 1) % 3);
        Button(new(62, 378, 392, 32), $"APPROACH: {eg.Approach} -> {nextApp}", () => Apply(new SetCrisisApproach(nextApp)), eg.Crisis != CrisisKind.None && !eg.CrisisDefeated, false);

        draw.Head("MEGASTRUCTURES (3 STAGES)", 62, 430, 18, Ink.Amber);
        var link = Catalog.Neighbors(sector).Length > 0 ? Catalog.Neighbors(sector)[0] : Catalog.Home;
        Button(new(62, 460, 392, 34), "ADVANCE JUMP GATE PAIR", () => Apply(new AdvanceMegastructure(MegastructureKind.JumpGatePair, sector, link)), true, false);
        Button(new(62, 502, 392, 34), "ADVANCE DEEP-CORE STRIPPER", () => Apply(new AdvanceMegastructure(MegastructureKind.DeepCoreStripper, sector)), true, false);
        Button(new(62, 544, 392, 34), "ADVANCE GRAND DRYDOCK", () => Apply(new AdvanceMegastructure(MegastructureKind.GrandDrydock, sector)), true, false);

        draw.Head($"4 VICTORY CHARTERS (PRESTIGE {eval.PrestigePercent}%)", 62, 600, 18, Ink.Amber);
        Button(new(62, 630, 190, 32), "RATIFY LOGISTICS", () => Apply(new RatifyVictoryTrack(VictoryTrack.LogisticsHegemony)), eval.LogisticsReady, eval.AchievedTrack == VictoryTrack.LogisticsHegemony);
        Button(new(262, 630, 192, 32), "RATIFY TRADE", () => Apply(new RatifyVictoryTrack(VictoryTrack.TradeAlliance)), eval.TradeAllianceReady, eval.AchievedTrack == VictoryTrack.TradeAlliance);
        Button(new(62, 670, 190, 32), "RATIFY CONQUEST", () => Apply(new RatifyVictoryTrack(VictoryTrack.ConquestHegemony)), eval.ConquestReady, eval.AchievedTrack == VictoryTrack.ConquestHegemony);
        Button(new(262, 670, 192, 32), "RATIFY PRESTIGE", () => Apply(new RatifyVictoryTrack(VictoryTrack.FrontierPrestige)), eval.PrestigeReady, eval.AchievedTrack == VictoryTrack.FrontierPrestige);

        // Middle: Tabbed Sector Overview & Bookmarks (F10)
        RectPanel(new(492, 254, 444, 578));
        draw.Head("SECTOR OVERVIEW & BOOKMARKS", 513, 272, 24, Ink.Amber);
        var ox = 513;
        foreach (var ot in Enum.GetValues<OverviewTab>())
        {
            var tab = ot;
            var label = tab == OverviewTab.Structures ? "BASES" : tab.ToString().ToUpperInvariant();
            Button(new(ox, 308, 96, 28), label, () => overviewTab = tab, true, overviewTab == tab);
            ox += 102;
        }
        Button(new(513, 344, 196, 30), overviewSortFrozen ? "SORT: FROZEN" : "SORT: LIVE DIST", () => overviewSortFrozen = !overviewSortFrozen, true, overviewSortFrozen);
        Button(new(718, 344, 196, 30), "DROP BOOKMARK HERE",
            () => Apply(new DropBookmark(campaign.Flagship.Sector, $"Mark {(campaign.State.Bookmarks?.Count ?? 0) + 1}", campaign.Flagship.Position)), true, false);

        var rows = campaign.GetSectorOverview(overviewTab, overviewSortFrozen);
        var ry = 390;
        for (var i = 0; i < Math.Min(rows.Count, 12); i++)
        {
            var row = rows[i];
            draw.Text($"{row.Label} ({row.Category})", 513, ry, 13, Ink.Text);
            draw.Right($"{row.Distance:0}u · {row.Detail}", 914, ry, 12, Ink.Dim);
            ry += 28;
        }

        // Right: Atlas Lenses, Security Tiers & Contextual Side Objectives (F10)
        RectPanel(new(953, 254, 452, 578));
        draw.Head("ATLAS LENSES & OBJECTIVES", 974, 272, 24, Ink.Amber);
        Label($"SECURITY TIER: {campaign.GetSecurityTier(sector)}  ·  IRONMAN: {(campaign.IsIronman ? "ON" : "OFF")}", 974, 306, Ink.Mint);
        var ly = 338;
        foreach (var l in Enum.GetValues<AtlasLens>())
        {
            var lens = l;
            var reading = campaign.GetAtlasLensReading(sector, lens);
            Button(new(974, ly, 410, 32), $"LENS: {lens.ToString().ToUpperInvariant()} ({reading.Label})", () => atlasLens = lens, true, atlasLens == lens);
            ly += 38;
        }

        draw.Head("CONTEXTUAL SIDE OBJECTIVES", 974, 548, 18, Ink.Amber);
        var objs = campaign.EvaluateSideObjectives();
        var sy = 582;
        if (objs.Count == 0)
            Label("All systems nominal — no active hints.", 974, sy, Ink.Mint);
        else
        {
            foreach (var obj in objs)
            {
                draw.Text(obj.Title.ToUpperInvariant(), 974, sy, 14, Ink.Amber);
                draw.Text(Trim(obj.Hint, 410, 12), 974, sy + 18, 12, Ink.Dim);
                sy += 46;
            }
        }
    }
}

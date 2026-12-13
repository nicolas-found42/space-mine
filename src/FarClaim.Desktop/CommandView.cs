using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal enum CommandTab { Tactics, HubsOfficers, ExploreIntel, DiplomacyMarket, EndgameGalaxy, Mining }

internal sealed partial class FarClaimGame
{
    private CommandTab commandTab = CommandTab.Tactics;
    private OverviewTab overviewTab = OverviewTab.Mining;
    private bool overviewSortFrozen;
    private AtlasLens atlasLens = AtlasLens.Standard;

    private void DrawCommandDeck()
    {
        Heading(commandTab == CommandTab.Mining ? "Mining operations" : "Command & operations",
            commandTab == CommandTab.Mining ? "Q surveys nearby seams. Mark a face to guide matching crews. F1 returns to the helm." :
            "Manage squadrons, overheating, combined-arms tactics, hubs, officers, exploration, diplomacy, and endgame.");

        var tabs = new (CommandTab Tab, string Label, int Width)[]
        {
            (CommandTab.Tactics, "TACTICS & FLEET", 168),
            (CommandTab.HubsOfficers, "HUBS & OFFICERS", 172),
            (CommandTab.ExploreIntel, "EXPLORE & INTEL", 172),
            (CommandTab.DiplomacyMarket, "DIPLOMACY & MKT", 178),
            (CommandTab.EndgameGalaxy, "ENDGAME & GALAXY", 184),
            (CommandTab.Mining, "MINING   V", 142)
        };
        var tx = 41;
        foreach (var t in tabs)
        {
            var tab = t.Tab;
            TabButton(new(tx, 206, t.Width, 34), t.Label, () => commandTab = tab, true, commandTab == tab);
            tx += t.Width + 8;
        }

        switch (commandTab)
        {
            case CommandTab.Mining: DrawMining(); break;
            case CommandTab.Tactics: DrawCommandTactics(); break;
            case CommandTab.HubsOfficers: DrawCommandHubsOfficers(); break;
            case CommandTab.ExploreIntel: DrawCommandExploreIntel(); break;
            case CommandTab.DiplomacyMarket: DrawCommandDiplomacyMarket(); break;
            case CommandTab.EndgameGalaxy: DrawCommandEndgameGalaxy(); break;
        }
    }

    private static T NextEnum<T>(T value) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        var idx = Array.IndexOf(values, value);
        return values[(idx + 1) % values.Length];
    }

    private void DrawCommandTactics()
    {
        var ship = campaign.Find(selectedShip) ?? campaign.Flagship;
        var sector = ship.Sector;

        RectPanel(new(41, 254, 434, 578));
        draw.Head("SQUADRONS & WITHDRAWAL", 62, 268, 24, Ink.Amber);
        draw.SectionRule(62, 294, 392, "WING COMMAND", Ink.Cyan);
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
        {
            draw.Card(new(62, y, 392, 46), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Dim, 2);
            Label("No squadrons defined yet.", 76, y + 14, Ink.Dim);
        }
        else
        {
            for (var i = 0; i < Math.Min(snap.Squadrons.Count, 5); i++)
            {
                var sq = snap.Squadrons[i];
                var ready = sq.ActiveMembers >= sq.TargetCount;
                draw.Card(new(62, y - 3, 190, 36), Ink.CardTop, Ink.Inset, Ink.Border, ready ? Ink.Mint : Ink.Amber, 3);
                draw.Text($"{sq.Name} ({sq.ActiveMembers}/{sq.TargetCount} +{sq.Queued})", 72, y + 7, 13, Ink.Text);
                Button(new(258, y, 82, 30), "ASSIGN", () => Apply(new AssignToSquadron(sq.Id, ship.Id)), ship.Id != campaign.State.Flagship, false);
                Button(new(348, y, 106, 30), "REINFORCE", () => Apply(new ReinforceSquadron(sq.Id)), true, false);
                y += 42;
            }
        }

        RectPanel(new(492, 254, 444, 578));
        draw.Head("OVERHEAT & REPAIR PASTE", 513, 268, 24, Ink.Amber);
        draw.Card(new(513, 300, 401, 32), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Cyan, 3);
        Label($"SHIP: {ship.Name} ({Catalog.Ship(ship.Hull).Name})  ·  PASTE: {ship.RepairPaste}", 525, 308, Ink.Text);
        var slots = new[] { Slot.Drive, Slot.Beam, Slot.Shield, Slot.Gun };
        var oy = 342;
        var phase = reducedMotion ? 0f : worldTime * 24f;
        foreach (var sl in slots)
        {
            var s = sl;
            var ovh = Campaign.IsOverheated(ship, s);
            var wear = Campaign.GetModuleWear(ship, s);
            var burned = Campaign.IsModuleBurnedOut(ship, s);
            var stateColor = burned ? Ink.Red : ovh ? Ink.Amber : Ink.Mint;
            draw.Card(new(513, oy - 3, 200, 38), Ink.CardTop, Ink.Inset, Ink.Border, stateColor, 3);
            draw.Text($"{s.ToString().ToUpperInvariant()}  WEAR {wear:0}%", 524, oy + 2, 13, burned ? Ink.Red : ovh ? Ink.Amber : Ink.Text);
            draw.SegmentedBar(524, oy + 22, 178, 6, wear / 100f, burned ? Ink.Red : wear > 60f ? Ink.Amber : Ink.Mint, Ink.Line, 8, burned || ovh, phase);
            Button(new(720, oy, 194, 32), burned ? "BURNED OUT" : ovh ? "OVERHEATING (+45%)" : "ENABLE OVERHEAT",
                () => Apply(new ToggleOverheat(ship.Id, s)), !burned, ovh);
            oy += 44;
        }
        Button(new(513, 536, 194, 36), $"BUY PASTE ({Campaign.RepairPastePrice} CR)",
            () => Apply(new BuyRepairPaste(ship.Id, 1)), campaign.CanServiceAtYard(ship), false);
        Button(new(720, 536, 194, 36), "APPLY PASTE (-50%)",
            () => Apply(new ApplyRepairPaste(ship.Id)), ship.RepairPaste > 0, false);

        var dmgType = Campaign.WeaponDamageType(ship.Fit.Gun);
        var vsShield = Campaign.DamageMultiplier(dmgType, true);
        var vsHull = Campaign.DamageMultiplier(dmgType, false);
        draw.Card(new(513, 588, 401, 108), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
        draw.SectionRule(525, 598, 377, "WEAPON DAMAGE PROFILE", Ink.Amber, dmgType.ToString().ToUpperInvariant());
        Label(Catalog.Part(ship.Fit.Gun).Name, 525, 620, Ink.Text);
        Label($"VS SHIELDS {vsShield:0.00}x", 525, 646, Ink.Cyan);
        draw.SegmentedBar(680, 650, 220, 6, Math.Clamp(vsShield / 1.5f, 0f, 1f), Ink.Cyan, Ink.Line, 8);
        Label($"VS HULL    {vsHull:0.00}x", 525, 668, Ink.Mint);
        draw.SegmentedBar(680, 672, 220, 6, Math.Clamp(vsHull / 1.5f, 0f, 1f), Ink.Mint, Ink.Line, 8);

        RectPanel(new(953, 254, 452, 578));
        draw.Head("COMBINED-ARMS TACTICS", 974, 268, 24, Ink.Amber);
        draw.SectionRule(974, 294, 410, "ENGAGEMENT CONTROL", Ink.Cyan);
        var paused = campaign.State.TacticalPaused;
        Button(new(974, 312, 410, 34), paused ? "TACTICAL PAUSE: ENGAGED" : "TACTICAL PAUSE: LIVE",
            () => Apply(new SetTacticalPause(!paused)), true, paused);

        Label("DOCTRINE", 974, 362, Ink.Dim);
        draw.BadgeRight(1384, 359, ship.Doctrine.ToString().ToUpperInvariant(), Ink.Cyan);
        var nextDoc = NextEnum(ship.Doctrine);
        Button(new(974, 386, 410, 34), $"CYCLE DOCTRINE -> {nextDoc}",
            () => Apply(new SetShipDoctrine(ship.Id, nextDoc, ship.Role, ship.Drones)), true, false);

        Label("FLEET ROLE", 974, 436, Ink.Dim);
        draw.BadgeRight(1384, 433, ship.Role.ToString().ToUpperInvariant(), Ink.Mint);
        var nextRole = NextEnum(ship.Role);
        Button(new(974, 460, 410, 34), $"CYCLE ROLE -> {nextRole}",
            () => Apply(new SetShipDoctrine(ship.Id, ship.Doctrine, nextRole, ship.Drones)), true, false);

        Label("UTILITY DRONES", 974, 510, Ink.Dim);
        draw.BadgeRight(1384, 507, ship.Drones.ToString().ToUpperInvariant(), ship.Drones == DroneMode.None ? Ink.Faint : Ink.Amber);
        var nextDrone = NextEnum(ship.Drones);
        Button(new(974, 534, 410, 34), $"CYCLE DRONES -> {nextDrone}",
            () => Apply(new SetShipDoctrine(ship.Id, ship.Doctrine, ship.Role, nextDrone)), true, false);

        var focusId = campaign.GetFocusTarget(sector);
        var hostile = campaign.State.Ships.Find(s => s.Alive && s.Sector == sector && campaign.Between(Banner.Freehold, s.Banner) == Relation.War);
        draw.Card(new(974, 580, 410, 28), Ink.CardTop, Ink.Inset, Ink.Border, focusId is not null ? Ink.Red : Ink.Dim, 3);
        Label(focusId is { } fid && campaign.Find(fid) is { } fs ? $"FOCUS TARGET: {fs.Name}" : "FOCUS TARGET: NONE", 986, 586, Ink.Amber);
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

        RectPanel(new(41, 254, 434, 578));
        draw.Head("HUBS & REINFORCEMENT", 62, 268, 24, Ink.Amber);
        var bonus = campaign.EvaluateSupplyLineBonus(sector);
        draw.Card(new(62, 298, 392, 54), Ink.CardTop, Ink.Inset, Ink.Border, owned ? Ink.Mint : Ink.Dim, 3);
        Label($"SECTOR: {Catalog.Sector(sector).Name}  ({(owned ? port!.Specialization.ToString() : "NOT OWNED")})", 74, 305, Ink.Text);
        Label($"SUPPLY CHAIN: {bonus.ConnectedSpecializedHubs} HUBS · TIER {bonus.PartTier} · +{MathF.Round((bonus.HullMultiplier - 1f) * 100)}%", 74, 327, Ink.Mint);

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
        {
            draw.Card(new(62, 632, 392, 28), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
            Label($"REINFORCED WINDOW: {port.ReinforcedSeconds}s REMAINING", 74, 638, Ink.Amber);
        }

        RectPanel(new(492, 254, 444, 578));
        draw.Head("OFFICERS & LOYALTY", 513, 268, 24, Ink.Amber);
        var gov = campaign.Governance;
        Button(new(513, 312, 198, 34), $"CAPTAIN ({Campaign.OfficerRecruitCost} CR)",
            () => Apply(new RecruitOfficer($"Capt. {gov.NextOfficerId + 1}", OfficerRole.Captain, OfficerTrait.PrecisionCutter)), true, false);
        Button(new(720, 312, 194, 34), $"CHIEF ({Campaign.OfficerRecruitCost} CR)",
            () => Apply(new RecruitOfficer($"Chief {gov.NextOfficerId + 1}", OfficerRole.StationChief, OfficerTrait.ChiefMetallurgist)), true, false);

        var oy = 362;
        if (gov.Officers.Count == 0)
        {
            draw.Card(new(513, oy, 401, 46), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Dim, 2);
            Label("No officers recruited yet.", 527, oy + 14, Ink.Dim);
        }
        else
        {
            for (var i = 0; i < Math.Min(gov.Officers.Count, 6); i++)
            {
                var o = gov.Officers[i];
                var loyColor = o.Loyalty < 30 ? Ink.Red : o.Loyalty >= 70 ? Ink.Mint : Ink.Amber;
                draw.Card(new(513, oy - 3, 200, 36), Ink.CardTop, Ink.Inset, Ink.Border, loyColor, 3);
                draw.Text($"{o.Name} L{o.Level} · {o.Loyalty}%", 524, oy + 1, 13, o.Loyalty < 30 ? Ink.Red : Ink.Text);
                draw.SegmentedBar(524, oy + 20, 178, 5, o.Loyalty / 100f, loyColor, Ink.Line, 5);
                Button(new(718, oy, 94, 28), "ASSIGN", () =>
                    Apply(o.Role == OfficerRole.Captain
                        ? new AssignOfficer(o.Id, Ship: selectedShip.Value > 0 ? selectedShip : campaign.Flagship.Id)
                        : new AssignOfficer(o.Id, Sector: sector)), true, false);
                Button(new(818, oy, 96, 28), "BONUS 100", () => Apply(new RewardOfficer(o.Id, 100)), true, false);
                oy += 40;
            }
        }

        RectPanel(new(953, 254, 452, 578));
        draw.Head("DOCTRINES & DIRECTIVES", 974, 268, 24, Ink.Amber);
        draw.KpiTile(new(974, 298, 132, 42), "DATA", $"{gov.OperationalData}", Ink.Mint);
        draw.KpiTile(new(1113, 298, 132, 42), "RESPEC DEBT", $"{gov.RespecDebt}", gov.RespecDebt > 0 ? Ink.Red : Ink.Dim);
        draw.KpiTile(new(1252, 298, 132, 42), "AUTHORITY", $"{gov.CharterAuthority}", Ink.Amber);

        var dy = 348;
        foreach (var br in Enum.GetValues<DoctrineBranch>())
        {
            var branch = br;
            var rank = campaign.GetDoctrineRank(branch);
            draw.Card(new(974, dy - 2, 210, 34), Ink.CardTop, Ink.Inset, Ink.Border, rank > 0 ? Ink.Mint : Ink.Line, 2);
            draw.Text($"{branch.ToString().ToUpperInvariant()} {rank}/5", 984, dy + 2, 12, Ink.Text);
            draw.SegmentedBar(984, dy + 20, 190, 5, rank / 5f, Ink.Mint, Ink.Line, 5);
            Button(new(1190, dy, 194, 30), $"UNLOCK ({100 * (rank + 1)} DATA)",
                () => Apply(new UnlockDoctrineRank(branch)), rank < 5 && gov.RespecDebt == 0 && gov.OperationalData >= 100 * (rank + 1), false);
            dy += 36;
        }
        Button(new(974, 494, 410, 30), "RESPEC DOCTRINES (50% XP DEBT)", () => Apply(new RespecDoctrines()), true, false);

        var nextPol = NextEnum(gov.Policy);
        Button(new(974, 532, 410, 34), $"POLICY: {gov.Policy} -> {nextPol}", () => Apply(new SetOperatingPolicy(nextPol)), true, false);

        draw.SectionRule(974, 580, 410, "CHARTER DIRECTIVES", Ink.Amber, "20 AUTH");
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

        RectPanel(new(41, 254, 434, 578));
        draw.Head("PROBES & EXCAVATIONS", 62, 268, 24, Ink.Amber);
        draw.SectionRule(62, 294, 392, "SUBSPACE TELEMETRY", Ink.Cyan);
        Button(new(62, 312, 392, 36), $"LAUNCH SCAN PROBE AT {Catalog.Sector(sector).Name} ({Campaign.ProbeCostCredits} CR)",
            () => Apply(new LaunchScanProbe(sector)), true, false);

        var ay = 364;
        var activeAnoms = exp.Anomalies.FindAll(a => !a.Resolved);
        if (activeAnoms.Count == 0)
        {
            draw.Card(new(62, ay, 392, 48), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Dim, 2);
            Label("No active anomalies. Launch a probe to triangulate sites.", 74, ay + 15, Ink.Dim);
        }
        else
        {
            for (var i = 0; i < Math.Min(activeAnoms.Count, 4); i++)
            {
                var a = activeAnoms[i];
                draw.Card(new(62, ay - 2, 392, 56), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Cyan, 3);
                draw.Text($"{a.Kind} @ {Catalog.Sector(a.Sector).Name} ({a.StagesDone}/{a.StagesTotal})", 72, ay + 2, 13, Ink.Text);
                Button(new(62, ay + 20, 126, 28), "SALVAGE", () => Apply(new ResolveAnomaly(a.Id, AnomalyChoice.SalvageMaterials)), true, false);
                Button(new(195, ay + 20, 126, 28), "DATA", () => Apply(new ResolveAnomaly(a.Id, AnomalyChoice.ExtractData)), true, false);
                Button(new(328, ay + 20, 126, 28), "RELIC", () => Apply(new ResolveAnomaly(a.Id, AnomalyChoice.StabilizeRelic)), true, false);
                ay += 62;
            }
        }

        RectPanel(new(492, 254, 444, 578));
        draw.Head("BLUEPRINT ME / TE RESEARCH", 513, 268, 24, Ink.Amber);
        draw.SectionRule(513, 296, 401, "HULL EFFICIENCY", Ink.Mint, $"{Campaign.BlueprintResearchCredits}CR + {Campaign.BlueprintResearchData}D");
        var by = 332;
        foreach (var h in Enum.GetValues<Hull>())
        {
            var hull = h;
            var (matScale, workScale) = campaign.BlueprintEfficiencyFor(hull);
            draw.Card(new(513, by - 3, 222, 36), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Cyan, 2);
            draw.Text(Trim($"{Catalog.Ship(hull).Name}: M{matScale:0.00} T{workScale:0.00}", 206, 13), 522, by + 6, 13, Ink.Text);
            Button(new(742, by, 82, 30), "+ME", () => Apply(new ResearchBlueprint(hull, true)), true, false);
            Button(new(832, by, 82, 30), "+TE", () => Apply(new ResearchBlueprint(hull, false)), true, false);
            by += 44;
        }

        RectPanel(new(953, 254, 452, 578));
        draw.Head("RELICS & RIVAL INTEL", 974, 268, 24, Ink.Amber);
        draw.SectionRule(974, 296, 410, "RECOVERED ARTIFACTS", Ink.Amber);
        var ry = 320;
        if (exp.Relics.Count == 0)
        {
            draw.Card(new(974, ry, 410, 44), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Dim, 2);
            Label("No collectible Relics recovered yet.", 988, ry + 13, Ink.Dim);
        }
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

        var iy = 516;
        draw.SectionRule(974, iy, 410, "RIVAL INTEL TIERS (0-100)", Ink.Cyan);
        iy += 28;
        foreach (var b in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper })
        {
            var score = campaign.GetBannerIntel(b);
            var tier = campaign.GetIntelTier(b);
            var bColor = AtlasBoard.BannerColor(b);
            draw.Card(new(974, iy - 3, 410, 44), Ink.CardTop, Ink.Inset, Ink.Border, bColor, 3);
            draw.Text($"{Catalog.Faction(b).Name}: {score}/100", 986, iy + 2, 14, Ink.Text);
            draw.BadgeRight(1372, iy + 1, tier.ToString().ToUpperInvariant(), bColor);
            draw.SegmentedBar(986, iy + 24, 386, 7, score / 100f, bColor, Ink.Line, 10);
            iy += 52;
        }
    }

    private void DrawCommandDiplomacyMarket()
    {
        var sector = selectedSector;
        var strat = campaign.Strategic;

        RectPanel(new(41, 254, 668, 578));
        draw.Head("STRUCTURED DIPLOMACY & INFLUENCE", 62, 268, 24, Ink.Amber);
        draw.SectionRule(62, 294, 626, "WARRANTS & COMMERCIAL INFLUENCE", Ink.Cyan);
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
            var bColor = AtlasBoard.BannerColor(banner);
            draw.Card(new(62, dy - 4, 626, 74), Ink.CardTop, Ink.Inset, Ink.Border, bColor, 3);
            draw.Text($"{Catalog.Faction(banner).Name}", 76, dy + 2, 15, bColor);
            draw.Badge(254, dy, rel.ToString().ToUpperInvariant(), rel == Relation.War ? Ink.Red : rel == Relation.Trade ? Ink.Mint : Ink.Dim, rel != Relation.Neutral);
            if (isVassal) draw.Badge(342, dy, "VASSAL", Ink.Amber, true);
            draw.Right($"WAR EXH {exh}%", 674, dy + 2, 13, exh >= 80 ? Ink.Red : Ink.Dim);
            draw.SegmentedBar(464, dy + 18, 210, 5, exh / 100f, exh >= 80 ? Ink.Red : Ink.Amber, Ink.Line, 8);
            Button(new(74, dy + 29, 292, 32), "ENFORCE STATUS QUO (100% EXH)",
                () => Apply(new EnforceStatusQuo(banner)), rel == Relation.War && exh >= 100, false);
            Button(new(378, dy + 29, 298, 32), "OFFER VASSALAGE (15% TRIBUTE)",
                () => Apply(new OfferVassalage(banner, 15)), !isVassal, isVassal);
            dy += 84;
        }

        RectPanel(new(726, 254, 679, 578));
        draw.Head("EXCHANGE ORDERS, COURIERS & DRILLS", 747, 268, 24, Ink.Amber);
        var q = campaign.Market(sector, commodity);
        var hist = campaign.GetPriceHistory(sector, commodity);
        draw.Card(new(747, 298, 637, 32), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
        Label($"{Catalog.Sector(sector).Name} {commodity}: ASK {q.Ask} / BID {q.Bid} · HISTORY SAMPLES: {hist.Count}", 760, 306, Ink.Text);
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
        var heatHot = heat > 50;
        draw.Card(new(747, 490, 637, 50), Ink.CardTop, Ink.Inset, Ink.Border, heatHot ? Ink.Red : Ink.Mint, 3);
        Label($"LANE RAIDER HEAT AT {Catalog.Sector(sector).Name}: {heat:0}/100", 760, 498, heatHot ? Ink.Red : Ink.Mint);
        draw.SegmentedBar(760, 522, 610, 8, heat / 100f, heatHot ? Ink.Red : Ink.Amber, Ink.Line, 12, heatHot, reducedMotion ? 0f : worldTime * 24f);
    }

    private void DrawCommandEndgameGalaxy()
    {
        var sector = selectedSector;
        var eg = campaign.Endgame;
        var eval = campaign.EvaluateVictoryTracks();

        RectPanel(new(41, 254, 434, 578));
        draw.Head("CRISIS & MEGASTRUCTURES", 62, 268, 24, Ink.Amber);
        var crisisActive = eg.Crisis != CrisisKind.None;
        draw.Card(new(62, 298, 392, 30), Ink.CardTop, Ink.Inset, crisisActive ? Ink.Red : Ink.Border, crisisActive ? Ink.Red : Ink.Dim, 3);
        if (crisisActive) draw.HazardStrip(new(66, 299, 384, 28), Ink.Alpha(Ink.Red, 75), reducedMotion ? 0f : worldTime * 20f);
        Label(crisisActive ? $"CRISIS: {eg.Crisis} STAGE {eg.CrisisStage}/4 ({eg.SituationProgress}%)" : "CRISIS: DORMANT",
            74, 305, crisisActive ? Ink.Red : Ink.Dim);
        Button(new(62, 336, 190, 32), "TRIGGER FLUX STORM", () => Apply(new TriggerCrisis(CrisisKind.FluxStorm, sector)), eg.Crisis == CrisisKind.None, false);
        Button(new(262, 336, 192, 32), "PURGE SECTOR", () => Apply(new CounterCrisisSector(sector)), eg.AffectedSectors.Contains(sector.Value), false);

        var nextApp = NextEnum(eg.Approach);
        Button(new(62, 378, 392, 32), $"APPROACH: {eg.Approach} -> {nextApp}", () => Apply(new SetCrisisApproach(nextApp)), eg.Crisis != CrisisKind.None && !eg.CrisisDefeated, false);

        draw.SectionRule(62, 430, 392, "MEGASTRUCTURES", Ink.Cyan, "3 STAGES");
        var link = Catalog.Neighbors(sector).Length > 0 ? Catalog.Neighbors(sector)[0] : Catalog.Home;
        Button(new(62, 460, 392, 34), "ADVANCE JUMP GATE PAIR", () => Apply(new AdvanceMegastructure(MegastructureKind.JumpGatePair, sector, link)), true, false);
        Button(new(62, 502, 392, 34), "ADVANCE DEEP-CORE STRIPPER", () => Apply(new AdvanceMegastructure(MegastructureKind.DeepCoreStripper, sector)), true, false);
        Button(new(62, 544, 392, 34), "ADVANCE GRAND DRYDOCK", () => Apply(new AdvanceMegastructure(MegastructureKind.GrandDrydock, sector)), true, false);

        draw.SectionRule(62, 594, 392, "4 VICTORY CHARTERS", Ink.Amber, $"PRESTIGE {eval.PrestigePercent}%");
        draw.SegmentedBar(62, 614, 392, 6, eval.PrestigePercent / 100f, Ink.Amber, Ink.Line, 10);
        Button(new(62, 630, 190, 32), "RATIFY LOGISTICS", () => Apply(new RatifyVictoryTrack(VictoryTrack.LogisticsHegemony)), eval.LogisticsReady, eval.AchievedTrack == VictoryTrack.LogisticsHegemony);
        Button(new(262, 630, 192, 32), "RATIFY TRADE", () => Apply(new RatifyVictoryTrack(VictoryTrack.TradeAlliance)), eval.TradeAllianceReady, eval.AchievedTrack == VictoryTrack.TradeAlliance);
        Button(new(62, 670, 190, 32), "RATIFY CONQUEST", () => Apply(new RatifyVictoryTrack(VictoryTrack.ConquestHegemony)), eval.ConquestReady, eval.AchievedTrack == VictoryTrack.ConquestHegemony);
        Button(new(262, 670, 192, 32), "RATIFY PRESTIGE", () => Apply(new RatifyVictoryTrack(VictoryTrack.FrontierPrestige)), eval.PrestigeReady, eval.AchievedTrack == VictoryTrack.FrontierPrestige);

        RectPanel(new(492, 254, 444, 578));
        draw.Head("SECTOR OVERVIEW & BOOKMARKS", 513, 268, 24, Ink.Amber);
        var ox = 513;
        foreach (var ot in Enum.GetValues<OverviewTab>())
        {
            var tab = ot;
            var label = tab == OverviewTab.Structures ? "BASES" : tab.ToString().ToUpperInvariant();
            TabButton(new(ox, 308, 96, 28), label, () => overviewTab = tab, true, overviewTab == tab);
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
            if (i % 2 == 0) draw.Box(new(513, ry - 3, 401, 24), Ink.Alpha(Ink.CardTop, 100));
            draw.Rect(513, ry + 1, 3, 15, Ink.Cyan);
            draw.Text($"{row.Label} ({row.Category})", 522, ry + 1, 13, Ink.Text);
            draw.Right($"{row.Distance:0}u · {row.Detail}", 910, ry + 1, 12, Ink.Dim);
            ry += 28;
        }

        RectPanel(new(953, 254, 452, 578));
        draw.Head("ATLAS LENSES & OBJECTIVES", 974, 268, 24, Ink.Amber);
        draw.Card(new(974, 298, 410, 30), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Mint, 3);
        DrawTrimmed($"TIER: {campaign.GetSecurityTier(sector)}", 986, 305, 260, 14, Ink.Mint);
        draw.BadgeRight(1374, 303, campaign.IsIronman ? "IRONMAN ON" : "IRONMAN OFF", campaign.IsIronman ? Ink.Amber : Ink.Dim);
        var ly = 338;
        foreach (var l in Enum.GetValues<AtlasLens>())
        {
            var lens = l;
            var reading = campaign.GetAtlasLensReading(sector, lens);
            Button(new(974, ly, 410, 32), $"LENS: {lens.ToString().ToUpperInvariant()} ({reading.Label})", () => atlasLens = lens, true, atlasLens == lens);
            ly += 38;
        }

        draw.SectionRule(974, 548, 410, "CONTEXTUAL SIDE OBJECTIVES", Ink.Amber);
        var objs = campaign.EvaluateSideObjectives();
        var sy = 576;
        if (objs.Count == 0)
        {
            draw.Card(new(974, sy, 410, 42), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Mint, 3);
            Label("All systems nominal — no active hints.", 988, sy + 12, Ink.Mint);
        }
        else
        {
            foreach (var obj in objs)
            {
                draw.Card(new(974, sy, 410, 44), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
                draw.Text(obj.Title.ToUpperInvariant(), 986, sy + 5, 13, Ink.Amber);
                draw.Text(Trim(obj.Hint, 386, 12), 986, sy + 23, 12, Ink.Dim);
                sy += 50;
            }
        }
    }
}

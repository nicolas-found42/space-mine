using System.Numerics;
using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class FeatureGapScenarios
{
    public static void SquadronsAndOutliner()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var home = game.At(Catalog.Home).Port!;
        home.Stock = home.Stock + new Load(Alloy: 80, Cells: 40);
        game.Of(Banner.Freehold).Credits = 6000;

        var order = new Order(Duty.Patrol, Catalog.Home, Catalog.Home);
        var r1 = game.Execute(new CreateSquadron("Wake Guard", Catalog.Home, order, Hull.Escort, 2));
        Check.That(r1.Ok, r1.Message);
        var squadId = game.State.Squadrons![0].Id;

        var r2 = game.Execute(new ReinforceSquadron(squadId));
        Check.That(r2.Ok, r2.Message);
        Check.That(home.Build is { Squadron: { } sq } && sq == squadId, "Reinforce did not queue a squadron hull.");
        var snapDuring = game.GetOutlinerSnapshot();
        Check.That(snapDuring.Squadrons.Count == 1 && snapDuring.Squadrons[0].Queued == 1, "Outliner missed queued squadron reinforcement.");

        Check.Tick(game, 30 * Campaign.TicksPerSecond);
        var squad = game.FindSquadron(squadId)!;
        Check.That(squad.Members.Count == 1, $"Launched hull did not auto-join squadron (members={squad.Members.Count}).");
        var escort = game.Find(squad.Members[0])!;
        Check.That(escort.Crew >= escort.RequiredCrew && escort.Order.Duty == Duty.Patrol, "Launched squadron hull did not crew and assume standing order.");

        // Verify player auto-repair and auto-resume withdrawal toggle.
        var r3 = game.Execute(new SetAutoResumeWithdrawals(true));
        Check.That(r3.Ok, r3.Message);
        escort.HitPoints = escort.MaximumHull * 0.4f;
        var r4 = game.Execute(new Withdraw(escort.Id, Catalog.Home));
        Check.That(r4.Ok, r4.Message);
        Check.Tick(game, 10 * Campaign.TicksPerSecond);
        Check.That(escort.Withdrawal is null && escort.HitPoints >= escort.MaximumHull * 0.9f && escort.Order.Duty == Duty.Patrol,
            $"Auto-resume withdrawal failed: withdrawal={escort.Withdrawal?.Phase}, hp={escort.HitPoints}/{escort.MaximumHull}.");
        var snapAfter = game.GetOutlinerSnapshot();
        Check.That(snapAfter.AutoResumeWithdrawals && snapAfter.Ships.Count >= 1 && snapAfter.Relays.Count >= 1,
            "Outliner snapshot missing fleet or relay telemetry.");
    }

    public static void FitDoctrinesAndUndo()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 4000;
        var ship = game.Flagship;
        var initialFit = ship.Fit;
        var proposed = initialFit.With(Slot.Core, Module.HotCore).With(Slot.Drive, Module.Torch).With(Slot.Gun, Module.ArcLance);

        var ghost = game.SimulateFit(ship.Id, proposed);
        Check.That(ghost.Blocker is null && ghost.ChangedSlots == 3 && ghost.ProposedProfile.WeaponBurstDps > ghost.CurrentProfile.WeaponBurstDps,
            $"Ghost fit preview failed: blocker={ghost.Blocker}, changed={ghost.ChangedSlots}.");

        var saveRes = game.Execute(new SaveFitDoctrine("Strike Rig", ship.Hull, proposed));
        Check.That(saveRes.Ok, saveRes.Message);
        var docId = game.State.FitDoctrines![0].Id;

        var creditsBefore = game.Credits;
        var applyRes = game.Execute(new ApplyFitDoctrine(ship.Id, docId));
        Check.That(applyRes.Ok, applyRes.Message);
        Check.That(ship.Fit == proposed && game.Credits == creditsBefore - ghost.NetCost,
            $"Doctrine apply mismatch: credits {game.Credits} vs expected {creditsBefore - ghost.NetCost}.");
        Check.That(game.CanUndoRefit(ship.Id), "UndoRefit should be available right after doctrine refit.");

        var undoRes = game.Execute(new UndoRefit(ship.Id));
        Check.That(undoRes.Ok, undoRes.Message);
        Check.That(ship.Fit == initialFit && game.Credits == creditsBefore,
            $"UndoRefit did not restore exact fit and credits ({game.Credits} vs {creditsBefore}).");
    }

    public static void OverheatAndDamageMatrix()
    {
        // Verify 3-damage-type vs shield/armor counter matrix.
        Check.That(Campaign.DamageMultiplier(Campaign.WeaponDamageType(Module.ArcLance), true) >
                   Campaign.DamageMultiplier(Campaign.WeaponDamageType(Module.Coilgun), true),
            "EM ArcLance should deal higher multiplier to shields than Kinetic Coilgun.");
        Check.That(Campaign.DamageMultiplier(Campaign.WeaponDamageType(Module.Coilgun), false) >
                   Campaign.DamageMultiplier(Campaign.WeaponDamageType(Module.ArcLance), false),
            "Kinetic Coilgun should deal higher multiplier to hull/armor than EM ArcLance.");

        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 1000;
        var ship = game.Flagship;

        var buyRes = game.Execute(new BuyRepairPaste(ship.Id, 2));
        Check.That(buyRes.Ok && ship.RepairPaste == 2, buyRes.Message);

        // Undock to run active overheating until burnout.
        Check.That(game.Execute(new Dock()).Ok, "Flagship failed to undock.");
        var ovhRes = game.Execute(new ToggleOverheat(ship.Id, Slot.Gun));
        Check.That(ovhRes.Ok && Campaign.OverheatOutputMultiplier(ship, Slot.Gun) > 1.4f, "Overheat did not boost Gun output.");

        Check.Tick(game, 8 * Campaign.TicksPerSecond);
        Check.That(Campaign.IsModuleBurnedOut(ship, Slot.Gun) && Campaign.OverheatOutputMultiplier(ship, Slot.Gun) == 0f,
            $"Gun did not burn out after sustained overheat (wear={Campaign.GetModuleWear(ship, Slot.Gun)}).");

        var pasteRes = game.Execute(new ApplyRepairPaste(ship.Id));
        Check.That(pasteRes.Ok && !Campaign.IsModuleBurnedOut(ship, Slot.Gun) && ship.RepairPaste == 1 &&
                   Campaign.OverheatOutputMultiplier(ship, Slot.Gun) == 1f,
            $"RepairPaste failed to restore burned-out module (wear={Campaign.GetModuleWear(ship, Slot.Gun)}).");
    }

    public static void CombinedArmsAndTactics()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var home = game.At(Catalog.Home).Port!;
        home.Stock = home.Stock + new Load(Alloy: 80, Cells: 40);
        game.Of(Banner.Freehold).Credits = 6000;

        // Spawn 2 player escorts (one EWAR Webber, one Repair Tender) + 1 hostile Meridian ship in Home.
        var ewar = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Webber-1",
            Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Escort),
            Position = new(240, 0), HitPoints = 180, Shield = 40, Crew = 3, Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
        };
        var tender = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Tender-1",
            Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Escort),
            Position = new(260, 40), HitPoints = 180, Shield = 40, Crew = 3, Order = new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: ewar.Id)
        };
        var raider = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Meridian, Hull = Hull.Escort, Name = "Raider-1",
            Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Escort),
            Position = new(420, 0), HitPoints = 180, Shield = 40, Crew = 3, Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(ewar);
        game.State.Ships.Add(tender);
        game.State.Ships.Add(raider);
        game.Execute(new SetRelation(Banner.Meridian, Relation.War));

        ewar.HitPoints = 100f;
        ewar.Shield = 5f;
        Check.That(game.Execute(new SetShipDoctrine(ewar.Id, TargetingDoctrine.HuntRaiders, FleetRole.EwarWebber, DroneMode.Defense)).Ok, "Failed to configure EWAR ship.");
        Check.That(game.Execute(new SetShipDoctrine(tender.Id, TargetingDoctrine.ProtectHaulers, FleetRole.RepairTender, DroneMode.Repair)).Ok, "Failed to configure Tender ship.");
        Check.That(game.Execute(new SetFocusTarget(Catalog.Home, raider.Id)).Ok && game.GetFocusTarget(Catalog.Home) == raider.Id, "Failed to set focus target.");
        Check.That(game.Execute(new SetTacticalPause(true)).Ok && game.State.TacticalPaused, "Failed to engage tactical pause.");
        Check.That(game.Execute(new SetTacticalPause(false)).Ok && !game.State.TacticalPaused, "Failed to release tactical pause.");

        Check.Tick(game, 2 * Campaign.TicksPerSecond);
        Check.That(raider.EwarSlowRemaining > 0f && Campaign.EffectiveSpeedMultiplier(raider) < 0.7f,
            $"EWAR Webber did not slow raider (slow={raider.EwarSlowRemaining}).");
        Check.That(ewar.HitPoints > 100f && ewar.Shield > 5f,
            $"Repair Tender did not restore ward HP/Shield (hp={ewar.HitPoints}, shield={ewar.Shield}).");
    }

    public static void HubsFeedersAndReinforcement()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var home = game.At(Catalog.Home).Port!;
        home.Stock = home.Stock + new Load(Alloy: 40, Cells: 20);
        game.Of(Banner.Freehold).Credits = 4000;

        // Specialize Home as Industrial, install a Depot, and designate it a Core Depot.
        Check.That(game.Execute(new Construct(Catalog.Home, Facility.Depot)).Ok, "Failed to build Home Depot.");
        Check.That(game.Execute(new SetHubSpecialization(Catalog.Home, HubSpecialization.Industrial)).Ok, "Failed to specialize Home.");
        Check.That(game.Execute(new DesignateCoreDepot(Catalog.Home, true)).Ok && home.IsCoreDepot, "Failed to designate Core Depot.");

        // Place a Freehold feeder outpost on an adjacent sector with surplus ore and specialize it as Bastion.
        var neighbor = Catalog.Neighbors(Catalog.Home)[0];
        var feederPort = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Depot, Level = 1, Integrity = 220,
            Stock = new Load(Ore: 45, Alloy: 10, Cells: 10), SupplySeconds = 20
        };
        game.At(neighbor).Port = feederPort;
        game.At(neighbor).Controller = Banner.Freehold;
        Check.That(game.Execute(new SetHubSpecialization(neighbor, HubSpecialization.Bastion)).Ok && feederPort.ReinforcementArmed,
            "Bastion specialization did not arm reinforcement.");

        // Connected supply-line manufacturing bonus should recognize 2 specialized linked hubs.
        var bonus = game.EvaluateSupplyLineBonus(Catalog.Home);
        Check.That(bonus.ConnectedSpecializedHubs == 2 && bonus.PartTier == 2 && bonus.HullMultiplier > 1.15f,
            $"Supply-line bonus mismatch: hubs={bonus.ConnectedSpecializedHubs}, tier={bonus.PartTier}, mult={bonus.HullMultiplier}.");

        // Auto-feeder transfers surplus ore to Core Depot.
        var homeOreBefore = home.Stock.Ore;
        Check.Tick(game, 3 * Campaign.TicksPerSecond);
        Check.That(home.Stock.Ore > homeOreBefore && feederPort.Stock.Ore < 45,
            $"Feeder did not auto-transfer surplus ore (home={home.Stock.Ore}, feeder={feederPort.Stock.Ore}).");

        // Siege reinforcement timer triggers at 25% integrity and blocks instant capture.
        feederPort.Integrity = feederPort.MaximumIntegrity / 4 + 1;
        var attacker = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Meridian, Hull = Hull.Capital, Name = "Siege-1",
            Sector = neighbor, Next = neighbor, Fit = Catalog.DefaultFit(Hull.Capital),
            HitPoints = 620, Shield = 80, Crew = 6, Order = new(Duty.Assault, neighbor, neighbor)
        };
        game.State.Ships.Add(attacker);
        game.Execute(new SetRelation(Banner.Meridian, Relation.War));
        Check.Tick(game, 5 * Campaign.TicksPerSecond);
        Check.That(feederPort.Owner == Banner.Freehold && feederPort.ReinforcedSeconds > 0 && feederPort.Integrity >= feederPort.MaximumIntegrity / 4,
            $"Siege reinforcement failed: owner={feederPort.Owner}, reinforced={feederPort.ReinforcedSeconds}, hp={feederPort.Integrity}.");
    }

    public static void OfficersDoctrinesAndDirectives()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 3000;

        // Recruit and assign a Captain + Station Chief; verify trait bonuses and loyalty skimming/recovery.
        Check.That(game.Execute(new RecruitOfficer("Capt. Vance", OfficerRole.Captain, OfficerTrait.PrecisionCutter)).Ok, "Failed to recruit Captain.");
        Check.That(game.Execute(new RecruitOfficer("Chief Orlov", OfficerRole.StationChief, OfficerTrait.ChiefMetallurgist)).Ok, "Failed to recruit Station Chief.");
        var vance = game.Governance.Officers[0];
        var orlov = game.Governance.Officers[1];
        Check.That(game.Execute(new AssignOfficer(vance.Id, Ship: game.Flagship.Id)).Ok, "Failed to assign Captain.");
        Check.That(game.Execute(new AssignOfficer(orlov.Id, Sector: Catalog.Home)).Ok, "Failed to assign Chief.");
        Check.That(game.OfficerYieldMultiplier(game.Flagship) > 1.15f && game.OfficerRefineryMultiplier(Catalog.Home) > 1.18f,
            "Officer trait multipliers did not apply.");

        vance.Loyalty = 20;
        Check.That(game.OfficerYieldMultiplier(game.Flagship) < 0.8f, "Low-loyalty officer should incur skimming penalty.");
        Check.That(game.Execute(new RewardOfficer(vance.Id, 400)).Ok && vance.Loyalty >= 60, "Officer bonus did not restore loyalty.");

        // Doctrine unlock + XP-debt Respec + debt payoff.
        game.AwardOperationalData(350);
        Check.That(game.Execute(new UnlockDoctrineRank(DoctrineBranch.Extraction)).Ok, "Rank 1 Extraction unlock failed.");
        Check.That(game.Execute(new UnlockDoctrineRank(DoctrineBranch.Extraction)).Ok, "Rank 2 Extraction unlock failed.");
        Check.That(game.GetDoctrineRank(DoctrineBranch.Extraction) == 2 && game.Governance.OperationalData == 50, "Doctrine rank/data mismatch.");
        Check.That(game.Execute(new RespecDoctrines()).Ok && game.GetDoctrineRank(DoctrineBranch.Extraction) == 0 && game.Governance.RespecDebt == 150,
            $"Respec failed: debt={game.Governance.RespecDebt}, data={game.Governance.OperationalData}.");
        Check.That(!game.Execute(new UnlockDoctrineRank(DoctrineBranch.Logistics)).Ok, "Unlock should be blocked while XP-debt remains.");
        game.AwardOperationalData(150);
        Check.That(game.Governance.RespecDebt == 0 && game.Execute(new UnlockDoctrineRank(DoctrineBranch.Logistics)).Ok,
            "Clearing XP-debt did not re-enable doctrine unlocks.");

        // Operating policy + Charter Authority directive.
        Check.That(game.Execute(new SetOperatingPolicy(OperatingPolicy.HazardPay)).Ok, "Failed to set operating policy.");
        game.Governance.CharterAuthority = 40;
        var neighbor = Catalog.Neighbors(Catalog.Home)[0];
        var supplySector = game.At(neighbor);
        supplySector.Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay,
            Integrity = 170, Level = 1, SupplySeconds = 18, Stock = new(Alloy: 20, Cells: 10)
        };
        supplySector.Controller = Banner.Freehold;
        game.Local.Port!.Facilities |= Facilities.Shipyard;
        if (game.Local.Port.Stock.Alloy < 20 || game.Local.Port.Stock.Cells < 12) game.Local.Port.Stock = new(Alloy: 40, Cells: 30);
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        hauler.Fuel = 20;
        hauler.Sector = neighbor;
        hauler.Next = neighbor;
        hauler.TransitSeconds = 0;
        var alloyBefore = game.At(Catalog.Home).Port!.Stock.Alloy;
        var cellsBefore = game.At(Catalog.Home).Port!.Stock.Cells;
        var quote = game.QuoteRequisitionConvoy(Catalog.Home);
        Check.That(quote.Blocker is null && quote.Supplier == neighbor && quote.Carrier == hauler.Id,
            $"Requisition preflight failed to find supplier/carrier: {quote.Blocker}");
        Check.That(game.Execute(new IssueDirective(ExecutiveDirective.RequisitionConvoy, Catalog.Home)).Ok &&
            game.At(Catalog.Home).Port!.Stock.Alloy == alloyBefore && game.Governance.CharterAuthority == 20,
            "RequisitionConvoy did not reserve physical travel or deduct Charter Authority once.");
        var guard = 0;
        while (game.At(Catalog.Home).Port!.Stock.Cells < cellsBefore + 6 && guard++ < 20 * Campaign.TicksPerSecond)
            game.Step();
        Check.That(game.At(Catalog.Home).Port!.Stock.Alloy == alloyBefore + 12 &&
            game.At(Catalog.Home).Port!.Stock.Cells == cellsBefore + 6 && game.State.Requisitions![^1].Phase == RequisitionPhase.Done,
            "RequisitionConvoy did not arrive physically with 12 Alloy and 6 Cells.");
        Check.That(game.Execute(new IssueDirective(ExecutiveDirective.DeepScanSweep, neighbor)).Ok &&
            game.At(neighbor).Rocks.All(r => r.Scanned),
            "DeepScanSweep directive did not scan all rocks in target sector.");
    }

    public static void ExplorationRelicsAndIntel()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 3000;
        game.AwardOperationalData(300);

        // Find a foreign sector to probe and verify graded Intel progression.
        var foreignSector = game.State.Sectors.First(s => s.Port is { Owner: not Banner.Freehold });
        var foreignBanner = foreignSector.Port!.Owner;
        Check.That(game.GetIntelTier(foreignBanner) == IntelTier.None, "Initial rival intel should be None.");
        Check.That(game.Execute(new LaunchScanProbe(foreignSector.Id)).Ok && game.GetIntelTier(foreignBanner) == IntelTier.Low,
            $"Probe did not advance intel tier (intel={game.GetBannerIntel(foreignBanner)}).");

        // Probe Home and resolve anomaly to stabilize a collectible Relic, then activate its Triumph.
        Check.That(game.Execute(new LaunchScanProbe(Catalog.Home)).Ok, "Probe on Home failed.");
        var homeAnomaly = game.Exploration.Anomalies.First(a => a.Sector == Catalog.Home);
        for (var s = 0; s < homeAnomaly.StagesTotal; s++)
            Check.That(game.Execute(new ResolveAnomaly(homeAnomaly.Id, AnomalyChoice.StabilizeRelic)).Ok, "Anomaly resolution failed.");
        Check.That(homeAnomaly.Resolved && game.Exploration.Relics.Count == 1, "Relic was not stabilized.");
        var relic = game.Exploration.Relics[0];
        Check.That(game.Execute(new ActivateRelicTriumph(relic)).Ok, "Relic Triumph activation failed.");
        Check.That(!game.Execute(new ActivateRelicTriumph(relic)).Ok, "Shared Relic Triumph cooldown should block immediate reuse.");

        // Research Blueprint Original ME and TE and verify cost/work scaling.
        Check.That(game.Execute(new ResearchBlueprint(Hull.Escort, MaterialEfficiency: true)).Ok, "ME research failed.");
        Check.That(game.Execute(new ResearchBlueprint(Hull.Escort, MaterialEfficiency: false)).Ok, "TE research failed.");
        var (matScale, workScale) = game.BlueprintEfficiencyFor(Hull.Escort);
        Check.That(matScale < 0.99f && workScale < 0.99f, $"Blueprint ME/TE scaling failed: mat={matScale}, work={workScale}.");
    }

    public static void StrategicDiplomacyAndMarkets()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 6000;

        // 1. War Exhaustion forced Status Quo truce.
        var foreignSector = game.State.Sectors.First(s => s.Port is { Owner: Banner.Meridian });
        Check.That(game.Execute(new SetRelation(Banner.Meridian, Relation.War)).Ok, "War declaration failed.");
        game.Strategic.WarExhaustion[(int)Banner.Meridian] = 100;
        Check.That(game.Execute(new EnforceStatusQuo(Banner.Meridian)).Ok && game.Between(Banner.Freehold, Banner.Meridian) == Relation.Neutral,
            "EnforceStatusQuo did not restore Neutral posture with truce.");

        // 2. Border Ceasefire: 150 cr / 60 s truce ends war without exhaustion.
        Check.That(game.Execute(new SetRelation(Banner.Cinder, Relation.War)).Ok, "Cinder war declaration failed.");
        var ceasefire = game.QuoteCeasefire(Banner.Cinder);
        Check.That(ceasefire.Blocker is null && ceasefire.Fee == 150, $"Border Ceasefire terms wrong: {ceasefire.Blocker ?? ceasefire.Fee.ToString()}.");
        Check.That(game.Execute(new Ceasefire(Banner.Cinder, ceasefire.Fee)).Ok &&
                   game.Between(Banner.Freehold, Banner.Cinder) == Relation.Neutral,
            "Border Ceasefire did not restore Neutral posture.");

        // 3. Vassal pact + Commercial Influence peaceful flip.
        game.Strategic.WarExhaustion[(int)Banner.Vesper] = 85;
        Check.That(game.Execute(new OfferVassalage(Banner.Vesper, 15)).Ok && game.Strategic.VassalTributePercent[(int)Banner.Vesper] == 15,
            "OfferVassalage failed.");
        game.Strategic.CommercialInfluence[foreignSector.Id.Value] = 100;
        Check.That(game.Execute(new TriggerCommercialFlip(foreignSector.Id)).Ok && foreignSector.Port!.Owner == Banner.Freehold,
            "Commercial flip did not peacefully transfer foreign port.");

        // 4. Standing Limit Order + Price History + Moon Drill.
        var homeQuote = game.Market(Catalog.Home, Material.Ore);
        Check.That(game.Execute(new PlaceLimitOrder(Catalog.Home, Material.Ore, IsBuy: true, LimitPrice: homeQuote.Ask + 5, Units: 5)).Ok,
            "PlaceLimitOrder failed.");
        Check.That(game.Execute(new InstallMoonDrill(Catalog.Home)).Ok, "InstallMoonDrill failed.");

        var oreBefore = game.At(Catalog.Home).Port!.Stock.Ore;
        Check.Tick(game, 6 * Campaign.TicksPerSecond);
        Check.That(game.GetPriceHistory(Catalog.Home, Material.Ore).Count > 0 && game.At(Catalog.Home).Port!.Stock.Ore > oreBefore,
            "Limit order fill, price history, or passive Moon Drill did not execute.");
    }

    public static void CrisisMegastructuresAndVictories()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var home = game.At(Catalog.Home).Port!;
        home.Stock = home.Stock + new Load(Alloy: 200, Cells: 120);
        game.Of(Banner.Freehold).Credits = 10000;

        // Endgame crisis and megastructures are post-Charter Open Sector content.
        var neighbor = Catalog.Neighbors(Catalog.Home)[0];
        game.At(neighbor).Port = new Port { Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Depot, Level = 1, Integrity = 220, SupplySeconds = 30 };
        Check.That(!game.Execute(new AdvanceMegastructure(MegastructureKind.JumpGatePair, Catalog.Home, neighbor)).Ok,
            "Megastructure should be gated before Charter ratification.");
        Check.That(!game.Execute(new TriggerCrisis(CrisisKind.FluxStorm, neighbor)).Ok,
            "Endgame crisis should be gated before Charter ratification.");

        game.State.Progress.Won = true;

        // 1. Multi-stage Megastructure (JumpGatePair + DeepCoreStripper).
        for (var stage = 0; stage < 3; stage++)
            Check.That(game.Execute(new AdvanceMegastructure(MegastructureKind.JumpGatePair, Catalog.Home, neighbor)).Ok, $"JumpGate stage {stage + 1} failed.");
        Check.That(game.HasJumpGateLink(Catalog.Home, neighbor), "Completed JumpGatePair did not link sectors.");

        for (var stage = 0; stage < 3; stage++)
            Check.That(game.Execute(new AdvanceMegastructure(MegastructureKind.DeepCoreStripper, Catalog.Home)).Ok, $"Stripper stage {stage + 1} failed.");

        // 2. Escalating Frontier Crisis + Situation Approach + Purge Victory.
        Check.That(game.Execute(new TriggerCrisis(CrisisKind.FluxStorm, neighbor)).Ok && game.Endgame.CrisisStage == 1, "Crisis did not ignite.");
        Check.That(game.Execute(new SetCrisisApproach(SituationApproach.Contain)).Ok, "Approach switch failed.");
        Check.Tick(game, 5 * Campaign.TicksPerSecond);
        Check.That(game.Endgame.SituationProgress > 10, "Crisis situation did not advance.");

        var defender = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Frigate, Name = "Vanguard",
            Sector = neighbor, Next = neighbor, Fit = Catalog.DefaultFit(Hull.Frigate),
            HitPoints = 320, Shield = 60, Crew = 4, Order = new(Duty.Patrol, neighbor, neighbor)
        };
        game.State.Ships.Add(defender);
        Check.That(game.Execute(new CounterCrisisSector(neighbor)).Ok && game.Endgame.CrisisDefeated, "Crisis purge did not defeat single-sector crisis.");
    }

    public static void GalaxyConfigAndTelemetry()
    {
        var baseline = Campaign.New(41702);
        var baselineOre = baseline.At(Catalog.Home).Rocks.Sum(r => r.Units);

        var richConfig = new CampaignConfig
        {
            Seed = 41702, AsteroidRichness = 1.5f, PeacefulSandbox = true, Ironman = true,
            DeadspaceSectors = [Catalog.Neighbors(Catalog.Home)[0].Value]
        };
        var game = Campaign.NewConfigured(richConfig);
        Check.That(game.IsIronman && game.At(Catalog.Home).Rocks.Sum(r => r.Units) > baselineOre,
            "CampaignConfig richness or Ironman flag did not apply.");
        Check.That(game.GetSecurityTier(Catalog.Home) == SecurityTier.CharteredCore &&
                   game.GetSecurityTier(Catalog.Neighbors(Catalog.Home)[0]) == SecurityTier.UnstableDrift,
            "SecurityTier classification mismatch for Core vs Deadspace.");

        // Precondition-driven Side Objectives.
        game.Flagship.Heat = 82f;
        game.Flagship.Cargo = game.Flagship.Cargo.Add(Material.Ore, 12);
        var objectives = game.EvaluateSideObjectives();
        Check.That(objectives.Any(o => o.Kind == SideObjectiveKind.CoolHeat) &&
                   objectives.Any(o => o.Kind == SideObjectiveKind.RefineSurplusOre),
            "Precondition-driven Side Objectives did not fire for heat and raw ore.");

        // Tactical Bookmarks + Tabbed Sector Overview + Atlas Lenses.
        Check.That(game.Execute(new DropBookmark(Catalog.Home, "Rich Seam Alpha", new Vector2(300, -150))).Ok, "DropBookmark failed.");
        var miningTab = game.GetSectorOverview(OverviewTab.Mining);
        var structTab = game.GetSectorOverview(OverviewTab.Structures);
        Check.That(miningTab.Count > 0 && structTab.Any(r => r.Label == "Rich Seam Alpha"),
            "Tabbed Sector Overview missed rocks or saved bookmark.");
        var oreLens = game.GetAtlasLensReading(Catalog.Home, AtlasLens.OreRichness);
        var fluxLens = game.GetAtlasLensReading(Catalog.Home, AtlasLens.FluxNetwork);
        Check.That(oreLens.Intensity > 0f && fluxLens.Intensity > 0f,
            $"Atlas lens readings failed: ore={oreLens.Intensity}, flux={fluxLens.Intensity}.");
    }
}

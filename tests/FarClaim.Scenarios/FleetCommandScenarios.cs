using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class FleetCommandScenarios
{
    public static void Run()
    {
        GovernanceAndOfficerRoster();
        TacticalPauseAndFocus();
        MultiYardReinforcement();
        QualifyingDeliveriesFollowCaptain();
        SimultaneousDepotTenders();
        CompletedMegaprojectsOperate();
        LimpingConvoyKeepsItsManifest();
        ExplicitAutonomyOrders();
    }

    private static void GovernanceAndOfficerRoster()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 3000;
        Check.Give(game, new RecruitOfficer("Mara Vale", OfficerRole.Captain, OfficerTrait.PrecisionCutter));
        Check.Give(game, new RecruitOfficer("Oren Reach", OfficerRole.Captain, OfficerTrait.GunneryChief));
        var first = game.Governance.Officers[0].Id;
        var second = game.Governance.Officers[1].Id;
        Check.Give(game, new AssignOfficer(first, Ship: game.Flagship.Id));
        Check.That(game.OfficerYieldMultiplier(game.Flagship) > 1.1f, "Precision cutter captain supplied no extraction bonus.");
        Check.Give(game, new AssignOfficer(second, Ship: game.Flagship.Id));
        Check.That(game.FindOfficer(first)!.AssignedShip is null && game.CaptainOf(game.Flagship)?.Id == second,
            "Replacing an officer lost the roster or kept two captains on one ship.");

        Check.Give(game, new RecruitOfficer("Ari Locke", OfficerRole.StationChief, OfficerTrait.Quartermaster));
        Check.Give(game, new AssignOfficer(game.Governance.Officers[2].Id, Sector: Catalog.Home));
        Check.That(game.FuelHopsPerCell(game.Flagship, Catalog.Home) == 13,
            "A loyal quartermaster did not improve refueling at the assigned port.");

        game.AwardOperationalData(100);
        Check.Give(game, new UnlockDoctrineRank(DoctrineBranch.Security));
        Check.Give(game, new RespecDoctrines());
        Check.That(game.Governance.RespecDebt == 50 && game.Governance.OperationalData == 100 &&
            game.GetDoctrineRank(DoctrineBranch.Security) == 0, "Doctrine respec failed to reset ranks and apply debt.");
        Check.That(!game.Execute(new UnlockDoctrineRank(DoctrineBranch.Security)).Ok, "Could unlock while carrying respec debt.");
        game.AwardOperationalData(50);
        Check.Give(game, new UnlockDoctrineRank(DoctrineBranch.Security));

        Check.Give(game, new SetOperatingPolicy(OperatingPolicy.HazardPay));
        Check.That(!game.Execute(new SetOperatingPolicy(OperatingPolicy.Balanced)).Ok, "Operating policy cooldown allowed an immediate change.");
        game.Governance.CharterAuthority = 20;
        var target = Catalog.Neighbors(Catalog.Home)[0];
        Check.Give(game, new IssueDirective(ExecutiveDirective.DeepScanSweep, target));
        Check.That(game.Governance.CharterAuthority == 0 && game.At(target).Rocks.All(rock => rock.Scanned),
            "Deep scan did not spend Authority or reveal its target's seams.");

        game.Flagship.HitPoints = 0.5f * game.Flagship.MaximumHull;
        Check.Give(game, new SetFlagshipAutoRepair(true));
        var saved = Campaign.Deserialize(game.Serialize());
        var before = saved.Credits;
        Check.Tick(saved, Campaign.TicksPerSecond);
        Check.That(saved.Flagship.HitPoints == saved.Flagship.MaximumHull && saved.Credits < before,
            "Opt-in flagship repair at a yard failed to debit and repair.");
        Check.That(saved.CaptainOf(saved.Flagship)?.Id == second && saved.GetDoctrineRank(DoctrineBranch.Security) == 1 &&
            saved.Governance.Policy == OperatingPolicy.HazardPay, "Officer, doctrine and policy failed to round-trip.");
    }

    private static void MultiYardReinforcement()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        var alternate = Catalog.Neighbors(Catalog.Home)[0];
        var port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Shipyard, Level = 1,
            Integrity = 200, Stock = new Load(Alloy: 35, Cells: 25)
        };
        game.At(alternate).Port = port;
        game.At(alternate).Controller = Banner.Freehold;
        game.Of(Banner.Freehold).Credits = 4000;

        Check.Give(game, new CreateSquadron("Corridor Watch", Catalog.Home,
            new Order(Duty.Patrol, Catalog.Home, Catalog.Home), Hull.Escort, 2));
        var squad = game.State.Squadrons!.Single();
        Check.Give(game, new ReinforceSquadron(squad.Id));
        Check.That(game.At(Catalog.Home).Port?.Build?.Squadron == squad.Id && port.Build?.Squadron == squad.Id &&
            game.GetOutlinerSnapshot().Squadrons.Single().Queued == 2,
            "Reinforcement did not use both owned yards or count queued hulls.");
        Check.That(!game.Execute(new ReinforceSquadron(squad.Id)).Ok,
            "A repeated reinforcement command ignored the already queued hulls.");
    }

    private static void QualifyingDeliveriesFollowCaptain()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 5000;
        var first = AddMineCrew("Pike");
        var second = AddMineCrew("Rook");
        Check.Give(game, new RecruitOfficer("Jules Bay", OfficerRole.Captain, OfficerTrait.PrecisionCutter));
        var captain = game.Governance.Officers.Single();
        Check.Give(game, new AssignOfficer(captain.Id, Ship: first.Id));
        for (var delivery = 0; delivery < Campaign.CaptainCertificationDeliveries; delivery++)
        {
            first.Cargo = new Load(Ore: 3);
            first.Shipment = new(Catalog.Home, Catalog.Home, Banner.Freehold, Material.Ore, 3, 0, 0,
                game.State.Tick / Campaign.TicksPerSecond);
            Check.Tick(game, Campaign.TicksPerSecond);
        }

        Check.That(captain.QualifyingDeliveries.Mining == 3 && captain.QualifyingDeliveries.Freight == 0 &&
            captain.DeliveryHistory is { Count: 3 } && captain.DeliveryHistory.All(entry => entry.Ship == first.Id) &&
            Campaign.CertifiedFor(captain, CaptainCertificate.Mining), "Only completed mine deliveries should certify the captain.");
        Check.Give(game, new SetCertifiedDuty(first.Id, true));
        Check.Give(game, new SetCertifiedDuty(second.Id, true));
        var preview = game.PreviewCaptainTransfer(captain, second);
        Check.That(preview.Contains("Pike suspends Mine") && preview.Contains("Rook can run Mine"),
            "Captain transfer preview missed the suspending or newly qualified order.");
        Check.Give(game, new AssignOfficer(captain.Id, Ship: second.Id));
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(first.Voyage == Voyage.Waiting && first.Order.Duty == Duty.Mine &&
            game.SuspendedCaptainDuty(first) == CaptainCertificate.Mining && game.SuspendedCaptainDuty(second) is null,
            "Captain transfer did not preserve and suspend the old standing order while qualifying the new one.");

        var loaded = Campaign.Deserialize(game.Serialize());
        Check.That(loaded.FindOfficer(captain.Id) is { AssignedShip: { } id, QualifyingDeliveries.Mining: 3, DeliveryHistory.Count: 3 } &&
            id == second.Id && loaded.CaptainOf(loaded.Find(first.Id)!) is null, "Save did not retain the sole posting and earned certification.");

        Ship AddMineCrew(string name)
        {
            var ship = new Ship
            {
                Id = new(game.State.NextShip++), Name = name, Banner = Banner.Freehold, Hull = Hull.Miner,
                Fit = Catalog.DefaultFit(Hull.Miner), Sector = Catalog.Home, Next = Catalog.Home, Position = new(390, 0),
                Order = new(Duty.Mine, Catalog.Home, Catalog.Home)
            };
            ship.HitPoints = ship.MaximumHull;
            ship.Shield = ship.MaximumShield;
            ship.Crew = ship.RequiredCrew;
            game.State.Ships.Add(ship);
            return ship;
        }
    }

    private static void SimultaneousDepotTenders()
    {
        var game = Campaign.Legacy();
        var firstOrigin = new SectorId(0);
        var firstStop = new SectorId(1);
        var secondOrigin = new SectorId(2);
        var secondStop = new SectorId(5);
        foreach (var id in new[] { firstOrigin, firstStop, secondOrigin, secondStop })
        {
            game.At(id).Controller = Banner.Freehold;
            game.At(id).Port = new Port
            {
                Owner = Banner.Freehold, Facilities = Facilities.Depot, Level = 1, Integrity = 110,
                Stock = id == firstOrigin ? new Load(Ore: 30, Cells: 20) :
                    id == secondOrigin ? new Load(Silica: 30, Cells: 20) : default
            };
        }

        Check.Give(game, new EstablishTenderGroup("Wake Tender", firstOrigin, [firstStop], 14, 20));
        Check.Give(game, new EstablishTenderGroup("Cut Tender", secondOrigin, [secondStop], 14, 20));
        Check.That(!game.Execute(new OrderTenderDelivery(new(1), secondStop, Material.Ore, 6)).Ok,
            "A tender accepted a route outside its permitted list.");
        Check.That(!game.Execute(new OrderTenderDelivery(new(2), secondStop, Material.Silica, 12)).Ok,
            "A tender accepted a manifest that breached its home cargo reserve.");
        Check.Give(game, new OrderTenderDelivery(new(1), firstStop, Material.Ore, 6));
        Check.Give(game, new OrderTenderDelivery(new(2), secondStop, Material.Silica, 8));
        var active = game.State.TenderGroups!;
        Check.That(active[0].Voyage is { Current: { Value: 0 }, Next: { Value: 1 }, Units: 6 } &&
            active[1].Voyage is { Current: { Value: 2 }, Next: { Value: 5 }, Units: 8 } &&
            game.At(firstOrigin).Port!.Stock is { Ore: 24, Cells: 18 } &&
            game.At(secondOrigin).Port!.Stock is { Silica: 22, Cells: 18 },
            "The tenders did not depart separately or atomically debit cargo and prepaid round-trip fuel.");
        Check.Tick(game, 3 * Campaign.TicksPerSecond);
        var loaded = Campaign.Deserialize(game.Serialize());
        Check.Tick(loaded, 20 * Campaign.TicksPerSecond);
        Check.Tick(game, 20 * Campaign.TicksPerSecond);
        var groups = loaded.State.TenderGroups!;
        var firstDelivery = groups[0].History.Single(entry => entry.Event == DepotTenderEvent.Delivered);
        var secondDelivery = groups[1].History.Single(entry => entry.Event == DepotTenderEvent.Delivered);
        Check.That(groups.All(group => group.Voyage is null && group.History.Count == 3) &&
            firstDelivery.Tick == secondDelivery.Tick && loaded.At(firstStop).Port!.Stock.Ore == 6 &&
            loaded.At(secondStop).Port!.Stock.Silica == 8 && loaded.Digest() == game.Digest(),
            "Same-tick arrivals after reload did not settle each isolated manifest exactly once.");
    }

    private static void CompletedMegaprojectsOperate()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        var start = Catalog.Home;
        var remote = new SectorId(4);
        var nearby = Catalog.Neighbors(start)[0];
        Check.That(!Campaign.Connected(start, remote), "Gate test requires a non-adjacent endpoint.");
        game.At(remote).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot,
            Level = 1, Integrity = 120
        };
        game.At(nearby).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot,
            Level = 1, Integrity = 120
        };
        game.At(start).Port!.Stock = new(Ore: 15, Alloy: 200, Cells: 115);
        game.Of(Banner.Freehold).Credits = 7000;
        game.State.Progress.Won = true;

        Check.That(!game.Execute(new AdvanceMegastructure(MegastructureKind.GrandDrydock, remote)).Ok,
            "A drydock could be built where no shipyard exists.");
        Check.Give(game, new QueueHull(Hull.Escort, start));
        var normalWork = game.AssessYard(start).WorkPerSecond;
        var oldTarget = game.At(start).Port!.Build!.WorkTarget;
        for (var index = 0; index < 2; index++)
        {
            Check.Give(game, new AdvanceMegastructure(MegastructureKind.JumpGatePair, start, remote));
            Check.Give(game, new AdvanceMegastructure(MegastructureKind.GrandDrydock, start));
        }
        Check.That(!game.CanPilotJump(start, remote) && !game.PilotGateDestinations(start).Contains(remote) &&
            game.AssessYard(start).WorkPerSecond == normalWork, "Partial megaprojects became operational.");
        Check.That(!game.Execute(new AdvanceMegastructure(MegastructureKind.JumpGatePair, start, nearby)).Ok,
            "A staged gate pair let its linked endpoint change.");
        Check.Give(game, new AdvanceMegastructure(MegastructureKind.JumpGatePair, start, remote));
        Check.Give(game, new AdvanceMegastructure(MegastructureKind.GrandDrydock, start));
        Check.That(game.PilotGateDestinations(start).Contains(remote) && game.CanPilotJump(remote, start),
            "Completed paired gates did not open both directions.");
        var boosted = game.AssessYard(start).WorkPerSecond;
        Check.That(normalWork > 0 && boosted >= normalWork * 1.4f && game.At(start).Port!.Build!.WorkTarget == oldTarget,
            "Completed drydock did not accelerate existing construction through yard throughput.");

        Check.Give(game, new Dock());
        game.Flagship.Position = default;
        Check.That(!game.Execute(new Jump(remote)).Ok, "Paired jump bypassed the physical gate envelope.");
        var loaded = Campaign.Deserialize(game.Serialize());
        var control = Campaign.Deserialize(game.Serialize());
        control.MegastructureAt(MegastructureKind.GrandDrydock, start)!.Stage = 2;
        Check.Tick(loaded, Campaign.TicksPerSecond);
        Check.Tick(control, Campaign.TicksPerSecond);
        Check.That(loaded.At(start).Port!.Build!.Work > control.At(start).Port!.Build!.Work,
            "The completed drydock did not advance real yard work faster than the incomplete project.");
        Check.That(loaded.HasGrandDrydock(start) && loaded.HasJumpGateLink(start, remote), "Operational projects were lost on reload.");
        loaded.Flagship.Position = Campaign.Gate(start, remote);
        Check.Give(loaded, new Jump(remote));
        Check.That(loaded.Flagship.Sector == remote && loaded.Flagship.JumpCooldown == Campaign.JumpGateCooldownTicks,
            "Completed pair failed to move the flagship directly with reduced recharge.");
        loaded.Flagship.JumpCooldown = 0;
        loaded.Flagship.Position = Campaign.Gate(remote, start);
        Check.Give(loaded, new Jump(start));
        loaded.Flagship.JumpCooldown = 0;
        loaded.Flagship.Position = Campaign.Gate(start, nearby);
        Check.Give(loaded, new Jump(nearby));
        Check.That(loaded.Flagship.JumpCooldown == 160, "Completed gate changed an unrelated ordinary crossing.");
        loaded.At(remote).Port!.Owner = Banner.Meridian;
        Check.That(!loaded.HasJumpGateLink(start, remote) && !loaded.CanPilotJump(start, remote),
            "Captured endpoint left the shortcut operational.");
    }

    private static void LimpingConvoyKeepsItsManifest()
    {
        var game = Campaign.Legacy();
        var departure = Catalog.Home;
        var yard = Catalog.Neighbors(departure)[0];
        game.Of(Banner.Freehold).Credits = 4500;
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        var flagship = game.Flagship;
        flagship.Docked = false;
        flagship.Position = new(0, 300);
        game.At(departure).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot, Level = 1, Integrity = 125
        };
        game.At(yard).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Shipyard | Facilities.Relay, Level = 1,
            Integrity = 215, Stock = new Load(Alloy: 55)
        };
        game.At(yard).Controller = Banner.Cinder;
        game.At(yard).ControlSeconds = 12;

        var order = new Order(Duty.Haul, departure, yard);
        var gate = Campaign.Gate(departure, yard);
        var ward = AddHull(Hull.Hauler, "Relief Pike", gate, order);
        ward.HitPoints = ward.MaximumHull * .36f;
        ward.Shield = 0;
        ward.ShieldDelay = 1200;
        ward.Fuel = 8;
        ward.Cargo = new Load(Ore: 7);
        ward.Shipment = new(departure, yard, Banner.Freehold, Material.Ore, 7, 0, 0, 0);
        var manifest = ward.Shipment;
        var escort = AddHull(Hull.Escort, "Sound Guard", gate + new System.Numerics.Vector2(170, 0),
            Order.StandbyAt(departure));
        var shooter = game.State.Ships.First(ship => ship.Banner == Banner.Cinder);
        game.State.Shots.Add(new()
        {
            Owner = shooter.Id, Banner = Banner.Cinder, Position = gate - new System.Numerics.Vector2(65, 0),
            Velocity = new(7000, 0), Damage = 28, TicksLeft = 20
        });
        Check.Tick(game, 1);
        Check.That(ward is { Alive: true, Withdrawal: { } } && ward.Withdrawal.Yard == yard && ward.Order == order &&
            ward.Shipment == manifest, "A qualifying hostile hull hit did not divert the loaded convoy with its standing commitment.");
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(ward.Withdrawal is { Phase: WithdrawalPhase.WaitingForLane } && ward.Fuel == 8,
            "The exposed lane should block an unescorted withdrawal without spending fuel.");
        var rerouted = Campaign.Deserialize(game.Serialize());
        rerouted.State.Ships.RemoveAll(ship => ship.Banner != Banner.Freehold);
        foreach (var faction in rerouted.State.Factions.Where(faction => faction.Banner != Banner.Freehold))
            faction.Credits = 0;
        var alternate = new SectorId(2);
        rerouted.At(alternate).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Shipyard, Level = 1,
            Integrity = 210, Stock = new Load(Alloy: 45)
        };
        rerouted.At(alternate).Controller = Banner.Freehold;
        var divertedWard = rerouted.Find(ward.Id)!;
        Check.That(rerouted.FindWithdrawalYard(divertedWard, yard) == alternate,
            "A waiting convoy could not find the alternative repair yard.");
        Check.Give(rerouted, new Withdraw(ward.Id, alternate));
        rerouted.Flagship.Sector = rerouted.Flagship.Next = yard;
        rerouted.Flagship.Position = new(0, 300);
        Check.Tick(rerouted, 24 * Campaign.TicksPerSecond);
        Check.That(divertedWard.Alive && divertedWard.Sector == alternate && divertedWard.Withdrawal is { Phase: WithdrawalPhase.AtYard } &&
            divertedWard.Order == order && divertedWard.Shipment == manifest && divertedWard.Cargo.Ore == 7,
            $"Reroute result alive {divertedWard.Alive} sector {divertedWard.Sector} phase {divertedWard.Withdrawal} status {divertedWard.Status} " +
            $"order matches {divertedWard.Order == order}, reservation matches {divertedWard.Shipment == manifest}, ore {divertedWard.Cargo.Ore}.");

        Check.Give(game, new Assign(escort.Id, new Order(Duty.Escort, departure, yard, Ward: ward.Id)));
        Check.That(!game.FindLane(departure, yard, Banner.Freehold, false, out _, out _),
            "A named escort opened the regular route network to unrelated ships.");

        flagship.Sector = flagship.Next = new SectorId(2);
        flagship.Position = new(0, 250);
        var restored = Campaign.Deserialize(game.Serialize());
        var healthy = Campaign.Deserialize(game.Serialize());
        healthy.Find(ward.Id)!.HitPoints = ward.MaximumHull;
        Check.Tick(healthy, 8 * Campaign.TicksPerSecond);
        Check.Tick(game, 8 * Campaign.TicksPerSecond);
        Check.Tick(restored, 8 * Campaign.TicksPerSecond);
        var savedWard = restored.Find(ward.Id)!;
        Check.That(savedWard.TransitSeconds > healthy.Find(ward.Id)!.TransitSeconds &&
            savedWard.Withdrawal is { Phase: WithdrawalPhase.InLane } && savedWard.Sector == departure && savedWard.Next == yard && savedWard.Shipment == manifest &&
            savedWard.Fuel == 7 && game.Digest() == restored.Digest(),
            "Protected limping transit failed to preserve the shipment, take a single fuel hop, or reload exactly.");
        Check.Tick(restored, 16 * Campaign.TicksPerSecond);
        Check.That(savedWard is { Withdrawal.Phase: WithdrawalPhase.AtYard, Cargo.Ore: 7 } && savedWard.Sector == yard &&
            restored.Find(escort.Id)?.Sector == yard && restored.At(yard).Port!.Stock.Ore == 0,
            "Ship and named cover did not reach the yard with the original cargo awaiting its real delivery.");

        Check.Give(restored, new Repair(savedWard.Id));
        Check.Give(restored, new ResumeDuty(savedWard.Id));
        Check.Tick(restored, 6 * Campaign.TicksPerSecond);
        Check.That(savedWard.Withdrawal is null && savedWard.Order == order && savedWard.Shipment is null &&
            savedWard.Deliveries == 1 && restored.At(yard).Port!.Stock.Ore == 7, "Resuming did not settle the original convoy cargo once.");

        Ship AddHull(Hull hull, string name, System.Numerics.Vector2 position, Order instruction)
        {
            var ship = new Ship
            {
                Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = hull, Name = name,
                Fit = Catalog.DefaultFit(hull), Sector = departure, Next = departure, Position = position, Order = instruction
            };
            ship.HitPoints = ship.MaximumHull;
            ship.Shield = ship.MaximumShield;
            ship.Crew = ship.RequiredCrew;
            game.State.Ships.Add(ship);
            return ship;
        }
    }

    private static void ExplicitAutonomyOrders()
    {
        var game = Campaign.Legacy();
        var home = Catalog.Home;
        var neighbor = Catalog.Neighbors(home)[0];
        var depot = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot, Level = 1, Integrity = 120,
            Stock = new(Ore: 5, Cells: 20)
        };
        game.At(home).Port = depot;
        game.At(neighbor).Port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Exchange,
            Level = 1, Integrity = 180, Funds = 5000
        };
        game.State.Ships.RemoveAll(ship => ship.Id != game.State.Flagship);
        foreach (var faction in game.State.Factions) faction.Credits = faction.Banner == Banner.Freehold ? 5000 : 0;

        var hauler = AddHull(Hull.Hauler);
        hauler.Cargo = new(Ore: 3);
        var once = new Order(Duty.Haul, home, neighbor, Material.Ore,
            Autonomy: new(OrderMode.DeliverOnce, 8));
        var first = game.PreviewAutonomy(hauler, once);
        Check.That(first.Aboard == 3 && first.Supply == 1 && first.Achievable == 4,
            "One-off quantity preview did not account for cargo aboard and the source floor.");
        Check.That(!game.Execute(new Assign(hauler.Id, once with
        {
            Autonomy = new(OrderMode.DeliverOnce, hauler.Capacity + 1)
        })).Ok, "Oversize one-off order was accepted.");
        Check.Give(game, new Assign(hauler.Id, once));
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(hauler.Shipment is null && hauler.Cargo.Ore == 3 && depot.Stock.Ore == 5,
            "Deliver once loaded a partial shipment instead of waiting for the full quantity.");
        depot.Stock = depot.Stock with { Ore = 30 };
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(hauler.Shipment?.Units == 8 && hauler.Cargo.Ore == 8 && depot.Stock.Ore == 25 && hauler.TransitSeconds > 0,
            "Deliver once did not reserve the exact quantity combining the existing hold and depot stock.");
        var loaded = Campaign.Deserialize(game.Serialize());
        Check.Tick(loaded, 35 * Campaign.TicksPerSecond);
        var carrier = loaded.Find(hauler.Id)!;
        var buyer = loaded.At(neighbor).Port!;
        Check.That(carrier is { Order.Duty: Duty.Standby, Cargo.Ore: 0, Shipment: null, Deliveries: 1,
                LastOneOffDelivery: { Units: 8 } } && buyer.Stock.Ore == 8 && loaded.At(home).Port!.Stock.Ore == 25,
            "Reloaded Deliver once failed to settle exactly once and leave a receipt.");

        var reserve = new Order(Duty.Haul, home, neighbor, Material.Ore, SettleAtExchange: true,
            Autonomy: new(OrderMode.SellAboveReserve, 20));
        carrier.Sector = carrier.Next = home;
        var from = loaded.At(home).Port!;
        var sourceCells = from.Stock.Cells;
        Check.That(loaded.PreviewAutonomy(carrier, reserve).Supply == 5, "Reserve preview included protected stock.");
        Check.Give(loaded, new Assign(carrier.Id, reserve));
        for (var i = 0; i < 35 && carrier.Deliveries == 1; i++) Check.Tick(loaded, Campaign.TicksPerSecond);
        Check.That(carrier.Deliveries == 2 && buyer.MarketStock.Ore == 5,
            "Reserve sale did not make a single trade of the five surplus tonnes.");
        Check.Tick(loaded, 20 * Campaign.TicksPerSecond);
        Check.That(from.Stock.Ore == 20 && from.Stock.Cells == sourceCells &&
            carrier.Order.Autonomy == reserve.Autonomy && carrier.Deliveries == 2,
            $"Reserve sale ended with {from.Stock.Ore} ore, {from.Stock.Cells} cells, and {carrier.Deliveries} deliveries.");

        var miner = AddHull(Hull.Miner, loaded);
        var mine = new Order(Duty.Mine, home, home, Material.Ore, Autonomy: new(OrderMode.MineUntilFull, 0));
        var rock = loaded.At(home).Rocks.First(rock => rock.Material == Material.Ore);
        rock.Scanned = true;

        foreach (var candidate in loaded.At(home).Rocks) candidate.Priority = candidate.Id == rock.Id;
        miner.Cargo = new(Ore: miner.Capacity - 2);
        var rockBefore = rock.Units;
        Check.Give(loaded, new Assign(miner.Id, mine));
        Check.Tick(loaded, 10 * Campaign.TicksPerSecond);
        Check.That(miner.Order == mine && miner.Sector == home && miner.Cargo.Ore == miner.Capacity &&
            miner.Status.StartsWith("Hold full") && miner.Shipment is null && miner.Deliveries == 0 &&
            rock.Units == rockBefore - 2 && from.Stock.Ore == 20,
            $"Mine until full ended with {miner.Cargo.Ore}/{miner.Capacity} t aboard, {miner.Deliveries} deliveries, " +
            $"{rockBefore - rock.Units} t extracted, and {miner.Status}.");
        var reopened = Campaign.Deserialize(loaded.Serialize());
        Check.That(reopened.Find(miner.Id)?.Order == mine && reopened.Find(miner.Id)?.Cargo == miner.Cargo &&
            reopened.Find(carrier.Id)?.Order == reserve && reopened.Find(carrier.Id)?.LastOneOffDelivery?.Units == 8,
            "Mine, reserve mode or the one-off receipt failed to round-trip.");

        var oldOrder = System.Text.Json.JsonSerializer.Serialize(new Order(Duty.Haul, home, neighbor));
        Check.That(!oldOrder.Contains("Autonomy", StringComparison.OrdinalIgnoreCase),
            "Default recurring autonomy changed historical order serialization.");
        var malformed = reserve with { Autonomy = new(OrderMode.MineUntilFull, 7) };
        Check.That(!loaded.Execute(new Assign(carrier.Id, malformed)).Ok, "Mismatched autonomy passed command validation.");
        carrier.Order = malformed;
        try
        {
            Campaign.Deserialize(loaded.Serialize());
            throw new InvalidOperationException("Malformed autonomy passed save validation.");
        }
        catch (InvalidDataException)
        {
        }

        Ship AddHull(Hull hull, Campaign? state = null)
        {
            state ??= game;
            var ship = new Ship
            {
                Id = new(state.State.NextShip++), Banner = Banner.Freehold, Hull = hull, Name = $"Autonomy {hull}",
                Fit = Catalog.DefaultFit(hull), Sector = home, Next = home, Position = new(420, 0), Order = Order.StandbyAt(home)
            };
            ship.HitPoints = ship.MaximumHull;
            ship.Shield = ship.MaximumShield;
            ship.Crew = ship.RequiredCrew;
            state.State.Ships.Add(ship);
            return ship;
        }
    }

    private static void TacticalPauseAndFocus()
    {
        var game = Campaign.Legacy();
        var home = Catalog.Home;
        game.Of(Banner.Freehold).Credits = 3000;
        var enemy = new Ship
        {
            Id = new(game.State.NextShip++), Name = "Tactical probe", Banner = Banner.Meridian,
            Sector = home, Next = home, Hull = Hull.Escort, Fit = Catalog.DefaultFit(Hull.Escort),
            Position = new(420, 0), Crew = 3,
            Order = new(Duty.Patrol, home, home)
        };
        enemy.HitPoints = enemy.MaximumHull;
        enemy.Shield = enemy.MaximumShield;
        game.State.Ships.Add(enemy);
        Check.Give(game, new SetRelation(Banner.Meridian, Relation.War));
        Check.That(!game.Execute(new SetFocusTarget(home, game.Flagship.Id)).Ok, "Friendly hull accepted as focus target.");
        Check.That(!game.Execute(new SetFocusTarget(Catalog.Neighbors(home)[0], enemy.Id)).Ok,
            "Focus accepted a target in another sector.");

        Check.Give(game, new SetTacticalPause(true));
        var pausedAt = game.State.Tick;
        Check.Give(game, new SetFocusTarget(home, enemy.Id));
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(pausedAt == game.State.Tick && game.GetFocusTarget(home) == enemy.Id,
            "Tactical pause did not freeze time and accept focus orders.");

        var save = Campaign.Deserialize(game.Serialize());
        Check.That(save.State.TacticalPaused && save.GetFocusTarget(home) == enemy.Id, "Paused focus orders were lost in save.");
        Check.Give(save, new SetTacticalPause(false));
        Check.Give(game, new SetTacticalPause(false));
        Check.Tick(save, 5);
        Check.Tick(game, 5);
        Check.That(save.Digest() == game.Digest(), "Resuming a saved tactical pause diverged from uninterrupted play.");
    }
}

using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class ShipDesignScenarios
{
    public static void RefitSafety()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        game.Of(Banner.Freehold).Credits = 4000;
        var original = ship.Fit;
        Check.Give(game, new Equip(ship.Id, Module.ExpandedRack));
        ship.Cargo = new(Ore: 21);
        var credits = game.Credits;
        Check.That(!game.Execute(new UndoRefit(ship.Id)).Ok && ship.Capacity >= 21 && game.Credits == credits,
            "Undo stranded cargo or changed credits.");
        ship.Cargo = default;
        Check.Give(game, new UndoRefit(ship.Id));
        Check.That(ship.Fit == original, "Blocked undo lost the original fit.");
        foreach (var invalid in new[] { original with { Hold = Module.Vernier }, original with { Core = (Module)999 },
                     original with { Plant = Module.Smelter }, original with { Beam = Module.DeepBeam, Scanner = Module.SurveyArray,
                         Drive = Module.VectorDrive } })
            Check.That(!game.Execute(new SaveFitDoctrine("Bad", ship.Hull, invalid)).Ok, "Saved an illegal design.");
        Check.Give(game, new SaveFitDoctrine("Good", ship.Hull, original));
        game.State.FitDoctrines![0].Fit = default;
        try { Campaign.Deserialize(game.Serialize()); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Loaded a corrupted design.");
    }

    public static void FleetDesigns()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var yard = game.Local.Port!;
        game.Of(Banner.Freehold).Credits = 6000;
        yard.Stock = new(Alloy: 12);
        var spec = Catalog.Standard with { Hold = Module.ExpandedRack };
        Check.Give(game, new SaveFitDoctrine("Freighter", Hull.Rig, spec));
        var price = Campaign.DesignPrice(Hull.Rig, spec);
        Check.Give(game, new BuildDesign(Catalog.Home, Hull.Rig, spec, 2));
        Check.That(game.Credits == 6000 - price && yard.Build?.ExtraCopies == 1, "Paid for an unstarted copy.");
        var stopped = Campaign.Deserialize(game.Serialize());
        var funded = stopped.Local.Port!.Build!;
        Check.Give(stopped, new CancelHull(Catalog.Home, funded.Id));
        Check.That(stopped.Local.Port.Build == (funded with { ExtraCopies = 0 }) && stopped.Credits == game.Credits &&
            !stopped.Execute(new CancelHull(Catalog.Home, funded.Id)).Ok, "Stopping repeats changed the funded hull.");
        Check.Tick(stopped, 15 * Campaign.TicksPerSecond);
        Check.That(stopped.YardGroup(Catalog.Home, Hull.Rig).Length == 2 && stopped.Local.Port.Build is null,
            "An unstarted copy launched after cancellation.");
        Check.Give(game, new DeleteDesign(game.State.FitDoctrines![0].Id));
        game = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 15 * Campaign.TicksPerSecond);
        var group = game.YardGroup(Catalog.Home, Hull.Rig);
        Check.That(group.Length == 3 && group.Count(id => game.Find(id)!.Fit == spec) == 2 &&
            game.Local.Port!.Build is null, "The design snapshot did not survive deletion or launch.");
        var last = game.Find(group[^1])!;
        Check.Give(game, new RenameShip(last.Id, "  Drift  "));
        Check.That(last.Name == "Drift" && !game.Execute(new RenameShip(last.Id, "  ")).Ok, "Invalid registry.");
        last.Cargo = new(Ore: 21);
        var fit = Catalog.Standard with { Drive = Module.Torch };
        var order = new InstallDesign(Catalog.Home, Hull.Rig, fit, group);
        var before = game.Credits;
        Check.That(!game.Execute(order).Ok && game.Credits == before && game.Flagship.Fit != fit, "Partial refit on overload.");
        last.Cargo = default;
        Check.That(!game.Execute(order with { Ships = [last.Id, last.Id] }).Ok, "Accepted duplicate hulls.");
        var quote = game.QuoteDesign(order);
        var money = Check.Money(game);
        Check.Give(game, order);
        Check.That(group.All(id => game.Find(id)!.Fit == fit) && game.Credits == before - quote.NetCost &&
            Check.Money(game) == money, "Batch did not settle at the quoted amount.");
        foreach (var id in group) Check.Give(game, new UndoRefit(id));
        Check.That(game.Credits == before && last.Fit == spec && game.Flagship.Fit == Catalog.Standard, "Group undo failed.");
    }

    public static void Tuning()
    {
        static Campaign Fly(ShipTuning tune, float distance = 100, bool trace = false, float heat = 0, bool burst = false)
        {
            var game = Campaign.New(41702);
            var ship = game.Flagship;
            ship.Fit = Catalog.Standard with { Tune = tune };
            ship.Position = default;
            ship.Velocity = default;
            ship.Heading = 0;
            ship.Heat = heat;
            ship.Shield = 10;
            ship.Docked = false;
            game.Local.Rocks.Clear();
            game.Local.Rocks.Add(new Rock { Position = new(distance, 0), Radius = 14, Grade = 2, Units = 40,
                Scanned = trace, TraceRemaining = 2, Id = new(1) });
            game.Local.Flotsam.Add(new Flotsam { Position = new(156, 60), Units = 2, TicksLeft = 100 });
            if (burst) Check.Give(game, new ToggleOverheat(ship.Id, Slot.Beam));
            game.Step(new(1, 1, false, true, !trace, false, Assay: trace));
            return game;
        }

        var stock = Fly(default);
        var fast = Fly(new ShipTuning { Drive = DriveTrim.Sprint, Collector = Tractor.Wide, Steering = Gyros.Precision });
        Check.That(fast.Flagship.Velocity.X > stock.Flagship.Velocity.X && fast.Flagship.Heat > stock.Flagship.Heat &&
            fast.Flagship.TurnSpeed > stock.Flagship.TurnSpeed, "Sprint and precision steering did not affect flight.");
        Check.That(stock.Local.Flotsam[0].Velocity.X == 0 && fast.Local.Flotsam[0].Velocity.X < 0, "Tractor radius ignored.");
        Check.That(!Fly(default, 1000).Local.Rocks[0].Scanned &&
            Fly(new ShipTuning { Scan = SurveyBand.Deep }, 1000).Local.Rocks[0].Scanned, "Deep scan missed.");
        Check.That(Fly(default, 350).Local.Rocks[0].Fracture == 0 &&
            Fly(new ShipTuning { Cutter = Optics.Longwave }, 350).Local.Rocks[0].Fracture > 0, "Longwave missed.");
        Check.That(Fly(new ShipTuning { Cutter = Optics.Assay }, trace: true).Local.Rocks[0].Fracture >
            Fly(default, trace: true).Local.Rocks[0].Fracture, "Assay optics ignored trace seams.");
        Check.That(Fly(default, burst: true).Local.Rocks[0].Fracture > stock.Local.Rocks[0].Fracture &&
            Fly(new ShipTuning { Shed = HeatGuard.Cutters }, heat: 91).Local.Rocks[0].Fracture == 0, "Thermal control failed.");
        var shields = Fly(new ShipTuning { Power = PowerBus.Shields });
        Check.That(shields.Flagship.Shield > stock.Flagship.Shield && shields.Flagship.Velocity.X < stock.Flagship.Velocity.X,
            "Shield bus did not trade thrust for recovery.");
        Check.Give(fast, new RoutePower(fast.Flagship.Id, PowerBus.Industry));
        Check.That(Campaign.Deserialize(fast.Serialize()).Flagship.Fit == fast.Flagship.Fit, "Tuning failed to persist.");
        var ship = fast.Flagship;
        ship.Hull = Hull.Miner;
        ship.Fit = Catalog.DefaultFit(ship.Hull) with { Plant = Module.Smelter, Tune = new() { Plant = Processing.Batch } };
        ship.Cargo = new(Ore: 6);
        ship.Heat = 71;
        Check.That(!fast.Execute(new ServicePlant(Material.Ore)).Ok && ship.Cargo.Ore == 6, "Unsafe batch.");
        ship.Heat = 0;
        Check.Give(fast, new ServicePlant(Material.Ore));
        Check.That(ship.Cargo == new Load(Alloy: 2) && ship.Heat == 30 && ship.Fit.WithoutPlant().Tune.Plant == Processing.Manual,
            "Batch smelting or plant removal failed.");
    }

    public static void Liveries()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        var paint = new Livery(Paint.Glacier, Paint.Amber, Paint.Violet, Finish.Metallic, Marking.Hazard,
            Insignia.Diamond, Prow.Survey, Vanes.Salvaged, Nozzles.Cluster)
        {
            Details = new(Fairing.Dish, Fairing.Truss, Stencil.Kite, Paint.Ivory, Placement.Bow, Angle.Rising, Scale.Small, true, true)
        };
        Check.That(paint.Details.Valid() && paint.Details.ServiceBars(0) == 0 && paint.Details.ServiceBars(250) == 3 &&
            !(paint with { Details = new() { Port = (Fairing)64 } }).Valid(), "Invalid service markings or side mount.");
        var proposal = ship.Fit with { Paintwork = paint };
        var order = new InstallDesign(Catalog.Home, ship.Hull, proposal, [ship.Id]);
        Check.That(!game.Execute(order).Ok, "Fitted recovered vanes without salvage.");
        game.Exploration.Anomalies.Add(new SectorAnomaly { Id = ++game.Exploration.NextAnomalyId, Sector = Catalog.Home });
        Check.Give(game, new ResolveAnomaly(1, AnomalyChoice.SalvageMaterials));
        var before = game.Credits;
        var progress = game.State.Progress.Refit;
        Check.Give(game, order);
        Check.Give(game, new RenameShip(ship.Id, "Cold Harbour"));
        var restored = Campaign.Deserialize(game.Serialize());
        Check.That(restored.Flagship.Name == "Cold Harbour" && restored.Flagship.Fit.Paintwork == paint &&
            restored.Exploration.VaneSource == Catalog.Home && restored.Credits == before && restored.State.Progress.Refit == progress,
            "Restoring cosmetic work lost identity or counted as an upgrade.");
        Check.Give(restored, new UndoRefit(ship.Id));
        Check.That(restored.Flagship.Fit.Paintwork == default && restored.Flagship.Name == "Cold Harbour",
            "Paint undo modified the registry.");
    }

    public static void Trials()
    {
        var baseline = Campaign.New(41702);
        var before = baseline.Digest();
        foreach (var hull in Catalog.Hulls)
        {
            var stock = Catalog.DefaultFit(hull);
            var normal = Campaign.Trial(hull, stock, new(100, false, false, false));
            var full = Campaign.Trial(hull, stock, new(100, true, true, true));
            Check.That(normal.Collected > 0 && normal.Mined >= normal.Collected && normal.Wear == 0 &&
                full.Wear is > 83 and < 85 && full.Trace > 0 && full.Speed < normal.Speed &&
                full.StopDistance > 0 && full.Shield > 0, $"Invalid trial for {hull}.");
            foreach (var part in Catalog.Modules)
            {
                var fit = (stock with { Core = Module.FluxCore }).With(Catalog.Part(part).Slot, part);
                if (Campaign.DesignBlocker(hull, fit) != null) continue;
                var run = Campaign.Trial(hull, fit, new(180, false, false, false));
                Check.That(run.PeakHeat is >= 0 and <= 100 && run.Mined >= run.Collected && run.Speed > 0, $"Invalid {part} on {hull}.");
            }
        }
        Check.That(before == baseline.Digest(), "Trial mutated the campaign.");
    }

    public static void CrewPatterns()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var home = game.Local.Port!;
        home.Stock = new(Alloy: 40, Cells: 40);
        game.Of(Banner.Freehold).Credits = 9000;
        var ship = game.Flagship;
        ship.Fit = ship.Fit with { CrewPlan = new(FuelPolicy.TopOff, ReturnLoad.Standard) };
        var order = new Order(Duty.Standby, Catalog.Home, Catalog.Home);
        Check.Give(game, new CreateSquadron("Ice team", Catalog.Home, order, Hull.Miner, 1));
        var squad = game.State.Squadrons!.Single();
        var pattern = Catalog.DefaultFit(Hull.Miner) with
        {
            CrewPlan = new(FuelPolicy.FollowHelm, ReturnLoad.Full),
            Paintwork = new() { Mark = Marking.Racing }, Hold = Module.ExpandedRack
        };
        Check.Give(game, new SetCrest(squad.Id, Insignia.Orbit));
        Check.Give(game, new SetReplacement(squad.Id, Hull.Miner, pattern));
        game = Campaign.Deserialize(game.Serialize());
        Check.Give(game, new ReinforceSquadron(squad.Id));
        Check.Give(game, new SetReplacement(squad.Id, Hull.Miner, null));
        Check.Tick(game, 12 * Campaign.TicksPerSecond);
        var miner = game.Find(game.FindSquadron(squad.Id)!.Members.Single())!;
        Check.That(game.WingCrest(miner.Id) == Insignia.Orbit && miner.Fit == pattern && Campaign.DispatchAt(miner) == miner.Capacity && game.RefuelAt(miner) == 12,
            "Queued pattern, dispatch or inherited fuel rule missing.");
        miner.Fuel = 12;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(miner.Fuel == 24, "Inherited top-off did not reach the physical supply loop.");
        var paint = new Livery { Hull = Paint.Mint, Trail = Paint.Amber };
        Check.Give(game, new PaintYard(Catalog.Home, paint, [game.Flagship.Id, miner.Id]));
        Check.That(miner.Fit.Paintwork.Mark == Marking.Racing && miner.Fit.Paintwork.Hull == Paint.Mint &&
            miner.Fit.Hold == Module.ExpandedRack && game.Flagship.Fit.Paintwork.Trail == Paint.Amber, "Palette overwrote hardware or markings.");
        Check.Give(game, new UndoRefit(miner.Id));
        Check.That(miner.Fit == pattern, "Palette undo failed.");
    }

    public static void Transfers()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        game.Of(Banner.Freehold).Credits = 4000;
        Check.Give(game, new Commission(Hull.Miner, Catalog.Home));
        var miner = game.State.Ships[^1];
        Check.Give(game, new Equip(miner.Id, Module.ExpandedRack));
        miner.Cargo = new(Ore: Catalog.Ship(miner.Hull).Cargo + 1);
        var request = new SwapParts(ship.Id, miner.Id, Slot.Hold);
        Check.That(!game.Execute(request).Ok && miner.Fit.Hold == Module.ExpandedRack &&
            ship.Fit.Hold == Module.Rack && game.CanUndoRefit(miner.Id), "Swap stranded cargo or removed undo.");
        miner.Cargo = default;
        var before = game.Credits;
        Check.Give(game, request);
        Check.That(!game.CanUndoRefit(miner.Id) && ship.Fit.Hold == Module.ExpandedRack &&
            miner.Fit.Hold == Module.Rack, "One-sided undo would duplicate equipment.");
        miner.ModuleWear = new float[8];
        miner.ModuleWear[(int)Slot.Beam] = 35;
        Check.Give(game, new ToggleOverheat(miner.Id, Slot.Beam));
        Check.Give(game, request with { Slot = Slot.Beam });
        Check.That(Campaign.GetModuleWear(ship, Slot.Beam) == 35 && Campaign.GetModuleWear(miner, Slot.Beam) == 0 &&
            !Campaign.IsOverheated(miner, Slot.Beam) && game.Credits == before, "Exchange lost wear or spent credits.");
        Check.Give(game, new Equip(miner.Id, Module.Smelter));
        Check.That(!game.Execute(request with { Slot = Slot.Plant }).Ok, "Wren acquired incompatible plant.");
        miner.TransitSeconds = 3;
        Check.That(!game.Execute(request).Ok, "Parts moved into a lane.");
    }

    public static void DesignPersistence()
    {
        var initial = Campaign.New(41702);
        Check.Park(initial, Catalog.Home);
        initial.Of(Banner.Freehold).Credits = 3500;
        var json = System.Text.Json.Nodes.JsonNode.Parse(initial.Serialize())!;
        Check.That((int)json["Version"]! >= 6, "Older clients could silently discard custom equipment.");
        json["Version"] = 5;
        var restored = Campaign.Deserialize(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()));
        Check.That(restored.Digest() == initial.Digest(), "Legacy save did not retain the stock loadout.");
        var id = initial.Flagship.Id;
        var fit = Catalog.Standard with
        {
            Paintwork = new() { Hull = Paint.Glacier, Wings = Vanes.Swept, Trail = Paint.Ember },
            Tune = new() { Cutter = Optics.Assay, Steering = Gyros.Agile },
            CrewPlan = new(FuelPolicy.Conserve, ReturnLoad.Half)
        };
        Command[] commands =
        [
            new SaveFitDoctrine("Ice", Hull.Rig, fit), new InstallDesign(Catalog.Home, Hull.Rig, fit, [id]),
            new RenameShip(id, "Swift"), new RoutePower(id, PowerBus.Shields),
            new BuildDesign(Catalog.Home, Hull.Rig, fit, 2), new DeleteDesign(new(1))
        ];
        var wire = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(commands);
        foreach (var cmd in commands) Check.Give(initial, cmd);
        foreach (var cmd in System.Text.Json.JsonSerializer.Deserialize<Command[]>(wire)!) Check.Give(restored, cmd);
        var reopened = Campaign.Deserialize(restored.Serialize());
        Check.That(reopened.Digest() == initial.Digest() && reopened.Flagship.Fit.Tune.Power == PowerBus.Shields &&
            reopened.Local.Port?.Build?.Design == fit, "Replay drift or lost queue.");
        foreach (var invalid in new[] { fit with { Tune = new() { Drive = (DriveTrim)99 } },
                     fit with { Paintwork = new() { Hull = (Paint)99 } }, fit with { CrewPlan = new((FuelPolicy)99, ReturnLoad.Full) } })
        {
            reopened.Flagship.Fit = invalid;
            try { Campaign.Deserialize(reopened.Serialize()); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Loaded invalid workshop settings.");
        }
    }

    public static void Utility()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        var stock = ship.Fit;
        Fitting Kit(RigKit left, RigKit right = RigKit.Empty) => stock with { Rigs = new(left, right) };
        var invalid = Kit(RigKit.Resonator, RigKit.Winch);
        Check.That(Campaign.DesignBlocker(Hull.Rig, invalid) != null && Campaign.DesignBlocker(Hull.Capital, invalid) == null &&
            Campaign.DesignBlocker(Hull.Capital, Kit(RigKit.Winch, RigKit.Winch)) != null, "Calibration limits failed.");
        var pair = Kit(RigKit.Radiator, RigKit.Brake);
        var order = new InstallDesign(Catalog.Home, ship.Hull, pair, [ship.Id]);
        var before = game.Credits;
        Check.Give(game, order);
        Check.That(game.Credits == before - 255 && Catalog.Draw(pair) == Catalog.Draw(stock) + 5 &&
            Catalog.Mass(ship.Hull, pair) == Catalog.Mass(ship.Hull, stock) + 15, "Rig costs diverged.");
        Check.That(Campaign.Deserialize(game.Serialize()).Flagship.Fit == pair, "Rigs lost on restore.");
        Check.Give(game, new UndoRefit(ship.Id));
        Check.That(ship.Fit == stock && game.Credits == before, "Rig undo failed.");
        TrialResult Test(Fitting fit) => Campaign.Trial(Hull.Rig, fit, new(100, false, false, false));
        var cold = pair with { Rigs = pair.Rigs with { PortOffline = true } };
        Check.That(Test(cold).PeakHeat > Test(pair).PeakHeat &&
            cold.Rigs.Cooling() == 0 && Catalog.Draw(cold) == Catalog.Draw(pair) - 2 &&
            Catalog.Mass(ship.Hull, cold) == Catalog.Mass(ship.Hull, pair) && cold.Rigs.Calibration() == 3 &&
            Campaign.DesignDelta(pair, cold).NetCost == 0 && cold.Rigs.Mount(false, RigKit.Radiator) == new RigPair(RigKit.Empty, RigKit.Radiator) &&
            !new RigPair { PortOffline = true }.Valid(), "Standby must release only electrical load and lose its benefit.");
        Check.Give(game, order with { Fit = cold });
        Check.That(Campaign.Deserialize(game.Serialize()).Flagship.Fit == cold, "Lost offline mount.");
        var normal = Test(stock);
        // At 100 u both cutters fill the Wren. Measure throughput outside tractor range
        // so a shared capacity cap cannot hide a broken resonator.
        TrialResult Outboard(Fitting fit) => Campaign.Trial(Hull.Rig, fit, new(200, false, false, false));
        var resonant = Kit(RigKit.Resonator);
        var far = Outboard(stock);
        var amplified = Outboard(resonant);
        Console.WriteLine($"  Near intake {normal.Collected} t, far cut {far.Mined}/{amplified.Mined} t.");
        Check.That(normal.Collected == ship.Capacity && Test(resonant).Collected == ship.Capacity,
            "Close-range mining did not fill the hold.");
        Check.That(Test(Kit(RigKit.Radiator)).PeakHeat < normal.PeakHeat &&
            Test(Kit(RigKit.Brake)).StopDistance < normal.StopDistance &&
            Test(Kit(RigKit.Charger)).Shield > normal.Shield &&
            amplified.Mined > far.Mined &&
            Kit(RigKit.Aperture).ScanRadius() == stock.ScanRadius() + 170 &&
            Kit(RigKit.Winch).TractorRadius() == stock.TractorRadius() + 55, "Rig effects failed.");
    }
}

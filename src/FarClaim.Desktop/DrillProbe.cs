using FarClaim.Core;
using Microsoft.Xna.Framework.Input;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void TapDrillPad(Buttons button)
    {
        navCooldown = 0;
        ReadInput(Campaign.StepTime, default, default, true, new GamePadState(default, default, 0, 0, button));
        ReadInput(0, default, default, true, new GamePadState(default, default, 0, 0, (Buttons)0));
    }

    // Run across frames so the selection uses an enabled marker from the rendered chart.
    private void OpenDrillAtlas()
    {
        BeginDrill(DrillCatalog.Single(drill => drill.Id == 16));
        TapDrillPad(Buttons.Back);
        if (deck != Deck.Atlas) throw new InvalidOperationException("Atlas plot blocked the controller Atlas shortcut.");
    }

    private void ProbeDrillAtlas()
    {
        focus = hotspots.FindIndex(item => item.Enabled && item.ChartSector is { } id &&
            campaign.PlotFlight(id) is { Hops: 3 });
        if (focus < 0) throw new InvalidOperationException("Atlas plot has no selectable three-hop destination.");
        var destination = hotspots[focus].ChartSector;
        TapDrillPad(Buttons.A);
        TapDrillPad(Buttons.LeftStick);
        if (deck != Deck.Cockpit || claimCourse is not { Hops: 3 } course || course.Destination != destination)
            throw new InvalidOperationException("Atlas plot could not select and plot a three-hop course.");

        for (var hop = 0; hop < 3; hop++)
        {
            for (var wait = 0; wait < 400 && campaign.Flagship.JumpCooldown > 0; wait++)
                RunTicks(Campaign.StepTime, default);
            var ship = campaign.Flagship;
            var next = selectedJump;
            ship.Position = campaign.GatePosition(ship.Sector, next);
            ship.Velocity = default;
            TapDrillPad(bindings.FlightButtons[Buttons.B]);
            if (ship.Sector != next || (hop < 2 && practice == null))
                throw new InvalidOperationException($"Atlas plot failed at jump {hop + 1}.");
        }
        if (practice != null || drillProgress.Get(16) is null)
            throw new InvalidOperationException("Atlas plot did not record the completed course.");
        Console.WriteLine("Atlas plot passed with controller input for Atlas, destination, plot and three jumps.");
    }

    // Exercises every drill from its catalog setup and checks the real objective predicate,
    // including the negative cases that used to award a medal on the first command or pulse.
    private void ProbeDrillCatalog()
    {
        var savedNavCooldown = navCooldown;

        void Advance(int maxTicks, FlightInput input)
        {
            for (var tick = 0; tick < maxTicks && practice != null; tick++)
                RunTicks(Campaign.StepTime, input);
        }

        void Press(Keys key)
        {
            navCooldown = 0;
            lastKeyboard = default;
            lastMouse = default;
            ReadInput(0, new KeyboardState(key), default, true);
            lastKeyboard = default;
            ReadInput(0, default, default, true);
        }

        void Completed(int id, string name)
        {
            if (practice != null) throw new InvalidOperationException($"{name} did not complete its objective.");
            if (drillProgress.Get(id) is null) throw new InvalidOperationException($"{name} completed without recording a medal time.");
        }

        void WithDrill(int id, Action<DrillDefinition, PracticeSession> body)
        {
            var drill = Array.Find(DrillCatalog, item => item.Id == id) ??
                throw new InvalidOperationException($"Missing drill {id}.");
            BeginDrill(drill);
            if (practice is not { } run) throw new InvalidOperationException($"{drill.Name} did not start.");
            navCooldown = 0;
            try
            {
                body(drill, run);
            }
            finally
            {
                if (practice != null) EndDrill();
            }
        }

        WithDrill(1, (_, _) =>
        {
            Advance(300, new FlightInput { Brake = true });
            Completed(1, "Brake zone");
        });

        WithDrill(2, (_, run) =>
        {
            var gates = campaign.Local.Rocks.Where(rock => rock.Id.Value is >= 100 and < 105)
                .OrderBy(rock => rock.Id.Value).ToArray();
            if (gates.Length != 5) throw new InvalidOperationException("Slalom did not place five gates.");
            campaign.Flagship.Position = gates[1].Position;
            RunTicks(Campaign.StepTime, default);
            if (practice == null || run.GatesPassed != 0)
                throw new InvalidOperationException("Slalom accepted an out-of-order gate.");
            for (var index = 0; index < gates.Length && practice != null; index++)
            {
                campaign.Flagship.Position = gates[index].Position;
                RunTicks(Campaign.StepTime, default);
            }
            Completed(2, "Slalom");
        });

        WithDrill(3, (_, _) =>
        {
            Advance(600, new FlightInput { Drift = true });
            Completed(3, "Drift corridor");
        });

        WithDrill(4, (_, _) =>
        {
            campaign.Flagship.Position = default;
            campaign.Flagship.Velocity = default;
            if (!Apply(new Dock()).Ok) throw new InvalidOperationException("Docking drill could not dock inside the ring.");
            RunTicks(Campaign.StepTime, default);
            Completed(4, "Docking");
        });

        WithDrill(5, (_, _) =>
        {
            Advance(900, new FlightInput { Mine = true, Thrust = .6f });
            Completed(5, "Bulk cut");
        });

        WithDrill(6, (_, _) =>
        {
            RunTicks(Campaign.StepTime, new FlightInput { Scan = true });
            var rocks = campaign.Local.Rocks.Where(rock => rock.Id.Value is >= 10 and < 20).ToArray();
            if (rocks.Length != 3 || rocks.Any(rock => !rock.Scanned))
                throw new InvalidOperationException("Survey sweep did not survey all three boulders.");
            var target = rocks[1];
            campaign.Flagship.Position = new Numerics(target.Position.X - 90, target.Position.Y);
            campaign.Flagship.Velocity = default;
            campaign.Flagship.Heading = 0;
            Advance(180, new FlightInput { Mine = true, Thrust = .25f });
            Completed(6, "Survey sweep");
        });

        WithDrill(7, (_, _) =>
        {
            Advance(300, new FlightInput { Assay = true, Thrust = .25f });
            Completed(7, "Precision trace");
        });

        WithDrill(8, (_, _) =>
        {
            Advance(900, new FlightInput { Pulse = true, Brake = true });
            Completed(8, "Core split");
        });

        WithDrill(9, (_, run) =>
        {
            for (var tick = 0; tick < 1200 && practice != null; tick++)
            {
                var distance = Numerics.Distance(run.Target!.Position, campaign.Flagship.Position);
                var lead = run.Target.Position + run.Target.Velocity * (distance / 670f);
                RunTicks(Campaign.StepTime, new FlightInput(0, .8f, false, false, false, true, lead));
            }
            Completed(9, "Destroy the rig");
        });

        WithDrill(10, (_, run) =>
        {
            run.Target!.HitPoints = 0;
            RunTicks(Campaign.StepTime, default);
            if (practice == null)
                throw new InvalidOperationException("Shield discipline awarded the win without a shield burst.");
            Advance(30, new FlightInput { Boost = true });
            Completed(10, "Shield discipline");
        });

        WithDrill(11, (drill, run) =>
        {
            campaign.Flagship.Heat = 50;
            RunTicks(Campaign.StepTime, new FlightInput { Vent = true });
            if (practice == null || !run.Vented)
                throw new InvalidOperationException("Heat discipline did not track the vent.");
            run.Target!.HitPoints = 0;
            RunTicks(Campaign.StepTime, default);
            if (practice == null)
                throw new InvalidOperationException("Heat discipline awarded a win after venting lockout.");
            EndDrill();
            WithDrill(11, (_, clean) =>
            {
                clean.Target!.HitPoints = 0;
                RunTicks(Campaign.StepTime, default);
                Completed(11, "Heat discipline");
            });
        });

        WithDrill(12, (_, run) =>
        {
            var target = run.Target!;
            target.Fault = Subsystem.Drive;
            target.FaultTicks = Campaign.BoardingTicks + 60;
            var boarding = Apply(new BoardShip(target.Id));
            if (!boarding.Ok) throw new InvalidOperationException($"Boarding drill could not start boarding: {boarding.Message}");
            RunTicks(Campaign.StepTime, default);
            Completed(12, "Boarding");
        });

        WithDrill(13, (_, _) =>
        {
            Press(bindings.Get(Bind.TrackGate));
            Press(bindings.Get(Bind.Approach));
            if (reference != Reference.Gate || maneuver != Maneuver.Approach)
                throw new InvalidOperationException("Gate approach did not arm gate tracking and approach.");
            Advance(1800, default);
            Completed(13, "Gate approach");
        });

        WithDrill(14, (_, _) =>
        {
            Press(bindings.Get(Bind.TrackCargo));
            Press(bindings.Get(Bind.MatchVelocity));
            if (reference != Reference.Cargo || maneuver != Maneuver.Match || pickup is null)
                throw new InvalidOperationException("Cargo recovery did not arm cargo tracking and match velocity.");
            Advance(1800, default);
            Completed(14, "Cargo recovery");
        });

        WithDrill(15, (_, run) =>
        {
            TapDrillPad(Buttons.Back);
            if (deck != Deck.Cockpit) throw new InvalidOperationException("Orbit hold allowed Atlas outside drill 16.");
            Advance(2 * Campaign.TicksPerSecond, default);
            Press(bindings.Get(Bind.TrackSeam));
            Press(bindings.Get(Bind.HoldStation));
            if (reference != Reference.Seam || helmRock is null)
                throw new InvalidOperationException("Orbit hold did not track the moving rock.");
            Advance(9 * Campaign.TicksPerSecond, default);
            if (practice == null || run.HoldTicks == 0)
                throw new InvalidOperationException("Orbit hold counted idle time or failed to track the hold.");
            Advance(2 * Campaign.TicksPerSecond, default);
            Completed(15, "Orbit hold");
        });

        WithDrill(17, (_, _) =>
        {
            var sale = Apply(new TradeHold());
            if (!sale.Ok) throw new InvalidOperationException($"Sell loop could not sell the hold: {sale.Message}");
            var undock = Apply(new Dock());
            if (!undock.Ok) throw new InvalidOperationException($"Sell loop could not undock: {undock.Message}");
            RunTicks(Campaign.StepTime, default);
            Completed(17, "Sell loop");
        });

        WithDrill(18, (_, _) =>
        {
            var fitting = Apply(new Equip(campaign.Flagship.Id, Module.Torch));
            if (!fitting.Ok) throw new InvalidOperationException($"Refit could not install a torch: {fitting.Message}");
            RunTicks(Campaign.StepTime, default);
            Completed(18, "Refit");
        });

        WithDrill(19, (_, _) =>
        {
            var commission = ProbeCommission(Hull.Miner, Catalog.Home);
            if (!commission.Ok) throw new InvalidOperationException($"First crew order could not commission a miner: {commission.Message}");
            var miner = campaign.State.Ships[^1];
            var recruit = Apply(new Recruit(miner.Id, miner.RequiredCrew));
            if (!recruit.Ok) throw new InvalidOperationException($"First crew order could not recruit crew: {recruit.Message}");
            var assign = Apply(new Assign(miner.Id, new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ore)));
            if (!assign.Ok) throw new InvalidOperationException($"First crew order could not transmit the order: {assign.Message}");
            RunTicks(Campaign.StepTime, default);
            Completed(19, "First crew order");
        });

        WithDrill(20, (_, _) =>
        {
            campaign.Flagship.Position = default;
            campaign.Flagship.Velocity = default;
            var dock = Apply(new Dock());
            if (!dock.Ok) throw new InvalidOperationException($"Relay supply could not dock: {dock.Message}");
            var store = Apply(new Store(Material.Cells, -5));
            if (!store.Ok) throw new InvalidOperationException($"Relay supply could not store cells: {store.Message}");
            RunTicks(Campaign.StepTime, default);
            Completed(20, "Relay supply");
        });

        var progressPath = Path.Combine(probeDirectory!, "probe.drill-progress.json");
        var progressFile = new DrillProgressFile(progressPath);
        progressFile.Record(1, 14f, MedalTier.Silver);
        progressFile.Record(1, 9f, MedalTier.Bronze);
        progressFile.Record(2, 30f, MedalTier.Gold);
        progressFile.Save();
        var loadedProgress = DrillProgressFile.Load(progressPath);
        if (loadedProgress.Get(1) is not { BestTime: 9f, Medal: MedalTier.Silver } ||
            loadedProgress.Get(2) is not { Medal: MedalTier.Gold })
            throw new InvalidOperationException("Drill best times and medals did not round-trip through the profile file.");
        File.Delete(progressPath);

        navCooldown = savedNavCooldown;
        Console.WriteLine("All 20 drills completed their real objectives, including ordered slalom, drift, precision, core split, shield burst, no-vent, cargo match, moving orbit, three-hop plot and relay store; best time and medal persisted.");
    }
}

using System.Numerics;
using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class ExpeditionScenarios
{
    public static void Charts()
    {
        var border = Catalog.Neighbors(Catalog.Home)[0];
        Check.That(Campaign.NewConfigured(new() { SecurityRadius = 0 }).GetSecurityTier(border) == SecurityTier.ContestedFrontier &&
            Campaign.NewConfigured(new() { SecurityRadius = 2 }).GetSecurityTier(border) == SecurityTier.CharteredCore,
            "Core protection did not move with the security radius.");
        foreach (var strength in new[] { .5f, 1f, 2f })
        {
            var quiet = Campaign.NewConfigured(new() { RivalCount = 0, CrisisStrength = strength });
            Check.Tick(quiet, 31 * Campaign.TicksPerSecond);
            quiet = Campaign.Deserialize(quiet.Serialize());
            Check.That(quiet.State.Ships.All(ship => ship.Banner == Banner.Freehold), "Inactive rival deployed a fleet.");
            quiet.State.Progress.Won = true;
            Check.Give(quiet, new TriggerCrisis(CrisisKind.FluxStorm, Catalog.Home));
            Check.Tick(quiet, 4 * Campaign.TicksPerSecond);
            Check.That(quiet.Endgame.SituationProgress == 10 + 4 * strength, "Crisis settings did not change escalation.");
        }
        foreach (var generated in new[] { false, true })
        for (int seed = 0; seed < 128; seed++)
        for (int count = 9; count <= 12; count++)
        for (int drift = 0; drift <= 2; drift++)
        {
            var config = Campaign.GenerateChart(seed, count, drift, generated);
            Check.That(config.Uncharted.Count == Catalog.SectorCount - count && config.DeadspaceSectors.Count == drift,
                $"Wrong chart size at seed {seed}, {count} stations, {drift} passages.");
            var repeated = Campaign.GenerateChart(seed, count, drift, generated);
            Check.That(config.Uncharted.SequenceEqual(repeated.Uncharted) &&
                config.DeadspaceSectors.SequenceEqual(repeated.DeadspaceSectors), "Procedural chart changed between runs.");
            Check.That(generated ? config.Lanes!.SequenceEqual(repeated.Lanes!) : config.Lanes is null,
                "Seeded lanes changed between previews or displaced the classic chart.");
            if (seed > 2) continue;
            config.Ironman = config.PeacefulSandbox = true;
            config.AsteroidRichness = .5f;
            var game = Campaign.NewConfigured(config);
            if (generated)
            {
                var graph = game.Network;
                Check.That(graph.Generated && ReferenceEquals(graph, game.Network) &&
                    graph.Reaches(config.Uncharted) && graph.Lanes.Length >= 11, "Missing or uncached lane graph.");
                game.State.Config!.LaneRevision++;
                Check.That(!ReferenceEquals(graph, game.Network), "Revision failed to invalidate the route cache.");
                config.Lanes!.Clear();
                Check.That(game.Network.Lanes.Length >= 11, "Preview edits mutated the running expedition.");
            }
            var driftIds = config.DeadspaceSectors.ToArray();
            config.DeadspaceSectors.Clear();
            foreach (var sector in game.State.Sectors)
            {
                var id = sector.Id;
                Check.That(game.FindLane(Catalog.Home, id, Banner.Freehold, true, out _, out _) == game.Charted(id),
                    "A fleet could route into an omitted sector or could not reach a charted sector.");
                if (!game.Charted(id))
                    Check.That(!game.Execute(new LaunchScanProbe(id)).Ok && !game.Execute(new Jump(id)).Ok &&
                        sector.Rocks.Count == 0, "An omitted system remained accessible.");
                if (driftIds.Contains(id.Value))
                    Check.That(game.IsDeadspace(id) && !game.Execute(new Construct(id, Facility.Relay)).Ok, "Built in deadspace.");
            }
            Check.That(!game.Execute(new SetRelation(Banner.Meridian, Relation.War)).Ok, "War in peaceful sandbox.");
            Check.Tick(game, 61);
            var restored = Campaign.Deserialize(game.Serialize());
            Check.That(game.Digest() == restored.Digest() && restored.IsIronman && game.Network.Lanes.SequenceEqual(restored.Network.Lanes), "Chart changed during reload.");
        }
    }

    public static void Instruments()
    {
        var game = Campaign.New();
        var v10 = System.Text.Json.Nodes.JsonNode.Parse(game.Serialize())!;
        v10["Version"] = 10;
        var migrated = Campaign.Deserialize(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(v10));
        Check.That(migrated.Digest() == game.Digest() && !migrated.State.DirectionalScan, "Version 10 save changed on upgrade.");
        Check.Give(migrated, new SetDirectionalScan(true));
        var survey = Campaign.Deserialize(migrated.Serialize());
        var rocks = survey.Local.Rocks;
        rocks.RemoveRange(2, rocks.Count - 2);
        var pilot = survey.Flagship;
        pilot.Heading = 0;
        pilot.Velocity = Vector2.Zero;
        pilot.Docked = false;
        rocks[0].Position = pilot.Position + Vector2.UnitX * pilot.Fit.ScanRadius() * 1.2f;
        rocks[1].Position = pilot.Position - Vector2.UnitX * 300;
        rocks[0].Scanned = rocks[1].Scanned = false;
        survey.Step(default(FlightInput) with { Scan = true });
        Check.That(rocks[0].Scanned && !rocks[1].Scanned && pilot.ScanCooldown > 0 &&
            survey.Signals.Any(s => s.Kind == NoticeKind.Scan && s.ScanHeading.HasValue), "Directional survey missed its cone.");
        Check.Give(survey, new SetDirectionalScan(false));
        survey.Step(default(FlightInput) with { Scan = true });
        Check.That(!rocks[1].Scanned, "Changing scan mode reset the cooldown.");
        var snapshot = ReplayCheckpoint.Snapshot(game);
        var checkpoint = new ReplaySegment(0, default, [], "launch", Checkpoint: snapshot);
        checkpoint.VerifyCheckpoint(game);
        var result = game.Execute(new SetDirectionalScan(true));
        var action = new ReplaySegment(0, default, [new SetDirectionalScan(true)], Results: [result]);
        action.VerifyResult(0, result, 0);
        static void MustDiverge(Action verify)
        {
            try { verify(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Replay failed to identify edited command or checkpoint.");
        }
        MustDiverge(() => checkpoint.VerifyCheckpoint(game));
        MustDiverge(() => action.VerifyResult(0, ActionResult.Reject("Edited"), 0));
        Check.Give(game, new SetDirectionalScan(false));
        var crossing = Campaign.PredictBerth(new(346, 0), new(-100, 0));
        Check.That(crossing is { SafeSpeed: true, Seconds: 2 } && crossing.Value.Position == new Vector2(146, 0) &&
            Campaign.PredictBerth(new(346, 0), new(-120, 0)) is { SafeSpeed: false } &&
            Campaign.PredictBerth(new(346, 0), new(0, 100)) is null &&
            Campaign.PredictBerth(new(346, 0), new(100, 0)) is null, "Berth prediction missed speed or direction.");
        for (var i = 0; i < 128; i++)
            Check.Give(game, new DropBookmark(Catalog.Home, $"Fix {i}", new(i, -i)));
        Check.That(!game.Execute(new DropBookmark(Catalog.Home, "Overflow", default)).Ok, "Invalid saved fix count.");
        Check.Give(game, new RemoveBookmark(5));
        Check.Give(game, new DropBookmark(Catalog.Home, "Reuse", default));
        Check.That(Campaign.Deserialize(game.Serialize()).State.Bookmarks?.Count == 128, "Bad fix reuse.");
        Check.Give(game, new SetTacticalPause(true));
        var paused = game.Digest();
        Check.Tick(game, 61);
        Check.That(game.Digest() == paused, "Tactical pause changed simulation state.");
        Check.Give(game, new SetTacticalPause(false));
        Check.Tick(game, 1);
        Check.That(game.State.Tick == 1, "Tactical pause did not resume.");
        var head = game.Local.Port!;
        game.Exploration.Relics.AddRange(Enum.GetValues<RelicKind>());
        game.Flagship.Shield = 1;
        Check.Give(game, new ActivateRelicTriumph(RelicKind.FluxCondenser));
        Check.That(head.SupplySeconds == 20 && !game.Execute(new ActivateRelicTriumph(RelicKind.AegisMatrix)).Ok,
            "Condenser overfilled a relay or ignored shared cooldown.");
        var restored = Campaign.Deserialize(game.Serialize());
        Check.That(restored.ScanProbePrice == 30, "Deep core lens passive lost.");
        var balance = restored.Credits;
        Check.Give(restored, new LaunchScanProbe(new(4)));
        Check.That(restored.Credits == balance - 30 && restored.GetBannerIntel(Banner.Meridian) == 35,
            "Probe price or intel passive missing.");
        Check.Give(restored, new LaunchScanProbe(Catalog.Home));
        var anomaly = restored.Exploration.Anomalies[^1];
        Check.That(!restored.Execute(new ResolveAnomaly(anomaly.Id, (AnomalyChoice)500)).Ok &&
            anomaly.StagesDone == 0, "Invalid excavation advanced site.");
        var port = restored.Local.Port!;
        port.Stock = new(Ore: port.WarehouseCapacity);
        for (var i = 0; i < anomaly.StagesTotal; i++)
            Check.Give(restored, new ResolveAnomaly(anomaly.Id, AnomalyChoice.SalvageMaterials));
        Check.That(port.Stock.Total == port.WarehouseCapacity, "Salvage overfilled depot.");
        restored.CaptureSave();
        Reject(s => s.Ships[0].WagesPaid = -1);
        Reject(s => s.Ships[0].CrewPaySeconds = 60);
        Reject(s => s.RivalPlannerTick = s.Tick + 5);
        Reject(s => s.Exploration!.BannerIntel[1] = 105);
        Reject(s => s.Exploration!.Anomalies[0].StagesDone = 42);
        Reject(s => s.Config = new() { Seed = s.Seed, Uncharted = [1, 2] });
        void Reject(Action<CampaignState> corrupt)
        {
            var broken = Campaign.Deserialize(restored.Serialize());
            corrupt(broken.State);
            try { Campaign.Deserialize(broken.Serialize()); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Invalid expedition state reopened.");
        }
    }
}

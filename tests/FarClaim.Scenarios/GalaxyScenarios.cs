using System.Text.Json;
using System.Text.Json.Nodes;
using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class GalaxyScenarios
{
    public static void FrontierPorts()
    {
        foreach (var count in new[] { 12, 24, 50, 100 })
        {
            var config = Campaign.GenerateChart(41702, count, 0);
            var game = Campaign.NewConfigured(config);
            var loaded = Campaign.Deserialize(game.Serialize());
            var sites = loaded.State.Sectors.Skip(12).Where(s => s.Port != null).ToList();
            Check.That(sites.Count == (count < 24 ? 0 : 3), $"Unexpected frontier count on {count}-sector chart.");
            foreach (var site in sites)
            {
                var port = site.Port!;
                var worker = loaded.State.Ships.Single(ship => ship.Sector == site.Id && ship.Banner == port.Owner);
                var profile = loaded.Of(port.Owner).Profile!;
                Check.That(worker.Hull == profile.Tender, "Frontier crew changed on reload.");
                Check.That(loaded.Charted(site.Id) && !config.DeadspaceSectors.Contains(site.Id.Value) &&
                    loaded.Network.HopDistance(Catalog.Home, site.Id) > 2 && port.Has(Facility.Exchange) &&
                    port.Has(Facility.Relay) && port.Facilities == (Facilities.Exchange | Facilities.Relay | profile.Outpost), "Frontier port changed on reload.");
            }
            if (sites.Count > 0) Check.That(sites.Select(s => s.Port!.Owner).Distinct().Count() == 3,
                "A rival lost its frontier port.");
            Check.World(loaded);
        }
        Check.That(Campaign.Legacy(41702).State.Sectors.Skip(12).All(s => s.Port == null), "Legacy map changed.");
    }

    public static void Charts()
    {
        var first = Campaign.New(0);
        var other = Campaign.New(int.MaxValue);
        foreach (var sector in first.State.Sectors)
            Check.That(first.Spec(sector.Id).Map != other.Spec(sector.Id).Map &&
                first.Spec(sector.Id) != Catalog.Sector(sector.Id), $"Fixed sector {sector.Id.Value}.");

        for (var count = 9; count <= Catalog.SectorCount; count++)
        {
            var seed = count == 100 ? int.MinValue : count * 13;
            var chart = Campaign.GenerateChart(seed, count, count % 3, count % 2 == 0);
            var network = LaneNetwork.Build(chart.Lanes, 0, chart.Geography)!;
            Check.That(network.Reaches([.. chart.Uncharted, .. chart.DeadspaceSectors]) &&
                network.Connected(Catalog.Home, new(1)) && network.Connected(Catalog.Home, new(4)) &&
                chart.Uncharted.Count == Catalog.SectorCount - count, $"Broken start at {count}.");
            var map = chart.Geography!.Select(s => s.Map).ToArray();
            var home = chart.Geography![0];
            Check.That(new[] { home.Ore, home.Trace }.ToHashSet().SetEquals([Material.Ore, Material.Ice]) &&
                chart.Geography[1].Ore == Material.Silica, "Opening lost its mining supplies.");
            for (var a = 0; a < map.Length; a++)
            for (var b = 0; b < a; b++)
                Check.That(MathF.Abs(map[a].X - map[b].X) * 918 >= 38 ||
                    MathF.Abs(map[a].Y - map[b].Y) * 510 >= 49, "Atlas targets overlap.");
            var visible = chart.Lanes!.Where(l => !chart.Uncharted.Contains(l.A) && !chart.Uncharted.Contains(l.B)).ToArray();
            foreach (var lane in visible)
                Check.That(!visible.Any(l => LaneNetwork.Cross(map, lane.A, lane.B, l.A, l.B)), $"Crossed lanes at {count}.");
            if (count is not (9 or 50 or 100)) continue;
            var game = Campaign.NewConfigured(chart);
            var gate = game.GatePosition(Catalog.Home, new(1));
            var saved = Campaign.Deserialize(game.Serialize());
            Check.That(saved.State.Config!.Geography!.SequenceEqual(chart.Geography!) &&
                saved.GatePosition(Catalog.Home, new(1)) == gate, "Reload changed the chart.");
            saved.Flagship.Position = gate;
            Check.Give(saved, new Jump(new(1)));
            Check.That(saved.Flagship.Sector.Value == 1, "The preview gate did not lead to the starter belt.");
        }
    }

    public static void Migration()
    {
        foreach (var generated in new[] { false, true })
        {
            var game = Campaign.Legacy(2);
            game.State.Sectors.RemoveRange(12, Catalog.SectorCount - 12);
            game.At(new(10)).Rocks.Clear();
            var lanes = Catalog.ClassicLanes.ToArray().Select(l => new LaneLink(l.A.Value, l.B.Value)).ToList();
            game.State.Config = new() { Seed = 2, Uncharted = [10], Lanes = generated ? lanes : null };
            var envelope = JsonNode.Parse(game.Serialize())!;
            envelope["Version"] = 12;
            var loaded = Campaign.Deserialize(JsonSerializer.SerializeToUtf8Bytes(envelope));
            Check.That(loaded.State.Sectors.Count(s => loaded.Charted(s.Id)) == 11 && !loaded.Charted(new(10)) &&
                lanes.All(l => loaded.Linked(new(l.A), new(l.B))), "Reduced chart expanded or lost its lanes.");
            loaded.Step();
            Check.That(Campaign.Deserialize(loaded.Serialize()).Digest() == loaded.Digest(), "Migration did not persist.");
        }
    }

    public static void ReliefHistory()
    {
        var game = Campaign.New(41704);
        game.State.Tick = Campaign.P2ObligationQuietTicks + 1;
        game.State.NextP2Id = 256;
        game.State.P2Obligations = Enumerable.Range(1, 256).Select(i => new P2ReliefObligation
        {
            Id = i, Revision = 1, Status = i == 1 ? P2ObligationStatus.Accepted : P2ObligationStatus.Solved,
            ClosedTick = i == 2 ? game.State.Tick : 0, Units = 1, RewardPerUnit = 1
        }).ToList();
        game.Local.Port!.Stock = default;
        game.Local.Port.SupplySeconds = 0;
        game.P2ScanReliefOffers();
        var loaded = Campaign.Deserialize(game.Serialize());
        Check.That(loaded.State.NextP2Id > 256 && loaded.State.P2Obligations!.Count == 256 &&
            loaded.P2FindObligation(1) is not null && loaded.P2FindObligation(2) is not null &&
            loaded.P2FindObligation(3) is null, "Relief history dropped a live offer or exceeded the save limit.");
    }

    public static void Targets()
    {
        foreach (var change in new[] { "transit", "jump", "docked", "truce" })
        {
            var battle = SimulationLoad.Create();
            battle.Step();
            var hunter = battle.State.Ships.First(s => s.Sector == Catalog.Home && s.Banner == Banner.Cinder && s.CachedTargetId > 0);
            var old = hunter.CachedTargetId;
            foreach (var game in new[] { Campaign.Deserialize(battle.Serialize()), battle })
            {
                var ship = game.Find(hunter.Id)!;
                var target = game.Find(new(old))!;
                switch (change)
                {
                    case "transit": target.TransitSeconds = 1; break;
                    case "jump": target.Sector = new(1); break;
                    case "docked": target.Docked = true; break;
                    case "truce":
                        game.State.Diplomacy.Single(d => d.A == Banner.Cinder && d.B == Banner.Vesper).Status = Relation.Neutral;
                        break;
                }
                game.Step();
                Check.That(ship.CachedTargetTick == 2 && ship.CachedTargetId != old &&
                    (change == "truce" ? ship.CachedTargetId == 0 : ship.CachedTargetId > 0),
                    $"Invalid target remained cached after {change}.");
            }
        }
    }
}

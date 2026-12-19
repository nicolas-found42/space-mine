using FarClaim.Core;
using System.Text.Json;

namespace FarClaim.Scenarios;

internal sealed partial class Pilot
{
    internal sealed record RouteMarker(string Name, long Tick, int Credits, Load HomeDepot, int CrewedShips,
        int DeliveredTonnes, int ConnectedClaims);

    internal bool MeasureRoute { get; set; }
    internal List<RouteMarker> Markers { get; } = [];
    private int minimumCredits = int.MaxValue, minimumHomeAlloy = int.MaxValue, minimumHomeCells = int.MaxValue;
    private int minimumHomeTreasury = int.MaxValue;
    private int minimumCrewMargin = int.MaxValue;
    private readonly Dictionary<RatificationPath, int> minimumRatificationCrew = [];

    private void ObserveRoute()
    {
        if (!MeasureRoute) return;
        minimumCredits = Math.Min(minimumCredits, Game.Credits);
        if (Game.At(Catalog.Home).Port is { } home)
        {
            minimumHomeTreasury = Math.Min(minimumHomeTreasury, home.Funds);
            minimumHomeAlloy = Math.Min(minimumHomeAlloy, home.Stock.Alloy);
            minimumHomeCells = Math.Min(minimumHomeCells, home.Stock.Cells);
        }
        if (Game.State.Tick % Campaign.TicksPerSecond == 0)
        {
            var ships = Game.State.Ships.Where(ship => ship is { Banner: Banner.Freehold, Alive: true });
            minimumCrewMargin = Math.Min(minimumCrewMargin, ships.Min(ship => ship.Crew - ship.RequiredCrew));
            if (Game.State.Progress.CampaignHolds > 0)
            {
                var path = Game.State.RatificationPath;
                var total = ships.Count(ship => ship.Crew >= ship.RequiredCrew);
                minimumRatificationCrew[path] = minimumRatificationCrew.TryGetValue(path, out var minimum)
                    ? Math.Min(minimum, total) : total;
            }
        }
    }

    private void RecordRouteMarker(string name)
    {
        if (!MeasureRoute) return;
        var corridor = Game.AssessCorridor();
        Markers.Add(new(name, Game.State.Tick, Game.Credits, Game.At(Catalog.Home).Port?.Stock ?? default,
            corridor.Crewed, Game.State.Progress.Delivered, corridor.Connected));
    }

    internal void VerifyRouteReplay(Action<Campaign>? afterTick = null)
    {
        var replay = chart is null ? Campaign.New(Game.State.Seed) : Campaign.NewConfigured(chart);
        foreach (var segment in Segments)
        {
            for (int i = 0; i < segment.Commands.Length; i++)
                segment.VerifyResult(i, replay.Execute(segment.Commands[i]), replay.State.Tick);
            segment.VerifyCheckpoint(replay);
            for (var i = 0; i < segment.Ticks; i++)
            {
                Check.Tick(replay, 1, segment.Input);
                afterTick?.Invoke(replay);
            }
        }
        Check.That(replay.Digest() == Game.Digest(), $"Command replay diverged at tick {Game.State.Tick}.");
    }

    internal void WriteRouteMeasurements(string directory, string route, string? error, TimeSpan elapsed)
    {
        var report = new
        {
            Seed = Game.State.Seed, Route = route, Tick = Game.State.Tick, WallSeconds = elapsed.TotalSeconds,
            Error = error, StateSha256 = Game.Digest(), Markers, MinimumCredits = minimumCredits,
            MinimumHomeAlloy = minimumHomeAlloy, MinimumHomeCells = minimumHomeCells, MinimumCrewMargin = minimumCrewMargin,
            MinimumRatificationCrew = minimumRatificationCrew,
            MinimumHomeTreasury = minimumHomeTreasury,
            Game.State.RatificationRecord, Proof = Game.State.Progress.CorridorProof,
            Ports = Game.State.Sectors.Where(s => s.Port is not null).Select(s => new
            {
                Sector = s.Id.Value, s.Port!.Owner, s.Port.Funds, s.Port.Stock, s.Port.MarketStock, s.Port.SupplySeconds
            }),
            Fleet = Game.State.Ships.Where(s => s.Banner == Banner.Freehold && s.Alive)
                .Select(s => new { s.Name, s.Sector, s.Crew, s.Fuel, s.CrewUnpaid, s.Order, s.Cargo, s.Status })
        };
        File.WriteAllText(Path.Combine(directory, "route.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }
}

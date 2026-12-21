using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using FarClaim.Core;

namespace FarClaim.Scenarios;

// Chooses the campaign seed for a packaged human playtest. Seed is an ordinary option on the Setup screen,
// so this changes no rule: it only picks, among real generated charts, an opening where a peaceful foreign ship
// visits the home sector early and no hostile arrives while a new pilot is still learning to steer. The chart is
// built exactly as the Setup screen builds it (GenerateChart with the default size, no deadspace, sparse lanes and
// the default CampaignConfig options), and the world runs with no player input.
internal static class PlaytestStart
{
    public const int ObservedSeconds = 90;

    public sealed record Opening(int Seed, bool HostileSeen, int? VisitorSeconds, string? Visitor, Relation? VisitorRelation,
        double HomePortDistance, double NearestOreDistance, int Credits, string Hull);

    public static Campaign Launch(int seed)
    {
        var defaults = new CampaignConfig();
        var chart = Campaign.GenerateChart(seed, Catalog.SectorCount, 0, false);
        chart.AsteroidRichness = defaults.AsteroidRichness;
        chart.RivalAggression = defaults.RivalAggression;
        chart.SecurityRadius = defaults.SecurityRadius;
        chart.RivalCount = defaults.RivalCount;
        chart.CrisisStrength = defaults.CrisisStrength;
        chart.CrisisEnabled = defaults.CrisisEnabled && !defaults.PeacefulSandbox;
        chart.PeacefulSandbox = defaults.PeacefulSandbox;
        chart.Ironman = defaults.Ironman;
        chart.RelaxedDeadlines = defaults.RelaxedDeadlines;
        return Campaign.NewConfigured(chart);
    }

    public static Opening Observe(int seed)
    {
        var game = Launch(seed);
        var flagship = game.Flagship;
        var home = flagship.Sector;
        var portDistance = Vector2.Distance(flagship.Position, Vector2.Zero);
        var ore = game.Local.Rocks.Where(rock => rock.Material == Material.Ore)
            .Select(rock => (double)Vector2.Distance(rock.Position, flagship.Position)).DefaultIfEmpty(double.PositiveInfinity).Min();
        var credits = game.Credits;
        var hull = flagship.Hull.ToString();
        bool hostile = false;
        int? visitorAt = null;
        string? visitor = null;
        Relation? relation = null;
        for (var tick = 0; tick < Campaign.TicksPerSecond * ObservedSeconds; tick++)
        {
            game.Step();
            if (tick % 30 != 0) continue;
            foreach (var ship in game.State.Ships)
            {
                if (!ship.Alive || ship.Id == flagship.Id || ship.Sector != home || ship.Banner == Banner.Freehold) continue;
                var standing = game.Between(Banner.Freehold, ship.Banner);
                if (standing == Relation.War || ship.Order.Duty == Duty.Assault) hostile = true;
                else if (visitorAt is null)
                {
                    visitorAt = tick / Campaign.TicksPerSecond;
                    visitor = $"{ship.Banner} {ship.Hull} ({ship.Order.Duty})";
                    relation = standing;
                }
            }
        }
        return new(seed, hostile, visitorAt, visitor, relation, Math.Round(portDistance, 1), Math.Round(ore, 1), credits, hull);
    }

    // The decision table. Eligible: no hostile ship in the home sector during the observed window, and a
    // peaceful foreign ship arrives in it. Among eligible openings, prefer a visitor whose house already trades
    // with Freehold, then the earliest arrival, then the nearest ore, then the lowest seed (a stable tie-break).
    public static Opening? Choose(IEnumerable<Opening> openings) => openings
        .Where(o => !o.HostileSeen && o.VisitorSeconds is not null)
        .OrderBy(o => o.VisitorRelation == Relation.Trade ? 0 : 1)
        .ThenBy(o => o.VisitorSeconds)
        .ThenBy(o => o.NearestOreDistance)
        .ThenBy(o => o.Seed)
        .FirstOrDefault();

    public static int Run(int first, int count, string? output)
    {
        var openings = new Opening[count];
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) },
            i => openings[i] = Observe(first + i));
        var chosen = Choose(openings);
        var report = new JsonObject
        {
            ["rule"] = "No hostile ship in the home sector for the first 90 s with no input; a peaceful foreign ship arrives. " +
                "Rank: visitor house trades with Freehold, earliest arrival, nearest ore, lowest seed.",
            ["searched"] = new JsonObject { ["first_seed"] = first, ["count"] = count },
            ["eligible"] = openings.Count(o => !o.HostileSeen && o.VisitorSeconds is not null),
            ["chosen"] = chosen is null ? null : JsonSerializer.SerializeToNode(chosen, Options),
            ["runners_up"] = new JsonArray(openings.Where(o => o != chosen && !o.HostileSeen && o.VisitorSeconds is not null)
                .OrderBy(o => o.VisitorRelation == Relation.Trade ? 0 : 1).ThenBy(o => o.VisitorSeconds).ThenBy(o => o.NearestOreDistance)
                .ThenBy(o => o.Seed).Take(5).Select(o => JsonSerializer.SerializeToNode(o, Options)).ToArray())
        };
        var text = report.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (output is not null) File.WriteAllText(output, text + "\n");
        Console.WriteLine(text);
        return chosen is null ? 1 : 0;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}

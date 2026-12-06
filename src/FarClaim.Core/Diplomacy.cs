using System.Runtime.CompilerServices;

namespace FarClaim.Core;

public readonly record struct PostureTerms(int Fee, int Rebate, int CooldownSeconds, string? Blocker);
public readonly record struct PostureRouteImpact(ShipId Ship, OrderRoutePreview Before, OrderRoutePreview After,
    bool LosesPort, bool ReleasesBooking);
public sealed record PostureReview(PostureTerms Terms, Quote CurrentMarket, Quote ProposedMarket,
    IReadOnlyList<PostureRouteImpact> Routes, int ContinuingRoutes);

public sealed partial class Campaign
{
    private readonly record struct ProposedPosture(Banner Banner, Relation Status);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Relation RelationFor(Banner a, Banner b, ProposedPosture? proposal) =>
        proposal is { } p && (a == Banner.Freehold && b == p.Banner || a == p.Banner && b == Banner.Freehold)
            ? p.Status : Between(a, b);

    public PostureTerms QuotePosture(Banner banner, Relation status)
    {
        if (banner == Banner.Freehold || !Enum.IsDefined(banner) || !Enum.IsDefined(status))
            return new(0, 0, 0, "Select a foreign banner.");
        var pair = State.Diplomacy.Find(item => item.A == Banner.Freehold && item.B == banner);
        if (pair is null) return new(0, 0, 0, "No diplomatic channel exists for that banner.");
        if (pair.Status == status) return new(0, 0, 0, "That posture is already in force.");

        var fee = status switch
        {
            Relation.Trade when pair.Status == Relation.War => 540,
            Relation.Trade => 210,
            Relation.Neutral => 325,
            _ => 0
        };
        var discount = Math.Clamp(pair.TradeVolume / 80_000.0, 0, 0.25);
        var due = (int)Math.Round(fee * (1.0 - discount));
        var remaining = pair.ChangedAt > 0 ? Math.Max(0, pair.ChangedAt + 30L * TicksPerSecond - State.Tick) : 0;
        var cooldown = (int)Math.Ceiling(remaining / (double)TicksPerSecond);
        var blocker = cooldown > 0 ? $"Envoys need {cooldown}s between changes." :
            Credits < due ? $"Envoys need {due:N0} cr (have {Credits:N0} cr)." : null;
        return new(due, fee - due, cooldown, blocker);
    }

    public PostureReview ReviewPosture(Banner banner, Relation status, SectorId market, Material material)
    {
        var terms = QuotePosture(banner, status);
        var validMarket = Valid(market) && At(market).Port is { } port && port.Owner == banner && port.Has(Facility.Exchange);
        var current = validMarket ? Market(market, material) : default;
        var projected = validMarket && status != Relation.War ? Market(market, material, status) : default;
        var proposal = new ProposedPosture(banner, status);
        var routes = new List<PostureRouteImpact>();
        var continuing = 0;
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == State.Flagship || ship.Crew < ship.RequiredCrew ||
                ship.Order.Duty is not (Duty.Haul or Duty.Mine)) continue;
            var before = PreviewOrder(ship.Id, ship.Order);
            var after = PreviewOrder(ship.Id, ship.Order, proposal);
            var losesPort = before.Condition != RouteCondition.MissingPort && after.Condition == RouteCondition.MissingPort;
            var losesBooking = status == Relation.War && ship.Shipment is { } load && load.Receiver == banner;
            var pathChanges = before.Condition != after.Condition || !before.Approach.AsSpan().SequenceEqual(after.Approach) ||
                !before.Transfer.AsSpan().SequenceEqual(after.Transfer);
            if (losesBooking || pathChanges)
                routes.Add(new(ship.Id, before, after, losesPort, losesBooking));
            else if (status == Relation.Trade && (At(ship.Order.Source).Port?.Owner == banner ||
                At(ship.Order.Destination).Port?.Owner == banner) && after.Condition != RouteCondition.MissingPort)
                continuing++;
        }
        return new(terms, current, projected, routes, continuing);
    }
}

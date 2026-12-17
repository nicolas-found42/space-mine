using System.Runtime.CompilerServices;

namespace FarClaim.Core;

public readonly record struct PostureTerms(int Fee, int Rebate, int CooldownSeconds, string? Blocker);
public readonly record struct CeasefireTerms(int Fee, int CooldownSeconds, string? Blocker);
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
        var doctrineDiscount = 0.04 * GetDoctrineRank(DoctrineBranch.Diplomacy);
        var standingTerms = QuoteStanding(banner);
        var stamp = standingTerms.TransitDiscountPercent / 100.0;
        var due = (int)Math.Round(fee * (1.0 - discount) * (1.0 - stamp) * (1.0 - doctrineDiscount));
        if (fee > 0) due = Math.Max(1, due);
        var remaining = pair.ChangedAt > 0 ? Math.Max(0, pair.ChangedAt + 30L * TicksPerSecond - State.Tick) : 0;
        var cooldown = (int)Math.Ceiling(remaining / (double)TicksPerSecond);
        var truceRemaining = State.Strategic is { TruceUntilTick: { Length: > 0 } truce } && (int)banner < truce.Length
            ? Math.Max(0, truce[(int)banner] - State.Tick)
            : 0;
        var truceSeconds = (int)Math.Ceiling(truceRemaining / (double)TicksPerSecond);
        var blocker = status == Relation.War && truceSeconds > 0 ? $"Border ceasefire holds for {truceSeconds}s." :
            cooldown > 0 ? $"Envoys need {cooldown}s between changes." :
            Credits < due ? $"Envoys need {due:N0} cr (have {Credits:N0} cr)." : null;
        return new(due, fee - due, cooldown, blocker);
    }

    public CeasefireTerms QuoteCeasefire(Banner banner)
    {
        if (banner == Banner.Freehold || !Enum.IsDefined(banner))
            return new(0, 0, "Select a foreign banner.");
        var pair = State.Diplomacy.Find(item =>
            (item.A == Banner.Freehold && item.B == banner) || (item.A == banner && item.B == Banner.Freehold));
        if (pair is null) return new(0, 0, "No diplomatic channel exists for that banner.");
        var truceRemaining = State.Strategic is { TruceUntilTick: { Length: > 0 } truce } && (int)banner < truce.Length
            ? Math.Max(0, truce[(int)banner] - State.Tick)
            : 0;
        var cooldown = (int)Math.Ceiling(truceRemaining / (double)TicksPerSecond);
        if (pair.Status != Relation.War)
            return new(CeasefireFee, cooldown, cooldown > 0
                ? $"A border ceasefire with {Catalog.Faction(banner).Name} is already in force ({cooldown}s)."
                : $"Freehold is not at war with {Catalog.Faction(banner).Name}.");
        if (Credits < CeasefireFee)
            return new(CeasefireFee, cooldown, $"Border ceasefire needs {CeasefireFee:N0} cr (have {Credits:N0} cr).");
        return new(CeasefireFee, cooldown, null);
    }

    private ActionResult ProposeCeasefire(Ceasefire cmd)
    {
        if (cmd.Target == Banner.Freehold || !Enum.IsDefined(cmd.Target))
            return ActionResult.Reject("Select a foreign banner.");
        var terms = QuoteCeasefire(cmd.Target);
        if (terms.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (cmd.AcceptedFee is { } accepted && accepted != terms.Fee)
            return ActionResult.Reject("The ceasefire fee changed. Review the new terms.");
        if (Credits < terms.Fee)
            return ActionResult.Reject($"Border ceasefire needs {terms.Fee:N0} cr (have {Credits:N0} cr).");
        var pair = State.Diplomacy.Find(item =>
            (item.A == Banner.Freehold && item.B == cmd.Target) || (item.A == cmd.Target && item.B == Banner.Freehold));
        if (pair is null) return ActionResult.Reject("No diplomatic channel exists for that banner.");

        Of(Banner.Freehold).Credits -= terms.Fee;
        Of(cmd.Target).Credits += terms.Fee;
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Faction, terms.Fee);
        pair.Status = Relation.Neutral;
        pair.ChangedAt = State.Tick;
        var strat = Strategic;
        if (strat.WarExhaustion.Length > (int)cmd.Target) strat.WarExhaustion[(int)cmd.Target] = 0;
        if (strat.TruceUntilTick.Length > (int)cmd.Target)
            strat.TruceUntilTick[(int)cmd.Target] = State.Tick + CeasefireTruceSeconds * (long)TicksPerSecond;
        return ActionResult.Accept(
            $"Border Ceasefire signed with {Catalog.Faction(cmd.Target).Name} — {CeasefireTruceSeconds}s truce ({terms.Fee} cr).");
    }

    public PostureReview ReviewPosture(Banner banner, Relation status, SectorId market, Material material)
    {
        var terms = QuotePosture(banner, status);
        var validMarket = Valid(market) && At(market).Port is { } port && port.Owner == banner && port.Has(Facility.Exchange);
        var current = validMarket ? Market(market, material) : default;
        var projected = validMarket && status != Relation.War
            ? Market(market, material, status, status == Relation.Trade ? StandingPerTreaty :
                status == Relation.War ? StandingPerWar : 0)
            : default;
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

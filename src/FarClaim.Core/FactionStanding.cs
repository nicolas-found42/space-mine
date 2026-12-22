using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed partial class Relations
{
    // How the other house regards the Freehold, from -100 to 100. Only pairs with the Freehold use it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Standing { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastStandingIncident { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LastStandingDelta { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long LastStandingTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long GoodwillReadyTick { get; set; }
}

public readonly record struct StandingTerms(
    Banner Faction,
    int Standing,
    string Tier,
    bool Embargoed,
    bool AtWar,
    bool TenderEligible,
    int SupplierPreferencePercent,
    int CollateralPerUnit,
    int MinimumBondPerUnit,
    int TransitDiscountPercent,
    string PreviousIncident,
    string NextOpportunity)
{
    public int FreightPremium(int units) => units * Standing / 25;
    public int FreightBond(int units) => Math.Max(0, units) * CollateralPerUnit;
    public int StandingBondPerUnit => Math.Clamp(AtWar ? 4 : 4 - Standing / 50,
        Campaign.MinimumBondPerUnit, Campaign.MaximumBondPerUnit);
}

public readonly record struct GoodwillQuote(int Cost, int Gain, int CooldownSeconds, string? Blocker);

public sealed partial class Campaign
{
    public const int MaximumStanding = 100;
    public const int StandingPerDelivery = 4;
    public const int StandingPerTreaty = 15;
    public const int StandingPerWar = -30;
    public const int StandingPerHullDestroyed = -6;
    // At or below this standing a house posts no freight requests for Freehold carriers.
    public const int StandingEmbargo = -50;
    public const int GoodwillCost = 120;
    public const int GoodwillGain = 8;
    public const long GoodwillCooldownTicks = 60L * TicksPerSecond;
    public const int MinimumBondPerUnit = 1;
    public const int MaximumBondPerUnit = 6;

    public int StandingWith(Banner banner) =>
        banner == Banner.Freehold ? 0 : FindFreeholdRelation(banner)?.Standing ?? 0;

    // One shared quote used by freight, market preference, collateral, regional tenders and
    // transit negotiations. A positive standing lowers purchase ask, reduces collateral and
    // lowers negotiated transit charges; war overrides every preference.
    public StandingTerms QuoteStanding(Banner counterparty, bool includeCouncil = true)
    {
        var standing = StandingWith(counterparty);
        var relation = Between(Banner.Freehold, counterparty);
        var atWar = relation == Relation.War;
        var embargoed = standing <= StandingEmbargo;
        var tenderEligible = !embargoed && !atWar;
        var preference = atWar ? 0 : Math.Clamp(standing / 10, -10, 10);
        var perUnit = 4;
        if (includeCouncil && State.Council?.BondedFreight == true) perUnit -= 2; // Council bond first
        if (!atWar) perUnit -= standing / 50; // standing shifts the bond second
        perUnit = Math.Clamp(perUnit, MinimumBondPerUnit, MaximumBondPerUnit);
        var transit = atWar ? 0 : Math.Clamp(standing / 5, -20, 25);
        var relationLog = FindFreeholdRelation(counterparty);
        var incident = relationLog?.LastStandingIncident ??
            (atWar ? "War declared" : "No recent incident");
        if (relationLog is { LastStandingTick: > 0 } && relationLog.LastStandingDelta != 0)
            incident = $"{incident} ({relationLog.LastStandingDelta:+0;-0} at {relationLog.LastStandingTick / TicksPerSecond}s)";
        var next = standing <= StandingEmbargo
            ? $"Recover above {StandingEmbargo} with a goodwill mission, treaty or relief delivery."
            : standing >= MaximumStanding
                ? "Fully favored: freights, preference, bonds and transit are at their best terms."
                : $"Freight and treaties raise standing. {MaximumStanding - standing} left to the maximum.";
        var tier = atWar ? "At war" : embargoed ? "Embargo" : standing >= 50 ? "Favored" :
            standing >= 20 ? "Welcome" : standing > StandingEmbargo ? "Neutral" : "Embargo";
        return new(counterparty, standing, tier, embargoed, atWar, tenderEligible, preference, perUnit,
            MinimumBondPerUnit, transit, incident, next);
    }

    public string StandingRecoveryAction(Banner counterparty)
    {
        var terms = QuoteStanding(counterparty);
        if (terms.AtWar) return "Negotiate a ceasefire or status quo peace before goodwill envoys can meet.";
        if (terms.Standing >= MaximumStanding) return "No recovery needed: this house is fully favored.";
        var quote = QuoteGoodwillMission(counterparty);
        return quote.Blocker ?? $"Goodwill mission: {quote.Cost} cr for +{quote.Gain} standing" + (quote.CooldownSeconds > 0 ? $", ready in {quote.CooldownSeconds} s." : ".");
    }

    public GoodwillQuote QuoteGoodwillMission(Banner target)
    {
        if (target == Banner.Freehold || !Enum.IsDefined(target))
            return new(GoodwillCost, GoodwillGain, (int)(GoodwillCooldownTicks / TicksPerSecond), "Select a foreign house.");
        if (Between(Banner.Freehold, target) == Relation.War)
            return new(GoodwillCost, GoodwillGain, 0, "Envoys cannot meet while at war.");
        if (StandingWith(target) >= MaximumStanding)
            return new(GoodwillCost, GoodwillGain, 0, "This house is already fully favored.");
        var pair = FindFreeholdRelation(target);
        if (pair is null)
            return new(GoodwillCost, GoodwillGain, 0, "No diplomatic channel exists for that house.");
        var remaining = Math.Max(0, pair.GoodwillReadyTick - State.Tick);
        if (remaining > 0)
            return new(GoodwillCost, GoodwillGain, (int)Math.Ceiling(remaining / (double)TicksPerSecond),
                $"Goodwill envoys are still travelling ({Math.Ceiling(remaining / (double)TicksPerSecond)}s).");
        if (Credits < GoodwillCost)
            return new(GoodwillCost, GoodwillGain, 0, $"Goodwill mission needs {GoodwillCost} cr.");
        return new(GoodwillCost, GoodwillGain, 0, null);
    }

    private ActionResult SendGoodwillMission(Banner target)
    {
        var quote = QuoteGoodwillMission(target);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        Of(Banner.Freehold).Credits -= quote.Cost;
        Of(target).Credits += quote.Cost;
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Faction, quote.Cost);
        AdjustStanding(target, quote.Gain, "Goodwill mission");
        if (FindFreeholdRelation(target) is { } pair) pair.GoodwillReadyTick = State.Tick + GoodwillCooldownTicks;
        EmitFact(SettlementFactKind.AgreementChanged, $"goodwill:{target}", $"goodwill:{target}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: target.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, cost: quote.Cost, detail: "agreement=goodwill;delta={quote.Gain}");
        return ActionResult.Accept($"Goodwill mission delivered to {Catalog.Faction(target).Name}: standing {StandingWith(target):+0;-0;0} ({quote.Cost} cr).");
    }

    private void AdjustStanding(Banner banner, int delta, string? incident = null)
    {
        if (banner == Banner.Freehold || delta == 0 || FindFreeholdRelation(banner) is not { } pair) return;
        var before = pair.Standing;
        pair.Standing = Math.Clamp(before + delta, -MaximumStanding, MaximumStanding);
        pair.LastStandingDelta = pair.Standing - before;
        pair.LastStandingTick = State.Tick;
        pair.LastStandingIncident = incident ?? "Standing adjustment";
        if (before > StandingEmbargo && pair.Standing <= StandingEmbargo)
            Report($"{Catalog.Faction(banner).Name} closed its freight office to Freehold carriers.", NoticeKind.Alert);
        else if (before <= StandingEmbargo && pair.Standing > StandingEmbargo)
            Report($"{Catalog.Faction(banner).Name} reopened its freight office to Freehold carriers.", NoticeKind.Trade);
    }

    // Credits added to (or taken from) a freight payout by the receiver's regard for the Freehold:
    // one credit per tonne for every 25 points, rounded toward zero.
    public static int StandingFreightPremium(int units, int standing) => units * standing / 25;

    private static bool ValidStanding(CampaignState state) =>
        state.Diplomacy.All(pair => pair is null || pair.Standing is >= -MaximumStanding and <= MaximumStanding &&
            (pair.Standing == 0 || pair.A == Banner.Freehold || pair.B == Banner.Freehold) &&
            pair.LastStandingIncident is not { Length: > 80 } &&
            pair.LastStandingTick >= 0 && pair.LastStandingTick <= state.Tick &&
            pair.GoodwillReadyTick >= 0 && pair.GoodwillReadyTick <= state.Tick + GoodwillCooldownTicks &&
            pair.LastStandingDelta is >= -MaximumStanding and <= MaximumStanding);
}

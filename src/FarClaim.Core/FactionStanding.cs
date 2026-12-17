using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed partial class Relations
{
    // How the other house regards the Freehold, from -100 to 100. Only pairs with the Freehold use it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Standing { get; set; }
}

public sealed partial class Campaign
{
    public const int MaximumStanding = 100;
    public const int StandingPerDelivery = 4;
    public const int StandingPerTreaty = 15;
    public const int StandingPerWar = -30;
    public const int StandingPerHullDestroyed = -6;
    // At or below this standing a house posts no freight requests for Freehold carriers.
    public const int StandingEmbargo = -50;

    public int StandingWith(Banner banner) =>
        banner == Banner.Freehold ? 0 : FindFreeholdRelation(banner)?.Standing ?? 0;

    private void AdjustStanding(Banner banner, int delta)
    {
        if (banner == Banner.Freehold || delta == 0 || FindFreeholdRelation(banner) is not { } pair) return;
        var before = pair.Standing;
        pair.Standing = Math.Clamp(before + delta, -MaximumStanding, MaximumStanding);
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
            (pair.Standing == 0 || pair.A == Banner.Freehold || pair.B == Banner.Freehold));
}

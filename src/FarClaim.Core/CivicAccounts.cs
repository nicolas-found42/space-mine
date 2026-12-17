using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Research 04 asks that economic costs pay into named civic accounts instead of
// leaving the world. Each sector's civic account is its existing CivilianSpend
// balance; this file names it, routes the former credit sinks (crew wages,
// facility upkeep, probe, research and officer fees) into it, and keeps
// cumulative totals of what came in and what it paid for, so the money stays
// in circulation and its path can be read in the station ledger.
public sealed class CivicAccount
{
    public Dictionary<EconomyEntryKind, long> Received { get; set; } = [];
    public Dictionary<EconomyEntryKind, long> Paid { get; set; } = [];
}

public readonly record struct CivicFlowLine(EconomyEntryKind Kind, string Label, long Credits);

public sealed record CivicAccountView(SectorId Sector, string Name, int Balance, long TotalReceived, long TotalPaid,
    IReadOnlyList<CivicFlowLine> Sources, IReadOnlyList<CivicFlowLine> Uses);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int, CivicAccount>? CivicAccounts { get; set; }
}

public sealed partial class Campaign
{
    public static string CivicAccountName(SectorId at) => $"{Catalog.Sector(at).Name} Civic Fund";

    // A fee raised where no port exists has no local civilians to spend it, so it
    // goes to the Freehold home fund that also backs charter dividends.
    public SectorId CivicSectorFor(SectorId at) => Valid(at) && At(at).Port is not null ? at : Catalog.Home;

    public CivicAccountView CivicAccountOf(SectorId at)
    {
        var account = State.CivicAccounts?.GetValueOrDefault(at.Value);
        static List<CivicFlowLine> Lines(Dictionary<EconomyEntryKind, long>? flows) =>
            flows is null ? [] : flows.Where(pair => pair.Value > 0)
                .OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key)
                .Select(pair => new CivicFlowLine(pair.Key, CivicFlowLabel(pair.Key), pair.Value)).ToList();
        var sources = Lines(account?.Received);
        var uses = Lines(account?.Paid);
        return new(at, CivicAccountName(at), At(at).CivilianSpend, sources.Sum(line => line.Credits),
            uses.Sum(line => line.Credits), sources, uses);
    }

    public static string CivicFlowLabel(EconomyEntryKind kind) => kind switch
    {
        EconomyEntryKind.CrewPay => "Crew wages",
        EconomyEntryKind.StationUpkeep => "Facility upkeep",
        EconomyEntryKind.Services => "Probe, research and officer fees",
        EconomyEntryKind.CivilianDemand => "Civilian purchases",
        EconomyEntryKind.CharterReward => "Charter dividends",
        _ => kind.ToString()
    };

    // Pays a cost into the civic account of the sector where it was raised. Falls
    // back to a declared sink only if the account is at its arithmetic limit, so
    // the conservation audit still balances.
    private void PayCivic(EconomyEntryKind kind, SectorId at, Banner actor, EconomyAccount from, int credits,
        ShipId? ship = null)
    {
        if (credits <= 0) return;
        var fund = CivicSectorFor(at);
        var sector = At(fund);
        if ((long)sector.CivilianSpend + credits > int.MaxValue)
        {
            RecordEconomy(kind, at, actor, from, EconomyAccount.Consumed, credits, ship: ship);
            return;
        }
        sector.CivilianSpend += credits;
        RecordEconomy(kind, fund, actor, from, EconomyAccount.Civilian, credits, ship: ship);
    }

    // Called by RecordEconomy for every credit movement that touches a civic account.
    private void TallyCivic(EconomyEntryKind kind, SectorId at, EconomyAccount from, EconomyAccount to, int credits)
    {
        if (credits <= 0 || from == to || from != EconomyAccount.Civilian && to != EconomyAccount.Civilian || !Valid(at)) return;
        var accounts = State.CivicAccounts ??= [];
        if (!accounts.TryGetValue(at.Value, out var account)) accounts[at.Value] = account = new();
        var flows = to == EconomyAccount.Civilian ? account.Received : account.Paid;
        flows[kind] = flows.GetValueOrDefault(kind) + credits;
    }

    internal static bool ValidCivicAccounts(CampaignState state) =>
        state.CivicAccounts is not { } accounts ||
        accounts.Count <= Catalog.SectorCount && accounts.All(pair => pair.Key >= 0 && pair.Key < Catalog.SectorCount &&
            pair.Value is { Received: { Count: <= 64 } received, Paid: { Count: <= 64 } paid } &&
            received.All(flow => Enum.IsDefined(flow.Key) && flow.Value >= 0) &&
            paid.All(flow => Enum.IsDefined(flow.Key) && flow.Value >= 0));
}

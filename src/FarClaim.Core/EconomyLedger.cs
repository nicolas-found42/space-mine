using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed record CancelLimitOrder(int Id) : Command;

public enum EconomyEntryKind
{
    SpotTrade, DepotTransfer, FeedstockConsumed, ProductMade, CivilianDemand, StationUpkeep,
    CrewPay, StationConstruction, YardFunding, Refit, CrewRecruitment, VesselRepair,
    FreightReservation, FreightPickup, FreightDelivery, FreightRelease, FeederTransfer, WreckRecovery
}

// From/To describe the direction of positive amounts. Freight reservation and
// release carry the contract ID so its separate escrow movements reconcile.
public enum EconomyAccount { Faction, Exchange, Depot, Vessel, Civilian, Escrow, Industry, Consumed, YardReserve, Debris }

public sealed record EconomyEntry(long Tick, EconomyEntryKind Kind, SectorId Sector, Banner Actor,
    EconomyAccount From, EconomyAccount To, int Credits, Material? Material = null, int Units = 0,
    ShipId? Ship = null, FreightId? Freight = null);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<EconomyEntry>? EconomyLedger { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long EconomyCreditsConsumed { get; set; }
}

public sealed partial class Campaign
{
    public const int EconomyLedgerCapacity = 1024;

    public IEnumerable<EconomyEntry> RecentEconomyEntries(SectorId at) =>
        State.EconomyLedger?.Where(entry => entry.Sector == at).Reverse() ?? [];

    private void RecordEconomy(EconomyEntryKind kind, SectorId at, Banner actor, EconomyAccount from,
        EconomyAccount to, int credits = 0, Material? material = null, int units = 0,
        ShipId? ship = null, FreightId? freight = null)
    {
        if (credits == 0 && units == 0) return;
        if (credits < 0)
        {
            (from, to) = (to, from);
            credits = -credits;
        }
        if (to == EconomyAccount.Consumed) State.EconomyCreditsConsumed += credits;
        var ledger = State.EconomyLedger ??= [];
        if (ledger.Count == EconomyLedgerCapacity) ledger.RemoveAt(0);
        ledger.Add(new(State.Tick, kind, at, actor, from, to, credits, material, units, ship, freight));
    }

    internal static bool IsValidEconomyLedger(CampaignState state)
    {
        foreach (var sector in state.Sectors)
        {
            if (sector?.Port is not { } port) continue;
            if (port.Processing is { } processing &&
                (processing.SupplyPriority is { } priority && !Enum.IsDefined(priority) ||
                 processing.UpkeepSeconds is < 0 or >= UpkeepIntervalSeconds ||
                 !float.IsFinite(processing.RelayStressDrain) || processing.RelayStressDrain is < 0f or >= 1f))
                return false;
            if (port.Build is { } build && (!build.StagedInputs.Covers(default) || !build.Materials.Covers(build.StagedInputs)
                || build.Phase != YardPhase.AwaitingFunding && build.StagedInputs != default))
                return false;
        }
        foreach (var ship in state.Ships)
            if (ship?.ConstructionBill is { } bill &&
                (!bill.Covers(default) || Catalog.Materials.Any(material => bill[material] > 64)))
                return false;
        if (state.EconomyCreditsConsumed < 0) return false;
        if (state.EconomyLedger is not { } entries) return state.EconomyCreditsConsumed == 0;
        if (entries.Count > EconomyLedgerCapacity) return false;
        long previous = 0;
        long recentCreditSinks = 0;
        foreach (var entry in entries)
        {
            if (entry is null || entry.Tick < previous || entry.Tick > state.Tick || !Valid(entry.Sector) ||
                !Enum.IsDefined(entry.Kind) || !Enum.IsDefined(entry.Actor) ||
                !Enum.IsDefined(entry.From) || !Enum.IsDefined(entry.To) ||
                entry.Credits < 0 || entry.Units < 0 || entry.Credits == 0 && entry.Units == 0 ||
                (entry.Units > 0) != entry.Material.HasValue ||
                entry.Material is { } material && !Enum.IsDefined(material) ||
                entry.Freight is { } freight && (freight.Value <= 0 || freight.Value > state.LatestFreightId))
                return false;
            if (entry.To == EconomyAccount.Consumed) recentCreditSinks += entry.Credits;
            previous = entry.Tick;
        }
        return state.EconomyCreditsConsumed >= recentCreditSinks;
    }
}

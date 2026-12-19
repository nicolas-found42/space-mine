using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed record CancelLimitOrder(int Id) : Command;

public enum EconomyEntryKind
{
    SpotTrade, DepotTransfer, FeedstockConsumed, ProductMade, CivilianDemand, StationUpkeep,
    CrewPay, StationConstruction, YardFunding, Refit, CrewRecruitment, VesselRepair,
    FreightReservation, FreightPickup, FreightDelivery, FreightRelease, FeederTransfer, WreckRecovery,
    Combat, Construction, CharterReward, Destruction, Salvage, FactionActivity, Extraction, Services, SeamRenewal,
    FleetStores
}

// From/To describe the direction of positive amounts. Freight reservation and
// release carry the contract ID so its separate escrow movements reconcile.
// Natural is the outside world: extraction, salvage and anomaly recovery draw
// from it, and nothing in the internal accounts mints credits or goods without
// a matching ledger entry. Belt is the asteroid stock a renewed seam adds to a sector.
public enum EconomyAccount { Faction, Exchange, Depot, Vessel, Civilian, Escrow, Industry, Consumed, YardReserve, Debris, Natural, Belt }

public sealed record EconomyEntry(long Tick, EconomyEntryKind Kind, SectorId Sector, Banner Actor,
    EconomyAccount From, EconomyAccount To, int Credits, Material? Material = null, int Units = 0,
    ShipId? Ship = null, FreightId? Freight = null);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<EconomyEntry>? EconomyLedger { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long EconomyCreditsConsumed { get; set; }

    // Cumulative credits introduced from outside the internal accounts (Natural -> Faction/Exchange).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long EconomyCreditsSourced { get; set; }

    // Circulating credits at campaign creation. Old saves capture a baseline on their first audit.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? EconomyOriginCredits { get; set; }
}

public sealed record EconomyAudit(long Tick, long WorldCredits, long CreditsConsumed, long CreditsSourced,
    long OriginCredits, long ExpectedCredits, bool CreditsConserved, bool LedgerValid, int LedgerEntries,
    IReadOnlyDictionary<EconomyEntryKind, int> RecentKinds, IReadOnlyDictionary<Material, int> MaterialHoldings,
    string? Failure = null);

public sealed partial class Campaign
{
    public const int EconomyLedgerCapacity = 1024;

    public IEnumerable<EconomyEntry> RecentEconomyEntries(SectorId at) =>
        State.EconomyLedger?.Where(entry => entry.Sector == at).Reverse() ?? [];

    // Every place internal credits can sit. Used by the conservation audit and
    // by the scenario fixtures that check whole-world accounting. Held escrow
    // fields are listed explicitly because each deducts from a faction treasury
    // before its record settles into another holder.
    public long WorldCredits()
    {
        long held = 0;
        held += State.Strategic?.FoundingProjects.Sum(project => (long)project.HeldCredits) ?? 0;
        held += State.Strategic?.PassageBonds.Values.Sum(bond => (long)bond.HeldCredits) ?? 0;
        held += State.Opportunities?.Sum(item => (long)item.HeldCredits) ?? 0;
        held += State.P2Obligations?.Sum(item => (long)item.HeldCredits) ?? 0;
        held += State.P2Templates?.Sum(item => (long)item.HeldCredits) ?? 0;
        held += State.P2Procurements?.Sum(item => (long)item.HeldCredits) ?? 0;
        held += State.P2RepeatTranches?.Sum(item => (long)item.HeldCredits) ?? 0;
        held += State.ForeignCommissions?.Sum(item => (long)item.HeldCredits) ?? 0;
        held += State.RivalSiteClaims?.Sum(item => (long)item.HeldCredits) ?? 0;
        if (State.PhaseFive is { } five)
        {
            held += five.DrydockJobs?.Sum(job => (long)job.EscrowCredits) ?? 0;
            // A Freehold-contractor reconstruction holds its unspent schedule
            // inside the state; other contractors receive the transfer in their
            // faction treasury, which is already counted below.
            held += five.Reconstructions?.Sum(schedule => schedule.Contractor == Banner.Freehold ?
                (long)schedule.FundedCredits : 0) ?? 0;
            held += five.VictoryProjects?.Sum(project => (long)project.FundedCredits) ?? 0;
        }
        return held +
            State.Factions.Sum(faction => (long)faction.Credits) +
            State.Sectors.Sum(sector => (long)sector.CivilianSpend + (sector.Port?.Funds ?? 0)) +
            State.Ships.Sum(ship => ship.Freight is { } contract ? (long)contract.Terms.Payout + contract.Terms.Collateral +
                (contract.Phase == FreightPhase.AwaitingPickup ? contract.Terms.Purchase : 0) : 0);
    }

    // Physical commodity holdings in player, faction and civilian hands. Rocks and
    // the outside world remain natural stock rather than tracked holdings.
    public IReadOnlyDictionary<Material, int> MaterialHoldings()
    {
        var totals = new Dictionary<Material, int>();
        void Add(Material material, int units)
        {
            if (units == 0) return;
            totals[material] = totals.GetValueOrDefault(material) + units;
        }
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is { } port)
            {
                foreach (var material in Catalog.Materials)
                {
                    Add(material, port.Stock[material]);
                    Add(material, port.MarketStock[material]);
                    if (port.Build is { } project)
                    {
                        Add(material, project.Materials[material]);
                        Add(material, project.StagedInputs[material]);
                    }
                }
            }
            foreach (var item in sector.Flotsam) Add(item.Material, item.Units);
            if (sector.Deposit is { } tap) Add(tap.Feed, tap.Stored);
        }
        foreach (var ship in State.Ships)
            if (ship.Alive)
                foreach (var material in Catalog.Materials)
                {
                    Add(material, ship.Cargo[material]);
                    Add(material, ship.Packed[material]);
                }
        return totals;
    }

    public EconomyAudit AuditEconomy()
    {
        TrimEconomyLedger();
        var world = WorldCredits();
        if (State.EconomyOriginCredits is null)
            State.EconomyOriginCredits = world + State.EconomyCreditsConsumed - State.EconomyCreditsSourced;
        var origin = State.EconomyOriginCredits.Value;
        var expected = origin + State.EconomyCreditsSourced - State.EconomyCreditsConsumed;
        var entries = State.EconomyLedger ?? [];
        var kinds = new Dictionary<EconomyEntryKind, int>();
        foreach (var entry in entries)
            if (entry is not null) kinds[entry.Kind] = kinds.GetValueOrDefault(entry.Kind) + 1;
        var valid = IsValidEconomyLedger(State);
        var failure = !valid ? "The economy ledger failed its shape and account validation." :
            expected != world ? $"Credit conservation drift: {world:N0} circulating, expected {expected:N0}." : null;
        return new EconomyAudit(State.Tick, world, State.EconomyCreditsConsumed, State.EconomyCreditsSourced, origin,
            expected, expected == world, valid, entries.Count, kinds, MaterialHoldings(), failure);
    }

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
        if (from == EconomyAccount.Natural) State.EconomyCreditsSourced += credits;
        TallyCivic(kind, at, from, to, credits);
        var ledger = State.EconomyLedger ??= [];
        ledger.Add(new(State.Tick, kind, at, actor, from, to, credits, material, units, ship, freight));
        if (ledger.Count > EconomyLedgerCapacity + 128)
            ledger.RemoveRange(0, ledger.Count - EconomyLedgerCapacity);
    }

    private void TrimEconomyLedger()
    {
        if (State.EconomyLedger is { } ledger && ledger.Count > EconomyLedgerCapacity)
            ledger.RemoveRange(0, ledger.Count - EconomyLedgerCapacity);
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
        if (state.EconomyCreditsConsumed < 0 || state.EconomyCreditsSourced < 0) return false;
        if (state.LaneSlots is { } laneSlots && laneSlots.Any(pair => pair.Value is null || pair.Key < 0 ||
            pair.Key >= Catalog.SectorCount * Catalog.SectorCount || pair.Value.Interval < 0 ||
            pair.Value.Used is < 0 or > Campaign.NarrowLaneSlots)) return false;
        if (state.LaneFreightHistory is { } laneFreight && laneFreight.Any(pair => pair.Value is null ||
            pair.Key < -(Catalog.SectorCount * Catalog.SectorCount) || pair.Key >= Catalog.SectorCount * Catalog.SectorCount ||
            pair.Value.Count > Campaign.LaneFlowBucketCount ||
            pair.Value.Any(sample => sample is null || sample.Bucket < 0 || sample.Tons < 0))) return false;
        if (state.EconomyOriginCredits is <= 0) return false;
        if (state.EconomyLedger is not { } entries) return state.EconomyCreditsConsumed == 0 && state.EconomyCreditsSourced == 0;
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

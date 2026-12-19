using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum OpportunityStatus { Open, Accepted, Filled, Expired, Cancelled, Solved }
public enum BranchPrivilegeStatus { Offered, Active, Suspended, Ended, Declined }

public sealed class SupplyOpportunity
{
    public int Id { get; set; }
    public string CauseKey { get; set; } = "";
    public int Episode { get; set; }
    public SectorId Sector { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int UnitsReserved { get; set; }
    public int UnitsFilled { get; set; }
    public int RewardPerUnit { get; set; }
    public int HeldCredits { get; set; }
    public int Revision { get; set; }
    public long CreatedTick { get; set; }
    public long DeadlineTick { get; set; }
    public long ClosedTick { get; set; }
    public OpportunityStatus Status { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Solver { get; set; }
    public string Evidence { get; set; } = "SupplyForecast";
    public int Urgency { get; set; }
}

public sealed class BranchPrivilegeRecord
{
    public Branch Branch { get; set; }
    public BranchPrivilegeStatus Status { get; set; }
    public long GrantedTick { get; set; }
    public long ExpiresTick { get; set; }
    public long SuspendedTick { get; set; }
    public long CureUntilTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Blocker { get; set; }
}

public readonly record struct OpportunityQuote(int Id, int Revision, int UnitsAvailable, int RewardPerUnit,
    int TotalReward, int HeldCredits, string Payer, SectorId Beneficiary, long DeadlineTick, int RemainingNeed, string? Blocker);
public readonly record struct BranchPrivilegeOffer(Branch Branch, string Name, string Privilege, string Evidence,
    int Standing, bool Eligible, bool Active, string? Blocker, string Responsibility);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NextOpportunityId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SupplyOpportunity>? Opportunities { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, int>? OpportunityEpisodes { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long LastOpportunityScanTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BranchPrivilegeRecord>? BranchPrivileges { get; set; }
}

public sealed partial class Campaign
{
    public const int OpportunityRewardPerUnit = 18;
    public const long OpportunityDeadlineTicks = 180L * TicksPerSecond;
    public const long OpportunityQuietTicks = 30L * TicksPerSecond;
    public const int MaximumOpportunities = 8;
    public const long PrivilegeCureTicks = 60L * TicksPerSecond;
    public const long PrivilegeTermTicks = 300L * TicksPerSecond;

    public SupplyOpportunity? FindOpportunity(int id) => State.Opportunities?.Find(o => o.Id == id);

    public IReadOnlyList<SupplyOpportunity> OpenOpportunities() =>
        (State.Opportunities ?? []).Where(o => o.Status is OpportunityStatus.Open or OpportunityStatus.Accepted)
            .OrderByDescending(o => o.Urgency).ThenBy(o => o.CreatedTick).ThenBy(o => o.Id).ToList();

    private bool relayNeedCacheActive;
    private readonly long[] relayNeedCachedTick = new long[Catalog.SectorCount];
    private readonly int[] relayNeedCachedValue = new int[Catalog.SectorCount];

    public int CurrentRelayCellNeed(SectorId sector)
    {
        if (!Valid(sector)) return 0;
        if (relayNeedCacheActive && relayNeedCachedTick[sector.Value] == State.Tick)
            return relayNeedCachedValue[sector.Value];
        var result = ComputeCurrentRelayCellNeed(sector);
        if (relayNeedCacheActive)
        {
            relayNeedCachedTick[sector.Value] = State.Tick;
            relayNeedCachedValue[sector.Value] = result;
        }
        return result;
    }

    private int ComputeCurrentRelayCellNeed(SectorId sector)
    {
        if (At(sector).Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Relay)) return 0;
        var forecast = ForecastSupply(sector, Material.Cells, StockPool.Depot);
        var present = port.Stock.Cells + Inventory(sector, Material.Cells).Inbound;
        var need = Math.Max(forecast.Shortfall, port.SupplySeconds <= 6 ? Math.Max(0, 12 - present) : 0);
        return Math.Max(0, need);
    }

    public OpportunityQuote QuoteOpportunityResponse(int id) => QuoteOpportunityResponse(id, int.MaxValue);

    public OpportunityQuote QuoteOpportunityResponse(int id, int maxUnits)
    {
        if (FindOpportunity(id) is not { } item)
            return new(id, 0, 0, 0, 0, 0, "Freehold treasury", default, 0, 0, "Select an active supply opportunity.");
        var need = CurrentRelayCellNeed(item.Sector);
        var unreserved = Math.Max(0, item.Units - item.UnitsReserved - item.UnitsFilled);
        var available = Math.Min(unreserved, Math.Clamp(maxUnits, 0, need));
        var blocker = item.Status switch
        {
            OpportunityStatus.Open or OpportunityStatus.Accepted => null,
            _ => $"This opportunity is {item.Status.ToString().ToLowerInvariant()}."
        };
        if (blocker is null && State.Tick >= item.DeadlineTick) blocker = "The opportunity deadline has passed.";
        if (blocker is null && unreserved == 0) blocker = "The shortfall is already fully reserved.";
        if (blocker is null && need == 0)
            blocker = "The shortfall was already resolved.";
        if (blocker is null && maxUnits <= 0) blocker = "Choose at least one tonne.";
        if (blocker is null && AvailableCapacity(item.Sector, false) < Math.Min(available, 6))
            blocker = "Receiving depot capacity is full.";
        var total = available * item.RewardPerUnit;
        if (blocker is null && Credits < total) blocker = $"Sponsor needs {total:N0} cr for this lot.";
        return new(item.Id, item.Revision, available, item.RewardPerUnit, total, item.HeldCredits,
            "Freehold treasury", item.Sector, item.DeadlineTick, need, blocker);
    }

    private ActionResult AcceptOpportunityResponse(AcceptOpportunity cmd)
    {
        if (FindOpportunity(cmd.Id) is not { } item) return ActionResult.Reject("Select an active supply opportunity.");
        if (cmd.Revision != item.Revision)
            return ActionResult.Reject("The opportunity terms changed. Review the revised quote.");
        var quote = QuoteOpportunityResponse(cmd.Id, cmd.Units);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (cmd.Units <= 0 || cmd.Units > quote.UnitsAvailable)
            return ActionResult.Reject($"Choose 1 to {quote.UnitsAvailable} unreserved tonnes.");
        var hold = quote.TotalReward;
        Of(Banner.Freehold).Credits -= hold;
        item.HeldCredits = checked(item.HeldCredits + hold);
        item.UnitsReserved = checked(item.UnitsReserved + cmd.Units);
        item.Status = OpportunityStatus.Accepted;
        item.Revision++;
        RecordEconomy(EconomyEntryKind.FreightReservation, item.Sector, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Escrow, hold);
        return ActionResult.Accept($"Accepted opportunity {item.Id}: {cmd.Units} t {item.Material} reserved, " +
            $"{hold:N0} cr held by Freehold treasury for delivery to {Catalog.Sector(item.Sector).Name}.");
    }

    private ActionResult CancelOpportunityResponse(CancelOpportunity cmd)
    {
        if (FindOpportunity(cmd.Id) is not { } item) return ActionResult.Reject("Select an active supply opportunity.");
        if (item.Status is not (OpportunityStatus.Open or OpportunityStatus.Accepted))
            return ActionResult.Reject("That opportunity is already closed.");
        ReleaseOpportunityHold(item, "Cancelled");
        item.Status = OpportunityStatus.Cancelled;
        item.ClosedTick = State.Tick;
        item.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"opportunity:{item.Id}", $"opportunity:{item.Id}:cancelled:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: item.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: item.UnitsReserved, cost: item.HeldCredits, detail: "opportunity=cancelled");
        return ActionResult.Accept($"Opportunity {item.Id} cancelled; held sponsor funds released once.");
    }

    private void ReleaseOpportunityHold(SupplyOpportunity item, string reason)
    {
        if (item.HeldCredits <= 0) return;
        var refund = item.HeldCredits;
        item.HeldCredits = 0;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + refund);
        RecordEconomy(EconomyEntryKind.FreightRelease, item.Sector, Banner.Freehold, EconomyAccount.Escrow,
            EconomyAccount.Faction, refund);
    }

    private void ConsumeOpportunityFact(SettlementFact fact)
    {
        if (fact.Kind is not SettlementFactKind.FreightDelivered ||
            State.Opportunities is not { Count: > 0 } list || fact.Destination is not { } destination ||
            fact.Material is not { } material || fact.Quantity <= 0) return;
        var remaining = fact.Quantity;
        foreach (var item in list)
        {
            if (remaining <= 0) break;
            if (item.Sector != destination || item.Material != material ||
                item.Status is not (OpportunityStatus.Open or OpportunityStatus.Accepted)) continue;
            if (State.Tick >= item.DeadlineTick && item.Status == OpportunityStatus.Open) continue;
            if (item.Status == OpportunityStatus.Open)
            {
                // An unaccepted opportunity closes without payment when any party resolves it.
                item.Status = OpportunityStatus.Solved;
                item.Solver = fact.Beneficiary.ToString();
                item.ClosedTick = State.Tick;
                item.Revision++;
                EmitFact(SettlementFactKind.AgreementChanged, $"opportunity:{item.Id}", $"opportunity:{item.Id}:solved:{fact.Id}",
                    actor: fact.Beneficiary.ToString(), receiver: item.Sector.Value.ToString(), beneficiary: fact.Beneficiary,
                    quantity: Math.Min(remaining, item.Units), detail: "opportunity=solved_by_other");
                remaining -= Math.Min(remaining, item.Units);
                continue;
            }
            var take = Math.Min(remaining, Math.Min(item.UnitsReserved, item.Units - item.UnitsFilled));
            if (take <= 0) continue;
            remaining -= take;
            var pay = Math.Min(item.HeldCredits, take * item.RewardPerUnit);
            item.UnitsReserved -= take;
            item.UnitsFilled += take;
            item.HeldCredits -= pay;
            Of(fact.Beneficiary).Credits = checked(Of(fact.Beneficiary).Credits + pay);
            RecordEconomy(EconomyEntryKind.Services, item.Sector, fact.Beneficiary, EconomyAccount.Escrow,
                EconomyAccount.Faction, pay);
            item.Revision++;
            if (item.UnitsFilled >= item.Units)
            {
                item.Status = OpportunityStatus.Filled;
                item.Solver = fact.Beneficiary.ToString();
                item.ClosedTick = State.Tick;
                ReleaseOpportunityHold(item, "Filled");
                EmitFact(SettlementFactKind.AgreementChanged, $"opportunity:{item.Id}", $"opportunity:{item.Id}:filled:{fact.Id}",
                    actor: fact.Beneficiary.ToString(), receiver: item.Sector.Value.ToString(), beneficiary: fact.Beneficiary,
                    quantity: item.UnitsFilled, cost: pay, detail: "opportunity=filled");
            }
        }
    }

    private const int OpportunityHistoryLimit = 64;

    // Both a relay scan and a repeat agreement may append several times
    // between saves. Reclaim closed history only, before booking any money.
    private bool ReserveOpportunitySlot()
    {
        if (State.NextOpportunityId == int.MaxValue) return false;
        var list = State.Opportunities;
        if (list == null || list.Count < OpportunityHistoryLimit) return true;
        var index = list.FindIndex(o => o.Status is not (OpportunityStatus.Open or OpportunityStatus.Accepted));
        if (index < 0) return false;
        list.RemoveAt(index);
        return true;
    }

    internal void StepOpportunities()
    {
        if (State.Tick < State.LastOpportunityScanTick + 5 * TicksPerSecond) return;
        State.LastOpportunityScanTick = State.Tick;
        var list = State.Opportunities ??= [];
        foreach (var item in list)
        {
            if (item.Status is not (OpportunityStatus.Open or OpportunityStatus.Accepted)) continue;
            if (State.Tick >= item.DeadlineTick)
            {
                ReleaseOpportunityHold(item, "Expired");
                item.Status = OpportunityStatus.Expired;
                item.ClosedTick = State.Tick;
                item.Revision++;
                EmitFact(SettlementFactKind.AgreementChanged, $"opportunity:{item.Id}", $"opportunity:{item.Id}:expired:{State.Tick}",
                    actor: Banner.Freehold.ToString(), receiver: item.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                    quantity: item.UnitsReserved,
                    detail: $"opportunity=expired;phase={(item.UnitsReserved > 0 ? "loaded_guarantee" : "open")}");
                continue;
            }
            if (item.Status == OpportunityStatus.Open && CurrentRelayCellNeed(item.Sector) <= 0)
            {
                item.Status = OpportunityStatus.Solved;
                item.Solver = "Recovered";
                item.ClosedTick = State.Tick;
                item.Revision++;
                continue;
            }
        }
        var activeCount = 0;
        var activeCauses = new HashSet<string>(StringComparer.Ordinal);
        for (var li = 0; li < list.Count; li++)
        {
            var entry = list[li];
            if (entry.Status is not (OpportunityStatus.Open or OpportunityStatus.Accepted)) continue;
            activeCount++;
            activeCauses.Add(entry.CauseKey);
        }
        if (activeCount >= MaximumOpportunities) return;
        var episodes = State.OpportunityEpisodes ??= [];
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is null) continue;
            var need = CurrentRelayCellNeed(sector.Id);
            if (need < 5) continue;
            var key = $"relay-cells:{sector.Id.Value}";
            if (activeCauses.Contains(key)) continue;
            if (list.Any(o => o.CauseKey == key && o.Status is OpportunityStatus.Filled or OpportunityStatus.Solved &&
                State.Tick - o.ClosedTick < OpportunityQuietTicks)) continue;
            if (activeCount >= MaximumOpportunities || !ReserveOpportunitySlot()) break;
            var units = Math.Min(12, need);
            var episode = episodes.GetValueOrDefault(key) + 1;
            episodes[key] = episode;
            var item = new SupplyOpportunity
            {
                Id = ++State.NextOpportunityId, CauseKey = key, Episode = episode, Sector = sector.Id,
                Material = Material.Cells, Units = units, RewardPerUnit = OpportunityRewardPerUnit + Math.Min(6, need / 3),
                Revision = 1, CreatedTick = State.Tick, DeadlineTick = State.Tick + OpportunityDeadlineTicks,
                Status = OpportunityStatus.Open, Evidence = "relay stocks below reserve and SupplyForecast shortfall",
                Urgency = need * 10
            };
            list.Add(item);
            activeCount++;
            EmitFact(SettlementFactKind.AccessChanged, $"opportunity:{item.Id}", $"opportunity:{item.Id}:opened:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: sector.Id.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: units, detail: $"cause={key};episode={episode};urgency={item.Urgency}");
            Report($"Supply opportunity {item.Id}: {units} t Cells needed at {Catalog.Sector(sector.Id).Name} " +
                $"({item.RewardPerUnit} cr/t, {OpportunityDeadlineTicks / TicksPerSecond}s window).", NoticeKind.Alert);
        }
    }

    public BranchPrivilegeOffer QuoteBranchPrivilege(Branch branch)
    {
        var (name, privilege, responsibility) = branch switch
        {
            Branch.Prospect => ("Prospecting lead", "Paid surveys and exclusive lead first refusal", "Deliver a timely verified report."),
            Branch.Transit => ("Transit priority", "Premium regional postings and +2 cr/t freight preference", "Honor frequency and loss terms."),
            Branch.Industry => ("Industrial license", "Priority reconstruction and manufacturing work", "Reserve materials and meet completion deadlines."),
            Branch.Security => ("Security charter", "Convoy protection and joint patrol work", "Escort the ward through exposure and defend the client."),
            Branch.Diplomacy => ("Diplomatic mandatary", "Mediation, market access and arbitration", "Honor terms and disclose conflicting agreements."),
            _ => ("Passage guidance", "Onboarding guidance only", "Complete the opening charters.")
        };
        var summary = CompanySummary(branch);
        var standing = branch == Branch.Transit ? StandingWith(Banner.Meridian) :
            branch == Branch.Prospect ? StandingWith(Banner.Vesper) :
            branch == Branch.Security ? StandingWith(Banner.Cinder) :
            branch == Branch.Industry ? StandingWith(Banner.Meridian) : StandingWith(Banner.Vesper);
        var record = State.BranchPrivileges?.Find(p => p.Branch == branch);
        var active = record is { Status: BranchPrivilegeStatus.Active } && State.Tick < record.ExpiresTick;
        string? blocker = null;
        if (branch == Branch.Passage) blocker = "Passage is guidance, not a privileged branch.";
        else if (summary.VerifiedServices < 1) blocker = $"No verified {branch} service is recorded yet.";
        else if (Between(Banner.Freehold, branch == Branch.Transit ? Banner.Meridian : Banner.Vesper) == Relation.War &&
            branch is Branch.Transit or Branch.Diplomacy or Branch.Prospect)
            blocker = "Sponsor relations are at war.";
        else if (standing <= StandingEmbargo) blocker = "Standing is under embargo; recover standing first.";
        if (active) blocker ??= "Privilege is already active; obligations continue to be checked.";
        var overdue = (State.Opportunities ?? []).Any(o => o.Status == OpportunityStatus.Accepted && State.Tick > o.DeadlineTick);
        if (blocker is null && overdue) blocker = "An accepted obligation is overdue; cure it before accepting another privilege.";
        return new(branch, name, privilege, summary.LastExample ?? $"{summary.VerifiedServices} verified services", standing,
            blocker is null || active, active, blocker, responsibility);
    }

    private ActionResult ClaimBranchPrivilege(Branch branch)
    {
        var offer = QuoteBranchPrivilege(branch);
        if (!offer.Eligible || offer.Active) return ActionResult.Reject(offer.Blocker ?? "Privilege is already active.");
        var list = State.BranchPrivileges ??= [];
        var record = list.Find(p => p.Branch == branch);
        if (record is null) { record = new BranchPrivilegeRecord { Branch = branch }; list.Add(record); }
        record.Status = BranchPrivilegeStatus.Active;
        record.GrantedTick = State.Tick;
        record.ExpiresTick = State.Tick + PrivilegeTermTicks;
        record.SuspendedTick = 0;
        record.CureUntilTick = 0;
        record.Blocker = null;
        EmitFact(SettlementFactKind.AgreementChanged, $"privilege:{branch}", $"privilege:{branch}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: branch.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"branch={branch};{offer.Privilege}");
        return ActionResult.Accept($"{offer.Name} accepted: {offer.Privilege}. Responsibility: {offer.Responsibility}");
    }

    private ActionResult DeclineBranchPrivilege(Branch branch)
    {
        var list = State.BranchPrivileges ??= [];
        var record = list.Find(p => p.Branch == branch);
        if (record is null) { record = new BranchPrivilegeRecord { Branch = branch }; list.Add(record); }
        if (record.Status == BranchPrivilegeStatus.Active && State.Tick < record.ExpiresTick)
            return ActionResult.Reject("Only an offer or suspended privilege can be declined.");
        record.Status = BranchPrivilegeStatus.Declined;
        record.Blocker = "Declined; earned awards and company record remain intact.";
        return ActionResult.Accept($"Declined {branch} privilege offer; earned awards and company reputation remain intact.");
    }

    public bool HasActivePrivilege(Branch branch)
    {
        if (State.BranchPrivileges is not { } list) return false;
        var record = list.Find(p => p.Branch == branch);
        return record is { Status: BranchPrivilegeStatus.Active } && State.Tick < record.ExpiresTick;
    }

    internal void StepBranchPrivileges()
    {
        if (State.BranchPrivileges is not { Count: > 0 } list) return;
        var overdue = (State.Opportunities ?? []).Any(o => o.Status == OpportunityStatus.Accepted &&
            (State.Tick > o.DeadlineTick || o.HeldCredits > 0 && State.Tick > o.CreatedTick + OpportunityDeadlineTicks));
        foreach (var record in list)
        {
            if (record.Status == BranchPrivilegeStatus.Active)
            {
                if (overdue)
                {
                    record.Status = BranchPrivilegeStatus.Suspended;
                    record.SuspendedTick = State.Tick;
                    record.CureUntilTick = State.Tick + PrivilegeCureTicks;
                    record.Blocker = "Obligation missed; cure within the grace period or exit in order.";
                    EmitFact(SettlementFactKind.AgreementChanged, $"privilege:{record.Branch}",
                        $"privilege:{record.Branch}:suspended:{State.Tick}", actor: Banner.Freehold.ToString(),
                        receiver: record.Branch.ToString(), detail: "privilege=suspended");
                }
                else if (State.Tick >= record.ExpiresTick)
                {
                    record.Status = BranchPrivilegeStatus.Ended;
                    record.Blocker = "Term ended; earned awards remain.";
                }
            }
            else if (record.Status == BranchPrivilegeStatus.Suspended)
            {
                if (!overdue)
                {
                    record.Status = BranchPrivilegeStatus.Active;
                    record.ExpiresTick = Math.Max(record.ExpiresTick, State.Tick + PrivilegeTermTicks / 2);
                    record.Blocker = null;
                }
                else if (State.Tick >= record.CureUntilTick)
                {
                    record.Status = BranchPrivilegeStatus.Ended;
                    record.Blocker = "Cure period ended; privilege closed in order without confiscating awards.";
                }
            }
        }
    }

    internal static bool ValidOpportunitySystems(CampaignState state)
    {
        if (state.NextOpportunityId < 0) return false;
        if (state.LastOpportunityScanTick < 0 || state.LastOpportunityScanTick > state.Tick) return false;
        var ids = new HashSet<int>();
        if (state.Opportunities is { } list)
        {
            if (list.Count > OpportunityHistoryLimit) return false;
            foreach (var item in list)
                if (item is null || item.Id <= 0 || item.Id > state.NextOpportunityId || !ids.Add(item.Id) ||
                    !Valid(item.Sector) || !Enum.IsDefined(item.Material) || !Enum.IsDefined(item.Status) ||
                    item.Units is < 1 or > 100 || item.UnitsReserved is < 0 || item.UnitsFilled is < 0 ||
                    item.UnitsReserved + item.UnitsFilled > item.Units || item.RewardPerUnit < 1 ||
                    item.RewardPerUnit > (item.CauseKey.StartsWith("agreement:", StringComparison.Ordinal) ? 250 : 100) ||
                    item.HeldCredits < 0 || item.Revision < 1 || item.CreatedTick < 0 || item.CreatedTick > state.Tick ||
                    item.DeadlineTick < item.CreatedTick || item.ClosedTick < 0 || item.ClosedTick > state.Tick ||
                    item.Episode < 1 || item.Urgency < 0 || item.CauseKey.Length > 80 || item.Evidence.Length > 120)
                    return false;
        }
        if (state.OpportunityEpisodes is { } episodes &&
            (episodes.Count > 64 || episodes.Any(p => p.Key.Length > 80 || p.Value < 0))) return false;
        if (state.BranchPrivileges is { } privileges)
        {
            if (privileges.Count > 16 || privileges.Any(p => p is null || !Enum.IsDefined(p.Branch) ||
                !Enum.IsDefined(p.Status) || p.GrantedTick < 0 || p.GrantedTick > state.Tick ||
                p.SuspendedTick < 0 || p.SuspendedTick > state.Tick || p.CureUntilTick < 0 ||
                p.CureUntilTick > state.Tick + PrivilegeCureTicks || p.Blocker is { Length: > 120 } ||
                privileges.Count(x => x.Branch == p.Branch) > 1)) return false;
        }
        return true;
    }
}

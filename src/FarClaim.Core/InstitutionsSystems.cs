using System.Linq;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed class SettlementRecord
{
    public SectorId Sector { get; set; }
    public int Population { get; set; }
    public int Jobs { get; set; }
    public int Employed { get; set; }
    public int SkilledLabor { get; set; }
    // Ordinary employment can also raise SkilledLabor. Preserve evidence of an explicit training contract.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool WorkerTrainingFunded { get; set; }
    public int Prosperity { get; set; }
    public int Security { get; set; }
    public int EssentialCover { get; set; }
    public int WagesPaid { get; set; }
    public long LastTick { get; set; }
    public List<string> RecentCauses { get; set; } = [];
}

public sealed class DependenceRecord
{
    public Banner Buyer { get; set; }
    public Banner Seller { get; set; }
    public Material Material { get; set; }
    public int Shipments { get; set; }
    public int Tons { get; set; }
    public long LastTick { get; set; }
}

public enum TreatyKind { TradeQuota, Access, Embargo, JointProject }
public sealed class TreatyRecord
{
    public int Id { get; set; }
    public Banner Counterparty { get; set; }
    public TreatyKind Kind { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Material { get; set; }
    public int Quota { get; set; }
    public int Delivered { get; set; }
    public int Fee { get; set; }
    public long StartTick { get; set; }
    public long EndTick { get; set; }
    public bool Active { get; set; }
    public bool Breached { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Banner? Witness { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; set; }
}

public sealed class ForeignCommission
{
    public int Id { get; set; }
    public Banner Buyer { get; set; }
    public Hull Hull { get; set; }
    public SectorId Yard { get; set; }
    public int HeldCredits { get; set; }
    public long OrderedTick { get; set; }
    public long ReadyTick { get; set; }
    public bool Delivered { get; set; }
    public bool Cancelled { get; set; }
    public ShipId? DeliveredShip { get; set; }
}

public enum DelegationScope { Orders, Hiring, Purchases, Escorts }
public sealed class DelegationPolicy
{
    public DelegationScope Scope { get; set; }
    public int SpendingCap { get; set; }
    public int ProtectedReserve { get; set; }
    public bool AllowDanger { get; set; }
    public bool RequireExclusiveApproval { get; set; } = true;
}

public enum AmbitionKind { ProfitableGate, RestoredRegion, AdvancedResearch, SecureTransport, DiversifiedSettlement }

public sealed class AmbitionRecord
{
    public AmbitionKind Kind { get; set; }
    public long SelectedTick { get; set; }
    public int Progress { get; set; }
    public int Required { get; set; }
    public bool Complete { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Sponsor { get; set; }
}

public readonly record struct SettlementSummary(SectorId Sector, int Population, int Jobs, int Employed, int Skilled,
    int Prosperity, int Security, int EssentialCover, int Wages, string ShortageCause);
public readonly record struct DependenceSummary(Banner Buyer, Banner Seller, Material Material, int Shipments, int Tons,
    int LeveragePercent, int ConfidencePercent, string Action);
public readonly record struct TreatyQuote(int Fee, int DurationSeconds, string? Blocker);
public readonly record struct CommissionQuote(int Payment, int LeadSeconds, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<SettlementRecord>? Settlements { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long LastSettlementTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<DependenceRecord>? Dependence { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextTreatyId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<TreatyRecord>? Treaties { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextCommissionId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<ForeignCommission>? ForeignCommissions { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<DelegationPolicy>? Delegations { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<AmbitionRecord>? Ambitions { get; set; }
}

public sealed partial class Campaign
{
    public const long SettlementIntervalTicks = 5L * TicksPerSecond;
    public const int TreatyTicks = 180;
    public const int SettlementWagePerWorker = 4;

    public SettlementRecord Settlement(SectorId sector)
    {
        var list = State.Settlements ??= [];
        var found = list.Find(s => s.Sector == sector);
        if (found is not null) return found;
        found = new SettlementRecord { Sector = sector };
        list.Add(found);
        return found;
    }

    public SettlementSummary SettlementOf(SectorId sector)
    {
        var record = Settlement(sector);
        var cause = At(sector).Port is not { Owner: Banner.Freehold } ? "Uninhabited or foreign port" :
            !Supplied(sector) ? "Relay supply interrupted" :
            record.EssentialCover <= 0 ? "Essential supplies missing" :
            record.Employed < record.Jobs ? "Unfilled skilled jobs" : "Stable";
        return new(sector, record.Population, record.Jobs, record.Employed, record.SkilledLabor, record.Prosperity,
            record.Security, record.EssentialCover, record.WagesPaid, cause);
    }

    public ActionResult RecruitSettlementLabor(SectorId sector, int workers)
    {
        if (!Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold } port || !Supplied(sector))
            return ActionResult.Reject("Recruit at a supplied Freehold settlement.");
        if (workers is < 1 or > 20) return ActionResult.Reject("Choose 1–20 workers.");
        var record = Settlement(sector);
        var wage = workers * SettlementWagePerWorker;
        if (record.SkilledLabor < workers)
            return ActionResult.Reject("Not enough trained workers for that recruitment contract.");
        if (port.Funds < wage)
            return ActionResult.Reject($"Employer port needs {wage} cr for wages.");
        port.Funds -= wage;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + wage);
        RecordEconomy(EconomyEntryKind.CrewPay, sector, Banner.Freehold, EconomyAccount.Exchange, EconomyAccount.Faction, wage);
        record.Employed = Math.Min(record.Population, record.Employed + workers);
        record.WagesPaid = Math.Min(int.MaxValue, record.WagesPaid + wage);
        record.Prosperity = Math.Min(100, record.Prosperity + 1);
        record.RecentCauses.Add($"Recruited {workers} workers ({wage} cr wages)");
        if (record.RecentCauses.Count > 8) record.RecentCauses.RemoveAt(0);
        return ActionResult.Accept($"Employed {workers} settlement workers at {Catalog.Sector(sector).Name}; wages {wage} cr funded from port balance.");
    }

    public ActionResult TrainSettlementCrew(SectorId sector)
    {
        if (!Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold } port || !Supplied(sector))
            return ActionResult.Reject("Train at a supplied Freehold settlement.");
        if (Credits < 60) return ActionResult.Reject("Training needs 60 cr.");
        Of(Banner.Freehold).Credits -= 60;
        PayCivic(EconomyEntryKind.Services, sector, Banner.Freehold, EconomyAccount.Faction, 60);
        var record = Settlement(sector);
        record.SkilledLabor = Math.Min(record.Population, record.SkilledLabor + 1);
        record.WorkerTrainingFunded = true;
        record.RecentCauses.Add("Trained one skilled worker (60 cr)");
        if (record.RecentCauses.Count > 8) record.RecentCauses.RemoveAt(0);
        return ActionResult.Accept($"Trained a skilled worker at {Catalog.Sector(sector).Name}.");
    }

    internal void StepSettlements()
    {
        if (State.Tick < State.LastSettlementTick + SettlementIntervalTicks) return;
        State.LastSettlementTick = State.Tick;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold } port) continue;
            var record = Settlement(sector.Id);
            var inhabited = port.Level >= 1 && port.Has(Facility.Relay);
            if (!inhabited) { record.Population = 0; record.Jobs = 0; record.Employed = 0; record.SkilledLabor = 0; continue; }
            var basePop = 20 + port.Level * 16;
            var facilities = (port.Has(Facility.Refinery) ? 8 : 0) + (port.Has(Facility.Shipyard) ? 10 : 0) +
                (port.Has(Facility.Exchange) ? 6 : 0) + (port.Has(Facility.Depot) ? 4 : 0);
            record.Jobs = Math.Max(1, facilities + 4);
            if (record.Population == 0) { record.Population = basePop; record.Population = Math.Min(record.Population, basePop + 20); }
            var supplied = Supplied(sector.Id);
            var hasCells = port.Stock.Cells + port.MarketStock.Cells > 0;
            var hasFood = port.Stock.Ore + port.Stock.Ice + port.MarketStock.Ore + port.MarketStock.Ice > 0;
            record.EssentialCover = supplied && hasCells && hasFood ? Math.Min(100, record.EssentialCover + 25) : Math.Max(0, record.EssentialCover - 25);
            var security = sector.HostileSeconds > 0 ? 0 : sector.Controller == Banner.Freehold ? 60 + Math.Min(40, GetCommercialInfluence(sector.Id) / 2) : 20;
            record.Security = security;
            record.Employed = Math.Min(record.Employed, Math.Min(record.Population, record.Jobs));
            record.SkilledLabor = Math.Min(record.Population, Math.Max(record.SkilledLabor, record.Employed));
            var targetProsperity = 30 + record.EssentialCover / 3 + record.Employed * 2 + record.Security / 4;
            record.Prosperity = Math.Clamp(record.Prosperity == 0 ? targetProsperity : (record.Prosperity * 3 + targetProsperity) / 4, 0, 100);
            record.LastTick = State.Tick;
        }
    }

    internal void RecordDependenceFact(SettlementFact fact)
    {
        if (fact.Kind is not (SettlementFactKind.FreightDelivered or SettlementFactKind.SalvageCompleted) ||
            fact.Destination is not { } destination || fact.Material is not { } material ||
            At(destination).Port is not { } destPort) return;
        var buyer = destPort.Owner;
        var seller = fact.Origin is { } origin && At(origin).Port is { } sourcePort ? sourcePort.Owner : fact.Beneficiary;
        if (buyer == seller) return; // exclude self-trade
        var list = State.Dependence ??= [];
        var row = list.Find(d => d.Buyer == buyer && d.Seller == seller && d.Material == material);
        if (row is null)
        {
            row = new DependenceRecord { Buyer = buyer, Seller = seller, Material = material };
            list.Add(row);
        }
        row.Shipments++;
        row.Tons = Math.Min(int.MaxValue, row.Tons + fact.Quantity);
        row.LastTick = State.Tick;
    }

    public DependenceSummary DependenceWith(Banner buyer, Material material)
    {
        var rows = State.Dependence?.Where(d => d.Buyer == buyer && d.Material == material).ToList() ?? [];
        var total = rows.Sum(r => r.Tons);
        var top = rows.OrderByDescending(r => r.Tons).ThenBy(r => r.Seller).FirstOrDefault();
        var seller = top?.Seller ?? Banner.Freehold;
        var tons = top?.Tons ?? 0;
        var share = total <= 0 ? 0 : tons * 100 / total;
        var confidence = top is null ? 0 : Math.Min(100, top.Shipments * 20);
        var action = confidence < 40 ? "Tiny sample: gather more settled imports before acting." :
            share >= 70 ? $"Dependent on {seller}: diversify supply, stockpile or negotiate access." :
            "Diversified suppliers: maintain alternatives.";
        return new(buyer, seller, material, top?.Shipments ?? 0, tons, share, confidence, action);
    }

    public TreatyQuote QuoteTreaty(Banner counterparty, TreatyKind kind, Material? material, int quota, int fee, Banner? witness = null)
    {
        if (counterparty == Banner.Freehold || !Enum.IsDefined(counterparty) || !Enum.IsDefined(kind))
            return new(0, 0, "Choose a foreign house and a valid treaty kind.");
        if (Between(Banner.Freehold, counterparty) == Relation.War) return new(0, 0, "Cannot sign treaties while at war.");
        if (StandingWith(counterparty) <= StandingEmbargo) return new(0, 0, "Counterparty is under embargo; recover standing first.");
        if (quota < 0 || fee < 0 || quota > 500 || fee > 5000) return new(0, 0, "Choose non-negative capped quota and fee.");
        if (kind == TreatyKind.Embargo && material is null) return new(0, 0, "Embargo needs a named material.");
        if (State.Treaties?.Any(t => t.Active && t.Counterparty == counterparty && t.Kind == kind && t.Material == material &&
            !t.Breached) == true) return new(fee, TreatyTicks, "A matching treaty is already active.");
        return new(fee, TreatyTicks, null);
    }

    private ActionResult SignTreatyAction(SignTreaty cmd)
    {
        var quote = QuoteTreaty(cmd.Counterparty, cmd.Kind, cmd.Material, cmd.Quota, cmd.Fee, cmd.Witness);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (Credits < quote.Fee) return ActionResult.Reject($"Treaty needs {quote.Fee:N0} cr.");
        Of(Banner.Freehold).Credits -= quote.Fee;
        PayCivic(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, quote.Fee);
        var treaty = new TreatyRecord
        {
            Id = ++State.NextTreatyId, Counterparty = cmd.Counterparty, Kind = cmd.Kind, Material = cmd.Material,
            Quota = cmd.Quota, Fee = cmd.Fee, StartTick = State.Tick, EndTick = State.Tick + TreatyTicks * TicksPerSecond,
            Active = true, Witness = cmd.Witness, Note = $"{cmd.Kind} witnessed by {(cmd.Witness?.ToString() ?? "none")}"
        };
        (State.Treaties ??= []).Add(treaty);
        EmitFact(SettlementFactKind.AgreementChanged, $"treaty:{treaty.Id}", $"treaty:{treaty.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: cmd.Counterparty.ToString(), beneficiary: Banner.Freehold,
            cost: quote.Fee, detail: $"kind={cmd.Kind};quota={cmd.Quota};witness={cmd.Witness?.ToString() ?? "none"}");
        return ActionResult.Accept($"Treaty {treaty.Id} signed with {Catalog.Faction(cmd.Counterparty).Name}: {cmd.Kind}, " +
            $"quota {cmd.Quota}, fee {quote.Fee} cr, {TreatyTicks}s.");
    }

    private ActionResult SettleRestitutionAction(PayRestitution cmd)
    {
        if (cmd.Amount is < 1 or > 2000) return ActionResult.Reject("Choose 1–2000 cr restitution.");
        if (Credits < cmd.Amount) return ActionResult.Reject("Treasury cannot fund restitution.");
        Of(Banner.Freehold).Credits -= cmd.Amount;
        if (State.Factions.FirstOrDefault(f => f.Banner == cmd.Counterparty) is { } faction) faction.Credits += cmd.Amount;
        AdjustStanding(cmd.Counterparty, 8, "Restitution paid");
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Faction, cmd.Amount);
        return ActionResult.Accept($"Paid {cmd.Amount} cr restitution to {Catalog.Faction(cmd.Counterparty).Name}.");
    }

    public bool IsCommercialRestricted(Banner actor, Banner counterparty, Material material)
    {
        if (State.Treaties is not { Count: > 0 } treaties) return false;
        foreach (var treaty in treaties)
        {
            if (!treaty.Active || treaty.Breached || treaty.Kind != TreatyKind.Embargo || treaty.Material != material) continue;
            if (State.Tick >= treaty.EndTick) continue;
            if (treaty.Counterparty == counterparty && actor == Banner.Freehold) return true;
            if (treaty.Counterparty == actor && counterparty == Banner.Freehold) return true;
        }
        return false;
    }

    public CommissionQuote QuoteForeignCommission(SectorId yard, Hull hull, Banner buyer)
    {
        if (!Valid(yard) || !Enum.IsDefined(hull) || buyer == Banner.Freehold || !Enum.IsDefined(buyer))
            return new(0, 0, "Choose a foreign buyer and a valid yard.");
        if (At(yard).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !port.Has(Facility.Shipyard) || !Supplied(yard))
            return new(0, 0, "Foreign commissions need a supplied owned shipyard.");
        var spec = Catalog.Ship(hull);
        if (hull == Hull.Frigate && port.Level < 2 || hull == Hull.Capital && port.Level < 3)
            return new(0, 0, "Yard level is too low for that hull.");
        if (Between(Banner.Freehold, buyer) == Relation.War || StandingWith(buyer) <= StandingEmbargo)
            return new(0, 0, "Buyer is at war or under embargo.");
        if (State.Factions.FirstOrDefault(f => f.Banner == buyer) is not { } faction || faction.Credits < spec.Price)
            return new(0, 0, $"Buyer cannot fund {spec.Price:N0} cr.");
        if (State.ForeignCommissions?.Any(c => !c.Delivered && !c.Cancelled && c.Yard == yard) == true)
            return new(0, 0, "The yard already has an active foreign commission.");
        return new(spec.Price, 35, null);
    }

    private ActionResult OrderForeignCommissionAction(OrderCommission cmd)
    {
        var quote = QuoteForeignCommission(cmd.Yard, cmd.Hull, cmd.Buyer);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var faction = State.Factions.First(f => f.Banner == cmd.Buyer);
        faction.Credits -= quote.Payment;
        var record = new ForeignCommission
        {
            Id = ++State.NextCommissionId, Buyer = cmd.Buyer, Hull = cmd.Hull, Yard = cmd.Yard,
            HeldCredits = quote.Payment, OrderedTick = State.Tick,
            ReadyTick = State.Tick + quote.LeadSeconds * TicksPerSecond
        };
        (State.ForeignCommissions ??= []).Add(record);
        EmitFact(SettlementFactKind.AgreementChanged, $"commission:{record.Id}", $"commission:{record.Id}:{State.Tick}",
            actor: cmd.Buyer.ToString(), receiver: cmd.Yard.Value.ToString(), beneficiary: cmd.Buyer,
            cost: quote.Payment, detail: $"hull={cmd.Hull};status=ordered");
        return ActionResult.Accept($"Foreign commission {record.Id}: {Catalog.Ship(cmd.Hull).Name} for {Catalog.Faction(cmd.Buyer).Name}, " +
            $"{quote.Payment:N0} cr funded in escrow, lead {quote.LeadSeconds}s.");
    }

    private ActionResult CancelForeignCommissionAction(CancelCommission cmd)
    {
        if (State.ForeignCommissions?.Find(c => c.Id == cmd.Id) is not { } record)
            return ActionResult.Reject("Select a commission.");
        if (record.Delivered || record.Cancelled) return ActionResult.Reject("Commission is already closed.");
        record.Cancelled = true;
        if (record.HeldCredits > 0)
        {
            var refund = record.HeldCredits;
            record.HeldCredits = 0;
            State.Factions.First(f => f.Banner == record.Buyer).Credits += refund;
        }
        return ActionResult.Accept($"Commission {record.Id} cancelled; unspent escrow returned to buyer, title stays with yard.");
    }

    public ActionResult SetDelegation(ConfigureDelegation cmd)
    {
        if (cmd.SpendingCap is < 0 or > 5000 || cmd.ProtectedReserve is < 0 or > 5000)
            return ActionResult.Reject("Caps and reserves must be between 0 and 5000 cr.");
        if (cmd.SpendingCap < cmd.ProtectedReserve)
            return ActionResult.Reject("Spending cap cannot be below the protected reserve.");
        if (cmd.AllowDanger && cmd.SpendingCap > 1000)
            return ActionResult.Reject("Dangerous delegation requires a cap of 1000 cr or less.");
        var list = State.Delegations ??= [];
        var policy = list.Find(p => p.Scope == cmd.Scope);
        if (policy is null) { policy = new DelegationPolicy { Scope = cmd.Scope }; list.Add(policy); }
        policy.SpendingCap = cmd.SpendingCap;
        policy.ProtectedReserve = cmd.ProtectedReserve;
        policy.AllowDanger = cmd.AllowDanger;
        policy.RequireExclusiveApproval = cmd.RequireExclusiveApproval;
        return ActionResult.Accept($"{cmd.Scope} delegation: cap {cmd.SpendingCap} cr, reserve {cmd.ProtectedReserve} cr, " +
            $"danger {(cmd.AllowDanger ? "allowed" : "blocked")}, exclusive approvals {(cmd.RequireExclusiveApproval ? "manual" : "delegated")}.");
    }

    public bool DelegationAllows(DelegationScope scope, int cost, bool exclusive = false, bool dangerous = false)
    {
        var policy = State.Delegations?.Find(p => p.Scope == scope);
        if (policy is null) return false;
        if (exclusive && policy.RequireExclusiveApproval) return false;
        if (dangerous && !policy.AllowDanger) return false;
        return cost <= policy.SpendingCap && Credits - cost >= policy.ProtectedReserve;
    }

    public AmbitionQuote QuoteAmbition(AmbitionKind kind)
    {
        if (!State.Progress.Won) return new(false, "Development ambitions unlock after ratification.");
        if (!Enum.IsDefined(kind)) return new(false, "Choose a valid ambition.");
        if (State.Ambitions?.Any(a => a.Kind == kind) == true) return new(false, "That ambition is already selected.");
        var required = kind switch
        {
            AmbitionKind.ProfitableGate => 2, AmbitionKind.RestoredRegion => 2, AmbitionKind.AdvancedResearch => 2,
            AmbitionKind.SecureTransport => 2, _ => 2
        };
        return new(true, $"Select {kind}: {required} completed operational steps; free play and ratification receipt stay unchanged.");
    }

    public readonly record struct AmbitionQuote(bool Eligible, string Message);

    private ActionResult SelectAmbitionAction(SelectAmbition cmd)
    {
        var quote = QuoteAmbition(cmd.Kind);
        if (!quote.Eligible) return ActionResult.Reject(quote.Message);
        var list = State.Ambitions ??= [];
        list.Add(new AmbitionRecord
        {
            Kind = cmd.Kind, SelectedTick = State.Tick, Required = 2,
            Sponsor = State.RatificationRecord?.Path.ToString() ?? "Open Sector"
        });
        EmitFact(SettlementFactKind.ClaimChanged, $"ambition:{cmd.Kind}", $"ambition:{cmd.Kind}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: Catalog.Home.Value.ToString(), beneficiary: Banner.Freehold,
            detail: $"ambition={cmd.Kind};post_ratification=true");
        return ActionResult.Accept($"Selected post-ratification ambition {cmd.Kind}. Ratification record remains untouched.");
    }

    internal void StepInstitutions()
    {
        StepSettlements();
        StepTreaties();
        StepCommissions();
        StepAmbitions();
    }

    private void StepTreaties()
    {
        if (State.Treaties is not { Count: > 0 } treaties) return;
        foreach (var treaty in treaties)
        {
            if (!treaty.Active) continue;
            if (State.Tick >= treaty.EndTick)
            {
                treaty.Active = false;
                if (treaty.Kind == TreatyKind.TradeQuota && treaty.Delivered < treaty.Quota)
                {
                    treaty.Breached = true;
                    AdjustStanding(treaty.Counterparty, -8, "Treaty quota breached");
                    treaty.Note = $"Ended; quota {treaty.Delivered}/{treaty.Quota} breached.";
                }
                else treaty.Note = $"Ended; delivered {treaty.Delivered}.";
            }
        }
    }

    private void StepCommissions()
    {
        if (State.ForeignCommissions is not { Count: > 0 } commissions) return;
        foreach (var record in commissions)
        {
            if (record.Delivered || record.Cancelled || State.Tick < record.ReadyTick) continue;
            if (!Valid(record.Yard) || At(record.Yard).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port ||
                !port.Has(Facility.Shipyard))
            {
                record.ReadyTick = State.Tick + TicksPerSecond;
                continue;
            }
            if (State.Ships.Count >= MaximumShips) continue;
            if (record.HeldCredits > 0)
            {
                var payment = record.HeldCredits;
                record.HeldCredits = 0;
                Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + payment);
                RecordEconomy(EconomyEntryKind.Construction, record.Yard, record.Buyer, EconomyAccount.Escrow,
                    EconomyAccount.Faction, payment);
            }
            var spec = Catalog.Ship(record.Hull);
            var ship = new Ship
            {
                Id = new(State.NextShip), Banner = record.Buyer, Hull = record.Hull, Name = $"{Catalog.Faction(record.Buyer).ShortName} {spec.Name}",
                Sector = record.Yard, Next = record.Yard, Fit = Catalog.DefaultFit(record.Hull),
                Position = new System.Numerics.Vector2(120, 0), Heading = 0, HitPoints = 60, Shield = 0, Crew = spec.Crew,
                Order = Order.StandbyAt(record.Yard)
            };
            State.NextShip++;
            State.Ships.Add(ship);
            record.Delivered = true;
            record.DeliveredShip = ship.Id;
            EmitFact(SettlementFactKind.YardCompleted, $"commission:{record.Id}", $"commission:{record.Id}:done:{State.Tick}",
                actor: record.Buyer.ToString(), receiver: record.Yard.Value.ToString(), beneficiary: record.Buyer,
                quantity: 1, detail: $"hull={record.Hull};title={record.Buyer}");
        }
    }

    private void StepAmbitions()
    {
        if (State.Ambitions is not { Count: > 0 } ambitions) return;
        foreach (var ambition in ambitions)
        {
            if (ambition.Complete) continue;
            var progress = ambition.Kind switch
            {
                AmbitionKind.ProfitableGate => State.Endgame?.Megastructures.Count(m => m.Kind == MegastructureKind.JumpGatePair && m.Complete) ?? 0,
                AmbitionKind.AdvancedResearch => State.UnlockedTechnologies?.Count ?? 0,
                AmbitionKind.RestoredRegion => State.Settlements?.Count(s => s.Prosperity >= 50) ?? 0,
                AmbitionKind.SecureTransport => State.RouteObservations?.Count(o => o.Outcome == "safe") ?? 0,
                AmbitionKind.DiversifiedSettlement => State.Dependence?.Select(d => d.Material).Distinct().Count() ?? 0,
                _ => 0
            };
            ambition.Progress = Math.Min(ambition.Required, progress);
            if (ambition.Progress >= ambition.Required) ambition.Complete = true;
        }
    }

    internal static bool ValidInstitutions(CampaignState state)
    {
        if (state.NextTreatyId < 0 || state.NextCommissionId < 0 || state.LastSettlementTick < 0 ||
            state.LastSettlementTick > state.Tick) return false;
        if (state.Settlements is { } settlements &&
            (settlements.Count > Catalog.SectorCount || settlements.Any(s => s is null || !Valid(s.Sector) ||
                s.Population < 0 || s.Jobs < 0 || s.Employed < 0 || s.SkilledLabor < 0 || s.Prosperity is < 0 or > 100 ||
                s.Security is < 0 or > 100 || s.EssentialCover is < 0 or > 100 || s.WagesPaid < 0 ||
                s.LastTick < 0 || s.LastTick > state.Tick || s.RecentCauses is null || s.RecentCauses.Count > 8))) return false;
        if (state.Dependence is { } dependence &&
            (dependence.Count > 512 || dependence.Any(d => d is null || !Enum.IsDefined(d.Buyer) || !Enum.IsDefined(d.Seller) ||
                !Enum.IsDefined(d.Material) || d.Shipments < 0 || d.Tons < 0 || d.LastTick < 0 || d.LastTick > state.Tick))) return false;
        if (state.Treaties is { } treaties &&
            (treaties.Count > 32 || treaties.Any(t => t is null || t.Id <= 0 || t.Id > state.NextTreatyId ||
                t.Counterparty == Banner.Freehold || !Enum.IsDefined(t.Counterparty) || !Enum.IsDefined(t.Kind) ||
                t.Material is { } m && !Enum.IsDefined(m) || t.Quota < 0 || t.Delivered < 0 || t.Fee < 0 ||
                t.StartTick < 0 || t.StartTick > state.Tick || t.EndTick < t.StartTick || t.Note is { Length: > 160 } ||
                t.Witness is { } w && (w == Banner.Freehold || !Enum.IsDefined(w))))) return false;
        if (state.ForeignCommissions is { } commissions &&
            (commissions.Count > 32 || commissions.Any(c => c is null || c.Id <= 0 || c.Id > state.NextCommissionId ||
                c.Buyer == Banner.Freehold || !Enum.IsDefined(c.Buyer) || !Enum.IsDefined(c.Hull) || !Valid(c.Yard) ||
                c.HeldCredits < 0 || c.OrderedTick < 0 || c.OrderedTick > state.Tick || c.ReadyTick < c.OrderedTick))) return false;
        if (state.Delegations is { } delegations &&
            (delegations.Count > 8 || delegations.Any(d => d is null || !Enum.IsDefined(d.Scope) ||
                d.SpendingCap is < 0 or > 5000 || d.ProtectedReserve is < 0 or > 5000 ||
                d.SpendingCap < d.ProtectedReserve))) return false;
        if (state.Ambitions is { } ambitions &&
            (ambitions.Count > 8 || ambitions.Any(a => a is null || !Enum.IsDefined(a.Kind) || a.SelectedTick < 0 ||
                a.SelectedTick > state.Tick || a.Progress < 0 || a.Required is < 1 or > 100 ||
                a.Progress > a.Required && a.Complete == false || a.Complete && a.Progress < a.Required))) return false;
        return true;
    }
}
